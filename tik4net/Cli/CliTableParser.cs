using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using tik4net.Connection;

namespace tik4net.Cli
{
    /// <summary>
    /// Parses RouterOS's <b>interactive</b> (non-<c>as-value</c>) command table one line at a time, so a
    /// long-running command can be turned into records while it is still running.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the counterpart of <see cref="CliOutputParser.ParseAsValue"/> for commands that must NOT be
    /// wrapped in <c>:put [… as-value]</c>. Measured on 7.23.2: the wrapped form emits
    /// <b>nothing at all</b> until the command finishes, because <c>:put</c> is handed an already-complete
    /// array — a <c>count=20</c> ping produced one 322-byte burst at +4019 ms and not a byte before it.
    /// The bare interactive form of the same command streams a row per second. So streaming is not a
    /// property of how we read, it is a property of which command shape we send.
    /// </para>
    /// <para>
    /// <b>Why the columns are read by character offset and not by splitting on whitespace.</b> A column
    /// can be empty, and RouterOS still prints the ones after it in their own places. A timed-out ping row
    /// carries only SEQ, HOST and STATUS:
    /// <code>
    ///   SEQ HOST                                     SIZE TTL TIME       STATUS
    ///     0 192.168.88.99                                                timeout
    ///     0 127.0.0.1                                  56  64 107us
    /// </code>
    /// Whitespace-splitting the timeout row yields three tokens and maps <c>timeout</c> onto <c>size</c>.
    /// </para>
    /// <para>
    /// <b>The span rule.</b> Header tokens measured live sit at SEQ[3..5], HOST[7..10], SIZE[48..51],
    /// TTL[53..55], TIME[57..60], STATUS[68..73]; the values under them at 0[4], 127.0.0.1[6..14],
    /// 56[49..50], 64[53..54], 107us[56..60], timeout[67..73]. Note that a value may start ONE character
    /// left of its own header token (<c>107us</c> at 56 under <c>TIME</c> at 57) — RouterOS reserves a
    /// single pad character in front of each column — while a left-aligned value may run far past its
    /// header (<c>192.168.88.99</c> under <c>HOST</c>). Hence a column spans from one character before its
    /// header token up to one character before the next column's, which is the only rule that places every
    /// measured value in the right column in both row shapes above.
    /// </para>
    /// <para>
    /// Field names are the header tokens lower-cased, which is exactly what the binary API calls them
    /// (<c>seq</c>, <c>host</c>, <c>size</c>, <c>ttl</c>, <c>time</c>, <c>status</c>) — so this path is no
    /// less faithful than the as-value one. It is in fact closer: the API reports <c>time=60us</c>,
    /// matching this table, whereas <c>as-value</c> renders the same field as <c>00:00:00.000060</c>.
    /// </para>
    /// <para>
    /// The aggregate line (<c>sent=2 received=2 packet-loss=0% min-rtt=…</c>) is not emitted as a record. The router
    /// prints it after every twentieth reply and at the end, with the header again after it, and it may wrap at the
    /// terminal's width; a read that holds its rows attaches it to the row it follows (<see cref="TryReadSummary"/>).
    /// A stream has already delivered that row.
    /// </para>
    /// </remarks>
    internal sealed class CliTableParser
    {
        // A header token and the character span its column occupies in the data rows below it.
        private struct Column
        {
            internal string? Name; // null for a column that occupies space but names no field (the '#' ordinal)
            internal int Start;   // inclusive
            internal int HeaderEnd; // exclusive: where the header's own text ends
            internal int End;     // exclusive; int.MaxValue for the last column
        }

        private List<Column>? _columns;

        // A 'Flags: A - active' legend was printed: the flag letters then fill the columns in front of the first
        // header, and the first column may not own them (RoMON discover, 6.49.13: 'A AA:BB:CC:DD:EE:FF …' read as
        // address='A AA:BB:CC:DD:EE:FF'). The API reports no such field for these rows.
        private bool _flagsLegend;

