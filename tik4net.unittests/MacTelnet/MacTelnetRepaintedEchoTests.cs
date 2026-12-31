using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.unittests.MacTelnet
{
    /// <summary>
    /// RouterOS 6 repaints the whole line after every typed character, and the repaints share its 64 KiB of unsent output
    /// with the answer (Docs/findings-mactelnet.md 9.6). So the line is typed first and Enter only once its echo is in.
    /// </summary>
    [TestClass]
    [DoNotParallelize]   // reads bounded by a receive timeout against a fake peer
    public class MacTelnetRepaintedEchoTests
    {
        private const string Prompt = "[admin@CHR2] > ";

        // Answers as RouterOS 6 does and returns what the client typed, one entry per datagram. Fails the test when Enter
        // comes while echo is still unacknowledged.
        private static (string Answer, List<string> Typed) Run(string command, bool repaintsEcho, bool echoes = true)
        {
            using (var router = new MacTelnetFakeRouter(8000))
            {
                router.StartPump();
                router.Client.AtShell = true;
                router.Client.RepaintsEcho = repaintsEcho;
                var typed = new List<string>();
                string line = "";
                uint taken = 0, acked = 0, ackedAtEnter = 0, echoedAtEnter = 0;

                Task<string> read = Task.Run(() => router.Client.Terminal.SendCommandAndReadAsync(command, null, CancellationToken.None));
                var sw = Stopwatch.StartNew();
                while (!read.IsCompleted && sw.ElapsedMilliseconds < 15000)
                {
                    if (!router.TryReceive(20, out byte type, out uint counter, out byte[] payload))
                    {
                        router.RetransmitUnacked();
                        continue;
                    }
                    if (type == MacTelnetFakeRouter.PktAck)
                    {
                        acked = Math.Max(acked, counter);
                        router.NoteAck(counter);
                    }
                    if (type != MacTelnetFakeRouter.PktData || payload.Length == 0 || counter < taken)
                        continue;
                    taken = counter + (uint)payload.Length;
                    router.SendAck(taken);
                    string text = Encoding.UTF8.GetString(payload);
                    typed.Add(text);

                    var echo = new StringBuilder();
                    foreach (char c in text.TrimEnd('\r'))
                    {
                        line += c;
                        echo.Append(c).Append('\r').Append(Prompt).Append(line).Append("\x1b[K");
                    }
                    if (text.EndsWith("\r", StringComparison.Ordinal))
                    {
                        ackedAtEnter = acked;
                        echoedAtEnter = router.OutCounter;
                        router.SendData((echoes ? "" : line) + "\r\nCHR2\r\n" + Prompt);
                    }
                    else if (echoes)
                        for (int at = 0; at < echo.Length; at += 1000)
                            router.SendData(echo.ToString(at, Math.Min(1000, echo.Length - at)));
                }
                string answer = read.GetAwaiter().GetResult();
                if (repaintsEcho && echoes)
                    Assert.AreEqual(echoedAtEnter, ackedAtEnter, "Enter was typed while echo was still in the router's buffer");
                return (answer.Trim(), typed);
            }
        }

        [TestMethod]
        public void EnterIsTypedOnceTheEchoIsIn()
        {
            string command = ":put [/system identity get name]";
            var (answer, typed) = Run(command, repaintsEcho: true);

            Assert.AreEqual("CHR2", answer);
            CollectionAssert.AreEqual(new[] { command, "\r" }, typed);
        }

        [TestMethod]
        public void ALineWhoseEchoWouldFillTheBuffer_IsTypedInPieces()
        {
            string command = ":put [/system identity get name]; :local a \"" + new string('z', 500) + "\"";
            var (answer, typed) = Run(command, repaintsEcho: true);

            Assert.AreEqual("CHR2", answer);
            Assert.AreEqual(command + "\r", string.Concat(typed));
            Assert.AreEqual("\r", typed.Last());
            Assert.IsTrue(typed.Max(t => t.Length) * (command.Length + Prompt.Length) < 64 * 1024 && typed.Count > 3,
                string.Join(",", typed.Select(t => t.Length)));
        }

        [TestMethod]
        public void ACancelWhileTyping_ClearsTheLine_AndTypesNoEnter()
        {
            using (var router = new MacTelnetFakeRouter(8000))
            using (var cancel = new CancellationTokenSource())
            {
                router.StartPump();
                router.Client.AtShell = true;
                router.Client.RepaintsEcho = true;
                var typed = new List<string>();
                Task<string> read = Task.Run(() => router.Client.Terminal.SendCommandAndReadAsync(
                    ":put [/system identity get name]", null, cancel.Token));

                var sw = Stopwatch.StartNew();
                uint taken = 0;
                while (sw.ElapsedMilliseconds < 5000 && !typed.Contains("\x03"))
                {
                    if (!router.TryReceive(20, out byte type, out uint counter, out byte[] payload)
                        || type != MacTelnetFakeRouter.PktData || payload.Length == 0 || counter < taken)
                        continue;
                    taken = counter + (uint)payload.Length;
                    router.SendAck(taken);
                    typed.Add(Encoding.UTF8.GetString(payload));
                    cancel.Cancel();   // the line is on the console, its echo is not back
                }

                Assert.IsInstanceOfType(Assert.ThrowsException<AggregateException>(() => read.Wait(5000)).InnerException,
                    typeof(OperationCanceledException));
                CollectionAssert.AreEqual(new[] { ":put [/system identity get name]", "\x03" }, typed);
            }
        }

        [TestMethod]
        public void ASessionThatEndsWhileTheLineIsTyped_IsReportedByTheRead_WithWhatTheRouterSaid()
        {
            using (var router = new MacTelnetFakeRouter(8000))
            {
                router.StartPump();
                router.Client.AtShell = true;
                router.Client.RepaintsEcho = true;
                var typed = new List<string>();
                Task<string> read = Task.Run(() => router.Client.Terminal.SendCommandAndReadAsync(
                    ":put [/system identity get name]", null, CancellationToken.None));

                var sw = Stopwatch.StartNew();
                uint taken = 0;
                while (sw.ElapsedMilliseconds < 6000 && !read.IsCompleted)
                {
                    if (!router.TryReceive(20, out byte type, out uint counter, out byte[] payload)
                        || type != MacTelnetFakeRouter.PktData || payload.Length == 0 || counter < taken)
                        continue;
                    taken = counter + (uint)payload.Length;
                    router.SendAck(taken);
                    typed.Add(Encoding.UTF8.GetString(payload));
                    router.SendData("\r\nWelcome back!\r\n");
                    router.SendEnd();
                }

                var error = Assert.ThrowsException<AggregateException>(() => read.Wait(2000)).InnerException;
                StringAssert.Contains(error.Message, "Welcome back!");
                Assert.AreEqual(1, typed.Count, "Enter went into a session that had ended");
            }
        }

        [TestMethod]
        public void WithoutAnEcho_EnterIsTypedAllTheSame()
        {
            var (answer, typed) = Run(":put [/system identity get name]", repaintsEcho: true, echoes: false);

            Assert.AreEqual("CHR2", answer);
            Assert.AreEqual("\r", typed.Last());
        }

        [TestMethod]
        public void OnRouterOs7_TheLineGoesWithItsEnter()
        {
            string command = ":put [/system identity get name]";
            var (answer, typed) = Run(command, repaintsEcho: false, echoes: false);

            Assert.AreEqual("CHR2", answer);
            CollectionAssert.AreEqual(new[] { command + "\r" }, typed);
        }
    }
}
