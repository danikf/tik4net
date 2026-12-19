// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/macsec.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class InterfaceMacsecTest : TestBase
    {
        [TestMethod]
        public void ListInterfaceMacsecsWillNotFail()
        {
            EnsureCommandAvailable("/interface/macsec");
            EnsureRouterOsHas<InterfaceMacsec>();
            var list = Connection.LoadAll<InterfaceMacsec>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceMacsecWillNotFail()
        {
            EnsureCommandAvailable("/interface/macsec");
            EnsureRouterOsHas<InterfaceMacsec>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new InterfaceMacsec
            {
                Name = name,
                Interface = TestConstants.Interface,
                Disabled = true,
                Comment = marker,
            };
            SkipIfWinboxNativeCannot("/interface/macsec add", () => SaveTracked(row));
            try
            {
                var loaded = Connection.LoadById<InterfaceMacsec>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
