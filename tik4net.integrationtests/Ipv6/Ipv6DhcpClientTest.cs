// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/dhcp-client.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6DhcpClientTest : TestBase
    {
        [TestMethod]
        public void ListIpv6DhcpClientsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-client");
            EnsureRouterOsHas<Ipv6DhcpClient>();
            var list = Connection.LoadAll<Ipv6DhcpClient>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6DhcpClientWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-client");
            EnsureRouterOsHas<Ipv6DhcpClient>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6DhcpClient
            {
                Interface = TestConstants.Interface,
                PoolName = name,
                Request = new TikValueList<Ipv6DhcpClient.RequestType>(Ipv6DhcpClient.RequestType.Prefix),
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6DhcpClient>(row.Id);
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
