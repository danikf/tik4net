// ApiCommandWireShapeTests.cs — the sentence each Execute* method of ApiCommand writes, and the answers the
// command-layer review changes on purpose later.
//
// Characterisation tests: they pin today's behaviour, including the asymmetry X4. A later fix shows up here as an
// assertion changed in its own commit (X3: D10 moved the three bounded-read pins below). The transport-neutral command's half of the same method set
// is GenericCommandShapeTests.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;
using tik4net.Connection;

namespace tik4net.unittests.Api
{
    [TestClass]
    [DoNotParallelize]   // a fake peer answers within a receive timeout
    public class ApiCommandWireShapeTests
    {
        private const string TestUser = "admin";
        private const string TestPassword = "secret";

        private static string ExtractTag(IEnumerable<string> words)
            => words.Single(w => w.StartsWith(TikSpecialProperties.Tag + "=", StringComparison.Ordinal))
                    .Substring((TikSpecialProperties.Tag + "=").Length);

        /// <summary>
        /// Logs in, runs <paramref name="act"/>, answers the one command it sends with <paramref name="reply"/>
        /// and returns that command's words, <c>.tag</c> removed. With <paramref name="connectionSurvives"/>
        /// false the reply ends the session and the client sends no <c>/quit</c>.
        /// </summary>
        private static List<string> Exchange(Action<ApiConnection> act, Action<FakeRouterServer, string> reply,
            bool connectionSurvives = true)
        {
            using var server = new FakeRouterServer();
            List<string> command = null;
            var serverTask = Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence();                       // login
                server.WriteSentence("!done");

                command = server.ReadSentence();
                while (command[0] == "/console/inspect")     // a filtered print asks for the menu's fields first
                {
                    Done(server, ExtractTag(command));
                    command = server.ReadSentence();
                }
                reply(server, ExtractTag(command));
                if (!connectionSurvives)
                    return;

                server.ReadSentence();                       // /quit
                server.WriteSentence("!fatal", "=message=session terminated on request");
            });

            using (var connection = new ApiConnection(false))
            {
                connection.Open("127.0.0.1", server.Port, TestUser, TestPassword);
                act(connection);
                if (connectionSurvives)
                    connection.Close();
            }

