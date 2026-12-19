// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/neighbor.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6NeighborTest : TestBase
    {
        [TestMethod]
        public void ListIpv6NeighborsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/neighbor");
            EnsureRouterOsHas<Ipv6Neighbor>();
            var list = Connection.LoadAll<Ipv6Neighbor>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6NeighborWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/neighbor");
            EnsureRouterOsHas<Ipv6Neighbor>();
            EnsureMinRouterOsVersion(7, "adding an IPv6 neighbor");
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6Neighbor
            {
                Address = "fe80::4e:1",
                Interface = TestConstants.Interface,
                MacAddress = "AA:BB:CC:DD:EE:FF",
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6Neighbor>(row.Id);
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
