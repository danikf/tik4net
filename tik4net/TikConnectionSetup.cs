using System;
using System.Net.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;
using tik4net.Helpers;

namespace tik4net
{
    /// <summary>
    /// The entry point for creating and opening MikroTik connections: one object carrying the router
    /// coordinates and every connection option, and one <see cref="Create(TikConnectionType)"/> that applies
    /// them and opens the transport you name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every option here applies on every transport it can mean anything on</b>, and that is enforced by a
    /// unit-test matrix rather than by the property names lining up. The options that are not universal are
    /// the ones a transport declares an interest in by implementing an interface —
    /// <see cref="ITikTlsConnection"/> (the certificate options), <see cref="ITikSshKeyConnection"/> (the SSH key and
    /// host-key pin), <see cref="ITikMacLayerConnection"/>
    /// (<see cref="RouterMac"/>) and <see cref="ITikCancellationModeConnection"/>
    /// (<see cref="CancellationMode"/>) — so a transport either receives an option or provably has no use
    /// for it. There is no third case where a value is set here and quietly dropped.
    /// </para>
    /// <para>
    /// <see cref="ConnectionFactory"/> remains as a compatibility shim over the same machinery, and its create
    /// and open members are marked <c>[Obsolete]</c> (a warning): its short overloads have no
    /// options object, so a connection from them carries the transport's <b>own defaults</b>. Each warning
    /// names the call on this class that replaces it.
    /// </para>
    /// <para>
    /// The router is named by a <see cref="TikRouterAddress"/> — a host, a MAC, or both. A MAC-only setup is
    /// legitimate and is what the MAC-layer transports exist for (a router with no IP address); asking an IP
    /// transport for one fails at <see cref="CreateUnopened(TikConnectionType, Action{ITikConnection})"/> with a message naming the missing coordinate.
    /// </para>
    /// <example>
    /// <code>
    /// var setup = new TikConnectionSetup("192.168.88.1", "admin", "")
    /// {
    ///     ConnectTimeout = TimeSpan.FromSeconds(5),
    ///     AllowInvalidCertificate = false,
    /// };
    /// using var conn = setup.Create(TikConnectionType.ApiSsl);
    ///
    /// // A router with no IP address — reachable only over the MAC layer:
    /// var macSetup = new TikConnectionSetup(TikRouterAddress.FromMac("AA:BB:CC:DD:EE:FF"), "admin", "");
    /// using var macConn = macSetup.CreateMacTelnetConnection();
    /// </code>
    /// </example>
    /// </remarks>
    public sealed class TikConnectionSetup
    {
        /// <summary>
        /// Where the router is: a host name / IP address, a MAC address, or both. Which of the two a
        /// transport needs is decided when the connection is created — see <see cref="CreateUnopened(TikConnectionType, Action{ITikConnection})"/>.
        /// </summary>
        public TikRouterAddress Address { get; }

        /// <summary>
        /// Router host name or IP address, or <c>null</c> when the setup addresses the router by MAC alone
        /// (which only the MAC-layer transports can use). Shorthand for <see cref="Address"/>.
        /// </summary>
        public string? Host => Address.Host;

        /// <summary>RouterOS user name used for authentication.</summary>
        public string User { get; }
        /// <summary>Password for <see cref="User"/> (may be empty) — the password itself, any prefix
        /// (<see cref="TikPassword"/>) already read.</summary>
        public string Password { get; }

        /// <summary>Optional port override. When null the transport default is used: <see cref="TikConnectionTypeExtensions.DefaultPort"/>.</summary>
        public int? Port { get; set; }

        /// <summary>
        /// Default rows per slice on the transports that page by default — the MAC-layer terminals.
        /// </summary>
        /// <remarks>
        /// 100 rows is roughly 20 KB of terminal output for a wide table, which the MAC carrier delivers
        /// without falling behind. Measured against a 1672-row mangle table: 100, 50 and 25 all returned every
        /// row, six runs out of six, where the unpaged read returned 413 rows or timed out.
        /// </remarks>
        public const int DefaultCliReadPageSize = 100;

        /// <summary>
        /// Rows per slice for reads on a terminal transport, <c>0</c> to force single-command reads, or
        /// <c>null</c> (the default) to leave each transport on its own default — see
        /// <see cref="ITikCliPagedReadConnection.CliReadPageSize"/>.
        /// </summary>
        public int? CliReadPageSize { get; set; }

        /// <summary>
        /// The default <see cref="CliFieldSeparator"/>: three printable characters no RouterOS value is expected to hold.
        /// </summary>
        public const string DefaultCliFieldSeparator = "~^~";

        /// <summary>
        /// The separator between fields of a read on a terminal transport, or <c>null</c> to read as-value only — see
        /// <see cref="ITikCliFieldSeparatorConnection.CliFieldSeparator"/>. Defaults to
        /// <see cref="DefaultCliFieldSeparator"/>.
        /// </summary>
        public string? CliFieldSeparator { get; set; } = DefaultCliFieldSeparator;

