// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/6to4.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Tunnel;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Interface6to4Test : TestBase
    {
        [TestMethod]
        public void ListInterface6to4sWillNotFail()
        {
            EnsureCommandAvailable("/interface/6to4");
            EnsureRouterOsHas<Interface6to4>();
            var list = Connection.LoadAll<Interface6to4>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterface6to4WillNotFail()
        {
            EnsureCommandAvailable("/interface/6to4");
            EnsureRouterOsHas<Interface6to4>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Interface6to4
            {
                Name = name,
                RemoteAddress = "192.0.2.50",
                Disabled = true,
                Comment = marker,
            };
            SkipIfWinboxNativeCannot("/interface/6to4 add", () => SaveTracked(row));
            try
            {
                var loaded = Connection.LoadById<Interface6to4>(row.Id);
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
