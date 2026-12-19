// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/firewall/raw.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6FirewallRawTest : TestBase
    {
        [TestMethod]
        public void ListIpv6FirewallRawsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/raw");
            EnsureRouterOsHas<Ipv6FirewallRaw>();
            var list = Connection.LoadAll<Ipv6FirewallRaw>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6FirewallRawWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/raw");
            EnsureRouterOsHas<Ipv6FirewallRaw>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6FirewallRaw
            {
                Chain = "t4ntest-chain",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6FirewallRaw>(row.Id);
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
