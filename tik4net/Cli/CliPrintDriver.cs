using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;
using tik4net.Diagnostics;

namespace tik4net.Cli
{
    /// <summary>
    /// What a read method runs over a terminal: it picks the shape of the read from its verb, and sends and parses it.
    /// The windowed and counted print is <see cref="CliPagedReader"/>, the monitor snapshot <see cref="CliMonitorDriver"/>;
    /// what is learnt about the router lives in <see cref="CliRouterKnowledge"/>. One per connection.
    /// </summary>
    internal sealed class CliPrintDriver
    {
        private readonly ICliCommandHost _host;
        private readonly CliFlagSupplier _flags;
        private readonly CliPagedReader _pagedReader;
        private readonly CliMonitorDriver _monitors;
        private readonly CliCountedReads _countedReads;

        internal CliPrintDriver(ICliCommandHost host, CliCountedReads countedReads, CliFlagSupplier flags,
            CliPagedReader pagedReader, CliMonitorDriver monitors)
        {
            _host = host;
            _countedReads = countedReads;
            _flags = flags;
            _pagedReader = pagedReader;
            _monitors = monitors;
        }

        /// <summary>
        /// Executes a <c>print as-value</c> command and returns parsed sentences.
        /// When the descriptor's hints ask for the stats merge (<see cref="TikTransportHints.MergeStats"/>),
        /// performs two queries (detail + stats) and merges the results by <c>.id</c>
        /// so that config fields and live counter fields are combined in each record.
        /// </summary>
        internal async Task<IList<TikRecordSentence>> RunPrintAsync(
            TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            IList<TikRecordSentence> rows = await RunPrintCoreAsync(descriptor, cancellationToken).ConfigureAwait(false);
            // The spellings that depend on the menu as well as the field (bridge priorities): the parse that
            // built the rows knows only field names. A raw command's text is a CLI line, not a menu path.
            if (!descriptor.IsRaw)
                CliValueNormalizer.NormalizeForMenu(descriptor.CommandText, rows);
            return rows;
        }

