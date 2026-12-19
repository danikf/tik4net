// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/firewall/address-list.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6FirewallAddressListTest : TestBase
    {
        [TestMethod]
        public void ListIpv6FirewallAddressListsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/address-list");
            EnsureRouterOsHas<Ipv6FirewallAddressList>();
            var list = Connection.LoadAll<Ipv6FirewallAddressList>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6FirewallAddressListWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/address-list");
            EnsureRouterOsHas<Ipv6FirewallAddressList>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6FirewallAddressList
            {
                List = "t4ntest",
                Address = "2001:db8:4e03::/64",
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6FirewallAddressList>(row.Id);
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
