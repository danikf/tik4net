using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    [TestClass]
    [SafeInParallelLegs]
    public class SystemNtpServerTest : TestBase
    {
        [TestMethod]
        public void LoadNtpServerWillNotFail()
        {
            EnsureCommandAvailable("/system/ntp/server");
            var server = Connection.LoadSingle<SystemNtpServer>();
            Assert.IsNotNull(server);
        }
    }
}
