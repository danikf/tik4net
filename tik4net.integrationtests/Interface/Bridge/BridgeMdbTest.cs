// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/bridge/mdb.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Bridge;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class BridgeMdbTest : TestBase
    {
        [TestMethod]
        public void ListBridgeMdbsWillNotFail()
        {
            EnsureCommandAvailable("/interface/bridge/mdb");
            EnsureRouterOsHas<BridgeMdb>();
            var list = Connection.LoadAll<BridgeMdb>();
            Assert.IsNotNull(list);
        }
    }
}
