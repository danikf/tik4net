// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/dhcp-server.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6DhcpServerTest : TestBase
    {
        [TestMethod]
        public void ListIpv6DhcpServersWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-server");
            EnsureRouterOsHas<Ipv6DhcpServer>();
            var list = Connection.LoadAll<Ipv6DhcpServer>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6DhcpServerWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-server");
            EnsureRouterOsHas<Ipv6DhcpServer>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6DhcpServer
            {
                Name = name,
                Interface = TestConstants.Interface,
                Disabled = true,
                Comment = marker,
            };
            if (TikRouterOsRange.Has<Ipv6DhcpServer>(GetMikrotikVersion(), nameof(Ipv6DhcpServer.AddressPool)))
                row.AddressPool = "static-only";
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6DhcpServer>(row.Id);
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
