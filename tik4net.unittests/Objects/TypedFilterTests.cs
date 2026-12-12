// TypedFilterTests.cs — the expression overloads of LoadList / LoadSingle / LoadSingleOrDefault (5.1 D1).
//
// Two questions: which query words a filter becomes (the router's language, the same on every transport), and whether
// the rows they select are the rows the same lambda selects in memory — the rule the translation keeps. The second is
// asked of TikFakeConnection.WithEntities, which evaluates the query as RouterOS does.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class TypedFilterTests
    {
        [TikEntity("/test/item")]
        public class Item
        {
            public enum KindType
            {
                [TikEnum("type-a")] TypeA,
                [TikEnum("type-b")] TypeB,
            }

            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; private set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }

            [TikProperty("comment")]
            public TikField<string?> Comment { get; set; }

            [TikProperty("mtu")]
            public TikField<int?> Mtu { get; set; }

            [TikProperty("disabled")]
            public TikField<bool?> Disabled { get; set; }

            [TikProperty("kind")]
            public TikField<KindType?> Kind { get; set; }

            [TikProperty("src-address")]
            public TikNegatableField<string?> SrcAddress { get; set; }

            [TikProperty("members")]
            public TikField<TikValueList<string>?> Members { get; set; }
        }

        private static readonly Item[] Rows =
        {
            new Item { Name = "a", Comment = "first", Mtu = 1500, Disabled = false, Kind = Item.KindType.TypeA, SrcAddress = "10.0.0.0/8" }.WithId("*1"),
            new Item { Name = "b", Mtu = 1400, Disabled = true, Kind = Item.KindType.TypeB, SrcAddress = "!10.0.0.0/8" }.WithId("*2"),
            new Item { Name = "c", Comment = "third", Mtu = 9000 }.WithId("*3"),
            new Item { Name = "d", Disabled = false }.WithId("*4"),
        };

        private static TikFakeConnection Fake() => new TikFakeConnection().WithEntities(Rows);

        // The query words the load sent, in order.
        private static string[] WordsOf(Expression<Func<Item, bool>> filter)
        {
            var fake = Fake();
            fake.LoadList(filter);
            return fake.SentCommands.Single().Where(row => row.StartsWith("?", StringComparison.Ordinal)).ToArray();
        }

        private static void AssertWords(Expression<Func<Item, bool>> filter, params string[] expected)
        {
            string[] actual = WordsOf(filter);
            CollectionAssert.AreEqual(expected, actual, filter + " sent: " + string.Join(" ", actual));
        }

        // ── The words ──────────────────────────────────────────────────────────

        [TestMethod]
        public void AComparisonIsOneWord()
        {
            AssertWords(x => x.Name == "a", "?name=a");
            AssertWords(x => x.Mtu > 1400, "?>mtu=1400");
            AssertWords(x => x.Mtu < 1400, "?<mtu=1400");
            AssertWords(x => "a" == x.Name, "?name=a");
        }

        [TestMethod]
        public void NotEqual_IsTheEqualityNegated()
            => AssertWords(x => x.Name != "a", "?name=a", "?#!");

        [TestMethod]
        public void AtMostAndAtLeast_AreTheStrictComparisonOrTheEquality()
        {
            AssertWords(x => x.Mtu <= 1500, "?<mtu=1500", "?mtu=1500", "?#|");
            AssertWords(x => x.Mtu >= 1500, "?>mtu=1500", "?mtu=1500", "?#|");
        }

        [TestMethod]
        public void Null_IsTheValuelessWord()
        {
            AssertWords(x => x.Comment == null, "?-comment");
            AssertWords(x => x.Comment != null, "?comment");
            AssertWords(x => x.Comment.IsPresent, "?comment");
            AssertWords(x => x.Comment.State == TikFieldState.Absent, "?-comment");
            AssertWords(x => x.Comment.State != TikFieldState.Absent, "?comment");
        }

        [TestMethod]
        public void TheTopLevelAnd_IsConsecutiveWords_ANestedOne_AnOperator()
        {
            AssertWords(x => x.Name == "a" && x.Mtu > 1400 && x.Comment != null, "?name=a", "?>mtu=1400", "?comment");
            AssertWords(x => (x.Name == "a" && x.Mtu > 1400) || x.Name == "c",
                "?name=a", "?>mtu=1400", "?#&", "?name=c", "?#|");
            AssertWords(x => !(x.Name == "a" || x.Name == "b"), "?name=a", "?name=b", "?#|", "?#!");
            AssertWords(x => !!(x.Name == "a"), "?name=a");
        }

        [TestMethod]
        public void AValueIsSpelledAsASaveWritesIt()
        {
            // yes/no, as a save writes a bool: the API query takes it on 6.49 and 7.25 alike.
            AssertWords(x => x.Disabled == false, "?disabled=no");
            AssertWords(x => x.Kind == Item.KindType.TypeB, "?kind=type-b");
            AssertWords(x => x.SrcAddress == "!10.0.0.0/8", "?src-address=!10.0.0.0/8");
            AssertWords(x => x.Id == "*1", "?.id=*1");
        }

        [TestMethod]
        public void ACapturedValueIsEvaluated()
        {
            string name = "b";
            int mtu = 1400;
            var kind = Item.KindType.TypeA;
            AssertWords(x => x.Name == name && x.Mtu >= mtu && x.Kind == kind, "?name=b", "?>mtu=1400", "?mtu=1400", "?#|", "?kind=type-a");
            AssertWords(x => x.Name == name.ToUpperInvariant(), "?name=B");
        }

        [TestMethod]
        public void APartThatDoesNotReadTheRow_IsFolded()
        {
            string? name = null;
            AssertWords(x => name == null || x.Name == name);
            AssertWords(x => true);

            name = "a";
            AssertWords(x => name == null || x.Name == name, "?name=a");
        }

        [TestMethod]
        public void AFilterThatFoldsToFalse_SendsTheWordNoRowMatches_AndLoadsNothing()
        {
            string? name = null;
            AssertWords(x => name != null && x.Name == name, "?-.id");

            var fake = Fake();
            Assert.AreEqual(0, fake.LoadList<Item>(x => false).Count);
            Assert.AreEqual(1, fake.SentCommands.Count, "the load is still one call");
        }

        [TestMethod]
        public void TheRightSideOfAndAndOr_IsEvaluatedOnlyWhenTheLeftDoesNotDecide()
        {
            string? name = null;
            // name.Length would throw: C# does not evaluate it, and neither does the translation.
            AssertWords(x => name != null && x.Name == name.Substring(1), "?-.id");
            AssertWords(x => name == null || x.Name == name.Substring(1));
        }

        // ── What it refuses ────────────────────────────────────────────────────

        private static void AssertRefused(Expression<Func<Item, bool>> filter, string because)
        {
            var fake = Fake();
            var ex = Assert.ThrowsException<ArgumentException>(() => fake.LoadList(filter), filter.ToString());
            Assert.AreEqual("filter", ex.ParamName);
            StringAssert.Contains(ex.Message, because);
            Assert.AreEqual(0, fake.SentCommands.Count, "nothing is sent for a refused filter");
        }

        [TestMethod]
        public void AMethodCall_IsRefused_AsTheRouterCannotMatchAPrefix()
            => AssertRefused(x => x.Name.Value!.StartsWith("a"), "cannot run on the router");

        [TestMethod]
        public void TheValueOfAField_IsRefused_NamingTheFieldToCompare()
            => AssertRefused(x => x.Name.Value == "a", "x.Name == value");

        [TestMethod]
        public void TwoFieldsCompared_AreRefused()
            => AssertRefused(x => x.Name == x.Comment.Value, "compares the row with itself");

        [TestMethod]
        public void AFieldComparedWithAnotherEntitysField_IsRefused()
        {
            var other = Rows[0];
            AssertRefused(x => x.Name == other.Name, "other.Name.Value");
        }

        [TestMethod]
        public void AListField_IsRefused()
            => AssertRefused(x => x.Members == new TikValueList<string>(new[] { "a" }), "is a list");

        [TestMethod]
        public void AParseStateTheRouterCannotTell_IsRefused()
        {
            AssertRefused(x => x.Kind.State == TikFieldState.Unparsed, "no parse state");
            AssertRefused(x => x.Kind.State == TikFieldState.Present, "no parse state");
        }

        [TestMethod]
        public void AnOrderingAgainstNull_IsRefused()
        {
            int? none = null;
            AssertRefused(x => x.Mtu < none, "comparison with null");
        }

        [TestMethod]
        public void ANullFilter_IsArgumentNull()
            => Assert.ThrowsException<ArgumentNullException>(() => Fake().LoadList((Expression<Func<Item, bool>>)null!));

        // ── The rows: the router's answer is the lambda's ──────────────────────

        private static IEnumerable<Expression<Func<Item, bool>>> Filters()
        {
            string? none = null;
            string a = "a";
            yield return x => x.Name == "a";
            yield return x => x.Name != "a";
            yield return x => x.Comment == null;
            yield return x => x.Comment != null;
            yield return x => x.Comment.IsPresent;
            yield return x => x.Comment.State == TikFieldState.Absent;
            yield return x => x.Mtu > 1400;
            yield return x => x.Mtu < 1500;
            yield return x => x.Mtu <= 1500;
            yield return x => x.Mtu >= 1500;
            yield return x => x.Disabled == false;
            yield return x => x.Disabled != true;
            yield return x => x.Kind == Item.KindType.TypeA;
            yield return x => x.Kind != Item.KindType.TypeA;
            yield return x => x.SrcAddress == "!10.0.0.0/8";
            yield return x => x.Name == "a" || x.Mtu > 5000;
            yield return x => (x.Name == "a" || x.Name == "b") && x.Disabled == false;
            yield return x => !(x.Mtu > 1400) && x.Comment != null;
            yield return x => none == null || x.Name == none;
            yield return x => none != null && x.Name == none;
            yield return x => x.Name == a && x.Id == "*1";
            yield return x => x.Id != "*1";
        }

        [TestMethod]
        public void EveryFilter_SelectsOnTheRouter_TheRowsTheLambdaSelectsInMemory()
        {
            var fake = Fake();
            foreach (var filter in Filters())
            {
                var expected = Rows.Where(filter.Compile()).Select(r => r.Id).ToList();
                var actual = fake.LoadList(filter).Select(r => r.Id).ToList();
                CollectionAssert.AreEqual(expected, actual, filter.ToString());
            }
        }

        // ── The other overloads ────────────────────────────────────────────────

        [TestMethod]
        public void LoadSingle_AndLoadSingleOrDefault_TakeAFilter()
        {
            var fake = Fake();
            Assert.AreEqual("*2", fake.LoadSingle<Item>(x => x.Name == "b").Id);
            Assert.AreEqual("*3", fake.LoadSingleOrDefault<Item>(x => x.Mtu > 5000)!.Id);
            Assert.IsNull(fake.LoadSingleOrDefault<Item>(x => x.Name == "z"));
            Assert.ThrowsException<TikNoSuchItemException>(() => fake.LoadSingle<Item>(x => x.Name == "z"));
            Assert.ThrowsException<TikCommandAmbiguousResultException>(() => fake.LoadSingle<Item>(x => x.Disabled == false));
        }

        [TestMethod]
        public void TheAsyncTwins_TakeAFilterAndAToken()
        {
            var fake = Fake();
            using var cts = new CancellationTokenSource();
            CollectionAssert.AreEqual(new[] { "*1", "*3" },
                fake.LoadListAsync<Item>(x => x.Comment != null, cts.Token).GetAwaiter().GetResult().Select(r => r.Id).ToList());
            Assert.AreEqual("*2", fake.LoadSingleAsync<Item>(x => x.Name == "b").GetAwaiter().GetResult().Id);
            Assert.IsNull(fake.LoadSingleOrDefaultAsync<Item>(x => x.Name == "z").GetAwaiter().GetResult());
        }

        [TestMethod]
        public void ARefusedFilter_IsRefusedBeforeTheAsyncLoadStarts()
        {
            var fake = Fake();
            Assert.ThrowsException<ArgumentException>(() => fake.LoadListAsync<Item>(x => x.Name.Value == "a"));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }
    }
}
