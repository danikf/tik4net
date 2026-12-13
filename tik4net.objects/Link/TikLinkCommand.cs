using System;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node for a router command whose result is rows of <typeparamref name="TEntity"/> (<c>/tool/ping</c>,
    /// <c>/tool/torch</c>, the monitors). Its verbs (<c>Execute</c>, and <c>StreamAsync</c> where the command can run
    /// open-ended) are typed extension methods on the closed type, each forwarding to the entity's helper in the mapper.
    /// </summary>
    /// <typeparam name="TEntity">The entity of one result row.</typeparam>
    public sealed class TikLinkCommand<TEntity>
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the command is sent over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkCommand(ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            InnerConnection = connection;
        }

        /// <summary>The connection the command is sent over.</summary>
        public ITikConnection InnerConnection { get; }
    }

    /// <summary>
    /// A TikLink node for a router command that takes no parameters and returns nothing (<c>/system/reboot</c>,
    /// <c>/system/shutdown</c>). The node carries the call: <see cref="Execute"/> and <see cref="ExecuteAsync"/> run the
    /// delegates it was built with, each forwarding to the command's helper in the mapper, so one node type serves every
    /// such command. The property that returns the node documents what its command does.
    /// </summary>
    /// <remarks>
    /// A command with parameters or a result has a node type of its own instead (<c>TikLinkToolWolCommand</c>), so that its
    /// verbs keep their parameter names, defaults and overloads. The constructor is public: a command of your own can hang
    /// on any node the same way, as an extension property.
    /// </remarks>
    /// <example>
    /// <code>
    /// extension(TikLinkSystemMenu system)
    /// {
    ///     public TikLinkCommand Reboot => new(system.InnerConnection, "/system/reboot",
    ///         static c => c.Reboot(), static (c, ct) => c.RebootAsync(ct));
    /// }
    /// </code>
    /// </example>
    public sealed class TikLinkCommand
    {
        private readonly Action<ITikConnection> _execute;
        private readonly Func<ITikConnection, CancellationToken, Task> _executeAsync;

        /// <summary>A node for the command <paramref name="commandPath"/> over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the command is sent over.</param>
        /// <param name="commandPath">The command in API form, e.g. <c>/system/reboot</c>.</param>
        /// <param name="execute">Runs the command on the connection it is given; <see cref="Execute"/>.</param>
        /// <param name="executeAsync">Runs the command on the connection it is given, observing the token;
        /// <see cref="ExecuteAsync"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="execute"/> or
        /// <paramref name="executeAsync"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="commandPath"/> is <see langword="null"/> or empty.</exception>
        public TikLinkCommand(ITikConnection connection, string commandPath,
            Action<ITikConnection> execute, Func<ITikConnection, CancellationToken, Task> executeAsync)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(commandPath, nameof(commandPath));
            Guard.ArgumentNotNull(execute, nameof(execute));
            Guard.ArgumentNotNull(executeAsync, nameof(executeAsync));
            InnerConnection = connection;
            CommandPath = commandPath;
            _execute = execute;
            _executeAsync = executeAsync;
        }

        /// <summary>The connection the command is sent over.</summary>
        public ITikConnection InnerConnection { get; }

        /// <summary>The command in API form, e.g. <c>/system/reboot</c>.</summary>
        internal string CommandPath { get; }

        /// <summary>Runs the command; what it does is documented on the property that returned this node.</summary>
        public void Execute() => _execute(InnerConnection);

        /// <summary>Runs the command; what it does, and how far the token reaches, is documented on the property that
        /// returned this node.</summary>
        /// <param name="cancellationToken">Passed to the command's helper.</param>
        public Task ExecuteAsync(CancellationToken cancellationToken = default) => _executeAsync(InnerConnection, cancellationToken);
    }
}
