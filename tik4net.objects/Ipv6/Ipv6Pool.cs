using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/pool — IPv6 address pools: a prefix the router hands out in pieces of <c>prefix-length</c>, to DHCPv6 prefix
    /// delegation or to addresses taken with <c>from-pool</c>.
    /// https://help.mikrotik.com/docs/display/ROS/IP+Pools
    /// </summary>
    [TikEntity("/ipv6/pool")]
    public class Ipv6Pool
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name: the pool's name, by which DHCP servers, PPP profiles and other pools refer to it.
        /// </summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>from-pool — the pool this one is carved from (RouterOS 7.22 and later).</summary>
        [TikProperty("from-pool", WinboxLabel = "From Pool", MinRouterOs = "7.22")]
        public TikField<string?> FromPool { get; set; }

        /// <summary>prefix — the prefix the pool hands out pieces of (<c>2001:db8::/48</c>).</summary>
        [TikProperty("prefix", WinboxLabel = "Prefix")]
        public TikField<string?> Prefix { get; set; }

        /// <summary>prefix-length — the length of each piece handed out (<c>64</c>: /64 prefixes).</summary>
        [TikProperty("prefix-length", DefaultValue = "64", WinboxLabel = "Prefix Length")]
        public TikField<int?> PrefixLength { get; set; }

        /// <summary>actual-prefix — the prefix in effect, for a pool carved from another (RouterOS 7.22 and later).</summary>
        [TikProperty("actual-prefix", IsReadOnly = true, WinboxLabel = "Actual Prefix", MinRouterOs = "7.22")]
        public TikField<string?> ActualPrefix { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>expires-after — when a dynamic pool (from a DHCPv6 client) expires (RouterOS 6).</summary>
        [TikProperty("expires-after", IsReadOnly = true, MaxRouterOs = "6")]
        public TikField<TikDuration?> ExpiresAfter { get; private set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <summary>preferred-lifetime — the preferred lifetime of the prefix of a dynamic pool (RouterOS 7).</summary>
        [TikProperty("preferred-lifetime", IsReadOnly = true, WinboxLabel = "Preferred Lifetime", MinRouterOs = "7")]
        public TikField<TikDuration?> PreferredLifetime { get; private set; }

        /// <summary>valid-lifetime — the valid lifetime of the prefix of a dynamic pool (RouterOS 7).</summary>
        [TikProperty("valid-lifetime", IsReadOnly = true, WinboxLabel = "Valid Lifetime", MinRouterOs = "7")]
        public TikField<TikDuration?> ValidLifetime { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
