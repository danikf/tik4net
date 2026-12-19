namespace tik4net.Objects.Routing.Stats
{
    /// <summary>
    /// /routing/stats/memory — the routing processes' memory use, per allocator type (read-only, RouterOS 7).
    /// https://help.mikrotik.com/docs/display/ROS/Routing
    /// </summary>
    [TikEntity("/routing/stats/memory", SupportedOperations = TikEntityOperations.None, MinRouterOs = "7")]
    public class StatsMemory
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the allocator's name.</summary>
        [TikProperty("name", IsReadOnly = true)]
        public TikField<string?> Name { get; private set; }

        /// <summary>object-size — the average object size, in bytes.</summary>
        [TikProperty("object-size", IsReadOnly = true)]
        public TikField<string?> ObjectSize { get; private set; }

        /// <summary>objects — the objects allocated.</summary>
        [TikProperty("objects", IsReadOnly = true)]
        public TikField<long?> Objects { get; private set; }

        /// <summary>page-cell-count — the objects per page.</summary>
        [TikProperty("page-cell-count", IsReadOnly = true)]
        public TikField<long?> PageCellCount { get; private set; }

        /// <summary>page-slack — the bytes unused per page.</summary>
        [TikProperty("page-slack", IsReadOnly = true)]
        public TikField<string?> PageSlack { get; private set; }

        /// <summary>pages — the pages allocated.</summary>
        [TikProperty("pages", IsReadOnly = true)]
        public TikField<long?> Pages { get; private set; }

        /// <summary>procid — the routing process the memory belongs to.</summary>
        [TikProperty("procid", IsReadOnly = true)]
        public TikField<string?> Procid { get; private set; }

        /// <summary>unused — the bytes allocated but unused.</summary>
        [TikProperty("unused", IsReadOnly = true)]
        public TikField<long?> Unused { get; private set; }

        /// <summary>unused-objects — the objects allocated but unused.</summary>
        [TikProperty("unused-objects", IsReadOnly = true)]
        public TikField<long?> UnusedObjects { get; private set; }

        /// <summary>used — the bytes used.</summary>
        [TikProperty("used", IsReadOnly = true)]
        public TikField<long?> Used { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
