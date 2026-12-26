using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// /tool/torch (R/O): the traffic through one interface, per flow, one section a second. Torch never ends by itself:
    /// read it for a duration with <see cref="ToolTorchConnectionExtensions.Torch(ITikConnection, string, TimeSpan)"/>.
    /// </summary>
    [TikEntity("/tool/torch", LoadCommand = "", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None, IncludeProplist = false)]
    public class ToolTorch
    {
        /// <summary>
        /// src-address
        /// </summary>
        [TikProperty("src-address", IsReadOnly = true)]
        public TikField<string?> SrcAddress { get; private set; }

        /// <summary>
        /// dst-address
        /// </summary>
        [TikProperty("dst-address", IsReadOnly = true)]
        public TikField<string?> DstAddress { get; private set; }

        /// <summary>
        /// ip-protocol
        /// </summary>
        [TikProperty("ip-protocol", IsReadOnly = true)]
        public TikField<string?> IpProtocol { get; private set; }

        /// <summary>
        /// src-port: the flow's source port, with the router's name for a port it knows (<c>5678 (discovery)</c>; see
        /// <see cref="TikServicePort"/>). Absent on a flow without ports (icmp). WinBox native carries no name.
        /// </summary>
        [TikProperty("src-port", IsReadOnly = true)]
        public TikField<TikServicePort?> SrcPort { get; private set; }

        /// <summary>
        /// dst-port: the flow's destination port, with the router's name for a port it knows (<c>8291 (winbox)</c>; see
        /// <see cref="TikServicePort"/>). Absent on a flow without ports (icmp). WinBox native carries no name.
        /// </summary>
        [TikProperty("dst-port", IsReadOnly = true)]
        public TikField<TikServicePort?> DstPort { get; private set; }

        /// <summary>
        /// tx: Transmit rate of this flow in the row's <see cref="SectionNr"/>, in bits per second.
        /// </summary>
        [TikProperty("tx", IsReadOnly = true)]
        public TikField<long?> Tx { get; private set; }

        /// <summary>
        /// rx: Receive rate of this flow in the row's <see cref="SectionNr"/>, in bits per second.
        /// </summary>
        [TikProperty("rx", IsReadOnly = true)]
        public TikField<long?> Rx { get; private set; }

        /// <summary>
        /// tx-packets: Transmit rate of this flow in the row's <see cref="SectionNr"/>, in packets per second.
        /// </summary>
        [TikProperty("tx-packets", IsReadOnly = true)]
        public TikField<long?> TxPackets { get; private set; }

        /// <summary>
        /// rx-packets: Receive rate of this flow in the row's <see cref="SectionNr"/>, in packets per second.
        /// </summary>
        [TikProperty("rx-packets", IsReadOnly = true)]
        public TikField<long?> RxPackets { get; private set; }

        /// <summary>
        /// .section – time-slice index assigned by RouterOS torch (one section ≈ one second).
        /// Present in every row including the aggregate total row (the one without src-address).
        /// </summary>
        [TikProperty(".section", IsReadOnly = true)]
        public TikField<long?> SectionNr { get; private set; }

        private static string FormatAddress(string? ip, TikServicePort? port)
        {
            return (ip + ":" + port?.Number.ToString(CultureInfo.InvariantCulture)).PadRight(21); // string concatenation is null-safe
        }

        /// <summary>
        /// ToString override to make life more easy.
        /// </summary>
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1} -> {2} ({3}/{4})",
                (IpProtocol.GetValueOrDefault() ?? "").PadRight(10),
                FormatAddress(SrcAddress.GetValueOrDefault(), SrcPort.GetValueOrDefault()),
                FormatAddress(DstAddress.GetValueOrDefault(), DstPort.GetValueOrDefault()),
                Tx, Rx);
        }
    }

    /// <summary>
    /// Connection extension class for <see cref="ToolTorch"/>
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class ToolTorchConnectionExtensions
    {
        /// <summary>
        /// Runs torch on <paramref name="interfaceName"/> for <paramref name="duration"/>, then cancels it on the router,
        /// and returns every row it reported: each flow once a second, plus the section's total row (the one without
        /// <see cref="ToolTorch.SrcAddress"/>). Runs as a monitor
        /// (<see cref="TikConnectionExtensions.LoadWithCallbackAsync{TEntity}(ITikConnection, Action{TEntity}, CancellationToken, ITikCommandParameter[])"/>),
        /// so it needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>
        /// Over the CLI transports torch reports its first rows a few seconds after it starts, so a short window there
        /// can return no rows.
        /// </remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to watch.</param>
        /// <param name="duration">How long to watch. A negative value is zero.</param>
        /// <returns>The rows, as a list: the read is over when this returns.</returns>
        public static IList<ToolTorch> Torch(this ITikConnection connection, string interfaceName, TimeSpan duration)
        {
            return CollectAsync(connection, new ToolTorchOptions(interfaceName), duration, CancellationToken.None)
                .GetAwaiter().GetResult();
        }

        /// <summary>
        /// Runs torch on the interface and the traffic <paramref name="options"/> name, for <paramref name="duration"/>, then
        /// cancels it on the router, and returns every row it reported, as
        /// <see cref="Torch(ITikConnection, string, TimeSpan)"/> does. Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="options">The interface and the filters.</param>
        /// <param name="duration">How long to watch. A negative value is zero.</param>
        /// <returns>The rows, as a list: the read is over when this returns.</returns>
        public static IList<ToolTorch> Torch(this ITikConnection connection, ToolTorchOptions options, TimeSpan duration)
            => CollectAsync(connection, options, duration, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>
        /// Async counterpart of <see cref="Torch(ITikConnection, string, TimeSpan)"/>: torch on
        /// <paramref name="interfaceName"/> for <paramref name="duration"/>, then the rows it reported. Needs
        /// <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to watch.</param>
        /// <param name="duration">How long to watch. A negative value is zero.</param>
        /// <param name="cancellationToken">Ends the read early, with <see cref="OperationCanceledException"/>.</param>
        public static Task<IList<ToolTorch>> TorchAsync(this ITikConnection connection, string interfaceName, TimeSpan duration,
            CancellationToken cancellationToken = default(CancellationToken))
            => CollectAsync(connection, new ToolTorchOptions(interfaceName), duration, cancellationToken);

        /// <summary>
        /// Async counterpart of <see cref="Torch(ITikConnection, ToolTorchOptions, TimeSpan)"/>. Needs
        /// <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="options">The interface and the filters.</param>
        /// <param name="duration">How long to watch. A negative value is zero.</param>
        /// <param name="cancellationToken">Ends the read early, with <see cref="OperationCanceledException"/>.</param>
        public static Task<IList<ToolTorch>> TorchAsync(this ITikConnection connection, ToolTorchOptions options, TimeSpan duration,
            CancellationToken cancellationToken = default(CancellationToken))
            => CollectAsync(connection, options, duration, cancellationToken);

        /// <summary>
        /// Runs torch on <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, and calls
        /// <paramref name="onRow"/> with each row as the router sends it. Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>The callback runs on a background thread. On net10.0,
        /// <c>TorchStreamAsync</c> gives the same rows to an <c>await foreach</c>.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to watch.</param>
        /// <param name="onRow">Called for each row.</param>
        /// <param name="cancellationToken">Stops the torch, on the router too.</param>
        /// <returns>A task that ends when the torch has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="ArgumentException"><paramref name="interfaceName"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task TorchMonitorAsync(this ITikConnection connection, string interfaceName, Action<ToolTorch> onRow,
            CancellationToken cancellationToken)
            => MonitorAsync(connection, new ToolTorchOptions(interfaceName), onRow, cancellationToken);

        /// <summary>
        /// Runs torch on the interface and the traffic <paramref name="options"/> name, as
        /// <see cref="TorchMonitorAsync(ITikConnection, string, Action{ToolTorch}, CancellationToken)"/> does.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="options">The interface and the filters.</param>
        /// <param name="onRow">Called for each row, on a background thread.</param>
        /// <param name="cancellationToken">Stops the torch, on the router too.</param>
        /// <returns>A task that ends when the torch has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task TorchMonitorAsync(this ITikConnection connection, ToolTorchOptions options, Action<ToolTorch> onRow,
            CancellationToken cancellationToken)
            => MonitorAsync(connection, options, onRow, cancellationToken);

