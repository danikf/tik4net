// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/bgp/session.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing.Bgp;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class BgpSessionTest : TestBase
    {
        [TestMethod]
        public void ListBgpSessionsWillNotFail()
        {
            EnsureCommandAvailable("/routing/bgp/session");
            EnsureRouterOsHas<BgpSession>();
            var list = Connection.LoadAll<BgpSession>();
            Assert.IsNotNull(list);
        }
    }
}
