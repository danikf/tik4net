// FakeCallbackRunEndingTests.cs — TikFakeCommand and the mapper's callback loads end the task of
// ExecuteWithCallbackAsync as every transport does: faulted with the classified trap, completed after the rows and
// !done, cancelled by the caller's token. A trap ends the run without a cancel from the caller.

#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class FakeCallbackRunEndingTests
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        private static TikFakeConnection TrapOnPrint()
            => new TikFakeConnection().WithTrap(rows => rows.First().EndsWith("/print", StringComparison.Ordinal),
                "no such item (4)", "4");

        [TestMethod]
        public void FakeCommand_ARegisteredTrap_FaultsTheRun()
        {
            var cmd = TrapOnPrint().CreateCommand("/ip/address/print");

            var run = cmd.ExecuteWithCallbackAsync(_ => { });

            Assert.IsTrue(run.Ended(Wait), "the run did not end");
            Assert.IsInstanceOfType(run.Error(), typeof(TikNoSuchItemException));
            Assert.IsFalse(cmd.IsRunning);
        }

        [TestMethod]
        public void FakeCommand_RowsThenDone_Completes()
        {
            var conn = new TikFakeConnection().WithEntities(
                new IpAddress { Address = "192.168.4.1/24", Interface = "ether1" }.WithId("*1"));
            var cmd = conn.CreateCommand("/ip/address/print");
            int rows = 0;

            var run = cmd.ExecuteWithCallbackAsync(_ => Interlocked.Increment(ref rows));

            Assert.IsTrue(run.Ended(Wait), "the run did not end");
            Assert.AreEqual(TaskStatus.RanToCompletion, run.Status, run.Error()?.Message);
            Assert.AreEqual(1, Volatile.Read(ref rows), "every row arrived before the task completed");
        }

        /// <summary>A scripted monitor: rows and no !done, so it runs until it is cancelled.</summary>
        private static TikFakeConnection RunningMonitor()
            => new TikFakeConnection().WithResponse(rows => rows.First() == "/interface/monitor-traffic",
                new ITikSentence[] { new TikFakeReSentence(new System.Collections.Generic.Dictionary<string, string> { { "name", "ether1" } }) });

        [TestMethod]
        public void FakeCommand_ACancelledMonitor_IsCancelled()
        {
            var cmd = RunningMonitor().CreateCommand("/interface/monitor-traffic");
            using var cts = new CancellationTokenSource();
            int rows = 0;
            var run = cmd.ExecuteWithCallbackAsync(_ => Interlocked.Increment(ref rows), cts.Token);

            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref rows) == 1, Wait), "the row arrived");
            Assert.IsTrue(cmd.IsRunning, "a monitor without !done runs until it is cancelled");
            Assert.IsFalse(run.IsCompleted, "nor has its task ended");

            cts.Cancel();
            Assert.IsTrue(run.Ended(Wait), "the cancel ended it");
            Assert.AreEqual(TaskStatus.Canceled, run.Status, "the caller's cancel cancels the task, as on every transport");
            Assert.IsFalse(cmd.IsRunning);
        }

        [TestMethod]
        public void FakeCommand_ATrapWithoutDone_EndsTheRunByItself()
        {
            // The script never sends !done: the trap ends the run, which is stopped for the caller, and the task faults.
            var cmd = new TikFakeConnection().WithResponse(rows => rows.First() == "/interface/monitor-traffic",
                    new ITikSentence[] { new TikFakeTrapSentence("monitor failed") })
                .CreateCommand("/interface/monitor-traffic");

            var run = cmd.ExecuteWithCallbackAsync(_ => { });

            Assert.IsTrue(run.Ended(Wait), "a trap must end the run without a cancel from the caller");
            Assert.AreEqual("monitor failed", run.Error()?.Message);
        }

        [TestMethod]
        public void ATokenCancelledAlready_SendsNothing()
        {
            var conn = RunningMonitor();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var run = conn.CreateCommand("/interface/monitor-traffic").ExecuteWithCallbackAsync(_ => { }, cts.Token);

            Assert.AreEqual(TaskStatus.Canceled, run.Status);
            Assert.AreEqual(0, conn.SentCommands.Count, "a cancelled token sends nothing");
        }

        [TestMethod]
        public void CommandLoadWithCallbackAsync_ATrap_FaultsWithTheClassifiedTrap()
        {
            var cmd = TrapOnPrint().CreateCommand("/ip/address/print");

            var run = cmd.LoadWithCallbackAsync<IpAddress>(_ => { });

            Assert.IsTrue(run.Ended(Wait));
            Assert.IsInstanceOfType(run.Error(), typeof(TikNoSuchItemException));
        }

        [TestMethod]
        public void ConnectionLoadWithCallbackAsync_ATrap_FaultsWithTheClassifiedTrap()
        {
            var run = TrapOnPrint().LoadWithCallbackAsync<IpAddress>(_ => { });

            Assert.IsTrue(run.Ended(Wait));
            Assert.IsInstanceOfType(run.Error(), typeof(TikNoSuchItemException));
        }
    }
}
