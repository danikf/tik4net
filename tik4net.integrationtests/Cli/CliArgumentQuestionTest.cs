using System;
using System.Diagnostics;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.integrationtests
{
    /// <summary>
    /// RouterOS asks on the terminal for an argument it requires there and the command left out, and waits: RouterOS 6.49
    /// answers <c>/ipv6 dhcp-server add</c> without <c>address-pool</c> with <c>address-pool: </c> and no prompt (the
    /// binary API takes the add; 7.x takes it on the terminal too). The read interrupts the question at once and reports it
    /// as the router's refusal, and the session stays in step.
    /// </summary>
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    [SafeInParallelLegs]
    public class CliArgumentQuestionTest : TestBase
    {
        [TestMethod]
        public void AnAddTheRouterAsksAnArgumentFor_IsRefusedAtOnce_AndTheSessionStaysInStep()
        {
            var type = ResolveConnectionType();
            if (type != TikConnectionType.Telnet && type != TikConnectionType.Ssh && type != TikConnectionType.MacTelnet
                && type != TikConnectionType.WinboxCli && type != TikConnectionType.WinboxCliMac)
                Assert.Inconclusive("A terminal transport's behaviour: the others are not asked.");
            EnsureMaxRouterOsVersion(7, "the terminal asking for a DHCPv6 server's address-pool");
            EnsureCommandAvailable("/ipv6/dhcp-server");

            string name = "t4n" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string identity = Connection.CreateCommand("/system/identity/print").ExecuteScalar();
            try
            {
                var watch = Stopwatch.StartNew();
                var ex = Assert.ThrowsException<TikCommandTrapException>(() => Connection.CreateCommandAndParameters(
                    "/ipv6/dhcp-server/add", "name", name, "interface", "ether1").ExecuteScalar());
                StringAssert.Contains(ex.Message, "address-pool");
                Assert.IsTrue(watch.ElapsedMilliseconds < 10000,
                    $"the question was waited out instead of interrupted: {watch.ElapsedMilliseconds} ms");

                Assert.IsTrue(Connection.IsOpened, "the session was closed instead of kept in step");
                Assert.AreEqual(identity, Connection.CreateCommand("/system/identity/print").ExecuteScalar(),
                    "the command after the question read someone else's output");
            }
            finally
            {
                // Nothing is created when the question is interrupted; a run that left a row behind is cleaned up here.
                using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
                    foreach (var row in api.CreateCommand("/ipv6/dhcp-server/print").ExecuteList().Where(r => r.GetResponseFieldOrDefault("name", "") == name))
                        api.CreateCommandAndParameters("/ipv6/dhcp-server/remove", ".id", row.GetResponseField(".id")).ExecuteNonQuery();
            }
        }
    }
}
