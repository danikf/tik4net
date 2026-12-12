using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;   // Save/Delete O/R mapper extensions used by SaveTracked

namespace tik4net.integrationtests
{
    public class TestBase : LockedTestBase
    {
        private ITikConnection _connection;
        private Version _routerOsVersion;

        // Process-wide connection shared across all tests that opt into reuse (see ReuseConnectionAcrossTests).
        // A leg runs its tests one at a time (legs run in parallel as separate processes), so one cached
        // connection per process is safe. Disposed at
        // assembly cleanup (TestAssemblyInit), or dropped/re-opened when a test fails or closes it.
        private static ITikConnection _sharedConnection;
        private static TikConnectionType _sharedConnectionType;
        // When the shared connection was last used — the end of the previous test. RouterOS drops a MAC-layer session
        // that has been idle for about 30 s without a word (findings-mactelnet), and a parallel leg can sit that long
        // in TestInitialize waiting for a lock (47 s for mac-layer behind RomonRelayTest, 2026-10-02).
        private static DateTime _sharedConnectionLastUsed = DateTime.MinValue;
        private static readonly TimeSpan MacLayerIdleLimit = TimeSpan.FromSeconds(20);
        private static readonly object _sharedConnectionLock = new object();

        protected ITikConnection Connection
        {
            get { return _connection; }
        }

        /// <summary>
        /// The shared connection as an <see cref="ITikRawSentenceConnection"/>, or <b>Inconclusive</b> when
        /// this transport has no command language of its own (REST, WinBox native).
        /// </summary>
        /// <remarks>
        /// <see cref="Connection"/> is an <see cref="ITikConnection"/> because the transport comes from a
        /// runsettings file — the runtime-chosen case, where there is no static type to hold. Reaching a
        /// facet from it is a check, and doing that check once here is what keeps a capability skip reading
        /// as "skipped" rather than as a cast exception in the middle of a test.
        /// </remarks>
        protected ITikRawSentenceConnection RawConnection
        {
            get
            {
                if (_connection is ITikRawSentenceConnection raw)
                    return raw;
                Assert.Inconclusive($"Transport '{ResolveConnectionType()}' has no raw command language "
                                    + "(ITikRawSentenceConnection) — test skipped.");
                return null;   // unreachable: Assert.Inconclusive throws
            }
        }

        /// <summary>
        /// The shared connection as an <see cref="ITikSafeModeConnection"/>, or <b>Inconclusive</b> when this
        /// transport cannot bind Safe Mode to a session (REST).
        /// </summary>
        protected ITikSafeModeConnection SafeModeConnection
        {
            get
            {
                if (_connection is ITikSafeModeConnection safe)
                    return safe;
                Assert.Inconclusive($"Transport '{ResolveConnectionType()}' does not support Safe Mode "
                                    + "(ITikSafeModeConnection) — test skipped.");
                return null;   // unreachable
            }
        }

        /// <summary>
        /// When true (the default), every test in the class reuses one router connection — created lazily
        /// and cached for the whole run — instead of opening and logging in a fresh one per test. This is a
        /// large speed win on transports with expensive setup (SSL handshake, MAC-layer MNDP discovery,
        /// WinBox-native catalog fetch). The shared connection self-heals: it is re-opened on the next test
        /// if a test closes it, calls <see cref="RecreateConnection"/>, or fails (a failed test may have left
        /// an async/listen command running, so its connection is discarded rather than reused).
        /// Connection-lifecycle-sensitive classes (e.g. <c>SafeModeTest</c>) override this to false to get a
        /// guaranteed-isolated connection per test.
        /// <para>
        /// <b>Every transport reuses, including the MAC-layer ones.</b> The native WinBox-over-MAC transport
        /// (<see cref="TikConnectionType.WinboxNativeMac"/>) used to be excluded, on the theory that the lossy
        /// UDP MAC layer's cumulative-byte ACK/retransmit state could not survive an arbitrary sequence of
        /// unrelated exchanges on one channel — a prior multi-frame test leaving the next test's first
        /// <c>getall</c> unanswered. That exclusion was retired on 2026-07-30 after the symptom failed
        /// to reproduce: five full <c>winboxnativemac</c> runs with reuse on (two on 2026-07-29 plus three
        /// confirming runs) came back green on every test using the shared connection. The cause it was written
        /// for had already been removed by the MAC-layer cumulative-ACK correction and the broadcast-NIC
        /// binding fix; the exclusion outlived it and merely cost one fresh MAC session per test, which
        /// is the session churn measured on <c>/user/active</c>.
        /// </para>
        /// </summary>
        protected virtual bool ReuseConnectionAcrossTests => true;

