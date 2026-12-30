using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Cli;
using tik4net.Connection;
using tik4net.Diagnostics;
using tik4net.Winbox;

namespace tik4net.WinboxNative
{
    /// <summary>
    /// MikroTik RouterOS WinBox <b>native-M2</b> connection (TCP port 8291).
    /// Performs reads as structured M2 <c>getall</c>/<c>get-one</c> calls (no terminal), translating
    /// numeric WinBox field keys back to RouterOS API field names so the existing O/R mapper works
    /// unchanged.
    /// <para><b>Experimental.</b> See the remarks for what that means and what to use instead in
    /// production.</para>
    /// </summary>
    /// <remarks>
    /// <para><b>Experimental — and for one specific reason.</b> M2 addresses everything by NUMBER, and the
    /// API name ↔ WinBox key mapping is reconstructed from the router's own <c>.jg</c> catalog rather than
    /// being a published contract, so translating RouterOS API syntax into it is not a straightforward one.
    /// It covers common tables, but an exotic table or verb may need a session mapping
    /// (<c>PathAlias</c>/<c>PathOverride</c>/<c>FieldOverride</c>), and mapping details may still change
    /// between releases.
    /// <b>For production work prefer <see cref="WinboxCli.WinboxCliConnection"/></b> — the stable, proven
    /// transport on the same encrypted WinBox channel (same port, same crypto), which drives the router's
    /// own CLI and so needs no name mapping at all. The two are interchangeable at the
    /// <see cref="ITikConnection"/> level, so moving between them is a one-line change to the
    /// <see cref="TikConnectionType"/>. The wiki page <i>WinBox-Native-connection</i> explains the mapping
    /// problem in full ("The mapping problem: API names ↔ WinBox keys").</para>
    /// <para>Full CRUD: <see cref="ITikConnection.CreateCommand()"/> + <c>ExecuteList</c>/<c>LoadAll</c>
    /// route reads through native M2 <c>getall</c>/<c>get-one</c>; <c>Save</c>/<c>Add</c>/<c>Delete</c>/<c>Move</c>
    /// route writes through native <c>set</c>/<c>add</c>/<c>remove</c>/<c>move</c>.</para>
    /// <para>Authentication and the encrypted channel are reused from the shared
    /// <see cref="WinboxM2Session"/> (EC-SRP5 / legacy-MD5, AES-128-CBC). Field keys/types are loaded at
    /// connect time from the <c>.jg</c> catalog the router itself advertises (cached under
    /// <see cref="CatalogCachePath"/>); the apiName↔label mapping is a stable normalizer plus
    /// session overrides.</para>
    /// <para>Streaming monitors are supported via <c>ExecuteWithCallbackAsync</c>/<c>LoadWithCallbackAsync</c> (capability
    /// <see cref="TikConnectionCapability.Listen"/>): <c>.jg</c> <c>type:'query'</c> windows such as
    /// <c>/tool/torch</c>/<c>/tool/profile</c> are polled start→poll→cancel on a background worker.</para>
    /// <para><see cref="ITikConnection.ConnectTimeout"/> bounds the connect handshake and then the
    /// authentication exchange, but not the <c>.jg</c> catalog load that follows them.</para>
    /// <para><b>Thread safety.</b> One open connection may be used from several threads, and commands
    /// genuinely overlap: the M2 channel is multiplexed — every request carries an id the router echoes
    /// back, and a single reader loop hands each reply to the caller waiting for it, so a running monitor
    /// does not block CRUD on another thread. The concurrency is <i>between</i> independent operations,
    /// not within one: a read that needs reference resolution still issues its follow-up <c>getall</c>
    /// calls in sequence, because each depends on the previous reply. <c>Open</c> is the exception —
    /// authentication, the version probe and the <c>.jg</c> catalog load run lockstep on the raw channel
    /// before the reader loop starts, so open the connection from one thread and share it afterwards. The
    /// rest of the contract — <c>Close</c> not waiting for a running command, Safe Mode as connection-wide
    /// state, and the router's shared throughput ceiling — is on <see cref="ITikConnection"/>.</para>
    /// </remarks>
    internal class WinboxNativeConnection : TikCommandConnectionBase, ITikWinboxNativeConnection,
        ITikMonitorTransport, IPollingMonitorHost, ITikMenuSchemaConnection, ITikCatalogCacheConnection,
        ITikRomonConnection, IWinboxNativeHost, ITikWinboxLegacyLoginConnection, ITikFileTransferConnection
    {
        // Only constructible via TikConnectionSetup/ConnectionFactory (same assembly); the MAC-layer
        // subclass constructor is internal too and calls this one.
        internal WinboxNativeConnection() : this(TikConnectionType.WinboxNative) { }

        /// <param name="connectionType">WinBox native, or its MAC-layer sibling.</param>
        private protected WinboxNativeConnection(TikConnectionType connectionType) : base(connectionType)
        {
            _monitor = new WinboxNativeMonitor(this);
            _writer = new WinboxNativeWriter(this);
        }

        // The monitors (WinboxNativeMonitor); the connection stays the polling engine's host.
        private readonly WinboxNativeMonitor _monitor;

        // The writes and the field encoding (WinboxNativeWriter).
        private readonly WinboxNativeWriter _writer;

        // ── What the collaborators reach the connection through (IWinboxNativeHost) ──

        WinboxNativeM2Operations IWinboxNativeHost.Ops => Ops;
        WinboxRecordCodec IWinboxNativeHost.Codec => Codec;
        WinboxReferenceTables IWinboxNativeHost.References => References;
        WinboxJgCatalog IWinboxNativeHost.Catalog => _catalog;
        WinboxHandlerMap IWinboxNativeHost.HandlerMap => _handlerMap;
        IReadOnlyDictionary<string, string>? IWinboxNativeHost.LabelHints => _labelHints.Value;
        bool IWinboxNativeHost.UseGuiNames => _useGuiNames;
        bool IWinboxNativeHost.IsOpened => IsOpened;
        int IWinboxNativeHost.ReceiveTimeoutMs => ReceiveTimeoutMs;
        Version? IWinboxNativeHost.RouterVersion => _routerVersion;
        void IWinboxNativeHost.EnsureNativeOpen() => EnsureNativeOpen();
        TikCommandDescriptor IWinboxNativeHost.Canonical(TikCommandDescriptor descriptor) => Canonical(descriptor);
        ITikCommand IWinboxNativeHost.CommandFor(string commandText) => CommandFor(commandText);
        ITikCommand IWinboxNativeHost.CommandFor(TikCommandDescriptor descriptor) => CommandFor(descriptor);
        TikCommandException IWinboxNativeHost.TranslateM2Error(WinboxM2OperationException ex, string commandText)
            => TranslateM2Error(ex, commandText);
        WinboxFieldResolver IWinboxNativeHost.MakeResolver(string apiPath, WinboxHandler handler, string? actionLabel, string? windowPath)
            => MakeResolver(apiPath, handler, actionLabel, windowPath);
        TikCommandException IWinboxNativeHost.TrapFor(string commandText, string message, Exception? innerException)
            => TrapFor(CommandFor(commandText), message, innerException);
        TikCommandException IWinboxNativeHost.TrapFor(TikCommandDescriptor descriptor, string message)
            => TrapFor(CommandFor(descriptor), message);
        Task<List<byte[]>> IWinboxNativeHost.EncodeNameValueFieldsAsync(WinboxHandler handler, TikCommandDescriptor descriptor,
            WinboxFieldResolver resolver, bool skipId, CancellationToken cancellationToken, bool allowReadOnly,
            bool includeFilters, bool skipSnapshotModifier)
            => _writer.EncodeNameValueFieldsAsync(handler, descriptor, resolver, skipId, cancellationToken, allowReadOnly,
                includeFilters, skipSnapshotModifier);
        void IWinboxNativeHost.TakeLabelHints(TikCommandDescriptor descriptor) => TakeLabelHints(descriptor);
        (WinboxHandler handler, WinboxFieldResolver resolver) IWinboxNativeHost.ResolveHandlerAndFields(string apiPath)
            => ResolveHandlerAndFields(apiPath);
        bool IWinboxNativeHost.IsSingletonWindow(string apiPath, WinboxHandler handler) => IsSingletonWindow(apiPath, handler);
        Task<IList<TikRecordSentence>> IWinboxNativeHost.RunActionWindowAsync(string apiPath, WinboxHandler handler,
            TikCommandDescriptor descriptor, CancellationToken cancellationToken)
            => RunActionWindowAsync(apiPath, handler, descriptor, cancellationToken);
        Task<IReadOnlyList<int>?> IWinboxNativeHost.ResolveRecordTargetsAsync(string apiPath, WinboxHandler handler,
            WinboxFieldResolver resolver, WinboxFieldResolver selectorFields, TikCommandDescriptor descriptor,
            CancellationToken cancellationToken)
            => ResolveRecordTargetsAsync(apiPath, handler, resolver, selectorFields, descriptor, cancellationToken);
        Task IWinboxNativeHost.DispatchActionVerbAsync(string verb, string apiPath, WinboxHandler handler,
            WinboxFieldResolver resolver, TikCommandDescriptor descriptor, CancellationToken cancellationToken)
            => DispatchActionVerbAsync(verb, apiPath, handler, resolver, descriptor, cancellationToken);

        async Task<byte[]> ITikFileTransferConnection.DownloadFileAsync(string name, CancellationToken cancellationToken)
        {
            EnsureNativeOpen();
            try { return await WinboxMproxyClient.DownloadAsync(Ops, name, cancellationToken).ConfigureAwait(false); }
            catch (WinboxM2OperationException ex) when (ex.ErrorText == WinboxMproxyClient.NoSuchFileText)
            {
                throw new TikNoSuchItemException(CommandFor("/file/read"),
                    new TikTrapSentenceResult("no such file: '" + name + "' (" + ex.ErrorText + ")"));
            }
            catch (WinboxM2OperationException ex) { throw TranslateM2Error(ex, "/file/read"); }
        }

        async Task ITikFileTransferConnection.UploadFileAsync(string name, byte[] content, CancellationToken cancellationToken)
        {
            EnsureNativeOpen();
            try { await WinboxMproxyClient.UploadAsync(Ops, name, content, cancellationToken).ConfigureAwait(false); }
            catch (WinboxM2OperationException ex) { throw TranslateM2Error(ex, "/file/add"); }
        }

        /// <summary>Default WinBox TCP port.</summary>
        public const int DefaultPort = 8291;

        /// <summary>
        /// Directory under which the router's <c>.jg</c> menu catalogs are cached, as
        /// <c>&lt;CatalogCachePath&gt;/plugins/&lt;unique&gt;.jg</c>.
        /// Defaults to <see cref="TikConnectionSetup.DefaultCatalogCachePath"/>; <c>null</c> or empty keeps nothing on
        /// disk. Set before opening to change (<see cref="TikConnectionSetup.CatalogCachePath"/> sets it).
        /// Supports environment variables (<c>%APPDATA%</c>, <c>$HOME</c>, …) and relative paths
        /// (resolved against <see cref="Environment.CurrentDirectory"/> at open time).
        /// </summary>
        /// <remarks>
        /// Which plugins a router serves is resolved from the router itself on every open (a ~2 KB list), so
        /// routers on the same RouterOS version but with different packages installed are handled correctly.
        /// Only the plugin bodies are cached, under the version-stamped name the router reports for each —
        /// so the cache is shared across routers that serve the same file, and a RouterOS upgrade simply
        /// resolves new names rather than needing the cache invalidated. Deleting the directory is safe.
        /// </remarks>
        public string? CatalogCachePath { get; set; } = TikConnectionSetup.DefaultCatalogCachePath;

        /// <inheritdoc/>
        /// <remarks>Firewall counters would read 0 on the seed table because the getall stats bit is never set; a 7.23.2
        /// CHR reports well over a thousand field maps.</remarks>
        public int CatalogHandlerCount => _catalog.HandlerCount;

        private readonly WinboxHandlerMap _handlerMap = new WinboxHandlerMap();
        // apiPath → (apiName → key) session field overrides
        private readonly Dictionary<string, Dictionary<string, int>> _fieldOverrides =
            new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);

