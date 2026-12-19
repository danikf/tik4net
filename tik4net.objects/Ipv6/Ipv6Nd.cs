namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/nd — Neighbor Discovery per interface: whether and how the router sends router advertisements (RA),
    /// their lifetimes, and the managed / other-configuration flags that point hosts to DHCPv6.
    /// https://help.mikrotik.com/docs/display/ROS/IPv6+Neighbor+Discovery
    /// </summary>
    [TikEntity("/ipv6/nd")]
    public class Ipv6Nd
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>advertise-dns — whether the DNS servers are advertised (RDNSS): RouterOS 7.22 and later take <c>yes</c>, <c>no</c> or <c>self</c> (the router itself), earlier versions a boolean.</summary>
        [TikProperty("advertise-dns", WinboxLabel = "Advertise DNS")]
        public TikField<string?> AdvertiseDns { get; set; }

        /// <summary>advertise-mac-address — whether the interface's MAC address is included in router advertisements.</summary>
        [TikProperty("advertise-mac-address", DefaultValue = "yes", WinboxLabel = "Advertise MAC Address")]
        public TikField<bool?> AdvertiseMacAddress { get; set; }

        /// <summary>comment — a free-text note; 7.25.3 accepts it on add and set but never prints it back, so it reads absent.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>dns — the DNS servers advertised instead of the router's own (RouterOS 7).</summary>
        [TikProperty("dns", MinRouterOs = "7")]
        public TikField<TikValueList<string>?> Dns { get; set; }

        /// <summary>hop-limit — the hop limit hosts are told to use; <c>unspecified</c> (the router's word, not a number) leaves it to the host.</summary>
        [TikProperty("hop-limit", WinboxLabel = "Hop Limit")]
        public TikField<int?> HopLimit { get; set; }

        /// <summary>interface — the interface the settings apply to, or <c>all</c>.</summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>managed-address-configuration — the M flag: hosts get their addresses from DHCPv6.</summary>
        [TikProperty("managed-address-configuration", WinboxLabel = "Managed Address Configuration")]
        public TikField<bool?> ManagedAddressConfiguration { get; set; }

        /// <summary>mtu — the MTU advertised to hosts; <c>unspecified</c> (the router's word, not a number) advertises none.</summary>
        [TikProperty("mtu", WinboxLabel = "MTU")]
        public TikField<long?> Mtu { get; set; }

        /// <summary>other-configuration — the O flag: hosts get other configuration (DNS, …) from DHCPv6.</summary>
        [TikProperty("other-configuration", WinboxLabel = "Other Configuration")]
        public TikField<bool?> OtherConfiguration { get; set; }

        /// <summary>pref64 — the NAT64 prefix advertised (PREF64, RFC 8781; RouterOS 7).</summary>
        [TikProperty("pref64", MinRouterOs = "7")]
        public TikField<string?> Pref64 { get; set; }

        /// <summary>ra-delay — the minimum time between two router advertisements.</summary>
        [TikProperty("ra-delay", DefaultValue = "3s", WinboxLabel = "RA Delay")]
        public TikField<TikDuration?> RaDelay { get; set; }

        /// <summary>ra-interval — the interval range of unsolicited router advertisements (<c>3m20s-10m</c>).</summary>
        [TikProperty("ra-interval", WinboxLabel = "RA Interval")]
        public TikField<TikDuration?> RaInterval { get; set; }

        /// <summary>ra-lifetime — the router lifetime advertised: how long hosts may use the router as a default gateway; <c>none</c> = not a default router.</summary>
        [TikProperty("ra-lifetime", DefaultValue = "30m", WinboxLabel = "RA Lifetime")]
        public TikField<TikDuration?> RaLifetime { get; set; }

        /// <summary>The values of <see cref="RaPreference"/>.</summary>
        public enum RaPreferenceType
        {
            /// <summary>high</summary>
            [TikEnum("high")] High,
            /// <summary>low</summary>
            [TikEnum("low")] Low,
            /// <summary>medium</summary>
            [TikEnum("medium")] Medium,
        }

        /// <summary>ra-preference — the default-router preference advertised (RouterOS 7).</summary>
        /// <seealso cref="RaPreferenceType"/>
        [TikProperty("ra-preference", WinboxLabel = "RA Preference", MinRouterOs = "7")]
        public TikField<RaPreferenceType?> RaPreference { get; set; }

        /// <summary>reachable-time — the reachable time advertised to hosts; <c>unspecified</c> leaves it to the host.</summary>
        [TikProperty("reachable-time", WinboxLabel = "Reachable Time")]
        public TikField<TikDuration?> ReachableTime { get; set; }

        /// <summary>retransmit-interval — the neighbor-solicitation retransmit interval advertised; <c>unspecified</c> leaves it to the host.</summary>
        [TikProperty("retransmit-interval", WinboxLabel = "Retransmit Interval")]
        public TikField<TikDuration?> RetransmitInterval { get; set; }

        /// <summary>default — <c>true</c> for the built-in row for <c>interface=all</c>.</summary>
        [TikProperty("default", IsReadOnly = true)]
        public TikField<bool?> Default { get; private set; }

        /// <summary>invalid — &lt;c&gt;true&lt;/c&gt; when the row's configuration cannot take effect, for example because its interface does not exist.</summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Interface.Value;
    }
}
