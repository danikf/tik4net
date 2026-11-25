using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;
using tik4net.Objects;
using tik4net.Objects.Ip;

namespace tik4net.integrationtests
{
    /// <summary>
    /// <c>DescribeMenu</c> on every transport: <c>/console/inspect</c> on RouterOS 7, Tab completion on a RouterOS 6
    /// CLI, the <c>.jg</c> catalog on WinBox native — and RouterOS 6 over the API, which has no way to answer.
    /// </summary>
    [TestClass]
    public class MenuSchemaTest : TestBase
    {
        private bool IsNative()
        {
            var type = ResolveConnectionType();
            return type == TikConnectionType.WinboxNative || type == TikConnectionType.WinboxNativeMac;
        }

        private bool IsCli()
        {
            var type = ResolveConnectionType();
            return type == TikConnectionType.Telnet || type == TikConnectionType.Ssh || type == TikConnectionType.MacTelnet
                || type == TikConnectionType.WinboxCli || type == TikConnectionType.WinboxCliMac;
        }

        // What the router answers now, not the on-disk menu-grammar cache: on a terminal transport the menus are
        // described over a connection of the test's own with the cache off. (WinBox native's .jg cache holds the
        // router's own catalog files, keyed by their version-stamped names; it stays.)
        // One for the class, not one per test: every login is one more chance for the rare refusals a loaded router
        // gives (a WinBox CLI terminal that opens without a session id, 2026-10-02).
        private static ITikConnection _describer;

        private ITikConnection Describer
        {
            get
            {
                if (!IsCli())
                    return Connection;
                if (_describer == null || !_describer.IsOpened)
                {
                    var type = ResolveConnectionType();
                    var setup = LabSetup(type);
                    setup.CatalogCachePath = null;
                    _describer = setup.Create(type);
                }
                return _describer;
            }
        }

        [ClassCleanup]
        public static void CloseDescriber()
        {
            try { _describer?.Dispose(); }
            catch { /* best effort: the process ends with the leg */ }
            _describer = null;
        }

        private TikMenuSchema Describe(string path)
        {
            EnsureCapability(TikConnectionCapability.MenuSchema);
            try
            {
                return Describer.DescribeMenu(path);
            }
            catch (TikNoSuchCommandException) when (GetMikrotikVersion().Major < 7 && !IsCli() && !IsNative())
            {
                Assert.Inconclusive("RouterOS 6 over the API has no /console/inspect and no terminal to Tab on.");
                throw;
            }
        }

        [TestMethod]
        public void TheSourceIsWhatThisTransportAndVersionCanAsk()
        {
            var schema = Describe("/ip/route");

            var expected = IsNative() ? TikMenuSchemaSource.WinboxCatalog
                : GetMikrotikVersion().Major < 7 ? TikMenuSchemaSource.CliCompletion
                : TikMenuSchemaSource.ConsoleInspect;
            Assert.AreEqual(expected, schema.Source, schema.ToString());
            CollectionAssert.IsSubsetOf(new[] { "dst-address", "gateway" }, schema.AddArguments.ToArray(), schema.ToString());
        }

        [TestMethod]
        public void TheRenamedRoutingTableIsTheNameThisVersionTakes()
        {
            var schema = Connection.Supports(TikConnectionCapability.MenuSchema) ? Describe("/ip/route") : null;
            if (schema == null || schema.Source == TikMenuSchemaSource.WinboxCatalog)
                Assert.Inconclusive("WinBox native writes by key; its names are tik4net's, not the router's.");

            string taken = GetMikrotikVersion().Major < 7 ? "routing-mark" : "routing-table";
            string refused = taken == "routing-mark" ? "routing-table" : "routing-mark";
            CollectionAssert.Contains(schema.SetArguments.ToArray(), taken);
            CollectionAssert.DoesNotContain(schema.SetArguments.ToArray(), refused);
        }

        /// <summary>
        /// The router's own words about a menu: a description per command and argument, and an argument's value grammar —
        /// <c>/console/inspect request=syntax</c> on RouterOS 7, the help key (F1) on a RouterOS 6 CLI.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void TheRouterDescribesItsWordsAndAnArgumentsGrammar()
        {
            var schema = Describe("/ip/route");
            if (IsNative())
            {
                Assert.IsNull(schema.Description("add"), "the .jg catalog has no descriptions");
                Assert.AreEqual(0, schema.ValueGrammar("distance", "add").Count);
                return;
            }

            string add = schema.Description("add");
            string distance = schema.Description("distance", "add");
            var grammar = schema.ValueGrammar("distance", "add");
            System.Console.WriteLine($"add: {add}{System.Environment.NewLine}distance: {distance}{System.Environment.NewLine}"
                + string.Join(System.Environment.NewLine, grammar));

            Assert.IsFalse(string.IsNullOrEmpty(add), "the command 'add' has a description");
            Assert.IsFalse(string.IsNullOrEmpty(distance), "the argument 'distance' has a description");
            Assert.IsTrue(grammar.Any(l => l.StartsWith("Distance ::= ", System.StringComparison.Ordinal)), string.Join(" | ", grammar));
            Assert.IsTrue(grammar.Any(l => l.Contains("integer number")), string.Join(" | ", grammar));
            Assert.IsNull(schema.Description("t4n-no-such-word"));
        }

