// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/bridge/host.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Bridge;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class BridgeHostTest : TestBase
    {
        [TestMethod]
        public void ListBridgeHostsWillNotFail()
        {
            EnsureCommandAvailable("/interface/bridge/host");
            EnsureRouterOsHas<BridgeHost>();
            var list = Connection.LoadAll<BridgeHost>();
            Assert.IsNotNull(list);
        }
    }
}