        [TestInitialize]
        public void Init()
        {
            if (WireTraceCapture.IsEnabled)
                WireTraceCapture.MarkTest("TEST", TestContext?.TestName);
            if (ReuseConnectionAcrossTests)
                AcquireSharedConnection();
            else
            {
                // A MAC-layer shared session left open beside this test's own is not idle residue the test can ignore:
                // RouterOS logs it out ~30 s after its last word, and over WinBox that logout is pushed to every session
                // on the router (findings-winbox §12.5), this test's included — whose idle pump acknowledges it, which
                // restarts its idle clock. A test that idles its own session past the logout then finds it alive. It
                // would be replaced on its next use anyway (MacLayerIdleLimit), so close it now, before the test runs.
                if (IsMacLayer(ResolveConnectionType()))
                    DisposeSharedConnection();
                RecreateConnection();
            }
            OnInitialize();
        }

        protected virtual void OnInitialize()
        {
            // dummy
        }

        // Entities created by the running test, newest first. Drained in Cleanup so a failed assert cannot
        // leave objects behind on the router.
        private readonly Stack<Action> _createdEntities = new Stack<Action>();

        /// <summary>
        /// Saves <paramref name="entity"/> and registers it for guaranteed deletion when the test ends,
        /// whether it passes, fails or throws.
        /// </summary>
        /// <remarks>
        /// <para>Use this instead of a bare <c>Connection.Save(...)</c> for anything the test creates. The
        /// natural shape — save, assert, delete — silently leaks on the <i>failure</i> path, which is exactly
        /// when someone is looking at the router. Those leftovers are not just clutter: orphaned
        /// <c>/interface/list/member</c> rows whose parent list had been deleted made later runs of
        /// <c>AddInterfaceListMemberWillNotFail</c> fail against unrelated records, which reads as a
        /// transport bug.</para>
        /// <para>Deletion is last-in-first-out so children go before their parents (a member before its
        /// list), and failures are swallowed — the test's own outcome must not be masked by teardown, and a
        /// test that already deleted the entity itself is the normal case, not an error.</para>
        /// </remarks>
        protected T SaveTracked<T>(T entity) where T : new()
        {
            // Registered BEFORE the Save, deliberately. On the CLI transports 'add' can answer without the
            // new .id (mikrotik-tests skill, gotcha A) — Save then THROWS even though the row was created on
            // the router. Registering afterwards leaves exactly those rows behind, and they are the worst
            // kind: the next transport's run fails with 'already have interface with name test-eoip' against
            // a record it never created, which reads as a transport bug. Verified live — one orphaned
            // test-eoip made AddEoipWillNotFail fail on the binary API, where nothing is broken at all.
            _createdEntities.Push(() => DeleteCreated(entity));
            Connection.Save(entity);
            return entity;
        }

        /// <summary>
        /// Deletes an entity registered by <see cref="SaveTracked{T}"/>. Falls back to an identity sweep when
        /// the entity has no <c>.id</c> — see <see cref="SaveTracked{T}"/> for why that case is real.
        /// </summary>
        private void DeleteCreated<T>(T entity) where T : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<T>();

            if (metadata.HasIdProperty
                && !string.IsNullOrEmpty(metadata.IdProperty.GetEntityValue(entity)))
            {
                Connection.Delete(entity);
                return;
            }

            // No .id — the Save failed before it learned one. The row may still exist, so find it by the
            // identifying fields this test set (name/comment; the tests stamp a GUID comment precisely so a
            // leftover is attributable) and remove it. Matching only on non-empty values keeps this from
            // touching anything the test did not create.
            foreach (var candidate in FindByIdentity<T>(entity, metadata))
            {
                try { Connection.Delete(candidate); }
                catch { /* best effort — see DeleteTrackedEntities */ }
            }
        }

        private IEnumerable<T> FindByIdentity<T>(T entity, TikEntityMetadata metadata) where T : new()
        {
            var identityFields = metadata.Properties
                .Where(p => p.FieldName == "name" || p.FieldName == "comment")
                .Select(p => new { p.FieldName, Value = p.GetEntityValue(entity) })
                .Where(f => !string.IsNullOrEmpty(f.Value))
                .ToList();

            // Nothing distinguishing to match on — better to leak than to delete by guesswork.
            if (identityFields.Count == 0)
                return Enumerable.Empty<T>();

            return Connection.LoadAll<T>()
                .Where(candidate => identityFields.All(f =>
                    string.Equals(
                        metadata.Properties.First(p => p.FieldName == f.FieldName).GetEntityValue(candidate),
                        f.Value,
                        StringComparison.Ordinal)))
                .ToList();
        }

        /// <summary>
        /// Registers an already-created <paramref name="entity"/> for guaranteed deletion, for the cases
        /// where the entity is not created through <see cref="SaveTracked{T}"/>.
        /// </summary>
        protected T TrackForCleanup<T>(T entity) where T : new()
        {
            _createdEntities.Push(() => Connection.Delete(entity));
            return entity;
        }

