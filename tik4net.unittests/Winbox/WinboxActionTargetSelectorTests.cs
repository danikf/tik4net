using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    /// <summary>
    /// The record an action verb targets, named the ways the binary API accepts: <c>number</c> (a single-target command
    /// such as <c>/system/script/run</c>) or <c>numbers</c> (<c>/interface/ethernet/reset-counters</c>), each holding a
    /// <c>*HEX</c> handle, a decimal print position, or a row name.
    /// </summary>
    /// <remarks>
    /// Measured on 7.25.3 over the API (2026-12-13): <c>run number=1</c> with rows <c>*2 "1"</c>, <c>*3 "t4n"</c> runs
    /// <c>*3</c>, so a decimal is the print position even when a row is NAMED that number; <c>number=*2</c> runs <c>*2</c>;
    /// <c>number=5</c> past the end and an unknown name trap "no such item". Native read only <c>.id</c> and
    /// <c>numbers</c> (names and handles), so <c>number=&lt;name&gt;</c> went to the router as an action argument and came
    /// back as "unknown parameter number", and <c>numbers=0</c> sent the action with no target at all.
    /// </remarks>
    [TestClass]
    public class WinboxActionTargetSelectorTests
    {
        // The Scripts window of 7.25.3, cut down to its name and its Run Script action (and without its 'Scripts' folder).
        private const string ScriptWindow =
            "[{name:'System',c:[{name:'Script',title:'Scripts',type:'map',path:[ 48,101 ],nameval:'Name',c:[" +
            "{name:'Name',type:'string',id:'s66'},{name:'Run Script',type:'doit',cmd:1}]}]}]";

        private const int RunScript = 1;

        private static byte[][] ScriptRow(int id, string name)
            => new[] { M2Message.U32Sys(WinboxM2Protocol.RecordKey.Id, id), M2Message.StringSys(0x66, name) };

        // Rows in the router's order: *2 is named "1" and sits first, *3 second — the layout of the API measurement.
        private static NativeConnectionHarness ScriptHarness()
        {
            var h = new NativeConnectionHarness(ScriptWindow);
            h.Answer = req => NativeConnectionHarness.CommandOf(req) == WinboxM2Protocol.Command.GetAll
                ? NativeConnectionHarness.RecordsReply(req, ScriptRow(2, "1"), ScriptRow(3, "t4n-script"))
                : NativeConnectionHarness.ReplyTo(req);
            return h;
        }

        private static long RunTargetOf(NativeConnectionHarness h)
        {
            var run = h.RequestsWithCommand(RunScript).Single();
            Assert.IsTrue(run.ContainsKey(WinboxM2Protocol.RecordKey.Id), "the run carried no target");
            Assert.IsFalse(run.Keys.Any(k => k != WinboxM2Protocol.RecordKey.Id && (k & 0xFF0000) == 0),
                "the selector was sent as an action argument too");
            return Convert.ToInt64(run[WinboxM2Protocol.RecordKey.Id].Value);
        }

        [DataTestMethod]
        [DataRow("number", "t4n-script", 3L, DisplayName = "number = name")]
        [DataRow("number", "*2", 2L, DisplayName = "number = handle")]
        [DataRow("number", "1", 3L, DisplayName = "number = position, over a row named that number")]
        [DataRow("number", "0", 2L, DisplayName = "number = position 0")]
        [DataRow("numbers", "1", 3L, DisplayName = "numbers = position")]
        [DataRow("numbers", "t4n-script", 3L, DisplayName = "numbers = name")]
        [DataRow(".id", "*3", 3L, DisplayName = ".id = handle")]
        public void TheSelector_NamesTheRowTheActionRunsOn(string selector, string value, long expectedId)
        {
            using (var h = ScriptHarness())
            {
                h.Connection.CreateCommandAndParameters("/system/script/run", selector, value).ExecuteNonQuery();
                Assert.AreEqual(expectedId, RunTargetOf(h));
            }
        }

        [DataTestMethod]
        [DataRow("number", "5", DisplayName = "position past the end")]
        [DataRow("number", "nosuch", DisplayName = "unknown name")]
        [DataRow("numbers", "nosuch", DisplayName = "unknown name (numbers)")]
        public void AnUnresolvableSelector_IsNoSuchItem_AndRunsNothing(string selector, string value)
        {
            using (var h = ScriptHarness())
            {
                Assert.ThrowsException<TikNoSuchItemException>(() =>
                    h.Connection.CreateCommandAndParameters("/system/script/run", selector, value).ExecuteNonQuery());
                Assert.AreEqual(0, h.RequestsWithCommand(RunScript).Count, "an action with no target may not be sent");
            }
        }
    }
}
