using System;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects
{
    /// <summary>
    /// The <c>/execute</c> command: runs a piece of RouterOS script text, either waiting for its output
    /// (<see cref="ExecuteScript"/>) or as a background job (<see cref="StartScript"/>). It has no entity.
    /// </summary>
    /// <remarks>
    /// The script is the text the console would run, sent as one value: it is never parsed or quoted by tik4net, so
    /// <c>$variables</c>, <c>[commands]</c> and <c>"quotes"</c> reach the router as written. WinBox native has no
    /// <c>/execute</c>: no WinBox window runs script text, so the command is refused there as an unmapped path
    /// (<see cref="TikPathNotMappedException"/>); use <c>/system/script</c> with <c>Run</c> for a stored script.
    /// </remarks>
    public static class ExecuteCommandExtensions
    {
        private const string Command = "/execute";

        /// <summary>
        /// Runs <paramref name="script"/> (<c>/execute as-string</c>), waits for it to end and returns what it printed.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The output is every <c>:put</c> line of the script, joined by CR LF with no line break after the last, exactly as
        /// the router returns it. A script that ends with <c>:error</c> is not an exception: its message is the last line of
        /// the output (<c>boom (:error; line 1)</c>), as on the console.
        /// </para>
        /// <para>
        /// Nothing comes back until the script has ended, so one that runs longer than the connection's receive timeout
        /// (<see cref="TikConnectionSetup.ReceiveTimeout"/>) throws a timeout, and the script may still be running on the router.
        /// Raise the timeout for it, or start it with <see cref="StartScript"/>, which does not wait.
        /// </para>
        /// <para>RouterOS 7 only: RouterOS 6 has no <c>as-string</c> and refuses the command.</para>
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="script">The RouterOS script text, e.g. <c>:put [/system identity get name]</c>.</param>
        /// <returns>What the script printed; empty when it printed nothing.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="script"/> is
        /// <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="script"/> is empty. Nothing is sent.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the command (RouterOS 6).</exception>
        /// <exception cref="TikPathNotMappedException">The connection is WinBox native, which has no <c>/execute</c>.</exception>
        public static string ExecuteScript(this ITikConnection connection, string script)
            => BuildCommand(connection, script, asString: true).ExecuteScalar();

        /// <summary>Runs <paramref name="script"/> and returns what it printed; see <see cref="ExecuteScript"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="script">The RouterOS script text.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <returns>What the script printed; empty when it printed nothing.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="script"/> is
        /// <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="script"/> is empty. Nothing is sent.</exception>
        public static Task<string> ExecuteScriptAsync(this ITikConnection connection, string script,
            CancellationToken cancellationToken = default(CancellationToken))
            => BuildCommand(connection, script, asString: true).ExecuteScalarAsync(cancellationToken);

        /// <summary>
        /// Starts <paramref name="script"/> as a background job (<c>/execute</c>) and returns the job's <c>.id</c>, without
        /// waiting for it.
        /// </summary>
        /// <remarks>
        /// The job is a row of <c>/system/script/job</c> while it runs and disappears when it ends, so a short script may be
        /// gone before the id is read. Its output is not kept; use <see cref="ExecuteScript"/> for that. RouterOS 6 and 7.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="script">The RouterOS script text.</param>
        /// <returns>The job's <c>.id</c>, e.g. <c>*15</c>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="script"/> is
        /// <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="script"/> is empty. Nothing is sent.</exception>
        /// <exception cref="TikPathNotMappedException">The connection is WinBox native, which has no <c>/execute</c>.</exception>
        public static string StartScript(this ITikConnection connection, string script)
            => BuildCommand(connection, script, asString: false).ExecuteScalar();

        /// <summary>Starts <paramref name="script"/> as a background job; see <see cref="StartScript"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="script">The RouterOS script text.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <returns>The job's <c>.id</c>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="script"/> is
        /// <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="script"/> is empty. Nothing is sent.</exception>
        public static Task<string> StartScriptAsync(this ITikConnection connection, string script,
            CancellationToken cancellationToken = default(CancellationToken))
            => BuildCommand(connection, script, asString: false).ExecuteScalarAsync(cancellationToken);

        // Refuses an empty script before the send: the router answers one with the job id *FFFFFFFF, as if it had run.
        private static ITikCommand BuildCommand(ITikConnection connection, string script, bool asString)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(script, nameof(script));
            var command = connection.CreateCommandAndParameters(Command, "script", script);
            if (asString)
                command.AddParameter("as-string", string.Empty);
            return command;
        }
    }
}
