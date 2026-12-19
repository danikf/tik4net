using tik4net.Objects.Ip.Firewall;

namespace tik4net.Objects.Ipv6.Firewall
{
    /// <summary>
    /// /ipv6/firewall/filter — the IPv6 packet filter: ordered rules in the input, forward and output chains (and user chains)
    /// that accept, drop or reject IPv6 traffic. The IPv6 counterpart of <see cref="tik4net.Objects.Ip.Firewall.FirewallFilter"/>.
    /// https://help.mikrotik.com/docs/display/ROS/Filter
    /// </summary>
    [TikEntity("/ipv6/firewall/filter", IsOrdered = true)]
    public class Ipv6FirewallFilter
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// Firewall filter action type - <see cref="Ipv6FirewallFilter.Action"/>
        /// </summary>
        public enum ActionType
        {
            /// <summary>
            /// accept the packet. Packet is not passed to next firewall rule.
            /// </summary>
            [TikEnum("accept")]
            Accept,

            /// <summary>
            /// add-dst-to-address-list - add destination address to address list specified by address-list parameter
            /// </summary>
            [TikEnum("add-dst-to-address-list")]
            AddDstToAddressList,

            /// <summary>
            /// add-src-to-address-list - add source address to address list specified by address-list parameter
            /// </summary>
            [TikEnum("add-src-to-address-list")]
            AddSrcToAddressList,

            /// <summary>
            /// drop - silently drop the packet
            /// </summary>
            [TikEnum("drop")]
            Drop,

            /// <summary>
            /// fasttrack-connection - mark the connection for FastPath, so its subsequent packets bypass
            /// the rest of the firewall. Part of the default RouterOS firewall.
            /// </summary>
            [TikEnum("fasttrack-connection")]
            FasttrackConnection,

            /// <summary>
            /// jump - jump to the user defined chain specified by the value of jump-target parameter
            /// </summary>
            [TikEnum("jump")]
            Jump,

            /// <summary>
            /// log - add a message to the system log containing following data: in-interface, out-interface, src-mac, protocol, src-ip:port->dst-ip:port and length of the packet.After packet is matched it is passed to next rule in the list, similar as passthrough
            /// </summary>
            [TikEnum("log")]
            Log,

            /// <summary>
            /// passthrough - ignore this rule and go to next one (useful for statistics).
            /// </summary>
            [TikEnum("passthrough")]
            Passthrough,

            /// <summary>
            /// reject - drop the packet and send an ICMP reject message
            /// </summary>
            [TikEnum("reject")]
            Reject,

            /// <summary>
            /// return - passes control back to the chain from where the jump took place
            /// </summary>
            [TikEnum("return")]
            Return,

        }

        /// <summary>
        /// action: Action to take if packet is matched by the rule: 
        /// accept - accept the packet.Packet is not passed to next firewall rule.
        /// add-dst-to-address-list - add destination address to  address list specified by address-list parameter
        /// add-src-to-address-list - add source address to  address list specified by address-list parameter
        /// drop - silently drop the packet
        /// jump - jump to the user defined chain specified by the value of jump-target parameter
        /// log - add a message to the system log containing following data: in-interface, out-interface, src-mac, protocol, src-ip:port-&gt;dst-ip:port and length of the packet.After packet is matched it is passed to next rule in the list, similar as passthrough
        /// passthrough - ignore this rule and go to next one (useful for statistics).
        /// reject - drop the packet and send an ICMP reject message
        /// return  - passes control back to the chain from where the jump took place
        /// tarpit - captures and holds TCP connections(replies with SYN/ACK to the inbound TCP SYN packet)
        /// </summary>
        [TikProperty("action", DefaultValue = "accept", WinboxLabel = "Action")]
        public TikField<ActionType?> Action { get; set; }

        /// <summary>
        /// address-list: Name of the address list to be used. Applicable if action is add-dst-to-address-list or add-src-to-address-list 
        /// </summary>
        [TikProperty("address-list", WinboxLabel = "Address List")]
        public TikField<string?> AddressList { get; set; }

        /// <summary>
        /// address-list-timeout: Time interval after which the address will be removed from the address list specified by address-list parameter. Used in conjunction with add-dst-to-address-list or add-src-to-address-list actions.
        /// Value of 00:00:00 will leave the address in the address list forever
        /// </summary>
        [TikProperty("address-list-timeout", DefaultValue = "00:00:00")]
        public TikField<TikDuration?> AddressListTimeout { get; set; }

        /// <summary>chain — the chain the rule belongs to: <c>input</c>, <c>forward</c>, <c>output</c> or a user-defined chain that a <c>jump</c> rule enters.</summary>
        [TikProperty("chain", WinboxLabel = "Chain")]
        public TikField<string?> Chain { get; set; }

