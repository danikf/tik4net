using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects.TikSystem
{
    /// <summary>
    /// A command after which the router ends every session (<c>/system/reboot</c>, <c>/system/shutdown</c>): sent once,
    /// and the connection closed when the router has taken it.
    /// </summary>
    /// <remarks>
    /// The cancellation token is observed only before the command is sent: a sent reboot cannot be taken back, and a
    /// cancel after it would only hide whether the router took it. What "taken" means is each transport's: the binary
    /// API's <c>!done</c>, the console's question answered (the CLI transports, <c>Cli.CliConfirmedCommands</c>).
    /// </remarks>
    internal static class SessionEndingCommand
    {
        internal static void Run(ITikConnection connection, string commandPath)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            connection.CreateCommand(commandPath).ExecuteNonQuery();
            connection.Close();
        }

        internal static async Task RunAsync(ITikConnection connection, string commandPath, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            cancellationToken.ThrowIfCancellationRequested();
            await connection.CreateCommand(commandPath).ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
            connection.Close();
        }
    }
}
