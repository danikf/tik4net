// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/dhcp-server/matcher.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.DhcpServer;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class DhcpServerMatcherTest : TestBase
    {
        [TestMethod]
        public void ListDhcpServerMatchersWillNotFail()
        {
            EnsureCommandAvailable("/ip/dhcp-server/matcher");
            EnsureRouterOsHas<DhcpServerMatcher>();
            var list = Connection.LoadAll<DhcpServerMatcher>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddDhcpServerMatcherWillNotFail()
        {
            EnsureCommandAvailable("/ip/dhcp-server/matcher");
            EnsureRouterOsHas<DhcpServerMatcher>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new DhcpServerMatcher
            {
                Name = name,
                MatchingType = DhcpServerMatcher.MatchingTypeType.Exact,
                Code = "60",
                Value = "t4ntest",
                Server = "all",
                AddressPool = "static-only",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<DhcpServerMatcher>(row.Id);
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
