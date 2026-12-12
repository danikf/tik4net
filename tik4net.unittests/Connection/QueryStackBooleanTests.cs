// QueryStackBooleanTests.cs — a boolean filter matches in either spelling, as the router matches it.
//
// RouterOS prints most booleans as true/false and takes yes/no for every one of them, in a query too: over the API,
// '?disabled=yes' and '?disabled=true' select the same rows (7.25.3 and 6.49.21). WinBox native evaluates the query in
// memory (TikQueryStack) over rows it reads as true/false, so '?disabled=yes' — the mapper's spelling of a bool, and
// what a typed filter 'x.Disabled == true' sends — matched no row there while the API found it.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Connection;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class QueryStackBooleanTests
    {
        private static TikRecordSentence Row(string disabled)
            => new TikRecordSentence(new Dictionary<string, string>(StringComparer.Ordinal) { ["disabled"] = disabled });

        private static IReadOnlyList<ITikCommandParameter> Filter(string value)
            => new[] { (ITikCommandParameter)new TikCommandParameter("disabled", value, TikCommandParameterFormat.Filter) };

        [DataTestMethod]
        [DataRow("true", "yes", true)]
        [DataRow("true", "true", true)]
        [DataRow("false", "no", true)]
        [DataRow("yes", "true", true)]
        [DataRow("true", "no", false)]
        [DataRow("false", "yes", false)]
        public void ABooleanMatchesInEitherSpelling(string printed, string asked, bool matches)
            => Assert.AreEqual(matches, TikQueryStack.Matches(Row(printed), Filter(asked)), $"'{printed}' against ?disabled={asked}");

        [TestMethod]
        public void AWordThatIsNotABoolean_StillComparesExactly()
        {
            Assert.IsFalse(TikQueryStack.Matches(Row("yesterday"), Filter("yes")));
            Assert.IsFalse(TikQueryStack.Matches(Row("TRUE-ish"), Filter("true")));
        }
    }
}
