using System;
using System.Threading.Tasks;
using System.Threading;
using tik4net.Helpers;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;

namespace tik4net.Objects.Interface.Ethernet
{
    /// <summary>
    /// /interface ethernet monitor: command prints out current link, rate and duplex status of an interface. 
    /// </summary>
    [TikEntity("/interface/ethernet/monitor", LoadCommand = "", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None)]
    public class EthernetMonitor
    {
        /// <summary>
        /// name
        /// </summary>
        [TikProperty("name", IsReadOnly = true)]
        public TikField<string?> Name { get; private set; }

        /// <summary>
        /// auto-negotiation
        /// Current auto negotiation status:
        ///  done - negotiation completed
        ///  incomplete - negotiation failed or not yet completed
        /// </summary>
        [TikProperty("auto-negotiation")]
        public TikField<string?> AutoNegotiation { get; set; }

        /// <summary>
        /// default-cable-setting
        /// Default cable length setting (only applicable to NS DP83815/6 cards)
        ///  short - support short cables 
        ///  standard - support standard cables
        /// </summary>
        [TikProperty("default-cable-setting")]
        public TikField<string?> DefaultCableSetting { get; set; }

        /// <summary>
        /// full-duplex: Whether transmission of data occurs in two directions simultaneously
        /// </summary>
        [TikProperty("full-duplex")]
        public TikField<bool?> FullDuplex { get; set; }

        /// <summary>
        /// rate: Actual data rate of the connection. RouterOS renders it with a unit here —
        /// <c>10Mbps</c>, <c>100Mbps</c>, <c>1Gbps</c> — which is one of the spellings
        /// <see cref="TikDataRate"/> exists to read; the value is bits per second either way.
        /// </summary>
        [TikProperty("rate")]
        public TikField<TikDataRate?> Rate { get; set; }

        /// <summary>
        /// supported: the rate/duplex combinations the port itself can do, as a comma-separated list
        /// (e.g. <c>10M-baseT-half,10M-baseT-full,100M-baseT-half,…</c>). Empty on a virtual NIC.
        /// </summary>
        [TikProperty("supported")]
        public TikField<string?> Supported { get; set; }

        /// <summary>
        /// status
        /// Current link status of an interface
        ///  link-ok - the card is connected to the network
        ///  no-link - the card is not connected to the network
        ///  unknown - the connection is not recognized (if the card does not report connection status)
        /// </summary>
        [TikProperty("status")]
        public TikField<string?> Status { get; set; }

        /// <summary>
        /// tx-flow-control: Whether TX flow control is used
        /// </summary>
        [TikProperty("tx-flow-control")]
        public TikField<string?> TxFlowControl { get; set; }

        /// <summary>
        /// rx-flow-control: Whether RX flow control is used
        /// </summary>
        [TikProperty("rx-flow-control")]
        public TikField<string?> RxFlowControl { get; set; }

        /// <summary>
        /// sfp-module-present: Whether SFP module is in cage
        /// </summary>
        [TikProperty("sfp-module-present")]
        public TikField<bool?> SfpModulePresent { get; set; }

        /// <summary>
        /// sfp-rx-lose: 
        /// </summary>
        [TikProperty("sfp-rx-lose")]
        public TikField<bool?> SfpRxLose { get; set; }

        /// <summary>
        /// sfp-tx-fault: 
        /// </summary>
        [TikProperty("sfp-tx-fault")]
        public TikField<bool?> SfpTxFault { get; set; }

        /// <summary>
        /// sfp-connector-type: 
        /// </summary>
        [TikProperty("sfp-connector-type")]
        public TikField<string?> SfpConnectorType { get; set; }

        /// <summary>
        /// sfp-link-length-copper: Detected link length when copper SFP module is used
        /// </summary>
        [TikProperty("sfp-link-length-copper")]
        public TikField<string?> SfpLinkLengthCopper { get; set; }

        /// <summary>
        /// sfp-vendor-name: Vendor of the SFP module
        /// </summary>
        [TikProperty("sfp-vendor-name")]
        public TikField<string?> SfpVendorName { get; set; }

        /// <summary>
        /// sfp-vendor-part-number: SFP module part number
        /// </summary>
        [TikProperty("sfp-vendor-part-number")]
        public TikField<string?> SfpVendorPartNumber { get; set; }

        /// <summary>
        /// sfp-vendor-revision: SFP module revision number
        /// </summary>
        [TikProperty("sfp-vendor-revision")]
        public TikField<string?> SfpVendorRevision { get; set; }

        /// <summary>
        /// sfp-vendor-serial: SFP module serial number
        /// </summary>
        [TikProperty("sfp-vendor-serial")]
        public TikField<string?> SfpVendorSerial { get; set; }

        /// <summary>
        /// sfp-manufacturing-date: SFP module manufacturing date
        /// </summary>
        [TikProperty("sfp-manufacturing-date")]
        public TikField<string?> SfpManufacturingDate { get; set; }

        /// <summary>
        /// eeprom: EEPROM of an SFP module
        /// </summary>
        [TikProperty("eeprom")]
        public TikField<string?> Eeprom { get; set; }
    }

