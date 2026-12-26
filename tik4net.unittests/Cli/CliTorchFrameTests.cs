using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;
using tik4net.Connection;

namespace tik4net.unittests.Cli
{
    /// <summary>
    /// The freeze-frame torch output (<c>freeze-frame-interval</c> + <c>proplist</c>, RouterOS 7) read by
    /// <see cref="CliTorchParser.ParseTorchFrame"/>: every flow the frame lists is a row, as over the binary API. The frames
    /// are live Telnet captures from 7.25.3 (2026-12-17), the link-local addresses replaced by placeholders of the same length.
    /// </summary>
    [TestClass]
    public class CliTorchFrameTests
    {
        private const string Footer = "-- [Q quit|D dump|C-z pause]";
        private const string Columns =
            "Columns: SRC-ADDRESS, SRC-PORT, DST-ADDRESS, DST-PORT, IP-PROTOCOL, TX, RX, TX-PACKETS, RX-PACKETS";

        // Ports with a service name make the router left-align the port columns; an icmp / icmpv6 flow has no ports and
        // the router leaves those cells blank.
        private static readonly string[] WideFrame =
        {
            "SRC-ADDRESS               SRC-PORT          DST-ADDRESS      DST-PORT          IP-PROTOCOL  TX      RX       TX-PACKETS  RX-PACKETS",
            "192.168.4.31                                192.168.4.236                      icmp         592bps  592bps            1           1",
            "192.168.4.31              61315             192.168.4.236    23 (telnet)       tcp          0bps    0bps              0           0",
            "192.168.4.238             5678 (discovery)  255.255.255.255  5678 (discovery)  udp          0bps    1568bps           0           1",
            "fe80::abb:ccff:fedd:eeff  5678 (discovery)  ff02::1          5678 (discovery)  udp          0bps    1728bps           0           1",
            "fe80::123:4567:89ab:cdef                    ff02::16                           icmpv6       0bps    0bps              0           0",
        };

        // Short ports: the router right-aligns a bare port under its header.
        private static readonly string[] NarrowFrame =
        {
            "SRC-ADDRESS   SRC-PORT  DST-ADDRESS    DST-PORT     IP-PROTOCOL  TX    RX       TX-PACKETS  RX-PACKETS",
            "192.168.4.31     57537  192.168.4.236  23 (telnet)  tcp          0bps  0bps              0           0",
            "192.168.4.57      8001  224.0.0.7      8001         udp          0bps  1920bps           0           1",
        };

        // As the router sends it: the footer first, the frame two seconds later, the footer after it.
        private static string Output(params string[] frame)
            => "\r" + Footer + "\r\r\n" + Columns + "\r\n\r\n" + string.Join("\r\n\r\n", frame) + "\r\n" + Footer + "\r";

        private static Dictionary<string, string> Row(IList<TikRecordSentence> rows, string protocol, string srcAddress)
            => rows.Select(r => r.Words.ToDictionary(w => w.Key, w => w.Value))
                .Single(w => w["ip-protocol"] == protocol && w["src-address"] == srcAddress);

        [TestMethod]
        public void EveryFlowIsARow_ThoseWithoutPortsIncluded()
        {
            var rows = CliTorchParser.ParseTorchFrame(Output(WideFrame));
            Assert.AreEqual(5, rows.Count, string.Join(" | ", rows.Select(r => r.Words["ip-protocol"])));
        }

        /// <summary>A frame longer than the screen ends with another footer. Read as a flow, it gave the ports "quit|D" and "pause|down]".</summary>
        [TestMethod]
        public void TheFooterOfAFrameLongerThanTheScreen_IsNoRow()
        {
            var rows = CliTorchParser.ParseTorchFrame(Output(WideFrame).Replace("pause]", "pause|down]"));
            Assert.AreEqual(5, rows.Count, string.Join(" | ", rows.Select(r => string.Join(",", r.Words.Values))));
        }

        [TestMethod]
        public void AFlowWithoutPorts_HasNoPortFields_AsOverTheApi()
        {
            var icmp = Row(CliTorchParser.ParseTorchFrame(Output(WideFrame)), "icmp", "192.168.4.31");
            Assert.IsFalse(icmp.ContainsKey("src-port"));
            Assert.IsFalse(icmp.ContainsKey("dst-port"));
            Assert.AreEqual("192.168.4.236", icmp["dst-address"]);
            Assert.AreEqual("592", icmp["tx"]);
            Assert.AreEqual("592", icmp["rx"]);
            Assert.AreEqual("1", icmp["tx-packets"]);
            Assert.AreEqual("1", icmp["rx-packets"]);

            var icmpv6 = Row(CliTorchParser.ParseTorchFrame(Output(WideFrame)), "icmpv6", "fe80::123:4567:89ab:cdef");
            Assert.AreEqual("ff02::16", icmpv6["dst-address"]);
            Assert.IsFalse(icmpv6.ContainsKey("src-port"));
        }

        [TestMethod]
        public void APortKeepsItsServiceName_AsTheApiPrintsIt()
        {
            var rows = CliTorchParser.ParseTorchFrame(Output(WideFrame));
            var tcp = Row(rows, "tcp", "192.168.4.31");
            Assert.AreEqual("61315", tcp["src-port"]);
            Assert.AreEqual("23 (telnet)", tcp["dst-port"]);
            var discovery = Row(rows, "udp", "fe80::abb:ccff:fedd:eeff");
            Assert.AreEqual("5678 (discovery)", discovery["src-port"]);
            Assert.AreEqual("5678 (discovery)", discovery["dst-port"]);
            Assert.AreEqual("ff02::1", discovery["dst-address"]);
            Assert.AreEqual("1728", discovery["rx"]);
        }

        [TestMethod]
        public void RightAlignedPorts_ReadUnderTheirHeader()
        {
            var rows = CliTorchParser.ParseTorchFrame(Output(NarrowFrame));
            Assert.AreEqual(2, rows.Count);
            var tcp = Row(rows, "tcp", "192.168.4.31");
            Assert.AreEqual("57537", tcp["src-port"]);
            Assert.AreEqual("23 (telnet)", tcp["dst-port"]);
            Assert.AreEqual("0", tcp["tx"]);
            var udp = Row(rows, "udp", "192.168.4.57");
            Assert.AreEqual("8001", udp["src-port"]);
            Assert.AreEqual("8001", udp["dst-port"]);
            Assert.AreEqual("224.0.0.7", udp["dst-address"]);
            Assert.AreEqual("1920", udp["rx"]);
            Assert.AreEqual("1", udp["rx-packets"]);
        }

        [TestMethod]
        public void OnlyTheLastFrameIsRead()
        {
            string output = Output(NarrowFrame) + "\r\n" + Columns + "\r\n\r\n" + string.Join("\r\n\r\n", WideFrame) + "\r\n" + Footer + "\r";
            Assert.AreEqual(5, CliTorchParser.ParseTorchFrame(output).Count);
        }

        [TestMethod]
        public void AFrameWithNoFlows_HasNoRows()
        {
            Assert.AreEqual(0, CliTorchParser.ParseTorchFrame(Output(NarrowFrame[0])).Count);
            Assert.AreEqual(0, CliTorchParser.ParseTorchFrame("\r" + Footer + "\r").Count);
        }
    }
}
