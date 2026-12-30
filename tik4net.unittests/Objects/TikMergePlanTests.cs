#nullable enable
// TikMergePlanTests.cs — the plan of a TikListMerge: what it says, that what is sent is what it said, and the check
// that the router still holds what it was made from.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class TikMergePlanTests
    {
        [TikEntity("/box", IsOrdered = true)]
        public class Rule
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; private set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }

            [TikProperty("comment")]
            public TikField<string?> Comment { get; set; }

            [TikProperty("port")]
            public TikField<int?> Port { get; set; }

            [TikProperty("secret", IsSensitive = true)]
            public TikField<string?> Secret { get; set; }

            [TikProperty("note")]
            public TikField<string?> Note { get; set; }
        }

        [TikEntity("/bag")]
        public class Item
        {
            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; private set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }

            [TikProperty("comment")]
            public TikField<string?> Comment { get; set; }
        }

        private static (FakeRouterTable<T> Table, TikFakeConnection Connection) Router<T>(params T[] rows) where T : new()
        {
            var table = new FakeRouterTable<T>().Seed(rows);
            return (table, table.AttachTo(new TikFakeConnection()));
        }

        private static TikListMerge<Rule> Merge(ITikConnection connection, IEnumerable<Rule> expected, IEnumerable<Rule> original)
            => connection.CreateMerge(expected, original).WithKey(r => r.Name.ToString())
                .Field(r => r.Name).Field(r => r.Comment).Field(r => r.Port).Field(r => r.Secret);

        private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);

        private static string[] Names(FakeRouterTable<Rule> table, ITikConnection connection)
            => table.Load(connection).Select(r => r.Name.ToString()).ToArray();

        // --- What a plan says ---

        [TestMethod]
        public void ToString_ShowsEveryRowAndField()
        {
            var (table, connection) = Router(new Rule { Name = "old", Port = 1 },
                new Rule { Name = "web", Port = 80, Comment = "temp" }, new Rule { Name = "vpn" }, new Rule { Name = "drop" });
            var expected = new[]
            {
                new Rule { Name = "vpn" }, new Rule { Name = "web", Port = 443 },
                new Rule { Name = "dns", Port = 53 }, new Rule { Name = "drop" },
            };

            var plan = Merge(connection, expected, table.Load(connection)).CreatePlan();

            Assert.AreEqual(Lines(
                "/box: 1 delete, 1 update, 1 insert, 1 move",
                "- delete \"old\" (*1)",
                "    name: \"old\"",
                "    port: \"1\"",
                "~ update \"web\" (*2)",
                "    comment: \"temp\" -> (unset)",
                "    port: \"80\" -> \"443\"",
                "+ insert \"dns\" before \"drop\"",
                "    name: \"dns\"",
                "    port: \"53\"",
                "> move \"web\" (*2) before \"dns\""), plan.ToString());
            Assert.AreEqual(0, table.AppliedCommands.Count);
        }

        [TestMethod]
        public void Changes_CarryTheRowsAndTheValues()
        {
            var (table, connection) = Router(new Rule { Name = "a", Port = 80, Comment = "same" });
            var original = table.Load(connection);
            var expected = new Rule { Name = "a", Port = 443, Comment = "same" };

            var change = Merge(connection, new[] { expected }, original).CreatePlan().Changes.Single();

            Assert.AreEqual(TikMergeChangeKind.Update, change.Kind);
            Assert.AreEqual("a", change.Key);
            Assert.AreEqual("*1", change.Id);
            Assert.AreSame(original[0], change.Original);
            Assert.AreSame(expected, change.Expected);
            var field = change.Fields.Single();
            Assert.AreEqual("port", field.FieldName);
            Assert.AreEqual("Port", field.PropertyName);
            Assert.AreEqual("80", field.OldValue);
            Assert.AreEqual("443", field.NewValue);
        }

        [TestMethod]
        public void NothingToDo_SaysSo()
        {
            var (table, connection) = Router(new Rule { Name = "a" });

            var plan = Merge(connection, new[] { new Rule { Name = "a" } }, table.Load(connection)).CreatePlan();

            Assert.IsFalse(plan.HasChanges);
            Assert.AreEqual(0, plan.Changes.Count);
            Assert.AreEqual("/box: no changes", plan.ToString());
            Assert.AreEqual(1, plan.Apply().Count());
            Assert.AreEqual(0, table.AppliedCommands.Count);
        }

        [TestMethod]
        public void ASecret_IsMaskedInTheText_AndFlaggedInTheChange()
        {
            var (table, connection) = Router(new Rule { Name = "a", Secret = "oldpw" });

            var plan = Merge(connection, new[] { new Rule { Name = "a", Secret = "newpw" }, new Rule { Name = "b", Secret = "addpw" } },
                table.Load(connection)).CreatePlan();

            StringAssert.Contains(plan.ToString(), "secret: *** -> ***");
            Assert.IsFalse(plan.ToString().Contains("pw\""), plan.ToString());
            var field = plan.Changes.Single(c => c.Kind == TikMergeChangeKind.Update).Fields.Single();
            Assert.IsTrue(field.IsSensitive);
            Assert.AreEqual("newpw", field.NewValue);
        }

        [TestMethod]
        public void ALineBreakOrAQuote_StaysOnOneLine()
        {
            var (table, connection) = Router(new Rule { Name = "a" });

            var plan = Merge(connection, new[] { new Rule { Name = "a", Comment = "x\r\n\"y\"" } }, table.Load(connection)).CreatePlan();

            StringAssert.Contains(plan.ToString(), "comment: (unset) -> \"x\\r\\n\\\"y\\\"\"");
        }

        [TestMethod]
        public void AVetoedOperation_IsNotInThePlan()
        {
            var (table, connection) = Router(new Rule { Name = "a" });

            var plan = Merge(connection, new Rule[0], table.Load(connection))
                .WithOperationFilter((operation, o, n) => operation != TikListMerge<Rule>.MergeOperation.Delete).CreatePlan();

            Assert.IsFalse(plan.HasChanges);
        }

        // --- What is sent is what the plan said ---

        [TestMethod]
        public void Apply_LeavesTheRouterAsExpected_AndTheNextPlanIsEmpty()
        {
            foreach (bool async in new[] { false, true })
            {
                var (table, connection) = Router(new Rule { Name = "old" }, new Rule { Name = "b", Port = 1 }, new Rule { Name = "a" });
                var expected = new[] { new Rule { Name = "a" }, new Rule { Name = "n" }, new Rule { Name = "b", Port = 2 } };
                var plan = Merge(connection, expected, table.Load(connection)).CreatePlan();

                var result = (async ? plan.ApplyAsync(true).GetAwaiter().GetResult() : plan.Apply(true)).ToList();

                CollectionAssert.AreEqual(new[] { "a", "n", "b" }, Names(table, connection));
                Assert.AreEqual(plan.Changes.Count, table.AppliedCommands.Count, string.Join(" / ", table.AppliedCommands));
                Assert.AreSame(expected[1], result[1]);
                Assert.AreEqual("*4", expected[1].Id);
                Assert.IsFalse(Merge(connection, expected, table.Load(connection)).CreatePlan().HasChanges);
            }
        }

        [TestMethod]
        public void AnUpdate_SendsOnlyTheFieldsThatDiffer()
        {
            // Somebody changed the comment after the load: sending it back would undo that.
            var (table, connection) = Router(new Rule { Name = "a", Port = 80, Comment = "c" });
            var original = table.Load(connection);

            Merge(connection, new[] { new Rule { Name = "a", Port = 443, Comment = "c" } }, original).Save();

            Assert.AreEqual("/box/set =port=443 =.id=*1", table.AppliedCommands.Single());
        }

        [TestMethod]
        public void EntitiesChangedAfterThePlan_AreSentAsPlanned()
        {
            var (table, connection) = Router(new Rule { Name = "a", Port = 80 });
            var update = new Rule { Name = "a", Port = 443 };
            var insert = new Rule { Name = "n", Port = 1 };
            var plan = Merge(connection, new[] { update, insert }, table.Load(connection)).CreatePlan();
            string shown = plan.ToString();

            update.Port = 9;
            insert.Port = 9;
            plan.Apply();

            Assert.AreEqual(shown, plan.ToString());
            CollectionAssert.AreEqual(new[] { "443", "1" }, table.Load(connection).Select(r => r.Port.ToString()).ToArray());
            // The caller's later change of the inserted row is still a change.
            connection.Save(insert);
            StringAssert.Contains(table.AppliedCommands.Last(), "=port=9");
        }

        [TestMethod]
        public void AnExpectedRowWithAnIdOfAnotherRouter_IsInserted()
        {
            var (otherTable, other) = Router(new Item { Name = "x" });
            var (table, connection) = Router(new Item { Name = "keep" });

            connection.CreateMerge(table.Load(connection).Concat(otherTable.Load(other)).ToList(), table.Load(connection))
                .WithKey(r => r.Name.ToString()).Field(r => r.Name).Save();

            CollectionAssert.AreEqual(new[] { "keep", "x" }, table.Load(connection).Select(r => r.Name.ToString()).ToArray());
        }

        [TestMethod]
        public void APlan_IsAppliedOnce()
        {
            var (table, connection) = Router(new Rule { Name = "a" });
            var plan = Merge(connection, new[] { new Rule { Name = "a" }, new Rule { Name = "n" } }, table.Load(connection)).CreatePlan();
            plan.Apply();

            Assert.ThrowsException<InvalidOperationException>(() => plan.Apply());
            Assert.ThrowsException<InvalidOperationException>(() => plan.ApplyAsync().GetAwaiter().GetResult());
            Assert.AreEqual(plan.Changes.Count, table.AppliedCommands.Count);
        }

        [TestMethod]
        public void CreatePlanAsync_IsTheSamePlan_AndHonoursTheToken()
        {
            var (table, connection) = Router(new Rule { Name = "a", Port = 1 });
            var merge = Merge(connection, new[] { new Rule { Name = "a", Port = 2 } }, table.Load(connection));

            Assert.AreEqual(merge.CreatePlan().ToString(), merge.CreatePlanAsync().GetAwaiter().GetResult().ToString());
            Assert.ThrowsException<OperationCanceledException>(
                () => merge.CreatePlanAsync(new CancellationToken(true)).GetAwaiter().GetResult());
        }

        [TestMethod]
        public void TheLogCallbacks_RunWhenThePlanIsApplied()
        {
            var (table, connection) = Router(new Rule { Name = "a" }, new Rule { Name = "b" });
            var log = new List<string>();
            var inserted = new Rule { Name = "n" };
            var plan = Merge(connection, new[] { new Rule { Name = "b" }, new Rule { Name = "a" }, inserted }, table.Load(connection))
                .WithDmlLogCallback((operation, o, n) => { log.Add(operation.ToString()); Assert.AreSame(inserted, n); })
                .WithMoveLogCallback((row, from, to) => log.Add("Move")).CreatePlan();
            Assert.AreEqual(0, log.Count);

            plan.Apply();

            CollectionAssert.AreEqual(plan.Changes.Select(c => c.Kind.ToString()).ToArray(), log);
        }

        // --- verifyUnchanged ---

        private static void Conflicts(Action<FakeRouterTable<Rule>, TikFakeConnection> meanwhile, string expectedConflict)
        {
            foreach (bool async in new[] { false, true })
            {
                var (table, connection) = Router(new Rule { Name = "a", Port = 1, Secret = "s1" }, new Rule { Name = "b" }, new Rule { Name = "gone" });
                var expected = new[] { new Rule { Name = "b" }, new Rule { Name = "a", Port = 2, Secret = "s2" } };
                var plan = Merge(connection, expected, table.Load(connection)).CreatePlan();
                meanwhile(table, connection);
                table.AppliedCommands.Clear();

                var ex = Assert.ThrowsException<TikMergeConflictException>(() =>
                {
                    if (async)
                        plan.ApplyAsync(true).GetAwaiter().GetResult();
                    else
                        plan.Apply(true);
                });

                CollectionAssert.AreEqual(new[] { expectedConflict }, ex.Conflicts.ToArray());
                StringAssert.Contains(ex.Message, expectedConflict);
                Assert.AreEqual(0, table.AppliedCommands.Count);
            }
        }

        private static Rule Load(FakeRouterTable<Rule> table, ITikConnection connection, string name)
            => table.Load(connection).Single(r => r.Name.ToString() == name);

        [TestMethod]
        public void Verify_AChangedField_IsAConflict()
            => Conflicts((table, connection) => { var row = Load(table, connection, "a"); row.Port = 7; connection.Save(row); },
                "\"a\" (*1) port was \"1\" and is \"7\"");

        [TestMethod]
        public void Verify_AChangedSecret_IsAConflict_AndMasked()
            => Conflicts((table, connection) => { var row = Load(table, connection, "a"); row.Secret = "leak"; connection.Save(row); },
                "\"a\" (*1) secret was *** and is ***");

        [TestMethod]
        public void Verify_AMissingRow_IsAConflict()
            => Conflicts((table, connection) => connection.Delete(Load(table, connection, "gone")), "\"gone\" (*3) is gone");

        [TestMethod]
        public void Verify_ARenamedRow_IsAConflict()
            => Conflicts((table, connection) => { var row = Load(table, connection, "gone"); row.Name = "mine"; connection.Save(row); },
                "\"gone\" (*3) now has the key \"mine\"");

        [TestMethod]
        public void Verify_AnotherOrder_IsAConflict()
            => Conflicts((table, connection) => connection.Move(Load(table, connection, "b"), Load(table, connection, "a")),
                "the rows are in another order");

        [TestMethod]
        public void Verify_AChangeThePlanDoesNotTouch_IsNotAConflict_AndIsKept()
        {
            var (table, connection) = Router(new Rule { Name = "a", Port = 1 }, new Rule { Name = "other" });
            var plan = Merge(connection, new[] { new Rule { Name = "a", Port = 2 } },
                table.Load(connection).Where(r => r.Name.ToString() == "a").ToList()).CreatePlan();
            var row = Load(table, connection, "a");
            row.Comment = "by hand";
            connection.Save(row);
            connection.Delete(Load(table, connection, "other"));

            plan.Apply(verifyUnchanged: true);

            Assert.AreEqual("by hand", Load(table, connection, "a").Comment.ToString());
            Assert.AreEqual("2", Load(table, connection, "a").Port.ToString());
        }

        [TestMethod]
        public void Verify_ReadsOnlyTheRowsThePlanDependsOn()
        {
            var (table, connection) = Router(Enumerable.Range(1, 60).Select(i => new Rule { Name = "r" + i, Port = 1 }).ToArray());
            string[] VerifyRead(int rows)
            {
                var original = table.Load(connection).Take(rows).ToList();
                var plan = Merge(connection, original.Select(r => new Rule { Name = r.Name, Port = r.Port.Value + 1 }).ToList(), original).CreatePlan();
                int before = connection.SentCommands.Count();
                plan.Apply(true);
                return connection.SentCommands.Skip(before).First().ToArray();
            }

            CollectionAssert.IsSubsetOf(new[] { "?.id=*1", "?.id=*2", "?.id=*3", "?#|" }, VerifyRead(3));
            Assert.AreEqual(2, VerifyRead(3).Count(w => w == "?#|"));
            Assert.IsFalse(VerifyRead(60).Any(w => w.StartsWith("?")));
        }

        [TestMethod]
        public void AfterAConflict_ThePlanWasNotApplied()
        {
            var (table, connection) = Router(new Rule { Name = "a", Port = 1 });
            var plan = Merge(connection, new[] { new Rule { Name = "a", Port = 2 } }, table.Load(connection)).CreatePlan();
            var row = Load(table, connection, "a");
            row.Port = 7;
            connection.Save(row);
            Assert.ThrowsException<TikMergeConflictException>(() => plan.Apply(true));

            row.Port = 1;
            connection.Save(row);
            plan.Apply(true);

            Assert.AreEqual("2", Load(table, connection, "a").Port.ToString());
        }
    }
}
