// RawCommandErrorTests.cs — what a raw pass-through does when the router answers with an error.
//
// CreateRawCommand and CallCommandSync are the ADO-level and low-level halves of one promise: a command in
// the transport's own language, sent unchanged. They disagreed about failure. Measured over Telnet against
// a live router, one bad command gave three answers:
//
//     CallCommandSync("/interface prnt")                 -> TikNoSuchCommandException
//     CreateRawCommand("/interface prnt").ExecuteList()  -> no throw, 0 rows
//     CreateRawCommand("/interface prnt").ExecuteScalar() -> no throw, value = the error text
//
// The last is the worst shape there is: "bad command name prnt (line 1 column 12)" handed back as a
// successful return value, to be assigned to a variable and used. The middle one reports an empty table for
// a command that never ran.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;

namespace tik4net.unittests.Cli
{
    [TestClass]
    public class RawCommandErrorTests
    {
        private sealed class RecordingCliConnection : ScriptedCliConnectionBase
        {
            public RecordingCliConnection() { CliFieldSeparator = null; }   // scripts the as-value read; the DSV read is CliDsvReadTests

            public readonly List<string> Sent = new List<string>();
            public string Reply = string.Empty;

            public void OpenScripted()
                => OpenScripted(_ => Task.FromResult(0),
                    (cliText, ct) => { Sent.Add(cliText); return Task.FromResult(Reply); },
                    (rawBytes, ct) => Task.FromResult(string.Empty),
                    () => { });

            protected override void OpenInternal(string host, string user, string password) => OpenScripted();
            protected override void OpenInternal(string host, int port, string user, string password) => OpenScripted();
            protected override Task OpenInternalAsync(string host, string user, string password, CancellationToken cancellationToken = default) { OpenScripted(); return Task.FromResult(0); }
            protected override Task OpenInternalAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default) { OpenScripted(); return Task.FromResult(0); }
        }

        // The router's actual wording, from a live Telnet session.
        private const string RouterError = "bad command name prnt (line 1 column 12)";

        private static RecordingCliConnection OpenConnection(string reply)
        {
            var conn = new RecordingCliConnection { Reply = reply };
            conn.OpenScripted();
            return conn;
        }

        // ── A translated action that the console could not parse ───────────────

        /// <summary>
        /// The console names a wrong path by where its parse stopped (<c>/no such export</c> over Telnet, 7.25.3), which is
        /// none of the phrases of <c>TikTrapClassifier</c>, so the command reported success. A script's own output under
        /// <c>run</c> may end the same way and stays output.
        /// </summary>
        [TestMethod]
        public void AnActionTheConsoleCannotParse_Throws_ButRunsOutputDoesNot()
        {
            using (var conn = OpenConnection("bad parameter such (line 1 column 9)"))
            {
                var ex = Assert.ThrowsException<TikCommandTrapException>(
                    () => conn.CreateCommandAndParameters("/no/such/export", "file", "x").ExecuteNonQuery());
                StringAssert.Contains(ex.Message, "bad parameter such");
                conn.CreateCommandAndParameters("/system/script/run", TikSpecialProperties.Id, "*1").ExecuteNonQuery();
            }
        }

        // ── A raw command that failed says so, on every Execute shape ─────────

        [TestMethod]
        public void RawExecuteScalarRaisesTheRouterError()
        {
            using (var conn = OpenConnection(RouterError))
            {
                Assert.ThrowsException<TikNoSuchCommandException>(
                    () => conn.CreateRawCommand("/interface prnt").ExecuteScalar(),
                    "the error text must not become the return value");
            }
        }

        [TestMethod]
        public void RawExecuteListRaisesTheRouterError()
        {
            using (var conn = OpenConnection(RouterError))
            {
                Assert.ThrowsException<TikNoSuchCommandException>(
                    () => conn.CreateRawCommand("/interface prnt").ExecuteList().ToList(),
                    "an empty list is indistinguishable from an empty table; the command never ran");
            }
        }

        [TestMethod]
        public void RawExecuteNonQueryRaisesTheRouterError()
        {
            using (var conn = OpenConnection(RouterError))
            {
                Assert.ThrowsException<TikNoSuchCommandException>(
                    () => conn.CreateRawCommand("/interface prnt").ExecuteNonQuery());
            }
        }

