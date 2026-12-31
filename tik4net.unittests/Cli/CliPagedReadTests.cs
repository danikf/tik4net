// Nullable-enabled on its own: the test project as a whole is not (see the note in
// Directory.Build.props), but this file implements ITikCommandParameter, whose signature is annotated.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;
using tik4net.Objects;

namespace tik4net.unittests.Cli
{
    /// <summary>
    /// Reading a table in slices instead of one command — the commands that go out, and the rows that come
    /// back. See <see cref="ITikCliPagedReadConnection"/> for why the MAC-layer transports do this by default
    /// and Docs/findings-cli.md §1 for the RouterOS behaviour the command shape has to respect.
    /// </summary>
    [TestClass]
    public class CliPagedReadTests
    {
        // ── The command shape ─────────────────────────────────────────────────
        //
        // These pin argument ORDER, and the reason is that getting it wrong fails silently: RouterOS lets
        // 'where' swallow everything after it, so a 'from=' placed behind the filter is absorbed into the
        // expression and the router answers with the WHOLE table. Measured at 1672 rows where 2 were asked for.

        private static IList<ITikCommandParameter> NoParams() => new List<ITikCommandParameter>();

        // What an unpaged read of the test menu sends: the print, bound to a variable, and its record count.
        private const string CountedProbeRead =
            ":local d [/probe print detail as-value]; :put $d; :put (\"#n=\" . [:len $d] . \"/\" . [:typeof [:find $d [:pick $d 0]]])";

        private static IList<ITikCommandParameter> WithFilter()
            => new List<ITikCommandParameter> { new FakeParam("chain", "prerouting") };

        [TestMethod]
        public void TheRowSelectorFollowsAsValue()
        {
            string cli = CliCommandBuilder.BuildPrint("/ip/firewall/mangle/print", NoParams(), false, "0,1,2");

            Assert.AreEqual(":put [/ip firewall mangle print as-value from=0,1,2]", cli);
        }

        [TestMethod]
        public void TheRowSelectorComesBeforeTheWhereClause()
        {
            string cli = CliCommandBuilder.BuildPrint("/ip/firewall/mangle/print", WithFilter(), false, "0,1");

            int from = cli.IndexOf("from=", StringComparison.Ordinal);
            int where = cli.IndexOf(" where ", StringComparison.Ordinal);
            Assert.IsTrue(from > 0 && where > 0, cli);
            Assert.IsTrue(from < where,
                "'where' consumes what follows it, so a from= behind the filter is silently swallowed and the "
                + "router answers with the whole table: " + cli);
        }

        [TestMethod]
        public void NoSelectorLeavesTheCommandExactlyAsItWas()
        {
            Assert.AreEqual(CliCommandBuilder.BuildPrint("/ip/firewall/mangle/print", NoParams()),
                            CliCommandBuilder.BuildPrint("/ip/firewall/mangle/print", NoParams(), false, null));
        }

        [TestMethod]
        public void TheStatsQueryTakesTheSameSelector()
        {
            string cli = CliCommandBuilder.BuildPrintStats("/ip/firewall/mangle/print", NoParams(), false, "0,1");

            Assert.AreEqual(":put [/ip firewall mangle print stats as-value from=0,1]", cli);
        }

        [TestMethod]
        public void AWindowPicksIdsGuardsTheEmptyCaseAndStatesItsOwnSize()
        {
            string inner = CliCommandBuilder.BuildPrint("/ip/firewall/mangle/print", NoParams(), false,
                CliCommandBuilder.WindowVariable);

            string cli = CliCommandBuilder.BuildPagedWindow("/ip/firewall/mangle/print", inner, 200, 100);

            Assert.AreEqual(
                ":local w [:pick [/ip firewall mangle find] 200 300]; "
                + ":if ([:len $w] > 0) do={ :put [/ip firewall mangle print as-value from=$w] }; "
                + ":put (\"#w=\" . [:len $w])",
                cli);
        }

        [TestMethod]
        public void AFileWindowSelectsItsRowsWithWhereNotFrom()
        {
            // 'print from=' prints the contents of every file it names; the API and an unwindowed print stop at
            // 4095 bytes (7.21.5). A where over the window's ids keeps the router's own rule.
            string inner = CliCommandBuilder.BuildPrint("/file/print", NoParams(), false, CliCommandBuilder.WindowVariable);

            Assert.AreEqual(":put [/file print as-value where ([:typeof [:find $w $\".id\"]]=\"num\")]", inner);
            Assert.IsFalse(inner.Contains("from="), inner);
        }

        [TestMethod]
        public void TheWindowIsTakenFromTheMenuNotTheVerb()
        {
            string cli = CliCommandBuilder.BuildPagedWindow("/ip/firewall/mangle/print", ":put [x]", 0, 10);

            StringAssert.Contains(cli, "[/ip firewall mangle find]");
            Assert.IsFalse(cli.Contains("mangle print find"), cli);
        }

        // ── The MAC-layer loss heuristic stands down for a counted read ─────────

