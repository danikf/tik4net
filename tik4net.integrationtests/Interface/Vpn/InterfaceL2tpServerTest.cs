using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Vpn;

namespace tik4net.integrationtests
{
    [TestClass]
    public class InterfaceL2tpServerTest : TestBase
    {
        [TestMethod]
        public void ListInterfaceL2tpServersWillNotFail()
        {
            EnsureCommandAvailable("/interface/l2tp-server");
            var list = Connection.LoadAll<InterfaceL2tpServer>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceL2tpServerWillNotFail()
        {
            EnsureCommandAvailable("/interface/l2tp-server");

            string marker = Guid.NewGuid().ToString();
            string ifName = "t4ntest-l2tps" + marker.Substring(0, 8);

            var binding = new InterfaceL2tpServer
            {
                Name = ifName,
                User = "t4ntest-" + marker.Substring(0, 8),   // the router does not check that the PPP user exists
                Disabled = true,
                Comment = marker,
            };

            SaveTracked(binding);
            try
            {
                var loaded = Connection.LoadById<InterfaceL2tpServer>(binding.Id);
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
