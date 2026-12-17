#nullable enable
// TikServicePortTests.cs — a port the router reports, with the service name it gives a port it knows. The forms are the
// ones the lab router printed on 2026-12-17 (7.25.3): torch over the binary API, REST and Telnet print
// "8291 (winbox)", "3986 (winbox-old)", "6667"; WinBox native the number alone; a 7.x connection's ports are bare.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;
using tik4net.Objects.Tool;
using tik4net.Testing;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class TikServicePortTests
    {
        [DataTestMethod]
        [DataRow("8291 (winbox)", 8291, "winbox")]
        [DataRow("3986 (winbox-old)", 3986, "winbox-old")]
        [DataRow("3987 (winbox-old-tls)", 3987, "winbox-old-tls")]
        [DataRow("5678 (discovery)", 5678, "discovery")]
        [DataRow("6667", 6667, null)]
        [DataRow("0", 0, null)]
        [DataRow("65535", 65535, null)]
        public void ThePortAndItsNameAreRead(string word, int number, string? name)
        {
            var port = TikServicePort.Parse(word);
            Assert.AreEqual(number, port.Number);
            Assert.AreEqual(name, port.Name);
            Assert.AreEqual(word, port.ToString(), "written back as the router prints it");
        }

        [TestMethod]
        public void ThePortIsThePort_WithOrWithoutItsName()
        {
            // The API's "8291 (winbox)" and WinBox native's 8291 are one port.
            Assert.AreEqual(TikServicePort.Parse("8291 (winbox)"), TikServicePort.Parse("8291"));
            Assert.IsTrue(TikServicePort.Parse("8291 (winbox)") == (TikServicePort)8291);
            Assert.AreEqual(TikServicePort.Parse("8291").GetHashCode(), TikServicePort.Parse("8291 (winbox)").GetHashCode());
            Assert.IsTrue(TikServicePort.Parse("23 (telnet)") < TikServicePort.Parse("8291"));
            Assert.AreEqual(8291, (int)TikServicePort.Parse("8291 (winbox)"));
        }

        [DataTestMethod]
        [DataRow("winbox")]
        [DataRow("65536")]
        [DataRow("-1")]
        [DataRow("8291 winbox")]
        [DataRow("8291 ()")]
        [DataRow("8291 (win box)")]
        [DataRow("8291 (winbox")]
        [DataRow("(winbox)")]
        [DataRow("80-90")]
        [DataRow(" ")]
        public void NotAPortIsRefused(string word)
        {
            Assert.IsFalse(TikServicePort.TryParse(word, out _), word);
            Assert.ThrowsException<FormatException>(() => TikServicePort.Parse(word), word);
        }

        [TestMethod]
        public void ANumberOutOfRangeIsRefused()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new TikServicePort(65536));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new TikServicePort(-1, "x"));
            Assert.IsNull(new TikServicePort(80, "").Name, "an empty name is no name");
        }

        [TestMethod]
        public void ATorchFlowsPorts_CarryTheirNames_AndAFlowWithoutPortsHasNone()
        {
            var connection = new TikFakeConnection()
                .WithResponse(cmd => cmd.FirstOrDefault() == "/tool/torch",
                    _ => new ITikSentence[]
                    {
                        new TikFakeReSentence(new Dictionary<string, string>
                        {
                            ["src-address"] = "192.168.4.31", ["src-port"] = "50700", ["dst-address"] = "192.168.4.236",
                            ["dst-port"] = "8291 (winbox)", ["ip-protocol"] = "tcp",
                        }),
                        new TikFakeReSentence(new Dictionary<string, string>
                        {
                            ["src-address"] = "192.168.4.31", ["dst-address"] = "192.168.4.236", ["ip-protocol"] = "icmp",
                        }),
                        new TikFakeDoneSentence(),
                    });

            var rows = connection.Torch("ether1", TimeSpan.FromSeconds(1));
            Assert.AreEqual(8291, rows[0].DstPort.Value!.Value.Number);
            Assert.AreEqual("winbox", rows[0].DstPort.Value!.Value.Name);
            Assert.AreEqual(50700, rows[0].SrcPort.Value!.Value.Number);
            Assert.IsNull(rows[0].SrcPort.Value!.Value.Name);
            Assert.AreEqual(TikFieldState.Absent, rows[1].DstPort.State, "an icmp flow has no ports");
        }

        [TestMethod]
        public void AConnectionsPortsAreRead()
        {
            var connection = new TikFakeConnection()
                .WithResponse(cmd => cmd.FirstOrDefault() == "/ip/firewall/connection/print",
                    _ => new ITikSentence[]
                    {
                        new TikFakeReSentence(new Dictionary<string, string>
                        {
                            [".id"] = "*573", ["protocol"] = "tcp", ["src-address"] = "192.168.4.31", ["src-port"] = "59595",
                            ["dst-address"] = "192.168.4.236", ["dst-port"] = "8291", ["reply-src-port"] = "8291",
                            ["reply-dst-port"] = "59595",
                        }),
                        new TikFakeDoneSentence(),
                    });

            var row = connection.LoadAll<FirewallConnection>().Single();
            Assert.AreEqual(59595, row.SrcPort.Value);
            Assert.AreEqual(8291, row.DstPort.Value);
            Assert.AreEqual(8291, row.ReplySrcPort.Value);
            Assert.AreEqual(59595, row.ReplyDstPort.Value);
        }
    }
}
