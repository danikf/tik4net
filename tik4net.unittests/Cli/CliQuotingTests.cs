// CliQuotingTests.cs — router-free tests: the CLI value quoting must survive RouterOS's own
// string rules instead of being rewritten by them.
//
// Every expectation below was measured against RouterOS 7.23.2 over telnet before being encoded here
// (probe: Tools/probes/telnet-cli-probe.ps1). What the router does inside a double-quoted value:
//
//   /system script add name=X source="x\$y z"     -> stored  x$y z      (\$ is the literal-dollar escape)
//   /system script add name=X source="x$y z"      -> stored  x z        (SILENT substitution — the bug)
//   /system script add name=X source="x\\y z"     -> stored  x\y z      (\\ is the literal-backslash escape)
//   /system script add name=X source="x\"b"       -> stored  x"b
//   /system script add name=X source="C:\temp\new w"  -> stored  C:<TAB>emp<LF>ew w   (SILENT)
//   /system script add name=X source="x\y z"      -> syntax error       (unknown escape)
//   /system script add name=X source=x$y          -> syntax error       (unquoted $ is never legal)
//   /system script add name=X source=x\y          -> syntax error       (unquoted \ is never legal)
//   :put 'a$b'                                    -> syntax error       (RouterOS has no single-quoted string)
//
// So: a value carrying '$' or '\' must be quoted (unquoted is a hard error), and once quoted both must
// be escaped (unquoted-inside-quotes is silent corruption).

using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;

namespace tik4net.unittests.Cli
{
    [TestClass]
    public class CliQuotingTests
    {
        // ── QuoteIfNeeded: name=value arguments for add/set ────────────────────

        /// <summary>A bare word goes out bare — letters, digits, and the three joiners RouterOS builds
        /// nearly every value from.</summary>
        [TestMethod]
        public void QuoteIfNeeded_PlainValue_IsNotQuoted()
        {
            Assert.AreEqual("ether1", CliCommandBuilder.QuoteIfNeeded("ether1"));
            Assert.AreEqual("wpa2-psk", CliCommandBuilder.QuoteIfNeeded("wpa2-psk"));
            Assert.AreEqual("1.5", CliCommandBuilder.QuoteIfNeeded("1.5"));
            Assert.AreEqual("10.99.0.10-10.99.0.20", CliCommandBuilder.QuoteIfNeeded("10.99.0.10-10.99.0.20"));
            Assert.AreEqual("tik4net_x", CliCommandBuilder.QuoteIfNeeded("tik4net_x"));
        }

        /// <summary>
        /// Punctuation is quoted even where an unquoted value would have been accepted.
        /// </summary>
        /// <remarks>
        /// <c>192.168.1.1/24</c> used to go out bare and works bare — for an IP-prefix parameter. RouterOS
        /// parses an unquoted value by the PARAMETER'S type, so the same characters are a syntax error on a
        /// script-typed one: <c>/system/script</c>'s <c>source=:nothing</c> was refused on every CLI
        /// transport while the API accepted it. Since the builder does not know the parameter's type, the
        /// rule is an allow-list, and quoting is free — each of these round-trips unchanged on the router.
        /// </remarks>
        [TestMethod]
        public void QuoteIfNeeded_Punctuation_IsQuotedEvenWhereBareWouldHaveWorked()
        {
            Assert.AreEqual("\"192.168.1.1/24\"", CliCommandBuilder.QuoteIfNeeded("192.168.1.1/24"));
            Assert.AreEqual("\"AA:BB:CC:DD:EE:FF\"", CliCommandBuilder.QuoteIfNeeded("AA:BB:CC:DD:EE:FF"));
            Assert.AreEqual("\"*5D\"", CliCommandBuilder.QuoteIfNeeded("*5D"));
            Assert.AreEqual("\"syn,!ack\"", CliCommandBuilder.QuoteIfNeeded("syn,!ack"));
        }

        /// <summary>
        /// The one that started it: a script source. Every character measured as breaking an unquoted
        /// script-typed value on RouterOS 7.24, leading and mid-value.
        /// </summary>
        [TestMethod]
        public void QuoteIfNeeded_ScriptSource_IsQuoted()
        {
            Assert.AreEqual("\":nothing\"", CliCommandBuilder.QuoteIfNeeded(":nothing"));
            foreach (char c in ":[](){}'?!~<>|&,*/+=")
            {
                string lead = c + "abc", mid = "a" + c + "bc";
                Assert.AreEqual("\"" + lead + "\"", CliCommandBuilder.QuoteIfNeeded(lead), "leading '" + c + "'");
                Assert.AreEqual("\"" + mid + "\"", CliCommandBuilder.QuoteIfNeeded(mid), "mid '" + c + "'");
            }
        }

