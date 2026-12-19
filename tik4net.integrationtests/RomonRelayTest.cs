// RomonRelayTest.cs — a router reached THROUGH another one over RoMON, written to and read back.
//
// Two lab routers: the agent is the router the whole suite talks to (host/user/pass/routerMac in App.config),
// the target is the second one (romonTarget* in App.config). The relays over /tool romon ssh may have a target of
// their own (romonSshTarget*), for an agent whose SSH client cannot reach the target: a RouterOS 7.25.0 agent and a
// RouterOS 6 target ("packet not aligned"). The lab leaves it empty, so every row relays to romonTarget*.
// Every test opens the target through the agent over
// each transport that relays (Telnet, SSH, MAC-Telnet to the agent and /tool romon ssh beyond it; the four WinBox
// transports through the agent's WinBox relay) — whatever
// transport the run selects, like MacOnlyAddressingTest, so the relay stays covered by every run.
//
// What the relay must never do is answer from the agent: a prompt shape cannot tell the two routers apart, so a
// relay that silently fell back would run every later command on the wrong router. Each test therefore checks
// the other side too — a write through the relay is looked for on the target over its own binary-API
// connection, and must be absent from the agent.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Cli;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;
using tik4net.Objects.TikSystem;
using tik4net.Objects.Tool;
using tik4net.Objects.Tool.Romon;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.LegIndependent)]
    // The chr2 profile relays from CHR2 (RouterOS 6) to CHR3 (7.x); the default one from CHR to CHR2.
    [TestCategory(TestCategories.AnyRouter)]
    // Every lock a test here needs is taken up front, in TestInitialize, with the rest of its set: an escalation in the
    // body releases the set and takes it again, and another leg's test runs in that gap. The set is:
    // - the RoMON target, exclusive. The relay writes to it, takes Safe Mode there and counts the terminal sessions on
    //   it; a run against that router (-Router chr2) would move those counts and see these rows. A run with that
    //   router as ITS agent holds it shared, so the two legs' relay tests exclude each other on it.
    // - the agent, the run's own router: shared, as every test holds it; exclusive for the tests that count its
    //   terminal sessions or fill its WinBox slots (method-level [TestLock(TestLockScope.Router)]).
    // - the agent's MAC-layer lock, for the rows that open a MAC-layer relay: a MAC leg must not talk to the agent on
    //   the MAC layer at the same time.
    // LockSpec's one order (rank, then key) takes them, so no two classes deadlock; RomonRelayLockSetTest checks the set.
    [TestLock(TestLockScope.Router, RouterHostKey = "romonTargetHost")]
    [TestLock(TestLockScope.Router, RouterHostKey = "romonSshTargetHost", WhenTransport = new[]
    {
        TikConnectionType.Telnet, TikConnectionType.Ssh, TikConnectionType.MacTelnet,
    })]
    [TestLock(TestLockAttribute.MacLayer, WhenTransport = new[]
    {
        TikConnectionType.MacTelnet, TikConnectionType.WinboxCliMac, TikConnectionType.WinboxNativeMac,
    })]
    public class RomonRelayTest : LockedTestBase
    {
        // Rows this class creates carry this list name, so a sweep can find what an interrupted run left.
        private const string TestList = "tik4net-romon";

        // The target of a relay over this agent transport: romonSshTarget* for the relays over /tool romon ssh when
        // the profile names one, romonTarget* otherwise. A test without a transport row (null) uses romonTarget*.
        private static string TargetSetting(string name, TikConnectionType? agentTransport)
            => agentTransport.HasValue && RelaysOverSsh(agentTransport.Value)
               && !string.IsNullOrEmpty(LabConfig.Get("romonSshTargetId"))
                ? LabConfig.Get("romonSshTarget" + name)
                : LabConfig.Get("romonTarget" + name);

        private static bool RelaysOverSsh(TikConnectionType agentTransport)
            => agentTransport == TikConnectionType.Telnet || agentTransport == TikConnectionType.Ssh
               || agentTransport == TikConnectionType.MacTelnet;

        private static string TargetIdFor(TikConnectionType? agentTransport) => TargetSetting("Id", agentTransport);

        // The transport of the data row being run, which picks the target for the whole test.
        private TikConnectionType? RowTransport
            => TestContext?.TestData?.OfType<TikConnectionType>().Select(t => (TikConnectionType?)t).FirstOrDefault();

        private string TargetId => TargetIdFor(RowTransport);
        private string TargetHost => TargetSetting("Host", RowTransport);
        private string TargetUser => TargetSetting("User", RowTransport);
        private string TargetPass => TargetSetting("Pass", RowTransport) ?? "";

        private static string AgentHost => LabConfig.Get("host");
        private static string AgentUser => LabConfig.Get("user");
        private static string AgentPass => LabConfig.Get("pass") ?? "";
        private static string AgentMac => LabConfig.Get("routerMac");

        private void RequireTarget()
        {
            if (string.IsNullOrEmpty(TargetId))
                Assert.Inconclusive("No romonTargetId in App.config" + (LabConfig.Profile != null ? $" for router profile '{LabConfig.Profile}'" : "")
                    + " — there is no second router to relay to.");
        }

        private void RequireTargetHost()
        {
            RequireTarget();
            if (string.IsNullOrEmpty(TargetHost))
                Assert.Inconclusive("No romonTargetHost in App.config — nothing to check a relayed write against.");
        }

        private static bool IsMacLayer(TikConnectionType transport) => TestLockAttribute.IsMacLayer(transport);

        // The agent over the MAC layer is named by its MAC as well, so no MNDP lookup is needed.
        private TikConnectionSetup RelaySetup(TikConnectionType agentTransport)
        {
            if (IsMacLayer(agentTransport) && !HoldsResource(TestLockAttribute.MacLayer))
                throw new InvalidOperationException(
                    $"{TestContext?.TestName} opens a {agentTransport} relay without the agent's MAC-layer lock: declare it "
                    + "up front (the class's WhenTransport list, or the method's own [TestLock(TestLockAttribute.MacLayer)]).");
            var agentAddress = IsMacLayer(agentTransport) && !string.IsNullOrEmpty(AgentMac)
                ? TikRouterAddress.FromHostAndMac(AgentHost, AgentMac)
                : TikRouterAddress.FromHost(AgentHost);
            return new TikConnectionSetup(TikRouterAddress.FromRomonId(TargetIdFor(agentTransport)),
                                          TargetSetting("User", agentTransport), TargetSetting("Pass", agentTransport) ?? "")
            {
                RomonAgentSetup = new TikRomonAgentSetup(agentAddress, AgentUser, AgentPass),
            };
        }

        private ITikConnection OpenRelay(TikConnectionType agentTransport)
        {
            try
            {
                return RelaySetup(agentTransport).Create(agentTransport);
            }
            catch (TikRomonRelayException ex) when (ex.Message.IndexOf("could not reach", StringComparison.Ordinal) >= 0)
            {
                // Intermittent, and not explained yet (5.0 todo): what the agent's overlay held at that moment is the
                // evidence, so it goes into the test output before the failure is reported as it was.
                Console.WriteLine("[romon] the agent's discover after 'could not reach': " + AgentDiscover());
                throw;
            }
        }

        private static string AgentDiscover()
        {
            try
            {
                using (var agent = OpenAgentDirect())
                    return string.Join("; ", agent.RomonDiscover(TimeSpan.FromSeconds(3))
                        .Select(n => n.Address.Value + " hops=" + n.Hops));
            }
            catch (Exception ex)
            {
                return "(could not ask: " + ex.Message + ")";
            }
        }

        private ITikConnection OpenTargetDirect()
            => new TikConnectionSetup(TargetHost, TargetUser, TargetPass).Create(TikConnectionType.Api);

        private static ITikConnection OpenAgentDirect()
            => new TikConnectionSetup(AgentHost, AgentUser, AgentPass).Create(TikConnectionType.Api);

        private static FirewallAddressList[] OurRows(ITikConnection connection, string comment)
            => connection.LoadList<FirewallAddressList>(
                    connection.CreateParameter("list", TestList, TikCommandParameterFormat.Filter))
                .Where(r => r.Comment == comment)
                .ToArray();

        // What an interrupted run left, on either router. Only rows on the test list are touched.
        private static void Sweep(ITikConnection connection)
        {
            foreach (var row in connection.LoadList<FirewallAddressList>(
                         connection.CreateParameter("list", TestList, TikCommandParameterFormat.Filter)).ToList())
                connection.Delete(row);
        }

        /// <summary>
        /// The relay reaches the target and says so: the connection info names it, the target answers its own
        /// RoMON id, and its identity is the one the target gives over a direct connection — not the agent's.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        [DataRow(TikConnectionType.WinboxNative)]
        [DataRow(TikConnectionType.WinboxNativeMac)]
        public void Relay_ReachesTheTarget_NotTheAgent(TikConnectionType agentTransport)
        {
            RequireTargetHost();

            string targetIdentity, agentIdentity;
            using (var direct = OpenTargetDirect())
                targetIdentity = direct.LoadSingle<SystemIdentity>().Name.Value;
            using (var agent = OpenAgentDirect())
                agentIdentity = agent.LoadSingle<SystemIdentity>().Name.Value;
            Assert.AreNotEqual(agentIdentity, targetIdentity,
                "the two lab routers share an identity, so this test could not tell them apart — rename one");

            using (var relay = OpenRelay(agentTransport))
            {
                var info = relay.GetRomonConnectionInfo();
                Assert.IsNotNull(info, "a relayed connection must describe its relay");
                Assert.AreEqual(TargetId, info.Target.RomonId, true);
                Assert.AreEqual(agentTransport, info.Agent.ConnectionType);

                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true);
                Assert.AreEqual(targetIdentity, relay.LoadSingle<SystemIdentity>().Name);
            }
        }

        /// <summary>
        /// Create, update and delete through the relay, each step checked on the target over its own API
        /// connection — and the row must never appear on the agent.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet, "192.0.2.61")]
        [DataRow(TikConnectionType.Ssh, "192.0.2.62")]
        [DataRow(TikConnectionType.MacTelnet, "192.0.2.63")]
        [DataRow(TikConnectionType.WinboxCli, "192.0.2.101")]
        [DataRow(TikConnectionType.WinboxCliMac, "192.0.2.102")]
        [DataRow(TikConnectionType.WinboxNative, "192.0.2.103")]
        [DataRow(TikConnectionType.WinboxNativeMac, "192.0.2.104")]
        public void Relay_CreateUpdateDelete_LandOnTheTarget_AndNeverOnTheAgent(TikConnectionType agentTransport,
            string address)
        {
            RequireTargetHost();
            string comment = "tik4net-romon-" + Guid.NewGuid().ToString("N").Substring(0, 8);

            using (var direct = OpenTargetDirect())
            using (var agent = OpenAgentDirect())
            {
                Sweep(direct);
                Sweep(agent);
                try
                {
                    using (var relay = OpenRelay(agentTransport))
                    {
                        var row = new FirewallAddressList { List = TestList, Address = address, Comment = comment };
                        relay.Save(row);
                        Assert.IsFalse(string.IsNullOrEmpty(row.Id), "the relayed add must return the new row's id");

                        var onTarget = OurRows(direct, comment);
                        Assert.AreEqual(1, onTarget.Length, "the relayed add must create exactly one row on the target");
                        Assert.AreEqual(row.Id, onTarget[0].Id);
                        Assert.AreEqual(address, onTarget[0].Address);
                        Assert.IsFalse(onTarget[0].Disabled == true);
                        Assert.AreEqual(0, OurRows(agent, comment).Length, "the relayed add ran on the AGENT");

                        row.Disabled = true;
                        relay.Save(row);
                        Assert.IsTrue(OurRows(direct, comment).Single().Disabled == true,
                            "the relayed set must reach the target");

                        relay.Delete(row);
                        Assert.AreEqual(0, OurRows(direct, comment).Length, "the relayed remove must reach the target");
                    }
                }
                finally
                {
                    Sweep(direct);
                    Sweep(agent);
                }
            }
        }

        /// <summary>
        /// The target ends the session (here: <c>/quit</c> typed on it). The command that ended it reports that the
        /// relay ended, the connection is closed, and nothing after it may answer from the agent.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        public void Relay_WhenTheTargetEndsTheSession_TheAgentNeverAnswers(TikConnectionType agentTransport)
        {
            RequireTarget();

            using (var relay = OpenRelay(agentTransport))
            {
                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true);

                var ended = Assert.ThrowsException<TikRomonRelayEndedException>(
                    () => ((ITikRawSentenceConnection)relay).CallCommandSync("/quit").ToList());
                Assert.IsTrue(ended.CommandMayHaveRun, "/quit was sent, and it is what ended the relay");

                string after;
                try { after = relay.LoadSingle<ToolRomon>().CurrentId.Value; }
                catch (Exception ex) when (!(ex is AssertFailedException)) { return; }   // failing is right
                Assert.AreEqual(TargetId, after, true, "a command after the relay ended answered from the agent");
            }
        }

        /// <summary>
        /// The target drops out of the RoMON overlay under an open relay (RoMON switched off on it, over its own API,
        /// and back on afterwards). The next command reports that the relay ended, within seconds rather than a whole
        /// receive timeout, and the connection is closed.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        [DataRow(TikConnectionType.WinboxNative)]
        [DataRow(TikConnectionType.WinboxNativeMac)]
        public void Relay_WhenTheTargetLeavesTheOverlay_TheConnectionCloses(TikConnectionType agentTransport)
        {
            RequireTargetHost();

            using (var target = OpenTargetDirect())
            using (var relay = OpenRelay(agentTransport))
            {
                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true);

                target.CreateCommandAndParameters("/tool/romon/set", "enabled", "no").ExecuteNonQuery();
                try
                {
                    var watch = Stopwatch.StartNew();
                    Exception thrown = null;
                    try { relay.LoadSingle<SystemIdentity>(); }
                    catch (Exception ex) { thrown = ex; }
                    // The whole exception, not just its type: a timeout's message carries what the read did receive.
                    Assert.IsInstanceOfType(thrown, typeof(TikRomonRelayEndedException),
                        $"after {watch.ElapsedMilliseconds} ms: " + (thrown?.ToString() ?? "the read answered"));
                    Assert.IsTrue(watch.ElapsedMilliseconds < 20000,
                        $"the end took {watch.ElapsedMilliseconds} ms to be noticed");
                    Assert.IsFalse(relay.IsOpened, "a relay that ended must close its connection");
                }
                finally
                {
                    target.CreateCommandAndParameters("/tool/romon/set", "enabled", "yes").ExecuteNonQuery();
                    WaitUntilTheAgentSeesTheTarget();
                }
            }
        }

        // The target is back in the agent's overlay a few seconds after RoMON comes back on; the next test's relay
        // would otherwise open into "could not reach".
        private void WaitUntilTheAgentSeesTheTarget()
        {
            var watch = Stopwatch.StartNew();
            while (AgentDiscover().IndexOf(TargetId, StringComparison.OrdinalIgnoreCase) < 0
                   && watch.ElapsedMilliseconds < 30000)
                Thread.Sleep(1000);
        }

        // ── Opening, and cancelling part-way ──────────────────────────────────
        //
        // An open through the relay is a login to the agent, two queries on its console, /tool romon ssh and a login
        // to the target — several seconds, all of it waits on a prompt. A cancel can land in any of them, and what
        // it must leave behind is nothing: no terminal on the agent still running /tool romon ssh, no session on the
        // target, and a next open that works.

        // How long after its token fired an open may still succeed: the steps after the last wait on the router.
        private const int IgnoredCancelMs = 200;

        // The target's sessions that arrived over a RoMON relay, by .id. The router marks each with by-romon (the
        // agent's RoMON id), which is what makes this test independent of whatever else is logged in at the time:
        // it looks for the row the relay itself created rather than counting rows.
        private static Dictionary<string, string> RelayedSessions(ITikConnection target)
            => target.CreateCommand("/user/active/print").ExecuteList()
                .Where(r => !string.IsNullOrEmpty(r.GetResponseFieldOrDefault("by-romon", "")))
                .ToDictionary(r => r.GetId(),
                              r => r.GetResponseFieldOrDefault("via", "") + " by-romon "
                                   + r.GetResponseFieldOrDefault("by-romon", ""));

        // Waits up to 20 s for every relayed session this test did not start with to end.
        private static string[] WaitForRelayedSessions(ITikConnection target, ICollection<string> baselineIds)
        {
            var watch = Stopwatch.StartNew();
            string[] extra;
            while ((extra = RelayedSessions(target).Where(kv => !baselineIds.Contains(kv.Key))
                        .Select(kv => kv.Value).ToArray()).Length > 0
                   && watch.ElapsedMilliseconds < 20000)
                Thread.Sleep(500);
            return extra;
        }

        // The agent's RouterOS version, for the one place where the agent's own version decides what it does
        // with a session it relayed (see the cancel test). Anything unparsable reads as current.
        private static bool AgentIsBeforeRouterOs720(ITikConnection agent)
        {
            string version = agent.CreateCommand("/system/resource/print").ExecuteScalar("version") ?? "";
            var match = System.Text.RegularExpressions.Regex.Match(version, @"^(\d+)\.(\d+)");
            return match.Success
                   && (int.Parse(match.Groups[1].Value) < 7
                       || (int.Parse(match.Groups[1].Value) == 7 && int.Parse(match.Groups[2].Value) < 20));
        }

        // Terminal sessions of this user on a router, over its own API connection (whose row is left out). Sessions
        // that arrived over RoMON are left out too: the test reaches the agent directly, and a router that is the
        // agent here is another run's RoMON target, whose WinBox relay links stay listed until their agent reaps them.
        private static string[] TerminalSessions(ITikConnection direct, string user)
            => direct.CreateCommand("/user/active/print").ExecuteList()
                .Where(r => r.GetResponseFieldOrDefault("name", "") == user
                            && r.GetResponseFieldOrDefault("via", "") != "api"
                            && string.IsNullOrEmpty(r.GetResponseFieldOrDefault("by-romon", "")))
                .Select(r => r.GetResponseFieldOrDefault("via", "") + "@" + r.GetResponseFieldOrDefault("address", ""))
                .OrderBy(v => v, StringComparer.Ordinal)
                .ToArray();

        // Sessions end when the router notices the socket went, which is not instant; waits up to 20 s for the
        // count to come back down to the baseline.
        private static string[] WaitForSessions(ITikConnection direct, string user, int baseline)
        {
            var watch = Stopwatch.StartNew();
            string[] now;
            while ((now = TerminalSessions(direct, user)).Length > baseline && watch.ElapsedMilliseconds < 20000)
                Thread.Sleep(500);
            return now;
        }

        /// <summary>
        /// OpenAsync through the relay, cancelled at points spread across a full open. Each attempt either opens
        /// or throws <see cref="OperationCanceledException"/> — never a login or relay failure — and does so
        /// promptly; afterwards neither router keeps a session the attempts started, and a new open reaches the
        /// target.
        /// </summary>
        /// <remarks>Counts the terminal sessions of the lab user on the agent, which every other leg on that router
        /// opens and closes too — so the agent is locked as well as the target.</remarks>
        [TestLock(TestLockScope.Router)]
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        public async Task Relay_OpenAsync_CancelledPartWay_LeavesNothingBehind(TikConnectionType agentTransport)
        {
            RequireTargetHost();

            using (var agent = OpenAgentDirect())
            using (var target = OpenTargetDirect())
            {
                int agentBefore = TerminalSessions(agent, AgentUser).Length;
                var relayedBefore = new HashSet<string>(RelayedSessions(target).Keys, StringComparer.OrdinalIgnoreCase);
                var setup = RelaySetup(agentTransport);

                // An open relay shows as a by-romon session on the target - otherwise the leak check at the end
                // could not see what it looks for.
                using (var relay = await setup.CreateAsync(agentTransport))
                {
                    Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true);
                    var open = RelayedSessions(target).Where(kv => !relayedBefore.Contains(kv.Key)).ToArray();
                    Assert.AreEqual(1, open.Length, "an open relay must be one new by-romon session on the target: "
                        + string.Join(", ", open.Select(kv => kv.Value)));
                }
                WaitForSessions(agent, AgentUser, agentBefore);
                // A WinBox relay's session on the target outlives the close until the agent reaps it (see the end of
                // the test): waiting for it here would only run the 20 s out.
                if (RelaysOverSsh(agentTransport))
                    WaitForRelayedSessions(target, relayedBefore);

                // A second open, timed: the cancel points are fractions of it. The first is slower (a cold agent),
                // and cancel points taken from it land after most of the warm opens are done.
                var watch = Stopwatch.StartNew();
                long full;
                using (var relay = await setup.CreateAsync(agentTransport))
                {
                    full = watch.ElapsedMilliseconds;   // the open alone; the read after it is no part of what is cancelled
                    Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true);
                }

                var log = new List<string> { $"full open {full} ms" };
                int cancelled = 0;
                foreach (double fraction in new[] { 0.05, 0.2, 0.35, 0.5, 0.65, 0.8, 0.95 })
                {
                    int delay = (int)(full * fraction);
                    using (var cts = new CancellationTokenSource(delay))
                    {
                        watch.Restart();
                        // When the open came back, opened or cancelled: what a cancel is measured by. An open that won
                        // the race goes on to a first read, which over a WinBox CLI MAC relay alone takes 4-5 s (the
                        // target's coloured echo of the first commands, 5.1 todo) and says nothing about the cancel.
                        long returned = -1;
                        try
                        {
                            using (var relay = await setup.CreateAsync(agentTransport, cts.Token))
                            {
                                long opened = returned = watch.ElapsedMilliseconds;
                                log.Add($"cancel at {delay} ms: opened in {opened} ms");
                                // An open may outrun a cancel that lands as it finishes; one that goes on to
                                // succeed long after the token fired did not look at it.
                                Assert.IsTrue(opened < delay + IgnoredCancelMs,
                                    $"cancel at {delay} ms was ignored: the open went on and succeeded at {opened} ms"
                                    + Environment.NewLine + string.Join(Environment.NewLine, log));
                                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                                    $"an open that outran its cancel at {delay} ms answered from the agent");
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            returned = watch.ElapsedMilliseconds;
                            cancelled++;
                            log.Add($"cancel at {delay} ms: cancelled after {returned} ms");
                        }
                        catch (Exception ex) when (!(ex is AssertFailedException))
                        {
                            Assert.Fail($"cancel at {delay} ms: {ex.GetType().Name} instead of a cancellation: "
                                        + ex.Message + Environment.NewLine + string.Join(Environment.NewLine, log));
                        }

                        Assert.IsTrue(returned < delay + 5000,
                            $"cancel at {delay} ms took {returned} ms to come back"
                            + Environment.NewLine + string.Join(Environment.NewLine, log));
                    }
                }

                Console.WriteLine(string.Join(Environment.NewLine, log));
                Assert.IsTrue(cancelled > 0, "no attempt was cancelled, so nothing here was tested"
                                             + Environment.NewLine + string.Join(Environment.NewLine, log));

                var agentAfter = WaitForSessions(agent, AgentUser, agentBefore);
                var relayedAfter = RelaysOverSsh(agentTransport)
                    ? WaitForRelayedSessions(target, relayedBefore)
                    : RelayedSessions(target).Where(kv => !relayedBefore.Contains(kv.Key)).Select(kv => kv.Value).ToArray();
                Assert.IsTrue(agentAfter.Length <= agentBefore,
                    "sessions left on the agent: " + string.Join(", ", agentAfter));
                if (relayedAfter.Length > 0 && !RelaysOverSsh(agentTransport))
                    // A WinBox relay's session on the target is ended by the agent, never by the client: closing the
                    // connection only closes the socket to the agent, and the agent reaps the link later — ~150 s after
                    // it died on a quiet agent, minutes later on a busy one (Docs/findings-romon.md §5, "Dead WinBox relay
                    // links hold the agent's slots"). Nothing the client does ends it sooner, so the rows still here are
                    // not the cancel's leak; what the client could leak is a session on the agent, checked above.
                    Console.WriteLine("WinBox relay: " + relayedAfter.Length
                        + " relayed session(s) on the target, left to the agent to reap: " + string.Join(", ", relayedAfter));
                else if (relayedAfter.Length > 0 && AgentIsBeforeRouterOs720(agent))
                    // A cancel that lands between the target's login and its first prompt leaves a session the
                    // agent has to end, and an agent before 7.20 does not: the terminal's /quit arrives while the
                    // target's shell is not reading yet, and nothing else tells the target the relay is over.
                    // A 7.20+ agent ends it with the console. Measured on the lab pair with the roles swapped;
                    // Docs/findings-romon.md §4, "Opening, and cancelling part-way".
                    Console.WriteLine("agent before 7.20: " + relayedAfter.Length
                        + " relayed session(s) the agent did not end: " + string.Join(", ", relayedAfter));
                else
                    Assert.AreEqual(0, relayedAfter.Length,
                        "relayed sessions left on the target: " + string.Join(", ", relayedAfter));

                using (var relay = await setup.CreateAsync(agentTransport))
                    Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                        "the open after the cancelled ones did not reach the target");
            }
        }

        // ── Idle ──────────────────────────────────────────────────────────────

        /// <summary>
        /// After 40 s of idle the relay still answers from the target on every agent transport. Telnet and SSH keep
        /// their session; an idle MAC-Telnet console is logged out by the agent, and the reconnect has to relay
        /// again before the command is resent — were it to skip that, the command would run on the agent and
        /// answer as if nothing had happened. The three idle at once, so the test costs one idle period.
        /// </summary>
        [TestMethod]
        [TestLock(TestLockAttribute.MacLayer)]   // its relays include the three MAC-layer ones
        [TestLock(TestLockScope.Router, RouterHostKey = "romonSshTargetHost")]   // and the terminal relays' target
        public void Relay_AfterIdle_StillAnswersFromTheTarget()
        {
            RequireTarget();

            var transports = new[] { TikConnectionType.Telnet, TikConnectionType.Ssh, TikConnectionType.MacTelnet,
                                     TikConnectionType.WinboxCli, TikConnectionType.WinboxCliMac,
                                     TikConnectionType.WinboxNative, TikConnectionType.WinboxNativeMac };
            var relays = transports.Select(OpenRelay).ToArray();
            try
            {
                for (int i = 0; i < relays.Length; i++)
                    Assert.AreEqual(TargetIdFor(transports[i]), relays[i].LoadSingle<ToolRomon>().CurrentId.Value, true);

                Thread.Sleep(40000);

                var results = relays.Select((relay, i) => Task.Run(() =>
                {
                    var watch = Stopwatch.StartNew();
                    try
                    {
                        string id = relay.LoadSingle<ToolRomon>().CurrentId.Value;
                        return (Transport: transports[i], Id: id, Error: (Exception)null, Ms: watch.ElapsedMilliseconds);
                    }
                    catch (Exception ex)
                    {
                        return (Transport: transports[i], Id: (string)null, Error: ex, Ms: watch.ElapsedMilliseconds);
                    }
                })).Select(t => t.Result).ToArray();

                Console.WriteLine(string.Join(Environment.NewLine, results.Select(r =>
                    $"{r.Transport}: first read after idle {r.Ms} ms" + (r.Error == null ? "" : " — " + r.Error.GetType().Name + ": " + r.Error.Message))));
                foreach (var r in results)
                {
                    Assert.IsNull(r.Error, $"{r.Transport}: the first read after idle failed: {r.Error}");
                    Assert.AreEqual(TargetIdFor(r.Transport), r.Id, true, $"{r.Transport}: after idle the relay answered from the agent");
                }
            }
            finally
            {
                foreach (var relay in relays)
                    relay.Dispose();
            }
        }

        // ── Large reads ───────────────────────────────────────────────────────
        //
        // A read through the relay crosses two terminals: the agent's, then the target's under /tool romon ssh, which
        // is 80 columns wide whatever the outer one is. What is checked is that a table far larger than a page, with
        // rows far wider than the terminal, comes back exactly as the target's own API has it — windowed, and in one
        // command.

        private const int LargeRowCount = 450;

        /// <summary>
        /// 450 rows on the target, each wider than 80 columns, read through the relay filtered and unfiltered, with
        /// the page size at 100 and at 0: every read returns exactly the rows and values the target's own API does.
        /// </summary>
        /// <remarks>
        /// A single-command read on the MAC layer may not finish — the router gives up on its own output under a
        /// large backlog, which is why paging is that transport's default. It ends one of two ways, and both are
        /// accepted at page size 0: refused as incomplete, or the router simply stopping. Measured once in ten
        /// runs, the stop is the router's: it sent 445 of the 450 rows, then only its 10 s keepalives for the whole
        /// 30 s deadline, with every byte it had sent already acknowledged and no gap in the counters
        /// (Docs/findings-romon.md §4, "Large reads"). A short answer is not accepted, anywhere.
        /// </remarks>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        [DataRow(TikConnectionType.WinboxNative)]
        [DataRow(TikConnectionType.WinboxNativeMac)]
        public void Relay_LargeRead_PagedAndWhole_MatchesTheTargetsOwnApi(TikConnectionType agentTransport)
        {
            RequireTargetHost();

            string comment = "tik4net-romon-" + Guid.NewGuid().ToString("N").Substring(0, 8)
                             + " a comment long enough that no row fits on one 80-column line of the target's terminal";

            using (var direct = OpenTargetDirect())
            {
                Sweep(direct);
                try
                {
                    for (int i = 0; i < LargeRowCount; i++)
                        direct.Save(new FirewallAddressList
                        {
                            List = TestList,
                            Address = $"198.18.{i / 250}.{i % 250 + 1}",
                            Comment = comment + " #" + i,
                        });

                    string[] expected = Describe(direct.LoadList<FirewallAddressList>(
                        direct.CreateParameter("list", TestList, TikCommandParameterFormat.Filter)));
                    Assert.AreEqual(LargeRowCount, expected.Length, "the seeding did not create every row");

                    var log = new List<string>();
                    foreach (int pageSize in new[] { 100, 0 })
                    {
                        var setup = RelaySetup(agentTransport);
                        setup.CliReadPageSize = pageSize;
                        using (var relay = setup.Create(agentTransport))
                        {
                            foreach (bool filtered in new[] { true, false })
                            {
                                string what = $"page size {pageSize}, {(filtered ? "filtered" : "whole table")}";
                                var watch = Stopwatch.StartNew();
                                string[] got;
                                try
                                {
                                    got = Describe(filtered
                                        ? relay.LoadList<FirewallAddressList>(
                                            relay.CreateParameter("list", TestList, TikCommandParameterFormat.Filter))
                                        : relay.LoadAll<FirewallAddressList>().Where(r => r.List == TestList));
                                }
                                catch (Exception ex) when (
                                    (ex is TikConnectionResponseIncompleteException || ex is TikConnectionReceiveTimeoutException)
                                    && pageSize == 0 && agentTransport == TikConnectionType.MacTelnet)
                                {
                                    // Two shapes of the same thing: the router quitting part way through an answer
                                    // the caller asked for in one command. Which one it is depends on whether it
                                    // left a prompt behind — see the remarks on this method.
                                    log.Add($"{what}: the router did not finish it, after {watch.ElapsedMilliseconds} ms — "
                                            + ex.Message);
                                    if (!relay.IsOpened)
                                        break;   // the abandoned read closed it; nothing further to read here
                                    continue;
                                }

                                log.Add($"{what}: {got.Length} rows in {watch.ElapsedMilliseconds} ms");
                                CollectionAssert.AreEqual(expected, got, what + $" differs from the target's own API: {got.Length} "
                                    + $"of its {expected.Length} rows; extra: " + string.Join(" | ", got.Except(expected).Take(3))
                                    + "; missing: " + string.Join(" | ", expected.Except(got).Take(3)));
                            }

                            // A read the router abandoned takes the connection with it: the unread tail cannot be
                            // resynchronized, so the transport closes rather than let the next command parse it.
                            // There is then no relay left to ask, and the check belongs to the runs that got one.
                            if (relay.IsOpened)
                                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                                    $"after the page-size-{pageSize} reads the relay answered from the agent");
                        }
                    }
                    Console.WriteLine(string.Join(Environment.NewLine, log));
                }
                finally
                {
                    Sweep(direct);
                }
            }
        }

        private static string[] Describe(IEnumerable<FirewallAddressList> rows)
            => rows.Select(r => r.Id + " " + r.Address + " " + r.Comment + " " + r.Disabled)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();

        // ── Listen and monitors ───────────────────────────────────────────────
        //
        // Both are polled on a CLI transport: ordinary one-shot commands reissued through the same terminal, so the
        // relay carries them like any other. What is checked is that they see the target, keep the relay on it,
        // and leave it usable when they stop.

        /// <summary>
        /// A listen through the relay reports a row added on the target, and never one added on the agent.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet, "192.0.2.73", "192.0.2.74")]
        [DataRow(TikConnectionType.Ssh, "192.0.2.75", "192.0.2.76")]
        [DataRow(TikConnectionType.MacTelnet, "192.0.2.77", "192.0.2.78")]
        [DataRow(TikConnectionType.WinboxCli, "192.0.2.105", "192.0.2.106")]
        [DataRow(TikConnectionType.WinboxCliMac, "192.0.2.107", "192.0.2.108")]
        [DataRow(TikConnectionType.WinboxNative, "192.0.2.109", "192.0.2.110")]
        [DataRow(TikConnectionType.WinboxNativeMac, "192.0.2.111", "192.0.2.112")]
        [Timeout(LockWaitAllowanceMs + 120000)]
        public void Relay_Listen_SeesTheTarget_NotTheAgent(TikConnectionType agentTransport,
            string targetAddress, string agentAddress)
        {
            RequireTargetHost();
            string comment = "tik4net-romon-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var seen = new System.Collections.Concurrent.ConcurrentQueue<FirewallAddressList>();

            using (var direct = OpenTargetDirect())
            using (var agent = OpenAgentDirect())
            {
                Sweep(direct);
                Sweep(agent);
                try
                {
                    using (var relay = OpenRelay(agentTransport))
                    {
                        var listen = CallbackRun.Start(ct => relay.LoadListenWithCallbackAsync<FirewallAddressList>(
                            row => { if (row.Comment == comment) seen.Enqueue(row); },
                            deletedId => { },
                            ct,
                            relay.CreateParameter("list", TestList, TikCommandParameterFormat.Filter)));
                        try
                        {
                            // No wait: the polled listen reads its baseline before LoadListenWithCallbackAsync returns, so a
                            // row added the moment it returns is a change against it and must be reported — through the
                            // relay that first read takes a second or more, the window this test once had to sleep out.
                            agent.Save(new FirewallAddressList { List = TestList, Address = agentAddress, Comment = comment });
                            direct.Save(new FirewallAddressList { List = TestList, Address = targetAddress, Comment = comment });

                            var deadline = DateTime.UtcNow.AddSeconds(15);
                            while (!seen.Any(r => r.Address == targetAddress) && listen.Error == null && DateTime.UtcNow < deadline)
                                System.Threading.Thread.Sleep(250);
                            System.Threading.Thread.Sleep(2000);   // a poll or two more, for a row that should not come
                        }
                        finally
                        {
                            listen.Stop();
                        }

                        Assert.IsNull(listen.Error, listen.Error?.ToString());
                        Assert.IsTrue(seen.Any(r => r.Address == targetAddress), "the listen did not report the row added on the target");
                        Assert.IsFalse(seen.Any(r => r.Address == agentAddress), "the listen reported a row added on the AGENT");
                        Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                            "after the listen stopped the relay answered from the agent");
                    }
                }
                finally
                {
                    Sweep(direct);
                    Sweep(agent);
                }
            }
        }

        /// <summary>
        /// A callback monitor (ping) through the relay delivers rows, and the relay stays on the target after it.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        [DataRow(TikConnectionType.WinboxNative)]
        [DataRow(TikConnectionType.WinboxNativeMac)]
        [Timeout(LockWaitAllowanceMs + 60000)]
        public void Relay_CallbackMonitor_DeliversRows_AndKeepsTheRelay(TikConnectionType agentTransport)
        {
            RequireTargetHost();
            var rows = new System.Collections.Concurrent.ConcurrentQueue<ToolPing>();

            using (var relay = OpenRelay(agentTransport))
            {
                var ping = CallbackRun.Start(ct => relay.LoadWithCallbackAsync<ToolPing>(
                    row => rows.Enqueue(row),
                    ct,
                    relay.CreateParameter("address", TargetHost),
                    relay.CreateParameter("count", "3")));
                try
                {
                    var deadline = DateTime.UtcNow.AddSeconds(15);
                    while (rows.Count < 3 && ping.Error == null && DateTime.UtcNow < deadline)
                        System.Threading.Thread.Sleep(250);
                }
                finally
                {
                    ping.Stop();
                }

                Assert.IsNull(ping.Error, ping.Error?.ToString());
                Assert.IsTrue(rows.Count >= 3, "expected three ping rows through the relay, got " + rows.Count);
                Assert.IsTrue(rows.All(r => r.Host == TargetHost));
                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                    "after the monitor stopped the relay answered from the agent");
            }
        }

        /// <summary>A bounded monitor read synchronously (ping count=2) through the relay returns its rows.</summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        [DataRow(TikConnectionType.WinboxNative)]
        [DataRow(TikConnectionType.WinboxNativeMac)]
        public void Relay_SyncMonitor_ReturnsRows_AndKeepsTheRelay(TikConnectionType agentTransport)
        {
            RequireTargetHost();

            using (var relay = OpenRelay(agentTransport))
            {
                var rows = relay.LoadList<ToolPing>(
                    relay.CreateParameter("address", TargetHost),
                    relay.CreateParameter("count", "2")).ToList();

                Assert.AreEqual(2, rows.Count(r => r.Host == TargetHost), "expected two ping rows through the relay");
                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                    "after the monitor the relay answered from the agent");
            }
        }

        /// <summary>
        /// A receive timeout through the relay brings the session back in step as it does on a direct terminal
        /// (CliResyncTest): the Ctrl-C and the fence go to the target through <c>/tool romon ssh</c>, and the Ctrl-C
        /// must not end the relay — the next reads answer with the target's own id, not the agent's.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        public void Relay_AfterAReceiveTimeout_StaysInStepOnTheTarget(TikConnectionType agentTransport)
        {
            RequireTarget();

            // Shortened once open: the relay's own login waits on the agent's password prompt under the same timeout.
            using (var relay = OpenRelay(agentTransport))
            {
                var normalTimeout = relay.ReceiveTimeout;
                relay.ReceiveTimeout = TimeSpan.FromSeconds(1.5);
                Assert.ThrowsException<TikConnectionReceiveTimeoutException>(
                    () => ((ITikRawSentenceConnection)relay).CallCommandSync(":put t4n-early; :delay 5s; :put t4n-late").ToList());
                // Only the command above is meant to time out: over the MAC layer and the relay the reads below take
                // longer than 1.5 s on their own.
                relay.ReceiveTimeout = normalTimeout;

                Assert.IsTrue(relay.IsOpened, "the relay was closed instead of brought back in step");
                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                    "after the timeout the relay answered from the agent, or read someone else's output");
                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true);
            }
        }

        /// <summary>
        /// A cancelled read through the relay is interrupted as on a direct terminal (D7), and the Ctrl-C reaches the target's
        /// command, not the relay: the read returns well before the command would, and the next reads answer from the target.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        public void Relay_ACancelledRead_IsInterrupted_AndStaysInStepOnTheTarget(TikConnectionType agentTransport)
        {
            RequireTarget();

            using (var relay = OpenRelay(agentTransport))
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var cmd = relay.CreateCommandAndParameters("/ping", TikCommandParameterFormat.NameValue, "address", "127.0.0.1", "count", "30");
                Assert.ThrowsException<TikCommandAbortException>(() => cmd.ExecuteListUntilDone(timeout: TimeSpan.FromSeconds(3)));
                watch.Stop();
                Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(20), "the 30 s ping was not cut short: " + watch.Elapsed);

                Assert.IsTrue(relay.IsOpened, "the Ctrl-C ended the relay");
                Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                    "after the cancel the relay answered from the agent, or read someone else's output");
            }
        }

        // ── Tab-completion ────────────────────────────────────────────────────

        /// <summary>
        /// Tab-completion through the relay lists the TARGET's menus, and the Ctrl-C that clears the line afterwards
        /// leaves the relay on the target. That Ctrl-C is typed into the agent's terminal while it runs
        /// /tool romon ssh; were it to end the relay, its answer is read and dropped by the completion, so nothing
        /// would say so — only the next command answering from the agent. Hence the id check after each call.
        /// </summary>
        /// <remarks>
        /// Tells the routers apart by a top-level menu only one of them lists (<c>app</c> and <c>openflow</c> on a
        /// 7.24 agent, neither on its 6.49 target; the other way round with a 6.49 agent and a 7.21 target);
        /// Inconclusive when the two lab routers list the same menus.
        /// </remarks>
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet)]
        [DataRow(TikConnectionType.Ssh)]
        [DataRow(TikConnectionType.MacTelnet)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        public void Relay_TabCompletion_ListsTheTarget_AndKeepsTheRelay(TikConnectionType agentTransport)
        {
            RequireTarget();

            string[] onlyOneSide;
            using (var agent = new TikConnectionSetup(AgentHost, AgentUser, AgentPass).Create(TikConnectionType.Telnet))
            using (var relay = OpenRelay(agentTransport))
            {
                var agentMenus = ((ITikCliCompletion)agent).CompleteCli("/");
                var completion = (ITikCliCompletion)relay;

                for (int call = 1; call <= 2; call++)
                {
                    var targetMenus = completion.CompleteCli("/");
                    Assert.IsTrue(targetMenus.Contains("system"), $"call {call}: no completion listing came back: "
                        + string.Join(" ", targetMenus));
                    onlyOneSide = agentMenus.Except(targetMenus).Concat(targetMenus.Except(agentMenus)).ToArray();
                    if (call == 1 && onlyOneSide.Length == 0)
                        Assert.Inconclusive("The two lab routers list the same top-level menus, so a completion cannot "
                            + "tell which of them answered.");
                    Assert.IsTrue(onlyOneSide.Length > 0, $"call {call}: the completion listed the AGENT's menus");

                    Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                        $"after completion {call} the relay answered from the agent");
                }
            }
        }

        // ── Safe Mode ─────────────────────────────────────────────────────────
        //
        // Take and release are a Ctrl+X in the live terminal, and the terminal is the AGENT's, running
        // /tool romon ssh. Whether the key reaches the target or is taken by the agent's own console is exactly
        // what cannot be seen from the relay, so each test reads /safe-mode on both routers over their own API.

        // The /safe-mode menu is RouterOS 7.18+; CHR2 runs RouterOS 6 on purpose. On a router without it the hold has
        // no reader (null), so the tests assert where it is held only where it can be read, and the effect on the
        // target always: an unroll or a close that discards the change on the target is the hold on the target.
        private static bool? SafeModeHeldOn(ITikConnection direct)
        {
            try
            {
                return direct.CreateCommand("/safe-mode/print").ExecuteList().Single()
                    .GetResponseField("enabled") == "true";
            }
            catch (TikNoSuchCommandException)
            {
                return null;
            }
        }

        // The rollback of a closed session lands on the target some time after the close: the rows still there
        // after up to 30 s.
        private static int RowsAfterRollback(ITikConnection direct, string comment, int seconds = 30)
        {
            int remaining;
            var watch = Stopwatch.StartNew();
            while ((remaining = OurRows(direct, comment).Length) > 0 && watch.ElapsedMilliseconds < seconds * 1000L)
                System.Threading.Thread.Sleep(1000);
            Console.WriteLine($"[romon] rollback after {watch.ElapsedMilliseconds} ms, {remaining} row(s) left");
            return remaining;
        }

        // At most this many WinBox sessions are opened on the agent to fill its slots; it holds 100.
        private const int MostReapSlots = 150;

        /// <summary>
        /// The rows still on the target after the agent reaped the closed WinBox relay link (see <see cref="ForceAgentReap"/>).
        /// </summary>
        private int RowsAfterForcedReap(ITikConnection direct, string comment)
        {
            // A link WinBox itself would have reaped by now goes without the expense.
            int remaining = RowsAfterRollback(direct, comment, 30);
            if (remaining == 0)
                return 0;

            RequireAgentHeldExclusive("a forced reap");
            ForceAgentReap(() => OurRows(direct, comment).Length == 0, "the rollback");
            // The rollback follows the reap within seconds; failing a reap on full slots (an agent that does not do
            // it), the locked agent is quiet, and the timed reap comes.
            return RowsAfterRollback(direct, comment, 240);
        }

        /// <summary>
        /// Makes the agent reap its dead WinBox relay links now. It reaps them on its own about 150 s after the last
        /// WinBox activity, which a parallel run never gives it — other legs keep logging in, and a reap was seen held
        /// off for 13 minutes — and at once when all of its 100 WinBox slots are taken (Docs/findings-romon.md, "Dead
        /// WinBox relay links hold the agent's slots"). So the slots are taken, until <paramref name="done"/> or a
        /// refusal. The caller holds the agent exclusive from its start (<see cref="RequireAgentHeldExclusive"/>): every other WinBox
        /// client of it is refused meanwhile.
        /// </summary>
        // A forced reap refuses every other WinBox client of the agent, and a lock taken for it mid-test would let
        // another test run in the gap, so the test declares the agent exclusive up front.
        private void RequireAgentHeldExclusive(string what)
        {
            if (!HoldsRouterExclusive())
                throw new InvalidOperationException($"{TestContext?.TestName} needs {what} on the agent without holding it "
                    + "exclusive: give the method [TestLock(TestLockScope.Router)].");
        }

        private static void ForceAgentReap(Func<bool> done, string doneName)
        {
            var held = new List<ITikConnection>();
            try
            {
                var watch = Stopwatch.StartNew();
                string stop = "the cap of " + MostReapSlots;
                while (held.Count < MostReapSlots)
                {
                    try { held.Add(OpenAgentWinbox()); }
                    catch (TikConnectionLoginException ex) { stop = "a refusal: " + ex.Message; break; }
                    if (held.Count % 10 == 0 && done()) { stop = doneName; break; }
                }
                Console.WriteLine($"[romon] forced reap: {held.Count} WinBox session(s) opened on the agent in "
                                  + $"{watch.ElapsedMilliseconds} ms, stopped by {stop}");
            }
            finally
            {
                foreach (var c in held)
                    try { c.Dispose(); } catch { /* closing: nothing left to do */ }
            }
        }

        /// <summary>
        /// Makes sure Safe Mode on the target is free, before a test takes it and after a WinBox relay held it. A closed
        /// WinBox relay link keeps its session on the target until the agent reaps it, and with the session the hold:
        /// on a RouterOS 6 target the link's rows were seen rolled back ~30 s after the close while the session and the
        /// hold stayed until the reap, and 6.x has no <c>/safe-mode</c> to read or release it with. So the hold is
        /// probed by a take and release over a direct WinBox connection, which works on any RouterOS, and a refusal
        /// is cleared by making the agent reap (see <see cref="ForceAgentReap"/>).
        /// </summary>
        private void EnsureTargetSafeModeFree()
        {
            string refusal = TryTakeAndReleaseOnTarget();
            if (refusal == null)
                return;
            Console.WriteLine("[romon] Safe Mode held on the target: " + refusal);
            RequireAgentHeldExclusive("a forced reap");
            ForceAgentReap(() => TryTakeAndReleaseOnTarget() == null, "the hold's end");
            var watch = Stopwatch.StartNew();
            while ((refusal = TryTakeAndReleaseOnTarget()) != null && watch.ElapsedMilliseconds < 240000)
                Thread.Sleep(5000);
            Assert.IsNull(refusal, "Safe Mode on the target stayed held after the agent reaped its relay links");
        }

        // null when Safe Mode on the target could be taken (and was released again); else the refusal.
        private string TryTakeAndReleaseOnTarget()
        {
            using (var target = new TikConnectionSetup(TargetHost, TargetUser, TargetPass).Create(TikConnectionType.WinboxNative))
            {
                var safeMode = (ITikSafeModeConnection)target;
                try { safeMode.SafeModeTake(); }
                catch (Exception ex) when (ex.Message.IndexOf("already held", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ex.Message;
                }
                safeMode.SafeModeRelease();
                return null;
            }
        }

        private static ITikConnection OpenAgentWinbox()
            => new TikConnectionSetup(AgentHost, AgentUser, AgentPass).Create(TikConnectionType.WinboxNative);

        // A hold left by an interrupted run blocks the next take; a release from any session clears it.
        private static void ReleaseStaleSafeMode(ITikConnection direct)
        {
            if (SafeModeHeldOn(direct) == true)
                direct.CreateCommand("/safe-mode/release").ExecuteNonQuery();
        }

        /// <summary>
        /// Safe Mode taken through the relay is held on the target, never on the agent; a change made under it and
        /// released stays on the target.
        /// </summary>
        // The agent exclusive: clearing a Safe Mode hold a WinBox relay link left on the target forces the agent to
        // reap its links, which fills its WinBox slots (EnsureTargetSafeModeFree, RowsAfterForcedReap).
        [TestLock(TestLockScope.Router)]
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet, "192.0.2.64")]
        [DataRow(TikConnectionType.Ssh, "192.0.2.65")]
        [DataRow(TikConnectionType.MacTelnet, "192.0.2.66")]
        [DataRow(TikConnectionType.WinboxCli, "192.0.2.113")]
        [DataRow(TikConnectionType.WinboxCliMac, "192.0.2.114")]
        [DataRow(TikConnectionType.WinboxNative, "192.0.2.115")]
        [DataRow(TikConnectionType.WinboxNativeMac, "192.0.2.116")]
        public void Relay_SafeMode_IsTakenAndReleasedOnTheTarget(TikConnectionType agentTransport, string address)
        {
            RequireTargetHost();
            string comment = "tik4net-romon-" + Guid.NewGuid().ToString("N").Substring(0, 8);

            using (var direct = OpenTargetDirect())
            using (var agent = OpenAgentDirect())
            {
                Sweep(direct);
                ReleaseStaleSafeMode(direct);
                ReleaseStaleSafeMode(agent);
                EnsureTargetSafeModeFree();
                try
                {
                    using (var relay = OpenRelay(agentTransport))
                    {
                        var safeMode = (ITikSafeModeConnection)relay;
                        safeMode.SafeModeTake();
                        Assert.IsTrue(safeMode.IsSafeModeHeld);
                        Assert.AreNotEqual(false, SafeModeHeldOn(direct), "Safe Mode taken through the relay is not held on the target");
                        Assert.AreNotEqual(true, SafeModeHeldOn(agent), "Safe Mode taken through the relay is held on the AGENT");

                        relay.Save(new FirewallAddressList { List = TestList, Address = address, Comment = comment });
                        safeMode.SafeModeRelease();
                        Assert.AreNotEqual(true, SafeModeHeldOn(direct), "the release through the relay did not reach the target");
                        Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                            "after the release the relay answered from the agent");
                    }
                    Assert.AreEqual(1, OurRows(direct, comment).Length, "a released change must stay on the target");
                }
                finally
                {
                    Sweep(direct);
                    ReleaseStaleSafeMode(direct);
                    ReleaseStaleSafeMode(agent);
                }
            }
        }

        /// <summary>
        /// Unroll through the relay discards the change on the target and leaves the relay open on the target.
        /// WinBox native has no unroll (it refuses <c>SafeModeUnroll</c> on a direct connection too), so it has no row.
        /// </summary>
        // The agent exclusive: clearing a Safe Mode hold a WinBox relay link left on the target forces the agent to
        // reap its links, which fills its WinBox slots (EnsureTargetSafeModeFree, RowsAfterForcedReap).
        [TestLock(TestLockScope.Router)]
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet, "192.0.2.67")]
        [DataRow(TikConnectionType.Ssh, "192.0.2.68")]
        [DataRow(TikConnectionType.MacTelnet, "192.0.2.69")]
        [DataRow(TikConnectionType.WinboxCli, "192.0.2.117")]
        [DataRow(TikConnectionType.WinboxCliMac, "192.0.2.118")]
        [Timeout(LockWaitAllowanceMs + 120000)]
        public void Relay_SafeMode_UnrollDiscardsOnTheTarget(TikConnectionType agentTransport, string address)
        {
            RequireTargetHost();
            string comment = "tik4net-romon-" + Guid.NewGuid().ToString("N").Substring(0, 8);

            using (var direct = OpenTargetDirect())
            using (var agent = OpenAgentDirect())
            {
                Sweep(direct);
                ReleaseStaleSafeMode(direct);
                ReleaseStaleSafeMode(agent);
                EnsureTargetSafeModeFree();
                try
                {
                    using (var relay = OpenRelay(agentTransport))
                    {
                        var safeMode = (ITikSafeModeConnection)relay;
                        safeMode.SafeModeTake();
                        relay.Save(new FirewallAddressList { List = TestList, Address = address, Comment = comment });
                        Assert.AreEqual(1, OurRows(direct, comment).Length, "the change must be on the target before the unroll");

                        safeMode.SafeModeUnroll();
                        Assert.IsFalse(safeMode.IsSafeModeHeld);
                        if (relay.IsOpened)
                        {
                            Assert.AreEqual(0, OurRows(direct, comment).Length, "the unroll did not discard the change on the target");
                            Assert.AreNotEqual(true, SafeModeHeldOn(direct), "Safe Mode is still held on the target after the unroll");
                            Assert.AreEqual(TargetId, relay.LoadSingle<ToolRomon>().CurrentId.Value, true,
                                "after the unroll the relay answered from the agent");
                        }
                        else
                        {
                            // A target before 7.18 has no /safe-mode/unroll: the unroll ends the session, and the
                            // target rolls back as on any close — not always before the next read.
                            Assert.AreEqual(null, SafeModeHeldOn(direct), "the relay closed on a target that has /safe-mode/unroll");
                            Assert.AreEqual(0, RowsAfterRollback(direct, comment), "the unroll did not discard the change on the target");
                        }
                    }
                }
                finally
                {
                    Sweep(direct);
                    ReleaseStaleSafeMode(direct);
                    ReleaseStaleSafeMode(agent);
                }
            }
        }

        /// <summary>
        /// Closing the relay while Safe Mode is held rolls the change back on the target — the session that held
        /// it is the relayed one, and it ends with the connection.
        /// </summary>
        // The agent exclusive: clearing a Safe Mode hold a WinBox relay link left on the target forces the agent to
        // reap its links, which fills its WinBox slots (EnsureTargetSafeModeFree, RowsAfterForcedReap).
        [TestLock(TestLockScope.Router)]
        [DataTestMethod]
        [DataRow(TikConnectionType.Telnet, "192.0.2.70")]
        [DataRow(TikConnectionType.Ssh, "192.0.2.71")]
        [DataRow(TikConnectionType.MacTelnet, "192.0.2.72")]
        [DataRow(TikConnectionType.WinboxCli, "192.0.2.121")]
        [DataRow(TikConnectionType.WinboxCliMac, "192.0.2.122")]
        [DataRow(TikConnectionType.WinboxNative, "192.0.2.123")]
        [DataRow(TikConnectionType.WinboxNativeMac, "192.0.2.124")]
        [Timeout(LockWaitAllowanceMs + 420000)]
        public void Relay_SafeMode_CloseWithoutReleaseRollsBackOnTheTarget(TikConnectionType agentTransport, string address)
        {
            RequireTargetHost();
            string comment = "tik4net-romon-" + Guid.NewGuid().ToString("N").Substring(0, 8);

            using (var direct = OpenTargetDirect())
            using (var agent = OpenAgentDirect())
            {
                Sweep(direct);
                ReleaseStaleSafeMode(direct);
                ReleaseStaleSafeMode(agent);
                EnsureTargetSafeModeFree();
                try
                {
                    using (var relay = OpenRelay(agentTransport))
                    {
                        ((ITikSafeModeConnection)relay).SafeModeTake();
                        relay.Save(new FirewallAddressList { List = TestList, Address = address, Comment = comment });
                        Assert.AreEqual(1, OurRows(direct, comment).Length, "the change must be on the target before the close");
                    }

                    // WinBox native has no terminal to /quit, and the agent ends a WinBox link's session on the target
                    // only when it reaps dead links (Docs/findings-romon.md §5, "Closing"). The rollback comes then.
                    bool reapedLater = agentTransport == TikConnectionType.WinboxNative
                                       || agentTransport == TikConnectionType.WinboxNativeMac;
                    int remaining = reapedLater ? RowsAfterForcedReap(direct, comment) : RowsAfterRollback(direct, comment);
                    Assert.AreEqual(0, remaining,
                        "closing the relay with Safe Mode held did not roll back the change on the target");
                    // The rows can roll back before the link's session ends; its hold must not reach the next test.
                    if (reapedLater)
                        EnsureTargetSafeModeFree();
                }
                finally
                {
                    // A failure above can leave a direct connection closed; its cleanup must not replace the failure.
                    try
                    {
                        Sweep(direct);
                        ReleaseStaleSafeMode(direct);
                        ReleaseStaleSafeMode(agent);
                    }
                    catch (TikConnectionNotOpenException ex)
                    {
                        Console.WriteLine("[romon] cleanup on a closed connection: " + ex.Message);
                    }
                }
            }
        }

        /// <summary>Records every trace event, its note included, as a reader of the trace would see it.</summary>
        private sealed class NoteSink : tik4net.Diagnostics.ITikWireTraceSink
        {
            private readonly System.Collections.Concurrent.ConcurrentQueue<string> _lines = new System.Collections.Concurrent.ConcurrentQueue<string>();

            public void Emit(string channel, tik4net.Diagnostics.TikWireDir dir, byte[] data, int offset, int count, string note)
                => _lines.Enqueue(channel + " " + dir + " [" + tik4net.Diagnostics.TikWireTrace.Escape(data, offset, count) + "] " + note);

            public string[] Lines => _lines.ToArray();
        }

        /// <summary>
        /// The trace of a WinBox CLI relay does not carry the target's password (security review X2). The relay traces
        /// every message it carries as a note on <c>wbx.romon</c>, before the agent session encrypts it, and the terminal
        /// open holds the password in its key 1: measured on the lab, <c>0x1=str:&lt;the password&gt;</c>. A throwaway
        /// user with a password of its own on the target, since the lab's own login has none to leak.
        /// </summary>
        [DataTestMethod]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        public void Relay_TheTraceOfTheTerminalLogin_DoesNotCarryThePassword(TikConnectionType agentTransport)
        {
            RequireTargetHost();
            string user = "t4n" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string password = "t4n-" + Guid.NewGuid().ToString("N").Substring(0, 16);

            using (var direct = OpenTargetDirect())
            {
                string id = direct.CreateCommandAndParameters("/user/add", "name", user, "group", "full", "password", password)
                    .ExecuteScalar();
                try
                {
                    var setup = RelaySetup(agentTransport);
                    var asUser = new TikConnectionSetup(setup.Address, user, password) { RomonAgentSetup = setup.RomonAgentSetup };
                    var sink = new NoteSink();
                    string answer;
                    using (tik4net.Diagnostics.TikWireTrace.Capture(sink))
                    using (var relay = asUser.Create(agentTransport))
                        answer = relay.LoadSingle<ToolRomon>().CurrentId.Value;

                    Assert.AreEqual(TargetId, answer, true, "the relay did not reach the target");
                    string[] lines = sink.Lines;
                    string terminalOpen = lines.FirstOrDefault(l => l.StartsWith("wbx.romon", StringComparison.Ordinal)
                                                                    && l.Contains("0xFF0001=u32[]:[76]") && l.Contains("0x2=str:vt102"));
                    Console.WriteLine("[romon] terminal open: " + terminalOpen);
                    Assert.IsNotNull(terminalOpen, "the trace holds no terminal open through the relay; channels seen: "
                        + string.Join(", ", lines.Select(l => l.Split(' ')[0]).Distinct()));
                    StringAssert.Contains(terminalOpen, "0x1=str:<redacted>");
                    Assert.IsFalse(lines.Any(l => l.Contains(password)), "the trace carries the target's password:\n"
                        + string.Join("\n", lines.Where(l => l.Contains(password))));
                }
                finally
                {
                    direct.CreateCommandAndParameters("/user/remove", TikSpecialProperties.Id, id).ExecuteNonQuery();
                    // The relayed session can outlive the relay on the target until the agent reaps it (findings-romon §5).
                    Assert.AreEqual(0, direct.CreateCommandAndParameters("/user/print", "name", user).ExecuteList().Count(),
                        "the throwaway user " + user + " is still on the target");
                }
            }
        }
    }
}
