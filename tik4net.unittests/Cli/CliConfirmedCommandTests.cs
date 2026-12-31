#nullable enable
// CliConfirmedCommandTests.cs — /system/reboot and /system/shutdown ask "[y/N]" at the console before they act
// (findings-cli §8). The CLI layer answers that question for these two commands, built by the library, and never for a raw
// command. These tests play the router's side through the real console (CliConsole) under a real CLI connection.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;
using tik4net.Objects.TikSystem;

namespace tik4net.unittests.Cli
{
    [TestClass]
    public class CliConfirmedCommandTests
    {
        private const string Prompt = "[admin@CHR] > ";

        /// <summary>What the router does once the question is answered with <c>y</c>.</summary>
        internal enum AfterYes
        {
            /// <summary>The console session ends: the router is going down.</summary>
            Closes,

            /// <summary>A line of text, then the session ends.</summary>
            PrintsAndCloses,

            /// <summary>The router stays up and the prompt comes back.</summary>
            ReturnsToPrompt,
        }

        /// <summary>
        /// A RouterOS console: a typed line is echoed and answered by <see cref="Answer"/>; a key that answers the question
        /// is echoed and acted on as RouterOS does (measured on 6.49.21, 7.21.5 and 7.25.3).
        /// </summary>
        internal sealed class RouterConsole : ICliConsoleCarrier, ICliCarrierRead
        {
            private readonly StringBuilder _screen = new StringBuilder();
            private string _pending = "";
            private bool _endPending;
            private bool _ended;

            internal Func<string, string> Answer = DefaultAnswer;
            internal AfterYes OnYes = AfterYes.Closes;

            /// <summary>Everything written to the console, as text.</summary>
            internal List<string> Written { get; } = new List<string>();

            /// <summary>The single keys written (anything without the Enter).</summary>
            internal IEnumerable<string> Keys => Written.Where(w => !w.EndsWith("\r", StringComparison.Ordinal));

            internal static string DefaultAnswer(string line)
            {
                if (line == "/system reboot")
                    return "\rReboot, yes? [y/N]: ";
                if (line == "/system shutdown")
                    return "\rShutdown, yes? [y/N]: ";
                return Prompt;
            }

            public string TransportName => "Telnet";
            public string TraceChannel => "test";
            public Encoding Encoding => Encoding.UTF8;
            public string Enter => "\r";
            public int SettleMs => 30;
            public int ReceiveTimeoutMs => 600;
            public string? RomonTarget => null;
            public string? RelayedTo => null;
            public bool DiscardsResidue => false;
            public bool HasData => false;
            public string PeekResidue() => "";
            public void DiscardResidue(bool beforeCommand) { }
            public void ThrowIfEnded(string what) { }
            public bool WriteRefusedByClose => false;
            public TikConnectionSessionClosedException NotAcknowledged(string? sentCommand)
                => throw new AssertFailedException("not expected");
            public void End(bool answerSafeModeQuestion) { }
            public void Release() { }

            public Task SendLineAsync(string line, CancellationToken ct) => SendAsync(Encoding.GetBytes(line + Enter), ct);
            public Task SendAsync(byte[] keys, CancellationToken ct)
            {
                string s = Encoding.GetString(keys);
                Written.Add(s);
                if (s.EndsWith("\r", StringComparison.Ordinal))
                {
                    string line = s.TrimEnd('\r');
                    _pending += line + "\r\n" + Answer(line);
                }
                else if (s == "y")
                {
                    switch (OnYes)
                    {
                        case AfterYes.Closes:
                            _pending += "y\r\n";
                            _endPending = true;
                            break;
                        case AfterYes.PrintsAndCloses:
                            _pending += "y\r\nsystem will reboot shortly\r\n";
                            _endPending = true;
                            break;
                        case AfterYes.ReturnsToPrompt:
                            _pending += "y\r\nfailure: not allowed\r\n" + Prompt;
                            break;
                    }
                }
                else if (s == "n")
                {
                    _pending += "n\r\naction cancelled\r\n" + Prompt;
                }
                else
                {
                    _pending += Prompt;   // Ctrl-C and the like
                }
                return Task.CompletedTask;
            }

