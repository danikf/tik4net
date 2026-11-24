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
    /// One rule, on every transport, for an <c>ExecuteWithCallback</c> callback that throws: a row callback's exception
    /// stops the command as <c>Cancel()</c> stops it, no further row is delivered, and <c>errorCallback</c> receives one
    /// trap naming it (no <c>onDone</c>); an exception from <c>errorCallback</c> or <c>onDone</c> is caught.
    /// </summary>
    /// <remarks>
    /// What it replaced differed per transport, and two of the three answers were worse than inconsistent. The binary
    /// API swallowed the exception and kept delivering rows. A polled transport ended the monitor and reported the
    /// exception as if the router had refused the command — but a throwing <c>errorCallback</c> or <c>onDone</c>
    /// escaped its background thread and ended the process. A CLI monitor streamed line by line (<c>ping</c>) let the
    /// exception out of the terminal read while the command still ran, leaving its remaining output for the next
    /// command to read as its own.
    /// </remarks>
    [TestClass]
    [DoNotParallelize]   // fake peers answer within a receive timeout
    public class MonitorCallbackExceptionTests
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        /// <summary>Time for a callback to arrive after the command has ended, if one were coming.</summary>
        private const int Settle = 300;

        private sealed class Outcome
        {
            public int Rows;
            public readonly List<string> Errors = new List<string>();
            public int Done;
            public readonly ManualResetEventSlim Ended = new ManualResetEventSlim(false);

            public Action<ITikReSentence> ThrowOnFirstRow => _ =>
            {
                Interlocked.Increment(ref Rows);
                throw new InvalidOperationException("boom");
            };

            public Action<ITikTrapSentence> Error => trap => { lock (Errors) Errors.Add(trap.Message); Ended.Set(); };

            public Action OnDone => () => { Interlocked.Increment(ref Done); Ended.Set(); };

            public void AssertStoppedAndReportedOnce()
            {
                Assert.AreEqual(1, Volatile.Read(ref Rows), "no row is delivered after the row callback has thrown");
                Assert.AreEqual(1, Errors.Count, "the exception is reported once: " + string.Join(" | ", Errors));
                StringAssert.Contains(Errors[0], "row callback threw InvalidOperationException: boom");
                Assert.AreEqual(0, Done, "onDone is not called after an error");
            }
        }

        private static ITikReSentence Row(string id)
            => new TikRecordSentence(new Dictionary<string, string> { [".id"] = id, ["name"] = "ether1" });

        // ── The rule itself ──────────────────────────────────────────────────────

        [TestMethod]
        public void ARowCallbackThatThrows_IsReportedOnce_StopsTheCommand_AndDropsLaterRows()
        {
            var ending = new TikCallbackEnding();
            var o = new Outcome();
            int stops = 0;
            var rows = ending.Rows(o.ThrowOnFirstRow, o.Error, () => stops++);

            rows(Row("*1"));
            rows(Row("*2"));
            ending.Error(new TikTrapSentenceResult("interrupted by the stop"), o.Error);
            ending.Done(o.OnDone);

            Assert.AreEqual(1, stops, "the command is stopped once");
            o.AssertStoppedAndReportedOnce();
        }

        [TestMethod]
        public void AStopThatFails_DoesNotEscapeTheRowCallback()
        {
            var ending = new TikCallbackEnding();
            var o = new Outcome();
            var rows = ending.Rows(o.ThrowOnFirstRow, o.Error, () => throw new TikConnectionNotOpenException("gone"));

            rows(Row("*1"));

            Assert.AreEqual(1, o.Errors.Count);
        }

        [TestMethod]
        public void TheEndingCallbacksMayThrow_WithoutReachingTheTransport()
        {
            var failed = new TikCallbackEnding();
            failed.Error(new TikTrapSentenceResult("no such item"), _ => throw new InvalidOperationException("in errorCallback"));

            var finished = new TikCallbackEnding();
            finished.Done(() => throw new InvalidOperationException("in onDone"));
        }

        [TestMethod]
        public void ARowCallbackThatReturns_LeavesTheRunAsItWas()
        {
            var ending = new TikCallbackEnding();
            int delivered = 0, stops = 0, done = 0;
            var rows = ending.Rows(_ => delivered++, _ => Assert.Fail("no error"), () => stops++);

            rows(Row("*1"));
            rows(Row("*2"));
            ending.Done(() => done++);

            Assert.AreEqual(2, delivered);
            Assert.AreEqual(0, stops);
            Assert.AreEqual(1, done);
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
                cmd.ExecuteWithCallback(o.ThrowOnFirstRow, o.Error, o.OnDone);

                Assert.IsTrue(o.Ended.Wait(Wait), "the throwing callback was not reported");
                Assert.IsTrue(cancelArrived.Wait(Wait), "the router was not asked to stop the command");
                Assert.IsTrue(SpinWait.SpinUntil(() => !cmd.IsRunning, Wait), "the command still runs");
                Thread.Sleep(Settle);
                o.AssertStoppedAndReportedOnce();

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

            public override void Open(string host, string user, string password) { }
            public override void Open(string host, int port, string user, string password) { }
            public override Task OpenAsync(string host, string user, string password, CancellationToken cancellationToken = default) => Task.FromResult(0);
            public override Task OpenAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default) => Task.FromResult(0);
        }

        private static Outcome RunPing(PingRouter router)
        {
            var o = new Outcome();
            var cmd = router.CreateCommandAndParameters("/ping", TikCommandParameterFormat.NameValue,
                "address", "127.0.0.1", "count", "3");
            cmd.ExecuteWithCallback(o.ThrowOnFirstRow, o.Error, o.OnDone);
            Assert.IsTrue(o.Ended.Wait(Wait), "the throwing callback was not reported");
            Assert.IsTrue(SpinWait.SpinUntil(() => !cmd.IsRunning, Wait), "the command still runs");
            Thread.Sleep(Settle);
            return o;
        }

        [TestMethod]
        public void Cli_AStreamedMonitor_IsInterruptedAndReadToItsPrompt_WhenTheRowCallbackThrows()
        {
            using var router = new PingRouter(streaming: true);

            var o = RunPing(router);

            o.AssertStoppedAndReportedOnce();
            Assert.IsTrue(router.ReadEndedAtThePrompt,
                "the exception left the terminal read before the prompt: the rest of the ping is the next command's");
            Assert.IsTrue(router.LinesFed < 1 + PingRows.Length, "the ping was interrupted rather than run to its count");
        }

        [TestMethod]
        public void Cli_AMonitorReadAsValue_EndsAndReportsOnce_WhenTheRowCallbackThrows()
        {
            using var router = new PingRouter(streaming: false);

            RunPing(router).AssertStoppedAndReportedOnce();
        }

        // ── The O/R mapper ───────────────────────────────────────────────────────

        [TestMethod]
        public void TheMappersErrorCallback_ReceivesTheCallersOwnException()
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
            var thrown = new InvalidOperationException("boom");
            var errors = new List<Exception>();
            int items = 0, done = 0;
            using var ended = new ManualResetEventSlim(false);

            var cmd = tik4net.Objects.TikConnectionExtensions.LoadWithCallback<tik4net.Objects.Ip.IpAddress>(fake,
                _ => { Interlocked.Increment(ref items); throw thrown; },
                ex => { lock (errors) errors.Add(ex); ended.Set(); },
                () => { Interlocked.Increment(ref done); ended.Set(); });

            Assert.IsTrue(ended.Wait(Wait), "the throwing callback was not reported");
            Assert.IsTrue(SpinWait.SpinUntil(() => !cmd.IsRunning, Wait), "the load still runs");
            Thread.Sleep(Settle);
            Assert.AreEqual(1, items, "no entity is delivered after the callback has thrown");
            Assert.AreEqual(1, errors.Count, string.Join(" | ", errors.Select(e => e.GetType().Name + ": " + e.Message)));
            Assert.AreSame(thrown, errors[0], "the mapper hands over the caller's exception, not a trap restating it");
            Assert.AreEqual(0, done);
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

            cmd.ExecuteWithCallback(o.ThrowOnFirstRow, o.Error, o.OnDone);

            Assert.IsTrue(o.Ended.Wait(Wait), "the throwing callback was not reported");
            Assert.IsTrue(SpinWait.SpinUntil(() => !cmd.IsRunning, Wait), "the command still runs");
            Thread.Sleep(Settle);
            o.AssertStoppedAndReportedOnce();
        }
    }
}
