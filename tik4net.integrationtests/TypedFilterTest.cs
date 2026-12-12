// TypedFilterTest.cs — the expression overloads of the mapper's loads (5.1 D1) against a live router, on every transport.
//
// The words a filter becomes are pinned router-free (tik4net.unittests TypedFilterTests). This is the half only a router
// can answer: that each transport sends them so that the router selects the rows the lambda selects. Three rows in a
// list of the test's own, so another leg's address lists change nothing.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    public class TypedFilterTest : TestBase
    {
        private string _list;
        private List<FirewallAddressList> _rows;

        protected override void OnInitialize()
        {
            base.OnInitialize();
            _list = "tik4net-tf-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            // TEST-NET-1 addresses: documentation space, never routed.
            _rows = new List<FirewallAddressList>
            {
                SaveTracked(new FirewallAddressList { List = _list, Address = "192.0.2.1", Comment = _list + "-one" }),
                SaveTracked(new FirewallAddressList { List = _list, Address = "192.0.2.2", Comment = _list + "-two", Disabled = true }),
                SaveTracked(new FirewallAddressList { List = _list, Address = "192.0.2.3" }),
            };
        }

        // The rows of this test's list the filter selects on the router, and in memory over the same rows freshly loaded.
        private void AssertSameRows(Func<string, System.Linq.Expressions.Expression<Func<FirewallAddressList, bool>>> filterFor)
        {
            var filter = filterFor(_list);
            var loaded = Connection.LoadList<FirewallAddressList>(x => x.List == _list);
            Assert.AreEqual(3, loaded.Count, "the test's own rows");

            var expected = loaded.Where(filter.Compile()).Select(r => r.Address.Value).OrderBy(a => a).ToList();
            var actual = Connection.LoadList(filter).Select(r => r.Address.Value).OrderBy(a => a).ToList();

            CollectionAssert.AreEqual(expected, actual, filter + ": router " + string.Join(",", actual) + ", lambda " + string.Join(",", expected));
        }

        [TestMethod]
        public void AnEqualityAndANull_SelectTheLambdasRows()
        {
            AssertSameRows(list => x => x.List == list && x.Comment == null);
            AssertSameRows(list => x => x.List == list && x.Comment != null);
            AssertSameRows(list => x => x.List == list && x.Comment.IsPresent);
        }

        [TestMethod]
        public void OrAndNot_SelectTheLambdasRows()
        {
            AssertSameRows(list => x => x.List == list && (x.Address == "192.0.2.1" || x.Address == "192.0.2.3"));
            AssertSameRows(list => x => x.List == list && !(x.Address == "192.0.2.1"));
            AssertSameRows(list => x => x.List == list && x.Comment != list + "-one");
        }

        [TestMethod]
        public void ABoolean_SelectsTheLambdasRows()
        {
            AssertSameRows(list => x => x.List == list && x.Disabled == true);
            AssertSameRows(list => x => x.List == list && x.Disabled == false);
        }

        [TestMethod]
        public void AFilterThatFoldsToFalse_LoadsNothing()
        {
            string none = null;
            Assert.AreEqual(0, Connection.LoadList<FirewallAddressList>(x => none != null && x.List == none).Count);
            Assert.AreEqual(3, Connection.LoadList<FirewallAddressList>(x => none == null && x.List == _list).Count);
        }

        [TestMethod]
        public void LoadSingle_TakesAFilter()
        {
            var one = Connection.LoadSingle<FirewallAddressList>(x => x.List == _list && x.Address == "192.0.2.2");
            Assert.AreEqual(_rows[1].Id, one.Id);
            Assert.IsNull(Connection.LoadSingleOrDefault<FirewallAddressList>(x => x.List == _list && x.Address == "192.0.2.9"));
        }
    }
}
