// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/dot1x/server/state.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Dot1x;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Dot1xServerStateTest : TestBase
    {
        [TestMethod]
        public void ListDot1xServerStatesWillNotFail()
        {
            EnsureCommandAvailable("/interface/dot1x/server/state");
            EnsureRouterOsHas<Dot1xServerState>();
            var list = Connection.LoadAll<Dot1xServerState>();
            Assert.IsNotNull(list);
        }
    }
}
