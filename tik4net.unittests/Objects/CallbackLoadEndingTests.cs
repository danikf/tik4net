// CallbackLoadEndingTests.cs — the mapper's callback loads (LoadWithCallbackAsync / LoadListenWithCallbackAsync) end
// their task the way ExecuteWithCallbackAsync does: faulted with the classified trap (TikTrapClassifier, as every
// Execute* throws it), completed after the load's !done, and the connection-level load takes its filters after the
// token and tracks what it loaded.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;
using tik4net.Testing;
using tik4net.Connection;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class CallbackLoadEndingTests
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        private static TikFakeConnection TrapOn(string verb, string message)
            => new TikFakeConnection().WithTrap(rows => rows.First().EndsWith(verb, StringComparison.Ordinal), message, "4");

        private static Exception ErrorOf(Task run)
        {
            Assert.IsTrue(run.Ended(Wait), "the load never ended");
            Assert.IsTrue(run.IsFaulted, "the load ended without an error: " + run.Status);
            return run.Error();
        }

        [TestMethod]
        public void ConnectionLoadWithCallbackAsync_FaultsWithTheClassifiedTrap()
        {
            var conn = TrapOn("/print", "no such item (4)");
            var ex = ErrorOf(conn.LoadWithCallbackAsync<IpAddress>(_ => { }));
            Assert.IsInstanceOfType(ex, typeof(TikNoSuchItemException));
            Assert.AreEqual("no such item (4)", ex.Message);
        }

        [TestMethod]
        public void CommandLoadWithCallbackAsync_FaultsWithTheClassifiedTrap()
        {
            var conn = TrapOn("/print", "no such command");
            var ex = ErrorOf(conn.CreateCommand("/ip/address/print").LoadWithCallbackAsync<IpAddress>(_ => { }));
            Assert.IsInstanceOfType(ex, typeof(TikNoSuchCommandException));
        }

        [TestMethod]
        public void LoadListenWithCallbackAsync_FaultsWithTheClassifiedTrap()
        {
            var conn = TrapOn("/listen", "no such item");
            var ex = ErrorOf(conn.LoadListenWithCallbackAsync<IpAddress>(_ => { }));
            Assert.IsInstanceOfType(ex, typeof(TikNoSuchItemException));
        }

        [TestMethod]
        public void AnUnclassifiedTrapIsTheBaseTrap()
        {
            var conn = TrapOn("/print", "input does not match any value of interface");
            var ex = ErrorOf(conn.LoadWithCallbackAsync<IpAddress>(_ => { }));
            Assert.AreEqual(typeof(TikCommandTrapException), ex.GetType());
        }

        [TestMethod]
        public void ACallbackThatThrows_FaultsWithThatException()
        {
            var conn = TwoAddresses();
            var thrown = new InvalidOperationException("caller's bug");
            var ex = ErrorOf(conn.LoadWithCallbackAsync<IpAddress>(_ => throw thrown));
            Assert.AreSame(thrown, ex, "the caller gets their own exception, not a trap restating it");
        }

        // ── Completion, filters, tracking ─────────────────────────────────────

        private static TikFakeConnection TwoAddresses()
            => new TikFakeConnection().WithEntities(
                new IpAddress { Address = "192.168.4.1/24", Interface = "ether1" }.WithId("*1"),
                new IpAddress { Address = "192.168.4.2/24", Interface = "ether1" }.WithId("*2"))
            .WithNonQuery(rows => rows.First().EndsWith("/set", StringComparison.Ordinal));

        [TestMethod]
        public void TheTaskCompletesAfterEveryRow()
        {
            var conn = TwoAddresses();
            var loaded = new List<IpAddress>();

            var run = conn.LoadWithCallbackAsync<IpAddress>(e => { lock (loaded) loaded.Add(e); });

            Assert.IsTrue(run.Ended(Wait), "the load did not end after its !done");
            Assert.AreEqual(TaskStatus.RanToCompletion, run.Status);
            lock (loaded)
                Assert.AreEqual(2, loaded.Count, "every row arrived before the task completed");
        }

        [TestMethod]
        public void FiltersFollowTheToken()
        {
            var conn = TwoAddresses();

            var run = conn.LoadWithCallbackAsync<IpAddress>(_ => { }, CancellationToken.None,
                conn.CreateParameter("address", "192.168.4.1/24"));

            Assert.IsTrue(run.Ended(Wait));
            Assert.IsTrue(conn.SentCommands.Last().Contains("?address=192.168.4.1/24"),
                string.Join(" ", conn.SentCommands.Last()));
        }

        [TestMethod]
        public void TheTokenStopsTheLoad()
        {
            var conn = new TikFakeConnection().WithResponse(_ => true,
                new ITikSentence[] { new TikFakeReSentence(new Dictionary<string, string> { [".id"] = "*1", ["address"] = "192.168.4.1/24" }) });
            using var cts = new CancellationTokenSource();
            int loaded = 0;

            var run = conn.LoadWithCallbackAsync<IpAddress>(_ => Interlocked.Increment(ref loaded), cts.Token);
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref loaded) == 1, Wait), "the row arrived");
            Assert.IsFalse(run.IsCompleted, "a load without !done runs until it is stopped");

            cts.Cancel();
            Assert.IsTrue(run.Ended(Wait));
            Assert.AreEqual(TaskStatus.Canceled, run.Status);
        }

        [TestMethod]
        public void TheLoadedEntitiesAreTracked()
        {
            var conn = TwoAddresses();
            IpAddress first = null;
            var run = conn.LoadWithCallbackAsync<IpAddress>(e => first ??= e);
            Assert.IsTrue(run.Ended(Wait));

            first.Comment = "changed";
            conn.Save(first);
            var set = conn.SentCommands.Last();
            CollectionAssert.Contains(set, "=comment=changed");
            Assert.IsFalse(set.Any(w => w.StartsWith("=address=", StringComparison.Ordinal)),
                "only the changed field is sent: " + string.Join(" ", set));
        }
    }
}
