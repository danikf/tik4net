// WinboxPingInputTests.cs — the inputs of /ping and /tool/traceroute that WinBox's windows spell another way than the API.
//
// RouterOS 7's windows have no Interface and no VRF: their target is an addr with allow '46v%Dm' (7.25.3), '46viDm' (7.21.5)
// or '46viD' (traceroute), which carries both. RouterOS 6's have an Interface of their own and a union target, and label the
// ping interval 'Timeout'. Router-free: the windows' request fields, cut down.

using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Connection;
using tik4net.Winbox;
using tik4net.WinboxNative;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxPingInputTests
    {
        private const string Ping7 = "{name:'Ping To',type:'addr',id:'m16',allow:'46viDm',req:1},"
            + "{name:'Interval',type:'number',id:'u2',def:1000,max:5000,min:10,postfix:'ms'},{name:'Dont Fragment',type:'bool',id:'b4'}";
        private const string Ping6 = "{name:'Ping To',type:'union',single:1,c:[{name:'Ping To IP4',type:'ipaddr',id:'u1'},"
            + "{name:'Ping To IP6',type:'ip6addr',id:'ae'},{name:'Ping To MAC',type:'macaddr',id:'r8'}]},"
            + "{name:'Interface',type:'opt',c:[{type:'enm',id:'ua',values:{type:'dynamic',path:[ 20,0 ]}}]},"
            + "{name:'Timeout',type:'number',id:'u2',def:1000,max:5000,min:10,postfix:'ms'},{name:'Dont Fragment',type:'bool',id:'b4'}";

        private static WinboxFieldResolver Resolver(string request, string path = "/ping")
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto("[{name:'Ping',group:'Tools',c:[{title:'Ping',type:'query',path:[22],autorefresh:1000,"
                + "cancelcmd:16646161,request:[" + request + "],startcmd:16646159,c:[{name:'Seq #',type:'number',id:'uf'}]}]}]"));
            return new WinboxFieldResolver(path, new[] { 22 }, catalog, new Dictionary<string, int>());
        }

        private static string Inputs(string request, params (string Name, string Value)[] inputs)
        {
            var command = new TikCommandDescriptor("/ping", inputs
                .Select(i => (ITikCommandParameter)new TikCommandParameter(i.Name, i.Value, TikCommandParameterFormat.Filter)).ToList());
            return string.Join(" ", WinboxNativeMonitor.WithQualifiedTarget(command, Resolver(request)).Parameters.Select(p => p.Name + "=" + p.Value));
        }

        [TestMethod]
        public void InterfaceAndVrfRideInTheTarget_WhereTheWindowTakesThemThere()
        {
            Assert.AreEqual("address=192.0.2.1%ether1@main count=2",
                Inputs(Ping7, ("address", "192.0.2.1"), ("count", "2"), ("vrf", "main"), ("interface", "ether1")));
            Assert.AreEqual("address=192.0.2.1@main", Inputs(Ping7, ("address", "192.0.2.1"), ("vrf", "main")));
            Assert.AreEqual("address=192.0.2.1 count=2", Inputs(Ping7, ("address", "192.0.2.1"), ("count", "2")));
        }

        [TestMethod]
        public void AnInterfaceFieldOfTheWindowsOwnIsUsed_AndAVrfItHasNoPlaceForIsLeftToBeRefused()
            => Assert.AreEqual("address=192.0.2.1 interface=ether1 vrf=main",
                Inputs(Ping6, ("address", "192.0.2.1"), ("interface", "ether1"), ("vrf", "main")));

        [DataTestMethod]
        [DataRow(Ping7)]
        [DataRow(Ping6)]
        public void TheIntervalIsWrittenInMilliseconds_WhateverTheWindowCallsIt(string request)
        {
            var field = Encoded(Resolver(request).EncodeField("interval", "200ms", allowReadOnly: true));
            Assert.AreEqual(200L, System.Convert.ToInt64(field[0x2].Value));
        }

        [DataTestMethod]
        [DataRow(Ping7)]
        [DataRow(Ping6)]
        public void DoNotFragmentIsTheWindowsDontFragment(string request)
        {
            Assert.AreEqual(true, Encoded(Resolver(request).EncodeField("do-not-fragment", "yes", allowReadOnly: true))[0x4].Value);
            Assert.AreEqual(false, Encoded(Resolver(request).EncodeField("do-not-fragment", "no", allowReadOnly: true))[0x4].Value);
        }

        [TestMethod]
        public void AMacTargetIsSentAsAMac_NotAsAHostName()
        {
            var target = (M2Record)Encoded(Resolver(Ping7).EncodeField("address", "AA:BB:CC:DD:EE:FF", allowReadOnly: true))[0x16].Value;
            Assert.IsTrue(target.ContainsKey(0xFEFF2F));
            Assert.IsFalse(target.ContainsKey(0xFEFF26));

            target = (M2Record)Encoded(Resolver(Ping7).EncodeField("address", "example.com", allowReadOnly: true))[0x16].Value;
            Assert.AreEqual("example.com", target[0xFEFF26].Value);
        }

        [TestMethod]
        public void OnRouterOs6EachAddressFamilyHasItsOwnKey()
        {
            CollectionAssert.AreEqual(new[] { 0x1 }, Keys("192.0.2.1"));
            CollectionAssert.AreEqual(new[] { 0xE }, Keys("2001:db8::1"));
            CollectionAssert.AreEqual(new[] { 0x8 }, Keys("AA:BB:CC:DD:EE:FF"));
            Assert.ThrowsException<WinboxFieldValueException>(() => Keys("example.com"));

            int[] Keys(string address) => Encoded(Resolver(Ping6).EncodeField("address", address, allowReadOnly: true)).Keys.ToArray();
        }

        private static M2Record Encoded(IEnumerable<byte[]> fields)
            => M2Message.ParseAllFields(new[] { (byte)'M', (byte)'2' }.Concat(fields.SelectMany(f => f)).ToArray());
    }
}
