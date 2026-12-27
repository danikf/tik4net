using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface;

namespace tik4net.integrationtests
{
    [TestClass]
    public class InterfacePppoeClientTest : TestBase
    {
        /// <summary>
        /// A client's words are written and read back on every transport: over WinBox native <c>auto</c> and <c>disabled</c>
        /// were accepted and left the old value, and read as 0; the terminal prints max-mtu=0 for auto.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void PppoeClientWordsAreWrittenAndRead()
        {
            var client = new InterfacePppoeClient
            {
                Name = "t4n" + Guid.NewGuid().ToString("N").Substring(0, 8), Interface = TestConstants.Interface,
                MaxMtu = "1480", MaxMru = "1470",
            };
            SaveTracked(client);   // a new client is disabled
            AssertRow(client.Id, "max-mtu=1480 max-mru=1470 keepalive-timeout=10 allow=pap,chap,mschap1,mschap2");

            Set(client.Id, "max-mtu", "auto");
            Set(client.Id, "max-mru", "auto");
            Set(client.Id, "keepalive-timeout", "disabled");
            AssertRow(client.Id, "max-mtu=auto max-mru=auto keepalive-timeout=disabled allow=pap,chap,mschap1,mschap2");
        }

        private void Set(string id, string field, string value)
        {
            var command = Connection.CreateCommand("/interface/pppoe-client/set");
            command.AddParameter(".id", id, TikCommandParameterFormat.NameValue);
            command.AddParameter(field, value, TikCommandParameterFormat.NameValue);
            command.ExecuteNonQuery();
        }

        private void AssertRow(string id, string expected)
        {
            var command = Connection.CreateCommand("/interface/pppoe-client/print");
            command.AddParameter(".id", id, TikCommandParameterFormat.Filter);
            var row = command.ExecuteSingleRow();
            Assert.IsFalse(row.Words.ContainsKey("inactive"), "the state flag of a client is `invalid`: " + row);
            Assert.AreEqual(expected, string.Join(" ", expected.Split(' ').Select(f => f.Split('=')[0])
                .Select(name => name + "=" + row.GetResponseFieldOrDefault(name, "(none)"))));
        }
    }
}