        // _session, _ops, _codec, _references are assigned in Open (not the constructor), so null before the first
        // open. Ops / Codec / References report a use before it as the connection not being open, not as an NRE.
        private IWinboxM2Channel? _session;
        private WinboxM2Multiplexer? _mux;   // null until open starts the reader loop (every carrier runs one, MAC included)
        private WinboxNativeM2Operations? _ops;
        private WinboxRecordCodec? _codec;   // M2 record → API field decoder (see WinboxRecordCodec)
        private WinboxNativeM2Operations Ops => _ops ?? throw NotOpen();
        private WinboxRecordCodec Codec => _codec ?? throw NotOpen();
        // The WinBox labels of the command being run (its TikTransportHints, set by the O/R mapper).
        // Set at each command entry — an async method, so the value never outlives the command — and handed to
        // every resolver the command builds.
        private readonly AsyncLocal<IReadOnlyDictionary<string, string>?> _labelHints = new AsyncLocal<IReadOnlyDictionary<string, string>?>();

        private void TakeLabelHints(TikCommandDescriptor descriptor)
            => _labelHints.Value = descriptor.Hints.WinboxLabels;

        /// <summary>
        /// A menu-label path becomes the API path it stands for (<c>/Interfaces/Interface/print</c> →
        /// <c>/interface/print</c>), and with <see cref="UseGuiNames"/> a filter on a WinBox caption becomes a
        /// filter on the API field it labels (<c>Chain</c> → <c>chain</c>).
        /// </summary>
        /// <remarks>
        /// Both happen once, before the filter check and the transport see the command. The handler resolves either
        /// spelling of the path, but everything keyed by API path does not: read under the menu-label path,
        /// <c>/interface</c>'s field aliases were skipped and <c>type</c> came back as the numeric type id. And the
        /// filter check compares a filter with the field names the router reports, which a caption is not.
        /// </remarks>
        internal override TikCommandDescriptor Canonical(TikCommandDescriptor descriptor)
        {
            if (descriptor.IsRaw)
                return descriptor;

            // An action window is addressed by the whole path (/tool/wol); everything else by the parent of its verb.
            string text = descriptor.CommandText;
            bool whole = _handlerMap.Resolve(text) != null;
            if (!whole && TikPath.Segments(text).Length < 2)
                return descriptor;   // a single segment: no menu to canonicalise beneath the verb
            string path = whole ? text : TikPath.Parent(text);
            string? apiPath = _handlerMap.CanonicalApiPath(path);
            string commandText = apiPath == null ? text : whole ? apiPath : apiPath + "/" + TikPath.Verb(text);

            IList<ITikCommandParameter> parameters = descriptor.Parameters;
            if (_useGuiNames && parameters.Any(p => p.ParameterFormat == TikCommandParameterFormat.Filter))
            {
                string resolvePath = apiPath ?? path;
                if (_handlerMap.Resolve(resolvePath) is WinboxHandler handler)
                {
                    var resolver = MakeResolver(resolvePath, handler);
                    parameters = parameters.Select(p => p.ParameterFormat == TikCommandParameterFormat.Filter
                        ? FilterOnApiName(p, resolver) : p).ToList();
                }
            }

            return ReferenceEquals(commandText, text) && ReferenceEquals(parameters, descriptor.Parameters)
                ? descriptor
                : descriptor.With(commandText: commandText, parameters: parameters);
        }

        // The filter with its caption replaced by the API name; an operator prefix ('?', '-', '<', '>', '=') stays.
        private static ITikCommandParameter FilterOnApiName(ITikCommandParameter filter, WinboxFieldResolver resolver)
        {
            string name = filter.Name;
            int start = 0;
            while (start < name.Length && "?-<>=".IndexOf(name[start]) >= 0)
                start++;
            string? apiName = resolver.GuiCaptionToApiName(name.Substring(start));
            return apiName == null
                ? filter
                : new TikCommandParameter(name.Substring(0, start) + apiName, filter.Value, filter.ParameterFormat);
        }
        private WinboxReferenceTables? _references;   // name ↔ id of the referenced tables (see WinboxReferenceTables)
        private WinboxReferenceTables References => _references ?? throw NotOpen();
        // Replaced at open time by the process-shared catalog for this router's plugin set
        // (see WinboxJgCatalog.Load); the empty default keeps pre-open access harmless.
        private WinboxJgCatalog _catalog = new WinboxJgCatalog();
        private Version? _routerVersion;

        // What Open was given, kept so a session the router dropped can be rebuilt without the caller
        // (see ReopenAsync). The password lives no longer than the connection does and no more exposed
        // than the MAC-Telnet transport's, which captures the same four values in its reopen closure.
        private string? _host, _user, _password;   // set by Open, read again by a reopen
        private int _port;

        // Guards the rebuild, and tells a caller that arrives with a stale session from one that has to do
        // the rebuilding: _sessionGeneration advances once per successful reopen, so two commands failing on
        // the same dead session produce one reopen and not two.
        private readonly SemaphoreSlim _reopenLock = new SemaphoreSlim(1, 1);
        private int _sessionGeneration;

        // ── Session configuration (set before/after open) ──────────────────────

        /// <inheritdoc/>
        public void FieldOverride(string apiPath, string apiName, int key)
        {
            string norm = TikPath.Normalize(apiPath);
            if (!_fieldOverrides.TryGetValue(norm, out var map))
            {
                map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                _fieldOverrides[norm] = map;
            }
            map[apiName] = key;
        }

        /// <inheritdoc/>
        public void PathAlias(string apiPath, string winboxMenuPath)
        {
            _handlerMap.AddAlias(apiPath, winboxMenuPath);
        }

        /// <inheritdoc/>
        public void PathOverride(string apiPath, int[] handler)
        {
            _handlerMap.AddOverride(apiPath, handler);   // the caller's path becomes a WinboxHandler here
        }

        private bool _useGuiNames;

        /// <inheritdoc/>
        public bool UseGuiNames
        {
            get => _useGuiNames;
            set { _useGuiNames = value; _handlerMap.UseGuiNames = value; }
        }

        // ── Open / Close ───────────────────────────────────────────────────────

        /// <summary>
        /// Creates the (not-yet-opened) carrier this connection rides on. The base uses the TCP
        /// WinBox session (port 8291); <see cref="WinboxNativeMac.WinboxNativeMacConnection"/> overrides it
        /// to ride the MAC-layer channel (UDP 20561).
        /// </summary>
        private protected virtual IWinboxM2Channel CreateCarrier() => new WinboxM2Session { AllowLegacyLogin = AllowLegacyWinboxLogin };

        /// <inheritdoc/>
        /// <remarks>The TCP carrier only, here and through a RoMON agent (where it is the agent's login).
        /// <see cref="WinboxNativeMac.WinboxNativeMacConnection"/> has no legacy login and ignores it.</remarks>
        public bool AllowLegacyWinboxLogin { get; set; }

        /// <summary>
        /// The router's MAC on a MAC-layer carrier, which names a RoMON agent opened by MAC alone; <c>null</c> on TCP.
        /// </summary>
        private protected virtual string? CarrierRouterMac => null;

        // Through a RoMON agent the carrier goes to the agent, and the relay channel routes every message on to the
        // target (Docs/findings-romon.md §5).
        private IWinboxM2Channel CreateChannel()
            => RomonTarget == null ? CreateCarrier() : new WinboxRomonChannel(CreateCarrier(), RomonTarget, CarrierRouterMac);

        /// <summary>
        /// When set before <c>Open</c>, the host, user and password given to <c>Open</c> are the AGENT's, and the
        /// connection continues to this target over the WinBox RoMON relay. Set by
        /// <see cref="TikConnectionSetup.ApplyTo"/> through <see cref="ITikRomonConnection"/>.
        /// </summary>
        internal RomonRelayTarget? RomonTarget { get; set; }

        /// <summary>Set once the relay has reached the target; <c>null</c> on a direct connection.</summary>
        internal TikRomonConnectionInfo? RomonConnectionInfo { get; private set; }

        RomonRelayTarget? ITikRomonConnection.RomonTarget { get => RomonTarget; set => RomonTarget = value; }

        TikConnectionType ITikRomonConnection.RomonAgentConnectionType => ConnectionType!.Value;

        TikRomonConnectionInfo? ITikRomonConnection.RomonConnectionInfo => RomonConnectionInfo;

        /// <inheritdoc/>
        protected override void OpenInternal(string host, int port, string user, string password)
            => OpenWith(host, port, user, password, CancellationToken.None);

        private void OpenWith(string host, int port, string user, string password, CancellationToken ct)
        {
            _host = host;
            _port = port;
            _user = user;
            _password = password;
            OpenChannel(ct);
        }

