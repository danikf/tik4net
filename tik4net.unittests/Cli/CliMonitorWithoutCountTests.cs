#nullable enable
// CliMonitorWithoutCountTests.cs — a ping or traceroute monitor given no count runs until it is cancelled, as on the
// binary API, instead of ending after its first echo or round.
//
// RouterOS 7 runs a countless /ping and /tool/traceroute until they are stopped (live, 2026-12-12). The bare interactive
// ping prints a row per echo, a summary after every twentieth and the header again; the bare traceroute prints a whole
// frame per round — a 'Columns:' line, the header, every hop with its running counters, '-- [Q quit|D dump|C-z pause]' —
// as the binary API sends every hop again each round (.section=N). The CLI monitor used to append count=1 to both, so a
// LoadWithCallbackAsync without a count delivered one echo or one round and completed.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;
using tik4net.Connection;

namespace tik4net.unittests.Cli
{
    [TestClass]
    public class CliMonitorWithoutCountTests
    {
        private const string PingHeader =
            "  SEQ HOST                                     SIZE TTL TIME       STATUS      ";

        private static string PingRow(int seq)
            => seq.ToString().PadLeft(5) + " 127.0.0.1                                  56  64 107us     ";

        // Every echo of a countless ping, with the summary (wrapped, as at the terminal's width) and the header the router
        // repeats after every twentieth.
        private static IEnumerable<string> PingTable(int rows)
        {
            yield return PingHeader;
            for (int seq = 0; seq < rows; seq++)
            {
                yield return PingRow(seq);
                if (seq % 20 == 19)
                {
                    yield return "    sent=" + (seq + 1) + " received=" + (seq + 1) + " packet-loss=0% min-rtt=140us avg-rtt=181us ";
                    yield return "   max-rtt=226us ";
                    yield return PingHeader;
                }
            }
        }

        // Rounds of a countless traceroute through three hops, as the terminal shows them (7.25, Telnet).
        private static IEnumerable<string> TracerouteFrames(int rounds)
        {
            string[] hops = { "192.168.4.1   ", "10.43.109.113 ", "10.43.85.41   " };
            for (int round = 1; round <= rounds; round++)
            {
                yield return "Columns: ADDRESS, LOSS, SENT, LAST, AVG, BEST, WORST, STD-DEV";
                yield return "#  ADDRESS        LOSS  SENT  LAST   AVG  BEST  WORST  STD-DEV";
                for (int hop = 0; hop < hops.Length; hop++)
                    yield return hop + "  " + hops[hop] + " 0%    " + round.ToString().PadLeft(4) + "  1.7ms  1.7  1.7   1.7          0";
                yield return "-- [Q quit|D dump|C-z pause]";
            }
        }

        private static TikCommandDescriptor Command(string path, params (string Name, string Value)[] parameters)
            => new TikCommandDescriptor(path, parameters
                .Select(p => (ITikCommandParameter)new TikCommandParameter(p.Name, p.Value, TikCommandParameterFormat.NameValue))
                .ToList());

        [TestMethod]
        public void APingWithoutACount_IsSentUnbounded_AndStreamsUntilCancelled()
        {
            var host = new StreamingHost(PingTable(25), endsByItself: false);
            var rows = new List<TikRecordSentence>();
            var done = new ManualResetEventSlim();
            host.Handle = new CliMonitorDriver(host).Start(Command("/ping", ("address", "127.0.0.1")), "ping",
                rows.Add, e => Assert.Fail("no error expected: " + e.Message), done.Set);

            Assert.IsTrue(done.Wait(5000), "the run ends once it is cancelled");
            Assert.AreEqual("/ping address=127.0.0.1", host.Sent, "no count=1 bound on a countless ping");
            Assert.AreEqual(25, rows.Count, "every echo until the cancel, across the summary and the repeated header");
        }

        [TestMethod]
        public void APingWithACount_KeepsTheCallersCount()
        {
            var host = new StreamingHost(PingTable(3), endsByItself: true);
            var done = new ManualResetEventSlim();
            new CliMonitorDriver(host).Start(Command("/ping", ("address", "127.0.0.1"), ("count", "3")), "ping",
                _ => { }, e => Assert.Fail(e.Message), done.Set);

            Assert.IsTrue(done.Wait(5000));
            Assert.AreEqual("/ping address=127.0.0.1 count=3", host.Sent);
        }