        /// <summary>
        /// comment: Descriptive comment for the rule.
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>
        /// connection-bytes: Matches packets only if a given amount of bytes has been transfered through the particular connection. 0 - means infinity, for example connection-bytes=2000000-0 means that the rule matches if more than 2MB has been transfered through the relevant connection 
        /// </summary>
        /// <remarks>A range, <c>low-high</c>, as the API prints it (<c>2000000-0</c>); a single number is both ends.</remarks>
        [TikProperty("connection-bytes", WinboxLabel = "Connection Bytes")]
        public TikField<string?> ConnectionBytes { get; set; }

        /// <summary>
        /// connection-limit: Restrict connection limit per address or address block up to and including given value 
        /// </summary>
        /// <remarks>The limit and the address-block netmask, <c>limit,netmask</c> (<c>10,32</c>).</remarks>
        [TikProperty("connection-limit", WinboxLabel = "Connection Limit")]
        public TikNegatableField<string?> ConnectionLimit { get; set; }

        /// <summary>
        /// connection-mark: Matches packets marked via mangle facility with particular connection mark. If no-mark is set, rule will match any unmarked connection.
        /// </summary>
        [TikProperty("connection-mark", WinboxLabel = "Connection Mark")]
        public TikNegatableField<string?> ConnectionMark { get; set; }

        /// <summary>
        /// connection-nat-state: matches a connection by the NAT applied to it. The whole list takes a <c>!</c>
        /// (<c>!srcnat,dstnat</c>); a member alone does not — the router refuses <c>srcnat,!dstnat</c>.
        /// </summary>
        [TikProperty("connection-nat-state", WinboxLabel = "Connection NAT State", MinRouterOs = "7")]
        public TikNegatableField<TikValueList<FirewallConnectionNatState>?> ConnectionNatState { get; set; }

        /// <summary>
        /// connection-rate: Connection Rate is a firewall matcher that allow to capture traffic based on present speed of the connection.  Read more &gt;&gt;
        /// </summary>
        /// <remarks>
        /// A range in bits per second, <c>low-high</c>, spelled out as the API prints it (<c>0-100000</c>); the CLI's
        /// <c>0-100k</c> is read the same.
        /// </remarks>
        [TikProperty("connection-rate", WinboxLabel = "Connection Rate")]
        public TikNegatableField<string?> ConnectionRate { get; set; }

        /// <summary>
        /// connection-state: Interprets the connection tracking analysis data for a particular packet:
        /// established - a packet which belongs to an existing connection
        /// invalid - a packet which could not be identified for some reason
        /// new - the packet has started a new connection, or otherwise associated with a connection which has not seen packets in both directions.
        /// related - a packet which is related to, but not part of an existing connection, such as ICMP errors or a packet which begins FTP data connection
        /// </summary>
        [TikProperty("connection-state", WinboxLabel = "Connection State")]
        public TikNegatableField<TikValueList<FirewallConnectionState>?> ConnectionState { get; set; }

        /// <summary>
        /// connection-type: Matches packets from related connections based on information from their connection tracking helpers. A relevant connection helper must be enabled under  /ip firewall service-port
        /// </summary>
        [TikProperty("connection-type", WinboxLabel = "Connection Type")]
        public TikNegatableField<string?> ConnectionType { get; set; }

        /// <summary>
        /// content: Match packets that contain the specified text.
        /// </summary>
        [TikProperty("content", WinboxLabel = "Content")]
        public TikNegatableField<string?> Content { get; set; }

        /// <summary>
        /// disabled: Whether the rule is disabled.
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>
        /// dscp: Matches DSCP IP header field.
        /// </summary>
        [TikProperty("dscp", WinboxLabel = "DSCP")]
        public TikNegatableField<int?> Dscp { get; set; }

        /// <summary>
        /// dst-address: Matches packets whose destination equals the specified IP or falls into the specified IP range.
        /// </summary>
        [TikProperty("dst-address", WinboxLabel = "Dst. Address")]
        public TikNegatableField<string?> DstAddress { get; set; }

        /// <summary>
        /// dst-address-list: Matches destination address of a packet against a user-defined address list.
        /// </summary>
        [TikProperty("dst-address-list", WinboxLabel = "Dst. Address List")]
        public TikNegatableField<string?> DstAddressList { get; set; }

