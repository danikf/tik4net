#nullable enable
// CliStalledWindowTests.cs — a window's output starts, stops, and no prompt follows.
//
// RouterOS 6.49.21 over MAC-Telnet sends 64 KiB of a command's output, drops the rest with the count lines, and prints
// its prompt only at the next key (Docs/findings-mactelnet.md 9.6). The read types that key instead of waiting the
// receive timeout out.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;

namespace tik4net.unittests.Cli
{
    [TestClass]
    public class CliStalledWindowTests
    {
        private const string Prompt = "[admin@CHR2] > ";
        private const string Rows = ".id=*1;message=one\r\n.id=*2;mess";

        private static readonly string Window = CliEndMarker.InjectWithoutPaging(CliCommandBuilder.BuildPagedWindow("/log",
            CliCommandBuilder.BuildCountedRead("/log print as-value from=$w", false), 0, 100));

        /// <summary>A router that answers a typed line with <c>body</c> and writes its prompt only after a Ctrl-C.</summary>
        private sealed class StallingCarrier : ICliConsoleCarrier, ICliCarrierRead
        {
            private readonly string _body;
            private readonly StringBuilder _text = new StringBuilder();
            private int _reported;

            internal StallingCarrier(string body) => _body = body;

            internal List<string> Sent { get; } = new List<string>();

            public string TransportName => "MAC-Telnet";
            public string TraceChannel => "test";
            public Encoding Encoding => Encoding.UTF8;
            public string Enter => "\r";
            public int SettleMs => 40;
            public int ReceiveTimeoutMs => 6000;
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
            public ICliCarrierRead BeginRead(CliReadKind kind) => this;
            public void End(bool answerSafeModeQuestion) { }
            public void Release() { }

            public Task SendLineAsync(string line, CancellationToken ct) => SendAsync(Encoding.GetBytes(line + Enter), ct);
            public Task SendAsync(byte[] keys, CancellationToken ct)
            {
                string typed = Encoding.GetString(keys);
                Sent.Add(typed);
                _text.Append(typed == "\x03" ? "\r\n\r\r\r\r" + Prompt : typed.TrimEnd('\r') + "\r\n" + _body);
                return Task.CompletedTask;
            }

            public Task<CliCarrierPoll> PollAsync(bool atPrompt, long elapsedMs, CancellationToken ct)
            {
                bool received = _text.Length != _reported;
                _reported = _text.Length;
                return Task.FromResult(new CliCarrierPoll(received, false, endSeen: false));
            }

            public string Text => _text.ToString();

            public Task WaitAsync(CancellationToken ct) => Task.Delay(15);
        }

        private static string Read(StallingCarrier carrier, string command)
            => new CliConsole(carrier).SendCommandAndReadAsync(command, null, CancellationToken.None).GetAwaiter().GetResult();

        [TestMethod]
        [DataRow(Rows)]
        [DataRow(".id=*1;message=;time=1\r\n#n=1/num\r\n#w=1\r\n")]   // counts whole, a value dropped (6.49.21)
        public void AWindowThatStops_IsInterruptedAndRefused(string body)
        {
            var carrier = new StallingCarrier(body);
            var sw = Stopwatch.StartNew();

            var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(() => Read(carrier, Window));

            Assert.IsTrue(sw.ElapsedMilliseconds < carrier.ReceiveTimeoutMs, sw.ElapsedMilliseconds + " ms");
            Assert.AreEqual(body.Replace("\r\n", "\n").TrimEnd(), ex.PartialResponse!.Replace("\r\n", "\n").TrimEnd());
            CollectionAssert.AreEqual(new[] { Window + "\r", "\x03" }, carrier.Sent);
        }

        /// <summary>A window that has printed nothing may be a slow one, and a command that is no window may be a write.</summary>
        [TestMethod]
        [DataRow(true, "")]
        [DataRow(false, "expected 1\r\n")]
        public void ASilenceThatIsNoStall_IsNotInterrupted(bool windowed, string body)
        {
            string command = windowed ? Window : CliEndMarker.WithEndMarker("/log info message=x", "7f3a");
            var carrier = new StallingCarrier(body);

            Assert.ThrowsException<TikConnectionReceiveTimeoutException>(() => Read(carrier, command));
            CollectionAssert.AreEqual(new[] { command + "\r" }, carrier.Sent);
        }

        [TestMethod]
        public void TheSilenceIsCountedFromTheLastData_AndTheKeyGoesOutOnce()
        {
            var settle = new CliPromptSettle(Window, 120);
            string echo = Window + "\r\n";
            string text = echo + Rows;

            Assert.AreEqual(CliPromptSettle.Outcome.Reading, settle.Observe(echo, true, 0, 0));
            Assert.AreEqual(CliPromptSettle.Outcome.Reading, settle.Observe(echo, false, 9000, 0), "no output yet");
            Assert.AreEqual(CliPromptSettle.Outcome.Reading, settle.Observe(text, true, 10000, 0));
            Assert.AreEqual(CliPromptSettle.Outcome.Reading, settle.Observe(text, false, 10000 + CliPromptSettle.StallMs - 1, 0));
            Assert.AreEqual(CliPromptSettle.Outcome.Stalled, settle.Observe(text, false, 10000 + CliPromptSettle.StallMs, 0));
            settle.Interrupted();
            Assert.AreEqual(CliPromptSettle.Outcome.Reading, settle.Observe(text, false, 20000, 0));
        }
    }
}
