using tik4net.Objects.Ip.Firewall;

namespace tik4net.Objects.Ipv6.Firewall
{
    /// <summary>
    /// /ipv6/firewall/connection — the IPv6 connection-tracking table: one row per tracked connection, removable, otherwise
    /// read-only. The IPv6 counterpart of <see cref="tik4net.Objects.Ip.Firewall.FirewallConnection"/>.
    /// </summary>
    [TikEntity("/ipv6/firewall/connection", SupportedOperations = TikEntityOperations.Remove)]
    public class Ipv6FirewallConnection
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// assured: "assured" flag indicates that this connection is assured and that it will not be erased if maximum possible tracked connection count is reached.
        /// </summary>
        [TikProperty("assured", IsReadOnly = true, WinboxLabel = "assured")]
        public TikField<bool?> Assured { get; private set; }

        /// <summary>confirmed — <c>true</c> once the connection's first packet has left the router.</summary>
        [TikProperty("confirmed", IsReadOnly = true, WinboxLabel = "confirmed", MinRouterOs = "7")]
        public TikField<bool?> Confirmed { get; private set; }

        /// <summary>
        /// connection-mark: connection mark set by  mangle rule.
        /// </summary>
        [TikProperty("connection-mark", IsReadOnly = true, WinboxLabel = "Connection Mark")]
        public TikField<string?> ConnectionMark { get; private set; }

        /// <summary>
        /// connection-type: Type of connection, property is empty if connection tracking is unable to determine predefined connection type.
        /// </summary>
        [TikProperty("connection-type", IsReadOnly = true, WinboxLabel = "Connection Type")]
        public TikField<string?> ConnectionType { get; private set; }

        /// <summary>
        /// dst-address: the destination address; on RouterOS 6 with its port (<c>192.168.4.237:8728</c>), see <see cref="DstPort"/>.
        /// </summary>
        [TikProperty("dst-address", IsReadOnly = true, WinboxLabel = "Dst. Address")]
        public TikField<string?> DstAddress { get; private set; }

        /// <summary>
        /// dst-port: the original direction's destination port. Absent on a connection without ports (icmp), and on RouterOS 6, which prints the port in the address
        /// (<c>192.168.4.2:37879</c>).
        /// </summary>
        [TikProperty("dst-port", IsReadOnly = true, WinboxLabel = "Dst. Port")]
        public TikField<int?> DstPort { get; private set; }

        /// <summary>dstnat — <c>true</c> when the connection is destination-NATed.</summary>
        [TikProperty("dstnat", IsReadOnly = true, WinboxLabel = "dstnat", MinRouterOs = "7")]
        public TikField<bool?> Dstnat { get; private set; }

        /// <summary>dying — <c>true</c> while the connection is being removed.</summary>
        [TikProperty("dying", IsReadOnly = true, WinboxLabel = "dying", MinRouterOs = "7")]
        public TikField<bool?> Dying { get; private set; }

        /// <summary>expected — <c>true</c> for a connection a helper expects (a related one).</summary>
        [TikProperty("expected", IsReadOnly = true, WinboxLabel = "expected", MinRouterOs = "7")]
        public TikField<bool?> Expected { get; private set; }

        /// <summary>fasttrack — <c>true</c> when the connection is FastTracked.</summary>
        [TikProperty("fasttrack", IsReadOnly = true, WinboxLabel = "fasttrack", MinRouterOs = "7")]
        public TikField<bool?> Fasttrack { get; private set; }

        /// <summary>
        /// gre-key: 
        /// </summary>
        [TikProperty("gre-key", IsReadOnly = true)]
        public TikField<int?> GreKey { get; private set; }

        /// <summary>gre-protocol — the GRE payload protocol of a GRE connection.</summary>
        [TikProperty("gre-protocol", IsReadOnly = true)]
        public TikField<string?> GreProtocol { get; private set; }

        /// <summary>
        /// gre-version: 
        /// </summary>
        [TikProperty("gre-version", IsReadOnly = true)]
        public TikField<string?> GreVersion { get; private set; }

