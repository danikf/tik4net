// WinboxCliMacProtocolTest.cs — WinBox CLI over MAC smoke tests via ITikConnection.
// Drives the production WinboxCliMacConnection (UDP 20561, client_type=0x0f90, mepty terminal)
// through the shared WinBox CLI engine + CLI Layer.
// Full CRUD parity is verified by the TestBase-based suite via winboxclimac.runsettings.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using tik4net.Objects;
using tik4net.Objects.Interface;
using tik4net.WinboxCliMac;

namespace tik4net.integrationtests
{
    [TestClass]
    // Writes the comment of the test interface, as InterfaceTest and TikCommandTest do in the transport legs.
    [TestLock("testInterface-comment")]
    [TestLock(TestLockAttribute.MacLayer)]
    [TestCategory(TestCategories.LegIndependent)]
    public class WinboxCliMacProtocolTest : LockedTestBase
    {
        // Enable the MAC Winbox server on the router before tests run (separate from the mac-telnet server).
        [ClassInitialize]
        public static void EnableMacWinboxServer(TestContext _)
        {
            var host = LabConfig.Get("host");
            var user = LabConfig.Get("user");
            var pass = LabConfig.Get("pass") ?? "";

            using (var conn = new TikConnectionSetup(TikRouterAddress.FromHost(host), user, pass).Create(TikConnectionType.Api))
            {
                try
                {
                    var cmd = conn.CreateCommand("/tool/mac-server/mac-winbox/set");
                    cmd.AddParameterAndValues("allowed-interface-list", "all");
                    cmd.ExecuteNonQuery();
                    Console.WriteLine("[init] MAC Winbox: set allowed-interface-list=all");
                }
                catch (Exception ex) { Console.WriteLine("[init] MAC Winbox set failed: " + ex.Message); }
            }
        }

        private static WinboxCliMacConnection OpenWinboxCliMacConnection()
        {
            var user    = LabConfig.Get("user");
            var pass    = LabConfig.Get("pass") ?? "";
            var macAddr = LabConfig.Get("routerMac");

            var conn = new WinboxCliMacConnection { RouterMac = macAddr };
            // No host: these transports are for a router that has no IP address, so the suite must open
            // them the way such a router is reached — by MAC alone. Passing the host would work and would
            // be marginally faster, and would leave the case this transport exists for untested.
            conn.Open("", user, pass);
            return conn;
        }

        [TestMethod]
        public void WinboxCliMac_Login_ListInterfaces_ReturnsAtLeastOne()
        {
            using (var conn = OpenWinboxCliMacConnection())
            {
                Console.WriteLine();
                var ifaces = conn.LoadAll<Interface>().ToList();

                Console.WriteLine($"=== WINBOX-MAC INTERFACES ({ifaces.Count} found) ===");
                foreach (var i in ifaces)
                    Console.WriteLine($"  [{i.DefaultName}] type={i.Type}");

                Assert.IsTrue(ifaces.Count > 0, "Router should expose at least one interface");
            }
        }

        [TestMethod]
        public void WinboxCliMac_SetAndVerify_InterfaceEther1Comment()
        {
            var host = LabConfig.Get("host");
            var user = LabConfig.Get("user");
            var pass = LabConfig.Get("pass") ?? "";

            string original;
            using (var api = new TikConnectionSetup(TikRouterAddress.FromHost(host), user, pass).Create(TikConnectionType.Api))
            {
                var e1 = api.LoadAll<Interface>().FirstOrDefault(i => i.DefaultName == "ether1");
                original = e1?.Comment.Value ?? "";
            }
            Console.WriteLine($"Original: '{original}'");

            const string testComment = "tik4net-winboxclimac-test";

            using (var conn = OpenWinboxCliMacConnection())
            {
                Console.WriteLine();
                var e1 = conn.LoadAll<Interface>().First(i => i.DefaultName == "ether1");
                e1.Comment = testComment;
                conn.Save(e1);
                Console.WriteLine($"Set: '{testComment}'");

                var e1v = conn.LoadAll<Interface>().First(i => i.DefaultName == "ether1");
                Console.WriteLine($"Verified: '{e1v.Comment}'");
                Assert.AreEqual(testComment, e1v.Comment, "Comment should be updated via WinBox CLI MAC");
            }

            using (var api = new TikConnectionSetup(TikRouterAddress.FromHost(host), user, pass).Create(TikConnectionType.Api))
            {
                var e1 = api.LoadAll<Interface>().First(i => i.DefaultName == "ether1");
                e1.Comment = original;
                api.Save(e1);
            }
            Console.WriteLine($"Restored: '{original}'");
        }
    }
}
