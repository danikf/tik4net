namespace tik4net.Objects.Routing.Bgp
{
    /// <summary>
    /// /routing/bgp/connection — BGP connections (peers) in RouterOS 7: who to peer with (<c>remote.address</c>, <c>remote.as</c>), from where, and the
    /// input and output policy; shared settings come from the templates (<see cref="BgpTemplate"/>). Replaces the RouterOS 6
    /// <see cref="BgpPeer"/> (/routing/bgp/peer). The live sessions are <see cref="BgpSession"/>.
    /// https://help.mikrotik.com/docs/display/ROS/BGP
    /// </summary>
    [TikEntity("/routing/bgp/connection", MinRouterOs = "7")]
    public class BgpConnection
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — Name of the BGP connection.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>The values of <see cref="AddPathOut"/>.</summary>
        public enum AddPathOutType
        {
            /// <summary>all</summary>
            [TikEnum("all")] All,
            /// <summary>none</summary>
            [TikEnum("none")] None,
        }

        /// <summary>add-path-out — the ADD-PATH send mode (RouterOS 6.x-era name, before <c>output.add-path</c>).</summary>
        /// <seealso cref="AddPathOutType"/>
        [TikProperty("add-path-out", WinboxLabel = "Add Path Out", MaxRouterOs = "7.21")]
        public TikField<AddPathOutType?> AddPathOut { get; set; }

        /// <summary>The values of <see cref="Afi"/>.</summary>
        public enum AfiType
        {
            /// <summary>ip</summary>
            [TikEnum("ip")] Ip,
            /// <summary>ipv6</summary>
            [TikEnum("ipv6")] Ipv6,
            /// <summary>l2vpn</summary>
            [TikEnum("l2vpn")] L2vpn,
            /// <summary>l2vpn-cisco</summary>
            [TikEnum("l2vpn-cisco")] L2vpnCisco,
            /// <summary>vpnv4</summary>
            [TikEnum("vpnv4")] Vpnv4,
            /// <summary>vpnv6</summary>
            [TikEnum("vpnv6")] Vpnv6,
            /// <summary>evpn</summary>
            [TikEnum("evpn")] Evpn,
        }

        /// <summary>afi — the address families exchanged: <c>ip</c>, <c>ipv6</c>, <c>l2vpn</c>, <c>l2vpn-cisco</c>, <c>vpnv4</c>, <c>vpnv6</c>, <c>evpn</c>.</summary>
        /// <seealso cref="AfiType"/>
        [TikProperty("afi", WinboxLabel = "AFI")]
        public TikField<TikValueList<AfiType>?> Afi { get; set; }

        /// <summary>as — the local AS number.</summary>
        [TikProperty("as", WinboxLabel = "AS")]
        public TikField<long?> As { get; set; }

        /// <summary>The values of <see cref="CiscoVplsNlriLenFmt"/>.</summary>
        public enum CiscoVplsNlriLenFmtType
        {
            /// <summary>auto-bits</summary>
            [TikEnum("auto-bits")] AutoBits,
            /// <summary>auto-bytes</summary>
            [TikEnum("auto-bytes")] AutoBytes,
            /// <summary>bits</summary>
            [TikEnum("bits")] Bits,
            /// <summary>bytes</summary>
            [TikEnum("bytes")] Bytes,
        }

        /// <summary>cisco-vpls-nlri-len-fmt — how the NLRI length of Cisco-style VPLS is encoded.</summary>
        /// <seealso cref="CiscoVplsNlriLenFmtType"/>
        [TikProperty("cisco-vpls-nlri-len-fmt")]
        public TikField<CiscoVplsNlriLenFmtType?> CiscoVplsNlriLenFmt { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>connect — whether the router opens the session itself.</summary>
        [TikProperty("connect", WinboxLabel = "Connect")]
        public TikField<bool?> Connect { get; set; }

        /// <summary>disabled — Whether the connection is disabled.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>hold-time — the proposed hold time, or <c>infinity</c>; the session uses the lower of the two sides'.</summary>
        [TikProperty("hold-time", WinboxLabel = "Hold Time")]
        public TikField<TikDuration?> HoldTime { get; set; }

        /// <summary>input.accept-communities — accept only routes carrying one of these communities.</summary>
        [TikProperty("input.accept-communities")]
        public TikField<TikValueList<string>?> InputAcceptCommunities { get; set; }

        /// <summary>input.accept-ext-communities — accept only routes carrying one of these extended communities.</summary>
        [TikProperty("input.accept-ext-communities")]
        public TikField<TikValueList<string>?> InputAcceptExtCommunities { get; set; }

        /// <summary>input.accept-large-communities — accept only routes carrying one of these large communities.</summary>
        [TikProperty("input.accept-large-communities")]
        public TikField<TikValueList<string>?> InputAcceptLargeCommunities { get; set; }

        /// <summary>input.accept-nlri — accept only prefixes in this firewall address list.</summary>
        [TikProperty("input.accept-nlri")]
        public TikField<string?> InputAcceptNlri { get; set; }

        /// <summary>The values of <see cref="InputAddPath"/>.</summary>
        public enum InputAddPathType
        {
            /// <summary>ip</summary>
            [TikEnum("ip")] Ip,
            /// <summary>ipv6</summary>
            [TikEnum("ipv6")] Ipv6,
        }

        /// <summary>input.add-path — the address families for which several paths per prefix are accepted (ADD-PATH receive).</summary>
        /// <seealso cref="InputAddPathType"/>
        [TikProperty("input.add-path", MinRouterOs = "7.22")]
        public TikField<TikValueList<InputAddPathType>?> InputAddPath { get; set; }

        /// <summary>input.affinity — which routing process handles the input: <c>alone</c>, <c>afi</c>, <c>instance</c>, <c>main</c>, <c>remote-as</c>, <c>vrf</c>.</summary>
        [TikProperty("input.affinity")]
        public TikField<string?> InputAffinity { get; set; }

        /// <summary>input.allow-as — how many times the own AS may appear in a received AS path.</summary>
        [TikProperty("input.allow-as")]
        public TikField<int?> InputAllowAs { get; set; }

        /// <summary>input.attr-error-handling — how a malformed path attribute is handled: <c>default</c> or the RFC 7606 <c>revised</c> treat-as-withdraw.</summary>
        [TikProperty("input.attr-error-handling")]
        public TikField<string?> InputAttrErrorHandling { get; set; }

        /// <summary>input.filter — the routing filter chain applied to received routes.</summary>
        [TikProperty("input.filter", WinboxLabel = "Input Filter")]
        public TikField<string?> InputFilter { get; set; }

        /// <summary>input.filter-communities — communities removed from received routes.</summary>
        [TikProperty("input.filter-communities")]
        public TikField<TikValueList<string>?> InputFilterCommunities { get; set; }

        /// <summary>input.filter-ext-communities — extended communities removed from received routes.</summary>
        [TikProperty("input.filter-ext-communities")]
        public TikField<TikValueList<string>?> InputFilterExtCommunities { get; set; }

        /// <summary>input.filter-large-communities — large communities removed from received routes.</summary>
        [TikProperty("input.filter-large-communities")]
        public TikField<TikValueList<string>?> InputFilterLargeCommunities { get; set; }

        /// <summary>input.filter-nlri — drop received prefixes in this firewall address list.</summary>
        [TikProperty("input.filter-nlri")]
        public TikField<string?> InputFilterNlri { get; set; }

        /// <summary>input.filter-unknown — unknown path attributes removed from received routes.</summary>
        [TikProperty("input.filter-unknown")]
        public TikField<string?> InputFilterUnknown { get; set; }

        /// <summary>input.limit-process-routes-ipv4 — the most IPv4 routes accepted from the peer; above it the session is closed.</summary>
        [TikProperty("input.limit-process-routes-ipv4")]
        public TikField<long?> InputLimitProcessRoutesIpv4 { get; set; }

        /// <summary>input.limit-process-routes-ipv6 — the most IPv6 routes accepted from the peer; above it the session is closed.</summary>
        [TikProperty("input.limit-process-routes-ipv6")]
        public TikField<long?> InputLimitProcessRoutesIpv6 { get; set; }

        /// <summary>instance — the BGP instance (<see cref="BgpInstance"/>) the connection belongs to; RouterOS 7.20 and later require it on add.</summary>
        [TikProperty("instance", WinboxLabel = "Instance")]
        public TikField<string?> Instance { get; set; }

        /// <summary>keepalive-time — the keepalive interval.</summary>
        [TikProperty("keepalive-time", WinboxLabel = "Keepalive Time")]
        public TikField<TikDuration?> KeepaliveTime { get; set; }

        /// <summary>listen — whether the router accepts a session the peer opens.</summary>
        [TikProperty("listen", WinboxLabel = "Listen")]
        public TikField<bool?> Listen { get; set; }

        /// <summary>local.address — the local address the session is opened from.</summary>
        [TikProperty("local.address")]
        public TikField<string?> LocalAddress { get; set; }

        /// <summary>local.port — the local TCP port.</summary>
        [TikProperty("local.port")]
        public TikField<long?> LocalPort { get; set; }

        /// <summary>local.role — the local BGP role used to negotiate the session (<c>ebgp</c>, <c>ibgp</c>, <c>rs</c>, …); RouterOS 7.20 and later require it on add.</summary>
        [TikProperty("local.role", WinboxLabel = "Local Role")]
        public TikField<string?> LocalRole { get; set; }

        /// <summary>local.ttl — the TTL of the packets sent to the peer.</summary>
        [TikProperty("local.ttl")]
        public TikField<int?> LocalTtl { get; set; }

        /// <summary>multihop — whether the peer may be several hops away (eBGP multihop).</summary>
        [TikProperty("multihop", WinboxLabel = "Multihop")]
        public TikField<bool?> Multihop { get; set; }

        /// <summary>nexthop-choice — which next hop advertised routes carry: <c>default</c>, <c>force-self</c> or <c>propagate</c>.</summary>
        [TikProperty("nexthop-choice", WinboxLabel = "Nexthop Choice")]
        public TikField<string?> NexthopChoice { get; set; }

        /// <summary>The values of <see cref="OutputAddPath"/>.</summary>
        public enum OutputAddPathType
        {
            /// <summary>ip</summary>
            [TikEnum("ip")] Ip,
            /// <summary>ipv6</summary>
            [TikEnum("ipv6")] Ipv6,
        }

        /// <summary>output.add-path — the address families for which several paths per prefix are sent (ADD-PATH send).</summary>
        /// <seealso cref="OutputAddPathType"/>
        [TikProperty("output.add-path", MinRouterOs = "7.22")]
        public TikField<TikValueList<OutputAddPathType>?> OutputAddPath { get; set; }

        /// <summary>output.affinity — which routing process handles the output: <c>alone</c>, <c>afi</c>, <c>input</c>, <c>instance</c>, <c>main</c>, <c>remote-as</c>, <c>vrf</c>.</summary>
        [TikProperty("output.affinity")]
        public TikField<string?> OutputAffinity { get; set; }

        /// <summary>output.as-override — whether the peer's AS number in advertised AS paths is replaced by the own one.</summary>
        [TikProperty("output.as-override")]
        public TikField<bool?> OutputAsOverride { get; set; }

        /// <summary>The values of <see cref="OutputDefaultOriginate"/>.</summary>
        public enum OutputDefaultOriginateType
        {
            /// <summary>always</summary>
            [TikEnum("always")] Always,
            /// <summary>if-installed</summary>
            [TikEnum("if-installed")] IfInstalled,
            /// <summary>never</summary>
            [TikEnum("never")] Never,
        }

        /// <summary>output.default-originate — whether a default route is advertised: <c>never</c>, <c>if-installed</c> or <c>always</c>.</summary>
        /// <seealso cref="OutputDefaultOriginateType"/>
        [TikProperty("output.default-originate")]
        public TikField<OutputDefaultOriginateType?> OutputDefaultOriginate { get; set; }

        /// <summary>output.default-prepend — how many times the own AS is prepended to advertised routes.</summary>
        [TikProperty("output.default-prepend")]
        public TikField<int?> OutputDefaultPrepend { get; set; }

        /// <summary>output.filter-chain — the routing filter chain applied to advertised routes.</summary>
        [TikProperty("output.filter-chain", WinboxLabel = "Output Filter")]
        public TikField<string?> OutputFilterChain { get; set; }

        /// <summary>output.filter-select — the routing filter chain that selects which routes are advertised.</summary>
        [TikProperty("output.filter-select")]
        public TikField<string?> OutputFilterSelect { get; set; }

        /// <summary>output.keep-sent-attributes — whether the sent attributes are kept, for the session's advertisement listing.</summary>
        [TikProperty("output.keep-sent-attributes")]
        public TikField<bool?> OutputKeepSentAttributes { get; set; }

        /// <summary>output.network — the firewall address list whose prefixes are advertised.</summary>
        [TikProperty("output.network")]
        public TikField<string?> OutputNetwork { get; set; }

        /// <summary>output.network-blackhole — whether the prefixes of <c>output.network</c> get a blackhole route, so they are always advertised (RouterOS 7.22 and later).</summary>
        [TikProperty("output.network-blackhole")]
        public TikField<bool?> OutputNetworkBlackhole { get; set; }

        /// <summary>output.no-client-to-client-reflection — whether routes from one route-reflector client are not reflected to the others.</summary>
        [TikProperty("output.no-client-to-client-reflection")]
        public TikField<bool?> OutputNoClientToClientReflection { get; set; }

        /// <summary>output.no-early-cut — whether the router keeps a route in the output even when the peer would reject it (its own AS in the path).</summary>
        [TikProperty("output.no-early-cut")]
        public TikField<bool?> OutputNoEarlyCut { get; set; }

        /// <summary>The values of <see cref="OutputRedistribute"/>.</summary>
        public enum OutputRedistributeType
        {
            /// <summary>connected</summary>
            [TikEnum("connected")] Connected,
            /// <summary>static</summary>
            [TikEnum("static")] Static,
            /// <summary>rip</summary>
            [TikEnum("rip")] Rip,
            /// <summary>ospf</summary>
            [TikEnum("ospf")] Ospf,
            /// <summary>isis</summary>
            [TikEnum("isis")] Isis,
            /// <summary>bgp</summary>
            [TikEnum("bgp")] Bgp,
            /// <summary>vpn</summary>
            [TikEnum("vpn")] Vpn,
            /// <summary>dhcp</summary>
            [TikEnum("dhcp")] Dhcp,
            /// <summary>fantasy</summary>
            [TikEnum("fantasy")] Fantasy,
            /// <summary>modem</summary>
            [TikEnum("modem")] Modem,
            /// <summary>bgp-mpls-vpn</summary>
            [TikEnum("bgp-mpls-vpn")] BgpMplsVpn,
            /// <summary>slaac</summary>
            [TikEnum("slaac")] Slaac,
        }

        /// <summary>output.redistribute — the route origins advertised besides <c>output.network</c>: <c>connected</c>, <c>static</c>, <c>ospf</c>, <c>bgp</c>, ….</summary>
        /// <seealso cref="OutputRedistributeType"/>
        [TikProperty("output.redistribute")]
        public TikField<TikValueList<OutputRedistributeType>?> OutputRedistribute { get; set; }

        /// <summary>output.remove-private-as — whether private AS numbers are removed from advertised AS paths.</summary>
        [TikProperty("output.remove-private-as")]
        public TikField<bool?> OutputRemovePrivateAs { get; set; }

        /// <summary>remote.address — Address (or address list) of the remote BGP peer.</summary>
        [TikProperty("remote.address", WinboxLabel = "Remote Address")]
        public TikField<string?> RemoteAddress { get; set; }

        /// <summary>remote.allowed-as — the AS numbers the peer may use, for a connection to a range of peers.</summary>
        [TikProperty("remote.allowed-as")]
        public TikField<string?> RemoteAllowedAs { get; set; }

        /// <summary>remote.as — Autonomous System number of the remote BGP peer, with its confederation sub-AS after a slash (<c>65010/65003</c>).</summary>
        [TikProperty("remote.as")]
        public TikField<string?> RemoteAs { get; set; }

        /// <summary>remote.port — the peer's TCP port.</summary>
        [TikProperty("remote.port")]
        public TikField<long?> RemotePort { get; set; }

        /// <summary>remote.ttl — the lowest TTL accepted from the peer (GTSM).</summary>
        [TikProperty("remote.ttl")]
        public TikField<int?> RemoteTtl { get; set; }

        /// <summary>routing-table — the routing table received routes are installed in.</summary>
        [TikProperty("routing-table", WinboxLabel = "Routing Table")]
        public TikField<string?> RoutingTable { get; set; }

        /// <summary>save-to — a file the session's traffic is saved to, for debugging.</summary>
        [TikProperty("save-to")]
        public TikField<string?> SaveTo { get; set; }

        /// <summary>tcp-md5-key — the TCP MD5 signature key (RFC 2385).</summary>
        [TikProperty("tcp-md5-key", IsSensitive = true, WinboxLabel = "TCP MD5 Key")]
        public TikField<string?> TcpMd5Key { get; set; }

        /// <summary>templates — the templates (<see cref="BgpTemplate"/>) whose settings the row inherits.</summary>
        [TikProperty("templates")]
        public TikField<TikValueList<string>?> Templates { get; set; }

        /// <summary>use-bfd — whether BFD watches the session.</summary>
        [TikProperty("use-bfd", WinboxLabel = "Use BFD")]
        public TikField<bool?> UseBfd { get; set; }

        /// <summary>vrf — the VRF the session belongs to.</summary>
        [TikProperty("vrf", WinboxLabel = "VRF")]
        public TikField<string?> Vrf { get; set; }

        /// <summary>dynamic — <c>true</c> for a connection the router created for a peer of a range.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>inactive — <c>true</c> when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <summary>local.default-address — the local address the router chose, when <c>local.address</c> is not set.</summary>
        [TikProperty("local.default-address", IsReadOnly = true)]
        public TikField<string?> LocalDefaultAddress { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
