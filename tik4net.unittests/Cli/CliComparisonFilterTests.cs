using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;
using tik4net.Connection;

namespace tik4net.unittests.Cli
{
    /// <summary>
    /// The console orders no text: by <c>name&gt;"eth"</c> and by <c>name&lt;"eth"</c> alike RouterOS 7 finds every row and
    /// RouterOS 6 none. It is asked for every row that may match, and the library keeps the ones that do.
    /// </summary>
    [TestClass]
    public class CliComparisonFilterTests
    {
        private static IList<ITikCommandParameter> Query(params string[] words)
            => words.Select(w => w.Split(new[] { '=' }, 2)).Select(w => (ITikCommandParameter)new TikCommandParameter(
                w[0], w.Length > 1 ? w[1] : null, TikCommandParameterFormat.Filter)).ToList();

        private static TikRecordSentence Row(string name, string interval, string comment = null, string disabled = "false")
        {
            var words = new Dictionary<string, string> { [".id"] = "*" + name, ["name"] = name, ["interval"] = interval, ["disabled"] = disabled };
            if (comment != null)
                words["comment"] = comment;
            return new TikRecordSentence(words);
        }

        private static readonly TikRecordSentence[] Rows =
            { Row("a", "5s", "x"), Row("b", "1m", disabled: "true"), Row("c", "1h", ""), Row("d", "1d", "y") };

        [DataTestMethod]
        [DataRow("cd", ">name=b")]
        [DataRow("a", "<name=b")]
        [DataRow("abcd", ">name=5")]
        [DataRow("", "<name=5")]
        [DataRow("cd", ">interval=1m")]
        [DataRow("cd", ">interval=60")]
        [DataRow("d", ">comment=x")]
        [DataRow("a", "<comment=y")]
        [DataRow("ab", ">name=b", "#!")]
        [DataRow("bcd", "<comment=y", "#!")]
        [DataRow("ad", ">name=c", "interval=5s", "#|")]
        [DataRow("b", "disabled=yes", ">name=a", "#&")]
        [DataRow("bc", ">name=a", "<interval=1d")]
        [DataRow("abcd", "name=a")]          // no comparison: the console's answer stands
        [DataRow("cd", "name=a", ">name=b")] // an equality beside a comparison is the console's too
        [DataRow("abcd", ">not-printed=5")]  // a number is compared by the console, which has done it
        public void TheComparisonsAreAppliedToTheRows(string expected, params string[] query)
            => Assert.AreEqual(expected, string.Concat(CliComparisonFilter.Apply(Rows, Query(query), null).Select(r => r.GetResponseField("name"))));

        [TestMethod]
        public void TextOnAFieldThatIsNotPrinted_IsRefused_NotAnsweredWithEveryRow()
            => StringAssert.Contains(Assert.ThrowsException<TikCommandTrapException>(() => CliComparisonFilter.Apply(Rows, Query(">hidden=abc"), null))
                .Message, "?>hidden=abc");

        [DataTestMethod]
        [DataRow("name~\".\"", ">name=eth")]
        [DataRow("!(false)", ">name=eth", "#!")]
        [DataRow("(t~\".\" && ([:typeof $\"t\"]!=\"time\" || t<1h))", "<t=1h")]
        [DataRow("!((n~\".\" && [:typeof $\"n\"]=\"num\" && n>5))", ">n=5", "#!")]
        [DataRow("(name~\".\" || type=ether)", ">name=1.5", "type=ether", "#|")]
        [DataRow("!(!(name~\".\"))", ">name=eth", "#!", "#!")]
        public void TheConsoleIsAskedForEveryRowThatMayMatch(string expected, params string[] query)
            => Assert.AreEqual(expected, CliCommandBuilder.BuildWhereClause(Query(query)));
    }
}