        private async Task<IList<TikRecordSentence>> RunPrintCoreAsync(
            TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            _host.EnsureOpened();

            // Raw pass-through (CreateRawCommand): send the command line verbatim — no CliCommandBuilder,
            // no path→CLI rewrite, no where-clause. The caller is responsible for as-value materialisation;
            // wrapAsValue:true wraps it in ':put [ … as-value]' as a convenience so the output parses.
            if (descriptor.IsRaw)
            {
                string rawCli = descriptor.WrapAsValue
                    ? CliConnectionBase.WrapRawAsValue(descriptor.CommandText)
                    : descriptor.CommandText;
                string rawOutput = await _host.ExecuteReadAsync(rawCli, cancellationToken).ConfigureAwait(false);
                // A command that did not run must not come back as an empty table: 0 rows is
                // indistinguishable from a table with nothing in it. Same check the low-level
                // CallCommandSync applies, so the two halves of the raw promise agree about failure.
                CliErrorParser.ThrowIfError(rawOutput, _host.CommandFor(descriptor));
                return CliOutputParser.ParseAsValue(rawOutput);
            }

            // The verb decides the shape, and only a table takes a 'where': the print builder knows print modifiers and
            // nothing else, so any other verb sent to it loses its inputs, and 'as-value' lands in its first positional
            // argument. The read path has rewritten a caller's Default-format parameters to Filter by now, so every shape
            // but the table takes the Filter ones as inputs.
            string printVerb = TikPath.Verb(descriptor.CommandText);
            switch (CliVerbs.ReadShapeOf(printVerb))
            {
                case CliReadShape.Action:
                    // A verb with no result set over a terminal: the misuse is explicit rather than an empty list.
                    throw ActionVerbOnReadPath(descriptor.CommandText);
                case CliReadShape.EmptyRowAction:
                    return await RunEmptyRowActionAsync(descriptor, cancellationToken).ConfigureAwait(false);
                case CliReadShape.SelfTerminatingMonitor:
                    return await RunSelfTerminatingMonitorAsync(descriptor, CliMonitorVerbs.SnapshotModifier(printVerb), cancellationToken).ConfigureAwait(false);
                case CliReadShape.Monitor:
                    return await _monitors.RunMonitorSnapshotAsync(descriptor, CliMonitorVerbs.SnapshotModifier(printVerb), includeFilters: true, cancellationToken).ConfigureAwait(false);
                case CliReadShape.Torch:
                    return await _monitors.ReadTorchFrameAsync(descriptor, cancellationToken).ConfigureAwait(false);
                case CliReadShape.Get:
                    return await RunGetAsync(descriptor, cancellationToken).ConfigureAwait(false);
                case CliReadShape.ArgumentRead:
                    return await RunArgumentReadAsync(descriptor, cancellationToken).ConfigureAwait(false);
                case CliReadShape.RowWrite:
                    return await RunRowWriteAsync(descriptor, printVerb, cancellationToken).ConfigureAwait(false);
                case CliReadShape.Other:
                    return await RunOtherVerbAsync(descriptor, cancellationToken).ConfigureAwait(false);
            }

            // .proplist: the fields the caller asked for, and only those — the binary API's contract. It never
            // reaches the wire: the CLI's own proplist= refuses the whole read when one name is unknown
            // ("input does not match any value of value-name", 7.24) where the API ignores the name. So the
            // read asks for the full field set and the base trims the rows. A plain print is the SUMMARY
            // columns only (/interface/ethernet omits disable-running-check), which is why 'detail' is added;
            // a singleton menu refuses it ("bad parameter detail") and prints every field without it.
            var proplist = descriptor.Parameters.FirstOrDefault(p => p.Name == TikSpecialProperties.Proplist);
            if (proplist != null)
            {
                var rest = descriptor.Parameters.Where(p => p.Name != TikSpecialProperties.Proplist).ToList();
                // A field the caller named that the plain read leaves out — a flag, on RouterOS before 7.20 — is
                // read by name, as the API returns it (SupplyFlagsAsync; it asks only for names no row carries).
                string[] named = (proplist.Value ?? string.Empty).Split(',')
                    .Select(n => n.Trim()).Where(n => n.Length > 0 && n[0] != '.').ToArray();
                var hints = descriptor.Hints;
                if (named.Length > 0 && hints.FlagFields.Count == 0)
                    hints = hints.WithFlagFields(named);
                var plain = descriptor.With(parameters: rest, hints: hints);
                return await RunPrintCoreAsync(plain, cancellationToken).ConfigureAwait(false);   // the base trims them to .proplist (TikProplist)
            }

            // A plain print is the SUMMARY columns (/interface omits default-name, mtu and last-link-up-time), and the API
            // prints every field, so a table is read with 'detail'. A singleton refuses it ("bad parameter detail") and prints
            // every field without it, and RouterOS 6 refuses it on more menus. So a parse refusal is tried again without the
            // word, and only that form's success says it was the word: a bad filter fails both, and is the caller's to see.
            // Remembered per menu, so it costs one command per build.
            if (HasDetail(descriptor) || _host.Knowledge.MenuFacts.DetailRefused.Contains(descriptor.CommandText))
                return await RunTablePrintAsync(descriptor, cancellationToken).ConfigureAwait(false);
            var withDetail = new List<ITikCommandParameter>(descriptor.Parameters)
            {
                new TikCommandParameter("detail", "", TikCommandParameterFormat.NameValue),
            };
            try
            {
                return await RunTablePrintAsync(descriptor.With(parameters: withDetail), cancellationToken).ConfigureAwait(false);
            }
            catch (TikConnectionResponseIncompleteException ex) when (CliErrorParser.IsDetailRefusal(ex.PartialResponse))
            {
            }
            catch (TikCommandTrapException ex) when (CliErrorParser.IsParseRefusal(ex.Message))
            {
            }
            var rows = await RunTablePrintAsync(descriptor, cancellationToken).ConfigureAwait(false);
            _host.Knowledge.LearnFact(_host.Knowledge.MenuFacts.DetailRefused, CliRouterKnowledge.FactDetailRefused, descriptor.CommandText);
            return rows;
        }

        private static bool HasDetail(TikCommandDescriptor descriptor)
            => descriptor.Parameters.Any(p => p.ParameterFormat != TikCommandParameterFormat.Filter
                                              && string.Equals(p.Name, "detail", StringComparison.OrdinalIgnoreCase));

