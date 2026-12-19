namespace tik4net.Objects.Ipv6.Nd
{
    /// <summary>
    /// /ipv6/nd/prefix/default — the lifetimes and flags a dynamically advertised prefix (<see cref="Ipv6NdPrefix"/>) starts with (singleton).
    /// https://help.mikrotik.com/docs/display/ROS/IPv6+Neighbor+Discovery
    /// </summary>
    [TikEntity("/ipv6/nd/prefix/default", IsSingleton = true)]
    public class Ipv6NdPrefixDefault
    {
        /// <summary>autonomous — the A flag a dynamic prefix starts with.</summary>
        [TikProperty("autonomous", DefaultValue = "yes", WinboxLabel = "Autonomous")]
        public TikField<bool?> Autonomous { get; set; }

        /// <summary>dhcp6-pd-preferred — the DHCPv6-PD preferred flag a dynamic prefix starts with (RouterOS 7.22 and later).</summary>
        [TikProperty("dhcp6-pd-preferred", MinRouterOs = "7.22")]
        public TikField<bool?> Dhcp6PdPreferred { get; set; }

        /// <summary>preferred-lifetime — the preferred lifetime a dynamic prefix starts with, or <c>infinity</c>.</summary>
        [TikProperty("preferred-lifetime", WinboxLabel = "Preferred Lifetime")]
        public TikField<TikDuration?> PreferredLifetime { get; set; }

        /// <summary>valid-lifetime — the valid lifetime a dynamic prefix starts with, or <c>infinity</c>.</summary>
        [TikProperty("valid-lifetime", WinboxLabel = "Valid Lifetime")]
        public TikField<TikDuration?> ValidLifetime { get; set; }
    }
}
