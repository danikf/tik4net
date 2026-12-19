// WinboxSessionLimitTest.cs — RouterOS's limit of WinBox/Dude sessions, reached on purpose, and the open's retry.
//
// RouterOS holds at most 100 WinBox/Dude sessions (7.24; /ip service winbox max-sessions does not set it) and refuses
// the next connection by closing it before sending a byte. A RoMON agent reaches it with dead relay links and frees it
// within a fraction of a second, so Open() retries that refusal (TikOpenRetry, Docs/findings-romon.md "The WinBox
// session limit"). Here the slots are filled with live sessions, which nothing reaps, so the refusal holds until the
// test frees one.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.LegIndependent)]
    // Filling every WinBox slot refuses every other WinBox client of the router for the test's ~1 minute.
    [TestLock(TestLockScope.Router)]
    public class WinboxSessionLimitTest : LockedTestBase
    {
        private const int MostSlotsTried = 150;

        private static ITikConnection OpenWinbox()
            => new TikConnectionSetup(LabConfig.Get("host"), LabConfig.Get("user"), LabConfig.Get("pass") ?? "")
                .Create(TikConnectionType.WinboxNative);

        [TestMethod]
        public void Open_AtTheSessionLimit_RetriesAndFailsNamingIt_AndSucceedsOnceASlotFrees()
        {
            var held = new List<ITikConnection>();
            try
            {
                Exception refusal = null;
                int stalls = 0;
                while (held.Count < MostSlotsTried)
                {
                    try { held.Add(OpenWinbox()); }
                    catch (TikConnectionLoginException ex) when (ex.Message.Contains("WinBox/Dude sessions")) { refusal = ex; break; }
                    // A connect that got no answer is not the refusal. Seen once in 100 opens during a matrix.
                    catch (TikConnectionLoginException ex) when (++stalls <= 3)
                    {
                        Console.WriteLine($"[limit] open {held.Count + 1} did not reach the router's answer, retrying: {ex.Message}");
                        Thread.Sleep(1000);
                    }
                }
                if (refusal == null)
                    Assert.Inconclusive($"{MostSlotsTried} WinBox sessions were accepted without a refusal.");
                StringAssert.Contains(refusal.Message, "WinBox/Dude sessions");
                Console.WriteLine($"[limit] refused after {held.Count} held sessions");

                // Every attempt is refused, and the open gives up only after its retries. Below 100 held, a slot of
                // somebody else's is in the count, and it can free during those retries: the open is then rightly
                // accepted, so hold that slot too and ask again.
                var watch = Stopwatch.StartNew();
                TikConnectionLoginException ex2 = null;
                while (ex2 == null && held.Count < MostSlotsTried)
                {
                    watch.Restart();
                    try
                    {
                        held.Add(OpenWinbox());
                        Console.WriteLine($"[limit] a slot not ours freed, accepted after {watch.ElapsedMilliseconds} ms; {held.Count} held");
                    }
                    catch (TikConnectionLoginException ex) when (ex.Message.Contains("WinBox/Dude sessions")) { ex2 = ex; }
                }
                Assert.IsNotNull(ex2, $"{held.Count} WinBox sessions were accepted without a second refusal.");
                Assert.IsTrue(watch.ElapsedMilliseconds >= 6500,
                    $"the refusal must be retried (after 1, 2 and 4 s) before it is reported; it took {watch.ElapsedMilliseconds} ms");

                // A slot frees while the open waits to retry: the open succeeds on a later attempt.
                var freeOne = Task.Run(() => { Thread.Sleep(300); held[0].Dispose(); });
                watch.Restart();
                using (var opened = OpenWinbox())
                    Assert.IsNotNull(opened.CreateCommand("/system/identity/print").ExecuteScalar());
                freeOne.Wait();
                held.RemoveAt(0);
                Assert.IsTrue(watch.ElapsedMilliseconds >= 900,
                    $"the first attempt must have been refused and retried; the open took {watch.ElapsedMilliseconds} ms");
            }
            finally
            {
                foreach (var c in held)
                    try { c.Dispose(); } catch { /* closing: nothing left to do */ }
            }
        }

        // Over the MAC layer the router refuses by ending the session it is asked to start, at once and for every resend.
        // The open names the limit and retries it as over TCP (measured on 7.25.3: the wait used to run out the connect
        // budget, and named no limit).
        [TestMethod]
        [TestLock(TestLockAttribute.MacLayer)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        [DataRow(TikConnectionType.WinboxNativeMac)]
        public void OpenOverMacLayer_AtTheSessionLimit_NamesIt(TikConnectionType type)
        {
            var mac = MacSetup();
            WithEverySlotHeld(held =>
            {
                var watch = Stopwatch.StartNew();
                var refusal = Assert.ThrowsException<TikConnectionLoginException>(() => mac.Create(type));
                StringAssert.Contains(refusal.Message, "MAC-WinBox session");
                StringAssert.Contains(refusal.Message, "WinBox/Dude sessions");
                Assert.IsTrue(watch.ElapsedMilliseconds < 12000,
                    $"the refusal is answered at once and retried after 1, 2 and 4 s; the open took {watch.ElapsedMilliseconds} ms");

                FreeOne(held);
                using (var opened = mac.Create(type))
                    Assert.IsNotNull(opened.CreateCommand("/system/identity/print").ExecuteScalar());
            });
        }

        // A cancel ends an open the router keeps refusing, on every WinBox transport: whether it lands in an attempt or
        // in the pause before the next one (measured on 7.25.3: a cancelled open went on to the end of its retries, and
        // a WinBox CLI open through a RoMON agent came back 6-30 s late).
        [TestMethod]
        [TestLock(TestLockAttribute.MacLayer)]
        [DataRow(TikConnectionType.WinboxCli)]
        [DataRow(TikConnectionType.WinboxNative)]
        [DataRow(TikConnectionType.WinboxCliMac)]
        [DataRow(TikConnectionType.WinboxNativeMac)]
        public void OpenAsync_AtTheSessionLimit_ACancelEndsTheWait(TikConnectionType type)
        {
            var setup = type == TikConnectionType.WinboxCliMac || type == TikConnectionType.WinboxNativeMac
                ? MacSetup()
                : new TikConnectionSetup(LabConfig.Get("host"), LabConfig.Get("user"), LabConfig.Get("pass") ?? "");
            WithEverySlotHeld(held =>
            {
                foreach (int delay in new[] { 300, 1000, 2500 })
                {
                    using (var cts = new CancellationTokenSource(delay))
                    {
                        var watch = Stopwatch.StartNew();
                        try
                        {
                            using (setup.CreateAsync(type, cts.Token).GetAwaiter().GetResult()) { }
                            Assert.Fail("the open was accepted with every WinBox slot held");
                        }
                        catch (OperationCanceledException) { }
                        Assert.IsTrue(watch.ElapsedMilliseconds < delay + 1500,
                            $"a cancel at {delay} ms came back after {watch.ElapsedMilliseconds} ms");
                    }
                }

                FreeOne(held);
                using (var opened = setup.Create(type))
                    Assert.IsNotNull(opened.CreateCommand("/system/identity/print").ExecuteScalar());
            });
        }

        private static TikConnectionSetup MacSetup()
            => new TikConnectionSetup(TikRouterAddress.FromHostAndMac(LabConfig.Get("host"), LabConfig.Get("routerMac")),
                LabConfig.Get("user"), LabConfig.Get("pass") ?? "");

        // Fills the router's WinBox slots over TCP and runs the body with them held; every one is closed afterwards.
        private static void WithEverySlotHeld(Action<List<ITikConnection>> body)
        {
            var held = new List<ITikConnection>();
            try
            {
                while (held.Count < MostSlotsTried)
                {
                    try { held.Add(OpenWinbox()); }
                    catch (TikConnectionLoginException ex) when (ex.Message.Contains("WinBox/Dude sessions")) { break; }
                }
                if (held.Count >= MostSlotsTried)
                    Assert.Inconclusive($"{MostSlotsTried} WinBox sessions were accepted without a refusal.");
                body(held);
            }
            finally
            {
                foreach (var c in held)
                    try { c.Dispose(); } catch { /* closing: nothing left to do */ }
            }
        }

        private static void FreeOne(List<ITikConnection> held)
        {
            held[0].Dispose();
            held.RemoveAt(0);
            Thread.Sleep(500);
        }
    }
}
