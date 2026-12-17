using System;
using System.Collections.Generic;

namespace tik4net.Objects.Ip.Firewall
{
    /// <summary>
    /// ip/firewall/connection tracking: 
    /// <para>
    /// The menu offers <c>remove</c> and neither <c>add</c> nor <c>set</c>: a row can be dropped -
    /// <see cref="TikConnectionExtensions.Delete">Delete</see> drops the tracked connection - while every field stays
    /// read-only.
    /// </para>
    /// </summary>
    [TikEntity("/ip/firewall/connection", SupportedOperations = TikEntityOperations.Remove)]
    public class FirewallConnection
    {
        /// <summary>
        /// .id: primary key of row
        /// </summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// assured: "assured" flag indicates that this connection is assured and that it will not be erased if maximum possible tracked connection count is reached.
        /// </summary>
        [TikProperty("assured", IsReadOnly = true, WinboxLabel = "assured")]
        public TikField<bool?> Assured { get; private set; }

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

        /// <summary>
        /// gre-key: 
        /// </summary>
        [TikProperty("gre-key", IsReadOnly = true)]
        public TikField<int?> GreKey { get; private set; }

        /// <summary>
        /// gre-version: 
        /// </summary>
        [TikProperty("gre-version", IsReadOnly = true)]
        public TikField<string?> GreVersion { get; private set; }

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

        /// <summary>
        /// p2p: Shows if connection is identified as p2p by firewall p2p matcher.
        /// </summary>
        [TikProperty("p2p", IsReadOnly = true)]
        public TikField<bool?> P2p { get; private set; }

        /// <summary>
        /// protocol: IP protocol type
        /// </summary>
        [TikProperty("protocol", IsReadOnly = true, WinboxLabel = "Protocol")]
        public TikField<string?> Protocol { get; private set; }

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
    }
}
