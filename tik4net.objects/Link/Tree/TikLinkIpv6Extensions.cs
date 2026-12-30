using tik4net.Objects.Ipv6.DhcpServer;
using tik4net.Objects.Ipv6.Firewall;
using tik4net.Objects.Ipv6.Nd;
using tik4net.Objects.Ipv6;

// The /ipv6 branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

namespace tik4net.Link
{
    /// <summary>The <c>/ipv6</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIpv6Menu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIpv6Menu(ITikConnection connection)
            : base(connection, "/ipv6")
        {
        }
    }

    /// <summary>The <c>/ipv6/firewall</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIpv6FirewallMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIpv6FirewallMenu(ITikConnection connection)
            : base(connection, "/ipv6/firewall")
        {
        }
    }

    /// <summary>The <c>/ipv6</c> branch of the TikLink tree.</summary>
    public static class TikLinkIpv6Extensions
    {

        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/ipv6</c> menu.</summary>
            public TikLinkIpv6Menu Ipv6 => new(link.InnerConnection);

        }

        /// <summary>The children of <c>/ipv6</c>.</summary>
        /// <param name="ipv6">The parent node.</param>
        extension(TikLinkIpv6Menu ipv6)
        {
            /// <summary>The <c>/ipv6/address</c> menu, rows of <see cref="Ipv6Address"/>.</summary>
            public TikLinkList<Ipv6Address> Address => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/dhcp-client</c> menu, rows of <see cref="Ipv6DhcpClient"/>.</summary>
            public TikLinkList<Ipv6DhcpClient> DhcpClient => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/dhcp-relay</c> menu, rows of <see cref="Ipv6DhcpRelay"/>.</summary>
            public TikLinkList<Ipv6DhcpRelay> DhcpRelay => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/dhcp-server</c> menu, rows of <see cref="Ipv6DhcpServer"/>.</summary>
            public TikLinkList<Ipv6DhcpServer> DhcpServer => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/firewall</c> menu.</summary>
            public TikLinkIpv6FirewallMenu Firewall => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/nd</c> menu, rows of <see cref="Ipv6Nd"/>.</summary>
            public TikLinkList<Ipv6Nd> Nd => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/neighbor</c> menu, rows of <see cref="Ipv6Neighbor"/>.</summary>
            public TikLinkList<Ipv6Neighbor> Neighbor => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/pool</c> menu, rows of <see cref="Ipv6Pool"/>.</summary>
            public TikLinkList<Ipv6Pool> Pool => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/route</c> menu, rows of <see cref="Ipv6Route"/>.</summary>
            public TikLinkList<Ipv6Route> Route => new(ipv6.InnerConnection);

            /// <summary>The <c>/ipv6/settings</c> settings, <see cref="Ipv6Settings"/>.</summary>
            public TikLinkSingleton<Ipv6Settings> Settings => new(ipv6.InnerConnection);

        }

        /// <summary>The children of <c>/ipv6/firewall</c>.</summary>
        /// <param name="firewall">The parent node.</param>
        extension(TikLinkIpv6FirewallMenu firewall)
        {
            /// <summary>The <c>/ipv6/firewall/address-list</c> menu, rows of <see cref="Ipv6FirewallAddressList"/>.</summary>
            public TikLinkList<Ipv6FirewallAddressList> AddressList => new(firewall.InnerConnection);

            /// <summary>The <c>/ipv6/firewall/connection</c> menu, rows of <see cref="Ipv6FirewallConnection"/>.</summary>
            public TikLinkDeletableList<Ipv6FirewallConnection> Connection => new(firewall.InnerConnection);

            /// <summary>The <c>/ipv6/firewall/filter</c> menu, rows of <see cref="Ipv6FirewallFilter"/>.</summary>
            public TikLinkOrderedList<Ipv6FirewallFilter> Filter => new(firewall.InnerConnection);

            /// <summary>The <c>/ipv6/firewall/mangle</c> menu, rows of <see cref="Ipv6FirewallMangle"/>.</summary>
            public TikLinkOrderedList<Ipv6FirewallMangle> Mangle => new(firewall.InnerConnection);

            /// <summary>The <c>/ipv6/firewall/nat</c> menu, rows of <see cref="Ipv6FirewallNat"/>.</summary>
            public TikLinkOrderedList<Ipv6FirewallNat> Nat => new(firewall.InnerConnection);

            /// <summary>The <c>/ipv6/firewall/raw</c> menu, rows of <see cref="Ipv6FirewallRaw"/>.</summary>
            public TikLinkOrderedList<Ipv6FirewallRaw> Raw => new(firewall.InnerConnection);

        }

        /// <summary>The children of <c>/ipv6/pool</c>.</summary>
        /// <param name="pool">The parent node.</param>
        extension(TikLinkList<Ipv6Pool> pool)
        {
            /// <summary>The <c>/ipv6/pool/used</c> menu, rows of <see cref="Ipv6PoolUsed"/>.</summary>
            public TikLinkReadOnlyList<Ipv6PoolUsed> Used => new(pool.InnerConnection);

        }

        /// <summary>The children of <c>/ipv6/dhcp-server</c>.</summary>
        /// <param name="dhcpServer">The parent node.</param>
        extension(TikLinkList<Ipv6DhcpServer> dhcpServer)
        {
            /// <summary>The <c>/ipv6/dhcp-server/binding</c> menu, rows of <see cref="Ipv6DhcpServerBinding"/>.</summary>
            public TikLinkList<Ipv6DhcpServerBinding> Binding => new(dhcpServer.InnerConnection);

            /// <summary>The <c>/ipv6/dhcp-server/option</c> menu, rows of <see cref="Ipv6DhcpServerOption"/>.</summary>
            public TikLinkList<Ipv6DhcpServerOption> Option => new(dhcpServer.InnerConnection);

        }

        /// <summary>The children of <c>/ipv6/nd</c>.</summary>
        /// <param name="nd">The parent node.</param>
        extension(TikLinkList<Ipv6Nd> nd)
        {
            /// <summary>The <c>/ipv6/nd/prefix</c> menu, rows of <see cref="Ipv6NdPrefix"/>.</summary>
            public TikLinkList<Ipv6NdPrefix> Prefix => new(nd.InnerConnection);

        }

        /// <summary>The children of <c>/ipv6/nd/prefix</c>.</summary>
        /// <param name="prefix">The parent node.</param>
        extension(TikLinkList<Ipv6NdPrefix> prefix)
        {
            /// <summary>The <c>/ipv6/nd/prefix/default</c> settings, <see cref="Ipv6NdPrefixDefault"/>.</summary>
            public TikLinkSingleton<Ipv6NdPrefixDefault> Default => new(prefix.InnerConnection);

        }
    }
}
