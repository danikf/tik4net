using System;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Cli;
using tik4net.Connection;

namespace tik4net.MacTelnet
{
    /// <summary>
    /// MAC-Telnet terminal client (UDP 20561, client_type=0x0015).
    /// After EC-SRP5 auth the DATA packets carry raw VT100 bytes (unencrypted).
    /// </summary>
    /// <remarks>
    /// A MAC-Telnet session is a <em>terminal</em>, not a request/reply channel: RouterOS writes to it on
    /// its own initiative (the shipped logging rules echo <c>critical</c> topics to the console, so an
    /// unrelated event anywhere on the router lands here), and it drops the session when that output is
    /// left unacknowledged. So the socket is serviced continuously by a background pump from login until
    /// close — see <see cref="StartPump"/> — and the console's reads consume what the pump has accumulated
    /// rather than receiving from the socket themselves.
    /// <para>The terminal the connection holds is <see cref="Terminal"/>, a <see cref="CliConsole"/> over this carrier
    /// (<see cref="ICliConsoleCarrier"/>): the client keeps the login, the pump, the datagram rules and the close.</para>
    /// </remarks>
    internal sealed class MacTelnetUdpClient : MacLayerTransport, ICliConsoleCarrier
    {
        private const ushort ClientType = 0x0015;
        // The transport's name in every message this client raises.
        private const string Transport   = "MAC-Telnet";
        private const int    SettleMs    = 150;
        // Poll interval for UdpClient.Receive timeout (ms) in the login-screen loop.
        private const int    PollMs      = 500;
        // How long the pump blocks on one receive. Short so that stopping it is prompt and so that an idle
        // session still gets its RetransmitIfUnacked tick; the cost when nothing arrives is one syscall.
        private const int    PumpPollMs  = 200;
        // How long a waiting reader blocks for the pump to signal new terminal text.
        private const int    ReadWaitMs  = 25;

        /// <inheritdoc/>
        protected override string WireTraceChannel => "mactelnet.udp";

        // Answers RouterOS VT100 cursor-probe negotiation (shared PTY logic). Without truthful
        // cursor replies RouterOS assumes a 1x1 terminal and emits no command output; the width the
        // shared state advertises is what keeps RouterOS from wrapping long ':put' as-value records
        // into the data (Vt100State.RouterOsWidth explains why it is a reachable column, not a huge one).
        private readonly Vt100State     _vt100 = Vt100State.ForRouterOs();
        private readonly Encoding       _encoding;
        // One per receive stream: a character split across two chunks is decoded whole (CliStreamDecoder).
        private readonly Cli.CliStreamDecoder _decoder;
        private readonly Func<int> _receiveTimeout;
        // Read at each use rather than taken once: ITikConnection.ReceiveTimeout may change on an open connection,
        // and the API and REST honour that per command.
        private int ReceiveTimeoutMs => _receiveTimeout();
        private readonly int            _loginTimeoutMs;
        // No VT100 reply is sent into a change-password prompt, on any read: the login's, its drain's, and the pump's,
        // where a caller's /password puts the prompt on screen mid-session. One guard for all, so it sees every line.
        private readonly CliPasswordPromptGuard _passwordPrompt = new CliPasswordPromptGuard();

        // ── Receive pump state ───────────────────────────────────────────────
        private readonly object                _rxLock   = new object();
        private readonly StringBuilder         _rx       = new StringBuilder();
        // Awaitable rather than a ManualResetEventSlim: this is what a command read spends its whole
        // duration waiting on, and blocking on it meant every read occupied a thread-pool thread for as long
        // as the router took to answer. See AsyncSignal.
        private readonly AsyncSignal           _rxSignal = new AsyncSignal();
        private readonly TikBackgroundLoop _pump = new TikBackgroundLoop();
        private volatile Exception? _pumpFault;
        // Whether the console stands at a shell prompt: set once the login reached it, cleared while a RoMON relay is
        // being entered. TryCloseSession types /quit only then.
        private volatile bool _atShell;

        /// <summary>Whether the console stands at a shell prompt (see <see cref="TryCloseSession"/>); settable for a test
        /// that starts from a logged-in terminal.</summary>
        internal bool AtShell { get => _atShell; set => _atShell = value; }

        // The router sent PktEnd: it has ended the session (see TryCloseSession).
        private volatile bool     _routerEnded;
        // _routerEnded as the console's last write found it: an end after that write is the answer's (PumpRead).
        private volatile bool     _endedAtWrite;
        // This client was disposed (the connection's Close): a read still waiting on _rxSignal must end now rather
        // than wait out ReceiveTimeout for data the stopped pump will never deliver.
        private volatile bool     _disposed;

        // The target's RoMON id once EnterRomonAsync has relayed this terminal; null for a direct session.
        private string? _romonTarget;