        private void DeleteTrackedEntities()
        {
            bool reconnected = false;
            while (_createdEntities.Count > 0)
            {
                var delete = _createdEntities.Pop();
                try { delete(); }
                catch (TikCommandTrapException) { /* the router answered: already deleted by the test, or refused */ }
                catch when (!reconnected)
                {
                    // The connection failed, not the delete: a CLI read that ran out its receive timeout leaves the
                    // session out of step or closed, and every delete over it fails while the rows are still on the
                    // router (a WinBox-CLI-over-MAC timeout on CHR2 left a /user/group behind this way). Retry over a
                    // fresh connection, once per cleanup, so a router that is really gone costs one reconnect.
                    reconnected = true;
                    try { RecreateConnection(); delete(); }
                    catch { /* never mask the outcome */ }
                }
                catch { /* the fresh connection failed too — never mask the outcome */ }
            }
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (WireTraceCapture.IsEnabled)
                WireTraceCapture.MarkTest("END " + TestContext?.CurrentTestOutcome, TestContext?.TestName);
            try
            {
                DeleteTrackedEntities();
                OnCleanup();
            }
            finally
            {
                _sharedConnectionLastUsed = DateTime.UtcNow;
                if (ReuseConnectionAcrossTests)
                {
                    // A failed test may have left a live async/listen command (assert-before-CancelAndJoin)
                    // or otherwise corrupted the session — discard the shared connection so the next test
                    // starts clean. A passed test keeps the connection cached for reuse.
                    bool passed = TestContext == null || TestContext.CurrentTestOutcome == UnitTestOutcome.Passed;
                    if (!passed)
                        DisposeSharedConnection();
                }
                else
                {
                    _connection?.Dispose();
                }
                _connection = null;
            }
        }

        protected virtual void OnCleanup()
        {
            // dummy
        }

        /// <summary>
        /// Returns the cached shared connection (opening it on first use, or re-opening it if a previous
        /// test closed it or the transport changed) and points <see cref="Connection"/> at it.
        /// </summary>
        private void AcquireSharedConnection()
        {
            TikConnectionType connType = ResolveConnectionType();
            lock (_sharedConnectionLock)
            {
                bool idleTooLong = IsMacLayer(connType) && _sharedConnection != null
                    && DateTime.UtcNow - _sharedConnectionLastUsed > MacLayerIdleLimit;
                if (_sharedConnection == null || _sharedConnectionType != connType || !_sharedConnection.IsOpened || idleTooLong)
                {
                    _sharedConnection?.Dispose();
                    _sharedConnection = OpenNewConnection();
                    _sharedConnectionType = connType;
                }
                _connection = _sharedConnection;
            }
            _connection.DebugEnabled = true;
            _routerOsVersion = null;
        }

        /// <summary>Disposes the process-wide shared connection. Called from the assembly cleanup hook.</summary>
        internal static void DisposeSharedConnection()
        {
            lock (_sharedConnectionLock)
            {
                _sharedConnection?.Dispose();
                _sharedConnection = null;
            }
        }

        /// <summary>
        /// Resolves the transport type to use. Priority:
        /// 1. runsettings parameter  tik.connectionType
        /// 2. App.config key         connectionType
        /// 3. Default                Api
        /// </summary>
        protected TikConnectionType ResolveConnectionType()
        {
            string raw = null;

            // 1. runsettings / TestContext
            if (TestContext?.Properties != null && TestContext.Properties.Contains("tik.connectionType"))
                raw = TestContext.Properties["tik.connectionType"] as string;

            // 2. App.config
            if (string.IsNullOrEmpty(raw))
                raw = LabConfig.Get("connectionType");

            // 3. Default
            if (string.IsNullOrEmpty(raw))
                raw = "Api";

            return (TikConnectionType)Enum.Parse(typeof(TikConnectionType), raw, ignoreCase: true);
        }

        protected void RecreateConnection(int retryTimeoutSeconds = 20)
        {
            var conn = OpenNewConnection(retryTimeoutSeconds);
            _connection = conn;

            // In reuse mode a test that asks for a fresh connection (after Close/reboot) makes that fresh
            // connection the new shared one, so subsequent tests inherit a healthy session.
            if (ReuseConnectionAcrossTests)
            {
                lock (_sharedConnectionLock)
                {
                    if (!ReferenceEquals(_sharedConnection, conn))
                        _sharedConnection?.Dispose();
                    _sharedConnection = conn;
                    _sharedConnectionType = ResolveConnectionType();
                }
            }

            _routerOsVersion = null;
        }