            public ICliCarrierRead BeginRead(CliReadKind kind)
            {
                _screen.Clear();
                return this;
            }

            public Task<CliCarrierPoll> PollAsync(bool atPrompt, long elapsedMs, CancellationToken ct)
            {
                bool received = _pending.Length > 0;
                _screen.Append(_pending);
                _pending = "";
                if (!received && _endPending)
                    _ended = true;
                return Task.FromResult(new CliCarrierPoll(received, _ended));
            }

            public string Text => _screen.ToString();

            public Task WaitAsync(CancellationToken ct) => Task.Delay(5, ct);
        }

        /// <summary>A CLI connection over a <see cref="CliConsole"/> on <see cref="RouterConsole"/>.</summary>
        private sealed class ConsoleConnection : ScriptedCliConnectionBase
        {
            internal ConsoleConnection(RouterConsole router)
            {
                Router = router;
                CliFieldSeparator = null;
            }

            internal RouterConsole Router { get; }

            internal void OpenOnConsole()
                => OpenTerminal(() => new CliTerminalOpen(new CliConsole(Router), _ => Task.FromResult(0)), retryRefusedLogin: false);

            protected override void OpenInternal(string host, string user, string password) => OpenOnConsole();
            protected override void OpenInternal(string host, int port, string user, string password) => OpenOnConsole();
            protected override Task OpenInternalAsync(string host, string user, string password, CancellationToken cancellationToken = default) { OpenOnConsole(); return Task.FromResult(0); }
            protected override Task OpenInternalAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default) { OpenOnConsole(); return Task.FromResult(0); }
        }

        private static ConsoleConnection Open(RouterConsole router)
        {
            var connection = new ConsoleConnection(router);
            connection.OpenOnConsole();
            return connection;
        }

        // ── The question is answered ──────────────────────────────────────────

        [DataTestMethod]
        [DataRow("/system/reboot")]
        [DataRow("/system/shutdown")]
        [DataRow("system/reboot")]
        public void TheQuestion_IsAnsweredWithY_AndTheSessionEndingIsSuccess(string command)
        {
            var router = new RouterConsole();
            using var connection = Open(router);

            connection.CreateCommand(command).ExecuteNonQuery();

            CollectionAssert.AreEqual(new[] { "y" }, router.Keys.ToArray(),
                "the question must be answered by one key, y, with no Enter after it");
        }

        [TestMethod]
        public void TheQuestion_IsAnsweredWithY_OnTheAsyncPath()
        {
            var router = new RouterConsole();
            using var connection = Open(router);

            connection.CreateCommand("/system/reboot").ExecuteNonQueryAsync().GetAwaiter().GetResult();

            CollectionAssert.AreEqual(new[] { "y" }, router.Keys.ToArray());
        }

        [TestMethod]
        public void AFarewellLineBeforeTheEnd_IsStillSuccess()
        {
            var router = new RouterConsole { OnYes = AfterYes.PrintsAndCloses };
            using var connection = Open(router);

            connection.CreateCommand("/system/reboot").ExecuteNonQuery();

            CollectionAssert.AreEqual(new[] { "y" }, router.Keys.ToArray());
        }

        // ── The mapper's helpers on a CLI transport ───────────────────────────

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void TheRebootHelper_AnswersTheQuestion_AndClosesTheConnection(bool awaited)
        {
            var router = new RouterConsole();
            using var connection = Open(router);

            if (awaited) connection.RebootAsync().GetAwaiter().GetResult();
            else connection.Reboot();

            CollectionAssert.AreEqual(new[] { "y" }, router.Keys.ToArray());
            Assert.IsFalse(connection.IsOpened, "the helper closes the connection once the router took the command");
        }