        [TestMethod]
        public void TheLowLevelCallAgrees()
        {
            // The other half of the same promise, asserted side by side so the two cannot drift apart again.
            using (var conn = OpenConnection(RouterError))
            {
                Assert.ThrowsException<TikNoSuchCommandException>(
                    () => conn.CallCommandSync("/interface prnt").ToList());
            }
        }

        // A parse error none of the classifier's phrases names: the whole answer is one line ending
        // "(line N column M)" (findings-cli §10). Measured on 7.24.5 over Telnet and the WinBox terminal, for a
        // boolean compared with 'false' inside ':put [ … ]'.
        private const string UnclassifiedParseError = "expected yes or no (line 1 column 44)";
        private const string ScriptWithAParseError = ":put [:len [/interface find where disabled=false]]";

        [TestMethod]
        public void RawExecuteScalarRaisesAParseErrorTheClassifierDoesNotName()
        {
            using (var conn = OpenConnection(UnclassifiedParseError))
            {
                var ex = Assert.ThrowsException<TikCommandTrapException>(
                    () => conn.CreateRawCommand(ScriptWithAParseError).ExecuteScalar());
                StringAssert.Contains(ex.Message, UnclassifiedParseError);
            }
        }

        [TestMethod]
        public void RawExecuteScalarOrDefaultRaisesAParseErrorTheClassifierDoesNotName()
        {
            using (var conn = OpenConnection(UnclassifiedParseError))
            {
                Assert.ThrowsException<TikCommandTrapException>(
                    () => conn.CreateRawCommand(ScriptWithAParseError).ExecuteScalarOrDefault());
            }
        }

        [TestMethod]
        public void RawExecuteNonQueryRaisesAParseErrorTheClassifierDoesNotName()
        {
            using (var conn = OpenConnection(UnclassifiedParseError))
            {
                Assert.ThrowsException<TikCommandTrapException>(
                    () => conn.CreateRawCommand(ScriptWithAParseError).ExecuteNonQuery());
            }
        }

        [TestMethod]
        public void AParseErrorLineInsideLongerOutputIsNotTheWholeAnswer()
        {
            // The rule is the WHOLE answer being one such line; a script that prints several lines, one of which
            // happens to end the same way, is output.
            const string output = "first\nsecond (line 1 column 2)";
            using (var conn = OpenConnection(output))
            {
                Assert.AreEqual(output,
                    conn.CreateRawCommand(":put \"first\"; :put \"second (line 1 column 2)\"").ExecuteScalar());
            }
        }

        // ── …and a raw command that worked is left alone ──────────────────────

        [TestMethod]
        public void RawOutputThatIsNotAnErrorIsReturnedUnchanged()
        {
            using (var conn = OpenConnection("MikroTik"))
            {
                Assert.AreEqual("MikroTik",
                    conn.CreateRawCommand(":put [/system identity get name]").ExecuteScalar());
            }
        }

        [TestMethod]
        public void RawAsValueOutputStillParsesIntoRecords()
        {
            using (var conn = OpenConnection(".id=*1;name=ether1;mtu=1500"))
            {
                var rows = conn.CreateRawCommand(":put [/interface print as-value]").ExecuteList().ToList();

                Assert.AreEqual(1, rows.Count);
                Assert.AreEqual("ether1", rows[0].GetResponseField("name"));
            }
        }

        [TestMethod]
        public void EmptyOutputIsNotAnError()
        {
            // A command that legitimately prints nothing — the common case for a write — must not be read as
            // a failure just because there is no output to inspect.
            using (var conn = OpenConnection(""))
            {
                conn.CreateRawCommand("/ip/address/set numbers=0 comment=x").ExecuteNonQuery();
                Assert.AreEqual(0, conn.CreateRawCommand(":put [/interface print as-value]")
                                       .ExecuteList().Count());
            }
        }

        [TestMethod]
        public void OutputThatMerelyMentionsAnErrorWordIsNotAnError()
        {
            // The argument against parsing errors out of arbitrary raw output is false positives, and this is
            // the shape that would produce one: a legitimate value containing the word. It must survive.
            using (var conn = OpenConnection("failure-count"))
            {
                Assert.AreEqual("failure-count",
                    conn.CreateRawCommand(":put [/interface get 0 name]").ExecuteScalar());
            }
        }
    }
}
