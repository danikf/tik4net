// LoadOrCreateTests.cs — LoadOrCreate / LoadOrCreateAsync: a load, and an add only when nothing matched.
//
// Every case runs the sync form and the async twin and expects the same commands.

#nullable enable

using System;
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
    public class LoadOrCreateTests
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
        }

        [TikEntity("/test/fixed", SupportedOperations = TikEntityOperations.Set)]
        public class FixedItem
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; private set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }
        }

        private const string Print = "/test/item/print ?name=a";

        private static TikFakeConnection Fake(params Item[] rows) => new TikFakeConnection()
            .WithEntities(rows)
            .WithScalarResponse(sent => sent.First() == "/test/item/add", "*9")
            .WithNonQuery(sent => sent.First() == "/test/item/set");

        private static string[] Sent(TikFakeConnection fake) => fake.SentCommands.Select(c => string.Join(" ", c)).ToArray();

        private static async Task<T> Call<T>(TikFakeConnection fake, bool async, Expression<Func<T, bool>> filter, Func<T> create)
            where T : new()
            => async ? await fake.LoadOrCreateAsync(filter, create) : fake.LoadOrCreate(filter, create);

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task AFoundRowIsReturnedAsItIs_AndNothingIsBuiltOrWritten(bool async)
        {
            var fake = Fake(new Item { Name = "a", Comment = "theirs" }.WithId("*1"));
            var row = await Call(fake, async, x => x.Name == "a",
                () => { Assert.Fail("create was called"); return new Item(); });

            Assert.AreEqual("*1", row.Id);
            Assert.AreEqual("theirs", row.Comment);
            CollectionAssert.AreEqual(new[] { Print }, Sent(fake), string.Join("\n", Sent(fake)));
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task AMissingRowIsAdded_AndIsTrackedLikeASavedOne(bool async)
        {
            var fake = Fake();
            int built = 0;
            Item? made = null;
            var row = await Call(fake, async, x => x.Name == "a", () => { built++; return made = new Item { Name = "a", Comment = "ours" }; });

            Assert.AreEqual(1, built);
            Assert.AreSame(made, row);
            Assert.AreEqual("*9", row.Id);

            row.Comment = "changed";
            fake.Save(row);
            CollectionAssert.AreEqual(new[]
            {
                Print,
                "/test/item/add =name=a =comment=ours",
                "/test/item/set =comment=changed =.id=*9",
            }, Sent(fake), string.Join("\n", Sent(fake)));
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task SeveralMatches_AreAmbiguous_AndNothingIsAdded(bool async)
        {
            var fake = Fake(new Item { Name = "a" }.WithId("*1"), new Item { Name = "a" }.WithId("*2"));
            await Assert.ThrowsExceptionAsync<TikCommandAmbiguousResultException>(
                () => Call(fake, async, x => x.Name == "a", () => new Item { Name = "a" }));
            CollectionAssert.AreEqual(new[] { Print }, Sent(fake));
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ARowAddedByAnotherClientInBetween_IsTheRoutersRefusal(bool async)
        {
            // The load saw nothing, the add collides: the refusal reaches the caller, with no second load and no retry.
            var fake = new TikFakeConnection().WithEntities(new Item[0])
                .WithTrap(sent => sent.First() == "/test/item/add", "failure: already have such item");
            await Assert.ThrowsExceptionAsync<TikAlreadyHaveSuchItemException>(
                () => Call(fake, async, x => x.Name == "a", () => new Item { Name = "a" }));
            CollectionAssert.AreEqual(new[] { Print, "/test/item/add =name=a" }, Sent(fake));
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task WhatCannotWork_IsRefusedBeforeAnythingIsSent(bool async)
        {
            // The menu without an add is refused even though the row is there: the call must not work until the row is gone.
            var fixedMenu = new TikFakeConnection().WithEntities(new FixedItem { Name = "a" }.WithId("*1"));
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => Call(fixedMenu, async, x => x.Name == "a", () => new FixedItem { Name = "a" }));
            Assert.AreEqual(0, fixedMenu.SentCommands.Count());

            var fake = Fake();
            await Assert.ThrowsExceptionAsync<ArgumentException>(
                () => Call(fake, async, x => x.Name.Value!.StartsWith("a"), () => new Item { Name = "a" }));
            Assert.AreEqual("filter", (await Assert.ThrowsExceptionAsync<ArgumentNullException>(
                () => Call<Item>(fake, async, null!, () => new Item()))).ParamName);
            Assert.AreEqual("create", (await Assert.ThrowsExceptionAsync<ArgumentNullException>(
                () => Call<Item>(fake, async, x => x.Name == "a", null!))).ParamName);
            Assert.AreEqual(0, fake.SentCommands.Count());
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ACreateThatReturnsNoNewRow_WritesNothing(bool async)
        {
            var fake = Fake();
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Call<Item>(fake, async, x => x.Name == "a", () => null!));
            // With an .id, Save would be an update of the row that has it.
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => Call(fake, async, x => x.Name == "a", () => new Item { Name = "a" }.WithId("*5")));
            CollectionAssert.AreEqual(new[] { Print, Print }, Sent(fake));
        }

        [TestMethod]
        public async Task ACancelledToken_AddsNothing()
        {
            var fake = Fake();
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(async () =>
            {
                try { await fake.LoadOrCreateAsync(x => x.Name == "a", () => new Item { Name = "a" }, new CancellationToken(true)); }
                catch (TaskCanceledException ex) { throw new OperationCanceledException(ex.Message, ex); }
            });
            Assert.IsFalse(Sent(fake).Any(c => c.StartsWith("/test/item/add", StringComparison.Ordinal)));
        }

        [TestMethod]
        public async Task TheNodeSendsWhatTheMapperSends()
        {
            var fake = Fake();
            var node = new TikLinkList<Item>(fake);
            Assert.AreEqual("*9", node.LoadOrCreate(x => x.Name == "a", () => new Item { Name = "a" }).Id);
            Assert.AreEqual("*9", (await node.LoadOrCreateAsync(x => x.Name == "a", () => new Item { Name = "a" }, CancellationToken.None)).Id);
            CollectionAssert.AreEqual(new[] { Print, "/test/item/add =name=a", Print, "/test/item/add =name=a" }, Sent(fake));
        }
    }
}
