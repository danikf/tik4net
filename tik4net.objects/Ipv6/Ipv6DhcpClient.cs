using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/dhcp-client — DHCPv6 clients: per interface, a request for an address and/or a delegated prefix (put into a pool)
    /// from an upstream DHCPv6 server.
    /// https://help.mikrotik.com/docs/display/ROS/DHCP
    /// </summary>
    [TikEntity("/ipv6/dhcp-client")]
    public class Ipv6DhcpClient
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>accept-prefix-without-address — accept prefix even if no address was offered (applied only if both address and prefix were requested).</summary>
        [TikProperty("accept-prefix-without-address", WinboxLabel = "Accept Prefix Without Address", MinRouterOs = "7")]
        public TikField<bool?> AcceptPrefixWithoutAddress { get; set; }

        /// <summary>
        /// Mode of adding default route. See <see cref="Ipv6DhcpClient.AddDefaultRoute"/>.
        /// </summary>
        public enum AddDefaultRouteType
        {
            /// <summary>
            /// yes - adds classless route if received, if not then add default route (old behavior)
            /// </summary>
            [TikEnum("yes")]
            Yes,

            /// <summary>
            /// no - does not install the route(s) received from the DHCP server.
            /// </summary>
            [TikEnum("no")]
            No,

        }

        /// <summary>
        /// add-default-route: Whether to install default route in routing table received from dhcp server. By default RouterOS client complies to RFC and ignores option 3 if classless option 121 is received. To force client not to ignore option 3 set special-classless. This parameter is available in v6rc12+
        /// yes - adds classless route if received, if not then add default route(old behavior)
        /// special-classless - adds both classless route if received and default route(MS style)
		/// </summary>
        [TikProperty("add-default-route", DefaultValue = "yes", WinboxLabel = "Add Default Route")]
        public TikField<AddDefaultRouteType?> AddDefaultRoute { get; set; }

        /// <summary>allow-reconfigure — whether the client accepts Reconfigure messages from the server (RouterOS 7).</summary>
        [TikProperty("allow-reconfigure", MinRouterOs = "7")]
        public TikField<bool?> AllowReconfigure { get; set; }

        /// <summary>The values of <see cref="CheckGateway"/>.</summary>
        public enum CheckGatewayType
        {
            /// <summary>arp</summary>
            [TikEnum("arp")] Arp,
            /// <summary>bfd</summary>
            [TikEnum("bfd")] Bfd,
            /// <summary>none</summary>
            [TikEnum("none")] None,
            /// <summary>ping</summary>
            [TikEnum("ping")] Ping,
        }

        /// <summary>check-gateway — how the client checks the gateway of the default route it adds (RouterOS 7).</summary>
        /// <seealso cref="CheckGatewayType"/>
        [TikProperty("check-gateway", WinboxLabel = "Check Gateway", MinRouterOs = "7")]
        public TikField<CheckGatewayType?> CheckGateway { get; set; }

        /// <summary>
        /// comment: Short description of the client
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>custom-duid — used as client DUID, overrides use-interface-duid.</summary>
        [TikProperty("custom-duid", MinRouterOs = "7")]
        public TikField<string?> CustomDuid { get; set; }

        /// <summary>custom-iana-id — the IAID to use for the address request instead of the generated one (RouterOS 7).</summary>
        [TikProperty("custom-iana-id", WinboxLabel = "Custom IANA ID", MinRouterOs = "7")]
        public TikField<long?> CustomIanaId { get; set; }

        /// <summary>custom-iapd-id — the IAID to use for the prefix request instead of the generated one (RouterOS 7).</summary>
        [TikProperty("custom-iapd-id", WinboxLabel = "Custom IAPD ID", MinRouterOs = "7")]
        public TikField<long?> CustomIapdId { get; set; }

        /// <summary>
        /// default-route-distance: Distance of default route. Applicable if add-default-route is set to yes.
        /// </summary>
        [TikProperty("default-route-distance", WinboxLabel = "Default Route Distance")]
        public TikField<string?> DefaultRouteDistance { get; set; }

        /// <summary>default-route-tables — the routing tables the default route goes into, each optionally <c>table:distance</c> (RouterOS 7).</summary>
        [TikProperty("default-route-tables", MinRouterOs = "7")]
        public TikField<TikValueList<string>?> DefaultRouteTables { get; set; }

        /// <summary>dhcp-options — the DHCPv6 options (<c>/ipv6/dhcp-client/option</c> names) sent to the server.</summary>
        [TikProperty("dhcp-options", WinboxLabel = "DHCP Options")]
        public TikField<TikValueList<string>?> DhcpOptions { get; set; }

        /// <summary>
        /// disabled: 
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>
        /// interface: Interface on which DHCP client will be running.
        /// </summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>pool-name — name of the pool that is created from the received prefix (applied only if prefix was requested).</summary>
        [TikProperty("pool-name", WinboxLabel = "Pool Name")]
        public TikField<string?> PoolName { get; set; }

        /// <summary>pool-prefix-length — prefix length of the pool created from the received prefix (applied only if prefix was requested); if unset, prefix length is determined automatically.</summary>
        [TikProperty("pool-prefix-length", DefaultValue = "64", WinboxLabel = "Pool Prefix Length")]
        public TikField<int?> PoolPrefixLength { get; set; }

        /// <summary>prefix-address-lists — address lists to which the received prefix will be added (applied only if prefix was requested).</summary>
        [TikProperty("prefix-address-lists", MinRouterOs = "7")]
        public TikField<string?> PrefixAddressLists { get; set; }

        /// <summary>prefix-hint — the prefix (length) the client asks the server for.</summary>
        [TikProperty("prefix-hint", WinboxLabel = "Prefix Hint")]
        public TikField<string?> PrefixHint { get; set; }

        /// <summary>rapid-commit — use Rapid Commit if possible.</summary>
        [TikProperty("rapid-commit", DefaultValue = "yes", WinboxLabel = "Rapid Commit")]
        public TikField<bool?> RapidCommit { get; set; }

        /// <summary>The values of <see cref="Request"/>.</summary>
        public enum RequestType
        {
            /// <summary>info</summary>
            [TikEnum("info")] Info,
            /// <summary>address</summary>
            [TikEnum("address")] Address,
            /// <summary>prefix</summary>
            [TikEnum("prefix")] Prefix,
        }

        /// <summary>request — what the client requests: <c>info</c>, <c>address</c>, <c>prefix</c>, or several of them.</summary>
        /// <seealso cref="RequestType"/>
        [TikProperty("request", WinboxLabel = "Request")]
        public TikField<TikValueList<RequestType>?> Request { get; set; }

        /// <summary>script — a script run when the client gets, renews or loses a lease.</summary>
        [TikProperty("script", WinboxLabel = "Script")]
        public TikField<string?> Script { get; set; }

        /// <summary>use-interface-duid — use DUID generated from current interface MAC.</summary>
        [TikProperty("use-interface-duid", WinboxLabel = "Use Interface DUID", MinRouterOs = "7")]
        public TikField<bool?> UseInterfaceDuid { get; set; }

        /// <summary>
        /// use-peer-dns: Whether to accept the  DNS settings advertised by  DHCP Server. (Will override the settings put in the /ip dns submenu.
        /// </summary>
        [TikProperty("use-peer-dns", DefaultValue = "yes", WinboxLabel = "Use Peer DNS")]
        public TikField<bool?> UsePeerDns { get; set; }

        /// <summary>validate-server-duid — whether the client checks that replies come from the server it is bound to (RouterOS 7).</summary>
        [TikProperty("validate-server-duid", WinboxLabel = "Validate Server DUID", MinRouterOs = "7")]
        public TikField<bool?> ValidateServerDuid { get; set; }

        /// <summary>
        /// address: IP address and netmask, which is assigned to DHCP Client from the Server
        /// </summary>
        [TikProperty("address", IsReadOnly = true, WinboxLabel = "IP Address")]
        public TikField<string?> Address { get; private set; }

        /// <summary>dhcp-server-v6 — the address of the DHCPv6 server the client is bound to.</summary>
        [TikProperty("dhcp-server-v6", IsReadOnly = true)]
        public TikField<string?> DhcpServerV6 { get; private set; }

        /// <summary>duid — the client's DUID.</summary>
        [TikProperty("duid", IsReadOnly = true, WinboxLabel = "DUID")]
        public TikField<string?> Duid { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>
        /// invalid: Shows whether configuration is invalid.
        /// </summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <summary>prefix — the delegated prefix received, with its remaining lifetime.</summary>
        [TikProperty("prefix", IsReadOnly = true, WinboxLabel = "Prefix")]
        public TikField<string?> Prefix { get; private set; }

        /// <summary>reconfigure-key — the reconfigure key received from the server (RouterOS 7).</summary>
        [TikProperty("reconfigure-key", IsReadOnly = true, WinboxLabel = "Reconfigure Key", MinRouterOs = "7")]
        public TikField<string?> ReconfigureKey { get; private set; }

        /// <summary>reconfigure-last-counter — the replay counter of the last Reconfigure message (RouterOS 7).</summary>
        [TikProperty("reconfigure-last-counter", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> ReconfigureLastCounter { get; private set; }

        /// <summary>
        /// status: Shows the status of DHCP Client
        /// </summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status")]
        public TikField<string?> Status { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Interface.Value;
    }
}
