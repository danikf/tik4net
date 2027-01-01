using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;
using tik4net.Objects.Tool;

namespace tik4net.integrationtests
{
    [TestClass]
    [SafeInParallelLegs]
    public class ToolTests : TestBase
    {
        #region ping
        /// <summary>
        /// A synchronous ping is a plain <c>LoadList&lt;ToolPing&gt;</c> and must work on every transport.
        /// </summary>
        /// <remarks>
        /// This used to gate on <c>Streaming</c>, which only the binary API reports — so it was Inconclusive on
        /// ten of eleven transports, and the whole synchronous monitor path had no coverage at all. What that
        /// hid: the CLI family sent <c>:put [/ping as-value]</c> with every parameter dropped, REST
        /// posted <c>/ping/print</c> ("no such command"), and native WinBox ran a getall on a monitor window
        /// and returned zero rows while reporting success. <c>Ping</c> never needed
        /// <c>Streaming</c>: it does not stream, it asks for a bounded count and waits.
        /// </remarks>
        [TestMethod]
        public void PingLocalhostWillNotFail()
        {
            const string HOST = "127.0.0.1";
            var result = Connection.Ping(HOST, 4);
            Assert.IsTrue(result.Count() == 4);
        }

        /// <summary>
        /// A loopback ping answers in microseconds, which the API writes <c>124us</c> (7.25). Each row's time must read
        /// as a duration, not as a word kept verbatim, and the round trips must parse too, on every transport: native
        /// read the wire's microseconds as milliseconds (F12), and <see cref="TikDuration"/> had no <c>us</c>.
        /// </summary>
        [TestMethod]
        public async Task PingAsyncLocalhostReturnsEveryReply()
        {
            EnsureCapability(TikConnectionCapability.AsyncCommands, "PingAsync");
            var rows = await Connection.PingAsync("127.0.0.1", 2);
            Assert.AreEqual(2, rows.Count);
            Assert.IsTrue(rows.All(r => r.Time.TryGetValue(out var t) && t.HasValue), "a loopback reply without its time");
        }

        [TestMethod]
        public void PingLocalhostTimesAreDurations()
        {
            bool v7 = GetMikrotikVersion().Major >= 7;
            var rows = Connection.Ping("127.0.0.1", 2).ToList();
            Assert.AreEqual(2, rows.Count);
            foreach (var row in rows)
            {
                Assert.IsTrue(row.Time.TryGetValue(out var time) && time.HasValue, "no time on " + row);
                Assert.AreEqual(TikValueKind.Value, time.Value.Kind, "time kept as a word: " + time.Value.Token);
                // RouterOS 6 times a ping in whole milliseconds, so a loopback reply takes 0ms there.
                Assert.IsTrue((v7 ? time.Value.Value > TimeSpan.Zero : time.Value.Value >= TimeSpan.Zero) && time.Value.Value < TimeSpan.FromSeconds(1),
                    "a loopback round trip of " + time.Value);
                // The CLI's `ping … as-value` prints no round trips (nor sent/received): not this test's subject.
                foreach (var rtt in new[] { row.MinRtt, row.AvgRtt, row.MaxRtt }.Where(r => r.State != TikFieldState.Absent))
                    Assert.IsTrue(TikDuration.TryParseTimeSpan(rtt.GetValueOrDefault(), out var span)
                                  && (v7 ? span > TimeSpan.Zero : span >= TimeSpan.Zero) && span < TimeSpan.FromSeconds(1),
                        "a round trip of '" + rtt.GetValueOrDefault() + "'");
            }
        }

        [TestMethod]
        public void PingLocalhostAsyncWillNotFail()
        {
            EnsureCapability(TikConnectionCapability.Listen, "async ping");
            const string HOST = "127.0.0.1";

            List<ToolPing> responseList = new List<ToolPing>();

            var pingCommand = CallbackRun.Start(ct => Connection.LoadWithCallbackAsync<ToolPing>(
                ping => responseList.Add(ping), //read callback
                ct,
                Connection.CreateParameter("address", HOST),
                Connection.CreateParameter("count", "1"),
                Connection.CreateParameter("size", "64")));

            WaitUntil(() => responseList.Count > 0 || pingCommand.Error != null, TimeSpan.FromSeconds(2));

            // Carry the exception itself: a bare "Assert.IsNull failed" once left a MAC-Telnet failure with
            // nothing to diagnose it by.
            Assert.IsNull(pingCommand.Error, pingCommand.Error?.ToString());
            Assert.AreEqual(responseList.Count, 1);
            Assert.AreEqual(responseList.Single().Host, HOST);
        }

        /// <summary>
        /// A callback torch given <c>duration=</c>: an instruction to the client, not an input of the WinBox torch window
        /// (WinBox + MAC review, §5 X4). The read method dropped it; the callback path sent it to the resolver, which
        /// failed the whole monitor with "cannot resolve API field 'duration'". (Torch, not ping: the API refuses
        /// <c>duration</c> on <c>/ping</c> as an unknown parameter.)
        /// </summary>
        [TestMethod]
        public void TorchAsyncWithDurationWillNotFail()
        {
            EnsureCapability(TikConnectionCapability.Listen, "async torch");
            var rows = new List<ITikReSentence>();
            var cmd = Connection.CreateCommandAndParameters("/tool/torch",
                "interface", TestConstants.Interface, "duration", "3");
            var torch = CallbackRun.Start(ct => cmd.ExecuteWithCallbackAsync(row => { lock (rows) rows.Add(row); }, ct));
            try
            {
                WaitUntil(() => { lock (rows) return rows.Count > 0 || torch.Error != null; }, TimeSpan.FromSeconds(5));
                Assert.IsNull(torch.Error, torch.Error?.Message);
                lock (rows) Assert.IsTrue(rows.Count > 0, "torch reported nothing on " + TestConstants.Interface);
            }
            finally
            {
                torch.Stop();
            }
        }

