#nullable enable
// CliPingWithoutCountTests.cs — a ping monitor given no count runs until it is cancelled, as on the binary API and
// WinBox native, instead of ending after its first echo.
//
// RouterOS 7 runs a countless /ping until it is stopped; the bare interactive form prints a row per echo, a summary
// after every twentieth and the header again (live, 2026-12-12). The CLI monitor used to append the snapshot bound
// count=1 to every self-terminating verb, so LoadWithCallbackAsync<ToolPing> without a count delivered one row and
// completed (5.1 todo, 2026-12-12 Telnet wire trace: "/ping address=127.0.0.1 count=1").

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
    public class CliPingWithoutCountTests
    {
        private const string PingHeader =
            "  SEQ HOST                                     SIZE TTL TIME       STATUS      ";

        private static string PingRow(int seq)
            => seq.ToString().PadLeft(5) + " 127.0.0.1                                  56  64 107us     ";

        private static TikCommandDescriptor Ping(params (string Name, string Value)[] parameters)
            => new TikCommandDescriptor("/ping", parameters
                .Select(p => (ITikCommandParameter)new TikCommandParameter(p.Name, p.Value, TikCommandParameterFormat.NameValue))
                .ToList());

        [TestMethod]
        public void APingWithoutACount_IsSentUnbounded_AndStreamsUntilCancelled()
        {
            var host = new StreamingHost(rowsBeforeCancel: 25);
            var rows = new List<TikRecordSentence>();
            var done = new ManualResetEventSlim();
            var handle = new CliMonitorDriver(host).Start(Ping(("address", "127.0.0.1")), "ping",
                rows.Add, e => Assert.Fail("no error expected: " + e.Message), done.Set);
            host.Handle = handle;

            Assert.IsTrue(done.Wait(5000), "the run ends once it is cancelled");
            Assert.AreEqual("/ping address=127.0.0.1", host.Sent, "no count=1 bound on a countless ping");
            Assert.AreEqual(25, rows.Count, "every echo until the cancel, across the summary and the repeated header");
        }

        [TestMethod]
        public void APingWithACount_KeepsTheCallersCount()
        {
            var host = new StreamingHost(rowsBeforeCancel: -1, rowsThenEnd: 3);
            var done = new ManualResetEventSlim();
            new CliMonitorDriver(host).Start(Ping(("address", "127.0.0.1"), ("count", "3")), "ping",
                _ => { }, e => Assert.Fail(e.Message), done.Set);

            Assert.IsTrue(done.Wait(5000));
            Assert.AreEqual("/ping address=127.0.0.1 count=3", host.Sent);
        }

        [TestMethod]
        public void ATracerouteWithoutACount_KeepsItsBound()
        {
            // Without a count traceroute also runs until stopped, but its interactive form repaints the whole hop
            // table every round rather than appending rows, which the table parser cannot follow; it stays bounded.
            var host = new StreamingHost(rowsBeforeCancel: -1, rowsThenEnd: 0);
            var done = new ManualResetEventSlim();
            new CliMonitorDriver(host).Start(new TikCommandDescriptor("/tool/traceroute",
                    new List<ITikCommandParameter> { new TikCommandParameter("address", "127.0.0.1", TikCommandParameterFormat.NameValue) }),
                "traceroute", _ => { }, _ => { }, done.Set);

            Assert.IsTrue(done.Wait(5000));
            Assert.AreEqual("/tool traceroute address=127.0.0.1 count=1", host.Sent);
        }

        /// <summary>
        /// A CLI host with a streaming terminal that prints a ping table — a summary after every twentieth row and the
        /// header again, as RouterOS does — and either cancels the run after <c>rowsBeforeCancel</c> rows (a countless
        /// ping never ends by itself) or ends after <c>rowsThenEnd</c>.
        /// </summary>
        private sealed class StreamingHost : ICliCommandHost
        {
            private readonly int _rowsBeforeCancel;
            private readonly int _rowsThenEnd;

            public StreamingHost(int rowsBeforeCancel, int rowsThenEnd = 0)
            {
                _rowsBeforeCancel = rowsBeforeCancel;
                _rowsThenEnd = rowsThenEnd;
            }

            public string? Sent { get; private set; }
            public TikMonitorHandle? Handle { get; set; }

            public bool SupportsStreamingRead => true;

            public string ExecuteStreaming(string cliText, Action<string> onLine, CancellationToken interrupt)
            {
                Sent = cliText;
                onLine(cliText);
                onLine(PingHeader);
                int rows = _rowsBeforeCancel >= 0 ? _rowsBeforeCancel : _rowsThenEnd;
                for (int seq = 0; seq < rows; seq++)
                {
                    onLine(PingRow(seq));
                    if (seq % 20 == 19)
                    {
                        onLine("    sent=" + (seq + 1) + " received=" + (seq + 1) + " packet-loss=0% min-rtt=140us avg-rtt=181us ");
                        onLine("   max-rtt=226us ");
                        onLine(PingHeader);
                    }
                }
                if (_rowsBeforeCancel >= 0)
                {
                    // The router would go on; the caller's cancel is what ends the read.
                    SpinWait.SpinUntil(() => Handle != null, 5000);
                    Handle!.Cancel();
                    interrupt.WaitHandle.WaitOne(5000);
                }
                return cliText + "\n" + PingHeader + "\n";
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
