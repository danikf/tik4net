// The /tool branch of the TikLink tree (TikLink v4 §4). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.Tool;
using tik4net.Objects.Tool.Graphing;
using tik4net.Objects.Tool.MacServer;
using tik4net.Objects.Tool.Romon;

namespace tik4net.Link
{
    /// <summary>The <c>/tool</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkToolMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkToolMenu(ITikConnection connection)
            : base(connection)
        {
        }
    }

    /// <summary>The <c>/tool/graphing</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkToolGraphingMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkToolGraphingMenu(ITikConnection connection)
            : base(connection)
        {
        }
    }

    /// <summary>The <c>/tool</c> branch of the TikLink tree.</summary>
    public static class TikLinkToolExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/tool</c> menu.</summary>
            public TikLinkToolMenu Tool => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/tool</c>.</summary>
        /// <param name="tool">The parent node.</param>
        extension(TikLinkToolMenu tool)
        {
            /// <summary>The <c>/tool/bandwidth-server</c> settings, <see cref="ToolBandwidthServer"/>.</summary>
            public TikLinkSingleton<ToolBandwidthServer> BandwidthServer => new(tool.InnerConnection);

            /// <summary>The <c>/tool/e-mail</c> settings, <see cref="ToolEmail"/>.</summary>
            public TikLinkSingleton<ToolEmail> EMail => new(tool.InnerConnection);

            /// <summary>The <c>/tool/graphing</c> menu.</summary>
            public TikLinkToolGraphingMenu Graphing => new(tool.InnerConnection);

            /// <summary>The <c>/tool/mac-server</c> settings, <see cref="ToolMacServer"/>.</summary>
            public TikLinkSingleton<ToolMacServer> MacServer => new(tool.InnerConnection);

            /// <summary>The <c>/tool/netwatch</c> menu, rows of <see cref="ToolNetwatch"/>.</summary>
            public TikLinkList<ToolNetwatch> Netwatch => new(tool.InnerConnection);

            /// <summary>The <c>/tool/ping</c> command; a result row is <see cref="ToolPing"/>.</summary>
            public TikLinkCommand<ToolPing> Ping => new(tool.InnerConnection);

            /// <summary>The <c>/tool/romon</c> settings, <see cref="ToolRomon"/>.</summary>
            public TikLinkSingleton<ToolRomon> Romon => new(tool.InnerConnection);

            /// <summary>The <c>/tool/torch</c> command; a result row is <see cref="ToolTorch"/>.</summary>
            public TikLinkCommand<ToolTorch> Torch => new(tool.InnerConnection);

            /// <summary>The <c>/tool/traceroute</c> command; a result row is <see cref="ToolTraceroute"/>.</summary>
            public TikLinkCommand<ToolTraceroute> Traceroute => new(tool.InnerConnection);
        }

        /// <summary>The children of <c>/tool/graphing</c>.</summary>
        /// <param name="graphing">The parent node.</param>
        extension(TikLinkToolGraphingMenu graphing)
        {
            /// <summary>The <c>/tool/graphing/interface</c> menu, rows of <see cref="GraphingInterface"/>.</summary>
            public TikLinkList<GraphingInterface> Interface => new(graphing.InnerConnection);

            /// <summary>The <c>/tool/graphing/queue</c> menu, rows of <see cref="GraphingQueue"/>.</summary>
            public TikLinkList<GraphingQueue> Queue => new(graphing.InnerConnection);

            /// <summary>The <c>/tool/graphing/resource</c> menu, rows of <see cref="GraphingResource"/>.</summary>
            public TikLinkList<GraphingResource> Resource => new(graphing.InnerConnection);
        }

        /// <summary>The children of <c>/tool/mac-server</c>.</summary>
        /// <param name="macServer">The parent node.</param>
        extension(TikLinkSingleton<ToolMacServer> macServer)
        {
            /// <summary>The <c>/tool/mac-server/mac-winbox</c> settings, <see cref="ToolMacServerWinbox"/>.</summary>
            public TikLinkSingleton<ToolMacServerWinbox> MacWinbox => new(macServer.InnerConnection);
        }

        /// <summary>The children of <c>/tool/romon</c>.</summary>
        /// <param name="romon">The parent node.</param>
        extension(TikLinkSingleton<ToolRomon> romon)
        {
            /// <summary>The <c>/tool/romon/discover</c> command; a result row is <see cref="ToolRomonDiscover"/>.</summary>
            public TikLinkCommand<ToolRomonDiscover> Discover => new(romon.InnerConnection);

            /// <summary>The <c>/tool/romon/ping</c> command; a result row is <see cref="ToolRomonPing"/>.</summary>
            public TikLinkCommand<ToolRomonPing> Ping => new(romon.InnerConnection);

            /// <summary>The <c>/tool/romon/port</c> menu, rows of <see cref="ToolRomonPort"/>.</summary>
            public TikLinkList<ToolRomonPort> Port => new(romon.InnerConnection);
        }
    }
}
