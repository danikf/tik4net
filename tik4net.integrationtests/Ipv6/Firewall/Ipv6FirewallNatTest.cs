// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/firewall/nat.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6FirewallNatTest : TestBase
    {
        [TestMethod]
        public void ListIpv6FirewallNatsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/nat");
            EnsureRouterOsHas<Ipv6FirewallNat>();
            var list = Connection.LoadAll<Ipv6FirewallNat>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6FirewallNatWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/nat");
            EnsureRouterOsHas<Ipv6FirewallNat>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6FirewallNat
            {
                Chain = "t4ntest-chain",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6FirewallNat>(row.Id);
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
