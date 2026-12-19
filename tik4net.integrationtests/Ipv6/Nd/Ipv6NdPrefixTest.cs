// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/nd/prefix.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.Nd;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6NdPrefixTest : TestBase
    {
        [TestMethod]
        public void ListIpv6NdPrefixesWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/nd/prefix");
            EnsureRouterOsHas<Ipv6NdPrefix>();
            var list = Connection.LoadAll<Ipv6NdPrefix>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6NdPrefixWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/nd/prefix");
            EnsureRouterOsHas<Ipv6NdPrefix>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6NdPrefix
            {
                Prefix = "2001:db8:4e02::/64",
                Interface = TestConstants.Interface,
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6NdPrefix>(row.Id);
                Assert.IsNotNull(loaded);
                if (GetMikrotikVersion().Major >= 7)   // 6.49 takes the comment but does not print it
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
