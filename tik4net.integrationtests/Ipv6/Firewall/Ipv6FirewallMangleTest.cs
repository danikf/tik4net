// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/firewall/mangle.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6FirewallMangleTest : TestBase
    {
        [TestMethod]
        public void ListIpv6FirewallManglesWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/mangle");
            EnsureRouterOsHas<Ipv6FirewallMangle>();
            var list = Connection.LoadAll<Ipv6FirewallMangle>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6FirewallMangleWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/mangle");
            EnsureRouterOsHas<Ipv6FirewallMangle>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6FirewallMangle
            {
                Chain = "t4ntest-chain",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6FirewallMangle>(row.Id);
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
