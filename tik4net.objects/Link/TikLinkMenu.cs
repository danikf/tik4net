using tik4net.Helpers;

namespace tik4net.Link
{
    /// <summary>
    /// A pure menu of the TikLink tree — one that has children and no rows of its own, as <c>/ip</c> or
    /// <c>/ip/firewall</c>. Its children are extension properties declared in the <c>tik4net.Link</c> namespace.
    /// </summary>
    public abstract class TikLinkMenu : ITikLinkExportable
    {
        private readonly string _menuPath;

        /// <summary>A menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <param name="menuPath">The router path of the menu, e.g. <c>/ip/firewall</c>.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        /// <exception cref="System.ArgumentException"><paramref name="menuPath"/> is null or empty.</exception>
        protected TikLinkMenu(ITikConnection connection, string menuPath)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(menuPath, nameof(menuPath));
            InnerConnection = connection;
            _menuPath = menuPath;
        }

        /// <summary>The connection the menu's children send their commands over.</summary>
        public ITikConnection InnerConnection { get; }

        string? ITikLinkExportable.ExportPath => _menuPath;
    }
}
