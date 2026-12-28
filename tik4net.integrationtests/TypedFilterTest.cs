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
using tik4net.Objects.TikSystem;
using tik4net.WireTextFormats;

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

        // The router orders a duration by its length: 25 minutes is below 3 hours, though '3h' is below '25m' as text.
        [TestMethod]
        public void AnOrderedDuration_SelectsTheLambdasRows()
        {
            SaveTracked(new FirewallAddressList { List = _list, Address = "192.0.2.4", Timeout = (TikDuration)TimeSpan.FromMinutes(25) });
            SaveTracked(new FirewallAddressList { List = _list, Address = "192.0.2.5", Timeout = (TikDuration)TimeSpan.FromHours(3) });
            SaveTracked(new FirewallAddressList { List = _list, Address = "192.0.2.6", Timeout = (TikDuration)TimeSpan.FromDays(2) });
            TikDuration hour = TimeSpan.FromHours(1), day = TimeSpan.FromDays(1);

            string[] Rows(System.Linq.Expressions.Expression<Func<FirewallAddressList, bool>> filter)
                => Connection.LoadList(filter).Select(r => r.Address.Value.Substring("192.0.2.".Length)).OrderBy(a => a).ToArray();

            CollectionAssert.AreEqual(new[] { "5", "6" }, Rows(x => x.List == _list && x.Timeout > hour));
            CollectionAssert.AreEqual(new[] { "4" }, Rows(x => x.List == _list && x.Timeout < hour));
            CollectionAssert.AreEqual(new[] { "4", "5" }, Rows(x => x.List == _list && x.Timeout <= day));
        }

        // RouterOS 7 only for the ordering: RouterOS 6 orders its dates by the name of the month.
        [TestMethod]
        public void ADate_SelectsTheLambdasRows()
        {
            EnsureMinRouterOsVersion(7, "a date ordered by its time in a query");
            List<string> Rows(System.Linq.Expressions.Expression<Func<Created, bool>> filter)
                => Connection.LoadList(filter).Select(r => r.Id).OrderBy(id => id).ToList();
            var rows = Connection.LoadList<Created>(x => x.List == _list);
            Assert.AreEqual(3, rows.Count);
            Assert.IsNotNull(rows[0].CreationTime.Value, "the rows carry a creation-time");
            DateTime at = rows[0].CreationTime.Value.Value, before = at.AddDays(-1), after = at.AddDays(1), midnight = at.Date;

            var filters = new List<System.Linq.Expressions.Expression<Func<Created, bool>>>
            {
                x => x.List == _list && x.CreationTime == at,
                x => x.List == _list && x.CreationTime != at,
                x => x.List == _list && x.CreationTime >= at,
                x => x.List == _list && x.CreationTime <= at,
            };
            foreach (var day in new[] { before, after, midnight })
            {
                filters.Add(x => x.List == _list && x.CreationTime > day);
                filters.Add(x => x.List == _list && x.CreationTime < day);
            }
            foreach (var filter in filters)
                CollectionAssert.AreEqual(rows.Where(filter.Compile()).Select(r => r.Id).OrderBy(id => id).ToList(), Rows(filter), filter.ToString());
        }

        /// <summary>The address list with its creation time, which FirewallAddressList does not map.</summary>
        [TikEntity("/ip/firewall/address-list")]
        public class Created
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string Id { get; private set; }

            [TikProperty("list")]
            public TikField<string> List { get; set; }

            [TikProperty("creation-time", IsReadOnly = true)]
            public TikField<DateTime?> CreationTime { get; private set; }
        }

        // An address in a query compares as a number, on the router and in a query evaluated here (WinBox native).
        [TestMethod]
        public void AnOrderedPrefix_SelectsTheRowsAboveIt()
        {
            EnsureMinRouterOsVersion(7, "a prefix ordered by its address in a query");
            const string than = "30.0.0.0/8";
            List<string> Routes(params ITikCommandParameter[] filter)
                => Connection.CreateCommand("/ip/route/print", filter).ExecuteList()
                    .Select(r => r.GetResponseField("dst-address")).OrderBy(a => a, StringComparer.Ordinal).ToList();
            var all = Routes();
            var above = all.Where(a => TikWireOrder.Compare(a, than) > 0).ToList();

            CollectionAssert.AreEqual(above, Routes(Connection.CreateParameter(">dst-address", than, TikCommandParameterFormat.Filter)),
                "of " + string.Join(",", all));
        }

#pragma warning disable TIK005 // the filter the analyzer reports is the subject
        [TestMethod]
        public void AFilterOnASingleton_IsRefusedBeforeItIsSent()
            => Assert.ThrowsException<ArgumentException>(() => Connection.LoadSingle<SystemResource>(x => x.Version == "1.2.3"));
#pragma warning restore TIK005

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
