using System.Diagnostics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.unittests.Cli;

namespace tik4net.unittests.MacTelnet
{
    /// <summary>
    /// A MAC-Telnet command read over loopback UDP against <see cref="MacTelnetFakeRouter"/>, for what only a datagram
    /// carrier has: a lost datagram, a router that never acknowledges, a <c>PKT_END</c> while the session is idle. The
    /// read cases every terminal shares are in <see cref="TerminalReadTableTests"/>.
    /// </summary>
    [TestClass]
    [DoNotParallelize]   // reads bounded by a receive timeout against a fake peer
    public class MacTelnetCommandReadTests
    {
        private const string Prompt = TerminalReadFixture.Prompt;
        private const string First = ":put [/system identity get name]";
        private const string Second = ":put [/system clock get time]";

        private static TerminalReadFixture.MacTelnetFixture Fixture(RouterScript script, int timeoutMs)
            => (TerminalReadFixture.MacTelnetFixture)TerminalReadFixture.Create(TerminalCarrier.MacTelnet, script, timeoutMs);

        private static RouterScript TwoCommands()
            => RouterScript.Answer((0, First + "\r\nCHR2\r\n" + Prompt))
                .Then((0, Second + "\r\n12:00:00\r\n" + Prompt));

        [TestMethod]
        public void ALostCommandDatagram_IsResent_AndAnswered()
        {
            // The router's ACK for the command never comes: the pump resends the datagram after the retransmit
            // interval, the router takes the copy, and the read gets its answer inside the deadline.
            using (var f = Fixture(TwoCommands(), 10000))
            {
                Assert.AreEqual("CHR2", f.Client.Terminal.SendCommandAndReadAsync(First, null, CancellationToken.None).GetAwaiter().GetResult().Trim());
                f.DropOnce = Second + "\r";

                string answer = f.Client.Terminal.SendCommandAndReadAsync(Second, null, CancellationToken.None).GetAwaiter().GetResult();

                Assert.AreEqual("12:00:00", answer.Trim());
                Assert.AreEqual(1, f.Dropped);
            }
        }

        [TestMethod]
        public void ACommandTheRouterNeverAcknowledges_IsASessionClosed_BeforeTheDeadline()
        {
            const int TimeoutMs = 15000;
            using (var f = Fixture(TwoCommands(), TimeoutMs))
            {
                // The first exchange gives the session its first ACK, which the retransmit waits for.
                f.Client.Terminal.SendCommandAndReadAsync(First, null, CancellationToken.None).GetAwaiter().GetResult();
                f.NeverAcknowledge = Second + "\r";
                var sw = Stopwatch.StartNew();

                var ex = Assert.ThrowsException<TikConnectionSessionClosedException>(
                    () => f.Client.Terminal.SendCommandAndReadAsync(Second, null, CancellationToken.None).GetAwaiter().GetResult());

                Assert.IsTrue(sw.ElapsedMilliseconds < TimeoutMs / 2, sw.ElapsedMilliseconds + " ms: the read waited for the deadline");
                StringAssert.Contains(ex.Message, Second);
                Assert.IsTrue(f.Dropped > 1, "the command was resent: " + f.Dropped);
            }
        }

        [TestMethod]
        public void APktEndWhileIdle_RefusesTheNextCommand_BeforeItIsWritten()
        {
            using (var f = Fixture(TwoCommands(), 10000))
            {
                f.Client.Terminal.SendCommandAndReadAsync(First, null, CancellationToken.None).GetAwaiter().GetResult();
                f.Router.SendEnd();
                Thread.Sleep(300);   // the pump takes it

                var ex = Assert.ThrowsException<TikConnectionReceiveTimeoutException>(
                    () => f.Client.Terminal.SendCommandAndReadAsync(Second, null, CancellationToken.None).GetAwaiter().GetResult());

                StringAssert.Contains(ex.Message, "did not run");
                Assert.AreEqual(1, f.Inputs.Count, "the command was written into the ended session");
            }
        }

