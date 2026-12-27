// ChosenFieldsTests.cs — LoadAll / LoadList with the fields to load (x => x.Name, x => x.Comment).
//
// What is sent, what a row carries afterwards, and what a RouterOS 6 router does to the list: it stops at the first name
// it does not know. RouterOs6 below answers that way, so the fallback to whole rows is covered without a router.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class ChosenFieldsTests
    {
        [TikEntity("/test/item")]
        public class Item
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; private set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }

            [TikProperty("comment")]
            public TikField<string?> Comment { get; set; }

            [TikProperty("mtu")]
            public TikField<int?> Mtu { get; set; }

            [TikProperty("table", AlternateNames = new[] { "mark" })]
            public TikField<string?> Table { get; set; }

            public string? Unmapped { get; set; }
        }

        [TikEntity("/test/listed", IncludeProplist = true)]
        public class ListedItem
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; private set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }

            [TikProperty("comment")]
            public TikField<string?> Comment { get; set; }
        }

        [TikEntity("/test/state", SupportedOperations = TikEntityOperations.None)]
        public class ItemWithoutId
        {
            [TikProperty("version")]
            public TikField<string?> Version { get; private set; }

            [TikProperty("load")]
            public TikField<int?> Load { get; private set; }
        }

        private static TikFakeConnection Fake() => new TikFakeConnection()
            .WithEntities(
                new Item { Name = "a", Comment = "first", Mtu = 1500, Table = "main" }.WithId("*1"),
                new Item { Name = "b", Mtu = 1400, Table = "main" }.WithId("*2"))
            .WithNonQuery(rows => rows.First() == "/test/item/set");

        // A router that knows only `known`, and stops a .proplist at the first name that is not among them.
        private static TikFakeConnection RouterOs6(string path, params Dictionary<string, string>[] rows)
            => new TikFakeConnection().WithResponse(sent => sent.First() == path + "/print", sent =>
            {
                string? proplist = sent.SingleOrDefault(w => w.StartsWith("=.proplist=", StringComparison.Ordinal));
                var known = new HashSet<string>(rows.SelectMany(r => r.Keys));
                var asked = proplist?.Substring("=.proplist=".Length).Split(',').TakeWhile(known.Contains).ToList();
                return rows.Select(r => (ITikSentence)new TikFakeReSentence(
                        r.Where(f => asked == null || asked.Contains(f.Key)).ToDictionary(f => f.Key, f => f.Value)))
                    .Concat(new ITikSentence[] { new TikFakeDoneSentence() });
            });

        private static string[] Sent(TikFakeConnection fake) => fake.SentCommands.Select(c => string.Join(" ", c)).ToArray();

        // ── What is sent ───────────────────────────────────────────────────────

        [TestMethod]
        public void TheChosenFieldsAreSent_WithTheIdLast()
        {
            var fake = Fake();
            fake.LoadAll<Item>(x => x.Name, x => x.Mtu, x => x.Name);
            fake.LoadAll<Item>(x => x.Id, x => x.Name);
            fake.LoadAll<Item>(x => x.Table);
            fake.LoadList<Item>(x => x.Mtu > 1400, x => x.Name);
            CollectionAssert.AreEqual(new[]
            {
                "/test/item/print =.proplist=name,mtu,.id",
                "/test/item/print =.proplist=name,.id",
                "/test/item/print =.proplist=table,mark,.id",
                "/test/item/print ?>mtu=1400 =.proplist=name,.id",
            }, Sent(fake), string.Join("\n", Sent(fake)));
        }

        [TestMethod]
        public void TheChoiceReplacesTheListTheEntityAlwaysSends()
        {
            var fake = new TikFakeConnection().WithEntities(new ListedItem { Name = "a", Comment = "c" }.WithId("*1"));
            Assert.AreEqual(TikFieldState.Absent, fake.LoadAll<ListedItem>(x => x.Name).Single().Comment.State);
            CollectionAssert.AreEqual(new[] { "/test/listed/print =.proplist=name,.id" }, Sent(fake));
        }

        [TestMethod]
        public void NoField_IsTheWholeRow()
        {
            var fake = Fake();
            var none = new Expression<Func<Item, object?>>[0];
            Assert.AreEqual("first", fake.LoadAll(none)[0].Comment);
            Assert.AreEqual("first", fake.LoadList(x => x.Name == "a", none)[0].Comment);
            Assert.AreEqual("first", fake.LoadAllAsync(none).GetAwaiter().GetResult()[0].Comment);
            Assert.IsFalse(Sent(fake).Any(c => c.Contains(".proplist")));
        }

        // ── What the row carries ───────────────────────────────────────────────

        [TestMethod]
        public void AFieldThatWasNotChosen_IsAbsent_AndTheIdIsThere()
        {
            var row = Fake().LoadList<Item>(x => x.Name == "a", x => x.Name)[0];
            Assert.AreEqual("*1", row.Id);
            Assert.AreEqual("a", row.Name);
            Assert.AreEqual(TikFieldState.Absent, row.Mtu.State);
            Assert.AreEqual(TikFieldState.Absent, row.Comment.State);
        }

        [TestMethod]
        public void ASave_SendsOnlyWhatChanged_ChosenOrNot()
        {
            var fake = Fake();
            var row = fake.LoadAll<Item>(x => x.Name)[0];
            fake.Save(row);
            Assert.AreEqual(1, fake.SentCommands.Count, "nothing changed");

            row.Name = "z";
            row.Mtu = 9000;
            fake.Save(row);
            var words = fake.SentCommands.Last().ToList();
            Assert.AreEqual("/test/item/set", words[0]);
            CollectionAssert.AreEquivalent(new[] { "=.id=*1", "=name=z", "=mtu=9000" }, words.Skip(1).ToList());
        }

        // ── A list RouterOS 6 cuts short ───────────────────────────────────────

        private static readonly Dictionary<string, string> OldRow = new Dictionary<string, string>
        {
            [".id"] = "*1", ["name"] = "a", ["mark"] = "main", ["mtu"] = "1500",
        };

        [TestMethod]
        public void ACutList_IsReadAgainWhole_AndTrimmed()
        {
            foreach (bool async in new[] { false, true })
            {
                var router = RouterOs6("/test/item", OldRow);
                var reports = new List<TikEntityReadReport>();
                router.SetEntityDiagnostics(reports.Add);
                var row = (async
                    ? router.LoadListAsync<Item>(x => x.Name == "a", x => x.Table, x => x.Name).GetAwaiter().GetResult()
                    : router.LoadList<Item>(x => x.Name == "a", x => x.Table, x => x.Name)).Single();

                Assert.AreEqual("*1", row.Id);
                Assert.AreEqual("a", row.Name);
                Assert.AreEqual("main", row.Table);
                Assert.AreEqual(TikFieldState.Absent, row.Mtu.State, "not chosen");
                CollectionAssert.AreEqual(new[]
                {
                    "/test/item/print ?name=a =.proplist=table,mark,name,.id",
                    "/test/item/print ?name=a",
                }, Sent(router));
                Assert.AreEqual(0, reports.Count, string.Join("\n", reports));
            }
        }

        [TestMethod]
        public void AListTheRouterKnows_IsReadOnce()
        {
            var router = RouterOs6("/test/item", OldRow);
            router.LoadAll<Item>(x => x.Name);
            Assert.AreEqual(1, router.SentCommands.Count);

            var empty = RouterOs6("/test/item");
            Assert.AreEqual(0, empty.LoadAll<Item>(x => x.Table).Count);
            Assert.AreEqual(1, empty.SentCommands.Count, "no row, nothing was cut");
        }

        [TestMethod]
        public void AnEntityWithoutAnId_IsReadWhole()
        {
            var router = RouterOs6("/test/state", new Dictionary<string, string> { ["version"] = "6.49", ["load"] = "3" });
            var state = router.LoadAll<ItemWithoutId>(x => x.Load).Single();
            Assert.AreEqual(3, state.Load);
            Assert.AreEqual(TikFieldState.Absent, state.Version.State);
            CollectionAssert.AreEqual(new[] { "/test/state/print" }, Sent(router));
        }

        // ── What is refused ────────────────────────────────────────────────────

        [TestMethod]
        public async Task ASelectorThatIsNotAField_IsRefused_BeforeAnythingIsSent()
        {
            var other = new Item();
            var refused = new Expression<Func<Item, object?>>[]
            {
                x => x, x => x.Name.Value, x => x.ToString(), x => other.Name, x => "name", x => x.Unmapped,
            };
            var fake = Fake();
            foreach (var field in refused)
            {
                Assert.ThrowsException<ArgumentException>(() => fake.LoadAll(field), field.ToString());
                Assert.ThrowsException<ArgumentException>(() => fake.LoadList(x => x.Name == "a", x => x.Mtu, field), field.ToString());
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => fake.LoadAllAsync(field), field.ToString());
                await Assert.ThrowsExceptionAsync<ArgumentException>(
                    () => fake.LoadListAsync(x => x.Name == "a", CancellationToken.None, field), field.ToString());
            }
            Assert.ThrowsException<ArgumentException>(() => fake.LoadAll<Item>(x => x.Name, null!));
            Assert.ThrowsException<ArgumentNullException>(() => fake.LoadAll((Expression<Func<Item, object?>>[])null!));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        // ── Every form ─────────────────────────────────────────────────────────

        [TestMethod]
        public void EveryOverload_SendsTheSame()
        {
            const string all = "/test/item/print =.proplist=name,.id", list = "/test/item/print ?name=a =.proplist=name,.id";
            var fake = Fake();
            var node = new TikLinkReadOnlyList<Item>(fake);
            var ct = CancellationToken.None;
            var tasks = new Task[]
            {
                fake.LoadAllAsync<Item>(x => x.Name), fake.LoadAllAsync<Item>(ct, x => x.Name),
                node.LoadAllAsync(x => x.Name), node.LoadAllAsync(ct, x => x.Name),
            };
            Task.WaitAll(tasks);
            node.LoadAll(x => x.Name);
            CollectionAssert.AreEqual(Enumerable.Repeat(all, 5).ToArray(), Sent(fake));

            fake = Fake();
            node = new TikLinkReadOnlyList<Item>(fake);
            Task.WaitAll(fake.LoadListAsync<Item>(x => x.Name == "a", x => x.Name), fake.LoadListAsync<Item>(x => x.Name == "a", ct, x => x.Name),
                node.LoadListAsync(x => x.Name == "a", x => x.Name), node.LoadListAsync(x => x.Name == "a", ct, x => x.Name));
            node.LoadList(x => x.Name == "a", x => x.Name);
            CollectionAssert.AreEqual(Enumerable.Repeat(list, 5).ToArray(), Sent(fake));
        }

        [TestMethod]
        public void TheFieldsAsAList_TakeTheTokenAfterThem()
        {
            var fake = Fake();
            var node = new TikLinkReadOnlyList<Item>(fake);
            var ct = CancellationToken.None;
            Task.WaitAll(fake.LoadAllAsync<Item>(fields: [x => x.Name, x => x.Mtu], cancellationToken: ct),
                node.LoadAllAsync(fields: [x => x.Name, x => x.Mtu], cancellationToken: ct));
            CollectionAssert.AreEqual(Enumerable.Repeat("/test/item/print =.proplist=name,mtu,.id", 2).ToArray(), Sent(fake));
        }

        [TestMethod]
        public void ATokenAlone_LoadsTheWholeRow()
        {
            var fake = Fake();
            var node = new TikLinkReadOnlyList<Item>(fake);
            var ct = CancellationToken.None;
            Task.WaitAll(fake.LoadAllAsync<Item>(), fake.LoadAllAsync<Item>(ct), node.LoadAllAsync(cancellationToken: default),
                fake.LoadListAsync<Item>(x => x.Name == "a"), node.LoadListAsync(x => x.Name == "a", ct));
            Assert.IsFalse(Sent(fake).Any(c => c.Contains(".proplist")));
        }

        [TestMethod]
        public void ACancelledToken_CancelsTheLoad()
        {
            var cancelled = new CancellationToken(canceled: true);
            Assert.ThrowsException<TaskCanceledException>(
                () => Fake().LoadAllAsync<Item>(cancelled, x => x.Name).GetAwaiter().GetResult());
        }
    }
}
