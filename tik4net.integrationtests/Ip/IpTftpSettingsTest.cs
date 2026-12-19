// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/tftp/settings.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class IpTftpSettingsTest : TestBase
    {
        [TestMethod]
        public void LoadIpTftpSettingsWillNotFail()
        {
            EnsureCommandAvailable("/ip/tftp/settings");
            EnsureRouterOsHas<IpTftpSettings>();
            var row = Connection.LoadSingle<IpTftpSettings>();
            Assert.IsNotNull(row);
        }
    }
}