        /// <summary>
        /// Torch reports a flow that has no ports — this host's ICMP echo to the router — as over the binary API: a row
        /// with no <c>src-port</c> / <c>dst-port</c>.
        /// </summary>
        /// <remarks>
        /// The CLI prints such a flow with its port cells blank. Read token by token, that row came out short and was
        /// dropped on all five CLI transports (live 7.25.3, 2026-12-17): 9 flows printed, 7 returned.
        /// </remarks>
        [TestMethod]
        public void TorchReportsAFlowWithoutPorts()
        {
            EnsureCapability(TikConnectionCapability.Listen, "torch");
            string routerHost = LabConfig.Get("host");
            using (var stop = new CancellationTokenSource())
            {
                var pinger = Task.Run(() =>
                {
                    using (var ping = new System.Net.NetworkInformation.Ping())
                        while (!stop.IsCancellationRequested)
                        {
                            try { ping.Send(routerHost, 1000); } catch (System.Net.NetworkInformation.PingException) { }
                            stop.Token.WaitHandle.WaitOne(200);
                        }
                });
                try
                {
                    // The CLI gives the last second of the run only, and the flow reads 0 there when this host sent no echo in it
                    // (a busy machine). Such a run is taken again; a counter that is never read stays 0 in every run.
                    List<ToolTorch> rows, icmp;
                    int run = 0;
                    do
                    {
                        rows = Connection.Torch(TestConstants.Interface, TimeSpan.FromSeconds(6)).ToList();
                        icmp = rows.Where(r => r.IpProtocol.Value == "icmp" && r.DstAddress.Value == routerHost).ToList();
                    }
                    while (++run < 3 && !icmp.Any(r => r.Rx.Value > 0 && r.RxPackets.Value > 0));
                    Assert.IsTrue(icmp.Count > 0, "no icmp flow to " + routerHost + " among: "
                        + string.Join(", ", rows.Select(r => r.IpProtocol.Value + " " + r.SrcAddress.Value + ">" + r.DstAddress.Value)));
                    Assert.IsTrue(icmp.All(r => !r.SrcPort.Value.HasValue && !r.DstPort.Value.HasValue),
                        "an icmp flow has no ports");
                    Assert.IsTrue(icmp.Any(r => r.Rx.Value > 0 && r.RxPackets.Value > 0), "the echo requests are received traffic: "
                        + string.Join(", ", icmp.Select(r => "rx=" + r.Rx.Value + " rx-packets=" + r.RxPackets.Value)));

                    // Every flow under the API's names. WinBox native read them under its window's (protocol, port, tx-rate).
                    var withPorts = rows.Where(r => r.IpProtocol.Value == "tcp" || r.IpProtocol.Value == "udp").ToList();
                    Assert.IsTrue(withPorts.All(r => r.Tx.Value.HasValue && r.Rx.Value.HasValue
                            && r.TxPackets.Value.HasValue && r.RxPackets.Value.HasValue && !string.IsNullOrEmpty(r.DstAddress.Value)
                            && r.SrcPort.State == TikFieldState.Present && r.DstPort.State == TikFieldState.Present),
                        "a flow lacks a field: " + string.Join(", ", withPorts.Select(r => r.ToString())));
                    // A port the router knows carries its name ("8291 (winbox)"), except over WinBox native, which sends the
                    // number alone.
                    var transport = ResolveConnectionType();
                    if (transport == TikConnectionType.WinboxNative || transport == TikConnectionType.WinboxNativeMac)
                        Assert.IsTrue(withPorts.All(r => r.SrcPort.Value!.Value.Name == null && r.DstPort.Value!.Value.Name == null));
                }
                finally
                {
                    stop.Cancel();
                    pinger.Wait(TimeSpan.FromSeconds(5));
                }
            }
        }

