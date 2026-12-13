using System;
using System.Threading;
using System.Threading.Tasks;

namespace tik4net.Objects.TikSystem
{
    /// <summary>
    /// The <c>/system/shutdown</c> command. It has no entity: it reads nothing and returns nothing.
    /// </summary>
    public static class SystemShutdownCommandExtensions
    {
        /// <summary>
        /// Shuts the router down (<c>/system/shutdown</c>) and closes <paramref name="connection"/>. The router stays off
        /// until it is powered on again.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The method returns once the router has taken the command: the binary API's <c>!done</c>; on the CLI
        /// transports the console's question <c>Shutdown, yes? [y/N]</c>, answered with <c>y</c>. The connection is closed
        /// then, on every transport, so <see cref="ITikConnection.IsOpened"/> is <see langword="false"/> afterwards.
        /// </para>
        /// <para>
        /// A lost connection before the router took the command throws, and is ambiguous: the router may be going down
        /// anyway.
        /// </para>
        /// <para>
        /// A session that holds Safe Mode loses its unapplied changes, as a dropped Safe Mode session does. Release Safe
        /// Mode first to keep them.
        /// </para>
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">On a CLI transport: the router answered the
        /// confirmation and returned to its prompt instead of going down.</exception>
        public static void Shutdown(this ITikConnection connection)
            => SessionEndingCommand.Run(connection, "/system/shutdown");

        /// <summary>
        /// Shuts the router down (<c>/system/shutdown</c>) and closes <paramref name="connection"/>; see
        /// <see cref="Shutdown"/>.
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="cancellationToken">Observed only until the command is sent: a sent shutdown cannot be taken back.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the command
        /// was sent.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">On a CLI transport: the router answered the
        /// confirmation and returned to its prompt instead of going down.</exception>
        public static Task ShutdownAsync(this ITikConnection connection, CancellationToken cancellationToken = default)
            => SessionEndingCommand.RunAsync(connection, "/system/shutdown", cancellationToken);
    }
}
