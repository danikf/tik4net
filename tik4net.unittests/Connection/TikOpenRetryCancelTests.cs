using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Connection;
using tik4net.Winbox;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// The pause between open attempts ends on a cancel. A refused WinBox open pauses 1, 2 and 4 s between attempts, and
    /// the synchronous retry the WinBox native open runs used to sleep through a cancel to the end of them.
    /// </summary>
    [TestClass]
    public class TikOpenRetryCancelTests
    {
        [TestMethod]
        public void ACancelDuringThePauseEndsTheRetry()
        {
            int attempts = 0;
            using (var cts = new CancellationTokenSource())
            {
                // Cancelled as the first attempt fails, so the 1 s pause that follows is what the cancel has to end. No
                // timer: a test run that saturates the thread pool delays a timed cancel by more than the pause.
                var watch = Stopwatch.StartNew();
                var ex = Assert.ThrowsException<OperationCanceledException>(() => TikOpenRetry.Run(
                    () => { attempts++; cts.Cancel(); throw new WinboxSessionLimitException(null); }, _ => true, cts.Token));
                Assert.IsTrue(watch.ElapsedMilliseconds < TikOpenRetry.SessionLimitDelayMs,
                    $"the pause ran on after the cancel: {watch.ElapsedMilliseconds} ms");
                Assert.AreEqual(1, attempts, "no attempt follows the cancel");
                Assert.IsInstanceOfType(ex.InnerException, typeof(WinboxSessionLimitException), "the refusal it interrupted is kept");
            }
        }

        [TestMethod]
        public void WithoutATokenEveryAttemptIsMade()
        {
            int attempts = 0;
            Assert.ThrowsException<InvalidOperationException>(() => TikOpenRetry.Run(
                () => { attempts++; throw new InvalidOperationException("refused"); }, _ => true));
            Assert.AreEqual(TikOpenRetry.MaxAttempts, attempts);
        }
    }
}
