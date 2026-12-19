using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/dhcp-relay — DHCPv6 relays: forward the DHCPv6 requests heard on an interface to a DHCPv6 server elsewhere.
    /// https://help.mikrotik.com/docs/display/ROS/DHCP
    /// </summary>
    [TikEntity("/ipv6/dhcp-relay")]
    public class Ipv6DhcpRelay
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name: Descriptive name for the relay
        /// </summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>
        /// comment: Short description of the client
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>
        /// delay-threshold: If secs field in DHCP packet is smaller than delay-threshold, then this packet is ignored
        /// </summary>
        [TikProperty("delay-threshold", DefaultValue = "none", WinboxLabel = "Delay Threshold")]
        public TikField<TikDuration?> DelayThreshold { get; set; }

        /// <summary>dhcp-options — Options that are added to Relay-Forward messages. Note that option 18 (interface-id) is added automatically so that relay can relay the reply message correctly.</summary>
        [TikProperty("dhcp-options", WinboxLabel = "DHCP Options", MinRouterOs = "7")]
        public TikField<TikValueList<string>?> DhcpOptions { get; set; }

        /// <summary>
        /// dhcp-server: List of DHCP servers' IP addresses which should the DHCP requests be forwarded to
        /// </summary>
        [TikProperty("dhcp-server", WinboxLabel = "DHCP Server")]
        public TikField<TikValueList<string>?> DhcpServer { get; set; }

        /// <summary>
        /// disabled: 
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>
        /// interface: Interface name the DHCP relay will be working on.
        /// </summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>link-address — the address the relay puts in the relayed messages' link-address field, which tells the server the client's link.</summary>
        [TikProperty("link-address", WinboxLabel = "Link Address")]
        public TikField<string?> LinkAddress { get; set; }

        /// <summary>store-relayed-bindings — Add routes to valid bindings found in reply messages.</summary>
        [TikProperty("store-relayed-bindings", WinboxLabel = "Store Relayed Bindings", MinRouterOs = "7")]
        public TikField<bool?> StoreRelayedBindings { get; set; }

        /// <summary>
        /// invalid: Shows whether configuration is invalid.
        /// </summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
