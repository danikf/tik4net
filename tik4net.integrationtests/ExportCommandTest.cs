using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    /// <summary>
    /// <c>/export</c> as text and to a file. WinBox native has no window for it, so it is Inconclusive there. RouterOS 6
    /// returns the text over the CLI transports only.
    /// </summary>
    [TestClass]
    [TestLock("/file")]
    [TestCategory(TestCategories.AnyRouter)]
    public class ExportCommandTest : TestBase
    {
        private void EnsureExportsText()
        {
            if (!(Connection is ITikCliConnection))
                EnsureMinRouterOsVersion(7, "/execute as-string");
        }

        private string Export(string menu = null, bool showSensitive = false)
        {
            string text = null;
            SkipIfWinboxNativeCannot("/export", () => text = Connection.Export(menu, showSensitive));
            return text;
        }

        // The first line carries the time of the export.
        private static string Body(string text) => text.Substring(text.IndexOf('\n') + 1);

        [TestMethod]
        public void AMenuIsExportedAsText()
        {
            EnsureExportsText();
            string text = Export("/system/logging");

            StringAssert.StartsWith(text, "#");
            StringAssert.Contains(text, "RouterOS");
            Assert.AreEqual(Body(text), Body(Connection.ExportAsync("/system/logging").GetAwaiter().GetResult()));
            Assert.AreEqual(Body(text), Body(Connection.Export("/system logging")));
            Assert.AreEqual(Body(text), Body(Connection.Link.System.Logging.Export()));                 // a list
            StringAssert.Contains(Connection.Link.System.Identity.Export(), "/system identity");         // a settings menu
            StringAssert.StartsWith(Connection.Link.System.Ntp.Export(), "#");                           // a menu with no rows
            Assert.IsFalse(text.Replace("\r\n", "").Contains("\n"), "lines are separated by CR LF on every transport");
        }

        [TestMethod]
        public void SensitiveValuesAreInOnlyWhenAskedFor()
        {
            EnsureExportsText();
            string name = "t4n-exp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            const string secret = "t4n-secret-value";
            Connection.CreateCommandAndParameters("/ppp/secret/add", "name", name, "password", secret).ExecuteNonQuery();
            try
            {
                string hidden = Export("/ppp/secret");
                StringAssert.Contains(hidden, name);
                Assert.IsFalse(hidden.Contains(secret));
                StringAssert.Contains(Export("/ppp/secret", showSensitive: true), secret);
            }
            finally
            {
                string id = Connection.CreateCommandAndParameters("/ppp/secret/print", "name", name).ExecuteSingleRow().GetId();
                Connection.CreateCommandAndParameters("/ppp/secret/remove", TikSpecialProperties.Id, id).ExecuteNonQuery();
            }
        }

        [TestMethod]
        public void AMenuThatDoesNotExistThrows()
        {
            // On WinBox native TikPathNotMappedException, which derives from it.
            AssertNoSuchCommand(() => Connection.ExportToFile("/t4n/nosuch", "t4n-nosuch"));
            EnsureExportsText();
            AssertNoSuchCommand(() => Connection.Export("/t4n/nosuch"));
        }

        private void AssertNoSuchCommand(Action export)
        {
            try { export(); }
            catch (TikNoSuchCommandException) { return; }
            Assert.Fail("an export of a menu that does not exist reported success");
        }

        [TestMethod]
        public void AnExportToAFileIsThere()
        {
            string name = "t4n-exp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                SkipIfWinboxNativeCannot("/export", () => Connection.ExportToFile("/system/logging", name));
                Connection.Link.System.Logging.ExportToFile(name + "-s", showSensitive: true);

                for (int i = 0; i < 30 && Files(name).Length < 2; i++)
                    System.Threading.Thread.Sleep(100);   // 7.21 lists a file a moment after the command
                CollectionAssert.AreEquivalent(new[] { name + ".rsc", name + "-s.rsc" }, Files(name).Select(f => f.Name.Value).ToArray());
            }
            finally
            {
                foreach (var file in Files(name))
                    Connection.Delete(file);
            }
        }

        private File[] Files(string name)
            => Connection.LoadAll<File>().Where(f => f.Name.Value?.StartsWith(name, StringComparison.Ordinal) == true).ToArray();
    }
}
