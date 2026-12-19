// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/nexthop.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class RoutingNexthopTest : TestBase
    {
        [TestMethod]
        public void ListRoutingNexthopsWillNotFail()
        {
            EnsureCommandAvailable("/routing/nexthop");
            EnsureRouterOsHas<RoutingNexthop>();
            var list = Connection.LoadAll<RoutingNexthop>();
            Assert.IsNotNull(list);
        }
    }
}
