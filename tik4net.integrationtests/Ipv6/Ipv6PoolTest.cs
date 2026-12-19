// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/pool.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6PoolTest : TestBase
    {
        [TestMethod]
        public void ListIpv6PoolsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/pool");
            EnsureRouterOsHas<Ipv6Pool>();
            var list = Connection.LoadAll<Ipv6Pool>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6PoolWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/pool");
            EnsureRouterOsHas<Ipv6Pool>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6Pool
            {
                Name = name,
                Prefix = "2001:db8:4e00::/40",
                PrefixLength = 64,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6Pool>(row.Id);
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
