// generated 5.1 (entity-generator skill): the List / Add round trip of /ipv6/dhcp-server/option.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ipv6.DhcpServer;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Ipv6DhcpServerOptionTest : TestBase
    {
        [TestMethod]
        public void ListIpv6DhcpServerOptionsWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-server/option");
            EnsureRouterOsHas<Ipv6DhcpServerOption>();
            var list = Connection.LoadAll<Ipv6DhcpServerOption>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpv6DhcpServerOptionWillNotFail()
        {
            EnsureCommandAvailable("/ipv6/dhcp-server/option");
            EnsureRouterOsHas<Ipv6DhcpServerOption>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Ipv6DhcpServerOption
            {
                Name = name,
                Code = "23",
                Value = "'2001:db8::53'",
            };
            if (TikRouterOsRange.Has<Ipv6DhcpServerOption>(GetMikrotikVersion(), nameof(Ipv6DhcpServerOption.Comment)))
                row.Comment = marker;
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Ipv6DhcpServerOption>(row.Id);
                Assert.IsNotNull(loaded);
                if (TikRouterOsRange.Has<Ipv6DhcpServerOption>(GetMikrotikVersion(), nameof(Ipv6DhcpServerOption.Comment)))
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
