namespace tik4net.Objects.Routing
{
    /// <summary>
    /// /routing/id — router ids: per VRF, the id that OSPF and BGP use, set explicitly or chosen from an address (RouterOS 7).
    /// https://help.mikrotik.com/docs/display/ROS/Routing
    /// </summary>
    [TikEntity("/routing/id", MinRouterOs = "7")]
    public class RoutingId
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the router id's name, which OSPF and BGP instances refer to.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>id — the router id (an IPv4-formatted 32-bit number) that OSPF and BGP use in this VRF.</summary>
        [TikProperty("id", WinboxLabel = "ID")]
        public TikField<string?> RouterId { get; set; }

        /// <summary>The values of <see cref="SelectDynamicId"/>.</summary>
        public enum SelectDynamicIdType
        {
            /// <summary>any</summary>
            [TikEnum("any")] Any,
            /// <summary>only-static</summary>
            [TikEnum("only-static")] OnlyStatic,
            /// <summary>only-loopback</summary>
            [TikEnum("only-loopback")] OnlyLoopback,
            /// <summary>only-vrf</summary>
            [TikEnum("only-vrf")] OnlyVrf,
            /// <summary>only-active</summary>
            [TikEnum("only-active")] OnlyActive,
            /// <summary>lowest</summary>
            [TikEnum("lowest")] Lowest,
        }

        /// <summary>select-dynamic-id — which addresses the id may be chosen from when <c>id</c> is not set.</summary>
        /// <seealso cref="SelectDynamicIdType"/>
        [TikProperty("select-dynamic-id", WinboxLabel = "Select Dynamic ID")]
        public TikField<TikValueList<SelectDynamicIdType>?> SelectDynamicId { get; set; }

        /// <summary>select-from-vrf — the VRF whose addresses the id is chosen from.</summary>
        [TikProperty("select-from-vrf", WinboxLabel = "Select From VRF")]
        public TikField<string?> SelectFromVrf { get; set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>dynamic-id — the id the router chose.</summary>
        [TikProperty("dynamic-id", IsReadOnly = true, WinboxLabel = "Dynamic ID")]
        public TikField<string?> DynamicId { get; private set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