            Assert.IsTrue(serverTask.Wait(5000));
            return command.Where(w => !w.StartsWith(TikSpecialProperties.Tag + "=", StringComparison.Ordinal)).ToList();
        }

        private static void Done(FakeRouterServer server, string tag)
            => server.WriteSentence("!done", $"{TikSpecialProperties.Tag}={tag}");

        private static void OneRowThenDone(FakeRouterServer server, string tag)
        {
            server.WriteSentence("!re", $"{TikSpecialProperties.Tag}={tag}", "=name=a");
            Done(server, tag);
        }

        private static ITikCommand Command(ApiConnection connection, string commandText)
            => connection.CreateCommandAndParameters(commandText, "name", "a", "comment", "b");

        private static void AssertWords(List<string> actual, params string[] expected)
            => CollectionAssert.AreEqual(expected, actual, "sent: " + string.Join(" ", actual));

        // ── What each method writes ───────────────────────────────────────────

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ExecuteNonQuery_WritesNameValueWords(bool async)
        {
            var words = Exchange(c =>
            {
                var cmd = Command(c, "/ip/address/set");
                if (async) cmd.ExecuteNonQueryAsync().GetAwaiter().GetResult();
                else cmd.ExecuteNonQuery();
            }, Done);

            AssertWords(words, "/ip/address/set", "=name=a", "=comment=b");
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ExecuteScalar_WritesNameValueWords(bool async)
        {
            var words = Exchange(c =>
            {
                var cmd = Command(c, "/system/script/run");
                if (async) cmd.ExecuteScalarAsync().GetAwaiter().GetResult();
                else cmd.ExecuteScalar();
            }, (s, tag) => s.WriteSentence("!done", $"{TikSpecialProperties.Tag}={tag}", "=ret=x"));

            AssertWords(words, "/system/script/run", "=name=a", "=comment=b");
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ExecuteScalarOfAField_AddsAProplistWord(bool async)
        {
            var words = Exchange(c =>
            {
                var cmd = Command(c, "/ip/address/print");
                if (async) cmd.ExecuteScalarAsync("name").GetAwaiter().GetResult();
                else cmd.ExecuteScalar("name");
            }, OneRowThenDone);

            AssertWords(words, "/ip/address/print", "?name=a", "?comment=b", "=.proplist=name");
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void AScalarPrintNamingPrintsOwnArgument_KeepsItsArguments(bool async)
        {
            var words = Exchange(c =>
            {
                var cmd = c.CreateCommandAndParameters("/ip/address/print", "count-only", "");
                if (async) cmd.ExecuteScalarAsync().GetAwaiter().GetResult();
                else cmd.ExecuteScalar();
            }, (s, tag) => s.WriteSentence("!done", $"{TikSpecialProperties.Tag}={tag}", "=ret=3"));

            AssertWords(words, "/ip/address/print", "=count-only=");
        }

        [DataTestMethod]
        [DataRow("ExecuteSingleRow")]
        [DataRow("ExecuteSingleRowOrDefault")]
        [DataRow("ExecuteList")]
        [DataRow("ExecuteSingleRowAsync")]
        [DataRow("ExecuteSingleRowOrDefaultAsync")]
        [DataRow("ExecuteListAsync")]
        public void TheReads_WriteFilterWords(string method)
        {
            var words = Exchange(c =>
            {
                var cmd = Command(c, "/ip/address/print");
                switch (method)
                {
                    case "ExecuteSingleRow": cmd.ExecuteSingleRow(); break;
                    case "ExecuteSingleRowOrDefault": cmd.ExecuteSingleRowOrDefault(); break;
                    case "ExecuteList": cmd.ExecuteList().ToList(); break;
                    case "ExecuteSingleRowAsync": cmd.ExecuteSingleRowAsync().GetAwaiter().GetResult(); break;
                    case "ExecuteSingleRowOrDefaultAsync": cmd.ExecuteSingleRowOrDefaultAsync().GetAwaiter().GetResult(); break;
                    case "ExecuteListAsync": cmd.ExecuteListAsync().GetAwaiter().GetResult(); break;
                }
            }, OneRowThenDone);

            AssertWords(words, "/ip/address/print", "?name=a", "?comment=b");
        }

        /// <summary>
        /// A filter with a NULL value is the bare query word — the property is set, it is not, a stack operator — as REST,
        /// the CLI and the client-side query stack read it; an EMPTY value is still the comparison with the empty string.
        /// </summary>
        [TestMethod]
        public void ANullFilterValue_IsTheBareQueryWord()
        {
            var words = Exchange(c =>
            {
                var cmd = c.CreateCommand("/interface/print");
                cmd.AddParameter("comment", null, TikCommandParameterFormat.Filter);
                cmd.AddParameter("-comment", null, TikCommandParameterFormat.Filter);
                cmd.AddParameter("#|", null, TikCommandParameterFormat.Filter);
                cmd.AddParameter("name", "", TikCommandParameterFormat.Filter);
                cmd.AddParameter("?type", null);
                cmd.ExecuteList().ToList();
            }, OneRowThenDone);

            AssertWords(words, "/interface/print", "?comment", "?-comment", "?#|", "?name=", "?type");
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ExecuteListWithFields_WritesOneCommaJoinedProplistWord(bool async)
        {
            // X5: one word, as the transport-neutral command sends it.
            var words = Exchange(c =>
            {
                var cmd = Command(c, "/ip/address/print");
                if (async) cmd.ExecuteListAsync(new[] { "name", "address" }).GetAwaiter().GetResult();
                else cmd.ExecuteList("name", "address").ToList();
            }, Done);

            AssertWords(words, "/ip/address/print", "?name=a", "?comment=b", "=.proplist=name,address");
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ACallersOwnProplistWithoutAFormat_IsTheFieldList(bool async)
        {
            // X13: a .proplist is the field list whatever its format, never a filter on a property named .proplist.
            var words = Exchange(c =>
            {
                var cmd = c.CreateCommand("/interface/print");
                cmd.AddParameter(TikSpecialProperties.Proplist, "name");
                if (async) cmd.ExecuteListAsync().GetAwaiter().GetResult();
                else cmd.ExecuteList().ToList();
            }, OneRowThenDone);

            AssertWords(words, "/interface/print", "=.proplist=name");
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ExecuteListWithFields_RefusesACallersOwnProplist(bool async)
        {
            // X5: refused before anything is sent, with the message the transport-neutral command uses.
            using var server = new FakeRouterServer();
            var serverTask = Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence();                       // login
                server.WriteSentence("!done");

                server.ReadSentence();                       // /quit: the command never left the client
                server.WriteSentence("!fatal", "=message=session terminated on request");
            });

            using (var connection = new ApiConnection(false))
            {
                connection.Open("127.0.0.1", server.Port, TestUser, TestPassword);
                var cmd = connection.CreateCommand("/ip/address/print");
                cmd.AddParameter(TikSpecialProperties.Proplist, "comment");

                var ex = Assert.ThrowsException<ArgumentException>(() =>
                {
                    if (async) cmd.ExecuteListAsync(new[] { "name" }).GetAwaiter().GetResult();
                    else cmd.ExecuteList("name").ToList();
                });
                StringAssert.Contains(ex.Message, "already has a .proplist parameter");
                Assert.IsFalse(cmd.IsRunning);
                connection.Close();
            }

            Assert.IsTrue(serverTask.Wait(5000));
        }

        [TestMethod]
        public void ExecuteWithCallback_WritesNameValueWords()
        {
            var words = Exchange(c =>
            {
                var run = Command(c, "/interface/listen").ExecuteWithCallbackAsync(_ => { });
                Assert.IsTrue(run.Ended(TimeSpan.FromSeconds(5)), "the callback command never ended");
            }, Done);

            AssertWords(words, "/interface/listen", "=name=a", "=comment=b");
        }

        [TestMethod]
        public void ExecuteListUntilDone_WritesNameValueWords()
        {
            var words = Exchange(c => Command(c, "/tool/ping").ExecuteListUntilDone(TimeSpan.FromSeconds(5)).ToList(), Done);

            AssertWords(words, "/tool/ping", "=name=a", "=comment=b");
        }

        // ── Answers the review changes on purpose ─────────────────────────────

        // D18 (strict): ExecuteScalar() with no target reads a row with one value field (other than .id / .tag).

        private static void AnswerRow(FakeRouterServer s, string tag, params string[] words)
        {
            s.WriteSentence(new[] { "!re", $"{TikSpecialProperties.Tag}={tag}" }.Concat(words).ToArray());
            Done(s, tag);
        }

        [TestMethod]
        public void ExecuteScalar_OnAMultiFieldRow_ThrowsUnexpectedResponseNamingTheFields()
        {
            Exchange(c =>
                {
                    var ex = Assert.ThrowsException<TikCommandUnexpectedResponseException>(
                        () => c.CreateCommand("/interface/print").ExecuteScalar());
                    StringAssert.Contains(ex.Message, "the row has 2 (name, mtu)");
                    StringAssert.Contains(ex.Message, "ExecuteScalar(target)");
                },
                (s, tag) => AnswerRow(s, tag, "=name=a", "=mtu=1500"));
        }

        [TestMethod]
        public void ExecuteScalarOrDefault_OnAMultiFieldRow_Throws()
        {
            Exchange(c => Assert.ThrowsException<TikCommandUnexpectedResponseException>(
                    () => c.CreateCommand("/interface/print").ExecuteScalarOrDefault("x")),
                (s, tag) => AnswerRow(s, tag, "=name=a", "=mtu=1500"));
        }

        [TestMethod]
        public void ExecuteScalar_OnTheIdAndOneField_ReadsTheField()
        {
            Exchange(c => Assert.AreEqual("a", c.CreateCommand("/interface/print").ExecuteScalar()),
                (s, tag) => AnswerRow(s, tag, "=.id=*1", "=name=a"));
        }

        [TestMethod]
        public void ExecuteScalar_OnTheIdAlone_ReadsTheId()
        {
            Exchange(c => Assert.AreEqual("*1", c.CreateCommand("/interface/print").ExecuteScalar()),
                (s, tag) => AnswerRow(s, tag, "=.id=*1"));
        }

        [TestMethod]
        public void ExecuteScalarAsync_OnAMultiFieldRow_Throws()
        {
            Exchange(c => Assert.ThrowsException<TikCommandUnexpectedResponseException>(
                    () => ((ITikCommandAsync)c.CreateCommand("/interface/print")).ExecuteScalarAsync().GetAwaiter().GetResult()),
                (s, tag) => AnswerRow(s, tag, "=name=a", "=mtu=1500"));
        }

        [TestMethod]
        public void ExecuteListUntilDone_Trap_ThrowsTheClassifiedTrapException()
        {
            // D10: "no such item" is TikNoSuchItemException through TikTrapClassifier, as on every other read.
            Exchange(c => Assert.ThrowsException<TikNoSuchItemException>(
                    () => c.CreateCommand("/tool/traceroute").ExecuteListUntilDone().ToList()),
                (s, tag) =>
            {
                s.WriteSentence("!trap", $"{TikSpecialProperties.Tag}={tag}", "=message=no such item");
                Done(s, tag);
            });
        }

        [TestMethod]
        public void ExecuteListUntilDone_Fatal_ThrowsTikCommandFatalException()
        {
            // D10: inside the tik4net hierarchy, as a lost connection is on every other read.
            Exchange(c => Assert.ThrowsException<TikCommandFatalException>(
                    () => c.CreateCommand("/tool/traceroute").ExecuteListUntilDone().ToList()),
                (s, tag) =>
                {
                    s.WriteSentence("!fatal", "=message=router going down");
                    s.CloseClientConnection();
                },
                connectionSurvives: false);
        }

        [TestMethod]
        public void AddParameterAndValues_RefusesAnUnpairedLastName()
        {
            // X7: refused before anything is sent, so no exchange is needed.
            using var connection = new ApiConnection(false);
            var cmd = connection.CreateCommand("/ip/address/print");
            var ex = Assert.ThrowsException<ArgumentException>(() => cmd.AddParameterAndValues("name", "a", "comment"));

            StringAssert.Contains(ex.Message, "'comment'");
            Assert.AreEqual(0, cmd.Parameters.Count);
        }

        [TestMethod]
        public void CreateCommandAndParameters_RefusesAnUnpairedLastName()
        {
            using var connection = new ApiConnection(false);
            var ex = Assert.ThrowsException<ArgumentException>(
                () => connection.CreateCommandAndParameters("/ip/address/print", "name", "a", "comment"));

            StringAssert.Contains(ex.Message, "'comment'");
        }

        [TestMethod]
        public void ExecuteListWithDuration_Trap_ThrowsAbortCarryingTheClassifiedTrap()
        {
            // D10: the documented abort, with the classified trap as its InnerException.
            Exchange(c => Assert.IsInstanceOfType(Assert.ThrowsException<TikCommandAbortException>(
                    () => c.CreateCommand("/tool/torch").ExecuteListWithDuration(TimeSpan.FromSeconds(30)).ToList())
                    .InnerException, typeof(TikNoSuchItemException)),
                (s, tag) =>
                {
                    s.WriteSentence("!trap", $"{TikSpecialProperties.Tag}={tag}", "=message=no such item");
                    Done(s, tag);
                });
        }
    }
}
