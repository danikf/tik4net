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
        // The open names the limit and retries it as over TCP, and a cancel ends the wait (measured on 7.25.3: the wait
        // used to run out the connect budget, and a cancelled open through a RoMON agent came back 6-30 s late).
        [TestMethod]
        [TestLock(TestLockAttribute.MacLayer)]
        public async Task OpenOverMacLayer_AtTheSessionLimit_NamesIt_AndACancelEndsTheWait()
        {
            var mac = new TikConnectionSetup(TikRouterAddress.FromHostAndMac(LabConfig.Get("host"), LabConfig.Get("routerMac")),
                LabConfig.Get("user"), LabConfig.Get("pass") ?? "");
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

                var watch = Stopwatch.StartNew();
                var refusal = Assert.ThrowsException<TikConnectionLoginException>(() => mac.Create(TikConnectionType.WinboxCliMac));
                StringAssert.Contains(refusal.Message, "MAC-WinBox session");
                StringAssert.Contains(refusal.Message, "WinBox/Dude sessions");
                Assert.IsTrue(watch.ElapsedMilliseconds < 12000,
                    $"the refusal is answered at once and retried after 1, 2 and 4 s; the open took {watch.ElapsedMilliseconds} ms");

                using (var cts = new CancellationTokenSource(1000))
                {
                    watch.Restart();
                    try
                    {
                        using (await mac.CreateAsync(TikConnectionType.WinboxCliMac, cts.Token)) { }
                        Assert.Fail("the open was accepted with every WinBox slot held");
                    }
                    catch (OperationCanceledException) { }
                    Assert.IsTrue(watch.ElapsedMilliseconds < 2500, $"a cancel at 1 s came back after {watch.ElapsedMilliseconds} ms");
                }

                held[0].Dispose();
                held.RemoveAt(0);
                Thread.Sleep(500);
                using (var opened = mac.Create(TikConnectionType.WinboxCliMac))
                    Assert.IsNotNull(opened.CreateCommand("/system/identity/print").ExecuteScalar());
            }
            finally
            {
                foreach (var c in held)
                    try { c.Dispose(); } catch { /* closing: nothing left to do */ }
            }
        }
    }
}
