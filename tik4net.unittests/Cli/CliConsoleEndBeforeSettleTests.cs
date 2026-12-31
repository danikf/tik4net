#nullable enable
// CliConsoleEndBeforeSettleTests.cs — a close the carrier has seen wins over an uncounted prompt that settles meanwhile.
//
// MAC-Telnet reports the router's PktEnd one look after the look that first sees it, so that an end taken just ahead of
// a counted answer's last DATA does not cut a complete answer (MacTelnetUdpClient.PumpRead). The command loop asks the
// prompt settle before the end. Under load the two looks are further apart than the settle window, and the look that
// would have reported the end found the uncounted prompt settled first: the answer won, where on an idle machine the
// end was reported before the prompt settled. TerminalReadTableTests.X5_ACloseWithAnUncountedPrompt_IsReportedAsClosed
// (MacTelnet) failed that way once in a full unit run. These tests play the looks with the timing fixed.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;

namespace tik4net.unittests.Cli
{
    [TestClass]
    public class CliConsoleEndBeforeSettleTests
    {
        private const string Prompt = "[admin@CHR2] > ";
        private const string Command = ":put [/system identity get name]";
        private const int SettleMs = 40;

        /// <summary>One look of the carrier: the text the router has sent so far, and what the poll says about the end.</summary>
        private sealed class Look
        {
            internal Func<string, string> Text = typed => typed;
            internal bool Received;
            internal bool Ended;
            internal bool EndSeen;
        }

        private sealed class ScriptedCarrier : ICliConsoleCarrier, ICliCarrierRead
        {
            private readonly Queue<Look> _looks;
            private readonly int _waitMs;
            private string _typed = "";
            private string _text = "";
            private Look? _last;

            internal ScriptedCarrier(int waitMs, params Look[] looks)
            {
                _waitMs = waitMs;
                _looks = new Queue<Look>(looks);
            }

            public string TransportName => "MAC-Telnet";
            public string TraceChannel => "test";
            public Encoding Encoding => Encoding.UTF8;
            public string Enter => "\r";
            public int SettleMs => CliConsoleEndBeforeSettleTests.SettleMs;
            public int ReceiveTimeoutMs => 5000;
            public string? RomonTarget => null;
            public string? RelayedTo { get; set; }
            public bool DiscardsResidue => false;
            public bool HasData => false;
            public string PeekResidue() => "";
            public void DiscardResidue(bool beforeCommand) { }
            public void ThrowIfEnded(string what) { }
            public bool WriteRefusedByClose => false;
            public Task SendLineAsync(string line, CancellationToken ct) => SendAsync(Encoding.GetBytes(line + Enter), ct);
            public Task SendAsync(byte[] keys, CancellationToken ct)
            {
                _typed = Encoding.GetString(keys).TrimEnd('\r');
                return Task.CompletedTask;
            }
            public TikConnectionSessionClosedException NotAcknowledged(string? sentCommand)
                => throw new AssertFailedException("not expected");
            public ICliCarrierRead BeginRead(CliReadKind kind) => this;
            public void End(bool answerSafeModeQuestion) { }
            public void Release() { }

            // The last look repeats once the script runs out, as a carrier keeps answering with what it has.
            public Task<CliCarrierPoll> PollAsync(bool atPrompt, long elapsedMs, CancellationToken ct)
            {
                Look look = _looks.Count > 0 ? (_last = _looks.Dequeue()) : new Look
                {
                    Text = _last!.Text, Received = false, Ended = _last.Ended, EndSeen = _last.EndSeen,
                };
                _text = look.Text(_typed);
                return Task.FromResult(new CliCarrierPoll(look.Received, look.Ended, endSeen: look.EndSeen));
            }

            public string Text => _text;

            public Task WaitAsync(CancellationToken ct) => Task.Delay(_waitMs);
        }

        private static Func<string, string> Answer(string body) => typed => typed + "\r\n" + body + Prompt;

