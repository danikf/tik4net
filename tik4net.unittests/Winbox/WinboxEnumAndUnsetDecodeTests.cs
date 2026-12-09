// WinboxEnumAndUnsetDecodeTests.cs — router-free tests for the decode steps where the RAW WIRE FORM was
// reaching the caller instead of the value RouterOS's own API reports for the same record.
//
// All four rules were established against the live router (7.23.2) rather than guessed — the API column in
// each test is what /ip/proxy, /ip/ssh, /ip/ipsec/proposal, /system/logging/action and /ip/proxy/access
// actually print. The .jg fragments are the real declarations, cut down to what the decode reads.

using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxEnumAndUnsetDecodeTests
    {
        private static WinboxJgCatalog Parse(string body)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(body), "the trimmed window must parse");
            return catalog;
        }

        // Decode one record the way the connection does: resolver → key maps → codec. `ops` is null because
        // none of these fields is a dynamic reference, so nothing is ever read from a router.
        private static Dictionary<string, string> Decode(
            WinboxJgCatalog catalog, int[] handler, M2Record rec)
        {
            var resolver = new WinboxFieldResolver(null, handler, catalog, new Dictionary<string, int>());
            return new WinboxRecordCodec(null, catalog)
                .DecodeRecord(rec, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());
        }

        private static M2Record Rec(params (int key, M2Type type, object val)[] fields)
        {
            var rec = new M2Record();
            foreach (var f in fields) rec[f.key] = new M2Value(f.type, f.val);
            return rec;
        }

        // ── nested `values:` wrappers ──────────────────────────────────────────

        // secure.jg, IPsec Proposal [85,7]: the map sits under enumfilter → defenum → static, and the labels
        // spell the numeric value out ('modp1024 (2)') where the API says 'modp1024'.
        private const string IpsecProposalWindow =
            "[{name:'IPsec Proposal',type:'map',path:[ 85,7 ],c:[" +
            "{name:'Name',type:'string',id:'sfe0010'}," +
            "{name:'Lifetime',type:'interval',id:'u2',def:1800,opt:1}," +
            "{name:'PFS Group',type:'enm',id:'u4',values:{type:'enumfilter',filters:[{id:0},{id:2},{id:14}]," +
              "values:{type:'defenum',defid:0,defname:'none',values:{type:'static',map:{" +
              "1:'modp768 (1)',2:'modp1024 (2)',14:'modp2048 (14)'}}}}}]}]";

        [TestMethod]
        public void AnEnumMapNestedUnderEnumfilterAndDefenumIsFound()
        {
            var fields = Parse(IpsecProposalWindow).GetHandlerFields(new[] { 85, 7 });

            Assert.IsTrue(fields.TryGetValue("pfs-group", out var pfs));
            Assert.IsNotNull(pfs.EnumMap, "reading only the top level of `values` left this field with no map");
            Assert.AreEqual("modp1024", pfs.EnumMap[2], "the ' (2)' in the WinBox label is display decoration");
            Assert.AreEqual("none", pfs.EnumMap[0], "the defenum's own id/name belongs in the map too");
        }

        [TestMethod]
        public void TheParenthesisedValueIsAlwaysStripped()
        {
            // This used to strip only when the number equalled the bit KEY, to protect a label that genuinely
            // ends in a parenthesised number. The router disproved that: the number is the DH GROUP, which
            // merely coincides with the bit key for the classic MODP groups, so 'x25519 (31)' sits at bit 22
            // and kept its suffix — reading as 'x25519-(31)' where the API says 'x25519'. A sweep of the whole
            // 7.23.2 catalog finds exactly twelve labels of this shape and every one is a DH group, so the case
            // the old rule protected does not exist.
            var catalog = Parse("[{name:'W',type:'map',path:[ 9,9 ],c:[{name:'F',type:'enm',id:'u1'," +
                "values:{type:'static',map:{2:'modp1024 (2)',22:'x25519 (31)',3:'plain'}}}]}]");
            var map = catalog.GetHandlerFields(new[] { 9, 9 })["f"].EnumMap;

            Assert.AreEqual("modp1024", map[2], "the number here happens to be the key");
            Assert.AreEqual("x25519", map[22], "and here it is not — the API prints x25519 either way");
            Assert.AreEqual("plain", map[3], "a label with no such suffix is untouched");
        }

        [TestMethod]
        public void PfsGroupDecodesToTheApiValue()
        {
            var decoded = Decode(Parse(IpsecProposalWindow), new[] { 85, 7 },
                Rec((0x4, M2Type.U32, (uint)2), (0xFE0010, M2Type.String, "default")));

            Assert.AreEqual("modp1024", decoded["pfs-group"], "the API prints pfs-group=modp1024 for this row");
        }

        [TestMethod]
        public void AnOrdinaryDefaultIsStillAValueThatGetsReported()
        {
            // Only the u32 unset MARKER is treated as "not set". A proposal's lifetime declares def:1800 and
            // the API prints lifetime=30m for a row carrying exactly that — dropping every value that equals
            // its default would empty half of every record.
            var decoded = Decode(Parse(IpsecProposalWindow), new[] { 85, 7 },
                Rec((0x2, M2Type.U32, (uint)1800)));

            Assert.IsTrue(decoded.ContainsKey("lifetime"));
            // 30m, not 1800 — this test asserted the raw second count until the interval decoder existed,
            // while its own sentence above already said what the API prints. The point it makes is that the
            // field is REPORTED, not swallowed as unset; how it renders is 26.2d's business.
            Assert.AreEqual("30m", decoded["lifetime"]);
        }

        // ── list fields whose elements are literals ────────────────────────────

        // roteros.jg Web Proxy Settings [96,1] 'Port' (a multinumber of plain numbers) and secure.jg SSH
        // Settings [8,2] 'Ciphers' (a multinumber whose element is a static enum).
        private const string PortAndCiphers =
            "[{name:'Web Proxy Settings',type:'item',path:[ 96,1 ],c:[" +
            "{name:'Port',type:'multinumber',id:'U2',min:1,c:[{type:'number',max:65535,min:1}]}]}," +
            "{name:'SSH Settings',type:'item',path:[ 8,2 ],c:[" +
            "{name:'Ciphers',type:'multinumber',id:'Ub',c:[{type:'enm',values:{type:'static'," +
              "map:{0:'Auto',1:'AES GCM',2:'AES CTR'}}}]}]}]";

        [TestMethod]
        public void AListOfPlainNumbersDecodesToTheNumbers()
        {
            var catalog = Parse(PortAndCiphers);

            Assert.AreEqual("8080",
                Decode(catalog, new[] { 96, 1 }, Rec((0x2, M2Type.U32Array, "[8080]")))["port"],
                "the API prints port=8080, not the wire form [8080]");
            Assert.AreEqual("8080,3128",
                Decode(catalog, new[] { 96, 1 }, Rec((0x2, M2Type.U32Array, "[8080,3128]")))["port"]);
        }

        [TestMethod]
        public void AListOfStaticEnumElementsDecodesToTheLabels()
        {
            var catalog = Parse(PortAndCiphers);

            Assert.AreEqual("auto",
                Decode(catalog, new[] { 8, 2 }, Rec((0xB, M2Type.U32Array, "[0]")))["ciphers"],
                "the API prints ciphers=auto for this row");
            Assert.AreEqual("aes-gcm,aes-ctr",
                Decode(catalog, new[] { 8, 2 }, Rec((0xB, M2Type.U32Array, "[1,2]")))["ciphers"]);
        }

        [TestMethod]
        public void AnElementTheMapDoesNotNameStaysNumericRatherThanVanishing()
        {
            // A shorter list would read as "the router has fewer of these" — the value must stay visible.
            Assert.AreEqual("auto,9",
                Decode(Parse(PortAndCiphers), new[] { 8, 2 }, Rec((0xB, M2Type.U32Array, "[0,9]")))["ciphers"]);
        }

        // ── "not set" is not a value ───────────────────────────────────────────

        // roteros.jg Web Proxy Rule [96,3]: every matcher is opt-wrapped, and the router sends the key with
        // the flag down for a rule that does not use it.
        private const string ProxyRuleWindow =
            "[{name:'Web Proxy Rule',type:'map',path:[ 96,3 ],c:[" +
            "{name:'Method',type:'opt',id:'bc86',c:[{type:'not',id:'bc22',c:[{type:'string',id:'sbc1'," +
              "values:{type:'static',map:['GET','HEAD','POST']}}]}]}," +
            "{name:'Action',type:'enm',id:'ubc6',values:{type:'static',map:[ 'allow','deny' ]}}]}]";

        [TestMethod]
        public void AnOptWrappedFieldWhoseFlagIsDownIsNotReportedAtAll()
        {
            var catalog = Parse(ProxyRuleWindow);

            var unset = Decode(catalog, new[] { 96, 3 },
                Rec((0xBC1, M2Type.String, ""), (0xC86, M2Type.Bool, false), (0xBC6, M2Type.U32, (uint)1)));
            Assert.IsFalse(unset.ContainsKey("method"),
                "the API leaves 'method' out of a rule that does not match on it — an empty string is not the same answer");
            Assert.AreEqual("deny", unset["action"], "the rest of the row is unaffected");

            var set = Decode(catalog, new[] { 96, 3 },
                Rec((0xBC1, M2Type.String, "GET"), (0xC86, M2Type.Bool, true), (0xBC6, M2Type.U32, (uint)1)));
            Assert.AreEqual("GET", set["method"], "with the flag up it is a value like any other");
        }

        // roteros.jg Firewall Rule: a scalar under a `not` wrapper — an address and a list name — whose flag is the
        // '!' the API prints on the whole value (7.24.4: src-address=!10.0.0.0/8, src-address-list=!t4nlist).
        private const string NegatedScalarWindow =
            "[{name:'Firewall Rule',type:'map',path:[ 9,8 ],c:[" +
            "{name:'Src. Address',type:'opt',id:'bcf',c:[{type:'not',id:'b10',c:[{type:'network',id:'u6',maskid:'u7'}]}]}," +
            "{name:'Src. Address List',type:'opt',id:'bd1',c:[{type:'not',id:'b12',c:[{type:'string',id:'s13'}]}]}]}]";

        [TestMethod]
        public void ANotWrappedScalarWhoseFlagIsUpReadsWithTheBang()
        {
            var catalog = Parse(NegatedScalarWindow);

            var negated = Decode(catalog, new[] { 9, 8 }, Rec(
                (0xCF, M2Type.Bool, true), (0x10, M2Type.Bool, true), (0x6, M2Type.U32, (uint)0x0000000A), (0x7, M2Type.U32, 0x000000FFu),
                (0xD1, M2Type.Bool, true), (0x12, M2Type.Bool, true), (0x13, M2Type.String, "t4nlist")));
            Assert.AreEqual("!10.0.0.0/8", negated["src-address"], "reading the value alone turns the matcher into its opposite");
            Assert.AreEqual("!t4nlist", negated["src-address-list"]);

            var plain = Decode(catalog, new[] { 9, 8 }, Rec(
                (0xCF, M2Type.Bool, true), (0x10, M2Type.Bool, false), (0x6, M2Type.U32, (uint)0x0000000A), (0x7, M2Type.U32, 0x000000FFu)));
            Assert.AreEqual("10.0.0.0/8", plain["src-address"]);
        }

        // roteros.jg Log Action [3,1] 'Syslog Severity': a number whose declared default IS the u32 unset
        // marker (its real domain is 0-7), versus 'Max. Cache Size', where 4294967295 is a NAMED value.
        private const string SentinelWindow =
            "[{name:'Log Action',type:'map',path:[ 3,1 ],c:[" +
            "{name:'Name',type:'string',id:'s1'}," +
            "{name:'Syslog Severity',type:'number',id:'ue',def:4294967295,max:7,opt:1," +
              "values:{type:'static',map:['emergency','alert','critical','error']}}," +
            "{name:'Max Cache Size',type:'enm',id:'ub',values:{type:'static'," +
              "map:{0:'none',4294967295:'unlimited'}}}]}]";

        [TestMethod]
        public void TheU32UnsetMarkerIsNotReportedAsANumber()
        {
            var decoded = Decode(Parse(SentinelWindow), new[] { 3, 1 },
                Rec((0xE, M2Type.U32, 4294967295u), (0x1, M2Type.String, "remote")));

            // Never the raw number, which is the point of the marker rule. This field is one of the few the
            // marker is a WORD for: the API prints the stock remote action's as `auto` — 6.49.13 always, 7.24
            // once remote-log-format=syslog (WinboxRecordCodec.SentinelSpelledAsWord).
            Assert.AreEqual("auto", decoded["syslog-severity"]);
            Assert.AreEqual("remote", decoded["name"]);
        }

        [TestMethod]
        public void ASetSeverityIsReportedNormally()
        {
            var decoded = Decode(Parse(SentinelWindow), new[] { 3, 1 }, Rec((0xE, M2Type.U32, (uint)3)));

            Assert.AreEqual("error", decoded["syslog-severity"]);
        }

        [TestMethod]
        public void TheSameNumberIsKeptWhereTheCatalogGivesItAName()
        {
            // /ip/proxy max-cache-size=unlimited IS 4294967295 on the wire, and the API prints it. The
            // sentinel rule must not swallow a value the catalog names.
            var decoded = Decode(Parse(SentinelWindow), new[] { 3, 1 }, Rec((0xB, M2Type.U32, 4294967295u)));

            Assert.AreEqual("unlimited", decoded["max-cache-size"]);
        }

        // ── the fourth way of saying "not set": an opt enum outside its own map ─

        // roteros.jg Certificate [19,1]. 'Digest Algorithm' carries the opt:1 ATTRIBUTE (not an opt WRAPPER —
        // there is no flag key here) and a static map that has no member 0. 'Key Type' is the control case:
        // opt:1 as well, but its value IS in its map. Live on 7.23.2 an UNSIGNED certificate's record carries
        // u85=0 and u87=1, and the API prints key-type=rsa with no digest-algorithm at all.
        private const string CertificateWindow =
            "[{name:'Certificate',type:'map',path:[ 19,1 ],c:[" +
            "{name:'Name',type:'string',id:'sfe0010'}," +
            "{name:'Digest Algorithm',type:'enm',id:'u85',opt:1,values:{type:'static'," +
              "map:{4:'md5',64:'sha1',672:'sha256',673:'sha384',674:'sha512'}}}," +
            "{name:'Key Type',type:'enm',id:'u87',opt:1,values:{type:'static',map:{1:'RSA',2:'DSA',3:'EC'}}}," +
            "{name:'Trust Store',type:'enm',id:'u25',values:{type:'static',map:{1:'none',2:'all'}}}]}]";

        [TestMethod]
        public void AnOptEnumOutsideItsOwnMapIsNotSet()
        {
            // webfig's types.enm.tostr: enum2string misses, then `if(attrs.opt) return ''`. RouterOS's API
            // says the same thing by leaving the field out of the row — so must we, or the O/R mapper is
            // handed a '0' it cannot convert (which is how this surfaced: a certificate created without a
            // digest-algorithm failed to load back over native).
            var decoded = Decode(Parse(CertificateWindow), new[] { 19, 1 },
                Rec((0x85, M2Type.U32, (byte)0), (0x87, M2Type.U32, (byte)1), (0xFE0010, M2Type.String, "unsigned-cert")));

            Assert.IsFalse(decoded.ContainsKey("digest-algorithm"),
                "0 is not a member of this enum, and the field is opt — the API prints no digest-algorithm");
            Assert.AreEqual("rsa", decoded["key-type"], "an opt enum whose value IS mapped is a normal value");
        }

        [TestMethod]
        public void AMappedValueOnTheSameFieldIsStillReported()
        {
            // The signed certificates on the same table carry u85=672, and the API prints sha256. The rule
            // must key on the value being outside the map, not on the field being optional.
            var decoded = Decode(Parse(CertificateWindow), new[] { 19, 1 },
                Rec((0x85, M2Type.U32, 672u), (0xFE0010, M2Type.String, "ca")));

            Assert.AreEqual("sha256", decoded["digest-algorithm"]);
        }

        [TestMethod]
        public void ANonOptEnumOutsideItsMapKeepsTheRawValue()
        {
            // Without opt, webfig renders the literal 'unknown' — it is not saying "not set", it is saying
            // the catalog and the router disagree. Dropping the field here would hide a stale .jg after a
            // RouterOS upgrade, so the raw text survives (and the codec traces it).
            var decoded = Decode(Parse(CertificateWindow), new[] { 19, 1 }, Rec((0x25, M2Type.U32, 9u)));

            Assert.AreEqual("9", decoded["trust-store"]);
        }

        // ── the rest of the list family renders like the list family ──────────

        // ppp.jg PPP Profile 'Address List' (multistring, its child a string with a dropdown source),
        // roteros.jg RoMON 'Secrets' (multistring of secrets) and DNS 'Dynamic Servers' (a plain `multi`
        // whose elements are addr compounds). None of the three had a case before: an empty one reached the
        // caller as the literal "[]" and dynamic-servers as the raw u32 behind each addr.
        private const string ListFamilyWindow =
            "[{name:'PPP Profile',type:'map',path:[ 70,1 ],c:[" +
            "{name:'Address List',type:'multistring',id:'S1e',c:[{type:'string',sorted:1," +
              "values:{type:'dynamic',path:[ 20,34 ]}}]}," +
            "{name:'Broadcast Addresses',type:'multiipaddr',id:'Ua',c:[{type:'ipaddr'}]}," +
            "{name:'Dynamic Servers',type:'multi',id:'Mb',ro:1,c:[{type:'addr',allow:'46v'}]}]}]";

        [TestMethod]
        public void AnEmptyListIsEmpty()
        {
            var decoded = Decode(Parse(ListFamilyWindow), new[] { 70, 1 },
                Rec((0x1E, M2Type.StringArray, "[]"), (0xA, M2Type.U32Array, "[]")));

            Assert.AreEqual("", decoded["address-list"], "the API prints address-list= for a profile with none");
            Assert.AreEqual("", decoded["broadcast-addresses"]);
        }

        [TestMethod]
        public void AMultistringKeepsItsElementsAsText()
        {
            // The element's `values:{type:'dynamic'}` is the dropdown's SOURCE, not the wire form — a
            // multistring already carries text, so it must not be run through reference resolution the way
            // the log's topics (a multinumber of ids) is.
            var decoded = Decode(Parse(ListFamilyWindow), new[] { 70, 1 },
                Rec((0x1E, M2Type.StringArray, "[allowed,blocked]")));

            Assert.AreEqual("allowed,blocked", decoded["address-list"]);
        }

        [TestMethod]
        public void AMultiipaddrElementIsUnpackedLikeAScalarIp()
        {
            // 17082560 == 0x0104A8C0, whose bytes ARE the quad in order — the same wire form a scalar ipaddr
            // uses, and the number the live audit captured for /ip/dns's first dynamic server.
            var decoded = Decode(Parse(ListFamilyWindow), new[] { 70, 1 },
                Rec((0xA, M2Type.U32Array, "[17082560]")));

            Assert.AreEqual("192.168.4.1", decoded["broadcast-addresses"]);
        }

        [TestMethod]
        public void AMultiOfAddrCompoundsRendersEachAddress()
        {
            // types.multi.tostr hands each element to the CHILD's tostr — here types.addr.tostr, which reads
            // the compound by sub-key. Rendering the submessage generically gave the raw u32 instead
            // (/ip/dns dynamic-servers read '17082560,3445500682' where the API says the addresses).
            var elements = new List<M2Record>
            {
                new M2Record { [0xFEFF20] = new M2Value(M2Type.U32, 17082560u) },
                new M2Record { [0xFEFF20] = new M2Value(M2Type.U32, 33859776u) },
            };
            var decoded = Decode(Parse(ListFamilyWindow), new[] { 70, 1 },
                Rec((0xB, M2Type.MessageArray, elements)));

            Assert.AreEqual("192.168.4.1,192.168.4.2", decoded["dynamic-servers"]);
        }

        // ── a macaddr arrives as hex text, not as bytes ────────────────────────

        private const string MacWindow =
            "[{name:'ARP',type:'map',path:[ 20,5 ],c:[" +
            "{name:'MAC Address',type:'macaddr',id:'r2',opt:1}," +
            "{name:'Name',type:'string',id:'sfe0010'}]}]";

        [TestMethod]
        public void AMacAddressIsGroupedIntoOctets()
        {
            // M2Message renders an FT_RAW value as unseparated uppercase hex, never as a byte[] — so the
            // macaddr case had a decoder that no live value ever reached, and /interface/ethernet, /ip/arp,
            // /ip/neighbor and /tool/romon all reported one 12-digit run.
            var decoded = Decode(Parse(MacWindow), new[] { 20, 5 },
                Rec((0x2, M2Type.Raw, "AABBCCDDEEFF")));

            Assert.AreEqual("AA:BB:CC:DD:EE:FF", decoded["mac-address"]);
        }

        [TestMethod]
        public void AnAlreadySeparatedMacIsLeftAlone()
        {
            var decoded = Decode(Parse(MacWindow), new[] { 20, 5 },
                Rec((0x2, M2Type.Raw, "AA:BB:CC:DD:EE:FF")));

            Assert.AreEqual("AA:BB:CC:DD:EE:FF", decoded["mac-address"]);
        }

        [TestMethod]
        public void AValueThatIsNotAMacIsNotReported()
        {
            // The generic /interface window's MAC key holds a WireGuard interface's public key and a GRE
            // tunnel's u32 0 (7.24.4), and the API prints no mac-address on either row. A value that is not
            // six bytes is the router saying the field does not apply — never sliced into pairs, never shown.
            var decoded = Decode(Parse(MacWindow), new[] { 20, 5 },
                Rec((0x2, M2Type.Raw, "unknown")));

            Assert.IsFalse(decoded.ContainsKey("mac-address"));
        }

        [TestMethod]
        public void AZeroUnderAMacKeyIsNotReported()
        {
            // A GRE or IPIP tunnel's row carries u32 0 under the generic /interface window's MAC key (7.24.4).
            var decoded = Decode(Parse(MacWindow), new[] { 20, 5 }, Rec((0x2, M2Type.U32, (uint)0)));

            Assert.IsFalse(decoded.ContainsKey("mac-address"));
        }

        // ── enum members whose case is part of the word ───────────────────────

        // /ip/traffic-flow cache-entries and /snmp/community's protocols, trimmed. The router's completion offers
        // '1k … 512k, 1M … 32M' and 'MD5 SHA1' (7.24.4); the catalog's labels are the same words.
        private const string CaseWindow =
            "[{name:'Case',type:'map',path:[ 20,6 ],c:[" +
            "{name:'Cache Entries',type:'enm',id:'u2',values:{type:'static',map:{1:'1k',2:'1M',3:'512k'}}}," +
            "{name:'Authentication Protocol',type:'enm',id:'u3',values:{type:'static',map:{0:'MD5',1:'SHA1'}}}," +
            "{name:'Mode',type:'enm',id:'u4',values:{type:'static',map:{0:'TKIP',1:'Ethernet'}}}]}]";

        [TestMethod]
        public void AQuantityMemberKeepsItsSuffixCase()
        {
            var decoded = Decode(Parse(CaseWindow), new[] { 20, 6 }, Rec((0x2, M2Type.U32, (uint)2)));

            Assert.AreEqual("1M", decoded["cache-entries"], "1m is not 1M");
        }

        [TestMethod]
        public void ARouterTokenVocabularyKeepsItsCase()
        {
            var decoded = Decode(Parse(CaseWindow), new[] { 20, 6 }, Rec((0x3, M2Type.U32, (uint)0)));

            Assert.AreEqual("MD5", decoded["authentication-protocol"]);
        }

        [TestMethod]
        public void AnyOtherMemberIsStillNormalized()
        {
            // Upper case alone is no rule: RouterOS prints most of the catalog's all-caps members lower-cased.
            var decoded = Decode(Parse(CaseWindow), new[] { 20, 6 }, Rec((0x4, M2Type.U32, (uint)0)));

            Assert.AreEqual("tkip", decoded["mode"]);
        }

        // ── a u32 enum member above int.MaxValue ──────────────────────────────

        // wave2.jg Security Profile 'EAP Methods' and roteros.jg Traffic Flow 'Interfaces' both name
        // 0xFFFFFFFF in their element map. The map itself held it (the parser reads the key as a long and
        // casts unchecked); the LOOKUP parsed the wire element as an int, which 4294967295 is not, so it
        // never ran and the number reached the caller raw.
        private const string BigMemberWindow =
            "[{name:'Security Profile',type:'map',path:[ 88,1 ],c:[" +
            "{name:'EAP Methods',type:'multinumber',id:'U16',c:[{type:'enm',def:4294967295," +
              "values:{type:'static',map:{13:'EAP-TLS',25:'PEAP',4294967295:'passthrough'}}}]}]}]";

        [TestMethod]
        public void AnEnumMemberAboveIntMaxValueIsFoundInAList()
        {
            var decoded = Decode(Parse(BigMemberWindow), new[] { 88, 1 },
                Rec((0x16, M2Type.U32Array, "[4294967295]")));

            Assert.AreEqual("passthrough", decoded["eap-methods"],
                "the API prints eap-methods=passthrough for this row");
        }

        [TestMethod]
        public void OrdinaryMembersOfTheSameListStillResolve()
        {
            var decoded = Decode(Parse(BigMemberWindow), new[] { 88, 1 },
                Rec((0x16, M2Type.U32Array, "[13,25]")));

            Assert.AreEqual("eap-tls,peap", decoded["eap-methods"]);
        }

        [TestMethod]
        public void AMapNestedFourWrappersDeepIsStillFound()
        {
            // /ip/traffic-flow 'Interfaces' is enm → pair → pair → static, and each wrapper costs two levels
            // (the node, then the list under its `c`) — nine down from the field. The old depth guard of 5
            // cut it off, so the field had no map at all and `interfaces=all` read as 4294967295.
            var catalog = Parse(
                "[{name:'Traffic Flow Settings',type:'item',path:[ 97,1 ],c:[" +
                "{name:'Interfaces',type:'multinumber',id:'U2',max:16,min:1,c:[{type:'enm',values:{type:'pair'," +
                  "c:[{type:'pair',c:[{type:'static',map:{0:'local',4294967295:'all'}}," +
                  "{type:'dynamic',path:[ 20,0 ]}]},{type:'dynamic',path:[ 20,90 ]}]}}]}]}]");

            var map = catalog.GetHandlerFields(new[] { 97, 1 })["interfaces"].EnumMap;
            Assert.IsNotNull(map, "the map is four wrappers down, which is not the same as absent");
            Assert.AreEqual("all", map[unchecked((int)4294967295L)]);
            Assert.AreEqual("local", map[0]);
        }

        // ── the order a set prints in ──────────────────────────────────────────

        private const string SetOrderWindow =
            "[{name:'L2TP Server',type:'item',path:[ 70,9 ],c:[" +
            "{name:'Authentication',type:'set',id:'u6',values:{type:'static'," +
              "map:{1:'mschap2',2:'mschap1',3:'chap',4:'pap'}}}," +
            "{name:'DH Group',type:'set',id:'u3',values:{type:'static'," +
              "map:{1:'modp768 (1)',2:'modp1024 (2)',14:'modp2048 (14)',19:'ecp256 (19)',22:'x25519 (31)'}}}," +
            "{name:'Connection State',type:'set',id:'u81',values:{type:'static'," +
              "map:{0:'invalid',1:'established',2:'related',3:'new',8:'untracked'}}}]}]";

        [TestMethod]
        public void ASetListedAsDescendingPrintsFromTheHighestBitDown()
        {
            // Measured, not assumed: dh-group written as modp768,modp1024,modp2048,ecp256,x25519 reads back
            // from the API as x25519,ecp256,modp2048,modp1024,modp768 — bits 22,19,14,2,1.
            var catalog = Parse(SetOrderWindow);
            long allFive = (1L << 1) | (1L << 2) | (1L << 14) | (1L << 19) | (1L << 22);

            Assert.AreEqual("x25519,ecp256,modp2048,modp1024,modp768",
                Decode(catalog, new[] { 70, 9 }, Rec((0x3, M2Type.U32, (uint)allFive)))["dh-group"]);
            Assert.AreEqual("pap,chap,mschap1,mschap2",
                Decode(catalog, new[] { 70, 9 }, Rec((0x6, M2Type.U32, 30u)))["authentication"],
                "bits 1..4 are mschap2..pap, and the API prints them the other way round");
        }

        [TestMethod]
        public void AnUnlistedSetStillPrintsUpwards()
        {
            // The control that stops this becoming "reverse every set". connection-state written as
            // new,untracked,invalid,related,established reads back invalid,established,related,new,untracked
            // — bits 0,1,2,3,8, ASCENDING, which is also webfig's own order (types.set.tostr loops i=0..31).
            long all = 1L | (1L << 1) | (1L << 2) | (1L << 3) | (1L << 8);

            Assert.AreEqual("invalid,established,related,new,untracked",
                Decode(Parse(SetOrderWindow), new[] { 70, 9 }, Rec((0x81, M2Type.U32, (uint)all)))["connection-state"]);
        }

        [TestMethod]
        public void AnAgeIsADistanceFromTheUptimeClockAndNeedsTheRouter()
        {
            // An age is a timestamp on the router's uptime clock, so it cannot be rendered from the record
            // alone. With no ops channel to ask, the honest answer is the raw value — never a duration
            // computed from a guessed origin, which would look entirely plausible and be wrong by the
            // router's uptime.
            var catalog = Parse("[{name:'Certificate',type:'map',path:[ 19,1 ],c:[" +
                "{name:'Expires After',type:'age',id:'u6c',opt:1,ro:1}]}]");

            Assert.AreEqual("313530770",
                Decode(catalog, new[] { 19, 1 }, Rec((0x6C, M2Type.U32, 313530770u)))["expires-after"],
                "no uptime available — the raw value, not a fabricated duration");
        }

        // ── signed numbers ────────────────────────────────────────────────────

        // roteros.jg NTP Client. 'integer' is SIGNED where the plain 'number' it inherits from is not
        // (types.integer.get is num2int(val)), and 'fixedpoint' is that plus a scale.
        private const string NtpClientWindow =
            "[{name:'NTP Client',type:'item',path:[ 24,9 ],c:[" +
            "{name:'Freq. Drift',type:'fixedpoint',id:'ue',opt:1,postfix:'PPM',ro:1,scale:1000}," +
            "{name:'System Offset',type:'integer',id:'u67',opt:1,postfix:'ms',ro:1}," +
            "{name:'Poll Interval',type:'number',id:'u5'}]}]";

        [TestMethod]
        public void ASignedIntegerIsNotReadAsAHugePositive()
        {
            var catalog = Parse(NtpClientWindow);

            Assert.AreEqual("-20",
                Decode(catalog, new[] { 24, 9 }, Rec((0x67, M2Type.U32, 4294967276u)))["system-offset"],
                "num2int: v >= 0x80000000 is v - 0x100000000");
            Assert.AreEqual("41",
                Decode(catalog, new[] { 24, 9 }, Rec((0x67, M2Type.U32, 41u)))["system-offset"],
                "a value below the halfway mark is untouched");
        }

        [TestMethod]
        public void AFixedPointValueIsScaledAndKeepsItsSign()
        {
            // 4294925573 is -41723 thousandths, and the API prints freq-drift=-41.723 for exactly this row.
            Assert.AreEqual("-41.723",
                Decode(Parse(NtpClientWindow), new[] { 24, 9 }, Rec((0xE, M2Type.U32, 4294925573u)))["freq-drift"]);
            // fraction2string pads to the scale's digit count, so a small remainder keeps its LEADING zeros.
            Assert.AreEqual("2.005",
                Decode(Parse(NtpClientWindow), new[] { 24, 9 }, Rec((0xE, M2Type.U32, 2005u)))["freq-drift"]);
        }

        /// <summary>
        /// RouterOS 6's <c>last-adjustment</c> is a <c>bigdecimal</c> of microseconds (<c>postfix:'us'</c>) on a 64-bit key, and
        /// it is signed: 18446744073709506350 is -45266 us, which the API prints as <c>-45ms266us</c>.
        /// </summary>
        [TestMethod]
        public void AMicrosecondBigDecimalIsASignedDuration()
        {
            var catalog = Parse("[{name:'NTP Client',type:'item',path:[ 24,9 ],c:[" +
                "{name:'Last Adjustment',type:'bigdecimal',id:'q65',opt:1,postfix:'us',ro:1}," +
                "{name:'Packets',type:'bigdecimal',id:'q66',ro:1}]}]");

            Assert.AreEqual("-45ms266us",
                Decode(catalog, new[] { 24, 9 }, Rec((0x65, M2Type.U64, 18446744073709506350ul)))["last-adjustment"]);
            Assert.AreEqual("1s2ms5us",
                Decode(catalog, new[] { 24, 9 }, Rec((0x65, M2Type.U64, 1002005ul)))["last-adjustment"]);
            Assert.AreEqual("123456",
                Decode(catalog, new[] { 24, 9 }, Rec((0x66, M2Type.U64, 123456ul)))["packets"],
                "a bigdecimal with no time postfix is a number");
        }

        /// <summary>
        /// TRAILING zeros are trimmed, which is where this deliberately departs from webfig.
        /// </summary>
        /// <remarks>
        /// webfig pads to the scale's width and shows <c>-39.730</c>; RouterOS prints <c>-39.73</c>. Padding
        /// therefore disagreed with the API on exactly the values whose last digit is zero — about one
        /// reading in ten, which is why the path-map audit's note recorded freq-drift as agreeing exactly.
        /// It was the field-level exception list that exposed it: with system-offset excused by name instead
        /// of the whole path being pardoned, the very next run reported
        /// <c>freq-drift: api='-39.73' native='-39.730'</c>.
        /// </remarks>
        [TestMethod]
        public void AFixedPointValueTrimsTrailingZerosLikeRouterOsPrintsThem()
        {
            // The live pair this was found on: 4294927566 is -39730 thousandths, and the API says -39.73.
            Assert.AreEqual("-39.73",
                Decode(Parse(NtpClientWindow), new[] { 24, 9 }, Rec((0xE, M2Type.U32, 4294927566u)))["freq-drift"]);
            // Two trailing zeros go too, and leading ones inside the fraction still do not.
            Assert.AreEqual("2.5",
                Decode(Parse(NtpClientWindow), new[] { 24, 9 }, Rec((0xE, M2Type.U32, 2500u)))["freq-drift"]);
            Assert.AreEqual("0.05",
                Decode(Parse(NtpClientWindow), new[] { 24, 9 }, Rec((0xE, M2Type.U32, 50u)))["freq-drift"]);
            // A fraction that trims away entirely takes the decimal point with it — RouterOS prints a whole
            // number as a whole number, not as '41.000'.
            Assert.AreEqual("41",
                Decode(Parse(NtpClientWindow), new[] { 24, 9 }, Rec((0xE, M2Type.U32, 41000u)))["freq-drift"]);
        }

        [TestMethod]
        public void APlainNumberIsStillUnsigned()
        {
            // Only the types whose own get/tostr call num2int are signed — widening it to every number would
            // turn a legitimately large u32 negative.
            Assert.AreEqual("4294967276",
                Decode(Parse(NtpClientWindow), new[] { 24, 9 }, Rec((0x5, M2Type.U32, 4294967276u)))["poll-interval"]);
        }

        // ── epochs and offsets ────────────────────────────────────────────────

        private const string ClockWindow =
            "[{name:'Clock',type:'item',path:[ 24,1 ],c:[" +
            "{name:'Invalid Before',type:'dateandtime',id:'u88',opt:1,ro:1}," +
            "{name:'Date',type:'clockdate',id:'u1f'}," +
            "{name:'GMT Offset',type:'timezone',id:'u1b',ro:1}]}]";

        [TestMethod]
        public void ADateAndTimeIsUnixEpochSecondsInUtc()
        {
            // Not a guess: webfig's date2string is `new Date(val*1000).toISOString()`, i.e. UTC with no local
            // shift, and the live values match the API to the second — a certificate's 1784975092 IS
            // '2026-07-25 10:24:52'.
            var catalog = Parse(ClockWindow);

            Assert.AreEqual("2026-07-25 10:24:52",
                Decode(catalog, new[] { 24, 1 }, Rec((0x88, M2Type.U32, 1784975092u)))["invalid-before"]);
            Assert.AreEqual("2026-08-16",
                Decode(catalog, new[] { 24, 1 }, Rec((0x1F, M2Type.U32, 1786838400u)))["date"],
                "a clockdate is the same epoch printed as a date alone");
        }

        [TestMethod]
        public void ADateAndTimeAtTheEpochInTheRoutersZoneIsNever()
        {
            // Measured on 7.21.5 and 7.25.3 at +01:00: an unsigned certificate template sends invalid-before 3600,
            // and the API prints no invalid-before at all. It was read as 1970-01-01 01:00:00.
            var catalog = Parse(ClockWindow);
            foreach (uint never in new[] { 0u, 3600u, 19800u /* +05:30 */, 50400u /* +14:00 */,
                         unchecked((uint)(-16200)) /* -04:30, wrapped */, unchecked((uint)(-43200)) /* -12:00 */ })
                Assert.IsFalse(Decode(catalog, new[] { 24, 1 }, Rec((0x88, M2Type.U32, never))).ContainsKey("invalid-before"),
                    "never as " + never);

            // Not a timezone offset: a whole quarter hour past 14 h, and a value off the quarter-hour grid.
            Assert.AreEqual("1970-01-01 14:15:00",
                Decode(catalog, new[] { 24, 1 }, Rec((0x88, M2Type.U32, 51300u)))["invalid-before"]);
            Assert.AreEqual("1970-01-01 01:00:01",
                Decode(catalog, new[] { 24, 1 }, Rec((0x88, M2Type.U32, 3601u)))["invalid-before"]);
            // A certificate valid past 2038 is a large u32, not a wrapped negative offset.
            Assert.AreEqual("2036-09-25 17:29:43",
                Decode(catalog, new[] { 24, 1 }, Rec((0x88, M2Type.U32, 2105976583u)))["invalid-before"]);
            // A clockdate is the clock's own date: an unset clock reads 1970-01-01, and that is a value.
            Assert.AreEqual("1970-01-01",
                Decode(catalog, new[] { 24, 1 }, Rec((0x1F, M2Type.U32, 0u)))["date"]);
        }

        [TestMethod]
        public void AGmtOffsetIsSecondsRenderedAsHoursAndMinutes()
        {
            var catalog = Parse(ClockWindow);

            Assert.AreEqual("+02:00",
                Decode(catalog, new[] { 24, 1 }, Rec((0x1B, M2Type.U32, 7200u)))["gmt-offset"]);
            // A negative offset arrives wrapped, the wire being unsigned; -04:30 is the Newfoundland-shaped
            // case that catches a sign-only implementation.
            Assert.AreEqual("-04:30",
                Decode(catalog, new[] { 24, 1 }, Rec((0x1B, M2Type.U32, unchecked((uint)(-16200))))) ["gmt-offset"]);
        }

        // ── a zero RouterOS spells as a word ──────────────────────────────────

        // ppp.jg L2TP Server (MRRU declares min:1500 with def:0, so 0 is outside its own domain) and
        // roteros.jg IP Cloud / Watchdog. None of the three has a .jg member for the word.
        private const string ZeroWordWindow =
            "[{name:'L2TP Server',type:'item',path:[ 70,9 ],c:[" +
            "{name:'MRRU',type:'number',id:'ua',def:0,max:16384,min:1500,opt:1}," +
            "{name:'Max Sessions',type:'number',id:'u10',opt:1}," +
            "{name:'Watch Address',type:'ipaddr',id:'u2',opt:1}," +
            "{name:'Keepalive Timeout',type:'number',id:'u9',opt:1}]}]";

        [TestMethod]
        public void AZeroRouterOsSpellsAsAWordGetsTheWord()
        {
            var decoded = Decode(Parse(ZeroWordWindow), new[] { 70, 9 },
                Rec((0xA, M2Type.U32, 0u), (0x10, M2Type.U32, 0u), (0x2, M2Type.U32, 0u)));

            Assert.AreEqual("disabled", decoded["mrru"]);
            Assert.AreEqual("unlimited", decoded["max-sessions"]);
            Assert.AreEqual("none", decoded["watch-address"], "the wire carries 0.0.0.0; the API prints none");
        }

        [TestMethod]
        public void ARealCountIsNotRewritten()
        {
            // The rule keys on the value being exactly zero, so a configured MRRU or session cap is reported
            // as the number it is.
            var decoded = Decode(Parse(ZeroWordWindow), new[] { 70, 9 },
                Rec((0xA, M2Type.U32, 1600u), (0x10, M2Type.U32, 25u)));

            Assert.AreEqual("1600", decoded["mrru"]);
            Assert.AreEqual("25", decoded["max-sessions"]);
        }

        [TestMethod]
        public void AZeroOnAFieldWithNoWordStaysZero()
        {
            // The table is the router's vocabulary for named fields, not a blanket "0 means off" rule —
            // that would rewrite every zero counter in the tree.
            var decoded = Decode(Parse(ZeroWordWindow), new[] { 70, 9 }, Rec((0x9, M2Type.U32, 0u)));

            Assert.AreEqual("0", decoded["keepalive-timeout"]);
        }

        // ── an interval is a duration, and it may be scaled ────────────────────

        // roteros.jg DNS Settings 'Cache Max TTL' (a plain interval), Watchdog 'Ping Start After Boot'
        // (scale:100, so its units are hundredths of a second) and a PPP AAA 'Interim Update' carrying a
        // named zero — the shape types.interval.tostr checks before formatting anything.
        private const string IntervalWindow =
            "[{name:'DNS Settings',type:'item',path:[ 22,1 ],c:[" +
            "{name:'Cache Max TTL',type:'interval',id:'u6'}," +
            "{name:'Ping Start After Boot',type:'interval',id:'u4',scale:100}," +
            "{name:'Interim Update',type:'interval',id:'u3',values:{type:'static',map:[ 'disabled' ]}}]}]";

        [TestMethod]
        public void AnIntervalRendersTheApiDurationText()
        {
            var catalog = Parse(IntervalWindow);

            Assert.AreEqual("1w", Decode(catalog, new[] { 22, 1 }, Rec((0x6, M2Type.U32, 604800u)))["cache-max-ttl"],
                "the API prints cache-max-ttl=1w, not the second count");
            Assert.AreEqual("5m", Decode(catalog, new[] { 22, 1 }, Rec((0x6, M2Type.U32, 300u)))["cache-max-ttl"]);
            Assert.AreEqual("2d17h30m3s",
                Decode(catalog, new[] { 22, 1 }, Rec((0x6, M2Type.U32, 235803u)))["cache-max-ttl"],
                "only the non-zero units, largest first, no separators");
        }

        [TestMethod]
        public void AZeroIntervalIsZeroSecondsNotNothing()
        {
            // /ppp/aaa and /ip/dhcp-server/config both print interim-update=0s. Rendering the empty string
            // would read as "the field is not set", which is a different statement.
            Assert.AreEqual("0s",
                Decode(Parse(IntervalWindow), new[] { 22, 1 }, Rec((0x6, M2Type.U32, 0u)))["cache-max-ttl"]);
        }

        [TestMethod]
        public void AScaledIntervalIsDividedFirst()
        {
            // /system/watchdog ping-start-after-boot declares scale:100, so 30000 wire units are 300 s and
            // the API prints 5m. Without the scale this read as 8h20m — a plausible-looking wrong answer,
            // which is the worst kind.
            Assert.AreEqual("5m",
                Decode(Parse(IntervalWindow), new[] { 22, 1 },
                       Rec((0x4, M2Type.U32, 30000u)))["ping-start-after-boot"]);
        }

        [TestMethod]
        public void ANamedIntervalValueWinsOverTheDuration()
        {
            // types.interval.tostr tries enum2string BEFORE formatting, so a field that names its zero keeps
            // the name. This is the same precedence the sentinel rules use, not a special case.
            Assert.AreEqual("disabled",
                Decode(Parse(IntervalWindow), new[] { 22, 1 }, Rec((0x3, M2Type.U32, 0u)))["interim-update"]);
        }
    }
}
