// WinboxPingRowTests.cs — /ping and /tool/ping over WinBox native, against the API's rows (7.25).
//
// One ping, both transports. The API: seq host size ttl time sent received packet-loss min-rtt avg-rtt max-rtt.
// The native reply record: {0x10=True, 0x4=0, 0x5=64, 0x7=135, 0xC=0, 0xD=0, 0x64=135, 0xF=0, 0x65=135, 0x66=135,
// 0x69=1, 0x6A=1, 0x67=0, 0xFE0001=0, 0x1=<host>, 0x3=56, 0x68="1 of 1 packets received"}.
// The wire's time and round trips are microseconds: the API prints a 135 as 135us, and a second ping (0x7=99784,
// 0x64=99784, 0x65=105488, 0x66=111193) as time=99ms784us min-rtt=99ms784us avg-rtt=105ms488us max-rtt=111ms193us.
// Router-free: the catalog's Ping window (cut down), the resolver and the codec.

using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxPingRowTests
    {
        private const string PingWindow =
            "[{name:'Ping',group:'Tools',c:[{title:'Ping',type:'query',path:[22],autorefresh:1000,cancelcmd:16646161," +
            "request:[{name:'Ping To',type:'addr',id:'m16',allow:'46v%Dm',req:1},{name:'Packet Count',type:'number',id:'u11',opt:1}," +
            "{name:'Packet Size',type:'number',id:'u3',def:56,max:65535,min:28},{name:'Dont Fragment',type:'bool',id:'b4'}]," +
            "startcmd:16646159,status:[{type:'statusbar',c:[{type:'string',id:'s68',cols:20}," +
            "{type:'integer',id:'u67',def:4294967295,opt:1,postfix:'% packet loss'}," +
            "{name:'Min',type:'fixedpoint',id:'u64',def:4294967295,opt:1,postfix:'ms',scale:1000}," +
            "{name:'Avg',type:'fixedpoint',id:'u65',def:4294967295,opt:1,postfix:'ms',scale:1000}," +
            "{name:'Max',type:'fixedpoint',id:'u66',def:4294967295,opt:1,postfix:'ms',scale:1000}]}]," +
            "c:[{name:'Seq #',type:'number',id:'uf',width:45}," +
            "{name:'Time',type:'enm',id:'u7',def:4294967295,postfix:'ms',values:{type:'static',map:{4294967295:'timeout'}},width:50,c:[{type:'fixedpoint',scale:1000}]}," +
            "{name:'Reply Size',type:'number',id:'u3',opt:1,width:60}," +
            "{name:'TTL',type:'number',id:'u5',opt:1,width:35}]}]}]";

        private static WinboxFieldResolver Resolver(string path)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(PingWindow), "the trimmed Ping window must parse");
            return new WinboxFieldResolver(path, new[] { 22 }, catalog, new Dictionary<string, int>());
        }

        private static Dictionary<string, string> DecodeReply(string path, M2Record times = null)
        {
            var resolver = Resolver(path);
            var rec = new M2Record
            {
                [0x4] = new M2Value(M2Type.U32, 0u),
                [0x5] = new M2Value(M2Type.U32, 64u),
                [0xF] = new M2Value(M2Type.U32, 1u),
                [0x69] = new M2Value(M2Type.U32, 2u),
                [0x6A] = new M2Value(M2Type.U32, 2u),
                [0x67] = new M2Value(M2Type.U32, 0u),
                [WinboxM2Protocol.RecordKey.Id] = new M2Value(M2Type.U32, 1u),
                [0x1] = new M2Value(M2Type.U32, 0x0104A8C0u),
                [0x3] = new M2Value(M2Type.U32, 56u),
            };
            if (times != null)
                foreach (var kv in times) rec[kv.Key] = kv.Value;
            return new WinboxRecordCodec(null, null).DecodeRecord(rec, resolver.DecodePlan());
        }

        // ── the reply's keys shared with the request, per version ──

        private const string HostTimeStatus = "{name:'Host',type:'tuple',sep:' - ',width:150,c:[{type:'union',opt:1,c:[{type:'ipaddr',id:'u1'},"
            + "{type:'ip6addr',id:'ae'}]},{type:'macaddr',id:'r8',opt:1}]},{name:'Status',type:'string',id:'se',width:100},"
            + "{name:'Seq #',type:'number',id:'uf',width:45},";

        private const string Window7 = "request:[{name:'Ping To',type:'addr',id:'m16',allow:'46v%Dm',req:1},"
            + "{name:'Src. Address',type:'union',opt:1,c:[{type:'ipaddr',id:'u9'},{type:'ip6addr',id:'af'}]},{name:'Dont Fragment',type:'bool',id:'b4'}],"
            + "startcmd:16646159,c:[" + HostTimeStatus
            + "{name:'Time',type:'enm',id:'u7',def:4294967295,postfix:'ms',values:{type:'static',map:{4294967295:'timeout'}},c:[{type:'fixedpoint',scale:1000}]}]";

        private const string Window6 = "request:[{name:'Ping To',type:'union',resolvaddr:1,single:1,c:[{name:'Ping To IP4',type:'ipaddr',id:'u1',zeroinvalid:1},"
            + "{name:'Ping To IP6',type:'ip6addr',id:'ae',ifaceid:'ua',zeroinvalid:1},{name:'Ping To MAC',type:'macaddr',id:'r8'}]},"
            + "{name:'Src. Address',type:'union',opt:1,c:[{type:'ipaddr',id:'u9'},{type:'ip6addr',id:'af'}]},"
            + "{name:'Routing Table',type:'enm',id:'u10',opt:1,values:{type:'dynamic',path:[ 20,36 ]}},{name:'Dont Fragment',type:'bool',id:'b4'}],"
            + "startcmd:16646159,c:[" + HostTimeStatus
            + "{name:'Time',type:'enm',id:'u4',def:4294967295,values:{type:'static',map:{4294967295:'timeout'}},c:[{type:'number',postfix:'ms'}]}]";

        private static WinboxFieldResolver ResolverOf(string window)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto("[{name:'Ping',group:'Tools',c:[{title:'Ping',type:'query',path:[22],cancelcmd:16646161," + window + "}]}]"));
            return new WinboxFieldResolver("/ping", new[] { 22 }, catalog, new Dictionary<string, int>());
        }

        // A reply as it is on the wire, so what one key carries twice goes through the parser too.
        private static string Row(string window, params byte[][] fields)
            => string.Join(" ", new WinboxRecordCodec(null, null).DecodeRecord(Message(fields), ResolverOf(window).DecodePlan())
                .OrderBy(f => f.Key, System.StringComparer.Ordinal).Select(f => f.Key + "=" + f.Value));

        private static M2Record Message(IEnumerable<byte[]> fields)
            => M2Message.ParseAllFields(new[] { (byte)'M', (byte)'2' }.Concat(fields.SelectMany(f => f)).ToArray());

        private static readonly byte[] Mac = { 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF };
        private static readonly byte[] Ip6 = System.Net.IPAddress.Parse("fe80::1234").GetAddressBytes();

        [DataTestMethod]
        [DataRow(Window7)]
        [DataRow(Window6)]
        public void AnArpReplysHostIsTheMacThatAnswered(string window)
            => StringAssert.Contains(Row(window, M2Message.U32Sys(0x1, 0x0104A8C0), M2Message.RawSys(0x8, Mac)) + " ", "host=AA:BB:CC:DD:EE:FF ");

        [DataTestMethod]
        [DataRow(Window7)]
        [DataRow(Window6)]
        public void AnUnansweredEchosTextIsTheStatus(string window)
            => Assert.AreEqual("host=192.168.4.1 seq=0 status=timeout",
                Row(window, M2Message.U8Sys(0xF, 0), M2Message.U32Sys(0x1, 0x0104A8C0), M2Message.StringSys(0xE, "timeout")));

        [DataTestMethod]
        [DataRow(Window7)]
        [DataRow(Window6)]
        public void AnIpv6HostAndTheStatusShareAKey(string window)
        {
            byte[] host = M2Message.Addr6Sys(0xE, Ip6), status = M2Message.StringSys(0xE, "timeout");
            Assert.AreEqual("host=fe80::1234 status=timeout", Row(window, host, status));
            Assert.AreEqual("host=fe80::1234 status=timeout", Row(window, status, host));
            Assert.AreEqual("host=fe80::1234", Row(window, host));
        }

        [TestMethod]
        public void OnRouterOs6TheTimeIsAt4InMilliseconds_AndTheFlagAt10IsNoRoutingTable()
        {
            Assert.AreEqual("host=192.168.4.1 time=1ms",
                Row(Window6, M2Message.BoolSys(0x10, true), M2Message.U8Sys(0x4, 1), M2Message.U32Sys(0x7, 1101), M2Message.U32Sys(0x1, 0x0104A8C0)));
            Assert.AreEqual("time=0ms", Row(Window6, M2Message.U8Sys(0x4, 0)));
        }

        [TestMethod]
        public void OnRouterOs7TheTimeIsAt7InMicroseconds()
            => Assert.AreEqual("time=1ms101us", Row(Window7, M2Message.BoolSys(0x10, true), M2Message.U8Sys(0x4, 1), M2Message.U32Sys(0x7, 1101)));

        [DataTestMethod]
        [DataRow("/ping")]
        [DataRow("/tool/ping")]
        public void TheTargetIsWrittenAsAddress(string path)
            => Assert.AreNotEqual(0, Resolver(path).EncodeField("address", "192.168.4.1").Count,
                "'address' rides the window's 'Ping To'");

        [DataTestMethod]
        [DataRow("/ping")]
        [DataRow("/tool/ping")]
        public void AReplyCarriesTheRunningCounts(string path)
        {
            var row = DecodeReply(path);
            Assert.AreEqual("2", row["sent"]);
            Assert.AreEqual("2", row["received"]);
            Assert.AreEqual("0", row["packet-loss"]);
            Assert.AreEqual("192.168.4.1", row["host"]);
            Assert.AreEqual("1", row["seq"]);
        }

        [DataTestMethod]
        [DataRow("/ping")]
        [DataRow("/tool/ping")]
        public void AReplyHasNoIdAndNoRequestField(string path)
        {
            var row = DecodeReply(path);
            Assert.IsFalse(row.ContainsKey(".id"), "the reply's row index is not a field the API prints");
            Assert.IsFalse(row.ContainsKey("dont-fragment"), "0x4 on a reply is not the request's Dont Fragment");
        }

        [DataTestMethod]
        [DataRow("/ping")]
        [DataRow("/tool/ping")]
        public void TimeAndRoundTripsAreMicroseconds(string path)
        {
            var row = DecodeReply(path, new M2Record
            {
                [0x7] = new M2Value(M2Type.U32, 99784u),
                [0x64] = new M2Value(M2Type.U32, 99784u),
                [0x65] = new M2Value(M2Type.U32, 105488u),
                [0x66] = new M2Value(M2Type.U32, 111193u),
            });
            Assert.AreEqual("99ms784us", row["time"]);
            Assert.AreEqual("99ms784us", row["min-rtt"]);
            Assert.AreEqual("105ms488us", row["avg-rtt"]);
            Assert.AreEqual("111ms193us", row["max-rtt"]);
        }

        [DataTestMethod]
        [DataRow("/ping")]
        [DataRow("/tool/ping")]
        public void ASubMillisecondTimeIsMicroseconds(string path)
        {
            var row = DecodeReply(path, new M2Record
            {
                [0x7] = new M2Value(M2Type.U32, 135u),
                [0x64] = new M2Value(M2Type.U32, 135u),
            });
            Assert.AreEqual("135us", row["time"]);
            Assert.AreEqual("135us", row["min-rtt"]);
        }

        [TestMethod]
        public void TheTimeReadsAsATikDuration()
        {
            var row = DecodeReply("/ping", new M2Record { [0x7] = new M2Value(M2Type.U32, 99784u) });
            Assert.AreEqual(System.TimeSpan.FromTicks(997840), TikDuration.Parse(row["time"]).Value);
        }
    }
}
