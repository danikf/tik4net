// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/nd.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6NdTest : TestBase
    {
        [TestMethod]
        public void ListIpv6NdsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/nd");
            EnsureRouterOsHas<Ipv6Nd>();
            var list = Connection.LoadAll<Ipv6Nd>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6NdWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/nd");
            EnsureRouterOsHas<Ipv6Nd>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6Nd
            {
                Interface = TestConstants.Interface,
                Disabled = true,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6Nd>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(row.Interface.Value, loaded.Interface.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
