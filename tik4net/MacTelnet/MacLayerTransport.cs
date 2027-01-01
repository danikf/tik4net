// MacLayerTransport.cs — UDP 20561 MAC-Telnet/WinBox session over the 22-byte packet (MacLayerPacket) + EC-SRP5 auth
//
// Control packet (inside DATA payload, starts with magic 56 34 12 FF):
//   [0–3]    magic: 0x56, 0x34, 0x12, 0xFF
//   [4]      control type
//   [5–8]    data length, big-endian uint32
//   [9+]     data

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;
using tik4net.Crypto;
using tik4net.Mndp;
using tik4net.WireTextFormats;

namespace tik4net.MacTelnet
{
    /// <summary>
    /// Abstract base for MikroTik MAC-layer transports (MAC-Telnet and WinBox MAC).
    /// Handles UDP framing, session management, and EC-SRP5 authentication.
    /// Subclasses implement the application-level protocol (terminal or M2 messages).
    /// </summary>
    // Internal, not public. It was public for one stated reason - "WinboxMacClient in another assembly
    // also derives from it" - and that assembly is tik4net.integrationtests, which is already a friend.
    // What being public actually bought was a frozen contract containing protected AES session keys,
    // raw MAC-Telnet stream counters and the wire's own packet constants.
    internal abstract class MacLayerTransport : IDisposable
    {
        // ── Packet type constants ────────────────────────────────────────────────
        // These are the wire's numbers, not ours: RouterOS fixes them, so they must not be renumbered.

        /// <summary>Opens a session. Sent to the subnet broadcast, because at this point the router's IP is
        /// not necessarily known — only its MAC.</summary>
        protected const byte PktSessionStart = 0;
        /// <summary>Carries session payload: the control packets of the handshake, then the terminal or M2
        /// stream. The only type whose counter advances.</summary>
        protected const byte PktData         = 1;
        /// <summary>Acknowledges received payload. Its counter is the stream offset <b>past</b> what is being
        /// acknowledged — payload bytes received so far, not a packet number.</summary>
        protected const byte PktAck          = 2;
        /// <summary>Liveness probe from the router.</summary>
        protected const byte PktPing         = 4;
        /// <summary>The answer to <see cref="PktPing"/>, echoing its counter.</summary>
        protected const byte PktPong         = 5;
        /// <summary>Ends the session; the router frees its side on receipt.</summary>
        protected const byte PktEnd          = 255;

        // ── Control packet type constants ────────────────────────────────────────
        /// <summary>Client opens the authentication exchange.</summary>
        protected const byte CtrlBeginAuth   = 0;
        /// <summary>The router's salt/challenge, from which the password proof is derived.</summary>
        protected const byte CtrlPassSalt    = 1;
        /// <summary>The client's password proof — never the password itself.</summary>
        protected const byte CtrlPassword    = 2;
        /// <summary>The user name being authenticated.</summary>
        protected const byte CtrlUsername    = 3;
        /// <summary>Terminal type the client emulates (terminal sessions only).</summary>
        protected const byte CtrlTermType   = 4;
        /// <summary>Terminal width in columns (terminal sessions only).</summary>
        protected const byte CtrlTermWidth  = 5;
        /// <summary>Terminal height in rows (terminal sessions only).</summary>
        protected const byte CtrlTermHeight = 6;
        /// <summary>Closes the authentication exchange. A refusal can arrive <i>after</i> this rather than in
        /// place of it, so reaching it is not by itself a successful login.</summary>
        protected const byte CtrlEndAuth    = 9;

        // ── Transport state ──────────────────────────────────────────────────────
        // All five are assigned in BaseConnect (not the constructor) — subclasses must call it before use.
        /// <summary>The bound UDP socket. Assigned by <c>BaseConnect</c>, not the constructor.</summary>
        protected UdpClient? _udp;
        /// <summary>Subnet broadcast endpoint — where SESSIONSTART goes, and where everything goes while
        /// <see cref="_routerUnicastEp"/> is null.</summary>
        protected IPEndPoint? _routerEp;                  // subnet broadcast — used for SESSIONSTART
        // The router's own IP:20561, when there is one to send to — DATA and ACK go here. Null means there
        // is not, and then everything goes to _routerEp (subnet broadcast) instead: a session addressed by
        // MAC alone starts that way, and stays that way, because the router never reveals an address to
        // latch onto (see LatchRouterUnicast). Broadcast for a whole session is correct, just noisier.
        /// <summary>The router's own <c>IP:20561</c> once one is known; null while the session is addressed
        /// by MAC alone. See the note above for why a session can legitimately stay on broadcast throughout.</summary>
        protected IPEndPoint? _routerUnicastEp;
        /// <summary>This host's MAC on the NIC facing the router — the source address of every packet.</summary>
        protected byte[]?    _localMac;
        /// <summary>The router's MAC — what selects it out of the broadcast.</summary>
        protected byte[]?    _routerMac;
        // The four above are null until BaseConnect; these report a use before it as not connected rather than as an NRE.
        private protected UdpClient Udp => _udp ?? throw NotConnected();
        private protected IPEndPoint RouterEp => _routerEp ?? throw NotConnected();
        private protected byte[] LocalMac => _localMac ?? throw NotConnected();
        private protected byte[] RouterMac => _routerMac ?? throw NotConnected();
        private static InvalidOperationException NotConnected()
            => new InvalidOperationException("The MAC-layer session is not connected.");
        /// <summary>Random per-session key echoed in every packet, separating this session from another
        /// client's on the same segment.</summary>
        protected ushort     _sessionKey;
        /// <summary>Tells the router which kind of client this is (terminal vs. WinBox).</summary>
        protected ushort     _clientType;
        /// <summary>Cumulative DATA payload <b>bytes</b> sent. This is what a packet carries as its counter
        /// and what the router's ACK is measured against — not a packet count.</summary>
        protected uint       _outCounter;         // cumulative DATA payload bytes sent
        /// <summary>Cumulative DATA payload bytes received: the value sent back in an ACK, and what lets a
        /// retransmitted duplicate be recognised as one.</summary>
        protected uint       _inCounter;          // cumulative DATA payload bytes received (for ACK + dedup)

        // Outbound reliability. The MAC layer is UDP with no delivery guarantee, and RouterOS
        // answers a DATA packet with an ACK whose counter is the offset PAST it (send 148+7 -> ack 155).
        // Without a resend driven by those ACKs a lost outbound datagram is unrecoverable: the router
        // waits for bytes that never arrive, we wait for a reply that cannot come.
        //
        // NOTE, so this is not mis-read as a cure: retransmission does NOT revive a session the router has
        // stopped servicing (Docs/findings-winbox.md §16-§18). There the router re-ACKs the offset BEFORE our
        // command and ignores every byte-identical resend. That state follows a session left unserviced
        // between commands - router writes nobody acknowledged (§18, StartIdleServicing) - or the router's own
        // ~30 s idle logout of a MAC console, and it is recovered by reopen + retry (§16, LastSendAbandoned),
        // not by resending. Retransmission is here because the ACK is a real signal and a genuinely lost
        // packet must be recoverable.
        //
        // A QUEUE, not one slot. While every caller was lockstep, one outstanding DATA packet at a
        // time was all there could be, so holding only the most recent one was enough. A multiplexed channel
        // has several requests in flight, and the counter is a CUMULATIVE byte offset: if the first packet is
        // lost and the second arrives, the router can acknowledge neither — the stream has a hole — and the
        // one packet that has to be resent is precisely the one a single slot has already overwritten. That
        // is a permanent stall, not a slow round trip. Retransmission therefore walks the oldest unacked
        // packet, which is the hole by construction.
        private readonly List<Unacked> _unacked = new List<Unacked>();   // send order; guarded by SendGate
        private uint   _highestAck;                // highest ACK counter the router has returned
        private bool   _haveAck;                   // distinguishes "no ACK yet" from a genuine ack of 0
        private int      _retransmits;             // resends spent on the packet currently at the head
        private DateTime _lastRetransmitUtc;       // rate limit, so a 20 ms poll loop cannot flood
        private bool     _budgetNoted;             // the "we have given up on this packet" note is emitted once
        private const int MaxRetransmits = 8;
        private const int MinRetransmitIntervalMs = 400;   // 8 tries ~= 3.2 s, well inside a 30 s read

        // Bounds the queue if the router stops acknowledging altogether: without a cap a caller that keeps
        // writing into a dead session would grow it without limit. Far above any real concurrency (the
        // multiplexer's request ids top out at 255, and outstanding count is normally <10).
        private const int MaxUnackedTracked = 256;

        // One sent DATA datagram held verbatim, so a resend is byte-identical and the router simply sees a
        // duplicate if the original did arrive.
        private struct Unacked
        {
            public byte[]   Packet;
            public uint     End;      // stream offset past this packet — what the router's ACK must reach
            public DateTime SentUtc;  // when it went out — a packet still in normal flight must not be resent
        }

        /// <summary>
        /// Serialises everything that writes to the socket and to the outbound stream state. MAC-Telnet
        /// runs a background receive pump (see <c>MacTelnetUdpClient</c>) that ACKs router-initiated
        /// output and answers VT100 probes, so sends genuinely come from two threads: the pump and the
        /// caller issuing a command. Transports without a pump simply never contend on it.
        /// </summary>
        protected readonly object SendGate = new object();

        // ── Optional router MAC override ──────────────────────────────────────────

        /// <summary>
        /// Optional: router MAC address as "AA:BB:CC:DD:EE:FF" to bypass MNDP discovery
        /// (MNDP takes up to 5 s). Set before calling <see cref="BaseConnect"/>.
        /// </summary>
        protected string? RouterMacOverride { get; set; }

