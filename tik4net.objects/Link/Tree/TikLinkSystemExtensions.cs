// The /system branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.TikSystem;

namespace tik4net.Link
{
    /// <summary>The <c>/system</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkSystemMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkSystemMenu(ITikConnection connection)
            : base(connection)
        {
        }
    }

    /// <summary>The <c>/system/ntp</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkSystemNtpMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkSystemNtpMenu(ITikConnection connection)
            : base(connection)
        {
        }
    }

    /// <summary>The <c>/system</c> branch of the TikLink tree.</summary>
    public static class TikLinkSystemExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/system</c> menu.</summary>
            public TikLinkSystemMenu System => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/system</c>.</summary>
        /// <param name="system">The parent node.</param>
        extension(TikLinkSystemMenu system)
        {
            /// <summary>The <c>/system/clock</c> settings, <see cref="SystemClock"/>.</summary>
            public TikLinkSingleton<SystemClock> Clock => new(system.InnerConnection);

            /// <summary>The <c>/system/health</c> settings, <see cref="SystemHealth"/>.</summary>
            public TikLinkSingleton<SystemHealth> Health => new(system.InnerConnection);

            /// <summary>The <c>/system/identity</c> settings, <see cref="SystemIdentity"/>.</summary>
            public TikLinkSingleton<SystemIdentity> Identity => new(system.InnerConnection);

            /// <summary>The <c>/system/leds</c> menu, rows of <see cref="SystemLeds"/>.</summary>
            public TikLinkList<SystemLeds> Leds => new(system.InnerConnection);

            /// <summary>The <c>/system/logging</c> menu, rows of <see cref="SystemLogging"/>.</summary>
            public TikLinkList<SystemLogging> Logging => new(system.InnerConnection);

            /// <summary>The <c>/system/note</c> settings, <see cref="SystemNote"/>.</summary>
            public TikLinkSingleton<SystemNote> Note => new(system.InnerConnection);

            /// <summary>The <c>/system/ntp</c> menu.</summary>
            public TikLinkSystemNtpMenu Ntp => new(system.InnerConnection);

            /// <summary>
            /// The <c>/system/reboot</c> command: <see cref="TikLinkCommand.Execute"/> reboots the router and closes the
            /// connection, as <see cref="SystemRebootCommandExtensions.Reboot"/> does — it returns once the router has taken
            /// the command, a held Safe Mode loses its unapplied changes, and <see cref="TikLinkCommand.ExecuteAsync"/>
            /// observes its token only until the command is sent.
            /// </summary>
            public TikLinkCommand Reboot => new(system.InnerConnection, "/system/reboot",
                static c => c.Reboot(), static (c, ct) => c.RebootAsync(ct));

            /// <summary>The <c>/system/package</c> menu, rows of <see cref="SystemPackage"/>.</summary>
            public TikLinkReadOnlyList<SystemPackage> Package => new(system.InnerConnection);

            /// <summary>The <c>/system/resource</c> settings, <see cref="SystemResource"/>.</summary>
            public TikLinkReadOnlySingleton<SystemResource> Resource => new(system.InnerConnection);

            /// <summary>The <c>/system/routerboard</c> settings, <see cref="SystemRouterboard"/>.</summary>
            public TikLinkReadOnlySingleton<SystemRouterboard> Routerboard => new(system.InnerConnection);

            /// <summary>The <c>/system/scheduler</c> menu, rows of <see cref="SystemScheduler"/>.</summary>
            public TikLinkList<SystemScheduler> Scheduler => new(system.InnerConnection);

            /// <summary>The <c>/system/script</c> menu, rows of <see cref="SystemScript"/>.</summary>
            public TikLinkList<SystemScript> Script => new(system.InnerConnection);

            /// <summary>
            /// The <c>/system/shutdown</c> command: <see cref="TikLinkCommand.Execute"/> shuts the router down and closes
            /// the connection, as <see cref="SystemShutdownCommandExtensions.Shutdown"/> does — the router stays off until it
            /// is powered on, and <see cref="TikLinkCommand.ExecuteAsync"/> observes its token only until the command is sent.
            /// </summary>
            public TikLinkCommand Shutdown => new(system.InnerConnection, "/system/shutdown",
                static c => c.Shutdown(), static (c, ct) => c.ShutdownAsync(ct));

            /// <summary>The <c>/system/watchdog</c> settings, <see cref="SystemWatchdog"/>.</summary>
            public TikLinkSingleton<SystemWatchdog> Watchdog => new(system.InnerConnection);
        }

        /// <summary>The children of <c>/system/logging</c>.</summary>
        /// <param name="logging">The parent node.</param>
        extension(TikLinkList<SystemLogging> logging)
        {
            /// <summary>The <c>/system/logging/action</c> menu, rows of <see cref="SystemLoggingAction"/>.</summary>
            public TikLinkList<SystemLoggingAction> Action => new(logging.InnerConnection);
        }

        /// <summary>The children of <c>/system/ntp</c>.</summary>
        /// <param name="ntp">The parent node.</param>
        extension(TikLinkSystemNtpMenu ntp)
        {
            /// <summary>The <c>/system/ntp/client</c> settings, <see cref="SystemNtpClient"/>.</summary>
            public TikLinkSingleton<SystemNtpClient> Client => new(ntp.InnerConnection);

            /// <summary>The <c>/system/ntp/server</c> settings, <see cref="SystemNtpServer"/>.</summary>
            public TikLinkSingleton<SystemNtpServer> Server => new(ntp.InnerConnection);
        }
    }
}
