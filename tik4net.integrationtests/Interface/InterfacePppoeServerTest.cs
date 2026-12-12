using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface;

namespace tik4net.integrationtests
{
    [TestClass]
    public class InterfacePppoeServerTest : TestBase
    {
        [TestMethod]
        public void ListInterfacePppoeServersWillNotFail()
        {
            EnsureCommandAvailable("/interface/pppoe-server");
            var list = Connection.LoadAll<InterfacePppoeServer>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfacePppoeServerWillNotFail()
        {
            EnsureCommandAvailable("/interface/pppoe-server");

            string marker = Guid.NewGuid().ToString();
            string ifName = "t4ntest-pppoes" + marker.Substring(0, 8);

            var binding = new InterfacePppoeServer
            {
                Name = ifName,
                User = "t4ntest-" + marker.Substring(0, 8),   // the router does not check that the PPP user exists
                Service = "t4ntest-svc",                       // nor that a PPPoE service of that name exists
                Disabled = true,
                Comment = marker,
            };

            SaveTracked(binding);
            try
            {
                var loaded = Connection.LoadById<InterfacePppoeServer>(binding.Id);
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
