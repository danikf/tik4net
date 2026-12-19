using tik4net.Objects.Ip.DhcpServer;

namespace tik4net.Objects.Ipv6.DhcpServer
{
    /// <summary>
    /// /ipv6/dhcp-server/binding — the DHCPv6 server's bindings (leases): a prefix or address given to a client identified by
    /// its DUID and IAID; dynamic ones can be made static.
    /// https://help.mikrotik.com/docs/display/ROS/DHCP
    /// </summary>
    [TikEntity("/ipv6/dhcp-server/binding")]
    public class Ipv6DhcpServerBinding
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>address — the delegated prefix or the address given.</summary>
        [TikProperty("address", WinboxLabel = "Address")]
        public TikField<string?> Address { get; set; }

        /// <summary>address-lists — the firewall address lists the binding's prefix is added to (RouterOS 7).</summary>
        [TikProperty("address-lists")]
        public TikField<TikValueList<string>?> AddressLists { get; set; }

        /// <summary>allow-dual-stack-queue — whether the binding's rate limit shares one simple queue with the client's IPv4 lease.</summary>
        [TikProperty("allow-dual-stack-queue", DefaultValue = "yes", WinboxLabel = "Allow Dual Stack Queue")]
        public TikField<bool?> AllowDualStackQueue { get; set; }

        /// <summary>
        /// comment: Short description of the client
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>dhcp-option — the DHCPv6 options sent to this client (RouterOS 7).</summary>
        [TikProperty("dhcp-option")]
        public TikField<TikValueList<string>?> DhcpOption { get; set; }

        /// <summary>
        /// disabled: 
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>duid — the client's DUID, which with <c>iaid</c> identifies the binding.</summary>
        [TikProperty("duid", WinboxLabel = "DUID")]
        public TikField<string?> Duid { get; set; }

        /// <summary>The values of <see cref="IaType"/>.</summary>
        public enum IaTypeType
        {
            /// <summary>na</summary>
            [TikEnum("na")] Na,
            /// <summary>pd</summary>
            [TikEnum("pd")] Pd,
        }

        /// <summary>ia-type — what the binding gives: <c>pd</c> a delegated prefix, <c>na</c> an address (RouterOS 7).</summary>
        /// <seealso cref="IaTypeType"/>
        [TikProperty("ia-type", MinRouterOs = "7")]
        public TikField<IaTypeType?> IaType { get; set; }

        /// <summary>iaid — the client's Identity Association id. The router requires it on add.</summary>
        [TikProperty("iaid", WinboxLabel = "IAID")]
        public TikField<long?> Iaid { get; set; }

        /// <summary>insert-queue-before — where the binding's simple queue is placed: <c>first</c>, <c>bottom</c> or before a named queue.</summary>
        [TikProperty("insert-queue-before", WinboxLabel = "Insert Queue Before")]
        public TikField<string?> InsertQueueBefore { get; set; }

        /// <summary>life-time — the binding's lifetime.</summary>
        [TikProperty("life-time", DefaultValue = "3d", WinboxLabel = "Life Time")]
        public TikField<TikDuration?> LifeTime { get; set; }

        /// <summary>parent-queue — the parent of the binding's simple queue, or <c>none</c>.</summary>
        [TikProperty("parent-queue", WinboxLabel = "Parent Queue", MinRouterOs = "7")]
        public TikField<string?> ParentQueue { get; set; }

        /// <summary>prefix-pool — the pool a static binding takes its prefix from (RouterOS 7).</summary>
        [TikProperty("prefix-pool", WinboxLabel = "Prefix Pool")]
        public TikField<string?> PrefixPool { get; set; }

        /// <summary>queue-type — the queue type of the binding's simple queue (RouterOS 7).</summary>
        [TikProperty("queue-type", WinboxLabel = "Queue Type", MinRouterOs = "7")]
        public TikField<string?> QueueType { get; set; }

        /// <summary>
        /// rate-limit: Sets rate limit for active lease. Format is: rx-rate[/tx-rate] [rx-burst-rate[/tx-burst-rate] [rx-burst-threshold[/tx-burst-threshold] [rx-burst-time[/tx-burst-time]]]]. All rates should be numbers with optional 'k' (1,000s) or 'M' (1,000,000s). If tx-rate is not specified, rx-rate is as tx-rate too. Same goes for tx-burst-rate and tx-burst-threshold and tx-burst-time. If both rx-burst-threshold and tx-burst-threshold are not specified (but burst-rate is specified), rx-rate and tx-rate is used as burst thresholds. If both rx-burst-time and tx-burst-time are not specified, 1s is used as default
        /// </summary>
        [TikProperty("rate-limit", WinboxLabel = "Rate Limit")]
        public TikField<string?> RateLimit { get; set; }

        /// <summary>
        /// server: Server name which serves this client
        /// </summary>
        [TikProperty("server", WinboxLabel = "Server")]
        public TikField<string?> Server { get; set; }

        /// <summary>
        /// active-server: Actual dhcp server, which serves this client
        /// </summary>
        [TikProperty("active-server", IsReadOnly = true, WinboxLabel = "Active Server")]
        public TikField<string?> ActiveServer { get; private set; }

        /// <summary>client-address — the address the client sent its request from.</summary>
        [TikProperty("client-address", IsReadOnly = true, WinboxLabel = "Client Address")]
        public TikField<string?> ClientAddress { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>
        /// expires-after: Time until lease expires
        /// </summary>
        [TikProperty("expires-after", IsReadOnly = true, WinboxLabel = "Expires After")]
        public TikField<TikDuration?> ExpiresAfter { get; private set; }

        /// <summary>fqdn — the client's FQDN, when it sent one (RouterOS 7).</summary>
        [TikProperty("fqdn", IsReadOnly = true, WinboxLabel = "FQDN", MinRouterOs = "7.22")]
        public TikField<string?> Fqdn { get; private set; }

        /// <summary>invalid — &lt;c&gt;true&lt;/c&gt; when the row's configuration cannot take effect, for example because its interface does not exist.</summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <summary>last-seen — how long ago the client was last heard.</summary>
        [TikProperty("last-seen", IsReadOnly = true, WinboxLabel = "Last Seen")]
        public TikField<TikDuration?> LastSeen { get; private set; }

        /// <summary>
        /// radius: Shows if this dynamic lease is authenticated by RADIUS or not
        /// </summary>
        [TikProperty("radius", IsReadOnly = true, WinboxLabel = "radius")]
        public TikField<bool?> Radius { get; private set; }

        /// <summary>reconfigure-key — the reconfigure key given to the client (RouterOS 7).</summary>
        [TikProperty("reconfigure-key", IsReadOnly = true, WinboxLabel = "Reconfigure Key", MinRouterOs = "7")]
        public TikField<string?> ReconfigureKey { get; private set; }

        /// <summary>reconfigure-last-sent — when the last Reconfigure message was sent (RouterOS 7).</summary>
        [TikProperty("reconfigure-last-sent", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> ReconfigureLastSent { get; private set; }

        /// <summary>reconfigure-status — the state of the last Reconfigure exchange (RouterOS 7).</summary>
        [TikProperty("reconfigure-status", IsReadOnly = true, WinboxLabel = "Reconfigure Status", MinRouterOs = "7")]
        public TikField<string?> ReconfigureStatus { get; private set; }

        /// <summary>status — the binding's state (<c>waiting</c>, <c>offered</c>, <c>bound</c>).</summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status")]
        public TikField<string?> Status { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Address.Value;
    }
}
