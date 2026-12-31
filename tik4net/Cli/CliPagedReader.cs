using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;
using tik4net.Diagnostics;

namespace tik4net.Cli
{
    /// <summary>
    /// The counted and windowed print reads: a table read one window of rows at a time where the read may be
    /// windowed, otherwise as one counted command, each answer checked against the router's own count of it, as
    /// JSON, DSV or as-value. <see cref="RunPrintQueryAsync"/> picks between the two. One
    /// per connection; what it learns about the router lives in <see cref="CliRouterKnowledge"/>.
    /// </summary>
    internal sealed class CliPagedReader
    {
        private readonly ICliCommandHost _host;
        private readonly CliCountedReads _countedReads;

        internal CliPagedReader(ICliCommandHost host, CliCountedReads countedReads)
        {
            _host = host;
            _countedReads = countedReads;
        }

        // Whether this read is written as DSV: a separator is set, the router takes it, the read is not on the JSON
        // path, and the menu is not one read one id at a time (RouterOS 6 only).
        private bool UsesDsv(TikCommandDescriptor descriptor, bool wantJson)
            => _host.Knowledge.DsvInForce
               && !(wantJson && _host.Knowledge.Features.SerializeJson != false)
               && !_host.Knowledge.MenuFacts.WindowPrintsNoId.Contains(descriptor.CommandText);

        /// <summary>
        /// Whether this read may be windowed. Paging is an optimisation for reading a whole table, and
        /// several shapes of read are not that.
        /// </summary>
        /// <remarks>
        /// <para>A read that names a row (<c>.id</c>) must not be windowed: the window is taken over the
        /// menu's id list and the caller's selector is applied inside it, so the row is simply absent from
        /// every window that does not contain it and the read fails with <c>no such item</c> — measured, 18
        /// tests on the MAC-Telnet leg.</para>
        /// <para>The JSON path is windowed too. Its <c>:serialize</c> discovery happens on the FIRST window
        /// rather than before the loop: a connection starts not knowing, and leaving the discovery read
        /// unpaged means the one read that most needs windowing — <c>/file print detail</c> — never gets it.
        /// Nothing has been returned at that point, so the loop simply restarts as as-value.</para>
        /// <para>A menu with no <c>find</c> verb cannot be windowed at all; that one is not predictable from
        /// the descriptor, so it is handled by falling back when the router says so.</para>
        /// <para>A <b>filtered</b> read is windowed: the clause goes into the window's <c>find</c>, which
        /// selects the same rows in the same order as the <c>where</c> it replaces (see
        /// <see cref="CliCommandBuilder.BuildPagedWindow"/>), so the windows cover matching rows only.</para>
        /// </remarks>
        internal bool CanPage(TikCommandDescriptor descriptor, bool wantJson)
        {
            if (_host.CliReadPageSize <= 0)
                return false;

            if (TikParameterFormat.FindInput(descriptor.Parameters, TikSpecialProperties.Id) != null)
                return false;
            // A FILTERED read is windowed like any other: its clause goes into the window's own 'find', so
            // the windows cover matching rows only (RunOneWindowAsync). What is refused is applying the
            // filter INSIDE an unfiltered window — correct, but it multiplies the work instead of shrinking
            // it (49 of 1672 mangle rows: 1190 ms that way, 72 ms with the filter in the 'find', router-side
            // at page size 20) and it breaks what '#w=' means, since a filter legitimately prints fewer rows
            // than the window held.
            return !_host.Knowledge.MenuFacts.PagingUnavailable.Contains(descriptor.CommandText);
        }