        /// <summary>
        /// dst-address-type: Matches destination address type:
        /// unicast - IP address used for point to point transmission
        /// local - if dst-address is assigned to one of router's interfaces
        /// broadcast - packet is sent to all devices in subnet
        /// multicast - packet is forwarded to defined group of devices
        /// </summary>
        [TikProperty("dst-address-type", WinboxLabel = "Dst. Address Type")]
        public TikNegatableField<TikValueList<FirewallAddressType>?> DstAddressType { get; set; }

        /// <summary>
        /// dst-limit: Matches packets until a given rate is exceeded. Rate is defined as packets per time interval. As opposed to the limit matcher, every flow has its own limit. Flow is defined by mode parameter. Parameters are written in following format: count[/time],burst,mode[/expire].
        /// count - packet count per time interval per flow to match
        /// time - specifies the time interval in which the packet count per flow cannot be exceeded(optional, 1s will be used if not specified)
        /// burst - initial number of packets per flow to match: this number gets recharged by one every time/count, up to this number
        /// mode - this parameter specifies what unique fields define flow(src-address, dst-address, src-and-dst-address, dst-address-and-port, addresses-and-dst-port)
        /// expire - specifies interval after which flow with no packets will be allowed to be deleted(optional)
        /// </summary>
        [TikProperty("dst-limit", WinboxLabel = "Dst. Limit")]
        public TikField<string?> DstLimit { get; set; }

        /// <summary>
        /// dst-port: List of destination port numbers or port number ranges. Applicable only if protocol is TCP or UDP.
        /// </summary>
        [TikProperty("dst-port", WinboxLabel = "Dst. Port")]
        public TikNegatableField<TikValueList<TikPortRange>?> DstPort { get; set; }

        /// <summary>headers — matches the IPv6 extension headers present (<c>hop</c>, <c>dst</c>, <c>route</c>, <c>frag</c>, <c>ah</c>, <c>esp</c>, <c>proto</c>, …), each optionally negated.</summary>
        [TikProperty("headers", WinboxLabel = "Headers")]
        public TikField<TikValueList<string>?> Headers { get; set; }

        /// <summary>The values of <see cref="HopLimit"/>.</summary>
        public enum HopLimitType
        {
            /// <summary>equal</summary>
            [TikEnum("equal")] Equal,
            /// <summary>greater-than</summary>
            [TikEnum("greater-than")] GreaterThan,
            /// <summary>less-than</summary>
            [TikEnum("less-than")] LessThan,
            /// <summary>not-equal</summary>
            [TikEnum("not-equal")] NotEqual,
        }

        /// <summary>hop-limit — matches the packet's hop limit: <c>equal:64</c>, <c>less-than:10</c>, <c>greater-than:1</c> or <c>not-equal:255</c>.</summary>
        /// <seealso cref="HopLimitType"/>
        [TikProperty("hop-limit", WinboxLabel = "Hop Limit")]
        public TikField<HopLimitType?> HopLimit { get; set; }

        /// <summary>
        /// icmp-options: Matches ICMP type:code fields.
        /// </summary>
        [TikProperty("icmp-options", WinboxLabel = "ICMP Options")]
        public TikNegatableField<string?> IcmpOptions { get; set; }

        /// <summary>
        /// in-bridge-port: Actual interface the packet has entered the router, if incoming interface is bridge. Works only if use-ip-firewall is enabled in bridge settings.
        /// </summary>
        [TikProperty("in-bridge-port", WinboxLabel = "In. Bridge Port")]
        public TikNegatableField<string?> InBridgePort { get; set; }

        /// <summary>
        /// in-bridge-port-list: Matches in-bridge-port against a user-defined interface list.
        /// </summary>
        [TikProperty("in-bridge-port-list", WinboxLabel = "In. Bridge Port List")]
        public TikNegatableField<string?> InBridgePortList { get; set; }

        /// <summary>
        /// in-interface: Interface the packet has entered the router.
        /// </summary>
        [TikProperty("in-interface", WinboxLabel = "In. Interface")]
        public TikNegatableField<string?> InInterface { get; set; }

        /// <summary>
        /// in-interface-list: Matches in-interface against a user-defined interface list.
        /// </summary>
        [TikProperty("in-interface-list", WinboxLabel = "In. Interface List")]
        public TikNegatableField<string?> InInterfaceList { get; set; }

        /// <summary>
        /// ingress-priority: Matches ingress priority of the packet (VLAN, WMM, MPLS EXP).
        /// </summary>
        [TikProperty("ingress-priority", WinboxLabel = "Ingress Priority")]
        public TikNegatableField<int?> IngressPriority { get; set; }