        /// <summary>hw-offload — <c>true</c> when the connection is offloaded to hardware.</summary>
        [TikProperty("hw-offload", IsReadOnly = true, WinboxLabel = "Hw. Offload", MinRouterOs = "7")]
        public TikField<bool?> HwOffload { get; private set; }

        /// <summary>
        /// icmp-code: 
        /// </summary>
        [TikProperty("icmp-code", IsReadOnly = true, WinboxLabel = "ICMP Code")]
        public TikField<string?> IcmpCode { get; private set; }

        /// <summary>
        /// icmp-id: 
        /// </summary>
        [TikProperty("icmp-id", IsReadOnly = true, WinboxLabel = "ICMP Id")]
        public TikField<string?> IcmpId { get; private set; }

        /// <summary>
        /// icmp-type: 
        /// </summary>
        [TikProperty("icmp-type", IsReadOnly = true, WinboxLabel = "ICMP Type")]
        public TikField<string?> IcmpType { get; private set; }

        /// <summary>orig-bytes — bytes in the original direction.</summary>
        [TikProperty("orig-bytes", IsReadOnly = true, WinboxLabel = "Orig Bytes", MinRouterOs = "7")]
        public TikField<long?> OrigBytes { get; private set; }

        /// <summary>orig-fasttrack-bytes — bytes in the original direction that took FastTrack.</summary>
        [TikProperty("orig-fasttrack-bytes", IsReadOnly = true, WinboxLabel = "Orig Fasttrack Bytes", MinRouterOs = "7")]
        public TikField<long?> OrigFasttrackBytes { get; private set; }

        /// <summary>orig-fasttrack-packets — packets in the original direction that took FastTrack.</summary>
        [TikProperty("orig-fasttrack-packets", IsReadOnly = true, WinboxLabel = "Orig Fasttrack Packets", MinRouterOs = "7")]
        public TikField<long?> OrigFasttrackPackets { get; private set; }

        /// <summary>orig-packets — packets in the original direction.</summary>
        [TikProperty("orig-packets", IsReadOnly = true, WinboxLabel = "Orig Packets", MinRouterOs = "7")]
        public TikField<long?> OrigPackets { get; private set; }

        /// <summary>orig-rate — the current rate in the original direction, as the router prints it.</summary>
        [TikProperty("orig-rate", IsReadOnly = true, WinboxLabel = "Orig Rate", MinRouterOs = "7")]
        public TikField<string?> OrigRate { get; private set; }

        /// <summary>
        /// p2p: Shows if connection is identified as p2p by firewall p2p matcher.
        /// </summary>
        [TikProperty("p2p", IsReadOnly = true, MaxRouterOs = "6")]
        public TikField<bool?> P2p { get; private set; }

        /// <summary>
        /// protocol: IP protocol type
        /// </summary>
        [TikProperty("protocol", IsReadOnly = true, WinboxLabel = "Protocol")]
        public TikField<string?> Protocol { get; private set; }

        /// <summary>repl-bytes — bytes in the reply direction.</summary>
        [TikProperty("repl-bytes", IsReadOnly = true, WinboxLabel = "Repl Bytes", MinRouterOs = "7")]
        public TikField<long?> ReplBytes { get; private set; }

        /// <summary>repl-fasttrack-bytes — bytes in the reply direction that took FastTrack.</summary>
        [TikProperty("repl-fasttrack-bytes", IsReadOnly = true, WinboxLabel = "Repl Fasttrack Bytes", MinRouterOs = "7")]
        public TikField<long?> ReplFasttrackBytes { get; private set; }

        /// <summary>repl-fasttrack-packets — packets in the reply direction that took FastTrack.</summary>
        [TikProperty("repl-fasttrack-packets", IsReadOnly = true, WinboxLabel = "Repl Fasttrack Packets", MinRouterOs = "7")]
        public TikField<long?> ReplFasttrackPackets { get; private set; }

        /// <summary>repl-packets — packets in the reply direction.</summary>
        [TikProperty("repl-packets", IsReadOnly = true, WinboxLabel = "Repl Packets", MinRouterOs = "7")]
        public TikField<long?> ReplPackets { get; private set; }