        [TestMethod]
        public void EveryWindowAndTheSingleCommandRead_AreCountedReads_AndNothingAfterThem()
        {
            using (var conn = new PagingCliConnection(rowCount: 5))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;
                conn.LoadList<PagedProbe>().ToList();
                CollectionAssert.AreEqual(new[] { true, true, true }, conn.CountedAtSend,
                    "each window carries its own count: " + string.Join(" | ", conn.Sent));

                conn.CliReadPageSize = 0;
                conn.LoadList<PagedProbe>().ToList();
                Assert.AreEqual(4, conn.CountedAtSend.Count, string.Join(" | ", conn.Sent));
                Assert.IsTrue(conn.CountedAtSend[3], "the single-command read is counted too");

                Assert.IsFalse(conn.CountedReadInFlight, "the heuristic is back once the reads are done");
            }
        }

        [TestMethod]
        public void ARefusedWindow_IsHalvedFromTheRowsItHeld_NotFromThePageSize()
        {
            using (var conn = new PagingCliConnection(rowCount: 1) { RefuseFirstWindow = true })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 100;
                Assert.AreEqual(1, conn.LoadList<PagedProbe>().Count());
                StringAssert.Contains(conn.Sent[1], "find] 0 1]", string.Join(" | ", conn.Sent));
            }
        }

        // ── The loop ──────────────────────────────────────────────────────────

        [TestMethod]
        public void ATableLargerThanThePageIsReadInSlicesAndConcatenatedInOrder()
        {
            using (var conn = new PagingCliConnection(rowCount: 5))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var rows = conn.LoadList<PagedProbe>().ToList();

                Assert.AreEqual(3, conn.Sent.Count, string.Join(" | ", conn.Sent));
                StringAssert.Contains(conn.Sent[0], ":pick [/probe find] 0 2");
                StringAssert.Contains(conn.Sent[2], ":pick [/probe find] 4 6");
                StringAssert.Contains(conn.Sent[0], "from=$w");
                CollectionAssert.AreEqual(new[] { "r0", "r1", "r2", "r3", "r4" },
                    rows.Select(r => r.Name.Value).ToList(), "slices concatenate in table order");
            }
        }

        [TestMethod]
        public void ATableThatFitsInOnePageIsStillReadWithASingleCommand()
        {
            using (var conn = new PagingCliConnection(rowCount: 2))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 5;

                var rows = conn.LoadList<PagedProbe>().ToList();

                Assert.AreEqual(1, conn.Sent.Count,
                    "a table smaller than a page must cost ONE request: " + string.Join(" | ", conn.Sent));
                Assert.AreEqual(2, rows.Count);
            }
        }

        [TestMethod]
        public void PagingOffSendsTheOneCommandItAlwaysDid()
        {
            using (var conn = new PagingCliConnection(rowCount: 5))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 0;

                conn.LoadList<PagedProbe>().ToList();

                CollectionAssert.AreEqual(new[] { CountedProbeRead }, conn.Sent,
                    "off means off: one command for the whole table, counted");
            }
        }

        [TestMethod]
        public void AFilteredReadIsWindowedWithItsFilterInTheFind()
        {
            // The window covers MATCHING rows only, so one row out of 50 costs one request — where an
            // unfiltered window with the filter in its print would have walked all 25 of them.
            using (var conn = new PagingCliConnection(rowCount: 50))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var rows = conn.LoadList<PagedProbe>(new FakeParam("name", "r3")).ToList();

                Assert.AreEqual(1, conn.Sent.Count, string.Join(" | ", conn.Sent));
                StringAssert.Contains(conn.Sent[0], ":pick [/probe find (name=r3)] 0 2");
                CollectionAssert.AreEqual(new[] { "r3" }, rows.Select(r => r.Name.Value).ToList());
            }
        }

        [TestMethod]
        public void AWindowsPrintDoesNotCarryTheFilterAsWell()
        {
            // The filter belongs in the find alone. Left in the print too, a row that stopped matching
            // between the two would make the answer shorter than the window's own '#w=' count — refused as
            // an incomplete response, with no retry path.
            using (var conn = new PagingCliConnection(rowCount: 50))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                conn.LoadList<PagedProbe>(new FakeParam("name", "r3")).ToList();

                Assert.IsFalse(conn.Sent[0].Contains(" where "),
                    "the filter is in the find, not in the print: " + conn.Sent[0]);
            }
        }

        [TestMethod]
        public void AFilteredReadThatSpansPagesWalksOnlyTheMatchingRows()
        {
            // Two matching rows of 50 at a page size of 1: two windows plus the short one that ends the
            // loop, and every offset is an offset into the MATCHES, not into the table.
            using (var conn = new PagingCliConnection(rowCount: 50))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 1;

                var rows = conn.LoadList<PagedProbe>(
                    new FakeParam("name", "r3"), new FakeParam("name", "r7"), new FakeParam("#|", "")).ToList();

                Assert.AreEqual(3, conn.Sent.Count, string.Join(" | ", conn.Sent));
                StringAssert.Contains(conn.Sent[0], ":pick [/probe find ((name=r3 || name=r7))] 0 1");
                StringAssert.Contains(conn.Sent[2], ":pick [/probe find ((name=r3 || name=r7))] 2 3");
                CollectionAssert.AreEqual(new[] { "r3", "r7" }, rows.Select(r => r.Name.Value).ToList());
            }
        }

        [TestMethod]
        public void TheFindClauseIsParenthesisedForEveryShapeTheBuilderEmits()
        {
            // The parentheses are what put the clause in EXPRESSION context, the same grammar 'where' uses.
            // Unparenthesised, RouterOS parses it as the verb's arguments instead: '!(…)' is a syntax error
            // and an unknown field is refused by name. So the shape is pinned, not just the presence.
            foreach (string clause in new[]
                     {
                         "name=ether1", "name!=ether1", "mtu>1000", "name~\"ether\"", "comment",
                         "comment=\"\"", "(chain=prerouting || chain=forward)", "!(chain=prerouting)",
                     })
            {
                string cli = CliCommandBuilder.BuildPagedWindow("/probe/print", ":put [x]", 0, 10, clause);

                StringAssert.Contains(cli, "[/probe find (" + clause + ")]", clause);
            }
        }

        [TestMethod]
        public void AnUnfilteredWindowStillSpellsAPlainFind()
        {
            string cli = CliCommandBuilder.BuildPagedWindow("/probe/print", ":put [x]", 0, 10, null);

            StringAssert.Contains(cli, "[/probe find]");
            Assert.IsFalse(cli.Contains("find ("), "no empty parentheses for an unfiltered read: " + cli);
        }

        [TestMethod]
        public void TheStatsHalfOfATwoQueryReadIsFilteredInItsFindToo()
        {
            // Both halves are windowed by the same code, so an IncludeCliStats entity must get the clause in
            // each find and in neither print — otherwise the two halves window different row sets and the
            // merge lines up by .id against the wrong table.
            using (var conn = new PagingCliConnection(rowCount: 50))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                conn.LoadList<StatsProbe>(new FakeParam("name", "r3")).ToList();

                Assert.AreEqual(2, conn.Sent.Count, string.Join(" | ", conn.Sent));
                Assert.IsTrue(conn.Sent[1].Contains("stats"), "the second query is the stats half: " + conn.Sent[1]);
                foreach (string sent in conn.Sent)
                {
                    StringAssert.Contains(sent, "find (name=r3)");
                    Assert.IsFalse(sent.Contains(" where "), sent);
                }
            }
        }

        [TestMethod]
        public void AMenuThatCannotReportAWindowSizeIsReadInOneCommandInstead()
        {
            // Not every menu can be windowed — a singleton has no 'find' to pick from. Discovering that on
            // the FIRST window means nothing has been returned yet, so the read simply happens the way every
            // read happened before paging existed.
            using (var conn = new PagingCliConnection(rowCount: 5) { OmitMarker = true })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var rows = conn.LoadList<PagedProbe>().ToList();

                Assert.AreEqual(5, rows.Count, "the fallback must return the whole table");
                // Rows without a count could be an answer that lost its end, so one row is tried before giving windows up.
                Assert.AreEqual(3, conn.Sent.Count, string.Join(" | ", conn.Sent));
                Assert.AreEqual(CountedProbeRead, conn.Sent[2], "plain single-command read");
            }
        }

        [TestMethod]
        public void AMenuWhosePrintTakesNoFromIsReadInOneCommandInstead()
        {
            // '/log print' has no 'from=' argument (7.24), so the window line is refused as a parse error. That
            // is the menu saying it cannot be windowed, not the caller's mistake: the read must still happen.
            using (var conn = new PagingCliConnection(rowCount: 5) { WindowRefusal = "bad parameter from (line 1 column 137)" })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var rows = conn.LoadList<PagedProbe>().ToList();

                Assert.AreEqual(5, rows.Count, "the fallback must return the whole table");
                Assert.AreEqual(2, conn.Sent.Count, string.Join(" | ", conn.Sent));
                Assert.AreEqual(CountedProbeRead, conn.Sent[1], "plain single-command read");
            }
        }

        [TestMethod]
        public void AParseErrorInTheFilterIsStillTheCallersError()
        {
            using (var conn = new PagingCliConnection(rowCount: 5) { WindowRefusal = "expected yes or no (line 1 column 62)" })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var ex = Assert.ThrowsException<TikCommandTrapException>(() => conn.LoadList<PagedProbe>().ToList());
                StringAssert.Contains(ex.Message, "expected yes or no");
            }
        }

        [TestMethod]
        public void AMenuFoundUnpageableIsNotProbedAgainOnTheSameConnection()
        {
            using (var conn = new PagingCliConnection(rowCount: 5) { OmitMarker = true })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                conn.LoadList<PagedProbe>().ToList();
                conn.Sent.Clear();
                conn.LoadList<PagedProbe>().ToList();

                CollectionAssert.AreEqual(new[] { CountedProbeRead }, conn.Sent,
                    "the second read must not pay for the discovery again");
            }
        }

        [TestMethod]
        public void ATableThatIsAnExactMultipleOfThePageEndsOnAnEmptyWindow()
        {
            using (var conn = new PagingCliConnection(rowCount: 6))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var rows = conn.LoadList<PagedProbe>().ToList();

                // Four, not three: the loop only learns it is done from a fourth window that comes back
                // empty. That is the one request a row count up front would save, and the price of not
                // paying for one on every small read.
                Assert.AreEqual(4, conn.Sent.Count, string.Join(" | ", conn.Sent));
                Assert.AreEqual(6, rows.Count);
            }
        }

        // ── The count the router states ───────────────────────────────────────
        //
        // A window is never filtered, so '#w=' is the number of records its answer must carry. These are the
        // cases where it does not — rows lost on the way, or a parser that split one — and the read must
        // refuse rather than hand back something that is not the table.

        [TestMethod]
        public void AWindowThatAnswersNoRowsForTheIdsItHeldIsRefused()
        {
            using (var conn = new PagingCliConnection(rowCount: 6) { DropRecordsForOffset = 2 })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                    () => conn.LoadList<PagedProbe>().ToList());

                StringAssert.Contains(ex.Message, "offset 2");
                StringAssert.Contains(ex.Message, "held 1 row(s)", "halved to one row before it is given up");
                StringAssert.Contains(ex.Message, "0 record(s)");
            }
        }

        [TestMethod]
        public void AWindowMissingOneRowIsRefused()
        {
            // The realistic shape of the loss: one row gone from the middle, everything else intact, the
            // answer still well-formed and still ending with the marker.
            using (var conn = new PagingCliConnection(rowCount: 5) { DropOneRecordForOffset = 2 })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                    () => conn.LoadList<PagedProbe>().ToList());

                StringAssert.Contains(ex.Message, "held 1 row(s)", "halved to one row before it is given up");
                StringAssert.Contains(ex.Message, "0 record(s)");
                Assert.IsNotNull(ex.PartialResponse, "the answer that was refused is kept for diagnosis");
            }
        }

        // ── A short window is taken again with half the rows ─────────────────
        //
        // Past about 69 KB of an answer RouterOS drops output when a datagram is lost (Docs/findings-mactelnet.md
        // 9.6). The rows are as long the second time, so the same window again fails the same way; half of it fits.

        [TestMethod]
        [DataRow(Loss.Rows, DisplayName = "rows missing from the middle")]
        [DataRow(Loss.Tail, DisplayName = "the end and its #w= missing")]
        public void AShortWindowIsTakenAgainWithHalfTheRows(Loss loss)
        {
            using (var conn = new PagingCliConnection(rowCount: 20) { MaxRowsPerAnswer = 3, LossShape = loss })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 8;

                var rows = conn.LoadList<PagedProbe>().ToList();

                CollectionAssert.AreEqual(Enumerable.Range(0, 20).Select(i => "r" + i).ToList(),
                    rows.Select(r => r.Name.Value).ToList(), string.Join(" | ", conn.Sent));
                StringAssert.Contains(conn.Sent[0], "find] 0 8");
                StringAssert.Contains(conn.Sent[1], "find] 0 4");
                StringAssert.Contains(conn.Sent[2], "find] 0 2");
                StringAssert.Contains(conn.Sent[3], "find] 2 4", "the rest of the read keeps the size that fits");
                Assert.AreEqual(8, conn.CliReadPageSize, "the caller's setting is not touched");

                conn.Sent.Clear();
                conn.LoadList<PagedProbe>(new FakeParam("name", "r3")).ToList();
                StringAssert.Contains(conn.Sent[0], " 0 8]", "the next read starts at the page size, in windows");
            }
        }

        [TestMethod]
        [DataRow(Loss.Rows)]
        [DataRow(Loss.Tail)]
        [DataRow(Loss.PrintCount)]
        public void AShortLogWindowIsTakenAgainWithHalfTheRows(Loss loss)
        {
            using (var conn = new PagingCliConnection(rowCount: 9) { MaxRowsPerAnswer = 2, LossShape = loss })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 4;

                var names = conn.CreateCommand("/log/print").ExecuteList().Select(r => r.GetResponseField("name")).ToList();

                CollectionAssert.AreEqual(Enumerable.Range(0, 9).Select(i => "r" + i).ToList(), names, string.Join(" | ", conn.Sent));
                Assert.IsTrue(conn.Sent.All(s => s.Contains(":pick")), "never as one command: " + string.Join(" | ", conn.Sent));
            }
        }

        [TestMethod]
        public void AShortLastWindowIsHalvedFromTheRowsItHeld()
        {
            // Five rows in a window of 100: 50 would name the same five again.
            using (var conn = new PagingCliConnection(rowCount: 5) { MaxRowsPerAnswer = 2 })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 100;

                Assert.AreEqual(5, conn.LoadList<PagedProbe>().Count());

                StringAssert.Contains(conn.Sent[1], "find] 0 2", string.Join(" | ", conn.Sent));
            }
        }

        [TestMethod]
        public void AWindowWithARecordCutByTheLossIsTakenAgainWithHalfTheRows()
        {
            // The DSV read refuses a row whose names and values disagree before anything is counted.
            using (var conn = new PagingCliConnection(rowCount: 5) { MaxRowsPerAnswer = 2, LossShape = Loss.CutRecord })
            {
                conn.CliFieldSeparator = "~^~";
                conn.OpenScripted();
                conn.CliReadPageSize = 4;

                var rows = conn.LoadList<PagedProbe>().ToList();

                CollectionAssert.AreEqual(new[] { "r0", "r1", "r2", "r3", "r4" }, rows.Select(r => r.Name.Value).ToList(),
                    string.Join(" | ", conn.Sent));
            }
        }

        [TestMethod]
        public void AShortWindowOfOneRowIsRefused()
        {
            using (var conn = new PagingCliConnection(rowCount: 5) { MaxRowsPerAnswer = 0, LossShape = Loss.Tail })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 4;
                conn.LossFromOffset = 4;

                var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                    () => conn.LoadList<PagedProbe>().ToList());

                StringAssert.Contains(ex.Message, "offset 4");
                StringAssert.Contains(conn.Sent.Last(), "find] 4 5", "halved to one row before it is given up");
            }
        }

        // ── A window selected by 'where' (/log, /file) ───────────────────────
        //
        // Its print skips an id that vanished after the window's 'find', where 'from=' aborts the line: on a full
        // 1000-line /log, five lines logged between the two made a window of 100 ids print 95 rows (7.21.5). The
        // window's '#w=' then over-counts the answer, so the print states its own count.

        [TestMethod]
        public void AWhereWindowCountsTheRowsItPrinted()
        {
            using (var conn = new PagingCliConnection(rowCount: 1))
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                conn.CreateCommand("/log/print").ExecuteList().ToList();

                StringAssert.Contains(conn.Sent[0],
                    ":if ([:len $w] > 0) do={ :local d [/log print detail as-value where ([:typeof [:find $w $\".id\"]]=\"num\")]; :put $d; "
                    + ":put (\"#n=\" . [:len $d]");
            }
        }

        [TestMethod]
        public void ALogWindowWhoseOldestRowRotatedOutIsReadAndTheNextWindowSkipsNothing()
        {
            // The oldest line rotates out of the full log while the first window runs: that window prints one row,
            // and every row after it moved up one place — the next window starts one earlier.
            using (var conn = new PagingCliConnection(rowCount: 5))
            {
                conn.VanishBeforePrint[0] = 1;
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var names = conn.CreateCommand("/log/print").ExecuteList().Select(r => r.GetResponseField("name")).ToList();

                CollectionAssert.AreEqual(new[] { "r1", "r2", "r3", "r4" }, names, string.Join(" | ", conn.Sent));
                StringAssert.Contains(conn.Sent[1], ":pick [/log find] 1 3");
            }
        }

        [TestMethod]
        public void AWhereWindowWhoseRowsAllVanishedIsNotTakenForAPrintWithoutIds()
        {
            using (var conn = new PagingCliConnection(rowCount: 4))
            {
                conn.VanishBeforePrint[0] = 2;
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var names = conn.CreateCommand("/log/print").ExecuteList().Select(r => r.GetResponseField("name")).ToList();

                CollectionAssert.AreEqual(new[] { "r2", "r3" }, names, string.Join(" | ", conn.Sent));
                Assert.IsFalse(conn.Sent.Any(s => s.Contains(":foreach i in=$w")), string.Join(" | ", conn.Sent));
            }
        }

        [TestMethod]
        public void AWhereWindowThatLostARowOnTheWayIsStillRefused()
        {
            // The router printed two rows and says so; one did not arrive. That is a loss, not a rotation.
            using (var conn = new PagingCliConnection(rowCount: 5) { DropOneRecordForOffset = 2 })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                    () => conn.CreateCommand("/log/print").ExecuteList().ToList());

                StringAssert.Contains(ex.Message, "held 1 row(s)", "halved to one row before it is given up");
                StringAssert.Contains(ex.Message, "0 record(s)");
            }
        }

        [TestMethod]
        public void AWindowAnsweringMoreRowsThanItHeldIsRefusedToo()
        {
            // Not a loss but no more trustworthy: a record the parser split in two is a row that does not exist.
            using (var conn = new PagingCliConnection(rowCount: 5) { ExtraRecordForOffset = 0 })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                    () => conn.LoadList<PagedProbe>().ToList());

                StringAssert.Contains(ex.Message, "3 record(s)");
            }
        }

        // ── A menu whose windowed print names no row ──────────────────────────
        //
        // RouterOS 6.49.13 leaves '.id' out of 'print as-value from=' on /system/package and /ip/ipsec/policy,
        // while their unwindowed print carries it. The parser starts a record at each '.id=', so the package's 13
        // rows read as one and the read was refused — on the MAC transports only, since they are the ones that page.

        [TestMethod]
        public void AWindowWhosePrintNamesNoRowIsTakenAgainOneIdAtATime()
        {
            using (var conn = new PagingCliConnection(rowCount: 5) { WindowPrintsNoId = true })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var rows = conn.LoadList<PagedProbe>().ToList();

                CollectionAssert.AreEqual(new[] { "r0", "r1", "r2", "r3", "r4" }, rows.Select(r => r.Name.Value).ToList());
                CollectionAssert.AreEqual(new[] { "*0", "*1", "*2", "*3", "*4" }, rows.Select(r => r.Id).ToList());
                Assert.AreEqual(4, conn.Sent.Count,
                    "the first window once as usual, then every window per row — the menu is remembered: "
                        + string.Join(" | ", conn.Sent));
                StringAssert.Contains(conn.Sent[0], "from=$w");
                Assert.IsTrue(conn.Sent.Skip(1).All(s => s.Contains("from=$i")), string.Join(" | ", conn.Sent));
            }
        }

        [TestMethod]
        public void APerRowReadLeavesTheCursorOut()
        {
            using (var conn = new PagingCliConnection(rowCount: 1) { WindowPrintsNoId = true })
            {
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var row = conn.CreateCommand("/probe/print").ExecuteList().Single();

                Assert.AreEqual("*0", row.GetId());
                Assert.IsFalse(row.Words.ContainsKey(".nextid"), string.Join(";", row.Words.Keys));
            }
        }

        [TestMethod]
        public void APerRowWindowWritesEachIdInFrontOfItsRow()
        {
            string inner = CliCommandBuilder.BuildPrint("/system/package/print", NoParams(), false,
                CliCommandBuilder.RowVariable);
            inner = inner.Substring(":put [".Length, inner.Length - ":put [".Length - 1);

            string cli = CliCommandBuilder.BuildPagedWindowIdPerRow("/system/package/print", inner, 0, 100);

            Assert.AreEqual(":local w [:pick [/system package find] 0 100]; "
                + ":foreach i in=$w do={ :put (\".id=\" . $i . \";\" . [:tostr [/system package print as-value from=$i]]) }; "
                + ":put (\"#w=\" . [:len $w])", cli);
        }

        // ── A row that vanishes under a window ────────────────────────────────
        //
        // A window is 'find' then 'print from=$w'. When an id vanishes between the two — conntrack reaps its
        // own rows constantly — RouterOS aborts the line and answers only 'interrupted': no rows, no '#w=', no
        // error text (measured on 7.24 under churn, Docs/findings-cli.md §1). A whole-table print is not
        // affected; the router snapshots it.

        [TestMethod]
        public void AnInterruptedWindowIsTakenAgain()
        {
            using (var conn = new PagingCliConnection(rowCount: 5))
            {
                conn.InterruptOffsets[2] = 1;
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var rows = conn.LoadList<PagedProbe>().ToList();

                CollectionAssert.AreEqual(new[] { "r0", "r1", "r2", "r3", "r4" }, rows.Select(r => r.Name.Value).ToList());
                Assert.AreEqual(2, conn.Sent.Count(s => s.Contains(":pick [/probe find] 2 4")),
                    "the interrupted window is asked for again: " + string.Join(" | ", conn.Sent));
            }
        }

        [TestMethod]
        public void AnInterruptedFirstWindowDoesNotSwitchPagingOff()
        {
            // The first window is where "this menu has no find" is discovered. An interrupted one is not that,
            // and taking it for that would read this menu unpaged for the rest of the connection — on the MAC
            // layer, exactly the read paging exists to prevent.
            using (var conn = new PagingCliConnection(rowCount: 5))
            {
                conn.InterruptOffsets[0] = 1;
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                Assert.AreEqual(5, conn.LoadList<PagedProbe>().Count());
                conn.Sent.Clear();
                conn.LoadList<PagedProbe>().ToList();

                StringAssert.Contains(conn.Sent[0], ":pick [/probe find] 0 2", "the next read still pages");
            }
        }

        [TestMethod]
        public void AWindowInterruptedEveryTimeIsRefusedAndSaysWhy()
        {
            using (var conn = new PagingCliConnection(rowCount: 5))
            {
                conn.InterruptOffsets[2] = int.MaxValue;
                conn.OpenScripted();
                conn.CliReadPageSize = 2;

                var ex = Assert.ThrowsException<TikConnectionResponseIncompleteException>(
                    () => conn.LoadList<PagedProbe>().ToList());

                StringAssert.Contains(ex.Message, "interrupted");
                StringAssert.Contains(ex.Message, "CliReadPageSize");
            }
        }

        [TestMethod]
        public void ANegativePageSizeIsRefused()
        {
            using (var conn = new PagingCliConnection(rowCount: 1))
            {
                Assert.ThrowsException<ArgumentOutOfRangeException>(() => conn.CliReadPageSize = -1);
            }
        }

        private sealed class FakeParam : ITikCommandParameter
        {
            public FakeParam(string name, string value)
            {
                Name = name;
                Value = value;
                ParameterFormat = TikCommandParameterFormat.Filter;
            }

            public string Name { get; set; }
            public string? Value { get; set; }
            public TikCommandParameterFormat ParameterFormat { get; set; }
        }

        // ── The double ────────────────────────────────────────────────────────

        [TikEntity("/probe")]
        private sealed class PagedProbe
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }
        }

        /// <summary>The same probe menu read through the two-query stats path.</summary>
        [TikEntity("/probe", IncludeCliStats = true)]
        private sealed class StatsProbe
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }
        }

        /// <summary>What a MAC-layer answer that lost output is missing.</summary>
        public enum Loss { Rows, Tail, PrintCount, CutRecord }

        /// <summary>
        /// Answers <c>:len</c> with a row count and every <c>print</c> with the rows its <c>from=</c> names,
        /// so the test can assert on what was asked for as well as on what came back.
        /// </summary>
        private sealed class PagingCliConnection : ScriptedCliConnectionBase
        {
            private readonly int _rowCount;

            /// <summary>An answer of more rows than this loses output, the way <see cref="LossShape"/> says.</summary>
            public int MaxRowsPerAnswer = int.MaxValue;
            public int LossFromOffset;
            public Loss LossShape = Loss.Rows;
            public readonly List<string> Sent = new List<string>();

            /// <summary>Per request in <see cref="Sent"/>: whether the MAC-layer loss heuristic stood down for it.</summary>
            public readonly List<bool> CountedAtSend = new List<bool>();

            public bool CountedReadInFlight => IsCountedReadInFlight;
            public bool OmitMarker;

            /// <summary>The first window is refused by the transport, with the rows it held still in the partial answer.</summary>
            public bool RefuseFirstWindow;

            /// <summary>When set, the whole answer to every window request, as the router refuses one.</summary>
            public string? WindowRefusal;
            public int DropRecordsForOffset = -1;
            public int DropOneRecordForOffset = -1;
            public int ExtraRecordForOffset = -1;

            /// <summary>The window's print leaves '.id' out, as 6.49.13 does on some menus.</summary>
            public bool WindowPrintsNoId;

            /// <summary>Window offset → how many more times it answers 'interrupted', as the router does.</summary>
            public readonly Dictionary<int, int> InterruptOffsets = new Dictionary<int, int>();

            /// <summary>
            /// Window offset → how many of its first ids vanish between its 'find' and its 'print', as the oldest lines
            /// of a full /log rotate out while the window runs. Taken once.
            /// </summary>
            public readonly Dictionary<int, int> VanishBeforePrint = new Dictionary<int, int>();

            /// <summary>The rows that no longer exist.</summary>
            public readonly HashSet<int> Gone = new HashSet<int>();

            public PagingCliConnection(int rowCount)
            {
                _rowCount = rowCount;
                CliFieldSeparator = null;   // scripts the as-value read; the DSV read is CliDsvReadTests
            }

            public void OpenScripted()
                => OpenScripted(_ => Task.FromResult(0), SendAsync,
                    (raw, ct) => Task.FromResult(string.Empty), () => { });

            private Task<string> SendAsync(string cliText, CancellationToken ct)
            {
                // The filter check's question about the menu (FilterValidationTests): this double describes no menu,
                // so the check stands aside, and the counts below are the read's own requests.
                if (cliText.Contains("/console inspect"))
                    return Task.FromResult(string.Empty);
                if (CliFieldSeparator != null && cliText == CliCommandBuilder.BuildDsvProbe(CliFieldSeparator))
                    return Task.FromResult("str");
                Sent.Add(cliText);
                CountedAtSend.Add(IsCountedReadInFlight);

                // The clause is optional and lives INSIDE the find's parentheses, exactly as a filtered
                // window spells it — 'find (name=r3)'. The double honours it, so a filtered read's window
                // holds the ids that match and nothing else, like the router's own find.
                // The clause itself contains parentheses, so the trailing '] <from> <to>]' is what anchors
                // this — a non-greedy clause would stop at the first ')' and answer a WINDOW request with
                // the unpaged shape, which reads as a menu that cannot be paged.
                var pick = Regex.Match(cliText,
                    @":pick \[[^\[\]]*? find(?: \((?<clause>.*)\))?\] (?<from>\d+) (?<to>\d+)\]");
                if (!pick.Success)   // unpaged read: the whole table, counted as the router counts it
                    return Task.FromResult(Rows(0, _rowCount) + ((char)10) + "#n=" + _rowCount + "/num");

                if (RefuseFirstWindow)
                {
                    RefuseFirstWindow = false;
                    throw new TikConnectionResponseIncompleteException("near 64 KiB", 0, ".id=*1;name=r0\n#w=" + _rowCount);
                }
                if (WindowRefusal != null)
                    return Task.FromResult(WindowRefusal);

                int from = int.Parse(pick.Groups["from"].Value);
                int to = int.Parse(pick.Groups["to"].Value);

                if (InterruptOffsets.TryGetValue(from, out int left) && left > 0)
                {
                    InterruptOffsets[from] = left == int.MaxValue ? left : left - 1;
                    return Task.FromResult("interrupted");   // the whole answer: no rows, no marker
                }

                // What 'find (clause)' resolves to, then the slice :pick takes of it.
                var matching = Enumerable.Range(0, _rowCount)
                    .Where(r => !Gone.Contains(r))
                    .Where(r => Matches(r, pick.Groups["clause"].Value))
                    .ToList();
                var ids = matching.Skip(from).Take(Math.Max(0, to - from)).ToList();
                int window = ids.Count;
                bool lossy = from >= LossFromOffset && window > MaxRowsPerAnswer;

                // A window selected by 'where' (/log, /file) binds its print and counts it; a row that vanished after
                // the 'find' is skipped by that print, as RouterOS does, and is gone for every later 'find'.
                if (cliText.Contains("[:find $w $\".id\"]"))
                {
                    if (VanishBeforePrint.TryGetValue(from, out int count))
                    {
                        VanishBeforePrint.Remove(from);
                        foreach (int r in ids.Take(count))
                            Gone.Add(r);
                    }
                    var printedIds = ids.Where(r => !Gone.Contains(r)).ToList();
                    string printedBody = from == DropOneRecordForOffset || (lossy && LossShape == Loss.Rows) ? Rows(printedIds.Skip(1)) : Rows(printedIds);
                    // The count line only when the window asked for one: it is the print bound to '$d'.
                    string countLine = cliText.Contains(":local d [") && !(lossy && LossShape == Loss.PrintCount)
                        ? ((char)10) + "#n=" + printedIds.Count + "/" + (printedIds.Count == 0 ? "nil" : "num")
                        : string.Empty;
                    string counted = window == 0 ? string.Empty : printedBody + countLine + ((char)10);
                    if (lossy && LossShape == Loss.Tail)
                        return Task.FromResult(printedBody);
                    return Task.FromResult(counted + "#w=" + window);
                }

                if (cliText.Contains("to=dsv"))
                {
                    var lines = ids.SelectMany(r => new[] { ".id~^~name", "*" + r + "~^~r" + r }).ToList();
                    if (lossy)
                        lines[lines.Count - 1] = "*" + ids.Last();   // the value line lost its end
                    return Task.FromResult(string.Join("\n", lines) + "\n#w=" + window);
                }
                if (lossy && LossShape == Loss.Tail)
                    return Task.FromResult(Rows(ids.Take(Math.Max(1, window - 1))));

                bool perRow = cliText.Contains(":foreach i in=$w do={");
                string body = from == DropRecordsForOffset ? string.Empty
                    : from == DropOneRecordForOffset || lossy ? Rows(ids.Skip(1))
                    : from == ExtraRecordForOffset ? Rows(ids) + ";.id=*99;name=split"
                    // RouterOS 6.49.13 on /system/package and /ip/ipsec/policy: 'print as-value from=$w' names no
                    // row, and the id-per-row form writes each id in front (the policy row keeps its '.nextid').
                    : WindowPrintsNoId && perRow
                        ? string.Join(((char)10).ToString(), ids.Select(r => ".id=*" + r + ";.nextid=*ffffffff;name=r" + r))
                    : WindowPrintsNoId ? string.Join(";", ids.Select(r => "name=r" + r))
                    : Rows(ids);
                string marker = OmitMarker ? string.Empty : ((char)10) + "#w=" + window;
                return Task.FromResult(body + marker);
            }

            /// <summary>
            /// The clause shapes these tests use: none, <c>name=rN</c>, and <c>(a || b)</c> of those.
            /// </summary>
            private static bool Matches(int row, string clause)
            {
                if (string.IsNullOrEmpty(clause))
                    return true;
                string bare = clause.StartsWith("(") && clause.EndsWith(")")
                    ? clause.Substring(1, clause.Length - 2)
                    : clause;
                return bare.Split(new[] { "||" }, StringSplitOptions.None)
                    .Any(alt => alt.Trim() == "name=r" + row);
            }

            private static string Rows(int first, int lastExclusive)
                => Rows(Enumerable.Range(first, Math.Max(0, lastExclusive - first)));

            private static string Rows(IEnumerable<int> rows)
                => string.Join(";", rows.Select(r => ".id=*" + r + ";name=r" + r));

            protected override void OpenInternal(string host, string user, string password) => OpenScripted();
            protected override void OpenInternal(string host, int port, string user, string password) => OpenScripted();
            protected override Task OpenInternalAsync(string host, string user, string password, CancellationToken cancellationToken = default) { OpenScripted(); return Task.FromResult(0); }
            protected override Task OpenInternalAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default) { OpenScripted(); return Task.FromResult(0); }
        }
    }
}
