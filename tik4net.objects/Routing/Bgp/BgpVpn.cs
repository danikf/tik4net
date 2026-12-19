namespace tik4net.Objects.Routing.Bgp
{
    /// <summary>
    /// /routing/bgp/vpn — BGP/MPLS L3VPN (RFC 4364): per VRF, the route distinguisher, the import and export route targets and
    /// the route filters (RouterOS 7).
    /// https://help.mikrotik.com/docs/display/ROS/BGP
    /// </summary>
    [TikEntity("/routing/bgp/vpn", MinRouterOs = "7")]
    public class BgpVpn
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the VPN's name.</summary>
        [TikProperty("name")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>export.filter-chain — the routing filter chain applied to the VRF's routes exported to VPN.</summary>
        [TikProperty("export.filter-chain")]
        public TikField<string?> ExportFilterChain { get; set; }

        /// <summary>export.filter-select — the routing filter chain that selects which of the VRF's routes are exported.</summary>
        [TikProperty("export.filter-select")]
        public TikField<string?> ExportFilterSelect { get; set; }

        /// <summary>The values of <see cref="ExportRedistribute"/>.</summary>
        public enum ExportRedistributeType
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
            /// <summary>slaac</summary>
            [TikEnum("slaac")] Slaac,
        }

        /// <summary>export.redistribute — the route origins of the VRF exported to VPN.</summary>
        /// <seealso cref="ExportRedistributeType"/>
        [TikProperty("export.redistribute")]
        public TikField<TikValueList<ExportRedistributeType>?> ExportRedistribute { get; set; }

        /// <summary>export.route-targets — the route targets attached to exported routes (<c>65000:1</c>).</summary>
        [TikProperty("export.route-targets")]
        public TikField<TikValueList<string>?> ExportRouteTargets { get; set; }

        /// <summary>import.filter-chain — the routing filter chain applied to VPN routes imported into the VRF.</summary>
        [TikProperty("import.filter-chain")]
        public TikField<string?> ImportFilterChain { get; set; }

        /// <summary>import.route-targets — the route targets whose VPN routes are imported into the VRF.</summary>
        [TikProperty("import.route-targets")]
        public TikField<TikValueList<string>?> ImportRouteTargets { get; set; }

        /// <summary>instance — the BGP instance the VPN is announced by.</summary>
        [TikProperty("instance", WinboxLabel = "Instance")]
        public TikField<string?> Instance { get; set; }

        /// <summary>The values of <see cref="LabelAllocationPolicy"/>.</summary>
        public enum LabelAllocationPolicyType
        {
            /// <summary>per-prefix</summary>
            [TikEnum("per-prefix")] PerPrefix,
            /// <summary>per-vrf</summary>
            [TikEnum("per-vrf")] PerVrf,
        }

        /// <summary>label-allocation-policy — whether an MPLS label is allocated per prefix or per VRF.</summary>
        /// <seealso cref="LabelAllocationPolicyType"/>
        [TikProperty("label-allocation-policy", WinboxLabel = "Label Allocation Policy")]
        public TikField<LabelAllocationPolicyType?> LabelAllocationPolicy { get; set; }

        /// <summary>route-distinguisher — the route distinguisher of the VRF's routes (<c>65000:1</c>).</summary>
        [TikProperty("route-distinguisher", WinboxLabel = "Route Distinguisher")]
        public TikField<string?> RouteDistinguisher { get; set; }

        /// <summary>vrf — the VRF the VPN serves.</summary>
        [TikProperty("vrf", WinboxLabel = "VRF")]
        public TikField<string?> Vrf { get; set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
