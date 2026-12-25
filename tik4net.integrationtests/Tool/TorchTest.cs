using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.Tool;

namespace tik4net.integrationtests
{
    [TestClass]
    [SafeInParallelLegs]
    public class TorchTest : TestBase
    {
        [TestMethod]
        public void TorchWillNotFail()
        {
            EnsureCapability(TikConnectionCapability.Listen, "Torch");
            int rowCount = 0, firstRows = 0, secondRows = 0;
            Connection.OnWriteRow += (sender, args) => { System.Diagnostics.Debug.WriteLine(args.Word); };
            Connection.OnReadRow += (sender, args) => { System.Diagnostics.Debug.WriteLine(args.Word); };

            var cmd1 = CallbackRun.Start(ct => Connection.LoadWithCallbackAsync<ToolTorch>(t => { Interlocked.Increment(ref rowCount); Interlocked.Increment(ref firstRows); System.Diagnostics.Debug.WriteLine("ether1a: " + t); },
                ct, Connection.CreateParameter("interface", TestConstants.Interface)));
            var cmd2 = CallbackRun.Start(ct => Connection.LoadWithCallbackAsync<ToolTorch>(t => { Interlocked.Increment(ref rowCount); Interlocked.Increment(ref secondRows); System.Diagnostics.Debug.WriteLine("ether1b: " + t); },
                ct, Connection.CreateParameter("interface", TestConstants.Interface)));
            // CLI transports drive torch via freeze-frame-interval, where each poll blocks for several real
            // seconds (see CliConnectionBase.TorchFreezeFrameSeconds) — much slower than the binary API's
            // near-instant streaming poll, and the two concurrent commands may serialize on one channel.
            // Give both time to complete at least one full cycle before cancelling either.
            // The budgets are the fixed sleeps this used to take; the waits end as soon as the rows are there.
            var settle = TimeSpan.FromMilliseconds(Connection.Supports(TikConnectionCapability.Streaming) ? 1500 : 9000);
            WaitUntil(() => Volatile.Read(ref firstRows) > 0 && Volatile.Read(ref secondRows) > 0, settle);
            cmd2.Stop();
            int before = Volatile.Read(ref firstRows);
            WaitUntil(() => Volatile.Read(ref firstRows) > before, settle);   // the first torch outlives the second
            cmd1.Stop();

            Assert.IsNull(cmd1.Error ?? cmd2.Error, (cmd1.Error ?? cmd2.Error)?.ToString());
            Assert.IsTrue(rowCount > 0, "Expected at least one torch row, got " + rowCount);
        }

        /// <summary>
        /// A torch narrowed to tcp and one port reports the connections this test opens to that port, and no other flow.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void TheOptionsFilterTheFlows()
        {
            EnsureCapability(TikConnectionCapability.Listen, "torch");
            const int port = 8728;
            using (ConnectingTo(LabConfig.Get("host"), port))
            {
                var options = ToolTorchOptions.PerFlow(TestConstants.Interface);
                options.IpProtocol = "tcp";
                options.Port = port;
                var flows = Flows(Connection.Torch(options, TimeSpan.FromSeconds(8)));

                Assert.IsTrue(flows.Count > 0, "no tcp flow on port " + port);
                Assert.IsTrue(flows.All(f => f.IpProtocol.Value == "tcp" && (f.SrcPort.Value?.Number == port || f.DstPort.Value?.Number == port)),
                    "a flow outside the filter: " + string.Join("; ", flows));
            }
        }

        /// <summary>
        /// Every flow with its addresses, ports and protocol, on RouterOS 6 too, which reports only totals for the interface
        /// alone; and the monitor ends by its token.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void AMonitorPerFlowReportsAddressesAndPorts_UntilItIsStopped()
        {
            EnsureCapability(TikConnectionCapability.Listen, "torch");
            var options = ToolTorchOptions.PerFlow(TestConstants.Interface);
            options.MacProtocol = "any";   // WinBox's window calls it "all"
            var rows = new List<ToolTorch>();
            bool Seen() { lock (rows) return Flows(rows).Any(f => f.IpProtocol.Value == "tcp" && f.DstPort.Value?.Number == 8728); }

            using (ConnectingTo(LabConfig.Get("host"), 8728))
            using (var torch = CallbackRun.Start(ct => Connection.Link.Tool.Torch.MonitorAsync(options, row => { lock (rows) rows.Add(row); }, ct)))
            {
                WaitUntil(() => torch.Task.IsCompleted || Seen(), TimeSpan.FromSeconds(12));
                Assert.IsNull(torch.Error, torch.Error?.ToString());
                Assert.IsTrue(Seen(), "no flow to port 8728 with its addresses and ports among: " + string.Join("; ", rows.ToArray().Select(r => r.ToString())));
                Assert.IsTrue(torch.Stop(), "the token did not stop the torch");
                Assert.IsTrue(torch.Task.IsCanceled, "a stopped monitor ends as cancelled, not " + torch.Task.Status);
            }
        }

        // The rows that are flows: a section's total row has no addresses.
        private static List<ToolTorch> Flows(IEnumerable<ToolTorch> rows)
            => rows.Where(r => !string.IsNullOrEmpty(r.SrcAddress.Value) && !string.IsNullOrEmpty(r.DstAddress.Value)).ToList();

        /// <summary>Opens and closes a TCP connection to the router five times a second until disposed: traffic of a known kind.</summary>
        private static IDisposable ConnectingTo(string host, int port) => new TcpTraffic(host, port);

        private sealed class TcpTraffic : IDisposable
        {
            private readonly CancellationTokenSource _stop = new CancellationTokenSource();
            private readonly Task _loop;

            internal TcpTraffic(string host, int port)
            {
                _loop = Task.Run(() =>
                {
                    while (!_stop.IsCancellationRequested)
                    {
                        try { using (var client = new System.Net.Sockets.TcpClient()) client.Connect(host, port); }
                        catch (System.Net.Sockets.SocketException) { }
                        _stop.Token.WaitHandle.WaitOne(200);
                    }
                });
            }

            public void Dispose()
            {
                _stop.Cancel();
                _loop.Wait(TimeSpan.FromSeconds(10));
                _stop.Dispose();
            }
        }
    }
}
