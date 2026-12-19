// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/veth.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class InterfaceVethTest : TestBase
    {
        [TestMethod]
        public void ListInterfaceVethesWillNotFail()
        {
            EnsureCommandAvailable("/interface/veth");
            EnsureRouterOsHas<InterfaceVeth>();
            var list = Connection.LoadAll<InterfaceVeth>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceVethWillNotFail()
        {
            EnsureCommandAvailable("/interface/veth");
            EnsureRouterOsHas<InterfaceVeth>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new InterfaceVeth
            {
                Name = name,
                Address = new TikValueList<string>("10.99.4.2/24"),
                Gateway = "10.99.4.1",
                Comment = marker,
            };
            SkipIfWinboxNativeCannot("/interface/veth add", () => SaveTracked(row));
            try
            {
                var loaded = Connection.LoadById<InterfaceVeth>(row.Id);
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
