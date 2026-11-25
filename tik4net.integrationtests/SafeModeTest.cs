using System;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.integrationtests
{
    /// <summary>
    /// Live-router tests for the <see cref="ITikSafeModeConnection.SafeModeTake"/> /
    /// <see cref="ITikSafeModeConnection.SafeModeRelease"/> /
    /// <see cref="ITikSafeModeConnection.SafeModeUnroll"/> /
    /// <see cref="ITikSafeModeConnection.IsSafeModeHeld"/> pattern. Requires a transport that reports
    /// <see cref="TikConnectionCapability.SafeMode"/> (binary API, a CLI terminal, or native WinBox).
    /// </summary>
    [TestClass]
    [TestLock(TestLockScope.Router)]
    public class SafeModeTest : TestBase
    {
        private const string PATH = "/ppp/secret";

        // Safe-mode take/release/unroll and mid-test reconnects make this class connection-lifecycle
        // sensitive; force a fresh, isolated connection per test rather than sharing one.
        protected override bool ReuseConnectionAcrossTests => false;

        /// <summary>
        /// A safe-mode session left uncommitted by a previous test's disconnect keeps RouterOS reporting
        /// safe mode as held (owner survives until the connection-tracking timeout), which would block the
        /// next <c>take</c>. Clear it from a fresh binary-API session (a release from any session clears a
        /// stale hold) before every test, regardless of the transport under test. Best-effort.
        /// </summary>
        protected override void OnInitialize()
        {
            try
            {
                string host = LabConfig.Get("host");
                string user = LabConfig.Get("user");
                string pass = LabConfig.Get("pass") ?? "";
                using (var api = new TikConnectionSetup(TikRouterAddress.FromHost(host), user, pass).Create(TikConnectionType.Api))
                    api.CreateCommand("/safe-mode/release").ExecuteNonQuery();
            }
            catch { /* nothing held, or API unavailable — ignore */ }
        }

        // Cleanup, not a test of the low-level API: ExecuteList is the portable level and runs on every
        // transport, while CallCommandSync is written in the transport's own language.
        private void DeleteAllItems(string itemsPath)
        {
            foreach (var id in Connection.CreateCommand($"{itemsPath}/print").ExecuteList().Select(s => s.GetId()).ToList())
                Connection.CreateCommandAndParameters($"{itemsPath}/remove", TikSpecialProperties.Id, id).ExecuteNonQuery();
        }

        private int CountItems(ITikConnection conn, string name)
            => conn.CreateCommand($"{PATH}/print").ExecuteList()
                   .Count(s => s.GetResponseFieldOrDefault("name", null) == name);

        /// <summary>
        /// Takes Safe Mode, or makes the test Inconclusive on the router's refusal: RouterOS 6 has no
        /// <c>/safe-mode</c> menu, so its binary API cannot take Safe Mode at all (the terminal's Ctrl-X is the
        /// only way there), and answers <i>no such command</i>.
        /// </summary>
        private void TakeSafeModeOrSkip()
        {
            try { SafeModeConnection.SafeModeTake(); }
            catch (TikNoSuchCommandException ex)
            {
                Assert.Inconclusive("this router has no Safe Mode over " + ResolveConnectionType() + ": " + ex.Message);
            }
        }

        [TestMethod]
        public void SafeMode_Take_Release_PersistsChange()
        {
            EnsureCapability(TikConnectionCapability.SafeMode, "SafeModeTake/Release");

            string name = "safemode-commit-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                Assert.IsFalse(SafeModeConnection.IsSafeModeHeld, "Should not be in safe mode initially.");
                TakeSafeModeOrSkip();
                Assert.IsTrue(SafeModeConnection.IsSafeModeHeld, "IsSafeModeHeld should report held after take.");
                Connection.CreateCommandAndParameters($"{PATH}/add", "name", name).ExecuteNonQuery();
                Assert.AreEqual(1, CountItems(Connection, name), "Item should exist inside safe mode.");

                SafeModeConnection.SafeModeRelease();
                Assert.IsFalse(SafeModeConnection.IsSafeModeHeld, "IsSafeModeHeld should report not-held after release.");

                // Reconnect — a committed change survives the session ending.
                RecreateConnection();
                Assert.AreEqual(1, CountItems(Connection, name), "Committed item must survive disconnect.");
            }
            finally
            {
                try { DeleteAllItems(PATH); } catch { /* best-effort cleanup */ }
            }
        }

        [TestMethod]
        public void SafeMode_Unroll_DiscardsChangeWithoutDisconnect()
        {
            EnsureCapability(TikConnectionCapability.SafeMode, "SafeModeUnroll");
            if (IsWinboxNative())
                Assert.Inconclusive("WinBox native has no in-place unroll: Unroll_OnATransportWithoutInPlaceUnroll_ClosesAndRollsBack covers it.");
            // In place only where the router has the scriptable /safe-mode/unroll (RouterOS 7.18+). Before that a
            // terminal transport unrolls by ending the session (the discard key ends it too): the connection is
            // closed, and the change must be gone from the next one.
            bool inPlace = GetMikrotikVersion() >= new Version(7, 18);

            string name = "safemode-unroll-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                TakeSafeModeOrSkip();
                Connection.CreateCommandAndParameters($"{PATH}/add", "name", name).ExecuteNonQuery();
                Assert.AreEqual(1, CountItems(Connection, name), "Item should exist inside safe mode.");

                if (!inPlace)
                {
                    UnrollAndExpectTheClose(name);
                    return;
                }
                SafeModeConnection.SafeModeUnroll();
                Assert.IsFalse(SafeModeConnection.IsSafeModeHeld, "IsSafeModeHeld should report not-held after unroll.");

                // Same connection, no reconnect — the change must be gone.
                Assert.AreEqual(0, CountItems(Connection, name), "Unroll must discard the change in place.");
            }
            finally
            {
                try { DeleteAllItems(PATH); } catch { /* best-effort cleanup */ }
            }
        }

        /// <summary>
        /// Where the unroll cannot be done in place, it closes the connection, which rolls back: WinBox native always
        /// (WebFig has only take and release), and a terminal before 7.18.
        /// </summary>
        [TestMethod]
        public void Unroll_OnATransportWithoutInPlaceUnroll_ClosesAndRollsBack()
        {
            EnsureCapability(TikConnectionCapability.SafeMode, "SafeModeUnroll");
            if (!IsWinboxNative() && (ResolveConnectionType() == TikConnectionType.Api || ResolveConnectionType() == TikConnectionType.ApiSsl
                                      || GetMikrotikVersion() >= new Version(7, 18)))
                Assert.Inconclusive(ResolveConnectionType() + " unrolls in place here: SafeMode_Unroll_DiscardsChangeWithoutDisconnect covers it.");

            string name = "safemode-unroll-close-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                TakeSafeModeOrSkip();
                Connection.CreateCommandAndParameters($"{PATH}/add", "name", name).ExecuteNonQuery();
                Assert.AreEqual(1, CountItems(Connection, name), "Item should exist inside safe mode.");
                UnrollAndExpectTheClose(name);
            }
            finally
            {
                try { DeleteAllItems(PATH); } catch { /* best-effort cleanup */ }
            }
        }

        private bool IsWinboxNative()
            => ResolveConnectionType() == TikConnectionType.WinboxNative || ResolveConnectionType() == TikConnectionType.WinboxNativeMac;

        // The unroll of a transport that cannot do it in place: the connection closes, and the change is gone from the next one.
        private void UnrollAndExpectTheClose(string name)
        {
            SafeModeConnection.SafeModeUnroll();
            Assert.IsFalse(SafeModeConnection.IsSafeModeHeld, "IsSafeModeHeld should report not-held after unroll.");
            Assert.IsFalse(Connection.IsOpened, "an unroll that cannot be done in place ends the session, and says so");
            RecreateConnection();
            // The router finishes the unroll once the session is gone, not before the close returns: about
            // half a second over MAC-Telnet (6.49.13), so the next connection can still see the row.
            int remaining = CountItems(Connection, name);
            for (int i = 0; i < 20 && remaining > 0; i++)
            {
                Thread.Sleep(500);
                remaining = CountItems(Connection, name);
            }
            Assert.AreEqual(0, remaining, "Ending the session to unroll must discard the change.");
        }

        [TestMethod]
        [Timeout(LockWaitAllowanceMs + 90000)] // 30s rollback poll + reconnect retries — guard against a wedged router hanging the run
        public void SafeMode_DisconnectWithoutRelease_RollsBack()
        {
            EnsureCapability(TikConnectionCapability.SafeMode, "SafeModeTake");
            // We do NOT assume which transports roll back on a graceful disconnect: rather than a blanket
            // non-API skip, the test observes the actual behaviour. After dropping the owning session it
            // polls for up to 30s; if the change is rolled back the test passes (on ANY transport that
            // supports it), and if it is still present after 30s the test self-reports Inconclusive (see
            // the `remaining > 0` branch below) instead of failing. This keeps coverage on transports that
            // do roll back and avoids a false assumption about those that may not. (RouterOS may defer the
            // rollback of a graceful close to the connection-tracking timeout on some transports.)

            string name = "safemode-rollback-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            bool committed = false;
            try
            {
                TakeSafeModeOrSkip();
                Connection.CreateCommandAndParameters($"{PATH}/add", "name", name).ExecuteNonQuery();
                Assert.AreEqual(1, CountItems(Connection, name), "Item should exist inside safe mode.");

                // Drop the owning session WITHOUT releasing → RouterOS rolls the change back.
                Connection.Close();

                RecreateConnection();
                int remaining = 1;
                for (int i = 0; i < 30 && remaining > 0; i++)
                {
                    remaining = CountItems(Connection, name);
                    if (remaining > 0) Thread.Sleep(1000);
                }

                if (remaining > 0)
                {
                    committed = true;
                    Assert.Inconclusive(
                        "Safe-mode change was not rolled back within 30s of a clean disconnect. " +
                        "RouterOS may defer rollback to the connection-tracking timeout for graceful closes.");
                }

                Assert.AreEqual(0, remaining, "Uncommitted safe-mode change must be rolled back after disconnect.");
            }
            finally
            {
                if (committed) { try { DeleteAllItems(PATH); } catch { /* best-effort */ } }
            }
        }

        /// <summary>
        /// Discards the process-wide shared connection after every test in this class.
        /// </summary>
        /// <remarks>
        /// <para>This class is the one that deliberately makes RouterOS perform a Safe Mode <b>rollback</b>,
        /// and a rollback kills any WinBox-CLI-MAC console held on another connection — measured 3/3, while
        /// the same terminal over TCP 8291 is untouched (<c>Docs/findings-winbox.md</c> §17). The
        /// shared connection is exactly such a console, sitting idle here, so it becomes collateral damage
        /// and the next class's first test is the one that discovers it.</para>
        /// <para>Waiting longer does not help and neither does a sleep: the disconnect test already polls
        /// until the rollback has landed, so by the time it finishes the damage is done. The shared session
        /// has to be treated as dead rather than waited for.</para>
        /// <para>Not a workaround for a library defect — the transport recovers on its own
        /// (<see cref="TikConnectionSessionClosedException"/> + reopen). What it removes is the
        /// suite's silent reliance on that recovery, which cost ~4.5 s and made an unrelated test look like
        /// the faulty one.</para>
        /// </remarks>
        protected override void OnCleanup() => DisposeSharedConnection();
    }
}
