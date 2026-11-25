using tik4net.Cli;

namespace tik4net
{
    /// <summary>
    /// A binary API connection (<see cref="TikConnectionType.Api"/> / <see cref="TikConnectionType.ApiSsl"/>)
    /// — everything that transport can do, in one type.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This and its siblings exist so that <b>what a transport can do is answered by the compiler</b>. The
    /// capability model is still there and still fail-closed, but a caller who names the transport when
    /// writing the code should not have to ask at runtime, or cast, or discover by exception. Return one of
    /// these from the transport's own factory (<c>setup.CreateApiConnection()</c>) and Safe Mode, tagging,
    /// TLS and the raw sentence dialect are simply members — IntelliSense lists them, and a transport that
    /// lacks one does not compile rather than throwing.
    /// </para>
    /// <para>
    /// <b>The type and <see cref="TikConnectionCapabilityExtensions.Supports"/> both answer what the transport
    /// implements, not what the router's version allows.</b> A version floor — Safe Mode over the API needs
    /// RouterOS 7.18+, REST needs 7.1+ — surfaces as an exception from the call itself. Use
    /// <c>Supports</c> when the transport comes from configuration and there is no static type to ask.
    /// </para>
    /// <para>
    /// <see cref="TikConnectionSetup.Create(TikConnectionType)"/> still returns a plain
    /// <see cref="ITikConnection"/>, and correctly so — when the transport comes from a config file there is
    /// no static type to hand back. Pattern-match to reach a facet there:
    /// <c>if (conn is ITikSafeModeConnection safe) …</c>.
    /// </para>
    /// <para>
    /// <b>Thread safety.</b> One open connection may be used from several threads, and commands
    /// genuinely overlap: the router echoes the <c>.tag</c> word back, and that is the only thing tying
    /// a reply to the caller that asked for it.
    /// <see cref="ITikTaggedConnection.SendTagWithSyncCommand"/> defaults to <c>true</c> since 4.0, so
    /// nothing has to be set up for it; turning it off opts into the untagged wire format, and concurrent
    /// <i>synchronous</i> commands then cross-deliver rows between callers rather than failing. Safe Mode
    /// is the exception on this transport — it is connection-wide router state, not a per-command option,
    /// so do not drive <see cref="ITikSafeModeConnection.SafeModeTake"/> from two threads. The rest of the
    /// contract — monitors, <c>Close</c> not waiting for a running command, and the router's shared
    /// throughput ceiling — is on <see cref="ITikConnection"/>.
    /// </para>
    /// </remarks>
    public interface ITikApiConnection : ITikConnection, ITikConnectionCapabilities,
        ITikRawSentenceConnection, ITikSafeModeConnection, ITikTaggedConnection, ITikTlsConnection
    {
    }

    /// <summary>
    /// A REST connection (<see cref="TikConnectionType.Rest"/> / <see cref="TikConnectionType.RestSsl"/>).
    /// </summary>
    /// <remarks>
    /// Deliberately the thinnest of these types, and the thinness is the information: REST is stateless, so
    /// there is no session to bind Safe Mode to, and it has a request shape rather than a command language,
    /// so neither raw level is offered. Those members are absent here rather than present and throwing.
    /// <para>
    /// <b>Thread safety.</b> Safe from several threads, and concurrent with nothing to set up: every
    /// command is its own HTTP request, so there is no channel to serialize and no correlation to get
    /// wrong. Up to eight requests are on the wire at once, and a ninth waits for a slot within its own timeout.
    /// The cap is there because RouterOS answers only the first of several requests queued on one HTTP
    /// connection; on .NET Framework the connection raises the per-host connection limit for the router's
    /// address above it when it opens, so a request is never pipelined onto a busy connection. The rest of the
    /// contract is on <see cref="ITikConnection"/>.
    /// </para>
    /// </remarks>
    public interface ITikRestConnection : ITikConnection, ITikConnectionCapabilities, ITikTlsConnection
    {
    }

