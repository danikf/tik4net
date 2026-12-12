using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Vpn;

namespace tik4net.integrationtests
{
    [TestClass]
    public class InterfacePptpServerTest : TestBase
    {
        [TestMethod]
        public void ListInterfacePptpServersWillNotFail()
        {
            EnsureCommandAvailable("/interface/pptp-server");
            var list = Connection.LoadAll<InterfacePptpServer>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfacePptpServerWillNotFail()
        {
            EnsureCommandAvailable("/interface/pptp-server");

            string marker = Guid.NewGuid().ToString();
            string ifName = "t4ntest-pptps" + marker.Substring(0, 8);

            var binding = new InterfacePptpServer
            {
                Name = ifName,
                User = "t4ntest-" + marker.Substring(0, 8),   // the router does not check that the PPP user exists
                Disabled = true,
                Comment = marker,
            };

            SaveTracked(binding);
            try
            {
                var loaded = Connection.LoadById<InterfacePptpServer>(binding.Id);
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
