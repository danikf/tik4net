namespace tik4net.Objects.Routing.Bgp
{
    /// <summary>
    /// /routing/bgp/session — the BGP sessions a connection (<see cref="BgpConnection"/>) has established or is establishing:
    /// state, the remote side's id and capabilities, prefix counts and the uptime (RouterOS 7; read-only, with the
    /// <c>refresh</c>, <c>resend</c>, <c>clear</c> and <c>reset</c> verbs).
    /// https://help.mikrotik.com/docs/display/ROS/BGP
    /// </summary>
    [TikEntity("/routing/bgp/session", SupportedOperations = TikEntityOperations.None, MinRouterOs = "7")]
    public class BgpSession
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the session's name: the connection's name with a number.</summary>
        [TikProperty("name", IsReadOnly = true, WinboxLabel = "Name")]
        public TikField<string?> Name { get; private set; }

        /// <summary>cisco-vpls-nlri-len-fmt — the Cisco VPLS NLRI length format in use.</summary>
        [TikProperty("cisco-vpls-nlri-len-fmt", IsReadOnly = true)]
        public TikField<string?> CiscoVplsNlriLenFmt { get; private set; }

        /// <summary>ebgp — <c>true</c> for an external (eBGP) session; the router prints the flag only when it is set.</summary>
        [TikProperty("ebgp", IsReadOnly = true, IsPresenceFlag = true, WinboxLabel = "EBGP")]
        public TikField<bool?> Ebgp { get; private set; }

        /// <summary>established — <c>true</c> while the session is established.</summary>
        [TikProperty("established", IsReadOnly = true, WinboxLabel = "established")]
        public TikField<bool?> Established { get; private set; }

        /// <summary>hold-time — the negotiated hold time.</summary>
        [TikProperty("hold-time", IsReadOnly = true, WinboxLabel = "Hold Time")]
        public TikField<TikDuration?> HoldTime { get; private set; }

        /// <summary>ibgp — <c>true</c> for an internal (iBGP) session.</summary>
        [TikProperty("ibgp", IsReadOnly = true, WinboxLabel = "IBGP")]
        public TikField<bool?> Ibgp { get; private set; }

        /// <summary>input.add-path — the address families with ADD-PATH receive.</summary>
        [TikProperty("input.add-path", IsReadOnly = true, MinRouterOs = "7.22")]
        public TikField<string?> InputAddPath { get; private set; }

        /// <summary>input.affinity — the input affinity in effect.</summary>
        [TikProperty("input.affinity", IsReadOnly = true)]
        public TikField<string?> InputAffinity { get; private set; }

        /// <summary>input.allow-as — the allow-as count in effect.</summary>
        [TikProperty("input.allow-as", IsReadOnly = true)]
        public TikField<string?> InputAllowAs { get; private set; }

        /// <summary>input.as-override — the AS override in effect for input.</summary>
        [TikProperty("input.as-override", IsReadOnly = true)]
        public TikField<string?> InputAsOverride { get; private set; }

        /// <summary>input.filter — the input filter chain in effect.</summary>
        [TikProperty("input.filter", IsReadOnly = true)]
        public TikField<string?> InputFilter { get; private set; }

        /// <summary>input.ignore-as-path-len — <c>true</c> when the AS path length is ignored in best-path selection.</summary>
        [TikProperty("input.ignore-as-path-len", IsReadOnly = true)]
        public TikField<bool?> InputIgnoreAsPathLen { get; private set; }

        /// <summary>input.last-notification — the last NOTIFICATION message received.</summary>
        [TikProperty("input.last-notification", IsReadOnly = true)]
        public TikField<string?> InputLastNotification { get; private set; }

        /// <summary>input.limit-process-routes — the input route limit in effect.</summary>
        [TikProperty("input.limit-process-routes", IsReadOnly = true)]
        public TikField<string?> InputLimitProcessRoutes { get; private set; }

        /// <summary>input.procid — the id of the process handling the input.</summary>
        [TikProperty("input.procid", IsReadOnly = true)]
        public TikField<long?> InputProcid { get; private set; }

        /// <summary>instance — the BGP instance of the session.</summary>
        [TikProperty("instance", IsReadOnly = true, WinboxLabel = "Instance")]
        public TikField<string?> Instance { get; private set; }

        /// <summary>keepalive-time — the negotiated keepalive interval.</summary>
        [TikProperty("keepalive-time", IsReadOnly = true, WinboxLabel = "Keepalive Time")]
        public TikField<TikDuration?> KeepaliveTime { get; private set; }

        /// <summary>keepalive-timer — the time until the next keepalive.</summary>
        [TikProperty("keepalive-timer", IsReadOnly = true)]
        public TikField<string?> KeepaliveTimer { get; private set; }

        /// <summary>last-started — when the session was last established.</summary>
        [TikProperty("last-started", IsReadOnly = true)]
        public TikField<string?> LastStarted { get; private set; }

        /// <summary>last-stopped — when the session last went down.</summary>
        [TikProperty("last-stopped", IsReadOnly = true)]
        public TikField<string?> LastStopped { get; private set; }

        /// <summary>limit-exceeded — <c>true</c> when the peer sent more routes than the input limit allows.</summary>
        [TikProperty("limit-exceeded", IsReadOnly = true, WinboxLabel = "Limit Exceeded")]
        public TikField<bool?> LimitExceeded { get; private set; }

        /// <summary>local.address — the local side's address.</summary>
        [TikProperty("local.address", IsReadOnly = true)]
        public TikField<string?> LocalAddress { get; private set; }

        /// <summary>local.afi — the local side's address families negotiated.</summary>
        [TikProperty("local.afi", IsReadOnly = true)]
        public TikField<TikValueList<string>?> LocalAfi { get; private set; }

        /// <summary>local.as — the local side's AS number.</summary>
        [TikProperty("local.as", IsReadOnly = true)]
        public TikField<long?> LocalAs { get; private set; }

        /// <summary>local.bytes — the local side's bytes sent so far.</summary>
        [TikProperty("local.bytes", IsReadOnly = true)]
        public TikField<long?> LocalBytes { get; private set; }

        /// <summary>local.capabilities — the local side's BGP capabilities announced.</summary>
        [TikProperty("local.capabilities", IsReadOnly = true)]
        public TikField<TikValueList<string>?> LocalCapabilities { get; private set; }

        /// <summary>local.cluster-id — the local side's route-reflector cluster id.</summary>
        [TikProperty("local.cluster-id", IsReadOnly = true)]
        public TikField<string?> LocalClusterId { get; private set; }

        /// <summary>local.eor — the local side's address families for which End-of-RIB was sent.</summary>
        [TikProperty("local.eor", IsReadOnly = true)]
        public TikField<TikValueList<string>?> LocalEor { get; private set; }

        /// <summary>local.id — the local side's BGP router id.</summary>
        [TikProperty("local.id", IsReadOnly = true)]
        public TikField<string?> LocalId { get; private set; }

        /// <summary>local.messages — the local side's messages sent so far.</summary>
        [TikProperty("local.messages", IsReadOnly = true)]
        public TikField<long?> LocalMessages { get; private set; }

        /// <summary>local.port — the local side's TCP port.</summary>
        [TikProperty("local.port", IsReadOnly = true)]
        public TikField<int?> LocalPort { get; private set; }

        /// <summary>local.role — the local side's BGP role (RFC 9234).</summary>
        [TikProperty("local.role", IsReadOnly = true)]
        public TikField<string?> LocalRole { get; private set; }

        /// <summary>multihop — <c>true</c> for a multihop session.</summary>
        [TikProperty("multihop", IsReadOnly = true, WinboxLabel = "Multihop")]
        public TikField<bool?> Multihop { get; private set; }

        /// <summary>nexthop-choice — the next-hop choice in effect.</summary>
        [TikProperty("nexthop-choice", IsReadOnly = true, WinboxLabel = "Nexthop Choice")]
        public TikField<string?> NexthopChoice { get; private set; }

        /// <summary>output.add-path — the address families with ADD-PATH send.</summary>
        [TikProperty("output.add-path", IsReadOnly = true)]
        public TikField<string?> OutputAddPath { get; private set; }

        /// <summary>output.affinity — the output affinity in effect.</summary>
        [TikProperty("output.affinity", IsReadOnly = true)]
        public TikField<string?> OutputAffinity { get; private set; }

        /// <summary>output.default-originate — the default-originate mode in effect.</summary>
        [TikProperty("output.default-originate", IsReadOnly = true)]
        public TikField<string?> OutputDefaultOriginate { get; private set; }

        /// <summary>output.default-prepend — the default prepend count in effect.</summary>
        [TikProperty("output.default-prepend", IsReadOnly = true)]
        public TikField<string?> OutputDefaultPrepend { get; private set; }

        /// <summary>output.filter-chain — the output filter chain in effect.</summary>
        [TikProperty("output.filter-chain", IsReadOnly = true)]
        public TikField<string?> OutputFilterChain { get; private set; }

        /// <summary>output.filter-select — the output select chain in effect.</summary>
        [TikProperty("output.filter-select", IsReadOnly = true)]
        public TikField<string?> OutputFilterSelect { get; private set; }

        /// <summary>output.keep-sent-attributes — <c>true</c> when the sent attributes are kept.</summary>
        [TikProperty("output.keep-sent-attributes", IsReadOnly = true)]
        public TikField<bool?> OutputKeepSentAttributes { get; private set; }

        /// <summary>output.last-notification — the last NOTIFICATION message sent.</summary>
        [TikProperty("output.last-notification", IsReadOnly = true)]
        public TikField<string?> OutputLastNotification { get; private set; }

        /// <summary>output.network — the address list advertised.</summary>
        [TikProperty("output.network", IsReadOnly = true)]
        public TikField<string?> OutputNetwork { get; private set; }

        /// <summary>output.no-client-to-client-reflection — <c>true</c> when client-to-client reflection is off.</summary>
        [TikProperty("output.no-client-to-client-reflection", IsReadOnly = true)]
        public TikField<bool?> OutputNoClientToClientReflection { get; private set; }

        /// <summary>output.no-early-cut — <c>true</c> when early cut is off.</summary>
        [TikProperty("output.no-early-cut", IsReadOnly = true)]
        public TikField<bool?> OutputNoEarlyCut { get; private set; }

        /// <summary>output.procid — the id of the process handling the output.</summary>
        [TikProperty("output.procid", IsReadOnly = true)]
        public TikField<long?> OutputProcid { get; private set; }

        /// <summary>output.remove-private-as — <c>true</c> when private AS numbers are removed.</summary>
        [TikProperty("output.remove-private-as", IsReadOnly = true)]
        public TikField<bool?> OutputRemovePrivateAs { get; private set; }

        /// <summary>prefix-count — how many prefixes the peer advertised.</summary>
        [TikProperty("prefix-count", IsReadOnly = true, WinboxLabel = "Prefix Count")]
        public TikField<long?> PrefixCount { get; private set; }

        /// <summary>remote.address — the peer's address.</summary>
        [TikProperty("remote.address", IsReadOnly = true)]
        public TikField<string?> RemoteAddress { get; private set; }

        /// <summary>remote.afi — the peer's address families negotiated.</summary>
        [TikProperty("remote.afi", IsReadOnly = true)]
        public TikField<TikValueList<string>?> RemoteAfi { get; private set; }

        /// <summary>remote.as — the peer's AS number.</summary>
        [TikProperty("remote.as", IsReadOnly = true)]
        public TikField<long?> RemoteAs { get; private set; }

        /// <summary>remote.bytes — the peer's bytes sent so far.</summary>
        [TikProperty("remote.bytes", IsReadOnly = true)]
        public TikField<long?> RemoteBytes { get; private set; }

        /// <summary>remote.capabilities — the peer's BGP capabilities announced.</summary>
        [TikProperty("remote.capabilities", IsReadOnly = true)]
        public TikField<TikValueList<string>?> RemoteCapabilities { get; private set; }

        /// <summary>remote.eor — the peer's address families for which End-of-RIB was sent.</summary>
        [TikProperty("remote.eor", IsReadOnly = true)]
        public TikField<TikValueList<string>?> RemoteEor { get; private set; }

        /// <summary>remote.gr-afi — the peer's address families of graceful restart.</summary>
        [TikProperty("remote.gr-afi", IsReadOnly = true)]
        public TikField<TikValueList<string>?> RemoteGrAfi { get; private set; }

        /// <summary>remote.gr-afi-fwp — the peer's address families whose forwarding state was preserved over a graceful restart.</summary>
        [TikProperty("remote.gr-afi-fwp", IsReadOnly = true)]
        public TikField<TikValueList<string>?> RemoteGrAfiFwp { get; private set; }

        /// <summary>remote.gr-restart — the peer's graceful-restart flag.</summary>
        [TikProperty("remote.gr-restart", IsReadOnly = true)]
        public TikField<string?> RemoteGrRestart { get; private set; }

        /// <summary>remote.gr-time — the peer's graceful-restart time.</summary>
        [TikProperty("remote.gr-time", IsReadOnly = true)]
        public TikField<TikDuration?> RemoteGrTime { get; private set; }

        /// <summary>remote.hold-time — the peer's proposed hold time.</summary>
        [TikProperty("remote.hold-time", IsReadOnly = true)]
        public TikField<TikDuration?> RemoteHoldTime { get; private set; }

        /// <summary>remote.id — the peer's BGP router id.</summary>
        [TikProperty("remote.id", IsReadOnly = true)]
        public TikField<string?> RemoteId { get; private set; }

        /// <summary>remote.messages — the peer's messages sent so far.</summary>
        [TikProperty("remote.messages", IsReadOnly = true)]
        public TikField<long?> RemoteMessages { get; private set; }

        /// <summary>remote.port — the peer's TCP port.</summary>
        [TikProperty("remote.port", IsReadOnly = true)]
        public TikField<int?> RemotePort { get; private set; }

        /// <summary>remote.refused-cap-opt — the peer's capabilities refused.</summary>
        [TikProperty("remote.refused-cap-opt", IsReadOnly = true)]
        public TikField<TikValueList<string>?> RemoteRefusedCapOpt { get; private set; }

        /// <summary>remote.role — the peer's BGP role (RFC 9234).</summary>
        [TikProperty("remote.role", IsReadOnly = true)]
        public TikField<string?> RemoteRole { get; private set; }

        /// <summary>restart-timer — the time until the session restarts after a stop.</summary>
        [TikProperty("restart-timer", IsReadOnly = true)]
        public TikField<string?> RestartTimer { get; private set; }

        /// <summary>routing-table — the routing table received routes go into.</summary>
        [TikProperty("routing-table", IsReadOnly = true, WinboxLabel = "Routing Table")]
        public TikField<string?> RoutingTable { get; private set; }

        /// <summary>save-to — the file the session's traffic is saved to.</summary>
        [TikProperty("save-to", IsReadOnly = true, WinboxLabel = "Save To")]
        public TikField<string?> SaveTo { get; private set; }

        /// <summary>stopped — <c>true</c> when the session is stopped.</summary>
        [TikProperty("stopped", IsReadOnly = true, WinboxLabel = "Stopped")]
        public TikField<bool?> Stopped { get; private set; }

        /// <summary>uptime — how long the session has been established.</summary>
        [TikProperty("uptime", IsReadOnly = true, WinboxLabel = "Uptime")]
        public TikField<TikDuration?> Uptime { get; private set; }

        /// <summary>use-bfd — <c>true</c> when BFD watches the session.</summary>
        [TikProperty("use-bfd", IsReadOnly = true, WinboxLabel = "Use BFD")]
        public TikField<bool?> UseBfd { get; private set; }

        /// <summary>vrf — the VRF of the session.</summary>
        [TikProperty("vrf", IsReadOnly = true, WinboxLabel = "VRF")]
        public TikField<string?> Vrf { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
