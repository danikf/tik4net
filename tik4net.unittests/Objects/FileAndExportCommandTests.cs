#nullable enable
// FileAndExportCommandTests.cs — DownloadFile / UploadFile over a script and Export / ExportToFile, each through its mapper
// helper and through its TikLink node. The WinBox native transfer is in Winbox/WinboxFileTransferTests.cs.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.TikSystem;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class FileAndExportCommandTests
    {
        // Answers the n-th script with the n-th output; the last one repeats.
        private static TikFakeConnection Scripts(params string[] outputs)
        {
            var fake = new TikFakeConnection();
            for (int i = 0; i < outputs.Length; i++)
            {
                int index = i;
                fake.WithResponse(r => r.First() == "/execute" && Math.Min(Sent(fake) - 1, outputs.Length - 1) == index, new ITikSentence[]
                {
                    new TikFakeDoneSentence(new Dictionary<string, string> { ["ret"] = outputs[index] }),
                });
            }
            return fake.WithResponse(r => true, new ITikSentence[] { new TikFakeDoneSentence() });
        }

        private static int Sent(TikFakeConnection fake) => fake.SentCommands.Count(c => c[0] == "/execute");

        private static string ScriptOf(TikFakeConnection fake, int index)
            => fake.SentCommands[index].Single(w => w.StartsWith("=script=", StringComparison.Ordinal)).Substring("=script=".Length);

        private static byte[] Bytes(int length) => Enumerable.Range(0, length).Select(i => (byte)i).ToArray();

        // ── Download ─────────────────────────────────────────────────────────

        [TestMethod]
        public void ADownload_ReadsUntilAShortChunk()
        {
            var file = Bytes(24576 + 5);
            var fake = Scripts(Convert.ToBase64String(file, 0, 24576), Convert.ToBase64String(file, 24576, 5));

            CollectionAssert.AreEqual(file, fake.DownloadFile("a.backup"));

            Assert.AreEqual(2, fake.SentCommands.Count);
            StringAssert.Contains(ScriptOf(fake, 0), "/file/read file=\"a.backup\" offset=0 chunk-size=24576");
            StringAssert.Contains(ScriptOf(fake, 1), "offset=24576 ");
        }

        [TestMethod]
        public void AnEmptyFile_IsAnEmptyArray()
            => Assert.AreEqual(0, Scripts("").Link.File.Download("a.txt").Length);

        [TestMethod]
        public void TheName_IsQuotedInTheScript()
        {
            var fake = Scripts("");
            fake.DownloadFile("a\"]; /system/reboot; $x");
            StringAssert.Contains(ScriptOf(fake, 0), "file=\"a\\\"]; /system/reboot; \\$x\" offset");
        }

        [TestMethod]
        public void AFileJustWritten_IsWaitedFor()
        {
            var fake = Scripts("failure: no such file", Convert.ToBase64String(Bytes(3)));
            CollectionAssert.AreEqual(Bytes(3), fake.DownloadFileAsync("a.txt").GetAwaiter().GetResult());
        }

        [DataTestMethod]
        [DataRow("failure: no such file")]
        [DataRow("input does not match any value of file (/file/read (file); line 1)")]
        public void AMissingFile_IsNoSuchItem(string output)
        {
            var ex = Assert.ThrowsException<TikNoSuchItemException>(() => Scripts(output).DownloadFile("a.txt"));
            Assert.AreEqual("/file/read", ex.Command.CommandText);
        }

        [TestMethod]
        public void AnyOtherOutput_IsTheRoutersRefusal()
        {
            var ex = Assert.ThrowsException<TikCommandTrapException>(() => Scripts("read failed").DownloadFile("a.txt"));
            StringAssert.Contains(ex.Message, "read failed");
        }

        [DataTestMethod]
        [DataRow(true, typeof(TikCommandTrapException))]
        [DataRow(false, typeof(TikNoSuchItemException))]   // the router's answer for a file in a directory that does not exist
        public void NotEnoughPermissions_IsAMissingFile_WhenFileDoesNotListIt(bool listed, Type expected)
        {
            var rows = new List<ITikSentence>();
            if (listed)
                rows.Add(new TikFakeReSentence(new Dictionary<string, string> { [".id"] = "*8020015", ["type"] = ".txt file" }));
            rows.Add(new TikFakeDoneSentence());
            var fake = new TikFakeConnection()
                .WithResponse(r => r.First() == "/file/print", rows.ToArray())
                .WithResponse(r => r.First() == "/execute", new ITikSentence[]
                {
                    new TikFakeDoneSentence(new Dictionary<string, string> { ["ret"] = "not enough permissions (9)" }),
                });
            try { fake.DownloadFile("a/b.txt"); }
            catch (TikCommandTrapException ex) { Assert.AreEqual(expected, ex.GetType()); return; }
            Assert.Fail("the download has to throw");
        }

        // ── Upload ───────────────────────────────────────────────────────────

        [TestMethod]
        public void AnUpload_CreatesThenAppends()
        {
            var file = Bytes(60000);
            var fake = Scripts("ok");

            fake.UploadFile("a.bin", file);

            Assert.AreEqual(3, fake.SentCommands.Count);
            StringAssert.Contains(ScriptOf(fake, 0), "/file/add name=$n contents=$c");
            StringAssert.Contains(ScriptOf(fake, 0), Convert.ToBase64String(file, 0, 24576));
            // The third chunk follows 49152 bytes, which take two reads.
            StringAssert.Contains(ScriptOf(fake, 2), "offset=0 chunk-size=32768");
            StringAssert.Contains(ScriptOf(fake, 2), "offset=32768 chunk-size=32768");
            StringAssert.Contains(ScriptOf(fake, 2), Convert.ToBase64String(file, 49152, 60000 - 49152));
            Assert.IsTrue(fake.SentCommands.All(c => c.Sum(w => w.Length) < 65535), "the API drops a connection that sends a longer word");
        }

        [TestMethod]
        public void AnEmptyUpload_StillCreatesTheFile()
        {
            var fake = Scripts("ok");
            fake.Link.File.Upload("a.txt", new byte[0]);
            Assert.AreEqual(1, fake.SentCommands.Count);
        }

        [TestMethod]
        public void AnUploadTheRouterRefuses_Throws()
        {
            var ex = Assert.ThrowsException<TikCommandTrapException>(
                () => Scripts("failure: not enough space").UploadFile("a.txt", Bytes(1)));
            Assert.AreEqual("failure: not enough space", ex.Message);
            Assert.AreEqual("/file/add", ex.Command.CommandText);
        }

        [TestMethod]
        public void WhatNoRouterTakes_IsRefused_AndNothingIsSent()
        {
            var fake = Scripts("ok");
            Assert.ThrowsException<ArgumentException>(() => fake.UploadFile("a.bin", new byte[FileConnectionExtensions.MaxScriptUploadSize + 1]));
            Assert.ThrowsException<ArgumentNullException>(() => fake.UploadFile("a.bin", null!));
            Assert.ThrowsException<ArgumentException>(() => fake.UploadFile("", Bytes(1)));
            Assert.ThrowsException<ArgumentException>(() => fake.DownloadFile(""));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        // ── Rows: delete, rename, directories ────────────────────────────────

        private static TikFakeConnection Listing(string type)
            => new TikFakeConnection()
                .WithResponse(r => r.First() == "/file/print", new ITikSentence[]
                {
                    new TikFakeReSentence(new Dictionary<string, string> { [".id"] = "*8020015", ["type"] = type }),
                    new TikFakeDoneSentence(),
                })
                .WithResponse(r => true, new ITikSentence[] { new TikFakeDoneSentence() });

        [TestMethod]
        public void DeleteAndRename_AddressTheRowFoundByItsName()
        {
            var fake = Listing(".txt file");
            fake.DeleteFile("a.txt");
            fake.Link.File.Rename("a.txt", "old/b.txt");
            fake.Link.File.DeleteAsync("a.txt").GetAwaiter().GetResult();

            CollectionAssert.Contains(fake.SentCommands[0], "?name=a.txt");
            CollectionAssert.AreEqual(new[] { "/file/remove", "=.id=*8020015" }, fake.SentCommands[1]);
            CollectionAssert.AreEqual(new[] { "/file/set", "=.id=*8020015", "=name=old/b.txt" }, fake.SentCommands[3]);
            CollectionAssert.AreEqual(new[] { "/file/remove", "=.id=*8020015" }, fake.SentCommands[5]);
        }

        [TestMethod]
        public void Directories_AreCreatedAndDeletedByName()
        {
            var fake = Listing("directory");
            fake.CreateDirectory("a/b");
            fake.DeleteDirectory("a");
            CollectionAssert.AreEqual(new[] { "/file/add", "=name=a/b", "=type=directory" }, fake.SentCommands[0]);
            CollectionAssert.AreEqual(new[] { "/file/remove", "=.id=*8020015" }, fake.SentCommands[2]);
        }

        [DataTestMethod]
        [DataRow("directory")]
        [DataRow("disk")]
        public void DeleteFile_NeverDeletesADirectory(string type)
        {
            var fake = Listing(type);
            var ex = Assert.ThrowsException<TikNoSuchItemException>(() => fake.DeleteFile("a"));
            StringAssert.Contains(ex.Message, "is a directory");
            Assert.IsFalse(fake.SentCommands.Any(c => c[0] == "/file/remove"));
        }

        [TestMethod]
        public void DeleteDirectory_NeverDeletesAFile()
        {
            var fake = Listing(".backup");
            Assert.ThrowsException<TikNoSuchItemException>(() => fake.DeleteDirectory("a"));
            Assert.IsFalse(fake.SentCommands.Any(c => c[0] == "/file/remove"));
        }

        [TestMethod]
        public void ANameThatIsNotThere_IsNoSuchItem_AndAnEmptyOneIsNotSent()
        {
            var fake = Scripts();
            Assert.ThrowsException<TikNoSuchItemException>(() => fake.RenameFile("a", "b"));
            int sent = fake.SentCommands.Count;
            Assert.ThrowsException<ArgumentException>(() => fake.DeleteFile(""));
            Assert.ThrowsException<ArgumentException>(() => fake.RenameFile("a", ""));
            Assert.ThrowsException<ArgumentException>(() => fake.CreateDirectory(""));
            Assert.AreEqual(sent, fake.SentCommands.Count);
        }

        // ── Export ───────────────────────────────────────────────────────────

        private const string Text = "# 2026-12-30 10:00:00 by RouterOS 7.25.3\r\n/ip dns\r\nset servers=1.1.1.1";

        [TestMethod]
        public void Export_RunsTheMenusExportInAScript()
        {
            var fake = Scripts(Text);

            Assert.AreEqual(Text, fake.Export());
            Assert.AreEqual(Text, fake.ExportAsync("/ip/dns", showSensitive: true).GetAwaiter().GetResult());
            Assert.AreEqual(Text, fake.Link.Ip.Dns.Export());

            Assert.AreEqual("/export hide-sensitive", ScriptOf(fake, 0));
            Assert.AreEqual("/ip/dns/export show-sensitive", ScriptOf(fake, 1));
            Assert.AreEqual("/ip/dns/export hide-sensitive", ScriptOf(fake, 2));
        }

        [TestMethod]
        public void EachKindOfLinkNode_ExportsItsMenu()
        {
            var fake = Scripts(Text);

            Assert.AreEqual(Text, fake.Link.Export());
            Assert.AreEqual(Text, fake.Link.Ip.Firewall.Export(showSensitive: true));                       // a pure menu
            Assert.AreEqual(Text, fake.Link.Ip.Address.ExportAsync().GetAwaiter().GetResult());             // a list
            Assert.AreEqual(Text, fake.Link.Ip.Firewall.Filter.Export());                                   // an ordered list
            Assert.AreEqual(Text, fake.Link.Interface.Export());                                            // set only
            Assert.AreEqual(Text, fake.Export("/ip dns"));

            Assert.AreEqual("/export hide-sensitive", ScriptOf(fake, 0));
            Assert.AreEqual("/ip/firewall/export show-sensitive", ScriptOf(fake, 1));
            Assert.AreEqual("/ip/address/export hide-sensitive", ScriptOf(fake, 2));
            Assert.AreEqual("/ip/firewall/filter/export hide-sensitive", ScriptOf(fake, 3));
            Assert.AreEqual("/interface/export hide-sensitive", ScriptOf(fake, 4));
            Assert.AreEqual("/ip/dns/export hide-sensitive", ScriptOf(fake, 5));
        }

        [TestMethod]
        public void AnExportWithAnErrorLine_ThrowsWithTheText()
        {
            string text = Text + "\r\n#error exporting \"/ip/ipsec/key\" (timeout)\r\n";
            var ex = Assert.ThrowsException<TikExportIncompleteException>(() => Scripts(text).Export());
            Assert.AreEqual(text, ex.ExportedText);
            StringAssert.Contains(ex.Message, "/ip/ipsec/key");
        }

        [TestMethod]
        public void AScriptErrorInPlaceOfAnExport_IsTheTrapItNames()
        {
            Assert.ThrowsException<TikCommandTrapException>(() => Scripts("not enough permissions (9)").Export());
            var ex = Assert.ThrowsException<TikNoSuchCommandException>(
                () => Scripts("bad command name nosuch (line 1 column 2)").Export("/nosuch"));
            StringAssert.Contains(ex.Message, "bad command name nosuch");
            Assert.AreEqual("/nosuch/export", ex.Command.CommandText);
        }

        [DataTestMethod]
        [DataRow("ip/dns")]
        [DataRow("/")]
        [DataRow("")]
        [DataRow("/ip/dns; /system/reboot")]
        [DataRow("/ip dns]")]
        [DataRow("/ip\n/system reboot")]
        public void WhatIsNoMenuPath_IsRefused_AndNothingIsSent(string menu)
        {
            var fake = Scripts(Text);
            Assert.ThrowsException<ArgumentException>(() => fake.Export(menu));
            Assert.ThrowsException<ArgumentException>(() => fake.ExportToFile(menu, "x"));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public void ExportToFile_SendsTheFileAndTheSensitivity()
        {
            var fake = Scripts();

            fake.ExportToFile("setup");
            fake.Link.Ip.Firewall.ExportToFile("setup", showSensitive: true);
            fake.Link.ExportToFileAsync("all").GetAwaiter().GetResult();
            fake.Link.System.Identity.ExportToFileAsync("id").GetAwaiter().GetResult();
            fake.Link.ExportToFile("all");
            fake.ExportToFile("/ip/firewall", "setup");

            CollectionAssert.AreEqual(new[] { "/export", "=file=setup", "=hide-sensitive=" }, fake.SentCommands[0]);
            CollectionAssert.AreEqual(new[] { "/ip/firewall/export", "=file=setup", "=show-sensitive=" }, fake.SentCommands[1]);
            CollectionAssert.AreEqual(new[] { "/export", "=file=all", "=hide-sensitive=" }, fake.SentCommands[2]);
            CollectionAssert.AreEqual(new[] { "/system/identity/export", "=file=id", "=hide-sensitive=" }, fake.SentCommands[3]);
            CollectionAssert.AreEqual(new[] { "/export", "=file=all", "=hide-sensitive=" }, fake.SentCommands[4]);
            CollectionAssert.AreEqual(new[] { "/ip/firewall/export", "=file=setup", "=hide-sensitive=" }, fake.SentCommands[5]);
        }
    }
}
