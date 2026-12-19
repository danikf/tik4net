using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/dhcp-server — DHCPv6 servers: per interface, prefix delegation (and addresses) from an IPv6 pool.
    /// The leases are <see cref="tik4net.Objects.Ipv6.DhcpServer.Ipv6DhcpServerBinding"/>.
    /// https://help.mikrotik.com/docs/display/ROS/DHCP
    /// </summary>
    [TikEntity("/ipv6/dhcp-server")]
    public class Ipv6DhcpServer
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name: Reference name
        /// </summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>add-dns-entries — whether bindings with a client FQDN get a DNS static entry (RouterOS 7.22 and later).</summary>
        [TikProperty("add-dns-entries", MinRouterOs = "7.22")]
        public TikField<bool?> AddDnsEntries { get; set; }

        /// <summary>add-dns-entries-suffix — the domain suffix of the DNS entries added for bindings (RouterOS 7.22 and later).</summary>
        [TikProperty("add-dns-entries-suffix", MinRouterOs = "7.22")]
        public TikField<string?> AddDnsEntriesSuffix { get; set; }

        /// <summary>address-lists — the firewall address lists a client's delegated prefix is added to (RouterOS 7).</summary>
        [TikProperty("address-lists", MinRouterOs = "7")]
        public TikField<TikValueList<string>?> AddressLists { get; set; }

        /// <summary>address-pool — the IPv6 pool addresses (IA_NA) are given from, or <c>static-only</c> (RouterOS 6; its CLI asks for it on add, the API does not).</summary>
        [TikProperty("address-pool", DefaultValue = "static-only", WinboxLabel = "Address Pool")]
        public TikField<string?> AddressPool { get; set; }

        /// <summary>allow-dual-stack-queue — whether a binding with a rate limit shares one simple queue with the client's IPv4 lease.</summary>
        [TikProperty("allow-dual-stack-queue", DefaultValue = "yes", WinboxLabel = "Allow Dual Stack Queue")]
        public TikField<bool?> AllowDualStackQueue { get; set; }

        /// <summary>binding-script — a script run when a binding is added or removed.</summary>
        [TikProperty("binding-script", WinboxLabel = "Binding Script")]
        public TikField<string?> BindingScript { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>dhcp-option — the DHCPv6 options (<see cref="tik4net.Objects.Ipv6.DhcpServer.Ipv6DhcpServerOption"/> names) sent to clients.</summary>
        [TikProperty("dhcp-option")]
        public TikField<TikValueList<string>?> DhcpOption { get; set; }

        /// <summary>
        /// disabled: Whether DHCP server is disabled or not
        /// </summary>
        [TikProperty("disabled", DefaultValue = "no")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>ignore-ia-na-bindings — whether address (IA_NA) requests are ignored, so the server only delegates prefixes (RouterOS 7).</summary>
        [TikProperty("ignore-ia-na-bindings", WinboxLabel = "Ignore IA-NA Bindings", MinRouterOs = "7")]
        public TikField<bool?> IgnoreIaNaBindings { get; set; }

        /// <summary>insert-queue-before — where the dynamic simple queues of bindings are placed: <c>first</c>, <c>bottom</c> or before a named queue.</summary>
        [TikProperty("insert-queue-before", WinboxLabel = "Insert Queue Before")]
        public TikField<string?> InsertQueueBefore { get; set; }

        /// <summary>
        /// interface: Interface on which server will be running.
        /// </summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>
        /// lease-time: The time that a client may use the assigned address. The client will try to renew this address after a half of this time and will request a new address after time limit expires.
        /// </summary>
        [TikProperty("lease-time", DefaultValue = "30m", WinboxLabel = "Lease Time")]
        public TikField<TikDuration?> LeaseTime { get; set; }

        /// <summary>parent-queue — the parent of the dynamic simple queues of bindings, or <c>none</c>.</summary>
        [TikProperty("parent-queue", WinboxLabel = "Parent Queue")]
        public TikField<string?> ParentQueue { get; set; }

        /// <summary>preference — the server preference sent to clients (0–255): a client picks the server with the highest.</summary>
        [TikProperty("preference")]
        public TikField<int?> Preference { get; set; }

        /// <summary>prefix-pool — the IPv6 pool prefixes are delegated from, or <c>static-only</c> (RouterOS 7).</summary>
        [TikProperty("prefix-pool", WinboxLabel = "Prefix Pool", MinRouterOs = "7")]
        public TikField<string?> PrefixPool { get; set; }

        /// <summary>rapid-commit — whether the server answers a Solicit with Rapid Commit directly with a Reply.</summary>
        [TikProperty("rapid-commit", DefaultValue = "yes", WinboxLabel = "Rapid Commit")]
        public TikField<bool?> RapidCommit { get; set; }

        /// <summary>route-distance — the distance of the routes the server adds towards delegated prefixes.</summary>
        [TikProperty("route-distance", WinboxLabel = "Route Distance")]
        public TikField<int?> RouteDistance { get; set; }

        /// <summary>
        /// use-radius: Whether to use RADIUS server for dynamic leases
        /// </summary>
        [TikProperty("use-radius", DefaultValue = "no", WinboxLabel = "Use RADIUS")]
        public TikField<bool?> UseRadius { get; set; }

        /// <summary>use-reconfigure — whether the server sends Reconfigure messages to its clients (RouterOS 7).</summary>
        [TikProperty("use-reconfigure", WinboxLabel = "Use Reconfigure", MinRouterOs = "7")]
        public TikField<bool?> UseReconfigure { get; set; }

        /// <summary>duid — the server's DUID.</summary>
        [TikProperty("duid", IsReadOnly = true)]
        public TikField<string?> Duid { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>invalid — &lt;c&gt;true&lt;/c&gt; when the row's configuration cannot take effect, for example because its interface does not exist.</summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
