namespace tik4net.Objects.Routing.Stats
{
    /// <summary>
    /// /routing/stats/process — the routing processes (BGP, OSPF, RIP, the FIB, …) with their CPU time and memory use
    /// (read-only, RouterOS 7).
    /// https://help.mikrotik.com/docs/display/ROS/Routing
    /// </summary>
    [TikEntity("/routing/stats/process", SupportedOperations = TikEntityOperations.None, MinRouterOs = "7")]
    public class StatsProcess
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>abandoned — <c>true</c> for a process that was abandoned.</summary>
        [TikProperty("abandoned", IsReadOnly = true)]
        public TikField<bool?> Abandoned { get; private set; }

        /// <summary>cur-busy — the time the process was busy in the last second.</summary>
        [TikProperty("cur-busy", IsReadOnly = true)]
        public TikField<TikDuration?> CurBusy { get; private set; }

        /// <summary>cur-calc — the time the process spent calculating in the last second.</summary>
        [TikProperty("cur-calc", IsReadOnly = true)]
        public TikField<TikDuration?> CurCalc { get; private set; }

        /// <summary>id — the process's id within the routing daemon.</summary>
        [TikProperty("id", IsReadOnly = true)]
        public TikField<string?> ProcessId { get; private set; }

        /// <summary>in-rpc-queue — the length of the process's incoming RPC queue.</summary>
        [TikProperty("in-rpc-queue", IsReadOnly = true)]
        public TikField<long?> InRpcQueue { get; private set; }

        /// <summary>kernel-time — the kernel CPU time the process used.</summary>
        [TikProperty("kernel-time", IsReadOnly = true)]
        public TikField<TikDuration?> KernelTime { get; private set; }

        /// <summary>max-busy — the longest busy period.</summary>
        [TikProperty("max-busy", IsReadOnly = true)]
        public TikField<TikDuration?> MaxBusy { get; private set; }

        /// <summary>max-calc — the longest calculation.</summary>
        [TikProperty("max-calc", IsReadOnly = true)]
        public TikField<TikDuration?> MaxCalc { get; private set; }

        /// <summary>out-rpc-queue — the length of the process's outgoing RPC queue.</summary>
        [TikProperty("out-rpc-queue", IsReadOnly = true)]
        public TikField<long?> OutRpcQueue { get; private set; }

        /// <summary>pid — the operating system's process id.</summary>
        [TikProperty("pid", IsReadOnly = true)]
        public TikField<long?> Pid { get; private set; }

        /// <summary>private-mem-blocks — the process's private memory, in bytes.</summary>
        [TikProperty("private-mem-blocks", IsReadOnly = true)]
        public TikField<long?> PrivateMemBlocks { get; private set; }

        /// <summary>process-time — the user CPU time the process used.</summary>
        [TikProperty("process-time", IsReadOnly = true)]
        public TikField<TikDuration?> ProcessTime { get; private set; }

        /// <summary>pss — the proportional set size, in bytes.</summary>
        [TikProperty("pss", IsReadOnly = true)]
        public TikField<long?> Pss { get; private set; }

        /// <summary>retired — <c>true</c> for a retired process.</summary>
        [TikProperty("retired", IsReadOnly = true)]
        public TikField<bool?> Retired { get; private set; }

        /// <summary>rpid — the parent process's id.</summary>
        [TikProperty("rpid", IsReadOnly = true)]
        public TikField<long?> Rpid { get; private set; }

        /// <summary>rss — the resident set size, in bytes.</summary>
        [TikProperty("rss", IsReadOnly = true)]
        public TikField<long?> Rss { get; private set; }

        /// <summary>shared-mem-blocks — the process's shared memory, in bytes.</summary>
        [TikProperty("shared-mem-blocks", IsReadOnly = true)]
        public TikField<long?> SharedMemBlocks { get; private set; }

        /// <summary>task-count — how many tasks run in the process.</summary>
        [TikProperty("task-count", IsReadOnly = true)]
        public TikField<long?> TaskCount { get; private set; }

        /// <summary>tasks — the tasks the process runs (<c>routing tables</c>, <c>fib</c>, <c>ospf</c>, …).</summary>
        [TikProperty("tasks", IsReadOnly = true)]
        public TikField<string?> Tasks { get; private set; }

        /// <summary>vms — the virtual memory size, in bytes.</summary>
        [TikProperty("vms", IsReadOnly = true)]
        public TikField<long?> Vms { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Tasks.Value;
    }
}
