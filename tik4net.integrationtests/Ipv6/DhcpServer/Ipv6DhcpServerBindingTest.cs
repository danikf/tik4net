// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/dhcp-server/binding.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.DhcpServer;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6DhcpServerBindingTest : TestBase
    {
        [TestMethod]
        public void ListIpv6DhcpServerBindingsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-server/binding");
            EnsureRouterOsHas<Ipv6DhcpServerBinding>();
            var list = Connection.LoadAll<Ipv6DhcpServerBinding>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6DhcpServerBindingWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-server/binding");
            EnsureRouterOsHas<Ipv6DhcpServerBinding>();
            EnsureMinRouterOsVersion(7, "a static DHCPv6 binding without a server pool (6.49: 'Missing pool!')");
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6DhcpServerBinding
            {
                Address = "2001:db8:4e01::/64",
                Duid = "0x00010001aabbccddeeff",
                Iaid = 1,
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6DhcpServerBinding>(row.Id);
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