    /// <summary>
    /// A RouterOS CLI connection over a terminal — Telnet, SSH, or the WinBox terminal
    /// (<see cref="TikConnectionType.Telnet"/>, <see cref="TikConnectionType.Ssh"/>,
    /// <see cref="TikConnectionType.WinboxCli"/>).
    /// </summary>
    /// <remarks>
    /// Carries what the other transports have no equivalent of: <see cref="ITikCliCompletion"/>, the router's own
    /// Tab-completion; <see cref="ITikCancellationModeConnection"/>, because a terminal is the only place where cancelling
    /// mid-command is a choice between waiting and losing the session; and the terminal's read settings —
    /// <see cref="ITikCliPagedReadConnection"/>, <see cref="ITikCliFieldSeparatorConnection"/> and
    /// <see cref="ITikCatalogCacheConnection"/>. <see cref="TikConnectionSetup"/> applies those when it creates the
    /// connection, and they are members here for a caller who changes one afterwards.
    /// <para>
    /// The SSH connection's key (<see cref="ITikSshKeyConnection"/>) is not on this type: it belongs to SSH alone and
    /// takes effect at <c>Open</c>, so set it with <see cref="TikConnectionSetup"/>.
    /// </para>
    /// <para>
    /// <b>Thread safety.</b> Safe from several threads, but commands queue rather than overlap: a
    /// terminal carries one conversation, so extra callers wait behind the one holding it. That is by design —
    /// a gate that failed to hold here would not raise an error, it would interleave two commands' bytes and
    /// hand each caller a plausible answer built from the other's. Open a second connection, or use a
    /// transport that multiplexes (the binary API, REST, native WinBox), when commands have to run at the same
    /// time.
    /// </para>
    /// <para>
    /// <b>A monitor is the one case worth planning around.</b> Its poll worker takes the same turn a
    /// command does, so nothing corrupts and CRUD from another thread still runs — it queues. What is not
    /// dependable is the other direction: the worker holds the terminal on its own cadence, so a change
    /// made over the <i>same</i> connection can fall between two polls and never be reported. Drive the
    /// change from a second connection when a monitor has to observe it, or use the binary API, where the
    /// tag makes the two independent. The rest of the contract is on <see cref="ITikConnection"/>.
    /// </para>
    /// </remarks>
    public interface ITikCliConnection : ITikConnection, ITikConnectionCapabilities,
        ITikRawSentenceConnection, ITikSafeModeConnection, ITikCancellationModeConnection, ITikCliCompletion,
        ITikCliPagedReadConnection, ITikCliFieldSeparatorConnection, ITikCatalogCacheConnection
    {
    }

    /// <summary>
    /// A RouterOS CLI connection carried over the MAC layer — MAC-Telnet or WinBox CLI over MAC
    /// (<see cref="TikConnectionType.MacTelnet"/>, <see cref="TikConnectionType.WinboxCliMac"/>).
    /// </summary>
    /// <remarks>
    /// Everything <see cref="ITikCliConnection"/> has, plus the router MAC — these reach a router with no IP
    /// route, or no IP address at all.
    /// <para>
    /// <b>Thread safety.</b> As <see cref="ITikCliConnection"/> — safe from several threads, commands
    /// queue.
    /// </para>
    /// </remarks>
    public interface ITikMacCliConnection : ITikCliConnection, ITikMacLayerConnection
    {
    }

