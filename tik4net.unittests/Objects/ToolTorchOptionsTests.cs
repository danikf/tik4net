// ToolTorchOptionsTests.cs — ToolTorchOptions: which words each option sends, and that every torch verb, on the mapper and on
// the TikLink node, sends them.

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
    public class ToolTorchOptionsTests
    {
        private static readonly TimeSpan Window = TimeSpan.FromSeconds(1);

        private static TikFakeConnection Router()
            => new TikFakeConnection().WithResponse(r => r.First() == "/tool/torch", new ITikSentence[]
            {
                new TikFakeReSentence(new Dictionary<string, string> { ["src-address"] = "192.0.2.1", ["tx"] = "1000" }),
                new TikFakeDoneSentence(),
            });

        private static string[] Sent(ToolTorchOptions options)
        {
            var fake = Router();
            fake.Torch(options, Window);
            return fake.SentCommands.Single().Skip(1).ToArray();
        }

        [TestMethod]
        public void OnlyWhatIsSetIsSent()
        {
            CollectionAssert.AreEqual(new[] { "=interface=ether1" }, Sent(new ToolTorchOptions("ether1")));
            CollectionAssert.AreEqual(new[] { "=interface=ether1", "=port=443", "=ip-protocol=tcp" },
                Sent(new ToolTorchOptions("ether1") { Port = 443, IpProtocol = "tcp" }));
        }

        [TestMethod]
        public void EveryOptionHasItsWord()
            => CollectionAssert.AreEqual(
                new[]
                {
                    "=interface=ether1", "=src-address=192.0.2.0/24", "=dst-address=198.51.100.1", "=src-address6=fe80::/10",
                    "=dst-address6=2001:db8::/32", "=port=winbox", "=ip-protocol=udp", "=mac-protocol=any", "=vlan-id=10",
                    "=dscp=0", "=cpu=any",
                },
                Sent(new ToolTorchOptions("ether1")
                {
                    SrcAddress = "192.0.2.0/24", DstAddress = "198.51.100.1", SrcAddress6 = "fe80::/10", DstAddress6 = "2001:db8::/32",
                    Port = TikValue<int>.FromWire("winbox"), IpProtocol = "udp", MacProtocol = "any", VlanId = 10, Dscp = 0,
                    Cpu = ToolTorchOptions.Any,
                }));

        [TestMethod]
        public void PerFlowAsksForEveryFlow_AndCanBeNarrowed()
        {
            CollectionAssert.AreEqual(
                new[] { "=interface=ether1", "=src-address=0.0.0.0/0", "=dst-address=0.0.0.0/0", "=src-address6=::/0", "=dst-address6=::/0", "=port=any", "=ip-protocol=any" },
                Sent(ToolTorchOptions.PerFlow("ether1")));

            var narrowed = ToolTorchOptions.PerFlow("ether1");
            narrowed.Port = 53;
            CollectionAssert.Contains(Sent(narrowed), "=port=53");
            CollectionAssert.Contains(Sent(ToolTorchOptions.PerFlow("ether1")), "=port=any", "each call gives options of its own");
        }

        [TestMethod]
        public void AnInterfaceIsRequired()
        {
            Assert.ThrowsException<ArgumentException>(() => new ToolTorchOptions(""));
            Assert.ThrowsException<ArgumentException>(() => ToolTorchOptions.PerFlow(""));
            Assert.ThrowsException<ArgumentNullException>(() => new ToolTorchOptions(null!));
            Assert.ThrowsException<ArgumentNullException>(() => ToolTorchOptions.PerFlow(null!));
        }

        [TestMethod]
        public async Task EveryVerbSendsTheOptions()
        {
            var options = new ToolTorchOptions("ether1") { Port = 443 };
            var expected = new[] { "/tool/torch", "=interface=ether1", "=port=443" };
            var verbs = new Dictionary<string, Func<TikFakeConnection, Task<int>>>
            {
                ["Torch"] = c => Task.FromResult(c.Torch(options, Window).Count),
                ["TorchAsync"] = async c => (await c.TorchAsync(options, Window)).Count,
                ["TorchMonitorAsync"] = c => Count(onRow => c.TorchMonitorAsync(options, onRow, CancellationToken.None)),
                ["node Execute"] = c => Task.FromResult(c.Link.Tool.Torch.Execute(options, Window).Count),
                ["node ExecuteAsync"] = async c => (await c.Link.Tool.Torch.ExecuteAsync(options, Window)).Count,
                ["node MonitorAsync"] = c => Count(onRow => c.Link.Tool.Torch.MonitorAsync(options, onRow, CancellationToken.None)),
#if NET8_0_OR_GREATER
                ["TorchStreamAsync"] = c => Count(c.TorchStreamAsync(options)),
                ["node StreamAsync"] = c => Count(c.Link.Tool.Torch.StreamAsync(options)),
#endif
            };

            foreach (var verb in verbs)
            {
                var fake = Router();
                Assert.AreEqual(1, await verb.Value(fake), verb.Key + ": rows");
                CollectionAssert.AreEqual(expected, fake.SentCommands.Single().ToArray(), verb.Key);
            }
        }

        [TestMethod]
        public async Task AMonitorTakesTheInterfaceAlone()
        {
            foreach (var monitor in new Func<TikFakeConnection, Action<ToolTorch>, Task>[]
                     {
                         (c, onRow) => c.TorchMonitorAsync("ether1", onRow, CancellationToken.None),
                         (c, onRow) => c.Link.Tool.Torch.MonitorAsync("ether1", onRow, CancellationToken.None),
                     })
            {
                var fake = Router();
                Assert.AreEqual(1, await Count(onRow => monitor(fake, onRow)));
                CollectionAssert.AreEqual(new[] { "/tool/torch", "=interface=ether1" }, fake.SentCommands.Single().ToArray());
            }
        }

        [TestMethod]
        public void AMissingArgumentIsRefusedAtTheCall_BeforeAnythingIsSent()
        {
            var fake = Router();
            Assert.ThrowsException<ArgumentNullException>(() => fake.Torch((ToolTorchOptions)null!, Window));
            Assert.ThrowsException<ArgumentNullException>(() => { fake.TorchAsync((ToolTorchOptions)null!, Window); });
            Assert.ThrowsException<ArgumentNullException>(() => { fake.TorchMonitorAsync((ToolTorchOptions)null!, _ => { }, CancellationToken.None); });
            Assert.ThrowsException<ArgumentNullException>(() => { fake.TorchMonitorAsync("ether1", null!, CancellationToken.None); });
            Assert.ThrowsException<ArgumentException>(() => { fake.TorchMonitorAsync("", _ => { }, CancellationToken.None); });
#if NET8_0_OR_GREATER
            Assert.ThrowsException<ArgumentNullException>(() => fake.TorchStreamAsync((ToolTorchOptions)null!));
#endif
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        private static async Task<int> Count(Func<Action<ToolTorch>, Task> monitor)
        {
            int rows = 0;
            await monitor(_ => Interlocked.Increment(ref rows));
            return rows;
        }

#if NET8_0_OR_GREATER
        private static async Task<int> Count(IAsyncEnumerable<ToolTorch> stream)
        {
            int rows = 0;
            await foreach (var _ in stream)
                rows++;
            return rows;
        }
#endif
    }
}