        private async Task<IList<TikRecordSentence>> RunTablePrintAsync(TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            descriptor = CliComparisonFilter.WithFieldsItReads(descriptor);
            bool needStats = descriptor.Hints.MergeStats;
            bool wantJson = descriptor.Hints.SerializeRead;

            // show-sensitive: RouterOS 7 hides secrets from a terminal print unless asked. RouterOS 6 has no such
            // word ("expected end of command", 6.49.13) and prints them anyway, so a menu that refuses it is read
            // without it — and not asked again on this connection. Remembered only once the plain read succeeds:
            // a syntax error the word did not cause fails that read too, and is the caller's to see.
            bool wantSensitive = descriptor.Hints.ShowSensitive;
            if (wantSensitive && _host.Knowledge.MenuFacts.ShowSensitiveRefused.Contains(descriptor.CommandText))
            {
                descriptor = descriptor.With(hints: descriptor.Hints.WithoutShowSensitive());
                wantSensitive = false;
            }

            // Only for an unfiltered read, as when it was learnt: the table cannot carry the caller's arguments, and would
            // answer a filter with the whole table. A filtered read goes on to the router's refusal.
            if (_host.Knowledge.MenuFacts.PrintWithoutAsValue.Contains(descriptor.CommandText) && IsUnfiltered(descriptor))
                return await RunPlainTablePrintAsync(descriptor, cancellationToken).ConfigureAwait(false)
                    ?? throw new TikCommandTrapException(_host.CommandFor(descriptor),
                        new TikTrapSentenceResult("the plain print of " + descriptor.CommandText + " printed no table"));

            IList<TikRecordSentence> records;
            try
            {
                records = await _pagedReader.RunPrintQueryAsync(descriptor, wantJson,
                    (pars, from) => CliCommandBuilder.BuildPrintExpression(descriptor.CommandText, pars, from,
                        showSensitive: wantSensitive),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (TikCommandTrapException ex) when (CliErrorParser.RefusedArgumentLine.IsMatch(ex.Message.Trim())
                                                     && IsUnfiltered(descriptor))
            {
                // A print with no as-value: RouterOS 6's '/routing bgp advertisements print' completes only file,
                // interval, peer and where, so 'as-value' is taken for a peer name ("input does not match any value
                // of peer", 6.49.13). The plain print is its table, read by column as a monitor's is; the menu is
                // remembered for the connection once that table has answered. Only for an unfiltered read — the
                // table cannot carry the caller's arguments — and never when the plain form printed no header.
                var table = await RunPlainTablePrintAsync(descriptor, cancellationToken).ConfigureAwait(false);
                if (table == null)
                    throw;
                _host.Knowledge.LearnFact(_host.Knowledge.MenuFacts.PrintWithoutAsValue, CliRouterKnowledge.FactPrintWithoutAsValue, descriptor.CommandText);
                return table;
            }
            catch (TikCommandTrapException ex) when (wantSensitive && CliErrorParser.SyntaxErrorLine.IsMatch(ex.Message.Trim()))
            {
                var plain = descriptor.With(hints: descriptor.Hints.WithoutShowSensitive());
                records = await _pagedReader.RunPrintQueryAsync(plain, wantJson,
                    (pars, from) => CliCommandBuilder.BuildPrintExpression(plain.CommandText, pars, from),
                    cancellationToken).ConfigureAwait(false);
                _host.Knowledge.LearnFact(_host.Knowledge.MenuFacts.ShowSensitiveRefused, CliRouterKnowledge.FactShowSensitiveRefused, descriptor.CommandText);
                descriptor = plain;
            }

            if (needStats)
            {
                // Two-query path: detail (config) + stats (counters), merged by .id.
                IList<TikRecordSentence> statsRecords = await _pagedReader.RunPrintQueryAsync(descriptor, wantJson,
                    (pars, from) => CliCommandBuilder.BuildPrintStatsExpression(descriptor.CommandText, pars, from),
                    cancellationToken).ConfigureAwait(false);
                records = MergeById(records, statsRecords);
            }

            if (wantJson && _host.Knowledge.Features.SerializeJson == false)
                records = await RereadFreeTextAsync(descriptor, records, cancellationToken).ConfigureAwait(false);

            records = await _flags.SupplyFlagsAsync(descriptor, records, cancellationToken).ConfigureAwait(false);
            return CliComparisonFilter.Apply(records, descriptor.Parameters, _host.CommandFor(descriptor));
        }

        /// <summary>
        /// On a router without <c>:serialize</c> (before 7.13) the free-text fields the hints name
        /// (<see cref="TikTransportHints.FreeTextFields"/>) are read again, row by row, with <c>get</c>: the <c>as-value</c> read cut a script source at its
        /// first <c>;</c> and ran the rest into further fields (<c>:local a 1</c> for a three-line source, 6.49.13).
        /// <c>get</c> prints the value as stored, <c>;</c>, <c>=</c>, <c>$</c> and <c>\</c> included, and a marker behind it
        /// keeps its trailing line breaks, which the terminal read would otherwise trim
        /// (<see cref="CliCommandBuilder.BuildFreeTextQuery"/>). The terminal ends its lines with CRLF, so a stored CRLF
        /// reads as LF.
        /// </summary>
        /// <remarks>
        /// One command per row and field — affordable for the menus that carry free text (scripts, schedulers, files,
        /// profiles), and only on such a router. A field the menu refuses is left as the plain read gave it.
        /// </remarks>
        private async Task<IList<TikRecordSentence>> RereadFreeTextAsync(TikCommandDescriptor descriptor,
            IList<TikRecordSentence> records, CancellationToken cancellationToken)
        {
            string[] fields = descriptor.Hints.FreeTextFields.Select(f => f.Trim()).Where(f => f.Length > 0).ToArray();
            if (fields.Length == 0 || records.Count == 0)
                return records;

            var result = new List<TikRecordSentence>(records.Count);
            foreach (var row in records)
            {
                string? id = row.GetResponseFieldOrDefault(TikSpecialProperties.Id, null);
                var words = row.Words.ToDictionary(w => w.Key, w => w.Value, StringComparer.OrdinalIgnoreCase);
                foreach (string field in fields)
                {
                    string output;
                    try
                    {
                        output = await _host.ExecuteReadAsync(
                            CliCommandBuilder.BuildFreeTextQuery(descriptor.CommandText, id ?? string.Empty, field),
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (TikCommandException)
                    {
                        continue;
                    }

                    // value + "\n" + marker; nothing at all for an empty value; anything else is the router refusing.
                    string text = output.Replace("\r\n", "\n");
                    string end = "\n" + CliCommandBuilder.FreeTextEnd;
                    if (text.EndsWith(end, StringComparison.Ordinal))
                        words[field] = text.Substring(0, text.Length - end.Length);
                    else if (text.Trim().Length == 0 && words.ContainsKey(field))
                        words[field] = string.Empty;
                }
                result.Add(new TikRecordSentence(words));
            }
            return result;
        }

        /// <summary>
        /// Adds to each record of <paramref name="primary"/> the fields it lacks from the record of
        /// <paramref name="extra"/> with the same <c>.id</c>. A field <paramref name="primary"/> already has is
        /// kept; a record with no counterpart is kept as it is.
        /// </summary>
        internal static IList<TikRecordSentence> MergeById(IList<TikRecordSentence> primary,
            IList<TikRecordSentence> extra)
        {
            var extraById = new Dictionary<string, TikRecordSentence>(StringComparer.OrdinalIgnoreCase);
            foreach (var er in extra)
            {
                string? id = er.GetResponseFieldOrDefault(TikSpecialProperties.Id, null);
                if (id != null)
                    extraById[id] = er;
            }
            if (extraById.Count == 0)
                return primary;

            var merged = new List<TikRecordSentence>(primary.Count);
            foreach (var row in primary)
            {
                string? id = row.GetResponseFieldOrDefault(TikSpecialProperties.Id, null);
                if (id == null || !extraById.TryGetValue(id, out TikRecordSentence? er))
                {
                    merged.Add(row);
                    continue;
                }

                merged.Add(WithFields(row, er.Words.Where(w => !row.Words.ContainsKey(w.Key))));
            }
            return merged;
        }

        private static bool IsUnfiltered(TikCommandDescriptor descriptor)
            => descriptor.Parameters.All(p => p.Name.StartsWith(".", StringComparison.Ordinal)
                                              || (p.ParameterFormat != TikCommandParameterFormat.Filter && p.Name == "detail"));

        // An action the binary API answers with an empty '!re' row (/tool/wol): consumers reach it through a read method
        // (ToolWol uses ExecuteSingleRowOrDefault), so it is run and answers no rows. Silent when it succeeds, and what it
        // prints otherwise is its complaint, e.g. "input does not match any value of interface", which no phrase catches.
        private async Task<IList<TikRecordSentence>> RunEmptyRowActionAsync(TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            string output = await _host.ExecuteAsync(CliCommandBuilder.BuildNonQuery(
                descriptor.CommandText, descriptor.Parameters, includeFilters: true), cancellationToken).ConfigureAwait(false);
            CliErrorParser.ThrowIfError(output, _host.CommandFor(descriptor), silentOnSuccess: true);
            return new List<TikRecordSentence>();
        }

        // A row write reached through a read method (ExecuteScalar of /ip/address/set): it runs as the write it is, and
        // answers nothing, as the API's bare !done does.
        private async Task<IList<TikRecordSentence>> RunRowWriteAsync(TikCommandDescriptor descriptor, string verb, CancellationToken cancellationToken)
        {
            string output = await _host.ExecuteAsync(CliCommandBuilder.BuildRowVerb(
                descriptor.CommandText, verb, descriptor.Parameters, includeFilters: true), cancellationToken).ConfigureAwait(false);
            CliErrorParser.ThrowIfError(output, _host.CommandFor(descriptor), silentOnSuccess: true);
            return new List<TikRecordSentence>();
        }

        // A verb nobody listed (CliReadShape.Other). Records if the answer is records, otherwise the text is one 'ret' value,
        // what the binary API puts in =ret=, unless it is the router's complaint. Nothing at all is no rows.
        private async Task<IList<TikRecordSentence>> RunOtherVerbAsync(TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            if (CliCommandBuilder.IsExecuteAsString(descriptor.CommandText, descriptor.Parameters))
                return await RunExecuteAsStringAsync(descriptor, cancellationToken).ConfigureAwait(false);
            string output = await _host.ExecuteAsync(CliCommandBuilder.BuildOtherVerbRead(
                descriptor.CommandText, descriptor.Parameters), cancellationToken).ConfigureAwait(false);
            string value = output.Trim();
            if (value.Length == 0)
                return new List<TikRecordSentence>();
            IList<TikRecordSentence> rows = CliOutputParser.ParseAsValue(output);
            if (CliOutputParser.AreRecords(rows))
                return rows;
            CliErrorParser.ThrowIfError(output, _host.CommandFor(descriptor));
            CliErrorParser.ThrowIfSyntaxError(output, _host.CommandFor(descriptor));
            return TikGetResult.One(TikSpecialProperties.Ret, value);
        }

        // /execute as-string: the script's output, read as base64 so that no line of it is taken for a record or an error
        // (CliCommandBuilder.BuildExecuteAsString). The API's =ret=, whatever it holds.
        private async Task<IList<TikRecordSentence>> RunExecuteAsStringAsync(TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            string output = await _host.ExecuteAsync(CliCommandBuilder.BuildExecuteAsString(
                descriptor.CommandText, descriptor.Parameters), cancellationToken).ConfigureAwait(false);
            if (CliCommandBuilder.TryDecodeBase64(output, _host.Encoding, out string text))
                return TikGetResult.One(TikSpecialProperties.Ret, text);
            ITikCommand command = _host.CommandFor(descriptor);
            CliErrorParser.ThrowIfError(output, command);
            CliErrorParser.ThrowIfSyntaxError(output, command);
            throw new TikCommandTrapException(command, new TikTrapSentenceResult(output.Trim()));
        }

        /// <summary>
        /// A monitor that ends by itself, through its table on every router: the same <c>time</c> as the binary API
        /// (<c>100us</c>, where as-value writes <c>00:00:00.000100</c>), no <c>.id</c>, which as-value invents, and the summary
        /// as-value does not print. The bare form, because <c>:put</c> around it adds the command's return value as a line
        /// after the table.
        /// </summary>
        /// <remarks>
        /// The binary API prints <c>sent</c>, <c>received</c>, <c>packet-loss</c> and the round trips on every row; a terminal
        /// prints them after every twentieth reply and at the end, and those rows carry them. Other rows lack them: these
        /// would be numbers the router did not print.
        /// </remarks>
        private async Task<IList<TikRecordSentence>> RunSelfTerminatingMonitorAsync(TikCommandDescriptor descriptor, string modifier,
            CancellationToken cancellationToken)
        {
            string output = await _host.ExecuteReadAsync(CliCommandBuilder.BuildInteractiveMonitor(
                descriptor.CommandText, descriptor.Parameters, modifier, includeFilters: true), cancellationToken).ConfigureAwait(false);
            var table = new CliTableParser();
            var rows = new List<TikRecordSentence>();
            foreach (string line in output.Split((char)10))
            {
                string text = line.TrimEnd((char)13);
                TikRecordSentence? row = table.Feed(text);
                if (row != null)
                    rows.Add(row);
                else if (rows.Count > 0 && CliTableParser.TryReadSummary(text, out var summary))
                    rows[rows.Count - 1] = WithFields(rows[rows.Count - 1], summary);
            }
            if (!table.HasHeader && !string.IsNullOrWhiteSpace(output))
            {
                CliErrorParser.ThrowIfError(output, _host.CommandFor(descriptor));
                throw new TikCommandTrapException(_host.CommandFor(descriptor),
                    new TikTrapSentenceResult(CliErrorParser.ExtractErrorLine(output)));
            }
            return rows;
        }

        private static TikRecordSentence WithFields(TikRecordSentence row, IEnumerable<KeyValuePair<string, string>> fields)
        {
            var words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var word in row.Words)
                words[word.Key] = word.Value;
            foreach (var field in fields)
                words[field.Key] = field.Value;
            return new TikRecordSentence(words);
        }

        /// <summary>
        /// The plain <c>print</c> of a menu, read by column (<see cref="CliTableParser"/>), or <c>null</c> when it
        /// printed no table header — the router's refusal, which the caller reports as the as-value read's own.
        /// </summary>
        /// <remarks>
        /// Sent inside <c>:put [ … ]</c>, which still prints the table (6.49.13) but is a script, so it does not page and
        /// the terminal transports do not add <c>without-paging</c> to it — a word such a print takes for an argument
        /// value too (<c>input does not match any value of peer</c>).
        /// <para>
        /// The table has no <c>.id</c> column, and <c>get</c> answers such a menu with the id alone (6.49.13), so the ids
        /// come from the menu's <c>find</c> in the same script, one line in front of the table: <c>find</c> and
        /// <c>print</c> walk the rows in one order. When the counts differ the rows are returned without ids rather
        /// than paired wrongly.
        /// </para>
        /// </remarks>
        private async Task<IList<TikRecordSentence>?> RunPlainTablePrintAsync(TikCommandDescriptor descriptor,
            CancellationToken cancellationToken)
        {
            string print = CliCommandBuilder.ApiPathToCli(descriptor.CommandText);
            string menu = CliCommandBuilder.MenuPathToCli(descriptor.CommandText);
            string plain = await _host.ExecuteReadAsync(
                ":put (\"" + PlainTableIdsMarker + "\" . [:tostr [" + menu + " find]]); :put [" + print + "]",
                cancellationToken).ConfigureAwait(false);
            var table = new CliTableParser();
            var rows = new List<TikRecordSentence>();
            string[]? ids = null;
            foreach (string raw in plain.Split((char)10))
            {
                string line = raw.TrimEnd((char)13);
                // Starts with the marker: the echo of the command carries it too, after ':put ("'.
                if (ids == null && !table.HasHeader && line.TrimStart().StartsWith(PlainTableIdsMarker, StringComparison.Ordinal))
                {
                    ids = line.TrimStart().Substring(PlainTableIdsMarker.Length).Trim()
                        .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    continue;
                }
                TikRecordSentence? row = table.Feed(line);
                if (row != null)
                    rows.Add(row);
            }
            if (!table.HasHeader)
                return null;
            if (ids == null || ids.Length != rows.Count)
                return rows;
            return rows.Select((row, i) =>
            {
                return WithFields(row, new[] { new KeyValuePair<string, string>(TikSpecialProperties.Id, ids[i]) });
            }).ToList();
        }

        /// <summary>Put in front of the ids a plain-table read asks <c>find</c> for, so the line is told from the table's.</summary>
        private const string PlainTableIdsMarker = "#t4n-ids=";

        /// <summary>
        /// Runs the <c>get</c> verb and returns its answer as a single record.
        /// </summary>
        /// <remarks>
        /// The record carries one field, named after the requested <c>value-name</c> (or <c>ret</c> for a
        /// whole-row get). That name is what makes both scalar spellings work: <c>ExecuteScalar()</c> reads
        /// the row's one field, and <c>ExecuteScalar("name")</c> asks for it by name.
        /// <para>
        /// An empty answer is left as zero records rather than an empty-valued one. <c>get</c> is a read
        /// verb, so the layer above turns "no rows" into <see cref="TikNoSuchItemException"/> — which is what
        /// a get for a row that is not there means, and what the binary API reports for the same command.
        /// </para>
        /// </remarks>
        private async Task<IList<TikRecordSentence>> RunGetAsync(
            TikCommandDescriptor descriptor, CancellationToken cancellationToken)
        {
            string? id = TikParameterFormat.FindInput(descriptor.Parameters, TikSpecialProperties.Id);
            string? valueName = TikParameterFormat.FindInput(descriptor.Parameters, "value-name");

            string cliText = CliCommandBuilder.BuildGet(descriptor.CommandText, id, valueName);
            string output = await _host.ExecuteReadAsync(cliText, cancellationToken).ConfigureAwait(false);
            CliErrorParser.ThrowIfError(output, _host.CommandFor(descriptor));

            string value = output.Trim();
            if (value.Length == 0)
                return new List<TikRecordSentence>();

            return TikGetResult.One(string.IsNullOrEmpty(valueName) ? TikSpecialProperties.Ret : valueName!, value);
        }

        /// <summary>
        /// A read whose arguments are the question (<see cref="CliReadShape.ArgumentRead"/>), as per-row DSV where the router takes
        /// it: inspect's completion rows carry values as-value cannot frame — <c>completion="</c>, which opened a quote
        /// that swallowed the rest of the answer (7.24.4), and free text with spaces. Elsewhere the as-value snapshot.
        /// </summary>
        private async Task<IList<TikRecordSentence>> RunArgumentReadAsync(TikCommandDescriptor descriptor,
            CancellationToken cancellationToken)
        {
            await _host.Knowledge.EnsureDsvSupportKnownAsync(cancellationToken).ConfigureAwait(false);
            if (_host.Knowledge.DsvInForce)
            {
                // ":put [/console inspect request=… path=… as-value]" → the expression inside the brackets.
                string snapshot = CliCommandBuilder.BuildMonitorSnapshot(descriptor.CommandText, descriptor.Parameters,
                    string.Empty, includeFilters: true);
                string expression = snapshot.Substring(":put [".Length, snapshot.Length - ":put [".Length - 1);
                string output;
                using (_countedReads.Enter())   // counted below, exactly — the MAC-layer loss heuristic stands down
                {
                    output = await _host.ExecuteReadAsync(
                        CliCommandBuilder.BuildCountedDsvRead(expression, _host.CliFieldSeparator!), cancellationToken).ConfigureAwait(false);
                }
                string body = _pagedReader.SplitOffCountMarker(output, descriptor, out int expected);
                return _pagedReader.EnsureCounted(CliDsvParser.Parse(body, _host.CliFieldSeparator!), expected, descriptor, body);
            }
            // As-value, once. Not the monitor path's plain-table retry: that is for RouterOS 6's monitors, and the only
            // argument read, inspect, does not exist there at all — the retry would repeat the refusal, at 6.x's
            // per-character echo cost.
            string asValue = await _host.ExecuteReadAsync(CliCommandBuilder.BuildMonitorSnapshot(descriptor.CommandText,
                descriptor.Parameters, string.Empty, includeFilters: true), cancellationToken).ConfigureAwait(false);
            return CliOutputParser.ParseRecords(asValue, _host.CommandFor(descriptor));
        }

        // Misuse of a read method (ExecuteList/ExecuteScalar/…) on an action command — guide to ExecuteNonQuery.
        private NotSupportedException ActionVerbOnReadPath(string commandText)
            => new NotSupportedException(
                $"'{commandText}' is an action command and returns no result set over the {_host.TransportName} " +
                "transport. Invoke it with ExecuteNonQuery() instead of ExecuteList()/ExecuteScalar().");
    }
}
