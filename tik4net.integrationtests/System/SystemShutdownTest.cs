using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;

namespace tik4net.integrationtests
{
    /// <summary>
    /// Shuts the lab router down through <c>connection.Link.System.Shutdown</c> on the transport under test, checks that
    /// the router took it — the connection is closed on return, and the router stays unreachable — and then waits for
    /// someone to power it on again.
    /// </summary>
    /// <remarks>
    /// <c>[Ignore]</c>d: a shut-down router stays off until it is powered on, which a test cannot do. To run it, comment the
    /// attribute out and run it on its own, one transport at a time
    /// (<c>-Sequential -Filter "ClassName=tik4net.integrationtests.SystemShutdownTest"</c>), with someone at the VM host:
    /// once the output says the router is off, power the VM on. The test passes when the router answers again with an
    /// uptime shorter than the time since the shutdown, and fails if that takes more than ten minutes.
    /// </remarks>
    [TestClass]
    [Ignore("Shuts the lab router down: run by hand, on its own, with someone to power it on (see the remarks).")]
    [TestCategory(SystemRebootTest.Reboot)]
    [TestLock(TestLockScope.Router)]
    public class SystemShutdownTest : TestBase
    {
        private static readonly TimeSpan ReturnsWithin = TimeSpan.FromSeconds(10);

        // How long the router must refuse every connection to count as off: longer than a reboot takes (~15–35 s on the
        // CHR), so a router that rebooted instead of shutting down is not taken for one that is off.
        private static readonly TimeSpan OffFor = TimeSpan.FromSeconds(60);

        private static readonly TimeSpan PoweredOnWithin = TimeSpan.FromMinutes(10);

        [TestMethod]
        public void ShutdownClosesTheConnectionAndTheRouterStaysOff()
        {
            var type = ResolveConnectionType();
            Console.WriteLine("uptime before: " + SystemRebootTest.Uptime(Connection));

            var sw = Stopwatch.StartNew();
            using (var connection = OpenSecondaryConnection())
            {
                connection.Link.System.Shutdown.Execute();
                Console.WriteLine("Shutdown returned after " + sw.ElapsedMilliseconds + " ms");
                Assert.IsFalse(connection.IsOpened, "Shutdown closes the connection once the router has taken the command");
                Assert.IsTrue(sw.Elapsed < ReturnsWithin, "Shutdown returned after " + sw.ElapsedMilliseconds
                    + " ms, not within " + ReturnsWithin.TotalSeconds + " s: the transport did not see the session end");
            }

            // Off: every attempt refused for OffFor. The first seconds are skipped, while the router is still going down.
            Thread.Sleep(5000);
            var off = Stopwatch.StartNew();
            while (off.Elapsed < OffFor)
            {
                Assert.IsFalse(TryUptime(type, out TimeSpan uptime), "the router answered " + (int)sw.Elapsed.TotalSeconds
                    + " s after the shutdown (uptime " + uptime + "): it did not stay off");
                Thread.Sleep(3000);
            }
            Console.WriteLine("+" + (int)sw.Elapsed.TotalSeconds + " s: the router has been off for " + OffFor.TotalSeconds
                + " s — POWER IT ON NOW (waiting " + PoweredOnWithin.TotalMinutes + " min)");

            var on = Stopwatch.StartNew();
            TimeSpan? after = null;
            while (on.Elapsed < PoweredOnWithin)
            {
                Thread.Sleep(5000);
                if (TryUptime(type, out TimeSpan uptime))
                {
                    Console.WriteLine("+" + (int)sw.Elapsed.TotalSeconds + " s: uptime " + uptime);
                    if (uptime < sw.Elapsed)
                    {
                        after = uptime;
                        break;
                    }
                }
            }

            Assert.IsNotNull(after, "the router did not answer within " + PoweredOnWithin.TotalMinutes
                + " min of being off: power it on and rerun");
            RecreateConnection(retryTimeoutSeconds: 60);
        }

        private static bool TryUptime(TikConnectionType type, out TimeSpan uptime)
        {
            try
            {
                using (var probe = LabSetup(type).Create(type))
                {
                    uptime = SystemRebootTest.Uptime(probe);
                    return true;
                }
            }
            catch (Exception ex) when (!(ex is AssertFailedException))
            {
                uptime = default(TimeSpan);
                return false;
            }
        }
    }
}
