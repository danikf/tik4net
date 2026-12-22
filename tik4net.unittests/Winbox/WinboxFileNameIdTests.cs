// WinboxFileNameIdTests.cs — router-free tests for the '**' id RouterOS 7.21+ gives a /file row, and for WinBox native
// reporting and accepting it.
//
// Measured on 7.25.3 and 7.21.5 (2026-12-22): the API and the CLI print a file's .id as "**" + base62 of the bytes
// 10 00 FE 21 <len> <name> — the row's name as an M2 field, key 0xFE0010 (sfe0010, Name), type 0x21 (a string with a
// one-byte length) — and a name over 255 bytes with type 0x20 and a two-byte length. 6.49.21 prints the *HEX handle,
// which native reports too. Native reported the M2 handle (*8020015) on 7.x as well, so a file it read could not be
// addressed by .id over any other transport, and a '**' id read elsewhere named no row over native.

#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;
using tik4net.WinboxNative;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxFileNameIdTests
    {
        // Ids the API printed on 7.25.3 for these names.
        private const string Autosupout = "autosupout.rif";
        private const string AutosupoutId = "**YHreAtYW0Rzfws6wJ5xXOmqd4";
        private const string LongName =
            "t4nlongid-dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd/" +
            "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff.txt";
        private const string LongNameId =
            "**SMAnnEuTCThQGVjEkroIioCxzeXwNnWl6WU442tdqPPw7YTDCCwyoJCpmKRfOFB1YWyeeyzuCzbrQepjWVsH3ndcThbbjH0o8oFeloKTQO20tPAD1Ex7es5ZFOwhR1u3Qyq3kRCERnD9pnhhuGbwYtWYPHY0DvQTHpyIy8fMr4CdL5x1OboRklUTPf6RH9o76hqo8fFPEewqMhJI6XHJgl0QDFuNJMiL7wN5U5jpc0X3Ljq47cJsg4xUt6fCRWKmutZCuKMR1HFp5tzjCCwxDUkwMWCIdmiDguSRA9oIoOu3lL93JDW1TPZcWouRtNvfnJ9Z61CVuuPQ9Dxy9NtPCUfqG3wkVt3xrKmYOs5n34xP49A7HTrAW6A8oU0MX14puwWIefgMn98L0VUZHTw5DUmzFdxs";

        [DataTestMethod]
        [DataRow(Autosupout, AutosupoutId, DisplayName = "a short name")]
        [DataRow("skins", "**NQMkAHLmXTJHX", DisplayName = "five bytes")]
        [DataRow("um5files/PRIVATE/TEMPLATES/vouchers/printable_vouchers.html",
            "**3iNRGotQw5sxZidiaX6CA10YmH8RW8mFQUE0tMiwIhMMgPgOWzHFVWO5QqeTeJAf12ExN86l3Ss8G2AwD3z3LY", DisplayName = "a path")]
        [DataRow(LongName, LongNameId, DisplayName = "over 255 bytes: a two-byte length")]
        public void TheName_FormatsAsTheApisId_AndParsesBack(string name, string id)
        {
            Assert.AreEqual(301, LongName.Length, "the long case must cross 255 bytes");
            Assert.AreEqual(id, WinboxRecordId.FormatName(name));
            Assert.IsTrue(WinboxRecordId.TryParseName(id, out string? parsed));
            Assert.AreEqual(name, parsed);
        }

        [DataTestMethod]
        [DataRow("*8020015", DisplayName = "a handle")]
        [DataRow("**", DisplayName = "no digits")]
        [DataRow("**0", DisplayName = "zero")]
        [DataRow("**a-b", DisplayName = "not base62")]
        [DataRow("**NQMkAHLmXTJH", DisplayName = "a digit short: the length is wrong")]
        [DataRow("autosupout.rif", DisplayName = "a name")]
        [DataRow(null, DisplayName = "null")]
        public void AnythingElse_IsNotANameId(string? text)
        {
            Assert.IsFalse(WinboxRecordId.TryParseName(text, out _));
        }

        [TestMethod]
        public void AHandle_StillParsesAsAHandle_AndANameIdDoesNot()
        {
            Assert.IsTrue(WinboxRecordId.TryParse("*8020015", out int handle));
            Assert.AreEqual(0x8020015, handle);
            Assert.IsFalse(WinboxRecordId.TryParse(AutosupoutId, out _));
        }

        [DataTestMethod]
        [DataRow("/file", "7.21", true)]
        [DataRow("/file", "7.25.3", true)]
        [DataRow("/file", "7.21beta7", true, DisplayName = "a 7.21 beta reads as 7.21")]
        [DataRow("/file", "7.20.8", false)]
        [DataRow("/file", "6.49.21", false)]
        [DataRow("/file", null, false, DisplayName = "an unknown version keeps the handle")]
        [DataRow("/ip/address", "7.25.3", false, DisplayName = "no other path")]
        public void TheIdIsTheName_OnlyWhereTheApiSaysSo(string path, string? version, bool expected)
        {
            Assert.AreEqual(expected, WinboxRecordId.IdIsTheName(path, WinboxNativeConnection.ParseRouterVersion(version)));
        }

        // The Files window of 7.25.3, cut to its name and type.
        private const string FilesWindow =
            "[{name:'Files',title:'Files',c:[" +
            "{name:'File',title:'File',type:'map',path:[ 72 ],nameval:'File Name',c:[" +
              "{name:'File Name',title:'Name',type:'string',id:'s1',width:200}," +
              "{name:'Type',type:'string',id:'s7',ro:1,width:100}]}]}]";

        private static byte[][] FileRow(int id, string name)
            => new[] { M2Message.U32Sys(WinboxM2Protocol.RecordKey.Id, id), M2Message.StringSys(0x1, name), M2Message.StringSys(0x7, "rif") };

        private static NativeConnectionHarness FilesHarness(string version)
        {
            var h = new NativeConnectionHarness(FilesWindow);
            typeof(WinboxNativeConnection).GetField("_routerVersion", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(h.Connection, WinboxNativeConnection.ParseRouterVersion(version));
            h.Answer = req => NativeConnectionHarness.CommandOf(req) == WinboxM2Protocol.Command.GetAll
                ? NativeConnectionHarness.RecordsReply(req, FileRow(0x8020015, Autosupout), FileRow(0x8020026, "skins"))
                : NativeConnectionHarness.ReplyTo(req);
            return h;
        }

        [TestMethod]
        public void OnRouterOs721_AFileReadsWithTheApisId()
        {
            using (var h = FilesHarness("7.25.3"))
            {
                var rows = h.Connection.CreateCommand("/file/print").ExecuteList().ToList();
                CollectionAssert.AreEqual(new[] { AutosupoutId, "**NQMkAHLmXTJHX" },
                    rows.Select(r => r.GetId()).ToArray());
            }
        }

        [TestMethod]
        public void OnRouterOs6_AFileKeepsItsHandle()
        {
            using (var h = FilesHarness("6.49.21"))
            {
                var rows = h.Connection.CreateCommand("/file/print").ExecuteList().ToList();
                Assert.AreEqual("*8020015", rows[0].GetId());
            }
        }

        [TestMethod]
        public void AFilterOnTheApisId_FindsTheRow()
        {
            using (var h = FilesHarness("7.25.3"))
            {
                var rows = h.Connection.CreateCommandAndParameters("/file/print", TikSpecialProperties.Id, AutosupoutId)
                    .ExecuteList().ToList();
                Assert.AreEqual(1, rows.Count);
                Assert.AreEqual(Autosupout, rows[0].GetResponseField("name"));
            }
        }

        [DataTestMethod]
        [DataRow(TikSpecialProperties.Id, DisplayName = ".id")]
        [DataRow("numbers", DisplayName = "numbers")]
        public void ARemoveByTheApisId_RemovesThatRow(string selector)
        {
            using (var h = FilesHarness("7.25.3"))
            {
                h.Connection.CreateCommandAndParameters("/file/remove", selector, AutosupoutId).ExecuteNonQuery();
                var remove = h.RequestsWithCommand(WinboxM2Protocol.Command.Remove).Single();
                Assert.AreEqual(0x8020015L, Convert.ToInt64(remove[WinboxM2Protocol.RecordKey.Id].Value));
            }
        }

        [DataTestMethod]
        [DataRow("7.25.3", true, DisplayName = "7.21+: the API's id")]
        [DataRow("6.49.21", false, DisplayName = "6.x: the handle")]
        public void AnAdd_AnswersWithTheIdTheReadsReport(string version, bool nameId)
        {
            string expected = nameId ? WinboxRecordId.FormatName("t4n.txt") : "*8020099";
            using (var h = FilesHarness(version))
            {
                h.Answer = req => NativeConnectionHarness.CommandOf(req) == WinboxM2Protocol.Command.Add
                    ? NativeConnectionHarness.ReplyTo(req, M2Message.U32Sys(WinboxM2Protocol.RecordKey.Id, 0x8020099))
                    : NativeConnectionHarness.ReplyTo(req);
                string id = h.Connection.CreateCommandAndParameters("/file/add", "name", "t4n.txt").ExecuteScalar();
                Assert.AreEqual(expected, id);
            }
        }

        [TestMethod]
        public void ANameIdNamingNoRow_IsNoSuchItem()
        {
            using (var h = FilesHarness("7.25.3"))
            {
                Assert.ThrowsException<TikNoSuchItemException>(() =>
                    h.Connection.CreateCommandAndParameters("/file/remove", TikSpecialProperties.Id, WinboxRecordId.FormatName("nosuch.txt"))
                        .ExecuteNonQuery());
                Assert.AreEqual(0, h.RequestsWithCommand(WinboxM2Protocol.Command.Remove).Count);
            }
        }
    }
}
