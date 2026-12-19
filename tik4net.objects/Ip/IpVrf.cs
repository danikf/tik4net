namespace tik4net.Objects.Ip
{
    /// <summary>
    /// /ip/vrf — Virtual Routing and Forwarding instances: a named routing table and the interfaces that belong to it.
    /// https://help.mikrotik.com/docs/display/ROS/Virtual+Routing+and+Forwarding+-+VRF
    /// </summary>
    [TikEntity("/ip/vrf", IsOrdered = true, MinRouterOs = "7")]
    public class IpVrf
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the VRF's name, which is also the name of its routing table.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>interfaces — the interfaces (or interface lists) that belong to the VRF.</summary>
        [TikProperty("interfaces", WinboxLabel = "Interfaces")]
        public TikField<TikValueList<string>?> Interfaces { get; set; }

        /// <summary>builtin — <c>true</c> for the built-in <c>main</c> VRF.</summary>
        [TikProperty("builtin", IsReadOnly = true, WinboxLabel = "builtin")]
        public TikField<bool?> Builtin { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
