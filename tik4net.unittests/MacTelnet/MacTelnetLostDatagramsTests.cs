using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.MacTelnet;

namespace tik4net.unittests.MacTelnet
{
    /// <summary>
    /// Which MAC-Telnet answers that end at a prompt with an unbroken byte counter are condemned for the wide gaps — a
    /// DATA packet arriving more than one datagram past the last byte held — they crossed on the way.
    /// </summary>
    /// <remarks>
    /// Size decides first: RouterOS drops part of its own output only past about 70 KB of an answer (measured on 6.49.13,
    /// 7.21.5 and 7.24.5), and one early lost datagram scores a complete answer as many wide gaps as a short one, so an
    /// answer under <see cref="MacTelnetUdpClient.MinimumCondemnedLength"/> is never condemned (X27, D33). Above it the
    /// measured short answers had 4, 29, 30 and 31 wide gaps, and three keeps a margin below the smallest (D29).
    /// </remarks>
    [TestClass]
    public class MacTelnetLostDatagramsTests
    {
        private const string Prompt = "\r\n[admin@CHR] > ";
        private const string Answer = "#e=1234" + Prompt;
        private const string Command = "/ip address add address=192.168.4.250/24";

        private static string AnswerOf(int length) => new string('x', length - Prompt.Length) + Prompt;

        [TestMethod]
        public void OneWideGap_DoesNotCondemnTheAnswer()
        {
            MacTelnetUdpClient.ThrowIfResponseLostDatagrams(1, Command, AnswerOf(MacTelnetUdpClient.MinimumCondemnedLength));
        }

        [TestMethod]
        public void TwoWideGaps_DoNotCondemnACompleteAnswer()
        {
            MacTelnetUdpClient.ThrowIfResponseLostDatagrams(2, Command, AnswerOf(MacTelnetUdpClient.MinimumCondemnedLength));
        }

        [TestMethod]
        public void ThreeWideGaps_CondemnALargeAnswer()
        {
            string answer = AnswerOf(MacTelnetUdpClient.MinimumCondemnedLength);
            var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                () => MacTelnetUdpClient.ThrowIfResponseLostDatagrams(3, Command + " ", answer));

            Assert.AreEqual(3, ex.LostDatagrams);
            StringAssert.Contains(ex.Message,
                "MAC-Telnet: the router ran a backlog past this client 3 times while answering '" + Command + "'");
            StringAssert.Contains(ex.Message, "The " + answer.Length + " characters received therefore end at a prompt");
        }

        [TestMethod]
        public void ManyWideGaps_DoNotCondemnAShortAnswer()
        {
            // X27: a complete 3 444-character answer refused at three; the measured complete answers scored up to 47.
            MacTelnetUdpClient.ThrowIfResponseLostDatagrams(47, Command, AnswerOf(3444));
            MacTelnetUdpClient.ThrowIfResponseLostDatagrams(3, Command, Answer);
        }

        /// <summary>RouterOS 6 drops or cuts values near 64 KiB and still writes whole counts; it is told by its echo.</summary>
        [TestMethod]
        public void AnAnswerNearTheRouterOs6Limit_IsCondemnedOnlyOnRouterOs6()
        {
            const string window = ":local w [:pick [/log find] 0 100]";
            const string repaint = "\r[admin@CHR2] > :local w\x1b[K \r[admin@CHR2] > :local w ";
            int limit = MacTelnetUdpClient.RouterOs6OutputLimit;
            Assert.IsTrue(MacTelnetUdpClient.EchoIsRepaintedPerCharacter(repaint, window));
            Assert.IsFalse(MacTelnetUdpClient.EchoIsRepaintedPerCharacter("[admin@CHR] > " + window, window));

            MacTelnetUdpClient.ThrowIfValuesMayBeDropped(true, limit - 1, window, "");
            MacTelnetUdpClient.ThrowIfValuesMayBeDropped(false, limit * 3, window, "");
            // A monitor prints as it goes: its answer is long and never in the router's buffer as a whole.
            MacTelnetUdpClient.ThrowIfValuesMayBeDropped(true, limit * 3, ":put [/tool torch interface=ether1 duration=4]", "");
            MacTelnetUdpClient.ThrowIfValuesMayBeDropped(true, limit * 3, "/ping address=192.0.2.1 count=1000", "");
            Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                () => MacTelnetUdpClient.ThrowIfValuesMayBeDropped(true, limit, ":put [/ppp profile print detail as-value]", ""));
            var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                () => MacTelnetUdpClient.ThrowIfValuesMayBeDropped(true, limit, window, "rows"));
            Assert.AreEqual("rows", ex.PartialResponse);
        }

        [TestMethod]
        public void TheFloorIsTheFirstLengthCondemned()
        {
            MacTelnetUdpClient.ThrowIfResponseLostDatagrams(31, Command, AnswerOf(MacTelnetUdpClient.MinimumCondemnedLength - 1));
            Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                () => MacTelnetUdpClient.ThrowIfResponseLostDatagrams(31, Command, AnswerOf(MacTelnetUdpClient.MinimumCondemnedLength)));
        }
    }
}
