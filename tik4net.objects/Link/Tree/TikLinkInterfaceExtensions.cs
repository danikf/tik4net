// The /interface branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using System.Threading;
using System;
using tik4net.Objects.Interface.Bridge;
using tik4net.Objects.Interface.Dot1x;
using tik4net.Objects.Interface.Ethernet;
using tik4net.Objects.Interface.Tunnel;
using tik4net.Objects.Interface.Vpn;
using tik4net.Objects.Interface.Wifi;
using tik4net.Objects.Interface.Wireless;
using tik4net.Objects.Interface;
using tik4net.Objects.Wireguard;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>The <c>/interface/dot1x</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkInterfaceDot1xMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkInterfaceDot1xMenu(ITikConnection connection)
            : base(connection, "/interface/dot1x")
        {
        }
    }

    /// <summary>The <c>/interface</c> branch of the TikLink tree.</summary>
    public static class TikLinkInterfaceExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/interface</c> menu, rows of <see cref="Interface"/>.</summary>
            public TikLinkSettableList<Interface> Interface => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/interface</c>.</summary>
        /// <param name="interfaceMenu">The parent node.</param>
        extension(TikLinkSettableList<Interface> interfaceMenu)
        {
            /// <summary>The <c>/interface/bonding</c> menu, rows of <see cref="InterfaceBonding"/>.</summary>
            public TikLinkList<InterfaceBonding> Bonding => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/bridge</c> menu, rows of <see cref="InterfaceBridge"/>.</summary>
            public TikLinkList<InterfaceBridge> Bridge => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/dot1x</c> menu.</summary>
            public TikLinkInterfaceDot1xMenu Dot1x => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/eoip</c> menu, rows of <see cref="InterfaceEoip"/>.</summary>
            public TikLinkList<InterfaceEoip> Eoip => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/eoipv6</c> menu, rows of <see cref="InterfaceEoipv6"/>.</summary>
            public TikLinkList<InterfaceEoipv6> Eoipv6 => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/ethernet</c> menu, rows of <see cref="InterfaceEthernet"/>.</summary>
            public TikLinkSettableList<InterfaceEthernet> Ethernet => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/gre</c> menu, rows of <see cref="InterfaceGre"/>.</summary>
            public TikLinkList<InterfaceGre> Gre => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/gre6</c> menu, rows of <see cref="InterfaceGre6"/>.</summary>
            public TikLinkList<InterfaceGre6> Gre6 => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/6to4</c> menu, rows of <see cref="Interface6to4"/>. Named after the class: a C# name cannot
            /// start with a digit.</summary>
            public TikLinkList<Interface6to4> Interface6to4 => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/ipip</c> menu, rows of <see cref="InterfaceIpip"/>.</summary>
            public TikLinkList<InterfaceIpip> Ipip => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/ipipv6</c> menu, rows of <see cref="InterfaceIpipv6"/>.</summary>
            public TikLinkList<InterfaceIpipv6> Ipipv6 => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/l2tp-client</c> menu, rows of <see cref="L2tpClient"/>.</summary>
            public TikLinkList<L2tpClient> L2tpClient => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/l2tp-server</c> menu, rows of <see cref="InterfaceL2tpServer"/>.</summary>
            public TikLinkList<InterfaceL2tpServer> L2tpServer => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/list</c> menu, rows of <see cref="InterfaceList"/>.</summary>
            public TikLinkList<InterfaceList> List => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/lte</c> menu, rows of <see cref="InterfaceLte"/>.</summary>
            public TikLinkList<InterfaceLte> Lte => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/macsec</c> menu, rows of <see cref="InterfaceMacsec"/>.</summary>
            public TikLinkList<InterfaceMacsec> Macsec => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/macvlan</c> menu, rows of <see cref="InterfaceMacvlan"/>.</summary>
            public TikLinkList<InterfaceMacvlan> Macvlan => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/monitor-traffic</c> command; a result row is <see cref="InterfaceMonitorTraffic"/>.</summary>
            public TikLinkCommand<InterfaceMonitorTraffic> MonitorTraffic => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/ovpn-client</c> menu, rows of <see cref="OvpnClient"/>.</summary>
            public TikLinkList<OvpnClient> OvpnClient => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/ovpn-server</c> menu, rows of <see cref="InterfaceOvpnServer"/>.</summary>
            public TikLinkList<InterfaceOvpnServer> OvpnServer => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/pppoe-client</c> menu, rows of <see cref="InterfacePppoeClient"/>.</summary>
            public TikLinkList<InterfacePppoeClient> PppoeClient => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/pppoe-server</c> menu, rows of <see cref="InterfacePppoeServer"/>.</summary>
            public TikLinkList<InterfacePppoeServer> PppoeServer => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/pptp-client</c> menu, rows of <see cref="PptpClient"/>.</summary>
            public TikLinkList<PptpClient> PptpClient => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/pptp-server</c> menu, rows of <see cref="InterfacePptpServer"/>.</summary>
            public TikLinkList<InterfacePptpServer> PptpServer => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/sstp-client</c> menu, rows of <see cref="SstpClient"/>.</summary>
            public TikLinkList<SstpClient> SstpClient => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/sstp-server</c> menu, rows of <see cref="InterfaceSstpServer"/>.</summary>
            public TikLinkList<InterfaceSstpServer> SstpServer => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/veth</c> menu, rows of <see cref="InterfaceVeth"/>.</summary>
            public TikLinkList<InterfaceVeth> Veth => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/vlan</c> menu, rows of <see cref="InterfaceVlan"/>.</summary>
            public TikLinkList<InterfaceVlan> Vlan => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/vrrp</c> menu, rows of <see cref="InterfaceVrrp"/>.</summary>
            public TikLinkList<InterfaceVrrp> Vrrp => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/vxlan</c> menu, rows of <see cref="InterfaceVxlan"/>.</summary>
            public TikLinkList<InterfaceVxlan> Vxlan => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/wifi</c> menu, rows of <see cref="InterfaceWifi"/>.</summary>
            public TikLinkList<InterfaceWifi> Wifi => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/wireguard</c> menu, rows of <see cref="InterfaceWireguard"/>.</summary>
            public TikLinkList<InterfaceWireguard> Wireguard => new(interfaceMenu.InnerConnection);

            /// <summary>The <c>/interface/wireless</c> menu, rows of <see cref="InterfaceWireless"/>.</summary>
            public TikLinkList<InterfaceWireless> Wireless => new(interfaceMenu.InnerConnection);

        }

        /// <summary>The children of <c>/interface/bridge</c>.</summary>
        /// <param name="bridge">The parent node.</param>
        extension(TikLinkList<InterfaceBridge> bridge)
        {
            /// <summary>The <c>/interface/bridge/filter</c> menu, rows of <see cref="BridgeFilter"/>.</summary>
            public TikLinkOrderedList<BridgeFilter> Filter => new(bridge.InnerConnection);

            /// <summary>The <c>/interface/bridge/host</c> menu, rows of <see cref="BridgeHost"/>.</summary>
            public TikLinkList<BridgeHost> Host => new(bridge.InnerConnection);

            /// <summary>The <c>/interface/bridge/mdb</c> menu, rows of <see cref="BridgeMdb"/>.</summary>
            public TikLinkList<BridgeMdb> Mdb => new(bridge.InnerConnection);

            /// <summary>The <c>/interface/bridge/msti</c> menu, rows of <see cref="BridgeMsti"/>.</summary>
            public TikLinkList<BridgeMsti> Msti => new(bridge.InnerConnection);

            /// <summary>The <c>/interface/bridge/nat</c> menu, rows of <see cref="BridgeNat"/>.</summary>
            public TikLinkOrderedList<BridgeNat> Nat => new(bridge.InnerConnection);

            /// <summary>The <c>/interface/bridge/port</c> menu, rows of <see cref="BridgePort"/>.</summary>
            public TikLinkOrderedList<BridgePort> Port => new(bridge.InnerConnection);

            /// <summary>The <c>/interface/bridge/settings</c> settings, <see cref="BridgeSettings"/>.</summary>
            public TikLinkSingleton<BridgeSettings> Settings => new(bridge.InnerConnection);

            /// <summary>The <c>/interface/bridge/vlan</c> menu, rows of <see cref="BridgeVlan"/>.</summary>
            public TikLinkList<BridgeVlan> Vlan => new(bridge.InnerConnection);

        }

        /// <summary>The children of <c>/interface/ethernet</c>.</summary>
        /// <param name="ethernet">The parent node.</param>
        extension(TikLinkSettableList<InterfaceEthernet> ethernet)
        {
            /// <summary>The <c>/interface/ethernet/monitor</c> command; a result row is <see cref="EthernetMonitor"/>.</summary>
            public TikLinkCommand<EthernetMonitor> Monitor => new(ethernet.InnerConnection);
        }

        /// <summary>The children of <c>/interface/l2tp-server</c>.</summary>
        /// <param name="l2tpServer">The parent node.</param>
        extension(TikLinkList<InterfaceL2tpServer> l2tpServer)
        {
            /// <summary>The <c>/interface/l2tp-server/server</c> settings, <see cref="L2tpServer"/>.</summary>
            public TikLinkSingleton<L2tpServer> Server => new(l2tpServer.InnerConnection);
        }

        /// <summary>The children of <c>/interface/list</c>.</summary>
        /// <param name="list">The parent node.</param>
        extension(TikLinkList<InterfaceList> list)
        {
            /// <summary>The <c>/interface/list/member</c> menu, rows of <see cref="InterfaceListMember"/>.</summary>
            public TikLinkList<InterfaceListMember> Member => new(list.InnerConnection);
        }

        /// <summary>The children of <c>/interface/ovpn-server</c>.</summary>
        /// <param name="ovpnServer">The parent node.</param>
        extension(TikLinkList<InterfaceOvpnServer> ovpnServer)
        {
            /// <summary>The <c>/interface/ovpn-server/server</c> menu, rows of <see cref="OvpnServer"/>.</summary>
            public TikLinkList<OvpnServer> Server => new(ovpnServer.InnerConnection);
        }

        /// <summary>The children of <c>/interface/pppoe-client</c>.</summary>
        /// <param name="pppoeClient">The parent node.</param>
        extension(TikLinkList<InterfacePppoeClient> pppoeClient)
        {
            /// <summary>The <c>/interface/pppoe-client/monitor</c> command; a result row is <see cref="InterfacePppoeClientMonitor"/>.</summary>
            public TikLinkCommand<InterfacePppoeClientMonitor> Monitor => new(pppoeClient.InnerConnection);
        }

        /// <summary>The children of <c>/interface/pppoe-server</c>.</summary>
        /// <param name="pppoeServer">The parent node.</param>
        extension(TikLinkList<InterfacePppoeServer> pppoeServer)
        {
            /// <summary>The <c>/interface/pppoe-server/server</c> menu, rows of <see cref="InterfacePppoeserverServer"/>.</summary>
            public TikLinkList<InterfacePppoeserverServer> Server => new(pppoeServer.InnerConnection);
        }

        /// <summary>The children of <c>/interface/pptp-server</c>.</summary>
        /// <param name="pptpServer">The parent node.</param>
        extension(TikLinkList<InterfacePptpServer> pptpServer)
        {
            /// <summary>The <c>/interface/pptp-server/server</c> settings, <see cref="PptpServer"/>.</summary>
            public TikLinkSingleton<PptpServer> Server => new(pptpServer.InnerConnection);
        }

        /// <summary>The children of <c>/interface/sstp-server</c>.</summary>
        /// <param name="sstpServer">The parent node.</param>
        extension(TikLinkList<InterfaceSstpServer> sstpServer)
        {
            /// <summary>The <c>/interface/sstp-server/server</c> settings, <see cref="SstpServer"/>.</summary>
            public TikLinkSingleton<SstpServer> Server => new(sstpServer.InnerConnection);
        }

        /// <summary>The children of <c>/interface/wifi</c>.</summary>
        /// <param name="wifi">The parent node.</param>
        extension(TikLinkList<InterfaceWifi> wifi)
        {
            /// <summary>The <c>/interface/wifi/access-list</c> menu, rows of <see cref="WifiAccessList"/>.</summary>
            public TikLinkOrderedList<WifiAccessList> AccessList => new(wifi.InnerConnection);

            /// <summary>The <c>/interface/wifi/channel</c> menu, rows of <see cref="WifiChannel"/>.</summary>
            public TikLinkList<WifiChannel> Channel => new(wifi.InnerConnection);

            /// <summary>The <c>/interface/wifi/configuration</c> menu, rows of <see cref="WifiConfiguration"/>.</summary>
            public TikLinkList<WifiConfiguration> Configuration => new(wifi.InnerConnection);

            /// <summary>The <c>/interface/wifi/datapath</c> menu, rows of <see cref="WifiDatapath"/>.</summary>
            public TikLinkList<WifiDatapath> Datapath => new(wifi.InnerConnection);

            /// <summary>The <c>/interface/wifi/provisioning</c> menu, rows of <see cref="WifiProvisioning"/>.</summary>
            public TikLinkOrderedList<WifiProvisioning> Provisioning => new(wifi.InnerConnection);

            /// <summary>The <c>/interface/wifi/registration-table</c> menu, rows of <see cref="WifiRegistrationTable"/>.</summary>
            public TikLinkDeletableList<WifiRegistrationTable> RegistrationTable => new(wifi.InnerConnection);

            /// <summary>The <c>/interface/wifi/security</c> menu, rows of <see cref="WifiSecurity"/>.</summary>
            public TikLinkList<WifiSecurity> Security => new(wifi.InnerConnection);
        }

        /// <summary>The children of <c>/interface/wireguard</c>.</summary>
        /// <param name="wireguard">The parent node.</param>
        extension(TikLinkList<InterfaceWireguard> wireguard)
        {
            /// <summary>The <c>/interface/wireguard/peers</c> menu, rows of <see cref="WireguardPeer"/>.</summary>
            public TikLinkOrderedList<WireguardPeer> Peers => new(wireguard.InnerConnection);
        }

        /// <summary>The children of <c>/interface/wireless</c>.</summary>
        /// <param name="wireless">The parent node.</param>
        extension(TikLinkList<InterfaceWireless> wireless)
        {
            /// <summary>The <c>/interface/wireless/access-list</c> menu, rows of <see cref="WirelessAccessList"/>.</summary>
            public TikLinkOrderedList<WirelessAccessList> AccessList => new(wireless.InnerConnection);

            /// <summary>The <c>/interface/wireless/channels</c> menu, rows of <see cref="WirelessChannels"/>.</summary>
            public TikLinkOrderedList<WirelessChannels> Channels => new(wireless.InnerConnection);

            /// <summary>The <c>/interface/wireless/registration-table</c> menu, rows of <see cref="WirelessRegistrationTable"/>.</summary>
            public TikLinkDeletableList<WirelessRegistrationTable> RegistrationTable => new(wireless.InnerConnection);

            /// <summary>The <c>/interface/wireless/security-profiles</c> menu, rows of <see cref="WirelessSecurityProfile"/>.</summary>
            public TikLinkList<WirelessSecurityProfile> SecurityProfiles => new(wireless.InnerConnection);

            /// <summary>The <c>/interface/wireless/sniffer</c> settings, <see cref="WirelessSniffer"/>.</summary>
            public TikLinkSingleton<WirelessSniffer> Sniffer => new(wireless.InnerConnection);
        }

        /// <summary>The verbs of the <c>/interface/ethernet/monitor</c> command.</summary>
        /// <param name="monitor">The command node.</param>
        extension(TikLinkCommand<EthernetMonitor> monitor)
        {
            /// <summary>One snapshot of <paramref name="interfaceName"/>; <see cref="EthernetMonitorConnectionExtensions.GetEthernetMonitorSnapshot"/>.</summary>
            /// <param name="interfaceName">The interface to read.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public EthernetMonitor Execute(string interfaceName)
                => monitor.InnerConnection.GetEthernetMonitorSnapshot(interfaceName);

            /// <summary>One snapshot of <paramref name="interfaceName"/>; <see cref="EthernetMonitorConnectionExtensions.GetEthernetMonitorSnapshotAsync"/>.</summary>
            /// <param name="interfaceName">The interface to read.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<EthernetMonitor> ExecuteAsync(string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
                => monitor.InnerConnection.GetEthernetMonitorSnapshotAsync(interfaceName, cancellationToken);

            /// <summary>Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, each sample to <paramref name="onRow"/> as the router sends it; <see cref="EthernetMonitorConnectionExtensions.EthernetMonitorAsync(ITikConnection, string, Action{EthernetMonitor}, CancellationToken)"/>.</summary>
            /// <param name="interfaceName">The interface to monitor.</param>
            /// <param name="onRow">Called for each sample, on a background thread.</param>
            /// <param name="cancellationToken">Stops the monitor; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string interfaceName, Action<EthernetMonitor> onRow, CancellationToken cancellationToken)
                => monitor.InnerConnection.EthernetMonitorAsync(interfaceName, onRow, cancellationToken);

            /// <summary>One snapshot of each of <paramref name="interfaceNames"/>, in one command; <see cref="EthernetMonitorConnectionExtensions.GetEthernetMonitorSnapshots"/>.</summary>
            /// <param name="interfaceNames">The interfaces to read; one the router does not know fails the whole call.</param>
            /// <returns>A row for each interface, in the order named.</returns>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<EthernetMonitor> Execute(params string[] interfaceNames)
                => monitor.InnerConnection.GetEthernetMonitorSnapshots(interfaceNames);

            /// <summary>One snapshot of each of <paramref name="interfaceNames"/>, in one command; <see cref="EthernetMonitorConnectionExtensions.GetEthernetMonitorSnapshotsAsync(ITikConnection, string[])"/>.</summary>
            /// <param name="interfaceNames">The interfaces to read; one the router does not know fails the whole call.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<EthernetMonitor>> ExecuteAsync(params string[] interfaceNames)
                => monitor.InnerConnection.GetEthernetMonitorSnapshotsAsync(interfaceNames);

            /// <summary>One snapshot of each of <paramref name="interfaceNames"/>, in one command; <see cref="EthernetMonitorConnectionExtensions.GetEthernetMonitorSnapshotsAsync(ITikConnection, CancellationToken, string[])"/>.</summary>
            /// <param name="cancellationToken">Cancels the command.</param>
            /// <param name="interfaceNames">The interfaces to read; one the router does not know fails the whole call.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<EthernetMonitor>> ExecuteAsync(CancellationToken cancellationToken, params string[] interfaceNames)
                => monitor.InnerConnection.GetEthernetMonitorSnapshotsAsync(cancellationToken, interfaceNames);

            /// <summary>Monitors <paramref name="interfaceNames"/> in one command until <paramref name="cancellationToken"/> stops it, each sample, of one interface, to <paramref name="onRow"/>.</summary>
            /// <param name="interfaceNames">The interfaces to monitor.</param>
            /// <param name="onRow">Called for each sample, on a background thread.</param>
            /// <param name="cancellationToken">Stops the monitor; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string[] interfaceNames, Action<EthernetMonitor> onRow, CancellationToken cancellationToken)
                => monitor.InnerConnection.EthernetMonitorAsync(interfaceNames, onRow, cancellationToken);

#if NET8_0_OR_GREATER
            /// <summary>Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, one sample as the router sends it.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="interfaceName">The interface to monitor.</param>
            /// <param name="cancellationToken">Stops the monitor.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<EthernetMonitor> StreamAsync(string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
                => monitor.InnerConnection.EthernetMonitorStreamAsync(interfaceName, cancellationToken);

            /// <summary>Monitors <paramref name="interfaceNames"/> in one command until <paramref name="cancellationToken"/> stops it, one sample of one interface at a time.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="interfaceNames">The interfaces to monitor.</param>
            /// <param name="cancellationToken">Stops the monitor.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<EthernetMonitor> StreamAsync(string[] interfaceNames, CancellationToken cancellationToken = default(CancellationToken))
                => monitor.InnerConnection.EthernetMonitorStreamAsync(interfaceNames, cancellationToken);
#endif
        }

        /// <summary>The verbs of the <c>/interface/monitor-traffic</c> command.</summary>
        /// <param name="monitorTraffic">The command node.</param>
        extension(TikLinkCommand<InterfaceMonitorTraffic> monitorTraffic)
        {
            /// <summary>One snapshot of <paramref name="interfaceName"/>; <see cref="InterfaceMonitorTrafficConnectionExtensions.GetInterfaceMonitorTrafficSnapshot"/>.</summary>
            /// <param name="interfaceName">The interface to read.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public InterfaceMonitorTraffic Execute(string interfaceName)
                => monitorTraffic.InnerConnection.GetInterfaceMonitorTrafficSnapshot(interfaceName);

            /// <summary>One snapshot of <paramref name="interfaceName"/>; <see cref="InterfaceMonitorTrafficConnectionExtensions.GetInterfaceMonitorTrafficSnapshotAsync"/>.</summary>
            /// <param name="interfaceName">The interface to read.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<InterfaceMonitorTraffic> ExecuteAsync(string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
                => monitorTraffic.InnerConnection.GetInterfaceMonitorTrafficSnapshotAsync(interfaceName, cancellationToken);

            /// <summary>Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, each sample to <paramref name="onRow"/> as the router sends it; <see cref="InterfaceMonitorTrafficConnectionExtensions.InterfaceMonitorTrafficAsync(ITikConnection, string, Action{InterfaceMonitorTraffic}, CancellationToken)"/>.</summary>
            /// <param name="interfaceName">The interface to monitor.</param>
            /// <param name="onRow">Called for each sample, on a background thread.</param>
            /// <param name="cancellationToken">Stops the monitor; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string interfaceName, Action<InterfaceMonitorTraffic> onRow, CancellationToken cancellationToken)
                => monitorTraffic.InnerConnection.InterfaceMonitorTrafficAsync(interfaceName, onRow, cancellationToken);

            /// <summary>One snapshot of each of <paramref name="interfaceNames"/>, in one command; <see cref="InterfaceMonitorTrafficConnectionExtensions.GetInterfaceMonitorTrafficSnapshots"/>.</summary>
            /// <param name="interfaceNames">The interfaces to read; one the router does not know fails the whole call.</param>
            /// <returns>A row for each interface, in the order named.</returns>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<InterfaceMonitorTraffic> Execute(params string[] interfaceNames)
                => monitorTraffic.InnerConnection.GetInterfaceMonitorTrafficSnapshots(interfaceNames);

            /// <summary>One snapshot of each of <paramref name="interfaceNames"/>, in one command; <see cref="InterfaceMonitorTrafficConnectionExtensions.GetInterfaceMonitorTrafficSnapshotsAsync(ITikConnection, string[])"/>.</summary>
            /// <param name="interfaceNames">The interfaces to read; one the router does not know fails the whole call.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<InterfaceMonitorTraffic>> ExecuteAsync(params string[] interfaceNames)
                => monitorTraffic.InnerConnection.GetInterfaceMonitorTrafficSnapshotsAsync(interfaceNames);

            /// <summary>One snapshot of each of <paramref name="interfaceNames"/>, in one command; <see cref="InterfaceMonitorTrafficConnectionExtensions.GetInterfaceMonitorTrafficSnapshotsAsync(ITikConnection, CancellationToken, string[])"/>.</summary>
            /// <param name="cancellationToken">Cancels the command.</param>
            /// <param name="interfaceNames">The interfaces to read; one the router does not know fails the whole call.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<InterfaceMonitorTraffic>> ExecuteAsync(CancellationToken cancellationToken, params string[] interfaceNames)
                => monitorTraffic.InnerConnection.GetInterfaceMonitorTrafficSnapshotsAsync(cancellationToken, interfaceNames);

            /// <summary>Monitors <paramref name="interfaceNames"/> in one command until <paramref name="cancellationToken"/> stops it, each sample, of one interface, to <paramref name="onRow"/>.</summary>
            /// <param name="interfaceNames">The interfaces to monitor.</param>
            /// <param name="onRow">Called for each sample, on a background thread.</param>
            /// <param name="cancellationToken">Stops the monitor; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string[] interfaceNames, Action<InterfaceMonitorTraffic> onRow, CancellationToken cancellationToken)
                => monitorTraffic.InnerConnection.InterfaceMonitorTrafficAsync(interfaceNames, onRow, cancellationToken);

#if NET8_0_OR_GREATER
            /// <summary>Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, one sample as the router sends it.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="interfaceName">The interface to monitor.</param>
            /// <param name="cancellationToken">Stops the monitor.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<InterfaceMonitorTraffic> StreamAsync(string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
                => monitorTraffic.InnerConnection.InterfaceMonitorTrafficStreamAsync(interfaceName, cancellationToken);

            /// <summary>Monitors <paramref name="interfaceNames"/> in one command until <paramref name="cancellationToken"/> stops it, one sample of one interface at a time.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="interfaceNames">The interfaces to monitor.</param>
            /// <param name="cancellationToken">Stops the monitor.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<InterfaceMonitorTraffic> StreamAsync(string[] interfaceNames, CancellationToken cancellationToken = default(CancellationToken))
                => monitorTraffic.InnerConnection.InterfaceMonitorTrafficStreamAsync(interfaceNames, cancellationToken);
#endif
        }

        /// <summary>The verbs of the <c>/interface/pppoe-client/monitor</c> command.</summary>
        /// <param name="pppoeMonitor">The command node.</param>
        extension(TikLinkCommand<InterfacePppoeClientMonitor> pppoeMonitor)
        {
            /// <summary>One snapshot of <paramref name="interfaceName"/>; <see cref="InterfacePppoeClientMonitorConnectionExtensions.GetInterfacePppoeClientMonitorSnapshot"/>.</summary>
            /// <param name="interfaceName">The interface to read.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public InterfacePppoeClientMonitor Execute(string interfaceName)
                => pppoeMonitor.InnerConnection.GetInterfacePppoeClientMonitorSnapshot(interfaceName);

            /// <summary>One snapshot of <paramref name="interfaceName"/>; <see cref="InterfacePppoeClientMonitorConnectionExtensions.GetInterfacePppoeClientMonitorSnapshotAsync"/>.</summary>
            /// <param name="interfaceName">The interface to read.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<InterfacePppoeClientMonitor> ExecuteAsync(string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
                => pppoeMonitor.InnerConnection.GetInterfacePppoeClientMonitorSnapshotAsync(interfaceName, cancellationToken);

            /// <summary>Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, each sample to <paramref name="onRow"/> as the router sends it; <see cref="InterfacePppoeClientMonitorConnectionExtensions.InterfacePppoeClientMonitorAsync"/>.</summary>
            /// <param name="interfaceName">The interface to monitor.</param>
            /// <param name="onRow">Called for each sample, on a background thread.</param>
            /// <param name="cancellationToken">Stops the monitor; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string interfaceName, Action<InterfacePppoeClientMonitor> onRow, CancellationToken cancellationToken)
                => pppoeMonitor.InnerConnection.InterfacePppoeClientMonitorAsync(interfaceName, onRow, cancellationToken);

#if NET8_0_OR_GREATER
            /// <summary>Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, one sample as the router sends it.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="interfaceName">The interface to monitor.</param>
            /// <param name="cancellationToken">Stops the monitor.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<InterfacePppoeClientMonitor> StreamAsync(string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
                => pppoeMonitor.InnerConnection.InterfacePppoeClientMonitorStreamAsync(interfaceName, cancellationToken);
#endif
        }

        /// <summary>The children of <c>/interface/dot1x</c>.</summary>
        /// <param name="dot1x">The parent node.</param>
        extension(TikLinkInterfaceDot1xMenu dot1x)
        {
            /// <summary>The <c>/interface/dot1x/client</c> menu, rows of <see cref="Dot1xClient"/>.</summary>
            public TikLinkList<Dot1xClient> Client => new(dot1x.InnerConnection);

            /// <summary>The <c>/interface/dot1x/server</c> menu, rows of <see cref="Dot1xServer"/>.</summary>
            public TikLinkList<Dot1xServer> Server => new(dot1x.InnerConnection);

        }

        /// <summary>The children of <c>/interface/dot1x/server</c>.</summary>
        /// <param name="server">The parent node.</param>
        extension(TikLinkList<Dot1xServer> server)
        {
            /// <summary>The <c>/interface/dot1x/server/active</c> menu, rows of <see cref="Dot1xServerActive"/>.</summary>
            public TikLinkDeletableList<Dot1xServerActive> Active => new(server.InnerConnection);

            /// <summary>The <c>/interface/dot1x/server/state</c> menu, rows of <see cref="Dot1xServerState"/>.</summary>
            public TikLinkReadOnlyList<Dot1xServerState> State => new(server.InnerConnection);

        }

        /// <summary>The children of <c>/interface/macsec</c>.</summary>
        /// <param name="macsec">The parent node.</param>
        extension(TikLinkList<InterfaceMacsec> macsec)
        {
            /// <summary>The <c>/interface/macsec/profile</c> menu, rows of <see cref="InterfaceMacsecProfile"/>.</summary>
            public TikLinkList<InterfaceMacsecProfile> Profile => new(macsec.InnerConnection);

        }
    }
}