        /// <summary>
        /// Opens an <b>additional</b> connection on the transport under test, for a test that must act on
        /// the router while a monitor or listen owns <see cref="Connection"/>. Caller disposes.
        /// </summary>
        /// <remarks>
        /// The CLI family emulates listen/monitor by polling a single request/reply terminal, and that
        /// worker owns the channel for as long as it runs — issuing CRUD on the same connection meanwhile
        /// is explicitly not supported (<c>CliConnectionBase.RunMonitorAsync</c>). The binary API
        /// multiplexes by tag and tolerates it, which is exactly why a one-connection listen test passes
        /// there and is a lottery over Telnet and WinBox CLI.
        /// </remarks>
        protected ITikConnection OpenSecondaryConnection() => OpenNewConnection();

        /// <summary>
        /// Creates — but does not open — a connection for the transport under test, with the MAC-layer
        /// coordinates already applied. For tests that need to drive <c>Open</c> itself (credentials,
        /// timeouts) rather than be handed a working session.
        /// </summary>
        protected ITikConnection CreateUnopenedConnection()
        {
            var connType = ResolveConnectionType();
            return LabSetup(connType).CreateUnopened(connType);
        }

        /// <summary>
        /// Where the lab router is, <b>for the transport under test</b>. The MAC-layer transports are
        /// addressed by MAC alone, with no host at all — that is what they are for, and running the suite
        /// over them any other way would leave the case they exist for untested.
        /// </summary>
        /// <remarks>
        /// Passing the host as well would work and would be slightly faster (it names the local interface
        /// instead of leaving it to be found), which is precisely why it must not be done here: every
        /// mac* run would then exercise a path an IP-less router can never take.
        /// </remarks>
        public static TikRouterAddress LabAddress(TikConnectionType connectionType)
        {
            string host = LabConfig.Get("host");
            string mac = LabConfig.Get("routerMac");

            if (!IsMacLayer(connectionType))
                return TikRouterAddress.FromHost(host);

            if (string.IsNullOrEmpty(mac))
                throw new InvalidOperationException(
                    "The MAC-layer transports run without a host address, so App.config must carry "
                    + "<add key='routerMac' value='AA:BB:CC:DD:EE:FF'/>.");

            return TikRouterAddress.FromMac(mac);
        }

        /// <summary>
        /// Whether a transport reaches the router over the MAC layer. Asked of the <b>type</b> rather than
        /// of a connection object, because the address has to be chosen before one exists.
        /// </summary>
        private static bool IsMacLayer(TikConnectionType connectionType)
            => connectionType == TikConnectionType.MacTelnet
            || connectionType == TikConnectionType.WinboxCliMac
            || connectionType == TikConnectionType.WinboxNativeMac;

        /// <summary>
        /// A <see cref="TikConnectionSetup"/> for the lab router carrying everything this suite's
        /// connections need: the address for the transport, the credentials, and permission to accept the
        /// CHR's self-signed certificate.
        /// </summary>
        public static TikConnectionSetup LabSetup(TikConnectionType connectionType)
            => new TikConnectionSetup(
                LabAddress(connectionType),
                LabConfig.Get("user"),
                LabConfig.Get("pass") ?? "")
            {
                // Since 4.0 an invalid certificate is rejected by default and the CHR presents a
                // self-signed one, so apissl/restssl only connect because this says so, out loud, in one
                // place. A lab opts in; it does not inherit "encrypted but unauthenticated" from a default.
                AllowInvalidCertificate = true,
            };

        /// <summary>
        /// The two things every connection in this suite needs before it opens: the router MAC (MAC-layer
        /// transports) and permission to accept the lab router's certificate (TLS transports).
        /// </summary>
        /// <remarks>
        /// Since 4.0 an invalid certificate is rejected by default, and the CHR under test presents a
        /// self-signed one — so <c>apissl</c>/<c>restssl</c> only connect because this says so, out loud, in
        /// one place. That is the intended shape of the migration: a lab opts in, it does not inherit
        /// "encrypted but unauthenticated" from a default.
        /// </remarks>
        public static void ApplyLabPolicy(ITikConnection conn)
        {
            ApplyRouterMac(conn);
            if (conn is ITikTlsConnection tls)
                tls.AllowInvalidCertificate = true;
        }

