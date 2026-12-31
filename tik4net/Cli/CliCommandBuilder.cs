using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using tik4net.Connection;
using tik4net.WireTextFormats;

namespace tik4net.Cli
{
    /// <summary>
    /// Translates <see cref="ITikCommand"/> metadata into RouterOS CLI command strings.
    /// All methods are transport-agnostic; the caller (transport layer) is responsible for
    /// appending <c>without-paging</c> on PTY transports before sending to the device.
    /// </summary>
    internal static class CliCommandBuilder
    {
        // ── Path translation ───────────────────────────────────────────────────

        /// <summary>
        /// Converts an API-style path (/ip/address/print) to CLI form (/ip address print).
        /// The leading slash is preserved; segments are joined with spaces.
        /// </summary>
        internal static string ApiPathToCli(string apiPath)
        {
            if (string.IsNullOrWhiteSpace(apiPath))
                return apiPath;

            string trimmed = apiPath.TrimStart('/');
            var parts = trimmed.Split('/');
            foreach (string part in parts)
                RequireWord(part, allowSlash: false, apiPath, "path segment");
            return "/" + string.Join(" ", parts);
        }

        // ── Words the builder types unquoted ──────────────────────────────────

        /// <summary>
        /// Refuses a path segment or a parameter name the CLI would read as more than one word. A value is quoted
        /// (<see cref="QuoteIfNeeded"/>), but a name and the path are typed as they are: on the binary API
        /// <c>comment]; /system reboot; :put [x</c> is one inert word, on a terminal it is three commands. RouterOS
        /// names are letters, digits, <c>-</c>, <c>.</c> and <c>_</c> (<c>.id</c>, <c>.proplist</c>,
        /// <c>mac-address</c>); a name may also hold <c>/</c> (<c>basic-rates-a/g</c> on <c>/interface wireless</c>),
        /// a path segment may not. Nothing outside that set can name a menu or a field, so a refusal turns away
        /// only input the router would refuse too — or run.
        /// </summary>
        /// <exception cref="ArgumentException">The word holds a character outside the set.</exception>
        internal static void RequireName(string name, string role = "parameter name")
            => RequireWord(name, allowSlash: true, name, role);

