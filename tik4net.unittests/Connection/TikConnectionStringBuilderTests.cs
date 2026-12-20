using System;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net;
using tik4net.Connection;
using tik4net.Ssh;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// <see cref="TikConnectionStringBuilder"/>: it reads and writes every key <see cref="TikConnectionSetup.FromConnectionString(string)"/>
    /// reads, keeps passwords as written, and <see cref="TikConnectionStringBuilder.AppliesTo"/> agrees with the interfaces
    /// <see cref="TikConnectionSetup.ApplyTo"/> routes each option through.
    /// </summary>
    [TestClass]
    public class TikConnectionStringBuilderTests
    {
        private const string CertificatePin = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
        private const string SshHostKeyPin = "SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU";

        [ClassInitialize]
        public static void RegisterSatelliteTransports(TestContext context) => Tik4NetSsh.Register();

        private static TikConnectionStringBuilder EveryKey() => new TikConnectionStringBuilder
        {
            Transport = TikConnectionType.WinboxCliMac,
            Host = "AA:BB:CC:DD:EE:01",
            User = "target",
            Password = "p;a=ss",
            Port = 8730,
            ConnectTimeout = TimeSpan.FromSeconds(7),
            ReceiveTimeout = TimeSpan.FromSeconds(13.5),
            SendTimeout = Timeout.InfiniteTimeSpan,
            Encoding = Encoding.ASCII,
            AllowInvalidCertificate = true,
            CertificateFingerprint = CertificatePin,
            SshHostKeyFingerprint = SshHostKeyPin,
            AllowLegacyWinboxLogin = true,
            CancellationMode = TikCancellationMode.AbandonAndClose,
            CliReadPageSize = 37,
            CliFieldSeparator = "",
            CatalogCachePath = "C:/t4n cache/",
            ValidateWrites = true,
            SendTagWithSyncCommand = false,
            DebugEnabled = true,
            RomonHost = "AA:BB:CC:DD:EE:FF",
            RomonUser = "agent",
            RomonPassword = "env:T4N_BUILDER_TEST_NOT_SET",
            RomonPort = 2222,
        };

        [TestMethod]
        public void EveryKeyHasAProperty()
        {
            // Every property set, every key written: a key added to the reader without a property here fails.
            string text = EveryKey().ConnectionString;
            var written = new TikConnectionStringBuilder(text);
            var keys = text.Split(';').Select(p => p.Split('=')[0]).ToList();

            foreach (string key in TikConnectionString.CanonicalKeys.Where(k => k != "routerMac"))
                CollectionAssert.Contains(keys, key);
            Assert.AreEqual(text, written.ConnectionString, "written, read back and written again: the same string");
            Assert.AreEqual(TikConnectionString.CanonicalKeys.Count(),
                typeof(TikConnectionStringBuilder).GetProperties().Count(p => p.Name != nameof(TikConnectionStringBuilder.ConnectionString)),
                "one property per key");
        }

        [TestMethod]
        public void TheStringItWritesOpensTheSetupItDescribes()
        {
            var builder = EveryKey();
            builder.RomonPassword = "agent-pass";
            builder.Port = null;            // a RoMON setup dials the agent's port
            var setup = TikConnectionSetup.FromConnectionString(builder.ConnectionString);

            Assert.AreEqual(TikConnectionType.WinboxCliMac, setup.ConnectionType);
            Assert.AreEqual("AA:BB:CC:DD:EE:01", setup.Address.RomonId);
            Assert.AreEqual("p;a=ss", setup.Password);
            Assert.AreEqual(TimeSpan.FromSeconds(7), setup.ConnectTimeout);
            Assert.AreEqual(TimeSpan.FromSeconds(13.5), setup.ReceiveTimeout);
            Assert.AreEqual(Timeout.InfiniteTimeSpan, setup.SendTimeout);
            Assert.AreEqual(Encoding.ASCII.WebName, setup.Encoding.WebName);
            Assert.IsTrue(setup.AllowInvalidCertificate);
            Assert.AreEqual(CertificatePin, setup.CertificateFingerprint);
            Assert.AreEqual(SshHostKeyPin, setup.SshHostKeyFingerprint);
            Assert.IsTrue(setup.AllowLegacyWinboxLogin);
            Assert.AreEqual(TikCancellationMode.AbandonAndClose, setup.CancellationMode);
            Assert.AreEqual(37, setup.CliReadPageSize);
            Assert.IsNull(setup.CliFieldSeparator, "an empty separator is none, and survives the round trip");
            Assert.AreEqual("C:/t4n cache/", setup.CatalogCachePath);
            Assert.IsTrue(setup.ValidateWrites);
            Assert.IsFalse(setup.SendTagWithSyncCommand);
            Assert.AreEqual(true, setup.DebugEnabled);
            Assert.AreEqual("AA:BB:CC:DD:EE:FF", setup.RomonAgentSetup!.Address.Mac);
            Assert.AreEqual("agent", setup.RomonAgentSetup.User);
            Assert.AreEqual("agent-pass", setup.RomonAgentSetup.Password);
            Assert.AreEqual(2222, setup.RomonAgentSetup.Port);
        }

        [TestMethod]
        public void ItReadsWhatFromConnectionStringReads_AliasesIncluded()
        {
            var builder = new TikConnectionStringBuilder("ConnectionType=telnet;Server=router.lan;UID=u;PWD=x;connectTimeout=00:00:15;debug=yes");

            Assert.AreEqual(TikConnectionType.Telnet, builder.Transport);
            Assert.AreEqual("router.lan", builder.Host);
            Assert.AreEqual("u", builder.User);
            Assert.AreEqual("x", builder.Password);
            Assert.AreEqual(TimeSpan.FromSeconds(15), builder.ConnectTimeout);
            Assert.AreEqual(true, builder.DebugEnabled);
            Assert.AreEqual("transport=Telnet;host=router.lan;user=u;password=x;connectTimeout=15;debug=true", builder.ConnectionString,
                "written under the canonical names");
        }

        [TestMethod]
        public void APasswordIsKeptAsWritten_AndNeverRead()
        {
            var builder = new TikConnectionStringBuilder("host=r;user=u;password=env:T4N_BUILDER_TEST_NOT_SET");

            Assert.AreEqual("env:T4N_BUILDER_TEST_NOT_SET", builder.Password);
            builder.Validate();     // the variable is not set, and Validate does not care
            Assert.ThrowsException<ArgumentException>(() => TikConnectionSetup.FromConnectionString(builder.ConnectionString),
                "the setup does read it");
        }

        [DataTestMethod]
        [DataRow("secret", "password=***")]
        [DataRow("plain:env:x", "password=***")]
        [DataRow("env:ROUTER_PASSWORD", "password=env:ROUTER_PASSWORD")]
        [DataRow("file:/run/secrets/router", "password=file:/run/secrets/router")]
        [DataRow("", "password=\"\"")]
        public void ToStringMasksAPasswordWrittenAsItself_NotAReference(string password, string expected)
        {
            var builder = new TikConnectionStringBuilder { Host = "r", User = "u", Password = password, RomonPassword = password };
            StringAssert.Contains(builder.ToString(), expected);
            StringAssert.Contains(builder.ToString(), "romon." + expected);
            Assert.AreEqual(password, new TikConnectionStringBuilder(builder.ConnectionString).Password);
        }

        [DataTestMethod]
        [DataRow("host=r;password=p", "user")]
        [DataRow("user=u", "host")]
        [DataRow("host=r;user=u;romon.user=a", "romon.host")]
        [DataRow("host=AA:BB:CC:DD:EE:01;user=u;romon.host=a", "romon.user")]
        [DataRow("host=r;routerMac=AA:BB:CC:DD:EE:FF;user=u;romon.host=a;romon.user=a", "routerMac")]
        [DataRow("host=r;user=u;certificateFingerprint=abc", "certificateFingerprint")]
        [DataRow("host=r;user=u;sshHostKeyFingerprint=SHA256:abc", "sshHostKeyFingerprint")]
        [DataRow("host=;user=u", "host")]
        [DataRow("host=r;routerMac=not-a-mac;user=u", "routerMac")]
        [DataRow("host=r;user=u;romon.host=a;romon.user=a", "RoMON id")]
        public void ValidateRefusesWhatTheSetupRefuses_AndTryValidateSaysTheSame(string connectionString, string named)
        {
            var builder = new TikConnectionStringBuilder(connectionString);   // each key is readable on its own
            var ex = Assert.ThrowsException<ArgumentException>(() => builder.Validate());
            StringAssert.Contains(ex.Message, named);

            Assert.IsFalse(builder.TryValidate(out string problem));
            StringAssert.StartsWith(ex.Message, problem!);
            var fromString = Assert.ThrowsException<ArgumentException>(() => TikConnectionSetup.FromConnectionString(connectionString));
            Assert.AreEqual(ex.Message, fromString.Message, "the setup refuses it in the same words");
        }

        [TestMethod]
        public void TryValidateAcceptsWhatValidateAccepts()
        {
            var builder = EveryKey();
            builder.Validate();
            Assert.IsTrue(builder.TryValidate(out string problem));
            Assert.IsNull(problem);
        }

        [DataTestMethod]
        [DataRow("host=r;tranport=Api", "tranport")]
        [DataRow("host=r;port=eighty", "port")]
        [DataRow("host=r;connectTimeout=0", "connectTimeout")]
        [DataRow("host=r;server=s", "host")]
        public void AStringThatCannotBeReadLeavesTheBuilderAsItWas(string connectionString, string named)
        {
            var builder = new TikConnectionStringBuilder("host=before;user=u");
            var ex = Assert.ThrowsException<ArgumentException>(() => builder.ConnectionString = connectionString);
            StringAssert.Contains(ex.Message, named);
            Assert.AreEqual("host=before;user=u", builder.ConnectionString);
        }

        [TestMethod]
        public void AnEmptyStringClearsEveryKey()
        {
            var builder = new TikConnectionStringBuilder("host=r;user=u") { ConnectionString = "" };
            Assert.AreEqual(string.Empty, builder.ConnectionString);
            Assert.IsNull(builder.Host);
        }

        [TestMethod]
        public void NullRemovesAKey_AndAnEmptyPinIsNoPin()
        {
            var builder = new TikConnectionStringBuilder("host=r;user=u;port=1;certificateFingerprint=" + CertificatePin);
            builder.Port = null;
            builder.CertificateFingerprint = "";
            Assert.AreEqual("host=r;user=u", builder.ConnectionString);
        }

        [TestMethod]
        public void ATimeoutIsWrittenAsSecondsWhenItCanBe()
        {
            var builder = new TikConnectionStringBuilder
            {
                ConnectTimeout = TimeSpan.FromMilliseconds(2500),
                ReceiveTimeout = TimeSpan.FromTicks(1),
                SendTimeout = Timeout.InfiniteTimeSpan,
            };
            Assert.AreEqual("connectTimeout=2.5;receiveTimeout=00:00:00.0000001;sendTimeout=infinite", builder.ConnectionString);
            Assert.AreEqual(TimeSpan.FromTicks(1), new TikConnectionStringBuilder(builder.ConnectionString).ReceiveTimeout);
        }

        [TestMethod]
        public void AValueTheSetupWouldRefuseIsRefusedAsItIsSet()
        {
            var builder = new TikConnectionStringBuilder();
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => builder.ConnectTimeout = TimeSpan.Zero);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => builder.ReceiveTimeout = TimeSpan.FromDays(30));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => builder.Transport = (TikConnectionType)9999);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => builder.CancellationMode = (TikCancellationMode)9999);
            Assert.AreEqual(string.Empty, builder.ConnectionString);
        }

        // ── AppliesTo against the interfaces ApplyTo routes through ──────────

        [TestMethod]
        public void AppliesToAgreesWithTheInterfacesEachOptionTravelsThrough()
        {
            foreach (TikConnectionType transport in Enum.GetValues(typeof(TikConnectionType)))
            {
                using (var conn = TikConnectionRegistry.Create(transport))
                {
                    void Same(bool facet, params string[] keys)
                    {
                        foreach (string key in keys)
                            Assert.AreEqual(facet, TikConnectionStringBuilder.AppliesTo(transport, key), transport + ": " + key);
                    }

                    Same(conn is ITikMacLayerConnection, "routerMac");
                    Same(conn is ITikSshKeyConnection, "sshHostKeyFingerprint");
                    Same(conn is ITikWinboxLegacyLoginConnection, "allowLegacyWinboxLogin");
                    Same(conn is ITikCancellationModeConnection, "cancellationMode");
                    Same(conn is ITikCliPagedReadConnection, "cliReadPageSize");
                    Same(conn is ITikCliFieldSeparatorConnection, "cliFieldSeparator");
                    Same(conn is ITikCatalogCacheConnection, "catalogCachePath");
                    Same(conn is ITikTaggedConnection, "sendTagWithSyncCommand");
                    Same(conn is ITikMenuSchemaConnection, "validateWrites");
                    Same(conn is ITikRomonConnection, "romon.host", "romon.user", "romon.password", "romon.port");
                    Same(true, "transport", "host", "user", "password", "port", "connectTimeout", "receiveTimeout",
                        "sendTimeout", "encoding", "debug");

                    // One class serves the plain and the TLS form of the API and REST, so the facet is on both; the
                    // certificate is used only by the TLS form.
                    bool tls = transport == TikConnectionType.ApiSsl || transport == TikConnectionType.RestSsl;
                    Assert.IsTrue(!tls || conn is ITikTlsConnection, transport + ": a TLS transport has the facet");
                    Same(tls, "allowInvalidCertificate", "certificateFingerprint");
                }
            }
        }

        [TestMethod]
        public void AppliesToTakesAnAlias_AndRefusesAnUnknownKey()
        {
            Assert.IsTrue(TikConnectionStringBuilder.AppliesTo(TikConnectionType.MacTelnet, "MAC"));
            Assert.IsFalse(TikConnectionStringBuilder.AppliesTo(TikConnectionType.Api, "mac"));
            var ex = Assert.ThrowsException<ArgumentException>(() => TikConnectionStringBuilder.AppliesTo(TikConnectionType.Api, "tranport"));
            Assert.AreEqual("key", ex.ParamName);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => TikConnectionStringBuilder.AppliesTo((TikConnectionType)9999, "host"));
        }
    }
}
