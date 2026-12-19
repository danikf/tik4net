// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/route.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6RouteTest : TestBase
    {
        [TestMethod]
        public void ListIpv6RoutesWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/route");
            EnsureRouterOsHas<Ipv6Route>();
            var list = Connection.LoadAll<Ipv6Route>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6RouteWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/route");
            EnsureRouterOsHas<Ipv6Route>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6Route
            {
                DstAddress = "2001:db8:4e::/48",
                Gateway = TestConstants.Interface,
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6Route>(row.Id);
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
