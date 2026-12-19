// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/bridge/msti.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Bridge;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class BridgeMstiTest : TestBase
    {
        [TestMethod]
        public void ListBridgeMstisWillNotFail()
        {
            EnsureCommandAvailable("/interface/bridge/msti");
            EnsureRouterOsHas<BridgeMsti>();
            var list = Connection.LoadAll<BridgeMsti>();
            Assert.IsNotNull(list);
        }
    }
}