    /// <summary>
    /// A structured WinBox M2 connection (<see cref="TikConnectionType.WinboxNative"/>).
    /// </summary>
    /// <remarks>
    /// No raw level: M2 addresses windows and fields numerically, so there is no command language for a
    /// caller to write. Safe Mode is here because the M2 session can hold it, on RouterOS 6 as on 7 (the WinBox
    /// Safe Mode button).
    /// <para>
    /// The native transport's own surface is on this interface: <see cref="UseGuiNames"/>,
    /// <see cref="CatalogHandlerCount"/>, and the name mappings <see cref="PathAlias"/>, <see cref="PathOverride"/> and
    /// <see cref="FieldOverride"/>. The mappings may be added at any time, before or after <c>Open</c>, but commands read
    /// them without a lock: add them before the connection is shared between threads.
    /// </para>
    /// <para>
    /// The catalog cache (<see cref="ITikCatalogCacheConnection"/>) and the legacy login
    /// (<see cref="ITikWinboxLegacyLoginConnection"/>) are members too; <see cref="TikConnectionSetup"/> applies both
    /// when it creates the connection, and both take effect at the next <c>Open</c>.
    /// </para>
    /// <para>
    /// <b>Thread safety.</b> Safe from several threads, and commands genuinely overlap once the
    /// connection is open: the M2 channel is multiplexed by request id, and a single reader loop hands each
    /// reply to the caller waiting for it, so a running monitor does not block CRUD on another thread. The
    /// concurrency is <i>between</i> independent operations, not within one: a read that needs reference
    /// resolution issues its follow-up <c>getall</c> calls in sequence. <c>Open</c> is the exception —
    /// authentication, the version probe and the <c>.jg</c> catalog load run lockstep before the reader loop
    /// starts, so open the connection from one thread and share it afterwards. The rest of the contract is on
    /// <see cref="ITikConnection"/>.
    /// </para>
    /// </remarks>
    public interface ITikWinboxNativeConnection : ITikConnection, ITikConnectionCapabilities,
        ITikSafeModeConnection, ITikCatalogCacheConnection, ITikWinboxLegacyLoginConnection
    {
        /// <summary>
        /// When <c>true</c>, paths and field names may also be given as the label the <b>WinBox GUI</b>
        /// shows (spaces or underscores, any case, abbreviation dots) — <c>"MAC Address"</c> resolves to
        /// <c>"mac-address"</c>. Default <c>false</c> (strict API names). Decoded output always comes back
        /// in canonical API names either way.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A name that resolves verbatim is never re-normalized, and <see cref="FieldOverride"/> / <see cref="PathOverride"/>
        /// still win, so this is a best-effort convenience layered under strict API-name resolution.
        /// </para>
        /// <para>
        /// It covers a read's filters as well as writes: <c>CreateCommandAndParameters("/IP/Firewall/Filter/print",
        /// "Chain", "forward")</c> filters on <c>chain</c>. A path given as WinBox menu labels is read exactly as its
        /// API path — <c>/Interfaces/Interface/print</c> answers like <c>/interface/print</c> — with or without the flag
        /// for a path already in menu-label form, and with it for one with spaces or underscores.
        /// </para>
        /// <para>
        /// <b>Switchable at any time</b>, including after <c>Open</c> and between commands — the path and field
        /// resolvers are built per operation and read this flag then, so it can be scoped to a single call:
        /// <code>
        /// conn.UseGuiNames = true;
        /// conn.CreateCommandAndParameters("/IP/Firewall/Filter/set", ".id", id, "Src. Address", "10.0.0.0/24")
        ///     .ExecuteNonQuery();
        /// conn.UseGuiNames = false;   // back to strict API-name resolution
        /// </code>
        /// What counts is the value at <b>execute</b> time, not when the command was created. Because this is
        /// mutable connection state, toggling it is not safe while the same connection is used from another
        /// thread — there, set it once before first use.
        /// </para>
        /// </remarks>
        bool UseGuiNames { get; set; }

        /// <summary>
        /// How many field maps this connection read from the router's live <c>.jg</c> catalog.
        /// </summary>
        /// <remarks>
        /// <para>Never zero on an open connection; <c>0</c> until <c>Open</c> completes. An open whose catalog cannot be
        /// read — no plugin list and none remembered for the router, no plugin that parses, or a session that stopped
        /// answering during the fetch — fails with a <see cref="TikConnectionLoginException"/> that names the reason,
        /// after trying again on a new session. Without the catalog the connection would run on the built-in seed table,
        /// where singleton windows, dynamic (counter) fields and streaming monitors are all unknown and read <i>wrong
        /// values</i> rather than fail: firewall <c>bytes</c>/<c>packets</c> would come back as 0.</para>
        /// <para>The figure counts every field map the catalog holds, windows and actions included, not one per M2
        /// handler; a healthy RouterOS 7 router reports well over a thousand. Use it to compare two connections of the
        /// SAME RouterOS build: a catalog change can move the absolute number without anything degrading. A plugin the
        /// router sent that did not parse is left out of it, and the wire trace (channel <c>wbx.catalog</c>) names it.</para>
        /// </remarks>
        int CatalogHandlerCount { get; }

        /// <summary>
        /// Maps an API path to the path of <b>labels shown in the WinBox GUI menu tree</b> — the window's
        /// breadcrumb plus its record label, lower-cased with spaces as dashes (e.g. <c>/ppp/secret</c> →
        /// <c>PPP ▸ PPP Secret</c> = <c>/ppp/ppp-secret</c>; <i>Secrets</i> is the tab the list is on, not a
        /// level of the path). The numeric handler behind that window is still read live from the router's
        /// version-matched <c>.jg</c> catalog, so this mapping keeps working across RouterOS upgrades. <b>Prefer
        /// this over <see cref="PathOverride"/></b>, which pins a handler number that may move.
        /// </summary>
        /// <remarks>Configure it before sharing the connection between threads: commands read the mapping without a lock.</remarks>
        /// <param name="apiPath">RouterOS API path, e.g. <c>/ppp/secret</c>.</param>
        /// <param name="winboxMenuPath">WinBox menu-label path, e.g. <c>/ppp/ppp-secret</c>.</param>
        void PathAlias(string apiPath, string winboxMenuPath);

        /// <summary>
        /// Adds a session override mapping an API path directly to a WinBox M2 handler array
        /// (e.g. <c>/ppp/secret</c> → <c>[20, 12]</c>). Highest priority — it wins over the catalog, over
        /// <see cref="PathAlias"/> and over subtype filtering, and is taken at face value. Use it only when the
        /// GUI label is not usable (no window in the menu tree, or a wrong/ambiguous label); the numbers are
        /// version-specific, so re-verify them after a RouterOS upgrade.
        /// </summary>
        /// <remarks>Configure it before sharing the connection between threads: commands read the mapping without a lock.</remarks>
        /// <param name="apiPath">RouterOS API path, e.g. <c>/tool/sniffer</c>.</param>
        /// <param name="handler">The M2 handler, e.g. <c>[27, 101]</c>.</param>
        void PathOverride(string apiPath, int[] handler);

        /// <summary>
        /// Adds a session field override <c>apiName → key</c> for the given API path. Takes priority over
        /// the <c>.jg</c> catalog and the normalizer when resolving fields on that path.
        /// </summary>
        /// <remarks>
        /// The case it is for: a write naming a field the catalog has no key for throws the binary API's
        /// <c>unknown parameter &lt;name&gt;</c> <see cref="TikCommandTrapException"/>, with a
        /// <see cref="Winbox.WinboxFieldResolutionException"/> as its <see cref="System.Exception.InnerException"/>. When the
        /// router does have the field, the override supplies the key.
        /// <para>Configure it before sharing the connection between threads: commands read the mapping without a lock.</para>
        /// </remarks>
        /// <param name="apiPath">API path, e.g. <c>/interface</c>.</param>
        /// <param name="apiName">RouterOS API field name, e.g. <c>mtu</c>.</param>
        /// <param name="key">M2 numeric field key.</param>
        void FieldOverride(string apiPath, string apiName, int key);
    }

    /// <summary>
    /// A structured WinBox M2 connection carried over the MAC layer
    /// (<see cref="TikConnectionType.WinboxNativeMac"/>).
    /// </summary>
    /// <remarks>
    /// <b>Thread safety.</b> Multiplexed exactly as <see cref="ITikWinboxNativeConnection"/>: commands from
    /// several threads overlap and each caller gets its own reply. The MAC carrier underneath is still one
    /// acknowledged byte stream, so a lost packet stalls whatever is queued behind it — concurrency hides the
    /// per-packet round trip here, it does not remove it. Prefer the TCP transport for high-rate concurrent work
    /// when an IP route exists.
    /// </remarks>
    public interface ITikWinboxNativeMacConnection : ITikWinboxNativeConnection, ITikMacLayerConnection
    {
    }
}
