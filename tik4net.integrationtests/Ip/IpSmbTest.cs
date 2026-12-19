// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/smb.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class IpSmbTest : TestBase
    {
        [TestMethod]
        public void LoadIpSmbWillNotFail()
        {
            EnsureCommandAvailable("/ip/smb");
            EnsureRouterOsHas<IpSmb>();
            var row = Connection.LoadSingle<IpSmb>();
            Assert.IsNotNull(row);
        }
    }
}
