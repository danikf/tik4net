// The /tool branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;
using tik4net.Objects.Tool;
using tik4net.Objects.Tool.Graphing;
using tik4net.Objects.Tool.MacServer;
using tik4net.Objects.Tool.Romon;

namespace tik4net.Link
{
    /// <summary>The <c>/tool</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkToolMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkToolMenu(ITikConnection connection)
            : base(connection, "/tool")
        {
        }
    }

    /// <summary>The <c>/tool/graphing</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkToolGraphingMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkToolGraphingMenu(ITikConnection connection)
            : base(connection, "/tool/graphing")
        {
        }
    }

    /// <summary>
    /// The <c>/tool/wol</c> command of the TikLink tree: sends a Wake-on-LAN magic packet. It has no entity and no result;
    /// its verbs are <c>Execute</c> and <c>ExecuteAsync</c>, forwarding to <see cref="ToolWol"/>.
    /// </summary>
    public sealed class TikLinkToolWolCommand
    {
        /// <summary>The command over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the command is sent over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkToolWolCommand(ITikConnection connection)
        {
            tik4net.Helpers.Guard.ArgumentNotNull(connection, nameof(connection));
            InnerConnection = connection;
        }

        /// <summary>The connection the command is sent over.</summary>
        public ITikConnection InnerConnection { get; }

        /// <summary>The command in API form.</summary>
        internal string CommandPath => "/tool/wol";
    }

    /// <summary>The <c>/tool</c> branch of the TikLink tree.</summary>
    public static class TikLinkToolExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/tool</c> menu.</summary>
            public TikLinkToolMenu Tool => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/tool</c>.</summary>
        /// <param name="tool">The parent node.</param>
        extension(TikLinkToolMenu tool)
        {
            /// <summary>The <c>/tool/bandwidth-server</c> settings, <see cref="ToolBandwidthServer"/>.</summary>
            public TikLinkSingleton<ToolBandwidthServer> BandwidthServer => new(tool.InnerConnection);

            /// <summary>The <c>/tool/e-mail</c> settings, <see cref="ToolEmail"/>.</summary>
            public TikLinkSingleton<ToolEmail> EMail => new(tool.InnerConnection);

            /// <summary>The <c>/tool/graphing</c> menu.</summary>
            public TikLinkToolGraphingMenu Graphing => new(tool.InnerConnection);

            /// <summary>The <c>/tool/mac-server</c> settings, <see cref="ToolMacServer"/>.</summary>
            public TikLinkSingleton<ToolMacServer> MacServer => new(tool.InnerConnection);

            /// <summary>The <c>/tool/netwatch</c> menu, rows of <see cref="ToolNetwatch"/>.</summary>
            public TikLinkList<ToolNetwatch> Netwatch => new(tool.InnerConnection);

            /// <summary>The <c>/tool/ping</c> command; a result row is <see cref="ToolPing"/>.</summary>
            public TikLinkCommand<ToolPing> Ping => new(tool.InnerConnection);

            /// <summary>The <c>/tool/romon</c> settings, <see cref="ToolRomon"/>.</summary>
            public TikLinkSingleton<ToolRomon> Romon => new(tool.InnerConnection);

            /// <summary>The <c>/tool/sms</c> settings, <see cref="ToolSms"/>.</summary>
            public TikLinkSingleton<ToolSms> Sms => new(tool.InnerConnection);

            /// <summary>The <c>/tool/torch</c> command; a result row is <see cref="ToolTorch"/>.</summary>
            public TikLinkCommand<ToolTorch> Torch => new(tool.InnerConnection);

            /// <summary>The <c>/tool/traceroute</c> command; a result row is <see cref="ToolTraceroute"/>.</summary>
            public TikLinkCommand<ToolTraceroute> Traceroute => new(tool.InnerConnection);

            /// <summary>The <c>/tool/wol</c> command: sends a Wake-on-LAN magic packet.</summary>
            public TikLinkToolWolCommand Wol => new(tool.InnerConnection);

        }

        /// <summary>The children of <c>/tool/graphing</c>.</summary>
        /// <param name="graphing">The parent node.</param>
        extension(TikLinkToolGraphingMenu graphing)
        {
            /// <summary>The <c>/tool/graphing/interface</c> menu, rows of <see cref="GraphingInterface"/>.</summary>
            public TikLinkList<GraphingInterface> Interface => new(graphing.InnerConnection);

            /// <summary>The <c>/tool/graphing/queue</c> menu, rows of <see cref="GraphingQueue"/>.</summary>
            public TikLinkList<GraphingQueue> Queue => new(graphing.InnerConnection);

            /// <summary>The <c>/tool/graphing/resource</c> menu, rows of <see cref="GraphingResource"/>.</summary>
            public TikLinkList<GraphingResource> Resource => new(graphing.InnerConnection);
        }

        /// <summary>The children of <c>/tool/mac-server</c>.</summary>
        /// <param name="macServer">The parent node.</param>
        extension(TikLinkSingleton<ToolMacServer> macServer)
        {
            /// <summary>The <c>/tool/mac-server/mac-winbox</c> settings, <see cref="ToolMacServerWinbox"/>.</summary>
            public TikLinkSingleton<ToolMacServerWinbox> MacWinbox => new(macServer.InnerConnection);
        }

        /// <summary>The children of <c>/tool/romon</c>.</summary>
        /// <param name="romon">The parent node.</param>
        extension(TikLinkSingleton<ToolRomon> romon)
        {
            /// <summary>The <c>/tool/romon/discover</c> command; a result row is <see cref="ToolRomonDiscover"/>.</summary>
            public TikLinkCommand<ToolRomonDiscover> Discover => new(romon.InnerConnection);

            /// <summary>The <c>/tool/romon/ping</c> command; a result row is <see cref="ToolRomonPing"/>.</summary>
            public TikLinkCommand<ToolRomonPing> Ping => new(romon.InnerConnection);

            /// <summary>The <c>/tool/romon/port</c> menu, rows of <see cref="ToolRomonPort"/>.</summary>
            public TikLinkList<ToolRomonPort> Port => new(romon.InnerConnection);
        }

        /// <summary>The verbs of the <c>/tool/wol</c> command.</summary>
        /// <param name="wol">The command node.</param>
        extension(TikLinkToolWolCommand wol)
        {
            /// <summary>Sends a Wake-on-LAN magic packet to <paramref name="macAddress"/>; <see cref="ToolWol.ExecuteWol(ITikConnection, MacAddress, string?)"/>.</summary>
            /// <param name="macAddress">The MAC address of the device to wake.</param>
            /// <param name="iface">The interface to send the packet from; <see langword="null"/> sends it out of the default gateway's interface.</param>
            /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is <see langword="null"/>; nothing is sent.</exception>
            public void Execute(MacAddress macAddress, string? iface = null)
                => wol.InnerConnection.ExecuteWol(macAddress, iface);

            /// <summary>Sends a Wake-on-LAN magic packet to <paramref name="macAddress"/>; <see cref="ToolWol.ExecuteWol(ITikConnection, string, string?)"/>.</summary>
            /// <param name="macAddress">The MAC address of the device to wake, <c>AA:BB:CC:DD:EE:FF</c>.</param>
            /// <param name="iface">The interface to send the packet from; <see langword="null"/> sends it out of the default gateway's interface.</param>
            /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is <see langword="null"/>; nothing is sent.</exception>
            /// <exception cref="ArgumentException"><paramref name="macAddress"/> is not a MAC address; nothing is sent.</exception>
            public void Execute(string macAddress, string? iface = null)
                => wol.InnerConnection.ExecuteWol(macAddress, iface);

            /// <summary>Sends a Wake-on-LAN magic packet to <paramref name="macAddress"/>; <see cref="ToolWol.ExecuteWolAsync(ITikConnection, MacAddress, string?, CancellationToken)"/>.</summary>
            /// <param name="macAddress">The MAC address of the device to wake.</param>
            /// <param name="iface">The interface to send the packet from; <see langword="null"/> sends it out of the default gateway's interface.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is <see langword="null"/>; nothing is sent.</exception>
            public Task ExecuteAsync(MacAddress macAddress, string? iface = null, CancellationToken cancellationToken = default(CancellationToken))
                => wol.InnerConnection.ExecuteWolAsync(macAddress, iface, cancellationToken);

            /// <summary>Sends a Wake-on-LAN magic packet to <paramref name="macAddress"/>; <see cref="ToolWol.ExecuteWolAsync(ITikConnection, string, string?, CancellationToken)"/>.</summary>
            /// <param name="macAddress">The MAC address of the device to wake, <c>AA:BB:CC:DD:EE:FF</c>.</param>
            /// <param name="iface">The interface to send the packet from; <see langword="null"/> sends it out of the default gateway's interface.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is <see langword="null"/>; nothing is sent.</exception>
            /// <exception cref="ArgumentException"><paramref name="macAddress"/> is not a MAC address; nothing is sent.</exception>
            public Task ExecuteAsync(string macAddress, string? iface = null, CancellationToken cancellationToken = default(CancellationToken))
                => wol.InnerConnection.ExecuteWolAsync(macAddress, iface, cancellationToken);
        }

        /// <summary>The verbs of the <c>/ping</c> command.</summary>
        /// <param name="ping">The command node.</param>
        extension(TikLinkCommand<ToolPing> ping)
        {
            /// <summary>Pings <paramref name="address"/> <paramref name="count"/> times; <see cref="ToolPingConnectionExtensions.Ping(ITikConnection, string, int)"/>.</summary>
            /// <param name="address">Address to ping.</param>
            /// <param name="count">Number of pings.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolPing> Execute(string address, int count)
                => ping.InnerConnection.Ping(address, count);

            /// <summary>Pings the address <paramref name="options"/> name, the way they say, <paramref name="count"/> times; <see cref="ToolPingConnectionExtensions.Ping(ITikConnection, ToolPingOptions, int)"/>.</summary>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="count">Number of pings.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolPing> Execute(ToolPingOptions options, int count)
                => ping.InnerConnection.Ping(options, count);

            /// <summary>Pings <paramref name="address"/> <paramref name="count"/> times; <see cref="ToolPingConnectionExtensions.PingAsync(ITikConnection, string, int, CancellationToken)"/>.</summary>
            /// <param name="address">Address to ping.</param>
            /// <param name="count">Number of pings.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolPing>> ExecuteAsync(string address, int count, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingAsync(address, count, cancellationToken);

            /// <summary>Pings the address <paramref name="options"/> name, the way they say, <paramref name="count"/> times; <see cref="ToolPingConnectionExtensions.PingAsync(ITikConnection, ToolPingOptions, int, CancellationToken)"/>.</summary>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="count">Number of pings.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolPing>> ExecuteAsync(ToolPingOptions options, int count, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingAsync(options, count, cancellationToken);

            /// <summary>Pings <paramref name="address"/> until <paramref name="cancellationToken"/> stops it, each echo's row to <paramref name="onRow"/> as it arrives; <see cref="ToolPingConnectionExtensions.PingMonitorAsync(ITikConnection, string, Action{ToolPing}, CancellationToken)"/>. REST refuses it: give a count there.</summary>
            /// <param name="address">Address to ping.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the ping; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string address, Action<ToolPing> onRow, CancellationToken cancellationToken)
                => ping.InnerConnection.PingMonitorAsync(address, onRow, cancellationToken);

            /// <summary>Pings <paramref name="address"/> <paramref name="count"/> times, each echo's row to <paramref name="onRow"/> as it arrives; <see cref="ToolPingConnectionExtensions.PingMonitorAsync(ITikConnection, string, int, Action{ToolPing}, CancellationToken)"/>.</summary>
            /// <param name="address">Address to ping.</param>
            /// <param name="count">Number of pings.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the ping early; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string address, int count, Action<ToolPing> onRow, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingMonitorAsync(address, count, onRow, cancellationToken);

            /// <summary>Pings the address <paramref name="options"/> name, the way they say, until <paramref name="cancellationToken"/> stops it, each echo's row to <paramref name="onRow"/> as it arrives; <see cref="ToolPingConnectionExtensions.PingMonitorAsync(ITikConnection, ToolPingOptions, Action{ToolPing}, CancellationToken)"/>. REST refuses it: give a count there.</summary>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the ping; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(ToolPingOptions options, Action<ToolPing> onRow, CancellationToken cancellationToken)
                => ping.InnerConnection.PingMonitorAsync(options, onRow, cancellationToken);

            /// <summary>Pings the address <paramref name="options"/> name, the way they say, <paramref name="count"/> times, each echo's row to <paramref name="onRow"/> as it arrives; <see cref="ToolPingConnectionExtensions.PingMonitorAsync(ITikConnection, ToolPingOptions, int, Action{ToolPing}, CancellationToken)"/>.</summary>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="count">Number of pings.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the ping early; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(ToolPingOptions options, int count, Action<ToolPing> onRow, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingMonitorAsync(options, count, onRow, cancellationToken);

#if NET8_0_OR_GREATER
            /// <summary>Pings <paramref name="address"/> until it is stopped, one row per echo as it arrives.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router. REST
            /// refuses it with <see cref="TikConnectionCapabilityNotSupportedException"/>: it answers a command only once it has
            /// ended, and this one does not end. Give a count there.</remarks>
            /// <param name="address">Address to ping.</param>
            /// <param name="cancellationToken">Stops the ping.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolPing> StreamAsync(string address, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingStreamAsync(address, cancellationToken);

            /// <summary>Pings <paramref name="address"/> <paramref name="count"/> times, one row per echo as it arrives.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="address">Address to ping.</param>
            /// <param name="count">Number of pings.</param>
            /// <param name="cancellationToken">Stops the ping.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolPing> StreamAsync(string address, int count, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingStreamAsync(address, count, cancellationToken);

            /// <summary>Pings the address <paramref name="options"/> name, the way they say, until it is stopped, one row per echo as it arrives.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router. REST
            /// refuses it with <see cref="TikConnectionCapabilityNotSupportedException"/>. Give a count there.</remarks>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="cancellationToken">Stops the ping.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolPing> StreamAsync(ToolPingOptions options, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingStreamAsync(options, cancellationToken);

            /// <summary>Pings the address <paramref name="options"/> name, the way they say, <paramref name="count"/> times, one row per echo as it arrives.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="count">Number of pings.</param>
            /// <param name="cancellationToken">Stops the ping.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolPing> StreamAsync(ToolPingOptions options, int count, CancellationToken cancellationToken = default(CancellationToken))
                => ping.InnerConnection.PingStreamAsync(options, count, cancellationToken);
#endif
        }

        /// <summary>The verbs of the <c>/tool/traceroute</c> command.</summary>
        /// <param name="traceroute">The command node.</param>
        extension(TikLinkCommand<ToolTraceroute> traceroute)
        {
            /// <summary>Traceroutes <paramref name="address"/>; <see cref="ToolTracerouteConnectionExtensions.Traceroute(ITikConnection, string)"/>.</summary>
            /// <param name="address">Address to trace.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolTraceroute> Execute(string address)
                => traceroute.InnerConnection.Traceroute(address);

            /// <summary>Traceroutes the address <paramref name="options"/> name, the way they say; <see cref="ToolTracerouteConnectionExtensions.Traceroute(ITikConnection, ToolTracerouteOptions, int)"/>.</summary>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="count">Number of rounds; each reports every hop again, with its running counters.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolTraceroute> Execute(ToolTracerouteOptions options, int count = 1)
                => traceroute.InnerConnection.Traceroute(options, count);

            /// <summary>Traceroutes <paramref name="address"/>; <see cref="ToolTracerouteConnectionExtensions.TracerouteAsync(ITikConnection, string, CancellationToken)"/>.</summary>
            /// <param name="address">Address to trace.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolTraceroute>> ExecuteAsync(string address, CancellationToken cancellationToken = default(CancellationToken))
                => traceroute.InnerConnection.TracerouteAsync(address, cancellationToken);

            /// <summary>Traceroutes the address <paramref name="options"/> name, the way they say; <see cref="ToolTracerouteConnectionExtensions.TracerouteAsync(ITikConnection, ToolTracerouteOptions, int, CancellationToken)"/>.</summary>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="count">Number of rounds; each reports every hop again, with its running counters.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolTraceroute>> ExecuteAsync(ToolTracerouteOptions options, int count = 1, CancellationToken cancellationToken = default(CancellationToken))
                => traceroute.InnerConnection.TracerouteAsync(options, count, cancellationToken);

            /// <summary>Traceroutes <paramref name="address"/> until <paramref name="cancellationToken"/> stops it, every hop again each round to <paramref name="onRow"/>; <see cref="ToolTracerouteConnectionExtensions.TracerouteMonitorAsync(ITikConnection, string, Action{ToolTraceroute}, CancellationToken)"/>. REST refuses it.</summary>
            /// <param name="address">Address to trace.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the traceroute; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string address, Action<ToolTraceroute> onRow, CancellationToken cancellationToken)
                => traceroute.InnerConnection.TracerouteMonitorAsync(address, onRow, cancellationToken);

            /// <summary>Traceroutes the address <paramref name="options"/> name, the way they say, until <paramref name="cancellationToken"/> stops it, every hop again each round to <paramref name="onRow"/>; <see cref="ToolTracerouteConnectionExtensions.TracerouteMonitorAsync(ITikConnection, ToolTracerouteOptions, Action{ToolTraceroute}, CancellationToken)"/>. REST refuses it.</summary>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the traceroute; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(ToolTracerouteOptions options, Action<ToolTraceroute> onRow, CancellationToken cancellationToken)
                => traceroute.InnerConnection.TracerouteMonitorAsync(options, onRow, cancellationToken);

#if NET8_0_OR_GREATER
            /// <summary>Traceroutes <paramref name="address"/> until it is stopped: every hop again each round (about a second),
            /// with its running counters (<see cref="ToolTraceroute.Sent"/> is the round), as the router sends them.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router. REST
            /// refuses it with <see cref="TikConnectionCapabilityNotSupportedException"/>: it answers a command only once it has
            /// ended, and this one does not end.</remarks>
            /// <param name="address">Address to trace.</param>
            /// <param name="cancellationToken">Stops the traceroute.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolTraceroute> StreamAsync(string address, CancellationToken cancellationToken = default(CancellationToken))
                => traceroute.InnerConnection.TracerouteStreamAsync(address, cancellationToken);

            /// <summary>Traceroutes the address <paramref name="options"/> name, the way they say, until it is stopped: every hop again each round.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router. REST
            /// refuses it with <see cref="TikConnectionCapabilityNotSupportedException"/>.</remarks>
            /// <param name="options">The address and the command's other inputs.</param>
            /// <param name="cancellationToken">Stops the traceroute.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolTraceroute> StreamAsync(ToolTracerouteOptions options, CancellationToken cancellationToken = default(CancellationToken))
                => traceroute.InnerConnection.TracerouteStreamAsync(options, cancellationToken);
#endif
        }

        /// <summary>The verbs of the <c>/tool/torch</c> command.</summary>
        /// <param name="torch">The command node.</param>
        extension(TikLinkCommand<ToolTorch> torch)
        {
            /// <summary>Torch on <paramref name="interfaceName"/> for <paramref name="duration"/>; <see cref="ToolTorchConnectionExtensions.Torch(ITikConnection, string, TimeSpan)"/>.</summary>
            /// <param name="interfaceName">The interface to watch.</param>
            /// <param name="duration">How long to watch.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolTorch> Execute(string interfaceName, TimeSpan duration)
                => torch.InnerConnection.Torch(interfaceName, duration);

            /// <summary>Torch on the interface and the traffic <paramref name="options"/> name, for <paramref name="duration"/>; <see cref="ToolTorchConnectionExtensions.Torch(ITikConnection, ToolTorchOptions, TimeSpan)"/>.</summary>
            /// <param name="options">The interface and the filters.</param>
            /// <param name="duration">How long to watch.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolTorch> Execute(ToolTorchOptions options, TimeSpan duration)
                => torch.InnerConnection.Torch(options, duration);

            /// <summary>Torch on <paramref name="interfaceName"/> for <paramref name="duration"/>; <see cref="ToolTorchConnectionExtensions.TorchAsync(ITikConnection, string, TimeSpan, CancellationToken)"/>.</summary>
            /// <param name="interfaceName">The interface to watch.</param>
            /// <param name="duration">How long to watch.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolTorch>> ExecuteAsync(string interfaceName, TimeSpan duration, CancellationToken cancellationToken = default(CancellationToken))
                => torch.InnerConnection.TorchAsync(interfaceName, duration, cancellationToken);

            /// <summary>Torch on the interface and the traffic <paramref name="options"/> name, for <paramref name="duration"/>; <see cref="ToolTorchConnectionExtensions.TorchAsync(ITikConnection, ToolTorchOptions, TimeSpan, CancellationToken)"/>.</summary>
            /// <param name="options">The interface and the filters.</param>
            /// <param name="duration">How long to watch.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolTorch>> ExecuteAsync(ToolTorchOptions options, TimeSpan duration, CancellationToken cancellationToken = default(CancellationToken))
                => torch.InnerConnection.TorchAsync(options, duration, cancellationToken);

            /// <summary>Torch on <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, each row to <paramref name="onRow"/> as the router sends it; <see cref="ToolTorchConnectionExtensions.TorchMonitorAsync(ITikConnection, string, Action{ToolTorch}, CancellationToken)"/>.</summary>
            /// <param name="interfaceName">The interface to watch.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the torch; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(string interfaceName, Action<ToolTorch> onRow, CancellationToken cancellationToken)
                => torch.InnerConnection.TorchMonitorAsync(interfaceName, onRow, cancellationToken);

            /// <summary>Torch on the interface and the traffic <paramref name="options"/> name until <paramref name="cancellationToken"/> stops it, each row to <paramref name="onRow"/> as the router sends it; <see cref="ToolTorchConnectionExtensions.TorchMonitorAsync(ITikConnection, ToolTorchOptions, Action{ToolTorch}, CancellationToken)"/>.</summary>
            /// <param name="options">The interface and the filters.</param>
            /// <param name="onRow">Called for each row, on a background thread.</param>
            /// <param name="cancellationToken">Stops the torch; the task then ends with <see cref="OperationCanceledException"/>.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task MonitorAsync(ToolTorchOptions options, Action<ToolTorch> onRow, CancellationToken cancellationToken)
                => torch.InnerConnection.TorchMonitorAsync(options, onRow, cancellationToken);

#if NET8_0_OR_GREATER
            /// <summary>Torch on <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, each row as the router sends it.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="interfaceName">The interface to watch.</param>
            /// <param name="cancellationToken">Stops the torch.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolTorch> StreamAsync(string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
                => torch.InnerConnection.TorchStreamAsync(interfaceName, cancellationToken);

            /// <summary>Torch on the interface and the traffic <paramref name="options"/> name until <paramref name="cancellationToken"/> stops it, each row as the router sends it.</summary>
            /// <remarks>net10.0 only. Needs <see cref="TikConnectionCapability.Listen"/>; nothing is sent until the enumeration starts,
            /// and leaving the loop or cancelling <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
            /// <param name="options">The interface and the filters.</param>
            /// <param name="cancellationToken">Stops the torch.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IAsyncEnumerable<ToolTorch> StreamAsync(ToolTorchOptions options, CancellationToken cancellationToken = default(CancellationToken))
                => torch.InnerConnection.TorchStreamAsync(options, cancellationToken);
#endif
        }

        /// <summary>The verbs of the <c>/tool/romon/discover</c> command.</summary>
        /// <param name="discover">The command node.</param>
        extension(TikLinkCommand<ToolRomonDiscover> discover)
        {
            /// <summary>Scans the RoMON overlay, each neighbour once; <see cref="ToolRomonDiscoverConnectionExtensions.RomonDiscover"/>.</summary>
            /// <param name="duration">How long to scan; 3 seconds when omitted, at least 2 seconds.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolRomonDiscover> Execute(TimeSpan? duration = null)
                => discover.InnerConnection.RomonDiscover(duration);

            /// <summary>Scans the RoMON overlay, each neighbour once; <see cref="ToolRomonDiscoverConnectionExtensions.RomonDiscoverAsync"/>.</summary>
            /// <param name="duration">How long to scan; 3 seconds when omitted, at least 2 seconds.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolRomonDiscover>> ExecuteAsync(TimeSpan? duration = null, CancellationToken cancellationToken = default(CancellationToken))
                => discover.InnerConnection.RomonDiscoverAsync(duration, cancellationToken);
        }

        /// <summary>The verbs of the <c>/tool/romon/ping</c> command.</summary>
        /// <param name="romonPing">The command node.</param>
        extension(TikLinkCommand<ToolRomonPing> romonPing)
        {
            /// <summary>Sends <paramref name="count"/> RoMON echoes to <paramref name="romonId"/>; <see cref="ToolRomonPingConnectionExtensions.RomonPing"/>.</summary>
            /// <param name="romonId">The target's RoMON id.</param>
            /// <param name="count">Number of echoes.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public IList<ToolRomonPing> Execute(string romonId, int count = 4)
                => romonPing.InnerConnection.RomonPing(romonId, count);

            /// <summary>Sends <paramref name="count"/> RoMON echoes to <paramref name="romonId"/>; <see cref="ToolRomonPingConnectionExtensions.RomonPingAsync"/>.</summary>
            /// <param name="romonId">The target's RoMON id.</param>
            /// <param name="count">Number of echoes.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
            [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
            public Task<IList<ToolRomonPing>> ExecuteAsync(string romonId, int count = 4, CancellationToken cancellationToken = default(CancellationToken))
                => romonPing.InnerConnection.RomonPingAsync(romonId, count, cancellationToken);
        }

        /// <summary>The children of <c>/tool/sms</c>.</summary>
        /// <param name="sms">The parent node.</param>
        extension(TikLinkSingleton<ToolSms> sms)
        {
            /// <summary>The <c>/tool/sms/inbox</c> menu, rows of <see cref="ToolSmsInbox"/>.</summary>
            public TikLinkDeletableList<ToolSmsInbox> Inbox => new(sms.InnerConnection);

        }
    }
}
