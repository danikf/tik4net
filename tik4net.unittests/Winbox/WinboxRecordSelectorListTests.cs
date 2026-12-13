using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    /// <summary>
    /// The rows a write or an action runs on, named the ways the binary API accepts: <c>.id</c>, <c>numbers</c> or
    /// <c>number</c>, each holding one element or a comma-separated list of them, every element a <c>*HEX</c> handle, a
    /// decimal print position or a row name.
    /// </summary>
    /// <remarks>
    /// Measured on 7.25.3 over the API (2026-12-14, Docs/winbox-native-m2-protocol.md §25.5): <c>set</c>, <c>remove</c>,
    /// <c>enable</c>, <c>disable</c>, <c>comment</c> and <c>move</c> take a list under <c>.id</c> or <c>numbers</c> and act
    /// on every row; an element that names no row fails the whole command before any row changes; <c>.id</c> is an alias
    /// of the command's selector, the last one given winning; a list under <c>number</c> is refused. M2 has no request
    /// that names several rows — a <c>u32[]</c> <c>.id</c> is "object doesn't exist" — so native sends one request per
    /// row, as webfig's Enable/Disable/Remove buttons do. Before this native read <c>numbers</c> on <c>move</c> only and
    /// refused every list as "no such item".
    /// </remarks>
    [TestClass]
    [DoNotParallelize]
    public class WinboxRecordSelectorListTests
    {
        private const string QueueWindows =
            "[{name:'Queues',c:[{name:'Simple Queue',title:'Simple Queues',type:'map',path:[ 23,1 ],ordered:1,c:[" +
            "{name:'Name',type:'string',id:'s10006'},{name:'Target',type:'string',id:'s10007'}]}]}]";

        private static byte[][] QueueRow(int id, string name)
            => new[] { M2Message.U32Sys(WinboxM2Protocol.RecordKey.Id, id), M2Message.StringSys(0x10006, name) };

        // Rows in print order: *1 "q-a", *2 "q-b", *3 "q-c".
        private static NativeConnectionHarness QueueHarness()
        {
            var h = new NativeConnectionHarness(QueueWindows);
            h.Answer = req => NativeConnectionHarness.CommandOf(req) == WinboxM2Protocol.Command.GetAll
                ? NativeConnectionHarness.RecordsReply(req, QueueRow(1, "q-a"), QueueRow(2, "q-b"), QueueRow(3, "q-c"))
                : NativeConnectionHarness.ReplyTo(req);
            return h;
        }

        private static long[] TargetsOf(NativeConnectionHarness h, int command)
            => h.RequestsWithCommand(command).Select(r => Convert.ToInt64(r[WinboxM2Protocol.RecordKey.Id].Value)).ToArray();

        private static void Run(NativeConnectionHarness h, string command, params string[] nameValues)
            => h.Connection.CreateCommandAndParameters(command, nameValues).ExecuteNonQuery();

        [DataTestMethod]
        [DataRow(".id", "*1,*3", new long[] { 1, 3 }, DisplayName = ".id list of handles")]
        [DataRow(".id", "*3,*1", new long[] { 3, 1 }, DisplayName = ".id list keeps the caller's order")]
        [DataRow("numbers", "*1,*3", new long[] { 1, 3 }, DisplayName = "numbers list of handles")]
        [DataRow("numbers", "*2", new long[] { 2 }, DisplayName = "numbers, one handle")]
        [DataRow("numbers", "q-c,0", new long[] { 3, 1 }, DisplayName = "numbers: a name and a position")]
        [DataRow("numbers", "0,q-c,*2", new long[] { 1, 3, 2 }, DisplayName = "numbers: position, name and handle mixed")]
        [DataRow(".id", "1", new long[] { 2 }, DisplayName = ".id decimal is a print position")]
        [DataRow(".id", "*2,*2", new long[] { 2 }, DisplayName = "a row named twice is written once")]
        public void ASet_RunsOnEveryRowTheSelectorNames(string selector, string value, long[] expected)
        {
            using (var h = QueueHarness())
            {
                Run(h, "/queue/simple/set", selector, value, "target", "192.168.4.250");
                CollectionAssert.AreEqual(expected, TargetsOf(h, WinboxM2Protocol.Command.Set));
                Assert.IsTrue(h.RequestsWithCommand(WinboxM2Protocol.Command.Set).All(r => r.ContainsKey(0x10007)),
                    "every row's request carries the value");
            }
        }

        [TestMethod]
        public void TheLastSelectorGiven_Wins()
        {
            using (var h = QueueHarness())
            {
                Run(h, "/queue/simple/set", ".id", "*1", "numbers", "*3", "target", "192.168.4.250");
                CollectionAssert.AreEqual(new long[] { 3 }, TargetsOf(h, WinboxM2Protocol.Command.Set));
            }
        }

        [DataTestMethod]
        [DataRow("disable", DisplayName = "disable")]
        [DataRow("enable", DisplayName = "enable")]
        public void EnableAndDisable_RunOnEveryRow(string verb)
        {
            using (var h = QueueHarness())
            {
                Run(h, "/queue/simple/" + verb, "numbers", "q-a,*3");
                CollectionAssert.AreEqual(new long[] { 1, 3 }, TargetsOf(h, WinboxM2Protocol.Command.Set));
            }
        }

        [TestMethod]
        public void ARemove_RunsOnEveryRow()
        {
            using (var h = QueueHarness())
            {
                Run(h, "/queue/simple/remove", ".id", "*2,q-a");
                CollectionAssert.AreEqual(new long[] { 2, 1 }, TargetsOf(h, WinboxM2Protocol.Command.Remove));
            }
        }

        [TestMethod]
        public void AMove_MovesEachRowBeforeTheDestination_InTheCallersOrder()
        {
            // API, 7.25.3: move numbers=m3,m1 destination=m0 leaves m3,m1,m0 — each row lands just before the destination.
            using (var h = QueueHarness())
            {
                Run(h, "/queue/simple/move", "numbers", "q-c,q-a", "destination", "q-b");
                var moves = h.RequestsWithCommand(WinboxM2Protocol.Command.Move);
                CollectionAssert.AreEqual(new long[] { 3, 1 }, TargetsOf(h, WinboxM2Protocol.Command.Move));
                Assert.IsTrue(moves.All(m => Convert.ToInt64(m[WinboxM2Protocol.RecordKey.NextId].Value) == 2));
            }
        }

        [DataTestMethod]
        [DataRow("numbers", "*3", 3L, DisplayName = "move numbers = handle")]
        [DataRow("numbers", "2", 3L, DisplayName = "move numbers = print position")]
        [DataRow("numbers", "q-c", 3L, DisplayName = "move numbers = name")]
        [DataRow(".id", "2", 3L, DisplayName = "move .id = print position")]
        public void AMoveOfOneRow_TakesEverySelectorForm(string selector, string value, long expected)
        {
            using (var h = QueueHarness())
            {
                Run(h, "/queue/simple/move", selector, value, "destination", "*1");
                var move = h.RequestsWithCommand(WinboxM2Protocol.Command.Move).Single();
                Assert.AreEqual(expected, Convert.ToInt64(move[WinboxM2Protocol.RecordKey.Id].Value));
                Assert.AreEqual(1L, Convert.ToInt64(move[WinboxM2Protocol.RecordKey.NextId].Value));
            }
        }

        [DataTestMethod]
        [DataRow("remove", ".id", "*1,q-nosuch", DisplayName = "remove: one unknown name")]
        [DataRow("set", "numbers", "0,7", DisplayName = "set: one position past the end")]
        [DataRow("disable", "numbers", "q-a,q-nosuch", DisplayName = "disable: one unknown name")]
        public void AListWithAnElementThatNamesNoRow_IsNoSuchItem_AndChangesNothing(string verb, string selector, string value)
        {
            using (var h = QueueHarness())
            {
                Assert.ThrowsException<TikNoSuchItemException>(() =>
                    Run(h, "/queue/simple/" + verb, selector, value, "target", "192.168.4.250"));
                Assert.AreEqual(0, h.RequestsWithCommand(WinboxM2Protocol.Command.Set).Count
                    + h.RequestsWithCommand(WinboxM2Protocol.Command.Remove).Count, "no row may be written");
            }
        }

        // ── Actions ───────────────────────────────────────────────────────────

        private const string ScriptWindow =
            "[{name:'System',c:[{name:'Script',title:'Scripts',type:'map',path:[ 48,101 ],nameval:'Name',c:[" +
            "{name:'Name',type:'string',id:'s66'},{name:'Run Script',type:'doit',cmd:1}]}]}]";

        private static NativeConnectionHarness ScriptHarness()
        {
            var h = new NativeConnectionHarness(ScriptWindow);
            h.Answer = req => NativeConnectionHarness.CommandOf(req) == WinboxM2Protocol.Command.GetAll
                ? NativeConnectionHarness.RecordsReply(req,
                    new[] { M2Message.U32Sys(WinboxM2Protocol.RecordKey.Id, 2), M2Message.StringSys(0x66, "s-a") },
                    new[] { M2Message.U32Sys(WinboxM2Protocol.RecordKey.Id, 3), M2Message.StringSys(0x66, "s-b") })
                : NativeConnectionHarness.ReplyTo(req);
            return h;
        }

        [DataTestMethod]
        [DataRow("numbers", DisplayName = "numbers")]
        [DataRow(".id", DisplayName = ".id")]
        public void AnAction_RunsOncePerRow(string selector)
        {
            using (var h = ScriptHarness())
            {
                Run(h, "/system/script/run", selector, "s-b,*2");
                CollectionAssert.AreEqual(new long[] { 3, 2 }, TargetsOf(h, 1));
            }
        }

        // API, 7.25.3: a single-row command reads its whole 'number' value as ONE item. A value that starts with '*' is a
        // handle that does not parse — 'invalid internal item number', a plain trap — and any other is a name or a
        // position that names nothing — 'no such item'. A list is refused even when it names one row twice.
        [DataTestMethod]
        [DataRow("*2,*3", DisplayName = "handles")]
        [DataRow("*2,*2", DisplayName = "one handle twice")]
        [DataRow("*2,s-b", DisplayName = "a handle first")]
        public void AListUnderNumber_StartingWithAHandle_IsTheApisInvalidItemNumberTrap(string value)
        {
            using (var h = ScriptHarness())
            {
                var ex = Assert.ThrowsException<TikCommandTrapException>(() => Run(h, "/system/script/run", "number", value));
                StringAssert.StartsWith(ex.Message, "invalid internal item number");
                Assert.AreEqual(0, h.RequestsWithCommand(1).Count);
            }
        }

        [DataTestMethod]
        [DataRow("s-a,s-b", DisplayName = "names")]
        [DataRow("0,1", DisplayName = "positions")]
        [DataRow("s-a,*2", DisplayName = "a name first")]
        public void AListUnderNumber_StartingWithANameOrPosition_IsNoSuchItem(string value)
        {
            using (var h = ScriptHarness())
            {
                Assert.ThrowsException<TikNoSuchItemException>(() => Run(h, "/system/script/run", "number", value));
                Assert.AreEqual(0, h.RequestsWithCommand(1).Count);
            }
        }
    }
}