        // The open proper, split out so the reopen path (see ReopenAsync) can repeat it verbatim rather
        // than keeping a second, drifting copy of the login sequence.
        //
        // Everything in an attempt is synchronous down to the socket, and a step of it can wait seconds: a RoMON agent
        // holding its WinBox sessions refuses until it reaps them. A cancel disposes the attempt's channel under it,
        // which ends whichever wait it is in, and the failure that follows is reported as the cancel; the pause between
        // attempts watches the token too. The WinBox CLI open does the same (WinboxCliClient.LoginAsync).
        private void OpenChannel(CancellationToken ct = default)
        {
            string host = _host ?? throw NotOpen(), user = _user ?? throw NotOpen(), password = _password ?? throw NotOpen();
            int port = _port;
            // A refused handshake leaves the channel unusable, and so does a catalog fetch that stopped (the channel
            // never answers again), so every retry builds a fresh one rather than reopening this one — see TikOpenRetry
            // for why a WinBox open is retried at all. Whatever fails, the attempt's channel is disposed: the caller of
            // a failed open gets no connection to dispose it through.
            TikOpenRetry.Run(() =>
            {
                RomonConnectionInfo = null;
                ct.ThrowIfCancellationRequested();
                IWinboxM2Channel session = CreateChannel();
                bool loggedIn = false;
                try
                {
                    using (ct.CanBeCanceled ? ct.Register(session.Dispose) : default(CancellationTokenRegistration))
                    {
                        session.Open(host, port, user, password, ConnectTimeoutMs, ReceiveTimeoutMs, SendTimeoutMs);
                        loggedIn = true;
                        InitAfterAuth(session, RouterKeyAfterAuth(session, host, user));
                    }
                    ct.ThrowIfCancellationRequested();   // a cancel that landed as the open finished: its channel is gone
                }
                catch (Exception ex) when (ct.IsCancellationRequested && !(ex is OperationCanceledException))
                {
                    session.Dispose();
                    throw new OperationCanceledException("The open was cancelled.", ex, ct);
                }
                catch (Exception ex) when (TikOpenGuard.PassesThrough(ex))
                {
                    session.Dispose();
                    throw;
                }
                catch (Exception ex)
                {
                    session.Dispose();
                    // The type is the open's contract either way; the message says whether the login was the part that failed.
                    throw loggedIn ? TikConnectionLoginException.AfterLogin(ex) : new TikConnectionLoginException(ex);
                }
            }, TikOpenRetry.IsTransientNativeOpenFailure, ct);
        }

        // Who the authenticated session reached, as the key its remembered plugin list is kept under. Through a RoMON
        // agent that is the TARGET: keyed by the agent's host, the list would answer for every router behind that agent.
        private string RouterKeyAfterAuth(IWinboxM2Channel session, string host, string user)
        {
            if (!(session is WinboxRomonChannel relay))
                return host;
            RomonConnectionInfo = TikRomonConnectionInfo.Relayed(RomonTarget!, host, ConnectionType!.Value, user,
                relay.AgentRomonId!, TikRomonRelay.Winbox);
            return "romon-" + RomonTarget!.RomonId + "-via-" + host;
        }

        /// <inheritdoc/>
        protected override Task OpenInternalAsync(string host, int port, string user, string password,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // A Task.Run façade, and knowingly so — the one place on this transport that still is, now that
            // the command surface awaits for real. Opening means a blocking connect followed by the
            // EC-SRP5 handshake and the .jg catalog fetch, none of which has an awaitable form:
            // IWinboxM2Channel.Open is synchronous down through WinboxTcpTransport and the crypto, and that
            // is reverse-engineered code with no deterministic coverage. So this holds a thread-pool thread
            // for the duration of the open, which the async design says not to do; it is called out here rather
            // than left to be discovered. It does at least keep its promise to the CALLER — control returns
            // immediately — unlike a hook that would claim async and then block the caller. The token is honoured
            // all the same: a cancel closes the channel under the blocking open (OpenChannel).
            //
            // It stays. AsyncCommands is a claim about COMMANDS, and an open is once per
            // connection; buying it back means an awaitable form of the EC-SRP5 handshake, i.e. rewriting
            // the one part of this transport that has no deterministic coverage, for a thread held once.
            // MAC-Telnet and WinBox CLI open the same way and for the same reason; the capability's own
            // documentation says opening is excluded rather than leaving each site to explain itself.
            return Task.Run(() => OpenWith(host, port, user, password, cancellationToken), cancellationToken);
        }

        private void InitAfterAuth(IWinboxM2Channel session, string routerKey)
        {
            _session = session;
            // ReceiveTimeout, not ConnectTimeout: this bounds each M2 operation, not the connect phase.
            // (It was ConnectTimeout while per-read socket deadlines made the distinction
            // moot; with per-request deadlines in the multiplexer it is now the value that actually fires.)
            _ops = new WinboxNativeM2Operations(session, () => ReceiveTimeoutMs);
            // Participate in the shared row-level diagnostics: render each raw M2 request/reply to the
            // OnWriteRow/OnReadRow events (gated so the describe is only built when something listens).
            _ops.OnRequest = msg => { if (RowTracingEnabled) FireWriteRow(M2Message.Describe(msg)); };
            _ops.OnResponse = msg => { if (RowTracingEnabled) FireReadRow(M2Message.Describe(msg)); };
            // A RoMON relay whose link ended takes nothing more, so the connection closes as the CLI transports do.
            _ops.OnRelayEnded = Close;
            // Through _ops, not the raw channel: the catalog's mproxy transfer must share the same
            // request-id correlation as every other operation, or a stray frame during it desyncs the
            // channel for the rest of the connection (worst on MAC, which has no stale drain).
            // A fresh, empty catalog first: on a reopen the previous router's would otherwise survive a failed load
            // and answer for this one.
            _catalog = new WinboxJgCatalog();
            // Not best-effort: without the catalog singleton windows, counter fields and monitors read wrong values
            // rather than fail, so a catalog that cannot be had fails the open (WinboxCatalogUnavailableException,
            // which OpenChannel retries on a new session), and so does anything else that goes wrong reading it.
            _catalog = WinboxJgCatalog.Load(_ops, TikCacheFileSystem.ResolveDirectory(CatalogCachePath), routerKey);
            // Feed the .jg-derived apiPath→handler map into the handler resolver (after session overrides,
            // before the shipped override tail).
            _handlerMap.SetDerivedPaths(_catalog.GetDerivedPaths());
            _handlerMap.SetSubtypeFilters(_catalog.GetSubtypeFilters());
            // Best-effort like the catalog: without it a renamed field is reported under both its names.
            _routerVersion = null;
            try { _routerVersion = ParseRouterVersion(_ops.GetRouterVersion()); }
            catch (Exception ex) when (ex is TikConnectionException || ex is WinboxM2OperationException)
            {
                TikWireTrace.Emit("wbx.catalog", TikWireDir.Note, "router version not read: " + ex.Message);
            }
            _references = new WinboxReferenceTables(_ops, _catalog);
            _codec = new WinboxRecordCodec(_ops, _catalog, _references);
            StartMultiplexer(session);
            SetOpened();
        }

        /// <summary>
        /// Hands the channel's read side to a <see cref="WinboxM2Multiplexer"/> so M2 operations dispatch by
        /// request id instead of serializing on <c>CommandLock</c>.
        /// </summary>
        /// <remarks>
        /// Deliberately the <b>last</b> step of <see cref="InitAfterAuth"/>: authentication, the router
        /// version probe and the <c>.jg</c> catalog fetch all read the channel directly and would race the
        /// reader loop. Those run once, so leaving them on the open-phase round trip costs nothing (design §4.2).
        /// <para>Every channel runs a reader loop (<see cref="IWinboxM2Channel.ReceiveNextFrame"/>), so every command
        /// after the open is multiplexed; there is no lockstep path after it.</para>
        /// </remarks>
        private void StartMultiplexer(IWinboxM2Channel session)
        {
            // Discard anything the open phase left buffered BEFORE the reader loop starts.
            // A leftover frame is not merely noise here: the multiplexer restarts request ids from 1, so a
            // stale frame carrying, say, id 3 could be delivered to a *new* request that later gets id 3 —
            // turning a "reply shifted by one" desync into a silent wrong reply. Draining is safe at
            // this exact point because every init exchange has already completed.
            Ops.DrainBufferedFrames();

            _mux = new WinboxM2Multiplexer(session);
            Ops.UseMultiplexer(_mux);
        }

        /// <inheritdoc/>
        protected override void CloseInternal()
        {
            // Mark closed BEFORE tearing anything down. A running monitor decides whether an exception is a
            // real error or a clean shutdown by asking PollingMonitorEngine.Stopping → !IsOpen, and the
            // multiplexer fails pending requests the instant it is disposed. Faulting first would leave a
            // window where the monitor thread sees the failure while the connection still looks open and
            // reports it as an error.
            SetClosed();
            // A session that ends in Safe Mode is rolled back by the router: nothing is held any more.
            SafeModeHeld = false;
            _safeModeId = 0;

            // Then the multiplexer: it fails every outstanding request with a clear reason instead of letting
            // callers block until their deadline on a socket that is about to vanish. Disposing the channel
            // is what unblocks the reader thread out of its indefinite read.
            _mux?.Dispose();
            _mux = null;
            _session?.Dispose();
            _session = null;
            // _ops, _codec and _references are deliberately left in place. Close does not wait for a running command,
            // and one that is past its first round trip dereferences them next: nulled, it failed with a
            // NullReferenceException instead of the ClosedWhileRunning below. Left alone, the next round trip reaches
            // the disposed multiplexer and fails the way every other closed command does. The next open replaces them.
        }

        /// <summary>
        /// Runs one native command and reports a <see cref="TikConnectionBase.Close"/> on another thread as
        /// <see cref="TikCommandConnectionBase.ClosedWhileRunning"/>, as the CLI and REST transports do.
        /// </summary>
        /// <remarks>
        /// <see cref="TikConnectionBase.Close"/> marks the connection closed first and then disposes the multiplexer, which fails every
        /// pending request with <see cref="ObjectDisposedException"/>. That is outside the tik4net hierarchy and reads like a
        /// bug in the library rather than the race the caller started, so a failure seen once the connection is closed is
        /// translated. A <see cref="TikConnectionException"/> already says what happened and passes through.
        /// </remarks>
        private async Task<T> GuardClosedAsync<T>(Func<Task<T>> command)
        {
            try
            {
                return await command().ConfigureAwait(false);
            }
            catch (Exception ex) when (!IsOpened && !(ex is TikConnectionException))
            {
                throw ClosedWhileRunning(ex);
            }
        }

