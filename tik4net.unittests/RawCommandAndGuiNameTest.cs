// RawCommandAndGuiNameTest.cs — router-free unit tests for two developer-experience features:
//   A. Raw command pass-through (CreateRawCommand) — it hangs off ITikRawSentenceConnection and trusts the facet.
//   B. WinBox Native GUI-name addressing — WinboxHandlerMap / WinboxFieldResolver resolve a name
//      copied from the WinBox GUI (spaces/underscores/dots, any case) when UseGuiNames is opted in.
// These exercise pure resolution logic (seeds + a hand-built derived-path map), so they need no router.
//
// Note on scope: the resolver dictionaries are already case-INsensitive, so a pure case difference
// resolves regardless of the flag. What GUI-names adds on top is folding the WinBox separators
// (space / underscore → '-', abbreviation '.' dropped) on the INPUT side before lookup.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Testing;
using tik4net.Winbox;

namespace tik4net.unittests
{
    [TestClass]
    public class RawCommandAndGuiNameTest
    {
        // ── A. Raw command pass-through — the facet is the shape, the flag the feature ─────

        [TestMethod]
        public void CreateRawCommand_AsksTheFlag_LikeCallCommandSync()
        {
            // TikFakeConnection implements ITikRawSentenceConnection, so code taking the facet can be given it, and
            // declares RawCommand by default. With the flag cleared, CallCommandSync and CreateRawCommand both refuse,
            // as a transport without the feature does: the fake cannot act on a feature its flags deny (CC25).
            var fake = new TikFakeConnection()
                .WithScalarResponse(cmd => cmd.FirstOrDefault() == "/export", "# export");
            ITikRawSentenceConnection conn = fake;
            Assert.IsTrue(fake.Supports(TikConnectionCapability.RawCommand), "the default is the binary API's");
            Assert.AreEqual("# export", conn.CreateRawCommand("/export").ExecuteScalar());

            fake.WithCapabilities(fake.Capabilities & ~TikConnectionCapability.RawCommand);

            Assert.ThrowsException<TikConnectionCapabilityNotSupportedException>(() => conn.CallCommandSync("/export"));
            Assert.ThrowsException<TikConnectionCapabilityNotSupportedException>(() => conn.CreateRawCommand("/export"));
        }

        [TestMethod]
        public void CreateRawCommand_NullOrEmpty_Throws()
        {
            ITikRawSentenceConnection conn = new TikFakeConnection();
            Assert.ThrowsException<ArgumentNullException>(() => conn.CreateRawCommand(null));
            Assert.ThrowsException<ArgumentException>(() => conn.CreateRawCommand(""));
        }

        [TestMethod]
        public void CreateRawCommand_OnAFacetThatIsNoConnection_ThrowsArgumentException()
        {
            // The facet does not extend ITikConnection; the command is created through ITikConnection.CreateCommand.
            ITikRawSentenceConnection conn = new SentencesOnly();
            var ex = Assert.ThrowsException<ArgumentException>(() => conn.CreateRawCommand("/export"));
            Assert.AreEqual("connection", ex.ParamName);
        }

        private sealed class SentencesOnly : ITikRawSentenceConnection
        {
            public IEnumerable<ITikSentence> CallCommandSync(params string[] commandRows) => throw new NotSupportedException();
            public IEnumerable<ITikSentence> CallCommandSync(IEnumerable<string> commandRows) => throw new NotSupportedException();
            public System.Threading.Tasks.Task<IList<ITikSentence>> CallCommandAsync(string[] commandRows,
                System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public System.Threading.Tasks.Task<IList<ITikSentence>> CallCommandAsync(IEnumerable<string> commandRows,
                System.Threading.CancellationToken cancellationToken = default) => throw new NotSupportedException();
        }

        // ── B. WinBox handler-map GUI-name path resolution ─────────────────────

        private static WinboxHandlerMap MapWithDerived(params (string path, int[] handler)[] entries)
        {
            var map = new WinboxHandlerMap();
            var derived = new Dictionary<string, WinboxHandler>(StringComparer.OrdinalIgnoreCase);
            foreach (var (path, handler) in entries)
                derived[path] = handler;
            map.SetDerivedPaths(derived);
            return map;
        }

