// CliWordInjectionTests.cs — what the CLI builder types unquoted cannot change the command line.
//
// A value is quoted by an allow-list (QuoteIfNeeded / QuoteForWhere). A parameter name, a filter name, a proplist
// field and the path are typed as they are, so a name such as 'comment]; /system reboot; :put [x' — one inert word on
// the binary API — would be three commands on the five CLI transports. The builder refuses any such word: a RouterOS
// name is letters, digits, '-', '.' and '_' ('/' inside a field name: 'basic-rates-a/g'), so nothing it refuses could
// have named a menu or a field. A row id is typed bare only when it is '*' and hex digits; anything else is quoted.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Cli;
using tik4net.Connection;

namespace tik4net.unittests.Cli
{
    [TestClass]
    public class CliWordInjectionTests
    {
        private const string Injected = "comment]; /system reboot; :put [x";

        private static IList<ITikCommandParameter> Params(TikCommandParameterFormat format, params (string Name, string Value)[] items)
            => items.Select(i => (ITikCommandParameter)new TikCommandParameter(i.Name, i.Value, format)).ToList();

        [TestMethod]
        public void ANameValueName_WithCommandCharacters_IsRefused()
        {
            var pars = Params(TikCommandParameterFormat.NameValue, (Injected, "x"));
            Assert.ThrowsException<ArgumentException>(() => CliCommandBuilder.BuildAdd("/ip/address/add", pars));
            Assert.ThrowsException<ArgumentException>(() => CliCommandBuilder.BuildNonQuery("/system/identity/set", pars));
            Assert.ThrowsException<ArgumentException>(() =>
                CliCommandBuilder.BuildRowVerb("/ip/address/set", "set", pars));
            Assert.ThrowsException<ArgumentException>(() =>
                CliCommandBuilder.BuildMonitorSnapshot("/interface/monitor-traffic", pars, "once"));
            Assert.ThrowsException<ArgumentException>(() => CliCommandBuilder.BuildOtherVerbRead("/ip/address/find", pars));
        }

        [DataTestMethod]
        [DataRow("comment]; /system reboot; :put [x")]
        [DataRow("-comment]; /system reboot; :put [x")]
        [DataRow(">count) || (true")]
        [DataRow("name\"")]
        [DataRow("na me")]
        [DataRow("$x")]
        public void AFilterName_WithCommandCharacters_IsRefused(string name)
        {
            Assert.ThrowsException<ArgumentException>(() =>
                CliCommandBuilder.BuildWhereClause(Params(TikCommandParameterFormat.Filter, (name, "x"))));
        }

        [DataTestMethod]
        [DataRow("/ip/address]; /system reboot; :put [/print")]
        [DataRow("/ip/add ress/print")]
        [DataRow("/ip/address;/print")]
        [DataRow("/ip/address/print\n/system/reboot")]
        public void APathSegment_WithCommandCharacters_IsRefused(string path)
        {
            Assert.ThrowsException<ArgumentException>(() =>
                CliCommandBuilder.BuildPrint(path, new List<ITikCommandParameter>()));
        }

        [TestMethod]
        public void AProplistField_WithCommandCharacters_IsRefused()
        {
            Assert.ThrowsException<ArgumentException>(() =>
                CliCommandBuilder.BuildPrintExpression("/ip/address/print", new List<ITikCommandParameter>(),
                    proplist: "address," + Injected));
        }

        [TestMethod]
        public void ASingleFieldQuery_WithCommandCharacters_IsRefused()
        {
            Assert.ThrowsException<ArgumentException>(() => CliCommandBuilder.BuildFlagIdQuery("/ip/route/print", Injected));
            Assert.ThrowsException<ArgumentException>(() => CliCommandBuilder.BuildFieldValueQuery("/ip/route/print", Injected));
            Assert.ThrowsException<ArgumentException>(() =>
                CliCommandBuilder.BuildFreeTextQuery("/system/script/print", "*1", Injected));
        }

        [TestMethod]
        public void TheWordsRouterOsUses_AreAccepted()
        {
            var pars = Params(TikCommandParameterFormat.NameValue,
                ("mac-address", "AA:BB:CC:DD:EE:FF"), ("basic-rates-a/g", "6Mbps"), ("tx_power", "1"), ("comment", Injected));
            string text = CliCommandBuilder.BuildAdd("/interface/wireless/add", pars);
            StringAssert.Contains(text, " basic-rates-a/g=");
            // The injected text as a VALUE is quoted, as it always was.
            StringAssert.Contains(text, " comment=\"comment]; /system reboot; :put [x\"");

            string where = CliCommandBuilder.BuildWhereClause(Params(TikCommandParameterFormat.Filter,
                (".id", "*1"), ("-comment", ""), (">mtu", "1500")));
            StringAssert.Contains(where, "!(comment~\".\")");
            StringAssert.Contains(where, "mtu>1500");
            Assert.ThrowsException<ArgumentException>(() => CliCommandBuilder.BuildWhereClause(Params(TikCommandParameterFormat.Filter,
                (">mtu\"]; /system reboot; :put [x", "1500"))));
        }

        [DataTestMethod]
        [DataRow("set")]
        [DataRow("remove")]
        public void ARowId_ThatIsNoId_IsQuotedRatherThanTypedBare(string verb)
        {
            var pars = Params(TikCommandParameterFormat.NameValue, (".id", "*1]; /system reboot; :put [x"));
            string text = CliCommandBuilder.BuildRowVerb("/ip/address/" + verb, verb, pars);
            Assert.AreEqual("/ip address " + verb + " [find where .id=\"*1]; /system reboot; :put [x\""
                + " or name=\"*1]; /system reboot; :put [x\"]", text);
        }

        [TestMethod]
        public void ARowId_IsTypedBare()
        {
            var pars = Params(TikCommandParameterFormat.NameValue, (".id", "*1F"), ("comment", "x"));
            Assert.AreEqual("/ip address set numbers=*1F comment=x",
                CliCommandBuilder.BuildRowVerb("/ip/address/set", "set", pars));
            Assert.AreEqual(":put [/ip address get number=*1F]", CliCommandBuilder.BuildGet("/ip/address/get", "*1F", null));
        }

        [TestMethod]
        public void AGetId_ThatIsNoId_IsQuoted()
        {
            string text = CliCommandBuilder.BuildGet("/ip/address/get", "*1]; /system reboot; :put [x", null);
            Assert.AreEqual(":put [/ip address get number=\"*1]; /system reboot; :put [x\"]", text);
        }
    }
}