        /// <summary>Opens a brand-new connection to the router for the resolved transport, with retry.</summary>
        private ITikConnection OpenNewConnection(int retryTimeoutSeconds = 20)
        {
            TikConnectionType connType = ResolveConnectionType();
            var setup = LabSetup(connType);

            var deadline = DateTime.UtcNow.AddSeconds(retryTimeoutSeconds);
            Exception lastException;
            do
            {
                try
                {
                    var conn = setup.Create(connType);
                    conn.DebugEnabled = true;
                    return conn;
                }
                catch (TikConnectionProtocolMismatchException ex) when (ex.Message.IndexOf("has no REST API", StringComparison.Ordinal) >= 0)
                {
                    // A REST run against RouterOS 6.x (/rest arrived in 7.1) is Inconclusive, test by test, rather than
                    // red: the router has no such API, which says nothing about the library. Bound to the refusal, not to
                    // a version number.
                    Assert.Inconclusive("This router has no REST API (RouterOS 6.x); REST tests are Inconclusive on it. " + ex.Message);
                    throw;
                }
                catch (Exception ex)
                {
                    lastException = ex;
                    Thread.Sleep(1000);
                }
            } while (DateTime.UtcNow < deadline);

            throw new Exception(
                $"Could not connect to router at {setup.Address} via {connType} within {retryTimeoutSeconds}s.",
                lastException);
        }

        /// <summary>
        /// For the MAC-layer transports (MacTelnet / WinboxCliMac / WinboxNativeMac), sets the
        /// <c>RouterMac</c> from the App.config <c>routerMac</c> key so the generic suite can connect
        /// without MNDP discovery (which is environment-sensitive). No-op for IP transports.
        /// </summary>
        private static void ApplyRouterMac(ITikConnection conn)
        {
            string mac = LabConfig.Get("routerMac");
            if (string.IsNullOrEmpty(mac))
                return;

            // One test rather than three cases: a MAC-layer transport is one that says so
            // (ITikMacLayerConnection), so a new one is covered here the day it is added.
            if (conn is ITikMacLayerConnection macConn)
                macConn.RouterMac = mac;
        }

        /// <summary>
        /// Marks the test as Inconclusive when the active transport does not support the given capability.
        /// </summary>
        protected void EnsureCapability(TikConnectionCapability cap, string feature = null)
        {
            if (!_connection.Supports(cap))
            {
                string transportName = ResolveConnectionType().ToString();
                string msg = $"Transport '{transportName}' does not support {cap}"
                             + (feature != null ? $" ({feature})" : "")
                             + " — test skipped.";
                Assert.Inconclusive(msg);
            }
        }

        /// <summary>
        /// Marks the test as Inconclusive unless the active transport's low-level dialect is <b>API
        /// sentence rows</b>.
        /// </summary>
        /// <remarks>
        /// <see cref="TikConnectionCapability.RawCommand"/> says a transport has a command language of its
        /// own; it does not say WHICH, and that is deliberate. The low-level level is written in the
        /// transport's language and is the one level that is not portable: rows are API sentence words on
        /// Api/ApiSsl and RouterOS CLI text on the CLI family, so a test written in one dialect can only run
        /// where that dialect applies. Use this rather than assuming a row like <c>=address=…</c> means
        /// anything to a terminal.
        /// </remarks>
        protected void EnsureRawDialectIsApiSentences(string feature = null)
        {
            EnsureCapability(TikConnectionCapability.RawCommand, feature);

            var type = ResolveConnectionType();
            if (type != TikConnectionType.Api && type != TikConnectionType.ApiSsl)
                Assert.Inconclusive($"Transport '{type}' has a low-level dialect, but it is not API sentence "
                                    + $"rows{(feature != null ? " (" + feature + ")" : "")} — test skipped. "
                                    + "See EnsureRawDialectIsCliText for the terminal counterpart.");
        }

        /// <summary>
        /// Marks the test as Inconclusive unless the active transport's low-level dialect is <b>RouterOS CLI
        /// text</b> — the counterpart of <see cref="EnsureRawDialectIsApiSentences"/>.
        /// </summary>
        protected void EnsureRawDialectIsCliText(string feature = null)
        {
            EnsureCapability(TikConnectionCapability.RawCommand, feature);

            var type = ResolveConnectionType();
            bool cli = type == TikConnectionType.Telnet || type == TikConnectionType.Ssh
                       || type == TikConnectionType.MacTelnet || type == TikConnectionType.WinboxCli
                       || type == TikConnectionType.WinboxCliMac;
            if (!cli)
                Assert.Inconclusive($"Transport '{type}' has a low-level dialect, but it is not CLI text"
                                    + $"{(feature != null ? " (" + feature + ")" : "")} — test skipped.");
        }

        /// <summary>
        /// Blocks until <paramref name="condition"/> holds or the timeout elapses, and reports which.
        /// </summary>
        /// <remarks>
        /// Prefer this over a fixed <see cref="Thread.Sleep(int)"/> whenever a test waits on the router.
        /// A constant budget that is generous over the binary API is not generous over Telnet or a WinBox
        /// terminal, nor over an API connection on a router that has already served a few hundred tests —
        /// and that mismatch is what produces a test which passes alone and fails in the suite.
        /// This only waits *longer*; the assertion after it is unchanged, so a router that never
        /// satisfies the condition still fails the test.
        /// </remarks>
        protected static bool WaitUntil(Func<bool> condition, int timeoutSeconds = 20, int pollMs = 250)
            => WaitUntil(condition, TimeSpan.FromSeconds(timeoutSeconds), pollMs);

