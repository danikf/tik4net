// The List / Add round trip of /routing/bgp/connection (entity-generator skill; Add written by hand: it needs an instance).
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing.Bgp;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class BgpConnectionTest : TestBase
    {
        [TestMethod]
        public void ListBgpConnectionsWillNotFail()
        {
            EnsureCommandAvailable("/routing/bgp/connection");
            EnsureRouterOsHas<BgpConnection>();
            var list = Connection.LoadAll<BgpConnection>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddBgpConnectionWillNotFail()
        {
            EnsureCommandAvailable("/routing/bgp/connection");
            EnsureRouterOsHas<BgpConnection>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            // RouterOS 7.20 and later refuse a connection with no instance ('missing =instance='), so the test brings one.
            var instance = new BgpInstance { Name = name + "-i", As = 65530 };
            SaveTracked(instance);
            var row = new BgpConnection
            {
                Instance = instance.Name.Value,
                LocalRole = "ebgp",
                Name = name,
                RemoteAddress = "192.0.2.20",
                As = 65530,
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<BgpConnection>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
                try { Connection.Delete(instance); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
