// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/address.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6AddressTest : TestBase
    {
        [TestMethod]
        public void ListIpv6AddressesWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/address");
            EnsureRouterOsHas<Ipv6Address>();
            var list = Connection.LoadAll<Ipv6Address>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6AddressWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/address");
            EnsureRouterOsHas<Ipv6Address>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6Address
            {
                Address = "2001:db8:4e::1/64",
                Interface = TestConstants.Interface,
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6Address>(row.Id);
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
