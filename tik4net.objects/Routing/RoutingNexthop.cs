namespace tik4net.Objects.Routing
{
    /// <summary>
    /// /routing/nexthop — the next hops the routing table resolved: gateway, the interface it resolves to, and the routes that
    /// use it (read-only, RouterOS 7).
    /// https://help.mikrotik.com/docs/display/ROS/Routing
    /// </summary>
    [TikEntity("/routing/nexthop", SupportedOperations = TikEntityOperations.None, MinRouterOs = "7")]
    public class RoutingNexthop
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>address — the next hop: a gateway address or an interface.</summary>
        [TikProperty("address", IsReadOnly = true, WinboxLabel = "Address")]
        public TikField<string?> Address { get; private set; }

        /// <summary>afi — the address family (<c>ip</c>, <c>ipv6</c>, <c>link</c>).</summary>
        [TikProperty("afi", IsReadOnly = true, WinboxLabel = "AFI")]
        public TikField<string?> Afi { get; private set; }

        /// <summary>bgp-vpn — <c>true</c> for a next hop of BGP VPN routes.</summary>
        [TikProperty("bgp-vpn", IsReadOnly = true)]
        public TikField<bool?> BgpVpn { get; private set; }

        /// <summary>check-gateway — the gateway check in use.</summary>
        [TikProperty("check-gateway", IsReadOnly = true, WinboxLabel = "Check Gateway")]
        public TikField<string?> CheckGateway { get; private set; }

        /// <summary>gw-check-ok — <c>true</c> when the gateway check passes.</summary>
        [TikProperty("gw-check-ok", IsReadOnly = true)]
        public TikField<bool?> GwCheckOk { get; private set; }

        /// <summary>gw-state — the gateway check state.</summary>
        [TikProperty("gw-state", IsReadOnly = true)]
        public TikField<string?> GwState { get; private set; }

        /// <summary>hops — the hops the next hop resolves through.</summary>
        [TikProperty("hops", IsReadOnly = true)]
        public TikField<string?> Hops { get; private set; }

        /// <summary>immediate-gw.address — the immediate gateway the next hop resolved to.</summary>
        [TikProperty("immediate-gw.address", IsReadOnly = true)]
        public TikField<string?> ImmediateGwAddress { get; private set; }

        /// <summary>immediate-gw.blackhole — <c>true</c> when it resolved to a blackhole.</summary>
        [TikProperty("immediate-gw.blackhole", IsReadOnly = true)]
        public TikField<bool?> ImmediateGwBlackhole { get; private set; }

        /// <summary>immediate-gw.flap-count — how often the immediate gateway changed.</summary>
        [TikProperty("immediate-gw.flap-count", IsReadOnly = true)]
        public TikField<long?> ImmediateGwFlapCount { get; private set; }

        /// <summary>immediate-gw.interface-idx — the index of the immediate gateway's interface.</summary>
        [TikProperty("immediate-gw.interface-idx", IsReadOnly = true)]
        public TikField<long?> ImmediateGwInterfaceIdx { get; private set; }

        /// <summary>immediate-gw.mpls-label — the MPLS label towards the immediate gateway.</summary>
        [TikProperty("immediate-gw.mpls-label", IsReadOnly = true)]
        public TikField<long?> ImmediateGwMplsLabel { get; private set; }

        /// <summary>immediate-gw.mpls-peer-id — the MPLS peer of the immediate gateway.</summary>
        [TikProperty("immediate-gw.mpls-peer-id", IsReadOnly = true)]
        public TikField<long?> ImmediateGwMplsPeerId { get; private set; }

        /// <summary>immediate-gw.weight — the ECMP weight of the immediate gateway.</summary>
        [TikProperty("immediate-gw.weight", IsReadOnly = true)]
        public TikField<long?> ImmediateGwWeight { get; private set; }

        /// <summary>interface-ok — <c>true</c> when the interface is up.</summary>
        [TikProperty("interface-ok", IsReadOnly = true, WinboxLabel = "Interface Ok")]
        public TikField<bool?> InterfaceOk { get; private set; }

        /// <summary>links — the routes linked to the next hop.</summary>
        [TikProperty("links", IsReadOnly = true)]
        public TikField<string?> Links { get; private set; }

        /// <summary>prev-reachable — whether the next hop was reachable before the last change.</summary>
        [TikProperty("prev-reachable", IsReadOnly = true)]
        public TikField<string?> PrevReachable { get; private set; }

        /// <summary>reachable — <c>true</c> when the next hop is reachable.</summary>
        [TikProperty("reachable", IsReadOnly = true, WinboxLabel = "Reachable")]
        public TikField<bool?> Reachable { get; private set; }

        /// <summary>routes — how many routes use the next hop.</summary>
        [TikProperty("routes", IsReadOnly = true)]
        public TikField<long?> Routes { get; private set; }

        /// <summary>scope — the next hop's scope.</summary>
        [TikProperty("scope", IsReadOnly = true, WinboxLabel = "Scope")]
        public TikField<long?> Scope { get; private set; }

        /// <summary>target-scope — the next hop's target scope.</summary>
        [TikProperty("target-scope", IsReadOnly = true, WinboxLabel = "Target Scope")]
        public TikField<long?> TargetScope { get; private set; }

        /// <summary>unresolved — <c>true</c> when the next hop does not resolve.</summary>
        [TikProperty("unresolved", IsReadOnly = true, WinboxLabel = "Unresolved")]
        public TikField<bool?> Unresolved { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Address.Value;
    }
}
