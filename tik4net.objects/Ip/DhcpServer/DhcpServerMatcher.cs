namespace tik4net.Objects.Ip.DhcpServer
{
    /// <summary>
    /// /ip/dhcp-server/matcher — DHCP option matchers: a client whose request carries an option with a matching value gets
    /// addresses from a different pool or another option set.
    /// https://help.mikrotik.com/docs/display/ROS/DHCP
    /// </summary>
    [TikEntity("/ip/dhcp-server/matcher", MinRouterOs = "7")]
    public class DhcpServerMatcher
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the name other menus refer to the row by.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>address-pool — the pool a matching client gets its address from, or <c>static-only</c>.</summary>
        [TikProperty("address-pool", WinboxLabel = "Address Pool")]
        public TikField<string?> AddressPool { get; set; }

        /// <summary>code — the DHCP option code (1–254) or option name to match on.</summary>
        [TikProperty("code", WinboxLabel = "Code")]
        public TikField<string?> Code { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>The values of <see cref="MatchingType"/>.</summary>
        public enum MatchingTypeType
        {
            /// <summary>exact</summary>
            [TikEnum("exact")] Exact,
            /// <summary>substring</summary>
            [TikEnum("substring")] Substring,
        }

        /// <summary>matching-type — whether the option's value must equal <c>value</c> or only contain it. The router requires it on add.</summary>
        /// <seealso cref="MatchingTypeType"/>
        [TikProperty("matching-type", WinboxLabel = "Matching Type")]
        public TikField<MatchingTypeType?> MatchingType { get; set; }

        /// <summary>option-set — the option set a matching client is sent, or <c>none</c>.</summary>
        [TikProperty("option-set", WinboxLabel = "Option Set")]
        public TikField<string?> OptionSet { get; set; }

        /// <summary>server — the DHCP server the matcher applies to, or <c>all</c>.</summary>
        [TikProperty("server", WinboxLabel = "Server")]
        public TikField<string?> Server { get; set; }

        /// <summary>value — the value the option is compared with: a string in quotes, or <c>0x</c>-prefixed hex.</summary>
        [TikProperty("value", WinboxLabel = "Value")]
        public TikField<string?> Value { get; set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