        /// <summary>
        /// An async ping must keep delivering for as long as the router keeps pinging — not stop after the
        /// first few seconds.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Over both native WinBox transports this delivered exactly 5 rows at ~4 s and then went
        /// silent for good — no exception, no completion. A <c>type:'query'</c> monitor is ONE getall pass in
        /// which the router blocks each continuation until the next record exists, and the poll had a
        /// 4-second budget: it abandoned the pass mid-stream, lost the continuation cursor, and every
        /// subsequent poll started a fresh getall that the router answered "no more rows".
        /// </para>
        /// <para>
        /// The same assertion then failed on all five CLI transports, for an unrelated reason — the
        /// monitor was issued as <c>:put [/ping … as-value]</c>, which hands <c>:put</c> a completed array,
        /// so RouterOS printed nothing until the whole ping had finished (0 rows for 20 s, then all 20).
        /// They now send the bare interactive form, which the router streams a row at a time.
        /// </para>
        /// <para>
        /// Nothing caught either defect, because the only async-ping tests used <c>count=1</c> (satisfied
        /// inside the first pass / the first second) and <c>count=100</c>-with-close, which asserts merely
        /// that FEWER than 100 rows arrived — and zero satisfies that. Hence the two things asserted here:
        /// rows still arriving AFTER the old cut-off, and no row delivered twice (a restarted pass would
        /// repeat sequence 0).
        /// </para>
        /// </remarks>
        [TestMethod]
        public void PingAsyncKeepsStreamingPastTheFirstSeconds()
        {
            EnsureCapability(TikConnectionCapability.Listen, "async ping");
            const string HOST = "127.0.0.1";
            const int COUNT = 12;      // must outlast the observation window, so a short ping cannot pass by ending
            // The defect stopped the stream at 5 rows, ~4 s in. Seven rows are past that cut-off; the old
            // fixed windows (5 s + 5 s) are the budget, so a stream that stops still fails the same assertions.
            const int PastTheCutOff = 7;

            var responseList = new List<ToolPing>();

            var pingCommand = CallbackRun.Start(ct => Connection.LoadWithCallbackAsync<ToolPing>(
                ping => { lock (responseList) responseList.Add(ping); },
                ct,
                Connection.CreateParameter("address", HOST),
                Connection.CreateParameter("count", COUNT.ToString())));

            try
            {
                WaitUntil(() => { lock (responseList) return responseList.Count >= 5; }, TimeSpan.FromSeconds(5));
                int afterFive;
                lock (responseList) afterFive = responseList.Count;

                WaitUntil(() => { lock (responseList) return responseList.Count >= Math.Max(afterFive + 1, PastTheCutOff); },
                          TimeSpan.FromSeconds(5));
                int afterTen;
                List<ToolPing> snapshot;
                lock (responseList) { afterTen = responseList.Count; snapshot = responseList.ToList(); }

                Assert.IsNull(pingCommand.Error, "the monitor reported an error: " + pingCommand.Error);

                if (DeliversMonitorRowsLive())
                {
                    // The defect's signature: the stream stops dead. RouterOS pings once a second, so the second
                    // window must add rows — the exact count is timing-dependent and deliberately not asserted.
                    Assert.IsTrue(afterTen > afterFive,
                        $"the ping stream stopped: {afterFive} rows after 5 s, still {afterTen} after 10 s");
                    Assert.IsTrue(afterTen > 5,
                        $"expected the stream to outlive the first few seconds, got only {afterTen} rows in 10 s");
                }
                else
                {
                    // REST delivers the whole ping at once when it ends, so "did it stop dead?" cannot be asked
                    // of the first ten seconds — but the property the test exists for still can: every reply
                    // must arrive. Waiting past the ping's own duration is the REST spelling of the same check.
                    WaitUntil(() => { lock (responseList) return responseList.Count >= COUNT; }, TimeSpan.FromSeconds(COUNT + 5));
                    lock (responseList) snapshot = responseList.ToList();
                    Assert.AreEqual(COUNT, snapshot.Count,
                        $"the ping delivered {snapshot.Count} of {COUNT} replies (see TestBase.DeliversMonitorRowsLive)");
                }

                Assert.AreEqual(snapshot.Count, snapshot.Select(p => p.SequenceNo).Distinct().Count(),
                    "a sequence number arrived twice — the monitor restarted its pass instead of continuing it");
                Assert.IsTrue(snapshot.All(p => p.Host == HOST), "a row came back for the wrong host");
            }
            finally
            {
                pingCommand.Stop();   // the assert above is the result
            }
        }