        [TestMethod]
        public void AnEnumArgumentListsItsWords()
        {
            var words = Describe("/ip/firewall/filter").ValuesOf("action", "add");

            CollectionAssert.IsSubsetOf(new[] { "accept", "drop", "jump" }, words.ToArray(), string.Join(",", words));
        }

        /// <summary>
        /// The menu tree: sub-menus apart from commands (cyan and magenta on a RouterOS 6 colour terminal, a Tab on each
        /// word over Telnet and SSH, <c>node-type</c> on RouterOS 7), a command's own arguments including those the
        /// first Tab leaves out, and what an unset can clear.
        /// </summary>
        [TestMethod]
        public void SubmenusCommandsArgumentsAndUnsetFields()
        {
            if (IsNative())
            {
                // The .jg catalog knows a window's fields, not the menu tree: the tree is 'cannot say'.
                var route = Describe("/ip/route");
                Assert.IsNull(route.Submenus);
                Assert.IsNull(route.IsOrdered);
                Assert.IsNull(route.UnsetFields);
                return;
            }
            var tool = Describe("/tool");

            CollectionAssert.Contains(tool.Submenus.ToArray(), "netwatch", tool.ToString());
            CollectionAssert.DoesNotContain(tool.Submenus.ToArray(), "..");
            CollectionAssert.Contains(tool.Commands.ToArray(), "traceroute");
            CollectionAssert.DoesNotContain(tool.Commands.ToArray(), "netwatch");
            CollectionAssert.Contains(tool.Arguments("traceroute").ToArray(), "count", string.Join(",", tool.Arguments("traceroute")));
            Assert.IsNull(tool.Arguments("t4n-no-such-command"));

            var filter = Describe("/ip/firewall/filter");
            Assert.AreEqual(true, filter.IsOrdered);
            CollectionAssert.Contains(filter.Commands.ToArray(), "get", "a menu lists 'get' only on the second Tab");
            CollectionAssert.Contains(filter.UnsetFields.ToArray(), "src-address", string.Join(",", filter.UnsetFields));
            CollectionAssert.DoesNotContain(filter.UnsetFields.ToArray(), "action", "an action cannot be cleared");
            CollectionAssert.DoesNotContain(filter.UnsetFields.ToArray(), "chain");
            Assert.AreEqual(false, Describe("/system/identity").IsOrdered);
        }

        [TestMethod]
        public void ASingletonHasSetAndNoAdd()
        {
            // The entity overload: on WinBox native the entity's labels name the fields as the API does — the path
            // alone gives the window's own ('identity', 'version').
            EnsureCapability(TikConnectionCapability.MenuSchema);
            if (GetMikrotikVersion().Major < 7 && !IsCli() && !IsNative())
                Assert.Inconclusive("RouterOS 6 over the API has no /console/inspect.");
            var schema = Describer.DescribeMenu<tik4net.Objects.TikSystem.SystemIdentity>();

            Assert.IsNull(schema.AddArguments, schema.ToString());
            CollectionAssert.Contains(schema.SetArguments.ToArray(), "name",
                "set: " + string.Join(",", schema.SetArguments) + " / readable: " + string.Join(",", schema.ReadableFields));
        }

        [TestMethod]
        public void TheEntityOverloadDescribesItsMenu()
        {
            EnsureCapability(TikConnectionCapability.MenuSchema);
            if (GetMikrotikVersion().Major < 7 && !IsCli() && !IsNative())
                Assert.Inconclusive("RouterOS 6 over the API has no /console/inspect.");

            Assert.AreEqual("/ip/route", Describer.DescribeMenu<IpRoute>().Path);
        }

        [TestMethod]
        public void AMenuTheRouterDoesNotHave_IsNoSuchCommand()
        {
            EnsureCapability(TikConnectionCapability.MenuSchema);
            try
            {
                Describer.DescribeMenu("/ip/t4n-no-such-menu");
                Assert.Fail("described a menu that does not exist");
            }
            catch (TikNoSuchCommandException)
            {
                // WinBox native raises its subtype TikPathNotMappedException: no window, the router was never asked.
            }
        }
    }
}
