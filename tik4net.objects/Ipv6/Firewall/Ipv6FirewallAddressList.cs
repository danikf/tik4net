using tik4net.Objects.Ip.Firewall;

namespace tik4net.Objects.Ipv6.Firewall
{
    /// <summary>
    /// /ipv6/firewall/address-list — named lists of IPv6 addresses and prefixes that firewall rules match against
    /// (<c>src-address-list</c>, <c>dst-address-list</c>) and that rules fill with <c>add-src-to-address-list</c>.
    /// The IPv6 counterpart of <see cref="tik4net.Objects.Ip.Firewall.FirewallAddressList"/>.
    /// </summary>
    [TikEntity("/ipv6/firewall/address-list")]
    public class Ipv6FirewallAddressList
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// address
        /// </summary>
        [TikProperty("address", WinboxLabel = "Address")]
        public TikField<string?> Address { get; set; }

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

        /// <summary>
        /// dynamic
        /// </summary>
        [TikProperty("dynamic")]
        public TikField<bool?> Dynamic { get; set; }

        /// <summary>
        /// list
        /// </summary>
        [TikProperty("list", WinboxLabel = "List")]
        public TikField<string?> List { get; set; }

        /// <summary>
        /// timeout  (00:00:00)
        /// </summary>
        [TikProperty("timeout", DefaultValue = "00:00:00", WinboxLabel = "Timeout")]
        public TikField<TikDuration?> Timeout { get; set; }

        /// <summary>creation-time — when the entry was added.</summary>
        [TikProperty("creation-time", IsReadOnly = true, WinboxLabel = "Creation Time", MinRouterOs = "7")]
        public TikField<string?> CreationTime { get; private set; }
    }
}
