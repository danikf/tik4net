using System;
using System.Collections.Generic;
using System.Threading;
using tik4net.Helpers;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

namespace tik4net.Objects.Interface
{
    /// <summary>
    /// /interface/pppoe-client/monitor
    /// Read-only snapshot of the runtime state of a PPPoE client interface, as reported by the "monitor" command.
    /// </summary>
    [TikEntity("/interface/pppoe-client/monitor", LoadCommand ="", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None)]
    public class InterfacePppoeClientMonitor
    {
        /// <summary>status — Current connection status of the PPPoE client (read-only).</summary>
        [TikProperty("status", IsReadOnly = true)]
        public TikField<string?> Status { get; private set; }

        /// <summary>uptime — How long the current connection has been up (read-only).</summary>
        [TikProperty("uptime", IsMandatory = false, IsReadOnly = true)]
        public TikField<TikDuration?> Uptime { get; private set; }

        /// <summary>active-links — Number of active PPPoE links (read-only).</summary>
        [TikProperty("active-links", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> ActiveLinks { get; private set; }

        /// <summary>encoding — Encoding negotiated with the access concentrator (read-only).</summary>
        [TikProperty("encoding", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> Encoding { get; private set; }

        /// <summary>service-name — Service name of the connected access concentrator (read-only).</summary>
        [TikProperty("service-name", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> ServiceName { get; private set; }

        /// <summary>ac-name — Name of the connected access concentrator (read-only).</summary>
        [TikProperty("ac-name", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> AcName { get; private set; }

        /// <summary>ac-mac — MAC address of the connected access concentrator (read-only).</summary>
        [TikProperty("ac-mac", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> AcMac { get; private set; }

        /// <summary>mtu — Maximum Transmit Unit negotiated for the current connection (read-only).</summary>
        [TikProperty("mtu", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> Mtu { get; private set; }

        /// <summary>mru — Maximum Receive Unit negotiated for the current connection (read-only).</summary>
        [TikProperty("mru", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> Mru { get; private set; }

        /// <summary>local-address — Local IP address assigned for the current connection (read-only).</summary>
        [TikProperty("local-address", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> LocalAddress { get; private set; }

        /// <summary>remote-address — Remote (server) IP address for the current connection (read-only).</summary>
        [TikProperty("remote-address", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> RemoteAddress { get; private set; }
    }

    /// <summary>
    /// Connection extension class for <see cref="InterfacePppoeClientMonitor"/>
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class InterfacePppoeClientMonitorConnectionExtensions
    {
        /// <summary>
        /// Gets snapshot of actual values for given <paramref name="interfaceName"/>.
        /// </summary>
        public static InterfacePppoeClientMonitor GetInterfacePppoeClientMonitorSnapshot(this ITikConnection connection, string interfaceName)
        {
            var result = connection.LoadSingle<InterfacePppoeClientMonitor>(
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));

            return result;
        }

        /// <summary>
        /// Async counterpart of <see cref="GetInterfacePppoeClientMonitorSnapshot(ITikConnection, string)"/>: the same one-shot read,
        /// awaited (needs <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to read.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task<InterfacePppoeClientMonitor> GetInterfacePppoeClientMonitorSnapshotAsync(this ITikConnection connection, string interfaceName,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return connection.LoadSingleAsync<InterfacePppoeClientMonitor>(cancellationToken,
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, and calls
        /// <paramref name="onRow"/> with each sample as the router sends it: the open-ended form of
        /// <see cref="GetInterfacePppoeClientMonitorSnapshot(ITikConnection, string)"/>. Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>The callback runs on a background thread. On net10.0, <c>InterfacePppoeClientMonitorStreamAsync</c> gives the same samples
        /// to an <c>await foreach</c>.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to monitor.</param>
        /// <param name="onRow">Called for each sample.</param>
        /// <param name="cancellationToken">Stops the monitor, on the router too.</param>
        /// <returns>A task that ends when the monitor has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="ArgumentException"><paramref name="interfaceName"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task InterfacePppoeClientMonitorAsync(this ITikConnection connection, string interfaceName,
            Action<InterfacePppoeClientMonitor> onRow, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(interfaceName, nameof(interfaceName));
            return TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken,
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue));
        }

#if NET8_0_OR_GREATER
        /// <summary>
        /// Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, one sample as the
        /// router sends it: the open-ended form of <see cref="GetInterfacePppoeClientMonitorSnapshot(ITikConnection, string)"/>. net10.0 only; needs
        /// <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to monitor.</param>
        /// <param name="cancellationToken">Stops the monitor.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<InterfacePppoeClientMonitor> InterfacePppoeClientMonitorStreamAsync(this ITikConnection connection, string interfaceName,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorAsync<InterfacePppoeClientMonitor>(connection, cancellationToken,
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue));
        }
#endif
    }
}
