using System;
using System.Threading.Tasks;
using System.Threading;
using tik4net.Helpers;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// Ping uses Internet Control Message Protocol (ICMP) Echo messages to determine if a remote host is active or inactive and to determine the round-trip delay when communicating with it. Ping tool sends ICMP (type 8) message to the host and waits for the ICMP echo-reply (type 0). The interval between these events is called round trip. If the response (that is called pong) has not come until the end of the interval, we assume it has timed out. The second significant parameter reported is ttl (Time to Live). Is is decremented at each machine in which the packet is processed. The packet will reach its destination only when the ttl is greater than the number of routers between the source and the destination.
    /// Author: seho85
    /// </summary>
    [TikEntity("/ping", LoadCommand ="", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None, IncludeProplist = false)]
    public class ToolPing
    {
        /// <summary>
        /// Sequence number
        /// </summary>
        [TikProperty("seq", IsReadOnly = true)]
        public TikField<long?> SequenceNo { get; private set; }

        /// <summary>
        /// Pinged host.
        /// </summary>
        [TikProperty("host", IsReadOnly = true)]
        public TikField<string?> Host { get; private set; }

        /// <summary>
        /// Time to live parameter adjustment
        /// </summary>
        [TikProperty("ttl", IsReadOnly = true)]
        public TikField<string?> TimeToLife { get; private set; }

        /// <summary>
        /// The ping time.
        /// </summary>
        [TikProperty("time", IsReadOnly = true)]
        public TikField<TikDuration?> Time { get; private set; }

        /// <summary>
        /// sent
        /// </summary>
        [TikProperty("sent", IsReadOnly = true)]
        public TikField<string?> Sent { get; private set; }

        /// <summary>
        /// received
        /// </summary>
        [TikProperty("received", IsReadOnly = true)]
        public TikField<string?> Received { get; private set; }

        /// <summary>
        /// packet-loss
        /// </summary>
        [TikProperty("packet-loss", IsReadOnly = true)]
        public TikField<string?> PacketLoss { get; private set; }

        /// <summary>
        /// min-rtt
        /// </summary>
        [TikProperty("min-rtt", IsReadOnly = true)]
        public TikField<string?> MinRtt { get; private set; }

        /// <summary>
        /// avg-rtt
        /// </summary>
        [TikProperty("avg-rtt", IsReadOnly = true)]
        public TikField<string?> AvgRtt { get; private set; }

        /// <summary>
        /// max-rtt
        /// </summary>
        [TikProperty("max-rtt", IsReadOnly = true)]
        public TikField<string?> MaxRtt { get; private set; }
        //        <=seq=0
        //<=host=172.16.100.1
        //<=size=56
        //<=ttl=64
        //<=time=0ms
        //<=sent=1
        //<=received=1
        //<=packet-loss=0
        //<=min-rtt=0ms
        //<=avg-rtt=0ms
        //<=max-rtt=0ms

        private static string FormatAddress(string ip, string port)
        {
            return (ip + ":" + port).PadRight(21);
        }

        /// <summary>
        /// ToString override to make life more easy.
        /// </summary>
        public override string ToString()
        {
            // Time is not IsMandatory: a row without it (a ping that timed out) leaves it null, and that is
            // said as such. The value is printed as it is: a whole-seconds conversion would print every round
            // trip under a second as 0.
            return string.Format(CultureInfo.InvariantCulture, "{0} ....... {1}", Host, (Time.TryGetValue(out var time) ? time?.ToString() : null) ?? "(timeout)");
        }

        /// <summary>
        /// Pings given <paramref name="address"/>. Returns <paramref name="cnt"/> of ping results to the <paramref name="address"/>.
        /// </summary>
        [Obsolete("Use connection.Ping(address, count).", false)]
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public static IEnumerable<ToolPing> Execute(ITikConnection connection, string address, int cnt)
        {
            return ToolPingConnectionExtensions.Ping(connection, address, cnt);
        }
    }

    /// <summary>
    /// Connection extension class for <see cref="ToolPing"/>
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class ToolPingConnectionExtensions
    {
        /// <summary>
        /// Pings <paramref name="address"/> <paramref name="count"/> times and returns one row per echo.
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="address">Address to ping.</param>
        /// <param name="count">Number of pings.</param>
        /// <returns>The rows, as a list: the read is over when this returns.</returns>
        public static IList<ToolPing> Ping(this ITikConnection connection, string address, int count)
        {
            return connection.LoadList<ToolPing>(
                connection.CreateParameter("address", address, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("count", count.ToString(CultureInfo.InvariantCulture), TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Pings the address <paramref name="options"/> name, the way they say, <paramref name="count"/> times, as
        /// <see cref="Ping(ITikConnection, string, int)"/> does.
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="count">Number of pings.</param>
        /// <returns>The rows, as a list: the read is over when this returns.</returns>
        public static IList<ToolPing> Ping(this ITikConnection connection, ToolPingOptions options, int count)
            => connection.LoadList<ToolPing>(Parameters(connection, options, count));

        /// <summary>
        /// Pings given <paramref name="address"/> and waits for <paramref name="count"/> results. Async counterpart of
        /// <see cref="Ping(ITikConnection, string, int)"/>: the same command, awaited (needs
        /// <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="address">Address to ping.</param>
        /// <param name="count">Number of pings.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task<IList<ToolPing>> PingAsync(this ITikConnection connection, string address, int count,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return connection.LoadListAsync<ToolPing>(cancellationToken,
                connection.CreateParameter("address", address, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("count", count.ToString(CultureInfo.InvariantCulture), TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Async counterpart of <see cref="Ping(ITikConnection, ToolPingOptions, int)"/>: the same command, awaited (needs
        /// <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="count">Number of pings.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task<IList<ToolPing>> PingAsync(this ITikConnection connection, ToolPingOptions options, int count,
            CancellationToken cancellationToken = default(CancellationToken))
            => connection.LoadListAsync<ToolPing>(cancellationToken, Parameters(connection, options, count));

        /// <summary>
        /// Pings <paramref name="address"/> until <paramref name="cancellationToken"/> stops it, and calls
        /// <paramref name="onRow"/> with each echo's row as it arrives. Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>The callback runs on a background thread. On net10.0, <c>PingStreamAsync</c> gives the same rows to an
        /// <c>await foreach</c>. REST refuses a ping without a count: it answers a command only once it has ended, and this one
        /// does not end.</remarks>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="address">Address to ping.</param>
        /// <param name="onRow">Called for each row.</param>
        /// <param name="cancellationToken">Stops the ping, on the router too.</param>
        /// <returns>A task that ends when the ping has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="ArgumentException"><paramref name="address"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>, or it is REST.</exception>
        public static Task PingMonitorAsync(this ITikConnection connection, string address, Action<ToolPing> onRow,
            CancellationToken cancellationToken)
            => MonitorAsync(connection, new ToolPingOptions(address), null, onRow, cancellationToken);

        /// <summary>
        /// Pings <paramref name="address"/> <paramref name="count"/> times and calls <paramref name="onRow"/> with each echo's
        /// row as it arrives. Needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>The callback runs on a background thread.</remarks>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="address">Address to ping.</param>
        /// <param name="count">Number of pings.</param>
        /// <param name="onRow">Called for each row.</param>
        /// <param name="cancellationToken">Stops the ping early, on the router too.</param>
        /// <returns>A task that completes after the last echo; with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="ArgumentException"><paramref name="address"/> is <see langword="null"/> or empty.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task PingMonitorAsync(this ITikConnection connection, string address, int count, Action<ToolPing> onRow,
            CancellationToken cancellationToken = default(CancellationToken))
            => MonitorAsync(connection, new ToolPingOptions(address), count, onRow, cancellationToken);

        /// <summary>
        /// Pings the address <paramref name="options"/> name, the way they say, until <paramref name="cancellationToken"/>
        /// stops it, as <see cref="PingMonitorAsync(ITikConnection, string, Action{ToolPing}, CancellationToken)"/> does.
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="onRow">Called for each row, on a background thread.</param>
        /// <param name="cancellationToken">Stops the ping, on the router too.</param>
        /// <returns>A task that ends when the ping has ended: with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>, or it is REST.</exception>
        public static Task PingMonitorAsync(this ITikConnection connection, ToolPingOptions options, Action<ToolPing> onRow,
            CancellationToken cancellationToken)
            => MonitorAsync(connection, options, null, onRow, cancellationToken);

        /// <summary>
        /// Pings the address <paramref name="options"/> name, the way they say, <paramref name="count"/> times, as
        /// <see cref="PingMonitorAsync(ITikConnection, string, int, Action{ToolPing}, CancellationToken)"/> does.
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="count">Number of pings.</param>
        /// <param name="onRow">Called for each row, on a background thread.</param>
        /// <param name="cancellationToken">Stops the ping early, on the router too.</param>
        /// <returns>A task that completes after the last echo; with <see cref="OperationCanceledException"/> when
        /// <paramref name="cancellationToken"/> stopped it, with the router's error when it refused the command.</returns>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static Task PingMonitorAsync(this ITikConnection connection, ToolPingOptions options, int count, Action<ToolPing> onRow,
            CancellationToken cancellationToken = default(CancellationToken))
            => MonitorAsync(connection, options, count, onRow, cancellationToken);

#if NET8_0_OR_GREATER
        /// <summary>
        /// Pings <paramref name="address"/> until <paramref name="cancellationToken"/> stops it, one row per echo as it
        /// arrives. net10.0 only; needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router. REST refuses it with
        /// <see cref="TikConnectionCapabilityNotSupportedException"/>: it answers a command only once it has ended, and this
        /// one does not end. Give a count there.</remarks>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="address">Address to ping.</param>
        /// <param name="cancellationToken">Stops the ping.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolPing> PingStreamAsync(this ITikConnection connection, string address,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorAsync<ToolPing>(connection, cancellationToken,
                connection.CreateParameter("address", address, TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Pings <paramref name="address"/> <paramref name="count"/> times, one row per echo as it arrives. net10.0 only;
        /// needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <remarks>Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router.</remarks>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="address">Address to ping.</param>
        /// <param name="count">Number of pings.</param>
        /// <param name="cancellationToken">Stops the ping.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolPing> PingStreamAsync(this ITikConnection connection, string address, int count,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return TikConnectionAsyncExtensions.LoadMonitorAsync<ToolPing>(connection, cancellationToken,
                connection.CreateParameter("address", address, TikCommandParameterFormat.NameValue),
                connection.CreateParameter("count", count.ToString(CultureInfo.InvariantCulture), TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Pings the address <paramref name="options"/> name, the way they say, until <paramref name="cancellationToken"/>
        /// stops it, as <see cref="PingStreamAsync(ITikConnection, string, CancellationToken)"/> does. net10.0 only; needs
        /// <see cref="TikConnectionCapability.Listen"/>, and is refused over REST.
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="cancellationToken">Stops the ping.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolPing> PingStreamAsync(this ITikConnection connection, ToolPingOptions options,
            CancellationToken cancellationToken = default(CancellationToken))
            => TikConnectionAsyncExtensions.LoadMonitorAsync<ToolPing>(connection, cancellationToken, Parameters(connection, options, null));

        /// <summary>
        /// Pings the address <paramref name="options"/> name, the way they say, <paramref name="count"/> times, one row per
        /// echo as it arrives, as <see cref="PingStreamAsync(ITikConnection, string, int, CancellationToken)"/> does.
        /// net10.0 only; needs <see cref="TikConnectionCapability.Listen"/>.
        /// </summary>
        /// <param name="connection">Connection to the router the pings leave from.</param>
        /// <param name="options">The address and the command's other inputs.</param>
        /// <param name="count">Number of pings.</param>
        /// <param name="cancellationToken">Stops the ping.</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        public static IAsyncEnumerable<ToolPing> PingStreamAsync(this ITikConnection connection, ToolPingOptions options, int count,
            CancellationToken cancellationToken = default(CancellationToken))
            => TikConnectionAsyncExtensions.LoadMonitorAsync<ToolPing>(connection, cancellationToken, Parameters(connection, options, count));
#endif

        private static Task MonitorAsync(ITikConnection connection, ToolPingOptions options, int? count, Action<ToolPing> onRow,
            CancellationToken cancellationToken)
            => TikConnectionAsyncExtensions.LoadMonitorWithCallbackAsync(connection, onRow, cancellationToken, Parameters(connection, options, count));

        private static ITikCommandParameter[] Parameters(ITikConnection connection, ToolPingOptions options, int? count)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(options, nameof(options));
            return options.ToParameters(connection, count);
        }
    }

}
