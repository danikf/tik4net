using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    /// <summary>
    /// The words RouterOS prints and takes for a zero of the PPP clients, and what the API leaves out of their rows.
    /// Every expected value is the API's for the same row (7.25.3, 7.21.5, 6.49.21).
    /// </summary>
    [TestClass]
    public class WinboxPppClientTests
    {
        // The PPPoE Client window, cut down to the fields below.
        private const string Window = "[{name:'Interface',title:'PPPoE Client',type:'map',path:[20,0],c:["
            + "{name:'Max MTU',type:'number',id:'u1',def:0,max:16384,min:512,opt:1},{name:'Max MRU',type:'number',id:'u2',def:0,max:16384,min:512,opt:1},"
            + "{name:'Keepalive Timeout',type:'number',id:'u14',def:10,opt:1,optval:0},{name:'Add Default Route',type:'bool',id:'b8',def:1},"
            + "{name:'Default Route Distance',type:'number',id:'u15',def:1,max:255,min:1,on:'route'},"
            + "{name:'Allow',type:'set',id:'u11',def:30,values:{type:'static',map:{1:'mschap2',2:'mschap1',3:'chap',4:'pap'}}}]}]";

        private static WinboxFieldResolver Resolver(string path = "/interface/pppoe-client")
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(Window));
            return new WinboxFieldResolver(path, new[] { 20, 0 }, catalog, new Dictionary<string, int>());
        }

        private static M2Record Message(IEnumerable<byte[]> fields)
            => M2Message.ParseAllFields(new[] { (byte)'M', (byte)'2' }.Concat(fields.SelectMany(f => f)).ToArray());

        private static Dictionary<string, string> Row(params byte[][] fields)
            => new WinboxRecordCodec(null, null).DecodeRecord(Message(fields), Resolver().DecodePlan());

        private static object Sent(string field, string value, int key, string path = "/interface/pppoe-client")
            => Message(Resolver(path).EncodeField(field, value))[key].Value;

        [TestMethod]
        public void AZeroReadsAsItsWord()
        {
            var row = Row(M2Message.U32Sys(0x1, 0), M2Message.U32Sys(0x2, 0), M2Message.U32Sys(0x14, 0));
            Assert.AreEqual("auto", row["max-mtu"]);
            Assert.AreEqual("auto", row["max-mru"]);
            Assert.AreEqual("disabled", row["keepalive-timeout"]);

            row = Row(M2Message.U32Sys(0x1, 1480), M2Message.U32Sys(0x2, 1470), M2Message.U32Sys(0x14, 30));
            Assert.AreEqual("1480", row["max-mtu"]);
            Assert.AreEqual("1470", row["max-mru"]);
            Assert.AreEqual("30", row["keepalive-timeout"]);
        }

        [DataTestMethod]
        [DataRow("max-mtu", "auto", 0x1, "0")]
        [DataRow("max-mru", "auto", 0x2, "0")]
        [DataRow("max-mtu", "1480", 0x1, "1480")]
        [DataRow("keepalive-timeout", "disabled", 0x14, "0")]
        [DataRow("keepalive-timeout", "30", 0x14, "30")]
        public void TheWordIsSentAsTheZero_NotAsText(string field, string value, int key, string sent)
            => Assert.AreEqual(sent, Sent(field, value, key).ToString());

        [DataTestMethod]
        [DataRow("/interface/l2tp-client")]
        [DataRow("/interface/pptp-client")]
        [DataRow("/interface/sstp-client")]
        [DataRow("/interface/pppoe-server/server")]
        public void KeepaliveDisabledIsSentAsZeroOnTheOtherPppMenus(string path)
            => Assert.AreEqual("0", Sent("keepalive-timeout", "disabled", 0x14, path).ToString());

        [TestMethod]
        public void TheStateFlagIsInvalid_NotInactive()
        {
            var row = Row(M2Message.BoolSys(0xFE0008, false));
            Assert.AreEqual("false", row["invalid"]);
            Assert.IsFalse(row.ContainsKey("inactive"));
        }

        [TestMethod]
        public void AllowRunsFromPapUp()
            => Assert.AreEqual("pap,chap,mschap1,mschap2", Row(M2Message.U32Sys(0x11, 30))["allow"]);

        [TestMethod]
        public void TheRouteDistanceIsShownOnlyWithTheRoute()
        {
            Assert.IsFalse(Row(M2Message.BoolSys(0x8, false), M2Message.U32Sys(0x15, 1)).ContainsKey("default-route-distance"));
            Assert.AreEqual("1", Row(M2Message.BoolSys(0x8, true), M2Message.U32Sys(0x15, 1))["default-route-distance"]);
        }
    }
}
