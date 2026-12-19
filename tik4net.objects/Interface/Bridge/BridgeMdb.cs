namespace tik4net.Objects.Interface.Bridge
{
    /// <summary>
    /// /interface/bridge/mdb — the bridge multicast database: which multicast group is forwarded to which bridge ports,
    /// learned by IGMP/MLD snooping or added statically.
    /// https://help.mikrotik.com/docs/display/ROS/Bridge+IGMP%2FMLD+snooping
    /// </summary>
    [TikEntity("/interface/bridge/mdb")]
    public class BridgeMdb
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>bridge — the bridge whose multicast database the entry is in.</summary>
        [TikProperty("bridge", WinboxLabel = "Bridge")]
        public TikField<string?> Bridge { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment", MinRouterOs = "7")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled", MinRouterOs = "7")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>group — the multicast group: an IPv4 or IPv6 group address, or a multicast MAC address.</summary>
        [TikProperty("group", WinboxLabel = "Group")]
        public TikField<string?> Group { get; set; }

        /// <summary>interface — the bridge (RouterOS 6 spelling of the menu's bridge field).</summary>
        [TikProperty("interface", WinboxLabel = "Interface", MinRouterOs = "7")]
        public TikField<string?> Interface { get; set; }

        /// <summary>ports — the bridge ports the group is forwarded to.</summary>
        [TikProperty("ports", WinboxLabel = "Ports", MaxRouterOs = "6")]
        public TikField<TikValueList<string>?> Ports { get; set; }

        /// <summary>vid — the VLAN the entry belongs to, on a bridge with VLAN filtering.</summary>
        [TikProperty("vid", WinboxLabel = "VID")]
        public TikField<int?> Vid { get; set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>invalid — &lt;c&gt;true&lt;/c&gt; when the row's configuration cannot take effect, for example because its interface does not exist.</summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <summary>on-interface — the bridge port a dynamic entry was learned on.</summary>
        [TikProperty("on-interface", IsReadOnly = true, WinboxLabel = "On Interface", MinRouterOs = "7")]
        public TikField<string?> OnInterface { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Group.Value + " " + Ports.Value;
    }
}