        [TestMethod]
        public void QuoteIfNeeded_Dollar_IsQuotedAndEscaped()
        {
            // The defect: this used to go out as a bare  x$y  (syntax error) or, with a space
            // anywhere in the value, as  "x$y"  which RouterOS silently stored as  x .
            Assert.AreEqual("\"x\\$y\"", CliCommandBuilder.QuoteIfNeeded("x$y"));
            Assert.AreEqual("\"x\\$y z\"", CliCommandBuilder.QuoteIfNeeded("x$y z"));
        }

        [TestMethod]
        public void QuoteIfNeeded_Backslash_IsQuotedAndEscaped()
        {
            Assert.AreEqual("\"x\\\\y\"", CliCommandBuilder.QuoteIfNeeded(@"x\y"));
            // Previously emitted verbatim, so the router read \t and \n as escapes and stored
            // C:<TAB>emp<LF>ew — a path silently turned into control characters.
            Assert.AreEqual("\"C:\\\\temp\\\\new w\"", CliCommandBuilder.QuoteIfNeeded(@"C:\temp\new w"));
        }

        [TestMethod]
        public void QuoteIfNeeded_DoubleQuote_IsStillEscaped()
        {
            Assert.AreEqual("\"a\\\"b\"", CliCommandBuilder.QuoteIfNeeded("a\"b"));
        }

        [TestMethod]
        public void QuoteIfNeeded_BackslashIsEscapedBeforeTheOthers()
        {
            // Order matters: escaping '$' first would produce \$ and the backslash pass would then
            // double it into \\$ — i.e. a literal backslash followed by a substitution.
            Assert.AreEqual("\"\\\\\\$\"", CliCommandBuilder.QuoteIfNeeded(@"\$"));
            Assert.AreEqual("\"\\\\\\\"\"", CliCommandBuilder.QuoteIfNeeded("\\\""));
        }

        [TestMethod]
        public void QuoteIfNeeded_RealScriptSource_KeepsItsVariables()
        {
            // The motivating case: a RouterOS script that touches a variable — i.e. essentially all
            // of them. Before the fix the router stored  :put ( . )  and nothing trapped.
            const string source = ":local a 1;\n:put ($a . $b)\n";

            Assert.AreEqual("\":local a 1;\\n:put (\\$a . \\$b)\\n\"",
                CliCommandBuilder.QuoteIfNeeded(source));
        }

        [TestMethod]
        public void QuoteIfNeeded_LineBreaks_AndATab_AreEscaped()
        {
            // A line break typed into an open quoted value is dropped by RouterOS 6 (a three-line script written
            // over Telnet was stored as one line, 6.49.13); \n and \r store the break on 6.49.13 and 7.24.4 alike.
            // A real backslash-n cannot be mistaken for one: its backslash is doubled first. A tab typed raw is stored
            // as two spaces (6.49.21 and 7.25.1), so it is written as its hex escape like every control character
            // (CliControlCharacterTests): \09 stores a tab on 6.49.21 and four spaces on 7.25.1, as \t does.
            Assert.AreEqual("\"a\\nb\"", CliCommandBuilder.QuoteIfNeeded("a\nb"));
            Assert.AreEqual("\"a\\r\\nb\"", CliCommandBuilder.QuoteIfNeeded("a\r\nb"));
            Assert.AreEqual("\"C:\\\\new\"", CliCommandBuilder.QuoteIfNeeded("C:\\new"));
            Assert.AreEqual("\"a\\09b\"", CliCommandBuilder.QuoteIfNeeded("a\tb"));
        }

        [TestMethod]
        public void QuoteIfNeeded_Empty_BecomesTheExplicitEmptyLiteral()
        {
            // Was passed through as "", which put a bare 'name=' on the line. RouterOS rejects that as soon
            // as anything follows it:
            //   /system note set note= show-at-login=yes  ->  expected end of command (line 1 column 37)
            // (measured on 7.23.2). So clearing a field over a CLI transport always failed mid-line, and
            // only accidentally worked when the empty value happened to be the last argument.
            Assert.AreEqual("\"\"", CliCommandBuilder.QuoteIfNeeded(""));
            Assert.IsNull(CliCommandBuilder.QuoteIfNeeded(null));
        }

        // ── QuoteForWhere: operands of a where-condition ───────────────────────

        [TestMethod]
        public void QuoteForWhere_SafeValue_IsNotQuoted()
        {
            Assert.AreEqual("ether1", CliCommandBuilder.QuoteForWhere("ether1"));
            Assert.AreEqual("some_name-2", CliCommandBuilder.QuoteForWhere("some_name-2"));
            Assert.AreEqual("1500", CliCommandBuilder.QuoteForWhere("1500"));
        }