        /// <summary>The synchronous <see cref="GuardClosedAsync{T}"/>, for the Safe Mode round trips.</summary>
        private void GuardClosed(Action command)
        {
            try
            {
                command();
            }
            catch (Exception ex) when (!IsOpened && !(ex is TikConnectionException))
            {
                throw ClosedWhileRunning(ex);
            }
            // A round trip that completed after Close() marked the connection closed: the session it ran on is gone
            // (and with it whatever Safe Mode it took), so it must not report success and leave SafeModeHeld set.
            if (!IsOpened)
                throw ClosedWhileRunning(new ObjectDisposedException(nameof(WinboxNativeConnection)));
        }

        // ── Native read overrides ───────────────────────────────────────────────

        // The M2 round trips below are awaited, so the Task-based hooks are the real implementation and the
        // synchronous ones block on them (async is the primitive; nothing is pushed onto a thread-pool
        // thread to look asynchronous). Every await carries ConfigureAwait(false), which is also what keeps
        // the blocking wrappers safe under a UI / ASP.NET-classic SynchronizationContext.
        //
        // That includes the name→id round trips field encoding and record decoding need. They are issued by
        // SYNCHRONOUS code — WinboxFieldResolver.EncodeField takes a plain Func resolveRef, and DecodeRecord
        // returns a dictionary — but not from this thread: the round trips are hoisted out and awaited first, and the
        // synchronous pass then reads answers that are already in memory.
        //   • encode: EncodeNameValueFieldsAsync runs the encoder twice, the first time with a delegate that
        //     collects the lookups instead of performing them (so the ENCODER decides what needs resolving, not
        //     a second copy of that rule), then resolves them in one batch and encodes for real.
        //   • decode: WinboxRecordCodec.PrimeReferencesAsync fills the per-handler reference-name cache for the
        //     tables the fetched rows actually reference, before the decode loop runs.
        // The blocking lookups remain as the fallback and still serve the synchronous monitor round, which
        // drives its own loop. Keeping EncodeField synchronous is deliberate: making it async would have
        // rippled through ~1000 lines of reverse-engineered encoder that no deterministic test covers.

        /// <inheritdoc/>
        protected override IList<TikRecordSentence> RunPrint(TikCommandDescriptor descriptor)
            => RunPrintAsync(descriptor, CancellationToken.None).GetAwaiter().GetResult();

        /// <inheritdoc/>
        protected override Task<IList<TikRecordSentence>> RunPrintAsync(
            TikCommandDescriptor descriptor, CancellationToken cancellationToken)
            => GuardClosedAsync(() => RunPrintAsync(descriptor, untilDone: false, cancellationToken));

        // ExecuteListUntilDone(timeout): a continuous monitor window (/tool/torch) is read until the caller's deadline
        // instead of for one pass, as the binary API reads it until the timeout ends it.
        internal override Task<IList<TikRecordSentence>> RunPrintUntilDoneAsync(
            TikCommandDescriptor descriptor, CancellationToken cancellationToken)
            => GuardClosedAsync(() => RunPrintAsync(descriptor, untilDone: true, cancellationToken));

        private async Task<IList<TikRecordSentence>> RunPrintAsync(
            TikCommandDescriptor descriptor, bool untilDone, CancellationToken cancellationToken)
        {
            int generation = _sessionGeneration;
            try
            {
                // No command gate: the multiplexer correlates replies by request id, so concurrent operations
                // share the channel safely. M2 has no field projection: a getall returns every key, and the base
                // trims the rows to .proplist (TikProplist).
                return await RunPrintCoreAsync(descriptor, cancellationToken, untilDone).ConfigureAwait(false);
            }
            catch (TikConnectionSessionClosedException) when (SessionRebuildAllowed)
            {
                // The router dropped an idle session and said nothing; the carrier established that it
                // never took our bytes, so nothing ran and re-running is not a second execution. Only reads
                // come through here — RunAdd/RunNonQuery deliberately do not retry, because "the bytes were
                // never acknowledged" is a statement about the CARRIER, and re-adding a row on the strength
                // of it is a guess this transport must not make.
                await ReopenAsync(generation, cancellationToken).ConfigureAwait(false);
                return await RunPrintCoreAsync(descriptor, cancellationToken, untilDone).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Rebuilds the M2 channel after the router dropped the session, unless another caller has
        /// already done it — <paramref name="observedGeneration"/> is what the caller saw before its command
        /// failed, so a session that has moved on since means the work is done and this returns.
        /// </summary>
        /// <remarks>
        /// Never while an <c>ExecuteWithCallbackAsync</c> runs (<c>SessionRebuildAllowed</c>): the monitor's own poll
        /// traffic keeps the session from going idle, so a drop under it is a lost connection, reported to the
        /// monitor's <c>errorCallback</c>.
        /// </remarks>
        private async Task ReopenAsync(int observedGeneration, CancellationToken cancellationToken)
        {
            await _reopenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_sessionGeneration != observedGeneration) return;   // someone else rebuilt it already

                TikWireTrace.Emit("wbx.session", TikWireDir.Note,
                    "the router dropped this M2 session while it was idle — reopening and reissuing the read");

                _mux?.Dispose();
                _mux = null;
                try { _session?.Dispose(); } catch { /* the old session is gone anyway */ }
                MarkLost();   // cleared by the reopen; left set when it fails
                SetClosed();

                // The same login sequence Open runs, credentials included — a reopen that diverged from the
                // open would be a second way of establishing a session, with its own bugs. It blocks this
                // thread for the handshake, for the reason OpenAsync states: the EC-SRP5 exchange has no
                // awaitable form, and wrapping it in a Task.Run here would only move the block elsewhere.
                OpenChannel(cancellationToken);
                _sessionGeneration = observedGeneration + 1;
            }
            finally
            {
                _reopenLock.Release();
            }
        }

        private IList<TikRecordSentence> RunPrintCore(TikCommandDescriptor descriptor)
            => RunPrintCoreAsync(descriptor, CancellationToken.None).GetAwaiter().GetResult();

