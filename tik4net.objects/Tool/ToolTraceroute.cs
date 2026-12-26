using System;
using System.Threading.Tasks;
using System.Threading;
using tik4net.Helpers;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// Traceroute displays the list of the routers that packet travels through to get to a remote host. The traceroute or tracepath tool is available on practically all Unix-like operating systems and tracert on Microsoft Windows operating systems.
    /// Traceroute operation is based on TTL value and ICMP “Time Exceeded” message.Remember that TTL value in IP header is used to avoid routing loops.Each hop decrements TTL value by 1. If the TTL reaches zero, the packet is discarded and ICMP Time Exceeded message is sent back to the sender when this occurs.
    /// Initially by traceroute, the TTL value is set to 1 when next router finds a packet with TTL = 1 it sets TTL value to zero, and responds with an ICMP "time exceeded" message to the source. This message lets the source know that the packet traverses that particular router as a hop. Next time TTL value is incremented by 1 and so on.Typically, each router in the path towards the destination decrements the TTL field by one unit TTL reaches zero.
    /// Using this command you can see how packets travel through the network and where it may fail or slow down. Using this information you can determine the computer, router, switch or other network device that possibly causing network issues or failures.  
    /// </summary>
    [TikEntity("/tool/traceroute", LoadCommand = "", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None, IncludeProplist = false)]
    public class ToolTraceroute
    {
        /// <summary>
        /// address
        /// </summary>
        [TikProperty("address", IsReadOnly = true)]
        public TikField<string?> Address { get; private set; }

        /// <summary>
        /// loss
        /// </summary>
        [TikProperty("loss", IsReadOnly = true)]
        public TikField<int?> Loss { get; private set; }

        /// <summary>
        /// sent
        /// </summary>
        [TikProperty("sent", IsReadOnly = true)]
        public TikField<int?> Sent { get; private set; }

        /// <summary>
        /// last
        /// </summary>
        [TikProperty("last", IsReadOnly = true)]
        public TikField<string?> Last { get; private set; }

        /// <summary>
        /// status
        /// </summary>
        [TikProperty("status", IsReadOnly = true)]
        public TikField<string?> Status { get; private set; }

        /// <summary>
        /// avg
        /// </summary>
        [TikProperty("avg", IsReadOnly = true, IsMandatory = false)]
        public TikField<string?> Avg { get; private set; }

        /// <summary>
        /// best
        /// </summary>
        [TikProperty("best", IsReadOnly = true, IsMandatory = false)]
        public TikField<string?> Best { get; private set; }

        /// <summary>
        /// worst
        /// </summary>
        [TikProperty("worst", IsReadOnly = true, IsMandatory = false)]
        public TikField<string?> Worst { get; private set; }

        /// <summary>
        /// std-dev: the standard deviation of the hop's round trips, in milliseconds. Absent on a hop that never answered.
        /// </summary>
        [TikProperty("std-dev", IsReadOnly = true, IsMandatory = false)]
        public TikField<string?> StdDev { get; private set; }

        /// <summary>
        /// error: why the trace stopped short of the address (e.g. <c>Too many hops</c> once <c>max-hops</c> is reached),
        /// on every hop from the round the trace learns it. Absent before that and on a trace that reaches its address.
        /// </summary>
        /// <remarks>Not printed over the CLI transports: neither the terminal's table nor <c>as-value</c> carries it (7.25).</remarks>
        [TikProperty("error", IsReadOnly = true, IsMandatory = false)]
        public TikField<string?> Error { get; private set; }

        /// <summary>
        /// Traceroutes given <paramref name="address"/>.
        /// </summary>
        [Obsolete("Use connection.Traceroute(address).", false)]
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public static IEnumerable<ToolTraceroute> Execute(ITikConnection connection, string address)
        {
            return ToolTracerouteConnectionExtensions.Traceroute(connection, address);
        }
    }

    /// <summary>
    /// Connection extension class for <see cref="ToolTraceroute"/>
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class ToolTracerouteConnectionExtensions
    {
        /// <summary>
        /// Traceroutes given <paramref name="address"/>.
        /// </summary>
        public static IList<ToolTraceroute> Traceroute(this ITikConnection connection, string address)
        {
            var result = connection.LoadList<ToolTraceroute>(
                connection.CreateParameter("address", address, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("count", "1", TikCommandParameterFormat.NameValue));

            return result;
        }

        /// <summary>
        /// Traceroutes the address <paramref name="options"/> name, the way they say.
        /// </summary>
        /// <param name="connection">Connection to the router the trace starts from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="count">Number of rounds. Each round reports every hop again, with its running counters:
        /// <see cref="ToolTraceroute.Sent"/> is the round.</param>
        /// <returns>The hops of every round, as a list: the read is over when this returns.</returns>
        public static IList<ToolTraceroute> Traceroute(this ITikConnection connection, ToolTracerouteOptions options, int count = 1)
            => connection.LoadList<ToolTraceroute>(Parameters(connection, options, count));

        /// <summary>
        /// Traceroutes given <paramref name="address"/>. Async counterpart of
        /// <see cref="Traceroute(ITikConnection, string)"/>: the same command, awaited (needs
        /// <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router the trace starts from.</param>
        /// <param name="address">Address to trace.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task<IList<ToolTraceroute>> TracerouteAsync(this ITikConnection connection, string address,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return connection.LoadListAsync<ToolTraceroute>(cancellationToken,
                connection.CreateParameter("address", address, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("count", "1", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Async counterpart of <see cref="Traceroute(ITikConnection, ToolTracerouteOptions, int)"/>: the same command, awaited
        /// (needs <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router the trace starts from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="count">Number of rounds. Each round reports every hop again, with its running counters.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task<IList<ToolTraceroute>> TracerouteAsync(this ITikConnection connection, ToolTracerouteOptions options,
            int count = 1, CancellationToken cancellationToken = default(CancellationToken))
            => connection.LoadListAsync<ToolTraceroute>(cancellationToken, Parameters(connection, options, count));

        /// <summary>
        /// Traceroutes <paramref name="address"/> until <paramref name="cancellationToken"/> stops it, and calls
        /// <paramref name="onRow"/> with every hop again each round (about a second), with its running counters
        /// (<see cref="ToolTraceroute.Sent"/> is the round). Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>The callback runs on a background thread. On net10.0, <c>TracerouteStreamAsync</c> gives the same rows to an
        /// <c>await foreach</c>. REST refuses it: it answers a command only once it has ended, and this one does not
        /// end.</remarks>
        /// <param name="connection">Connection to the router the trace starts from.</param>
        /// <param name="address">Address to trace.</param>
        /// <param name="onRow">Called for each row.</param>
        /// <param name="cancellationToken">Stops the traceroute, on the router too.</param>
        /// <returns>A task that ends when the traceroute has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="ArgumentException"><paramref name="address"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>, or it is REST.</exception>
        public static Task TracerouteMonitorAsync(this ITikConnection connection, string address, Action<ToolTraceroute> onRow,
            CancellationToken cancellationToken)
            => MonitorAsync(connection, new ToolTracerouteOptions(address), onRow, cancellationToken);

        /// <summary>
        /// Traceroutes the address <paramref name="options"/> name, the way they say, until
        /// <paramref name="cancellationToken"/> stops it, as
        /// <see cref="TracerouteMonitorAsync(ITikConnection, string, Action{ToolTraceroute}, CancellationToken)"/> does.
        /// </summary>
        /// <param name="connection">Connection to the router the trace starts from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="onRow">Called for each row, on a background thread.</param>
        /// <param name="cancellationToken">Stops the traceroute, on the router too.</param>
        /// <returns>A task that ends when the traceroute has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>, or it is REST.</exception>
        public static Task TracerouteMonitorAsync(this ITikConnection connection, ToolTracerouteOptions options,
            Action<ToolTraceroute> onRow, CancellationToken cancellationToken)
            => MonitorAsync(connection, options, onRow, cancellationToken);

#if NET8_0_OR_GREATER
        /// <summary>
        /// Traceroutes <paramref name="address"/> until <paramref name="cancellationToken"/> stops it: every hop again each
        /// round (about a second), with its running counters (<see cref="ToolTraceroute.Sent"/> is the round), as the router
        /// sends them. net10.0 only; needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router. REST refuses it with
        /// <see cref="TikConnectionCapabilityNotSupportedException"/>: it answers a command only once it has ended, and this
        /// one does not end.</remarks>
        /// <param name="connection">Connection to the router the trace starts from.</param>
        /// <param name="address">Address to trace.</param>
        /// <param name="cancellationToken">Stops the traceroute.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolTraceroute> TracerouteStreamAsync(this ITikConnection connection, string address,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorAsync<ToolTraceroute>(connection, cancellationToken,
                connection.CreateParameter("address", address, TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Traceroutes the address <paramref name="options"/> name, the way they say, until
        /// <paramref name="cancellationToken"/> stops it, as
        /// <see cref="TracerouteStreamAsync(ITikConnection, string, CancellationToken)"/> does. net10.0 only; needs
        /// <see cref="TikConnectionCapability.Listen"/>, and is refused over REST.
        /// </summary>
        /// <param name="connection">Connection to the router the trace starts from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="cancellationToken">Stops the traceroute.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolTraceroute> TracerouteStreamAsync(this ITikConnection connection,
            ToolTracerouteOptions options, CancellationToken cancellationToken = default(CancellationToken))
            => TikConnectionAsyncExtensions.LoadMonitorAsync<ToolTraceroute>(connection, cancellationToken, Parameters(connection, options, null));
#endif

        private static Task MonitorAsync(ITikConnection connection, ToolTracerouteOptions options, Action<ToolTraceroute> onRow,
            CancellationToken cancellationToken)
            => TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken, Parameters(connection, options, null));

        private static ITikCommandParameter[] Parameters(ITikConnection connection, ToolTracerouteOptions options, int? count)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(options, nameof(options));
            return options.ToParameters(connection, count);
        }
    }
}