        /// <summary>
        /// <c>CancelAndJoin</c> stops a streaming ping at once, and frees the connection for a command queued behind it.
        /// </summary>
        /// <remarks>
        /// The CLI family streams a finite monitor (ping, traceroute) through one read that holds the console, and
        /// <c>Cancel</c> used to stop only the delivery of rows: the router pinged on to its <c>count</c>, and a command on
        /// another thread waited for all of it (measured on Telnet, CHR3 7.21.5: <c>CancelAndJoin</c> 11.5 s, the queued
        /// command 12.2 s, against 3 ms on the API). Now the cancel interrupts the read with Ctrl-C. REST is not asked: the
        /// router buffers a REST monitor's whole answer, and an abandoned REST command blocks REST for about a minute.
        /// </remarks>
        [TestMethod]
        [TestLock(TestLockScope.Router)]   // timings
        public void PingCancelAndJoinStopsAtOnceAndReleasesTheConnection()
        {
            EnsureCapability(TikConnectionCapability.Listen, "async ping");
            if (!DeliversMonitorRowsLive())
                Assert.Inconclusive("REST buffers a monitor's whole answer, so there is nothing to cancel mid-stream");
            const int COUNT = 15;

            int rows = 0;
            var pingCommand = Connection.CreateCommand("/ping",
                Connection.CreateParameter("address", "127.0.0.1"),
                Connection.CreateParameter("count", COUNT.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var ping = CallbackRun.Start(ct => pingCommand.ExecuteWithCallbackAsync(_ => Interlocked.Increment(ref rows), ct));

            long crudMs = -1;
            Thread crud = null;
            try
            {
                WaitUntil(() => Volatile.Read(ref rows) >= 2, TimeSpan.FromSeconds(8));
                Assert.IsTrue(Volatile.Read(ref rows) >= 2, "the ping delivered no rows to cancel in the middle of");

                // A command on another thread, queued behind the running ping on a console transport.
                crud = new Thread(() =>
                {
                    var t = System.Diagnostics.Stopwatch.StartNew();
                    Connection.CreateCommand("/system/identity/print").ExecuteScalar("name");
                    crudMs = t.ElapsedMilliseconds;
                }) { IsBackground = true };
                crud.Start();
                Thread.Sleep(200);

                var sw = System.Diagnostics.Stopwatch.StartNew();
                Assert.IsTrue(ping.Stop(TimeSpan.FromSeconds(COUNT + 10)), "the cancelled ping never ended");
                long cancelMs = sw.ElapsedMilliseconds;
                Assert.IsTrue(crud.Join(TimeSpan.FromSeconds(COUNT + 10)), "the queued command never finished");
                int delivered = Volatile.Read(ref rows);
                Console.WriteLine($"CancelAndJoin {cancelMs} ms; queued command {crudMs} ms; rows {delivered} of {COUNT}");

                Assert.IsTrue(cancelMs < 1000, $"CancelAndJoin took {cancelMs} ms: the ping ran on after the cancel");
                Assert.IsTrue(crudMs < 1200 + 1000,
                    $"the queued command waited {crudMs} ms: the cancelled ping still held the connection");
                Assert.IsTrue(delivered < COUNT, $"the ping ran to its count ({delivered} rows)");
                Assert.AreEqual(System.Threading.Tasks.TaskStatus.Canceled, ping.Task.Status,
                    "a cancelled monitor ends as cancelled: " + ping.Error?.Message);
                Assert.IsFalse(pingCommand.IsRunning);
            }
            finally
            {
                ping.Stop();
                crud?.Join(TimeSpan.FromSeconds(COUNT + 10));
            }
        }

        /// <summary>
        /// A ping monitor without a count runs until it is cancelled — not one echo and done.
        /// </summary>
        /// <remarks>
        /// RouterOS 7 runs a countless ping until it is stopped. The CLI transports and REST used to bound every ping
        /// monitor to <c>count=1</c>, so this read delivered one row and completed (Telnet wire trace, 2026-12-12). REST
        /// answers a command only once it has ended, so it refuses this one before sending anything.
        /// </remarks>
        [TestMethod]
        public void PingAsyncWithoutACountStreamsUntilCancelled()
        {
            EnsureCapability(TikConnectionCapability.Listen, "async ping");
            const int PastTheFirstEcho = 4;
            int rows = 0;
            // async: a refusal thrown from the call itself faults the task, as one reported later does.
            var ping = CallbackRun.Start(async ct => await Connection.PingMonitorAsync("127.0.0.1",
                _ => Interlocked.Increment(ref rows), ct).ConfigureAwait(false));
            try
            {
                if (!DeliversMonitorRowsLive())
                {
                    Assert.IsTrue(ping.Ended(TimeSpan.FromSeconds(5)), "REST refuses a countless ping at once");
                    Assert.IsInstanceOfType(ping.Error, typeof(TikConnectionCapabilityNotSupportedException), ping.Error?.ToString());
                    Assert.AreEqual(0, rows);
                    Assert.AreEqual("127.0.0.1", Connection.CreateCommand("/ping",
                        Connection.CreateParameter("address", "127.0.0.1"), Connection.CreateParameter("count", "1"))
                        .ExecuteList().Single().GetResponseField("host"), "REST stays usable after the refusal");
                    return;
                }

                WaitUntil(() => Volatile.Read(ref rows) >= PastTheFirstEcho || !ping.IsRunning, TimeSpan.FromSeconds(PastTheFirstEcho + 6));
                Assert.IsNull(ping.Error, "the monitor reported an error: " + ping.Error);
                Assert.IsTrue(ping.IsRunning, $"the countless ping ended by itself after {Volatile.Read(ref rows)} row(s)");
                Assert.IsTrue(Volatile.Read(ref rows) >= PastTheFirstEcho, $"only {Volatile.Read(ref rows)} row(s) in {PastTheFirstEcho + 6} s");

                Assert.IsTrue(ping.Stop(TimeSpan.FromSeconds(10)), "the cancelled ping never ended");
                Assert.AreEqual(System.Threading.Tasks.TaskStatus.Canceled, ping.Task.Status, "a cancelled monitor ends as cancelled: " + ping.Error?.Message);
                Assert.IsFalse(string.IsNullOrEmpty(Connection.CreateCommand("/system/identity/print").ExecuteScalar("name")),
                    "the connection answers after the cancel");
            }
            finally
            {
                ping.Stop();
            }
        }

        /// <summary>
        /// A traceroute monitor without a count runs until it is cancelled, every hop again each round with its running
        /// counters — not one round and done.
        /// </summary>
        /// <remarks>
        /// RouterOS 7 repeats a countless traceroute's rounds until it is stopped; the binary API sends every hop each
        /// round (<c>.section=N</c>, <c>sent</c> = the round). The CLI transports and REST used to bound it to
        /// <c>count=1</c>, one round (2026-12-12). REST refuses it before sending anything.
        /// </remarks>
        [TestMethod]
        public void TracerouteAsyncWithoutACountStreamsEveryRoundUntilCancelled()
        {
            EnsureCapability(TikConnectionCapability.Listen, "async traceroute");
            const int Rounds = 4;   // one hop to 127.0.0.1, a round a second
            var rows = new List<ToolTraceroute>();
            var trace = CallbackRun.Start(async ct => await Connection.TracerouteMonitorAsync("127.0.0.1",
                hop => { lock (rows) rows.Add(hop); }, ct).ConfigureAwait(false));
            try
            {
                if (!DeliversMonitorRowsLive())
                {
                    Assert.IsTrue(trace.Ended(TimeSpan.FromSeconds(5)), "REST refuses a countless traceroute at once");
                    Assert.IsInstanceOfType(trace.Error, typeof(TikConnectionCapabilityNotSupportedException), trace.Error?.ToString());
                    lock (rows) Assert.AreEqual(0, rows.Count);
                    return;
                }

                WaitUntil(() => { lock (rows) return rows.Count >= Rounds; } , TimeSpan.FromSeconds(Rounds + 6));
                Assert.IsNull(trace.Error, "the monitor reported an error: " + trace.Error);
                Assert.IsTrue(trace.IsRunning, "the countless traceroute ended by itself after " + rows.Count + " row(s)");
                List<ToolTraceroute> snapshot;
                lock (rows) snapshot = rows.ToList();
                Assert.IsTrue(snapshot.Count >= Rounds, $"only {snapshot.Count} row(s) in {Rounds + 6} s");
                Assert.IsTrue(snapshot.All(h => h.Address.Value == "127.0.0.1"), "a hop other than 127.0.0.1: "
                    + string.Join(", ", snapshot.Select(h => h.Address.Value)));
                // Each row a newer round: the API and the CLI deliver every round (1, 2, 3, …); WinBox native polls the
                // window, which holds only the latest round, so over MAC a round can pass unsampled (1, 2, 3, 5) — the
                // counters are cumulative, so the newer row carries it.
                var sent = snapshot.Select(h => h.Sent.Value ?? -1).ToArray();
                Assert.AreEqual(1, sent[0], "the first round: " + string.Join(",", sent));
                for (int i = 1; i < sent.Length; i++)
                    Assert.IsTrue(sent[i] > sent[i - 1], "the hop again each round, its counter running: " + string.Join(",", sent));
                var transport = ResolveConnectionType();
                if (transport != TikConnectionType.WinboxNative && transport != TikConnectionType.WinboxNativeMac)
                    CollectionAssert.AreEqual(Enumerable.Range(1, sent.Length).ToArray(), sent, "every round, none skipped");

                Assert.IsTrue(trace.Stop(TimeSpan.FromSeconds(10)), "the cancelled traceroute never ended");
                Assert.AreEqual(System.Threading.Tasks.TaskStatus.Canceled, trace.Task.Status, "a cancelled monitor ends as cancelled: " + trace.Error?.Message);
                Assert.IsFalse(string.IsNullOrEmpty(Connection.CreateCommand("/system/identity/print").ExecuteScalar("name")),
                    "the connection answers after the cancel");
            }
            finally
            {
                trace.Stop();
            }
        }

        [TestMethod]
        public void PingLocalhostAsyncWithCloseWillNotFail()
        {
            EnsureCapability(TikConnectionCapability.Listen, "async ping");
            const string HOST = "127.0.0.1";
            // Long enough that the close lands mid-ping, which is the point of the test. On REST it must also
            // be SHORT enough to finish soon after: closing the connection does not stop the router's command,
            // and until it ends the router's REST session refuses everything else — including the reconnect
            // below (measured: a count=100 ping left REST unusable for the rest of its 100 s).
            int MAX_CNT = DeliversMonitorRowsLive() ? 100 : 10;

            List<ToolPing> responseList = new List<ToolPing>();

            var pingCommand = CallbackRun.Start(ct => Connection.LoadWithCallbackAsync<ToolPing>(
                ping => responseList.Add(ping), //read callback
                ct,
                Connection.CreateParameter("address", HOST),
                Connection.CreateParameter("count", MAX_CNT.ToString()),
                Connection.CreateParameter("size", "64")));

            // Close mid-ping: once it answers (the old fixed 2 s is the budget).
            WaitUntil(() => responseList.Count > 0 || pingCommand.Error != null, TimeSpan.FromSeconds(2));
            Connection.Close();
            Assert.IsTrue(pingCommand.Ended(TimeSpan.FromSeconds(15)), "the close did not end the ping");

            Assert.IsTrue(!Connection.IsOpened);
            Assert.IsNull(pingCommand.Error, pingCommand.Error?.ToString());
            Assert.IsTrue(responseList.Count < MAX_CNT);
            Assert.IsTrue(!responseList.Any(ping => ping.Host != HOST));

            RecreateConnection(); //Cleanup
        }
        #endregion


        #region --- WOL ---
        [TestMethod]
        public void WolWillNotFail()
        {
            // ToolWol.ExecuteWol issues a plain ExecuteSingleRow() — no streaming involved — so it
            // works on every transport (Crud is the baseline capability); no EnsureCapability gate needed.
            const string OK_MAC = "AA:BB:CC:DD:EE:FF";

            ToolWol.ExecuteWol(Connection, new MacAddress(OK_MAC));
        }

        [TestMethod]
        public void WolWithOkIfaceWillNotFail()
        {
            const string OK_MAC = "FF:FF:FF:FF:FF:FF";
            string OK_IFACE = TestConstants.Interface;

            ToolWol.ExecuteWol(Connection, new MacAddress(OK_MAC), OK_IFACE);
        }

        [TestMethod]
        [ExpectedException(typeof(TikCommandTrapException), "input does not match any value of interface")]
        public void WolWithInvalidInterfaceWillFail()
        {
            const string OK_MAC = "FF:FF:FF:FF:FF:FF";
            const string BAD_IFACE = "kjdshfkjdhfkjdaskjfhs";

            ToolWol.ExecuteWol(Connection, new MacAddress(OK_MAC), BAD_IFACE);
        }

        [TestMethod]
        [ExpectedException(typeof(ArgumentException))]
        public void WolWithBadMacWillFail()
        {
            const string BAD_MAC = "00:00";
            ToolWol.ExecuteWol(Connection, BAD_MAC);
        }

        #endregion

        #region ExecuteListUntilDone

        /// <remarks>
        /// No <c>Streaming</c> gate: on a transport without it <c>ExecuteListUntilDone</c> falls back to
        /// <c>ExecuteList()</c>, which is exactly what this asserts. See <see cref="PingLocalhostWillNotFail"/>
        /// for what the gate was hiding.
        /// </remarks>
        [TestMethod]
        public void ExecuteListUntilDone_Traceroute_ReturnsResults()
        {
            const string IP = "127.0.0.1";

            var cmd = Connection.CreateCommandAndParameters("/tool/traceroute", TikCommandParameterFormat.NameValue,
                "address", IP,
                "count", "1");
            var result = cmd.ExecuteListUntilDone();

            Assert.IsTrue(result.Any());
        }

        [TestMethod]
        public void ExecuteListUntilDone_Traceroute_WithTimeout_ReturnsResults()
        {
            const string IP = "127.0.0.1";

            var cmd = Connection.CreateCommandAndParameters("/tool/traceroute", TikCommandParameterFormat.NameValue,
                "address", IP,
                "count", "1");
            var result = cmd.ExecuteListUntilDone(timeout: TimeSpan.FromSeconds(30));

            Assert.IsTrue(result.Any());
        }

        [TestMethod]
        [ExpectedException(typeof(TikCommandAbortException))]
        public void ExecuteListUntilDone_NeverEndingCommand_ThrowsAbortException()
        {
            // The API, WinBox native and the CLI family read torch until the deadline. REST has the test below.
            var type = ResolveConnectionType();
            if (type == TikConnectionType.Rest || type == TikConnectionType.RestSsl)
                Assert.Inconclusive($"{type}: covered by ExecuteListUntilDone_NeverEndingCommand_OverRest_AbortsAndTheRouterRecovers.");
            // /tool/torch never sends !done on its own — timeout must kick in
            var cmd = Connection.CreateCommandAndParameters("/tool/torch", TikCommandParameterFormat.NameValue,
                "interface", TestConstants.Interface);
            cmd.ExecuteListUntilDone(timeout: TimeSpan.FromSeconds(2));
        }

        /// <summary>
        /// Under Cooperative a cancelled read is interrupted with Ctrl-C and read on to its prompt, so it returns at once and
        /// the terminal stays in step: the next command gets its own answer.
        /// </summary>
        [TestMethod]
        public void ADeadlineInterruptsACliRead_AndTheNextCommandReadsItsOwnAnswer()
        {
            if (!(Connection is tik4net.Cli.CliConnectionBase))
                Assert.Inconclusive("Ctrl-C is about a terminal.");

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var cmd = Connection.CreateCommandAndParameters("/ping", TikCommandParameterFormat.NameValue, "address", "127.0.0.1", "count", "20");
            Assert.ThrowsException<TikCommandAbortException>(() => cmd.ExecuteListUntilDone(timeout: TimeSpan.FromSeconds(2)));
            watch.Stop();
            Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10), "the 20 s ping was cut short: " + watch.Elapsed);

            string identity = Connection.CreateCommand("/system/identity/print").ExecuteScalar("name");
            Assert.IsFalse(string.IsNullOrEmpty(identity));
        }

