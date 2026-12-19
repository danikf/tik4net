// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/dot1x/server/active.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Dot1x;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Dot1xServerActiveTest : TestBase
    {
        [TestMethod]
        public void ListDot1xServerActivesWillNotFail()
        {
            EnsureCommandAvailable("/interface/dot1x/server/active");
            EnsureRouterOsHas<Dot1xServerActive>();
            var list = Connection.LoadAll<Dot1xServerActive>();
            Assert.IsNotNull(list);
        }
    }
}
