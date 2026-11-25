using System;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.integrationtests
{
    /// <summary>
    /// <see cref="ITikConnection.ConnectTimeout"/> of <see cref="Timeout.InfiniteTimeSpan"/> means "no bound of its own" over <b>the transport under test</b>:
    /// the TCP connect is left to the OS and every later step of the open waits for the receive timeout, so the open
    /// succeeds.
    /// </summary>
    [TestClass]
    [SafeInParallelLegs]
    [TestCategory(TestCategories.AnyRouter)]
    public class ConnectTimeoutTest : TestBase
    {
        [TestMethod]
        public void ConnectTimeoutInfinite_Opens()
        {
            var connType = ResolveConnectionType();
            var setup = LabSetup(connType);
            setup.ConnectTimeout = Timeout.InfiniteTimeSpan;

            using (var connection = setup.Create(connType))
            {
                Assert.AreEqual(Timeout.InfiniteTimeSpan, connection.ConnectTimeout, "the setup applied its ConnectTimeout");
                Assert.IsFalse(string.IsNullOrEmpty(connection.CreateCommand("/system/identity/print").ExecuteScalar("name")));
            }
        }
    }
}
