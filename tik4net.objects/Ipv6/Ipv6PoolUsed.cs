namespace tik4net.Objects.Ipv6
{
    /// <summary>
    /// /ipv6/pool/used — the prefixes currently taken from the IPv6 pools (<see cref="Ipv6Pool"/>), and who holds each (read-only).
    /// </summary>
    [TikEntity("/ipv6/pool/used", SupportedOperations = TikEntityOperations.None)]
    public class Ipv6PoolUsed
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>info — what holds the prefix: an interface, a DHCPv6 binding, ….</summary>
        [TikProperty("info", IsReadOnly = true, WinboxLabel = "Info")]
        public TikField<string?> Info { get; private set; }

        /// <summary>owner — the service that took the prefix (<c>dhcpv6</c>, <c>address</c>, …).</summary>
        [TikProperty("owner", IsReadOnly = true, WinboxLabel = "Owner")]
        public TikField<string?> Owner { get; private set; }

        /// <summary>pool — the pool (<see cref="Ipv6Pool"/>) the prefix comes from.</summary>
        [TikProperty("pool", IsReadOnly = true, WinboxLabel = "Pool")]
        public TikField<string?> Pool { get; private set; }

        /// <summary>prefix — the prefix taken.</summary>
        [TikProperty("prefix", IsReadOnly = true, WinboxLabel = "Prefix")]
        public TikField<string?> Prefix { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Prefix.Value;
    }
}
