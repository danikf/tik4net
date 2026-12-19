using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/neighbor — the Neighbor Discovery cache: IPv6 addresses of hosts on the attached links and their link-layer addresses,
    /// the IPv6 counterpart of the ARP table (<see cref="tik4net.Objects.Ip.IpArp"/>).
    /// https://help.mikrotik.com/docs/display/ROS/IPv6+Neighbor+Discovery
    /// </summary>
    [TikEntity("/ipv6/neighbor")]
    public class Ipv6Neighbor
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

		/// <summary>
		/// address: IP address to be mapped
		/// </summary>
        [TikProperty("address", WinboxLabel = "IP Address")]
        public TikField<string?> Address { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled", MinRouterOs = "7")]
        public TikField<bool?> Disabled { get; set; }

		/// <summary>
		/// interface: Interface name the IP address is assigned to
		/// </summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

		/// <summary>
		/// mac-address: MAC address to be mapped to
		/// </summary>
        [TikProperty("mac-address", DefaultValue = "00:00:00:00:00:00", WinboxLabel = "MAC Address")]
        public TikField<string?> MacAddress { get; set; }

		/// <summary>
		/// dynamic: Whether entry is dynamically created
		/// </summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>router — <c>true</c> when the neighbor is a router (it sends router advertisements).</summary>
        [TikProperty("router", IsReadOnly = true, WinboxLabel = "Router")]
        public TikField<bool?> Router { get; private set; }

        /// <summary>status — the Neighbor Unreachability Detection state: <c>incomplete</c>, <c>reachable</c>, <c>stale</c>, <c>delay</c>, <c>probe</c>, <c>failed</c> or <c>noarp</c>, empty for a static entry.</summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status")]
        public TikField<string?> Status { get; private set; }

        /// <summary>vrf — the VRF of the neighbor's interface (RouterOS 7).</summary>
        [TikProperty("vrf", IsReadOnly = true, WinboxLabel = "VRF", MinRouterOs = "7")]
        public TikField<string?> Vrf { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Address.Value;
    }
}