        [TestMethod]
        public void HandlerMap_GuiNameOff_RejectsSeparatorStyledSegment()
        {
            var map = MapWithDerived(("/interfaces/interface-list", new[] { 20, 5 }));

            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 5), map.Resolve("/interfaces/interface-list"));
            // A pure case difference already resolves (the derived map is case-insensitive)…
            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 5), map.Resolve("/Interfaces/Interface-List"));
            // …but an underscore/space inside a segment does NOT, while GUI-names is off (strict, default).
            Assert.IsNull(map.Resolve("/interfaces/interface_list"));
            Assert.IsNull(map.Resolve("/interfaces/interface list"));
        }

        [TestMethod]
        public void HandlerMap_GuiNameOn_ResolvesSeparatorStyledSegment()
        {
            var map = MapWithDerived(("/interfaces/interface-list", new[] { 20, 5 }));
            map.UseGuiNames = true;

            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 5), map.Resolve("/Interfaces/Interface_List"));
            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 5), map.Resolve("/interfaces/interface list"));
            // Still null for a genuinely unknown path.
            Assert.IsNull(map.Resolve("/interfaces/does-not-exist"));
        }

        [TestMethod]
        public void HandlerMap_GuiNameOn_ResolvesViaShippedAlias()
        {
            // The .jg-derived key is the menu-label path; the apiPath reaches it through ShippedAlias.
            var map = MapWithDerived(("/interfaces/interface-list", new[] { 20, 5 }));
            map.UseGuiNames = true;

            // /interface/list → (alias) → /interfaces/interface-list, both spellings route through the alias.
            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 5), map.Resolve("/interface/list"));
            Assert.AreEqual<WinboxHandler?>(new WinboxHandler(20, 5), map.Resolve("/Interface/List"));
        }

        // ── B. WinBox field-resolver GUI-name field resolution (seed-only, no catalog) ──

        private static WinboxFieldResolver Resolver(bool useGuiNames,
            IReadOnlyDictionary<string, int> overrides = null)
        {
            // No .jg catalog → only the protocol seeds resolve (.id/comment/name/disabled), which is enough
            // to verify the GUI-name normalization branch without a live router.
            return new WinboxFieldResolver("/interface", new[] { 20, 0 }, catalog: null,
                overrides: overrides, useGuiNames: useGuiNames);
        }

        [TestMethod]
        public void FieldResolver_ExactSeedName_ResolvesRegardlessOfGuiFlag()
        {
            Assert.AreEqual(WinboxM2Protocol.RecordKey.Disabled, Resolver(useGuiNames: false).ResolveKey("disabled"));
            Assert.AreEqual(WinboxM2Protocol.RecordKey.Name, Resolver(useGuiNames: false).ResolveKey("name"));
            // Case alone already resolves (seed dictionaries are case-insensitive).
            Assert.AreEqual(WinboxM2Protocol.RecordKey.Disabled, Resolver(useGuiNames: false).ResolveKey("Disabled"));
        }

        [TestMethod]
        public void FieldResolver_GuiNameOff_RejectsSeparatorStyledName()
        {
            // A GUI label still carrying its abbreviation dot / surrounding spaces is not a seed key verbatim.
            Assert.ThrowsException<WinboxFieldResolutionException>(
                () => Resolver(useGuiNames: false).ResolveKey("disabled."));
            Assert.ThrowsException<WinboxFieldResolutionException>(
                () => Resolver(useGuiNames: false).ResolveKey(" name "));
        }

        [TestMethod]
        public void FieldResolver_GuiNameOn_ResolvesSeparatorStyledName()
        {
            // The label normalizer (dot dropped, whitespace trimmed/folded) reduces these to the seed name.
            Assert.AreEqual(WinboxM2Protocol.RecordKey.Disabled, Resolver(useGuiNames: true).ResolveKey("disabled."));
            Assert.AreEqual(WinboxM2Protocol.RecordKey.Name, Resolver(useGuiNames: true).ResolveKey(" name "));
        }

        // ── C. A GUI spelling turned into the API one before anything reads it ──

        [TestMethod]
        public void HandlerMap_MenuLabelPath_IsTheApiPathItsAliasNames()
        {
            // Field aliases, field overrides and subtype filters are keyed by API path: read under the menu-label
            // path, /interface decoded 'type' as the numeric type id (7.24.5).
            var map = MapWithDerived(("/interfaces/interface", new[] { 20, 0 }), ("/ppp/ppp-secret", new[] { 21, 1 }),
                                     ("/ip/firewall/filter", new[] { 20, 3 }));

            Assert.AreEqual("/interface", map.CanonicalApiPath("/Interfaces/Interface"));
            Assert.AreEqual("/interface", map.CanonicalApiPath("/interfaces/interface"));
            Assert.AreEqual("/ip/firewall/filter", map.CanonicalApiPath("/IP/Firewall/Filter"), "the clean case, any case");
            Assert.IsNull(map.CanonicalApiPath("/interface"), "an API path stays");
            Assert.IsNull(map.CanonicalApiPath("/ip/firewall/filter"), "an API path stays");
            Assert.IsNull(map.CanonicalApiPath("/no/such/window"));

            Assert.IsNull(map.CanonicalApiPath("/PPP/PPP Secret"), "a caption with a space needs GUI names");
            map.UseGuiNames = true;
            Assert.AreEqual("/ppp/secret", map.CanonicalApiPath("/PPP/PPP Secret"));
            Assert.IsNull(map.CanonicalApiPath("/PPP/Secrets/PPP Secret"), "Secrets is the list's tab, not a level");
        }

        [TestMethod]
        public void HandlerMap_SessionAliasNamesTheApiPath()
        {
            var map = MapWithDerived(("/routing/my-window", new[] { 44, 9 }));
            map.AddAlias("/routing/mine", "/routing/my-window");

            Assert.AreEqual("/routing/mine", map.CanonicalApiPath("/Routing/My-Window"));
            Assert.IsNull(map.CanonicalApiPath("/routing/mine"));
        }

        [TestMethod]
        public void HandlerMap_WindowTwoAliasesName_KeepsThePathAsGiven()
        {
            var map = MapWithDerived(("/routing/shared", new[] { 44, 9 }));
            map.AddAlias("/routing/one", "/routing/shared");
            map.AddAlias("/routing/two", "/routing/shared");

            Assert.IsNull(map.CanonicalApiPath("/routing/shared"), "ambiguous: neither API path is the answer");
        }

        private const string FilterWindow =
            "[{name:'IP',c:[{name:'Firewall',c:[{name:'Firewall Rule',title:'Filter Rules',type:'map',path:[ 20,3 ],c:[" +
            "{name:'Chain',type:'string',id:'s1'}," +
            "{name:'Src. Address',type:'string',id:'s2'}" +
            "]}]}]}]";

        private static WinboxFieldResolver FilterResolver(bool useGuiNames)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(FilterWindow), "the trimmed window must parse");
            return new WinboxFieldResolver("/ip/firewall/filter", new[] { 20, 3 }, catalog,
                new Dictionary<string, int>(), useGuiNames: useGuiNames);
        }

        [TestMethod]
        public void FieldResolver_GuiCaption_IsTheApiNameAReadReports()
        {
            var resolver = FilterResolver(useGuiNames: true);

            Assert.AreEqual("chain", resolver.GuiCaptionToApiName("Chain"));
            Assert.AreEqual("src-address", resolver.GuiCaptionToApiName("Src. Address"));
            Assert.AreEqual("comment", resolver.GuiCaptionToApiName("Comment"));
            Assert.IsNull(resolver.GuiCaptionToApiName("chain"), "already the API name");
            Assert.IsNull(resolver.GuiCaptionToApiName("Bogus Field"), "no such field: the filter check reports it");
        }

        [TestMethod]
        public void FieldResolver_GuiCaption_NeedsGuiNames()
        {
            Assert.IsNull(FilterResolver(useGuiNames: false).GuiCaptionToApiName("Chain"));
        }

        [TestMethod]
        public void FieldResolver_OverrideWinsOverGuiNormalization()
        {
            // FieldOverride is checked first (exact key), so it is never bypassed by GUI normalization.
            var overrides = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["My_Field"] = 0x12345 };
            Assert.AreEqual(0x12345, Resolver(useGuiNames: true, overrides).ResolveKey("My_Field"));
        }
    }
}
