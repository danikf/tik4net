// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/dhcp-relay.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6DhcpRelayTest : TestBase
    {
        [TestMethod]
        public void ListIpv6DhcpRelaysWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-relay");
            EnsureRouterOsHas<Ipv6DhcpRelay>();
            var list = Connection.LoadAll<Ipv6DhcpRelay>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6DhcpRelayWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-relay");
            EnsureRouterOsHas<Ipv6DhcpRelay>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6DhcpRelay
            {
                Name = name,
                Interface = TestConstants.Interface,
                DhcpServer = new TikValueList<string>("2001:db8::67"),
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6DhcpRelay>(row.Id);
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
