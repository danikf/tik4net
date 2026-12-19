using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/route — the IPv6 routing table: static routes and the connected, dynamic and protocol routes the router installs.
    /// The IPv6 counterpart of <see cref="tik4net.Objects.Ip.IpRoute"/>.
    /// https://help.mikrotik.com/docs/display/ROS/IP+Routing
    /// </summary>
    [TikEntity("/ipv6/route")]
    public class Ipv6Route
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// Gets the BGP autonomuous system path as comma-separated list.
        /// </summary>
        [TikProperty("bgp-as-path", WinboxLabel = "BGP AS Path", MaxRouterOs = "6")]
        public TikField<string?> BgpAsPath { get; set; }

        /// <summary>bgp-atomic-aggregate — the BGP ATOMIC_AGGREGATE attribute to set on the route (RouterOS 6).</summary>
        [TikProperty("bgp-atomic-aggregate", WinboxLabel = "BGP Atomic Aggregate", MaxRouterOs = "6")]
        public TikField<string?> BgpAtomicAggregate { get; set; }

        /// <summary>
        /// Gets the BGP communities of this route.
        /// </summary>
        [TikProperty("bgp-communities", WinboxLabel = "BGP Communities", MaxRouterOs = "6")]
        public TikField<string?> BgpCommunities { get; set; }

        /// <summary>bgp-local-pref — the BGP LOCAL_PREF attribute to set on the route (RouterOS 6).</summary>
        [TikProperty("bgp-local-pref", WinboxLabel = "BGP Local Pref.", MaxRouterOs = "6")]
        public TikField<string?> BgpLocalPref { get; set; }

        /// <summary>bgp-med — the BGP MULTI_EXIT_DISC attribute to set on the route (RouterOS 6).</summary>
        [TikProperty("bgp-med", WinboxLabel = "BGP MED", MaxRouterOs = "6")]
        public TikField<string?> BgpMed { get; set; }

        /// <summary>
        /// Gets the BGP origin that provided this route.
        /// </summary>
        [TikProperty("bgp-origin", WinboxLabel = "BGP Origin", MaxRouterOs = "6")]
        public TikField<string?> BgpOrigin { get; set; }

        /// <summary>bgp-prepend — how many times to prepend the own AS number to the AS path (RouterOS 6).</summary>
        [TikProperty("bgp-prepend", WinboxLabel = "BGP Prepend", MaxRouterOs = "6")]
        public TikField<string?> BgpPrepend { get; set; }

        /// <summary>blackhole — a blackhole route: matching packets are silently dropped (RouterOS 7; a presence flag, printed only when set).</summary>
        [TikProperty("blackhole", WinboxLabel = "Blackhole", IsPresenceFlag = true, MinRouterOs = "7")]
        public TikField<bool?> Blackhole { get; set; }

        /// <summary>The values of <see cref="CheckGateway"/>.</summary>
        public enum CheckGatewayType
        {
            /// <summary>arp</summary>
            [TikEnum("arp")] Arp,
            /// <summary>bfd</summary>
            [TikEnum("bfd")] Bfd,
            /// <summary>none</summary>
            [TikEnum("none")] None,
            /// <summary>ping</summary>
            [TikEnum("ping")] Ping,
        }

        /// <summary>check-gateway — how the router checks that the gateway is reachable; an unreachable gateway makes the route inactive.</summary>
        /// <seealso cref="CheckGatewayType"/>
        [TikProperty("check-gateway", WinboxLabel = "Check Gateway")]
        public TikField<CheckGatewayType?> CheckGateway { get; set; }

        /// <summary>
        /// Gets or sets the route's comment.
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether this route is currently disabled.
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>
        /// Gets or sets the distance of this route in hops. 
        /// </summary>
        [TikProperty("distance", WinboxLabel = "Distance")]
        public TikField<long?> Distance { get; set; }

        /// <summary>
        /// Gets or sets the destination address of the route.
        /// </summary>
        [TikProperty("dst-address", WinboxLabel = "Dst. Address")]
        public TikField<string?> DstAddress { get; set; }

        /// <summary>
        /// Gets or sets the gateway IP address of the route.
        /// </summary>
        [TikProperty("gateway", WinboxLabel = "Gateway")]
        public TikField<string?> Gateway { get; set; }

        /// <summary>
        /// Gets the preferred source address of this route.
        /// </summary>
        [TikProperty("pref-src", WinboxLabel = "Pref. Source", MinRouterOs = "7")]
        public TikField<string?> PrefSrc { get; set; }

        /// <summary>route-tag — the route tag (RouterOS 6).</summary>
        [TikProperty("route-tag", WinboxLabel = "Route Tag", MaxRouterOs = "6")]
        public TikField<string?> RouteTag { get; set; }

        /// <summary>
        /// Gets or sets the routing table this route belongs to (<c>main</c> unless set).
        /// </summary>
        /// <remarks>
        /// RouterOS 7 names the field <c>routing-table</c> and RouterOS 6 <c>routing-mark</c>, and each refuses the
        /// other name. It is read under whichever the router prints, and a route read with a mark is saved under that
        /// name again. Otherwise it is written as <c>routing-table</c>: RouterOS 6 prints no <c>routing-mark</c> for a
        /// route in the main table, so on RouterOS 6 giving a new route, or a main-table route, a mark is refused — unless
        /// <see cref="TikConnectionSetup.ValidateWrites"/> is on, which asks the router which name it takes (over a CLI
        /// transport; RouterOS 6 over the API cannot say).
        /// </remarks>
        [TikProperty("routing-table", AlternateNames = new[] { "routing-mark" }, WinboxLabel = "Routing Table", MinRouterOs = "7")]
        public TikField<string?> RoutingTable { get; set; }

        /// <summary>
        /// Gets or sets the scope of this route.
        /// </summary>
        [TikProperty("scope", WinboxLabel = "Scope")]
        public TikField<long?> Scope { get; set; }

        /// <summary>
        /// Gets or sets the target scope of this route.
        /// </summary>
        [TikProperty("target-scope", WinboxLabel = "Target Scope")]
        public TikField<long?> TargetScope { get; set; }

        /// <summary>type — the route type: <c>unicast</c>, <c>blackhole</c>, <c>prohibit</c> or <c>unreachable</c> (RouterOS 6).</summary>
        [TikProperty("type", WinboxLabel = "Type", MaxRouterOs = "6")]
        public TikField<string?> Type { get; set; }

        /// <summary>vrf-interface — the interface of another VRF through which the gateway is reached (route leaking, RouterOS 7).</summary>
        [TikProperty("vrf-interface", WinboxLabel = "VRF Interface", MinRouterOs = "7")]
        public TikField<string?> VrfInterface { get; set; }

        /// <summary>
        /// Gets a value indicating whether this route is currently active.
        /// </summary>
        [TikProperty("active", IsReadOnly = true, WinboxLabel = "active")]
        public TikField<bool?> Active { get; private set; }

        /// <summary>
        /// Gets a value indicating whether this route is a BGP route.
        /// </summary>
        [TikProperty("bgp", IsReadOnly = true)]
        public TikField<bool?> Bgp { get; private set; }

        /// <summary>bgp-mpls-vpn — <c>true</c> for a route learned from BGP/MPLS VPN.</summary>
        [TikProperty("bgp-mpls-vpn", IsReadOnly = true)]
        public TikField<bool?> BgpMplsVpn { get; private set; }

        /// <summary>bgp-weight — the route's BGP weight (RouterOS 6).</summary>
        [TikProperty("bgp-weight", IsReadOnly = true, WinboxLabel = "BGP Weight", MaxRouterOs = "6")]
        public TikField<string?> BgpWeight { get; private set; }

        /// <summary>
        /// Gets a value indicating whether this route is currently connected.
        /// </summary>
        [TikProperty("connect", IsReadOnly = true)]
        public TikField<bool?> Connect { get; private set; }

        /// <summary>dhcp — <c>true</c> for a route installed by the DHCPv6 client.</summary>
        [TikProperty("dhcp", IsReadOnly = true)]
        public TikField<bool?> Dhcp { get; private set; }

        /// <summary>
        /// Gets a value indicating whether this route is a dynamic route.
        /// </summary>
        /// <remarks>
        /// For dynamic routes most of the writeable properties cannot be set as they're set dynamically.<br/>
        /// This is, however, currently not reflected by the C# properties.
        /// </remarks>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>ecmp — <c>true</c> for an equal-cost multipath route.</summary>
        [TikProperty("ecmp", IsReadOnly = true, WinboxLabel = "ECMP")]
        public TikField<bool?> Ecmp { get; private set; }

        /// <summary>
        /// Gets the gateway status of this route.
        /// </summary>
        [TikProperty("gateway-status", IsReadOnly = true, MaxRouterOs = "6")]
        public TikField<string?> GatewayStatus { get; private set; }

        /// <summary>hw-offloaded — <c>true</c> when the route is offloaded to the switch chip.</summary>
        [TikProperty("hw-offloaded", IsReadOnly = true, WinboxLabel = "Hw Offloaded")]
        public TikField<bool?> HwOffloaded { get; private set; }

        /// <summary>immediate-gw — the gateway and interface the route actually forwards to, after recursive resolution.</summary>
        [TikProperty("immediate-gw", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> ImmediateGw { get; private set; }

        /// <summary>inactive — <c>true</c> when the route is not used for forwarding.</summary>
        [TikProperty("inactive", IsReadOnly = true, WinboxLabel = "inactive")]
        public TikField<bool?> Inactive { get; private set; }

        /// <summary>is-is — <c>true</c> for a route learned from IS-IS.</summary>
        [TikProperty("is-is", IsReadOnly = true)]
        public TikField<bool?> IsIs { get; private set; }

        /// <summary>modem — <c>true</c> for a route installed by an LTE/3G modem interface.</summary>
        [TikProperty("modem", IsReadOnly = true)]
        public TikField<bool?> Modem { get; private set; }

        /// <summary>ospf — <c>true</c> for a route learned from OSPFv3.</summary>
        [TikProperty("ospf", IsReadOnly = true)]
        public TikField<bool?> Ospf { get; private set; }

        /// <summary>ospf-metric — the route's OSPF metric (RouterOS 6).</summary>
        [TikProperty("ospf-metric", IsReadOnly = true, WinboxLabel = "OSPF Metric", MaxRouterOs = "6")]
        public TikField<string?> OspfMetric { get; private set; }

        /// <summary>ospf-type — the route's OSPF route type (RouterOS 6).</summary>
        [TikProperty("ospf-type", IsReadOnly = true, WinboxLabel = "OSPF Type", MaxRouterOs = "6")]
        public TikField<string?> OspfType { get; private set; }

        /// <summary>
        /// Gets the info from which peer (peer name as defined for the routing protocol) this route has been received.
        /// </summary>
        [TikProperty("received-from", IsReadOnly = true, WinboxLabel = "Received From", MaxRouterOs = "6")]
        public TikField<string?> ReceivedFrom { get; private set; }

        /// <summary>rip — <c>true</c> for a route learned from RIPng.</summary>
        [TikProperty("rip", IsReadOnly = true)]
        public TikField<bool?> Rip { get; private set; }

        /// <summary>slaac — <c>true</c> for a route installed from a router advertisement (SLAAC).</summary>
        [TikProperty("slaac", IsReadOnly = true)]
        public TikField<bool?> Slaac { get; private set; }

        /// <summary>
        /// Gets a value indicating whether this is a static route.
        /// </summary>
        [TikProperty("static", IsReadOnly = true)]
        public TikField<bool?> Static { get; private set; }

        /// <summary>unreachable — <c>true</c> when the gateway is unreachable (RouterOS 6).</summary>
        [TikProperty("unreachable", IsReadOnly = true)]
        public TikField<bool?> Unreachable { get; private set; }

        /// <summary>vpn — <c>true</c> for a VPN route.</summary>
        [TikProperty("vpn", IsReadOnly = true)]
        public TikField<bool?> Vpn { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => DstAddress.Value + " -> " + Gateway.Value;
    }
}
