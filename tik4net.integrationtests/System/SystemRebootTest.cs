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
    /// <c>[Ignore]</c>d, because a reboot takes the router away from every other test and leg running against it, and from
    /// everyone else using it. To run it, comment the attribute out and run it on its own, one transport at a time
    /// (<c>-Sequential -Filter "ClassName=tik4net.integrationtests.SystemRebootTest"</c>), on a router no one else is
    /// using; a filter alone cannot run an ignored test. It holds the router exclusive as well.
    /// </para>
    /// <para>
    /// The uptime is the proof, not the connection dropping: a router still on its way down accepts a new login, and
    /// answers with the old uptime plus the time since the command; one that rebooted answers with less than that.
    /// </para>
    /// </remarks>
    [TestClass]
    [Ignore("Reboots the lab router: run by hand, on its own (see the remarks).")]
    [TestCategory(Reboot)]
    [TestLock(TestLockScope.Router)]
    public class SystemRebootTest : TestBase
    {
        /// <summary>The category of tests that reboot or shut down the lab router.</summary>
        public const string Reboot = "Reboot";

        private static readonly TimeSpan BackWithin = TimeSpan.FromMinutes(3);

        private static readonly TimeSpan ReturnsWithin = TimeSpan.FromSeconds(10);

        [TestMethod]
        public void RebootClosesTheConnectionAndTheRouterComesBack()
        {
            TimeSpan before = Uptime(Connection);
            Console.WriteLine("uptime before: " + before);

            var sw = Stopwatch.StartNew();
            using (var connection = OpenSecondaryConnection())
            {
                connection.Link.System.Reboot.Execute();
                Console.WriteLine("Reboot returned after " + sw.ElapsedMilliseconds + " ms");
                Assert.IsFalse(connection.IsOpened, "Reboot closes the connection once the router has taken the command");
                // Every transport sees the router take the command within about a second. One that returns only at its
                // receive deadline did not see the session end, and took the deadline as success: SSH did, until its
                // carrier also read the session's TCP connection ending.
                Assert.IsTrue(sw.Elapsed < ReturnsWithin, "Reboot returned after " + sw.ElapsedMilliseconds
                    + " ms, not within " + ReturnsWithin.TotalSeconds + " s: the transport did not see the session end");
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

        internal static TimeSpan Uptime(ITikConnection connection)
            => connection.LoadSingle<SystemResource>().Uptime.Value?.Value
               ?? throw new AssertFailedException("/system/resource printed no uptime");
    }
}