        /// <summary>
        /// The deadline ends the HTTP read, but the router's REST session stays busy with the abandoned command and answers
        /// nothing, new connections included, for about a minute (Docs/findings-rest-api.md §12). So this test holds the
        /// router and waits that out; left to itself, the abandoned torch fails the next test's connect.
        /// </summary>
        [TestMethod]
        [TestLock(TestLockScope.Router)]
        public void ExecuteListUntilDone_NeverEndingCommand_OverRest_AbortsAndTheRouterRecovers()
        {
            var type = ResolveConnectionType();
            if (type != TikConnectionType.Rest && type != TikConnectionType.RestSsl)
                Assert.Inconclusive($"{type}: this is about REST's session.");

            var cmd = Connection.CreateCommandAndParameters("/tool/torch", TikCommandParameterFormat.NameValue,
                "interface", TestConstants.Interface);
            Assert.ThrowsException<TikCommandAbortException>(() => cmd.ExecuteListUntilDone(timeout: TimeSpan.FromSeconds(2)));

            Exception last = null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(120))
            {
                try
                {
                    Connection.CreateCommand("/system/identity/print").ExecuteList();
                    return;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(1000);
                }
            }
            Assert.Fail("The router's REST did not answer within 120 s of the abandoned torch: " + last);
        }

