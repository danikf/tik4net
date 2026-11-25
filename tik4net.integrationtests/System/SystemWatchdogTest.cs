using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    [TestClass]
    [SafeInParallelLegs]
    public class SystemWatchdogTest : TestBase
    {
        [TestMethod]
        public void LoadSystemWatchdogWillNotFail()
        {
            EnsureCommandAvailable("/system/watchdog");
            var watchdog = Connection.LoadSingle<SystemWatchdog>();
            Assert.IsNotNull(watchdog);
        }
    }
}
