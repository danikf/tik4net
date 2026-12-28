// TypedFilterOrderingTests.cs — a typed filter's rule, "the router's answer is the lambda's", for ordered values, dates,
// singletons and commands.
//
// The rows are the fake's, which orders a query's values as TikQueryStack does (QueryStackOrderingTests, measured on a
// router). In memory the lambda compares the value types themselves.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;
using tik4net.Objects.TikSystem;
using tik4net.Objects.Tool;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class TypedFilterOrderingTests
    {
        [TikEntity("/test/measured")]
        public class Measured
        {
            public enum Level { [TikEnum("low")] Low, [TikEnum("high")] High }

            [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
            public string? Id { get; private set; }

            [TikProperty("name")]
            public TikField<string?> Name { get; set; }

            [TikProperty("timeout")]
            public TikField<TikDuration?> Timeout { get; set; }

            [TikProperty("rate")]
            public TikField<TikDataRate?> Rate { get; set; }

            [TikProperty("pair")]
            public TikField<TikRatePair?> Pair { get; set; }

            [TikProperty("at")]
            public TikField<DateTime?> At { get; set; }

            [TikProperty("level")]
            public TikField<Level?> Severity { get; set; }

            [TikProperty("disabled")]
            public TikField<bool?> Disabled { get; set; }
        }

        private static readonly DateTime Day = new DateTime(2026, 10, 1);

        private static readonly Measured[] Rows =
        {
            new Measured { Timeout = (TikDuration)TimeSpan.FromSeconds(25), Rate = TikDataRate.FromValue(900_000), At = Day.AddDays(-40) }.WithId("*1"),
            new Measured { Timeout = (TikDuration)TimeSpan.FromMinutes(1), Rate = TikDataRate.FromValue(1_000_000), At = Day }.WithId("*2"),
            new Measured { Timeout = (TikDuration)TimeSpan.FromDays(1), Rate = TikDataRate.FromValue(10_000_000), At = Day.AddHours(5) }.WithId("*3"),
            new Measured { Timeout = TikDuration.FromSpecial(TikDurationSpecial.None), Rate = TikDataRate.FromSpecial(TikDataRateSpecial.Unlimited) }.WithId("*4"),
            new Measured().WithId("*5"),
        };

        private static IEnumerable<Expression<Func<Measured, bool>>> Filters()
        {
            TikDuration minute = TimeSpan.FromMinutes(1), none = TikDuration.FromSpecial(TikDurationSpecial.None);
            TikDataRate mega = 1_000_000;
            DateTime half = Day.AddMilliseconds(500);
            yield return x => x.Timeout > minute;
            yield return x => x.Timeout >= minute;
            yield return x => x.Timeout < minute;
            yield return x => x.Timeout <= minute;
            yield return x => x.Timeout < none;
            yield return x => x.Timeout > none;
            yield return x => x.Rate > mega;
            yield return x => x.Rate <= mega;
            yield return x => x.At > Day;
            yield return x => x.At >= Day;
            yield return x => x.At < Day;
            yield return x => x.At <= Day;
            yield return x => x.At == Day;
            yield return x => x.At != Day;
            yield return x => x.At == Day.AddHours(5);
            // Between two seconds: the router prints whole ones, so nothing equals it and the ordering still holds.
            yield return x => x.At > half;
            yield return x => x.At >= half;
            yield return x => x.At < half;
            yield return x => x.At == half;
            yield return x => x.At != half;
        }

        [TestMethod]
        public void AnOrderedFilter_SelectsOnTheRouter_TheRowsTheLambdaSelectsInMemory()
        {
            var fake = new TikFakeConnection().WithEntities(Rows);
            foreach (var filter in Filters())
            {
                var expected = Rows.Where(filter.Compile()).Select(r => r.Id).ToList();
                var actual = fake.LoadList(filter).Select(r => r.Id).ToList();
                CollectionAssert.AreEqual(expected, actual, filter + ": " + string.Join(",", actual));
            }
        }

        private static string[] WordsOf<TEntity>(Expression<Func<TEntity, bool>> filter) where TEntity : new()
        {
            var fake = new TikFakeConnection().WithEntities(new TEntity[0]);
            fake.LoadList(filter);
            return fake.SentCommands.Single().Where(row => row.StartsWith("?", StringComparison.Ordinal)).ToArray();
        }

        // RouterOS 7 compares a date in a query by the text it prints, which is the ISO one, and RouterOS 6 by its own.
        [TestMethod]
        public void ADate_IsSpelledAsTheRouterPrintsIt()
        {
            var at = new DateTime(2026, 8, 14, 23, 41, 11);
            CollectionAssert.AreEqual(new[] { "?>at=2026-08-14 23:41:11" }, WordsOf<Measured>(x => x.At > at));
            CollectionAssert.AreEqual(new[] { "?at=2026-08-14 23:41:11", "?at=aug/14/2026 23:41:11", "?#|" }, WordsOf<Measured>(x => x.At == at));
        }

        private static void AssertRefused<TEntity>(Expression<Func<TEntity, bool>> filter, string because) where TEntity : new()
        {
            var fake = new TikFakeConnection().WithEntities(new TEntity());
            var ex = Assert.ThrowsException<ArgumentException>(() => fake.LoadList(filter), filter.ToString());
            Assert.AreEqual("filter", ex.ParamName);
            StringAssert.Contains(ex.Message, because);
            Assert.AreEqual(0, fake.SentCommands.Count, "nothing is sent for a refused filter");
        }

        [TestMethod]
        public void AnOrderingOfAFieldWithoutAnOrder_IsRefused()
        {
            // string's own operators do not exist; the field's take one.
            AssertRefused<Measured>(x => x.Name > "a", "no order");
            AssertRefused<Measured>(x => x.Name <= "a", "no order");
            AssertRefused<Measured>(x => x.Pair < new TikRatePair(1, 2), "no order");
            AssertRefused<Measured>(x => x.Severity > Measured.Level.Low, "no order");
            AssertRefused<Measured>(x => x.Disabled > false, "no order");
        }

        [TestMethod]
        public void AFilterOnASingleton_IsRefused_WhateverItSays()
        {
            AssertRefused<SystemResource>(x => x.Version == "1.2.3", "one row");
            AssertRefused<SystemResource>(x => false, "one row");
            AssertRefused<SystemResource>(x => true, "one row");
        }

        [TestMethod]
        public void AFilterOnACommand_IsRefused()
            => AssertRefused<ToolPing>(x => x.Host == "127.0.0.1", "/ping");

        [TestMethod]
        public void ALoadOfASingletonWithoutAFilter_IsNotTouched()
            => Assert.AreEqual("7.25.3", new TikFakeConnection().WithEntities(new SystemResource().WithValue("version", "7.25.3"))
                .LoadSingle<SystemResource>().Version.Value);

        // ── Refused at the call, in every async form ───────────────────────────

        [TestMethod]
        public void ARefusedArgument_IsRefusedAtTheCall_InEveryAsyncOverload()
        {
            var fake = new TikFakeConnection().WithEntities(Rows);
            var token = CancellationToken.None;
            void Throws(Func<Task> call) => Assert.ThrowsException<ArgumentException>(() => { _ = call(); });

            Throws(() => fake.LoadListAsync<Measured>(x => x.Name.Value == "a"));
            Throws(() => fake.LoadListAsync<Measured>(x => x.Name.Value == "a", x => x.Name));
            Throws(() => fake.LoadListAsync<Measured>(x => x.Name.Value == "a", token, x => x.Name));
            Throws(() => fake.LoadListAsync<Measured>(x => x.Name == "a", x => x.Name.Value));
            Throws(() => fake.LoadAllAsync<Measured>(x => x.Name.Value));
            Throws(() => fake.LoadAllAsync<Measured>(token, x => x.Name.Value));
            Throws(() => fake.LoadSingleAsync<Measured>(x => x.Name.Value == "a"));
            Throws(() => fake.LoadSingleOrDefaultAsync<Measured>(x => x.Name.Value == "a"));
            Throws(() => fake.LoadOrCreateAsync<Measured>(x => x.Name.Value == "a", () => new Measured()));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        // ── The value types themselves ─────────────────────────────────────────

        [TestMethod]
        public void RowsSortByADuration_AndByARate()
        {
            var shuffled = new[] { Rows[3], Rows[2], Rows[0], Rows[1] };
            CollectionAssert.AreEqual(new[] { "*1", "*2", "*3", "*4" }, shuffled.OrderBy(x => x.Timeout).Select(x => x.Id).ToList());
            CollectionAssert.AreEqual(new[] { "*1", "*2", "*3", "*4" }, shuffled.OrderBy(x => x.Rate).Select(x => x.Id).ToList());
        }

        // ── tcp-flags after a load that did not choose it ──────────────────────

        private static TikFakeConnection FirewallFake() => new TikFakeConnection()
            .WithEntities(new FirewallFilter { TcpFlags = TikValueList<TikNegatableValue<FirewallTcpFlag>>.Parse("syn,!ack"), Comment = "c" }.WithId("*1"))
            .WithNonQuery(rows => rows.First().EndsWith("/set", StringComparison.Ordinal));

        [TestMethod]
        public void TcpFlags_NotAmongTheChosenFields_NamingOneHalf_IsRefused()
        {
            var fake = FirewallFake();
            var rule = fake.LoadAll<FirewallFilter>(x => x.Comment).Single();
            rule.TcpFlags = TikValueList<TikNegatableValue<FirewallTcpFlag>>.Parse("!fin");

            var ex = Assert.ThrowsException<InvalidOperationException>(() => fake.Save(rule));
            StringAssert.Contains(ex.Message, "tcp-flags");
            StringAssert.Contains(ex.Message, "did not load");
            Assert.IsFalse(fake.SentCommands.Any(c => c[0].EndsWith("/set", StringComparison.Ordinal)), "nothing was written");
        }

        [TestMethod]
        public void TcpFlags_NotAmongTheChosenFields_NamingBothHalves_IsWritten()
        {
            var fake = FirewallFake();
            var rule = fake.LoadAll<FirewallFilter>(x => x.Comment).Single();
            rule.TcpFlags = TikValueList<TikNegatableValue<FirewallTcpFlag>>.Parse("fin,!rst");
            fake.Save(rule);
            CollectionAssert.Contains(fake.SentCommands.Last(), "=tcp-flags=fin,!rst");
        }

        [TestMethod]
        public void TcpFlags_LoadedAsAbsent_IsWritten()
        {
            var fake = new TikFakeConnection().WithEntities(new FirewallFilter { Comment = "c" }.WithId("*1"))
                .WithNonQuery(rows => rows.First().EndsWith("/set", StringComparison.Ordinal));
            var rule = fake.LoadAll<FirewallFilter>(x => x.Comment, x => x.TcpFlags).Single();
            rule.TcpFlags = TikValueList<TikNegatableValue<FirewallTcpFlag>>.Parse("!fin");
            fake.Save(rule);
            CollectionAssert.Contains(fake.SentCommands.Last(), "=tcp-flags=!fin");
        }
    }
}