        private async Task<IList<TikRecordSentence>> RunPrintCoreAsync(
            TikCommandDescriptor descriptor, CancellationToken cancellationToken, bool untilDone = false)
        {
            TakeLabelHints(descriptor);   // here, not in RunPrintAsync: background workers enter the core directly
            EnsureNativeOpen();

            // M2 has no find, and a getall holds what it answers: the ids of the rows, as the API's =ret=*1;*2.
            if (string.Equals(TikPath.Verb(descriptor.CommandText), "find", StringComparison.Ordinal))
            {
                var found = await RunPrintCoreAsync(descriptor.With(commandText: TikPath.Child(TikPath.Parent(descriptor.CommandText), "print")),
                    cancellationToken).ConfigureAwait(false);
                if (found.Count == 0)
                    return found;
                return new List<TikRecordSentence> { new TikRecordSentence(new Dictionary<string, string>
                {
                    [TikSpecialProperties.Ret] = string.Join(";", found.Select(r => r.GetResponseField(TikSpecialProperties.Id))),
                }) };
            }

            string apiPath = ApiPathOf(descriptor.CommandText);
            if (!(_handlerMap.Resolve(apiPath) is WinboxHandler handler))
            {
                // A "monitor once" snapshot (e.g. /interface/ethernet/monitor numbers=ether1): the live
                // values are read-only fields on the parent interface record, so a getall + name filter gives
                // the snapshot. Tried before the action-verb path (monitor is not a doit/action cmd).
                var monitorRows = await _monitor.TryRunMonitorAsync(descriptor, cancellationToken).ConfigureAwait(false);
                if (monitorRows != null) return monitorRows;

                // NOT tried here: the parent-handler fallback that RunMonitorAsync uses (ResolveMonitorWindow).
                // For /interface/monitor-traffic it lands on the generic [20,0] interface window, whose field
                // map decodes the monitor's rows under the wrong names (the rows come back without so much as
                // a 'name'). A read that answers with mislabelled data is worse than one that says it cannot
                // do this at all, so this path keeps the actionable "no M2 handler mapping … add a PathAlias"
                // below. Measured while fixing the sync monitors; the async path has the same mis-decode and its test
                // only counts rows, which is why nobody had noticed.

                // The path may be an action verb (e.g. /system/script/run) rather than a table — a .jg
                // doit/action SYS_CMD on the parent handler. Actions perform work and yield no rows, so they
                // belong on the non-query path: reject the read misuse explicitly and guide to
                // ExecuteNonQuery (RunVerb dispatches the SYS_CMD) before reporting "no such command".
                if (IsActionVerbPath(descriptor))
                    throw ActionVerbOnReadPath(descriptor.CommandText);

                // No native handler mapping for this read path. This is OUR gap, not the router's answer —
                // the request was never sent — so it is raised as TikPathNotMappedException (a
                // TikNoSuchCommandException, so existing handling still works, but distinguishable from a
                // router that really refused the command).
                throw PathNotMapped(descriptor.CommandText, apiPath);
            }
            handler = PreferSingletonHealthHandler(apiPath, handler);

            // A standalone action window (.jg doit/action with no record window behind the same handler,
            // e.g. /tool/wol) is an operation, not a table — a getall on it is meaningless. Invoke it and
            // return what the binary API returns for the same command: exactly one empty row. Verified live
            // on RouterOS 7.21.4 — "/tool/wol =mac=…" answers "!re" (no words) then "!done", which is why the
            // shipped ToolWol entity reads it with ExecuteSingleRow rather than ExecuteNonQuery.
            if (_catalog.IsActionOnlyHandler(handler))
                return await RunActionWindowAsync(apiPath, handler, descriptor, cancellationToken).ConfigureAwait(false);

            // A monitor command (/ping, /tool/traceroute) reached through a read method. Checked before the
            // getall below because that is what the router answers with nothing: a monitor window holds no
            // records outside a monitor cycle, so the getall came back empty and ToolPing.Execute reported
            // success with zero rows.
            //
            // Gated on the COMMAND's verb, not on "the resolved window happens to be a query window". The
            // latter reads like the more precise test and is in fact far too wide: /interface resolves to an
            // autorefresh window too, so keying on the window sent every LoadAll of the interface table down
            // the monitor path — which then tried to encode the mapper's 'detail' flag as an M2 request field
            // and threw. Caught by the full native suite, not by any monitor test.
            if (TikMonitorVerbs.Contains(TikPath.Verb(descriptor.CommandText)))
            {
                var monitorSpec = _catalog.GetMonitorByHandler(handler);
                if (monitorSpec != null)
                    return await _monitor.RunMonitorWindowAsync(monitorSpec, apiPath, handler, descriptor, cancellationToken,
                            untilDone).ConfigureAwait(false);
            }

            var readResolver = MakeResolver(apiPath, handler);
            var plan = readResolver.DecodePlan();
            int extraReadFlags = readResolver.ExtraReadFlags;   // a field sent only with a bit webfig never sets (/file contents)

            // Singleton tables (type:'item' window, e.g. /system/resource, /ip/dns) expose a single record
            // read via get-singleton; everything else lists via getall.
            List<M2Record> records;
            try
            {
                if (IsSingletonWindow(apiPath, handler))
                {
                    _catalog.GetSingletonCommands(_handlerMap.ResolveDerivedKey(apiPath), out int? getCommand, out _);
                    var one = await Ops.GetSingletonAsync(handler, cancellationToken,
                            WinboxM2Protocol.GetAllFlags | _catalog.GetWindowReadFlags(handler) | extraReadFlags, getCommand)
                        .ConfigureAwait(false);
                    records = (one != null && one.Count > 0)
                        ? new List<M2Record> { one }
                        : new List<M2Record>();
                }
                else
                {
                    // The window's own refreshfilter/refetchonopen bits (6.x routes send scope and routing-mark
                    // only with them), plus the stats bit on autorefresh windows for the runtime counters.
                    int flags = _catalog.GetReadFlags(handler) | extraReadFlags;
                    records = await Ops.GetAllAsync(handler, cancellationToken, flags).ConfigureAwait(false);
                }
            }
            catch (WinboxM2OperationException ex) { throw TranslateM2Error(ex, descriptor.CommandText); }

            // Interface subtype paths (e.g. /interface/bridge) share the generic interface handler; keep only the
            // rows whose numeric type field matches the subtype's discriminator (derived from the .jg typevalue).
            if (_handlerMap.TryResolveSubtypeFilter(apiPath, out int typeKey, out int typeValue))
                records = records.Where(r =>
                {
                    // A row with no discriminator genuinely is not of this subtype. A row whose discriminator
                    // is not a number is a different thing: our model of the field is wrong, and dropping the
                    // row silently shortens the result set — a missing row reads exactly like "the router has
                    // none". It is still dropped (including it would be a guess), but it says so.
                    if (!r.TryGetValue(typeKey, out var t) || t.Value == null) return false;
                    if (WinboxValueFormat.TryToInt64(t.Value, out long tv)) return tv == typeValue;
                    if (TikWireTrace.Enabled)
                        TikWireTrace.Emit("wbx.codec", TikWireDir.Note,
                            $"subtype key {typeKey} of {apiPath} is '{t.Value}' ({t.Value.GetType().Name}), " +
                            "not a number — row dropped from the result");
                    return false;
                }).ToList();

            // Decoding a reference field renders the referenced record's NAME, which needs that table read
            // once. DecodeRowsAsync primes it first, so the decode stays synchronous without it blocking this
            // thread on a cache miss (see WinboxRecordCodec.PrimeReferencesAsync).
            var rows = new List<TikRecordSentence>(records.Count);
            RowsTheApiHides.TryGetValue(apiPath, out var hidden);
            bool idIsTheName = WinboxRecordId.IdIsTheName(apiPath, _routerVersion);
            foreach (var fields in await Codec.DecodeRowsAsync(records, plan, cancellationToken, learnKindWords: true)
                         .ConfigureAwait(false))
            {
                // A file on RouterOS 7.21+ is named by its name over the API and the CLI ('**...'), not by the M2 handle,
                // so the row carries that id: one a caller can hand to any transport. Before the filters below, which
                // may name it.
                if (idIsTheName && fields.TryGetValue("name", out var rowName) && fields.ContainsKey(TikSpecialProperties.Id))
                    fields[TikSpecialProperties.Id] = WinboxRecordId.FormatName(rowName);
                var row = new TikRecordSentence(fields);
                if (hidden != null && row.Words.TryGetValue(hidden.Item1, out var hiddenValue)
                    && string.Equals(hiddenValue, hidden.Item2, StringComparison.Ordinal))
                    continue;
                rows.Add(row);
            }

            // Apply Filter parameters (?name=value) in-memory — RouterOS-side filtering is not used here.
            // The filters form a postfix query stack (?#| OR, ?#& AND, ?#! NOT), so they are evaluated as such
            // rather than a naive AND-of-equalities; leftover predicates are implicitly ANDed.
            var filters = descriptor.Parameters
                .Where(p => p.ParameterFormat == TikCommandParameterFormat.Filter)
                .ToList();
            if (filters.Count > 0)
                rows = rows.Where(r => TikQueryStack.Matches(r, filters)).ToList();

            // `get` is a narrowing of this same read: native has no get of its own, so the window is read
            // and the row and field are picked here. Without it value-name would be ignored entirely and the
            // scalar layer would return whichever field happens to come first — /system/identity/get
            // value-name=name answering "7.24", the RouterOS version. A wrong answer, with no error.
            return TikGetResult.Shape(descriptor, rows);
        }

