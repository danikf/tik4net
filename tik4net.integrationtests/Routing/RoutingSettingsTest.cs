// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/settings.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class RoutingSettingsTest : TestBase
    {
        [TestMethod]
        public void LoadRoutingSettingsWillNotFail()
        {
            EnsureCommandAvailable("/routing/settings");
            EnsureRouterOsHas<RoutingSettings>();
            var row = Connection.LoadSingle<RoutingSettings>();
            Assert.IsNotNull(row);
        }
    }
}
