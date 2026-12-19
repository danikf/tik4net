// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/firewall/connection.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6FirewallConnectionTest : TestBase
    {
        [TestMethod]
        public void ListIpv6FirewallConnectionsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/firewall/connection");
            EnsureRouterOsHas<Ipv6FirewallConnection>();
            var list = Connection.LoadAll<Ipv6FirewallConnection>();
            Assert.IsNotNull(list);
        }
    }
}