        private static void RequireWord(string word, bool allowSlash, string whole, string role)
        {
            foreach (char c in word)
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '-' || c == '.' || c == '_' || (allowSlash && c == '/'))
                    continue;
                throw new ArgumentException(
                    $"'{whole}' cannot be sent over the CLI: the {role} '{word}' holds '{c}', and a RouterOS {role} "
                    + "is letters, digits, '-', '.' and '_' only. The CLI types names unquoted, so the character would "
                    + "change the command line.", role == "path segment" ? "commandText" : "name");
            }
        }

        /// <summary>
        /// A row id typed bare (<c>numbers=*1F</c>) when it is one, quoted otherwise: an id from the caller is not
        /// known to be <c>*</c> and hex digits until it is checked.
        /// </summary>
        private static string IdWord(string id)
            => CliValueNormalizer.IsRecordId(id) ? id : QuoteIfNeeded(id)!;

        // ── Print ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds a <c>:put [/path print as-value [where …]]</c> command.
        /// <para>
        /// IMPORTANT: bare <c>print as-value</c> emits NOTHING to an interactive terminal — the
        /// as-value format is only materialised in script context. Wrapping it in <c>:put [ … ]</c>
        /// forces RouterOS to print the value. The result is a single line where records are
        /// concatenated with <c>;</c> and each record starts at <c>.id=</c> (see <see cref="CliOutputParser"/>).
        /// No <c>without-paging</c> is needed inside <c>:put</c> (script context does not page).
        /// </para>
        /// </summary>
        /// <param name="apiPath">API-style path of the printed menu.</param>
        /// <param name="parameters">Command parameters (filters and words).</param>
        /// <param name="asJson">
        /// When set, the print is wrapped in <c>:serialize to=json [ … ]</c> so the result comes back as
        /// escaped JSON instead of the separator-ambiguous <c>as-value</c> form — see
        /// <see cref="CliJsonParser"/> for why that matters and <see cref="TikTransportHints.SerializeRead"/>
        /// for how a command asks for it. Requires RouterOS 7.13+; <see cref="CliConnectionBase"/> owns
        /// the fallback for older routers.
        /// </param>
        /// <param name="fromIndices">
        /// The <c>from=</c> row selector of a paged read — <see cref="WindowVariable"/> inside a window —
        /// or <c>null</c> for a whole-table read. See <see cref="AppendFrom"/> for where it has to go.
        /// </param>
        internal static string BuildPrint(string apiPath, IList<ITikCommandParameter> parameters, bool asJson = false,
                                          string? fromIndices = null)
            => WrapPut(BuildPrintExpression(apiPath, parameters, fromIndices), asJson);

        /// <summary>
        /// The bare print expression <see cref="BuildPrint"/> wraps — <c>/path print … as-value …</c>, with no
        /// <c>:put</c> around it — so a caller can bind it to a variable instead (<see cref="BuildCountedRead"/>).
        /// </summary>
        /// <param name="apiPath">API-style path of the printed menu.</param>
        /// <param name="parameters">Command parameters (filters and words).</param>
        /// <param name="fromIndices">The <c>from=</c> row selector of a window, or <c>null</c>.</param>
        /// <param name="proplist">
        /// Field names for the CLI's own <c>proplist=</c>, or <c>null</c> for every field. Only for names known to
        /// the menu: one unknown name refuses the whole read ("input does not match any value of value-name") —
        /// see <see cref="BuildProplistCheck"/> and <see cref="TikTransportHints.FlagFields"/>.
        /// </param>
        /// <param name="showSensitive">Adds <c>show-sensitive</c>: RouterOS 7 leaves secrets out of a terminal print
        /// unless asked (<see cref="TikTransportHints.ShowSensitive"/>). The caller leaves it off for a menu that refused
        /// the word (RouterOS 6 has none and prints secrets anyway).</param>
        internal static string BuildPrintExpression(string apiPath, IList<ITikCommandParameter> parameters,
                                                    string? fromIndices = null, string? proplist = null,
                                                    bool showSensitive = false)
        {
            string cliBase = ApiPathToCli(apiPath);
            var sb = new StringBuilder();
            sb.Append(cliBase);

            // A table read asks for the full field set with a 'detail' NameValue parameter, which the print
            // driver adds itself (CliPrintDriver). Bare 'print as-value' returns only the summary columns
            // (e.g. /interface omits default-name, mtu, rx-byte…); 'print detail as-value' returns all.
            if (HasNameValueFlag(parameters, "detail"))
                sb.Append(" detail");
            // RouterOS 7 leaves secrets out of a terminal print unless asked; the API returns them.
            if (showSensitive)
                sb.Append(" show-sensitive");

            // Some commands (e.g. /interface/ethernet/monitor) require a 'numbers=<name>' NameValue
            // parameter to identify the target interface, and a flag-style 'once' parameter to take a
            // single snapshot instead of running continuously.  These must be passed before 'as-value'.
            string? numbersValue = FindNameValueParam(parameters, "numbers");
            if (numbersValue != null)
            {
                sb.Append(" numbers=");
                sb.Append(QuoteIfNeeded(numbersValue));
            }
            if (HasNameValueFlag(parameters, "once"))
                sb.Append(" once");

            sb.Append(" as-value");
            if (!string.IsNullOrEmpty(proplist))
            {
                foreach (string field in proplist!.Split(','))
                    RequireName(field, "proplist field");
                sb.Append(" proplist=").Append(proplist);
            }

            string whereClause = BuildWhereClause(parameters);
            if (fromIndices == WindowVariable && SelectsWindowByWhere(apiPath))
                whereClause = string.IsNullOrEmpty(whereClause) ? WindowWhereClause : WindowWhereClause + " && (" + whereClause + ")";
            else
                AppendFrom(sb, fromIndices);
            AppendWhere(sb, whereClause);

            return sb.ToString();
        }

        /// <summary>
        /// Asks whether the menu knows every field in <paramref name="proplist"/>, without reading a row:
        /// <c>:put [/path print as-value proplist=… where false]</c>. The router answers nothing when it does,
        /// and <c>input does not match any value of value-name</c> when one name is unknown — the refusal does
        /// not depend on the rows, so <c>where false</c> costs no data (7.17, 7.19.6).
        /// </summary>
        /// <param name="apiPath">The print command's path, verb included (<c>/interface/print</c>).</param>
        /// <param name="proplist">The names to check, comma-separated.</param>
        internal static string BuildProplistCheck(string apiPath, string proplist)
            => ":put [" + BuildPrintExpression(apiPath, new List<ITikCommandParameter>(), null, proplist) + " where false]";

        /// <summary>
        /// The router's answer when a <c>proplist=</c> names a field the menu does not have (7.17, 7.19.6, 7.24.4).
        /// </summary>
        internal const string ProplistRefusal = "input does not match any value of value-name";

        /// <summary>
        /// One row of <c>/ip service</c> — whose <c>disabled</c> flag exists on every RouterOS version and which
        /// every user group may read — to learn whether this router's <c>as-value</c> prints flag fields: 7.20+
        /// does, earlier versions do not.
        /// </summary>
        internal const string FlagsProbe = ":put [/ip service print as-value from=0]";

        /// <summary>
        /// Whether this router's <c>print</c> takes a <c>proplist=</c> at all:
        /// <c>:put [/ip service print as-value proplist=name where false]</c>. RouterOS 7 answers nothing;
        /// RouterOS 6 has no such argument and answers <c>expected end of command</c> at the column
        /// <c>proplist</c> starts on (measured on 6.49.13: column 34 for this command).
        /// </summary>
        /// <remarks>
        /// <c>/ip service</c> has a <c>name</c> on every version and every group may read it, and the same
        /// command without the <c>proplist=</c> is accepted on 6.49.13 — so the argument is the only thing
        /// the refusal can be about. Asked once per connection: it is a property of the RouterOS version,
        /// not of the menu.
        /// </remarks>
        internal const string ProplistSupportProbe =
            ":put [/ip service print as-value proplist=name where false]";

        /// <summary>
        /// The router's answer to an argument its parser does not know — how RouterOS 6 refuses
        /// <c>proplist=</c> (<see cref="ProplistSupportProbe"/>).
        /// </summary>
        internal const string ArgumentRefusal = "expected end of command";

        /// <summary>
        /// The ids of the rows a flag is set on: <c>:put [/ip route find (active=yes)]</c>, answering
        /// <c>*30000001;*4206a543</c>.
        /// </summary>
        /// <remarks>
        /// What reads flag fields on a router with no <c>proplist=</c>. The answer is ids and nothing else,
        /// so it costs a fraction of the rows it describes, and every row the query does not name has the flag
        /// off. The clause is parenthesised, which is what makes it the <c>where</c> grammar rather than the
        /// verb's arguments — and in that grammar a boolean is <c>yes</c>/<c>no</c>, never <c>true</c>/<c>false</c>
        /// (Docs/findings-cli.md). Verified on 6.49.13 for <c>/ip route active</c>, <c>/interface running</c>,
        /// <c>disabled</c> and <c>dynamic</c>.
        /// </remarks>
        /// <param name="apiPath">The print command's path, verb included (<c>/ip/route/print</c>).</param>
        /// <param name="flagName">One flag field's name.</param>
        internal static string BuildFlagIdQuery(string apiPath, string flagName)
        {
            RequireName(flagName, "field name");
            return ":put [" + MenuPathToCli(apiPath) + " find (" + flagName + "=yes)]";
        }

        /// <summary>
        /// The first row's value of a field: <c>:put [/ip route get [:pick [find] 0] connect]</c>. Asked when
        /// <see cref="BuildFlagIdQuery"/> named no row, because RouterOS 6 answers <c>find (x=yes)</c> with nothing for a
        /// flag set nowhere, for a field that is no flag, and for a name the menu does not have alike (6.49.13). A flag
        /// answers <c>true</c>/<c>false</c>; <c>get</c> refuses an unknown name with <see cref="ProplistRefusal"/> on
        /// 6.49.13 and 7.24.4.
        /// </summary>
        internal static string BuildFieldValueQuery(string apiPath, string fieldName)
            => BuildFieldValueQuery(apiPath, "[:pick [find] 0]", fieldName);

        /// <summary>
        /// One row's value of a field, printed as stored: <c>:put [/system script get *5 source]</c>, or for a singleton
        /// (<paramref name="rowSelector"/> empty) <c>:put [/system note get note]</c>. Unlike <c>as-value</c> it does not
        /// run a value's <c>;</c> and <c>=</c> into further fields — measured on 6.49.13 and 7.24.4.
        /// </summary>
        internal static string BuildFieldValueQuery(string apiPath, string rowSelector, string fieldName)
        {
            RequireName(fieldName, "field name");
            return ":put [" + MenuPathToCli(apiPath) + " get " + (rowSelector.Length > 0 ? rowSelector + " " : "") + fieldName + "]";
        }

        /// <summary>Ends a <see cref="BuildFreeTextQuery"/> answer, after one line break of its own.</summary>
        internal const string FreeTextEnd = "#tik4net-end-of-value";

        /// <summary>
        /// A free-text value exactly as stored: <c>:put ([/system script get *5 source] . "\n#tik4net-end-of-value")</c>.
        /// The terminal read trims every line ending at the end of an answer, so a value's own trailing line breaks
        /// would be lost with <see cref="BuildFieldValueQuery(string, string, string)"/>; behind the marker they are
        /// not. An empty value answers nothing at all (6.49.13 and 7.24.4).
        /// </summary>
        internal static string BuildFreeTextQuery(string apiPath, string rowSelector, string fieldName)
        {
            RequireName(fieldName, "field name");
            return ":put ([" + MenuPathToCli(apiPath) + " get " + (rowSelector.Length > 0 ? IdWord(rowSelector) + " " : "")
                   + fieldName + "] . \"\\n" + FreeTextEnd + "\")";
        }

        /// <summary>
        /// <c>:put [expression]</c>, or <c>:put [:serialize to=json [expression]]</c> — how a print is made
        /// to write its value to the terminal (see <see cref="BuildPrint"/>).
        /// </summary>
        internal static string WrapPut(string expression, bool asJson)
            => asJson ? ":put [:serialize to=json [" + expression + "]]" : ":put [" + expression + "]";

        /// <summary>
        /// A whole-table read that also states how many records its answer carries: binds the print to a
        /// variable, writes it exactly as <see cref="WrapPut"/> would, then writes one <see cref="CountMarker"/>
        /// line.
        /// </summary>
        /// <remarks>
        /// <para><c>:put $d</c> is byte-identical to <c>:put [expression]</c>, and
        /// <c>:serialize to=json $d</c> to the direct form — both measured on 7.24, on a list menu and a
        /// singleton — so binding the answer changes nothing about how it is parsed.</para>
        /// <para>The marker is <c>#n=&lt;len&gt;/&lt;kind&gt;</c>, and the kind is not decoration. A
        /// singleton's (or a monitor snapshot's) <c>print as-value</c> is ONE record held as a keyed array,
        /// and <c>[:len]</c> of that counts its <b>fields</b> — <c>/system identity</c> gives 1, <c>/ip dns</c>
        /// 19. <c>[:find $d [:pick $d 0]]</c> tells the two apart: a list answers the index <c>0</c>
        /// (<c>num</c>), a keyed array <c>nil</c>. Its first element's own type cannot, since a singleton's
        /// first field can itself be an array. See Docs/findings-cli.md §1 and
        /// <see cref="ExpectedRecordCount"/>.</para>
        /// </remarks>
        internal static string BuildCountedRead(string expression, bool asJson)
            => ":local d [" + expression + "]; "
             + (asJson ? ":put [:serialize to=json $d]; " : ":put $d; ")
             + CountLine;

        private const string CountLine = ":put (\"" + CountMarker + "\" . [:len $d] . \"/\" . [:typeof [:find $d [:pick $d 0]]])";

        /// <summary>Prefix of the trailing line a counted read emits — <c>#n=&lt;len&gt;/&lt;kind&gt;</c>.</summary>
        internal const string CountMarker = "#n=";

        /// <summary>
        /// Refuses a field separator RouterOS or the command line cannot take (see
        /// <see cref="ITikCliFieldSeparatorConnection.CliFieldSeparator"/>). <c>null</c> is allowed: as-value only.
        /// </summary>
        internal static void ValidateFieldSeparator(string? separator)
        {
            if (separator == null)
                return;
            if (separator.Length == 0 || separator.Length > 3)
                throw new ArgumentException("A CLI field separator is one to three characters (RouterOS: \"value of "
                    + "delimiter should not be longer than 3\"); use null to read as-value only.", nameof(separator));
            foreach (char c in separator)
                if (c < '!' || c > '~' || c == '"' || c == '\\' || c == '$' || c == ';')
                    throw new ArgumentException("A CLI field separator takes printable characters other than "
                        + "'\"', '\\', '$' and ';': RouterOS refuses a control character (\"invalid delimiter\"), the "
                        + "command line would need the others escaped, and ';' is the separator it replaces.",
                        nameof(separator));
        }

        /// <summary>
        /// Writes each row of the array <c>$d</c> as its own DSV block — the row's field names on one line, its values
        /// on the next, separated by <paramref name="separator"/> (see <see cref="CliDsvParser"/>).
        /// </summary>
        /// <remarks>
        /// <para>Per row, not the whole array: <c>dsv.remap</c> over the array writes ONE header for every row, so a
        /// field one row lacks becomes an empty cell — the API leaves it out — and on <c>/interface</c> a value landed
        /// under another row's column (7.24.4). Serialized alone, each row names exactly the fields it has.</para>
        /// <para>A singleton's print is one keyed array, not a list of them; <c>[:find $d [:pick $d 0]]</c> tells
        /// them apart as in <see cref="BuildCountedRead"/>.</para>
        /// </remarks>
        internal static string DsvRows(string separator, bool maybeSingleton)
        {
            string one(string v) => ":put [:serialize to=dsv delimiter=\"" + separator + "\" options=dsv.remap ({" + v + "})]";
            string rows = ":foreach r in=$d do={" + one("$r") + "}";
            return maybeSingleton
                ? ":if ([:len $d] > 0) do={:if ([:typeof [:find $d [:pick $d 0]]]=\"nil\") do={" + one("$d") + "} else={" + rows + "}}"
                : rows;
        }

        /// <summary>
        /// <see cref="BuildCountedRead"/> with every row written as DSV (<see cref="DsvRows"/>) instead of as-value.
        /// </summary>
        internal static string BuildCountedDsvRead(string expression, string separator)
            => ":local d [" + expression + "]; " + DsvRows(separator, maybeSingleton: true) + "; " + CountLine;

        /// <summary>
        /// Whether the router serializes DSV with <paramref name="separator"/>: <c>:put [:typeof [:serialize …]]</c>
        /// answers <c>str</c> on RouterOS 7; 6.x answers <c>bad command name serialize</c>, and a separator RouterOS
        /// refuses <c>invalid delimiter</c>.
        /// </summary>
        internal static string BuildDsvProbe(string separator)
            => ":put [:typeof [:serialize to=dsv delimiter=\"" + separator + "\" ({1})]]";

        /// <summary>True when <see cref="BuildDsvProbe"/> was answered <c>str</c>.</summary>
        internal static bool IsDsvProbeAccepted(string answer)
            => string.Equals((answer ?? string.Empty).Trim(), "str", StringComparison.Ordinal);

        /// <summary>A window's print written as DSV rows — a window is a list, never a singleton.</summary>
        internal static string WrapDsv(string expression, string separator)
            => ":local d [" + expression + "]; " + DsvRows(separator, maybeSingleton: false);

        /// <summary>
        /// The number of records a counted read's answer must carry, from its marker's tail
        /// (<c>1672/num</c>), or <c>-1</c> when the tail is not one this builder produces.
        /// </summary>
        /// <remarks>
        /// <c>num</c> is a list, so the length is the row count. Anything else is one keyed record — or none
        /// at all when the length is 0, which is how an empty table answers (<c>0/nil</c>).
        /// </remarks>
        internal static int ExpectedRecordCount(string markerTail)
        {
            string tail = (markerTail ?? string.Empty).Trim();
            int slash = tail.IndexOf('/');
            if (slash <= 0)
                return -1;
            if (!int.TryParse(tail.Substring(0, slash), NumberStyles.None, CultureInfo.InvariantCulture, out int len))
                return -1;
            string kind = tail.Substring(slash + 1);
            if (kind == "num")
                return len;
            if (kind == "nil")
                return len == 0 ? 0 : 1;
            return -1;
        }

        /// <summary>
        /// Appends the <c>from=</c> row selector of a paged read.
        /// </summary>
        /// <remarks>
        /// <para><b>Position matters and the failure is silent.</b> <c>where</c> consumes everything that
        /// follows it, so <c>… as-value where chain=x from=0,1</c> swallows the <c>from=</c> into the
        /// expression and RouterOS answers with the WHOLE table — measured at 1672 rows where 2 were asked
        /// for. Placed before <c>where</c>, both apply: the slice is taken first and the filter is applied
        /// inside it.</para>
        /// <para><c>from=</c> takes a comma-separated list of positional indices or <c>.id</c> values, or an
        /// array of them; a range (<c>from=0-4</c>) is a syntax error, and an index past the last row answers
        /// <c>no such item</c> rather than returning fewer rows. That is why a paged read selects by an array
        /// of ids taken with <c>:pick</c>, which clamps, rather than by positions
        /// (<see cref="BuildPagedWindow"/>). See Docs/findings-cli.md §1.</para>
        /// </remarks>
        private static void AppendFrom(StringBuilder sb, string? fromIndices)
        {
            if (string.IsNullOrEmpty(fromIndices))
                return;
            sb.Append(" from=");
            sb.Append(fromIndices);
        }

        /// <summary>
        /// Wraps one slice of a paged read: takes a window of ids with <c>:pick</c>, prints the rows it
        /// names, and states how many ids the window held.
        /// </summary>
        /// <remarks>
        /// <para><c>:pick</c> is what makes the common case free. It <b>clamps</b> — a window past the end
        /// yields an empty array rather than an error — so a table smaller than one page is answered by the
        /// first request, with no row-count round trip to pay for first. Measured over MAC-Telnet, a two-row
        /// read costs 177 ms this way against 400 ms when a count query precedes it.</para>
        /// <para>The <c>:if</c> is not decoration: <c>from=</c> rejects an <b>empty</b> array outright
        /// (<c>invalid value for argument from</c>), which a table whose size is an exact multiple of the
        /// page would otherwise hit on its last window. Guarding it is better than reading that error as
        /// end-of-data, because a wording that ever covered something else would turn a real failure into a
        /// silently short table.</para>
        /// <para>A filtered read passes its clause in <paramref name="findClause"/>, so the window covers
        /// MATCHING rows only and the print inside it carries no <c>where</c> of its own. Applying the filter
        /// inside an unfiltered window is correct too, but it multiplies the work instead of shrinking it —
        /// 49 of 1672 mangle rows cost 1190 ms that way against 72 ms with the filter in the <c>find</c>
        /// (7.24, router-side, page size 20), and it would break what <see cref="WindowMarker"/> means.</para>
        /// <para><b>The parentheses around the clause are load-bearing, and silently so.</b> A bare
        /// <c>find name=value</c> is parsed as the verb's ARGUMENTS: a leading <c>!</c> is a syntax error
        /// (<c>find !(x)</c>) and an unknown field is refused by name (<c>bad parameter</c>) where
        /// <c>where</c> simply matches nothing. Wrapped in one pair of parentheses the clause is an
        /// EXPRESSION, parsed by the same grammar <c>where</c> uses, and every form
        /// <see cref="BuildWhereClause"/> emits then selects the same rows in the same order as <c>where</c>
        /// — verified on 7.24 by id sequence for equality, <c>!=</c>, <c>&gt;</c>, <c>&lt;</c>, <c>~</c>, a
        /// bare name, <c>=""</c>, <c>(a || b)</c>, <c>(a &amp;&amp; b)</c>, <c>!(a)</c>, a top-level
        /// <c>&amp;&amp;</c> join, a quoted value, an unknown field and no match. See
        /// Docs/findings-cli.md §1.</para>
        /// </remarks>
        internal static string BuildPagedWindow(string apiPath, string printCommand, int offset, int pageSize,
                                                string? findClause = null)
        {
            return WindowOfIds(apiPath, offset, pageSize, findClause)
                 + ":if ([:len $w] > 0) do={ " + printCommand + " }; "
                 + ":put (\"" + WindowMarker + "\" . [:len $w])";
        }

        /// <summary>
        /// The same window as <see cref="BuildPagedWindow"/>, printed one id at a time with the id written in front
        /// of each row: <c>:foreach i in=$w do={ :put (".id=" . $i . ";" . [:tostr [print … from=$i]]) }</c>.
        /// </summary>
        /// <remarks>
        /// For the menus whose <c>print as-value from=</c> leaves <c>.id</c> out. RouterOS 6.49.13 does it on
        /// <c>/system/package</c> and <c>/ip/ipsec/policy</c> (the policy row carries <c>.nextid</c> in its place),
        /// while the unwindowed print of the same menus carries it — and the parser starts a record at each
        /// <c>.id=</c>, so the package's 13 rows read as one. <c>:tostr</c> of the print writes the row exactly as
        /// <c>:put</c> does (measured there). A menu that does print ids would get the id twice, so this form is a
        /// fallback taken only after a window came back without one.
        /// </remarks>
        internal static string BuildPagedWindowIdPerRow(string apiPath, string printExpression, int offset,
                                                        int pageSize, string? findClause = null)
        {
            return WindowOfIds(apiPath, offset, pageSize, findClause)
                 + ":foreach i in=$w do={ :put (\".id=\" . $i . \";\" . [:tostr [" + printExpression + "]]) }; "
                 + ":put (\"" + WindowMarker + "\" . [:len $w])";
        }

        private static string WindowOfIds(string apiPath, int offset, int pageSize, string? findClause)
            => ":local w [:pick [" + MenuPathToCli(apiPath)
             + (string.IsNullOrEmpty(findClause) ? " find" : " find (" + findClause + ")") + "] "
             + offset.ToString(CultureInfo.InvariantCulture) + " "
             + (offset + pageSize).ToString(CultureInfo.InvariantCulture) + "]; ";

        /// <summary>The selector a per-row window's print uses — the one id <see cref="BuildPagedWindowIdPerRow"/> binds.</summary>
        internal const string RowVariable = "$i";

        /// <summary>The selector a paged window's print uses — the window array the wrapper bound.</summary>
        internal const string WindowVariable = "$w";

        /// <summary>
        /// Menus whose windowed print selects the window's rows with a <c>where</c> over its ids instead of
        /// <c>from=</c>, because <c>from=</c> makes the print say more than the API does.
        /// </summary>
        /// <remarks>
        /// <c>/file</c>: RouterOS prints a file's <c>contents</c> only up to 4095 bytes — the API, REST and an
        /// unwindowed CLI print all leave it out from 4096 on (measured on 7.21.5 with files of 4094–4097 bytes) —
        /// but <c>print … from=</c> prints the contents of EVERY row it names, whatever the size. A windowed read
        /// of a router with User Manager's files then carried a 103 KB SQLite WAL and a PNG, ~216 KB in all, and
        /// MAC-Telnet's session died under it; WinBox-over-MAC read the binary PNG the API leaves out. The
        /// <c>where</c> form costs a pass over the table per window, which is why it is not the default.
        /// <para><c>/log</c>: its print refuses <c>from=</c>, and as one command its ~100 KB is more than MAC-Telnet carries
        /// (<c>Docs/findings-mactelnet.md</c> §9.6): refused 2 reads in 3 on 7.21.5, with or without <c>detail</c>.</para>
        /// </remarks>
        private static readonly HashSet<string> WindowByWhere =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/file", "/log" };

        /// <summary>
        /// Whether a window of <paramref name="apiPath"/> (a print command's path, verb included) selects its rows with a
        /// <c>where</c> over the window's ids rather than <c>from=</c> — see <see cref="WindowByWhere"/>.
        /// </summary>
        /// <remarks>
        /// Such a print <b>skips</b> an id that vanished between the window's <c>find</c> and its <c>print</c>, where
        /// <c>from=</c> aborts the line: on a full 1000-line <c>/log</c>, five lines logged in between made a window of
        /// 100 ids print 95 rows (7.21.5). So the window's answer states the rows it printed as well, and the read is
        /// checked against that (<see cref="BuildCountedRead"/> inside the window).
        /// </remarks>
        internal static bool SelectsWindowByWhere(string apiPath)
            => WindowByWhere.Contains(TikPath.Parent(apiPath));

        /// <summary>The rows of window <see cref="WindowVariable"/>, as a <c>where</c> clause (7.21.5).</summary>
        internal const string WindowWhereClause = "([:typeof [:find $w $\".id\"]]=\"num\")";

        /// <summary>
        /// Prefix of the trailing line a paged window emits, carrying how many <b>ids the window held</b>.
        /// </summary>
        /// <remarks>
        /// It is the router's own statement of how many rows the answer must carry — the window's print
        /// never carries a filter of its own, so every id in it names one row — and it ends the loop. The
        /// records parsed from the answer are checked against it rather than trusted in its place: a count
        /// that disagrees means rows were lost on the way, or split by the parser, and the read is refused. A window
        /// selected by <c>where</c> (<see cref="SelectsWindowByWhere"/>) skips a row that vanished after its
        /// <c>find</c>, so its print states its own count (<see cref="CountMarker"/>) and is checked against that.
        /// </remarks>
        internal const string WindowMarker = "#w=";

        /// <summary>The menu without its verb — <c>/ip/firewall/mangle/print</c> gives <c>/ip firewall mangle</c>.</summary>
        internal static string MenuPathToCli(string apiPath)
            => ApiPathToCli(TikPath.Parent(apiPath ?? string.Empty));

        /// <summary>
        /// Builds a <c>:put [/path print stats as-value [where …]]</c> command.
        /// Used as the second query in the two-query path for entities with <c>IncludeCliStats</c>.
        /// Does NOT include <c>detail</c> — <c>stats</c> and <c>detail</c> are mutually exclusive
        /// in RouterOS CLI (adding both yields only the stats columns).
        /// </summary>
        /// <param name="apiPath">API-style path of the printed menu.</param>
        /// <param name="parameters">Command parameters (filters and words).</param>
        /// <param name="asJson">
        /// Applies the same <c>:serialize to=json</c> wrapping as <see cref="BuildPrint"/>, so an entity
        /// asking for both the stats merge and JSON gets JSON for both halves of it.
        /// </param>
        /// <param name="fromIndices">The same row selector as <see cref="BuildPrint"/> takes.</param>
        internal static string BuildPrintStats(string apiPath, IList<ITikCommandParameter> parameters, bool asJson = false,
                                               string? fromIndices = null)
            => WrapPut(BuildPrintStatsExpression(apiPath, parameters, fromIndices), asJson);

        /// <summary>The bare expression <see cref="BuildPrintStats"/> wraps, as <see cref="BuildPrintExpression"/>.</summary>
        internal static string BuildPrintStatsExpression(string apiPath, IList<ITikCommandParameter> parameters,
                                                         string? fromIndices = null)
        {
            string cliBase = ApiPathToCli(apiPath);
            var sb = new StringBuilder();
            sb.Append(cliBase);
            sb.Append(" stats as-value");
            AppendFrom(sb, fromIndices);

            AppendWhere(sb, BuildWhereClause(parameters));
            return sb.ToString();
        }

        private static void AppendWhere(StringBuilder sb, string whereClause)
        {
            if (!string.IsNullOrEmpty(whereClause))
                sb.Append(" where ").Append(whereClause);
        }

        // ── Monitor snapshot ───────────────────────────────────────────────────

        /// <summary>
        /// Builds a pollable monitor snapshot: <c>:put [/path &lt;inputs&gt; &lt;modifier&gt; as-value]</c>.
        /// The command's NameValue parameters are emitted as the monitor's inputs (e.g.
        /// <c>interface=ether1</c>, <c>address=8.8.8.8</c>); an empty-valued parameter is emitted as a bare
        /// flag. <paramref name="snapshotModifier"/> (e.g. <c>once</c>, <c>count=1</c>, <c>duration=1</c> —
        /// see <see cref="CliMonitorVerbs"/>) is appended unless the caller already supplied that token.
        /// Wrapping in <c>:put [ … ]</c> forces RouterOS to materialise the as-value line (bare
        /// <c>as-value</c> prints nothing to a terminal — see <see cref="BuildPrint"/>).
        /// </summary>
        /// <param name="apiPath">API-style path of the monitor command.</param>
        /// <param name="parameters">Command parameters — the monitor's inputs.</param>
        /// <param name="snapshotModifier">Per-verb snapshot token; see <see cref="CliMonitorVerbs"/>.</param>
        /// <param name="includeFilters">
        /// Set on the READ path (<c>ExecuteList</c>/<c>LoadList</c> of <c>/ping</c>, <c>/tool/traceroute</c>, …),
        /// where <c>TikGenericCommand.ResolveParamsForRead</c> has already rewritten the caller's Default-format
        /// parameters to Filter format. A monitor has no query semantics, so a Filter parameter here can only be
        /// that rewrite. Same reasoning, and the same flag name, as <see cref="BuildNonQuery"/> uses for <c>/tool/wol</c>.
        /// </param>
        internal static string BuildMonitorSnapshot(string apiPath, IList<ITikCommandParameter> parameters,
            string snapshotModifier, bool includeFilters = false)
        {
            var sb = new StringBuilder(":put [");
            sb.Append(ApiPathToCli(apiPath));
            AppendMonitorInputs(sb, parameters, snapshotModifier, includeFilters);
            sb.Append(" as-value]");
            return sb.ToString();
        }

        /// <summary>
        /// Builds the same monitor command in its <b>bare interactive</b> form — <c>/path &lt;inputs&gt;
        /// &lt;modifier&gt;</c>, with no <c>:put [ … ]</c> wrapper and no <c>as-value</c> — for a caller that
        /// wants the rows AS THEY HAPPEN rather than in one lump at the end.
        /// </summary>
        /// <remarks>
        /// The wrapper is what costs the streaming: <c>:put</c> is handed a completed array, so the router
        /// prints nothing until the command has finished. Measured on 7.23.2, a <c>count=5</c> ping
        /// wrapped in <c>:put [… as-value]</c> emitted its first byte of data at +4019 ms and all five rows
        /// at once; the same ping unwrapped emitted the header at +58 ms and then a row every ~1000 ms.
        /// <para>
        /// The output is therefore RouterOS's fixed-width table rather than an as-value line, and is read by
        /// <see cref="CliTableParser"/>. Callers that want one complete result set and do not care when it
        /// arrives should keep using <see cref="BuildMonitorSnapshot"/> — the as-value form needs no column
        /// arithmetic and is the safer parse.
        /// </para>
        /// </remarks>
        internal static string BuildInteractiveMonitor(string apiPath, IList<ITikCommandParameter> parameters, string snapshotModifier,
            bool includeFilters = false)
        {
            var sb = new StringBuilder(ApiPathToCli(apiPath));
            AppendMonitorInputs(sb, parameters, snapshotModifier, includeFilters);
            return sb.ToString();
        }

        // Appends the monitor's inputs (NameValue parameters; an empty value becomes a bare flag) followed
        // by the snapshot modifier, unless the caller already supplied a parameter of that name.
        // includeFilters: see BuildMonitorSnapshot — on the read path the inputs arrive in Filter format.
        private static void AppendMonitorInputs(StringBuilder sb, IList<ITikCommandParameter> parameters,
            string snapshotModifier, bool includeFilters = false)
        {
            string? modName = string.IsNullOrEmpty(snapshotModifier) ? null : snapshotModifier.Split('=')[0];
            bool modifierAlreadyPresent = false;
            foreach (var p in parameters)
                if (modName != null && string.Equals(p.Name, modName, System.StringComparison.OrdinalIgnoreCase)
                    && (includeFilters || p.ParameterFormat != TikCommandParameterFormat.Filter))
                    modifierAlreadyPresent = true;

            AppendInputs(sb, parameters, includeFilters);

            if (!string.IsNullOrEmpty(snapshotModifier) && !modifierAlreadyPresent)
            {
                sb.Append(' ');
                sb.Append(snapshotModifier);
            }
        }

        /// <summary>
        /// Command inputs the terminal takes by their bare name only: <c>/ping … do-not-fragment=yes</c> is
        /// <c>expected end of command</c> (7.21.5, 6.49.21) where the API and REST take both <c>yes</c> and <c>no</c>. True
        /// sends the name, false leaves it out.
        /// </summary>
        private static readonly HashSet<string> BareCommandFlags =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "do-not-fragment" };

        // The command's own inputs, an empty value a bare flag. A Filter-format parameter is one only on the read path, where
        // the inputs arrive in that format. The names in 'excluded' are the builder's own.
        private static void AppendInputs(StringBuilder sb, IList<ITikCommandParameter> parameters, bool includeFilters,
            params string[] excluded)
        {
            foreach (var p in parameters)
            {
                if (p.ParameterFormat == TikCommandParameterFormat.Filter && !includeFilters)
                    continue;
                if (p.Name == TikSpecialProperties.Id || IsSpecialParam(p.Name))
                    continue;
                if (Array.Exists(excluded, name => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                    continue;

                RequireName(p.Name);
                bool bareFlag = BareCommandFlags.Contains(p.Name) && TikBoolText.TryParse(p.Value, out _);
                if (bareFlag && !TikBoolText.IsTrue(p.Value))
                    continue;

                sb.Append(' ');
                sb.Append(p.Name);
                if (!bareFlag && !string.IsNullOrEmpty(p.Value))
                {
                    sb.Append('=');
                    sb.Append(QuoteIfNeeded(p.Value));
                }
            }
        }

        /// <summary>
        /// A verb that is neither a table nor anything else listed (<see cref="CliReadShape.Other"/>):
        /// <c>:put [/path verb inputs]</c>. No <c>as-value</c>, which most verbs take for their first positional argument
        /// (<c>:put [/ip address find as-value]</c> answers nothing where <c>find</c> answers the ids; 7.25, 7.21.5, 6.49.21),
        /// and the row, if it names one, by <c>numbers=</c>.
        /// </summary>
        internal static string BuildOtherVerbRead(string apiPath, IList<ITikCommandParameter> parameters)
        {
            var sb = new StringBuilder(":put [");
            sb.Append(ApiPathToCli(apiPath));
            string? id = FindIdParam(parameters);
            if (!string.IsNullOrEmpty(id))
                sb.Append(" numbers=").Append(QuoteIfNeeded(id));
            AppendInputs(sb, parameters, includeFilters: true);
            sb.Append(']');
            return sb.ToString();
        }

        /// <summary>
        /// True for <c>/execute</c> with <c>as-string</c>: a read whose answer is the script's own output, read by
        /// <see cref="BuildExecuteAsString"/> rather than as <see cref="BuildOtherVerbRead"/>.
        /// </summary>
        internal static bool IsExecuteAsString(string apiPath, IList<ITikCommandParameter> parameters)
            => string.Equals(TikPath.Normalize(apiPath), "/execute", StringComparison.OrdinalIgnoreCase)
               && parameters.Any(p => string.Equals(p.Name, "as-string", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// <c>:put [:convert to=base64 [/execute inputs]]</c>: the output of a script run with <c>as-string</c>, as base64
        /// (<see cref="TryDecodeBase64"/>).
        /// </summary>
        /// <remarks>
        /// The output is the script's text, which a terminal cannot carry as it is: a line like <c>.id=*1;name=x</c> reads
        /// as a record, <c>failure: x</c> as an error, and line ends are rewritten. <c>:serialize to=json</c> does not help:
        /// it prints the output <c>2</c> as the number <c>2.000000</c>. Base64 is exact - CR LF and UTF-8 included,
        /// measured on 7.25.3 and 7.21.5 - and a refusal of the line itself (RouterOS 6 has neither <c>as-string</c> nor
        /// <c>:convert</c>) is text that is not base64.
        /// </remarks>
        internal static string BuildExecuteAsString(string apiPath, IList<ITikCommandParameter> parameters)
        {
            var sb = new StringBuilder(":put [:convert to=base64 [");
            sb.Append(ApiPathToCli(apiPath));
            AppendInputs(sb, parameters, includeFilters: true);
            sb.Append("]]");
            return sb.ToString();
        }

        /// <summary>
        /// Decodes the answer of <see cref="BuildExecuteAsString"/>: the text, in <paramref name="encoding"/>; false when the
        /// answer is not base64, which makes it the console's complaint.
        /// </summary>
        internal static bool TryDecodeBase64(string answer, System.Text.Encoding encoding, out string text)
        {
            text = string.Empty;
            string trimmed = answer.Trim();
            if (trimmed.Length % 4 != 0)
                return false;
            foreach (char c in trimmed)
            {
                bool valid = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/' || c == '=';
                if (!valid)
                    return false;
            }
            try
            {
                text = encoding.GetString(Convert.FromBase64String(trimmed));
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        // ── Torch (freeze-frame) ──────────────────────────────────────────────

        /// <summary>
        /// The torch fields tik4net requests via <c>proplist</c>. Matches every property on
        /// <c>tik4net.Objects.Tool.ToolTorch</c> except <c>.section</c> (a CLI-only limitation — RouterOS's
        /// per-row section/time-slice index is not exposed as a torch proplist field). The order listed here
        /// is NOT preserved in the response — confirmed live that RouterOS reorders columns to its own
        /// canonical order (<c>ip-protocol</c> first) regardless of the requested <c>proplist</c> order, so
        /// <see cref="CliTorchParser.ParseTorchFrame"/> reads the actual order back from each frame's own
        /// <c>Columns:</c> declaration rather than assuming it matches this list.
        /// </summary>
        internal static readonly string[] TorchFields =
            { "src-address", "src-port", "dst-address", "dst-port", "ip-protocol", "tx", "rx", "tx-packets", "rx-packets" };

        /// <summary>
        /// Builds a torch snapshot: <c>:put [/tool torch &lt;inputs&gt; duration=D freeze-frame-interval=F
        /// proplist=…]</c>. Unlike other monitors, torch's <c>as-value</c> form emits nothing, and its default
        /// plain-text columns omit <c>tx-packets</c>/<c>rx-packets</c> and self-adjust width per VT100 redraw.
        /// <c>freeze-frame-interval</c> makes it append a discrete, terminated frame instead of redrawing in
        /// place; an explicit <c>proplist</c> (see <see cref="TorchFields"/>) fixes the field set (its order in
        /// the response is decided by RouterOS, not by the order requested here — see <see cref="TorchFields"/>).
        /// <paramref name="freezeFrameSeconds"/> is duplicated into <c>duration</c> as <c>2×</c> itself —
        /// confirmed live (ROS 7.21.4) as the minimum that reliably flushes one complete frame; a
        /// <c>duration</c> equal to a single interval can complete with zero frames flushed.
        /// </summary>
        /// <param name="apiPath">The torch path (<c>/tool/torch</c>).</param>
        /// <param name="parameters">The caller's torch arguments; <c>duration</c>, <c>freeze-frame-interval</c> and
        /// <c>proplist</c> are owned by this builder.</param>
        /// <param name="freezeFrameSeconds">The frame interval; the duration is twice it.</param>
        /// <param name="withProplist"><c>false</c> on a router whose torch has no <c>proplist=</c> (RouterOS 6.49.13 refuses
        /// it: "expected end of command"); it then prints its plain table, read by <see cref="CliTorchParser.ParseTorchTable"/>.</param>
        /// <param name="includeFilters">Set on the read path, where the inputs arrive in Filter format.</param>
        internal static string BuildTorchSnapshot(string apiPath, IList<ITikCommandParameter> parameters, int freezeFrameSeconds,
            bool withProplist = true, bool includeFilters = false)
        {
            string cliBase = ApiPathToCli(apiPath);
            var sb = new StringBuilder(":put [");
            sb.Append(cliBase);

            // These three are owned by this builder, not the caller.
            AppendInputs(sb, parameters, includeFilters, "duration", "freeze-frame-interval", "proplist");

            sb.Append(" duration=").Append(freezeFrameSeconds * 2);
            sb.Append(" freeze-frame-interval=").Append(freezeFrameSeconds);
            if (withProplist)
                sb.Append(" proplist=").Append(string.Join(",", TorchFields));
            sb.Append(']');
            return sb.ToString();
        }

        // ── Add ────────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds a <c>:put [/path add k=v …]</c> command that returns the new record's .id.
        /// </summary>
        internal static string BuildAdd(string apiPath, IList<ITikCommandParameter> parameters)
        {
            // Path includes "add" as the last segment already (e.g. /ip/address/add).
            string cliBase = ApiPathToCli(apiPath);
            var sb = new StringBuilder(":put [");
            sb.Append(cliBase);
            AppendNameValueParams(sb, parameters);
            sb.Append(']');
            return sb.ToString();
        }

        // ── Row verbs ──────────────────────────────────────────────────────────

        /// <summary>
        /// Builds <c>/path verb &lt;record selector&gt; [k=v …]</c> for the verbs that address rows: <c>numbers=</c> on a row
        /// write (<see cref="CliVerbs.IsRowWrite"/>), the quoted positional argument on any other (<see cref="AppendRowSelector"/>).
        /// </summary>
        /// <param name="apiPath">The path, the verb its last segment.</param>
        /// <param name="verb">The verb; it chooses the record selector.</param>
        /// <param name="parameters">The row's <c>.id</c> and the verb's inputs.</param>
        /// <param name="includeFilters">Set on the read path, where the inputs arrive in Filter format.</param>
        internal static string BuildRowVerb(string apiPath, string verb, IList<ITikCommandParameter> parameters, bool includeFilters = false)
        {
            var sb = new StringBuilder(ApiPathToCli(apiPath));
            AppendRowSelector(sb, FindIdParam(parameters), CliVerbs.IsRowWrite(verb));
            AppendNameValueParams(sb, parameters, skipId: true, includeFilters: includeFilters);
            return sb.ToString();
        }

        // ── Get ───────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds <c>:put [/path get [number=*N] [value-name=field]]</c> — the <c>get</c> verb, which the
        /// print builder cannot express.
        /// </summary>
        /// <remarks>
        /// <b>The row is selected with <c>number=</c>, not <c>.id=</c>.</b> Measured on RouterOS 7.24:
        /// <c>get .id=*2 value-name=name</c> answers "bad parameter .id" and so does
        /// <c>get [find .id=*2] name</c>, while <c>get number=*2 value-name=name</c> and the positional
        /// <c>get *2 name</c> both return the value. An <c>.id</c> is accepted as the <c>number=</c>
        /// argument even though the parameter is named for the ordinal — that is what makes this
        /// translation possible at all.
        /// <para>
        /// With no <c>value-name</c> the router returns the whole row as one <c>as-value</c> string, which
        /// is exactly what the binary API puts in <c>=ret=</c> for the same command — so the two transports
        /// answer a whole-row get with the same single value rather than with different shapes.
        /// </para>
        /// <para>
        /// Note that <c>as-value</c> must NOT be appended here: <c>get</c> takes the value name as a
        /// positional argument, so <c>:put [/system identity get as-value]</c> is read as a request for a
        /// field called "as-value" and answered "input does not match any value of value-name".
        /// </para>
        /// </remarks>
        /// <param name="apiPath">API-style path whose last segment is the <c>get</c> verb.</param>
        /// <param name="id">The row's <c>.id</c>, or null/empty for a singleton menu.</param>
        /// <param name="valueName">The field to read, or null/empty for the whole row.</param>
        internal static string BuildGet(string apiPath, string? id, string? valueName)
        {
            string cliBase = ApiPathToCli(apiPath);

            var sb = new StringBuilder(":put [");
            sb.Append(cliBase);
            if (!string.IsNullOrEmpty(id))
            {
                // Not quoted: an id is '*' plus hex and never needs it, and the rest of this builder spells
                // ids bare too ([find where .id=*1]). Both forms are accepted here — measured — but one
                // spelling across the file is worth more than the redundancy.
                sb.Append(" number=");
                sb.Append(IdWord(id!));
            }
            if (!string.IsNullOrEmpty(valueName))
            {
                sb.Append(" value-name=");
                sb.Append(QuoteIfNeeded(valueName!));
            }
            sb.Append(']');
            return sb.ToString();
        }

        // ── NonQuery ──────────────────────────────────────────────────────────

        /// <summary>
        /// Builds a non-query command (system reboot, etc.).  No where-clause, no id find.
        /// Parameters are appended as name=value pairs.
        /// <para>
        /// <paramref name="includeFilters"/> also emits Filter-format parameters as name=value. Needed
        /// when an ACTION is reached through a read method (<c>/tool/wol</c> via
        /// <c>ExecuteSingleRowOrDefault</c>): <c>TikGenericCommand.ResolveParamsForRead</c> rewrites
        /// Default-format parameters to Filter, so the action's own inputs arrive here as filters.
        /// A where-clause is meaningless for an action, so there is nothing to confuse them with.
        /// Without this the inputs are silently dropped and RouterOS PROMPTS for the missing value
        /// (<c>mac: </c>) — over a terminal that is an interactive hang, not an error.
        /// </para>
        /// </summary>
        internal static string BuildNonQuery(string apiPath, IList<ITikCommandParameter> parameters, bool includeFilters = false)
        {
            string cliBase = ApiPathToCli(apiPath);
            var sb = new StringBuilder(cliBase);
            // No CLI command takes '.id=' ("expected end of command"): the rows it names are the positional argument.
            AppendRowSelector(sb, FindIdParam(parameters), useNumbers: false);
            AppendNameValueParams(sb, parameters, skipId: true, includeFilters: includeFilters);
            return sb.ToString();
        }

        // ── Where clause ──────────────────────────────────────────────────────

        /// <summary>
        /// Builds a <c>where name=value &amp;&amp; …</c> clause from Filter-format parameters. A value is literal;
        /// a comparison is named by the filter (<c>?&gt;count=100</c>) and "not equal" is the stack's <c>?#!</c>.
        /// <para>The same text serves as a window's <c>find</c> clause, where it is parenthesised rather
        /// than introduced by <c>where</c> — see <see cref="BuildPagedWindow"/>.</para>
        /// </summary>
        internal static string BuildWhereClause(IList<ITikCommandParameter> parameters)
        {
            // The filters are a postfix STACK, not a list of things to AND: the API's query words
            // '?#|', '?#&' and '?#!' combine the two (or one) predicates before them. Joining everything
            // with '&&' answers a different question — '?type=ether ?type=loopback ?#|' asks for either,
            // and 'where type=ether && type=loopback' is a condition no row can satisfy. RouterOS
            // spells the combinations '(a || b)', '(a && b)' and '!(a)'; all three verified on 7.24.
            //
            // The same evaluation the WinBox-native transport does in memory (TikQueryStack), rendered as
            // text instead of applied to a row, so a query means the same thing on both.
            // A comparison the console orders differently from the API is rendered twice (CliComparisonFilter): so that it
            // finds every row the API would (Any), and, for under a negation, no row the API would not (Sure).
            var stack = new List<Condition>();
            foreach (var p in parameters)
            {
                if (p.ParameterFormat != TikCommandParameterFormat.Filter)
                    continue;

                string name = p.Name;
                string? val = p.Value;   // null and "" mean different things here — see BuildCondition

                if (IsSpecialParam(name))
                    continue;

                if (name == "#|" || name == "#&")
                {
                    Condition b = PopCondition(stack, name), a = PopCondition(stack, name);
                    string op = name == "#|" ? " || " : " && ";
                    stack.Add(new Condition("(" + a.Any + op + b.Any + ")", "(" + a.Sure + op + b.Sure + ")"));
                    continue;
                }
                if (name == "#!")
                {
                    Condition negated = PopCondition(stack, name);
                    stack.Add(new Condition("!(" + negated.Sure + ")", "!(" + negated.Any + ")"));
                    continue;
                }
                // Any other '#…' is a stack word this does not implement. Left alone rather than treated
                // as a field name, exactly as TikQueryStack leaves it — inventing 'where #x=…' would send
                // the router a predicate on a property that does not exist.
                if (name.StartsWith("#"))
                    continue;

                stack.Add(BuildCondition(name, val));
            }

            // Whatever is left unconsumed is ANDed, which is what a query with no operators at all means.
            return string.Join(" && ", stack.Select(c => c.Any));
        }

        private readonly struct Condition
        {
            internal Condition(string any, string sure) { Any = any; Sure = sure; }
            internal string Any { get; }
            internal string Sure { get; }
            public static implicit operator Condition(string both) => new Condition(both, both);
        }

        /// <summary>
        /// Pops the operand an operator needs, or refuses: an operator with nothing under it cannot be
        /// rendered, and guessing would send the router a clause the caller did not write.
        /// </summary>
        private static Condition PopCondition(List<Condition> stack, string op)
        {
            if (stack.Count == 0)
                throw new ArgumentException(
                    $"query operator '?{op}' has no predicate to apply it to. The filters form a postfix "
                    + "stack: the operands come first, then the operator.", nameof(op));
            Condition top = stack[stack.Count - 1];
            stack.RemoveAt(stack.Count - 1);
            return top;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static Condition BuildCondition(string name, string? val)
        {
            // The field name is typed unquoted; its operator prefix ('-', '>', '<') is the builder's to spell.
            RequireName(name.Length > 1 && (name[0] == '-' || name[0] == '>' || name[0] == '<') ? name.Substring(1) : name,
                "filter name");

            // A NULL value is the binary API's '?name' — "the property has a value" — spelled 'name~"."': a match
            // needs at least one character, so an absent or empty field fails it whatever its type. The bare name
            // is NOT that on every version: it tests the value's truth, and RouterOS 6.49.13 finds no interface by
            // 'where name' (an address field, 'where pref-src', does match). '~"."' agrees with the API's bare query
            // on 6.49.13 and 7.24.4 for string, bool, number, address and prefix fields alike.
            // An EMPTY value is '?name=' — "the property equals the empty string" — and is spelled 'name=""'
            // (measured on 7.23.2: '?comment=' and 'where comment=""' both return no row that has a comment).
            if (val == null && !(name.Length > 1 && name[0] == '-'))
                return name + "~\".\"";

            // '?-name' is the binary API's "has no such property" (7.25: every row of a table with no comment in it). The
            // value does not matter: the API sends none.
            if (name.Length > 1 && name[0] == '-')
                return "!(" + name.Substring(1) + "~\".\")";

            if (CliComparisonFilter.IsComparison(name))
                return BuildComparison(name.Substring(1), name[0], val!);

            // An id is '*' and hex digits. The API compares '.id' with the value as given, so '?.id=ether1' matches
            // no row; the CLI resolves a name there from 7.25 on ('find where .id=ether1' finds ether1, where 7.21.5
            // and 6.49.13 find nothing). The literal 'false' matches no row on all three and composes like any
            // other predicate ('!(false)' is every row).
            if (name == ".id" && !CliValueNormalizer.IsRecordId(val!))
                return "false";

            // The value is literal, as on the API, REST and WinBox native: '?src-address=!10.0.0.0/8' asks for the
            // rule whose value IS '!10.0.0.0/8' (7.24.4). "Not equal" is the query stack's '?#!', and a value
            // starting with '>', '<' or '~' is a value too.
            return name + "=" + QuoteForWhere(BooleanForWhere(val!));
        }

        /// <summary>
        /// Spells a boolean the way a CLI expression accepts it. The API takes <c>?disabled=true</c> and the
        /// mapper writes a <c>bool</c> as <c>true</c>, but in a <c>where</c>/<c>find</c> expression a boolean
        /// field accepts only <c>yes</c>/<c>no</c>: <c>dynamic=true</c> is a syntax error ("expected yes or no"),
        /// and the quoted <c>dynamic="true"</c> silently matches nothing (7.24, filter, interface).
        /// </summary>
        /// <remarks>
        /// The builder does not know the field's type, so a STRING field compared with the literal text
        /// <c>true</c> is compared with <c>yes</c> instead. That is the price of the translation, and the only
        /// case it gets wrong; untranslated, every boolean filter over the CLI fails.
        /// </remarks>
        private static string BooleanForWhere(string value)
        {
            // Only true/false is translated: a yes/no word is left as written, as a string field may hold it.
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)) return TikBoolText.ToCli(true);
            if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) return TikBoolText.ToCli(false);
            return value;
        }

        /// <summary>
        /// Quotes a value used on the right side of a <c>where</c> condition. The where-clause is an
        /// expression context where characters like <c>/</c> (e.g. in <c>192.168.1.1/24</c>) and
        /// <c>:</c> (e.g. MAC/IPv6) are interpreted as operators, so <c>where address=192.168.1.1/24</c>
        /// matches NOTHING. Anything outside a conservative safe set is wrapped in double-quotes.
        /// <para>A value containing a <c>.</c> is quoted as well, although every character is in the safe set: RouterOS
        /// before 7.20 parses a bare operand by the field's type, and an address:port field refuses a bare IPv4.</para>
        /// <para>The safe set is <see cref="IsSafeUnquoted"/>, shared with <see cref="QuoteIfNeeded"/>:
        /// a name=value argument needs exactly the same treatment, for a different reason —
        /// there the router parses the value by the PARAMETER'S type, and a script-typed one reads
        /// punctuation as code. Two contexts, one rule, so they cannot drift apart.</para>
        /// <para>
        /// The safe set excludes <c>$</c>, so a value containing one is always quoted — and inside
        /// those quotes it would be substituted away, silently matching the wrong rows. Escaping is
        /// therefore shared with <see cref="QuoteIfNeeded"/>.
        /// </para>
        /// </summary>
        /// <summary>
        /// A comparison, named by the filter as on the binary API: <c>?&gt;count=100</c> is <c>count&gt;100</c>. The console
        /// orders numbers and durations as the API does and nothing else: it finds every row by <c>name&gt;"eth"</c> and by
        /// <c>name&lt;"eth"</c> alike on RouterOS 7, and none on 6. So it compares only a field that holds the kind of value
        /// asked about, and every other row that has the field is left to <see cref="CliComparisonFilter"/>.
        /// </summary>
        /// <remarks>A row without the field is on neither side of the API's comparison, but below everything in the console's
        /// (<c>l2mtu&lt;9999</c> finds every interface that has no l2mtu; 7.25.3 and 6.49.21), so the field is asked for.</remarks>
        private static Condition BuildComparison(string field, char op, string value)
        {
            string isSet = field + "~\".\"";
            string? type = CliComparisonFilter.ConsoleTypeOf(value);
            if (type == null)
                return new Condition(isSet, "false");
            string typed = "[:typeof $\"" + field + "\"]", compared = field + op + value;
            return new Condition(
                "(" + isSet + " && (" + typed + "!=\"" + type + "\" || " + compared + "))",
                "(" + isSet + " && " + typed + "=\"" + type + "\" && " + compared + ")");
        }

        internal static string QuoteForWhere(string value)
        {
            // Empty → the explicit empty literal, for the same reason as in QuoteIfNeeded: a bare
            // 'where comment=' does not parse.
            if (value.Length == 0)
                return "\"\"";

            bool safe = IsAllSafeUnquoted(value);

            // A dotted value is quoted although every character of it is safe: RouterOS before 7.20 parses a bare
            // operand by the field's type, and /ip firewall connection types src-address as address:port, so
            // 'where src-address=192.168.3.103' is refused with "expected value of port". Quoted, it is accepted,
            // and a quoted IPv4 matches the same rows as a bare one on 7.19.6 and 7.24.4 (findings-cli §2).
            if (safe && value.IndexOf('.') < 0)
                return value;

            return "\"" + EscapeInsideQuotes(value) + "\"";
        }

        /// <summary>
        /// Parameters that must NEVER be emitted as a CLI word — they are stripped from where-clauses and from
        /// name=value lists, the CLI's own two:
        ///   <c>.proplist</c> — honoured by trimming the rows client-side (<see cref="CliConnectionBase"/>), never as
        ///                    the CLI's own <c>proplist=</c>: that refuses the whole read when one name is
        ///                    unknown ("input does not match any value of value-name", 7.24), where the API
        ///                    ignores the name.
        ///   <c>.tag</c>      — no tag protocol over a terminal.
        /// NOTE: this is the "dropped" set. <c>detail</c> / <c>once</c> / <c>numbers</c> are a DIFFERENT
        /// category — "consumed flags" that <see cref="BuildPrint"/> translates into print modifiers
        /// (via <see cref="HasNameValueFlag"/> / <see cref="FindNameValueParam"/>), not dropped.
        /// </summary>
        private static bool IsSpecialParam(string name)
            => name == TikSpecialProperties.Proplist
            || name == TikSpecialProperties.Tag;

        /// <summary>
        /// Returns true when a non-Filter "consumed flag" parameter with the given name is present
        /// (e.g. the mapper's empty-valued <c>detail</c> flag). Used to translate flag parameters into
        /// print modifiers (see <see cref="BuildPrint"/>).
        /// </summary>
        private static bool HasNameValueFlag(IList<ITikCommandParameter> parameters, string name)
        {
            foreach (var p in parameters)
            {
                if (p.ParameterFormat != TikCommandParameterFormat.Filter
                    && string.Equals(p.Name, name, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Returns the value of a non-Filter (NameValue) parameter with the given name, or <c>null</c>
        /// if no such parameter exists.
        /// </summary>
        private static string? FindNameValueParam(IList<ITikCommandParameter> parameters, string name)
        {
            foreach (var p in parameters)
            {
                if (p.ParameterFormat != TikCommandParameterFormat.Filter
                    && string.Equals(p.Name, name, System.StringComparison.OrdinalIgnoreCase))
                    return p.Value;
            }
            return null;
        }

        /// <summary>
        /// Appends the rows a command runs on, from its <c>.id</c>: <c>numbers=X</c> on a row write, the positional
        /// argument <c>X</c> on any other command. A single <c>*N</c> handle is typed bare; anything else - a name, a
        /// print position, a comma-separated list of any of them - is quoted, and the router resolves it element by element
        /// as the binary API does (Docs/findings-cli.md, <i>Naming the rows a command runs on</i>).
        /// <para>
        /// <b>Never <c>[find where .id=…]</c>: a <c>[find]</c> that matches nothing is not an error.</b> <c>remove [find
        /// where .id=*7FFFFFFF]</c> prints nothing and the CLI reports success, while <c>remove numbers=*7FFFFFFF</c> answers
        /// <c>no such item (4)</c>, as the API and REST do; a terminal has no error channel but the text it prints, so a write
        /// to a row that has gone away, or to a list, a position or a name the <c>[find]</c> could not match, would report
        /// success on all five CLI transports.
        /// </para>
        /// <para>
        /// <b>Quoted, because bare a name is typed by the menu's grammar.</b> <c>/ip firewall filter set numbers=nosuchname</c>
        /// is a syntax error on a menu with no <c>name</c> field; <c>numbers="nosuchname"</c> answers <i>no such item</i> on
        /// every menu, and <c>numbers="*2,*3"</c>, <c>numbers="t4nprobe-a,*3"</c> and <c>numbers="1"</c> write exactly those
        /// rows (7.25.3). A list is resolved before any row changes: <c>numbers="*1,*7FFFFF"</c> changes nothing.
        /// </para>
        /// <para>
        /// <b>Positional on any other command</b>, because the first unnamed argument is the command's own selector, whichever
        /// of <c>number</c> (one row) and <c>numbers</c> (several) it spells: <c>/system script run numbers=*B</c> is <i>bad
        /// parameter numbers</i>, <c>run "my-script"</c> runs it, <c>/interface ethernet reset-counters "*7FFFFF"</c> answers
        /// <i>no such item (4)</i>, and a list under a one-row command is refused the API's way.
        /// </para>
        /// </summary>
        private static void AppendRowSelector(StringBuilder sb, string? idValue, bool useNumbers)
        {
            if (string.IsNullOrEmpty(idValue))
                return;
            sb.Append(useNumbers ? " numbers=" : " ");
            // netstandard2.0's string.IsNullOrEmpty isn't annotated NotNullWhen, so the compiler can't narrow.
            sb.Append(useNumbers && CliValueNormalizer.IsRecordId(idValue) ? idValue! : "\"" + EscapeInsideQuotes(idValue!) + "\"");
        }

        private static string? FindIdParam(IList<ITikCommandParameter> parameters)
        {
            foreach (var p in parameters)
            {
                if (p.Name == TikSpecialProperties.Id)
                    return p.Value;
            }
            return null;
        }

        private static void AppendNameValueParams(StringBuilder sb, IList<ITikCommandParameter> parameters,
            bool skipId = false, bool includeFilters = false)
        {
            foreach (var p in parameters)
            {
                if (p.ParameterFormat == TikCommandParameterFormat.Filter && !includeFilters)
                    continue;
                if (skipId && p.Name == TikSpecialProperties.Id)
                    continue;
                if (IsSpecialParam(p.Name))
                    continue;

                RequireName(p.Name);

                // RouterOS CLI presence-flags (e.g. '/routing table … fib') are set by the bare field
                // NAME and REJECT a '=value' form ("expected end of command"). This is a CLI-only wire
                // quirk — the binary API/REST accept the usual 'fib=yes' — so it is handled here: a
                // truthy value emits the bare name, a falsy value is omitted (absence = false).
                if (IsCliPresenceFlag(p.Name))
                {
                    if (TikBoolText.IsTrue(p.Value))
                    {
                        sb.Append(' ');
                        sb.Append(p.Name);
                    }
                    continue;
                }

                sb.Append(' ');
                sb.Append(p.Name);
                sb.Append('=');
                sb.Append(QuoteIfNeeded(p.Value ?? string.Empty));
            }
        }

        /// <summary>
        /// RouterOS CLI fields that are set by the bare presence of the field name and reject a
        /// <c>=value</c> form. Kept minimal and explicit; extend as further presence-flags surface.
        /// </summary>
        private static readonly HashSet<string> CliPresenceFlagFields =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "fib" };

        private static bool IsCliPresenceFlag(string name) => CliPresenceFlagFields.Contains(name);

        /// <summary>
        /// Wraps a value in double-quotes unless every character of it is plainly safe bare
        /// (<see cref="IsSafeUnquoted"/>), and escapes the characters that are special *inside* those
        /// quotes.
        /// <para>
        /// Measured on RouterOS 7.23.2 (see <c>Docs/findings-cli.md</c>): inside a double-quoted
        /// value <c>$</c> starts variable substitution and <c>\</c> starts an escape sequence, so an
        /// unescaped value is silently rewritten by the router before it is ever stored —
        /// <c>source="x$y z"</c> lands as <c>x z</c>, <c>"C:\temp\new"</c> lands as
        /// <c>C:&lt;TAB&gt;emp&lt;LF&gt;ew</c>. An escape the router does not know (<c>\y</c>) is a
        /// syntax error instead. Outside quotes both characters are always a syntax error, so a value
        /// carrying either MUST be quoted as well — hence they are in the trigger set below.
        /// </para>
        /// <para>Escapes, in this order (backslash first, or it would double the ones we add):
        /// <c>\</c> → <c>\\</c>, <c>"</c> → <c>\"</c>, <c>$</c> → <c>\$</c>, CR → <c>\r</c>, LF → <c>\n</c>. A line break
        /// typed into an open quoted value is kept by RouterOS 7 but DROPPED by RouterOS 6 — a three-line script written
        /// over Telnet was stored as one line on 6.49.13 — while the escapes store the same break on 6.49.13 and 7.24.4
        /// alike. They cannot be confused with a value that really carries a backslash and an <c>n</c>: its backslash is
        /// doubled first, and <c>C:\\new</c> is stored as <c>C:\new</c> on both. Every other control character, TAB
        /// included, is written as its hex escape <c>\XX</c> (<see cref="EscapeInsideQuotes"/>): typed raw, a control key
        /// edits the line. A TAB cannot be stored faithfully on 7.x either way: <c>\09</c> (like <c>\t</c>) stores a tab on
        /// 6.49.21 and four spaces on 7.25.1, typed raw it is two spaces on both. CR/LF are in the trigger set for the
        /// opposite reason too — *unquoted* they would end the command line and the tail would be executed as one.</para>
        /// </summary>
        internal static string? QuoteIfNeeded(string? value)
        {
            // An EMPTY value must be written as the two-character empty literal — a bare 'name=' is a
            // RouterOS syntax error the moment anything follows it on the line ("/system note set note=
            // show-at-login=yes" → "expected end of command (line 1 column 37)"), and even where it is
            // accepted (last argument on the line) the intent is clearer spelled out.
            if (string.IsNullOrEmpty(value))
                return value == null ? null : "\"\"";

            // netstandard2.0's string.IsNullOrEmpty isn't annotated NotNullWhen, so the compiler can't narrow.
            if (IsAllSafeUnquoted(value!))
                return value;

            return "\"" + EscapeInsideQuotes(value!) + "\"";
        }

        private static bool IsAllSafeUnquoted(string value)
        {
            foreach (char c in value)
                if (!IsSafeUnquoted(c))
                    return false;
            return true;
        }

        /// <summary>
        /// Whether <paramref name="c"/> can stand in an unquoted CLI value.
        /// </summary>
        /// <remarks>
        /// An ALLOW-list, not a deny-list, and that is the point. RouterOS parses an unquoted value
        /// according to the PARAMETER'S TYPE, so which characters are legal is not a property of the CLI
        /// grammar that could be enumerated once - <c>address=10.0.0.0/24</c> is fine because that
        /// parameter is an IP prefix, while <c>source=a/bc</c> is a syntax error because
        /// <c>/system/script</c>'s <c>source</c> is script-typed and the router parses the value as CODE.
        /// Measured on RouterOS 7.24 against a script-typed parameter, every one of
        /// <c>: [ ] ( ) { } ' ? ! ~ &lt; &gt; | &amp; , * / + =</c> breaks it, leading or mid-value. The
        /// deny-list this replaced listed nine characters and caught none of them.
        /// <para>Quoting costs nothing: the same values quoted round-trip unchanged through an IP prefix,
        /// an interface reference, a bool, an enum and <c>numbers=</c> with a <c>*</c>-id, each verified on
        /// the router. So anything that is not plainly a bare word gets quotes, and a parameter type never
        /// seen before cannot produce a value that is silently mis-sent.</para>
        /// <para><c>-</c>, <c>_</c> and <c>.</c> stay unquoted because nearly every RouterOS value is built
        /// from them (<c>wpa2-psk</c>, <c>ether2</c>, <c>1.5</c>, <c>10.99.0.10-10.99.0.20</c>), and
        /// quoting all of those would make every wire trace unreadable for no gain.</para>
        /// </remarks>
        private static bool IsSafeUnquoted(char c)
            => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
            || c == '-' || c == '_' || c == '.';

        /// <summary>
        /// Escapes the characters that are special inside a RouterOS double-quoted string.
        /// Shared by <see cref="QuoteIfNeeded"/> (name=value arguments) and
        /// <see cref="QuoteForWhere"/> (where-clause operands) so the two cannot drift apart.
        /// </summary>
        /// <remarks>
        /// Every other control character — C0 and DEL, TAB included — is written as RouterOS's hex escape <c>\XX</c>
        /// (<see cref="CliTerminalLine.AppendHexEscape"/>). The line is TYPED into the router's line editor, which acts
        /// on a control key inside a quoted string as anywhere else: Ctrl-C (0x03) drops what was typed so far and the
        /// rest of the value is read as a new command (measured on 7.25.1 and 6.49.21: <c>where name="x&lt;03&gt;:put
        /// T4NINJ"</c> was answered "expected end of command (line 1 column 12)"). A raw TAB is stored as two spaces.
        /// The escape stores the byte itself on both versions (read back over the API); a control character is the same
        /// byte in every encoding a terminal uses, so this needs no encoding. A non-ASCII character does, and the console
        /// escapes it (<see cref="CliTerminalLine.ForTerminal"/>).
        /// </remarks>
        internal static string EscapeInsideQuotes(string value)
        {
            var sb = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"':  sb.Append("\\\""); break;
                    case '$':  sb.Append("\\$"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    default:
                        if (CliTerminalLine.IsControl(c))
                            CliTerminalLine.AppendHexEscape(sb, (byte)c);
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
