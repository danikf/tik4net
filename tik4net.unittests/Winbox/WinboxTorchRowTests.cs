// WinboxTorchRowTests.cs — /tool/torch over WinBox native: a flow is read, and filtered, with the API's names.
//
// The Torch window names its columns for the GUI (Protocol, Src./Dst. Port, Tx Rate, Tx Packet Rate) and keeps its request
// inputs on the same keys: the source port sits on the request's Port (0xA), an IPv6 address on Src./Dst. Address6. Read
// with those names, a flow had no ip-protocol, src-port, tx or rx, and ToolTorch's fields were empty.
// The records are live frames from 7.25.3 (2026-12-17), the link-local addresses replaced by placeholders.
// Router-free: the catalog's Torch window (cut down), the resolver and the codec.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxTorchRowTests
    {
        // The window's port list is not the one the API annotates ports with: it has 'ircu', which the API prints as 6667.
        private const string Ports = "map:{23:'telnet',3986:'winbox',3987:'winbox-tls',5678:'discovery',6667:'ircu',8291:'winbox'}";
        private const string Protocols = "map:{1:'icmp',2:'igmp',4:'ip-encap',6:'tcp',17:'udp',50:'ipsec',89:'ospf',256:'any'}";
        private const string EthProtocols = "map:{3:'all',2048:'ip',2054:'arp',34525:'ipv6'}";

        private const string TorchWindow =
            "[{name:'Torch',group:'Tools',c:[{title:'Torch',type:'query',path:[45,5],autorefresh:1000,cancelcmd:2,request:[" +
            "{name:'Interface',type:'enm',id:'u1',values:{type:'dynamic',path:[20,0]}}," +
            "{name:'Src. Address ',type:'opt',id:'b64',def:1,c:[{type:'not',id:'bc8',c:[{name:'Src. Address',type:'network',id:'u2',maskid:'u3'}]}]}," +
            "{name:'Dst. Address ',type:'opt',id:'b65',def:1,c:[{type:'not',id:'bc9',c:[{name:'Dst. Address',type:'network',id:'u5',maskid:'u6'}]}]}," +
            "{name:'Src. Address6 ',type:'opt',id:'b69',def:1,c:[{type:'not',id:'bca',c:[{name:'Src. Address6',type:'network6',id:'a12',deflen:0,maskid:'u13'}]}]}," +
            "{name:'Dst. Address6 ',type:'opt',id:'b6a',def:1,c:[{type:'not',id:'bcb',c:[{name:'Dst. Address6',type:'network6',id:'a14',deflen:0,maskid:'u15'}]}]}," +
            "{name:'MAC Protocol ',type:'opt',id:'b6b',def:1,c:[{name:'MAC Protocol',type:'enm',id:'u8',def:3,values:{type:'static'," + EthProtocols + "},c:[{type:'number',radix:16}]}]}," +
            "{name:'Protocol ',type:'opt',id:'b66',def:1,c:[{name:'Protocol',type:'enm',id:'u9',def:256,values:{type:'static'," + Protocols + "},c:[{type:'number',max:255,min:1}]}]}," +
            "{name:'Port ',type:'opt',id:'b67',def:1,c:[{name:'Port',type:'enm',id:'ua',def:0,values:{type:'pair',c:[{type:'static'," + Ports + "},{type:'static',map:{0:'any'}}]},c:[{type:'number',max:65535,min:1}]}]}," +
            "{name:'VLAN Id ',type:'opt',id:'b68',def:1,c:[{name:'VLAN Id',type:'enm',id:'uc',def:65535,values:{type:'static',map:{65535:'any'}},c:[{type:'number',max:4095}]}]}," +
            "{name:'DSCP ',type:'opt',id:'b6c',def:1,c:[{name:'DSCP',type:'enm',id:'u16',def:255,values:{type:'static',map:{255:'any'}},c:[{type:'number',max:63}]}]}]," +
            "startcmd:1,status:[{type:'statusbar',c:[{name:'Total Tx',type:'bitrate',id:'u18'},{name:'Total Rx',type:'bitrate',id:'u19'}," +
            "{name:'Total Tx Packet',type:'decimal',id:'u1a'},{name:'Total Rx Packet',type:'decimal',id:'u1b'}]}]," +
            "c:[{name:'Eth. Protocol',type:'number',id:'u8',opt:1,radix:16,values:{type:'static'," + EthProtocols + "},width:50}," +
            "{name:'Protocol',type:'number',id:'u9',opt:1,values:{type:'static'," + Protocols + "},width:55}," +
            "{name:'Src.',type:'tuple',sep:':',width:160,c:[{name:'Src. Address',type:'union',opt:1,single:1,c:[{type:'ipaddr',id:'u2'},{type:'ip6addr',id:'a12'}]},{name:'Src. Port',type:'number',id:'ua',opt:1,values:{type:'static'," + Ports + "}}]}," +
            "{name:'Dst.',type:'tuple',sep:':',width:160,c:[{name:'Dst. Address',type:'union',opt:1,single:1,c:[{type:'ipaddr',id:'u5'},{type:'ip6addr',id:'a14'}]},{name:'Dst. Port',type:'number',id:'ub',opt:1,values:{type:'static'," + Ports + "}}]}," +
            "{name:'VLAN Id',type:'number',id:'uc',opt:1,width:45},{name:'DSCP',type:'number',id:'u16',opt:1,width:45}," +
            "{name:'Tx Rate',type:'bitrate',id:'ue',width:55},{name:'Rx Rate',type:'bitrate',id:'uf',width:55}," +
            "{name:'Tx Packet Rate',type:'number',id:'u10',width:55},{name:'Rx Packet Rate',type:'number',id:'u11',width:55}]}]}]";

        // RouterOS 6.49: no opt wrappers. Each column is switched on by a 'Collect' checkbox of its own, on the key 7.x
        // gives the field's present flag, and the filter field shows only while it is on (on:'src' …).
        private const string Torch6Window =
            "[{name:'Torch',group:'Tools',c:[{title:'Torch',type:'query',path:[45,5],autorefresh:1000,cancelcmd:2,request:[" +
            "{name:'Interface',type:'enm',id:'u1',values:{type:'dynamic',path:[20,0]}}," +
            "{name:'Collect',type:'grid',cols:2,c:[{name:'Src. Address ',type:'bool',id:'b64',def:1},{name:'Dst. Address ',type:'bool',id:'b65',def:1}," +
            "{name:'Src. Address6 ',type:'bool',id:'b69',def:1},{name:'Dst. Address6 ',type:'bool',id:'b6a',def:1},{name:'MAC Protocol ',type:'bool',id:'b6b'}," +
            "{name:'Protocol ',type:'bool',id:'b66'},{name:'Port ',type:'bool',id:'b67'},{name:'VLAN Id ',type:'bool',id:'b68'},{name:'DSCP ',type:'bool',id:'b6c'}]}," +
            "{name:'Src. Address',type:'network',id:'u2',maskid:'u3',on:'src'},{name:'Dst. Address',type:'network',id:'u5',maskid:'u6',on:'dst'}," +
            "{name:'Src. Address6',type:'network6',id:'a12',deflen:0,maskid:'u13',on:'src6'},{name:'Dst. Address6',type:'network6',id:'a14',deflen:0,maskid:'u15',on:'dst6'}," +
            "{name:'MAC Protocol',type:'enm',id:'u8',def:3,on:'macproto',values:{type:'static'," + EthProtocols + "},c:[{type:'number',radix:16}]}," +
            "{name:'Protocol',type:'enm',id:'u9',def:256,on:'proto',values:{type:'static'," + Protocols + "},c:[{type:'number',max:255,min:1}]}," +
            "{name:'Port',type:'enm',id:'ua',def:0,on:'port',values:{type:'pair',c:[{type:'static'," + Ports + "},{type:'static',map:{0:'any'}}]},c:[{type:'number',max:65535,min:1}]}," +
            "{name:'VLAN Id',type:'enm',id:'uc',def:65535,on:'vid',values:{type:'static',map:{65535:'any'}},c:[{type:'number',max:4095}]}," +
            "{name:'DSCP',type:'enm',id:'u16',def:255,on:'dscp',values:{type:'static',map:{255:'any'}},c:[{type:'number',max:63}]}," +
            "{name:'src',type:'cond',c:[{on:'Src. Address ',pred:{type:'bool',value:1}}]},{name:'dst',type:'cond',c:[{on:'Dst. Address ',pred:{type:'bool',value:1}}]}," +
            "{name:'src6',type:'cond',c:[{on:'Src. Address6 ',pred:{type:'bool',value:1}}]},{name:'dst6',type:'cond',c:[{on:'Dst. Address6 ',pred:{type:'bool',value:1}}]}," +
            "{name:'macproto',type:'cond',c:[{on:'MAC Protocol ',pred:{type:'bool',value:1}}]},{name:'proto',type:'cond',c:[{on:'Protocol ',pred:{type:'bool',value:1}}]}," +
            "{name:'port',type:'cond',c:[{on:'Port ',pred:{type:'bool',value:1}}]},{name:'vid',type:'cond',c:[{on:'VLAN Id ',pred:{type:'bool',value:1}}]}," +
            "{name:'dscp',type:'cond',c:[{on:'DSCP ',pred:{type:'bool',value:1}}]}]," +
            "startcmd:1,status:[{type:'statusbar',c:[{name:'Total Tx',type:'bitrate',id:'ue'},{name:'Total Rx',type:'bitrate',id:'uf'}]}]," +
            "c:[{name:'Protocol',type:'number',id:'u9',opt:1,values:{type:'static'," + Protocols + "},width:35}," +
            "{name:'Tx Rate',type:'bitrate',id:'ue',width:55},{name:'Rx Rate',type:'bitrate',id:'uf',width:55}]}]}]";

        private static WinboxFieldResolver Resolver() => Resolver(TorchWindow);

        private static WinboxFieldResolver Resolver(string window)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(window), "the trimmed Torch window must parse");
            return new WinboxFieldResolver("/tool/torch", new[] { 45, 5 }, catalog, new Dictionary<string, int>());
        }

        private static Dictionary<string, string> Decode(M2Record rec)
        {
            var resolver = Resolver();
            return new WinboxRecordCodec(null, null).DecodeRecord(rec, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());
        }

        private static M2Value U(uint value) => new M2Value(M2Type.U32, value);

        private static M2Record Flow(uint ethProtocol, uint protocol, uint tx, uint rx, uint txPackets, uint rxPackets) => new M2Record
        {
            [0x8] = U(ethProtocol), [0x9] = U(protocol), [0xE] = U(tx), [0xF] = U(rx), [0x10] = U(txPackets), [0x11] = U(rxPackets),
            [WinboxM2Protocol.RecordKey.Id] = U(1), [0x16] = U(0),
        };

        private static M2Record TcpFlow()
        {
            var rec = Flow(2048, 6, 3920, 1792, 3, 2);
            rec[0x2] = U(520399040); rec[0x5] = U(3959728320); rec[0xA] = U(59419); rec[0xB] = U(8291);
            return rec;
        }

        private static void AssertRow(Dictionary<string, string> row, string expected)
            => Assert.AreEqual(expected, string.Join(" ", row.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)));

        [TestMethod]
        public void AFlowIsReadWithTheApisNames()
            => AssertRow(Decode(TcpFlow()), "dscp=0 dst-address=192.168.4.236 dst-port=8291 ip-protocol=tcp mac-protocol=ip "
                + "rx=1792 rx-packets=2 src-address=192.168.4.31 src-port=59419 tx=3920 tx-packets=3");

        [TestMethod]
        public void AFlowWithoutPorts_HasNoPortFields()
        {
            var rec = Flow(2048, 1, 592, 592, 1, 1);
            rec[0x2] = U(520399040); rec[0x5] = U(3959728320);
            AssertRow(Decode(rec), "dscp=0 dst-address=192.168.4.236 ip-protocol=icmp mac-protocol=ip "
                + "rx=592 rx-packets=1 src-address=192.168.4.31 tx=592 tx-packets=1");
        }

        // The API has one src-address for both families, and names protocol 58, which the window does not.
        [TestMethod]
        public void AnIpv6Flow_HasTheSameAddressFields()
        {
            var rec = Flow(34525, 58, 752, 752, 1, 1);
            rec[0x12] = new M2Value(M2Type.Raw, Bytes("FE800000000000000001000200030004"));
            rec[0x14] = new M2Value(M2Type.Raw, Bytes("FF020000000000000000000000000001"));
            AssertRow(Decode(rec), "dscp=0 dst-address=ff02::1 ip-protocol=icmpv6 mac-protocol=ipv6 "
                + "rx=752 rx-packets=1 src-address=fe80::1:2:3:4 tx=752 tx-packets=1");
        }

        // The window's statusbar totals ride on the last flow of every poll; they are not that flow's.
        [TestMethod]
        public void TheWindowsTotals_AreNotTheLastFlowsFields()
        {
            var rec = TcpFlow();
            rec[0x18] = U(5776); rec[0x19] = U(8368); rec[0x1A] = U(6); rec[0x1B] = U(8);
            CollectionAssert.AreEquivalent(Decode(TcpFlow()).Keys.ToList(), Decode(rec).Keys.ToList());
        }

        [DataTestMethod]
        [DataRow("ip-protocol", "tcp", 0x9, 6u, 0x66)]
        [DataRow("ip-protocol", "icmpv6", 0x9, 58u, 0x66)]
        [DataRow("ip-protocol", "any", 0x9, 256u, 0x66)]
        [DataRow("ip-protocol", "99", 0x9, 99u, 0x66)]
        [DataRow("mac-protocol", "any", 0x8, 3u, 0x6B)]
        [DataRow("mac-protocol", "ipv6", 0x8, 34525u, 0x6B)]
        [DataRow("port", "23", 0xA, 23u, 0x67)]
        [DataRow("port", "any", 0xA, 0u, 0x67)]
        [DataRow("src-address", "192.168.4.31/32", 0x2, 520399040u, 0x64)]
        [DataRow("dst-address", "192.168.4.236", 0x5, 3959728320u, 0x65)]
        public void AFilterIsSentOnTheRequestsKey_WithItsFlag(string name, string value, int key, uint wire, int flagKey)
        {
            var sent = Sent(name, value);
            Assert.AreEqual(wire, Convert.ToUInt32(sent[key].Value), name);
            Assert.AreEqual(true, sent[flagKey].Value, name + "'s present flag");
        }

        [TestMethod]
        public void AnAddressFilter_CarriesItsMaskAndItsNegation()
        {
            var sent = Sent("src-address", "!192.168.4.0/24");
            Assert.AreEqual(0x00FFFFFFu, Convert.ToUInt32(sent[0x3].Value));
            Assert.AreEqual(true, sent[0xC8].Value);
            var v6 = Sent("src-address6", "fe80::/10");
            Assert.IsTrue(v6.ContainsKey(0x12), "the IPv6 filter keeps its own name and key");
            Assert.AreEqual(true, v6[0x69].Value);
        }

        [DataTestMethod]
        [DataRow("src-port")]
        [DataRow("dst-port")]
        [DataRow("tx")]
        public void AReadingIsNotAnInput(string name)
            => Assert.ThrowsException<WinboxFieldResolutionException>(() => Resolver().EncodeField(name, "1"));

        // The API's winbox is 8291, winbox-old 3986 and winbox-old-tls 3987 (a torch of connections to each, 7.25.3); the
        // window's list names 3986 'winbox' and 3987 'winbox-tls', and the first match was sent.
        [DataTestMethod]
        [DataRow("winbox", 8291u)]
        [DataRow("winbox-old", 3986u)]
        [DataRow("winbox-old-tls", 3987u)]
        [DataRow("telnet", 23u)]
        public void APortIsNamedAsTheRouterNamesIt(string name, uint port)
        {
            Assert.AreEqual(port, Convert.ToUInt32(Sent("port", name)[0xA].Value), "7.x window");
            Assert.AreEqual(port, Convert.ToUInt32(Sent(Torch6Window, "port", name)[0xA].Value), "6.x window");
        }

        // On 6.x the filter alone collects nothing: the API's port=any src-address=0.0.0.0/0 splits the flows by port and
        // address there, native's answered per protocol only (CHR2, 6.49.21).
        [DataTestMethod]
        [DataRow("src-address", "0.0.0.0/0", 0x64)]
        [DataRow("dst-address", "0.0.0.0/0", 0x65)]
        [DataRow("src-address6", "::/0", 0x69)]
        [DataRow("dst-address6", "::/0", 0x6A)]
        [DataRow("mac-protocol", "ip", 0x6B)]
        [DataRow("mac-protocol", "any", 0x6B)]
        [DataRow("ip-protocol", "any", 0x66)]
        [DataRow("port", "any", 0x67)]
        [DataRow("vlan-id", "any", 0x68)]
        [DataRow("dscp", "any", 0x6C)]
        public void OnRouterOs6_AFilterSwitchesItsColumnOn(string name, string value, int collectKey)
        {
            Assert.AreEqual(true, Sent(Torch6Window, name, value)[collectKey].Value, name + " on 6.x");
            Assert.AreEqual(true, Sent(name, value)[collectKey].Value, name + " on 7.x");
        }

        private static M2Record Sent(string name, string value) => Sent(TorchWindow, name, value);

        private static M2Record Sent(string window, string name, string value)
            => M2Message.ParseAllFields(M2Message.BuildM2(Resolver(window).EncodeField(name, value).ToArray()));

        private static byte[] Bytes(string hex)
            => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(2 * i, 2), 16)).ToArray();
    }
}
