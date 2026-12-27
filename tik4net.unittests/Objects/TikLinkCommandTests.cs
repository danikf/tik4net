// TikLinkCommandTests.cs — the verbs of the TikLink command nodes: Execute, ExecuteAsync, MonitorAsync and StreamAsync forward to the
// entity's helper in the mapper, so each sends what the helper sends (StreamAsync is net10.0 and runs the command as a monitor).

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.Interface;
using tik4net.Objects.Interface.Ethernet;
using tik4net.Objects.Tool;
using tik4net.Objects.Tool.Romon;
using tik4net.Objects.TikSystem;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class TikLinkCommandTests
    {
        private static TikFakeConnection Answering(string path, params Dictionary<string, string>[] rows)
        {
            var sentences = rows.Select(r => (ITikSentence)new TikFakeReSentence(r))
                .Concat(new ITikSentence[] { new TikFakeDoneSentence() }).ToList();
            return new TikFakeConnection().WithResponse(r => r.First() == path, sentences);
        }

        private static Dictionary<string, string> Row(params string[] namesAndValues)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < namesAndValues.Length; i += 2)
                d[namesAndValues[i]] = namesAndValues[i + 1];
            return d;
        }

        /// <summary>Runs the mapper's call and the node's on one router and compares what each sent and got.</summary>
        private static void AssertSameAsTheHelper<TResult>(TikFakeConnection fake, Func<ITikConnection, TResult> helper, Func<TikLink, TResult> verb,
            Func<TResult, string> show)
        {
            var expected = show(helper(fake));
            var actual = show(verb(fake.Link));

            Assert.AreEqual(2, fake.SentCommands.Count, "one command each");
            CollectionAssert.AreEqual(fake.SentCommands[0], fake.SentCommands[1]);
            Assert.AreEqual(expected, actual);
        }

        private static string Rows<T>(IEnumerable<T> rows) => string.Join("; ", rows.Select(r => r!.ToString()));

        [TestMethod]
        public void ExecuteSendsWhatTheMapperHelperSends()
        {
            AssertSameAsTheHelper(Answering("/ping", Row("host", "192.0.2.1", "time", "1ms"), Row("host", "192.0.2.1", "time", "2ms")),
                c => c.Ping("192.0.2.1", 2), l => l.Tool.Ping.Execute("192.0.2.1", 2), Rows);
            AssertSameAsTheHelper(Answering("/tool/traceroute", Row("address", "192.0.2.1")),
                c => c.Traceroute("192.0.2.1"), l => l.Tool.Traceroute.Execute("192.0.2.1"), r => Rows(r.Select(h => h.Address.Value)));
            AssertSameAsTheHelper(Answering("/tool/romon/discover", Row("address", "AA:BB:CC:DD:EE:FF", "identity", "lab")),
                c => c.RomonDiscover(), l => l.Tool.Romon.Discover.Execute(), r => Rows(r.Select(n => n.Identity.Value)));
            AssertSameAsTheHelper(Answering("/tool/romon/ping", Row("time", "1ms")),
                c => c.RomonPing("AA:BB:CC:DD:EE:FF", 1), l => l.Tool.Romon.Ping.Execute("AA:BB:CC:DD:EE:FF", 1), r => r.Count.ToString());
            AssertSameAsTheHelper(Answering("/tool/torch", Row("src-address", "192.0.2.1", "tx", "1000")),
                c => c.Torch("ether1", TimeSpan.FromSeconds(1)), l => l.Tool.Torch.Execute("ether1", TimeSpan.FromSeconds(1)), Rows);
            AssertSameAsTheHelper(Answering("/interface/ethernet/monitor", Row("name", "ether1", "status", "link-ok")),
                c => c.GetEthernetMonitorSnapshot("ether1"), l => l.Interface.Ethernet.Monitor.Execute("ether1"), m => m.Name.Value!);
            AssertSameAsTheHelper(Answering("/interface/monitor-traffic", Row("name", "ether1", "rx-bits-per-second", "1000")),
                c => c.GetInterfaceMonitorTrafficSnapshot("ether1"), l => l.Interface.MonitorTraffic.Execute("ether1"), m => m.RxBitsPerSecond.ToString());
            AssertSameAsTheHelper(Answering("/interface/pppoe-client/monitor", Row("status", "connected")),
                c => c.GetInterfacePppoeClientMonitorSnapshot("pppoe-out1"), l => l.Interface.PppoeClient.Monitor.Execute("pppoe-out1"), m => m.Status.ToString());
        }

        [TestMethod]
        public void ExecuteAsyncSendsWhatTheMapperHelperSends()
        {
            AssertSameAsTheHelper(Answering("/ping", Row("host", "192.0.2.1", "time", "1ms")),
                c => c.PingAsync("192.0.2.1", 1).GetAwaiter().GetResult(), l => l.Tool.Ping.ExecuteAsync("192.0.2.1", 1).GetAwaiter().GetResult(), Rows);
            AssertSameAsTheHelper(Answering("/tool/traceroute", Row("address", "192.0.2.1")),
                c => c.TracerouteAsync("192.0.2.1").GetAwaiter().GetResult(), l => l.Tool.Traceroute.ExecuteAsync("192.0.2.1").GetAwaiter().GetResult(),
                r => Rows(r.Select(h => h.Address.Value)));
            AssertSameAsTheHelper(Answering("/tool/romon/discover", Row("address", "AA:BB:CC:DD:EE:FF", "identity", "lab")),
                c => c.RomonDiscoverAsync().GetAwaiter().GetResult(), l => l.Tool.Romon.Discover.ExecuteAsync().GetAwaiter().GetResult(),
                r => Rows(r.Select(n => n.Identity.Value)));
            AssertSameAsTheHelper(Answering("/tool/romon/ping", Row("time", "1ms")),
                c => c.RomonPingAsync("AA:BB:CC:DD:EE:FF", 1).GetAwaiter().GetResult(), l => l.Tool.Romon.Ping.ExecuteAsync("AA:BB:CC:DD:EE:FF", 1).GetAwaiter().GetResult(),
                r => r.Count.ToString());
            AssertSameAsTheHelper(Answering("/tool/torch", Row("src-address", "192.0.2.1", "tx", "1000")),
                c => c.TorchAsync("ether1", TimeSpan.FromSeconds(5)).GetAwaiter().GetResult(),
                l => l.Tool.Torch.ExecuteAsync("ether1", TimeSpan.FromSeconds(5)).GetAwaiter().GetResult(), Rows);
            AssertSameAsTheHelper(Answering("/interface/ethernet/monitor", Row("name", "ether1")),
                c => c.GetEthernetMonitorSnapshotAsync("ether1").GetAwaiter().GetResult(),
                l => l.Interface.Ethernet.Monitor.ExecuteAsync("ether1").GetAwaiter().GetResult(), m => m.Name.Value!);
            AssertSameAsTheHelper(Answering("/interface/monitor-traffic", Row("name", "ether1", "rx-bits-per-second", "1000")),
                c => c.GetInterfaceMonitorTrafficSnapshotAsync("ether1").GetAwaiter().GetResult(),
                l => l.Interface.MonitorTraffic.ExecuteAsync("ether1").GetAwaiter().GetResult(), m => m.RxBitsPerSecond.ToString());
            AssertSameAsTheHelper(Answering("/interface/pppoe-client/monitor", Row("status", "connected")),
                c => c.GetInterfacePppoeClientMonitorSnapshotAsync("pppoe-out1").GetAwaiter().GetResult(),
                l => l.Interface.PppoeClient.Monitor.ExecuteAsync("pppoe-out1").GetAwaiter().GetResult(), m => m.Status.ToString());
        }

        // ── Commands with no entity ─────────────────────────────────────────────

        private static TikFakeConnection Done(string path)
            => new TikFakeConnection().WithResponse(r => r.First() == path, new ITikSentence[] { new TikFakeDoneSentence() });

        [DataTestMethod]
        [DataRow("/system/reboot", false)]
        [DataRow("/system/reboot", true)]
        [DataRow("/system/shutdown", false)]
        [DataRow("/system/shutdown", true)]
        public void RebootAndShutdownSendWhatTheMapperHelperSends_AndClose(string path, bool awaited)
        {
            var helper = Done(path);
            var node = Done(path);
            bool reboot = path == "/system/reboot";

            if (reboot) helper.Reboot(); else helper.Shutdown();
            var command = reboot ? node.Link.System.Reboot : node.Link.System.Shutdown;
            if (awaited) command.ExecuteAsync().GetAwaiter().GetResult(); else command.Execute();

            CollectionAssert.AreEqual(helper.SentCommands.Single(), node.SentCommands.Single());
            CollectionAssert.AreEqual(new[] { path }, node.SentCommands.Single());
            Assert.IsFalse(node.IsOpened, "the helper closes the connection, and the node is the helper");
        }

        [TestMethod]
        public void WolSendsWhatTheMapperHelperSends()
        {
            var mac = new MacAddress("AA:BB:CC:DD:EE:FF");
            var helper = Done("/tool/wol");
            var node = Done("/tool/wol");

            helper.ExecuteWol(mac, "ether1");
            helper.ExecuteWol("AA:BB:CC:DD:EE:FF");
            helper.ExecuteWolAsync(mac, "ether1").GetAwaiter().GetResult();
            helper.ExecuteWolAsync("AA:BB:CC:DD:EE:FF").GetAwaiter().GetResult();
            node.Link.Tool.Wol.Execute(mac, "ether1");
            node.Link.Tool.Wol.Execute("AA:BB:CC:DD:EE:FF");
            node.Link.Tool.Wol.ExecuteAsync(mac, "ether1").GetAwaiter().GetResult();
            node.Link.Tool.Wol.ExecuteAsync("AA:BB:CC:DD:EE:FF").GetAwaiter().GetResult();

            Assert.AreEqual(4, node.SentCommands.Count);
            for (int i = 0; i < 4; i++)
                CollectionAssert.AreEqual(helper.SentCommands[i], node.SentCommands[i]);
            CollectionAssert.AreEqual(new[] { "/tool/wol", "=mac=AA:BB:CC:DD:EE:FF", "=interface=ether1" }, node.SentCommands[0]);
            CollectionAssert.AreEqual(new[] { "/tool/wol", "=mac=AA:BB:CC:DD:EE:FF" }, node.SentCommands[1]);
        }

        [TestMethod]
        public void WolAsyncRefusesABadMacBeforeSendingAnything()
        {
            var fake = Done("/tool/wol");
            Assert.ThrowsException<ArgumentException>(() => fake.ExecuteWolAsync("not-a-mac").GetAwaiter().GetResult());
            Assert.ThrowsException<ArgumentNullException>(() => fake.ExecuteWolAsync((MacAddress)null!).GetAwaiter().GetResult());
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public void TheLambdaNodeRunsItsDelegatesOnItsConnection()
        {
            var fake = new TikFakeConnection();
            ITikConnection? ranOn = null, ranAsyncOn = null;
            CancellationToken seen = default;
            using var cts = new CancellationTokenSource();
            var node = new TikLinkCommand(fake, "/system/reboot",
                c => ranOn = c,
                (c, ct) => { ranAsyncOn = c; seen = ct; return Task.CompletedTask; });

            node.Execute();
            node.ExecuteAsync(cts.Token).GetAwaiter().GetResult();

            Assert.AreSame(fake, ranOn);
            Assert.AreSame(fake, ranAsyncOn);
            Assert.AreEqual(cts.Token, seen);
            Assert.AreEqual("/system/reboot", node.CommandPath);
        }

        [TestMethod]
        public void TheLambdaNodeGuardsItsArguments()
        {
            var fake = new TikFakeConnection();
            Action<ITikConnection> run = _ => { };
            Func<ITikConnection, CancellationToken, Task> runAsync = (_, _) => Task.CompletedTask;

            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkCommand(null!, "/system/reboot", run, runAsync));
            Assert.ThrowsException<ArgumentException>(() => new TikLinkCommand(fake, "", run, runAsync));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkCommand(fake, "/system/reboot", null!, runAsync));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkCommand(fake, "/system/reboot", run, null!));
        }

        // ── Torch, new in the mapper ───────────────────────────────────────────

        [TestMethod]
        public void TorchSendsTheInterfaceAndReturnsEveryRow()
        {
            var fake = Answering("/tool/torch", Row("src-address", "192.0.2.1", "tx", "1000", ".section", "0"), Row("tx", "1000", ".section", "0"));

            var rows = fake.Torch("ether1", TimeSpan.FromSeconds(1));

            CollectionAssert.AreEqual(new[] { "/tool/torch", "=interface=ether1" }, fake.SentCommands.Single().ToArray());
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual(1000L, rows[0].Tx.Value);
        }

        [TestMethod]
        public async Task TorchAsyncReturnsTheRowsOfItsWindow()
        {
            var fake = Answering("/tool/torch", Row("src-address", "192.0.2.1", "tx", "1000"), Row("tx", "1000"));

            var rows = await fake.TorchAsync("ether1", TimeSpan.FromSeconds(5));

            CollectionAssert.AreEqual(new[] { "/tool/torch", "=interface=ether1" }, fake.SentCommands.Single().ToArray());
            Assert.AreEqual(2, rows.Count);
        }

        [TestMethod]
        public async Task TorchAsyncEndsWithTheCallersCancellation()
        {
            var fake = Answering("/tool/torch", Row("tx", "1000"));
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                try
                {
                    await fake.TorchAsync("ether1", TimeSpan.FromSeconds(5), cts.Token);
                    Assert.Fail("a cancelled token did not stop TorchAsync");
                }
                catch (OperationCanceledException)
                {
                }
            }
        }

        [TestMethod]
        public void TorchRefusesAMissingInterfaceBeforeSendingAnything()
        {
            var fake = new TikFakeConnection();
            Assert.ThrowsException<ArgumentException>(() => fake.Torch("", TimeSpan.FromSeconds(1)));
            Assert.ThrowsException<ArgumentException>(() => { fake.TorchAsync("", TimeSpan.FromSeconds(1)); });
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        // ── MonitorAsync ────────────────────────────────────────────────────────

        /// <summary>Runs the mapper's monitor and the node's on one router: each sends <paramref name="expected"/> and hands over every row.</summary>
        private static async Task AssertMonitorsAsTheHelper<T>(TikFakeConnection fake, string expected,
            Func<ITikConnection, Action<T>, Task> helper, Func<TikLink, Action<T>, Task> verb)
        {
            var rows = new List<T>();
            await helper(fake, rows.Add);
            Assert.AreEqual(1, rows.Count, expected + ": the helper's rows");
            await verb(fake.Link, rows.Add);
            Assert.AreEqual(2, rows.Count, expected + ": the node's rows");

            Assert.AreEqual(2, fake.SentCommands.Count, "one command each");
            Assert.AreEqual(expected, string.Join(" ", fake.SentCommands[0]));
            Assert.AreEqual(expected, string.Join(" ", fake.SentCommands[1]));
            Assert.AreEqual(rows[0]!.ToString(), rows[1]!.ToString());
        }

        [TestMethod]
        public async Task MonitorAsyncRunsTheCommandOpenEnded_AsTheMapperHelperDoes()
        {
            // No "once" and no count: the command runs until the token stops it.
            var none = CancellationToken.None;
            await AssertMonitorsAsTheHelper<ToolPing>(Answering("/ping", Row("host", "192.0.2.1", "time", "1ms")), "/ping =address=192.0.2.1",
                (c, onRow) => c.PingMonitorAsync("192.0.2.1", onRow, none), (l, onRow) => l.Tool.Ping.MonitorAsync("192.0.2.1", onRow, none));
            await AssertMonitorsAsTheHelper<ToolPing>(Answering("/ping", Row("host", "192.0.2.1", "time", "1ms")), "/ping =address=192.0.2.1 =count=1",
                (c, onRow) => c.PingMonitorAsync("192.0.2.1", 1, onRow), (l, onRow) => l.Tool.Ping.MonitorAsync("192.0.2.1", 1, onRow));
            await AssertMonitorsAsTheHelper<ToolTraceroute>(Answering("/tool/traceroute", Row("address", "192.0.2.1")), "/tool/traceroute =address=192.0.2.1",
                (c, onRow) => c.TracerouteMonitorAsync("192.0.2.1", onRow, none), (l, onRow) => l.Tool.Traceroute.MonitorAsync("192.0.2.1", onRow, none));
            await AssertMonitorsAsTheHelper<EthernetMonitor>(Answering("/interface/ethernet/monitor", Row("name", "ether1")), "/interface/ethernet/monitor =numbers=ether1",
                (c, onRow) => c.EthernetMonitorAsync("ether1", onRow, none), (l, onRow) => l.Interface.Ethernet.Monitor.MonitorAsync("ether1", onRow, none));
            await AssertMonitorsAsTheHelper<InterfaceMonitorTraffic>(Answering("/interface/monitor-traffic", Row("name", "ether1")), "/interface/monitor-traffic =interface=ether1",
                (c, onRow) => c.InterfaceMonitorTrafficAsync("ether1", onRow, none), (l, onRow) => l.Interface.MonitorTraffic.MonitorAsync("ether1", onRow, none));
            await AssertMonitorsAsTheHelper<InterfacePppoeClientMonitor>(Answering("/interface/pppoe-client/monitor", Row("status", "connected")), "/interface/pppoe-client/monitor =numbers=pppoe-out1",
                (c, onRow) => c.InterfacePppoeClientMonitorAsync("pppoe-out1", onRow, none), (l, onRow) => l.Interface.PppoeClient.Monitor.MonitorAsync("pppoe-out1", onRow, none));
        }

        private static TikFakeConnection TwoInterfaces(string path)
            => Answering(path, Row("name", "ether2", "rx-bits-per-second", "2"), Row("name", "ether1", "rx-bits-per-second", "1"));

        [TestMethod]
        public async Task TheInterfaceMonitorsTakeSeveralInterfacesInOneCommand()
        {
            var ct = CancellationToken.None;
            string[] two = { "ether2", "ether1" };
            const string TrafficPath = "/interface/monitor-traffic", EthernetPath = "/interface/ethernet/monitor";

            async Task Check<T>(string path, string sent, Func<TikFakeConnection, Task<IEnumerable<T>>> call, Func<T, string?> name)
            {
                var fake = TwoInterfaces(path);
                var rows = await call(fake);
                Assert.AreEqual("ether2,ether1", string.Join(",", rows.Select(name)));
                Assert.AreEqual(path + sent, string.Join(" ", fake.SentCommands.Single()));
            }

            async Task Traffic(string sent, Func<TikFakeConnection, Task<IEnumerable<InterfaceMonitorTraffic>>> call)
                => await Check(TrafficPath, " =interface=ether2,ether1" + sent, call, r => r.Name.Value);
            async Task Ethernet(string sent, Func<TikFakeConnection, Task<IEnumerable<EthernetMonitor>>> call)
                => await Check(EthernetPath, " =numbers=ether2,ether1" + sent, call, r => r.Name.Value);

            const string Once = " =once=";
            await Traffic(Once, c => Task.FromResult<IEnumerable<InterfaceMonitorTraffic>>(c.GetInterfaceMonitorTrafficSnapshots("ether2", "ether1")));
            await Traffic(Once, async c => await c.GetInterfaceMonitorTrafficSnapshotsAsync("ether2", "ether1"));
            await Traffic(Once, async c => await c.GetInterfaceMonitorTrafficSnapshotsAsync(ct, two));
            await Traffic(Once, c => Task.FromResult<IEnumerable<InterfaceMonitorTraffic>>(c.Link.Interface.MonitorTraffic.Execute("ether2", "ether1")));
            await Traffic(Once, async c => await c.Link.Interface.MonitorTraffic.ExecuteAsync("ether2", "ether1"));
            await Traffic(Once, async c => await c.Link.Interface.MonitorTraffic.ExecuteAsync(ct, "ether2", "ether1"));
            await Traffic("", c => Collect<InterfaceMonitorTraffic>(onRow => c.InterfaceMonitorTrafficAsync(two, onRow, ct)));
            await Traffic("", c => Collect<InterfaceMonitorTraffic>(onRow => c.Link.Interface.MonitorTraffic.MonitorAsync(two, onRow, ct)));

            await Ethernet(Once, c => Task.FromResult<IEnumerable<EthernetMonitor>>(c.GetEthernetMonitorSnapshots("ether2", "ether1")));
            await Ethernet(Once, async c => await c.GetEthernetMonitorSnapshotsAsync("ether2", "ether1"));
            await Ethernet(Once, async c => await c.GetEthernetMonitorSnapshotsAsync(ct, two));
            await Ethernet(Once, c => Task.FromResult<IEnumerable<EthernetMonitor>>(c.Link.Interface.Ethernet.Monitor.Execute("ether2", "ether1")));
            await Ethernet(Once, async c => await c.Link.Interface.Ethernet.Monitor.ExecuteAsync("ether2", "ether1"));
            await Ethernet(Once, async c => await c.Link.Interface.Ethernet.Monitor.ExecuteAsync(ct, "ether2", "ether1"));
            await Ethernet("", c => Collect<EthernetMonitor>(onRow => c.EthernetMonitorAsync(two, onRow, ct)));
            await Ethernet("", c => Collect<EthernetMonitor>(onRow => c.Link.Interface.Ethernet.Monitor.MonitorAsync(two, onRow, ct)));

#if NET8_0_OR_GREATER
            await Traffic("", async c => await ToListAsync(c.InterfaceMonitorTrafficStreamAsync(two, ct)));
            await Traffic("", async c => await ToListAsync(c.Link.Interface.MonitorTraffic.StreamAsync(two, ct)));
            await Ethernet("", async c => await ToListAsync(c.EthernetMonitorStreamAsync(two, ct)));
            await Ethernet("", async c => await ToListAsync(c.Link.Interface.Ethernet.Monitor.StreamAsync(two, ct)));
#endif
        }

        private static async Task<IEnumerable<T>> Collect<T>(Func<Action<T>, Task> monitor)
        {
            var rows = new List<T>();
            await monitor(row => { lock (rows) rows.Add(row); });
            return rows;
        }

        [TestMethod]
        public void OneInterfaceName_IsStillTheOneRowForm()
        {
            var fake = Answering("/interface/monitor-traffic", Row("name", "ether1"));
            InterfaceMonitorTraffic one = fake.Link.Interface.MonitorTraffic.Execute("ether1");
            IList<InterfaceMonitorTraffic> list = fake.Link.Interface.MonitorTraffic.Execute(new[] { "ether1" });

            Assert.AreEqual(one.Name.Value, list.Single().Name.Value);
        }

        [TestMethod]
        public void AListOfInterfacesTheRouterWouldMisread_IsRefusedBeforeSendingAnything()
        {
            var fake = new TikFakeConnection();
            var ct = CancellationToken.None;
            foreach (var names in new[] { null!, new string[0], new[] { "ether1", "" }, new[] { "ether1", null! }, new[] { "ether1,ether2" } })
                foreach (var call in new Action[]
                         {
                             () => fake.GetInterfaceMonitorTrafficSnapshots(names),
                             () => { fake.GetInterfaceMonitorTrafficSnapshotsAsync(names); },
                             () => { fake.InterfaceMonitorTrafficAsync(names, _ => { }, ct); },
                             () => fake.GetEthernetMonitorSnapshots(names),
                             () => { fake.GetEthernetMonitorSnapshotsAsync(names); },
                             () => { fake.EthernetMonitorAsync(names, _ => { }, ct); },
#if NET8_0_OR_GREATER
                             () => { fake.InterfaceMonitorTrafficStreamAsync(names, ct); },
                             () => { fake.EthernetMonitorStreamAsync(names, ct); },
#endif
                         })
                {
                    try { call(); }
                    catch (ArgumentException ex) { Assert.AreEqual("interfaceNames", ex.ParamName); continue; }
                    Assert.Fail("accepted: " + (names == null ? "null" : string.Join("|", names)));
                }
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public void AMonitorRefusesAMissingArgumentAtTheCall_BeforeSendingAnything()
        {
            var fake = new TikFakeConnection();
            var none = CancellationToken.None;
            foreach (var call in new Action[]
                     {
                         () => { fake.PingMonitorAsync("", _ => { }, none); },
                         () => { fake.PingMonitorAsync("", 1, _ => { }); },
                         () => { fake.PingMonitorAsync((ToolPingOptions)null!, _ => { }, none); },
                         () => { fake.PingMonitorAsync("192.0.2.1", null!, none); },
                         () => { fake.TracerouteMonitorAsync("", _ => { }, none); },
                         () => { fake.TracerouteMonitorAsync((ToolTracerouteOptions)null!, _ => { }, none); },
                         () => { fake.TracerouteMonitorAsync("192.0.2.1", null!, none); },
                         () => { fake.EthernetMonitorAsync("", _ => { }, none); },
                         () => { fake.EthernetMonitorAsync("ether1", null!, none); },
                         () => { fake.InterfaceMonitorTrafficAsync("", _ => { }, none); },
                         () => { fake.InterfaceMonitorTrafficAsync("ether1", null!, none); },
                         () => { fake.InterfacePppoeClientMonitorAsync("", _ => { }, none); },
                         () => { fake.InterfacePppoeClientMonitorAsync("pppoe-out1", null!, none); },
                     })
            {
                try { call(); Assert.Fail("a missing argument was accepted"); }
                catch (ArgumentException) { }   // ArgumentNullException is one
            }
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public void MonitorAsyncIsRefusedAtTheCallWithoutListen()
        {
            var fake = Answering("/ping", Row("host", "192.0.2.1"));
            fake.WithCapabilities(fake.Capabilities & ~TikConnectionCapability.Listen);

            Assert.ThrowsException<TikConnectionCapabilityNotSupportedException>(() => { fake.Link.Tool.Ping.MonitorAsync("192.0.2.1", 1, _ => { }); });
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

#if NET8_0_OR_GREATER
        // ── StreamAsync, net10.0 ────────────────────────────────────────────────

        private static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> source)
        {
            var list = new List<T>();
            await foreach (var item in source)
                list.Add(item);
            return list;
        }

        [TestMethod]
        public async Task StreamAsyncRunsTheCommandOpenEnded()
        {
            // No duration and no "once": torch and the monitors run until the caller stops them; ping runs to its count.
            var ping = Answering("/ping", Row("host", "192.0.2.1", "time", "1ms"), Row("host", "192.0.2.1", "time", "2ms"));
            Assert.AreEqual(2, (await ToListAsync(ping.Link.Tool.Ping.StreamAsync("192.0.2.1", 2))).Count);
            CollectionAssert.AreEqual(new[] { "/ping", "=address=192.0.2.1", "=count=2" }, ping.SentCommands.Single().ToArray());

            var torch = Answering("/tool/torch", Row("tx", "1000"));
            Assert.AreEqual(1, (await ToListAsync(torch.Link.Tool.Torch.StreamAsync("ether1"))).Count);
            CollectionAssert.AreEqual(new[] { "/tool/torch", "=interface=ether1" }, torch.SentCommands.Single().ToArray());

            var ethernet = Answering("/interface/ethernet/monitor", Row("name", "ether1"));
            Assert.AreEqual("ether1", (await ToListAsync(ethernet.Link.Interface.Ethernet.Monitor.StreamAsync("ether1"))).Single().Name.Value);
            CollectionAssert.AreEqual(new[] { "/interface/ethernet/monitor", "=numbers=ether1" }, ethernet.SentCommands.Single().ToArray());

            var traffic = Answering("/interface/monitor-traffic", Row("name", "ether1"));
            await ToListAsync(traffic.Link.Interface.MonitorTraffic.StreamAsync("ether1"));
            CollectionAssert.AreEqual(new[] { "/interface/monitor-traffic", "=interface=ether1" }, traffic.SentCommands.Single().ToArray());

            var pppoe = Answering("/interface/pppoe-client/monitor", Row("status", "connected"));
            await ToListAsync(pppoe.Link.Interface.PppoeClient.Monitor.StreamAsync("pppoe-out1"));
            CollectionAssert.AreEqual(new[] { "/interface/pppoe-client/monitor", "=numbers=pppoe-out1" }, pppoe.SentCommands.Single().ToArray());
        }

        /// <summary>Streams the mapper's helper and the node's verb on one router and compares what each sent and got.</summary>
        private static async Task AssertStreamsAsTheHelper<T>(TikFakeConnection fake, Func<ITikConnection, IAsyncEnumerable<T>> helper,
            Func<TikLink, IAsyncEnumerable<T>> verb)
        {
            var expected = Rows(await ToListAsync(helper(fake)));
            var actual = Rows(await ToListAsync(verb(fake.Link)));

            Assert.AreEqual(2, fake.SentCommands.Count, "one command each");
            CollectionAssert.AreEqual(fake.SentCommands[0], fake.SentCommands[1]);
            Assert.AreEqual(expected, actual);
        }

        [TestMethod]
        public async Task StreamAsyncStreamsWhatTheMapperHelperStreams()
        {
            await AssertStreamsAsTheHelper(Answering("/ping", Row("host", "192.0.2.1", "time", "1ms")),
                c => c.PingStreamAsync("192.0.2.1"), l => l.Tool.Ping.StreamAsync("192.0.2.1"));
            await AssertStreamsAsTheHelper(Answering("/ping", Row("host", "192.0.2.1", "time", "1ms")),
                c => c.PingStreamAsync("192.0.2.1", 1), l => l.Tool.Ping.StreamAsync("192.0.2.1", 1));
            await AssertStreamsAsTheHelper(Answering("/tool/traceroute", Row("address", "192.0.2.1")),
                c => c.TracerouteStreamAsync("192.0.2.1"), l => l.Tool.Traceroute.StreamAsync("192.0.2.1"));
            await AssertStreamsAsTheHelper(Answering("/tool/torch", Row("tx", "1000")),
                c => c.TorchStreamAsync("ether1"), l => l.Tool.Torch.StreamAsync("ether1"));
            await AssertStreamsAsTheHelper(Answering("/interface/ethernet/monitor", Row("name", "ether1")),
                c => c.EthernetMonitorStreamAsync("ether1"), l => l.Interface.Ethernet.Monitor.StreamAsync("ether1"));
            await AssertStreamsAsTheHelper(Answering("/interface/monitor-traffic", Row("name", "ether1")),
                c => c.InterfaceMonitorTrafficStreamAsync("ether1"), l => l.Interface.MonitorTraffic.StreamAsync("ether1"));
            await AssertStreamsAsTheHelper(Answering("/interface/pppoe-client/monitor", Row("status", "connected")),
                c => c.InterfacePppoeClientMonitorStreamAsync("pppoe-out1"), l => l.Interface.PppoeClient.Monitor.StreamAsync("pppoe-out1"));
        }

        [TestMethod]
        public void TorchStreamAsyncRefusesAMissingInterfaceBeforeSendingAnything()
        {
            var fake = new TikFakeConnection();
            Assert.ThrowsException<ArgumentException>(() => fake.TorchStreamAsync(""));
            Assert.ThrowsException<ArgumentException>(() => fake.Link.Tool.Torch.StreamAsync(""));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public void StreamAsyncIsRefusedAtTheCallWithoutListen()
        {
            var fake = Answering("/ping", Row("host", "192.0.2.1"));
            fake.WithCapabilities(fake.Capabilities & ~TikConnectionCapability.Listen);

            Assert.ThrowsException<TikConnectionCapabilityNotSupportedException>(() => fake.Link.Tool.Ping.StreamAsync("192.0.2.1", 1));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public async Task AStreamedRowIsTracked()
        {
            var fake = Answering("/ping", Row("host", "192.0.2.1"));
            var row = (await ToListAsync(fake.Link.Tool.Ping.StreamAsync("192.0.2.1", 1))).Single();
            Assert.IsFalse(fake.ChangeTracker().HasChanges(row, TikEntityMetadataCache.GetMetadata<ToolPing>()));
        }
#endif
    }
}
