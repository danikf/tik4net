namespace tik4net.Objects.Interface
{
    /// <summary>
    /// /interface/veth — virtual Ethernet interfaces: the router's end of a link into a container (<c>/container</c>), with the
    /// container-side address and gateway.
    /// https://help.mikrotik.com/docs/display/ROS/Container
    /// </summary>
    [TikEntity("/interface/veth", MinRouterOs = "7")]
    public class InterfaceVeth
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the name other menus refer to the row by.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>address — the container-side addresses with prefix length (IPv4 and/or IPv6, comma-separated).</summary>
        [TikProperty("address", WinboxLabel = "Address")]
        public TikField<TikValueList<string>?> Address { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>container-mac-address — the MAC address of the container side (RouterOS 7.22 and later).</summary>
        [TikProperty("container-mac-address", WinboxLabel = "Container MAC Address")]
        public TikField<string?> ContainerMacAddress { get; set; }

        /// <summary>dhcp — whether the container side gets its address by DHCP instead of <c>address</c> (RouterOS 7.22 and later).</summary>
        [TikProperty("dhcp", WinboxLabel = "DHCP")]
        public TikField<bool?> Dhcp { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>gateway — the IPv4 default gateway the container uses; it must lie in one of the <c>address</c> networks.</summary>
        [TikProperty("gateway", WinboxLabel = "Gateway")]
        public TikField<string?> Gateway { get; set; }

        /// <summary>gateway6 — the IPv6 default gateway the container uses.</summary>
        [TikProperty("gateway6")]
        public TikField<string?> Gateway6 { get; set; }

        /// <summary>mac-address — the MAC address of the router side.</summary>
        [TikProperty("mac-address", WinboxLabel = "MAC Address")]
        public TikField<string?> MacAddress { get; set; }

        /// <summary>dhcp-address — the address the container side got by DHCP (RouterOS 7.22 and later).</summary>
        [TikProperty("dhcp-address", IsReadOnly = true, WinboxLabel = "DHCP Address")]
        public TikField<string?> DhcpAddress { get; private set; }

        /// <summary>running — &lt;c&gt;true&lt;/c&gt; while the interface is up.</summary>
        [TikProperty("running", IsReadOnly = true, WinboxLabel = "running")]
        public TikField<bool?> Running { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