        /// <summary>
        /// Rows a WinBox window lists that the API's <c>print</c> of the same path leaves out, as (decoded field, value).
        /// </summary>
        /// <remarks>
        /// <c>/ip/route</c>: the routes window lists a route a routing filter rejected (<c>contribution=filtered</c>,
        /// inactive); the API's <c>/ip/route print</c> does not, and shows it only under <c>/routing/route</c>
        /// (<c>filtered=true</c>). Measured on 7.24.4 with two BGP routes rejected by an input filter: the API printed 2
        /// routes, native read 4. <c>/ipv6/route</c> is the same window family but unmeasured, so it is not listed.
        /// </remarks>
        private static readonly Dictionary<string, Tuple<string, string>> RowsTheApiHides =
            new Dictionary<string, Tuple<string, string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["/ip/route"] = Tuple.Create("contribution", "filtered"),
            };

        // True when the command's last path segment matches a .jg doit/action on the parent handler
        // (e.g. /system/script/run). Detection only — does NOT invoke. Used by the read path to reject the
        // misuse; the non-query path dispatches the SYS_CMD via DispatchActionVerb.
        private bool IsActionVerbPath(TikCommandDescriptor descriptor)
        {
            string parent = TikPath.Parent(descriptor.CommandText);
            WinboxHandler? handler = _handlerMap.Resolve(parent);
            return handler != null && TryFindAction(handler.Value, parent, TikPath.Verb(descriptor.CommandText), out _, out _);
        }

        // The .jg action of a handler that a command verb names: a shipped alias's labels (WinboxHandlerMap.ActionVerbAlias)
        // where there is one, otherwise by ActionMatchesVerb. Its SYS_CMD and its label.
        private bool TryFindAction(WinboxHandler handler, string apiPath, string verb, out int cmd, out string actionLabel)
        {
            var actions = _catalog.GetHandlerActions(handler);
            if (actions != null)
            {
                string[]? aliased = WinboxHandlerMap.ActionLabelsFor(apiPath, verb);
                foreach (string label in aliased ?? Array.Empty<string>())
                    foreach (var kv in actions)
                        if (string.Equals(kv.Key, label, StringComparison.OrdinalIgnoreCase)) { cmd = kv.Value; actionLabel = kv.Key; return true; }
                if (aliased == null)
                    foreach (var kv in actions)
                        if (ActionMatchesVerb(kv.Key, verb)) { cmd = kv.Value; actionLabel = kv.Key; return true; }
            }
            cmd = -1;
            actionLabel = "";
            return false;
        }

        /// <summary>
        /// Invokes the action verb's <c>.jg</c> doit/SYS_CMD on its (already-resolved) parent handler, with the
        /// caller's parameters as the action's arguments and the optional target <c>.id</c>. Throws
        /// <see cref="NotSupportedException"/> when the verb is not a known action on the handler.
        /// </summary>
        /// <remarks>
        /// The arguments are encoded against the ACTION's own field map, not the handler's — see
        /// <see cref="MakeResolver"/> with the action label. Until then this sent no arguments at all, so
        /// <c>/ip/ipsec/key/rsa/generate-key name=x key-size=2048</c> reached the router as a bare "generate a
        /// key" and produced an unnamed 1024-bit one, reported back as success.
        /// </remarks>
        private async Task DispatchActionVerbAsync(string verb, string apiPath, WinboxHandler handler,
            WinboxFieldResolver resolver, TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            if (!TryFindAction(handler, apiPath, verb, out int cmd, out string actionLabel))
            {
                var actions = _catalog.GetHandlerActions(handler);
                // Say WHAT was looked for and WHAT the handler actually offers. A message naming only the
                // verb leaves every reader to re-derive whether the verb is missing from the catalog or
                // merely spelled differently by its GUI label — the two need opposite fixes (a genuine
                // protocol gap vs. an ActionMatchesVerb/override problem), and only the catalog can tell
                // them apart. '/log/error' is the first kind: the router's
                // own .jg declares no log-writing action on ANY handler, so WinBox itself cannot write a
                // log line.
                string offered = (actions == null || actions.Count == 0)
                    ? "it declares no actions at all"
                    : "it declares: " + string.Join(", ", actions.Keys.OrderBy(k => k, StringComparer.Ordinal));
                throw new NotSupportedException(
                    $"WinBox native: '{apiPath}' has no action matching the command verb '{verb}' — {offered}. " +
                    "The WinBox protocol invokes actions declared by the router's own .jg catalog, so a verb " +
                    "absent from it cannot be sent over this transport at all. Use a WinboxCli, Api, Rest or " +
                    "other CLI connection for this command.");
            }

            // Everything the caller passed that does not name the target rows is an argument of the action, encoded
            // against the action's own fields (see the remarks). A selector name the action declares as its own field
            // stays an argument.
            var argResolver = MakeResolver(apiPath, handler, actionLabel);
            var targets = await ResolveRecordTargetsAsync(apiPath, handler, resolver, argResolver, descriptor, cancellationToken)
                .ConfigureAwait(false);

            // allowReadOnly/includeFilters mirror RunActionWindow: an action's inputs are often .jg-marked read-only
            // (they are display widgets in the GUI) yet are exactly the values to send, and a caller reaching an
            // action through a read method has had its parameters rewritten to Filter format.
            var fields = await _writer.EncodeNameValueFieldsAsync(handler, WinboxRecordSelector.Without(descriptor, argResolver),
                argResolver, skipId: true, cancellationToken, allowReadOnly: true, includeFilters: true).ConfigureAwait(false);

            // M2 names one row per request, so a list of rows is one invocation each, in the caller's order.
            foreach (int id in targets ?? new[] { -1 })
            {
                try { await Ops.InvokeActionAsync(handler, cmd, id, fields, cancellationToken: cancellationToken).ConfigureAwait(false); }
                catch (WinboxM2OperationException ex) { throw TranslateM2Error(ex, descriptor.CommandText); }
            }
        }

        /// <summary>
        /// The M2 <c>.id</c>s of the rows a command names with <c>.id</c>, <c>number</c> or <c>numbers</c>, in the caller's
        /// order and each once, or <c>null</c> when it names none (see <see cref="WinboxRecordSelector"/>).
        /// </summary>
        /// <remarks>
        /// Each element is read as the binary API reads it (measured on 7.25.3): a <c>*HEX</c> handle; a decimal, which is
        /// the row's POSITION in print order — even when another row is named that number; or a row name. Every element is
        /// resolved before anything is sent, and one that names no row is "no such item" for the whole command, as over
        /// the API, which changes no row then either. A list under <c>number</c> is refused, as the API refuses it.
        /// </remarks>
        /// <param name="apiPath">The path the rows belong to; a position counts the rows this connection prints for it.</param>
        /// <param name="handler">The path's handler.</param>
        /// <param name="resolver">The path's record resolver, which names the rows.</param>
        /// <param name="selectorFields">The fields of the window or action the command runs, which decide whether a
        /// <c>number</c>/<c>numbers</c> parameter is the selector or an argument of that name.</param>
        /// <param name="descriptor">The command.</param>
        /// <param name="cancellationToken">Cancels the reads a position or a name needs.</param>
        internal async Task<IReadOnlyList<int>?> ResolveRecordTargetsAsync(string apiPath, WinboxHandler handler,
            WinboxFieldResolver resolver, WinboxFieldResolver selectorFields, TikCommandDescriptor descriptor,
            CancellationToken cancellationToken)
        {
            var selector = WinboxRecordSelector.Find(descriptor, selectorFields);
            string? value = selector?.Value;
            if (selector == null || value == null || value.Length == 0)
                return null;

            string[] elements = WinboxRecordSelector.Elements(value);
            if (elements.Length > 1 && selector.Name == WinboxRecordSelector.SingleRowParam)
                throw ListUnderSingleRowSelector(descriptor, selector.Name, value);

            IList<TikRecordSentence>? rows = null;
            var ids = new List<int>();
            foreach (string element in elements)
            {
                int? id = null;
                if (WinboxRecordId.TryParse(element, out int handle))
                    id = handle;
                else if (WinboxRecordSelector.TryParsePrintPosition(element, out int position))
                {
                    // The rows as this connection prints the path, so a subtype path counts its own rows only.
                    rows ??= await RunPrintCoreAsync(descriptor.With(commandText: TikPath.Child(apiPath, "print"),
                        parameters: new List<ITikCommandParameter>()), cancellationToken).ConfigureAwait(false);
                    if (position < rows.Count
                        && WinboxRecordId.TryParse(rows[position].GetResponseFieldOrDefault(TikSpecialProperties.Id, null), out int atPosition))
                        id = atPosition;
                }
                else
                    id = await References.FindIdByNameAsync(handler, resolver, NameOf(element), cancellationToken).ConfigureAwait(false);

                if (id == null)
                    throw NoSuchTarget(descriptor, rows != null && WinboxRecordSelector.TryParsePrintPosition(element, out _)
                        ? $"'{apiPath}' has {rows.Count} row(s), so {selector.Name}={element} names none."
                        : $"{selector.Name}={element} names no row of '{apiPath}'.");
                if (!ids.Contains(id.Value))
                    ids.Add(id.Value);
            }
            return ids;
        }

        /// <summary>
        /// The name a row reference names: the name a <c>**</c> id carries (<see cref="WinboxRecordId.FormatName"/>, a
        /// file on RouterOS 7.21+), otherwise the reference itself.
        /// </summary>
        internal static string NameOf(string reference)
            => WinboxRecordId.TryParseName(reference, out string? name) ? name! : reference;

        // 'number' is the selector of a command that runs on ONE row, and the API refuses a list there before it runs
        // anything (7.25.3): the router reads the whole value as one item, so a value that starts with '*' is a handle
        // that does not parse — 'invalid internal item number', a plain trap — and any other is a name or position that
        // names no row — 'no such item'. The caller's own spelling says which kind of command it is; a list under
        // 'numbers' or '.id' is one request per row (see WinboxRecordSelector).
        private TikCommandTrapException ListUnderSingleRowSelector(TikCommandDescriptor descriptor, string selectorName, string value)
        {
            string why = $"{selectorName}={value} names several rows, and '{selectorName}' is the selector of a command " +
                "that runs on one row (a list goes under 'numbers').";
            return value.StartsWith("*", StringComparison.Ordinal)
                ? new TikCommandTrapException(CommandFor(descriptor.CommandText),
                    new TikTrapSentenceResult("invalid internal item number: " + why))
                : NoSuchTarget(descriptor, why);
        }

        private TikNoSuchItemException NoSuchTarget(TikCommandDescriptor descriptor, string detail)
            => new TikNoSuchItemException(CommandFor(descriptor.CommandText), new TikTrapSentenceResult("no such item: " + detail));

        /// <summary>
        /// Invokes a standalone action window (<c>.jg</c> <c>doit</c>/<c>action</c> whose handler backs no
        /// record window) with the caller's parameters as its input fields, and returns no rows — matching
        /// what the API transport returns for the same command.
        /// </summary>
        /// <remarks>
        /// <c>allowReadOnly</c> mirrors the monitor path: an action window's inputs are often <c>.jg</c>-marked
        /// read-only (they are display widgets in the GUI) yet are exactly the values that must be sent —
        /// Wake on LAN's MAC address is one.
        /// </remarks>
        private async Task<IList<TikRecordSentence>> RunActionWindowAsync(
            string apiPath, WinboxHandler handler, TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            int cmd = _catalog.GetActionCmd(handler, TikPath.Verb(apiPath), out string? actionLabel);
            if (cmd < 0)
                throw new NotSupportedException(
                    $"WinBox native: '{apiPath}' maps to an action window with no single action to invoke. " +
                    "Use a WinboxCli or Api connection.");

            // cmd and actionLabel are always assigned together; cmd >= 0 guarantees actionLabel non-null here
            // (same contract as the RunActionAsync call site above).
            var resolver = MakeResolver(apiPath, handler, actionLabel!);
            var fields = await _writer.EncodeNameValueFieldsAsync(handler, descriptor, resolver,
                skipId: true, cancellationToken: cancellationToken, allowReadOnly: true, includeFilters: true)
                .ConfigureAwait(false);

            try { await Ops.InvokeActionAsync(handler, cmd, id: -1, fields: fields, cancellationToken: cancellationToken).ConfigureAwait(false); }
            catch (WinboxM2OperationException ex) { throw TranslateM2Error(ex, descriptor.CommandText); }

            // One empty row — the API's answer shape for these commands (see the call site).
            return new List<TikRecordSentence> { new TikRecordSentence(new Dictionary<string, string>()) };
        }

        // Misuse of a read method (ExecuteList/ExecuteScalar/…) on an action command — guide to ExecuteNonQuery.
        private static NotSupportedException ActionVerbOnReadPath(string commandText)
            => new NotSupportedException(
                $"'{commandText}' is an action command and returns no result set over the WinBox native " +
                "transport. Invoke it with ExecuteNonQuery() instead of ExecuteList()/ExecuteScalar().");

        // True when a .jg action label maps to the RouterOS API verb: exact match, or the label's first
        // hyphen-token equals the verb ("run" ↔ "run-script").
        private static bool ActionMatchesVerb(string normalizedLabel, string verb)
        {
            if (string.Equals(normalizedLabel, verb, StringComparison.OrdinalIgnoreCase)) return true;
            int dash = normalizedLabel.IndexOf('-');
            string first = dash > 0 ? normalizedLabel.Substring(0, dash) : normalizedLabel;
            return string.Equals(first, verb, StringComparison.OrdinalIgnoreCase);
        }

        // ── Writes (set / add / remove / move): WinboxNativeWriter ─────────────

        /// <inheritdoc/>
        protected override string RunAdd(TikCommandDescriptor descriptor)
            => RunAddAsync(descriptor, CancellationToken.None).GetAwaiter().GetResult();

        /// <inheritdoc/>
        protected override Task<string> RunAddAsync(TikCommandDescriptor descriptor, CancellationToken cancellationToken)
            => GuardClosedAsync(() => _writer.RunAddAsync(descriptor, cancellationToken));

        /// <inheritdoc/>
        protected override void RunNonQuery(TikCommandDescriptor descriptor)
            => RunNonQueryAsync(descriptor, CancellationToken.None).GetAwaiter().GetResult();

        /// <inheritdoc/>
        protected override Task RunNonQueryAsync(TikCommandDescriptor descriptor, CancellationToken cancellationToken)
            => GuardClosedAsync(async () =>
            {
                await RunNonQueryCoreAsync(descriptor, cancellationToken).ConfigureAwait(false);
                return (object?)null;
            });

        private async Task RunNonQueryCoreAsync(TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            // A read verb sent as a non-query is read and its rows discarded, as ADO.NET's ExecuteNonQuery does and as
            // every other transport answers it. The writer knows only writes and .jg actions, and no window declares
            // 'print' / 'get' as an action, so it refused the command before sending it.
            if (TikCommandResult.IsReadVerb(TikPath.Verb(descriptor.CommandText)))
            {
                await RunPrintAsync(descriptor, cancellationToken).ConfigureAwait(false);
                return;
            }
            await _writer.RunNonQueryAsync(descriptor, cancellationToken).ConfigureAwait(false);
        }

        // ── Capabilities and menu schema ─────────────────────────────────────────

        /// <summary>
        /// Native WinBox M2 supports streaming monitors (<c>.jg</c> <c>type:'query'</c> / poll-action windows),
        /// so it reports <see cref="TikConnectionCapability.Listen"/> on top of <see cref="TikConnectionCapability.Crud"/>.
        /// </summary>
        /// <remarks>
        /// <para><see cref="TikConnectionCapability.AsyncCommands"/>: the M2 reader loop dispatches replies by
        /// request id, so an awaiting command holds a registration rather than a thread.</para>
        /// <para><see cref="TikConnectionCapability.CancelInFlight"/> means two different things here, and the
        /// stronger one is why it is declared. A <b>streaming window</b> — torch, ping, scan, traceroute,
        /// bandwidth-test — is closed with the window's own <c>cancelcmd</c>, which is what WinBox sends when
        /// you close its window; the router stops. That is a genuine router-side cancel, the same guarantee the
        /// binary API's <c>/cancel tag=N</c> gives, and every streaming window in the router's <c>.jg</c>
        /// catalog declares one (68 of them on 7.23.2, exactly one per <c>startcmd</c>). An <b>ordinary round
        /// trip</b> (getall/set/add) has no cancel verb, so cancelling it frees the caller and drops the
        /// registration while the router finishes the work — which is safe precisely because dispatch is by
        /// request id, so the late reply is identified and discarded rather than handed to the next command.
        /// That weaker half is the same shape REST declares the flag with.</para>
        /// <para><see cref="TikConnectionCapability.StructuredWrites"/>: a write carries each part of a field as its own M2
        /// key — <c>tcp-flags</c>' plain members, negated members and whole-list <c>not</c> flag in one message — so a
        /// value naming only one kind of member leaves nothing of the other behind (verified on 7.24.5: <c>!,syn,!ack</c>
        /// written <c>rst</c> reads back <c>rst</c>, and <c>!fin</c> back <c>!fin</c>; a text <c>set</c> keeps the half it
        /// does not name).</para>
        /// </remarks>
        public override TikConnectionCapability Capabilities =>
            TikConnectionCapability.Crud | TikConnectionCapability.Listen | TikConnectionCapability.SafeMode
            | TikConnectionCapability.AsyncCommands | TikConnectionCapability.CancelInFlight
            | TikConnectionCapability.FieldLabels | TikConnectionCapability.MenuSchema
            | TikConnectionCapability.StructuredWrites;

        bool ITikMenuSchemaConnection.ValidateWrites { get => ValidateWrites; set => ValidateWrites = value; }

        /// <summary>
        /// A menu from the <c>.jg</c> catalog: the fields of its window the resolver maps to API names, writable ones as
        /// the arguments, and each field's enum words. No round trip. The names are tik4net's reconstruction, so a missing
        /// one can be a gap in the mapping (<see cref="TikMenuSchemaSource.WinboxCatalog"/>). A path with no WinBox window
        /// throws <see cref="TikPathNotMappedException"/>.
        /// </summary>
        TikMenuSchema ITikMenuSchemaConnection.DescribeMenu(string path, TikTransportHints? hints)
            => MenuSchemas.GetOrAdd(path, p =>
            {
                EnsureNativeOpen();
                // The hints name the fields: set them for this call alone. Left as the previous command's, a path
                // described after an entity read got that entity's names, and one described first did not.
                var previous = _labelHints.Value;
                _labelHints.Value = hints?.WinboxLabels;
                WinboxHandler handler;
                WinboxFieldResolver resolver;
                try { (handler, resolver) = ResolveHandlerAndFields(p); }
                finally { _labelHints.Value = previous; }
                // The names from BuildKeyToApiName, which applies the hints and the overrides as a read does; the
                // field itself (read-only, enum words) by key from BuildKeyToField, whose names are the catalog's.
                var plan = resolver.DecodePlan();
                var byKey = plan.KeyToField;
                var named = plan.KeyToName
                    .Where(kv => kv.Value.Length > 0 && kv.Value != TikSpecialProperties.Id)
                    .Select(kv => (Name: kv.Value, Field: byKey.TryGetValue(kv.Key, out var f) ? f : null))
                    .ToList();
                // A row reports a field under its other spellings too (FieldAliasSet.AlsoKnownAs): all are writable,
                // and of a renamed field's, the one this version uses is the one that reads.
                var spellings = resolver.ExtraSpellings;
                if (spellings != null)
                    named.AddRange(named.Where(n => spellings.ContainsKey(n.Name))
                        .SelectMany(n => spellings[n.Name].Select(other => (Name: other, n.Field))).ToList());
                var readable = named.Select(n => n.Name).Where(n => !resolver.IsUnusedSpelling(n))
                    .Distinct(StringComparer.Ordinal).ToList();
                var writable = named.Where(n => n.Field == null || !n.Field.ReadOnly || resolver.IsWrittenDespiteMark(n.Name))
                    .Select(n => n.Name).Distinct(StringComparer.Ordinal).ToList();
                var words = named
                    .GroupBy(n => n.Name, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key,
                        g => (IReadOnlyList<string>)g.SelectMany(n => n.Field?.EnumMap?.Values ?? Enumerable.Empty<string>())
                            .Distinct(StringComparer.Ordinal).ToList(),
                        StringComparer.Ordinal);
                bool singleton = IsSingletonWindow(p, handler);
                return new TikMenuSchema(p, TikMenuSchemaSource.WinboxCatalog, Array.Empty<string>(),
                    singleton ? null : writable, writable, readable,
                    (verb, argument) => words.TryGetValue(argument, out var w) ? w : Array.Empty<string>());
            }, hints?.WinboxLabelsKey);

        // ── Safe Mode (system handler [17]) ──────────────────────────────────────
        // Take/release map to the webfig toggleSafeMode() M2 commands. WebFig exposes no in-place
        // unroll or query, so SafeModeUnroll closes the connection, which rolls back (as a terminal does before
        // 7.18), and IsSafeModeHeld reports the client-side held flag.

        private uint _safeModeId;

        /// <inheritdoc/>
        public void SafeModeTake()
            => SafeModeTransition(true, () => GuardClosed(() =>
            {
                try { _safeModeId = Ops.SafeModeTake(); }
                catch (WinboxM2OperationException ex) { throw TranslateM2Error(ex, "/safe-mode/take"); }
            }));

        /// <inheritdoc/>
        public void SafeModeRelease()
            => SafeModeTransition(false, () => GuardClosed(() =>
            {
                try { Ops.SafeModeRelease(_safeModeId); }
                catch (WinboxM2OperationException ex) { throw TranslateM2Error(ex, "/safe-mode/release"); }
                _safeModeId = 0;
            }));

        /// <inheritdoc/>
        /// <remarks>
        /// WinBox has no in-place unroll, so this closes the connection: the router rolls back a session that ends
        /// in Safe Mode, within about 100 ms of the close (measured on 7.24.5, TCP and MAC). <see cref="ITikConnection.IsOpened"/>
        /// is <c>false</c> afterwards; open a new connection to continue.
        /// </remarks>
        public void SafeModeUnroll()
        {
            EnsureOpened();
            if (!SafeModeHeld) return;
            Close();
        }

        /// <inheritdoc/>
        public bool IsSafeModeHeld => SafeModeHeld;

        // ── Streaming monitor (ExecuteWithCallbackAsync / LoadWithCallbackAsync): WinboxNativeMonitor ─────────

        TikMonitorHandle ITikMonitorTransport.RunMonitorAsync(TikCommandDescriptor descriptor,
            Action<TikRecordSentence> onRow, Action<TikTrapSentenceResult> onError, Action onDone)
            => _monitor.RunMonitorAsync(descriptor, onRow, onError, onDone);

        // ── IPollingMonitorHost (shared listen/async-list scaffolding lives in PollingMonitorEngine) ──

        /// <inheritdoc/>
        bool IPollingMonitorHost.ClosedByCaller => ClosedByCaller;

        /// <inheritdoc/>
        IList<TikRecordSentence> IPollingMonitorHost.PollSnapshot(TikCommandDescriptor printDescriptor)
        {
            return RunPrintCore(printDescriptor);
        }

        /// <inheritdoc/>
        TikTrapSentenceResult IPollingMonitorHost.ToTrap(Exception ex)
            => ex is WinboxM2OperationException m
                ? new TikTrapSentenceResult(m.Message, $"0x{m.Code:X}", m.ErrorText)
                : TikTrapSentenceResult.FromException(ex);

        // Query-filter evaluation (postfix stack) is shared with the CLI async-list path — see
        // tik4net.Connection.TikQueryStack.

        /// <summary>
        /// The one place that reports "this transport cannot address that path". It is a CLIENT-side gap —
        /// the router was never asked — so it must never be reported as a router fact ("the package may not
        /// be installed"): the same path very likely works over API/CLI. <see cref="TikPathNotMappedException"/>
        /// carries that distinction in the type, so callers can branch on it instead of matching message text.
        /// </summary>
        private TikPathNotMappedException PathNotMapped(string commandText, string apiPath)
        {
            var cmd = CommandFor(commandText);

            // A path WinBox has no window for is a different answer from a path we failed to map, and the
            // advice is the opposite: there is no alias to add, because there is nothing to point one at.
            // Telling the caller to write one would send them looking for a window that does not exist.
            if (WinboxHandlerMap.NoWinboxWindow.TryGetValue(TikPath.Normalize(apiPath), out string? why))
                return new TikPathNotMappedException(cmd, apiPath,
                    $"WinBox native: '{apiPath}' has no WinBox window. {why}. This is not a mapping gap — " +
                    "the request was never sent, and no PathAlias or PathOverride can help. Use an " +
                    "Api/REST/CLI connection for this path.");

            return new TikPathNotMappedException(cmd, apiPath,
                $"WinBox native: no M2 handler mapping for path '{apiPath}'. " +
                $"This is a gap in tik4net's WinBox path map, not a statement about the router — the request " +
                $"was never sent, and the same path is expected to work over the API and CLI transports. " +
                $"Add a mapping via connection.PathAlias(\"{apiPath}\", \"/winbox/menu/label-path\") " +
                $"(the labels WinBox shows for that window), or connection.PathOverride(\"{apiPath}\", " +
                $"new[]{{maj,min}}) for a raw handler, or use a WinboxCli connection.");
        }

        // ── Handler resolution and M2 errors ───────────────────────────────────

        private (WinboxHandler handler, WinboxFieldResolver resolver) ResolveHandlerAndFields(string apiPath)
        {
            if (!(_handlerMap.Resolve(apiPath) is WinboxHandler handler))
            {
                // Surface an unmapped write path exactly as reads do, so callers get one exception type
                // across read and write — and one that says plainly this is our mapping gap, not a router
                // refusal.
                throw PathNotMapped(apiPath, apiPath);
            }
            // The same board-gated swap the read path makes. Without it a write to /system/health resolved
            // the RouterBOARD map window, which is not a singleton, so the write asked for a record .id the
            // path has no records to supply and failed with "could not resolve record .id ''" — a read that
            // works and a write that cannot is the split this line closes.
            handler = PreferSingletonHealthHandler(apiPath, handler);
            var resolver = MakeResolver(apiPath, handler);
            return (handler, resolver);
        }

        // Translate a native M2 operation error into the matching public tik4net exception, so WinboxNative
        // callers see the same exception types as the API/CLI transports. The router's error string (e.g.
        // "already have such address") is preserved in the message. The numeric M2 code is not a reliable
        // discriminator on its own (RouterOS returns 0xFE0006 'action failed' for "already have such
        // address"), so the error text is matched alongside the well-known codes.
        private TikCommandException TranslateM2Error(WinboxM2OperationException ex, string commandText)
        {
            var trap = new TikTrapSentenceResult(ex.Message, $"0x{ex.Code:X}", ex.ErrorText);
            return TikTrapClassifier.ToException(KindOf(ex, commandText), CommandFor(commandText), trap);
        }

        private static TikTrapKind KindOf(WinboxM2OperationException ex, string commandText)
        {
            string t = (ex.ErrorText ?? string.Empty).ToLowerInvariant();

            if (ex.Code == WinboxM2Protocol.Error.AlreadyExists
                || t.Contains("already have") || t.Contains("already exists"))
                return TikTrapKind.AlreadyHaveSuchItem;

            if (ex.Code == WinboxM2Protocol.Error.ObjectNonexistent || ex.Code == WinboxM2Protocol.Error.ObjectNonexistent2
                || t.Contains("no such") || t.Contains("not found")
                || t.Contains("does not exist") || t.Contains("doesn't exist"))
                return TikTrapKind.NoSuchItem;

            // 'Not implemented' on a verb that creates, removes or reorders rows is the menu lacking that verb — a
            // single-item menu answering 'add' (RouterOS 6's /interface/ovpn-server/server) — which the API reports as
            // "no such command". Never on a read: there it means we sent the wrong command for the window kind.
            if ((ex.Code == WinboxM2Protocol.Error.NotImplemented || ex.Code == WinboxM2Protocol.Error.NotImplemented2)
                && IsRowSetVerb(TikPath.Verb(commandText)))
                return TikTrapKind.NoSuchCommand;

            // A non-zero M2 status with code + error text is a genuine router-reported error (a trap),
            // not a protocol-shape violation. Surface it as TikCommandTrapException to match the
            // generic-error fallback of the API/CLI/REST transports.
            return TikTrapKind.Generic;
        }

        private static bool IsRowSetVerb(string verb) => verb == "add" || verb == "remove" || verb == "move";

        internal static string? FindParam(TikCommandDescriptor descriptor, string name)
        {
            foreach (var p in descriptor.Parameters)
                if (p.Name == name) return p.Value;
            return null;
        }

        // ── Helpers ─────────────────────────────────────────────────────────────

        private void EnsureNativeOpen()
        {
            if (!IsOpened || _ops == null)
                throw NotOpen();
        }

        private IReadOnlyDictionary<string, int> OverridesFor(string apiPath)
        {
            return _fieldOverrides.TryGetValue(TikPath.Normalize(apiPath), out var map)
                ? map
                : new Dictionary<string, int>();
        }

        /// <summary>
        /// Diagnostics for audits (the DefaultValue / applicability probe): how this router's catalog sees the fields of
        /// <paramref name="apiPath"/> — each API name the resolver decodes, its <c>.jg</c> field, and a decoder that
        /// renders one M2 value of that field as the API prints it. <c>null</c> when the path has no handler.
        /// </summary>
        internal IReadOnlyList<(string ApiName, WinboxJgField Field, Func<object, string?> Render)>? DescribeFields(string apiPath)
        {
            if (!(_handlerMap.Resolve(apiPath) is WinboxHandler handler))
                return null;
            var plan = MakeResolver(apiPath, handler).DecodePlan();
            var names = plan.KeyToName;
            var fields = plan.KeyToField;
            var codec = Codec;   // the open connection's decoder: DescribeFields needs an opened catalog anyway
            var result = new List<(string, WinboxJgField, Func<object, string?>)>();
            foreach (var pair in fields)
            {
                if (!names.TryGetValue(pair.Key, out string? apiName))
                    continue;
                var field = pair.Value;
                result.Add((apiName, field, value =>
                {
                    var rec = new M2Record { [field.Key] = new M2Value(field.WireType, value) };
                    return codec.DecodeRecord(rec, names, fields).TryGetValue(apiName, out string? text) ? text : null;
                }));
            }
            return result;
        }

        /// <summary>The <c>.jg</c> label a catalog field was declared with (see <see cref="DescribeFields"/>).</summary>
        internal string? CatalogLabelOf(WinboxJgField field) => _catalog.LabelOf(field);

        /// <summary>
        /// Builds the field resolver for a path, telling it which WINDOW the path resolves to. That matters
        /// wherever several windows share one handler: every interface subtype reads <c>[20,0]</c> but
        /// declares its own field keys, so a resolver that only knew the handler could not tell EoIP's
        /// 'Remote Address' from GRE's.
        /// </summary>
        /// <param name="apiPath">The path whose field NAMES the resolver answers with.</param>
        /// <param name="handler">The handler the path resolves to.</param>
        /// <param name="actionLabel">For an ACTION invocation, the action whose own arguments are laid over the
        /// path's fields. Without the overlay an argument that shares its label with a record column resolves to the
        /// column — and a read-only column encodes to nothing, so the argument never leaves the client (see
        /// <see cref="WinboxJgCatalog.GetActionFields"/>).</param>
        /// <param name="windowPath">The path whose window and session overrides hold the keys, when that is not
        /// <paramref name="apiPath"/>: a snapshot monitor reads its parent's record under its own names.</param>
        private WinboxFieldResolver MakeResolver(string apiPath, WinboxHandler handler, string? actionLabel = null,
            string? windowPath = null)
        {
            string window = windowPath ?? apiPath;
            return new WinboxFieldResolver(apiPath, handler, _catalog, OverridesFor(window), _useGuiNames,
                                           _handlerMap.ResolveDerivedKey(window),
                                           actionLabel == null ? null : _catalog.GetActionFields(handler, actionLabel),
                                           _labelHints.Value, _handlerMap.Resolve, _routerVersion);
        }

        // "7.25", "7.21.5 (stable)", "7.26beta3" → the leading numbers; null when there are none.
        internal static Version? ParseRouterVersion(string? text)
        {
            if (text == null) return null;
            int end = 0;
            while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.')) end++;
            return Version.TryParse(text.Substring(0, end).TrimEnd('.'), out var version) ? version : null;
        }

        /// <summary>
        /// A refusal this transport makes before sending anything (a value the encoder cannot write, an unset naming
        /// nothing, a duration the router would refuse), raised as the trap the router raises for it over the API.
        /// </summary>
        /// <remarks>
        /// Every client-side refusal comes through here, so how they are classified (as the API classifies the same
        /// refusal) is decided in one place.
        /// </remarks>
        private static TikCommandException TrapFor(ITikCommand command, string message, Exception? innerException = null)
            => new TikCommandTrapException(command, new TikTrapSentenceResult(message), innerException);

        /// <summary>
        /// Whether the window <paramref name="apiPath"/> resolves to is a singleton (get-singleton /
        /// set-singleton) rather than a record list. Asks the catalog about the WINDOW first and falls back to
        /// the handler-level answer for paths reached by a raw <see cref="PathOverride"/>, where there is no
        /// window to ask about.
        /// </summary>
        private bool IsSingletonWindow(string apiPath, WinboxHandler handler)
        {
            // Only when the window the path resolves to is the one actually being read. A caller may hand us
            // a DIFFERENT handler than the path resolves to — PreferSingletonHealthHandler swaps
            // /system/health from its map window [24,29] to the board-gated singleton [24,14] — and answering
            // "that window is a list" about a handler it no longer describes turns a get-singleton into a
            // getall the router rejects (0xFE0003, measured live on 7.23.2).
            string? derivedKey = _handlerMap.ResolveDerivedKey(apiPath);
            if (derivedKey != null && _handlerMap.Resolve(apiPath) == handler
                && _catalog.TryIsSingletonPath(derivedKey, out bool singleton))
                return singleton;
            return _catalog.IsSingletonHandler(handler);
        }

        // Board-gated singleton recovery for /system/health. The WinBox menu has a name/value 'map' window
        // (RouterBOARD, [24,29]) and a hardware-sensor 'item' singleton window (x86, [24,14]) under the same
        // "Health" label; the shipped path alias resolves to the map handler, which answers getall with
        // NotImplemented on x86/CHR (verified live). When the resolved handler is NOT a singleton, prefer the
        // catalog's singleton health window (read via get-singleton) — the one webfig opens on x86. The handler
        // number is read live from the .jg, so this stays version-portable. Returns the original handler
        // unchanged for every other path (and when no singleton health window exists in the catalog).
        private WinboxHandler PreferSingletonHealthHandler(string apiPath, WinboxHandler handler)
        {
            if (_catalog.IsSingletonHandler(handler)) return handler;
            if (!string.Equals(TikPath.Normalize(apiPath), "/system/health", StringComparison.OrdinalIgnoreCase))
                return handler;
            return _catalog.FindSingletonHandlerByLeaf("health") ?? handler;
        }

        // "/interface/print" → "/interface": strips ONLY a trailing read verb segment (print/getall/get),
        // keeping action/deeper paths intact (e.g. "/system/script/run" stays as-is). Distinct from the
        // blind TikPath.Parent, hence its own wrapper.
        internal static string ApiPathOf(string commandText)
        {
            string p = TikPath.Normalize(commandText);
            string verb = TikPath.Verb(p);
            // The CRUD verbs are stripped as well as the read ones. Only the read verbs were, so a write
            // asked about "/ip/upnp/interfaces/set" — a path no alias names — the per-PATH answer missed and
            // the per-HANDLER fallback took over. [28,0] hosts two windows, the UPnP settings `item` and the
            // interfaces `map`, so the fallback said singleton and the write went out as a SET-SINGLETON:
            // accepted with status 0, and the row never changed. Everything else on that handler read
            // correctly, which is why it survived until something wrote to it.
            //
            // Deliberately not a blanket strip: an ACTION path (/system/script/run) is the whole path and
            // has no parent table, and answering about its parent would describe a different window.
            switch (verb)
            {
                case "print":
                case "getall":
                case "get":
                case "set":
                case "add":
                case "remove":
                case "unset":
                case "enable":
                case "disable":
                case "move":
                    return TikPath.Parent(p);
                default:
                    return p;
            }
        }
    }
}
