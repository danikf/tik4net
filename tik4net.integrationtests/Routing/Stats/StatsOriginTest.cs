// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/stats/origin.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing.Stats;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class StatsOriginTest : TestBase
    {
        [TestMethod]
        public void ListStatsOriginsWillNotFail()
        {
            EnsureCommandAvailable("/routing/stats/origin");
            EnsureRouterOsHas<StatsOrigin>();
            var list = Connection.LoadAll<StatsOrigin>();
            Assert.IsNotNull(list);
        }
    }
}
