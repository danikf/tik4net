// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/bgp/vpn.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing.Bgp;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class BgpVpnTest : TestBase
    {
        [TestMethod]
        public void ListBgpVpnsWillNotFail()
        {
            EnsureCommandAvailable("/routing/bgp/vpn");
            EnsureRouterOsHas<BgpVpn>();
            var list = Connection.LoadAll<BgpVpn>();
            Assert.IsNotNull(list);
        }
    }
}