        /// <summary>
        /// ipsec-policy: matches the policy used by IPsec, written <c>direction,policy</c>: direction <c>in</c>
        /// (prerouting, input, forward) or <c>out</c> (postrouting, output, forward), policy <c>ipsec</c> (the packet is subject
        /// to IPsec processing) or <c>none</c> (it is not).
        /// </summary>
        [TikProperty("ipsec-policy", WinboxLabel = "IPsec Policy")]
        public TikField<string?> IpsecPolicy { get; set; }

        /// <summary>
        /// jump-target: Name of the target chain to jump to. Applicable only if action=jump.
        /// </summary>
        [TikProperty("jump-target", WinboxLabel = "Jump Target")]
        public TikField<string?> JumpTarget { get; set; }

        /// <summary>
        /// limit: Matches packets at a limited rate. Rule using this matcher will match until this limit is reached. Parameters are written in following format: count[/time],burst.
        /// count - packet count per time interval to match
        /// time - specifies the time interval in which the packet count cannot be exceeded(optional, 1s will be used if not specified)
        /// burst - initial number of packets to match: this number gets recharged by one every time/count, up to this number
        /// </summary>
        [TikProperty("limit", WinboxLabel = "Limit")]
        public TikNegatableField<string?> Limit { get; set; }

        /// <summary>
        /// log: Whether to log matched packets (shorthand flag; use action=log for full log action).
        /// </summary>
        [TikProperty("log", DefaultValue = "no", WinboxLabel = "Log")]
        public TikField<bool?> Log { get; set; }

        /// <summary>
        /// log-prefix: Adds specified text at the beginning of every log message. Applicable if action=log or log=yes.
        /// </summary>
        [TikProperty("log-prefix", WinboxLabel = "Log Prefix")]
        public TikField<string?> LogPrefix { get; set; }

        /// <summary>
        /// nth: Matches every nth packet.
        /// </summary>
        [TikProperty("nth", DefaultValue = "2", WinboxLabel = "Nth")]
        public TikNegatableField<string?> Nth { get; set; }

        /// <summary>
        /// out-bridge-port: Actual interface the packet is leaving the router, if outgoing interface is bridge. Works only if use-ip-firewall is enabled in bridge settings.
        /// </summary>
        [TikProperty("out-bridge-port", WinboxLabel = "Out. Bridge Port")]
        public TikNegatableField<string?> OutBridgePort { get; set; }

        /// <summary>
        /// out-bridge-port-list: Matches out-bridge-port against a user-defined interface list.
        /// </summary>
        [TikProperty("out-bridge-port-list", WinboxLabel = "Out. Bridge Port List")]
        public TikNegatableField<string?> OutBridgePortList { get; set; }

        /// <summary>
        /// out-interface: Interface the packet is leaving the router through.
        /// </summary>
        [TikProperty("out-interface", WinboxLabel = "Out. Interface")]
        public TikNegatableField<string?> OutInterface { get; set; }

        /// <summary>
        /// out-interface-list: Matches out-interface against a user-defined interface list.
        /// </summary>
        [TikProperty("out-interface-list", WinboxLabel = "Out. Interface List")]
        public TikNegatableField<string?> OutInterfaceList { get; set; }

        /// <summary>
        /// packet-mark: Matches packets marked via mangle facility with particular packet mark. If no-mark is set, rule will match any unmarked packet.
        /// </summary>
        [TikProperty("packet-mark", WinboxLabel = "Packet Mark")]
        public TikNegatableField<string?> PacketMark { get; set; }

        /// <summary>
        /// packet-size: Matches packets of specified size or size range in bytes.
        /// </summary>
        [TikProperty("packet-size", WinboxLabel = "Packet Size")]
        public TikNegatableField<string?> PacketSize { get; set; }

        /// <summary>
        /// per-connection-classifier: PCC matcher divides traffic into equal streams.
        /// </summary>
        [TikProperty("per-connection-classifier", WinboxLabel = "Per Connection Classifier")]
        public TikField<string?> PerConnectionClassifier { get; set; }

        /// <summary>
        /// port: Matches if any (source or destination) port matches the specified list of ports or port ranges. Applicable only if protocol is TCP or UDP
        /// </summary>
        [TikProperty("port")]
        public TikNegatableField<TikValueList<TikPortRange>?> Port { get; set; }

        /// <summary>
        /// priority: Matches packet priority (VLAN or WMM priority tag).
        /// </summary>
        [TikProperty("priority", WinboxLabel = "Priority")]
        public TikNegatableField<string?> Priority { get; set; }

        /// <summary>
        /// protocol: Matches particular IP protocol specified by protocol name or number.
        /// </summary>
        [TikProperty("protocol", WinboxLabel = "Protocol")]
        public TikNegatableField<string?> Protocol { get; set; }

