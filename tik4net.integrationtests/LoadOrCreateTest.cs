// LoadOrCreateTest.cs — LoadOrCreate against a live router on every transport.
//
// What is sent is pinned router-free (tik4net.unittests LoadOrCreateTests). Here: the filter finds the row the call
// itself added, whatever way the transport prints it, so a second call adds nothing.

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class LoadOrCreateTest : TestBase
    {
        [TestMethod]
        public void TheSecondCallFindsTheRowOfTheFirst()
        {
            string list = "tik4net-lc-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var created = Connection.LoadOrCreate<FirewallAddressList>(x => x.List == list && x.Address == "192.0.2.21",
                () => new FirewallAddressList { List = list, Address = "192.0.2.21", Comment = "first", Disabled = true });
            TrackForCleanup(created);
            Assert.IsFalse(string.IsNullOrEmpty(created.Id));

            var found = Connection.LoadOrCreate<FirewallAddressList>(x => x.List == list && x.Address == "192.0.2.21",
                () => { Assert.Fail("the row was not found"); return null; });
            Assert.AreEqual(created.Id, found.Id);
            Assert.AreEqual("first", found.Comment);
            Assert.AreEqual(1, Connection.LoadList<FirewallAddressList>(x => x.List == list).Count);
        }

        [TestMethod]
        public void TheFilterIsCaseSensitive_SoTheOtherCaseIsAddedAsARowOfItsOwn()
        {
            string list = "tik4net-lc-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string upper = list.ToUpperInvariant();
            var first = Connection.LoadOrCreate<FirewallAddressList>(x => x.List == list,
                () => new FirewallAddressList { List = list, Address = "192.0.2.23", Disabled = true });
            TrackForCleanup(first);

            bool created = false;
            var second = Connection.LoadOrCreate<FirewallAddressList>(x => x.List == upper, () =>
            {
                created = true;
                return new FirewallAddressList { List = upper, Address = "192.0.2.23", Disabled = true };
            });
            TrackForCleanup(second);

            Assert.IsTrue(created, "the filter ignored the case");
            Assert.AreNotEqual(first.Id, second.Id);
            Assert.AreEqual(first.Id, Connection.LoadList<FirewallAddressList>(x => x.List == list).Single().Id);
            Assert.AreEqual(second.Id, Connection.LoadList<FirewallAddressList>(x => x.List == upper).Single().Id);
        }

        [TestMethod]
        public async Task TheSecondAsyncCallFindsTheRowOfTheFirst()
        {
            string list = "tik4net-lc-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var created = await Connection.LoadOrCreateAsync<FirewallAddressList>(x => x.List == list,
                () => new FirewallAddressList { List = list, Address = "192.0.2.22", Disabled = true });
            TrackForCleanup(created);

            var found = await Connection.LoadOrCreateAsync<FirewallAddressList>(x => x.List == list,
                () => { Assert.Fail("the row was not found"); return null; });
            Assert.AreEqual(created.Id, found.Id);
        }
    }
}
