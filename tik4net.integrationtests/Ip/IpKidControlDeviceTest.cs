// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/kid-control/device.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class IpKidControlDeviceTest : TestBase
    {
        [TestMethod]
        public void ListIpKidControlDevicesWillNotFail()
        {
            EnsureCommandAvailable("/ip/kid-control/device");
            EnsureRouterOsHas<IpKidControlDevice>();
            var list = Connection.LoadAll<IpKidControlDevice>();
            Assert.IsNotNull(list);
        }
    }
}
