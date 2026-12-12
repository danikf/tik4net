using tik4net.Helpers;

namespace tik4net.Link
{
    /// <summary>
    /// A pure menu of the TikLink tree — one that has children and no rows of its own, as <c>/ip</c> or
    /// <c>/ip/firewall</c>. Its children are extension properties declared in the <c>tik4net.Link</c> namespace.
    /// </summary>
    public abstract class TikLinkMenu
    {
        /// <summary>A menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        protected TikLinkMenu(ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            InnerConnection = connection;
        }

        /// <summary>The connection the menu's children send their commands over.</summary>
        public ITikConnection InnerConnection { get; }
    }
}
