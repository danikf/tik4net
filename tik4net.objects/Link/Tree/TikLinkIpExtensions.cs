// The /ip branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using System.Threading.Tasks;
using System.Threading;
using tik4net.Objects.Ip.DhcpServer;
using tik4net.Objects.Ip.Dns;
using tik4net.Objects.Ip.Firewall;
using tik4net.Objects.Ip.Hotspot;
using tik4net.Objects.Ip.Ipsec;
using tik4net.Objects.Ip.Proxy;
using tik4net.Objects.Ip.Smb;
using tik4net.Objects.Ip.TrafficFlow;
using tik4net.Objects.Ip.Upnp;
using tik4net.Objects.Ip;

namespace tik4net.Link
{
    /// <summary>The <c>/ip</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIpMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIpMenu(ITikConnection connection)
            : base(connection, "/ip")
        {
        }
    }

    /// <summary>The <c>/ip/firewall</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIpFirewallMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIpFirewallMenu(ITikConnection connection)
            : base(connection, "/ip/firewall")
        {
        }
    }

    /// <summary>The <c>/ip/ipsec</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIpIpsecMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIpIpsecMenu(ITikConnection connection)
            : base(connection, "/ip/ipsec")
        {
        }
    }

    /// <summary>The <c>/ip/ipsec/key</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIpIpsecKeyMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIpIpsecKeyMenu(ITikConnection connection)
            : base(connection, "/ip/ipsec/key")
        {
        }
    }

    /// <summary>The <c>/ip</c> branch of the TikLink tree.</summary>
    public static class TikLinkIpExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/ip</c> menu.</summary>
            public TikLinkIpMenu Ip => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/ip</c>.</summary>
        /// <param name="ip">The parent node.</param>
        extension(TikLinkIpMenu ip)
        {
            /// <summary>The <c>/ip/address</c> menu, rows of <see cref="IpAddress"/>.</summary>
            public TikLinkList<IpAddress> Address => new(ip.InnerConnection);

            /// <summary>The <c>/ip/arp</c> menu, rows of <see cref="IpArp"/>.</summary>
            public TikLinkList<IpArp> Arp => new(ip.InnerConnection);

            /// <summary>The <c>/ip/cloud</c> settings, <see cref="IpCloud"/>.</summary>
            public TikLinkSingleton<IpCloud> Cloud => new(ip.InnerConnection);

            /// <summary>The <c>/ip/dhcp-client</c> menu, rows of <see cref="IpDhcpClient"/>.</summary>
            public TikLinkList<IpDhcpClient> DhcpClient => new(ip.InnerConnection);

            /// <summary>The <c>/ip/dhcp-relay</c> menu, rows of <see cref="IpDhcpRelay"/>.</summary>
            public TikLinkList<IpDhcpRelay> DhcpRelay => new(ip.InnerConnection);

            /// <summary>The <c>/ip/dhcp-server</c> menu, rows of <see cref="IpDhcpServer"/>.</summary>
            public TikLinkList<IpDhcpServer> DhcpServer => new(ip.InnerConnection);

            /// <summary>The <c>/ip/dns</c> settings, <see cref="IpDns"/>.</summary>
            public TikLinkSingleton<IpDns> Dns => new(ip.InnerConnection);

            /// <summary>The <c>/ip/firewall</c> menu.</summary>
            public TikLinkIpFirewallMenu Firewall => new(ip.InnerConnection);

            /// <summary>The <c>/ip/hotspot</c> menu, rows of <see cref="HotspotServer"/>.</summary>
            public TikLinkList<HotspotServer> Hotspot => new(ip.InnerConnection);

            /// <summary>The <c>/ip/ipsec</c> menu.</summary>
            public TikLinkIpIpsecMenu Ipsec => new(ip.InnerConnection);

            /// <summary>The <c>/ip/kid-control</c> menu, rows of <see cref="IpKidControl"/>.</summary>
            public TikLinkList<IpKidControl> KidControl => new(ip.InnerConnection);

            /// <summary>The <c>/ip/neighbor</c> menu, rows of <see cref="IpNeighbor"/>.</summary>
            public TikLinkReadOnlyList<IpNeighbor> Neighbor => new(ip.InnerConnection);

            /// <summary>The <c>/ip/pool</c> menu, rows of <see cref="IpPool"/>.</summary>
            public TikLinkList<IpPool> Pool => new(ip.InnerConnection);

            /// <summary>The <c>/ip/proxy</c> settings, <see cref="IpProxy"/>.</summary>
            public TikLinkSingleton<IpProxy> Proxy => new(ip.InnerConnection);

            /// <summary>The <c>/ip/route</c> menu, rows of <see cref="IpRoute"/>.</summary>
            public TikLinkList<IpRoute> Route => new(ip.InnerConnection);

            /// <summary>The <c>/ip/service</c> menu, rows of <see cref="IpService"/>.</summary>
            public TikLinkSettableList<IpService> Service => new(ip.InnerConnection);

            /// <summary>The <c>/ip/settings</c> settings, <see cref="IpSettings"/>.</summary>
            public TikLinkSingleton<IpSettings> Settings => new(ip.InnerConnection);

            /// <summary>The <c>/ip/smb</c> settings, <see cref="IpSmb"/>.</summary>
            public TikLinkSingleton<IpSmb> Smb => new(ip.InnerConnection);

            /// <summary>The <c>/ip/socks</c> settings, <see cref="IpSocks"/>.</summary>
            public TikLinkSingleton<IpSocks> Socks => new(ip.InnerConnection);

            /// <summary>The <c>/ip/ssh</c> settings, <see cref="IpSsh"/>.</summary>
            public TikLinkSingleton<IpSsh> Ssh => new(ip.InnerConnection);

            /// <summary>The <c>/ip/tftp</c> menu, rows of <see cref="IpTftp"/>.</summary>
            public TikLinkOrderedList<IpTftp> Tftp => new(ip.InnerConnection);

            /// <summary>The <c>/ip/traffic-flow</c> settings, <see cref="IpTrafficFlow"/>.</summary>
            public TikLinkSingleton<IpTrafficFlow> TrafficFlow => new(ip.InnerConnection);

            /// <summary>The <c>/ip/upnp</c> settings, <see cref="IpUpnp"/>.</summary>
            public TikLinkSingleton<IpUpnp> Upnp => new(ip.InnerConnection);

            /// <summary>The <c>/ip/vrf</c> menu, rows of <see cref="IpVrf"/>.</summary>
            public TikLinkOrderedList<IpVrf> Vrf => new(ip.InnerConnection);

        }

        /// <summary>The children of <c>/ip/dhcp-server</c>.</summary>
        /// <param name="dhcpServer">The parent node.</param>
        extension(TikLinkList<IpDhcpServer> dhcpServer)
        {
            /// <summary>The <c>/ip/dhcp-server/alert</c> menu, rows of <see cref="DhcpServerAlert"/>.</summary>
            public TikLinkList<DhcpServerAlert> Alert => new(dhcpServer.InnerConnection);

            /// <summary>The <c>/ip/dhcp-server/config</c> settings, <see cref="DhcpServerConfig"/>.</summary>
            public TikLinkSingleton<DhcpServerConfig> Config => new(dhcpServer.InnerConnection);

            /// <summary>The <c>/ip/dhcp-server/lease</c> menu, rows of <see cref="DhcpServerLease"/>.</summary>
            public TikLinkList<DhcpServerLease> Lease => new(dhcpServer.InnerConnection);

            /// <summary>The <c>/ip/dhcp-server/matcher</c> menu, rows of <see cref="DhcpServerMatcher"/>.</summary>
            public TikLinkList<DhcpServerMatcher> Matcher => new(dhcpServer.InnerConnection);

            /// <summary>The <c>/ip/dhcp-server/network</c> menu, rows of <see cref="DhcpServerNetwork"/>.</summary>
            public TikLinkList<DhcpServerNetwork> Network => new(dhcpServer.InnerConnection);

            /// <summary>The <c>/ip/dhcp-server/option</c> menu, rows of <see cref="DhcpServerOption"/>.</summary>
            public TikLinkList<DhcpServerOption> Option => new(dhcpServer.InnerConnection);

        }

        /// <summary>The children of <c>/ip/dns</c>.</summary>
        /// <param name="dns">The parent node.</param>
        extension(TikLinkSingleton<IpDns> dns)
        {
            /// <summary>The <c>/ip/dns/cache</c> menu, rows of <see cref="DnsCache"/>.</summary>
            public TikLinkReadOnlyList<DnsCache> Cache => new(dns.InnerConnection);

            /// <summary>The <c>/ip/dns/static</c> menu, rows of <see cref="DnsStatic"/>.</summary>
            public TikLinkOrderedList<DnsStatic> Static => new(dns.InnerConnection);
        }

        /// <summary>The children of <c>/ip/dns/cache</c>.</summary>
        /// <param name="cache">The parent node.</param>
        extension(TikLinkReadOnlyList<DnsCache> cache)
        {
            /// <summary>The <c>/ip/dns/cache/all</c> menu, rows of <see cref="DnsCacheAll"/>.</summary>
            public TikLinkReadOnlyList<DnsCacheAll> All => new(cache.InnerConnection);

            /// <summary>Clears the router's DNS cache; <see cref="DnsCacheConnectionExtensions.FlushDnsCache"/>.</summary>
            public void Flush()
                => cache.InnerConnection.FlushDnsCache();

            /// <summary>Clears the router's DNS cache; <see cref="DnsCacheConnectionExtensions.FlushDnsCacheAsync"/>.</summary>
            /// <param name="cancellationToken">Cancels the command.</param>
            public Task FlushAsync(CancellationToken cancellationToken = default(CancellationToken))
                => cache.InnerConnection.FlushDnsCacheAsync(cancellationToken);
        }

        /// <summary>The children of <c>/ip/firewall</c>.</summary>
        /// <param name="firewall">The parent node.</param>
        extension(TikLinkIpFirewallMenu firewall)
        {
            /// <summary>The <c>/ip/firewall/address-list</c> menu, rows of <see cref="FirewallAddressList"/>.</summary>
            public TikLinkList<FirewallAddressList> AddressList => new(firewall.InnerConnection);

            /// <summary>The <c>/ip/firewall/connection</c> menu, rows of <see cref="FirewallConnection"/>.</summary>
            public TikLinkDeletableList<FirewallConnection> Connection => new(firewall.InnerConnection);

            /// <summary>The <c>/ip/firewall/filter</c> menu, rows of <see cref="FirewallFilter"/>.</summary>
            public TikLinkOrderedList<FirewallFilter> Filter => new(firewall.InnerConnection);

            /// <summary>The <c>/ip/firewall/layer7-protocol</c> menu, rows of <see cref="FirewallLayer7Protocol"/>.</summary>
            public TikLinkList<FirewallLayer7Protocol> Layer7Protocol => new(firewall.InnerConnection);

            /// <summary>The <c>/ip/firewall/mangle</c> menu, rows of <see cref="FirewallMangle"/>.</summary>
            public TikLinkOrderedList<FirewallMangle> Mangle => new(firewall.InnerConnection);

            /// <summary>The <c>/ip/firewall/nat</c> menu, rows of <see cref="FirewallNat"/>.</summary>
            public TikLinkOrderedList<FirewallNat> Nat => new(firewall.InnerConnection);

            /// <summary>The <c>/ip/firewall/raw</c> menu, rows of <see cref="FirewallRaw"/>.</summary>
            public TikLinkOrderedList<FirewallRaw> Raw => new(firewall.InnerConnection);

            /// <summary>The <c>/ip/firewall/service-port</c> menu, rows of <see cref="FirewalServicePort"/>.</summary>
            public TikLinkSettableList<FirewalServicePort> ServicePort => new(firewall.InnerConnection);
        }

        /// <summary>The children of <c>/ip/firewall/connection</c>.</summary>
        /// <param name="connection">The parent node.</param>
        extension(TikLinkDeletableList<FirewallConnection> connection)
        {
            /// <summary>The <c>/ip/firewall/connection/tracking</c> settings, <see cref="ConnectionTracking"/>.</summary>
            public TikLinkSingleton<ConnectionTracking> Tracking => new(connection.InnerConnection);
        }

        /// <summary>The children of <c>/ip/hotspot</c>.</summary>
        /// <param name="hotspot">The parent node.</param>
        extension(TikLinkList<HotspotServer> hotspot)
        {
            /// <summary>The <c>/ip/hotspot/active</c> menu, rows of <see cref="HotspotActive"/>.</summary>
            public TikLinkDeletableList<HotspotActive> Active => new(hotspot.InnerConnection);

            /// <summary>The <c>/ip/hotspot/ip-binding</c> menu, rows of <see cref="HotspotIpBinding"/>.</summary>
            public TikLinkOrderedList<HotspotIpBinding> IpBinding => new(hotspot.InnerConnection);

            /// <summary>The <c>/ip/hotspot/profile</c> menu, rows of <see cref="HotspotServerProfile"/>.</summary>
            public TikLinkList<HotspotServerProfile> Profile => new(hotspot.InnerConnection);

            /// <summary>The <c>/ip/hotspot/user</c> menu, rows of <see cref="HotspotUser"/>.</summary>
            public TikLinkList<HotspotUser> User => new(hotspot.InnerConnection);

            /// <summary>The <c>/ip/hotspot/walled-garden</c> menu, rows of <see cref="HotspotWalledGarden"/>.</summary>
            public TikLinkOrderedList<HotspotWalledGarden> WalledGarden => new(hotspot.InnerConnection);
        }

        /// <summary>The children of <c>/ip/hotspot/user</c>.</summary>
        /// <param name="user">The parent node.</param>
        extension(TikLinkList<HotspotUser> user)
        {
            /// <summary>The <c>/ip/hotspot/user/profile</c> menu, rows of <see cref="HotspotUserProfile"/>.</summary>
            public TikLinkList<HotspotUserProfile> Profile => new(user.InnerConnection);
        }

        /// <summary>The children of <c>/ip/hotspot/walled-garden</c>.</summary>
        /// <param name="walledGarden">The parent node.</param>
        extension(TikLinkOrderedList<HotspotWalledGarden> walledGarden)
        {
            /// <summary>The <c>/ip/hotspot/walled-garden/ip</c> menu, rows of <see cref="HotspotWalledGardenIp"/>.</summary>
            public TikLinkOrderedList<HotspotWalledGardenIp> Ip => new(walledGarden.InnerConnection);
        }

        /// <summary>The children of <c>/ip/ipsec</c>.</summary>
        /// <param name="ipsec">The parent node.</param>
        extension(TikLinkIpIpsecMenu ipsec)
        {
            /// <summary>The <c>/ip/ipsec/active-peers</c> menu, rows of <see cref="IpsecActivePeers"/>.</summary>
            public TikLinkDeletableList<IpsecActivePeers> ActivePeers => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/identity</c> menu, rows of <see cref="IpsecIdentity"/>.</summary>
            public TikLinkList<IpsecIdentity> Identity => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/installed-sa</c> menu, rows of <see cref="IpsecInstalledSa"/>.</summary>
            public TikLinkReadOnlyList<IpsecInstalledSa> InstalledSa => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/key</c> menu.</summary>
            public TikLinkIpIpsecKeyMenu Key => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/mode-config</c> menu, rows of <see cref="IpsecModeConfig"/>.</summary>
            public TikLinkList<IpsecModeConfig> ModeConfig => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/peer</c> menu, rows of <see cref="IpsecPeer"/>.</summary>
            public TikLinkList<IpsecPeer> Peer => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/policy</c> menu, rows of <see cref="IpsecPolicy"/>.</summary>
            public TikLinkOrderedList<IpsecPolicy> Policy => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/profile</c> menu, rows of <see cref="IpsecProfile"/>.</summary>
            public TikLinkList<IpsecProfile> Profile => new(ipsec.InnerConnection);

            /// <summary>The <c>/ip/ipsec/proposal</c> menu, rows of <see cref="IpsecProposal"/>.</summary>
            public TikLinkList<IpsecProposal> Proposal => new(ipsec.InnerConnection);
        }

        /// <summary>The children of <c>/ip/ipsec/key</c>.</summary>
        /// <param name="key">The parent node.</param>
        extension(TikLinkIpIpsecKeyMenu key)
        {
            /// <summary>The <c>/ip/ipsec/key/rsa</c> menu, rows of <see cref="IpsecKey"/>.</summary>
            public TikLinkList<IpsecKey> Rsa => new(key.InnerConnection);
        }

        /// <summary>The children of <c>/ip/proxy</c>.</summary>
        /// <param name="proxy">The parent node.</param>
        extension(TikLinkSingleton<IpProxy> proxy)
        {
            /// <summary>The <c>/ip/proxy/access</c> menu, rows of <see cref="IpProxyAccess"/>.</summary>
            public TikLinkOrderedList<IpProxyAccess> Access => new(proxy.InnerConnection);
        }

        /// <summary>The children of <c>/ip/traffic-flow</c>.</summary>
        /// <param name="trafficFlow">The parent node.</param>
        extension(TikLinkSingleton<IpTrafficFlow> trafficFlow)
        {
            /// <summary>The <c>/ip/traffic-flow/target</c> menu, rows of <see cref="IpTrafficFlowTarget"/>.</summary>
            public TikLinkList<IpTrafficFlowTarget> Target => new(trafficFlow.InnerConnection);
        }

        /// <summary>The children of <c>/ip/upnp</c>.</summary>
        /// <param name="upnp">The parent node.</param>
        extension(TikLinkSingleton<IpUpnp> upnp)
        {
            /// <summary>The <c>/ip/upnp/interfaces</c> menu, rows of <see cref="IpUpnpInterface"/>.</summary>
            public TikLinkList<IpUpnpInterface> Interfaces => new(upnp.InnerConnection);
        }

        /// <summary>The children of <c>/ip/tftp</c>.</summary>
        /// <param name="tftp">The parent node.</param>
        extension(TikLinkOrderedList<IpTftp> tftp)
        {
            /// <summary>The <c>/ip/tftp/settings</c> settings, <see cref="IpTftpSettings"/>.</summary>
            public TikLinkSingleton<IpTftpSettings> Settings => new(tftp.InnerConnection);

        }

        /// <summary>The children of <c>/ip/smb</c>.</summary>
        /// <param name="smb">The parent node.</param>
        extension(TikLinkSingleton<IpSmb> smb)
        {
            /// <summary>The <c>/ip/smb/shares</c> menu, rows of <see cref="SmbShare"/>.</summary>
            public TikLinkList<SmbShare> Shares => new(smb.InnerConnection);

            /// <summary>The <c>/ip/smb/users</c> menu, rows of <see cref="SmbUser"/>.</summary>
            public TikLinkList<SmbUser> Users => new(smb.InnerConnection);

        }

        /// <summary>The children of <c>/ip/kid-control</c>.</summary>
        /// <param name="kidControl">The parent node.</param>
        extension(TikLinkList<IpKidControl> kidControl)
        {
            /// <summary>The <c>/ip/kid-control/device</c> menu, rows of <see cref="IpKidControlDevice"/>.</summary>
            public TikLinkList<IpKidControlDevice> Device => new(kidControl.InnerConnection);

        }
    }
}