        /// <summary>
        /// Wire-trace channel id for this transport. MAC-Telnet and WinBox-MAC share this base and both
        /// run on UDP 20561, but they are separate sessions with independent counter spaces — emitting
        /// them under one channel id makes every per-session reading of a trace wrong (a stream offset
        /// from one session read as a gap or an idle period in the other). They must stay distinguishable.
        /// </summary>
        protected virtual string WireTraceChannel => "macudp";

        // ── Initialise UDP socket and resolve router MAC address ─────────────────

        /// <summary>
        /// Initialises the UDP socket and resolves the MACs. Must be called by subclass login methods
        /// before authentication, which starts the session itself (<see cref="StartSession"/>).
        /// </summary>
        protected void BaseConnect(string? host, ushort clientType)
        {
            _clientType = clientType;
            _routerMac  = GetRouterMacAddress(host);

            _sessionKey = NewSessionKey();
            lock (SendGate) _startKeys.Clear();

            // Two ways in, and they differ only in how the local NIC is chosen.
            //
            // WITH a host, the router's IP names the NIC: exactly one candidate, the one whose subnet
            // contains it, and the session is bound there for good.
            //
            // WITHOUT one — the case the MAC transports exist for, a router with no IP at all — nothing
            // points at a NIC, so every eligible NIC becomes a candidate and StartSession asks them all at
            // once, adopting whichever the router answers. It cannot be left to the host's broadcast route
            // (bind to IPAddress.Any): that route can point at a disconnected adapter holding a stale on-link
            // '<subnet>.255/32', and then every SESSIONSTART leaves by a dead NIC and vanishes while every
            // other transport still works — see the bind below.
            _candidates = string.IsNullOrEmpty(host)
                ? EnumerateCandidateNics()
                : new[] { SelectLocalNic(host!) };
            if (_candidates.Length == 0)
                throw new InvalidOperationException(
                    "No usable local network interface found for a MAC-layer connection. " +
                    "At least one non-loopback, non-tunnel interface that is Up and has an IPv4 address is required.");

            _bindHost = host;
            BindToCandidate(_candidates[0], host);
        }

        // The NICs this session may use: a single entry when the router's IP named one, the whole eligible
        // list when nothing did — in which case StartSession probes them and adopts the one that answers.
        private LocalNic[] _candidates = new LocalNic[0];
        private string? _bindHost;

        // The interface the session's socket is bound to, as DescribeNic spelled it; null when no NIC sat in
        // the router's subnet and the socket was left unbound.
        private string? _nicName;

        /// <summary>
        /// Which local interface the frames left by and where the data was addressed — the first thing a
        /// no-answer failure on a multi-homed client needs, and not otherwise in the message.
        /// </summary>
        /// <remarks>
        /// Names the interface, never its address: exception messages mask endpoints, and the masked form
        /// would delete exactly the part that identifies the adapter.
        /// </remarks>
        private string DescribeRoute()
        {
            string nic = _nicName != null
                ? "local interface " + _nicName
                : "no local interface in the router's subnet, socket unbound";
            if (IsMacOnly && _candidates.Length > 1)
                nic += " of " + _candidates.Length + " candidates";
            return nic + "; data sent to "
                 + (_routerUnicastEp != null ? "the router's address" : "the subnet broadcast");
        }

        /// <summary>
        /// Whether the session is addressed by MAC alone, with no router IP anywhere in the picture — the
        /// case these transports exist for. It is the only mode in which the local NIC is not already
        /// determined and <see cref="StartSession"/> has to find it.
        /// </summary>
        protected bool IsMacOnly => string.IsNullOrEmpty(_bindHost);

        /// <summary>
        /// Finds the local NIC the router is reachable on by asking all of them <b>at once</b>: one socket
        /// per candidate, each sending its own SESSIONSTART, and the first one the router acknowledges wins.
        /// The winner's socket, source MAC, broadcast address and session key become the session's.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Asking them one at a time does not work. A sequential probe gives each candidate one round (300 ms)
        /// and then rebinds — which <em>closes the socket the answer is coming back to</em>. Measured inside
        /// a full suite run: the correct NIC's ACK took longer than 300 ms because the router was busy, so it
        /// arrived at a socket that no longer existed, and the probe alternated between two NICs six times and
        /// gave up. The session key is the same throughout, so the router also sees one session arriving from
        /// two different source MACs. Nothing about that is specific to slow routers: a sequential probe races
        /// the answer against its own timer and can always lose.
        /// </para>
        /// <para>
        /// Probing in parallel also costs one round instead of N, and each probe carries its own session
        /// key, so an ACK says without ambiguity which NIC it answers.
        /// </para>
        /// </remarks>
        /// <param name="timeoutMs">How long to wait for any candidate to be acknowledged.</param>
        /// <returns><c>true</c> when a candidate was adopted.</returns>
        private bool ProbeCandidatesInParallel(int timeoutMs)
        {
            var probes = new List<CandidateProbe>();
            try
            {
                foreach (var nic in _candidates)
                {
                    var probe = TryCreateProbe(nic);
                    if (probe != null) probes.Add(probe);
                }
                if (probes.Count == 0) return false;

                var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                var resendAt = DateTime.UtcNow;

                while (DateTime.UtcNow < deadline)
                {
                    if (DateTime.UtcNow >= resendAt)
                    {
                        foreach (var probe in probes) probe.SendSessionStart(RouterMac, _clientType);
                        resendAt = DateTime.UtcNow.AddMilliseconds(SessionStartRetryMs);
                    }

                    foreach (var probe in probes)
                    {
                        if (!probe.TryReadAck(RouterMac, out uint ackCounter)) continue;

                        Adopt(probe, probes);
                        NoteAck(ackCounter);
                        return true;
                    }

                    Thread.Sleep(5);
                }

                return false;
            }
            finally
            {
                // Everything not adopted is ended and disposed; Adopt takes the winner out of the list first. A router
                // reached through two NICs has started a session for each.
                foreach (var probe in probes)
                {
                    probe.EndSessions(RouterMac, _clientType, keep: null);
                    probe.Dispose();
                }
            }
        }

        /// <summary>Makes the winning probe's socket and identity this session's own.</summary>
        private void Adopt(CandidateProbe winner, List<CandidateProbe> probes)
        {
            probes.Remove(winner);          // so the caller's finally does not dispose the socket we keep
            winner.EndSessions(RouterMac, _clientType, keep: winner.SessionKey);

            _udp?.Dispose();
            _udp        = winner.Udp;
            _localMac   = winner.LocalMac;
            _routerEp   = winner.Broadcast;
            _nicName    = winner.NicName;
            _sessionKey = winner.SessionKey;
            _outCounter = 0;
            _inCounter  = 0;

            if (Diagnostics.TikWireTrace.Enabled)
                Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                    "NIC ADOPTED local=" + Udp.Client.LocalEndPoint
                    + " srcMac=" + TikMacText.Format(LocalMac)
                    + " bcast=" + RouterEp.Address + TraceTag);
        }

        private static ushort NewSessionKey()
        {
            byte[] kb = new byte[2];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(kb);
            return BitConverter.ToUInt16(kb, 0);
        }

        // A key none of the earlier SESSIONSTARTs of this open carries.
        private static ushort NewSessionKey(List<ushort> taken)
        {
            ushort key;
            do key = NewSessionKey(); while (taken.Contains(key));
            return key;
        }

        // A NIC being tried: its own socket, source MAC, broadcast address and session keys. Deliberately
        // NOT sharing the session's fields — several of these are alive at once, and the whole point is
        // that they cannot be confused for one another.
        private sealed class CandidateProbe : IDisposable
        {
            internal CandidateProbe(UdpClient udp, byte[] localMac, IPEndPoint broadcast)
            {
                Udp = udp;
                LocalMac = localMac;
                Broadcast = broadcast;
            }

            internal readonly UdpClient Udp;
            internal readonly byte[] LocalMac;
            internal readonly IPEndPoint Broadcast;
            internal string? NicName;
            /// <summary>The key the router acknowledged; until then, the one sent last.</summary>
            internal ushort SessionKey;
            internal Action<string>? Trace;

            // Every SESSIONSTART has a key of its own, see StartSession.
            private readonly List<ushort> _keys = new List<ushort>();

            /// <summary>Ends the sessions of every SESSIONSTART sent from here except <paramref name="keep"/>.</summary>
            internal void EndSessions(byte[] routerMac, ushort clientType, ushort? keep)
            {
                try
                {
                    foreach (ushort key in _keys.Where(k => k != keep))
                    {
                        byte[] pkt = MacLayerPacket.Build(PktEnd, LocalMac, routerMac, key, clientType, 0);
                        Udp.Send(pkt, pkt.Length, Broadcast);
                        Trace?.Invoke("PROBE END key=" + key.ToString("x4", CultureInfo.InvariantCulture));
                    }
                }
                catch (SocketException) { /* this NIC sends nothing, so it started nothing either */ }
                _keys.Clear();
            }

            internal void SendSessionStart(byte[] routerMac, ushort clientType)
            {
                if (_keys.Count > 0)
                    SessionKey = NewSessionKey(_keys);
                _keys.Add(SessionKey);
                byte[] pkt = MacLayerPacket.Build(PktSessionStart, LocalMac, routerMac, SessionKey, clientType, 0);
                // A NIC that refuses to send is simply not the one; the others are still being tried.
                try
                {
                    Udp.Send(pkt, pkt.Length, Broadcast);
                    Trace?.Invoke("PROBE SEND sessionstart local=" + Udp.Client.LocalEndPoint
                        + " dst=" + Broadcast + " srcMac=" + TikMacText.Format(LocalMac)
                        + " key=" + SessionKey.ToString("x4", CultureInfo.InvariantCulture));
                }
                catch (SocketException ex)
                {
                    Trace?.Invoke("PROBE SEND FAILED local=" + Udp.Client.LocalEndPoint + " " + ex.SocketErrorCode);
                }
            }

