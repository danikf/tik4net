using System;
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
    /// A TikLink node for a router command with no entity and no result rows (<c>/system/reboot</c>). There is no entity
    /// to name the command, so the node carries the command's path itself.
    /// </summary>
    public sealed class TikLinkCommand
    {
        /// <summary>A node for the command <paramref name="commandPath"/> over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the command is sent over.</param>
        /// <param name="commandPath">The command in API form, e.g. <c>/system/reboot</c>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="commandPath"/> is <see langword="null"/> or empty.</exception>
        public TikLinkCommand(ITikConnection connection, string commandPath)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(commandPath, nameof(commandPath));
            InnerConnection = connection;
            CommandPath = commandPath;
        }

        /// <summary>The connection the command is sent over.</summary>
        public ITikConnection InnerConnection { get; }

        /// <summary>The command in API form, e.g. <c>/system/reboot</c>.</summary>
        internal string CommandPath { get; }
    }
}
