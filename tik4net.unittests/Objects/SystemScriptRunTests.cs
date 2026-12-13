#nullable enable
// SystemScriptRunTests.cs — running a script: connection.Run(script) by its .id, connection.RunScript(name) by finding the
// row first (WinBox native takes no name for /system/script/run), and the same through Link.System.Script.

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
    public class SystemScriptRunTests
    {
        /// <summary>A router with one script, <c>*5</c> named <c>backup</c>, that answers its run with !done.</summary>
        private static TikFakeConnection RouterWithAScript()
            => new TikFakeConnection()
                .WithResponse(r => r.First() == "/system/script/print" && r.Contains("?name=backup"), new ITikSentence[]
                {
                    new TikFakeReSentence(new Dictionary<string, string> { [".id"] = "*5", ["name"] = "backup", ["source"] = ":log info x" }),
                    new TikFakeDoneSentence(),
                })
                .WithResponse(r => r.First() == "/system/script/print", new ITikSentence[] { new TikFakeDoneSentence() })
                .WithResponse(r => r.First() == "/system/script/run", new ITikSentence[] { new TikFakeDoneSentence() });

        private static readonly string[] RunOfFive = { "/system/script/run", "=.id=*5" };

        // The script as a caller has it: loaded, so it carries its .id. The read stays in SentCommands, before the run.
        private static SystemScript Loaded(TikFakeConnection fake) => fake.LoadByName<SystemScript>("backup");

        [TestMethod]
        public void Run_SendsTheRowsId()
        {
            var fake = RouterWithAScript();
            var script = Loaded(fake);

            fake.Run(script);

            CollectionAssert.AreEqual(RunOfFive, fake.SentCommands.Last());
        }

        [TestMethod]
        public void RunAsync_SendsTheRowsId()
        {
            var fake = RouterWithAScript();
            var script = Loaded(fake);

            fake.RunAsync(script).GetAwaiter().GetResult();

            CollectionAssert.AreEqual(RunOfFive, fake.SentCommands.Last());
        }

        [TestMethod]
        public void RunScript_FindsTheRowByName_ThenRunsItById()
        {
            var fake = RouterWithAScript();

            fake.RunScript("backup");
            fake.RunScriptAsync("backup").GetAwaiter().GetResult();

            Assert.AreEqual(4, fake.SentCommands.Count, "a read and a run, twice");
            Assert.AreEqual("/system/script/print", fake.SentCommands[0][0]);
            CollectionAssert.AreEqual(RunOfFive, fake.SentCommands[1]);
            Assert.AreEqual("/system/script/print", fake.SentCommands[2][0]);
            CollectionAssert.AreEqual(RunOfFive, fake.SentCommands[3]);
        }

        [TestMethod]
        public void RunScript_OfAMissingName_ThrowsNoSuchItem_AndRunsNothing()
        {
            var fake = RouterWithAScript();

            Assert.ThrowsException<TikNoSuchItemException>(() => fake.RunScript("nope"));
            Assert.ThrowsException<TikNoSuchItemException>(() => fake.RunScriptAsync("nope").GetAwaiter().GetResult());
            Assert.IsFalse(fake.SentCommands.Any(c => c[0] == "/system/script/run"));
        }

        [TestMethod]
        public void Run_OfAScriptNeverSaved_IsRefused_BeforeAnythingIsSent()
        {
            var fake = RouterWithAScript();
            var unsaved = new SystemScript { Name = "x", Source = ":log info x" };

            Assert.ThrowsException<ArgumentException>(() => fake.Run(unsaved));
            Assert.ThrowsException<ArgumentException>(() => fake.RunAsync(unsaved).GetAwaiter().GetResult());
            Assert.ThrowsException<ArgumentNullException>(() => fake.Run(null!));
            Assert.ThrowsException<ArgumentException>(() => fake.RunScript(""));
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public void TheMenuVerbsSendWhatTheHelpersSend()
        {
            var helper = RouterWithAScript();
            var node = RouterWithAScript();
            var script = Loaded(node);
            var helperScript = Loaded(helper);

            helper.Run(helperScript);
            helper.RunAsync(helperScript).GetAwaiter().GetResult();
            helper.RunScript("backup");
            helper.RunScriptAsync("backup").GetAwaiter().GetResult();
            node.Link.System.Script.Run(script);
            node.Link.System.Script.RunAsync(script).GetAwaiter().GetResult();
            node.Link.System.Script.Run("backup");
            node.Link.System.Script.RunAsync("backup").GetAwaiter().GetResult();

            Assert.AreEqual(helper.SentCommands.Count, node.SentCommands.Count);
            for (int i = 0; i < helper.SentCommands.Count; i++)
                CollectionAssert.AreEqual(helper.SentCommands[i], node.SentCommands[i], "command " + i);
        }
    }
}