        /// <summary>
        /// An end the pump takes between the write and the read's start is the read's: the command loop starts its read
        /// after the send's <c>await</c>, and on a loaded machine the pump takes the router's immediate answer and
        /// <c>PKT_END</c> first. Taken as an end from before the read, it was never reported and the uncounted prompt
        /// settled into an answer (<see cref="TerminalReadTableTests.X5_ACloseWithAnUncountedPrompt_IsReportedAsClosed"/>,
        /// MacTelnet, red once in CI). The test plays that order: send, let the pump take both, then begin the read.
        /// </summary>
        [TestMethod]
        public void AnEndThePumpTakesBeforeTheReadStarts_IsTheReadsEnd()
        {
            using (var f = Fixture(RouterScript.Answer((0, First + "\r\nCHR2\r\n" + Prompt)).EndingWithTheLastChunk(), 10000))
            {
                var carrier = (tik4net.Cli.ICliConsoleCarrier)f.Client;
                carrier.DiscardResidue(beforeCommand: true);
                carrier.ThrowIfEnded(First);
                carrier.SendAsync(carrier.Encoding.GetBytes(First + carrier.Enter), CancellationToken.None).GetAwaiter().GetResult();

                // The end goes out ahead of its chunk, so once the prompt is in the buffer the pump has taken the end too.
                var sw = Stopwatch.StartNew();
                while (!carrier.PeekResidue().Contains(Prompt) && sw.ElapsedMilliseconds < 5000)
                    Thread.Sleep(5);
                Assert.IsTrue(carrier.PeekResidue().Contains(Prompt), "the router's answer never reached the pump");

                var read = carrier.BeginRead(tik4net.Cli.CliReadKind.Command);
                bool endSeen = false, ended = false;
                for (int look = 0; look < 3 && !ended; look++)
                {
                    var poll = read.PollAsync(false, 0, CancellationToken.None).GetAwaiter().GetResult();
                    endSeen |= poll.EndSeen;
                    ended |= poll.Ended;
                }

                Assert.IsTrue(endSeen, "the end was taken as one from before the read");
                Assert.IsTrue(ended, "the end was never reported");
            }
        }

        // ── A RoMON relay whose agent session the router ends (PKT_END) ──────

        private static void RelayTo(TerminalReadFixture.MacTelnetFixture f, string target)
            => typeof(tik4net.MacTelnet.MacTelnetUdpClient)
                .GetField("_romonTarget", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(f.Client, target);

        [TestMethod]
        public void APktEndDuringARelayedCommand_IsTheRelaysEnd()
        {
            using (var f = Fixture(RouterScript.Answer((0, First + "\r\nCH")).ThenEnd(100), 10000))
            {
                RelayTo(f, "AA:BB:CC:DD:EE:FF");

                Assert.ThrowsException<TikRomonRelayEndedException>(
                    () => f.Client.Terminal.SendCommandAndReadAsync(First, null, CancellationToken.None).GetAwaiter().GetResult());
            }
        }

        /// <summary>
        /// T1, the one prologue: a relay that ended while the connection was idle stops a key before it is sent, as it stops
        /// a command, and as on the PTY. The key would otherwise be typed into the agent's own shell.
        /// </summary>
        [TestMethod]
        public void ResidueShowingTheRelayEnded_StopsAKeyBeforeItIsSent()
        {
            var script = RouterScript.Answer((0, "\r\n[admin@CHR2] <SAFE> "));
            script.Residue = "\r\nWelcome back!\r\n" + Prompt;
            using (var f = Fixture(script, 10000))
            {
                RelayTo(f, "AA:BB:CC:DD:EE:FF");

                var ex = Assert.ThrowsException<TikRomonRelayEndedException>(
                    () => f.Client.Terminal.SendRawAndReadAsync(new byte[] { 0x18 }, CancellationToken.None).GetAwaiter().GetResult());

                Assert.IsFalse(ex.CommandMayHaveRun, "the key was not sent");
                Assert.AreEqual(0, f.Inputs.Count, "the key was typed into the agent's shell");
            }
        }

        /// <summary>
        /// A control key's read the relay's end came during returns its text, as on the PTY (a control key need not end at
        /// a prompt), and the next write is refused rather than sent into the ended session.
        /// </summary>
        [TestMethod]
        public void APktEndDuringARelayedControlKey_ReturnsItsText_AndRefusesTheNextCommand()
        {
            var script = RouterScript.Answer((0, "\r\nsafe mode taken")).ThenEnd(100).Then((0, First + "\r\nCHR2\r\n" + Prompt));
            using (var f = Fixture(script, 10000))
            {
                RelayTo(f, "AA:BB:CC:DD:EE:FF");
                var sw = Stopwatch.StartNew();

                string answer = f.Client.Terminal.SendRawAndReadAsync(new byte[] { 0x18 }, CancellationToken.None).GetAwaiter().GetResult();

                StringAssert.Contains(answer, "safe mode taken");
                Assert.IsTrue(sw.ElapsedMilliseconds < 5000, sw.ElapsedMilliseconds + " ms: the read waited for the deadline");
                var ex = Assert.ThrowsException<TikConnectionReceiveTimeoutException>(
                    () => f.Client.Terminal.SendCommandAndReadAsync(First, null, CancellationToken.None).GetAwaiter().GetResult());
                StringAssert.Contains(ex.Message, "did not run");
                Assert.AreEqual(1, f.Inputs.Count, "the command was written into the ended session");
            }
        }
    }
}