        #endregion

        #region ExecuteListWithDuration — early !done

        [TestMethod]
        public void ExecuteListWithDuration_EarlyDone_DoesNotSetWasAborted()
        {
            EnsureCapability(TikConnectionCapability.Streaming, "ExecuteListWithDuration");
            // Before the fix this set wasAborted=true when !done arrived before the duration elapsed.
            const string IP = "127.0.0.1";

            var cmd = Connection.CreateCommandAndParameters("/tool/traceroute", TikCommandParameterFormat.NameValue,
                "address", IP,
                "count", "1");

            // A command that finishes naturally via !done is not aborted: no TikCommandAbortException.
            var result = cmd.ExecuteListWithDuration(TimeSpan.FromSeconds(30));

            Assert.IsTrue(result.Any());
        }

        [TestMethod]
        public void ExecuteListWithDuration_EarlyDone_DoesNotThrow()
        {
            EnsureCapability(TikConnectionCapability.Streaming, "ExecuteListWithDuration");
            // Before the fix this threw TikCommandAbortException when !done arrived before the duration elapsed.
            const string IP = "127.0.0.1";

            var cmd = Connection.CreateCommandAndParameters("/tool/traceroute", TikCommandParameterFormat.NameValue,
                "address", IP,
                "count", "1");
            var result = cmd.ExecuteListWithDuration(TimeSpan.FromSeconds(30));

            Assert.IsTrue(result.Any());
        }

        #endregion

        #region /tool/traceroute

        [TestMethod]
        public void TracerouteToLocalhostWillNotFail()
        {
            const string IP = "127.0.0.1";

            var result = Connection.Traceroute(IP);
            Assert.IsTrue(result.Count() > 0);
            // The hop ADDRESS, not just the row count: over WinBox native the hop rode in a nested field the
            // M2 parser could not read, so the rows arrived complete but with a blank address.
            Assert.AreEqual(IP, result.First().Address, "a hop must name the host that answered");
        }