        /// <summary>
        /// A dotted value is quoted. RouterOS 7.19.6 parses a bare one by the field's type, and
        /// <c>/ip firewall connection</c> types <c>src-address</c> as address:port — so
        /// <c>where src-address=192.168.3.103</c> is refused with <c>expected value of port</c> while the quoted
        /// form is accepted. Quoted and bare IPv4 match the same rows on 7.19.6 and 7.24.4 alike (arp address,
        /// route gateway, address network, connection src-address, measured).
        /// </summary>
        [TestMethod]
        public void QuoteForWhere_DottedValue_IsQuoted()
        {
            Assert.AreEqual("\"192.168.3.103\"", CliCommandBuilder.QuoteForWhere("192.168.3.103"));
            Assert.AreEqual("\"some_name-2.0\"", CliCommandBuilder.QuoteForWhere("some_name-2.0"));
        }

        [TestMethod]
        public void QuoteForWhere_Dollar_IsEscaped()
        {
            // '$' is outside the safe set, so the value was already being quoted — and then
            // substituted away inside those quotes, silently matching the wrong rows.
            Assert.AreEqual("\"a\\$b\"", CliCommandBuilder.QuoteForWhere("a$b"));
        }

        [TestMethod]
        public void QuoteForWhere_BackslashAndQuote_StillEscaped()
        {
            Assert.AreEqual("\"a\\\\b\"", CliCommandBuilder.QuoteForWhere(@"a\b"));
            Assert.AreEqual("\"a\\\"b\"", CliCommandBuilder.QuoteForWhere("a\"b"));
        }

        [TestMethod]
        public void QuoteForWhere_AddressKeepsBeingQuoted()
        {
            // The original reason QuoteForWhere exists: '/' is an operator in expression
            // context, so where address=192.168.1.1/24 matches nothing.
            Assert.AreEqual("\"192.168.1.1/24\"", CliCommandBuilder.QuoteForWhere("192.168.1.1/24"));
        }

        [TestMethod]
        public void QuoteForWhere_Empty_BecomesTheExplicitEmptyLiteral()
        {
            Assert.AreEqual("\"\"", CliCommandBuilder.QuoteForWhere(""));
        }

        // ── BuildWhereClause: '?name' (is set) vs '?name=' (equals empty) ───────

        [TestMethod]
        public void WhereClause_NullFilterValue_AsksForAnyValue()
        {
            // The binary API's '?comment' — "the property has a value". Not the bare name: that tests the value's
            // truth, and RouterOS 6.49.13 finds no interface by 'where name'. A one-character match agrees with the
            // API's bare query on 6.49.13 and 7.24.4 for every field type measured.
            Assert.AreEqual("comment~\".\"", BuildWhere("comment", null));
        }

        [TestMethod]
        public void WhereClause_EmptyFilterValue_ComparesAgainstTheEmptyString()
        {
            // The binary API's '?comment=' — "the property equals the empty string". Both spellings used to
            // collapse to the bare name, which is the OPPOSITE query: measured on 7.23.2 against two
            // /system/script rows (one commented, one not), 'where comment' returns the COMMENTED row, while
            // '?comment=' over the API and 'where comment=""' over the CLI both return nothing.
            Assert.AreEqual("comment=\"\"", BuildWhere("comment", ""));
        }

        // ── BuildWhereClause: the value is literal, as on the API, REST and WinBox native ───

        [TestMethod]
        public void WhereClause_ALeadingBangIsPartOfTheValue()
        {
            // '?src-address=!10.0.0.0/8' asks for the rule whose value IS '!10.0.0.0/8' on the API, REST and
            // WinBox native (7.24.4). "Not equal" is the query stack's '?#!', on every transport alike.
            Assert.AreEqual("src-address=\"!10.0.0.0/8\"", BuildWhere("src-address", "!10.0.0.0/8"));
            Assert.AreEqual("comment=\"!\"", BuildWhere("comment", "!"));
        }

        [TestMethod]
        public void WhereClause_ComparisonIsNamedByTheFilter_NotByTheValue()
        {
            // The API spells "greater than" '?>count=100': the operator belongs to the NAME. A value starting with
            // '>', '<' or '~' is just a value.
            // The console puts a row without the field below every value, where the API leaves it out; and it orders no
            // text, so a field that is not a number is left to CliComparisonFilter.
            Assert.AreEqual("(count~\".\" && ([:typeof $\"count\"]!=\"num\" || count>100))", BuildWhere(">count", "100"));
            Assert.AreEqual("(count~\".\" && ([:typeof $\"count\"]!=\"num\" || count<100))", BuildWhere("<count", "100"));
            Assert.AreEqual("comment=\">5\"", BuildWhere("comment", ">5"));
            Assert.AreEqual("comment=\"<5\"", BuildWhere("comment", "<5"));
            Assert.AreEqual("comment=\"~eth\"", BuildWhere("comment", "~eth"));
        }

        private static string BuildWhere(string name, string value)
            => CliCommandBuilder.BuildWhereClause(new ITikCommandParameter[]
            {
                new tik4net.Connection.TikCommandParameter(name, value, TikCommandParameterFormat.Filter)
            });
    }
}
