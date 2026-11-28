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
using tik4net.unittests.Cli;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// One rule, on every transport, for an <c>ExecuteWithCallbackAsync</c> row callback that throws: the exception stops
    /// the command as a cancel does, no further row is delivered, and the run's task faults with that exception itself.
    /// </summary>
    /// <remarks>
    /// What it replaced once differed per transport. The binary API swallowed the exception and kept delivering rows. A
    /// polled transport ended the monitor and reported the exception as if the router had refused the command. A CLI
    /// monitor streamed line by line (<c>ping</c>) let the exception out of the terminal read while the command still
    /// ran, leaving its remaining output for the next command to read as its own.
    /// </remarks>
    [TestClass]
    [DoNotParallelize]   // fake peers answer within a receive timeout
    public class MonitorCallbackExceptionTests
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        private static readonly InvalidOperationException Boom = new InvalidOperationException("boom");

        private sealed class Outcome
        {
            public int Rows;

            public Action<ITikReSentence> ThrowOnFirstRow => _ =>
            {
                Interlocked.Increment(ref Rows);
                throw Boom;
            };

            public void AssertStoppedAndReportedOnce(Task run)
            {
                Assert.IsTrue(run.Ended(Wait), "the throwing callback did not end the run");
                Assert.AreEqual(1, Volatile.Read(ref Rows), "no row is delivered after the row callback has thrown");
                Assert.AreSame(Boom, run.Error(), "the run faults with the callback's own exception: " + run.Status);
            }
        }

        private static ITikReSentence Row(string id)
            => new TikRecordSentence(new Dictionary<string, string> { [".id"] = id, ["name"] = "ether1" });

        private static TikCallbackRun NewRun() => new TikCallbackRun(new TikFakeConnection().CreateCommand("/x"), CancellationToken.None);

        // ── The rule itself (TikCallbackRun) ─────────────────────────────────────

        [TestMethod]
        public void ARowCallbackThatThrows_StopsTheRunOnce_DropsLaterRows_AndFaultsWithIt()
        {
            var run = NewRun();
            var o = new Outcome();
            int stops = 0;
            var rows = run.Rows(o.ThrowOnFirstRow);
            run.Started(() => Interlocked.Increment(ref stops));

            rows(Row("*1"));
            rows(Row("*2"));
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref stops) == 1, Wait), "the run was not stopped");
            Assert.IsFalse(run.Task.IsCompleted, "the task waits until the transport says the run has ended");
            run.Error(new TikTrapSentenceResult("a later error"));
            run.Ended();

            o.AssertStoppedAndReportedOnce(run.Task);
            Assert.AreEqual(1, Volatile.Read(ref stops), "the run is stopped once");
        }

        [TestMethod]
        public void AStopAskedForBeforeTheRunStarted_IsSentWhenItHasStarted()
        {
            // The first row can arrive, and its callback throw, before the command has handed over how to stop it.
            var run = NewRun();
            run.Rows(new Outcome().ThrowOnFirstRow)(Row("*1"));
            int stops = 0;
            run.Started(() => Interlocked.Increment(ref stops));
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref stops) == 1, Wait));
        }

        [TestMethod]
        public void AStopThatFails_FaultsTheRunInsteadOfEscaping()
        {
            var run = NewRun();
            run.Started(() => throw new TikConnectionNotOpenException("gone"));

            run.Rows(new Outcome().ThrowOnFirstRow)(Row("*1"));

            Assert.IsTrue(run.Task.Ended(Wait), "a stop that cannot be sent ends the task");
            Assert.IsTrue(run.Task.IsFaulted);
        }

        [TestMethod]
        public void ATrapBuiltFromAnException_FaultsWithThatException_AndAPlainOneIsClassified()
        {
            var fromIo = NewRun();
            fromIo.Error(TikTrapSentenceResult.FromException(new System.IO.IOException("connection lost")));
            fromIo.Ended();
            Assert.IsInstanceOfType(fromIo.Task.Error(), typeof(TikCommandFatalException), "a lost connection is the fatal");
            Assert.IsInstanceOfType(fromIo.Task.Error()!.InnerException, typeof(System.IO.IOException));

            var routers = NewRun();
            routers.Error(new TikTrapSentenceResult("no such item"));
            routers.Ended();
            Assert.IsInstanceOfType(routers.Task.Error(), typeof(TikNoSuchItemException));
        }

        [TestMethod]
        public void ARowCallbackThatReturns_LeavesTheRunAsItWas()
        {
            var run = NewRun();
            int delivered = 0, stops = 0;
            var rows = run.Rows(_ => delivered++);
            run.Started(() => stops++);

            rows(Row("*1"));
            rows(Row("*2"));
            run.Ended();

            Assert.AreEqual(2, delivered);
            Assert.AreEqual(0, stops);
            Assert.AreEqual(TaskStatus.RanToCompletion, run.Task.Status);
        }

        // ── Binary API ───────────────────────────────────────────────────────────

        private static string ExtractTag(IEnumerable<string> words)
            => words.Single(w => w.StartsWith(TikSpecialProperties.Tag + "=", StringComparison.Ordinal))
                    .Substring((TikSpecialProperties.Tag + "=").Length);

        private static string Tag(string tag) => $"{TikSpecialProperties.Tag}={tag}";

        [TestMethod]
        public void Api_ARowCallbackThatThrows_CancelsTheCommandOnTheRouter_AndTheConnectionStaysUsable()
        {
            var o = new Outcome();
            var cancelArrived = new ManualResetEventSlim(false);
            using var server = new FakeRouterServer();
            var serverTask = Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence(); server.WriteSentence("!done");    // login

                string t = ExtractTag(server.ReadSentence());              // /interface/listen
                server.WriteSentence("!re", Tag(t), "=.id=*1", "=name=ether1");
                server.WriteSentence("!re", Tag(t), "=.id=*2", "=name=ether2");

                var cancel = server.ReadSentence();                        // /cancel =tag=<t> .tag=c_<t>
                CollectionAssert.Contains(cancel, "=tag=" + t);
                cancelArrived.Set();
                server.WriteSentence("!trap", Tag(t), "=category=2", "=message=interrupted");
                server.WriteSentence("!done", Tag(t));
                server.WriteSentence("!done", Tag(ExtractTag(cancel)));

                string next = ExtractTag(server.ReadSentence());           // the command after it
                server.WriteSentence("!re", Tag(next), "=name=lab");
                server.WriteSentence("!done", Tag(next));

                try
                {
                    server.ReadSentence();                                 // /quit
                    server.WriteSentence("!fatal", "=message=session terminated on request");
                }
                catch (Exception) { /* the client has gone */ }
            });

            using (var connection = new ApiConnection(false))
            {
                connection.ReceiveTimeout = TimeSpan.FromSeconds(5);
                connection.Open("127.0.0.1", server.Port, "admin", "");
                var cmd = connection.CreateCommand("/interface/listen");
                var run = cmd.ExecuteWithCallbackAsync(o.ThrowOnFirstRow);

                o.AssertStoppedAndReportedOnce(run);
                Assert.IsTrue(cancelArrived.Wait(Wait), "the router was not asked to stop the command");
                Assert.IsFalse(cmd.IsRunning, "the command still runs after its task ended");

                Assert.AreEqual("lab", connection.CreateCommand("/system/identity/print").ExecuteScalar("name"),
                    "the connection answers the next command");
            }

            Assert.IsTrue(serverTask.Wait(Wait));
            serverTask.GetAwaiter().GetResult();   // the server's own assertions
        }

        // ── CLI: a monitor streamed line by line, and one read as-value ──────────

        private const string PingHeader =
            "  SEQ HOST                                     SIZE TTL TIME       STATUS      ";
        private static readonly string[] PingRows =
        {
            "    0 127.0.0.1                                  56  64 107us     ",
            "    1 127.0.0.1                                  56  64 110us     ",
            "    2 127.0.0.1                                  56  64 112us     ",
        };

        /// <summary>A CLI connection whose console answers a ping as the router does, streamed or as-value.</summary>
        private sealed class PingRouter : ScriptedCliConnectionBase
        {
            private ScriptedCliTerminal _terminal = null!;
            internal int LinesFed;
            internal bool ReadEndedAtThePrompt;
            internal readonly List<string> Sent = new List<string>();

            internal PingRouter(bool streaming)
            {
                CliFieldSeparator = null;
                _terminal = new ScriptedCliTerminal(
                    (line, ct) =>
                    {
                        lock (Sent) Sent.Add(line);
                        return Task.FromResult(".id=*1;seq=0;.id=*2;seq=1");
                    },
                    (raw, ct) => Task.FromResult(string.Empty), () => { },
                    streaming: streaming ? (cliText, onLine, ct) => Stream(cliText, onLine) : null);
                OpenScripted(_terminal);
            }

            // The read a terminal does: every line goes to onLine until the prompt, which comes early once Ctrl-C is
            // asked for. An exception out of onLine leaves the read where it is, short of the prompt.
            private Task<string> Stream(string cliText, Action<string> onLine)
            {
                lock (Sent) Sent.Add(cliText);
                int interruptsBefore = _terminal.InterruptRequests;
                foreach (string line in new[] { PingHeader }.Concat(PingRows))
                {
                    if (_terminal.InterruptRequests > interruptsBefore)
                        break;
                    LinesFed++;
                    onLine(line);
                }
                ReadEndedAtThePrompt = true;
                return Task.FromResult(PingHeader + "\n" + string.Join("\n", PingRows) + "\n");
            }

            protected override void OpenInternal(string host, string user, string password) { }
            protected override void OpenInternal(string host, int port, string user, string password) { }
            protected override Task OpenInternalAsync(string host, string user, string password, CancellationToken cancellationToken = default) => Task.FromResult(0);
            protected override Task OpenInternalAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default) => Task.FromResult(0);
        }

        private static void RunPing(PingRouter router)
        {
            var o = new Outcome();
            var cmd = router.CreateCommandAndParameters("/ping", TikCommandParameterFormat.NameValue,
                "address", "127.0.0.1", "count", "3");
            var run = cmd.ExecuteWithCallbackAsync(o.ThrowOnFirstRow);
            o.AssertStoppedAndReportedOnce(run);
            Assert.IsFalse(cmd.IsRunning, "the command still runs after its task ended");
        }

        [TestMethod]
        public void Cli_AStreamedMonitor_IsInterruptedAndReadToItsPrompt_WhenTheRowCallbackThrows()
        {
            using var router = new PingRouter(streaming: true);

            RunPing(router);

            Assert.IsTrue(router.ReadEndedAtThePrompt,
                "the exception left the terminal read before the prompt: the rest of the ping is the next command's");
            Assert.IsTrue(router.LinesFed < 1 + PingRows.Length, "the ping was interrupted rather than run to its count");
        }

        [TestMethod]
        public void Cli_AMonitorReadAsValue_EndsAndReportsOnce_WhenTheRowCallbackThrows()
        {
            using var router = new PingRouter(streaming: false);

            RunPing(router);
        }

        // ── The O/R mapper ───────────────────────────────────────────────────────

        [TestMethod]
        public void TheMappersLoad_FaultsWithTheCallersOwnException()
        {
            var fake = new TikFakeConnection().WithResponse(
                rows => rows.FirstOrDefault() == "/ip/address/print",
                new ITikSentence[]
                {
                    new TikFakeReSentence(new Dictionary<string, string>
                        { [".id"] = "*1", ["address"] = "192.0.2.1/24", ["interface"] = "ether1" }),
                    new TikFakeReSentence(new Dictionary<string, string>
                        { [".id"] = "*2", ["address"] = "192.0.2.2/24", ["interface"] = "ether1" }),
                    new TikFakeDoneSentence(),
                });
            fake.Open("fake", "admin", "");
            int items = 0;

            var run = tik4net.Objects.TikConnectionExtensions.LoadWithCallbackAsync<tik4net.Objects.Ip.IpAddress>(fake,
                _ => { Interlocked.Increment(ref items); throw Boom; });

            Assert.IsTrue(run.Ended(Wait), "the throwing callback did not end the load");
            Assert.AreEqual(1, items, "no entity is delivered after the callback has thrown");
            Assert.AreSame(Boom, run.Error(), "the mapper hands over the caller's exception, not a trap restating it");
        }

        // ── tik4net.testing ──────────────────────────────────────────────────────

        [TestMethod]
        public void TheFakeConnection_FollowsTheSameRule()
        {
            var fake = new TikFakeConnection().WithResponse(
                rows => rows.FirstOrDefault() == "/interface/listen",
                new ITikSentence[]
                {
                    new TikFakeReSentence(new Dictionary<string, string> { [".id"] = "*1" }),
                    new TikFakeReSentence(new Dictionary<string, string> { [".id"] = "*2" }),
                });
            fake.Open("fake", "admin", "");
            var o = new Outcome();
            var cmd = fake.CreateCommand("/interface/listen");

            var run = cmd.ExecuteWithCallbackAsync(o.ThrowOnFirstRow);

            o.AssertStoppedAndReportedOnce(run);
            Assert.IsFalse(cmd.IsRunning, "the command still runs after its task ended");
        }
    }
}
