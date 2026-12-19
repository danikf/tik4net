namespace tik4net.Objects.Interface.Bridge
{
    /// <summary>
    /// /interface/bridge/msti — MSTP instances of a bridge: an instance id, the VLANs it carries and the bridge priority in it.
    /// https://help.mikrotik.com/docs/display/ROS/Spanning+Tree+Protocol
    /// </summary>
    [TikEntity("/interface/bridge/msti")]
    public class BridgeMsti
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>bridge — the bridge (with <c>protocol-mode=mstp</c>) the instance belongs to.</summary>
        [TikProperty("bridge", WinboxLabel = "Bridge")]
        public TikField<string?> Bridge { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>identifier — the MST instance id (1–31).</summary>
        [TikProperty("identifier", WinboxLabel = "Identifier")]
        public TikField<int?> Identifier { get; set; }

        /// <summary>priority — the bridge priority in this instance, a multiple of 0x1000; the router spells it in hex and the value is written back in hex.</summary>
        [TikProperty("priority", DefaultValue = "0x8000", WinboxLabel = "Priority")]
        public TikField<TikHexNumber?> Priority { get; set; }

        /// <summary>vlan-mapping — the VLANs the instance carries (<c>10,20-30</c>).</summary>
        [TikProperty("vlan-mapping", WinboxLabel = "VLAN Mapping")]
        public TikField<TikValueList<TikNumberRange>?> VlanMapping { get; set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Bridge.Value + " " + Identifier.Value;
    }
}
