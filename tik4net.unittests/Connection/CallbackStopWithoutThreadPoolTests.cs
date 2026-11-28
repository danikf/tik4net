#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Testing;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// A cancelled <c>ExecuteWithCallbackAsync</c> stops even while the thread pool has no thread to give: the stop the
    /// token asks for must not wait in the pool's queue. On .NET Framework the pool adds a thread only every half second
    /// or so while its threads are blocked, so a stop queued there could wait for seconds under load.
    /// </summary>
    [TestClass]
    [DoNotParallelize]   // takes the process's thread pool to its limit
    public class CallbackStopWithoutThreadPoolTests
    {
        [TestMethod]
        public void ACancel_StopsTheRun_WhileThePoolHasNoFreeThread()
        {
            var cmd = new TikFakeConnection()
                .WithResponse(_ => true, new[] { new TikFakeReSentence(new Dictionary<string, string> { ["a"] = "1" }) })
                .CreateCommand("/interface/listen");
            using var cts = new CancellationTokenSource();
            var run = cmd.ExecuteWithCallbackAsync(_ => { }, cts.Token);

            ThreadPool.GetMaxThreads(out int maxWorkers, out int maxIo);
            ThreadPool.GetMinThreads(out int minWorkers, out _);
            if (!ThreadPool.SetMaxThreads(minWorkers, maxIo))
                Assert.Inconclusive("the pool's maximum cannot be lowered to its minimum here");
            // Not disposed: a blocker still queued when the test ends waits on it after the test has returned.
            var release = new ManualResetEventSlim();
            try
            {
                // With the maximum at the minimum the pool adds no thread; once every worker holds a blocker (the rest
                // wait in the queue) a work item queued now cannot run until they are released.
                for (int i = 0; i < minWorkers; i++)
                    ThreadPool.QueueUserWorkItem(_ => release.Wait());
                var deadline = DateTime.UtcNow.AddSeconds(10);
                while (AvailableWorkers() > 0 && DateTime.UtcNow < deadline)
                    Thread.Sleep(10);
                if (AvailableWorkers() > 0)
                    Assert.Inconclusive("the pool's threads could not all be occupied");

                cts.Cancel();
                // The command stops on the transport's own thread. The task is not waited on here: on .NET Framework a
                // task whose continuations run asynchronously wakes a blocked Wait through the pool too.
                var stopDeadline = DateTime.UtcNow.AddSeconds(5);
                while (cmd.IsRunning && DateTime.UtcNow < stopDeadline)
                    Thread.Sleep(10);
                Assert.IsFalse(cmd.IsRunning, "the stop waited for a thread-pool thread");
            }
            finally
            {
                release.Set();
                ThreadPool.SetMaxThreads(maxWorkers, maxIo);
            }
            Assert.IsTrue(run.Ended(TimeSpan.FromSeconds(5)));
            Assert.IsTrue(run.IsCanceled);
        }

        private static int AvailableWorkers()
        {
            ThreadPool.GetAvailableThreads(out int workers, out _);
            return workers;
        }
    }
}
