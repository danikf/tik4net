using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    /// <summary>
    /// Reboots the lab router through <c>connection.Link.System.Reboot</c> on the transport under test, and checks that
    /// the router took it: the connection is closed on return, and the router comes back with an uptime shorter than the
    /// time since the reboot.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Opt-in: Inconclusive unless the environment variable <c>TIK4NET_ALLOW_REBOOT</c> is <c>1</c>, because a reboot
    /// takes the router away from every other test and leg running against it. Run it on its own, one transport at a time
    /// (<c>-Sequential -Filter "ClassName=tik4net.integrationtests.SystemRebootTest"</c>), on a router no one else is
    /// using. It also holds the router exclusive, so in a parallel run it waits for every other test on the router.
    /// </para>
    /// <para>
    /// The uptime is the proof, not the connection dropping: a router still on its way down accepts a new login, and
    /// answers with the old uptime plus the time since the command; one that rebooted answers with less than that.
    /// </para>
    /// </remarks>
    [TestClass]
    [TestCategory(Reboot)]
    [TestLock(TestLockScope.Router)]
    public class SystemRebootTest : TestBase
    {
        /// <summary>The category of tests that reboot the lab router.</summary>
        public const string Reboot = "Reboot";

        private const string AllowVariable = "TIK4NET_ALLOW_REBOOT";

        private static readonly TimeSpan BackWithin = TimeSpan.FromMinutes(3);

        [TestMethod]
        public void RebootClosesTheConnectionAndTheRouterComesBack()
        {
            if (Environment.GetEnvironmentVariable(AllowVariable) != "1")
                Assert.Inconclusive(AllowVariable + " is not 1: this test reboots the lab router.");

            TimeSpan before = Uptime(Connection);
            Console.WriteLine("uptime before: " + before);

            var sw = Stopwatch.StartNew();
            using (var connection = OpenSecondaryConnection())
            {
                connection.Link.System.Reboot.Execute();
                Console.WriteLine("Reboot returned after " + sw.ElapsedMilliseconds + " ms");
                Assert.IsFalse(connection.IsOpened, "Reboot closes the connection once the router has taken the command");
            }

            TimeSpan? after = null;
            while (sw.Elapsed < BackWithin)
            {
                Thread.Sleep(2000);
                try
                {
                    using (var probe = LabSetup(ResolveConnectionType()).Create(ResolveConnectionType()))
                    {
                        TimeSpan uptime = Uptime(probe);
                        Console.WriteLine("+" + (int)sw.Elapsed.TotalSeconds + " s: uptime " + uptime);
                        if (uptime < sw.Elapsed)
                        {
                            after = uptime;
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("+" + (int)sw.Elapsed.TotalSeconds + " s: " + ex.GetType().Name + ": " + ex.Message);
                }
            }

            Assert.IsNotNull(after, "the router did not come back with a fresh uptime within " + BackWithin
                + " (uptime before: " + before + ")");
            Console.WriteLine("back after " + (int)sw.Elapsed.TotalSeconds + " s");

            // The shared connection died with the router; the next test gets a live one.
            RecreateConnection(retryTimeoutSeconds: 60);
        }

        private static TimeSpan Uptime(ITikConnection connection)
            => connection.LoadSingle<SystemResource>().Uptime.Value?.Value
               ?? throw new AssertFailedException("/system/resource printed no uptime");
    }
}
