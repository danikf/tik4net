using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.integrationtests
{
    /// <summary>
    /// What a read says on every transport, measured on a throwaway row: the CLI family must answer what the API answers.
    /// </summary>
    [TestClass]
    public class CliReadParityTest : TestBase
    {
        private string AddListRow(string comment)
        {
            string name = "t4n-parity-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Connection.CreateCommandAndParameters("/interface/list/add", TikCommandParameterFormat.NameValue, "name", name, "comment", comment)
                .ExecuteScalar();
            return name;
        }

        private void RemoveListRow(string name)
        {
            string id = Connection.CreateCommandAndParameters("/interface/list/print", TikCommandParameterFormat.Filter, "name", name)
                .ExecuteList().Single().GetId();
            Connection.CreateCommandAndParameters("/interface/list/remove", TikCommandParameterFormat.NameValue, ".id", id).ExecuteNonQuery();
        }

        [DataTestMethod]
        [DataRow("no such item")]
        [DataRow("failure: x")]
        [DataRow("syntax error")]
        public void ARowWhoseCommentSoundsLikeAnErrorIsARow(string comment)
        {
            string name = AddListRow(comment);
            try
            {
                var row = Connection.CreateCommandAndParameters("/interface/list/print", TikCommandParameterFormat.Filter, "name", name)
                    .ExecuteList().Single();
                Assert.AreEqual(comment, row.GetResponseField("comment"));
                Assert.AreEqual(comment, Connection.CreateCommandAndParameters("/interface/list/print", TikCommandParameterFormat.Filter, "name", name)
                    .ExecuteScalarOrDefault("(not found)", "comment"));
            }
            finally
            {
                RemoveListRow(name);
            }
        }

        [TestMethod]
        public void HasNoSuchPropertySelectsTheRowsWithNoComment()
        {
            string name = AddListRow("t4n-has-a-comment");
            try
            {
                var command = Connection.CreateCommand("/interface/list/print");
                command.AddParameter("-comment", "", TikCommandParameterFormat.Filter);
                var rows = command.ExecuteList().ToList();
                Assert.IsTrue(rows.All(r => string.IsNullOrEmpty(r.GetResponseFieldOrDefault("comment", null))), "a row with a comment came back");
                Assert.IsFalse(rows.Any(r => r.GetResponseFieldOrDefault("name", null) == name));
            }
            finally
            {
                RemoveListRow(name);
            }
        }

        [TestMethod]
        public void AGenericPrintCarriesTheFieldsTheSummaryLeavesOut()
        {
            var row = Connection.CreateCommand("/interface/print").ExecuteList()
                .First(r => r.GetResponseFieldOrDefault("type", null) == "ether");
            Assert.IsFalse(string.IsNullOrEmpty(row.GetResponseFieldOrDefault("default-name", null)), "default-name");
            Assert.IsFalse(string.IsNullOrEmpty(row.GetResponseFieldOrDefault("mtu", null)), "mtu");
        }

        /// <summary>
        /// Greater and less than, on text, numbers and durations: the console orders no text (RouterOS 7 finds every row, 6
        /// none), so every transport must select the rows the API does.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void AComparisonSelectsTheRowsTheApiSelects()
        {
            string prefix = "t4n-cmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
            {
                foreach (var (name, interval, comment) in new[] { ("a", "5s", "one two"), ("b", "1m", ""), ("c", "1h", "zeta"), ("d", "1d", "5") })
                    api.CreateCommandAndParameters("/system/scheduler/add", TikCommandParameterFormat.NameValue,
                        "name", prefix + name, "interval", interval, "comment", comment, "disabled", "yes").ExecuteScalar();
                try
                {
                    string[] Select(ITikConnection connection, string[] query)
                    {
                        var command = connection.CreateCommand("/system/scheduler/print");
                        foreach (string word in query)
                        {
                            int value = word.IndexOf('=');
                            command.AddParameter(value < 0 ? word : word.Substring(0, value), value < 0 ? null : word.Substring(value + 1),
                                TikCommandParameterFormat.Filter);
                        }
                        return command.ExecuteList().Select(r => r.GetResponseField("name")).Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
                            .Select(n => n.Substring(prefix.Length)).OrderBy(n => n, StringComparer.Ordinal).ToArray();
                    }

                    foreach (var query in new[]
                    {
                        new[] { ">name=" + prefix + "b" }, new[] { "<name=" + prefix + "b" }, new[] { ">name=5" }, new[] { "<name=5" },
                        new[] { ">comment=one" }, new[] { "<comment=one two" }, new[] { "<comment=z z" },
                        new[] { ">interval=1m" }, new[] { "<interval=1m" }, new[] { ">interval=60" }, new[] { "<interval=60" },
                        new[] { ">run-count=0" }, new[] { "<run-count=1" }, new[] { ">owner=a" },
                        new[] { ">name=" + prefix + "b", "#!" }, new[] { "<interval=1h", "#!" },
                        new[] { ">name=" + prefix + "c", "interval=5s", "#|" }, new[] { "disabled=true", "<name=" + prefix + "c", "#&" },
                        new[] { "disabled=yes", ">comment=one", "#&", "#!" }, new[] { ">name=" + prefix + "a", "<interval=1d" },
                    })
                        CollectionAssert.AreEqual(Select(api, query), Select(Connection, query), "?" + string.Join(" ?", query)
                            + ": API " + string.Join(",", Select(api, query)) + ", here " + string.Join(",", Select(Connection, query)));
                }
                finally
                {
                    foreach (var row in api.CreateCommand("/system/scheduler/print").ExecuteList()
                                 .Where(r => r.GetResponseField("name").StartsWith(prefix, StringComparison.Ordinal)).ToList())
                        api.CreateCommandAndParameters("/system/scheduler/remove", TikCommandParameterFormat.NameValue, ".id", row.GetId()).ExecuteNonQuery();
                }
            }
        }

        /// <summary>The change-password nag of an expired password is skipped with one Ctrl-C and nothing typed into it.</summary>
        [TestMethod]
        public void AnExpiredPasswordsNagIsSkipped()
        {
            var type = ResolveConnectionType();
            if (!(Connection is tik4net.Cli.CliConnectionBase))
                Assert.Inconclusive("The nag is a terminal's.");

            string user = "t4n-exp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            const string password = "T4n-Expired-1";
            using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
            {
                string id = api.CreateCommandAndParameters("/user/add", TikCommandParameterFormat.NameValue, "name", user, "group", "full", "password", password).ExecuteScalar();
                try
                {
                    api.CreateCommandAndParameters("/user/expire-password", TikCommandParameterFormat.NameValue, "numbers", user).ExecuteNonQuery();
                    var setup = new TikConnectionSetup(LabAddress(type), user, password) { AllowInvalidCertificate = true };
                    using (var expired = setup.Create(type))
                        Assert.IsFalse(string.IsNullOrEmpty(expired.CreateCommand("/system/identity/print").ExecuteScalar("name")));
                }
                finally
                {
                    api.CreateCommandAndParameters("/user/remove", TikCommandParameterFormat.NameValue, ".id", id).ExecuteNonQuery();
                }
            }
        }

        /// <summary>A key landing inside RouterOS 6's repainted echo: the read still ends, and the next command reads its own answer.</summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void ACancelInsideTheEchoLeavesTheTerminalInStep()
        {
            if (!(Connection is tik4net.Cli.CliConnectionBase))
                Assert.Inconclusive("Ctrl-C is about a terminal.");

            string name = AddListRow("t4n-echo");
            try
            {
                foreach (int afterMs in new[] { 0, 5, 20, 50, 100, 200, 400 })
                {
                    var command = Connection.CreateCommandAndParameters("/interface/list/print", TikCommandParameterFormat.Filter, "name", name, "comment", "t4n-echo");
                    using (var cancel = new System.Threading.CancellationTokenSource(afterMs))
                    {
                        try { ((ITikCommandAsync)command).ExecuteListAsync(cancel.Token).GetAwaiter().GetResult(); }
                        catch (OperationCanceledException) { }
                    }
                    var row = Connection.CreateCommandAndParameters("/interface/list/print", TikCommandParameterFormat.Filter, "name", name)
                        .ExecuteList().Single();
                    Assert.AreEqual(name, row.GetResponseField("name"), "cancel after " + afterMs + " ms");
                }
            }
            finally
            {
                RemoveListRow(name);
            }
        }

        /// <summary>The whole log is read on every transport, as many rows as the API counts give or take what was logged meanwhile.</summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void AWholeLogIsRead()
        {
            var rows = Connection.CreateCommand("/log/print").ExecuteList().ToList();
            int apiCount;
            using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
                apiCount = api.CreateCommand("/log/print").ExecuteList().Count();
            Assert.IsTrue(Math.Abs(rows.Count - apiCount) < 100, $"{rows.Count} rows here, {apiCount} on the API");
            Assert.AreEqual(rows.Count, rows.Select(r => r.GetId()).Distinct().Count(), "a row read twice");
        }

        /// <summary>
        /// Log rows of about 1 kB: a MAC-layer window of 100 of them is past the 69 kB up to which RouterOS 7.21.5 sends an
        /// answer whole across a lost datagram, and is taken again with fewer rows; RouterOS 6 cuts one at 64 KiB and goes silent (Docs/findings-mactelnet.md 9.6).
        /// A windowed read is not a snapshot: a line logged meanwhile rotates the oldest one of a full log out, and one row slips
        /// past the read between two windows. The router is held exclusive, but it logs on its own too, so as many rows may be
        /// missing as were logged after this test's; every row read is whole and in order.
        /// </summary>
        [TestMethod]
        [TestLock(TestLockScope.Router)]
        [TestCategory(TestCategories.AnyRouter)]
        public void ALogOfLongRowsIsRead()
        {
            const int count = 150;
            string tag = "t4n-long-" + Guid.NewGuid().ToString("N").Substring(0, 8) + "-";
            var logged = Enumerable.Range(0, count).Select(i => tag + i + "-" + new string('x', 1000)).ToList();
            using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
            {
                foreach (string message in logged)
                    api.CreateCommandAndParameters("/log/info", "message", message).ExecuteNonQuery();

                var read = Connection.CreateCommand("/log/print").ExecuteList()
                    .Select(r => r.GetResponseFieldOrDefault("message", ""))
                    .Where(m => m.StartsWith(tag)).ToList();
                int loggedSince = api.CreateCommand("/log/print").ExecuteList()
                    .Select(r => r.GetResponseFieldOrDefault("message", ""))
                    .Reverse().TakeWhile(m => !m.StartsWith(tag)).Count();

                CollectionAssert.AreEqual(logged.Where(read.Contains).ToList(), read, "a row was cut, or read out of order");
                Assert.IsTrue(count - read.Count <= loggedSince,
                    read.Count + " of " + count + " rows, and " + loggedSince + " line(s) logged since");
            }
        }

        /// <summary>
        /// One row with a 30 000-character value, selected by a long filter. RouterOS 6 repaints the typed line per character, so
        /// the echo of such a command fills the 64 KiB its MAC-Telnet output shares with the answer, and it cut the value
        /// without an error (Docs/findings-mactelnet.md 9.6).
        /// </summary>
        [DataTestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        [DataRow(80)]
        [DataRow(200)]
        public void ALongValueSelectedByALongFilterIsReadWhole(int filterLength)
        {
            string name = "t4n-big-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string comment = new string('q', filterLength);
            string source = string.Concat(Enumerable.Range(0, 30000 / 6).Select(i => "x" + i.ToString("D5")));
            using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
            {
                string id = api.CreateCommandAndParameters("/system/script/add", "name", name, "comment", comment, "source", source).ExecuteScalar();
                try
                {
                    var row = Connection.CreateCommandAndParameters("/system/script/print", TikCommandParameterFormat.Filter,
                        "name", name, "comment", comment).ExecuteList().Single();
                    Assert.AreEqual(source, row.GetResponseField("source"));
                }
                finally
                {
                    api.CreateCommandAndParameters("/system/script/remove", TikCommandParameterFormat.NameValue, ".id", id).ExecuteNonQuery();
                }
            }
        }

        /// <summary>The same unformatted parameter through a scalar and through a list is the same filter.</summary>
        [TestMethod]
        public void AnUnformattedParameterOfAScalarPrintIsAFilter()
        {
            string name = AddListRow("t4n-scalar");
            try
            {
                Assert.AreEqual("t4n-scalar", Connection.CreateCommandAndParameters("/interface/list/print", "name", name).ExecuteScalar("comment"));
            }
            finally
            {
                RemoveListRow(name);
            }
        }

        [TestMethod]
        public void ASingletonAnswersAGenericPrint()
            => Assert.IsFalse(string.IsNullOrEmpty(Connection.CreateCommand("/system/identity/print").ExecuteScalar("name")));

        [TestMethod]
        public void AVerbTheLibraryHasNoShapeForAnswersItsValue()
        {
            string ids = Connection.CreateCommand("/interface/find").ExecuteScalarOrDefault(null);
            StringAssert.StartsWith(ids ?? "(none)", "*");
        }
    }
}