        [TestMethod]
        public void TheShutdownHelper_AnswersItsQuestion()
        {
            var router = new RouterConsole();
            using var connection = Open(router);

            connection.Shutdown();

            CollectionAssert.AreEqual(new[] { "/system shutdown\r", "y" }, router.Written.ToArray());
            Assert.IsFalse(connection.IsOpened);
        }

        [TestMethod]
        public void ACancelledToken_TypesNothing()
        {
            var router = new RouterConsole();
            using var connection = Open(router);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            Assert.ThrowsException<OperationCanceledException>(
                () => connection.RebootAsync(cancelled.Token).GetAwaiter().GetResult());
            Assert.AreEqual(0, router.Written.Count);
            Assert.IsTrue(connection.IsOpened);
        }

        // ── The router does not go down ───────────────────────────────────────

        [TestMethod]
        public void APromptAfterTheAnswer_MeansTheRouterStayedUp_AndThrows()
        {
            var router = new RouterConsole { OnYes = AfterYes.ReturnsToPrompt };
            using var connection = Open(router);

            var ex = Assert.ThrowsException<TikCommandUnexpectedResponseException>(
                () => connection.CreateCommand("/system/reboot").ExecuteNonQuery());
            StringAssert.Contains(ex.Message, "failure: not allowed");
        }

        [TestMethod]
        public void ARefusalInsteadOfTheQuestion_IsReportedAsTheRefusal_AndNothingIsAnswered()
        {
            var router = new RouterConsole
            {
                Answer = line => line == "/system reboot"
                    ? "bad command name reboot (line 1 column 9)\r\n" + Prompt
                    : RouterConsole.DefaultAnswer(line),
            };
            using var connection = Open(router);

            Assert.ThrowsException<TikNoSuchCommandException>(() => connection.CreateCommand("/system/reboot").ExecuteNonQuery());
            Assert.AreEqual(0, router.Keys.Count(), "no question was asked, so none may be answered");
        }

        // ── Never answered for the caller ─────────────────────────────────────

        [TestMethod]
        public void ARawReboot_IsNeverAnswered()
        {
            var router = new RouterConsole();
            using var connection = Open(router);

            try { connection.CreateRawCommand("/system reboot").ExecuteNonQuery(); }
            catch (TikConnectionException) { /* the question stays open: a raw command is the caller's to answer */ }

            CollectionAssert.DoesNotContain(router.Keys.ToArray(), "y", "a raw command is sent as written, and never answered");
        }

        [TestMethod]
        public void AnotherCommandThatAsks_IsNotAnswered()
        {
            var router = new RouterConsole
            {
                Answer = line => line == "/system reset-configuration"
                    ? "\rDangerous! Reset anyway? [y/N]: "
                    : RouterConsole.DefaultAnswer(line),
            };
            using var connection = Open(router);

            try { connection.CreateCommand("/system/reset-configuration").ExecuteNonQuery(); }
            catch (TikConnectionException) { /* not answered: times out */ }

            CollectionAssert.DoesNotContain(router.Keys.ToArray(), "y", "only the commands on the list are answered");
        }

        // ── The question ends the read only where it is expected ──────────────

        [TestMethod]
        public void TheRebootQuestion_EndsAReadThatExpectsIt()
            => Assert.IsTrue(CliPromptText.EndsWithQuestion("/system reboot\r\n\rReboot, yes? [y/N]: \r\n"));

        [TestMethod]
        public void APrompt_IsNotAQuestion()
            => Assert.IsFalse(CliPromptText.EndsWithQuestion("/system reboot\r\n" + Prompt));

        [TestMethod]
        public void TheConfirmedCommands_AreRebootAndShutdownOnly()
        {
            Assert.AreEqual("y", CliConfirmedCommands.AnswerFor("/system/reboot"));
            Assert.AreEqual("y", CliConfirmedCommands.AnswerFor("/system/shutdown"));
            Assert.IsNull(CliConfirmedCommands.AnswerFor("/system/reset-configuration"));
            Assert.IsNull(CliConfirmedCommands.AnswerFor("/system/reboot/print"));
        }
    }
}
