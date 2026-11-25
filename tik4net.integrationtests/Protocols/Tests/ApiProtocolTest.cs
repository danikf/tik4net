// ApiProtocolTest.cs — MikroTik API protocol: login + list interfaces + set/restore comment on ether1
// Uses the production tik4net + tik4net.objects library (TikConnectionSetup + O/R mapper).
// DataTestMethod variant covers all 4 transports (Api / ApiSsl / Rest / RestSsl) in one run.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using tik4net.Objects;
using tik4net.Objects.Interface;
using tik4net.Connection;

namespace tik4net.integrationtests
{
    [TestClass]
    // Writes the comment of the test interface, as InterfaceTest and TikCommandTest do in the transport legs.
    [TestLock("testInterface-comment")]
    [TestCategory(TestCategories.LegIndependent)]
    public class ApiProtocolTest : LockedTestBase
    {
        [TestMethod]
        public void Api_Login_ListInterfaces_ReturnsAtLeastOne()
        {
            var host = LabConfig.Get("host");
            var user = LabConfig.Get("user");
            var pass = LabConfig.Get("pass") ?? "";

            using (var conn = new TikConnectionSetup(TikRouterAddress.FromHost(host), user, pass).Create(TikConnectionType.Api))
            {
                var interfaces = conn.LoadAll<Interface>().ToList();

                Console.WriteLine($"=== API INTERFACES ({interfaces.Count} found) ===");
                foreach (var iface in interfaces)
                    Console.WriteLine($"  [{iface.DefaultName}] type={iface.Type} running={iface.Running}");
                Console.WriteLine("=================================================");

                Assert.IsTrue(interfaces.Count > 0, "Router should have at least one interface");
                Assert.IsTrue(interfaces.Any(i => i.DefaultName == "ether1"),
                    "Router should have ether1");
            }
        }

        [TestMethod]
        public void Api_SetAndVerify_InterfaceEther1Comment()
        {
            var host = LabConfig.Get("host");
            var user = LabConfig.Get("user");
            var pass = LabConfig.Get("pass") ?? "";

            using (var conn = new TikConnectionSetup(TikRouterAddress.FromHost(host), user, pass).Create(TikConnectionType.Api))
            {
                Login_ListInterfaces_SetComment_Body(conn);
            }
        }

        // ── Parity test: same CRUD body over all 4 transports ────────────────

        // CLI transports (Telnet, MacTelnet, SSH) are tested via their own runsettings
        // (telnet.runsettings, mactelnet.runsettings) — they require special router setup
        // and have different capability/behaviour from the binary protocols below.
        [DataTestMethod]
        [DataRow(TikConnectionType.Api)]
        [DataRow(TikConnectionType.ApiSsl)]
        [DataRow(TikConnectionType.Rest)]
        [DataRow(TikConnectionType.RestSsl)]
        public void AllTransports_Login_ListInterfaces_SetComment(TikConnectionType type)
        {
            var host = LabConfig.Get("host");
            var user = LabConfig.Get("user");
            var pass = LabConfig.Get("pass") ?? "";

            Console.WriteLine($"=== Transport: {type} ===");
            try
            {
                using (var conn = TikConnectionRegistry.Create(type))
                {
                    TestBase.ApplyLabPolicy(conn);   // two of the four rows are TLS against a self-signed cert
                    conn.Open(host, user, pass);
                    Login_ListInterfaces_SetComment_Body(conn);
                }
            }
            catch (TikNoSuchCommandException ex) when (ex.Message.IndexOf("has no REST API", StringComparison.Ordinal) >= 0)
            {
                // RouterOS 6 (CHR2) has no REST API: the www service answers webfig's 404 page.
                Assert.Inconclusive("this router has no REST API: " + ex.Message);
            }
            catch (TikConnectionException ex)
            {
                Console.WriteLine($"Connection error for {type}: {ex.Message}");
                throw;
            }
        }

        private static void Login_ListInterfaces_SetComment_Body(ITikConnection conn)
        {
            // List interfaces
            var interfaces = conn.LoadAll<Interface>().ToList();

            Console.WriteLine($"=== INTERFACES ({interfaces.Count} found) ===");
            foreach (var iface in interfaces)
                Console.WriteLine($"  [{iface.DefaultName}] type={iface.Type} running={iface.Running}");
            Console.WriteLine("=============================================");

            Assert.IsTrue(interfaces.Count > 0, "Router should have at least one interface");
            Assert.IsTrue(interfaces.Any(i => i.DefaultName == "ether1"), "Router should have ether1");

            // Set and verify comment on ether1
            var ether1 = interfaces.First(i => i.DefaultName == "ether1");
            string original = ether1.Comment.Value ?? "";
            Console.WriteLine($"Original ether1 comment: '{original}'");

            const string testComment = "tik4net-transport-parity-test";
            ether1.Comment = testComment;
            conn.Save(ether1);
            Console.WriteLine($"Set comment to: '{testComment}'");

            var ether1After = conn.LoadAll<Interface>().FirstOrDefault(i => i.DefaultName == "ether1");
            Assert.IsNotNull(ether1After);
            string verified = ether1After.Comment.Value ?? "";
            Console.WriteLine($"Verified comment: '{verified}'");

            // Restore
            ether1After.Comment = original;
            conn.Save(ether1After);

            var ether1Restored = conn.LoadAll<Interface>().FirstOrDefault(i => i.DefaultName == "ether1");
            string restored = ether1Restored?.Comment.Value ?? "";
            Console.WriteLine($"Restored comment: '{restored}'");

            Assert.AreEqual(testComment, verified, "Comment should be set correctly");
            Assert.AreEqual(original, restored, "Original comment should be restored");
        }
    }
}
