using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net;
using tik4net.Ssh;
using tik4net.Connection;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// The matrix that exists for: <b>every option of <see cref="TikConnectionSetup"/> reaches every transport
    /// it can mean anything on</b>, checked by creating each transport and reading the values back off it —
    /// not by the property names lining up.
    /// </summary>
    /// <remarks>
    /// Nothing here opens a connection, so no router is involved and the whole file runs in CI. What it
    /// cannot see is whether a transport then <i>uses</i> the value it was handed; that is the integration
    /// suite's job. What it does catch is the failure that actually happened repeatedly during the 4.0
    /// work — an option added to the setup and wired to some transports, silently doing nothing on the rest.
    /// </remarks>
    [TestClass]
    public class TikConnectionSetupOptionMatrixTests
    {
        // Every transport tik4net ships, including the satellite SSH one.
        private static readonly TikConnectionType[] AllTransports =
        {
            TikConnectionType.Api,
            TikConnectionType.ApiSsl,
            TikConnectionType.Rest,
            TikConnectionType.RestSsl,
            TikConnectionType.Telnet,
            TikConnectionType.Ssh,
            TikConnectionType.MacTelnet,
            TikConnectionType.WinboxCli,
            TikConnectionType.WinboxCliMac,
            TikConnectionType.WinboxNative,
            TikConnectionType.WinboxNativeMac,
        };

        // The declared applicability of the three non-universal options. A transport is either in the set
        // and receives the option, or out of it and provably cannot use it — the tests below assert both
        // directions, so adding a transport without deciding shows up as a failure rather than as silence.
        private static readonly TikConnectionType[] TlsTransports =
        {
            // One class serves the plain and the TLS form of each of these, so both spellings are TLS-capable.
            TikConnectionType.Api, TikConnectionType.ApiSsl,
            TikConnectionType.Rest, TikConnectionType.RestSsl,
        };

        private static readonly TikConnectionType[] MacLayerTransports =
        {
            TikConnectionType.MacTelnet, TikConnectionType.WinboxCliMac, TikConnectionType.WinboxNativeMac,
        };

        private static readonly TikConnectionType[] TaggedTransports =
        {
            // Per-command .tag is the binary API's; the other transports that allow concurrent commands
            // correlate replies by an HTTP request or an M2 request id and have nothing to switch on.
            TikConnectionType.Api, TikConnectionType.ApiSsl,
        };

        private static readonly TikConnectionType[] PagedReadTransports =
        {
            // Paging is a property of a terminal read (:put [... print as-value from=…]); the API, REST and
            // WinBox-native transports frame their own replies and have nothing to slice.
            TikConnectionType.Telnet, TikConnectionType.Ssh, TikConnectionType.MacTelnet,
            TikConnectionType.WinboxCli, TikConnectionType.WinboxCliMac,
        };

        // The transports that page unless told otherwise: on the MAC layer a large single-command read is
        // wrong, not merely slow (Docs/findings-mactelnet.md §9.6).
        private static readonly TikConnectionType[] PagingByDefaultTransports =
        {
            TikConnectionType.MacTelnet, TikConnectionType.WinboxCliMac,
        };

        private static readonly TikConnectionType[] CancellationModeTransports =
        {
            // The CLI family: a terminal byte stream has no framing to resynchronize on, so what a late
            // cancel does is a choice. Everything else cancels for real (CancelInFlight).
            TikConnectionType.Telnet, TikConnectionType.Ssh, TikConnectionType.MacTelnet,
            TikConnectionType.WinboxCli, TikConnectionType.WinboxCliMac,
        };

        private static readonly TikConnectionType[] CatalogCacheTransports =
        {
            // What a connection learns about the router's menus and keeps for the next one: the terminal transports'
            // menu grammar, WinBox native's .jg catalog. The API and REST ask /console/inspect for a few ms and keep
            // nothing on disk.
            TikConnectionType.Telnet, TikConnectionType.Ssh, TikConnectionType.MacTelnet,
            TikConnectionType.WinboxCli, TikConnectionType.WinboxCliMac,
            TikConnectionType.WinboxNative, TikConnectionType.WinboxNativeMac,
        };

        private static readonly TikConnectionType[] LegacyWinboxLoginTransports =
        {
            // The TCP carrier's pre-6.43 MD5 login. WinBox native over MAC inherits the facet from the TCP class and
            // has no legacy login to apply it to; the WinBox CLI transports cannot open a terminal on a clear session.
            TikConnectionType.WinboxNative, TikConnectionType.WinboxNativeMac,
        };

        [ClassInitialize]
        public static void RegisterSatelliteTransports(TestContext context)
            => Tik4NetSsh.Register();   // idempotent; makes TikConnectionType.Ssh creatable like a built-in

        private static readonly Func<object, System.Security.Cryptography.X509Certificates.X509Certificate,
            System.Security.Cryptography.X509Certificates.X509Chain,
            System.Net.Security.SslPolicyErrors, bool> CertCallback = (a, b, c, d) => true;

        // Every value differs from every default, so a value that did not travel cannot look like one that did.
        private static TikConnectionSetup NonDefaultSetup() => new TikConnectionSetup("192.0.2.1", "user", "pwd")
        {
            ConnectTimeout = TimeSpan.FromSeconds(7),
            ReceiveTimeout = TimeSpan.FromSeconds(11),
            SendTimeout = TimeSpan.FromSeconds(13),
            Encoding = Encoding.ASCII,
            SendTagWithSyncCommand = true,
            DebugEnabled = true,
            RouterMac = "AA:BB:CC:DD:EE:FF",
            CancellationMode = TikCancellationMode.AbandonAndClose,
            CliReadPageSize = 37,
            CliFieldSeparator = "#|#",
            CatalogCachePath = "C:/t4n-matrix-cache",
            AllowInvalidCertificate = false,
            CertificateFingerprint = CertificatePin,
            CertificateValidationCallback = new System.Net.Security.RemoteCertificateValidationCallback(CertCallback),
            SshHostKeyFingerprint = SshHostKeyPin,
            AllowLegacyWinboxLogin = true,
        };

        private const string CertificatePin = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
        private const string SshHostKeyPin = "SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU";

        // ── The universal options ─────────────────────────────────────────────

        [TestMethod]
        public void EveryTransportReceivesEveryUniversalOption()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    Assert.AreEqual(TimeSpan.FromMilliseconds(7000), conn.ConnectTimeout, type + ": ConnectTimeout");
                    Assert.AreEqual(TimeSpan.FromMilliseconds(11000), conn.ReceiveTimeout, type + ": ReceiveTimeout");
                    Assert.AreEqual(TimeSpan.FromMilliseconds(13000), conn.SendTimeout, type + ": SendTimeout");
                    Assert.AreSame(Encoding.ASCII, conn.Encoding, type + ": Encoding");
                    Assert.IsTrue(conn.DebugEnabled, type + ": DebugEnabled");
                }
            }
        }

        [TestMethod]
        public void DebugEnabledLeftUnsetKeepsTheTransportDefault()
        {
            // null is "don't touch", which is not the same as false: the transports default it to
            // Debugger.IsAttached, and an unset option must not turn that off.
            var setup = new TikConnectionSetup("192.0.2.1", "user", "pwd") { DebugEnabled = null };
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                    Assert.AreEqual(System.Diagnostics.Debugger.IsAttached, conn.DebugEnabled, type.ToString());
            }
        }

        [TestMethod]
        public void TheLongestAndTheInfiniteTimeoutReachTheTransportUnchanged()
        {
            // TimeSpan.MaxValue in milliseconds does not fit an int, so the setter refuses it rather than clamp it
            // (ConnectionTimeoutRuleTests); the longest span it takes, and "no bound", arrive as they were set.
            var longest = TimeSpan.FromMilliseconds(int.MaxValue);
            var setup = new TikConnectionSetup("192.0.2.1", "user", "pwd")
            {
                ConnectTimeout = longest,
                ReceiveTimeout = System.Threading.Timeout.InfiniteTimeSpan,
                SendTimeout = longest,
            };
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    Assert.AreEqual(longest, conn.ConnectTimeout, type.ToString());
                    Assert.AreEqual(System.Threading.Timeout.InfiniteTimeSpan, conn.ReceiveTimeout, type.ToString());
                    Assert.AreEqual(longest, conn.SendTimeout, type.ToString());
                }
            }
        }

        // ── The three interface-scoped options ────────────────────────────────

        [TestMethod]
        public void TheCertificateOptionsReachExactlyTheTlsTransports()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = TlsTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikTlsConnection, type + ": ITikTlsConnection");
                    if (!expected)
                        continue;

                    var tls = (ITikTlsConnection)conn;
                    Assert.IsFalse(tls.AllowInvalidCertificate, type + ": AllowInvalidCertificate");
                    Assert.AreEqual(CertificatePin, tls.CertificateFingerprint, type + ": CertificateFingerprint");
                    Assert.AreSame(setup.CertificateValidationCallback, tls.CertificateValidationCallback,
                        type + ": CertificateValidationCallback");
                }
            }
        }

        [TestMethod]
        public void TheRouterMacReachesExactlyTheMacLayerTransports()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = MacLayerTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikMacLayerConnection, type + ": ITikMacLayerConnection");
                    if (expected)
                        Assert.AreEqual("AA:BB:CC:DD:EE:FF", ((ITikMacLayerConnection)conn).RouterMac, type.ToString());
                }
            }
        }

        [TestMethod]
        public void TheCancellationModeReachesExactlyTheCliTransports()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = CancellationModeTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikCancellationModeConnection,
                        type + ": ITikCancellationModeConnection");
                    if (expected)
                        Assert.AreEqual(TikCancellationMode.AbandonAndClose,
                            ((ITikCancellationModeConnection)conn).CancellationMode, type.ToString());
                }
            }
        }

        [TestMethod]
        public void TheCliReadPageSizeReachesExactlyTheTerminalTransports()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = PagedReadTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikCliPagedReadConnection,
                        type + ": ITikCliPagedReadConnection");
                    if (expected)
                        Assert.AreEqual(37, ((ITikCliPagedReadConnection)conn).CliReadPageSize, type.ToString());
                }
            }
        }

        [TestMethod]
        public void TheCliFieldSeparatorReachesExactlyTheTerminalTransports()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = PagedReadTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikCliFieldSeparatorConnection, type + ": ITikCliFieldSeparatorConnection");
                    if (expected)
                        Assert.AreEqual("#|#", ((ITikCliFieldSeparatorConnection)conn).CliFieldSeparator, type.ToString());
                }
            }
        }

        [TestMethod]
        public void ASetupThatSaysNothingGivesTheTerminalTransportsTheDefaultSeparator_AndNullTurnsItOff()
        {
            foreach (var type in PagedReadTransports)
            {
                using (var conn = new TikConnectionSetup("192.0.2.1", "user", "pwd").CreateUnopened(type))
                    Assert.AreEqual(TikConnectionSetup.DefaultCliFieldSeparator,
                        ((ITikCliFieldSeparatorConnection)conn).CliFieldSeparator, type.ToString());
                using (var conn = new TikConnectionSetup("192.0.2.1", "user", "pwd") { CliFieldSeparator = null }.CreateUnopened(type))
                    Assert.IsNull(((ITikCliFieldSeparatorConnection)conn).CliFieldSeparator, type.ToString());
            }
        }

        [TestMethod]
        public void TheSshKeyReachesTheSshTransport_AndIsRefusedEverywhereElse()
        {
            // A key is a credential: a transport that dropped it would try the password instead, so it is refused at
            // Create rather than skipped like the certificate options.
            var setup = new TikConnectionSetup("192.0.2.1", "user", "pwd")
            {
                SshPrivateKey = "-----BEGIN OPENSSH PRIVATE KEY-----",
                SshPrivateKeyPassphrase = "not-a-secret",
            };
            foreach (var type in AllTransports)
            {
                if (type == TikConnectionType.Ssh)
                {
                    using (var conn = setup.CreateUnopened(type))
                    {
                        var ssh = (ITikSshKeyConnection)conn;
                        Assert.AreEqual(setup.SshPrivateKey, ssh.SshPrivateKey);
                        Assert.AreEqual(setup.SshPrivateKeyPassphrase, ssh.SshPrivateKeyPassphrase);
                    }
                    continue;
                }
                var ex = Assert.ThrowsException<NotSupportedException>(() => setup.CreateUnopened(type).Dispose(), type.ToString());
                StringAssert.Contains(ex.Message, "SshPrivateKey", type.ToString());
            }
        }

        [TestMethod]
        public void TheSshHostKeyPinReachesTheSshTransport_AndIsSkippedEverywhereElse()
        {
            // A setting, not a credential: a transport with no SSH host key has nothing to pin, and a setup shared across
            // transports (a connection string) must still open them. The SSH transport is the only one with the facet.
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    Assert.AreEqual(type == TikConnectionType.Ssh, conn is ITikSshKeyConnection, type + ": ITikSshKeyConnection");
                    if (conn is ITikSshKeyConnection ssh)
                        Assert.AreEqual(SshHostKeyPin, ssh.SshHostKeyFingerprint, type.ToString());
                }
            }
        }

        [TestMethod]
        public void TheLegacyWinboxLoginOptInReachesExactlyTheWinboxNativeTransports_AndIsOffByDefault()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = LegacyWinboxLoginTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikWinboxLegacyLoginConnection, type + ": ITikWinboxLegacyLoginConnection");
                    if (expected)
                        Assert.IsTrue(((ITikWinboxLegacyLoginConnection)conn).AllowLegacyWinboxLogin, type.ToString());
                }
                using (var conn = new TikConnectionSetup("192.0.2.1", "user", "pwd").CreateUnopened(type))
                    if (conn is ITikWinboxLegacyLoginConnection legacy)
                        Assert.IsFalse(legacy.AllowLegacyWinboxLogin, type + ": the unencrypted login must be asked for");
            }
        }

        [TestMethod]
        public void ASetupWithoutPinsLeavesBothPinsUnset()
        {
            var setup = new TikConnectionSetup("192.0.2.1", "user", "pwd");
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    if (conn is ITikTlsConnection tls)
                        Assert.IsNull(tls.CertificateFingerprint, type.ToString());
                    if (conn is ITikSshKeyConnection ssh)
                        Assert.IsNull(ssh.SshHostKeyFingerprint, type.ToString());
                }
            }
        }

        [TestMethod]
        public void ASetupWithoutAKeyLeavesTheSshTransportOnThePassword()
        {
            using (var conn = new TikConnectionSetup("192.0.2.1", "user", "pwd").CreateUnopened(TikConnectionType.Ssh))
                Assert.IsNull(((ITikSshKeyConnection)conn).SshPrivateKey);
        }

        [TestMethod]
        public void AnSshKeyThroughARomonAgentIsRefused()
        {
            var setup = new TikConnectionSetup(TikRouterAddress.FromRomonId("AA:BB:CC:DD:EE:FF"), "target-user", "")
            {
                RomonAgentSetup = new TikRomonAgentSetup("192.0.2.1", "agent-user", ""),
                SshPrivateKey = "-----BEGIN OPENSSH PRIVATE KEY-----",
            };

            var ex = Assert.ThrowsException<NotSupportedException>(() => setup.CreateUnopened(TikConnectionType.Ssh).Dispose());
            StringAssert.Contains(ex.Message, "RoMON");
        }

        [TestMethod]
        public void AnUnreadableKeyIsReportedAsTheKey_NotAsARefusedLogin()
        {
            var setup = new TikConnectionSetup("192.0.2.1", "user", "") { SshPrivateKey = "not a key" };
            using (var conn = setup.CreateUnopened(TikConnectionType.Ssh))
            {
                var ex = Assert.ThrowsException<ArgumentException>(() => conn.Open("192.0.2.1", "user", ""));
                StringAssert.Contains(ex.Message, "SshPrivateKey");
            }
        }

        [TestMethod]
        public void TheCatalogCachePathReachesExactlyTheCachingTransports()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = CatalogCacheTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikCatalogCacheConnection, type + ": ITikCatalogCacheConnection");
                    if (expected)
                        Assert.AreEqual("C:/t4n-matrix-cache", ((ITikCatalogCacheConnection)conn).CatalogCachePath, type.ToString());
                }
            }
        }

        [TestMethod]
        public void ASetupThatSaysNothingGivesTheCachingTransportsTheDefaultDirectory_AndNullTurnsItOff()
        {
            foreach (var type in CatalogCacheTransports)
            {
                using (var conn = new TikConnectionSetup("192.0.2.1", "user", "pwd").CreateUnopened(type))
                    Assert.AreEqual(TikConnectionSetup.DefaultCatalogCachePath,
                        ((ITikCatalogCacheConnection)conn).CatalogCachePath, type.ToString());
                using (var conn = new TikConnectionSetup("192.0.2.1", "user", "pwd") { CatalogCachePath = null }.CreateUnopened(type))
                    Assert.IsNull(((ITikCatalogCacheConnection)conn).CatalogCachePath, type.ToString());
            }
        }

        [TestMethod]
        public void ASetupThatSaysNothingLeavesEachTransportOnItsOwnPagingDefault()
        {
            // The option is nullable for this: writing an unasked-for value here would flatten the MAC
            // layer's default to whatever the setup happened to be constructed with.
            var setup = new TikConnectionSetup("192.0.2.1", "user", "pwd");
            foreach (var type in PagedReadTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    int expected = PagingByDefaultTransports.Contains(type)
                        ? TikConnectionSetup.DefaultCliReadPageSize
                        : 0;
                    Assert.AreEqual(expected, ((ITikCliPagedReadConnection)conn).CliReadPageSize, type.ToString());
                }
            }
        }

        [TestMethod]
        public void TheTagFlagReachesExactlyTheTaggingTransports()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    bool expected = TaggedTransports.Contains(type);
                    Assert.AreEqual(expected, conn is ITikTaggedConnection, type + ": ITikTaggedConnection");
                    Assert.AreEqual(expected, conn.Supports(TikConnectionCapability.Tagging),
                        type + ": the Tagging capability and the interface must agree");
                    if (expected)
                        Assert.IsTrue(((ITikTaggedConnection)conn).SendTagWithSyncCommand, type.ToString());
                }
            }
        }

        [TestMethod]
        public void SafeModeIsOfferedByExactlyTheTransportsThatDeclareIt()
        {
            // The interface and the capability flag answer the same question, and a caller may use either.
            foreach (var type in AllTransports)
            {
                using (var conn = TikConnectionRegistry.Create(type))
                    Assert.AreEqual(conn.Supports(TikConnectionCapability.SafeMode),
                        conn is ITikSafeModeConnection, type.ToString());
            }
        }

        [TestMethod]
        public void TheFakeConnectionsFlagsAgreeWithTheInterfacesItImplements()
        {
            // The same invariant as the two tests above, applied to tik4net.testing's fake — a test double
            // whose flags and interfaces disagreed would teach callers a rule the real transports keep.
            using (var fake = new tik4net.Testing.TikFakeConnection())
            {
                Assert.AreEqual(fake.Supports(TikConnectionCapability.SafeMode), fake is ITikSafeModeConnection,
                    "SafeMode");
                // Cast through object: the compiler knows the fake's type and would fold the second test to
                // a constant, which is a warning and, worse, stops it being a test.
                Assert.AreEqual(fake.Supports(TikConnectionCapability.Tagging),
                    (object)fake is ITikTaggedConnection, "Tagging");
            }
        }

        [TestMethod]
        public void SafeModeCannotEvenBeAskedAboutWhereItDoesNotExist()
        {
            // This used to be "the safe-mode query is answerable even where Safe Mode is not": an extension on
            // ITikConnection answered false on REST so that a finally block asking "am I holding safe mode?"
            // did not throw on the way out. The shim is gone and the guarantee got stronger — REST does not
            // implement ITikSafeModeConnection, so that finally block does not compile against a REST
            // connection rather than needing to be defended at runtime.
            using (var rest = TikConnectionRegistry.Create(TikConnectionType.Rest))
            {
                Assert.IsFalse(rest is ITikSafeModeConnection,
                    "REST is stateless — there is no session to bind a rollback to, so the facet must be absent");
                Assert.IsFalse(rest.Supports(TikConnectionCapability.SafeMode),
                    "and the flag must agree with the type");
            }

            // The transports that DO have it carry the facet, so no cast-and-hope is needed.
            foreach (var type in new[] { TikConnectionType.Api, TikConnectionType.Telnet,
                                         TikConnectionType.WinboxNative })
                using (var conn = TikConnectionRegistry.Create(type))
                    Assert.IsTrue(conn is ITikSafeModeConnection, type.ToString());
        }

        [TestMethod]
        public void ATransportThatTakesNoCancellationModeCancelsForReal()
        {
            // The justification for leaving the option off, asserted rather than asserted-in-a-comment: a
            // transport only gets to ignore CancellationMode because a cancel there is genuine.
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var conn = setup.CreateUnopened(type))
                {
                    if (conn is ITikCancellationModeConnection)
                        continue;
                    Assert.IsTrue(conn.Supports(TikConnectionCapability.CancelInFlight),
                        type + " implements neither ITikCancellationModeConnection nor CancelInFlight — a "
                        + "cancellation on it is then neither real nor configurable");
                }
            }
        }

        // ── The two entry points ──────────────────────────────────────────────

        [TestMethod]
        public void EveryTransportIsReachableThroughBothEntryPoints()
        {
            var setup = NonDefaultSetup();
            foreach (var type in AllTransports)
            {
                using (var viaSetup = setup.CreateUnopened(type))
#pragma warning disable CS0618 // the obsolete entry point is the subject: it must still reach every transport
                using (var viaFactory = ConnectionFactory.CreateConnection(type))
#pragma warning restore CS0618
                    Assert.AreEqual(viaSetup.GetType(), viaFactory.GetType(), type.ToString());
            }
        }

        [TestMethod]
        public void ConnectionFactoryHandsOutTransportDefaults()
        {
            // The documented difference between the two entry points: the shim has no options object, so
            // what it returns carries the transport's own defaults and nothing of any setup.
            foreach (var type in AllTransports)
            {
                using (var conn = TikConnectionRegistry.Create(type))
                {
                    Assert.AreEqual(TimeSpan.FromMilliseconds(15000), conn.ConnectTimeout, type + ": ConnectTimeout");
                    Assert.AreEqual(TimeSpan.FromMilliseconds(30000), conn.ReceiveTimeout, type + ": ReceiveTimeout");
                    // Tagging is on by default since 4.0, and that default belongs to the transport rather
                    // than to the setup — a connection from the shim carries it too.
                    if (conn is ITikTaggedConnection tagged)
                        Assert.IsTrue(tagged.SendTagWithSyncCommand, type + ": SendTagWithSyncCommand");
                }
            }
        }

        [TestMethod]
        public void TheConfigureHookRunsAfterTheOptionsSoItCanOverrideThem()
        {
            var setup = NonDefaultSetup();
            using (var conn = setup.CreateUnopened(TikConnectionType.MacTelnet,
                c => ((ITikMacLayerConnection)c).RouterMac = "11:22:33:44:55:66"))
            {
                Assert.AreEqual("11:22:33:44:55:66", ((ITikMacLayerConnection)conn).RouterMac);
            }
        }

        [TestMethod]
        public void AnUndeclaredTransportIsRefusedAsAConfigurationMistake()
        {
            var setup = NonDefaultSetup();
            var ex = Assert.ThrowsException<InvalidOperationException>(
                () => setup.CreateUnopened((TikConnectionType)9999));
            StringAssert.Contains(ex.Message, "not a declared TikConnectionType");
        }

        [TestMethod]
        public void TheMatrixCoversEveryConnectionTypeTheEnumDeclares()
        {
            // Otherwise a transport added to the enum is simply absent from every test above, and the
            // matrix stays green while covering less than it claims.
            var declared = Enum.GetNames(typeof(TikConnectionType));
            var covered = AllTransports.Select(t => t.ToString()).ToList();

            CollectionAssert.AreEquivalent(declared.ToList(), covered);
        }
    }
}