        /// <summary>
        /// The end is seen on the look after the prompt and reported on the one after that, and the looks are further apart
        /// than the settle window: the prompt settles on the look that saw the end. The end must win.
        /// </summary>
        [TestMethod]
        public void AnUncountedPrompt_ThatSettlesOnTheLookThatSawTheEnd_IsReportedAsClosed()
        {
            var carrier = new ScriptedCarrier(waitMs: SettleMs * 3,
                new Look { Text = Answer("CHR2\r\n"), Received = true },
                new Look { Text = Answer("CHR2\r\n"), EndSeen = true },
                new Look { Text = Answer("CHR2\r\n"), EndSeen = true, Ended = true });
            var console = new CliConsole(carrier);

            var ex = Assert.ThrowsException<TikConnectionReceiveTimeoutException>(
                () => console.SendCommandAndReadAsync(Command, null, CancellationToken.None).GetAwaiter().GetResult());
            StringAssert.Contains(ex.Message, "closed the connection");
        }

        /// <summary>The same, with the end seen on the look that first carries the prompt.</summary>
        [TestMethod]
        public void AnUncountedPrompt_ArrivingWithTheEnd_IsReportedAsClosed()
        {
            var carrier = new ScriptedCarrier(waitMs: SettleMs * 3,
                new Look { Text = Answer("CHR2\r\n"), Received = true, EndSeen = true },
                new Look { Text = Answer("CHR2\r\n"), EndSeen = true, Ended = true });
            var console = new CliConsole(carrier);

            var ex = Assert.ThrowsException<TikConnectionReceiveTimeoutException>(
                () => console.SendCommandAndReadAsync(Command, null, CancellationToken.None).GetAwaiter().GetResult());
            StringAssert.Contains(ex.Message, "closed the connection");
        }

        /// <summary>
        /// A console relayed over the WinBox relay (RelayedTo set, no /tool romon ssh): the target closing it under a
        /// command — a <c>/quit</c> typed there — is the relay's end, as it is through /tool romon ssh, not a router
        /// closing an ordinary connection.
        /// </summary>
        [TestMethod]
        public void AConsoleRelayedOverWinbox_ThatCloses_IsTheRelaysEnd()
        {
            var carrier = new ScriptedCarrier(waitMs: SettleMs * 3,
                new Look { Text = typed => typed + "\r\ninterrupted\n", Received = true },
                new Look { Text = typed => typed + "\r\ninterrupted\n", EndSeen = true, Ended = true })
            { RelayedTo = "AA:BB:CC:DD:EE:FF" };
            var console = new CliConsole(carrier);

            var ex = Assert.ThrowsException<TikRomonRelayEndedException>(
                () => console.SendCommandAndReadAsync("/quit", null, CancellationToken.None).GetAwaiter().GetResult());
            Assert.IsTrue(ex.CommandMayHaveRun, "/quit was sent, and it is what ended the relay");
            StringAssert.Contains(ex.Message, "AA:BB:CC:DD:EE:FF");
            StringAssert.Contains(ex.Message, "closed its console");
        }

        /// <summary>
        /// Over the WinBox relay the /tool romon ssh text is not the relay's: a target whose output carries a
        /// <c>Welcome back!</c> line of its own is an answer, not the relay ending.
        /// </summary>
        [TestMethod]
        public void AConsoleRelayedOverWinbox_DoesNotReadTheSshRelaysEndText()
        {
            var carrier = new ScriptedCarrier(waitMs: SettleMs * 3,
                new Look { Text = Answer("Welcome back!\r\n"), Received = true })
            { RelayedTo = "AA:BB:CC:DD:EE:FF" };
            var console = new CliConsole(carrier);

            string answer = console.SendCommandAndReadAsync(Command, null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains(answer, "Welcome back!");
        }

        /// <summary>Control: an uncounted prompt that settles with no end in sight is the answer.</summary>
        [TestMethod]
        public void AnUncountedPrompt_WithNoEnd_Settles()
        {
            var carrier = new ScriptedCarrier(waitMs: SettleMs * 3,
                new Look { Text = Answer("CHR2\r\n"), Received = true });
            var console = new CliConsole(carrier);

            string answer = console.SendCommandAndReadAsync(Command, null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains(answer, "CHR2");
        }
    }
}
