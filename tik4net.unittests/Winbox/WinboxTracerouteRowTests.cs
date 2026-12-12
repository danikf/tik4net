// WinboxTracerouteRowTests.cs — /tool/traceroute over WinBox native: a round's hop is read with the API's names.
//
// The Traceroute window's output columns reuse the ids of its request inputs (7.25 .jg): Sent 'uf' is Count, Avg. 'u10'
// is Max Hops, Last 'u3' is Timeout, and Std. Dev. 'u13' sits on the key of Traceroute To ('m13'). A hop was read with
// the request's names — count, max-hops, timeout ("1ms"), traceroute-to — where the API prints sent, avg, last, std-dev
// (2026-12-12, a countless traceroute monitor on WinboxNative: every row's Sent empty). The readings are fixedpoint of
// scale 10, as the API prints them: last=0.1 avg=0.2 best=0.1 worst=0.3 std-dev=0.1, with no unit.
// Router-free: the catalog's Traceroute window (cut down), the resolver and the codec.

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxTracerouteRowTests
    {
        private const string TracerouteWindow =
            "[{name:'Traceroute',group:'Tools',c:[{title:'Traceroute',type:'query',path:[26],autorefresh:1000,autoscroll:1,cancelcmd:16646161," +
            "request:[{name:'Traceroute To',type:'addr',id:'m13',allow:'46viD',req:1}," +
            "{name:'Packet Size',type:'number',id:'u5',def:56,max:1500,min:28}," +
            "{name:'Timeout',type:'number',id:'u3',def:1000,max:3000,min:20,postfix:'ms'}," +
            "{name:'Count',type:'number',id:'uf',def:4294967295,max:4294967294,min:1,opt:1}," +
            "{name:'Max Hops',type:'number',id:'u10',def:4294967295,max:255,min:1,opt:1}]," +
            "startcmd:16646159,status:[{type:'statusbar',c:[{type:'string',id:'s17'}]}]," +
            "c:[{name:'Hop',type:'number',id:'ufe0001',width:45}," +
            "{name:'Host',type:'multi',id:'M1',width:150,c:[{type:'union',single:1,c:[{type:'ip6addr',id:'a1',allowipv4:1},{type:'string',id:'s2'}]}]}," +
            "{name:'Loss',type:'fixedpoint',id:'ue',inlinepostfix:1,postfix:'%',scale:10,width:45}," +
            "{name:'Sent',type:'number',id:'uf',width:50}," +
            "{name:'Last',type:'enm',id:'u3',ro:1,values:{type:'static',map:{4294967295:'timeout'}},width:50,c:[{type:'fixedpoint',postfix:'ms',scale:10}]}," +
            "{name:'Avg.',type:'opt',id:'b14',width:50,c:[{type:'fixedpoint',id:'u10',scale:10}]}," +
            "{name:'Best',type:'opt',id:'b14',width:50,c:[{type:'fixedpoint',id:'u11',scale:10}]}," +
            "{name:'Worst',type:'opt',id:'b14',width:50,c:[{type:'fixedpoint',id:'u12',scale:10}]}," +
            "{name:'Std. Dev.',type:'opt',id:'b14',width:50,c:[{type:'fixedpoint',id:'u13',scale:10}]}," +
            "{name:'Status',type:'string',id:'sd',width:140}]}]}]";

        private static WinboxFieldResolver Resolver()
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(TracerouteWindow), "the trimmed Traceroute window must parse");
            return new WinboxFieldResolver("/tool/traceroute", new[] { 26 }, catalog, new Dictionary<string, int>());
        }

        // A hop's second round, as 7.25 sends it: {0xE=0, 0xF=2, 0x3=1, 0x10=2, 0x11=1, 0x12=3, 0x13=1, 0x14=True,
        // 0xFE0001=0, 0xD=""}.
        private static Dictionary<string, string> SecondRound()
        {
            var resolver = Resolver();
            var rec = new M2Record
            {
                [0xE] = new M2Value(M2Type.U32, 0u),
                [0xF] = new M2Value(M2Type.U32, 2u),
                [0x3] = new M2Value(M2Type.U32, 1u),
                [0x10] = new M2Value(M2Type.U32, 2u),
                [0x11] = new M2Value(M2Type.U32, 1u),
                [0x12] = new M2Value(M2Type.U32, 3u),
                [0x13] = new M2Value(M2Type.U32, 1u),
                [0x14] = new M2Value(M2Type.Bool, true),
                [WinboxM2Protocol.RecordKey.Id] = new M2Value(M2Type.U32, 0u),
                [0xD] = new M2Value(M2Type.String, ""),
            };
            return new WinboxRecordCodec(null, null).DecodeRecord(rec, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());
        }

        [TestMethod]
        public void AHopIsReadWithTheApisNames()
        {
            var row = SecondRound();
            Assert.AreEqual("2", row.TryGetValue("sent", out var sent) ? sent : null, "Sent is the round: " + Describe(row));
            Assert.AreEqual("0.1", row.TryGetValue("last", out var last) ? last : null, Describe(row));
            Assert.AreEqual("0.2", row.TryGetValue("avg", out var avg) ? avg : null, Describe(row));
            Assert.AreEqual("0.1", row["best"]);
            Assert.AreEqual("0.3", row["worst"]);
            Assert.AreEqual("0.1", row.TryGetValue("std-dev", out var sd) ? sd : null, Describe(row));
        }

        [TestMethod]
        public void AHopCarriesNoRequestInput()
        {
            var row = SecondRound();
            foreach (var input in new[] { "count", "max-hops", "timeout", "traceroute-to", ".id" })
                Assert.IsFalse(row.ContainsKey(input), "'" + input + "' is the request's, not the hop's: " + Describe(row));
        }

        [TestMethod]
        public void ATimedOutHopsLastIsTheWindowsTimeout()
        {
            var resolver = Resolver();
            var rec = new M2Record { [0x3] = new M2Value(M2Type.U32, 4294967295u) };
            var row = new WinboxRecordCodec(null, null).DecodeRecord(rec, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());
            Assert.AreEqual("timeout", row["last"], "not -0.1");
        }

        // The API prints error=Too many hops on every hop once the trace knows it, and no error before (a udp trace with
        // max-hops=2: round 1 none, round 2 on both hops). Native carries it at 0x16, present exactly then, and the
        // statusbar's copy at 0x17, present on every round and "" before (7.25, 2026-12-13).
        [TestMethod]
        public void AHopCarriesTheTracesError_OnlyOnceThereIsOne()
        {
            var resolver = Resolver();
            var codec = new WinboxRecordCodec(null, null);
            var before = codec.DecodeRecord(new M2Record
            {
                [0xF] = new M2Value(M2Type.U32, 1u),
                [0x17] = new M2Value(M2Type.String, ""),
            }, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());
            var after = codec.DecodeRecord(new M2Record
            {
                [0xF] = new M2Value(M2Type.U32, 2u),
                [0x17] = new M2Value(M2Type.String, "Too many hops"),
                [0x16] = new M2Value(M2Type.String, "Too many hops"),
            }, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());

            Assert.IsFalse(before.ContainsKey("error"), "no error before the trace has one: " + Describe(before));
            Assert.AreEqual("Too many hops", after.TryGetValue("error", out var error) ? error : null, Describe(after));
            Assert.AreEqual(2, after.Count, "the statusbar's copy is not a second field: " + Describe(after));
        }

        [DataTestMethod]
        [DataRow("count", "3")]
        [DataRow("max-hops", "4")]
        [DataRow("timeout", "500")]
        [DataRow("address", "192.168.4.1")]
        public void TheRequestInputsStayWritable(string name, string value)
            => Assert.AreNotEqual(0, Resolver().EncodeField(name, value).Count, "'" + name + "' is still sent");

        private static string Describe(Dictionary<string, string> row)
        {
            var parts = new List<string>();
            foreach (var kv in row) parts.Add(kv.Key + "=" + kv.Value);
            return string.Join(" ", parts);
        }
    }
}
