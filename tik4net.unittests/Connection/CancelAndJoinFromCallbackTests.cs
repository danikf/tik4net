#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;
using tik4net.Connection;
using tik4net.Testing;
using tik4net.unittests.Api;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// A run stopped from its own row callback ("stop after the first N rows"): the callback cancels the caller's token,
    /// returns at once, and the run ends as a cancelled one.
    /// </summary>
    /// <remarks>
    /// The row callback runs on the command's worker. The stop it asks for must neither wait for that worker (a thread
    /// waiting for itself never returns, which once hung the worker for good) nor need anything the call returns (the
    /// first row can arrive before the caller has stored it): the token is the caller's own, created before the call.
    /// The same on the binary API, on the polled transports (here WinBox native) and on <see cref="TikFakeConnection"/>.
    /// </remarks>
    [TestClass]
    [DoNotParallelize]
    public class CancelAndJoinFromCallbackTests
    {
        // ── Binary API ───────────────────────────────────────────────────────────

        private static FakeRouterServer ListenServer(out ManualResetEventSlim cancelArrived)
        {
            var server = new FakeRouterServer();
            var cancel = new ManualResetEventSlim(false);
            cancelArrived = cancel;
            Task.Run(() =>
            {
                try
                {
                    server.AcceptClient();
                    server.ReadSentence(); server.WriteSentence("!done");   // login
                    var listen = server.ReadSentence();
                    string listenTag = listen.First(w => w.StartsWith(".tag=", StringComparison.Ordinal));
                    server.WriteSentence("!re", "=.id=*1", "=name=ether1", listenTag);
                    server.ReadSentence();                                  // /cancel
                    cancel.Set();
                    server.WriteSentence("!trap", "=category=2", "=message=interrupted", listenTag);
                    server.WriteSentence("!done", listenTag);
                    server.WriteSentence("!done");                          // the /cancel's own (echoed tag)
                    server.ReadSentence();                                  // /quit
                    server.WriteSentence("!fatal", "session terminated on request");
                }
                catch { /* the test has its verdict already */ }
            });
            return server;
        }

        /// <summary>Starts the run with a row callback that cancels the token on its first row, and checks how it ended.</summary>
        private static void AssertTheRowCallbackStopsItsOwnRun(ITikCommand cmd, Action? afterEnd = null)
        {
            using var cts = new CancellationTokenSource();
            var returned = new ManualResetEventSlim(false);
            int rows = 0;
            var run = cmd.ExecuteWithCallbackAsync(row =>
            {
                Interlocked.Increment(ref rows);
                cts.Cancel();              // from the worker: asks for the stop and returns
                returned.Set();
            }, cts.Token);

            Assert.IsTrue(returned.Wait(5000), "the cancel called from the row callback never returned");
            Assert.IsTrue(run.Ended(TimeSpan.FromSeconds(6)), "the run never ended after its own callback cancelled it");
            Assert.AreEqual(TaskStatus.Canceled, run.Status, "a run its own callback stopped is cancelled: " + run.Error()?.Message);
            Assert.AreEqual(1, Volatile.Read(ref rows), "no row reaches the callback after the cancel");
            Assert.IsFalse(cmd.IsRunning, "the command still runs after its task ended");
            afterEnd?.Invoke();
        }

        [TestMethod]
        public void Api_TheRowCallbackStopsItsOwnRun()
        {
            using var server = ListenServer(out var cancelArrived);
            using var connection = new ApiConnection(false);
            connection.ReceiveTimeout = TimeSpan.FromSeconds(5);
            connection.Open("127.0.0.1", server.Port, "admin", "");
            AssertTheRowCallbackStopsItsOwnRun(connection.CreateCommand("/interface/listen"),
                () => Assert.IsTrue(cancelArrived.IsSet, "the router was asked to stop"));
        }

        // ── A polled transport (the engine the CLI, REST and WinBox native share) ─

        /// <summary>A transport whose monitor is the shared polling engine, delivering a row on every poll.</summary>
        private sealed class PolledRows : TikCommandConnectionBase, ITikMonitorTransport, IPollingMonitorHost
        {
            public PolledRows() => SetOpened();

            private static TikRecordSentence Row() => new TikRecordSentence(new Dictionary<string, string> { [".id"] = "*1" });

            TikMonitorHandle ITikMonitorTransport.RunMonitorAsync(TikCommandDescriptor descriptor,
                Action<TikRecordSentence> onRow, Action<TikTrapSentenceResult> onError, Action onDone)
                => PollingMonitorEngine.StartWorker("test-polled", handle => PollingMonitorEngine.Run(this, handle, onError, onDone, () =>
                {
                    while (!handle.CancelRequested)
                    {
                        onRow(Row());
                        Thread.Sleep(20);
                    }
                }));

            bool IPollingMonitorHost.ClosedByCaller => ClosedByCaller;
            IList<TikRecordSentence> IPollingMonitorHost.PollSnapshot(TikCommandDescriptor printDescriptor) => new List<TikRecordSentence> { Row() };
            TikTrapSentenceResult IPollingMonitorHost.ToTrap(Exception ex) => TikTrapSentenceResult.FromException(ex);

            protected override IList<TikRecordSentence> RunPrint(TikCommandDescriptor descriptor) => new List<TikRecordSentence>();
            protected override string RunAdd(TikCommandDescriptor descriptor) => "*1";
            protected override void RunNonQuery(TikCommandDescriptor descriptor) { }
            protected override void OpenInternal(string host, int port, string user, string password) => SetOpened();
            protected override Task OpenInternalAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default)
            {
                SetOpened();
                return Task.CompletedTask;
            }
            protected override void CloseInternal() => SetClosed();
        }

        [TestMethod]
        public void Polled_TheRowCallbackStopsItsOwnRun()
        {
            AssertTheRowCallbackStopsItsOwnRun(new PolledRows().CreateCommand("/interface/monitor-traffic"));
        }

        // ── TikFakeConnection ─────────────────────────────────────────────────

        [TestMethod]
        public void Fake_TheRowCallbackStopsItsOwnRun()
        {
            AssertTheRowCallbackStopsItsOwnRun(new TikFakeConnection()
                .WithResponse(_ => true, new ITikSentence[]
                {
                    new TikFakeReSentence(new Dictionary<string, string> { ["a"] = "1" }),
                    new TikFakeReSentence(new Dictionary<string, string> { ["a"] = "2" }),
                })
                .CreateCommand("/interface/listen"));
        }
    }
}
