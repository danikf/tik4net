// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/stats/process.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing.Stats;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class StatsProcessTest : TestBase
    {
        [TestMethod]
        public void ListStatsProcessesWillNotFail()
        {
            EnsureCommandAvailable("/routing/stats/process");
            EnsureRouterOsHas<StatsProcess>();
            var list = Connection.LoadAll<StatsProcess>();
            Assert.IsNotNull(list);
        }
    }
}
