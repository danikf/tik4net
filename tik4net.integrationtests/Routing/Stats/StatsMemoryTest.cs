// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/stats/memory.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing.Stats;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class StatsMemoryTest : TestBase
    {
        [TestMethod]
        public void ListStatsMemorysWillNotFail()
        {
            EnsureCommandAvailable("/routing/stats/memory");
            EnsureRouterOsHas<StatsMemory>();
            var list = Connection.LoadAll<StatsMemory>();
            Assert.IsNotNull(list);
        }
    }
}