        [TestMethod]
        public void ATracerouteWithoutACount_IsSentUnbounded_AndStreamsEveryRoundUntilCancelled()
        {
            var host = new StreamingHost(TracerouteFrames(4), endsByItself: false);
            var rows = new List<TikRecordSentence>();
            var done = new ManualResetEventSlim();
            host.Handle = new CliMonitorDriver(host).Start(Command("/tool/traceroute", ("address", "8.8.8.8")), "traceroute",
                rows.Add, e => Assert.Fail("no error expected: " + e.Message), done.Set);

            Assert.IsTrue(done.Wait(5000), "the run ends once it is cancelled");
            Assert.AreEqual("/tool traceroute address=8.8.8.8", host.Sent, "no count=1 bound on a countless traceroute");
            // Every hop again each round, with its running counters, as the binary API sends them.
            Assert.AreEqual(12, rows.Count, "three hops in each of four rounds");
            CollectionAssert.AreEqual(new[] { "1", "1", "1", "2", "2", "2", "3", "3", "3", "4", "4", "4" },
                rows.Select(r => r.GetResponseField("sent")).ToArray());
            Assert.AreEqual("10.43.109.113", rows[4].GetResponseField("address"));
        }

        /// <summary>
        /// A CLI host with a streaming terminal that prints <c>lines</c> after the command's echo, then either ends (a
        /// command with a count) or waits for the caller's cancel, which is what ends a command without one.
        /// </summary>
        private sealed class StreamingHost : ICliCommandHost
        {
            private readonly List<string> _lines;
            private readonly bool _endsByItself;

            public StreamingHost(IEnumerable<string> lines, bool endsByItself)
            {
                _lines = lines.ToList();
                _endsByItself = endsByItself;
            }

            public string? Sent { get; private set; }
            public TikMonitorHandle? Handle { get; set; }

            public bool SupportsStreamingRead => true;

            public string ExecuteStreaming(string cliText, Action<string> onLine, CancellationToken interrupt)
            {
                Sent = cliText;
                onLine(cliText);
                foreach (var line in _lines)
                    onLine(line);
                if (!_endsByItself)
                {
                    // The router would go on; the caller's cancel is what ends the read.
                    SpinWait.SpinUntil(() => Handle != null, 5000);
                    Handle!.Cancel();
                    interrupt.WaitHandle.WaitOne(5000);
                }
                return cliText + "\n" + string.Join("\n", _lines) + "\n";
            }

            public bool ClosedByCaller => false;
            public TikTrapSentenceResult ToTrap(Exception ex) => TikTrapSentenceResult.FromException(ex);
            public IList<TikRecordSentence> PollSnapshot(TikCommandDescriptor printDescriptor) => throw new NotSupportedException();
            public string? CatalogCachePath => null;
            public string? CliFieldSeparator => null;
            public string Execute(string cliText) => throw new NotSupportedException("the as-value one-shot: " + cliText);
            public Task<string> ExecuteAsync(string cliText, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> ExecuteReadAsync(string cliText, CancellationToken ct) => throw new NotSupportedException();
            public TikMenuSchema DescribeMenuLive(string path) => throw new NotSupportedException();
            public TikMenuSchemaCache MenuSchemas => throw new NotSupportedException();
            public ICliTerminal? Terminal => null;
            public void EnsureOpened() { }
            public string TransportName => "Fake CLI";
            public System.Text.Encoding Encoding => System.Text.Encoding.ASCII;
            public SemaphoreSlim CommandLock { get; } = new SemaphoreSlim(1, 1);
            public void FireWriteRow(string row) { }
            public void FireReadRow(string row) { }
            public Task<string> SendRawAndReadAsync(byte[] raw, CancellationToken ct) => throw new NotSupportedException();
            public CliRouterKnowledge Knowledge => throw new NotSupportedException();
            public ITikCommand CommandFor(TikCommandDescriptor descriptor) => throw new NotSupportedException();
            public int CliReadPageSize => 0;
        }
    }
}
