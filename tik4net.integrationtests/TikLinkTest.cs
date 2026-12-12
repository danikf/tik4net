// TikLinkTest.cs — the TikLink menu tree against a live router, on every transport (TikLink v4 §8.7).
//
// What a node sends is pinned router-free: each verb is one call of the mapper verb of the same name
// (tik4net.unittests TikLinkNodeTests, TikLinkCommandTests), and the tree is held to the entities' attributes
// (LinkTreeTests). This is the half only a router answers: that each node type's verbs work end to end over each
// transport — a list, an ordered list, a singleton, the read-only nodes and the commands. StreamAsync is net10.0 only
// and this suite runs on net48, so the streams are the unit tests' and the live smoke's.

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    [TestClass]
    public class TikLinkTest : TestBase
    {
        private static string Marker() => "tik4net-link-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        // ── A list: Link.Ip.Firewall.AddressList ───────────────────────────────

        [TestMethod]
        public void AList_SavesLoadsUpdatesAndDeletes()
        {
            var list = Connection.Link.Ip.Firewall.AddressList;
            string name = Marker();

            // TEST-NET-1: documentation space, never routed. Registered before the save, as SaveTracked does.
            var row = TrackForCleanup(new FirewallAddressList { List = name, Address = "192.0.2.10", Comment = name });
            list.Save(row);
            Assert.IsFalse(string.IsNullOrEmpty(row.Id), "the add wrote the new .id onto the row");

            var loaded = list.LoadList(x => x.List == name).Single();
            Assert.AreEqual("192.0.2.10", loaded.Address.Value);
            Assert.AreEqual(row.Id, list.LoadById(row.Id).Id);
            Assert.IsTrue(list.LoadAll().Any(x => x.Id == row.Id));

            loaded.Comment = name + "-changed";
            list.Save(loaded);
            Assert.AreEqual(name + "-changed", list.LoadSingle(x => x.List == name).Comment.Value);

            list.Delete(loaded);
            Assert.IsNull(list.LoadSingleOrDefault(x => x.List == name));
        }

        [TestMethod]
        public async Task AList_AsyncVerbs()
        {
            EnsureCapability(TikConnectionCapability.AsyncCommands, "async list verbs");
            var list = Connection.Link.Ip.Firewall.AddressList;
            string name = Marker();

            var row = TrackForCleanup(new FirewallAddressList { List = name, Address = "192.0.2.11", Comment = name });
            await list.SaveAsync(row);

            var loaded = (await list.LoadListAsync(x => x.List == name)).Single();
            Assert.AreEqual(row.Id, (await list.LoadByIdAsync(row.Id)).Id);

            loaded.Comment = name + "-changed";
            await list.SaveAsync(loaded);
            Assert.AreEqual(name + "-changed", (await list.LoadSingleAsync(x => x.List == name)).Comment.Value);

            await list.DeleteByIdAsync(row.Id);
            Assert.IsNull(await list.LoadSingleOrDefaultAsync(x => x.List == name));
        }

        // ── An ordered list: Link.Ip.Firewall.Filter, in a chain of the test's own ──

        [TestMethod]
        public void AnOrderedList_Moves()
        {
            var filter = Connection.Link.Ip.Firewall.Filter;
            string chain = Marker();

            // A chain nothing jumps to, and disabled: the rules never see a packet.
            var rules = new[] { "a", "b", "c" }.Select(c => TrackForCleanup(new FirewallFilter
            {
                Chain = chain, Action = FirewallFilter.ActionType.Accept, Disabled = true, Comment = chain + "-" + c,
            })).ToList();
            foreach (var rule in rules)
                filter.Save(rule);

            string Order() => string.Join(",", filter.LoadList(x => x.Chain == chain).Select(x => x.Comment.Value.Substring(chain.Length + 1)));
            Assert.AreEqual("a,b,c", Order());

            filter.Move(rules[2], rules[0]);
            Assert.AreEqual("c,a,b", Order());

            filter.MoveToEnd(rules[2]);
            Assert.AreEqual("a,b,c", Order());
        }

        // ── A singleton: Link.System.Note ──────────────────────────────────────

        [TestMethod]
        [TestLock("/system/note")]
        public void ASingleton_LoadsAndSaves()
        {
            EnsureCommandAvailable("/system/note");
            var note = Connection.Link.System.Note;
            var original = note.LoadSingle();
            string originalText = original.Note.Value;
            string text = Marker();

            try
            {
                original.Note = text;
                note.Save(original);
                Assert.AreEqual(text, note.LoadSingle().Note.Value);
            }
            finally
            {
                var restore = note.LoadSingle();
                restore.Note = originalText;
                note.Save(restore);
            }
        }

        // ── The read-only nodes ────────────────────────────────────────────────

        [TestMethod]
        public void TheReadOnlyNodesRead()
        {
            Assert.IsFalse(string.IsNullOrEmpty(Connection.Link.System.Resource.LoadSingle().Version.Value), "a read-only singleton");
            Assert.IsTrue(Connection.Link.System.Package.LoadAll().Count > 0, "a read-only list");
            Assert.IsNotNull(Connection.Link.Ip.Firewall.Connection.LoadList(x => x.Protocol == "gre"), "a deletable list");
            Assert.IsTrue(Connection.Link.Interface.LoadList(x => x.Name == TestConstants.Interface).Count == 1, "a list that is also a parent menu");
        }

        // ── The commands ───────────────────────────────────────────────────────

        [TestMethod]
        public void Ping_Executes()
        {
            var replies = Connection.Link.Tool.Ping.Execute("127.0.0.1", 2);
            Assert.AreEqual(2, replies.Count(r => r.Host.Value == "127.0.0.1"), "one row per echo");
        }

        [TestMethod]
        public async Task Ping_ExecutesAsync()
        {
            EnsureCapability(TikConnectionCapability.AsyncCommands, "async ping");
            var replies = await Connection.Link.Tool.Ping.ExecuteAsync("127.0.0.1", 2);
            Assert.AreEqual(2, replies.Count(r => r.Host.Value == "127.0.0.1"), "one row per echo");
        }

        [TestMethod]
        public void Traceroute_Executes()
        {
            Assert.IsTrue(Connection.Link.Tool.Traceroute.Execute("127.0.0.1").Count > 0);
        }

        [TestMethod]
        public void Torch_ExecutesForItsWindow()
        {
            EnsureCapability(TikConnectionCapability.Listen, "torch");
            // Over REST and the CLI transports torch arrives as a frame every few seconds, the first after up to ~5 s.
            var started = DateTime.UtcNow;
            var rows = Connection.Link.Tool.Torch.Execute(TestConstants.Interface, TimeSpan.FromSeconds(10));
            var took = DateTime.UtcNow - started;

            Assert.IsTrue(rows.Count > 0, "torch reported nothing on " + TestConstants.Interface + " in 10 s");
            Assert.IsTrue(took < TimeSpan.FromSeconds(25), "the window did not end the torch: " + took);
        }

        [TestMethod]
        public void TheMonitorSnapshotsExecute()
        {
            Assert.AreEqual(TestConstants.Interface, Connection.Link.Interface.MonitorTraffic.Execute(TestConstants.Interface).Name.Value);
            Assert.AreEqual(TestConstants.Interface, Connection.Link.Interface.Ethernet.Monitor.Execute(TestConstants.Interface).Name.Value);
        }

        [TestMethod]
        public async Task TheMonitorSnapshotsExecuteAsync()
        {
            EnsureCapability(TikConnectionCapability.AsyncCommands, "async monitor snapshots");
            Assert.AreEqual(TestConstants.Interface, (await Connection.Link.Interface.MonitorTraffic.ExecuteAsync(TestConstants.Interface)).Name.Value);
        }
    }
}
