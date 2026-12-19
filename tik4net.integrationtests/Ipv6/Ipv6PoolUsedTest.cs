// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/pool/used.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6PoolUsedTest : TestBase
    {
        [TestMethod]
        public void ListIpv6PoolUsedsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/pool/used");
            EnsureRouterOsHas<Ipv6PoolUsed>();
            var list = Connection.LoadAll<Ipv6PoolUsed>();
            Assert.IsNotNull(list);
        }
    }
}