            /// <summary>Whether the router has acknowledged this probe. Never blocks.</summary>
            internal bool TryReadAck(byte[] routerMac, out uint counter)
            {
                counter = 0;
                try
                {
                    while (Udp.Available > 0)
                    {
                        var ep = new IPEndPoint(IPAddress.Any, 0);
                        byte[] pkt = Udp.Receive(ref ep);
                        bool parsed = MacLayerPacket.TryParseReply(pkt, out var reply);
                        Trace?.Invoke("PROBE RECV local=" + Udp.Client.LocalEndPoint + " from=" + ep
                            + " len=" + pkt.Length
                            + (parsed
                                ? " type=0x" + reply.Type.ToString("x2", CultureInfo.InvariantCulture)
                                  + " key=" + reply.SessionKey.ToString("x4", CultureInfo.InvariantCulture)
                                  + " srcMac=" + TikMacText.Format(reply.SrcMac)
                                : ""));

                        if (!parsed || reply.Type != PktAck) continue;

                        // The session key rules out an ACK meant for another probe, and the source MAC
                        // rules out another MikroTik on the segment answering our broadcast. A reply carries
                        // the key where a request carries the client type (MacLayerPacket reads it by
                        // direction): read at a request's offset it is 0x0015 — the client type — and every
                        // ACK the router sends would be rejected.
                        if (reply.SessionKey != SessionKey && !_keys.Contains(reply.SessionKey)) continue;
                        if (!reply.SrcMac.SequenceEqual(routerMac)) continue;

                        SessionKey = reply.SessionKey;
                        counter = reply.Counter;
                        return true;
                    }
                }
                catch (SocketException) { /* this NIC is out of the running */ }

                return false;
            }

            public void Dispose()
            {
                try { Udp?.Dispose(); } catch (SocketException) { /* nothing left to do about it */ }
            }
        }