        /// <summary>
        /// The default <see cref="CatalogCachePath"/>: <c>tik4net</c> under the user's local application data, on every OS —
        /// <c>%LOCALAPPDATA%\tik4net</c> on Windows, <c>$XDG_DATA_HOME/tik4net</c> or <c>~/.local/share/tik4net</c> on
        /// Linux, <c>~/.local/share/tik4net</c> on macOS (<see cref="Environment.SpecialFolder.LocalApplicationData"/>).
        /// </summary>
        /// <remarks>
        /// <para>A directory of the user's own, because the transports trust what they read there (the WinBox native
        /// <c>.jg</c> catalog maps field names to M2 keys): on most Linux hosts the temporary directory is the shared
        /// <c>/tmp</c>, where another local user could create the directory first. Under it are <c>plugins/</c> and
        /// <c>lists/</c> (WinBox native) and <c>cli-schema/</c> (the terminal transports). Nothing secret is stored.</para>
        /// <para>Only where the platform reports no local application data folder (no home directory) is it
        /// <c>tik4net</c> under the temporary directory. MikroTik WinBox's own cache is never read or written.</para>
        /// </remarks>
        public static string DefaultCatalogCachePath
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return System.IO.Path.Combine(string.IsNullOrEmpty(local) ? System.IO.Path.GetTempPath() : local, "tik4net");
            }
        }

        /// <summary>
        /// The directory where a transport keeps what it learns about a router's menus for the next connection, or
        /// <c>null</c> for nothing on disk — see <see cref="ITikCatalogCacheConnection"/>: the WinBox native transports'
        /// <c>.jg</c> catalog and the terminal transports' menu grammar. Defaults to <see cref="DefaultCatalogCachePath"/>.
        /// </summary>
        public string? CatalogCachePath { get; set; } = DefaultCatalogCachePath;

        /// <summary>
        /// Checks an entity write against the router's own argument list before sending it
        /// (<see cref="TikMenuSchemaExtensions.DescribeMenu(ITikConnection, string)"/>, asked once per menu). A renamed
        /// field (<c>TikPropertyAttribute.AlternateNames</c>) is written under the name the router takes; a field it takes
        /// under none of its names throws <see cref="TikUnknownFieldException"/> and nothing is sent —
        /// <c>SaveListDifferences</c> checks every row before the first one is written. Default <c>false</c>.
        /// </summary>
        /// <remarks>
        /// Entity writes only (<c>Save</c>, <c>SaveListDifferences</c>); a command a caller builds is sent as written.
        /// Skipped where the router cannot describe the menu (RouterOS 6 over the API) and on WinBox native, which
        /// already refuses a field it has no key for before sending. Applied to every transport that declares
        /// <see cref="TikConnectionCapability.MenuSchema"/>.
        /// </remarks>
        public bool ValidateWrites { get; set; }

        /// <summary>
        /// How long opening the connection may take before it fails. Default 15 s.
        /// Applied to <see cref="ITikConnection.ConnectTimeout"/> on every transport.
        /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no bound of its own.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Set to zero, a negative span other than
        /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>, or more than <see cref="int.MaxValue"/> milliseconds.</exception>
        public TimeSpan ConnectTimeout
        {
            get => _connectTimeout;
            set => _connectTimeout = TikTimeouts.Check(value, nameof(value));
        }
        private TimeSpan _connectTimeout = TimeSpan.FromSeconds(15);

        /// <summary>
        /// How long one command may wait for its answer. Default 30 s. Applied to
        /// <see cref="ITikConnection.ReceiveTimeout"/>. Bounds a command, not the connection: an idle
        /// connection with nothing in flight is not subject to it.
        /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no bound of its own.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">As <see cref="ConnectTimeout"/>.</exception>
        public TimeSpan ReceiveTimeout
        {
            get => _receiveTimeout;
            set => _receiveTimeout = TikTimeouts.Check(value, nameof(value));
        }
        private TimeSpan _receiveTimeout = TimeSpan.FromSeconds(30);

        /// <summary>
        /// How long a send may take before it fails. Default 30 s. Applied to
        /// <see cref="ITikConnection.SendTimeout"/>. <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no bound
        /// of its own.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">As <see cref="ConnectTimeout"/>.</exception>
        public TimeSpan SendTimeout
        {
            get => _sendTimeout;
            set => _sendTimeout = TikTimeouts.Check(value, nameof(value));
        }
        private TimeSpan _sendTimeout = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Wire text encoding, applied to <see cref="ITikConnection.Encoding"/>. Default UTF-8, which is
        /// what RouterOS 7 speaks; set <see cref="System.Text.Encoding.ASCII"/> only for a RouterOS 6.x
        /// router that predates UTF-8 support.
        /// </summary>
        public Encoding Encoding { get; set; } = Encoding.UTF8;

        /// <summary>
        /// Applied to <see cref="ITikTaggedConnection.SendTagWithSyncCommand"/>. The transports that
        /// correlate replies by their own means do not implement that interface and never see it.
        /// </summary>
        /// <remarks>
        /// <b>The default is <c>true</c> since 4.0.</b> It costs one tagged word per command, and without it
        /// two threads sharing one API connection cross-deliver rows — a wrong <i>answer</i> rather than an
        /// error, which is the worst way for a default to be wrong. Set it to <c>false</c> only to keep the
        /// wire byte-identical to 3.x.
        /// </remarks>
        public bool SendTagWithSyncCommand { get; set; } = true;

        /// <summary>
        /// Applied to <see cref="ITikConnection.DebugEnabled"/> when set. <c>null</c> (the default) leaves
        /// the transport's own default, which is "on when a debugger is attached".
        /// </summary>
        public bool? DebugEnabled { get; set; }

        /// <summary>
        /// Router MAC address as <c>"AA:BB:CC:DD:EE:FF"</c> for the MAC-layer transports (MAC-Telnet,
        /// WinBox CLI over MAC, WinBox native over MAC), which is what identifies the router there.
        /// Applied through <see cref="ITikMacLayerConnection"/>, so an IP transport never sees it.
        /// </summary>
        /// <remarks>
        /// Setting it here is the same thing as putting the MAC in <see cref="Address"/> and overrides it;
        /// <c>null</c> (the default) means "whatever the address says". With no MAC from either, a MAC
        /// transport discovers one by MNDP broadcast from <see cref="Host"/>, which costs up to 5 s on
        /// every open — and a setup that has no host either cannot do that and is rejected at
        /// <see cref="CreateUnopened(TikConnectionType, Action{ITikConnection})"/>.
        /// </remarks>
        public string? RouterMac { get; set; }

        /// <summary>The MAC actually applied to a MAC-layer connection: the explicit option, else the address.</summary>
        private string? EffectiveRouterMac => RouterMac ?? Address.Mac;

        /// <summary>
        /// What a <see cref="CancellationToken"/> cancelled <b>after</b> a command was dispatched may do to
        /// the connection. Applies to the CLI transports (Telnet, SSH, MAC-Telnet, WinBox CLI over TCP and
        /// over MAC), whose terminal byte stream has no point to resynchronize on; the API, REST and native
        /// WinBox cancel for real and do not implement <see cref="ITikCancellationModeConnection"/>
        /// (<see cref="TikConnectionCapability.CancelInFlight"/>). Defaults to
        /// <see cref="TikCancellationMode.Cooperative"/> — the connection is never left desynchronized.
        /// </summary>
        public TikCancellationMode CancellationMode { get; set; } = TikCancellationMode.Cooperative;

        /// <summary>
        /// When true, self-signed / invalid SSL certificates on the router are accepted. Applies to both
        /// API-SSL and REST-SSL; ignored when <see cref="CertificateValidationCallback"/> is set.
        /// </summary>
        /// <remarks>
        /// <b>The default is <c>false</c> since 4.0</b> — the certificate is validated against the OS trust
        /// store. A RouterOS device usually presents a self-signed certificate, so a lab or an internal
        /// deployment that has not installed a trusted one has to say so: set this to <c>true</c>, or better,
        /// pin the router's certificate through <see cref="CertificateValidationCallback"/>. "Encrypted but
        /// unauthenticated" is the setting that has to be asked for, not the one you get by not asking.
        /// </remarks>
        public bool AllowInvalidCertificate { get; set; }

        /// <summary>
        /// The router's certificate pinned by its SHA-256 fingerprint, applied to both API-SSL and REST-SSL
        /// (<see cref="ITikTlsConnection.CertificateFingerprint"/>), or <c>null</c> (the default) for no pin.
        /// </summary>
        /// <remarks>
        /// <para>64 hex digits, colons optional, any case: the <c>fingerprint</c> that <c>/certificate print</c> shows for
        /// the certificate on <c>/ip service</c> <c>api-ssl</c> / <c>www-ssl</c>. Read it once over a path you trust.</para>
        /// <para>When set, the router's certificate must have exactly this fingerprint, and chain and name errors are ignored
        /// — the way to trust a router's self-signed certificate, or one addressed by an IP it does not name, without
        /// accepting every certificate. It overrides <see cref="AllowInvalidCertificate"/>; a
        /// <see cref="CertificateValidationCallback"/> still wins over it. Another certificate fails the open with
        /// <see cref="TikConnectionHostKeyMismatchException"/>. A value not in this form throws
        /// <see cref="ArgumentException"/> here.</para>
        /// </remarks>
        /// <exception cref="ArgumentException">The value is not 32 bytes of hex.</exception>
        public string? CertificateFingerprint
        {
            get => _certificateFingerprint;
            set => _certificateFingerprint = value == null ? null
                : Checked(value, v => TikFingerprint.NormalizeCertificate(v, nameof(CertificateFingerprint)));
        }
        private string? _certificateFingerprint;

        /// <summary>
        /// Optional custom certificate validation, applied to both API-SSL and REST-SSL. When set, it
        /// takes full control over accept/reject, and <see cref="CertificateFingerprint"/> and
        /// <see cref="AllowInvalidCertificate"/> are ignored. Useful for trusting a private CA, or for a rule a
        /// fingerprint cannot state.
        /// </summary>
        public RemoteCertificateValidationCallback? CertificateValidationCallback { get; set; }

        /// <summary>
        /// The router's SSH host key pinned by its SHA-256 fingerprint (<see cref="ITikSshKeyConnection.SshHostKeyFingerprint"/>),
        /// or <c>null</c> (the default) to accept any host key. SSH only; the other transports have no SSH host key and do
        /// not receive it.
        /// </summary>
        /// <remarks>
        /// <para>The form <c>ssh-keygen -lf</c> prints and RouterOS 7 shows as <c>host-key-fingerprint</c> in
        /// <c>/ip ssh print</c>: <c>SHA256:</c> and the unpadded base64 of the digest. The prefix may be left out. Read it
        /// once over a path you trust.</para>
        /// <para>When set, a host key with another fingerprint fails the open with
        /// <see cref="TikConnectionHostKeyMismatchException"/>, before the password or the key is sent. <b>When
        /// <c>null</c>, SSH encrypts the session but does not check who answers</b>: a man in the middle receives the
        /// password. Through a RoMON agent the SSH session is the agent's, so this pins the agent's host key. A value not
        /// in this form throws <see cref="ArgumentException"/> here.</para>
        /// </remarks>
        /// <exception cref="ArgumentException">The value is not the base64 of a SHA-256 digest.</exception>
        public string? SshHostKeyFingerprint
        {
            get => _sshHostKeyFingerprint;
            set => _sshHostKeyFingerprint = value == null ? null
                : Checked(value, v => TikFingerprint.NormalizeSshHostKey(v, nameof(SshHostKeyFingerprint)));
        }
        private string? _sshHostKeyFingerprint;

        // Kept as the caller wrote it; the check only refuses a value no router could ever match.
        private static string Checked(string value, Func<string, string> normalize)
        {
            normalize(value);
            return value;
        }

        /// <summary>
        /// The SSH private key to log in with, as the text of the key file (OpenSSH or PEM), or <c>null</c> to log in
        /// with <see cref="Password"/> only. SSH only (<see cref="ITikSshKeyConnection"/>): a key set for another
        /// transport is refused when the connection is created, and so is a key with <see cref="RomonAgentSetup"/>.
        /// </summary>
        /// <remarks>
        /// <para>The key is tried first, and the password second when one is given. Load a key file with
        /// <c>File.ReadAllText</c>; a private key is not configuration text, so it has no connection-string key.</para>
        /// <para>On the router, the user's public key goes under <c>/user/ssh-keys</c> (<c>add key="ssh-ed25519 …"</c>
        /// on RouterOS 7, <c>import public-key-file=</c> on 6). A user with a key cannot log in with a password unless
        /// <c>/ip/ssh</c> <c>always-allow-password-login</c> is on.</para>
        /// </remarks>
        public string? SshPrivateKey { get; set; }

        /// <summary>The passphrase of an encrypted <see cref="SshPrivateKey"/>, or <c>null</c> when it has none.</summary>
        public string? SshPrivateKeyPassphrase { get; set; }

        /// <summary>
        /// Opts the WinBox native transport in to the unencrypted pre-6.43 MD5 login, for a router that does not answer
        /// EC-SRP5 (<see cref="ITikWinboxLegacyLoginConnection.AllowLegacyWinboxLogin"/>). Default <c>false</c>.
        /// </summary>
        /// <remarks>
        /// <para><b>The session after that login is in clear</b>, and its MD5 response can be cracked offline. The login
        /// exists only on RouterOS before 6.43, below the 6.49 that tik4net supports. Without the option such a router,
        /// or one that stays silent, fails the open with a <see cref="TikConnectionLoginException"/>, and nothing is
        /// downgraded; with it, the same silence selects the clear-text login, so a man in the middle who drops the
        /// EC-SRP5 reply reads the session.</para>
        /// <para>Applied to WinBox native over TCP. The WinBox CLI transports have no use for it (the terminal needs an
        /// encrypted session) and the MAC-layer carriers have no legacy login.</para>
        /// </remarks>
        public bool AllowLegacyWinboxLogin { get; set; }

        /// <summary>
        /// The RoMON agent to reach this router through, or <c>null</c> to connect directly. When set,
        /// <see cref="Address"/> must be the router's RoMON id (<see cref="TikRouterAddress.FromRomonId"/>), and
        /// <see cref="User"/>/<see cref="Password"/> are the router's own; the connection logs in to the agent
        /// first and continues into the router through the agent.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Which transports relay (<see cref="SupportsRomon"/>): <b>Telnet, SSH and MAC-Telnet</b>, through
        /// <c>/tool romon ssh</c> in the agent's shell (<see cref="TikRomonRelay.Ssh"/>), and the four <b>WinBox</b>
        /// transports — WinBox CLI and WinBox native, over TCP or the MAC layer — through the agent's own WinBox
        /// relay, as WinBox itself connects over RoMON (<see cref="TikRomonRelay.Winbox"/>). Every other transport is
        /// refused at <see cref="CreateUnopened(TikConnectionType, Action{ITikConnection})"/>, before anything
        /// connects. The session options (timeouts, encoding, paging, cancellation) come from this setup; the agent
        /// contributes only where it is and who logs in to it. <see cref="Port"/> and <see cref="RouterMac"/> must
        /// stay unset here — the port dialled and the MAC reached are the agent's, from
        /// <see cref="TikRomonAgentSetup"/>. Over the MAC-layer transports the agent needs no IP address at all.
        /// </para>
        /// <para>
        /// If the relay ends while the connection is open (the target logs the session out, reboots or leaves the
        /// RoMON overlay), the connection fails with <see cref="TikRomonRelayEndedException"/> and closes — it never
        /// carries on against the agent. A transport that reconnects a session RouterOS dropped while idle relays to
        /// the target again before it resends.
        /// </para>
        /// <para>
        /// What the target needs: RoMON reachable from the agent, and a user whose group has the <c>ssh</c> policy
        /// (the SSH relay) or the <c>winbox</c> policy (the WinBox relay) — the target's IP services themselves are not
        /// used. Security: the agent logs in to the target itself and re-encrypts the session, so it sees the session
        /// in clear, the target's password included, and the leg to the agent is as private as the transport chosen
        /// for it — over Telnet the target's password crosses the network in cleartext. A user's IP
        /// <c>address</c> restriction on the target does not limit RoMON logins: the target sees the agent's RoMON
        /// id, not an IP.
        /// </para>
        /// <para>Once open, <see cref="TikRomonConnectionExtensions.GetRomonConnectionInfo"/> describes the route;
        /// a relay that cannot reach the target raises <see cref="TikRomonRelayException"/>.</para>
        /// </remarks>
        public TikRomonAgentSetup? RomonAgentSetup { get; set; }

        /// <summary>
        /// Whether <paramref name="connectionType"/> can reach a router through a RoMON agent — see
        /// <see cref="RomonAgentSetup"/>.
        /// </summary>
        /// <param name="connectionType">The transport to ask about.</param>
        /// <remarks>Answered from what tik4net knows of each transport, without creating a connection: SSH answers
        /// whether or not <c>tik4net.ssh</c> has been registered.</remarks>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="connectionType"/> is not a declared
        /// <see cref="TikConnectionType"/> value.</exception>
        public static bool SupportsRomon(TikConnectionType connectionType)
            => TikTransportInfo.Of(connectionType).RelaysRomon;

        /// <summary>Creates a connection setup for the given router address and credentials.</summary>
        /// <param name="address">
        /// Where the router is. A bare string converts implicitly and is read for what it looks like —
        /// <c>"192.168.88.1"</c> is a host, <c>"AA:BB:CC:DD:EE:FF"</c> is a MAC — or say it outright with
        /// <see cref="TikRouterAddress.FromHost"/> / <see cref="TikRouterAddress.FromMac"/> /
        /// <see cref="TikRouterAddress.FromHostAndMac"/>.
        /// </param>
        /// <param name="user">RouterOS user name.</param>
        /// <param name="password">Password for <paramref name="user"/> (may be empty). <c>plain:</c> and <c>dpapi:</c>
        /// are read as <see cref="TikPassword"/> describes; <c>env:</c> and <c>file:</c> are refused here — call
        /// <see cref="TikPassword.Resolve(string)"/> first, or use <see cref="FromConnectionString(string)"/>.</param>
        /// <exception cref="ArgumentException"><paramref name="password"/> is written with <c>env:</c> or <c>file:</c>,
        /// or a <c>dpapi:</c> blob that does not decrypt.</exception>
        /// <exception cref="PlatformNotSupportedException"><paramref name="password"/> is <c>dpapi:</c> off Windows.</exception>
        /// <remarks>
        /// A router behind a RoMON agent is addressed by <see cref="TikRouterAddress.FromRomonId"/>, with
        /// <paramref name="user"/> and <paramref name="password"/> its own, and the agent set as
        /// <see cref="RomonAgentSetup"/>.
        /// <para>
        /// A MAC-only address is accepted here and rejected later, by the transports that cannot use it —
        /// see <see cref="CreateUnopened(TikConnectionType, Action{ITikConnection})"/>. It has to be that way round: which coordinate is required is a
        /// property of the transport, and the transport is not named until <c>Create</c>.
        /// </para>
        /// </remarks>
        public TikConnectionSetup(TikRouterAddress address, string user, string password)
            : this(address, user, password, passwordRead: false)
        {
        }

        /// <param name="address">As the public constructor's.</param>
        /// <param name="user">As the public constructor's.</param>
        /// <param name="password">The password, or with <paramref name="passwordRead"/> the password itself.</param>
        /// <param name="passwordRead"><c>true</c> when the caller has already read the prefix (a connection string),
        /// so that <paramref name="password"/> is taken as it is.</param>
        internal TikConnectionSetup(TikRouterAddress address, string user, string password, bool passwordRead)
        {
            if (address.IsEmpty)
                throw new ArgumentException(
                    "The router address must carry a host name / IP address, a MAC address, or both — or a RoMON id.",
                    nameof(address));
            Guard.ArgumentNotNull(user, nameof(user));
            Guard.ArgumentNotNull(password, nameof(password));
            Address = address;
            User = user;
            Password = passwordRead ? password : TikPassword.ResolveCredential(password, nameof(password));
        }

        // ── The connection string ─────────────────────────────────────────────

        /// <summary>
        /// The transport <see cref="Create()"/>, <see cref="CreateAsync(CancellationToken)"/> and
        /// <see cref="CreateUnopened()"/> open, or <c>null</c> to name it at the call. Set by a connection string's
        /// <c>transport</c>; an explicit <c>Create(TikConnectionType)</c> ignores it.
        /// </summary>
        public TikConnectionType? ConnectionType { get; set; }

        /// <summary>
        /// A setup read from a connection string, so that the router, the credentials and the transport come from
        /// configuration rather than code:
        /// <code>
        /// var setup = TikConnectionSetup.FromConnectionString("transport=ApiSsl;host=192.168.88.1;user=admin;password=secret");
        /// using var connection = setup.Create();
        /// </code>
        /// </summary>
        /// <param name="connectionString">
        /// <c>key=value</c> pairs separated by <c>;</c>, as in ADO.NET; keys are case-insensitive, and a value holding
        /// <c>;</c> or <c>=</c> is quoted with <c>"</c> or <c>'</c>. The keys are this class's options:
        /// <c>transport</c> (alias <c>connectionType</c>; a <see cref="TikConnectionType"/> name), <c>host</c>
        /// (<c>server</c>, <c>address</c>), <c>routerMac</c> (<c>mac</c>), <c>user</c> (<c>username</c>, <c>uid</c>),
        /// <c>password</c> (<c>pwd</c>), <c>port</c>, <c>connectTimeout</c> / <c>receiveTimeout</c> /
        /// <c>sendTimeout</c> (seconds, a <see cref="TimeSpan"/> such as <c>00:00:15</c>, or <c>infinite</c> for no bound of its
        /// own), <c>encoding</c> (a name such
        /// as <c>utf-8</c>), <c>allowInvalidCertificate</c>, <c>certificateFingerprint</c>, <c>sshHostKeyFingerprint</c>,
        /// <c>allowLegacyWinboxLogin</c>, <c>cancellationMode</c>, <c>cliReadPageSize</c>,
        /// <c>cliFieldSeparator</c> (empty for none), <c>catalogCachePath</c> (empty for none), <c>validateWrites</c>,
        /// <c>sendTagWithSyncCommand</c>, <c>debug</c>,
        /// and for a router behind a RoMON agent <c>romon.host</c>, <c>romon.user</c>, <c>romon.password</c>,
        /// <c>romon.port</c> — <c>host</c> is then the target's RoMON id.
        /// </param>
        /// <remarks>
        /// <c>user</c> and one of <c>host</c> / <c>routerMac</c> are required; <c>password</c> defaults to empty. An unknown
        /// key, a key and its alias together (<c>host</c> and <c>server</c>), <c>routerMac</c> with <c>romon.host</c>, or a
        /// value of the wrong kind throws, rather than open a connection with a default the configuration did not ask
        /// for. The same spelling twice (<c>host=a;host=b</c>) is the ADO.NET parser's rule: the last one wins. <see cref="CertificateValidationCallback"/> is code and has no key: set it on
        /// the returned setup. <see cref="ToString"/> writes the setup back with the passwords masked.
        /// <para>
        /// <c>password</c> and <c>romon.password</c> may name where the password is rather than hold it:
        /// <c>dpapi:BASE64</c> (Windows DPAPI), <c>env:NAME</c>, <c>file:PATH</c>, or <c>plain:TEXT</c> for a password that
        /// itself begins with a prefix — see <see cref="TikPassword"/>. They are read here, once, and
        /// <see cref="Password"/> holds the result. A string that comes from someone other than the application's
        /// configuration (a tenant, a user, a model) is parsed with
        /// <see cref="FromConnectionString(string, TikPasswordSources)"/> instead, so that it cannot name a variable or a
        /// file and send its contents to a host of its choosing.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentException">The string is empty, or names an unknown key, or a value it cannot read —
        /// a password's variable not set, its file not one line of text, its DPAPI blob not decrypting.</exception>
        /// <exception cref="PlatformNotSupportedException">A password is <c>dpapi:</c> off Windows.</exception>
        public static TikConnectionSetup FromConnectionString(string connectionString)
            => TikConnectionString.Parse(connectionString, TikPasswordSources.All);

        /// <summary>
        /// A setup read from a connection string, the password prefixes limited to <paramref name="passwordSources"/> —
        /// for a string that is input rather than configuration.
        /// </summary>
        /// <param name="connectionString">As <see cref="FromConnectionString(string)"/>.</param>
        /// <param name="passwordSources">
        /// The password prefixes read; any other one throws. <see cref="TikPasswordSources.None"/> accepts only
        /// <c>plain:</c> and unprefixed passwords.
        /// </param>
        /// <exception cref="ArgumentException">As <see cref="FromConnectionString(string)"/>, and a password prefix
        /// <paramref name="passwordSources"/> does not allow.</exception>
        /// <exception cref="PlatformNotSupportedException">A password is <c>dpapi:</c> off Windows.</exception>
        public static TikConnectionSetup FromConnectionString(string connectionString, TikPasswordSources passwordSources)
            => TikConnectionString.Parse(connectionString, passwordSources);

        /// <summary>
        /// The setup as a connection string (<see cref="FromConnectionString(string)"/>) with the passwords written as <c>***</c> —
        /// safe to log. It carries the router, the user, the transport and the RoMON agent, not every option.
        /// </summary>
        public override string ToString() => TikConnectionString.Format(this);

        /// <summary>
        /// Creates and opens a connection of <see cref="ConnectionType"/> — the transport a connection string named.
        /// </summary>
        /// <exception cref="InvalidOperationException"><see cref="ConnectionType"/> is not set.</exception>
        public ITikConnection Create() => CreateInternal(RequireConnectionType(), null);

        /// <summary>Async version of <see cref="Create()"/>.</summary>
        /// <exception cref="InvalidOperationException"><see cref="ConnectionType"/> is not set.</exception>
        public Task<ITikConnection> CreateAsync(CancellationToken ct = default)
            => CreateInternalAsync(RequireConnectionType(), null, ct);

        /// <summary>
        /// Creates a connection of <see cref="ConnectionType"/> with every option applied, without opening it.
        /// </summary>
        /// <exception cref="InvalidOperationException"><see cref="ConnectionType"/> is not set.</exception>
        public ITikConnection CreateUnopened() => CreateUnopenedInternal(RequireConnectionType(), null);

        private TikConnectionType RequireConnectionType()
            => ConnectionType ?? throw new InvalidOperationException(
                "No transport: set ConnectionType (a connection string's 'transport') or name it in Create(TikConnectionType).");

        // ── The general entry point ───────────────────────────────────────────

        /// <summary>
        /// Creates a connection of the given type with every option of this setup applied, and opens it.
        /// </summary>
        /// <param name="connectionType">Which transport to open.</param>
        /// <exception cref="InvalidOperationException">
        /// <paramref name="connectionType"/> is <see cref="TikConnectionType.Ssh"/> and the <c>tik4net.ssh</c> package
        /// is not part of the application (it is loaded by name the first time it is asked for, so referencing it is
        /// enough), or the value is not a declared <see cref="TikConnectionType"/>.
        /// </exception>
        public ITikConnection Create(TikConnectionType connectionType)
            => CreateInternal(connectionType, null);

        /// <summary>
        /// Creates a connection of the given type with every option of this setup applied, hands it to
        /// <paramref name="configure"/>, and opens it.
        /// </summary>
        /// <param name="connectionType">Which transport to open.</param>
        /// <param name="configure">
        /// Optional hook run <b>after</b> the options are applied and <b>before</b> the connection opens —
        /// the place for transport-specific settings that are not options of this setup (see
        /// <c>CreateWinboxNativeConnection</c> in <c>tik4net.WinboxNative</c> for the case that
        /// needs it).
        /// </param>
        /// <remarks>A transient open failure is retried by the transport itself, so <c>Create</c> opens once: see
        /// <see cref="ITikConnection.Open(string, int, string, string)"/>.</remarks>
        public ITikConnection Create(TikConnectionType connectionType, Action<ITikConnection>? configure)
            => CreateInternal(connectionType, configure);

        private ITikConnection CreateInternal(TikConnectionType connectionType, Action<ITikConnection>? configure)
        {
            var conn = CreateUnopenedInternal(connectionType, configure);
            OpenInternal(conn);
            return conn;
        }

        /// <summary>Async version of <see cref="Create(TikConnectionType)"/>.</summary>
        public Task<ITikConnection> CreateAsync(TikConnectionType connectionType, CancellationToken ct = default)
            => CreateInternalAsync(connectionType, null, ct);

        /// <summary>Async version of <see cref="Create(TikConnectionType, Action{ITikConnection})"/>.</summary>
        public Task<ITikConnection> CreateAsync(TikConnectionType connectionType,
            Action<ITikConnection>? configure, CancellationToken ct = default)
            => CreateInternalAsync(connectionType, configure, ct);

        private Task<ITikConnection> CreateInternalAsync(TikConnectionType connectionType,
            Action<ITikConnection>? configure, CancellationToken ct)
            // Created here, outside the async open, so that a setup missing a coordinate still throws at the call.
            => OpenInternalAsync(CreateUnopenedInternal(connectionType, configure), ct);

        /// <summary>
        /// Creates a connection of the given type with every option of this setup applied but <b>does not
        /// open it</b> — for the caller who needs to touch something on the concrete connection type that is
        /// not an option here, or to inspect what the options did.
        /// </summary>
        /// <param name="connectionType">Which transport to create.</param>
        /// <param name="configure">Optional hook run after the options are applied.</param>
        public ITikConnection CreateUnopened(TikConnectionType connectionType, Action<ITikConnection>? configure = null)
            => CreateUnopenedInternal(connectionType, configure);

        private ITikConnection CreateUnopenedInternal(TikConnectionType connectionType, Action<ITikConnection>? configure)
        {
            var conn = TikConnectionRegistry.Create(connectionType);
            ApplyToInternal(conn);
            configure?.Invoke(conn);
            return conn;
        }

        /// <summary>
        /// Applies every option of this setup to an already-created connection. Options that only some
        /// transports can honour are applied through the interface that declares them
        /// (<see cref="ITikTlsConnection"/>, <see cref="ITikMacLayerConnection"/>,
        /// <see cref="ITikCancellationModeConnection"/>), so a transport that does not implement one is
        /// deliberately, and visibly, skipped.
        /// </summary>
        /// <remarks>
        /// Public because the satellite transport packages (<c>tik4net.ssh</c>) create their own connection
        /// types and must configure them exactly as the built-in ones are configured; doing it by hand is
        /// how SSH ended up honouring one option out of ten.
        /// </remarks>
        /// <param name="connection">Connection to configure. Must not be open yet.</param>
        public void ApplyTo(ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            ApplyToInternal(connection);
        }

        private void ApplyToInternal(ITikConnection connection)
        {
            RequireSetupFitsTransport(connection);

            connection.ConnectTimeout = ConnectTimeout;
            connection.ReceiveTimeout = ReceiveTimeout;
            connection.SendTimeout = SendTimeout;
            connection.Encoding = Encoding;
            if (DebugEnabled.HasValue)
                connection.DebugEnabled = DebugEnabled.Value;

            if (connection is ITikTlsConnection tls)
            {
                tls.AllowInvalidCertificate = AllowInvalidCertificate;
                tls.CertificateFingerprint = CertificateFingerprint;
                tls.CertificateValidationCallback = CertificateValidationCallback;
            }

            if (connection is ITikSshKeyConnection ssh)
            {
                ssh.SshPrivateKey = SshPrivateKey;
                ssh.SshPrivateKeyPassphrase = SshPrivateKeyPassphrase;
                ssh.SshHostKeyFingerprint = SshHostKeyFingerprint;
            }

            if (connection is ITikWinboxLegacyLoginConnection legacy)
                legacy.AllowLegacyWinboxLogin = AllowLegacyWinboxLogin;

            // Through a RoMON agent the MAC layer carries the session to the AGENT, so its MAC is the agent's.
            if (connection is ITikMacLayerConnection mac)
                mac.RouterMac = RomonAgentSetup != null ? RomonAgentSetup.Address.Mac : EffectiveRouterMac;

            if (connection is ITikCancellationModeConnection cancellable)
                cancellable.CancellationMode = CancellationMode;

            if (connection is ITikTaggedConnection tagged)
                tagged.SendTagWithSyncCommand = SendTagWithSyncCommand;

            // Only when the caller said so: the transports differ in what a sensible default is (a MAC-layer
            // terminal needs paging for correctness, a TCP one only pays for it), and they set their own in
            // their constructors. Writing an unasked-for value here would flatten that.
            if (CliReadPageSize.HasValue && connection is ITikCliPagedReadConnection paged)
                paged.CliReadPageSize = CliReadPageSize.Value;

            if (connection is ITikMenuSchemaConnection described)
                described.ValidateWrites = ValidateWrites;
            if (connection is ITikCliFieldSeparatorConnection separated)
                separated.CliFieldSeparator = CliFieldSeparator;
            if (connection is ITikCatalogCacheConnection cached)
                cached.CatalogCachePath = CatalogCachePath;

            // RequireSetupFitsTransport has already established that a RoMON setup is going to a transport that relays.
            if (connection is ITikRomonConnection romon)
                romon.RomonTarget = RomonAgentSetup == null
                    ? null
                    : new Cli.RomonRelayTarget(Address.RomonId!, User, Password, RomonAgentSetup);
        }

        /// <summary>
        /// Checks that this setup can be used with the given connection: an SSH private key only on a transport
        /// that logs in with one and not through a RoMON agent; a RoMON setup only on a transport that relays,
        /// with no <see cref="Port"/> or <see cref="RouterMac"/> of the target's; and the coordinate the
        /// connection addresses the router (or the agent) by. All of it depends on the transport, so it cannot be
        /// settled in the constructor — the same setup is legitimate for one transport and unusable for another.
        /// </summary>
        /// <remarks>
        /// A MAC-layer connection takes either: the MAC identifies the router, and a host on its own is
        /// still enough because MNDP can look the MAC up from it. Every other transport speaks IP and needs
        /// the host. The failure is raised here, at <c>Create</c>, rather than several layers down inside a
        /// socket call that cannot say which property was missing.
        /// </remarks>
        private void RequireSetupFitsTransport(ITikConnection connection)
        {
            if (SshPrivateKey != null)
            {
                if (!(connection is ITikSshKeyConnection))
                    throw new NotSupportedException(
                        $"{connection.GetType().Name} cannot log in with an SSH private key; only the SSH transport can. "
                        + "Leave SshPrivateKey unset for this transport.");
                if (RomonAgentSetup != null)
                    throw new NotSupportedException(
                        "An SSH private key cannot be used through a RoMON agent: the SSH login is the agent's, with the "
                        + "agent's credentials, and the target is entered from the agent's shell with a password.");
            }

            if (RomonAgentSetup != null)
            {
                if (!Address.HasRomonId)
                    throw new InvalidOperationException(
                        "RomonAgentSetup is set, so Address must be the target's RoMON id: create the setup with "
                        + $"TikRouterAddress.FromRomonId(\"AA:BB:CC:DD:EE:FF\"), not {Address}.");
                if (!(connection is ITikRomonConnection))
                    throw new NotSupportedException(
                        $"{connection.GetType().Name} cannot reach a router through a RoMON agent. Telnet, SSH, "
                        + "MAC-Telnet and the four WinBox transports can (TikConnectionSetup.SupportsRomon tells which "
                        + "transports do).");
                if (Port.HasValue)
                    throw new InvalidOperationException(
                        "Port is not used when connecting through a RoMON agent — the port dialled is the agent's. "
                        + "Set RomonAgentSetup.Port instead.");
                if (RouterMac != null)
                    throw new InvalidOperationException(
                        "RouterMac is not used when connecting through a RoMON agent — the MAC-layer session goes to "
                        + "the agent. Give the agent's MAC in the TikRomonAgentSetup address instead.");
                if (connection is ITikMacLayerConnection)
                    return;   // the agent by MAC, or by host for MNDP to look the MAC up — its address holds one
                if (!RomonAgentSetup.Address.HasHost)
                    throw new InvalidOperationException(
                        $"{connection.GetType().Name} reaches the RoMON agent over IP and needs its host name or IP "
                        + $"address, but the agent setup was created from {RomonAgentSetup.Address}.");
                return;
            }

            if (Address.HasRomonId)
                throw new InvalidOperationException(
                    $"{Address} is a RoMON id: a router is reached by its RoMON id only through an agent. Set "
                    + "RomonAgentSetup to the router that relays to it.");

            if (connection is ITikMacLayerConnection)
            {
                if (Address.HasHost || !string.IsNullOrEmpty(EffectiveRouterMac))
                    return;

                throw new InvalidOperationException(
                    "A MAC-layer connection needs the router's MAC address or its host address. "
                    + "Create the setup with TikRouterAddress.FromMac(\"AA:BB:CC:DD:EE:FF\"), or set RouterMac.");
            }

            if (!Address.HasHost)
                throw new InvalidOperationException(
                    $"{connection.GetType().Name} connects over IP and needs the router's host name or IP "
                    + $"address, but this setup was created from a MAC address ({Address}). Only the "
                    + "MAC-layer transports (MAC-Telnet, WinBox CLI over MAC, WinBox native over MAC) can "
                    + "reach a router by MAC alone.");
        }

        // ── Per-transport factories live in the transport's own namespace ─────
        //
        // CreateApiConnection(), CreateTelnetConnection(), CreateWinboxNativeConnection(…) and the rest are
        // extension methods on this class, each in the namespace of the transport it creates (tik4net.Api,
        // tik4net.Telnet, …), so a satellite package such as tik4net.ssh adds its own the same way — at the
        // cost of a 'using tik4net.<Transport>;' to see them.

        // ── Internals ─────────────────────────────────────────────────────────

        /// <summary>
        /// Adapts a transport-typed configure callback to the untyped one <see cref="Create(TikConnectionType, Action{ITikConnection})"/>
        /// takes. Internal because the per-transport factory extensions are the only callers, and they are
        /// the only code that already knows the concrete type is right.
        /// </summary>
        internal static Action<ITikConnection>? Typed<TConnection>(Action<TConnection>? configure)
            where TConnection : class, ITikConnection
            => configure == null ? (Action<ITikConnection>?)null : conn => configure((TConnection)conn);

        // The per-transport routerMac argument beats the RouterMac option, and only when supplied — the
        // option is already on the connection by the time this runs (ApplyTo), so a null argument must
        // leave it alone rather than write the null back.
        /// <summary>
        /// Applies a per-call router MAC to a MAC-layer connection, for the factory extensions that take one.
        /// </summary>
        internal static Action<ITikConnection>? OverrideRouterMac(string? routerMac)
            => routerMac == null
                ? (Action<ITikConnection>?)null
                : conn => ((ITikMacLayerConnection)conn).RouterMac = routerMac;

        /// <summary>
        /// Runs both hooks, in order, skipping the nulls. For a factory that takes a per-call router MAC
        /// <b>and</b> a typed configure callback — the MAC is applied first, so the callback can still
        /// override it if the caller means to.
        /// </summary>
        internal static Action<ITikConnection>? Then(Action<ITikConnection>? first, Action<ITikConnection>? second)
        {
            if (first == null) return second;
            if (second == null) return first;
            return conn => { first(conn); second(conn); };
        }

        // The MAC-layer transports accept an empty host — it is the "no IP anywhere" case they exist for,
        // and ITikConnection.Open has nowhere else to say it. RequireSetupFitsTransport has already established
        // that the connection about to be opened is one of them.
        private string HostArgument => RomonAgentSetup != null
            ? RomonAgentSetup.Address.Host ?? string.Empty
            : Address.Host ?? string.Empty;

        // Through a RoMON agent the connection dials and logs in to the AGENT; the target's credentials travel
        // separately (ApplyTo → ITikRomonConnection) and are used from the agent's shell.
        private int? PortArgument => RomonAgentSetup != null ? RomonAgentSetup.Port : Port;
        private string UserArgument => RomonAgentSetup?.User ?? User;
        // The password itself: the constructor has already read its prefix.
        private string PasswordArgument => RomonAgentSetup?.Password ?? Password;

        /// <summary>
        /// Opens a connection this setup has already configured, using its address, port and credentials.
        /// </summary>
        /// <remarks>
        /// Public for the same reason <see cref="ApplyTo"/> is: a satellite transport package must open its
        /// connection exactly as the built-in ones are opened. Doing it by hand is how the SSH transport
        /// ended up honouring one option out of ten — and how it would now be the one transport that does
        /// not know what an empty host means.
        /// </remarks>
        /// <param name="connection">A connection created and configured by this setup.</param>
        public void Open(ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            OpenInternal(connection);
        }

        /// <summary>Async version of <see cref="Open(ITikConnection)"/>.</summary>
        /// <param name="connection">A connection created and configured by this setup.</param>
        /// <param name="ct">
        /// Cancels the open. Passed through to the connection, so how far it reaches is the transport's
        /// answer — see <see cref="ITikConnection.OpenAsync(string, int, string, string, CancellationToken)"/>.
        /// </param>
        public async Task OpenAsync(ITikConnection connection, CancellationToken ct = default)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            await OpenInternalAsync(connection, ct).ConfigureAwait(false);
        }

        // A tik4net connection is handed the password as it is, past the prefix reading its public Open does. Any other
        // ITikConnection gets it through Open, escaped only when it begins with a prefix: one that reads prefixes reads
        // it back, and one that knows nothing of them still receives the password itself in every other case.
        private void OpenInternal(ITikConnection conn)
        {
            int? port = PortArgument;
            if (conn is TikConnectionBase tikConnection)
                tikConnection.OpenWithPasswordRead(HostArgument, port, UserArgument, PasswordArgument);
            else if (port.HasValue)
                conn.Open(HostArgument, port.Value, UserArgument, TikPassword.Escape(PasswordArgument));
            else
                conn.Open(HostArgument, UserArgument, TikPassword.Escape(PasswordArgument));
        }

        private async Task<ITikConnection> OpenInternalAsync(ITikConnection conn, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            int? port = PortArgument;
            if (conn is TikConnectionBase tikConnection)
                await tikConnection.OpenWithPasswordReadAsync(HostArgument, port, UserArgument, PasswordArgument, ct).ConfigureAwait(false);
            else if (port.HasValue)
                await conn.OpenAsync(HostArgument, port.Value, UserArgument, TikPassword.Escape(PasswordArgument), ct).ConfigureAwait(false);
            else
                await conn.OpenAsync(HostArgument, UserArgument, TikPassword.Escape(PasswordArgument), ct).ConfigureAwait(false);
            return conn;
        }
    }
}
