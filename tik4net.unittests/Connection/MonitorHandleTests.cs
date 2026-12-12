// MonitorHandleTests.cs — the shape of the callback run (5.0): ExecuteWithCallbackAsync's token stops the run it was
// given to and no other, the task ends only once the command no longer runs, ExecuteMonitorAsync (net10.0) streams the
// same run, and the members the command used to carry are redirects that do not compile.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;
using tik4net.Testing;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class MonitorHandleTests
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        // A monitor that delivers one row and runs until it is cancelled.
        private static ITikCommand RunningMonitor()
            => new TikFakeConnection()
                .WithResponse(_ => true, new ITikSentence[] { new TikFakeReSentence(new Dictionary<string, string> { ["a"] = "1" }) })
                .CreateCommand("/interface/monitor-traffic");

        [TestMethod]
        public void AnEndedRunsToken_DoesNotReachTheNextRun()
        {
            var cmd = RunningMonitor();
            using var first = new CancellationTokenSource();
            var firstRun = cmd.ExecuteWithCallbackAsync(_ => { }, first.Token);
            first.Cancel();
            Assert.IsTrue(firstRun.Ended(Wait));

            int rows = 0;
            using var second = new CancellationTokenSource();
            var secondRun = cmd.ExecuteWithCallbackAsync(_ => Interlocked.Increment(ref rows), second.Token);
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref rows) == 1, Wait), "the second run delivered its row");

            first.Cancel();   // again, after its run has ended
            Thread.Sleep(200);
            Assert.IsFalse(secondRun.IsCompleted, "the first run's token stopped the second run");
            Assert.IsTrue(cmd.IsRunning);

            second.Cancel();
            Assert.IsTrue(secondRun.Ended(Wait));
            Assert.IsFalse(cmd.IsRunning);
        }

        [TestMethod]
        public void WhenTheTaskEnds_TheCommandCanRunAgainAtOnce()
        {
            var cmd = RunningMonitor();
            for (int i = 0; i < 5; i++)
            {
                using var cts = new CancellationTokenSource();
                var run = cmd.ExecuteWithCallbackAsync(_ => { }, cts.Token);
                cts.Cancel();
                Assert.IsTrue(run.Ended(Wait), "round " + i);
                Assert.IsFalse(cmd.IsRunning, "round " + i + ": the task ended before the command stopped running");
            }
        }

        [TestMethod]
        public void AnUntilDoneTimeoutIsPositiveOrInfinite_OnEveryCommandClass()
        {
            foreach (var cmd in new ITikCommand[] { new ApiConnection(false).CreateCommand("/x"), new TikFakeConnection().CreateCommand("/x") })
            {
                Assert.ThrowsException<ArgumentOutOfRangeException>(() => cmd.ExecuteListUntilDone(TimeSpan.Zero), cmd.GetType().Name);
                Assert.ThrowsException<ArgumentOutOfRangeException>(() => cmd.ExecuteListUntilDone(TimeSpan.FromSeconds(-1)), cmd.GetType().Name);
            }
        }

#if NET8_0_OR_GREATER
        [TestMethod]
        public async Task ExecuteMonitorAsync_StreamsTheRows_AndBreakStopsTheRun()
        {
            var cmd = new TikFakeConnection()
                .WithResponse(_ => true, new ITikSentence[]
                {
                    new TikFakeReSentence(new Dictionary<string, string> { ["a"] = "1" }),
                    new TikFakeReSentence(new Dictionary<string, string> { ["a"] = "2" }),
                })
                .CreateCommand("/interface/listen");
            var seen = new List<string>();

            await foreach (var row in cmd.ExecuteMonitorAsync())
            {
                seen.Add(row.GetResponseField("a"));
                if (seen.Count == 2)
                    break;
            }

            CollectionAssert.AreEqual(new[] { "1", "2" }, seen);
            Assert.IsFalse(cmd.IsRunning, "leaving the loop stops the run and waits until it has stopped");
        }

        [TestMethod]
        public async Task ExecuteMonitorAsync_EndsWithTheRunsError()
        {
            var cmd = new TikFakeConnection().WithTrap(_ => true, "no such item", "4").CreateCommand("/interface/listen");

            await Assert.ThrowsExceptionAsync<TikNoSuchItemException>(async () =>
            {
                await foreach (var _ in cmd.ExecuteMonitorAsync()) { }
            });
        }

        [TestMethod]
        public async Task ExecuteMonitorAsync_TheTokenEndsTheLoopWithACancellation()
        {
            var cmd = RunningMonitor();
            using var cts = new CancellationTokenSource();

            try
            {
                await foreach (var _ in cmd.ExecuteMonitorAsync(cts.Token))
                    cts.Cancel();
                Assert.Fail("the loop ended without a cancellation");
            }
            catch (OperationCanceledException) { }   // TaskCanceledException included
            Assert.IsFalse(cmd.IsRunning);
        }
#endif

        [TestMethod]
        public void TheRemovedMembersAreCompileErrorsThatNameTheReplacement()
        {
            foreach (var name in new[] { "ExecuteWithCallback", "Cancel", "CancelAndJoin", "ExecuteListWithDuration" })
            {
                Assert.IsFalse(typeof(ITikCommand).GetMethods().Any(m => m.Name == name && (name != "ExecuteListWithDuration"
                    || m.GetParameters().Length != 1)), "ITikCommand still declares " + name);

                var redirects = typeof(TikCommandRemovedMemberExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .Where(m => m.Name == name).ToList();
                Assert.AreNotEqual(0, redirects.Count, name);
                foreach (var redirect in redirects)
                {
                    var obsolete = redirect.GetCustomAttribute<ObsoleteAttribute>();
                    Assert.IsNotNull(obsolete, name);
                    Assert.IsTrue(obsolete!.IsError, name + " is an error, not a warning");
                    StringAssert.Contains(obsolete.Message, name == "ExecuteListWithDuration" ? "ReceivedRows" : "ExecuteWithCallbackAsync");
                }
            }
        }
    }
}
