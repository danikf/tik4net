namespace tik4net.Objects.Ipv6.Nd
{
    /// <summary>
    /// /ipv6/nd/prefix — the prefixes advertised in router advertisements, per interface; the router adds one dynamically for each
    /// address with <c>advertise=yes</c>.
    /// https://help.mikrotik.com/docs/display/ROS/IPv6+Neighbor+Discovery
    /// </summary>
    [TikEntity("/ipv6/nd/prefix")]
    public class Ipv6NdPrefix
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>6to4-interface — a 6to4 interface whose address supplies the prefix, or <c>none</c>.</summary>
        [TikProperty("6to4-interface", WinboxLabel = "6to4 Interface")]
        public TikField<string?> SixToFourInterface { get; set; }

        /// <summary>autonomous — the A flag: hosts may build addresses from the prefix (SLAAC).</summary>
        [TikProperty("autonomous", DefaultValue = "yes", WinboxLabel = "Autonomous")]
        public TikField<bool?> Autonomous { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>dhcp6-pd-preferred — whether the prefix is marked as preferred for DHCPv6 prefix delegation (RFC 9762; RouterOS 7.22 and later).</summary>
        [TikProperty("dhcp6-pd-preferred", MinRouterOs = "7.22")]
        public TikField<bool?> Dhcp6PdPreferred { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>interface — the interface the prefix is advertised on.</summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>on-link — the L flag: addresses of the prefix are on the link.</summary>
        [TikProperty("on-link", DefaultValue = "yes", WinboxLabel = "On Link")]
        public TikField<bool?> OnLink { get; set; }

        /// <summary>preferred-lifetime — the preferred lifetime advertised for the prefix, or <c>infinity</c>.</summary>
        [TikProperty("preferred-lifetime", DefaultValue = "1w", WinboxLabel = "Preferred Lifetime")]
        public TikField<TikDuration?> PreferredLifetime { get; set; }

        /// <summary>prefix — the prefix advertised.</summary>
        [TikProperty("prefix", WinboxLabel = "Prefix")]
        public TikField<string?> Prefix { get; set; }

        /// <summary>valid-lifetime — the valid lifetime advertised for the prefix, or <c>infinity</c>.</summary>
        [TikProperty("valid-lifetime", DefaultValue = "4w2d", WinboxLabel = "Valid Lifetime")]
        public TikField<TikDuration?> ValidLifetime { get; set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>invalid — &lt;c&gt;true&lt;/c&gt; when the row's configuration cannot take effect, for example because its interface does not exist.</summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Prefix.Value;
    }
}
