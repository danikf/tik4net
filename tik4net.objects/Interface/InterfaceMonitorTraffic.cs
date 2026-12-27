using System.Threading;
using tik4net.Helpers;
using System.Threading.Tasks;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;

namespace tik4net.Objects.Interface
{
    /// <summary>
    /// /interface/monitor-traffic
    /// NOTE: use <see cref="InterfaceMonitorTrafficConnectionExtensions.GetInterfaceMonitorTrafficSnapshot"/> or with some kind of bulk/async load
    /// </summary>
    [TikEntity("/interface/monitor-traffic", LoadCommand ="", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None)]
    public class InterfaceMonitorTraffic
    {
        /// <summary>
        /// name
        /// </summary>
        [TikProperty("name", IsReadOnly = true)]
        public TikField<string?> Name { get; private set; }

        /// <summary>
        /// rx-packets-per-second
        /// </summary>
        [TikProperty("rx-packets-per-second", IsReadOnly = true)]
        public TikField<string?> RxPacketsPerSecond { get; private set; }

        /// <summary>
        /// rx-bits-per-second
        /// </summary>
        [TikProperty("rx-bits-per-second", IsReadOnly = true)]
        public TikField<string?> RxBitsPerSecond { get; private set; }

        /// <summary>
        /// rx-drops-per-second
        /// REMARKS: not available in all versions
        /// </summary>
        [TikProperty("rx-drops-per-second", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> RxDropsPerSecond { get; private set; }

        /// <summary>
        /// rx-errors-per-second
        /// REMARKS: not available in all versions
        /// </summary>
        [TikProperty("rx-errors-per-second", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> RxErrorsPerSecond { get; private set; }

        /// <summary>
        /// tx-packets-per-second
        /// </summary>
        [TikProperty("tx-packets-per-second", IsReadOnly = true)]
        public TikField<string?> TxPacketsPerSecond { get; private set; }

        /// <summary>
        /// tx-bits-per-second
        /// </summary>
        [TikProperty("tx-bits-per-second", IsReadOnly = true)]
        public TikField<string?> TxBitsPerSecond { get; private set; }

        /// <summary>
        /// tx-drops-per-second
        /// REMARKS: not available in all versions
        /// </summary>
        [TikProperty("tx-drops-per-second", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> TxDropsPerSecond { get; private set; }

        /// <summary>
        /// tx-errors-per-second
        /// REMARKS: not available in all versions
        /// </summary>
        [TikProperty("tx-errors-per-second", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> TxErrorsPerSecond { get; private set; }

        /// <summary>
        /// tx-queue-drops-per-second
        /// </summary>
        [TikProperty("tx-queue-drops-per-second", IsMandatory = false, IsReadOnly = true)]
        public TikField<string?> TxQueueDropsPerSecond { get; private set; }
    }

    /// <summary>
    /// Connection extension class for <see cref="InterfaceMonitorTraffic"/>
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class InterfaceMonitorTrafficConnectionExtensions
    {
        /// <summary>
        /// Gets snapshot of actual traffic RX/TX values for given <paramref name="interfaceName"/>.
        /// </summary>
        public static InterfaceMonitorTraffic GetInterfaceMonitorTrafficSnapshot(this ITikConnection connection, string interfaceName)
        {
            var result = connection.LoadSingle<InterfaceMonitorTraffic>(
                connection.CreateParameter("interface", interfaceName, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));

            return result;
        }

        /// <summary>
        /// Async counterpart of <see cref="GetInterfaceMonitorTrafficSnapshot(ITikConnection, string)"/>: the same
        /// one-shot read, awaited (needs <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to read.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task<InterfaceMonitorTraffic> GetInterfaceMonitorTrafficSnapshotAsync(this ITikConnection connection,
            string interfaceName, CancellationToken cancellationToken = default(CancellationToken))
        {
            return connection.LoadSingleAsync<InterfaceMonitorTraffic>(cancellationToken,
                connection.CreateParameter("interface", interfaceName, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, and calls
        /// <paramref name="onRow"/> with each sample as the router sends it: the open-ended form of
        /// <see cref="GetInterfaceMonitorTrafficSnapshot(ITikConnection, string)"/>. Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>The callback runs on a background thread. On net10.0, <c>InterfaceMonitorTrafficStreamAsync</c> gives the same samples
        /// to an <c>await foreach</c>.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to monitor.</param>
        /// <param name="onRow">Called for each sample.</param>
        /// <param name="cancellationToken">Stops the monitor, on the router too.</param>
        /// <returns>A task that ends when the monitor has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="ArgumentException"><paramref name="interfaceName"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task InterfaceMonitorTrafficAsync(this ITikConnection connection, string interfaceName,
            Action<InterfaceMonitorTraffic> onRow, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(interfaceName, nameof(interfaceName));
            return TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken,
                connection.CreateParameter("interface", interfaceName, TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Gets one snapshot of each of <paramref name="interfaceNames"/>, all in one command:
        /// <c>connection.GetInterfaceMonitorTrafficSnapshots("ether1", "ether2")</c>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceNames">The interfaces to read.</param>
        /// <returns>A row for each interface, in the order named; its <c>Name</c> says which one it is.</returns>
        /// <remarks>One name the router does not know fails the whole call.</remarks>
        /// <exception cref="ArgumentException"><paramref name="interfaceNames"/> is <see langword="null"/> or empty, or one of the names
        /// is empty or holds a comma; nothing was sent.</exception>
        /// <exception cref="TikCommandTrapException">The router does not know one of the interfaces.</exception>
        public static IList<InterfaceMonitorTraffic> GetInterfaceMonitorTrafficSnapshots(this ITikConnection connection, params string[] interfaceNames)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadList<InterfaceMonitorTraffic>(
                connection.CreateParameter("interface", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Async counterpart of <see cref="GetInterfaceMonitorTrafficSnapshots(ITikConnection, string[])"/>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceNames">The interfaces to read.</param>
        /// <inheritdoc cref="GetInterfaceMonitorTrafficSnapshots(ITikConnection, string[])" path="/exception"/>
        public static Task<IList<InterfaceMonitorTraffic>> GetInterfaceMonitorTrafficSnapshotsAsync(this ITikConnection connection, params string[] interfaceNames)
            => GetInterfaceMonitorTrafficSnapshotsInternalAsync(connection, CancellationToken.None, interfaceNames);

        /// <summary>
        /// Async counterpart of <see cref="GetInterfaceMonitorTrafficSnapshots(ITikConnection, string[])"/>. The token comes before the names.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="interfaceNames">The interfaces to read.</param>
        /// <inheritdoc cref="GetInterfaceMonitorTrafficSnapshots(ITikConnection, string[])" path="/exception"/>
        public static Task<IList<InterfaceMonitorTraffic>> GetInterfaceMonitorTrafficSnapshotsAsync(this ITikConnection connection,
            CancellationToken cancellationToken, params string[] interfaceNames)
            => GetInterfaceMonitorTrafficSnapshotsInternalAsync(connection, cancellationToken, interfaceNames);

        private static Task<IList<InterfaceMonitorTraffic>> GetInterfaceMonitorTrafficSnapshotsInternalAsync(ITikConnection connection,
            CancellationToken cancellationToken, string[] interfaceNames)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadListAsync<InterfaceMonitorTraffic>(cancellationToken,
                connection.CreateParameter("interface", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Monitors <paramref name="interfaceNames"/> in one command until <paramref name="cancellationToken"/> stops it, and calls
        /// <paramref name="onRow"/> with each sample. A sample is of one interface; its <c>Name</c> says which.
        /// </summary>
        /// <remarks>The callback runs on a background thread.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceNames">The interfaces to monitor.</param>
        /// <param name="onRow">Called for each sample.</param>
        /// <param name="cancellationToken">Stops the monitor, on the router too.</param>
        /// <returns>A task that ends as that of <see cref="InterfaceMonitorTrafficAsync(ITikConnection, string, Action{InterfaceMonitorTraffic}, CancellationToken)"/>.</returns>
        /// <exception cref="ArgumentException"><paramref name="interfaceNames"/> is <see langword="null"/> or empty, or one of the names
        /// is empty or holds a comma; nothing was sent.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task InterfaceMonitorTrafficAsync(this ITikConnection connection, string[] interfaceNames,
            Action<InterfaceMonitorTraffic> onRow, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken,
                connection.CreateParameter("interface", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue));
        }

#if NET8_0_OR_GREATER
        /// <summary>
        /// Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, one sample as the
        /// router sends it: the open-ended form of <see cref="GetInterfaceMonitorTrafficSnapshot(ITikConnection, string)"/>. net10.0 only; needs
        /// <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to monitor.</param>
        /// <param name="cancellationToken">Stops the monitor.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<InterfaceMonitorTraffic> InterfaceMonitorTrafficStreamAsync(this ITikConnection connection, string interfaceName,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorAsync<InterfaceMonitorTraffic>(connection, cancellationToken,
                connection.CreateParameter("interface", interfaceName, TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Monitors <paramref name="interfaceNames"/> in one command until <paramref name="cancellationToken"/> stops it. A sample is of
        /// one interface; its <c>Name</c> says which. net10.0 only; needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceNames">The interfaces to monitor.</param>
        /// <param name="cancellationToken">Stops the monitor.</param>
        /// <exception cref="ArgumentException"><paramref name="interfaceNames"/> is <see langword="null"/> or empty, or one of the names
        /// is empty or holds a comma; nothing was sent.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<InterfaceMonitorTraffic> InterfaceMonitorTrafficStreamAsync(this ITikConnection connection, string[] interfaceNames,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadMonitorAsync<InterfaceMonitorTraffic>(cancellationToken,
                connection.CreateParameter("interface", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue));
        }
#endif
    }
}