        /// <summary>
        /// Reads a table one window of rows at a time and concatenates them.
        /// </summary>
        /// <remarks>
        /// <para>Each window is a single command that picks a slice of the menu's id list, prints the rows it
        /// names and reports how many ids it held — so a table smaller than one page is answered by the first
        /// request and costs nothing extra, which is the common case. The loop ends when a window holds fewer
        /// ids than a full page.</para>
        /// <para><b>It is not a snapshot.</b> The windows are separate commands and each re-evaluates the id
        /// list, so a row inserted or removed part-way through shifts the ones after it and can be seen twice
        /// or missed. A single-command read cannot do that, which is why paging is off unless a transport or
        /// a caller asks for it.</para>
        /// <para><b>A window whose answer lost output is taken again with half the rows.</b> On the MAC layer RouterOS
        /// drops output past about 69 KB of an answer when a datagram is lost (Docs/findings-mactelnet.md §9.6), and
        /// the same rows are as long the second time. The rest of the read keeps the smaller size, since its rows are
        /// probably as long; the next read starts at the page size again. One row that still does not arrive whole is
        /// refused.</para>
        /// </remarks>
        internal async Task<IList<TikRecordSentence>?> RunPagedPrintQueryAsync(
            TikCommandDescriptor descriptor, bool wantJson,
            Func<IList<ITikCommandParameter>, string?, string> buildExpression,
            int pageSize, Action onWindowRefused, CancellationToken cancellationToken)
        {
            var all = new List<TikRecordSentence>();
            int interruptions = 0;
            bool tryJson = wantJson;
            int size = pageSize;   // rows per window; halved when an answer comes back short
            int offset = 0;

            while (true)   // 'continue' takes the window at the same offset again
            {
                cancellationToken.ThrowIfCancellationRequested();

                PagedWindow window;
                var counted = _countedReads.Enter();
                try
                {
                    window = await RunOneWindowAsync(descriptor, tryJson, buildExpression, offset, size,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (TikCommandException) when (offset == 0 && tryJson && _host.Knowledge.Features.SerializeJson == null)
                {
                    // The window was refused and whether the router serializes is unknown. Nothing has been handed back,
                    // so take it again in the plain form: only that form's success says it was ':serialize' (below).
                    TikWireTrace.Emit("cli.json", TikWireDir.Note,
                        "a window with ':serialize to=json' was refused — taking it again as-value");
                    tryJson = false;
                    continue;
                }
                catch (TikConnectionException ex) when (size > 1 && IsDamagedAnswer(ex))
                {
                    size = HalfOf(size, HeldBy(ex, size), offset, descriptor, ex.Message);
                    continue;
                }
                catch (TikNoSuchCommandException) when (offset == 0)
                {
                    // A menu with no 'find' ("bad command name find", 7.25, 7.21.5, 6.49.21), one whose print has no
                    // 'from=' ("expected end of command" at its column, 7.21.5 and 6.49.21), or a bad filter: the wording
                    // does not tell them apart. So the read is taken in one command, and only that command's success
                    // says the window was the problem (NoteWindowRefused).
                    onWindowRefused();
                    TikWireTrace.Emit("cli.page", TikWireDir.Note,
                        "the window of '" + descriptor.CommandText + "' was refused — taking it in a single command");
                    return null;
                }
                finally
                {
                    counted.Dispose();
                }

                if (window.Interrupted)
                {
                    // A row this window named vanished before it was printed, and RouterOS aborted the line. Not
                    // a menu without 'find' (at offset 0 that mistake would switch paging off for the rest of
                    // the connection), and not a failure of the read: the same window taken again re-runs
                    // 'find' and names the rows that exist now.
                    if (++interruptions > MaxInterruptedWindowRetries)
                        throw new TikConnectionResponseIncompleteException(
                            _host.TransportName + ": RouterOS interrupted the window at offset " + offset + " of '"
                                + descriptor.CommandText + "' " + interruptions + " times in a row — rows are "
                                + "vanishing between the window's 'find' and its 'print' faster than it can be "
                                + "taken. A table that turns over this quickly reads reliably as one command: set "
                                + "CliReadPageSize to 0 for it, or use a transport that is not on the MAC layer.",
                            0, window.Response);
                    TikWireTrace.Emit("cli.page", TikWireDir.Note,
                        "window at offset " + offset + " of '" + descriptor.CommandText
                            + "' interrupted (a row vanished under it) — taking it again");
                    continue;
                }
                interruptions = 0;

                if (wantJson && !tryJson && window.WindowSize >= 0 && _host.Knowledge.Features.SerializeJson == null)
                {
                    _host.Knowledge.Features.SerializeJson = false;
                    TikWireTrace.Emit("cli.json", TikWireDir.Note,
                        "the plain window worked where the ':serialize' one did not — this router is pre-7.13; "
                            + "reading as-value for the rest of this connection");
                }

                if (window.PrintedCount > 0 && window.Records.Count > 0 && !_host.Knowledge.MenuFacts.WindowPrintsNoId.Contains(descriptor.CommandText)
                    && window.Records.All(r => !r.Words.ContainsKey(TikSpecialProperties.Id)))
                {
                    // The window held rows and its print named none of them — the menu's 'print from=' leaves
                    // '.id' out (RouterOS 6.49.13: /system/package, /ip/ipsec/policy), and without it the parser
                    // cannot even tell the rows apart. Take the same window again one id at a time.
                    _host.Knowledge.LearnFact(_host.Knowledge.MenuFacts.WindowPrintsNoId, CliRouterKnowledge.FactWindowPrintsNoId, descriptor.CommandText);
                    TikWireTrace.Emit("cli.page", TikWireDir.Note,
                        "'" + descriptor.CommandText + "' prints no .id for a window — taking it one id at a time");
                    continue;
                }

                if (window.WindowSize < 0)
                {
                    // Rows without the '#w=' that ends every window: the answer lost its end. A menu that cannot be
                    // windowed answers with a refusal and no rows.
                    if (size > 1 && HoldsRows(window.Response))
                    {
                        size = HalfOf(size, size, offset, descriptor, "the answer has no window count");
                        continue;
                    }
                    // No way to know when to stop.
                    if (offset > 0)
                        throw new TikConnectionResponseIncompleteException(
                            _host.TransportName + ": the window at offset " + offset + " of '" + descriptor.CommandText
                                + "' ended without the router's count of the rows it held, which it always writes last. "
                                + "The answer is incomplete, so it is refused rather than returned. Retry the read.",
                            0, window.Response);
                    _host.Knowledge.MenuFacts.PagingUnavailable.Add(descriptor.CommandText);
                    TikWireTrace.Emit("cli.page", TikWireDir.Note,
                        "'" + descriptor.CommandText + "' did not report a window size — reading it in a single command");
                    return null;
                }

                // A window's print carries no filter (the filter is in its 'find'), so every id it held names a
                // row and the router has just said how many records this answer must carry. Anything else is an answer
                // that lost rows on the way — or a parser that split or merged them — and either way it is not
                // the table. This is exact, which the MAC layer's datagram heuristic is not, and it is the only
                // check a window gets. With 'from=' a vanished id is not a way to get here: the print answers
                // 'interrupted' for it rather than skipping it (measured on 7.24). A window selected by 'where'
                // (/log, /file) does skip it, so there the count is the rows the router says it printed.
                if (window.Records.Count < window.PrintedCount && window.WindowSize > 1)
                {
                    size = HalfOf(size, window.WindowSize, offset, descriptor,
                        window.PrintedCount + " row(s) by the router's count, " + window.Records.Count + " read");
                    continue;
                }
                if (window.Records.Count != window.PrintedCount)
                    throw new TikConnectionResponseIncompleteException(
                        _host.TransportName + ": the window at offset " + offset + " of '" + descriptor.CommandText
                            + "' held " + window.PrintedCount + " row(s) by the router's own count, and "
                            + window.Records.Count + " record(s) were read from its answer. The answer is not the "
                            + "table, so it is refused rather than returned. Retry the read.",
                        0, window.Response);

                foreach (var record in window.Records)
                    all.Add(record);

                int vanished = window.WindowSize - window.PrintedCount;
                if (vanished > 0)
                {
                    // Rows of this window vanished before its print — on a full /log, the oldest lines rotating out
                    // as new ones are logged. Every row after them has moved up by as many places, so the next
                    // window starts that much earlier, or it would skip as many rows it has not read.
                    TikWireTrace.Emit("cli.page", TikWireDir.Note,
                        vanished + " row(s) of the window at offset " + offset + " of '" + descriptor.CommandText
                            + "' vanished before its print — the next window starts " + vanished + " earlier");
                }

                // The window's OWN size ends the loop — the two are equal by now, but the size is what the
                // router stated and the record count is only what we made of it.
                if (window.WindowSize < size)
                    return all;
                offset += size - vanished;
            }
        }

        /// <summary>
        /// Half of the rows the short window held: a last window of 10 rows at a size of 100 would name the same 10
        /// again at 50.
        /// </summary>
        private static int HalfOf(int size, int held, int offset, TikCommandDescriptor descriptor, string why)
        {
            int half = Math.Max(1, Math.Min(size, held) / 2);
            TikWireTrace.Emit("cli.page", TikWireDir.Note,
                "window at offset " + offset + " of '" + descriptor.CommandText + "' came back short (" + why
                    + ") — taking it again with " + half + " row(s)");
            return half;
        }

        // The rows a refused window held, when its '#w=' still came; without it the size asked for. Halving a window of 100
        // that held one long row would otherwise name that row seven times.
        private static int HeldBy(TikConnectionException refusal, int size)
        {
            string? partial = (refusal as TikConnectionResponseIncompleteException)?.PartialResponse;
            if (partial == null)
                return size;
            SplitOffWindowMarker(partial, out int held);
            return held > 0 ? held : size;
        }

        // An answer that lost output: its '#n=' is missing, it stalled, or a record was cut and the parser refused it.
        private static bool IsDamagedAnswer(TikConnectionException ex)
            => ex is TikConnectionResponseIncompleteException || ex is TikSentenceException;

        // Every form of a windowed print names its rows by '.id': 'as-value' and DSV as a field, JSON as a property.
        private static bool HoldsRows(string? answer)
            => answer != null && answer.IndexOf(TikSpecialProperties.Id, StringComparison.Ordinal) >= 0;

        /// <summary>The one-command read worked where the window was refused: remember, so the next read does not pay for it.</summary>
        internal void NoteWindowRefused(TikCommandDescriptor descriptor)
            => _host.Knowledge.LearnFact(_host.Knowledge.MenuFacts.PagingUnavailable, CliRouterKnowledge.FactPagingUnavailable, descriptor.CommandText);

        /// <summary>
        /// How many times one window is taken again after RouterOS interrupted it. Measured under heavy
        /// conntrack churn (~5000 rows turning over every 30 s), 17 of 26 reads of about 50 windows each hit
        /// one without retry — 1.4–2.4 % of windows — so three retries leave well under one in a million per
        /// window; a window that still fails is a table no windowed read can keep up with.
        /// </summary>
        private const int MaxInterruptedWindowRetries = 3;

        private readonly struct PagedWindow
        {
            internal PagedWindow(IList<TikRecordSentence> records, int windowSize, string? response,
                                 bool interrupted = false, int printedCount = -1)
            {
                Records = records;
                WindowSize = windowSize;
                Response = response;
                Interrupted = interrupted;
                PrintedCount = printedCount < 0 ? windowSize : printedCount;
            }

            internal IList<TikRecordSentence> Records { get; }

            /// <summary>How many ids the window held (<c>#w=</c>): what ends the loop.</summary>
            internal int WindowSize { get; }

            /// <summary>
            /// How many rows the router printed for the window — <see cref="WindowSize"/> for a <c>from=</c> window, the
            /// <c>#n=</c> count of a <c>where</c> window, which skips a row that vanished after the <c>find</c>.
            /// </summary>
            internal int PrintedCount { get; }
            internal string? Response { get; }

            /// <summary>RouterOS aborted the window's line: it answered <c>interrupted</c> and nothing else.</summary>
            internal bool Interrupted { get; }
        }

        /// <summary>
        /// Takes one window: the caller's filters become the window's <c>find</c> clause, and the print
        /// inside it is built WITHOUT them.
        /// </summary>
        /// <remarks>
        /// The filter belongs in exactly one of the two places. In the <c>find</c> it shrinks the window to
        /// matching rows, which is the point; left in the print as well it would be redundant on every row
        /// the window already holds, and a row that stopped matching between the <c>find</c> and the
        /// <c>print</c> would make the answer shorter than the window's own <c>#w=</c> count — refused as an
        /// incomplete response, with no retry path. So it is dropped from the print, and a windowed read
        /// stays what it already was: not a snapshot, the rows as the router had them when each window ran.
        /// </remarks>
        private async Task<PagedWindow> RunOneWindowAsync(
            TikCommandDescriptor descriptor, bool wantJson,
            Func<IList<ITikCommandParameter>, string?, string> buildExpression,
            int offset, int pageSize, CancellationToken cancellationToken)
        {
            bool idPerRow = _host.Knowledge.MenuFacts.WindowPrintsNoId.Contains(descriptor.CommandText);
            bool asJson = wantJson && _host.Knowledge.Features.SerializeJson != false && !idPerRow;
            bool asDsv = UsesDsv(descriptor, wantJson);
            // A window selected by 'where' skips a row that vanished after its 'find', so its print is counted as a
            // whole-table read is, and that count is what the answer is checked against.
            bool byWhere = !idPerRow && CliCommandBuilder.SelectsWindowByWhere(descriptor.CommandText);
            string findClause = CliCommandBuilder.BuildWhereClause(descriptor.Parameters);
            string? windowExpression = idPerRow ? null
                : buildExpression(WithoutFilters(descriptor.Parameters), CliCommandBuilder.WindowVariable);
            string cliText = idPerRow
                ? CliCommandBuilder.BuildPagedWindowIdPerRow(descriptor.CommandText,
                    buildExpression(WithoutFilters(descriptor.Parameters), CliCommandBuilder.RowVariable),
                    offset, pageSize, findClause)
                : CliCommandBuilder.BuildPagedWindow(descriptor.CommandText,
                    byWhere
                        ? asDsv
                            ? CliCommandBuilder.BuildCountedDsvRead(windowExpression!, _host.CliFieldSeparator!)
                            : CliCommandBuilder.BuildCountedRead(windowExpression!, asJson)
                        : asDsv
                            ? CliCommandBuilder.WrapDsv(windowExpression!, _host.CliFieldSeparator!)
                            : CliCommandBuilder.WrapPut(windowExpression!, asJson),
                    offset, pageSize, findClause);

            string output = await _host.ExecuteReadAsync(cliText, cancellationToken).ConfigureAwait(false);

            // The marker is the script's last output, so an answer ending with it ran to its end and is data, whatever
            // its rows say. Only an answer without one can be a refusal.
            string body = SplitOffWindowMarker(output, out int windowSize);
            if (windowSize < 0)
                CliErrorParser.ThrowIfError(output, _host.CommandFor(descriptor));
            // A bad filter is the caller's error, not a menu that cannot be windowed — unless what the router
            // refused is the window's own 'from=', which a print such as '/log print' does not take.
            if (windowSize < 0 && !CliErrorParser.IsPrintWithoutFrom(output))
                CliErrorParser.ThrowIfSyntaxError(output, _host.CommandFor(descriptor));
            if (windowSize < 0)   // caller decides: take it again if interrupted, otherwise fall back
                return new PagedWindow(new List<TikRecordSentence>(), -1, output, CliErrorParser.IsInterruptedAnswer(output));

            // The print ran only for a window that held ids; it then wrote its own count, which must be there.
            int printed = -1;
            if (byWhere && windowSize > 0)
            {
                body = SplitOffCountMarker(body, descriptor, out printed);
                if (printed > windowSize)
                    throw new TikConnectionResponseIncompleteException(
                        _host.TransportName + ": the window at offset " + offset + " of '" + descriptor.CommandText
                            + "' held " + windowSize + " id(s), and the router counted " + printed + " row(s) printed "
                            + "for them. The answer is not the table, so it is refused rather than returned. Retry the read.",
                        0, output);
            }

            IList<TikRecordSentence> parsed = asJson
                ? CliJsonParser.ParseJson(body)
                : asDsv
                    ? CliDsvParser.Parse(body, _host.CliFieldSeparator!)
                    : CliOutputParser.ParseRecords(body, _host.CommandFor(descriptor));
            if (idPerRow)
                parsed = parsed.Select(WithoutNextId).ToList();
            // Only a window that held ids ran its print — the print sits inside ':if ([:len $w] > 0) do={ … }' —
            // so an empty one says nothing about ':serialize'. Concluding from it let a free-text menu with no
            // rows mark RouterOS 6.49.13 as supporting it, and the next such menu with rows failed with
            // 'bad command name serialize' and no fallback.
            if (asJson && windowSize > 0)
                _host.Knowledge.Features.SerializeJson = true;
            return new PagedWindow(parsed, windowSize, body, printedCount: printed);
        }

        // The '.nextid' a per-row print carries where 6.49.13 left '.id' out: the ordered-list cursor, which the API
        // does not print for these rows and which is not a field of the row.
        private static TikRecordSentence WithoutNextId(TikRecordSentence record)
        {
            if (!record.Words.ContainsKey(".nextid"))
                return record;
            return new TikRecordSentence(record.Words.Where(w => w.Key != ".nextid")
                .ToDictionary(w => w.Key, w => w.Value));
        }

        /// <summary>
        /// The parameters a window's print is built from: everything except the Filter-format ones, which
        /// the window's <c>find</c> has taken over. The rest are print modifiers and inputs
        /// (<c>detail</c>, <c>numbers</c>, <c>once</c>) and must stay.
        /// </summary>
        private static IList<ITikCommandParameter> WithoutFilters(IList<ITikCommandParameter> parameters)
        {
            var kept = new List<ITikCommandParameter>(parameters.Count);
            foreach (var p in parameters)
            {
                if (p.ParameterFormat != TikCommandParameterFormat.Filter)
                    kept.Add(p);
            }
            return kept;
        }

        /// <summary>
        /// Removes the trailing <c>#w=</c> line a paged window ends with and reports the number it carried
        /// (<c>-1</c> when the line is absent).
        /// </summary>
        // The line break the marker's own line starts with. Nothing else: what comes before it is the last row's value,
        // and a comment may end in ';' or a blank.
        private static readonly char[] WindowMarkerTrim = { (char)13, (char)10 };

        private static string SplitOffWindowMarker(string output, out int windowSize)
        {
            windowSize = -1;
            if (string.IsNullOrEmpty(output))
                return output;

            int at = output.LastIndexOf(CliCommandBuilder.WindowMarker, StringComparison.Ordinal);
            if (at < 0)
                return output;

            string tail = output.Substring(at + CliCommandBuilder.WindowMarker.Length).Trim();
            if (!int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out int size))
                return output;

            windowSize = size;
            return output.Substring(0, at).TrimEnd(WindowMarkerTrim);
        }

        internal async Task<IList<TikRecordSentence>> RunOnePrintQueryAsync(
            TikCommandDescriptor descriptor, bool wantJson, string expression, CancellationToken cancellationToken)
        {
            if (wantJson && _host.Knowledge.Features.SerializeJson != false)
            {
                try
                {
                    string jsonOutput = await _host.ExecuteReadAsync(
                        CliCommandBuilder.BuildCountedRead(expression, asJson: true), cancellationToken).ConfigureAwait(false);
                    string jsonBody = SplitOffCountMarker(jsonOutput, descriptor, out int expectedJson);
                    IList<TikRecordSentence> records = CliJsonParser.ParseJson(jsonBody);
                    _host.Knowledge.Features.SerializeJson = true;
                    return EnsureCounted(records, expectedJson, descriptor, jsonBody);
                }
                catch (TikCommandException ex) when (_host.Knowledge.Features.SerializeJson == null)
                {
                    // Router refused the wrapped command and we do not yet know whether it can serialise at
                    // all. Fall through to the plain form; if THAT works, the router is pre-7.13.
                    TikWireTrace.Emit("cli.json", TikWireDir.Note,
                        "':serialize to=json' refused (" + ex.GetType().Name
                            + ") — retrying as-value to establish whether this router supports it");
                }
            }

            if (UsesDsv(descriptor, wantJson))
            {
                string dsvOutput = await _host.ExecuteReadAsync(
                    CliCommandBuilder.BuildCountedDsvRead(expression, _host.CliFieldSeparator!), cancellationToken).ConfigureAwait(false);
                string dsvBody = SplitOffCountMarker(dsvOutput, descriptor, out int expectedDsv);
                return EnsureCounted(CliDsvParser.Parse(dsvBody, _host.CliFieldSeparator!), expectedDsv, descriptor, dsvBody);
            }

            string output = await _host.ExecuteReadAsync(
                CliCommandBuilder.BuildCountedRead(expression, asJson: false), cancellationToken).ConfigureAwait(false);
            string body = SplitOffCountMarker(output, descriptor, out int expected);

            if (wantJson && _host.Knowledge.Features.SerializeJson == null)
            {
                // The plain form worked where the wrapped one did not: RouterOS < 7.13. Say so — a
                // connection reading free-text fields through as-value can silently shred them,
                // and a degradation nobody can observe returns wrong data instead of an error.
                _host.Knowledge.Features.SerializeJson = false;
                TikWireTrace.Emit("cli.json", TikWireDir.Note,
                    "router does not support ':serialize' (pre-7.13) — falling back to as-value for the "
                        + "rest of this connection; fields holding free-form text may parse incorrectly");
            }

            return EnsureCounted(CliOutputParser.ParseRecords(body, _host.CommandFor(descriptor)), expected, descriptor, body);
        }

        /// <summary>
        /// Removes the trailing <see cref="CliCommandBuilder.CountMarker"/> line of a counted read and returns
        /// what precedes it, with the record count the marker states.
        /// </summary>
        /// <remarks>
        /// A counted read that does not end with a well-formed marker is refused, not passed through. The
        /// answer has already ended at a prompt and carried no error, so the router ran the whole line; the
        /// marker is its last output, and an answer missing it has lost something — nothing legitimate reaches
        /// here without one. The marker must also start its own line, so a field value that happens to contain
        /// the same text cannot be taken for it. An answer with the marker is data and gets no phrase check: a comment
        /// reading <c>no such item</c> is a comment. A refused script stops before the marker, and is told apart here.
        /// </remarks>
        internal string SplitOffCountMarker(string output, TikCommandDescriptor descriptor, out int expected)
        {
            expected = -1;
            string text = output ?? string.Empty;
            int at = text.LastIndexOf(CliCommandBuilder.CountMarker, StringComparison.Ordinal);
            if (at >= 0 && (at == 0 || text[at - 1] == (char)10 || text[at - 1] == (char)13))
                expected = CliCommandBuilder.ExpectedRecordCount(text.Substring(at + CliCommandBuilder.CountMarker.Length));

            if (expected < 0)
            {
                CliErrorParser.ThrowIfError(text, _host.CommandFor(descriptor));
                CliErrorParser.ThrowIfSyntaxError(text, _host.CommandFor(descriptor));
            }
            if (expected < 0)
                throw new TikConnectionResponseIncompleteException(
                    _host.TransportName + ": the read of '" + descriptor.CommandText + "' ended without the router's "
                        + "count of the records it holds, which it always writes last"
                        + (CliErrorParser.IsInterruptedAnswer(text) ? " — RouterOS interrupted the command" : "")
                        + ". The answer is incomplete, so it is refused rather than returned. Retry the read.",
                    0, output);

            return text.Substring(0, at).TrimEnd(WindowMarkerTrim);
        }

        /// <summary>
        /// Returns <paramref name="records"/> when there are as many as the router said, and refuses them
        /// otherwise — a short answer lost rows on the way, a long one had a row split by the parser, and
        /// neither is the table. The refusal names the body's non-empty lines and its length: a trace is
        /// rarely running when it happens, and those two tell bytes lost on the way (too few lines for the
        /// rows) from rows the parser joined or dropped (enough lines).
        /// </summary>
        internal IList<TikRecordSentence> EnsureCounted(IList<TikRecordSentence> records, int expected,
            TikCommandDescriptor descriptor, string response)
        {
            if (records.Count == expected)
                return records;

            string body = response ?? string.Empty;
            int lines = 0;
            foreach (string line in body.Split('\n'))
                if (line.Trim().Length > 0)
                    lines++;
            throw new TikConnectionResponseIncompleteException(
                _host.TransportName + ": the router counted " + expected + " record(s) in its answer to '"
                    + descriptor.CommandText + "', and " + records.Count + " were read from it. The body held "
                    + lines + " non-empty line(s), " + body.Length + " character(s). The answer is not the table, "
                    + "so it is refused rather than returned. Retry the read.",
                0, response);
        }

        /// <summary>
        /// Runs one print query, in JSON form when <paramref name="wantJson"/> is set and this router has
        /// not already refused <c>:serialize</c>.
        /// <para>
        /// The fallback is deliberately driven by evidence rather than by phrase-matching the refusal (the
        /// wording differs by RouterOS version, so a phrase list silently stops matching): if the wrapped form
        /// is rejected while support is still unknown, the plain form is run, and only its SUCCESS
        /// downgrades this connection. When both fail, the plain form's error is what the caller sees —
        /// i.e. exactly today's behaviour — and nothing is concluded about <c>:serialize</c>. Once support
        /// is known either way, no retry happens again on this connection.
        /// </para>
        /// <para>
        /// <b>Either way the answer is counted.</b> A window states how many ids it held, and a whole-table
        /// read states how many records it produced (<see cref="CliCommandBuilder.BuildCountedRead"/>); the
        /// records parsed must match, or the read is refused with
        /// <see cref="TikConnectionResponseIncompleteException"/>. That turns "the answer ended at a prompt, so
        /// it is probably whole" into a statement by the router of what "whole" is.
        /// </para>
        /// </summary>
        /// <param name="descriptor">The read being run.</param>
        /// <param name="wantJson">Whether the caller asked for the JSON form.</param>
        /// <param name="buildExpression">
        /// The bare print expression (no <c>:put</c>) for a given parameter list and <c>from=</c> selector
        /// (<c>null</c> for the whole table) — wrapped here, differently for a window and for a counted
        /// whole-table read. The parameters are passed in rather than closed over because a window's print
        /// is built without the caller's filters: they go into the window's own <c>find</c> instead
        /// (<c>CliPagedReader.RunOneWindowAsync</c>).
        /// </param>
        /// <param name="cancellationToken">Cancels the read.</param>
        internal async Task<IList<TikRecordSentence>> RunPrintQueryAsync(
            TikCommandDescriptor descriptor, bool wantJson,
            Func<IList<ITikCommandParameter>, string?, string> buildExpression,
            CancellationToken cancellationToken)
        {
            await _host.Knowledge.EnsureDsvSupportKnownAsync(cancellationToken).ConfigureAwait(false);

            bool windowRefused = false;
            if (CanPage(descriptor, wantJson))
            {
                var paged = await RunPagedPrintQueryAsync(descriptor, wantJson, buildExpression,
                    _host.CliReadPageSize, () => windowRefused = true, cancellationToken).ConfigureAwait(false);
                if (paged != null)
                    return paged;
            }

            using (_countedReads.Enter())
            {
                var rows = await RunOnePrintQueryAsync(descriptor, wantJson,
                        buildExpression(descriptor.Parameters, null), cancellationToken)
                    .ConfigureAwait(false);
                if (windowRefused)
                    NoteWindowRefused(descriptor);
                return rows;
            }
        }
    }
}
