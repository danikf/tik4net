// CliQuitWaitLatencyTests.cs — a Safe Mode close ends when the router ends the session, whatever the thread pool is doing.
//
// TerminalReadTableTests.X6 (MacTelnet) failed once in a full unit run: 1520 ms where the router ended the session at
// 200 ms. Two causes, both ours, measured with the pool saturated by blocking work (32 min workers):
// - the quit wait blocked on an async loop whose continuations needed a pool thread: MAC-Telnet 444 ms idle, 3899 ms
//   starved on net48; WinBox CLI 249 ms idle, 1800 ms starved;
// - MAC-Telnet's close joined its pump, which sat in a 200 ms socket poll: ~200 ms on every close, which left the
//   idle X6 at ~420 ms against its 450 ms bound.

using System.Diagnostics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.unittests.Cli
{
    [TestClass]
    [DoNotParallelize]   // saturates the thread pool on purpose
    public class CliQuitWaitLatencyTests
    {
        private const string QuitAnswered = "/quit\r\nYou are in Safe Mode. Quitting will unroll changes. Quit? [y/N]: y\r\ninterrupted\r\n";

        private static long Close(TerminalCarrier carrier, int routerEndsAtMs)
        {
            using (var f = TerminalReadFixture.Create(carrier, RouterScript.Answer((0, QuitAnswered)).ThenEnd(routerEndsAtMs), 10000))
            {
                var sw = Stopwatch.StartNew();
                f.End(answerSafeModeQuestion: true);
                return sw.ElapsedMilliseconds;
            }
        }

        /// <summary>The close does not wait out the pump's socket poll once the router has ended the session.</summary>
        [TestMethod]
        public void AMacTelnetClose_DoesNotWaitOutThePumpsPoll()
        {
            long ms = Close(TerminalCarrier.MacTelnet, 50);
            Assert.IsTrue(ms < 180, ms + " ms for a router that ended the session at 50 ms");
        }

        /// <summary>The wait is a blocking one on the closing thread: a saturated pool does not hold it up.</summary>
        [DataTestMethod]
        [DataRow(TerminalCarrier.Pty)]
        [DataRow(TerminalCarrier.MacTelnet)]
        [DataRow(TerminalCarrier.WinboxCli)]
        public void TheQuitWait_DoesNotNeedAPoolThread(TerminalCarrier carrier)
        {
            ThreadPool.GetMinThreads(out int workers, out _);
            int blockers = workers + 4;
            // Disposed only once every blocker has left it: a pool thread still waiting on a disposed event throws, and an
            // exception on a pool thread ends the test host, dropping the rest of the run's results without a failure.
            using (var gate = new ManualResetEventSlim(false))
            using (var left = new CountdownEvent(blockers))
            {
                for (int i = 0; i < blockers; i++)
                    ThreadPool.QueueUserWorkItem(_ => { try { gate.Wait(5000); } finally { left.Signal(); } });
                try
                {
                    Thread.Sleep(100);
                    long ms = Close(carrier, 200);
                    Assert.IsTrue(ms < 450, ms + " ms with the pool saturated, for a router that ended the session at 200 ms");
                }
                finally
                {
                    gate.Set();
                    left.Wait(30000);
                }
            }
        }
    }
}
