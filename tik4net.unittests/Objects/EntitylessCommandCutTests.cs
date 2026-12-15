#nullable enable
// EntitylessCommandCutTests.cs — the rest of the 5.1 command cut: /execute (a script's output, or its background job),
// /system/backup/save and the DNS cache flush, each through its mapper helper and through its TikLink node.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.Ip.Dns;
using tik4net.Objects.TikSystem;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class EntitylessCommandCutTests
    {
        private static TikFakeConnection Router(string ret = "")
            => new TikFakeConnection()
                .WithResponse(r => r.First() == "/execute", new ITikSentence[]
                {
                    new TikFakeDoneSentence(new Dictionary<string, string> { ["ret"] = ret }),
                })
                .WithResponse(r => true, new ITikSentence[] { new TikFakeDoneSentence() });

        // ── /execute ─────────────────────────────────────────────────────────

        [TestMethod]
        public void ExecuteScript_SendsTheScriptAsString_AndReturnsItsOutput()
        {
            var fake = Router("a\r\nb");

            Assert.AreEqual("a\r\nb", fake.ExecuteScript(":put a; :put b"));
            Assert.AreEqual("a\r\nb", fake.ExecuteScriptAsync(":put a; :put b").GetAwaiter().GetResult());

            var expected = new[] { "/execute", "=script=:put a; :put b", "=as-string=" };
            CollectionAssert.AreEqual(expected, fake.SentCommands[0]);
            CollectionAssert.AreEqual(expected, fake.SentCommands[1]);
        }

        [TestMethod]
        public void StartScript_SendsTheScriptAlone_AndReturnsTheJobId()
        {
            var fake = Router("*15");

            Assert.AreEqual("*15", fake.StartScript(":delay 5s"));
            Assert.AreEqual("*15", fake.StartScriptAsync(":delay 5s").GetAwaiter().GetResult());

            var expected = new[] { "/execute", "=script=:delay 5s" };
            CollectionAssert.AreEqual(expected, fake.SentCommands[0]);
            CollectionAssert.AreEqual(expected, fake.SentCommands[1]);
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        public void AnEmptyScriptIsRefused_AndNothingIsSent(string? script)
        {
            // The router answers an empty script with the job id *FFFFFFFF, as if it had started one.
            var fake = Router();

            Refused(() => fake.ExecuteScript(script!));
            Refused(() => fake.StartScript(script!));
            Refused(() => fake.ExecuteScriptAsync(script!));
            Refused(() => fake.StartScriptAsync(script!));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        // ArgumentNullException for null, ArgumentException for "": both are the caller's argument, refused before a send.
        private static void Refused(Action call)
        {
            try { call(); }
            catch (ArgumentException) { return; }
            Assert.Fail("the empty script was not refused");
        }

        // ── /system/backup/save ──────────────────────────────────────────────

        [TestMethod]
        public void SaveBackup_SendsTheNameAndPasswordGiven()
        {
            var fake = Router();

            fake.SaveBackup();
            fake.SaveBackup("before-upgrade");
            fake.SaveBackup("before-upgrade", "secret");
            fake.SaveBackupAsync("before-upgrade", "secret").GetAwaiter().GetResult();

            CollectionAssert.AreEqual(new[] { "/system/backup/save" }, fake.SentCommands[0]);
            CollectionAssert.AreEqual(new[] { "/system/backup/save", "=name=before-upgrade" }, fake.SentCommands[1]);
            CollectionAssert.AreEqual(new[] { "/system/backup/save", "=name=before-upgrade", "=password=secret" }, fake.SentCommands[2]);
            CollectionAssert.AreEqual(fake.SentCommands[2], fake.SentCommands[3]);
        }

        // ── /ip/dns/cache/flush ──────────────────────────────────────────────

        [TestMethod]
        public void FlushDnsCacheAsync_SendsTheFlush()
        {
            var fake = Router();

            fake.FlushDnsCacheAsync().GetAwaiter().GetResult();

            CollectionAssert.AreEqual(new[] { "/ip/dns/cache/flush" }, fake.SentCommands.Single());
        }

        // ── The TikLink nodes ────────────────────────────────────────────────

        [TestMethod]
        public void TheNodesSendWhatTheHelpersSend()
        {
            var helper = Router("out");
            var node = Router("out");

            Assert.AreEqual("out", helper.ExecuteScript(":put out"));
            Assert.AreEqual("out", helper.ExecuteScriptAsync(":put out").GetAwaiter().GetResult());
            helper.StartScript(":put out");
            helper.StartScriptAsync(":put out").GetAwaiter().GetResult();
            helper.SaveBackup("b", "p");
            helper.SaveBackupAsync("b", "p").GetAwaiter().GetResult();
            helper.FlushDnsCache();
            helper.FlushDnsCacheAsync().GetAwaiter().GetResult();

            Assert.AreEqual("out", node.Link.Execute.Run(":put out"));
            Assert.AreEqual("out", node.Link.Execute.RunAsync(":put out").GetAwaiter().GetResult());
            node.Link.Execute.Start(":put out");
            node.Link.Execute.StartAsync(":put out").GetAwaiter().GetResult();
            node.Link.System.Backup.Save.Execute("b", "p");
            node.Link.System.Backup.Save.ExecuteAsync("b", "p").GetAwaiter().GetResult();
            node.Link.Ip.Dns.Cache.Flush();
            node.Link.Ip.Dns.Cache.FlushAsync().GetAwaiter().GetResult();

            Assert.AreEqual(helper.SentCommands.Count, node.SentCommands.Count);
            for (int i = 0; i < helper.SentCommands.Count; i++)
                CollectionAssert.AreEqual(helper.SentCommands[i], node.SentCommands[i], "command " + i);
        }

        [TestMethod]
        public void TheCommandNodesRefuseANullConnection()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkExecuteCommand(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkSystemBackupSaveCommand(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkSystemBackupMenu(null!));
        }
    }
}