        // ── Why there is no keepalive here ────────────────────────────────────
        //
        // RouterOS logs a MAC-Telnet console out after roughly 30 s of idle - the router says so itself
        // ("user admin logged out from <mac> via mac-telnet, outcome=success", timestamped to the exact
        // moment the session stops answering). Four ways of holding it open were measured on 7.23.2 and
        // ALL FOUR made things worse, so do not re-derive them:
        //
        //   * an unsolicited ACK of our own                 - no effect, session still lost at 30 s
        //   * a client-initiated PING                       - never answered; the router pings us, not
        //                                                     the reverse, and the session still dies
        //   * an empty DATA packet                          - no effect
        //   * answering the router's own 10 s ACK probe,    - ACTIVELY HARMFUL: with the probe answered,
        //     and/or typing a periodic CR or NUL              a session that was serving a real command
        //                                                     every 10 s died after ~50 s (probe answer)
        //                                                     or inside the first 10 s (CR). Without
        //                                                     either, the same poll runs 12/12 clean over
        //                                                     120 s.
        //
        // So the pump deliberately only ACKs what the router SENDS and never speaks unprompted. A session
        // left idle past the router's window is gone, and that is the router's contract, not a defect we
        // can paper over from here - it has to be handled by reconnecting, not by inventing traffic.

        internal MacTelnetUdpClient(Encoding encoding, CliClientTimeouts timeouts, string? routerMac)
        {
            _encoding         = encoding ?? Encoding.UTF8;
            _decoder = new Cli.CliStreamDecoder(_encoding);
            _receiveTimeout = timeouts.ReceiveMs;
            _loginTimeoutMs   = TikTimeouts.HandshakeBoundMs(timeouts.ConnectMs, timeouts.ReceiveMs());
            // Opening the session is part of opening the connection, so it gets the connect budget.
            SessionStartBudgetMs = _loginTimeoutMs;
            RouterMacOverride = routerMac;
            Terminal = new CliConsole(this);
        }

        /// <summary>The console over this session: the terminal the connection holds.</summary>
        internal CliConsole Terminal { get; }

