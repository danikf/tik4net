using System.Collections.Generic;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.unittests.MacTelnet
{
    /// <summary>
    /// A MAC-Telnet close of a session whose login never reached the prompt — cancelled, refused, timed out — ends the
    /// session without typing <c>/quit</c>: the console is at its login or start-up then, <c>/quit</c> is read as a login
    /// name, and a RouterOS 6.49 console closed there stops serving new sessions (findings-routeros-6.md, problem 10).
    /// </summary>
    [TestClass]
    [DoNotParallelize]   // a fake router on loopback UDP
    public class MacTelnetCloseBeforePromptTests
    {
        private static (List<byte> Types, List<string> Typed) Close(bool atShell)
        {
            using (var router = new MacTelnetFakeRouter(1000))
            {
                router.Client.AtShell = atShell;
                router.Client.TryCloseSession();
                var types = new List<byte>();
                var typed = new List<string>();
                while (router.TryReceive(300, out byte type, out uint _, out byte[] payload))
                {
                    types.Add(type);
                    if (type == MacTelnetFakeRouter.PktData) typed.Add(Encoding.UTF8.GetString(payload));
                }
                return (types, typed);
            }
        }

        [TestMethod]
        public void ACloseBeforeThePrompt_EndsTheSession_TypingNothing()
        {
            var (types, typed) = Close(atShell: false);
            CollectionAssert.AreEqual(new string[0], typed);
            CollectionAssert.Contains(types, MacTelnetFakeRouter.PktEnd);
        }

        [TestMethod]
        public void ACloseAtThePrompt_TypesQuit_ThenEndsTheSession()
        {
            var (types, typed) = Close(atShell: true);
            CollectionAssert.AreEqual(new[] { "/quit" + tik4net.Cli.CliTerminalText.Enter }, typed);
            CollectionAssert.Contains(types, MacTelnetFakeRouter.PktEnd);
        }
    }
}
