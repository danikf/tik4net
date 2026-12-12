using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Vpn;

namespace tik4net.integrationtests
{
    [TestClass]
    public class InterfaceSstpServerTest : TestBase
    {
        [TestMethod]
        public void ListInterfaceSstpServersWillNotFail()
        {
            EnsureCommandAvailable("/interface/sstp-server");
            var list = Connection.LoadAll<InterfaceSstpServer>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceSstpServerWillNotFail()
        {
            EnsureCommandAvailable("/interface/sstp-server");

            string marker = Guid.NewGuid().ToString();
            string ifName = "t4ntest-sstps" + marker.Substring(0, 8);

            var binding = new InterfaceSstpServer
            {
                Name = ifName,
                User = "t4ntest-" + marker.Substring(0, 8),   // the router does not check that the PPP user exists
                Disabled = true,
                Comment = marker,
            };

            SaveTracked(binding);
            try
            {
                var loaded = Connection.LoadById<InterfaceSstpServer>(binding.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment);
                Assert.AreEqual(ifName, loaded.Name);
                Assert.AreEqual(binding.User.Value, loaded.User.Value);
            }
            finally
            {
                try { Connection.Delete(binding); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
