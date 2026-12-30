// The /routing branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.Routing.Bgp;
using tik4net.Objects.Routing.Filter;
using tik4net.Objects.Routing.Ospf;
using tik4net.Objects.Routing.Stats;
using tik4net.Objects.Routing;

namespace tik4net.Link
{
    /// <summary>The <c>/routing</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkRoutingMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkRoutingMenu(ITikConnection connection)
            : base(connection, "/routing")
        {
        }
    }

    /// <summary>The <c>/routing/bgp</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkRoutingBgpMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkRoutingBgpMenu(ITikConnection connection)
            : base(connection, "/routing/bgp")
        {
        }
    }

    /// <summary>The <c>/routing/filter</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkRoutingFilterMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkRoutingFilterMenu(ITikConnection connection)
            : base(connection, "/routing/filter")
        {
        }
    }

    /// <summary>The <c>/routing/ospf</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkRoutingOspfMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkRoutingOspfMenu(ITikConnection connection)
            : base(connection, "/routing/ospf")
        {
        }
    }

    /// <summary>The <c>/routing/stats</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkRoutingStatsMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkRoutingStatsMenu(ITikConnection connection)
            : base(connection, "/routing/stats")
        {
        }
    }

    /// <summary>The <c>/routing</c> branch of the TikLink tree.</summary>
    public static class TikLinkRoutingExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/routing</c> menu.</summary>
            public TikLinkRoutingMenu Routing => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/routing</c>.</summary>
        /// <param name="routing">The parent node.</param>
        extension(TikLinkRoutingMenu routing)
        {
            /// <summary>The <c>/routing/bgp</c> menu.</summary>
            public TikLinkRoutingBgpMenu Bgp => new(routing.InnerConnection);

            /// <summary>The <c>/routing/filter</c> menu.</summary>
            public TikLinkRoutingFilterMenu Filter => new(routing.InnerConnection);

            /// <summary>The <c>/routing/id</c> menu, rows of <see cref="RoutingId"/>.</summary>
            public TikLinkList<RoutingId> Id => new(routing.InnerConnection);

            /// <summary>The <c>/routing/nexthop</c> menu, rows of <see cref="RoutingNexthop"/>.</summary>
            public TikLinkReadOnlyList<RoutingNexthop> Nexthop => new(routing.InnerConnection);

            /// <summary>The <c>/routing/ospf</c> menu.</summary>
            public TikLinkRoutingOspfMenu Ospf => new(routing.InnerConnection);

            /// <summary>The <c>/routing/rule</c> menu, rows of <see cref="RoutingRule"/>.</summary>
            public TikLinkOrderedList<RoutingRule> Rule => new(routing.InnerConnection);

            /// <summary>The <c>/routing/settings</c> settings, <see cref="RoutingSettings"/>.</summary>
            public TikLinkSingleton<RoutingSettings> Settings => new(routing.InnerConnection);

            /// <summary>The <c>/routing/stats</c> menu.</summary>
            public TikLinkRoutingStatsMenu Stats => new(routing.InnerConnection);

            /// <summary>The <c>/routing/table</c> menu, rows of <see cref="RoutingTable"/>.</summary>
            public TikLinkList<RoutingTable> Table => new(routing.InnerConnection);

        }

        /// <summary>The children of <c>/routing/bgp</c>.</summary>
        /// <param name="bgp">The parent node.</param>
        extension(TikLinkRoutingBgpMenu bgp)
        {
            /// <summary>The <c>/routing/bgp/advertisements</c> menu, rows of <see cref="BgpAdvertisements"/>.</summary>
            public TikLinkReadOnlyList<BgpAdvertisements> Advertisements => new(bgp.InnerConnection);

            /// <summary>The <c>/routing/bgp/connection</c> menu, rows of <see cref="BgpConnection"/>.</summary>
            public TikLinkList<BgpConnection> Connection => new(bgp.InnerConnection);

            /// <summary>The <c>/routing/bgp/instance</c> menu, rows of <see cref="BgpInstance"/>.</summary>
            public TikLinkList<BgpInstance> Instance => new(bgp.InnerConnection);

            /// <summary>The <c>/routing/bgp/session</c> menu, rows of <see cref="BgpSession"/>.</summary>
            public TikLinkReadOnlyList<BgpSession> Session => new(bgp.InnerConnection);

            /// <summary>The <c>/routing/bgp/template</c> menu, rows of <see cref="BgpTemplate"/>.</summary>
            public TikLinkList<BgpTemplate> Template => new(bgp.InnerConnection);

            /// <summary>The <c>/routing/bgp/vpn</c> menu, rows of <see cref="BgpVpn"/>.</summary>
            public TikLinkList<BgpVpn> Vpn => new(bgp.InnerConnection);

        }

        /// <summary>The children of <c>/routing/filter</c>.</summary>
        /// <param name="filter">The parent node.</param>
        extension(TikLinkRoutingFilterMenu filter)
        {
            /// <summary>The <c>/routing/filter/rule</c> menu, rows of <see cref="RoutingFilterRule"/>.</summary>
            public TikLinkOrderedList<RoutingFilterRule> Rule => new(filter.InnerConnection);
        }

        /// <summary>The children of <c>/routing/ospf</c>.</summary>
        /// <param name="ospf">The parent node.</param>
        extension(TikLinkRoutingOspfMenu ospf)
        {
            /// <summary>The <c>/routing/ospf/area</c> menu, rows of <see cref="OspfArea"/>.</summary>
            public TikLinkList<OspfArea> Area => new(ospf.InnerConnection);

            /// <summary>The <c>/routing/ospf/instance</c> menu, rows of <see cref="OspfInstance"/>.</summary>
            public TikLinkList<OspfInstance> Instance => new(ospf.InnerConnection);

            /// <summary>The <c>/routing/ospf/interface-template</c> menu, rows of <see cref="OspfInterfaceTemplate"/>.</summary>
            public TikLinkOrderedList<OspfInterfaceTemplate> InterfaceTemplate => new(ospf.InnerConnection);

            /// <summary>The <c>/routing/ospf/neighbor</c> menu, rows of <see cref="OspfNeighbor"/>.</summary>
            public TikLinkSettableList<OspfNeighbor> Neighbor => new(ospf.InnerConnection);
        }

        /// <summary>The children of <c>/routing/stats</c>.</summary>
        /// <param name="stats">The parent node.</param>
        extension(TikLinkRoutingStatsMenu stats)
        {
            /// <summary>The <c>/routing/stats/memory</c> menu, rows of <see cref="StatsMemory"/>.</summary>
            public TikLinkReadOnlyList<StatsMemory> Memory => new(stats.InnerConnection);

            /// <summary>The <c>/routing/stats/origin</c> menu, rows of <see cref="StatsOrigin"/>.</summary>
            public TikLinkReadOnlyList<StatsOrigin> Origin => new(stats.InnerConnection);

            /// <summary>The <c>/routing/stats/process</c> menu, rows of <see cref="StatsProcess"/>.</summary>
            public TikLinkReadOnlyList<StatsProcess> Process => new(stats.InnerConnection);

        }
    }
}
