// ToolPingAndTracerouteOptionsTests.cs — ToolPingOptions and ToolTracerouteOptions: which words each option sends, and that
// every ping and traceroute verb, on the mapper and on the TikLink node, sends them.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.Tool;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class ToolPingAndTracerouteOptionsTests
    {
        private static TikFakeConnection Router()
            => new TikFakeConnection().WithResponse(r => r.First() == "/ping" || r.First() == "/tool/traceroute", new ITikSentence[]
            {
                new TikFakeReSentence(new Dictionary<string, string> { ["host"] = "192.0.2.1", ["address"] = "192.0.2.1" }),
                new TikFakeDoneSentence(),
            });

        private static string[] Sent(Action<TikFakeConnection> verb)
        {
            var fake = Router();
            verb(fake);
            return fake.SentCommands.Single().ToArray();
        }

        [TestMethod]
        public void TheAddressAloneSendsWhatTheStringOverloadSends()
        {
            CollectionAssert.AreEqual(Sent(c => c.Ping("192.0.2.1", 2)), Sent(c => c.Ping(new ToolPingOptions("192.0.2.1"), 2)));
            CollectionAssert.AreEqual(Sent(c => c.Traceroute("192.0.2.1")), Sent(c => c.Traceroute(new ToolTracerouteOptions("192.0.2.1"))));
        }

        [TestMethod]
        public void EveryPingOptionHasItsWord()
            => CollectionAssert.AreEqual(
                new[]
                {
                    "/ping", "=address=192.0.2.1", "=count=3", "=interface=ether1", "=src-address=192.0.2.2", "=vrf=main",
                    "=routing-table=isp2", "=size=1400", "=ttl=5", "=dscp=0", "=do-not-fragment=yes", "=interval=200ms", "=arp-ping=no",
                },
                Sent(c => c.Ping(new ToolPingOptions("192.0.2.1")
                {
                    Interface = "ether1", SrcAddress = "192.0.2.2", Vrf = "main", RoutingTable = "isp2", Size = 1400, Ttl = 5, Dscp = 0,
                    DoNotFragment = true, Interval = TimeSpan.FromMilliseconds(200), ArpPing = false,
                }, 3)));

        [TestMethod]
        public void EveryTracerouteOptionHasItsWord()
            => CollectionAssert.AreEqual(
                new[]
                {
                    "/tool/traceroute", "=address=192.0.2.1", "=count=2", "=interface=ether1", "=src-address=192.0.2.2", "=vrf=main",
                    "=routing-table=isp2", "=protocol=udp", "=port=33500", "=size=100", "=dscp=10", "=max-hops=8",
                    "=timeout=1s500ms", "=use-dns=yes",
                },
                Sent(c => c.Traceroute(new ToolTracerouteOptions("192.0.2.1")
                {
                    Interface = "ether1", SrcAddress = "192.0.2.2", Vrf = "main", RoutingTable = "isp2",
                    Protocol = ToolTracerouteOptions.ProbeProtocol.Udp, Port = 33500, Size = 100, Dscp = 10, DoNotFragment = false,
                    MaxHops = 8, Timeout = TimeSpan.FromMilliseconds(1500), UseDns = true,
                }, 2)));

        [TestMethod]
        public async Task EveryVerbSendsTheOptions()
        {
            var ping = new ToolPingOptions("192.0.2.1") { Size = 100 };
            var trace = new ToolTracerouteOptions("192.0.2.1") { MaxHops = 3 };
            const string pingOnce = "/ping =address=192.0.2.1 =count=2 =size=100", traceOnce = "/tool/traceroute =address=192.0.2.1 =count=1 =max-hops=3";
            const string pingOn = "/ping =address=192.0.2.1 =size=100", traceOn = "/tool/traceroute =address=192.0.2.1 =max-hops=3";
            const string traceTwice = "/tool/traceroute =address=192.0.2.1 =count=2 =max-hops=3";
            var verbs = new List<(string Name, string Expected, Func<TikFakeConnection, Task<int>> Run)>
            {
                ("Ping", pingOnce, c => Task.FromResult(c.Ping(ping, 2).Count)),
                ("PingAsync", pingOnce, async c => (await c.PingAsync(ping, 2)).Count),
                ("node Ping.Execute", pingOnce, c => Task.FromResult(c.Link.Tool.Ping.Execute(ping, 2).Count)),
                ("node Ping.ExecuteAsync", pingOnce, async c => (await c.Link.Tool.Ping.ExecuteAsync(ping, 2)).Count),
                ("Traceroute", traceOnce, c => Task.FromResult(c.Traceroute(trace).Count)),
                ("TracerouteAsync", traceTwice, async c => (await c.TracerouteAsync(trace, 2)).Count),
                ("node Traceroute.Execute", traceTwice, c => Task.FromResult(c.Link.Tool.Traceroute.Execute(trace, 2).Count)),
                ("node Traceroute.ExecuteAsync", traceOnce, async c => (await c.Link.Tool.Traceroute.ExecuteAsync(trace)).Count),
                ("PingMonitorAsync", pingOn, c => Count<ToolPing>(onRow => c.PingMonitorAsync(ping, onRow, CancellationToken.None))),
                ("PingMonitorAsync, count", pingOnce, c => Count<ToolPing>(onRow => c.PingMonitorAsync(ping, 2, onRow))),
                ("node Ping.MonitorAsync", pingOn, c => Count<ToolPing>(onRow => c.Link.Tool.Ping.MonitorAsync(ping, onRow, CancellationToken.None))),
                ("node Ping.MonitorAsync, count", pingOnce, c => Count<ToolPing>(onRow => c.Link.Tool.Ping.MonitorAsync(ping, 2, onRow))),
                ("TracerouteMonitorAsync", traceOn, c => Count<ToolTraceroute>(onRow => c.TracerouteMonitorAsync(trace, onRow, CancellationToken.None))),
                ("node Traceroute.MonitorAsync", traceOn, c => Count<ToolTraceroute>(onRow => c.Link.Tool.Traceroute.MonitorAsync(trace, onRow, CancellationToken.None))),
#if NET8_0_OR_GREATER
                ("PingStreamAsync", pingOn, c => Count(c.PingStreamAsync(ping))),
                ("PingStreamAsync, count", pingOnce, c => Count(c.PingStreamAsync(ping, 2))),
                ("node Ping.StreamAsync", pingOn, c => Count(c.Link.Tool.Ping.StreamAsync(ping))),
                ("node Ping.StreamAsync, count", pingOnce, c => Count(c.Link.Tool.Ping.StreamAsync(ping, 2))),
                ("TracerouteStreamAsync", traceOn, c => Count(c.TracerouteStreamAsync(trace))),
                ("node Traceroute.StreamAsync", traceOn, c => Count(c.Link.Tool.Traceroute.StreamAsync(trace))),
#endif
            };

            foreach (var verb in verbs)
            {
                var fake = Router();
                Assert.AreEqual(1, await verb.Run(fake), verb.Name + ": rows");
                Assert.AreEqual(verb.Expected, string.Join(" ", fake.SentCommands.Single()), verb.Name);
            }
        }

        [TestMethod]
        public void AMissingArgumentIsRefusedAtTheCall_BeforeAnythingIsSent()
        {
            Assert.ThrowsException<ArgumentException>(() => new ToolPingOptions(""));
            Assert.ThrowsException<ArgumentNullException>(() => new ToolPingOptions(null!));
            Assert.ThrowsException<ArgumentException>(() => new ToolTracerouteOptions(""));
            Assert.ThrowsException<ArgumentNullException>(() => new ToolTracerouteOptions(null!));

            var fake = Router();
            Assert.ThrowsException<ArgumentNullException>(() => fake.Ping((ToolPingOptions)null!, 1));
            Assert.ThrowsException<ArgumentNullException>(() => { fake.PingAsync((ToolPingOptions)null!, 1); });
            Assert.ThrowsException<ArgumentNullException>(() => fake.Traceroute((ToolTracerouteOptions)null!));
            Assert.ThrowsException<ArgumentNullException>(() => { fake.TracerouteAsync((ToolTracerouteOptions)null!); });
#if NET8_0_OR_GREATER
            Assert.ThrowsException<ArgumentNullException>(() => fake.PingStreamAsync((ToolPingOptions)null!));
            Assert.ThrowsException<ArgumentNullException>(() => fake.TracerouteStreamAsync((ToolTracerouteOptions)null!));
#endif
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        private static async Task<int> Count<T>(Func<Action<T>, Task> monitor)
        {
            int rows = 0;
            await monitor(_ => Interlocked.Increment(ref rows));
            return rows;
        }

#if NET8_0_OR_GREATER
        private static async Task<int> Count<T>(IAsyncEnumerable<T> stream)
        {
            int rows = 0;
            await foreach (var _ in stream)
                rows++;
            return rows;
        }
#endif
    }
}
