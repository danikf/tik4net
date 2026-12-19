namespace tik4net.Objects.Interface
{
    /// <summary>
    /// /interface/macvlan — MACVLAN interfaces: a virtual interface with its own MAC address on top of a parent Ethernet interface
    /// (private or bridge mode), used to give a container or a service its own L2 identity.
    /// https://help.mikrotik.com/docs/display/ROS/MACVLAN
    /// </summary>
    [TikEntity("/interface/macvlan", MinRouterOs = "7")]
    public class InterfaceMacvlan
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name - Interface name
        /// </summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>
        /// arp
        /// Address Resolution Protocol setting for the VLAN interface.
        /// </summary>
        public enum ArpMode
        {
            /// <summary>
            /// disabled - the interface will not use ARP
            /// </summary>
            [TikEnum("disabled")]
            Disabled,
            /// <summary>
            /// enabled - the interface will use ARP
            /// </summary>
            [TikEnum("enabled")]
            Enabled,
            /// <summary>
            /// proxy-arp - the interface will use the ARP proxy feature
            /// </summary>
            [TikEnum("proxy-arp")]
            ProxyArp,
            /// <summary>
            /// reply-only - the interface will only reply to requests originated from matching IP address/MAC address combinations which are entered as static entries in the "/ip arp" table. No dynamic entries will be automatically stored in the "/ip arp" table. Therefore for communications to be successful, a valid static entry must already exist.
            /// </summary>
            [TikEnum("reply-only")]
            ReplyOnly,
            /// <summary>
            /// local-proxy-arp - the interface performs proxy ARP and answers back out of the same
            /// interface, so hosts on one segment that cannot reach each other directly (client
            /// isolation) still resolve each other through the router.
            /// </summary>
            [TikEnum("local-proxy-arp")]
            LocalProxyArp,
        }

        /// <summary>
        /// arp
        /// Address Resolution Protocol setting    
        ///          disabled - the interface will not use ARP
        ///          enabled - the interface will use ARP
        ///          proxy-arp - the interface will use the ARP proxy feature
        ///          reply-only - the interface will only reply to requests originated from matching IP address/MAC address combinations which are entered as static entries in the "/ip arp" table. No dynamic entries will be automatically stored in the "/ip arp" table. Therefore for communications to be successful, a valid static entry must already exist.
        /// </summary>
        /// <seealso cref="ArpMode"/>
        [TikProperty("arp", DefaultValue = "enabled", WinboxLabel = "ARP")]
        public TikField<ArpMode?> Arp { get; set; }

        /// <summary>arp-accept — whether gratuitous ARP is accepted on the interface (RouterOS 7.22 and later).</summary>
        [TikProperty("arp-accept", WinboxLabel = "ARP Accept", MinRouterOs = "7.22")]
        public TikField<bool?> ArpAccept { get; set; }

        /// <summary>
        /// arp-timeout: how long the ARP record is kept in the ARP table after no packets are received from IP.
        /// </summary>
        [TikProperty("arp-timeout", WinboxLabel = "ARP Timeout")]
        public TikField<TikDuration?> ArpTimeout { get; set; }

        /// <summary>
        /// comment
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>
        /// disabled
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>interface — the parent Ethernet interface.</summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>
        /// loop-protect
        /// Loopback protection setting for the VLAN interface.
        /// </summary>
        public enum LoopProtectMode
        {
            /// <summary>
            /// Using Interface Default
            /// </summary>
            [TikEnum("default")]
            Default,
            /// <summary>
            /// Turn Loop back Protection Off
            /// </summary>
            [TikEnum("off")]
            Off,
            /// <summary>
            /// Turn Loop back Protection On
            /// </summary>
            [TikEnum("on")]
            On,
        }

        /// <summary>
        /// loop-protect
        /// Address Resolution Protocol setting    
        /// </summary>
        /// <seealso cref="LoopProtectMode"/>
        [TikProperty("loop-protect", DefaultValue = "default", WinboxLabel = "Loop Protect")]
        public TikField<LoopProtectMode?> LoopProtect { get; set; }

        /// <summary>
        /// loop-protect-disable-time
        /// </summary>
        [TikProperty("loop-protect-disable-time", DefaultValue = "00:05:00", WinboxLabel = "loop-protect: Disable Time")]
        public TikField<TikDuration?> LoopProtectDisableTime { get; set; }

        /// <summary>
        /// loop-protect-send-interval
        /// </summary>
        [TikProperty("loop-protect-send-interval", DefaultValue = "00:00:05", WinboxLabel = "loop-protect: Send Interval")]
        public TikField<TikDuration?> LoopProtectSendInterval { get; set; }

        /// <summary>
        /// mac-address: the router reports it; no <c>add</c> or <c>set</c> of this menu takes it
        /// </summary>
        [TikProperty("mac-address", WinboxLabel = "MAC Address")]
        public TikField<string?> MacAddress { get; set; }

        /// <summary>The values of <see cref="Mode"/>.</summary>
        public enum ModeType
        {
            /// <summary>bridge</summary>
            [TikEnum("bridge")] Bridge,
            /// <summary>private</summary>
            [TikEnum("private")] Private,
        }

        /// <summary>mode — <c>private</c>: the MACVLAN interfaces of one parent cannot talk to each other; <c>bridge</c>: they can, directly.</summary>
        /// <seealso cref="ModeType"/>
        [TikProperty("mode", WinboxLabel = "Mode")]
        public TikField<ModeType?> Mode { get; set; }

        /// <summary>
        /// mtu - Layer3 Maximum transmission unit
        /// </summary>
        [TikProperty("mtu", WinboxLabel = "MTU")]
        public TikField<string?> Mtu { get; set; }

        /// <summary>
        /// l2mtu - Layer2 MTU. For VLANS this value is not configurable.
        /// </summary>
        [TikProperty("l2mtu", IsReadOnly = true, WinboxLabel = "L2 MTU")]
        public TikField<string?> L2Mtu { get; private set; }

        /// <summary>
        /// loop-protect-status
        /// </summary>
        [TikProperty("loop-protect-status", IsReadOnly = true, WinboxLabel = "loop-protect: Status")]
        public TikField<bool?> LoopProtectStatus { get; private set; }

        /// <summary>
        /// running
        /// </summary>
        [TikProperty("running", IsReadOnly = true, WinboxLabel = "running")]
        public TikField<bool?> Running { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