    /// <summary>
    /// Connection extension class for <see cref="EthernetMonitor"/>
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class EthernetMonitorConnectionExtensions
    {
        /// <summary>
        /// Gets snapshot of actual values for given <paramref name="interfaceName"/>.
        /// </summary>
        public static EthernetMonitor GetEthernetMonitorSnapshot(this ITikConnection connection, string interfaceName)
        {
            var result = connection.LoadSingle<EthernetMonitor>(
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));

            return result;
        }

        /// <summary>
        /// Async counterpart of <see cref="GetEthernetMonitorSnapshot(ITikConnection, string)"/>: the same one-shot read,
        /// awaited (needs <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to read.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task<EthernetMonitor> GetEthernetMonitorSnapshotAsync(this ITikConnection connection, string interfaceName,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return connection.LoadSingleAsync<EthernetMonitor>(cancellationToken,
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, and calls
        /// <paramref name="onRow"/> with each sample as the router sends it: the open-ended form of
        /// <see cref="GetEthernetMonitorSnapshot(ITikConnection, string)"/>. Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>The callback runs on a background thread. On net10.0, <c>EthernetMonitorStreamAsync</c> gives the same samples
        /// to an <c>await foreach</c>.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to monitor.</param>
        /// <param name="onRow">Called for each sample.</param>
        /// <param name="cancellationToken">Stops the monitor, on the router too.</param>
        /// <returns>A task that ends when the monitor has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="ArgumentException"><paramref name="interfaceName"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task EthernetMonitorAsync(this ITikConnection connection, string interfaceName,
            Action<EthernetMonitor> onRow, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(interfaceName, nameof(interfaceName));
            return TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken,
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Gets one snapshot of each of <paramref name="interfaceNames"/>, all in one command:
        /// <c>connection.GetEthernetMonitorSnapshots("ether1", "ether2")</c>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceNames">The interfaces to read.</param>
        /// <returns>A row for each interface, in the order named; its <c>Name</c> says which one it is.</returns>
        /// <remarks>One name the router does not know fails the whole call.</remarks>
        /// <exception cref="ArgumentException"><paramref name="interfaceNames"/> is <see langword="null"/> or empty, or one of the names
        /// is empty or holds a comma; nothing was sent.</exception>
        /// <exception cref="TikCommandTrapException">The router does not know one of the interfaces.</exception>
        public static IList<EthernetMonitor> GetEthernetMonitorSnapshots(this ITikConnection connection, params string[] interfaceNames)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadList<EthernetMonitor>(
                connection.CreateParameter("numbers", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Async counterpart of <see cref="GetEthernetMonitorSnapshots(ITikConnection, string[])"/>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceNames">The interfaces to read.</param>
        /// <inheritdoc cref="GetEthernetMonitorSnapshots(ITikConnection, string[])" path="/exception"/>
        public static Task<IList<EthernetMonitor>> GetEthernetMonitorSnapshotsAsync(this ITikConnection connection, params string[] interfaceNames)
            => GetEthernetMonitorSnapshotsInternalAsync(connection, CancellationToken.None, interfaceNames);

        /// <summary>
        /// Async counterpart of <see cref="GetEthernetMonitorSnapshots(ITikConnection, string[])"/>. The token comes before the names.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="interfaceNames">The interfaces to read.</param>
        /// <inheritdoc cref="GetEthernetMonitorSnapshots(ITikConnection, string[])" path="/exception"/>
        public static Task<IList<EthernetMonitor>> GetEthernetMonitorSnapshotsAsync(this ITikConnection connection,
            CancellationToken cancellationToken, params string[] interfaceNames)
            => GetEthernetMonitorSnapshotsInternalAsync(connection, cancellationToken, interfaceNames);

        private static Task<IList<EthernetMonitor>> GetEthernetMonitorSnapshotsInternalAsync(ITikConnection connection,
            CancellationToken cancellationToken, string[] interfaceNames)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadListAsync<EthernetMonitor>(cancellationToken,
                connection.CreateParameter("numbers", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue),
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
        /// <returns>A task that ends as that of <see cref="EthernetMonitorAsync(ITikConnection, string, Action{EthernetMonitor}, CancellationToken)"/>.</returns>
        /// <exception cref="ArgumentException"><paramref name="interfaceNames"/> is <see langword="null"/> or empty, or one of the names
        /// is empty or holds a comma; nothing was sent.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task EthernetMonitorAsync(this ITikConnection connection, string[] interfaceNames,
            Action<EthernetMonitor> onRow, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken,
                connection.CreateParameter("numbers", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue));
        }

#if NET8_0_OR_GREATER
        /// <summary>
        /// Monitors <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, one sample as the
        /// router sends it: the open-ended form of <see cref="GetEthernetMonitorSnapshot(ITikConnection, string)"/>. net10.0 only; needs
        /// <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to monitor.</param>
        /// <param name="cancellationToken">Stops the monitor.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<EthernetMonitor> EthernetMonitorStreamAsync(this ITikConnection connection, string interfaceName,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorAsync<EthernetMonitor>(connection, cancellationToken,
                connection.CreateParameter("numbers", interfaceName, TikCommandParameterFormat.NameValue));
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
        public static IAsyncEnumerable<EthernetMonitor> EthernetMonitorStreamAsync(this ITikConnection connection, string[] interfaceNames,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadMonitorAsync<EthernetMonitor>(cancellationToken,
                connection.CreateParameter("numbers", InterfaceNameList.Join(interfaceNames, nameof(interfaceNames)), TikCommandParameterFormat.NameValue));
        }
#endif
    }
}
