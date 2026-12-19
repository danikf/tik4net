namespace tik4net.Objects.Routing.Stats
{
    /// <summary>
    /// /routing/stats/origin — route counts per origin (connected, static, BGP, OSPF, …) and routing table (read-only, RouterOS 7).
    /// https://help.mikrotik.com/docs/display/ROS/Routing
    /// </summary>
    [TikEntity("/routing/stats/origin", SupportedOperations = TikEntityOperations.None, MinRouterOs = "7")]
    public class StatsOrigin
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the route origin (<c>connected</c>, <c>static</c>, <c>bgp</c>, …).</summary>
        [TikProperty("name", IsReadOnly = true)]
        public TikField<string?> Name { get; private set; }

        /// <summary>abandoned — <c>true</c> for an abandoned origin.</summary>
        [TikProperty("abandoned", IsReadOnly = true)]
        public TikField<bool?> Abandoned { get; private set; }

        /// <summary>attrs-merge — whether the origin's attributes are merged.</summary>
        [TikProperty("attrs-merge", IsReadOnly = true)]
        public TikField<bool?> AttrsMerge { get; private set; }

        /// <summary>attrs-updated — whether the origin's attributes changed.</summary>
        [TikProperty("attrs-updated", IsReadOnly = true)]
        public TikField<bool?> AttrsUpdated { get; private set; }

        /// <summary>dealer-id — the dealer id of the origin.</summary>
        [TikProperty("dealer-id", IsReadOnly = true)]
        public TikField<string?> DealerId { get; private set; }

        /// <summary>hold — whether the origin's routes are held.</summary>
        [TikProperty("hold", IsReadOnly = true)]
        public TikField<bool?> Hold { get; private set; }

        /// <summary>in-policy — the input policy of the origin.</summary>
        [TikProperty("in-policy", IsReadOnly = true)]
        public TikField<string?> InPolicy { get; private set; }

        /// <summary>instance-id — the instance id of the origin.</summary>
        [TikProperty("instance-id", IsReadOnly = true)]
        public TikField<long?> InstanceId { get; private set; }

        /// <summary>pid — the routing process the origin belongs to.</summary>
        [TikProperty("pid", IsReadOnly = true)]
        public TikField<string?> Pid { get; private set; }

        /// <summary>publisher-idx — the publisher index of the origin.</summary>
        [TikProperty("publisher-idx", IsReadOnly = true)]
        public TikField<long?> PublisherIdx { get; private set; }

        /// <summary>route-count — the route counts per routing table, comma-separated.</summary>
        [TikProperty("route-count", IsReadOnly = true)]
        public TikField<TikValueList<string>?> RouteCount { get; private set; }

        /// <summary>route-type — the internal route type number.</summary>
        [TikProperty("route-type", IsReadOnly = true)]
        public TikField<long?> RouteType { get; private set; }

        /// <summary>stopping — <c>true</c> while the origin stops.</summary>
        [TikProperty("stopping", IsReadOnly = true)]
        public TikField<bool?> Stopping { get; private set; }

        /// <summary>synthetic — <c>true</c> for a synthetic origin.</summary>
        [TikProperty("synthetic", IsReadOnly = true)]
        public TikField<bool?> Synthetic { get; private set; }

        /// <summary>terminal — <c>true</c> for a terminal origin.</summary>
        [TikProperty("terminal", IsReadOnly = true)]
        public TikField<bool?> Terminal { get; private set; }

        /// <summary>total-route-count — how many routes the origin has.</summary>
        [TikProperty("total-route-count", IsReadOnly = true)]
        public TikField<long?> TotalRouteCount { get; private set; }

        /// <summary>type — the origin's type.</summary>
        [TikProperty("type", IsReadOnly = true)]
        public TikField<string?> Type { get; private set; }

        /// <summary>update.in-policy — the input policy of the origin's updates.</summary>
        [TikProperty("update.in-policy", IsReadOnly = true)]
        public TikField<string?> UpdateInPolicy { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
