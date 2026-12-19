// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/gre6.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Tunnel;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class InterfaceGre6Test : TestBase
    {
        [TestMethod]
        public void ListInterfaceGre6sWillNotFail()
        {
            EnsureCommandAvailable("/interface/gre6");
            EnsureRouterOsHas<InterfaceGre6>();
            var list = Connection.LoadAll<InterfaceGre6>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceGre6WillNotFail()
        {
            EnsureCommandAvailable("/interface/gre6");
            EnsureRouterOsHas<InterfaceGre6>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new InterfaceGre6
            {
                Name = name,
                RemoteAddress = "2001:db8::51",
                Disabled = true,
                Comment = marker,
            };
            SkipIfWinboxNativeCannot("/interface/gre6 add", () => SaveTracked(row));
            try
            {
                var loaded = Connection.LoadById<InterfaceGre6>(row.Id);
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
