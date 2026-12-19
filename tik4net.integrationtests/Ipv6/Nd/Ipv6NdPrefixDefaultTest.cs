// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/nd/prefix/default.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.Nd;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6NdPrefixDefaultTest : TestBase
    {
        [TestMethod]
        public void LoadIpv6NdPrefixDefaultWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/nd/prefix/default");
            EnsureRouterOsHas<Ipv6NdPrefixDefault>();
            var row = Connection.LoadSingle<Ipv6NdPrefixDefault>();
            Assert.IsNotNull(row);
        }
    }
}
