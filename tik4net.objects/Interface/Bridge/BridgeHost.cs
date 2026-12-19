namespace tik4net.Objects.Interface.Bridge
{
    /// <summary>
    /// /interface/bridge/host — the bridge forwarding database (FDB): which MAC address was learned on which bridge port, and
    /// the static entries added by hand.
    /// https://help.mikrotik.com/docs/display/ROS/Bridging+and+Switching
    /// </summary>
    [TikEntity("/interface/bridge/host")]
    public class BridgeHost
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>bridge — the bridge whose forwarding database the entry is in.</summary>
        [TikProperty("bridge", WinboxLabel = "Bridge")]
        public TikField<string?> Bridge { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>interface — for a static entry, the bridge port frames to <c>mac-address</c> are forwarded to.</summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>mac-address — the host's MAC address.</summary>
        [TikProperty("mac-address", WinboxLabel = "MAC Address")]
        public TikField<string?> MacAddress { get; set; }

        /// <summary>vid — the VLAN the entry belongs to, on a bridge with VLAN filtering.</summary>
        [TikProperty("vid", WinboxLabel = "VID")]
        public TikField<int?> Vid { get; set; }

        /// <summary>age — how long ago a frame from the host was last seen.</summary>
        [TikProperty("age", IsReadOnly = true, WinboxLabel = "Age", MaxRouterOs = "6")]
        public TikField<TikDuration?> Age { get; private set; }

        /// <summary>aged — <c>true</c> once the entry has aged out (RouterOS 7.22 and later).</summary>
        [TikProperty("aged", IsReadOnly = true, WinboxLabel = "aged", MinRouterOs = "7.22")]
        public TikField<bool?> Aged { get; private set; }

        /// <summary>aged-peer — <c>true</c> once the MLAG peer's entry has aged out (RouterOS 7.22 and later).</summary>
        [TikProperty("aged-peer", IsReadOnly = true, MinRouterOs = "7.22")]
        public TikField<bool?> AgedPeer { get; private set; }

        /// <summary>dhcpv4-expires-after — when the host's DHCPv4 lease, seen by DHCP snooping, expires (RouterOS 7.22 and later).</summary>
        [TikProperty("dhcpv4-expires-after", IsReadOnly = true, WinboxLabel = "DHCPv4 Expires After", MinRouterOs = "7.22")]
        public TikField<TikDuration?> Dhcpv4ExpiresAfter { get; private set; }

        /// <summary>dhcpv4-ip — the IPv4 address DHCP snooping saw the host get (RouterOS 7.22 and later).</summary>
        [TikProperty("dhcpv4-ip", IsReadOnly = true, WinboxLabel = "DHCPv4 IP", MinRouterOs = "7.22")]
        public TikField<string?> Dhcpv4Ip { get; private set; }

        /// <summary>dhcpv4-server-id — the DHCPv4 server that leased the address, seen by DHCP snooping (RouterOS 7.22 and later).</summary>
        [TikProperty("dhcpv4-server-id", IsReadOnly = true, WinboxLabel = "DHCPv4 Server ID", MinRouterOs = "7.22")]
        public TikField<string?> Dhcpv4ServerId { get; private set; }

        /// <summary>dhcpv4-status — the DHCP snooping state of the host (RouterOS 7.22 and later).</summary>
        [TikProperty("dhcpv4-status", IsReadOnly = true, WinboxLabel = "DHCPv4 Status", MinRouterOs = "7.22")]
        public TikField<string?> Dhcpv4Status { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>external — <c>true</c> for an entry learned by the switch chip.</summary>
        [TikProperty("external", IsReadOnly = true, WinboxLabel = "external")]
        public TikField<bool?> External { get; private set; }

        /// <summary>invalid — &lt;c&gt;true&lt;/c&gt; when the row's configuration cannot take effect, for example because its interface does not exist.</summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <summary>local — <c>true</c> for the bridge's own MAC address.</summary>
        [TikProperty("local", IsReadOnly = true, WinboxLabel = "local")]
        public TikField<bool?> Local { get; private set; }

        /// <summary>on-interface — the bridge port the host was learned on.</summary>
        [TikProperty("on-interface", IsReadOnly = true, WinboxLabel = "On Interface")]
        public TikField<string?> OnInterface { get; private set; }

        /// <summary>remote-ip — for a VXLAN port, the remote VTEP the host is behind (RouterOS 7.22 and later).</summary>
        [TikProperty("remote-ip", IsReadOnly = true, WinboxLabel = "Remote IP", MinRouterOs = "7")]
        public TikField<string?> RemoteIp { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => MacAddress.Value + " " + OnInterface.Value;
    }
}
