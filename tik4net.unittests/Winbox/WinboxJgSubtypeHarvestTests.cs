// WinboxJgSubtypeHarvestTests.cs — router-free tests for the two .jg harvest rules that decide whether an
// API path is reachable over WinBox-native at all:
//   • interface SUBTYPE windows, which are not handlers of their own but the generic interface table read
//     with a `type` filter — and which are declared through an inherit CHAIN, not a single level;
//   • per-WINDOW singleton-ness, because one handler routinely hosts both a settings item and a list.
//
// Both were coverage gaps that a live suite reported as router facts: an unmapped path skipped with "the
// required RouterOS package may not be installed", and a handler-level singleton answer turned a list into
// one record. The .jg fragments below are the real shapes from RouterOS 7.23.2, cut down to what the rules
// read.

using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxJgSubtypeHarvestTests
    {
        // The generic interface window: the only one with a real handler, and the anchor of every subtype.
        private const string IfaceBase =
            "{name:'Interfaces',c:[{name:'Interface',title:'Interface',type:'map',path:[ 20,0 ],generic:'iface'," +
            "typeon:'type',c:[{name:'type',type:'number',id:'u10001',ro:1},{name:'Name',type:'string',id:'s10006'}]}," +
            "{name:'Interface',title:'EoIP Tunnel',type:'map',inherit:'iface',typevalue:17,c:[" +
            "{name:'Remote Address',type:'addr',id:'m1'}]}]}";

        private static WinboxJgCatalog Parse(string body)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto("[" + body + "]"), "the fragment should parse");
            return catalog;
        }

        [TestMethod]
        public void DirectIfaceSubtype_IsHarvestedWithItsTypeFilter()
        {
            var catalog = Parse(IfaceBase);

            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 0), catalog.GetDerivedPaths()["/interfaces/eoip-tunnel"],
                "a subtype window reads the generic interface handler");
            var filter = catalog.GetSubtypeFilters()["/interfaces/eoip-tunnel"];
            Assert.AreEqual(0x10001, filter.Item1, "filtered on the base window's `type` field key");
            Assert.AreEqual(17, filter.Item2);
        }

        [TestMethod]
        public void InheritChain_ThroughAnIntermediateGeneric_IsHarvested()
        {
            // ppp.jg's real shape: the tunnel windows inherit a generic:'ppp' base which itself inherits
            // 'iface'. Recognising only inherit:'iface' left /interface/l2tp-client with no window at all,
            // and the transport reported that as "the router may not have the package".
            var catalog = Parse(IfaceBase + ",{name:'PPP',c:["
                + "{title:'Interface',type:'map',generic:'ppp',inherit:'iface',typeon:'type',typevalue:4294967295},"
                + "{name:'Interface',title:'L2TP Client',type:'map',inherit:'ppp',prefix:'l2tp-out',typevalue:34}]}");

            var derived = catalog.GetDerivedPaths();
            Assert.IsTrue(derived.ContainsKey("/ppp/l2tp-client"), "the client window is reachable through the chain");
            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 0), derived["/ppp/l2tp-client"]);
            Assert.AreEqual(34, catalog.GetSubtypeFilters()["/ppp/l2tp-client"].Item2);
        }

        /// <summary>
        /// The PPPoE Client window labels its interface list 'Interfaces' (U13). The API's <c>interface</c> has to reach it and
        /// not the generic window's 'Interface' (ufe0001), the record selector: an add that carries that one is refused as existing.
        /// </summary>
        [TestMethod]
        public void PppoeClient_InterfaceIsTheWindowsList_NotTheRecordSelector()
        {
            var catalog = Parse(IfaceBase + ",{name:'PPP',c:["
                + "{title:'Interface',type:'map',generic:'ppp',inherit:'iface',typeon:'type',typevalue:4294967295,c:[{name:'Interface',type:'enm',id:'ufe0001',values:{type:'dynamic',path:[20,0]}}]},"
                + "{name:'Interface',title:'PPPoE Client',type:'map',inherit:'ppp',prefix:'pppoe-out',typevalue:18,c:["
                + "{name:'Interfaces',type:'multinumber',id:'U13',min:1,c:[{type:'enm',values:{type:'dynamic',path:[20,0]}}]}]}]}");
            var resolver = new WinboxFieldResolver("/interface/pppoe-client", new[] { 20, 0 }, catalog, new Dictionary<string, int>(), windowKey: "/ppp/pppoe-client");

            var tlv = resolver.EncodeField("interface", "ether1", (handler, name) => name == "ether1" ? 2 : (int?)null).Single();

            Assert.AreEqual(0x13, (tlv[0] | tlv[1] << 8 | tlv[2] << 16), "the key of 'Interfaces'");
            Assert.AreEqual("interface", resolver.BuildKeyToApiName()[0x13], "read back with the API's name");
        }

        /// <summary>
        /// The monitor reports the session: 'Active AC Name' and 'Active Service Name' as the API's ac-name and service-name, not
        /// the window's configured 'AC Name' and 'Service', and the status the PPP base window shows in its statusbar.
        /// The record is a connected client's (7.25.3), cut to these keys.
        /// </summary>
        [TestMethod]
        public void PppoeClientMonitor_ReportsTheSession_NotTheConfiguredNames()
        {
            var catalog = Parse(IfaceBase + ",{name:'PPP',c:["
                + "{title:'Interface',type:'map',generic:'ppp',inherit:'iface',typeon:'type',typevalue:4294967295},"
                + "{name:'Interface',title:'PPPoE Client',type:'map',inherit:'ppp',prefix:'pppoe-out',typevalue:18,c:["
                + "{name:'Service',type:'string',id:'sf',opt:1},{name:'AC Name',type:'string',id:'s10',opt:1},"
                + "{name:'Active Links',type:'number',id:'ub0008',ro:1},{name:'Active Service Name',type:'string',id:'s1a',ro:1},"
                + "{name:'Active AC Name',type:'string',id:'s19',ro:1},{name:'AC MAC Address',type:'macaddr',id:'r1b',opt:1,ro:1}]}]}");
            var resolver = new WinboxFieldResolver("/interface/pppoe-client/monitor", new[] { 20, 0 }, catalog, new Dictionary<string, int>(), windowKey: "/ppp/pppoe-client");
            M2Value Text(string s) => new M2Value(M2Type.String, s);
            var record = new M2Record
            {
                [0xF] = Text("wanted-svc"), [0x10] = Text("wanted-ac"), [0x1A] = Text("svc"), [0x19] = Text("CHR3"), [0xB0004] = Text("connected"),
                [0xB0007] = new M2Value(M2Type.U32, 1450u), [0xB0009] = new M2Value(M2Type.U32, 38665994u),
            };

            var row = new WinboxRecordCodec(null, null).DecodeRecord(record, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());

            Assert.AreEqual("connected CHR3 svc 1450 10.255.77.2",
                string.Join(" ", row["status"], row["ac-name"], row["service-name"], row["mru"], row["local-address"]));
        }

        /// <summary>
        /// A window without the field (7.21.5) and one that labels value 2 'QKD (deprecated, …)' (7.25.3) both read ppk as the API
        /// prints it: the record's key and values are the same on the two versions.
        /// </summary>
        [DataTestMethod]
        [DataRow("")]
        [DataRow(",{name:'PPK',type:'enm',id:'uc',values:{type:'pair',c:[{type:'static',map:['No','PSK','QKD (deprecated, use Keymat Provider)','PSK IKE Initial']},{type:'dynamic',path:[85,16]}]}}")]
        public void IpsecProfilePpk_ReadsAndWritesTheApisWords_WithAndWithoutAWindowField(string ppk)
        {
            var catalog = Parse("[{name:'IP',c:[{name:'IPsec',c:[{name:'IPsec Profile',title:'Profiles',type:'map',path:[85,13],c:["
                + "{name:'Name',type:'string',id:'sfe0010'}" + ppk + "]}]}]}]");
            var resolver = new WinboxFieldResolver("/ip/ipsec/profile", new[] { 85, 13 }, catalog, new Dictionary<string, int>(), windowKey: "/ip/ipsec/ipsec-profile");
            var codec = new WinboxRecordCodec(null, null);
            string Read(uint value) => codec.DecodeRecord(new M2Record { [0xC] = new M2Value(M2Type.U32, value) },
                resolver.BuildKeyToApiName(), resolver.BuildKeyToField())["ppk"];

            Assert.AreEqual("no psk qkd psk-ike-initial", string.Join(" ", Read(0), Read(1), Read(2), Read(3)));
            foreach (var (word, wire) in new[] { ("no", 0), ("psk", 1), ("qkd", 2), ("psk-ike-initial", 3) })
                Assert.AreEqual((byte)wire, resolver.EncodeField("ppk", word, (h, name) => null).Single().Last(), word);
        }

        [TestMethod]
        public void WildcardTypevalue_IsNotHarvested()
        {
            // A base standing for "any of my subtypes" (typevalue:4294967295) is a SET, not a value: filtering
            // interfaces on type == 4294967295 would match nothing at all.
            var catalog = Parse(IfaceBase + ",{name:'PPP',c:["
                + "{title:'Interface',type:'map',generic:'ppp',inherit:'iface',typeon:'type',typevalue:4294967295}]}");

            Assert.IsFalse(catalog.GetDerivedPaths().ContainsKey("/ppp/interface"));
        }

        [TestMethod]
        public void SubtypeOfABaseDiscriminatingOnAnotherField_IsNotHarvested()
        {
            // wlan6.jg switches to typeon:'hwtype' below the 'Wireless' window, so its hardware variants
            // (Atheros AR5212, …) are told apart by hwtype — NOT by the interface `type` the filter applies.
            // Harvesting them would produce a filter on the wrong field, i.e. a plausible wrong answer.
            var catalog = Parse(IfaceBase + ",{name:'Wireless',c:["
                + "{title:'Wireless',type:'map',generic:'ath',inherit:'iface',typeon:'hwtype',typevalue:35},"
                + "{title:'Wireless (Atheros AR5212)',type:'map',inherit:'ath',typevalue:1}]}");

            var derived = catalog.GetDerivedPaths();
            Assert.IsTrue(derived.ContainsKey("/wireless/wireless"), "the 'type'-discriminated window IS harvested");
            Assert.IsFalse(derived.ContainsKey("/wireless/wireless-(atheros-ar5212)"),
                "but not the one discriminated by hwtype");
        }

        // The routes tree, cut to the rule it exercises: ONE table for both address families, a base that
        // owns its handler and declares typeon:'rtype', and two windows over it. This is the shape that is
        // NOT the interface family — the base has a real path of its own, where an interface subtype base
        // does not — and it had no harvest rule at all, so /ip/route addressed the base and answered with
        // the IPv6 routes too (six rows against the API's two on the lab CHR).
        private const string RouteBase =
            "{name:'Routes',title:'Routes',group:'IP',c:[{name:'Route',title:'All Routes',type:'map'," +
            "path:[ 44,21 ],generic:'route',hide:1,typeon:'rtype',c:[{name:'rtype',type:'number',id:'u81',ro:1}," +
            "{name:'Dst. Address',type:'addr',id:'m105'}]}," +
            "{title:'Routes',type:'map',inherit:'route',typevalue:2,c:[{name:'Distance',type:'number',id:'u107'}]}]}";

        [TestMethod]
        public void NonIfaceSubtype_OverABaseThatOwnsItsHandler_IsHarvested()
        {
            var catalog = Parse(RouteBase);

            var derived = catalog.GetDerivedPaths();
            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(44, 21), derived["/ip/routes/routes"],
                "the IPv4 window reads the shared routes table");
            var filter = catalog.GetSubtypeFilters()["/ip/routes/routes"];
            Assert.AreEqual(0x81, filter.Item1, "filtered on the base window's own `rtype` key, not on `type`");
            Assert.AreEqual(2, filter.Item2);
        }

        [TestMethod]
        public void ANonIfaceGenericInheritedAcrossPlugins_ResolvesToTheSameTable()
        {
            // ipv6.jg declares `inherit:'route'` for a generic that lives in roteros.jg. roteros.jg is
            // parsed first by design, so the base is registered before anything inherits it — this pins
            // that, because the two families sharing one table is the whole reason a filter is needed.
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto("[" + RouteBase + "]"));
            Assert.IsTrue(catalog.TryParseInto(
                "[{name:'Routes',title:'Routes',group:'IPv6',c:[{title:'Routes6',type:'map'," +
                "inherit:'route',typevalue:3,c:[{name:'Distance',type:'number',id:'u107'}]}]}]"));

            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(44, 21),
                catalog.GetDerivedPaths()["/ipv6/routes/routes6"]);
            Assert.AreEqual(3, catalog.GetSubtypeFilters()["/ipv6/routes/routes6"].Item2,
                "the IPv6 window filters the same table on the other rtype");
        }

        [TestMethod]
        public void ANonIfaceBaseWithoutADiscriminator_IsNotHarvested()
        {
            // No `typeon` field to filter on means there is nothing to tell the children apart with, and
            // registering the window anyway would answer with the base's whole table under a subtype's name.
            var catalog = Parse(
                "{name:'Things',c:[{name:'Thing',title:'All Things',type:'map',path:[ 60,1 ],generic:'thing'}," +
                "{title:'Some Things',type:'map',inherit:'thing',typevalue:2,c:[{name:'X',type:'number',id:'u1'}]}]}");

            Assert.IsFalse(catalog.GetDerivedPaths().ContainsKey("/things/some-things"),
                "a base with no resolvable discriminator cannot filter its children");
        }

        [TestMethod]
        public void SingletonIsRecordedPerWindow_NotPerHandler()
        {
            // [28,0] is both the UPnP settings singleton and the per-interface list. Asking the HANDLER
            // answers "singleton" for both, so the list came back as a single record.
            var catalog = Parse("{name:'UPnP',title:'UPnP',group:'IP',c:["
                + "{name:'UPnP Settings',title:'UPnP Settings',type:'item',path:[ 28,0 ],c:[{name:'Enabled',type:'bool',id:'b1'}]},"
                + "{name:'UPnP',title:'Interfaces',type:'map',path:[ 28,0 ],c:[{name:'Type',type:'number',id:'u2'}]}]}");

            Assert.IsTrue(catalog.TryIsSingletonPath("/ip/upnp/upnp-settings", out bool settings) && settings,
                "the settings window is a singleton");
            Assert.IsTrue(catalog.TryIsSingletonPath("/ip/upnp/upnp", out bool list) && !list,
                "the interface list on the SAME handler is not");
            Assert.IsTrue(catalog.IsSingletonHandler(new[] { 28, 0 }),
                "the handler-level answer cannot tell them apart — which is why the per-window one exists");
            Assert.IsFalse(catalog.TryIsSingletonPath("/ip/upnp/nothing-here", out _),
                "an unknown path leaves the caller on the handler-level fallback");
        }

        [TestMethod]
        public void HandlerMap_ResolveDerivedKey_NamesTheWindowBehindAnAliasedPath()
        {
            var map = new WinboxHandlerMap();
            map.SetDerivedPaths(new Dictionary<string, WinboxHandler>(System.StringComparer.OrdinalIgnoreCase)
            {
                ["/ip/upnp/upnp-settings"] = new[] { 28, 0 },
                ["/ip/upnp/upnp"] = new[] { 28, 0 },
            });

            // Shipped aliases: /ip/upnp is the settings window, /ip/upnp/interfaces the list — same handler,
            // so only the derived KEY can tell a caller which window it is really reading.
            Assert.AreEqual("/ip/upnp/upnp-settings", map.ResolveDerivedKey("/ip/upnp"));
            Assert.AreEqual("/ip/upnp/upnp", map.ResolveDerivedKey("/ip/upnp/interfaces"));

            map.AddOverride("/ip/upnp", new[] { 99, 9 });
            Assert.IsNull(map.ResolveDerivedKey("/ip/upnp"),
                "a raw handler override names no window, so the caller falls back to the handler-level answer");
        }
    }
}
