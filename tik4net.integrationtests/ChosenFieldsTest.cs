// ChosenFieldsTest.cs — LoadAll / LoadList with the fields to load, against a live router on every transport.
//
// What is sent is pinned router-free (tik4net.unittests ChosenFieldsTests). Here: whatever the transport does with the
// list (the router's .proplist, or a whole read trimmed on the client), a chosen field reads as in a full load and the
// others are absent. On RouterOS 6, which cuts the list at the first unknown name, the same must hold.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;
using tik4net.Objects.Ip.Firewall;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class ChosenFieldsTest : TestBase
    {
        [TestMethod]
        public void ChosenFields_ReadAsInAFullLoad_AndSaveSendsOnlyTheChange()
        {
            string list = "tik4net-cf-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var saved = SaveTracked(new FirewallAddressList { List = list, Address = "192.0.2.11", Comment = list + "-one", Disabled = true });

            // The filter reads a field that is not chosen.
            var row = Connection.LoadList<FirewallAddressList>(x => x.List == list, x => x.Address, x => x.Disabled).Single();
            Assert.AreEqual(saved.Id, row.Id);
            Assert.AreEqual("192.0.2.11", row.Address);
            Assert.AreEqual(true, row.Disabled);
            Assert.IsFalse(row.List.IsPresent, "list was not chosen");
            Assert.IsFalse(row.Comment.IsPresent, "comment was not chosen");

            row.Address = "192.0.2.12";
            Connection.Save(row);
            var whole = Connection.LoadById<FirewallAddressList>(saved.Id);
            Assert.AreEqual("192.0.2.12", whole.Address);
            Assert.AreEqual(list + "-one", whole.Comment, "a field that was not loaded stays as it was");
            Assert.AreEqual(true, whole.Disabled);
        }

        [TestMethod]
        public void ARenamedField_ReadsAsInAFullLoad()
        {
            var whole = Connection.LoadAll<IpRoute>().ToDictionary(r => r.Id);
            Assert.AreNotEqual(0, whole.Count, "the router has a route");
            // routing-table is unknown to RouterOS 6, which drops everything after it.
            var chosen = Connection.LoadAll<IpRoute>(x => x.RoutingTable, x => x.DstAddress);
            foreach (var route in chosen.Where(r => whole.ContainsKey(r.Id)))
            {
                Assert.AreEqual(whole[route.Id].DstAddress, route.DstAddress);
                Assert.AreEqual(whole[route.Id].RoutingTable, route.RoutingTable);
                Assert.IsFalse(route.Gateway.IsPresent, "gateway was not chosen");
            }
            CollectionAssert.AreEquivalent(whole.Keys, chosen.Select(r => r.Id).ToList());
        }

        [TestMethod]
        public void AnEntityWithoutAnId_LoadsTheChosenFields()
        {
            var resource = Connection.LoadAll<SystemResource>(x => x.Version, x => x.CpuLoad).Single();
            Assert.IsTrue(resource.Version.IsPresent);
            Assert.IsTrue(resource.CpuLoad.IsPresent);
            Assert.IsFalse(resource.BoardName.IsPresent, "board-name was not chosen");
        }
    }
}