        /// <summary>
        /// random: Matches packets randomly with given probability.
        /// </summary>
        [TikProperty("random", WinboxLabel = "Random")]
        public TikField<string?> Random { get; set; }

        /// <summary>
        /// reject-with: Specifies error to be sent back if packet is rejected. Applicable if action=reject
        /// </summary>
        [TikProperty("reject-with", WinboxLabel = "Reject With")]
        public TikField<string?> RejectWith { get; set; }

        /// <summary>
        /// routing-mark: Matches packets marked by mangle facility with particular routing mark
        /// </summary>
        [TikProperty("routing-mark", WinboxLabel = "Routing Mark", MinRouterOs = "7")]
        public TikNegatableField<string?> RoutingMark { get; set; }

        /// <summary>
        /// src-address: Matches packets whose source equals the specified IP or falls into the specified IP range.
        /// </summary>
        [TikProperty("src-address", WinboxLabel = "Src. Address")]
        public TikNegatableField<string?> SrcAddress { get; set; }

        /// <summary>
        /// src-address-list: Matches source address of a packet against a user-defined address list.
        /// </summary>
        [TikProperty("src-address-list", WinboxLabel = "Src. Address List")]
        public TikNegatableField<string?> SrcAddressList { get; set; }

        /// <summary>
        /// src-address-type: 
        /// Matches source address type:
        /// unicast - IP address used for point to point transmission
        /// local - if address is assigned to one of router's interfaces
        /// broadcast - packet is sent to all devices in subnet
        /// multicast - packet is forwarded to defined group of devices
        /// </summary>
        [TikProperty("src-address-type", WinboxLabel = "Src. Address Type")]
        public TikNegatableField<TikValueList<FirewallAddressType>?> SrcAddressType { get; set; }

        /// <summary>
        /// src-mac-address: Matches source MAC address of the packet.
        /// </summary>
        [TikProperty("src-mac-address", WinboxLabel = "Src. MAC Address")]
        public TikNegatableField<string?> SrcMacAddress { get; set; }

        /// <summary>
        /// src-port: List of source ports and ranges of source ports. Applicable only if protocol is TCP or UDP.
        /// </summary>
        [TikProperty("src-port", WinboxLabel = "Src. Port")]
        public TikNegatableField<TikValueList<TikPortRange>?> SrcPort { get; set; }

        /// <summary>
        /// tcp-flags: Matches specified TCP flags
        /// ack - acknowledging data
        /// cwr - congestion window reduced
        /// ece - ECN-echo flag(explicit congestion notification)
        /// fin - close connection
        /// psh - push function
        /// rst - drop connection
        /// syn - new connection
        /// urg - urgent data
        /// </summary>
        [TikProperty("tcp-flags", WinboxLabel = "TCP Flags", SetBehaviour = TikListSetBehaviour.KeepsUnnamedHalf)]
        public TikNegatableField<TikValueList<TikNegatableValue<FirewallTcpFlag>>?> TcpFlags { get; set; }

        /// <summary>
        /// tcp-mss: Matches TCP MSS value of an IP packet.
        /// </summary>
        [TikProperty("tcp-mss", WinboxLabel = "TCP MSS")]
        public TikNegatableField<string?> TcpMss { get; set; }

        /// <summary>
        /// time: Allows to create filter based on the packets' arrival time and date or, for locally generated packets, departure time and date
        /// </summary>
        [TikProperty("time", WinboxLabel = "Time")]
        public TikField<string?> Time { get; set; }

        /// <summary>
        /// tls-host: Matches TLS SNI hostname.
        /// </summary>
        [TikProperty("tls-host", WinboxLabel = "TLS Host")]
        public TikNegatableField<string?> TlsHost { get; set; }

        /// <summary>
        /// tos: Matches the ToS (Type of Service) field of IP header.
        /// </summary>
        [TikProperty("tos", WinboxLabel = "TOS", MinRouterOs = "7")]
        public TikNegatableField<string?> Tos { get; set; }

        /// <summary>
        /// bytes: Statistics — total bytes matched by this rule (read-only).
        /// </summary>
        [TikProperty("bytes", IsReadOnly = true, WinboxLabel = "Bytes")]
        public TikField<long?> Bytes { get; private set; }

        /// <summary>
        /// dynamic: Whether the rule was added dynamically (read-only).
        /// </summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>
        /// invalid: Whether the rule is invalid (read-only).
        /// </summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <summary>
        /// packets: Statistics — total packets matched by this rule (read-only).
        /// </summary>
        [TikProperty("packets", IsReadOnly = true, WinboxLabel = "Packets")]
        public TikField<long?> Packets { get; private set; }
    }
}