        [TestMethod]
        public async Task TracerouteAsyncToLocalhostNamesTheHop()
        {
            EnsureCapability(TikConnectionCapability.AsyncCommands, "TracerouteAsync");
            const string IP = "127.0.0.1";

            var result = await Connection.TracerouteAsync(IP);
            Assert.IsTrue(result.Count > 0);
            Assert.AreEqual(IP, result[0].Address, "a hop must name the host that answered");
        }

        [TestMethod]
        public void TracerouteToLocalhostWillNotFail_2()
        {
            const string IP = "127.0.0.1";

            var cmd = Connection.CreateCommandAndParameters("/tool/traceroute", TikCommandParameterFormat.NameValue,
                "address", IP,
                "count", "1");
            var result = cmd.ExecuteList();
            Assert.IsTrue(result.Count() > 0);
        }


        [TestMethod]
        public void TracerouteToGoogleDnsWillNotFail()
        {
            const string IP = "8.8.8.8";

            var cmd = Connection.CreateCommandAndParameters("/tool/traceroute", TikCommandParameterFormat.NameValue,
                "address", IP,
                "count", "1");
            var result = cmd.ExecuteList();
            Assert.IsTrue(result.Count() > 1);
        }

        /// <summary>
        /// A traceroute cut short by max-hops reads its error and the hops' std-dev through the entity.
        /// </summary>
        /// <remarks>
        /// The API prints <c>error=Too many hops</c> on every hop from the round the trace learns it (round 2 of a udp
        /// trace with max-hops=2, 7.25); WinBox native carries it at an unnamed key. The CLI prints it in neither the
        /// terminal's table nor <c>as-value</c>, so there the property stays absent.
        /// </remarks>
        [TestMethod]
        public void TracerouteCutShortReadsItsErrorAndStdDev()
        {
            var hops = Connection.LoadList<ToolTraceroute>(
                Connection.CreateParameter("address", "8.8.8.8", TikCommandParameterFormat.NameValue),
                Connection.CreateParameter("max-hops", "2", TikCommandParameterFormat.NameValue),
                Connection.CreateParameter("count", "2", TikCommandParameterFormat.NameValue),
                Connection.CreateParameter("protocol", "udp", TikCommandParameterFormat.NameValue)).ToList();

            string Describe() => string.Join(" | ", hops.Select(h => $"{h.Address.Value} sent={h.Sent.Value} std-dev={h.StdDev.Value} error={h.Error.Value}"));
            var gateway = hops.Last(h => !string.IsNullOrEmpty(h.Address.Value));
            Assert.IsFalse(string.IsNullOrEmpty(gateway.StdDev.Value), "an answering hop has a std-dev: " + Describe());

            if (IsSingleCommandTransport())   // the CLI family: the router prints no error there
                Assert.IsTrue(hops.All(h => h.Error.Value == null), "the CLI prints no error: " + Describe());
            else
                Assert.AreEqual("Too many hops", hops.Last().Error.Value, Describe());
        }

        /// <summary>
        /// An address nothing answers for still yields hop rows rather than an error.
        /// </summary>
        /// <remarks>
        /// <c>max-hops</c> is what keeps this test finite. Unbounded, RouterOS walks its full hop limit at one
        /// second of timeout per hop: measured on 7.23.2, the binary API took <b>30.2 s</b> to return, and over
        /// a terminal that is past the 30 s default <c>ReceiveTimeout</c> — which a CLI transport fixes at
        /// Open, so a test cannot raise it afterwards. Bounding the walk keeps what the test is actually
        /// about (an unreachable target answers with rows, not a trap) and costs ~5 s on every transport.
        /// It only ever ran on the binary API before the sync monitors were fixed, which is why the duration never
        /// showed up.
        /// </remarks>
        [TestMethod]
        public void TracerouteUnreachableAddressWillNotFail()
        {
            const string IP = "192.168.4.255";

            var cmd = Connection.CreateCommandAndParameters("/tool/traceroute", TikCommandParameterFormat.NameValue,
                "address", IP,
                "count", "1",
                "max-hops", "5");
            var result = cmd.ExecuteList();
            Assert.IsTrue(result.Count() > 1);
        }


        #endregion

        #region ping and traceroute options

        /// <summary>
        /// <c>DoNotFragment</c> and <c>Size</c> reach the router: the first hop answers a ping larger than the link's MTU,
        /// and does not once it must not be split.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void PingOptions_APacketLargerThanTheMtuPassesOnlyWhenItMayBeSplit()
        {
            string gateway = FirstHop();
            var options = new ToolPingOptions(gateway) { Size = 3000, Interval = TimeSpan.FromMilliseconds(200), DoNotFragment = false };
            Assert.IsTrue(Replies(Connection.Ping(options, 5), gateway) > 0, "no reply from " + gateway + " to a packet that may be split");

            options.DoNotFragment = true;
            Assert.AreEqual(0, Replies(Connection.Ping(options, 5), gateway), "a 3000-byte packet that must not be split got through");
        }

        /// <summary>
        /// The inputs WinBox spells its own way - the interface and the VRF, which RouterOS 7's window takes inside the
        /// address, and the interval, which RouterOS 6's calls Timeout - together with the plain ones.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void PingOptions_InterfaceSourceTableAndInterval()
        {
            string gateway = FirstHop();
            bool v7 = GetMikrotikVersion().Major >= 7;
            var options = new ToolPingOptions(gateway)
            {
                Interface = TestConstants.Interface, SrcAddress = LabConfig.Get("host"), Vrf = v7 ? "main" : null, RoutingTable = v7 ? null : "main",
                Size = 100, Ttl = 9, Dscp = 10, Interval = TimeSpan.FromMilliseconds(100),
            };
            // Eight: a terminal redraws the whole table for every echo (~3 KB), and a MAC terminal refuses an answer over
            // 32 KB that lost datagrams on the way.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var rows = Connection.Ping(options, 8);
            watch.Stop();

            Assert.AreEqual(8, rows.Count);
            Assert.IsTrue(Replies(rows, gateway) > 0, "no reply from " + gateway);
            Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(6), "8 echoes 100 ms apart took " + watch.Elapsed + "; at the default second they take 7 s");

