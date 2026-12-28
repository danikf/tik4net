// QueryStackOrderingTests.cs — '?<' and '?>' evaluated in memory order values as the router does.
//
// WinBox native evaluates a query over the rows it read (TikQueryStack), and so does the fake (TikFakeRead); the order is
// TikWireOrder's for both. Every expectation here that is about RouterOS was read over the API on 7.25.3: a duration by its
// length, a word ('none') above every length, an address by its number and then its prefix length, a date by its time.

using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Connection;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class QueryStackOrderingTests
    {
        private static bool Matches(string printed, char op, string asked)
            => TikQueryStack.Matches(
                new TikRecordSentence(new Dictionary<string, string>(StringComparer.Ordinal) { ["f"] = printed }),
                new[] { (ITikCommandParameter)new TikCommandParameter(op + "f", asked, TikCommandParameterFormat.Filter) });

        [DataTestMethod]
        // numbers
        [DataRow("9", "10")]
        [DataRow("1.5", "10")]
        // durations: the length, in either spelling
        [DataRow("25s", "1m")]
        [DataRow("4s", "23h59m59s")]
        [DataRow("2m", "1h")]
        [DataRow("00:00:25", "1m")]
        [DataRow("900us", "1ms")]
        [DataRow("6d23h", "1w")]
        // a word stands above every length
        [DataRow("3d", "none")]
        // rates
        [DataRow("900k", "1M")]
        [DataRow("2.5Gbps", "10Gbps")]
        [DataRow("10M", "unlimited")]
        // addresses, then the prefix length
        [DataRow("9.0.0.1", "10.0.0.2")]
        [DataRow("30.0.0.0", "192.168.4.255")]
        [DataRow("0.0.0.0/0", "30.0.0.0/8")]
        [DataRow("192.168.4.0/16", "192.168.4.0/24")]
        [DataRow("192.168.4.0/24", "192.168.4.0/28")]
        [DataRow("fe80::9", "fe80::10")]
        // dates, in either spelling
        [DataRow("2026-08-14 23:41:11", "2026-10-01 00:00:00")]
        [DataRow("2026-08-14 23:41:11", "oct/01/2026")]
        [DataRow("sep/20/2026 16:28:57", "oct/01/2026 00:00:00")]
        [DataRow("dec/27/2025 10:00:00", "2026-01-01")]
        // hexadecimal numbers
        [DataRow("0x80", "0x1000")]
        // anything else: its text
        [DataRow("ether1", "ether2")]
        public void TheSmaller_IsBelow_AndNotAbove(string smaller, string larger)
        {
            Assert.IsTrue(Matches(smaller, '<', larger), smaller + " < " + larger);
            Assert.IsFalse(Matches(smaller, '>', larger), smaller + " > " + larger);
            Assert.IsTrue(Matches(larger, '>', smaller), larger + " > " + smaller);
            Assert.IsFalse(Matches(larger, '<', smaller), larger + " < " + smaller);
        }

        [DataTestMethod]
        [DataRow("60s", "1m")]
        [DataRow("none", "none")]
        [DataRow("1000k", "1M")]
        [DataRow("10.0.0.1", "10.0.0.1")]
        [DataRow("2026-10-01 00:00:00", "oct/01/2026")]
        public void TheSameValue_IsNeitherBelowNorAbove(string printed, string asked)
        {
            Assert.IsFalse(Matches(printed, '<', asked));
            Assert.IsFalse(Matches(printed, '>', asked));
        }
    }
}
