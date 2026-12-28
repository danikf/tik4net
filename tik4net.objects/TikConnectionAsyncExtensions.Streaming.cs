using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects.Tracking;
using tik4net.Helpers;

namespace tik4net.Objects
{
    public static partial class TikConnectionAsyncExtensions
    {
#if NET8_0_OR_GREATER
        /// <summary>
        /// Streams entities for <paramref name="duration"/>, each one as the router sends its row, then cancels the
        /// command on the router. The streaming counterpart of
        /// <see cref="TikConnectionExtensions.LoadWithDuration{TEntity}(ITikConnection, TimeSpan, ITikCommandParameter[])"/>:
        /// each row is tracked as that method tracks it, so a later <c>Save</c> sends only what changed.
        /// <code>
        /// await foreach (var t in connection.LoadWithDurationAsync&lt;InterfaceMonitorTraffic&gt;(TimeSpan.FromSeconds(5),
        ///     cancellationToken, connection.CreateParameter("interface", "ether1")))
        ///     Console.WriteLine(t.RxBitsPerSecond);
        /// </code>
        /// </summary>
        /// <remarks>
        /// net10.0 only. Needs <see cref="TikConnectionCapability.Streaming"/> (the binary API); without it this throws
        /// <see cref="TikConnectionCapabilityNotSupportedException"/> when called, before anything is sent. The token comes
        /// before the parameters, as in <see cref="LoadListAsync{TEntity}(ITikConnection, CancellationToken, ITikCommandParameter[])"/>.
        /// </remarks>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="duration">How long to keep the command open. A negative value is zero.</param>
        /// <param name="cancellationToken">Ends the read early; the command is cancelled on the router.</param>
        /// <param name="parameters">Optional list of filters/parameters (interpreted as connected with AND).</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport does not stream.</exception>
        /// <exception cref="TikCommandAbortException">Thrown out of the enumeration when the router ended the command
        /// with an error or the connection was lost, after the rows already delivered.</exception>
        public static IAsyncEnumerable<TEntity> LoadWithDurationAsync<TEntity>(this ITikConnection connection,
            TimeSpan duration, CancellationToken cancellationToken = default,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection, parameters);
            var sentences = command.ExecuteListWithDurationAsync(duration, cancellationToken);
            return TikObjectsCommandAsyncExtensions.MaterializeStream<TEntity>(command, sentences,
                entity => TikConnectionExtensions.RegisterSnapshots(connection, new[] { entity }, metadata, command),
                cancellationToken);
        }

        /// <summary>
        /// Streams entities until the command ends by itself (<c>!done</c>), or until <paramref name="timeout"/>
        /// elapses. Each row is tracked like any loaded entity.
        /// </summary>
        /// <remarks>
        /// net10.0 only. Needs <see cref="TikConnectionCapability.AsyncCommands"/>: streamed on the binary API, the
        /// awaited list on every other transport that declares it. Without it this throws
        /// <see cref="TikConnectionCapabilityNotSupportedException"/> when called.
        /// </remarks>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="timeout">Optional upper bound. <c>null</c> waits for the command.</param>
        /// <param name="cancellationToken">Ends the read early.</param>
        /// <param name="parameters">Optional list of filters/parameters (interpreted as connected with AND).</param>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no async commands.</exception>
        /// <exception cref="TikCommandAbortException">Thrown out of the enumeration when the router ended the command
        /// with an error, the connection was lost, or <paramref name="timeout"/> elapsed first.</exception>
        public static IAsyncEnumerable<TEntity> LoadUntilDoneAsync<TEntity>(this ITikConnection connection,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection, parameters);
            var sentences = (timeout.HasValue
                ? command.ExecuteListUntilDoneAsync(timeout.Value, cancellationToken)
                : command.ExecuteListUntilDoneAsync(cancellationToken));
            return TikObjectsCommandAsyncExtensions.MaterializeStream<TEntity>(command, sentences,
                entity => TikConnectionExtensions.RegisterSnapshots(connection, new[] { entity }, metadata, command),
                cancellationToken);
        }

        /// <summary>
        /// Runs the entity's command as a monitor and streams each row as the router sends it, until the command ends by
        /// itself or <paramref name="cancellationToken"/> stops it (ping without a count, torch and the monitors never end):
        /// the typed form of <see cref="TikCommandStreamingExtensions.ExecuteMonitorAsync"/>, and the <c>await foreach</c> form of
        /// <c>LoadWithCallbackAsync&lt;T&gt;</c>. Each row is tracked like any loaded entity.
        /// <code>
        /// await foreach (var t in connection.LoadMonitorAsync&lt;InterfaceMonitorTraffic&gt;(cancellationToken,
        ///     connection.CreateParameter("interface", "ether1")))
        ///     Console.WriteLine(t.RxBitsPerSecond);
        /// </code>
        /// </summary>
        /// <remarks>
        /// net10.0 only. Nothing is sent until the enumeration starts, and leaving the loop or cancelling
        /// <paramref name="cancellationToken"/> cancels the command on the router. The commands the library knows have a method of
        /// their own with the parameters filled in (<c>PingStreamAsync</c>, <c>TorchStreamAsync</c>, <c>InterfaceMonitorTrafficStreamAsync</c>, …);
        /// this one is for an entity without one, your own included. Declare your own with <c>LoadCommand = ""</c> and
        /// <c>LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue</c>: a parameter without a format of its own
        /// is a filter by default, which a command does not read as its argument.
        /// </remarks>
        /// <typeparam name="TEntity">The entity of one row; its path is the command.</typeparam>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="cancellationToken">Stops the command.</param>
        /// <param name="parameters">The command's parameters.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <c>null</c>.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>;
        /// thrown by the call, before anything is sent.</exception>
        public static IAsyncEnumerable<TEntity> LoadMonitorAsync<TEntity>(this ITikConnection connection,
            CancellationToken cancellationToken = default, params ITikCommandParameter[] parameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            connection.Require(TikConnectionCapability.Listen, "a streamed command");

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection, parameters);
            var sentences = command.ExecuteMonitorAsync(cancellationToken);
            return TikObjectsCommandAsyncExtensions.MaterializeStream<TEntity>(command, sentences,
                entity => TikConnectionExtensions.RegisterSnapshots(connection, new[] { entity }, metadata, command),
                cancellationToken);
        }

#endif
    }
}