        /// <summary>
        /// <see cref="WaitUntil(Func{bool}, int, int)"/> with a finer budget: the drop-in for a fixed
        /// <c>Thread.Sleep(n)</c> that waited for something to arrive. With the old sleep as the budget it is never
        /// slower, and a test that reaches its assertion without the condition asserts exactly what it did before.
        /// </summary>
        protected static bool WaitUntil(Func<bool> condition, TimeSpan timeout, int pollMs = 100)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                if (condition()) return true;
                if (DateTime.UtcNow >= deadline) return false;
                Thread.Sleep(pollMs);
            }
        }

        /// <summary>
        /// Returns the RouterOS version read from /system/resource.
        /// Result is cached for the lifetime of the test (one connection).
        /// </summary>
        protected Version GetMikrotikVersion()
        {
            if (_routerOsVersion != null)
                return _routerOsVersion;

            var sentence = _connection.CreateCommand("/system/resource/print").ExecuteSingleRow();
            var raw = sentence.GetResponseField("version"); // e.g. "7.21.4 (stable)"
            var versionPart = raw.Split(' ')[0];            // "7.21.4"
            _routerOsVersion = Version.Parse(versionPart);
            return _routerOsVersion;
        }

        /// <summary>
        /// Marks the test as inconclusive when this router's release is outside the measured
        /// <c>MinRouterOs</c>/<c>MaxRouterOs</c> of <typeparamref name="TEntity"/>'s menu, or of any of
        /// <paramref name="propertyNames"/>. Prefer it to <see cref="EnsureMinRouterOsVersion"/> for a mapped menu or field:
        /// the bound is the one the lab measured, not a guessed major version.
        /// </summary>
        protected void EnsureRouterOsHas<TEntity>(params string[] propertyNames)
        {
            var version = GetMikrotikVersion();
            if (!tik4net.Objects.TikRouterOsRange.Has<TEntity>(version))
                Assert.Inconclusive($"RouterOS {version} has no {typeof(TEntity).Name} menu (its MinRouterOs/MaxRouterOs).");
            foreach (string property in propertyNames)
                if (!tik4net.Objects.TikRouterOsRange.Has<TEntity>(version, property))
                    Assert.Inconclusive($"RouterOS {version} has no {typeof(TEntity).Name}.{property} (its MinRouterOs/MaxRouterOs).");
        }

        /// <summary>
        /// Marks the test as inconclusive when the router version is below <paramref name="minimumMajor"/>.
        /// Use for features introduced in a specific major RouterOS version.
        /// </summary>
        protected void EnsureMinRouterOsVersion(int minimumMajor, string featureDescription = null)
        {
            var v = GetMikrotikVersion();
            if (v.Major < minimumMajor)
                Assert.Inconclusive(
                    $"RouterOS {minimumMajor}.x required{(featureDescription != null ? $" for {featureDescription}" : "")}; " +
                    $"router runs {v}.");
        }

        /// <summary>
        /// Marks the test as inconclusive when the router version is <paramref name="removedInMajor"/> or higher.
        /// Use for features removed in a specific major RouterOS version.
        /// </summary>
        protected void EnsureMaxRouterOsVersion(int removedInMajor, string featureDescription = null)
        {
            var v = GetMikrotikVersion();
            if (v.Major >= removedInMajor)
                Assert.Inconclusive(
                    $"Feature{(featureDescription != null ? $" '{featureDescription}'" : "")} was removed in RouterOS {removedInMajor}.x; " +
                    $"router runs {v}.");
        }

        /// <summary>
        /// True when <paramref name="ex"/> is the native WinBox M2 layer reporting that it cannot carry an
        /// operation: a handler that answers <c>getall</c>/<c>add</c> with an error status (e.g.
        /// <c>/system/health</c>, bridge-vlan <c>add</c>), or a field with no derivable M2 key. Use in a
        /// <c>catch (Exception ex) when (IsWinboxNativeUnsupported(ex))</c> to mark the test inconclusive.
        /// <para>
        /// This is deliberately bound to the ACTUAL failure (the operation is attempted and only the
        /// specific native-M2 error is tolerated) rather than a blanket transport-name skip: it only
        /// triggers on the native transport (those messages are produced nowhere else), it does NOT mask a
        /// genuine bug on that transport, and the test starts passing automatically if a future
        /// RouterOS/WinBox build adds support — no test edit needed.
        /// </para>
        /// </summary>
        protected static bool IsWinboxNativeUnsupported(Exception ex)
        {
            // A write naming a field with no M2 key reaches the caller as the API's "unknown parameter" trap, with the
            // resolution exception underneath; a catalog gap of ours looks the same, so both stay a skip here.
            if (ex is tik4net.Winbox.WinboxFieldResolutionException
                || ex.InnerException is tik4net.Winbox.WinboxFieldResolutionException)
                return true;
            return ex is TikCommandTrapException
                && ex.Message.IndexOf("WinBox native", StringComparison.OrdinalIgnoreCase) >= 0
                && ex.Message.IndexOf("returned error", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Runs <paramref name="body"/>, and marks the test Inconclusive when the native WinBox transport
        /// answers that it cannot carry the operation (see <see cref="IsWinboxNativeUnsupported"/>).
        /// </summary>
        /// <remarks>
        /// Prefer this over a capability gate whenever the operation is expected to work on every OTHER
        /// transport. It attempts the command on all of them and skips only on the transport that actually
        /// refused, so a mapping added later turns the test green with no test edit — whereas a capability
        /// gate keyed on <c>Streaming</c> skipped the sync monitor tests on ten of eleven transports and hid
        /// sync monitors dropping their inputs on the CLI and REST transports. <paramref name="feature"/> names the
        /// path in the skip message.
        /// </remarks>
        protected void SkipIfWinboxNativeCannot(string feature, Action body)
        {
            try
            {
                body();
            }
            catch (Exception ex) when (IsWinboxNativeUnsupported(ex) || IsWinboxNativeUnmappedPath(ex))
            {
                Assert.Inconclusive(
                    $"The native WinBox transport cannot carry '{feature}' on this router: {ex.Message} " +
                    "Test skipped (it runs on every other transport).");
            }
        }

        // The native transport's "this path has no M2 handler" report. It has its own exception type
        // (TikPathNotMappedException) precisely so it is never confused with the router's own
        // "no such command" — match on the type, not on message text.
        private static bool IsWinboxNativeUnmappedPath(Exception ex) => ex is TikPathNotMappedException;

        /// <summary>
        /// Marks the test as Inconclusive on the CLI-family transports, which drive a single request/reply
        /// terminal and therefore serialize commands by design.
        /// </summary>
        /// <remarks>
        /// The expectation this encodes: <b>only</b> Telnet, SSH, WinBox-CLI and WinBox-CLI-MAC have
        /// a real reason to be single-command. Everything else — API, API-SSL, REST and both native WinBox
        /// transports — must be able to run commands concurrently on one connection, because the router
        /// plainly can. A transport moving out of that list is a regression, not a limitation to accept, so
        /// this skips by naming the CLI family rather than by asking whether the transport happens to manage.
        /// </remarks>
        protected void SkipOnSingleCommandTransport()
        {
            var t = ResolveConnectionType();
            if (IsSingleCommandTransport())
                Assert.Inconclusive(
                    $"Transport '{t}' drives a single request/reply terminal and serializes commands by " +
                    "design — concurrent execution is not expected of it. Test skipped.");
        }

        /// <summary>
        /// The same list as <see cref="SkipOnSingleCommandTransport"/>, for the test that covers the
        /// serialized transports rather than skipping them: they are permitted to queue, and still have to
        /// be safe to call from several threads (the concurrency contract).
        /// </summary>
        protected bool IsSingleCommandTransport()
        {
            var t = ResolveConnectionType();
            return t == TikConnectionType.Telnet || t == TikConnectionType.Ssh
                || t == TikConnectionType.MacTelnet
                || t == TikConnectionType.WinboxCli || t == TikConnectionType.WinboxCliMac;
        }

        /// <summary>
        /// True when an async monitor delivers its rows <b>as the router produces them</b>, rather than all
        /// at once when the command ends. False only on REST.
        /// </summary>
        /// <remarks>
        /// Not a client-side property and not a limitation to accept quietly — measured on 7.23.2:
        /// RouterOS buffers a REST response until the command completes, so <c>POST /rest/ping
        /// {"address":…}</c> with no <c>count</c> receives <b>0 bytes in 8 s</b>, and <c>/rest/log/listen</c>
        /// receives 0 bytes across 30 s while 60 log lines are written. Everything else streams: the binary
        /// API natively, the CLI family via the bare interactive command form, native WinBox via the
        /// M2 monitor window. A test asserting <i>when</i> rows arrive has to branch on this; one asserting
        /// <i>that</i> they all arrive does not, and should not.
        /// <para>
        /// The second consequence matters more in a suite than in an assertion: an unfinished REST command
        /// keeps the router's REST session busy, and it survives the client aborting the socket — after
        /// abandoning a <c>count=30</c> ping at 5 s, further REST requests timed out for the remaining ~23 s.
        /// So a REST test must not leave a long monitor running behind it.
        /// </para>
        /// </remarks>
        protected bool DeliversMonitorRowsLive()
        {
            var t = ResolveConnectionType();
            return t != TikConnectionType.Rest && t != TikConnectionType.RestSsl;
        }

        /// <summary>
        /// True when the active transport is NOT the binary API — i.e. a CLI-family transport
        /// (Telnet/MACTelnet/WinBox-CLI/WinBox-CLI-MAC) or native WinBox M2. These transports go
        /// through the structured-command model rather than the binary-API sentence protocol, so they
        /// do not reproduce some binary-API response semantics (e.g. per-line !re rows from
        /// <c>/system/script/run</c>). Use to branch assertions on that difference — it is NOT a
        /// CLI/terminal property (native WinBox M2 is not a terminal), it is "not the binary API".
        /// </summary>
        protected bool IsNonApiTransport()
        {
            var t = ResolveConnectionType();
            return t == TikConnectionType.Telnet || t == TikConnectionType.MacTelnet
                || t == TikConnectionType.WinboxCli || t == TikConnectionType.WinboxCliMac
                || t == TikConnectionType.WinboxNative || t == TikConnectionType.WinboxNativeMac
                || t == TikConnectionType.Ssh;
        }

        /// <summary>
        /// Ensures the given API command path exists on the router.
        /// If not, marks the test as inconclusive with a message suggesting the required package may not be installed.
        /// </summary>
        /// <remarks>
        /// The probe is an <b>unfiltered</b> print, so do not call it on a large table. On <c>/log</c> it
        /// pulls the router's whole memory log (~1000 rows, 139 358 characters measured on 7.23.2) and blows
        /// the 30 s read budget of a MAC transport outright — the same trap that made
        /// <c>RunScript_Issue53_WillNotFail</c> look like a transport defect. For a path every
        /// RouterOS has, skip the check.
        /// </remarks>
        /// <summary>
        /// Marker every "our transport could not address the path" skip carries, so the gap can be counted
        /// across a run (<c>findstr</c>/<c>grep</c> the .trx or console output for it). Distinct from the
        /// router-refusal skip on purpose — see <see cref="EnsureCommandAvailable"/>.
        /// </summary>
        internal const string TransportGapMarker = "TRANSPORT GAP";

        /// <summary>
        /// Skips when the interface <paramref name="name"/> is not on this router. The topology keys in
        /// App.config describe one lab router; pointed at another (the RoMON target has one ethernet port, not
        /// two) a test that needs <c>testSecondInterface</c> measures nothing rather than failing.
        /// </summary>
        protected static void EnsureInterfaceExists(ITikConnection connection, string name)
        {
            if (!connection.CreateCommandAndParameters("/interface/print", "name", name).ExecuteList().Any())
                Assert.Inconclusive($"This router has no interface '{name}' — the topology keys in App.config "
                                    + "(testInterface / testSecondInterface) name another router's ports.");
        }

        protected void EnsureCommandAvailable(string commandPath)
        {
            try
            {
                // ExecuteList (not CallCommandSync) interprets !trap and throws TikNoSuchCommandException.
                // The filter names an .id no row has: the router still resolves the path (a missing menu
                // answers "no such command" before it looks at the filter), but a table answers with no
                // rows instead of all of them — the lab's mangle table is ~1 700 rows. A singleton has no
                // .id: the API and REST ignore the filter, WinBox native answers empty, and the CLI refuses
                // it — "bad parameter where" on 7.24, but "expected end of command" on 6.49 and 7.21, which
                // reads as a missing command. So any refusal of the filtered print falls back to the plain
                // one, and only the plain print's answer decides: one row on a singleton, and the same
                // exception as ever for a menu that is not there.
                try
                {
                    _connection.CreateCommandAndParameters(commandPath + "/print", ".id", "*FFFFFFFF").ExecuteList();
                }
                catch (TikCommandTrapException ex) when (!(ex is TikPathNotMappedException))
                {
                    _connection.CreateCommand(commandPath + "/print").ExecuteList();
                }
            }
            catch (TikPathNotMappedException ex)
            {
                // NOT a router fact: the transport never sent the request, because tik4net has no path →
                // handler mapping for it. Reporting this as "the package may not be installed" is how 142
                // WinBox-native skips passed for router configuration when they were our own coverage gap.
                Assert.Inconclusive(
                    $"{TransportGapMarker}: transport '{ResolveConnectionType()}' cannot address '{commandPath}' — " +
                    $"the router was never asked, and the path works on other transports. " +
                    $"This is a tik4net gap to fix, not a router limitation. Details: {ex.Message}");
            }
            catch (TikNoSuchCommandException ex)
            {
                Assert.Inconclusive(
                    $"Command '{commandPath}' is not available on this router. " +
                    $"The required RouterOS package may not be installed. Details: {ex.Message}");
            }
        }
    }
}
