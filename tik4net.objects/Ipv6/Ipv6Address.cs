using tik4net.Objects.Ip;

namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/address — the IPv6 addresses of the router's interfaces: static ones, ones taken from a pool (<c>from-pool</c>), and the dynamic
    /// link-local ones RouterOS adds itself. The IPv6 counterpart of <see cref="tik4net.Objects.Ip.IpAddress"/>.
    /// https://help.mikrotik.com/docs/display/ROS/IP+Addressing
    /// </summary>
    [TikEntity("/ipv6/address")]
    public class Ipv6Address
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>address — the IPv6 address with its prefix length (<c>2001:db8::1/64</c>); with <c>from-pool</c>, only the interface-id part (<c>::1/64</c>).</summary>
        [TikProperty("address", WinboxLabel = "Address")]
        public TikField<string?> Address { get; set; }

        /// <summary>advertise — whether the address's prefix is advertised in router advertisements on its interface (the router adds a dynamic <c>/ipv6/nd/prefix</c> row for it).</summary>
        [TikProperty("advertise", DefaultValue = "yes", WinboxLabel = "Advertise")]
        public TikField<bool?> Advertise { get; set; }

        /// <summary>auto-link-local — whether the interface gets its link-local address automatically (RouterOS 7).</summary>
        [TikProperty("auto-link-local", WinboxLabel = "Auto Link-Local", MinRouterOs = "7")]
        public TikField<bool?> AutoLinkLocal { get; set; }

        /// <summary>
        /// comment: free-text note on the row.
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>
        /// disabled: whether the address is disabled (configured but not in use).
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>eui-64 — whether the interface-id part is derived from the interface's MAC address (EUI-64) instead of taken from <c>address</c>.</summary>
        [TikProperty("eui-64")]
        public TikField<bool?> Eui64 { get; set; }

        /// <summary>from-pool — the IPv6 pool (<see cref="Ipv6Pool"/>) the prefix is taken from; <c>address</c> then gives only the interface-id part.</summary>
        [TikProperty("from-pool", WinboxLabel = "From Pool")]
        public TikField<string?> FromPool { get; set; }

        /// <summary>The values of <see cref="FromPoolPolicy"/>.</summary>
        public enum FromPoolPolicyType
        {
            /// <summary>recommended</summary>
            [TikEnum("recommended")] Recommended,
            /// <summary>strict</summary>
            [TikEnum("strict")] Strict,
            /// <summary>without-acquire</summary>
            [TikEnum("without-acquire")] WithoutAcquire,
        }

        /// <summary>from-pool-policy — how the prefix is taken from <c>from-pool</c> (RouterOS 7.22 and later).</summary>
        /// <seealso cref="FromPoolPolicyType"/>
        [TikProperty("from-pool-policy", WinboxLabel = "From Pool Policy", MinRouterOs = "7.22")]
        public TikField<FromPoolPolicyType?> FromPoolPolicy { get; set; }

        /// <summary>
        /// interface: Interface name the IP address is assigned to
        /// </summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>no-dad — when <c>true</c>, the router skips Duplicate Address Detection for the address.</summary>
        [TikProperty("no-dad", WinboxLabel = "No DAD")]
        public TikField<bool?> NoDad { get; set; }

        /// <summary>
        /// actual-interface: the interface the address is actually bound to, e.g. the bridge when <c>interface</c> is one of its ports.
        /// </summary>
        [TikProperty("actual-interface", IsReadOnly = true)]
        public TikField<string?> ActualInterface { get; private set; }

        /// <summary>deprecated — <c>true</c> when the address's preferred lifetime has expired: still valid, no longer used for new connections.</summary>
        [TikProperty("deprecated", IsReadOnly = true, WinboxLabel = "deprecated")]
        public TikField<bool?> Deprecated { get; private set; }

        /// <summary>
        /// dynamic: whether the address was added by a service (DHCP client, PPP, ...) rather than configured, and is removed with it.
        /// </summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>global — <c>true</c> for a global-scope address.</summary>
        [TikProperty("global", IsReadOnly = true)]
        public TikField<bool?> Global { get; private set; }

        /// <summary>
        /// invalid: whether the address cannot be used, e.g. because its interface does not exist.
        /// </summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <summary>link-local — <c>true</c> for a link-local address (<c>fe80::/10</c>).</summary>
        [TikProperty("link-local", IsReadOnly = true)]
        public TikField<bool?> LinkLocal { get; private set; }

        /// <summary>preferred — the remaining preferred lifetime of an address with one (from a delegated prefix), as the router prints it.</summary>
        [TikProperty("preferred", IsReadOnly = true, WinboxLabel = "Preferred", MinRouterOs = "7")]
        public TikField<string?> Preferred { get; private set; }

        /// <summary>slave — <c>true</c> when the interface is a port of a bridge or bond, so the address does not take effect.</summary>
        [TikProperty("slave", IsReadOnly = true, WinboxLabel = "slave")]
        public TikField<bool?> Slave { get; private set; }

        /// <summary>valid — the remaining valid lifetime of an address with one (from a delegated prefix), as the router prints it.</summary>
        [TikProperty("valid", IsReadOnly = true, WinboxLabel = "Valid", MinRouterOs = "7")]
        public TikField<string?> Valid { get; private set; }

        /// <summary>vrf — the VRF of the address's interface (RouterOS 7).</summary>
        [TikProperty("vrf", IsReadOnly = true, WinboxLabel = "VRF", MinRouterOs = "7")]
        public TikField<string?> Vrf { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Address.Value;
    }
}