        // ── Login ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Opens the session: MAC-layer connect, EC-SRP5 authentication, the VT100 startup exchange, and
        /// then the pump that owns the socket from here on.
        /// </summary>
        /// <remarks>
        /// The one place on this transport that is a <c>Task.Run</c> façade, and deliberately so.
        /// Everything inside runs before the pump exists, so it is the only reader of the socket and
        /// reads it with <c>SO_RCVTIMEO</c> — mixing that with <c>ReceiveAsync</c> is what made the timeout
        /// be ignored on .NET Framework 4.8, and the EC-SRP5 handshake underneath is synchronous down
        /// through the crypto. Open is once per connection and is not the operation the
        /// <see cref="TikConnectionCapability.AsyncCommands"/> flag is about; the commands after it, which
        /// are, hold no thread at all.
        /// </remarks>
        internal Task LoginAsync(string host, string user, string pass, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                BaseConnect(host, ClientType);
                Authenticate(user, pass);       // EC-SRP5 auth (sync, in base class)
                WaitForPromptSync();
                _atShell = true;
                DrainSync(RouterOsCliLogin.PostLoginDrainMs);
                StartPump();                    // from here on nothing else may receive on this socket
            }, ct);
        }

        /// <summary>
        /// From the agent's shell, continues this terminal into a RoMON target through <c>/tool romon ssh</c>
        /// (<see cref="RouterOsCliLogin.RomonSshLoginAsync"/>). Every command after it runs on the target.
        /// </summary>
        /// <remarks>
        /// Runs after <see cref="LoginAsync"/>, so the pump already owns the socket: the dialogue is driven over
        /// what it accumulates, and each line sent first discards what came before it, as a command does.
        /// </remarks>
        /// <returns>The agent's own RoMON id.</returns>
        internal async Task<string> EnterRomonAsync(RomonRelayTarget target, CancellationToken ct)
        {
            // A relay that fails part-way is left by RomonSshLoginAsync itself, and the agent's '; /quit' ends the session.
            _atShell = false;
            string agentRomonId = await RouterOsCliLogin.RomonSshLoginAsync(
                target.RomonId, target.User, target.Password,
                useTerminalFlags: true,
                readUntil: RelayReadUntilAsync,
                sendLine: (line, c) => RelaySendAsync(_encoding.GetBytes(line + CliTerminalText.Enter), c),
                sendBytes: RelaySendAsync,
                ct: ct).ConfigureAwait(false);
            _atShell = true;   // the target's

            // The target repaints its prompt after the login just as a direct login does; let it land before
            // the first command resets the buffer.
            await Terminal.ReadUntilQuietAsync(RouterOsCliLogin.PostLoginDrainMs, requireData: false, ct).ConfigureAwait(false);
            _romonTarget = target.RomonId;
            return agentRomonId;
        }

        private Task RelaySendAsync(byte[] data, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ResetReadBuffer();
            SendTerminalBytes(data);
            return Task.CompletedTask;
        }

        // The relay's read primitive: until the predicate holds on the ANSI-stripped text, or the receive
        // deadline — then the text so far, which the relay reads as "never answered". A session the router has
        // stopped acknowledging is reported as such rather than waited out.
        private async Task<string> RelayReadUntilAsync(Func<string, bool> predicate, CancellationToken ct)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ReceiveTimeoutMs)
            {
                ct.ThrowIfCancellationRequested();
                ThrowIfPumpFaulted();
                _rxSignal.Reset();

                string stripped = Snapshot(out int length);
                if (predicate(stripped))
                    return stripped;
                if (length == 0 && LastSendAbandoned)
                    throw SessionClosed(null);

                await _rxSignal.WaitAsync(ReadWaitMs).ConfigureAwait(false);
            }
            return Snapshot(out _);
        }

        // ── Datagram loss ─────────────────────────────────────────────────────

        /// <summary>
        /// Refuses a response that arrived across a retransmission episode. The response itself looks
        /// perfect — it ends at a real prompt and its byte counter is unbroken — so the packet loss is the
        /// only evidence there is that RouterOS may have dropped part of its own output while recovering.
        /// See <see cref="TikConnectionResponseIncompleteException"/> for the measurement behind that.
        /// <para>Called by <see cref="MacTelnetConnection"/> for every command <b>except a counted read</b> (a
        /// print, or a <c>/console inspect</c>). Such a read carries the router's own count of its records and is
        /// checked against it exactly
        /// (<see cref="CliConnectionBase"/>), and this heuristic condemns complete answers now and then —
        /// measured, a 10-row slice tripped it while the paged read it belonged to returned every row.</para>
        /// </summary>
        internal void ThrowIfResponseLostDatagrams(string sentCommand, string response)
            => ThrowIfResponseLostDatagrams(DataHoles, sentCommand, response);

        /// <summary>
        /// The smallest answer, in characters, that <see cref="ThrowIfResponseLostDatagrams(int,string,string)"/>
        /// condemns. RouterOS drops part of its own output only past about 70 KB of an answer, so a shorter one that
        /// ends at a prompt is whole however many datagrams it lost on the way.
        /// </summary>
        internal const int MinimumCondemnedLength = 32 * 1024;

        /// <summary>
        /// The decision of <see cref="ThrowIfResponseLostDatagrams(string,string)"/> for a given number of wide gaps
        /// (<paramref name="lost"/>, the pump's count for the command).
        /// </summary>
        internal static void ThrowIfResponseLostDatagrams(int lost, string sentCommand, string response)
        {
            // Size decides, not the gap count. One early lost datagram lets the router's whole window stream past
            // the hole, so a complete answer scores as many wide gaps as a short one (measured 35-47 against up to
            // 43) and no threshold on the count separates them. What does is length: on RouterOS 6.49.13, 7.21.5 and
            // 7.24.5 no answer under ~69 KB came back short, every short one broke off after 68-88 KB, and loss-free
            // answers came back whole up to 186 KB. The floor is half the smallest short answer; under it an answer
            // that ends at a prompt is whole. Docs/findings-mactelnet.md has the sweep.
            //
            // Above it, two wide gaps are still not enough: the router refills a gap with one retransmit and carries
            // on, and what precedes the output-dropping is a SUSTAINED episode. The reads that came back short had
            // 4, 29, 30 and 31.
            if (lost <= 2 || response.Length < MinimumCondemnedLength)
                return;

            throw new TikConnectionResponseIncompleteException(
                Transport + ": the router ran a backlog past this client " + lost + " times while answering '"
                + sentCommand.Trim() + "' — each a gap of more than one datagram, and a sustained run of them is "
                + "what RouterOS answers by "
                + "discarding part of its own output and carrying on with an unbroken byte counter. The "
                + response.Length + " characters received therefore end at a prompt and still cannot be "
                + "trusted to be the whole answer. Retry the command, or use a transport that is not on the "
                + "MAC layer for a response this large.",
                lost, response);
        }

        // ── RouterOS 6: 64 KiB of unsent output ───────────────────────────────

        /// <summary>
        /// The answer, in characters from its command's Enter, from which RouterOS 6 may have dropped part of it. That router
        /// holds 64 KiB of unsent output and drops or cuts each value that does not fit, with its counts whole and a prompt
        /// after them (6.49.21, Docs/findings-mactelnet.md 9.6). The smallest such answer was 62 839 characters.
        /// </summary>
        internal const int RouterOs6OutputLimit = (64 - 4) * 1024;

        /// <summary>
        /// Whether the router repaints the whole line after every typed character: RouterOS 6 does, RouterOS 7 does not. Its
        /// echo of a long command then fills most of the 64 KiB, so <see cref="TypeLineAsync"/> waits for it before Enter.
        /// </summary>
        internal bool RepaintsEcho { get; set; }

        // Where in _rx the answer to the last line starts: after its echo, when TypeLineAsync waited for it.
        private int _answerStart;

        /// <summary>Learns <see cref="RepaintsEcho"/> from the read of <paramref name="sentCommand"/> that has just ended.</summary>
        internal void NoteEcho(string sentCommand)
        {
            string head;
            lock (_rxLock)
                head = _rx.ToString(0, Math.Min(_rx.Length, EchoHeadLength));
            if (EchoIsRepaintedPerCharacter(head, sentCommand))
                RepaintsEcho = true;
        }

        // Enough for the prompt and the first repaints of a line; the rest of a large answer is not searched.
        private const int EchoHeadLength = 4096;

        // RouterOS 6 writes the prompt and the line so far after every typed character, then clears to the end of the line.
        internal static bool EchoIsRepaintedPerCharacter(string raw, string sentCommand)
        {
            const int prefix = 8;
            return sentCommand.Length > prefix
                   && raw.IndexOf("> " + sentCommand.Substring(0, prefix) + "\x1b[K", StringComparison.Ordinal) >= 0;
        }

        /// <summary>Refuses an answer that came near <see cref="RouterOs6OutputLimit"/> on RouterOS 6.</summary>
        internal void ThrowIfValuesMayBeDropped(string sentCommand, string response)
        {
            int length;
            lock (_rxLock)
                length = _rx.Length - _answerStart;
            ThrowIfValuesMayBeDropped(RepaintsEcho, length, sentCommand, response);
        }

        /// <summary>The decision of <see cref="ThrowIfValuesMayBeDropped(string,string)"/> for an answer of this length.</summary>
        internal static void ThrowIfValuesMayBeDropped(bool repaintsEcho, int length, string sentCommand, string response)
        {
            if (!repaintsEcho || length < RouterOs6OutputLimit || PrintsOverTime(sentCommand))
                return;
            throw new TikConnectionResponseIncompleteException(
                Transport + ": the answer to '" + sentCommand.Trim() + "' took " + length + " characters of terminal "
                + "output, and RouterOS 6 drops or cuts values in an answer near 64 KiB without a sign. It is refused rather "
                + "than returned; read fewer rows at a time, or use a transport that is not on the MAC layer.",
                0, response);
        }

        // A monitor (torch, ping count=1000) prints as it goes, so its answer is never in the router's buffer as a whole and
        // its length says nothing. The verb is a word before the first argument; the same word is a menu in '/ppp profile print'.
        private static bool PrintsOverTime(string sentCommand)
        {
            int argument = sentCommand.IndexOf('=');
            string[] words = (argument < 0 ? sentCommand : sentCommand.Substring(0, argument))
                .Split(new[] { ' ', '/', '[', ']', '(', ')', '{', '}', ';' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Any(TikMonitorVerbs.Contains) && !words.Any(w => w == "print" || w == "find" || w == "get");
        }

        /// <summary>
        /// Types <paramref name="line"/> and its Enter. On a router that <see cref="RepaintsEcho"/> the line goes in pieces, each
        /// once the echo of the one before has arrived, and Enter after the last: what this client has acknowledged is out of
        /// the router's buffer, so the answer has all 64 KiB.
        /// </summary>
        /// <remarks>
        /// The echo grows with the square of the line and comes at 50-100 KB/s, so a line of 1000 characters takes seconds. A
        /// cancel in that time clears the line with Ctrl-C: Enter was not typed, so the command did not run.
        /// </remarks>
        private async Task TypeLineAsync(string line, CancellationToken ct)
        {
            _answerStart = 0;
            _endedAtWrite = _routerEnded;   // an end while the line is typed is the read's to report, as one after Enter is
            if (RepaintsEcho)
            {
                int piece = Math.Max(16, MaxUnseenEcho / (line.Length + PromptAllowance));
                for (int typed = 0; typed < line.Length; )
                {
                    int count = Math.Min(piece, line.Length - typed);
                    if (char.IsHighSurrogate(line[typed + count - 1]) && typed + count < line.Length)
                        count++;
                    Type(line.Substring(typed, count));
                    typed += count;
                    await WaitForEchoAsync(line, typed, ct).ConfigureAwait(false);
                    if (_routerEnded)
                        return;   // the read that follows reports it, with the text that says why (a relay's end)
                    if (ct.IsCancellationRequested)
                    {
                        SendTerminalBytes(new[] { CliTerminalText.CtrlC });
                        ct.ThrowIfCancellationRequested();
                    }
                }
                lock (_rxLock)
                    _answerStart = _rx.Length;
            }
            Type(RepaintsEcho ? CliTerminalText.Enter : line + CliTerminalText.Enter);
        }

        // How much echo may be under way at once (half the router's buffer), and what each repaint adds to the line: the
        // prompt with a long identity, and the escapes.
        private const int MaxUnseenEcho = 32 * 1024;
        private const int PromptAllowance = 80;

        // The echo of a piece is over when the screen ends with the line so far, or once nothing has come for EchoQuietMs
        // after some of it. Without the echo Enter is typed all the same, as on a router that is not waited for.
        private const int EchoQuietMs = 300;
        private const int EchoWaitMs = 5000;

        private async Task WaitForEchoAsync(string line, int typed, CancellationToken ct)
        {
            string expected = line.Substring(0, typed).TrimEnd();
            int before;
            lock (_rxLock)
                before = _rx.Length;
            var total = System.Diagnostics.Stopwatch.StartNew();
            var quiet = System.Diagnostics.Stopwatch.StartNew();
            int last = before;
            while (total.ElapsedMilliseconds < Math.Min(EchoWaitMs, ReceiveTimeoutMs) && !ct.IsCancellationRequested)
            {
                ThrowIfPumpFaulted();
                _rxSignal.Reset();
                if (_routerEnded)
                    return;
                string stripped = Snapshot(out int length);
                if (length != last)
                {
                    last = length;
                    quiet.Restart();
                    if (stripped.TrimEnd().EndsWith(expected, StringComparison.Ordinal))
                        return;
                }
                else if (length > before && quiet.ElapsedMilliseconds >= EchoQuietMs)
                    return;
                if (length == 0 && LastSendAbandoned)
                    throw SessionClosed(line);
                await _rxSignal.WaitAsync(ReadWaitMs).ConfigureAwait(false);
            }
        }

        private void Type(string text)
        {
            SendTerminalBytes(_encoding.GetBytes(text));
        }

        // ── Close ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Sends a graceful session-end sequence: first asks RouterOS to exit the console
        /// (<c>/quit</c>), then sends the MAC-layer <c>PktEnd</c>. Errors are ignored.
        /// </summary>
        /// <param name="answerSafeModeQuestion">The session holds Safe Mode. RouterOS then answers <c>/quit</c> with
        /// "You are in Safe Mode. Quitting will unroll changes. Quit? [y/N]" (7.24.4) instead of quitting, so <c>y</c> is
        /// typed after it: the unroll a session ending without a release is owed anyway, done now. Left unanswered, the
        /// console waits on a terminal that is gone - over WinBox CLI that wedged RouterOS 6.49.13's console until a
        /// reboot.</param>
        /// <remarks>The <c>y</c> must be read by the console before the session ends. With <c>PktEnd</c> sent in
        /// the same instant, RouterOS 6.49.13 sometimes ended the session inside the question, and its console then
        /// stopped serving new Telnet, SSH and API logins until a reboot (once in 34 closes). The answer is therefore
        /// typed while the receive pump still acknowledges and retransmits, and the close waits for the router's own
        /// <c>PktEnd</c> — at most <see cref="RouterOsCliLogin.SafeModeQuitWaitMs"/> — before ending the session itself.</remarks>
        internal void TryCloseSession(bool answerSafeModeQuestion = false)
        {
            if (!_atShell)
            {
                // Nothing typed into a login screen or the console's start-up: a RouterOS 6.49 console closed there stops
                // serving new sessions (findings-routeros-6.md, problem 10).
                StopPump();
                try { Send(PktEnd, null); } catch { /* ignore */ }
                return;
            }
            if (answerSafeModeQuestion && _pump.IsRunning)
            {
                try { SendTerminalBytes(_encoding.GetBytes(RouterOsCliLogin.QuitKeys(true, CliTerminalText.Enter))); } catch { /* ignore */ }
                WaitForRouterToEndSession();
                StopPump();
            }
            else
            {
                StopPump();
                try { Send(PktData, _encoding.GetBytes(RouterOsCliLogin.QuitKeys(answerSafeModeQuestion, CliTerminalText.Enter))); } catch { /* ignore */ }
            }
            try { Send(PktEnd, null); } catch { /* ignore */ }
        }

        // The quit wait's poll (CliSafeModeQuitWait): over on the router's PktEnd or a dead pump; the pump reads and
        // acknowledges meanwhile, so the poll only waits for its signal - on this thread, so a saturated pool does not hold
        // the close up.
        private void WaitForRouterToEndSession()
            => CliSafeModeQuitWait.Run(() =>
            {
                _rxSignal.Reset();
                if (_routerEnded || _pumpFault != null || _disposed)
                    return true;
                _rxSignal.Wait(ReadWaitMs);
                return false;
            });

        /// <inheritdoc/>
        protected override void OnDisposing()
        {
            // Wake the readers first: a monitor's read (a streamed ping) holds the console on another thread, and
            // closing the connection must end it at once, as closing the socket does on Telnet and SSH.
            _disposed = true;
            _rxSignal.Set();
            StopPump();
        }

        // ── Receive pump ──────────────────────────────────────────────────────

        /// <summary>
        /// Starts the background receive pump. From here until <see cref="StopPump"/> the pump is the only
        /// reader of the socket.
        /// <para>
        /// It exists because leaving the socket unread is not merely untidy on this transport — it kills
        /// the session. RouterOS pushes console output whenever it feels like it and expects the byte ACK
        /// back; measured on 7.23.2, one console-echoed log line left unacknowledged during a 15 s idle is
        /// enough for the router to stop answering the session permanently, and a plain 30 s idle does the
        /// same on its own (25 s still survives). Both are unremarkable gaps inside a test run.
        /// </para>
        /// </summary>
        private void StartPump() => _pump.Start("tik4net MAC-Telnet pump", PumpLoop);

        private void StopPump() => _pump.Stop(2000, WakePump);

        // The pump waits in a socket poll of PumpPollMs, and a close joins it: without a wake every close waited the poll
        // out, ~200 ms. A datagram to the pump's own socket ends the poll at once; one byte is no MAC-layer packet, so the
        // pump drops it unparsed and finds the stop asked.
        private void WakePump()
        {
            var local = (IPEndPoint)Udp.Client.LocalEndPoint!;
            var address = local.Address.Equals(IPAddress.Any) ? IPAddress.Loopback : local.Address;
            Udp.Client.SendTo(new byte[1], new IPEndPoint(address, local.Port));
        }

        private void PumpLoop(Func<bool> stopping)
        {
            try
            {
                while (!stopping())
                {
                    try
                    {
                        if (!TryReceive(PumpPollMs, out byte type, out uint counter, out byte[] payload))
                            continue;

                        if (type == PktEnd)  { _routerEnded = true; _rxSignal.Set(); continue; }
                        if (!TryAcceptData(type, payload, counter)) continue;
                        if (IsControlPacket(payload))               continue;

                        string text = _decoder.Decode(payload);
                        lock (_rxLock)
                            _rx.Append(text);
                        _rxSignal.Set();

                        // Answer RouterOS cursor-probe negotiation immediately. This path is timing
                        // sensitive: if the cursor-position reply is delayed (e.g. by per-packet logging),
                        // RouterOS falls back to a tiny terminal width and wraps its output, breaking
                        // prompt detection. Keep this loop free of expensive work.
                        _vt100.ProcessAndAnswer(text, _passwordPrompt, SendTerminalText);
                    }
                    catch (SocketException)
                    {
                        // Poll timeout: nothing arrived. If the router has not acknowledged what we sent,
                        // this silence is our own lost datagram — resend it rather than wait out the full
                        // receive deadline for an answer to a command that never landed.
                        RetransmitIfUnacked();
                    }
                }
            }
            catch (ObjectDisposedException) { /* socket closed underneath us — normal shutdown */ }
            catch (Exception ex)
            {
                // Never swallow: a dead pump means every later read times out with no data, which is
                // exactly the symptom that has to point at its own cause rather than at the parser.
                _pumpFault = ex;
                _rxSignal.Set();
            }
        }

        // ── Reading what the pump accumulated ─────────────────────────────────

        /// <summary>
        /// Discards terminal text the pump collected before this command or key was issued. The pump ACKs router
        /// output as it arrives (which is what keeps the session alive), but that text is not an answer to
        /// anything we asked: it typically ends in a repainted prompt, and a read that accepted it would
        /// return it as the next command's result, or end a key's read on it. Every terminal transport has to guard
        /// this; the PTY and the WinBox CLI drain instead.
        /// </summary>
        /// <remarks>The pump acknowledges a datagram (<c>TryAcceptData</c>) a moment before it appends the text, so a
        /// reset in between leaves that text to the answer. That is the same race as residue landing just after the key
        /// goes out, which no carrier can tell from the answer; the window only moves it by the decode of one
        /// datagram.</remarks>
        private void ResetReadBuffer()
        {
            lock (_rxLock)
                _rx.Clear();
            _rxSignal.Reset();
        }

        private static TikConnectionSessionClosedException SessionClosed(string? sentCommand)
            => TikConnectionSessionClosedException.NotAcknowledged(Transport, sentCommand,
                "RouterOS logs an idle MAC-Telnet console out after about 30 s (its own log records it as a normal "
                + "logout), and the UDP socket stays open, so the session goes silent rather than reporting an error.");

        // A session the router has ended (PktEnd) takes nothing more: what is sent into it is never acknowledged, so a
        // read after it would only run the deadline out. A relay's agent session too: a read the end came during reports
        // the relay's end, but a control key's read returns its text (CliPromptSettle.EndWithoutPrompt), and the next
        // write is then refused here, as a PTY carrier the agent closed refuses it. The relay's end line, when it
        // arrived, is reported first by the command's own residue check.
        private void ThrowIfRouterEnded(string what)
        {
            if (_routerEnded)
                throw CliReadTimeout.CreateClosedBeforeWrite(Transport, ReceiveTimeoutMs, what, null);
        }

        // The pump's failure is rethrown as-is, with its original stack. Inventing a wrapper type here
        // would trade the one thing that identifies the fault (a SocketException, say, with its error
        // code) for a generic "transport failed", and a read that then reports "nothing was received"
        // would be blaming the router for our own dead thread.
        // A disposed client is not a fault: the caller closed the connection. ObjectDisposedException is what a read
        // over a closed socket throws on the other CLI transports, and CliConnectionBase turns it into the
        // closed-while-running exception for a connection the caller closed.
        private void ThrowIfPumpFaulted()
        {
            var fault = _pumpFault;
            if (fault != null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(fault).Throw();
            if (_disposed)
                throw new ObjectDisposedException(nameof(MacTelnetUdpClient));
        }

        // Current buffer, ANSI-stripped, plus its raw length (the length is what "did anything new
        // arrive" is decided on — the stripped text can stay identical while escapes accumulate).
        private string Snapshot(out int rawLength)
        {
            string raw;
            lock (_rxLock)
            {
                rawLength = _rx.Length;
                raw       = _rx.ToString();
            }
            return VtStripper.StripAnsi(RouterOsCliLogin.WithoutRomonRelayNoise(_romonTarget, raw));
        }

        // ── The console's carrier ─────────────────────────────────────────────

        string ICliConsoleCarrier.TransportName => Transport;

        string ICliConsoleCarrier.TraceChannel => WireTraceChannel;

        Encoding ICliConsoleCarrier.Encoding => _encoding;

        string ICliConsoleCarrier.Enter => CliTerminalText.Enter;

        int ICliConsoleCarrier.SettleMs => SettleMs;

        int ICliConsoleCarrier.ReceiveTimeoutMs => ReceiveTimeoutMs;

        string? ICliConsoleCarrier.RomonTarget => _romonTarget;

        string? ICliConsoleCarrier.RelayedTo => _romonTarget;

        // The pump has already read and acknowledged the residue: it is dropped (ResetReadBuffer), not drained.
        bool ICliConsoleCarrier.DiscardsResidue => true;

        bool ICliConsoleCarrier.HasData => false;

        string ICliConsoleCarrier.PeekResidue()
        {
            lock (_rxLock)
                return _rx.ToString();
        }

        // Before a command the pump's count of wide datagram gaps starts again too: it vets that command's answer.
        void ICliConsoleCarrier.DiscardResidue(bool beforeCommand)
        {
            ResetReadBuffer();
            if (beforeCommand)
                ResetDataHoles();
        }

        void ICliConsoleCarrier.ThrowIfEnded(string what) => ThrowIfRouterEnded(what);

        bool ICliConsoleCarrier.WriteRefusedByClose => false;

        Task ICliConsoleCarrier.SendLineAsync(string line, CancellationToken ct) => TypeLineAsync(line, ct);

        // No Task.Run: the pump owns the socket, so nothing here blocks. The send is a UDP datagram plus its retransmit
        // bookkeeping (MacLayerTransport.Send), and a read only waits for the pump to report progress — awaiting that
        // holds no thread, which is the whole of the async read on this transport.
        Task ICliConsoleCarrier.SendAsync(byte[] keys, CancellationToken ct)
        {
            _endedAtWrite = _routerEnded;
            SendTerminalBytes(keys);
            return Task.CompletedTask;
        }

        TikConnectionSessionClosedException ICliConsoleCarrier.NotAcknowledged(string? sentCommand) => SessionClosed(sentCommand);

        ICliCarrierRead ICliConsoleCarrier.BeginRead(CliReadKind kind) => new PumpRead(this, kind);

        void ICliConsoleCarrier.End(bool answerSafeModeQuestion)
        {
            TryCloseSession(answerSafeModeQuestion);
            Dispose();
        }

        void ICliConsoleCarrier.Release() => Dispose();

        /// <summary>
        /// One read over what the pump has accumulated: each poll looks at the receive buffer (a snapshot, since the pump
        /// owns it) and the wait between polls ends when the pump signals new data or <see cref="ReadWaitMs"/> passes. A
        /// dead pump is rethrown as it is.
        /// </summary>
        /// <remarks>
        /// The router ending the session (<c>PktEnd</c>: <c>/quit</c> typed, the console logged out, or the relay's agent
        /// session over without its end line reaching us — the line is a datagram the router can drop, the end is not) is
        /// this read's only when it arrives during it, and it is reported one look after the look that first saw it: "the
        /// same poll" on a carrier a pump fills. The flag is read before the text, so everything the pump appended before
        /// it set the flag is in that look's snapshot, and what the router sent around its <c>PktEnd</c>, already in the
        /// socket, is appended and judged by the next: a <c>PktEnd</c> the pump takes just ahead of the answer's last
        /// DATA (the two leave the router within a millisecond) does not cut a complete answer. The held-back end is still
        /// passed on as <see cref="CliCarrierPoll.EndSeen"/>: only a counted answer may complete on that look, and a prompt
        /// without a count line does not settle there.
        /// <para>
        /// "During this read" starts at the console's write for a command's or a key's read, not when the read object is
        /// made: the console begins the read after the send's <c>await</c>, and the pump, on its own thread, can take the
        /// router's whole answer and its <c>PktEnd</c> in between — on a loaded machine it does. An end taken there is the
        /// answer's end; judged by the flag at the read's start it would never be reported, and an uncounted prompt would
        /// settle into an answer. A drain has no write of its own, so for it the read's start is the line.
        /// </para>
        /// </remarks>
        private sealed class PumpRead : ICliCarrierRead
        {
            private readonly MacTelnetUdpClient _client;
            private readonly bool _endedBefore;   // only an end that arrives during this read is this read's
            private bool _endSeen;
            private int _lastLength = -1;
            private string _text = string.Empty;

            internal PumpRead(MacTelnetUdpClient client, CliReadKind kind)
            {
                _client = client;
                _endedBefore = kind == CliReadKind.Drain ? client._routerEnded : client._endedAtWrite;
            }

            public string Text => _text;

            public Task<CliCarrierPoll> PollAsync(bool atPrompt, long elapsedMs, CancellationToken ct)
            {
                _client.ThrowIfPumpFaulted();
                _client._rxSignal.Reset();

                bool ended = _client._routerEnded && !_endedBefore;
                lock (_client._rxLock)
                    _text = _client._rx.ToString();
                bool newData = _text.Length != _lastLength;
                _lastLength = _text.Length;

                bool report = false;
                if (ended)
                {
                    report = _endSeen;
                    _endSeen = true;
                }

                // LastSendAbandoned: the router never took the bytes, even after the pump ran the retransmits out. endSeen: the
                // end held back is still seen, so an uncounted prompt does not settle on this look (CliCarrierPoll.EndSeen).
                return Task.FromResult(new CliCarrierPoll(newData, report, _client.LastSendAbandoned, endSeen: ended));
            }

            // The token belongs on the polling loop, not on this wait (AsyncSignal says why).
            public Task WaitAsync(CancellationToken ct) => _client._rxSignal.WaitAsync(ReadWaitMs);
        }

        // ── Terminal writes (every key, the login's and the commands') ───────

        private void SendTerminalBytes(byte[] data) => Send(PktData, data);

        private void SendTerminalText(string text) => SendTerminalBytes(_encoding.GetBytes(text));

        // ── Synchronous terminal reads used during login (before the pump starts) ─

        /// <summary>
        /// Waits until the RouterOS shell prompt appears (post-auth VT100 startup), answering VT100 cursor probes and
        /// settling the screen by the one login rule (<see cref="CliLoginScreen"/>: the change-password nag, the refusal).
        /// Pure synchronous socket receive with UdpClient.ReceiveTimeout — no ReceiveAsync.
        /// </summary>
        private void WaitForPromptSync()
        {
            var sb = new StringBuilder();
            var screen = new CliLoginScreen();
            int  dataPackets = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            while (sw.ElapsedMilliseconds < _loginTimeoutMs)
            {
                try
                {
                    if (!TryReceive(PollMs, out byte type, out uint counter, out byte[] payload))
                        continue;

                    // The router closing the session is an answer, and waiting out the rest of the login
                    // timeout after it cannot produce a better one. It sends PktEnd repeatedly, and on a
                    // refused login it sends the refusal text first — so whatever is already on screen is
                    // the reason, and it is worth more than the fact that the session is gone.
                    if (type == PktEnd)
                        throw RefusalOrClosure(VtStripper.StripAnsi(sb.ToString()));

                    if (!TryAcceptData(type, payload, counter)) continue;
                    if (IsControlPacket(payload))
                        continue;

                    dataPackets++;
                    string text = _decoder.Decode(payload);
                    sb.Append(text);

                    // See the pump loop for why the cursor-probe reply must not be delayed. Never sent into a
                    // change-password prompt (CliPasswordPromptGuard); the screen rule below then skips the prompt.
                    _vt100.ProcessAndAnswer(text, _passwordPrompt, SendTerminalText);

                    switch (screen.Feed(VtStripper.StripAnsi(sb.ToString())))
                    {
                        case CliLoginScreen.Step.SendCtrlC:
                            SendTerminalBytes(CliLoginScreen.CtrlC);
                            sb.Clear();
                            continue;
                        case CliLoginScreen.Step.Refused:     throw screen.Refusal(Transport);
                        case CliLoginScreen.Step.NagPersists: throw CliLoginScreen.NagPersisted(Transport);
                        case CliLoginScreen.Step.Prompt:      return;
                    }
                }
                catch (SocketException) { RetransmitIfUnacked(); /* poll timeout — continue loop */ }
            }

            throw screen.TimedOut(Transport, sw.ElapsedMilliseconds, dataPackets, sb.ToString());
        }

        // Whatever the router said before it hung up: a refusal if it said one, otherwise the plain fact
        // that the session was closed during login. With nothing on screen it is a refusal whose one data
        // packet was lost: RouterOS sends the refusal and its PktEnd 1-4 ms apart and never resends the text
        // (7.24, measured by dropping it), so TikOpenRetry retries that case as it retries a refusal.
        internal static Exception RefusalOrClosure(string stripped)
        {
            // RouterOS refuses a MAC-Telnet login with "Login failed, …" on its own, AFTER the EC-SRP5 exchange has
            // ended in CtrlEndAuth (CliLoginScreen.IsRefusal says why the match is that narrow).
            if (CliLoginScreen.IsRefusal(stripped))
                return new TikConnectionLoginRefusedException(Transport, CliLoginScreen.FirstLine(stripped));
            if (string.IsNullOrEmpty(stripped.Trim()))
                return new MacLayerLoginClosedSilentlyException(Transport);
            return new TikConnectionSessionClosedException(
                Transport + ": the router closed the session during login: " + CliLoginScreen.FirstLine(stripped));
        }

        /// <summary>
        /// Discards residual bytes until the socket stays quiet for <paramref name="quietMs"/>.
        /// Login only — once the pump is running it is the sole reader of the socket.
        /// </summary>
        private void DrainSync(int quietMs)
        {
            var quietDeadline = DateTime.UtcNow.AddMilliseconds(quietMs);
            while (DateTime.UtcNow < quietDeadline)
            {
                try
                {
                    if (!TryReceive(50, out byte type, out uint counter, out byte[] payload))
                        continue;
                    // The router ending the session ends the drain; the next read reports it, as after the pump.
                    if (type == PktEnd) { _routerEnded = true; _rxSignal.Set(); break; }
                    if (TryAcceptData(type, payload, counter) && !IsControlPacket(payload))
                        _vt100.ProcessAndAnswer(_decoder.Decode(payload), _passwordPrompt, SendTerminalText);
                    // Reset quiet window — keep draining while data arrives.
                    quietDeadline = DateTime.UtcNow.AddMilliseconds(quietMs);
                }
                catch (SocketException) { /* quiet timeout — exit */ break; }
            }
        }

    }
}