#if NET8_0_OR_GREATER
        /// <summary>
        /// Runs torch on <paramref name="interfaceName"/> until <paramref name="cancellationToken"/> stops it, each row as the
        /// router sends it. net10.0 only; needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="interfaceName">The interface to watch.</param>
        /// <param name="cancellationToken">Stops the torch.</param>
        /// <exception cref="ArgumentException"><paramref name="interfaceName"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolTorch> TorchStreamAsync(this ITikConnection connection, string interfaceName,
            CancellationToken cancellationToken = default(CancellationToken))
            => StreamAsync(connection, new ToolTorchOptions(interfaceName), cancellationToken);

        /// <summary>
        /// Runs torch on the interface and the traffic <paramref name="options"/> name until
        /// <paramref name="cancellationToken"/> stops it, as
        /// <see cref="TorchStreamAsync(ITikConnection, string, CancellationToken)"/> does. net10.0 only; needs
        /// <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="options">The interface and the filters.</param>
        /// <param name="cancellationToken">Stops the torch.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolTorch> TorchStreamAsync(this ITikConnection connection, ToolTorchOptions options,
            CancellationToken cancellationToken = default(CancellationToken))
            => StreamAsync(connection, options, cancellationToken);

        private static IAsyncEnumerable<ToolTorch> StreamAsync(ITikConnection connection, ToolTorchOptions options,
            CancellationToken cancellationToken)
            => TikConnectionAsyncExtensions.LoadMonitorAsync<ToolTorch>(connection, cancellationToken, Parameters(connection, options));
#endif

        private static Task MonitorAsync(ITikConnection connection, ToolTorchOptions options, Action<ToolTorch> onRow,
            CancellationToken cancellationToken)
            => TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken, Parameters(connection, options));

        // Not async, so that a missing argument is refused at the call and not in the task.
        private static Task<IList<ToolTorch>> CollectAsync(ITikConnection connection, ToolTorchOptions options, TimeSpan duration,
            CancellationToken cancellationToken)
            => CollectAsync(connection, Parameters(connection, options), duration, cancellationToken);

        private static async Task<IList<ToolTorch>> CollectAsync(ITikConnection connection, ITikCommandParameter[] parameters,
            TimeSpan duration, CancellationToken cancellationToken)
        {
            var rows = new List<ToolTorch>();
            using (var window = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                window.CancelAfter(duration < TimeSpan.Zero ? TimeSpan.Zero : duration);
                try
                {
                    await connection.LoadWithCallbackAsync<ToolTorch>(row => { lock (rows) rows.Add(row); }, window.Token, parameters)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // The duration ran out: the read ended as asked.
                }
            }

            lock (rows)
                return rows.ToList();
        }

        private static ITikCommandParameter[] Parameters(ITikConnection connection, ToolTorchOptions options)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(options, nameof(options));
            return options.ToParameters(connection);
        }
    }
}
