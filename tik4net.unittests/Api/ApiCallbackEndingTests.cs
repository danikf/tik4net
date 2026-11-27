// ApiCallbackEndingTests.cs — how ExecuteWithCallbackAsync's task ends on the binary API: completed when the command
// finished (!done) or the caller closed the connection; cancelled when the caller's token stopped it (the interrupted
// trap is not an error); faulted with the classified trap after a router error (!trap, then !done), and with
// TikCommandFatalException after a lost connection (!fatal).

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;

namespace tik4net.unittests.Api
{
    [TestClass]
    [DoNotParallelize]   // a fake peer answers within a receive timeout
    public class ApiCallbackEndingTests
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        private static string ExtractTag(IEnumerable<string> words)
            => words.Single(w => w.StartsWith(TikSpecialProperties.Tag + "=", StringComparison.Ordinal))
                    .Substring((TikSpecialProperties.Tag + "=").Length);

        private static string Tag(string tag) => $"{TikSpecialProperties.Tag}={tag}";

        private sealed class Ending
        {
            public int Rows;
            public Task Run = Task.CompletedTask;
        }

        /// <summary>
        /// Logs in, starts <c>/interface/listen</c>, lets <paramref name="script"/> answer it (it gets the command's tag),
        /// and waits until the run's task has ended. <paramref name="whileRunning"/> runs on the client once the script has
        /// sent its first row, with the token source and the command. When the task ends the command no longer runs.
        /// </summary>
        private static Ending Run(Action<FakeRouterServer, string> script,
            Action<CancellationTokenSource, ITikCommand>? whileRunning = null)
        {
            var e = new Ending();
            using var server = new FakeRouterServer();
            var serverTask = Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence();                       // login
                server.WriteSentence("!done");

                var command = server.ReadSentence();         // /interface/listen
                script(server, ExtractTag(command));

                try
                {
                    server.ReadSentence();                   // /quit, sent by Close()
                    server.WriteSentence("!fatal", "=message=session terminated on request");
                }
                catch (Exception)
                {
                    // the script closed the connection itself
                }
            });

            using (var connection = new ApiConnection(false))
            using (var cts = new CancellationTokenSource())
            {
                connection.Open("127.0.0.1", server.Port, "admin", "secret");
                var cmd = connection.CreateCommand("/interface/listen");
                e.Run = cmd.ExecuteWithCallbackAsync(row => Interlocked.Increment(ref e.Rows), cts.Token);

                if (whileRunning != null)
                {
                    Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref e.Rows) > 0, Wait), "precondition: a row arrived");
                    whileRunning(cts, cmd);
                }

                Assert.IsTrue(e.Run.Ended(Wait), "the run's task never ended");
                Assert.IsFalse(cmd.IsRunning, "the command still runs after its task ended");
            }

            serverTask.Wait(Wait);
            return e;
        }

        [TestMethod]
        public void RowsThenDone_Completes()
        {
            var e = Run((s, t) =>
            {
                s.WriteSentence("!re", Tag(t), "=name=ether1");
                s.WriteSentence("!done", Tag(t));
            });
            Assert.AreEqual(1, e.Rows);
            Assert.AreEqual(TaskStatus.RanToCompletion, e.Run.Status, "a command that finished completes its task");
        }

        [TestMethod]
        public void TrapThenDone_FaultsWithTheClassifiedTrap()
        {
            var e = Run((s, t) =>
            {
                s.WriteSentence("!trap", Tag(t), "=message=no such command prefix");
                s.WriteSentence("!done", Tag(t));
            });
            Assert.IsInstanceOfType(e.Run.Error(), typeof(TikNoSuchCommandException));
            Assert.AreEqual("no such command prefix", e.Run.Error()!.Message);
        }

        [TestMethod]
        public void LostConnection_FaultsWithTheFatal()
        {
            var e = Run((s, t) =>
            {
                s.WriteSentence("!re", Tag(t), "=name=ether1");
                s.WriteSentence("!fatal", "=message=connection lost");
                s.CloseClientConnection();
            });
            Assert.IsInstanceOfType(e.Run.Error(), typeof(TikCommandFatalException), "the lost connection is reported");
            StringAssert.Contains(e.Run.Error()!.Message, "connection lost");
        }

        [TestMethod]
        public void CancelledByTheCaller_IsCancelled()
        {
            var e = Run((s, t) =>
            {
                s.WriteSentence("!re", Tag(t), "=name=ether1");
                var cancel = s.ReadSentence();               // /cancel =tag=<t> .tag=c_<t>
                string cancelTag = ExtractTag(cancel);
                // What a router answers: the cancelled command ends with the interrupted trap and its !done,
                // and the /cancel itself with its own !done.
                s.WriteSentence("!trap", Tag(t), "=category=2", "=message=interrupted");
                s.WriteSentence("!done", Tag(t));
                s.WriteSentence("!done", Tag(cancelTag));
            }, (cts, _) => cts.Cancel());
            Assert.AreEqual(TaskStatus.Canceled, e.Run.Status, "the caller's own cancel is a cancellation, not an error");
        }

        [TestMethod]
        public void ConnectionClosedByTheCaller_Completes()
        {
            // The caller's own Close() stops the command quietly, as on every polled transport
            // (PollingMonitorEngine.Stopping): not an error.
            var e = Run((s, t) => s.WriteSentence("!re", Tag(t), "=name=ether1"), (_, cmd) => cmd.Connection.Close());
            Assert.AreEqual(TaskStatus.RanToCompletion, e.Run.Status, "a run whose connection the caller closed completes");
        }
    }
}
