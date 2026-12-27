using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    /// <summary>
    /// The fields of the SSTP, OVPN and L2TP clients the API prints under another name or shape than their windows.
    /// Every expected value is the API's for the same row (7.25.3, 7.21.5, 6.49.21).
    /// </summary>
    [TestClass]
    public class WinboxPppTunnelClientTests
    {
        private static readonly Version V6 = new Version(6, 49, 21), V7 = new Version(7, 25, 3);

        private const string Route = "{name:'Add Default Route',type:'bool',id:'ba'},{name:'Default Route Distance',type:'number',id:'u12',def:1,on:'route'},";
        private const string Allow = "{name:'Allow',type:'set',id:'ub',def:30,values:{type:'static',map:{1:'mschap2',2:'mschap1',3:'chap',4:'pap'}}}";

        // Cut down from ppp.jg: 6.49.21 has a union in 'Connect To', 7.x an 'addr' and an IPv6 form of the proxy.
        private const string Sstp6 = "[{name:'Interface',title:'SSTP Client',type:'map',path:[20,0],c:["
            + "{name:'Connect To',type:'union',single:1,c:[{type:'ipaddr',id:'u1',zeroinvalid:1},{type:'string',id:'s13',min:1}]},{name:'Port',type:'number',id:'u2',def:443},"
            + "{name:'Proxy',type:'union',opt:1,single:1,c:[{type:'ipaddr',id:'u4',opt:1,zeroinvalid:1},{type:'string',id:'s16',min:1}]},{name:'Proxy Port',type:'number',id:'u5',def:443},"
            + Route + Allow + "]}]";
        private const string Sstp7 = "[{name:'Interface',title:'SSTP Client',type:'map',path:[20,0],c:["
            + "{name:'Connect To',type:'addr',id:'m19',allow:'46Dv',req:1},{name:'Port',type:'number',id:'u2',def:443},"
            + "{name:'Proxy',type:'union',opt:1,single:1,c:[{type:'ipaddr',id:'u4',opt:1,zeroinvalid:1},{type:'ip6addr',id:'a18',opt:1,zeroinvalid:1},{type:'string',id:'s16',min:1}]},{name:'Proxy Port',type:'number',id:'u5',def:443},"
            + Route + Allow + "]}]";
        private const string Ovpn = "[{name:'Interface',title:'OVPN Client',type:'map',path:[20,0],c:["
            + "{name:'TLS Version',type:'enm',id:'ue4',values:{type:'static',map:{0:'any',2:'only v1.2'}}},"
            + "{name:'Don\\'t Add Pushed Routes (route-nopull)',type:'bool',id:'bed'}]}]";
        private const string L2tp = "[{name:'Interface',title:'L2TP Client',type:'map',path:[20,0],c:["
            + "{name:'Src. Address',type:'ipaddr',id:'ue4',opt:1},{name:'L2TPv3 Circuit ID',type:'string',id:'se9',min:1},"
            + "{name:'L2TP Protocol Version',type:'enm',id:'ue6',values:{type:'static',map:['l2tpv2','l2tpv3 ip','l2tpv3 udp']}}]}]";

        private static WinboxFieldResolver Resolver(string client, string window, Version version)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(window));
            return new WinboxFieldResolver("/interface/" + client, new[] { 20, 0 }, catalog, new Dictionary<string, int>(), routerVersion: version);
        }

        private static M2Record Message(IEnumerable<byte[]> fields)
            => M2Message.ParseAllFields(new[] { (byte)'M', (byte)'2' }.Concat(fields.SelectMany(f => f)).ToArray());

        private static Dictionary<string, string> Row(WinboxFieldResolver resolver, params byte[][] fields)
            => new WinboxRecordCodec(null, null).DecodeRecord(Message(fields), resolver.DecodePlan());

        private static int Ip(byte a, byte b, byte c, byte d) => BitConverter.ToInt32(new[] { a, b, c, d }, 0);

        [TestMethod]
        public void OnRouterOs6TheSstpAddressesCarryTheirPorts()
        {
            var resolver = Resolver("sstp-client", Sstp6, V6);
            var row = Row(resolver, M2Message.U32Sys(0x1, Ip(192, 0, 2, 1)), M2Message.U32Sys(0x2, 444), M2Message.U32Sys(0x4, 0), M2Message.U32Sys(0x5, 443));
            Assert.AreEqual("192.0.2.1:444", row["connect-to"]);
            Assert.AreEqual("0.0.0.0:443", row["http-proxy"]);
            Assert.IsFalse(row.ContainsKey("port") || row.ContainsKey("proxy-port") || row.ContainsKey("proxy"));

            row = Row(resolver, M2Message.StringSys(0x13, "sstp.example.com"), M2Message.U32Sys(0x2, 445),
                M2Message.StringSys(0x16, "proxy.example.com"), M2Message.U32Sys(0x5, 3128));
            Assert.AreEqual("sstp.example.com:445", row["connect-to"]);
            Assert.AreEqual("proxy.example.com:3128", row["http-proxy"]);
        }

        [TestMethod]
        public void OnRouterOs7ThePortsAreFieldsOfTheirOwn()
        {
            var row = Row(Resolver("sstp-client", Sstp7, V7), M2Message.U32Sys(0x4, Ip(192, 0, 2, 9)), M2Message.U32Sys(0x5, 3129), M2Message.U32Sys(0x2, 446));
            Assert.AreEqual("192.0.2.9", row["http-proxy"]);
            Assert.AreEqual("3129", row["proxy-port"]);
            Assert.AreEqual("446", row["port"]);
        }

        [TestMethod]
        public void OnRouterOs6AnAddressWithAPortIsSentOnBothKeys()
        {
            var resolver = Resolver("sstp-client", Sstp6, V6);
            var sent = Message(resolver.EncodeField("connect-to", "192.0.2.7:447"));
            Assert.AreEqual(Ip(192, 0, 2, 7).ToString(), sent[0x1].Value.ToString());
            Assert.AreEqual("447", sent[0x2].Value.ToString());

            sent = Message(resolver.EncodeField("http-proxy", "proxy.example.com:3131"));
            Assert.AreEqual("proxy.example.com", sent[0x16].Value);
            Assert.AreEqual("3131", sent[0x5].Value.ToString());

            sent = Message(resolver.EncodeField("connect-to", "192.0.2.6"));
            Assert.IsFalse(sent.ContainsKey(0x2), "no port named: the router keeps its own");
        }

        [TestMethod]
        public void SstpAuthenticationMaxMruAndHwCryptoHaveTheApiNames()
        {
            var resolver = Resolver("sstp-client", Sstp7, V7);
            var row = Row(resolver, M2Message.U32Sys(0xB, 30), M2Message.U32Sys(0xE, 1500), M2Message.BoolSys(0xB000B, false));
            Assert.AreEqual("pap,chap,mschap1,mschap2", row["authentication"]);
            Assert.AreEqual("1500", row["max-mru"]);
            Assert.AreEqual("false", row["hw-crypto"]);
            Assert.IsFalse(row.ContainsKey("allow"));

            Assert.AreEqual("18", Message(resolver.EncodeField("authentication", "pap,mschap2"))[0xB].Value.ToString());
            Assert.AreEqual("1400", Message(resolver.EncodeField("max-mru", "1400"))[0xE].Value.ToString());
        }

        [TestMethod]
        public void OvpnRouteNopullAndTlsVersionAreSpelledAsTheApiDoes()
        {
            var resolver = Resolver("ovpn-client", Ovpn, V7);
            var row = Row(resolver, M2Message.BoolSys(0xED, true), M2Message.U32Sys(0xE4, 2), M2Message.BoolSys(0xB000B, false));
            Assert.AreEqual("true", row["route-nopull"]);
            Assert.AreEqual("only-1.2", row["tls-version"]);
            Assert.AreEqual("false", row["hw-crypto"]);
            Assert.AreEqual("any", Row(resolver, M2Message.U32Sys(0xE4, 0))["tls-version"]);

            Assert.AreEqual(true, Message(resolver.EncodeField("route-nopull", "yes"))[0xED].Value);
            Assert.AreEqual("2", Message(resolver.EncodeField("tls-version", "only-1.2"))[0xE4].Value.ToString());
        }

        [TestMethod]
        public void L2tpProtocolVersionHasTheApiNameAndUnsetFieldsAreLeftOut()
        {
            var resolver = Resolver("l2tp-client", L2tp, V7);
            var row = Row(resolver, M2Message.U32Sys(0xE6, 0), M2Message.U32Sys(0xE4, 0), M2Message.StringSys(0xE9, ""));
            Assert.AreEqual("l2tpv2", row["l2tp-proto-version"]);
            Assert.IsFalse(row.ContainsKey("src-address") || row.ContainsKey("l2tpv3-circuit-id"));
            Assert.AreEqual("2", Message(resolver.EncodeField("l2tp-proto-version", "l2tpv3-udp"))[0xE6].Value.ToString());

            row = Row(resolver, M2Message.U32Sys(0xE4, Ip(192, 0, 2, 77)), M2Message.StringSys(0xE9, "abc"));
            Assert.AreEqual("192.0.2.77", row["src-address"]);
            Assert.AreEqual("abc", row["l2tpv3-circuit-id"]);
        }
    }
}