        /// <summary>The rows of a whole answer; <see cref="HasHeader"/> then says whether it held a table.</summary>
        internal List<TikRecordSentence> ReadAll(string text)
        {
            var rows = new List<TikRecordSentence>();
            foreach (string line in text.Split((char)10))
            {
                TikRecordSentence? row = Feed(line.TrimEnd((char)13));
                if (row != null)
                    rows.Add(row);
            }
            return rows;
        }

        /// <summary>
        /// Reads an aggregate line, or the part of one that wrapped: every token is <c>name=value</c>. <c>packet-loss</c>
        /// loses its sign, as the binary API writes it.
        /// </summary>
        internal static bool TryReadSummary(string line, out List<KeyValuePair<string, string>> fields)
        {
            fields = new List<KeyValuePair<string, string>>();
            foreach (Match token in Tokens(line))
            {
                int eq = token.Value.IndexOf('=');
                if (eq <= 0)
                    return false;
                string name = token.Value.Substring(0, eq), value = token.Value.Substring(eq + 1);
                fields.Add(new KeyValuePair<string, string>(name, name == "packet-loss" ? value.TrimEnd('%') : value));
            }
            return fields.Count > 0;
        }

        /// <summary>True once a header row has been seen and the column layout is known.</summary>
        internal bool HasHeader => _columns != null;

        /// <summary>
        /// Consumes one line of terminal output and returns the record it holds, or <c>null</c> when the
        /// line is not a data row (echo, header, blank, aggregate summary, prompt).
        /// </summary>
        internal TikRecordSentence? Feed(string? line)
        {
            if (line == null)
                return null;

            string trimmed = line.TrimEnd();
            if (trimmed.Length == 0)
                return null;

            // The interactive footer of a paused-screen command ('-- [Q quit|D dump|C-z pause]', RoMON discover and
            // torch on RouterOS 6.49.13) is no row; read as one it became address='-- [Q quit|D dump|C-z'.
            if (trimmed.TrimStart().StartsWith("-- [", StringComparison.Ordinal))
                return null;

            // A header can appear more than once: traceroute repaints the whole table every round, so a
            // second header means "new frame", not "bad input". Re-deriving the layout also means a table
            // whose column widths change between frames stays parseable.
            if (trimmed.StartsWith("Flags:", StringComparison.Ordinal))
            {
                _flagsLegend = true;
                return null;
            }

            if (IsHeaderLine(trimmed))
            {
                _columns = BuildColumns(trimmed, _flagsLegend);
                return null;
            }

            if (_columns == null)
                return null;              // still before the header: command echo, banner, stray prompt

            if (RouterOsCliLogin.IsShellPrompt(trimmed))
                return null;

            // The aggregate/summary line is 'name=value name=value …'; a data row never contains '=' in
            // its first token. Also covers traceroute's 'Columns: …' declaration, which is not a row.
            string firstToken = trimmed.TrimStart().Split(' ')[0];
            if (firstToken.IndexOf('=') >= 0 || firstToken.EndsWith(":", StringComparison.Ordinal))
                return null;

            var words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int previousEnd = int.MaxValue;
            foreach (var col in _columns)
            {
                int start = Math.Min(col.Start, previousEnd);   // the cell may begin left of its column: see CellEnd
                int cellEnd = CellEnd(line, col);
                previousEnd = cellEnd;
                if (col.Name == null)     // the '#' ordinal — spans the line, names no field
                    continue;
                if (start >= line.Length)
                    continue;
                int end = Math.Min(cellEnd, line.Length);
                if (end <= start)
                    continue;

                string value = line.Substring(start, end - start).Trim();
                if (value.Length > 0 && !IsCutToColumn(line, col, value))
                    words[col.Name] = value;
            }

            // Every column empty → not a row at all (a separator or a stray repaint fragment).
            return words.Count == 0 ? null : new TikRecordSentence(words);
        }

