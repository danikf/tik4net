#nullable enable
// TikFieldSurfaceTests.cs — the caller-facing semantics of TikField<T>, settled after the design review of the entity
// value model.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class TikFieldSurfaceTests
    {
        public enum Mode { [TikEnum("no")] No, [TikEnum("yes")] Yes, [TikEnum("auto")] Auto }

        private static TikField<string?> Absent => default;
        private static TikField<string?> PresentNull => (string?)null;
        private static TikField<string?> Unparsed => TikField<string?>.FromWire("word");

        // ── == null means "has no value" ────────────────────────────────

        [TestMethod]
        public void EqualsNull_IsTrueForAbsentAndPresentNull_FalseForUnparsedAndAValue()
        {
            Assert.IsTrue(Absent == null, "V4: an uncommented row is Absent; Where(r => r.Comment == null) must find it");
            Assert.IsTrue(PresentNull == null);
            Assert.IsFalse(Unparsed == null, "the router printed something");
            Assert.IsFalse((TikField<string?>)"x" == null);
            Assert.IsTrue(null == Absent);
            Assert.IsTrue(Unparsed != null);
        }

        [TestMethod]
        public void TwoWrappersCompareStrictly()
        {
            Assert.IsFalse(Absent == PresentNull, "state is part of a TikField's identity");
            Assert.IsTrue((TikField<int?>)5 == (TikField<int?>)5);
        }

        // ── .Value throws on Unparsed ────────────────────────────────────────

        [TestMethod]
        public void Value_OnUnparsed_Throws_WithTheRouterWord()
        {
            var ex = Assert.ThrowsException<TikUnparsedValueException>(() => TikValue<Mode?>.FromWire("false").Value);
            Assert.AreEqual("false", ex.RawValue);
            StringAssert.Contains(ex.Message, "Mode");
        }

        [TestMethod]
        public void Value_OnAbsent_IsNull_TryGetValue_SaysWhetherThereIsOne()
        {
            Assert.IsNull(Absent.Value);
            Assert.IsFalse(Absent.TryGetValue(out _));
            Assert.IsFalse(Unparsed.TryGetValue(out _));
            Assert.IsTrue(((TikField<int?>)7).TryGetValue(out int? seven));
            Assert.AreEqual(7, seven);
            Assert.AreEqual(3, TikField<int?>.FromWire("x").GetValueOrDefault(3));
        }

        [TestMethod]
        public void GetValueOrDefault_IsTheTypesDefaultWithoutAReadableValue_AsNullable()
        {
            // A reference type reads null, a value type its default — the 4.x `bool d = addr.Disabled.GetValueOrDefault();`
            // compiles and behaves as it did.
            Assert.IsNull(Absent.GetValueOrDefault());
            Assert.IsNull(Unparsed.GetValueOrDefault());
            Assert.AreEqual("x", ((TikField<string?>)"x").GetValueOrDefault());

            bool absent = default(TikField<bool?>).GetValueOrDefault();
            bool unparsed = TikField<bool?>.FromWire("maybe").GetValueOrDefault();
            Assert.IsFalse(absent);
            Assert.IsFalse(unparsed);
            Assert.IsTrue(((TikField<bool?>)true).GetValueOrDefault());
            Assert.AreEqual(0, ((TikField<int?>)null).GetValueOrDefault());
            Assert.AreEqual(7, ((TikField<int?>)7).GetValueOrDefault());
        }

        [TestMethod]
        public void GetValueOrDefaultWithAFallback_IsTheFallbackWithoutANonNullValue_AsNullable()
        {
            // Nullable<T>.GetValueOrDefault(T): the fallback for "no value", which an assigned null is too; the result is
            // the non-nullable type, so `string s = rule.Comment.GetValueOrDefault("")` raises no nullable warning.
            string fromAbsent = Absent.GetValueOrDefault("-");
            Assert.AreEqual("-", fromAbsent);
            Assert.AreEqual("-", PresentNull.GetValueOrDefault("-"));
            Assert.AreEqual("-", Unparsed.GetValueOrDefault("-"));
            Assert.AreEqual("x", ((TikField<string?>)"x").GetValueOrDefault("-"));

            int fromNull = ((TikField<int?>)null).GetValueOrDefault(1500);
            Assert.AreEqual(1500, fromNull);
            Assert.AreEqual(1500, default(TikField<int?>).GetValueOrDefault(1500));
            Assert.AreEqual(1500, TikField<int?>.FromWire("x").GetValueOrDefault(1500));
            Assert.AreEqual(9000, ((TikField<int?>)9000).GetValueOrDefault(1500));

            var negated = TikNegatableField<string?>.Not("10.0.0.0/8");
            Assert.AreEqual("10.0.0.0/8", negated.GetValueOrDefault("-"), "a negated value is present");
            Assert.AreEqual("-", default(TikNegatableField<string?>).GetValueOrDefault("-"));
            Assert.AreEqual(5, default(TikNegatableField<int?>).GetValueOrDefault(5));
        }

        [TestMethod]
        public void TwoFieldsCompareState_ButBothNoValuesAreEqNull()
        {
            // The two equalities answer two questions (CC24): `== null` asks "has no value", field == field asks "same
            // state" — an absent field and an assigned null differ to a save, so they differ here.
            Assert.IsTrue(Absent == null && PresentNull == null);
            Assert.IsFalse(Absent == PresentNull);
            Assert.IsTrue(Absent.Value == PresentNull.Value, "their values compare equal");
        }

        // ── FromWire writes a word the enum lacks ────────────────────────────

        [TestMethod]
        public void FromWire_IsSentAsWritten()
        {
            var connection = new TikFakeConnection()
                .WithScalarResponse(cmd => cmd.First() == "/box/add", "*1");

            connection.Save(new TikFieldMapperTests.Box { Name = "b", Mode = TikField<TikFieldMapperTests.Mode?>.FromWire("ec2n155") });

            CollectionAssert.Contains(connection.SentCommands.Single().ToArray(), "=mode=ec2n155");
        }

        // ── Ordering (M-a) ───────────────────────────────────────────────────

        [TestMethod]
        public void OrderBy_Works_AbsentThenUnparsedThenPresent()
        {
            var values = new List<TikField<int?>> { 30, TikField<int?>.FromWire("none"), default, 10, (int?)null };

            var sorted = values.OrderBy(v => v).Select(v => v.ToString()).ToList();

            CollectionAssert.AreEqual(new[] { "", "none", "", "10", "30" }, sorted);
            Assert.AreEqual(TikFieldState.Absent, values.OrderBy(v => v).First().State);
        }

        [TestMethod]
        public void Comparison_IsLifted_FalseWithoutAValue()
        {
            TikField<int?> port = 8080;
            Assert.IsTrue(port > 1024);
            Assert.IsTrue(port <= 8080);
            Assert.IsFalse(default(TikField<int?>) < 5, "Absent has no value to compare");
            Assert.IsFalse(TikField<int?>.FromWire("auto") > 0);
        }

        // ── Display in the router's spelling (M-d) ───────────────────────────

        [TestMethod]
        public void ToString_SpellsTheValueTheRouterWay()
        {
            Assert.AreEqual("auto", ((TikField<Mode?>)Mode.Auto).ToString(), "the enum's word, not its member name");
            Assert.AreEqual("true", ((TikField<bool?>)true).ToString());
            Assert.AreEqual("false", TikValue<Mode?>.FromWire("false").ToString());
            Assert.AreEqual("", Absent.ToString());
            Assert.AreEqual("1.5", ((TikField<double?>)1.5).ToString(), "invariant, whatever the thread's culture");
        }
    }
}
