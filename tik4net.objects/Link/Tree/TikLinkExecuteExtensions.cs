// The /execute command of the TikLink tree (ARCHITECTURE rule 13): a root-level command with no menu of its own.
// Hand-maintained; LinkTreeTests holds it to its path and Docs/link-tree.md records it.

using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// The <c>/execute</c> command of the TikLink tree: runs RouterOS script text. It has no entity; its verbs are
    /// <c>Run</c> (waits and returns the output) and <c>Start</c> (a background job), forwarding to
    /// <see cref="ExecuteCommandExtensions"/>.
    /// </summary>
    public sealed class TikLinkExecuteCommand
    {
        /// <summary>The command over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the command is sent over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkExecuteCommand(ITikConnection connection)
        {
            tik4net.Helpers.Guard.ArgumentNotNull(connection, nameof(connection));
            InnerConnection = connection;
        }

        /// <summary>The connection the command is sent over.</summary>
        public ITikConnection InnerConnection { get; }

        /// <summary>The command in API form.</summary>
        internal string CommandPath => "/execute";
    }

    /// <summary>The <c>/execute</c> command of the TikLink tree.</summary>
    public static class TikLinkExecuteExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/execute</c> command: runs RouterOS script text.</summary>
            public TikLinkExecuteCommand Execute => new(link.InnerConnection);
        }

        /// <summary>The verbs of the <c>/execute</c> command.</summary>
        /// <param name="execute">The command node.</param>
        extension(TikLinkExecuteCommand execute)
        {
            /// <summary>Runs <paramref name="script"/> and returns what it printed; <see cref="ExecuteCommandExtensions.ExecuteScript"/>.</summary>
            /// <param name="script">The RouterOS script text, e.g. <c>:put [/system identity get name]</c>.</param>
            /// <returns>What the script printed, lines joined by CR LF; empty when it printed nothing.</returns>
            /// <exception cref="System.ArgumentException"><paramref name="script"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
            public string Run(string script)
                => execute.InnerConnection.ExecuteScript(script);

            /// <summary>Runs <paramref name="script"/> and returns what it printed; <see cref="ExecuteCommandExtensions.ExecuteScriptAsync"/>.</summary>
            /// <param name="script">The RouterOS script text.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            /// <returns>What the script printed; empty when it printed nothing.</returns>
            /// <exception cref="System.ArgumentException"><paramref name="script"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
            public Task<string> RunAsync(string script, CancellationToken cancellationToken = default(CancellationToken))
                => execute.InnerConnection.ExecuteScriptAsync(script, cancellationToken);

            /// <summary>Starts <paramref name="script"/> as a background job and returns its <c>.id</c>; <see cref="ExecuteCommandExtensions.StartScript"/>.</summary>
            /// <param name="script">The RouterOS script text.</param>
            /// <returns>The job's <c>.id</c>.</returns>
            /// <exception cref="System.ArgumentException"><paramref name="script"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
            public string Start(string script)
                => execute.InnerConnection.StartScript(script);

            /// <summary>Starts <paramref name="script"/> as a background job and returns its <c>.id</c>; <see cref="ExecuteCommandExtensions.StartScriptAsync"/>.</summary>
            /// <param name="script">The RouterOS script text.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            /// <returns>The job's <c>.id</c>.</returns>
            /// <exception cref="System.ArgumentException"><paramref name="script"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
            public Task<string> StartAsync(string script, CancellationToken cancellationToken = default(CancellationToken))
                => execute.InnerConnection.StartScriptAsync(script, cancellationToken);
        }
    }
}
