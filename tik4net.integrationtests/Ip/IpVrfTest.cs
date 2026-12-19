// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/vrf.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class IpVrfTest : TestBase
    {
        [TestMethod]
        public void ListIpVrfsWillNotFail()
        {
            EnsureCommandAvailable("/ip/vrf");
            EnsureRouterOsHas<IpVrf>();
            var list = Connection.LoadAll<IpVrf>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpVrfWillNotFail()
        {
            EnsureCommandAvailable("/ip/vrf");
            EnsureRouterOsHas<IpVrf>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new IpVrf
            {
                Name = name,
                Interfaces = new TikValueList<string>("none"),
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<IpVrf>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