        // Where this column's cell ends in the row: at the column's end, unless that cuts through a word which began past
        // this column's header. Such a word is the next column's, right-aligned and wider than its header: RouterOS 6
        // prints a silent traceroute hop as 'SENT    LAST' over '   1 timeout', which read as sent='1 ti' last='meout'.
        private static int CellEnd(string line, Column col)
        {
            if (col.End >= line.Length || col.End == 0 || line[col.End] == ' ' || line[col.End - 1] == ' ')
                return col.End;
            int word = col.End - 1;
            while (word > 0 && line[word - 1] != ' ')
                word--;
            return word >= col.HeaderEnd ? word : col.End;
        }

        // A value too wide for a fixed-width column is cut to it and ends in '...': a 6.49.13 BGP advertisements row
        // prints the peer 'lab-bgp-chr' as 'lab-b...' in its 8-character PEER column. The cut value is not the field's
        // value, so the field is left out rather than read as it. The last column is never cut (it runs to the line end),
        // and a value that ends in '...' but stops short of its column's end is the value itself.
        private static bool IsCutToColumn(string line, Column col, string value)
            => col.End != int.MaxValue
               && line.Length >= col.End
               && line[col.End - 1] != ' '
               && value.EndsWith("...", StringComparison.Ordinal);

        // RouterOS prints its column headers in upper case. A header line therefore has at least two
        // tokens, contains an upper-case letter and contains no lower-case one — which rejects the command
        // echo ('/ping address=…'), a data row carrying any text value ('107us', 'timeout') and the
        // aggregate line. A hypothetical all-numeric data row would pass that test, but cannot be mistaken
        // for the header in practice: the header is printed before any row, so it is always seen first.
        //
        // Every header token also carries a letter (or is the '#' ordinal), which no numeric cell does: a RoMON
        // discover row reads 'A AA:BB:CC:DD:EE:FF 200 1 AA:BB:CC:DD:EE:FF 1500 CHR 7.24.4 CHR' — no lower-case letter
        // anywhere, since the neighbour is called CHR — and was taken for a new header, so the next row was read
        // against it with values for field names (6.49.13).
        private static bool IsHeaderLine(string line)
        {
            var tokens = Tokens(line);
            if (tokens.Count < 2)
                return false;

            bool anyUpper = false;
            foreach (Match t in tokens)
            {
                bool hasLetter = false;
                foreach (char ch in t.Value)
                {
                    if (char.IsLower(ch)) return false;
                    if (char.IsUpper(ch)) { anyUpper = true; hasLetter = true; }
                }
                if (!hasLetter && t.Value != "#")
                    return false;
            }
            return anyUpper;
        }

        private static List<Column> BuildColumns(string header, bool flagsInFront)
        {
            var tokens = Tokens(header);
            var columns = new List<Column>(tokens.Count);

            for (int i = 0; i < tokens.Count; i++)
            {
                // One character of left pad belongs to the column, except for the first, which owns
                // everything from the start of the line (its value may be wider than its own header) — unless the
                // flag letters are printed there.
                int start = i == 0 && !flagsInFront ? 0 : Math.Max(tokens[i].Index - 1, 0);
                int end = i == tokens.Count - 1 ? int.MaxValue : Math.Max(tokens[i + 1].Index - 1, start);
                string name = tokens[i].Value.ToLowerInvariant();
                // '#' is the terminal's row ordinal (traceroute prints one; ping does not), not a field —
                // the binary API returns '.id' in its place and no field named '#'. Kept as a column so the
                // spans of the real ones stay right, but never emitted as a word.
                columns.Add(new Column
                {
                    Name = name == "#" ? null : name,
                    Start = start,
                    HeaderEnd = tokens[i].Index + tokens[i].Length,
                    End = end,
                });
            }
            return columns;
        }

        private static List<Match> Tokens(string line)
            => Regex.Matches(line, @"\S+").Cast<Match>().ToList();
    }
}