        /// <summary>repl-rate — the current rate in the reply direction, as the router prints it.</summary>
        [TikProperty("repl-rate", IsReadOnly = true, WinboxLabel = "Repl Rate", MinRouterOs = "7")]
        public TikField<string?> ReplRate { get; private set; }

        /// <summary>
        /// reply-dst-address: the destination address expected of return packets, usually the same as src-address; on RouterOS 6
        /// with its port, see <see cref="ReplyDstPort"/>.
        /// </summary>
        [TikProperty("reply-dst-address", IsReadOnly = true, WinboxLabel = "Reply Dst. Address")]
        public TikField<string?> ReplyDstAddress { get; private set; }

        /// <summary>
        /// reply-dst-port: the destination port expected of return packets, usually the same as src-port. Absent on a connection without ports (icmp), and on RouterOS 6, which prints the port in the address
        /// (<c>192.168.4.2:37879</c>).
        /// </summary>
        [TikProperty("reply-dst-port", IsReadOnly = true, WinboxLabel = "Reply Dst. Port")]
        public TikField<int?> ReplyDstPort { get; private set; }

        /// <summary>
        /// reply-src-address: the source address expected of return packets, usually the same as dst-address; on RouterOS 6
        /// with its port, see <see cref="ReplySrcPort"/>.
        /// </summary>
        [TikProperty("reply-src-address", IsReadOnly = true, WinboxLabel = "Reply Src. Address")]
        public TikField<string?> ReplySrcAddress { get; private set; }

        /// <summary>
        /// reply-src-port: the source port expected of return packets, usually the same as dst-port. Absent on a connection without ports (icmp), and on RouterOS 6, which prints the port in the address
        /// (<c>192.168.4.2:37879</c>).
        /// </summary>
        [TikProperty("reply-src-port", IsReadOnly = true, WinboxLabel = "Reply Src. Port")]
        public TikField<int?> ReplySrcPort { get; private set; }

        /// <summary>seen-reply — <c>true</c> once a packet has been seen in the reply direction.</summary>
        [TikProperty("seen-reply", IsReadOnly = true, WinboxLabel = "seen reply", MinRouterOs = "7")]
        public TikField<bool?> SeenReply { get; private set; }

        /// <summary>
        /// src-address: the source address; on RouterOS 6 with its port (<c>192.168.4.2:37879</c>), see <see cref="SrcPort"/>.
        /// </summary>
        [TikProperty("src-address", IsReadOnly = true, WinboxLabel = "Src. Address")]
        public TikField<string?> SrcAddress { get; private set; }

        /// <summary>
        /// src-port: the original direction's source port. Absent on a connection without ports (icmp), and on RouterOS 6, which prints the port in the address
        /// (<c>192.168.4.2:37879</c>).
        /// </summary>
        [TikProperty("src-port", IsReadOnly = true, WinboxLabel = "Src. Port")]
        public TikField<int?> SrcPort { get; private set; }

        /// <summary>srcnat — <c>true</c> when the connection is source-NATed.</summary>
        [TikProperty("srcnat", IsReadOnly = true, WinboxLabel = "srcnat", MinRouterOs = "7")]
        public TikField<bool?> Srcnat { get; private set; }

        /// <summary>
        /// tcp-state
        /// Current state of TCP connection&#160;:
        ///  "established"
        ///  "time-wait"
        ///  "close"
        ///  "syn-sent" 
        ///  "syn-received"
        /// </summary>
        [TikProperty("tcp-state", IsReadOnly = true, WinboxLabel = "TCP State")]
        public TikField<string?> TcpState { get; private set; }

        /// <summary>
        /// timeout: Time after connection will be removed from connection list.
        /// </summary>
        [TikProperty("timeout", IsReadOnly = true, WinboxLabel = "Timeout")]
        public TikField<TikDuration?> Timeout { get; private set; }

        /// <summary>uses-helper — the connection-tracking helper the connection uses, if any.</summary>
        [TikProperty("uses-helper", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> UsesHelper { get; private set; }
    }
}
