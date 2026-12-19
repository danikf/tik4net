// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/macvlan.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class InterfaceMacvlanTest : TestBase
    {
        [TestMethod]
        public void ListInterfaceMacvlansWillNotFail()
        {
            EnsureCommandAvailable("/interface/macvlan");
            EnsureRouterOsHas<InterfaceMacvlan>();
            var list = Connection.LoadAll<InterfaceMacvlan>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceMacvlanWillNotFail()
        {
            EnsureCommandAvailable("/interface/macvlan");
            EnsureRouterOsHas<InterfaceMacvlan>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new InterfaceMacvlan
            {
                Name = name,
                Interface = TestConstants.Interface,
                Disabled = true,
                Comment = marker,
            };
            SkipIfWinboxNativeCannot("/interface/macvlan add", () => SaveTracked(row));
            try
            {
                var loaded = Connection.LoadById<InterfaceMacvlan>(row.Id);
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
