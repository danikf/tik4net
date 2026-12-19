using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/settings — the router-wide IPv6 settings (singleton): whether IPv6 is on and forwarded, router advertisements
    /// accepted, and the neighbor-cache limits.
    /// https://help.mikrotik.com/docs/display/ROS/IP+Settings
    /// </summary>
    [TikEntity("/ipv6/settings", IsSingleton = true)]
    public class Ipv6Settings
    {
        /// <summary>accept-redirects — whether to accept ICMP redirect messages. Default: no.</summary>
        [TikProperty("accept-redirects", DefaultValue = "no", WinboxLabel = "Accept Redirects")]
        public TikField<bool?> AcceptRedirects { get; set; }

        /// <summary>The values of <see cref="AcceptRouterAdvertisements"/>.</summary>
        public enum AcceptRouterAdvertisementsType
        {
            /// <summary>no</summary>
            [TikEnum("no")] No,
            /// <summary>yes</summary>
            [TikEnum("yes")] Yes,
            /// <summary>yes-if-forwarding-disabled</summary>
            [TikEnum("yes-if-forwarding-disabled")] YesIfForwardingDisabled,
        }

        /// <summary>accept-router-advertisements — whether router advertisements are accepted (and the interfaces autoconfigured): <c>yes-if-forwarding-disabled</c> accepts them only while <c>forward</c> is off.</summary>
        /// <seealso cref="AcceptRouterAdvertisementsType"/>
        [TikProperty("accept-router-advertisements", WinboxLabel = "Accept Router Advertisements")]
        public TikField<AcceptRouterAdvertisementsType?> AcceptRouterAdvertisements { get; set; }

        /// <summary>accept-router-advertisements-on — on which interfaces router advertisements are accepted: <c>all</c>, <c>none</c>, <c>static</c>, <c>dynamic</c> or an interface list (RouterOS 7).</summary>
        [TikProperty("accept-router-advertisements-on", WinboxLabel = "Accept Router Advertisements On", MinRouterOs = "7")]
        public TikField<string?> AcceptRouterAdvertisementsOn { get; set; }

        /// <summary>allow-fast-path — enables Fast Path processing (automatically disabled when route-cache is off). Default: yes.</summary>
        [TikProperty("allow-fast-path", DefaultValue = "yes", WinboxLabel = "Allow Fast Path", MinRouterOs = "7")]
        public TikField<bool?> AllowFastPath { get; set; }

        /// <summary>disable-ipv6 — when <c>true</c>, IPv6 is turned off on the whole router (RouterOS 7).</summary>
        [TikProperty("disable-ipv6", WinboxLabel = "Disable IPv6", MinRouterOs = "7")]
        public TikField<bool?> DisableIpv6 { get; set; }

        /// <summary>disable-link-local-address — when <c>true</c>, interfaces get no link-local address (RouterOS 7).</summary>
        [TikProperty("disable-link-local-address", WinboxLabel = "Disable Link-Local Address", MinRouterOs = "7")]
        public TikField<bool?> DisableLinkLocalAddress { get; set; }

        /// <summary>forward — whether the router forwards IPv6 packets between interfaces.</summary>
        [TikProperty("forward")]
        public TikField<bool?> Forward { get; set; }

        /// <summary>max-neighbor-entries — maximum ARP/NDP neighbour table size. Defaults are RAM-dependent; 0 = not set (use router default).</summary>
        [TikProperty("max-neighbor-entries", DefaultValue = "0", WinboxLabel = "Max Neighbor Entries")]
        public TikField<int?> MaxNeighborEntries { get; set; }

        /// <summary>min-neighbor-entries — the neighbor-cache size below which entries are not garbage-collected (RouterOS 7).</summary>
        [TikProperty("min-neighbor-entries", WinboxLabel = "Min Neighbor Entries", MinRouterOs = "7")]
        public TikField<long?> MinNeighborEntries { get; set; }

        /// <summary>The values of <see cref="MultipathHashPolicy"/>.</summary>
        public enum MultipathHashPolicyType
        {
            /// <summary>l3</summary>
            [TikEnum("l3")] L3,
            /// <summary>l3-inner</summary>
            [TikEnum("l3-inner")] L3Inner,
            /// <summary>l4</summary>
            [TikEnum("l4")] L4,
        }

        /// <summary>multipath-hash-policy — hash policy used for ECMP routes.</summary>
        /// <seealso cref="MultipathHashPolicyType"/>
        [TikProperty("multipath-hash-policy", WinboxLabel = "Multipath Hash Policy", MinRouterOs = "7")]
        public TikField<MultipathHashPolicyType?> MultipathHashPolicy { get; set; }

        /// <summary>soft-max-neighbor-entries — the neighbor-cache size above which entries older than 5 s are garbage-collected (RouterOS 7).</summary>
        [TikProperty("soft-max-neighbor-entries", WinboxLabel = "Soft-Max Neighbor Entries", MinRouterOs = "7")]
        public TikField<long?> SoftMaxNeighborEntries { get; set; }

        /// <summary>stale-neighbor-detect-interval — how often, in seconds, stale neighbor entries are looked for (RouterOS 7).</summary>
        [TikProperty("stale-neighbor-detect-interval", WinboxLabel = "Stale Neighbor Detect Interval", MinRouterOs = "7")]
        public TikField<long?> StaleNeighborDetectInterval { get; set; }

        /// <summary>stale-neighbor-timeout — after how many seconds a stale neighbor entry is removed (RouterOS 7).</summary>
        [TikProperty("stale-neighbor-timeout", WinboxLabel = "Stale Neighbor Timeout", MinRouterOs = "7")]
        public TikField<long?> StaleNeighborTimeout { get; set; }

        /// <summary>ipv6-fast-path-active — <c>true</c> while IPv6 fast path is in use.</summary>
        [TikProperty("ipv6-fast-path-active", IsReadOnly = true, WinboxLabel = "IPv6 Fast Path Active", MinRouterOs = "7")]
        public TikField<bool?> Ipv6FastPathActive { get; private set; }

        /// <summary>ipv6-fast-path-bytes — bytes forwarded by IPv6 fast path.</summary>
        [TikProperty("ipv6-fast-path-bytes", IsReadOnly = true, WinboxLabel = "IPv6 Fast Path Bytes", MinRouterOs = "7")]
        public TikField<long?> Ipv6FastPathBytes { get; private set; }

        /// <summary>ipv6-fast-path-packets — packets forwarded by IPv6 fast path.</summary>
        [TikProperty("ipv6-fast-path-packets", IsReadOnly = true, WinboxLabel = "IPv6 Fast Path Packets", MinRouterOs = "7")]
        public TikField<long?> Ipv6FastPathPackets { get; private set; }

        /// <summary>ipv6-fasttrack-active — <c>true</c> while IPv6 FastTrack is in use.</summary>
        [TikProperty("ipv6-fasttrack-active", IsReadOnly = true, WinboxLabel = "IPv6 Fasttrack Active", MinRouterOs = "7")]
        public TikField<bool?> Ipv6FasttrackActive { get; private set; }

        /// <summary>ipv6-fasttrack-bytes — bytes forwarded by IPv6 FastTrack.</summary>
        [TikProperty("ipv6-fasttrack-bytes", IsReadOnly = true, WinboxLabel = "IPv6 Fasttrack Bytes", MinRouterOs = "7")]
        public TikField<long?> Ipv6FasttrackBytes { get; private set; }

        /// <summary>ipv6-fasttrack-packets — packets forwarded by IPv6 FastTrack.</summary>
        [TikProperty("ipv6-fasttrack-packets", IsReadOnly = true, WinboxLabel = "IPv6 Fasttrack Packets", MinRouterOs = "7")]
        public TikField<long?> Ipv6FasttrackPackets { get; private set; }
    }
}