            options.Interface = "no-such-interface";
            Assert.ThrowsException<TikCommandTrapException>(() => Connection.Ping(options, 1));
        }

        /// <summary>An ARP ping is answered by the first hop's MAC address, on the interface named.</summary>
        /// <remarks>Locked: an ARP reply carries no id, so ARP pings of one host running at once take each other's.</remarks>
        [TestMethod]
        [TestLock("arp-ping")]
        [TestCategory(TestCategories.AnyRouter)]
        public void PingOptions_ArpPing()
        {
            var rows = Connection.Ping(new ToolPingOptions(FirstHop()) { Interface = TestConstants.Interface, ArpPing = true }, 4);

            Assert.AreEqual(4, rows.Count);
            Assert.IsTrue(rows.Any(r => int.TryParse(r.Received.GetValueOrDefault(), out int received) && received > 0),
                "nobody answered: " + string.Join("; ", rows));

            // The host is the MAC that answered, and a ping of that MAC is answered by it.
            string mac = rows.Last(r => r.Time.TryGetValue(out _)).Host.Value;
            StringAssert.Matches(mac, new System.Text.RegularExpressions.Regex("^([0-9A-F]{2}:){5}[0-9A-F]{2}$"));
            var replies = Connection.Ping(mac, 3);
            Assert.AreEqual(3, replies.Count);
            foreach (var reply in replies.Where(r => r.Time.TryGetValue(out _)))
                Assert.AreEqual(mac, reply.Host.Value);
        }

        /// <summary>
        /// An IPv6 echo names its host, answered or not, and an unanswered one says <c>status=timeout</c>. WinBox carries the
        /// two on one key.
        /// </summary>
        [TestMethod]
        [SafeInParallelLegs]
        [TestCategory(TestCategories.AnyRouter)]
        public void PingOfAnIpv6Address_HasItsHostAndStatus()
        {
            var answered = Ping("::1");
            Assert.AreEqual("::1", answered.GetResponseField("host"));
            Assert.AreEqual("echo reply", answered.GetResponseField("status"));
            Assert.IsTrue(TikDuration.TryParse(answered.GetResponseField("time"), out _), answered.ToString());

            var silent = Ping("192.0.2.9");
            Assert.IsFalse(string.IsNullOrEmpty(silent.GetResponseField("status")), silent.ToString());
            Assert.IsFalse(silent.Words.ContainsKey("routing-table") || silent.Words.ContainsKey("dont-fragment"), silent.ToString());

            ITikReSentence Ping(string address)
            {
                var command = Connection.CreateCommand("/ping");
                command.AddParameter("address", address, TikCommandParameterFormat.NameValue);
                command.AddParameter("count", "1", TikCommandParameterFormat.NameValue);
                return command.ExecuteList().First();
            }
        }

        /// <summary>
        /// A trace to an address nobody has ends after <c>MaxHops</c>, reports each round's hops, and a silent hop reads as a
        /// timeout. The defaults would look for 30 hops, a second each.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void TracerouteOptions_MaxHopsTimeoutAndRounds()
        {
            const int MaxHops = 2, Rounds = 2;
            bool v7 = GetMikrotikVersion().Major >= 7;
            var options = new ToolTracerouteOptions("192.0.2.9")
            {
                Interface = TestConstants.Interface, SrcAddress = LabConfig.Get("host"), Vrf = v7 ? "main" : null, RoutingTable = v7 ? null : "main",
                Size = 100, Dscp = 10, MaxHops = MaxHops, Timeout = TimeSpan.FromMilliseconds(200), UseDns = false,
            };
            var hops = Connection.Traceroute(options, Rounds);

            string seen = string.Join("; ", hops.Select(h => h.Address + " sent=" + h.Sent + " last=" + h.Last));
            Assert.AreEqual(Rounds, hops.Max(h => h.Sent.Value), "rounds: " + seen);
            Assert.IsTrue(hops.GroupBy(h => h.Sent.Value).All(round => round.Count() <= 2 * MaxHops), "hops: " + seen); // the last round can come twice

            options.Protocol = ToolTracerouteOptions.ProbeProtocol.Udp;
            options.Port = 33500;
            var silent = Connection.Traceroute(options);
            Assert.IsTrue(silent.All(h => h.Sent.Value == 1 && !string.IsNullOrEmpty(h.Last.GetValueOrDefault())),
                "a hop without its readings: " + string.Join("; ", silent.Select(h => h.Address + " sent=" + h.Sent + " last=" + h.Last)));
        }

        private static int Replies(IEnumerable<ToolPing> rows, string from)
            => rows.Count(r => r.Host.GetValueOrDefault() == from && r.PacketLoss.GetValueOrDefault() != "100");

        // The router's gateway, as a trace out of the lab meets it: a host on the link that answers.
        private string FirstHop()
        {
            var options = new ToolTracerouteOptions("192.0.2.9") { MaxHops = 1, Timeout = TimeSpan.FromMilliseconds(500) };
            string address = Connection.Traceroute(options, 2).Select(h => h.Address.GetValueOrDefault()).FirstOrDefault(a => !string.IsNullOrEmpty(a));
            if (address == null) Assert.Inconclusive("the router has no gateway that answers a trace");
            return address;
        }

        #endregion
    }
}
