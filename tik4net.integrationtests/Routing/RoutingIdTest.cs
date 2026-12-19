// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/id.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class RoutingIdTest : TestBase
    {
        [TestMethod]
        public void ListRoutingIdsWillNotFail()
        {
            EnsureCommandAvailable("/routing/id");
            EnsureRouterOsHas<RoutingId>();
            var list = Connection.LoadAll<RoutingId>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddRoutingIdWillNotFail()
        {
            EnsureCommandAvailable("/routing/id");
            EnsureRouterOsHas<RoutingId>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new RoutingId
            {
                Name = name,
                RouterId = "192.0.2.30",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<RoutingId>(row.Id);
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