        private CandidateProbe? TryCreateProbe(LocalNic nic)
        {
            try
            {
                var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(nic.LocalIp ?? IPAddress.Any, 0));

                return new CandidateProbe(udp, nic.Mac ?? GetLocalMac(null),
                    new IPEndPoint(nic.Broadcast ?? IPAddress.Broadcast, MacLayerPacket.Port))
                {
                    NicName    = nic.Name,
                    SessionKey = NewSessionKey(),
                    Trace      = Diagnostics.TikWireTrace.Enabled
                        ? new Action<string>(line => Diagnostics.TikWireTrace.Emit(
                            WireTraceChannel, Diagnostics.TikWireDir.Note, line))
                        : null,
                };
            }
            catch (SocketException)
            {
                return null;   // a NIC that cannot be bound is simply not a candidate
            }
        }

        /// <summary>
        /// Every NIC that could plausibly carry a MAC-layer session, in the order they will be tried:
        /// up, not loopback, not a tunnel, with a real MAC and an IPv4 address to bind to.
        /// </summary>
        /// <remarks>
        /// Physical adapters come first. On a developer machine the list is dominated by Hyper-V, WSL and
        /// VPN adapters, and trying those first spends the connect budget before reaching the NIC the
        /// router is actually on — each candidate costs a SESSIONSTART round.
        /// </remarks>
        private static LocalNic[] EnumerateCandidateNics()
        {
            var physical = new List<LocalNic>();
            var virt     = new List<LocalNic>();

            foreach (var ni in TikLocalNics.Eligible())
            {
                byte[]? mac = TikLocalNics.MacOf(ni);
                if (mac == null) continue;

                // One address per NIC is enough to bind and broadcast from.
                var ua = TikLocalNics.IPv4Addresses(ni).FirstOrDefault();
                if (ua == null) continue;

                var nic = new LocalNic
                {
                    Mac = mac, LocalIp = ua.Address, Name = DescribeNic(ni),
                    Broadcast = TikLocalNics.SubnetBroadcast(ua.Address, ua.IPv4Mask),
                };
                (IsProbablyVirtual(ni) ? virt : physical).Add(nic);
            }

            physical.AddRange(virt);
            return physical.ToArray();
        }

        // Best-effort only, and it must stay that way: it decides the ORDER candidates are tried in,
        // never whether one is tried at all. A router reached through a Hyper-V switch is a normal setup.
        private static bool IsProbablyVirtual(NetworkInterface ni)
        {
            string d = ni.Description ?? string.Empty;
            return d.IndexOf("virtual", StringComparison.OrdinalIgnoreCase) >= 0
                || d.IndexOf("hyper-v", StringComparison.OrdinalIgnoreCase) >= 0
                || d.IndexOf("vmware",  StringComparison.OrdinalIgnoreCase) >= 0
                || d.IndexOf("vbox",    StringComparison.OrdinalIgnoreCase) >= 0
                || d.IndexOf("tap",     StringComparison.OrdinalIgnoreCase) >= 0
                || d.IndexOf("loopback", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Binds the socket to one candidate NIC and points the session's addressing at it: source MAC,
        /// bind address and subnet broadcast all come from that ONE interface. Called again per candidate
        /// while <see cref="StartSession"/> is still looking for the one the router answers on.
        /// </summary>
        private void BindToCandidate(LocalNic nic, string? host)
        {
            // Source MAC, local IPv4 and subnet broadcast must all come from the SAME NIC — see below for
            // why picking them independently is not enough.
            _localMac = nic.Mac ?? GetLocalMac(host);
            _nicName  = nic.Name;

            // Bind to the local address of the NIC whose MAC and broadcast address are in the packet,
            // NOT to IPAddress.Any. An unbound socket lets the HOST's broadcast route decide which
            // interface the datagram leaves by, and that route need not be the NIC we just described in
            // the packet. Measured failure mode: a DISCONNECTED adapter holding a stale DHCP lease in the
            // router's subnet keeps its '<subnet>.255/32' on-link route installed, and wins broadcast
            // routing on interface metric — while its address is 'Deprecated' and so is correctly skipped
            // for UNICAST source selection. Result: every IP transport works, MNDP still shows the router
            // (the router broadcasts to us — our send path is not involved), and every SESSIONSTART leaves
            // via the dead NIC and vanishes. Binding is exactly the A/B difference: same packet, same
            // source MAC, bound = ACK, unbound = no reply.
            // IPAddress.Any is kept as the fallback when no NIC sits in the router's subnet (a router
            // reached through a gateway), so that case does not regress.
            _udp?.Dispose();
            _udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
            Udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            Udp.Client.Bind(new IPEndPoint(nic.LocalIp ?? IPAddress.Any, 0));

            // SESSIONSTART always goes to broadcast. Everything else goes to the router's own address when
            // we have one, and to broadcast when we do not.
            //
            // A known host IS that address, so it is used directly — measured on RouterOS 7.23.2, waiting
            // for the router to reveal it instead would wait forever: the mac-server answers from
            // 0.0.0.0:20561 even on a router that HAS an IP address, so LatchRouterUnicast has nothing to
            // latch onto and a host-addressed session would spend its whole life broadcasting the terminal
            // to every host on the subnet. (Docs/mactelnet-protocol.md describes the latch as the reference
            // client's behaviour; what the router actually sends is what is written here.)
            IPAddress broadcastAddr = nic.Broadcast
                ?? (string.IsNullOrEmpty(host) ? IPAddress.Broadcast : GetBroadcastAddress(host!));
            _routerEp        = new IPEndPoint(broadcastAddr, MacLayerPacket.Port);

            // A host name that is not an IP literal leaves it null: there is nothing to put in an
            // IPEndPoint, and broadcast is the correct fallback rather than a reason to fail the open.
            _routerUnicastEp = !string.IsNullOrEmpty(host) && IPAddress.TryParse(host, out var routerIp)
                ? new IPEndPoint(routerIp, MacLayerPacket.Port)
                : null;
            _outCounter = 0;
            _inCounter  = 0;

            // The session's whole identity in one line, so a trace of a full suite run can be asked which
            // sessions were alive at once and whether any two shared a key. The router distinguishes
            // concurrent sessions from one host by this 16-bit key alone, and it is drawn at random per
            // open — with hundreds of sessions in a suite run a birthday collision is not exotic.
            if (Diagnostics.TikWireTrace.Enabled)
                Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                    "SESSION OPEN key=0x" + _sessionKey.ToString("x4", CultureInfo.InvariantCulture)
                    + " local=" + Udp.Client.LocalEndPoint
                    + " srcMac=" + TikMacText.Format(LocalMac)
                    + " clientType=0x" + _clientType.ToString("x4", CultureInfo.InvariantCulture));
        }

        // Incremented on the reader thread, read on the caller's: Interlocked/Volatile, not a plain int.
        private int _dataHoles;

        // Largest DATA payload the router has sent on this session — the yardstick for whether a hole is
        // one lost datagram or a backlog. Learned, because the payload size is the router's choice.
        private int _maxPayloadSeen;

        /// <summary>
        /// How many times, since <see cref="ResetDataHoles"/>, a DATA packet has arrived more than one
        /// datagram past the last byte we hold. Zero means every gap was small enough for the router to fill
        /// with a single exact retransmit.
        /// </summary>
        /// <remarks>
        /// The distinction matters because only the wide gaps are dangerous: they mean the router had
        /// already streamed a backlog past us, and see
        /// <see cref="TikConnectionResponseIncompleteException"/> for what RouterOS was measured to do to
        /// its own output in that state, and why a caller must not be handed the result.
        /// </remarks>
        protected int DataHoles => Volatile.Read(ref _dataHoles);

        /// <summary>Zeroes <see cref="DataHoles"/>, so the next command is judged on its own losses.</summary>
        protected void ResetDataHoles() => Interlocked.Exchange(ref _dataHoles, 0);

        /// <summary>
        /// Acknowledges a received DATA packet and reports whether it carries new data.
        /// <para>
        /// The MAC-layer counter is the cumulative byte offset of the stream, so the ACK must
        /// reference the offset <em>past</em> this packet (<c>counter + payloadLen</c>) — ACKing the
        /// packet's own start offset makes RouterOS believe the packet was lost and retransmit it
        /// indefinitely, which derails the cursor-probe terminal negotiation. Retransmissions
        /// (<c>counter &lt; _inCounter</c>) are still ACKed but must not be reprocessed (doing so would
        /// corrupt the VT100 cursor state and the accumulated output buffer).
        /// </para>
        /// </summary>
        /// <returns><c>true</c> if the packet is new and should be processed; <c>false</c> for a duplicate.</returns>
        protected bool AckData(uint counter, int payloadLen)
        {
            // Deliver strictly in order. The counter is a stream offset, so a packet starting PAST
            // _inCounter means the datagrams in between were lost. ACKing it (as this used to) tells the
            // router those bytes arrived and it never resends them - silent data loss. Dropping it
            // unacked leaves our ACK on the last contiguous byte, which is the signal that makes
            // RouterOS retransmit the hole.
            if (counter > _inCounter)
            {
                // Traced because this is the inbound half of a stall and it is otherwise invisible: we drop
                // the packet, hold the ACK where it was, and depend entirely on the ROUTER resending the
                // missing bytes. If it does not, every read from here on times out with nothing to show for
                // it, and the trace looks merely quiet rather than blocked.
                if (Diagnostics.TikWireTrace.Enabled)
                    Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                        "HOLE counter=" + counter + " expected=" + _inCounter
                        + " missing=" + (counter - _inCounter) + TraceTag);
                // Only a hole the router cannot fill with ONE exact retransmit counts against the answer.
                // A sub-datagram gap is ordinary loss and is recovered byte-for-byte; a gap wider than the
                // largest packet this session has carried means the router had already streamed a backlog
                // past us, which is the state in which it was measured to discard its own output. The yard-
                // stick is learned rather than assumed, because the payload size is the router's choice.
                if (counter - _inCounter > (uint)Volatile.Read(ref _maxPayloadSeen))
                    Interlocked.Increment(ref _dataHoles);
                SendAck(_inCounter);
                return false;
            }

            // A duplicate/retransmit: re-ACK the HIGH-WATER MARK, never the duplicate's own end offset.
            // The latter regresses the ACK below what we already hold, and the router answers a
            // regressed ACK by retransmitting - the 7-in-a-row burst a suite-wedge trace caught sitting on
            // top of one of the two wedges.
            if (counter < _inCounter)
            {
                SendAck(_inCounter);
                return false;
            }

            if (payloadLen > Volatile.Read(ref _maxPayloadSeen))
                Volatile.Write(ref _maxPayloadSeen, payloadLen);
            _inCounter = counter + (uint)payloadLen;
            SendAck(_inCounter);
            return true;
        }

        /// <summary>
        /// The bookkeeping every received packet needs — notes an ACK, answers a PING, acknowledges DATA (re-ACKing
        /// a duplicate, holding the ACK at a hole) — and whether the packet is NEW session data for the caller.
        /// </summary>
        /// <remarks>
        /// What stays the caller's: <see cref="PktEnd"/> (this answers false for it) and whether the new data is a
        /// control packet.
        /// </remarks>
        protected bool TryAcceptData(byte type, byte[] payload, uint counter)
        {
            switch (type)
            {
                case PktAck:  NoteAck(counter);  return false;
                case PktPing: SendPong(counter); return false;
                case PktData: return AckData(counter, payload.Length);
                default:       return false;
            }
        }

        /// <summary>
        /// Records an ACK from the router. Its counter is the stream offset the router has consumed up to,
        /// so it both retires every queued packet that now falls below it and gives
        /// <see cref="RetransmitIfUnacked"/> the mark to compare the rest against.
        /// </summary>
        /// <remarks>
        /// Under <see cref="SendGate"/> because it mutates the same outbound state the send path owns. It is
        /// called from the receive side, which on a multiplexed channel is a different thread from the one
        /// sending.
        /// </remarks>
        protected void NoteAck(uint counter)
        {
            lock (SendGate)
            {
                if (!_haveAck || counter > _highestAck)
                {
                    _highestAck = counter;
                    _haveAck    = true;
                }

                // Retire what the router has taken. The ACK is cumulative and the queue is in send order,
                // so this can clear several at once. A plain loop rather than FindIndex: this runs once per
                // received DATA packet — thousands of times in a terminal session — and a lambda there is a
                // per-packet allocation for nothing.
                int retired = 0;
                while (retired < _unacked.Count && _unacked[retired].End <= counter)
                    retired++;
                if (retired > 0)
                {
                    _unacked.RemoveRange(0, retired);
                    _retransmits = 0;   // the budget belongs to the packet at the head, which just changed
                    _budgetNoted = false;
                }
            }
        }

        /// <summary>
        /// Resends the <em>oldest</em> unacknowledged DATA packet. Called from the read loops when nothing
        /// is arriving - that idle moment is precisely the "my command never landed" case. The resend is
        /// byte-identical (same counter), so a packet that did arrive is simply seen as a duplicate and
        /// re-ACKed.
        /// <para>
        /// Oldest rather than newest because the ACK is cumulative: the router cannot acknowledge past a
        /// gap, so the packet blocking the stream is always the one at the head of the queue. With a single
        /// request in flight the two are the same packet.
        /// </para>
        /// <para>
        /// Rate-limited internally rather than by the caller, because the read loops poll at very
        /// different cadences (500 ms in the terminal loops, 20 ms in <see cref="RecvUntil"/>) and a
        /// caller-paced resend would flood the router from the fast one.
        /// </para>
        /// <para>
        /// The head packet must also be <see cref="MinRetransmitIntervalMs"/> OLD, not merely followed by
        /// that much idle time. The rate limit alone does not say that: <c>_lastRetransmitUtc</c> starts at
        /// <see cref="DateTime.MinValue"/>, so the first call after a send always passed it, and the first
        /// ACK of a session — which arrives while the packet behind it is still in flight — fired a resend
        /// of a packet a few milliseconds old. Measured across five traced suite runs: <em>every</em>
        /// MAC-layer session spent one of its eight retransmissions that way, on a packet that was
        /// acknowledged moments later.
        /// </para>
        /// </summary>
        /// <returns><c>true</c> if a retransmission was sent.</returns>
        protected bool RetransmitIfUnacked()
        {
            Unacked head;
            lock (SendGate)
            {
                if (_unacked.Count == 0 || !_haveAck)
                    return false;
                if (_retransmits >= MaxRetransmits)
                {
                    NoteBudgetSpentOnce();
                    return false;
                }
                if ((DateTime.UtcNow - _lastRetransmitUtc).TotalMilliseconds < MinRetransmitIntervalMs)
                    return false;
                if ((DateTime.UtcNow - _unacked[0].SentUtc).TotalMilliseconds < MinRetransmitIntervalMs)
                    return false;

                head = _unacked[0];
                _lastRetransmitUtc = DateTime.UtcNow;
                _retransmits++;
                Udp.Send(head.Packet, head.Packet.Length, Dst);
            }

            if (Diagnostics.TikWireTrace.Enabled)
                Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                    "RETRANSMIT #" + _retransmits + " end=" + head.End + " highestAck=" + _highestAck
                    + " queued=" + _unacked.Count + TraceTag);
            return true;
        }

        /// <summary>
        /// Session marker appended to every traced line. The wire-trace channel is per transport, not per
        /// connection, so a trace taken while several MAC sessions are alive interleaves them and cannot be
        /// asked what ONE session was doing — which is exactly the question a wedge poses.
        /// </summary>
        /// <remarks>
        /// It must be on <em>every</em> line, including the receive paths that do their own parsing. Leaving
        /// it off there does not merely lose detail, it produces confident nonsense: replaying a green suite
        /// run through a per-session reconstruction, the untagged inbound lines were attributed to whichever
        /// session opened last and yielded 311 stream holes that never happened.
        /// </remarks>
        protected string TraceTag => " key=" + _sessionKey.ToString("x4", CultureInfo.InvariantCulture);

        /// <summary>
        /// Emits the one state this layer cannot recover from: the head packet has been resent to
        /// exhaustion and the router has still not taken it, so the byte stream is blocked for good and
        /// every caller from here on will fail on its own deadline, far from the cause. Once per packet —
        /// the read loops ask on every poll.
        /// </summary>
        private void NoteBudgetSpentOnce()
        {
            if (_budgetNoted || !Diagnostics.TikWireTrace.Enabled)
                return;
            _budgetNoted = true;
            Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                "RETRANSMIT BUDGET SPENT end=" + _unacked[0].End + " highestAck=" + _highestAck
                + " queued=" + _unacked.Count + TraceTag);
        }

        /// <summary>
        /// <c>true</c> once an unacknowledged DATA packet has been retransmitted to exhaustion without the
        /// router ever taking it. The MAC layer acknowledges the byte stream, so this is the one signal
        /// that says the router did <em>not</em> take our bytes — as opposed to taking them and being slow
        /// to answer. That distinction is what makes a retry safe: an unacknowledged command cannot have
        /// reached the console, so it cannot have half-executed.
        /// </summary>
        protected bool LastSendAbandoned
        {
            get
            {
                lock (SendGate)
                    return _unacked.Count > 0 && _haveAck && _retransmits >= MaxRetransmits;
            }
        }

        /// <summary>
        /// <c>true</c> while the head of the unacknowledged queue has already been retransmitted at least
        /// once without being taken — i.e. the stream has been blocked for at least
        /// <see cref="MinRetransmitIntervalMs"/>. The signal a caller needs to stop <em>adding</em> to a
        /// queue that cannot drain, and the earlier, softer sibling of <see cref="LastSendAbandoned"/>
        /// (which only becomes true once the whole budget is spent).
        /// </summary>
        /// <remarks>
        /// This layer has retransmission but no send window: nothing here stops a caller from queueing more
        /// DATA behind a packet the router is not acknowledging. Because the ACK is cumulative the router
        /// cannot take any of it either, so every packet added past the hole is bytes on the wire that
        /// provably cannot be processed — a WinBox-CLI-MAC terminal piled up ~2.4 KB in 24 packets that way
        /// before the retransmit budget ran out. One retransmission rather than none is deliberate:
        /// a packet still in normal flight is acknowledged in milliseconds, so an ordinary send must never
        /// trip this.
        /// </remarks>
        protected bool LastSendStalled
        {
            get
            {
                lock (SendGate)
                    return _unacked.Count > 0 && _haveAck && _retransmits > 0;
            }
        }

        /// <summary>
        /// The one NIC used for the whole MAC-layer exchange: its MAC goes in the packet header, its
        /// address is what the socket binds to, and its subnet broadcast is where SESSIONSTART is sent.
        /// Resolving all three together is the point — see the bind in <see cref="BaseConnect"/>.
        /// Every field is <c>null</c> when no live NIC sits in the router's subnet (router behind a
        /// gateway), and the caller then falls back to the individual lookups plus an unbound socket.
        /// </summary>
        private struct LocalNic
        {
            public byte[]? Mac;
            public IPAddress? LocalIp;
            public IPAddress? Broadcast;
            // The OS's name for the interface, for messages. Not an address: on a multi-homed client it
            // is the one thing that says which adapter the frames left by, and it survives the masking
            // exception messages apply to endpoints.
            public string? Name;
        }

        private static string DescribeNic(NetworkInterface ni)
            => string.IsNullOrEmpty(ni.Description) || ni.Description == ni.Name
                ? "'" + ni.Name + "'"
                : "'" + ni.Name + "' (" + ni.Description + ")";

        private static LocalNic SelectLocalNic(string host)
        {
            if (!IPAddress.TryParse(host, out var target)) return new LocalNic();

            var found = TikLocalNics.FindFor(target);
            if (found == null) return new LocalNic();

            return new LocalNic
            {
                Mac       = found.Mac,
                LocalIp   = found.Address.Address,
                Broadcast = BroadcastFor(target, found.Address),
                Name      = DescribeNic(found.Interface),
            };
        }

        // Derives subnet broadcast for the subnet containing host. A host name that is not an IP literal has no
        // subnet to derive one from, and gets the limited broadcast, as a session with no host does.
        private static IPAddress GetBroadcastAddress(string host)
            => IPAddress.TryParse(host, out var target)
                ? BroadcastFor(target, TikLocalNics.FindFor(target)?.Address)
                : IPAddress.Broadcast;

        /// <summary>
        /// The broadcast of <paramref name="target"/>'s subnet as <paramref name="address"/> (a local address in it)
        /// describes it, or the target's /24 broadcast when no local address holds the target.
        /// </summary>
        internal static IPAddress BroadcastFor(IPAddress target, UnicastIPAddressInformation? address)
        {
            if (address != null)
                return TikLocalNics.SubnetBroadcast(target, address.IPv4Mask) ?? IPAddress.Broadcast;

            // Fallback: /24 broadcast
            var x = target.GetAddressBytes();
            return new IPAddress(new byte[] { x[0], x[1], x[2], 255 });
        }

        // ── EC-SRP5 authentication ───────────────────────────────────────────────

        /// <summary>
        /// Performs MAC-Telnet's EC-SRP5 authentication over control packets (<c>CtrlPassSalt</c> /
        /// <c>CtrlPassword</c>, then <c>CtrlEndAuth</c>), synchronously. Used by <c>MacTelnetUdpClient</c> and by the
        /// integration suite's reference client <c>WinboxMacClient</c>; the WinBox-over-MAC carrier
        /// (<c>WinboxMacM2Session</c>) runs the WinBox handshake instead.
        /// </summary>
        /// <returns>
        /// The proof, whose secret derives the stream keys (<see cref="WinboxStreamKeys.Derive"/>). MAC-Telnet's
        /// terminal is not encrypted and has no use for them; the reference client derives them from this.
        /// </returns>
        protected EcSrp5Proof Authenticate(string user, string pass)
        {
            var client = new EcSrp5Client(user, EcSrp5PrivateKeyOverride);

            StartSession();

            Send(PktData,
                BuildCtrl(CtrlBeginAuth, new byte[0])
                .Concat(BuildCtrl(CtrlPassSalt, client.Hello)).ToArray());

            byte[]? challenge = null;
            var seen = new HashSet<byte>();
            RecvUntilDuringLogin(10000, seen, (type, payload, counter) =>
            {
                if (!TryAcceptData(type, payload, counter)) return false;
                foreach (var (ct, cd) in ParseCtrl(payload))
                {
                    if (ct == CtrlPassSalt && cd.Length == EcSrp5Client.ChallengeLength)
                    {
                        challenge = cd;
                        return true;
                    }
                    if (ct == CtrlPassSalt && cd.Length == 16)
                        throw new NotSupportedException("Legacy MD5 auth not supported for MAC layer");
                }
                return false;
            });
            if (challenge == null) throw new InvalidOperationException("No server PASSSALT received (auth failed)");

            return FinishAuth(user, pass, client, challenge);
        }

        /// <summary>
        /// Test seam for the EC-SRP5 known-answer vectors: a fixed 32-byte client private key. Null — always,
        /// outside the unit tests — draws a random one per handshake.
        /// </summary>
        internal byte[]? EcSrp5PrivateKeyOverride { get; set; }

        // Shared EC-SRP5 completion: compute shared secret, send CtrlPassword, wait for END_AUTH.
        private EcSrp5Proof FinishAuth(string user, string pass, EcSrp5Client client, byte[] challenge)
        {
            // The validator is built from the account name alone (EcSrp5.AccountName), as on the WinBox carriers: RouterOS
            // leaves login options out of it, and refuses a validator over 'admin+t' as a wrong password (measured on
            // 7.25, 7.21.5 and 6.49.21, findings-mactelnet.md §4).
            EcSrp5Proof proof = client.Answer(challenge, pass, EcSrp5.AccountName(user));

            // The terminal's user name carries the console flags every PTY login uses (+c: no colour), merged into the
            // options group a caller wrote rather than added as a second one, which RouterOS ignores
            // (RouterOsCliLogin.WithTerminalLoginFlags). Without them RouterOS 6 colours its per-character repaint
            // of the typed line: ~65 KB of echo for one 180-character window command, a volume under which the
            // router's MAC-Telnet server retransmits packets we had acknowledged and then drops its own output —
            // 21 of 425 reads of a one-session entity sweep stalled for 30 s at 19 KB. With +c: none (6.49.13).
            Send(PktData,
                BuildCtrl(CtrlPassword,     proof.ClientConfirmation)
                .Concat(BuildCtrl(CtrlUsername,    Encoding.UTF8.GetBytes(tik4net.Cli.RouterOsCliLogin.WithTerminalLoginFlags(user))))
                .Concat(BuildCtrl(CtrlTermType,   Encoding.ASCII.GetBytes("vt102")))
                .Concat(BuildCtrl(CtrlTermWidth,  BitConverter.GetBytes((ushort)80)))
                .Concat(BuildCtrl(CtrlTermHeight, BitConverter.GetBytes((ushort)25)))
                .ToArray());

            RecvUntil(10000, (type, payload, counter) =>
            {
                if (!TryAcceptData(type, payload, counter)) return false;
                foreach (var (ctype, _) in ParseCtrl(payload))
                    if (ctype == CtrlEndAuth) return true;
                return false;
            });
            return proof;
        }

        /// <summary>
        /// The budget a subclass gives <see cref="StartSession"/>: its own connect timeout, floored at the
        /// old fixed 2 s so a caller who asked for a very short one does not get a worse session-start than
        /// before. Set by the login path before it starts the session.
        /// </summary>
        protected int SessionStartBudgetMs { get; set; } = DefaultSessionStartMs;

        private const int DefaultSessionStartMs = 2000;

        /// <summary>
        /// Opens the session on the router: sends SESSIONSTART and waits for the router to acknowledge it,
        /// resending on silence. Returns once acknowledged, or when the budget runs out — the caller
        /// proceeds either way, because authentication will fail on its own deadline anyway and a second
        /// error here would only hide the first.
        /// </summary>
        /// <param name="timeoutMs">
        /// How long to keep trying. Zero, the normal case, means <see cref="SessionStartBudgetMs"/> — the
        /// connection's own connect timeout.
        /// </param>
        /// <remarks>
        /// SESSIONSTART is the one packet this layer cannot resend through <see cref="RetransmitIfUnacked"/>:
        /// it is not DATA, so it never enters the unacknowledged queue — and that queue is inert until the
        /// first ACK arrives (<c>_haveAck</c>), which is the very thing SESSIONSTART is waiting for. It is
        /// also the one packet that is <em>always</em> sent to broadcast, whatever the session has since
        /// learned about where the router lives. Without the retry a single lost SESSIONSTART costs the full
        /// authentication timeout, and a blind wait (80 ms) before the auth request sends it into a session the
        /// router may never have created.
        /// <para>
        /// Measured on 7.23.2 across five traced suite runs: 76 of 76 SESSIONSTARTs were acknowledged, all
        /// of them within 80 ms — so on a healthy link this waits less than a blind sleep would, not more.
        /// </para>
        /// <para>
        /// Each SESSIONSTART carries a <b>session key of its own</b>, and whichever one the router acknowledges is the
        /// session; the others are ended. RouterOS starts a session for every SESSIONSTART it reads, the same key or
        /// not: a busy router that took longer than <see cref="SessionStartRetryMs"/> read two with one key, sent two
        /// different login challenges, checked the proof against the later one and refused a correct password
        /// (Docs/findings-mactelnet.md §9.1).
        /// </para>
        /// <para>
        /// It is also where a MAC-only session works out which local NIC to use: with nothing naming one,
        /// every candidate is asked at once and the one the router answers is adopted — see
        /// <see cref="ProbeCandidatesInParallel"/>.
        /// </para>
        /// </remarks>
        protected void StartSession(int timeoutMs = 0)
        {
            // Spend the CONNECT budget here rather than a fixed 2 s. What the fixed budget did, measured
            // inside a full suite run: RouterOS went quiet for about four seconds — it had just been given
            // three deliberately wrong logins by the preceding test, on top of a run's worth of accumulated
            // load — so SESSIONSTART went unacknowledged, and the code below proceeded to AUTHENTICATE into
            // a session the router had never created. That burned the 10 s auth deadline and then reported
            // a login failure, which is both slower and a worse description of what happened than simply
            // waiting a little longer for the session to start. The caller asked for a connect timeout;
            // this is what it is for.
            if (timeoutMs <= 0)
                timeoutMs = Math.Max(SessionStartBudgetMs, DefaultSessionStartMs);

            // A MAC-only session does not know which NIC the router is on. Every candidate is asked at
            // once and the one the router answers is adopted — see ProbeCandidatesInParallel for why this
            // is not a sequence of tries. On failure it falls through to the ordinary loop below, which
            // keeps the currently bound NIC: the probe may have been unlucky, and the loop's own retries
            // are still worth spending before authentication is attempted.
            if (IsMacOnly && _candidates.Length > 1 && ProbeCandidatesInParallel(timeoutMs))
                return;

            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            var resendAt = DateTime.UtcNow;

            while (DateTime.UtcNow < deadline)
            {
                if (DateTime.UtcNow >= resendAt)
                {
                    SendSessionStart();
                    resendAt = DateTime.UtcNow.AddMilliseconds(SessionStartRetryMs);
                }

                bool acked = false;
                while (Udp.Available > 0 && !acked && !SessionStartRefused)
                    acked = ReceiveOne((type, payload, counter) =>
                    {
                        // The router ending the session it was just asked to start refuses it, and says so at once for
                        // every resend: waiting on would spend the whole budget on an answer already given.
                        if (type == PktEnd) { SessionStartRefused = true; return false; }
                        if (type != PktAck) return false;
                        NoteAck(counter);
                        return true;
                    });
                if (acked)
                {
                    EndOtherStarts();
                    return;
                }
                if (SessionStartRefused)
                {
                    if (Diagnostics.TikWireTrace.Enabled)
                        Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                            "SESSIONSTART REFUSED (the router answered it with END)" + TraceTag);
                    return;
                }

                Thread.Sleep(5);
            }

            // Still unacknowledged after the whole connect budget. The caller proceeds — authentication
            // fails on its own deadline and a second error here would only hide the first — but the trace
            // has to carry it, because from the exception alone a router that never opened the session is
            // indistinguishable from one that rejected the credentials.
            if (Diagnostics.TikWireTrace.Enabled)
                Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                    "SESSIONSTART UNACKED after " + timeoutMs + " ms"
                    + (IsMacOnly ? " (" + _candidates.Length + " NIC(s) probed, none answered)" : "") + TraceTag);
        }

        private const int SessionStartRetryMs = 300;

        // The keys of the SESSIONSTARTs sent while none is acknowledged yet; empty once one is. Guarded by SendGate.
        private readonly List<ushort> _startKeys = new List<ushort>();

        private void SendSessionStart()
        {
            lock (SendGate)
            {
                if (_startKeys.Count > 0)
                    _sessionKey = NewSessionKey(_startKeys);
                _startKeys.Add(_sessionKey);
                Send(PktSessionStart, null);
            }
        }

        // While the session is starting, a reply to any of its SESSIONSTARTs makes that one the session.
        private bool TakeStartedKey(ushort key)
        {
            lock (SendGate)
            {
                if (_ended || !_startKeys.Contains(key)) return false;
                _sessionKey = key;
                return true;
            }
        }

        // Ends the sessions the router starts for the SESSIONSTARTs that did not become this one.
        private void EndOtherStarts()
        {
            lock (SendGate)
            {
                foreach (ushort key in _startKeys)
                {
                    if (key == _sessionKey) continue;
                    byte[] pkt = MacLayerPacket.Build(PktEnd, LocalMac, RouterMac, key, _clientType, 0);
                    Udp.Send(pkt, pkt.Length, RouterEp);
                    if (Diagnostics.TikWireTrace.Enabled)
                        Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Send,
                            "type=0xff of an unused start key=" + key.ToString("x4", CultureInfo.InvariantCulture));
                }
                _startKeys.Clear();
            }
        }

        /// <summary>
        /// The router answered SESSIONSTART with END: it refused the session. <see cref="StartSession"/> returns at once
        /// then, and the caller says what the refusal means for its protocol — over MAC-WinBox it is the router's limit
        /// of WinBox sessions (Docs/findings-mactelnet.md §9.1).
        /// </summary>
        protected bool SessionStartRefused { get; private set; }

        // ── Send / Receive ───────────────────────────────────────────────────────

        /// <summary>
        /// Where everything except SESSIONSTART is sent: the router's own address once its first reply has
        /// told us what it is, and subnet broadcast until then — or forever, when the router has no IP.
        /// </summary>
        protected IPEndPoint Dst => _routerUnicastEp ?? RouterEp;

        /// <summary>
        /// Latches onto the address the router answers from, so the rest of the session is unicast rather
        /// than broadcast. Called for every received packet; only the first one that carries a usable
        /// address does anything.
        /// </summary>
        /// <remarks>
        /// <b>Measured on RouterOS 7.23.2, this never fires:</b> the mac-server answers from
        /// <c>0.0.0.0:20561</c> even on a router that has an IP address, so there is never an address to
        /// latch onto and a session that was not given a host broadcasts for its whole life — which is
        /// correct, and is what the reference implementation ends up doing too. It is kept because the
        /// protocol prescribes the latch and a router that does reveal its address costs nothing to
        /// honour; it is not a path to rely on. A host-addressed session does not depend on it at all —
        /// <c>BindToCandidate</c> seeds the address from the host directly.
        /// </remarks>
        private void LatchRouterUnicast(IPEndPoint from)
        {
            if (_routerUnicastEp != null) return;
            if (from == null || from.Address == null) return;
            if (from.Address.Equals(IPAddress.Any) || from.Address.Equals(IPAddress.Broadcast)) return;

            _routerUnicastEp = new IPEndPoint(from.Address, MacLayerPacket.Port);
            if (Diagnostics.TikWireTrace.Enabled)
                Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                    "UNICAST LATCH " + _routerUnicastEp + TraceTag);
        }


        /// <summary>Sends one packet, taking <see cref="SendGate"/> first.</summary>
        /// <param name="type">One of the <c>PKT_*</c> constants.</param>
        /// <param name="payload">Payload bytes, or null for a type that carries none. For
        /// <see cref="PktData"/> this advances <see cref="_outCounter"/>, and the packet is retained for
        /// possible retransmission until the router acknowledges past it.</param>
        protected void Send(byte type, byte[]? payload)
        {
            lock (SendGate)
            {
                // Once the session's END is out, nothing else is. A cancelled open ends the session from the
                // cancelling thread (Dispose) while the open's own thread may still be resending SESSIONSTART or
                // sending the handshake: a START that left after the END would start a new session on the router,
                // under the same key, that nothing ends — the router holds it until its own timeout.
                if (_ended)
                {
                    if (type == PktEnd) return;
                    throw new ObjectDisposedException(GetType().Name, "The MAC-layer session has ended.");
                }
                if (type == PktEnd)
                {
                    _ended = true;
                    EndOtherStarts();
                }
                if (type == PktData && payload != null && payload.Length > MaxDataPayload)
                {
                    // DATA is a byte stream, so where it is cut means nothing to the receiver; every piece has the
                    // counter it continues at and its own place in the retransmission queue.
                    for (int offset = 0; offset < payload.Length; offset += MaxDataPayload)
                    {
                        var piece = new byte[Math.Min(MaxDataPayload, payload.Length - offset)];
                        Buffer.BlockCopy(payload, offset, piece, 0, piece.Length);
                        SendCore(type, piece);
                    }
                }
                else
                    SendCore(type, payload);
            }
        }

        // The payload of one DATA packet, so that with the 22-byte header and IP/UDP it fits a 1500-byte frame. RouterOS does
        // not take a fragmented datagram: it never acknowledges it, and the session dies on the resends.
        private const int MaxDataPayload = 1400;

        private bool _ended;   // guarded by SendGate

        private void SendCore(byte type, byte[]? payload)
        {
            uint counter = (type == PktData) ? _outCounter : 0u;
            byte[] pkt = MacLayerPacket.Build(type, LocalMac, RouterMac, _sessionKey, _clientType, counter, payload);
            Udp.Send(pkt, pkt.Length, (type == PktSessionStart) ? RouterEp : Dst);

            // The counter belongs in the note: it is the stream offset this packet claims, and the
            // router's ACK counter is what it must be compared against. Without it the trace cannot
            // answer "did the router acknowledge everything we sent".
            if (Diagnostics.TikWireTrace.Enabled)
                Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Send,
                    payload, 0, payload?.Length ?? 0,
                    "type=0x" + type.ToString("x2", CultureInfo.InvariantCulture) + " counter=" + counter + TraceTag);

            if (type == PktData && payload != null && payload.Length > 0)
            {
                _outCounter += (uint)payload.Length;
                // Hold it for retransmission until the router's ACK reaches past it. Appended, not
                // replaced, so a concurrent sender cannot drop someone else's still-unacked packet.
                if (_unacked.Count == 0)
                    _retransmits = 0;   // fresh head; earlier entries keep the budget already spent on them
                if (_unacked.Count < MaxUnackedTracked)
                    _unacked.Add(new Unacked
                    {
                        Packet  = pkt,
                        End     = counter + (uint)payload.Length,
                        SentUtc = DateTime.UtcNow,
                    });
            }
        }

        /// <summary>Acknowledges received payload, taking <see cref="SendGate"/> first.</summary>
        /// <param name="ackCounter">The stream offset past the data being acknowledged — the received
        /// packet's counter <b>plus its payload length</b>, not the counter alone.</param>
        protected void SendAck(uint ackCounter) => SendControl(PktAck, ackCounter);

        /// <summary>Answers a router <see cref="PktPing"/>, taking <see cref="SendGate"/> first.</summary>
        /// <param name="counter">The counter from the ping, echoed back unchanged.</param>
        protected void SendPong(uint counter) => SendControl(PktPong, counter);

        // A header-only packet whose counter is the caller's (an ACK's offset, a PONG's echo) rather than the
        // outbound stream's, sent to the router under SendGate.
        private void SendControl(byte type, uint counter)
        {
            lock (SendGate)
            {
                byte[] pkt = MacLayerPacket.Build(type, LocalMac, RouterMac, _sessionKey, _clientType, counter);
                Udp.Send(pkt, pkt.Length, Dst);

                // Traced because a regressing ACK cannot be seen from the receive side alone - the router's
                // reaction (a retransmit burst) reads as router misbehaviour until you can see what we told
                // it.
                if (type == PktAck && Diagnostics.TikWireTrace.Enabled)
                    Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Send,
                        "type=0x02 ack=" + counter + TraceTag);
            }
        }

        /// <summary>
        /// Receives packets in a polling loop (synchronous), calling <paramref name="handler"/>
        /// until it returns <c>true</c>. Throws <see cref="TimeoutException"/> if not satisfied
        /// within <paramref name="timeoutMs"/> milliseconds.
        /// </summary>
        protected void RecvUntil(int timeoutMs, Func<byte, byte[], uint, bool> handler)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (Udp.Available > 0)
                {
                    if (ReceiveOne(handler)) return;
                }
                else
                {
                    RetransmitIfUnacked();   // self-rate-limited; safe at this 20 ms cadence
                    // Sleeping rather than waiting on the socket costs up to 20 ms per received frame,
                    // which is a real drag on terminal traffic — but replacing it with
                    // Socket.Poll(20 ms, SelectRead) only recovered ~15% of a WinboxCliMac run, so the
                    // bulk of the cost is elsewhere. Measured while diagnosing the WinBox handshake failures;
                    // left alone deliberately.
                    Thread.Sleep(20);
                }
            }
            throw new TimeoutException("Timed out waiting for expected MAC-layer packet");
        }

        /// <summary>
        /// <see cref="RecvUntil"/> for a step of the LOGIN handshake: a timeout becomes a
        /// <see cref="TikConnectionLoginNoAnswerException"/> describing what the session had done, but only
        /// once the router has acknowledged the session — before that the silence is about reachability and
        /// the bare timeout is the truer answer.
        /// </summary>
        /// <remarks>
        /// "Timed out waiting for expected MAC-layer packet" cannot tell a router that never took our bytes
        /// from one that took them and said nothing, and those are different faults: the first is a lost
        /// datagram (which this layer resends up to <see cref="MaxRetransmits"/> times), the second is the
        /// router declining to finish a handshake it opened, which clears on a fresh attempt. Seen live: an
        /// otherwise green suite run failing once on <c>MacTransportsWillConnectWithoutAnyHostAddress</c>
        /// with nothing in the message to say which.
        /// </remarks>
        private void RecvUntilDuringLogin(int timeoutMs, HashSet<byte> seen,
            Func<byte, byte[], uint, bool> handler)
        {
            try
            {
                RecvUntil(timeoutMs, (type, payload, counter) =>
                {
                    seen.Add(type);
                    return handler(type, payload, counter);
                });
            }
            catch (TimeoutException ex)
            {
                bool sessionOpen;
                string state;
                lock (SendGate)
                {
                    sessionOpen = _haveAck;
                    state = "waited " + timeoutMs + " ms; session "
                          + (_haveAck ? "acknowledged up to " + _highestAck : "never acknowledged")
                          + "; " + _unacked.Count + " packet(s) still unacknowledged after "
                          + _retransmits + " resend(s); packet types seen: "
                          + (seen.Count == 0 ? "none" : string.Join(",", seen.Select(t => "0x" + t.ToString("X2", CultureInfo.InvariantCulture))))
                          + "; " + DescribeRoute();
                }
                // Still a TimeoutException before the router acknowledged the session: callers
                // (WinboxMacM2Session) decide on the type. Only the message gains the route.
                if (!sessionOpen) throw new TimeoutException(ex.Message + " (" + state + ")", ex);
                throw new TikConnectionLoginNoAnswerException("MAC-Telnet", state, ex);
            }
        }

        /// <summary>
        /// Processes every datagram <em>already</em> in the socket buffer and returns whether
        /// <paramref name="handler"/> was satisfied by one of them. Never waits and never sleeps: an empty
        /// socket is an immediate <c>false</c>, not a timeout.
        /// </summary>
        /// <remarks>
        /// The polling counterpart of <see cref="RecvUntil"/>, for a caller that wants to know whether
        /// anything useful has arrived rather than to wait for it. The distinction matters because most of
        /// what arrives on this socket is control traffic — ACK, PING and the router's retransmits — which
        /// <see cref="RecvUntil"/> handles and then keeps waiting on, correctly for a caller that is
        /// waiting, but at the cost of the caller's whole timeout for one that is polling.
        /// <para>Control handling is identical either way: the handler sees the same packets, so ACKs are
        /// noted, PINGs are ponged and duplicates re-ACKed regardless of which loop consumed them.</para>
        /// </remarks>
        protected bool RecvAvailable(Func<byte, byte[], uint, bool> handler)
        {
            while (_udp != null && Udp.Available > 0)
                if (ReceiveOne(handler)) return true;

            // An empty socket is exactly the "my command never landed" moment, and it means the same thing
            // whether the caller is waiting or polling — so the poll drives retransmission too. Without
            // this, moving a read loop from RecvUntil to RecvAvailable silently takes the only recovery
            // from a lost outbound datagram away from it: the caller then sits out its whole deadline and
            // reports "nothing was received", which is precisely the shape of a wedge that is not one.
            // Self-rate-limited (MinRetransmitIntervalMs), so a fast poll cannot flood the router.
            RetransmitIfUnacked();
            return false;
        }

        /// <summary>
        /// Receives one datagram (the caller has established there is one), parses it, traces it and hands
        /// it to <paramref name="handler"/>. Returns the handler's verdict; malformed packets, another session's and our own
        /// broadcast echo are <c>false</c>.
        /// </summary>
        private bool ReceiveOne(Func<byte, byte[], uint, bool> handler)
            => ReadDatagram(out var r) && handler(r.Type, r.Payload, r.Counter);

        /// <summary>
        /// Waits up to <paramref name="timeoutMs"/> (<c>SO_RCVTIMEO</c>) for one datagram, then parses, traces and
        /// returns it as <see cref="ReceiveOne"/> does. False for a malformed packet, our own echo or another session's; a timeout
        /// surfaces as the socket's <see cref="SocketException"/>, as from <see cref="UdpClient.Receive"/> itself.
        /// </summary>
        /// <remarks>For a caller that owns a blocking read loop (MAC-Telnet's pump and login loops).</remarks>
        protected bool TryReceive(int timeoutMs, out byte type, out uint counter, out byte[] payload)
        {
            bool ok = ReadDatagram(out var r, timeoutMs);
            type = r.Type;
            counter = r.Counter;
            payload = r.Payload ?? new byte[0];
            return ok;
        }

        /// <summary>
        /// Receives one datagram, waiting up to <paramref name="timeoutMs"/> for it; a timeout is a
        /// <see cref="SocketException"/> with <see cref="SocketError.TimedOut"/>, as from a receive under <c>SO_RCVTIMEO</c>.
        /// </summary>
        /// <remarks>
        /// Waits with <see cref="Socket.Poll(int, SelectMode)"/> and receives only once a datagram is there, never under a receive
        /// timeout: on Windows a UDP receive that times out loses a datagram that arrives as it does (measured on
        /// loopback: 328 of 3000 on .NET 8 and 402 of 3000 on .NET Framework against a 5 ms <c>ReceiveTimeout</c>, none
        /// with a poll). The router resends DATA we have not acknowledged, so a lost one cost a resend interval; a lost
        /// ACK or PktEnd cost more. The unit test <c>MacLayerReceiveTests</c> holds it.
        /// <para>The receive timeout stays set as a bound, for a poll that reports readable without a datagram.</para>
        /// </remarks>
        internal static byte[] ReceiveWithin(UdpClient udp, int timeoutMs, ref IPEndPoint ep)
        {
            udp.Client.ReceiveTimeout = timeoutMs;
            if (!udp.Client.Poll(checked(timeoutMs * 1000), SelectMode.SelectRead))
                throw new SocketException((int)SocketError.TimedOut);
            return udp.Receive(ref ep);
        }

        // Reads one datagram (waiting up to timeoutMs, or not at all when one is known to be there): parsed, our own echo
        // dropped, the router's unicast address latched, traced. False for a malformed packet, our own echo and another
        // session's packet.
        private bool ReadDatagram(out MacLayerReply reply, int timeoutMs = 0)
        {
            IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
            byte[] pkt = timeoutMs > 0 ? ReceiveWithin(Udp, timeoutMs, ref ep) : Udp.Receive(ref ep);
            if (!MacLayerPacket.TryParseReply(pkt, out reply)) return false;
            byte type = reply.Type;
            uint counter = reply.Counter;
            byte[] payload = reply.Payload, srcMac = reply.SrcMac;
            if (srcMac.SequenceEqual(LocalMac)) return false;  // skip own echo

            // Another session's packet: another MikroTik's on the segment, or a session that held this ephemeral port
            // before. Taking it appended its data to ours, acknowledged it in our stream, and let its PktEnd end this
            // session. The router puts our key in every packet of the session, as in the open race.
            if (reply.SessionKey != _sessionKey && !TakeStartedKey(reply.SessionKey))
            {
                if (Diagnostics.TikWireTrace.Enabled)
                    Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Note,
                        "dropped type=0x" + reply.Type.ToString("x2", CultureInfo.InvariantCulture) + " of another session key="
                        + reply.SessionKey.ToString("x4", CultureInfo.InvariantCulture) + " from=" + ep + TraceTag);
                return false;
            }

            // Latch only on OUR router's own packets. The socket is bound for broadcast, so on a segment
            // with several MikroTiks it can see somebody else's session traffic; that must not become the
            // address we send the rest of this session to. Which packets are accepted is decided by the session key
            // above, not by the source MAC.
            if (srcMac.SequenceEqual(RouterMac))
                LatchRouterUnicast(ep);

            // Counterpart of the Send emit above. Without it the trace shows only our half of
            // the conversation, so an exchange that goes wrong (a missing reply, a packet type
            // arriving where another was expected) is indistinguishable from one that never
            // happened — which is precisely what made the WinBox handshake failures
            // undiagnosable.
            if (Diagnostics.TikWireTrace.Enabled)
                Diagnostics.TikWireTrace.Emit(WireTraceChannel, Diagnostics.TikWireDir.Recv,
                    payload, 0, payload.Length,
                    "type=0x" + type.ToString("x2", CultureInfo.InvariantCulture) + " counter=" + counter
                    + " from=" + ep + " srcMac=" + TikMacText.Format(srcMac) + TraceTag);
            return true;
        }

        // ── Control packet helpers ───────────────────────────────────────────────

        /// <summary>
        /// Frames one control packet: the magic <c>56 34 12 FF</c>, the control type, a 32-bit big-endian
        /// length, then the data.
        /// </summary>
        /// <param name="ctrlType">One of the <c>CTRL_*</c> constants.</param>
        /// <param name="data">The control packet's payload; may be empty.</param>
        /// <returns>The framed packet, to be sent as a <see cref="PktData"/> payload.</returns>
        protected static byte[] BuildCtrl(byte ctrlType, byte[] data)
        {
            uint len = (uint)(data?.Length ?? 0);
            byte[] pkt = new byte[9 + len];
            pkt[0] = 0x56; pkt[1] = 0x34; pkt[2] = 0x12; pkt[3] = 0xFF;
            pkt[4] = ctrlType;
            pkt[5] = (byte)(len >> 24); pkt[6] = (byte)(len >> 16);
            pkt[7] = (byte)(len >>  8); pkt[8] = (byte)(len & 0xFF);
            if (data != null && data.Length > 0) Buffer.BlockCopy(data, 0, pkt, 9, data.Length);
            return pkt;
        }

        /// <summary>
        /// Reads back every control packet in a DATA payload — several can be concatenated into one.
        /// </summary>
        /// <param name="payload">The DATA payload to walk.</param>
        /// <returns>
        /// One entry per control packet, in wire order; empty when <paramref name="payload"/> does not begin
        /// with the control magic. A declared length running past the end of the buffer yields an empty data
        /// array for that entry rather than throwing, because the input is whatever actually arrived.
        /// </returns>
        protected static (byte ctrlType, byte[] data)[] ParseCtrl(byte[] payload)
        {
            if (payload == null || payload.Length < 9 ||
                payload[0] != 0x56 || payload[1] != 0x34 ||
                payload[2] != 0x12 || payload[3] != 0xFF)
                return new (byte, byte[])[0];
            var result = new List<(byte, byte[])>();
            int pos = 0;
            while (pos + 9 <= payload.Length && payload[pos] == 0x56)
            {
                byte ct  = payload[pos + 4];
                uint len = ((uint)payload[pos+5] << 24) | ((uint)payload[pos+6] << 16) |
                           ((uint)payload[pos+7] <<  8) |  payload[pos+8];
                pos += 9;
                byte[] d = (len > 0 && pos + (int)len <= payload.Length)
                           ? payload.Skip(pos).Take((int)len).ToArray() : new byte[0];
                result.Add((ct, d));
                pos += (int)len;
            }
            return result.ToArray();
        }

        /// <summary>True when <paramref name="payload"/> opens with the control magic <c>56 34 12 FF</c> —
        /// i.e. carries handshake control packets rather than session data.</summary>
        protected static bool IsControlPacket(byte[] payload)
            => payload != null && payload.Length >= 4
            && payload[0] == 0x56 && payload[1] == 0x34
            && payload[2] == 0x12 && payload[3] == 0xFF;

        // ── Network helpers ──────────────────────────────────────────────────────

        private static byte[] GetLocalMac(string? host)
        {
            // Prefer NIC on same subnet as the router (avoids Hyper-V/VPN virtual adapters).
            if (!string.IsNullOrEmpty(host) && IPAddress.TryParse(host, out var target)
                && TikLocalNics.FindFor(target) is TikLocalNic found)
                return found.Mac;

            // Fallback: first active non-loopback non-tunnel NIC.
            foreach (var ni in TikLocalNics.Eligible())
            {
                byte[]? mac = TikLocalNics.MacOf(ni);
                if (mac != null) return mac;
            }

            byte[] rand = new byte[6];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(rand);
            rand[0] = (byte)((rand[0] & 0xFE) | 0x02);
            return rand;
        }

        private byte[] GetRouterMacAddress(string? host)
        {
            // RouterMacOverride is a MAC string "AA:BB:CC:DD:EE:FF" — parse directly (no MNDP).
            if (!string.IsNullOrEmpty(RouterMacOverride))
            {
                // netstandard2.0's string.IsNullOrEmpty isn't annotated NotNullWhen, so the compiler can't narrow.
                if (TikMacText.TryParse(RouterMacOverride!, out byte[]? parsed))
                    return parsed!;

                throw new InvalidOperationException(
                    $"Router MAC address '{RouterMacOverride}' is not a MAC address. " +
                    "The expected form is \"AA:BB:CC:DD:EE:FF\".");
            }

            // Without a MAC there has to be a host to look one up BY: MNDP is asked which of the routers
            // announcing themselves has that IP. A MAC-only session has no such question to ask, and
            // falling back to "any MikroTik on the segment" would be a different router, not a default.
            if (string.IsNullOrEmpty(host))
                throw new InvalidOperationException(
                    "A MAC-layer connection opened without a host address must be told which router to "
                    + "talk to: set RouterMac, or create the setup with TikRouterAddress.FromMac(\"AA:BB:CC:DD:EE:FF\").");

            // MNDP discovery via the public core helper (waits up to 5 s). It answers in the same string
            // spelling as RouterMac, so the parse below is the one already used for the override above.
            string? found = MndpHelper.FindMacByHost(host!);
            if (found != null && TikMacText.TryParse(found, out byte[]? discovered))
                return discovered!;

            throw new InvalidOperationException(
                $"Cannot determine MAC address for router {host}. " +
                "Set MacTelnetConnection.RouterMac = \"AA:BB:CC:DD:EE:FF\", " +
                "or verify that MNDP (UDP 5678) is enabled on the router.");
        }

        // ── IDisposable ──────────────────────────────────────────────────────────

        /// <summary>
        /// Lets the subclass end its own protocol first (<c>OnDisposing</c> — normally a
        /// <see cref="PktEnd"/>), then closes the socket.
        /// </summary>
        public void Dispose()
        {
            OnDisposing();
            _udp?.Dispose();
        }

        /// <summary>
        /// Called before the socket is disposed. Subclasses that run a background thread over the socket
        /// stop it here, so it cannot race a disposed <see cref="_udp"/>.
        /// </summary>
        protected virtual void OnDisposing() { }
    }
}
