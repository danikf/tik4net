using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using tik4net.Connection;
using tik4net.WireTextFormats;

namespace tik4net
{
    /// <summary>
    /// Composes and reads a connection string (<see cref="TikConnectionSetup.FromConnectionString(string)"/>) key by key,
    /// the way ADO.NET's <c>SqlConnectionStringBuilder</c> does: one typed property per key, and
    /// <see cref="ConnectionString"/> written from them or read into them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A property that is <c>null</c> is a key the string does not name, so the setup's default applies. The builder
    /// reads every key, alias and value form <see cref="TikConnectionSetup.FromConnectionString(string)"/> reads (it is
    /// the same reader), and writes each key under its canonical name.
    /// </para>
    /// <para>
    /// <b>Passwords are kept as written.</b> <see cref="Password"/> and <see cref="RomonPassword"/> hold the text of the key —
    /// the password itself, or a reference to it (<c>env:NAME</c>, <c>file:PATH</c>, <c>dpapi:BASE64</c>, <c>plain:TEXT</c>,
    /// see <see cref="TikPassword"/>) — and nothing here reads a variable, a file or a DPAPI blob. Use
    /// <see cref="TikPassword.ProtectWithDpapi"/> to make a <c>dpapi:</c> value, and
    /// <see cref="TikConnectionSetup.FromConnectionString(string)"/> to turn the string into a connection.
    /// </para>
    /// <para>
    /// The value forms are checked as they are set; whether the keys make a connection together (a user, a host or a
    /// MAC, the RoMON keys with their agent) is checked by <see cref="Validate"/>, because a string is built one key at
    /// a time. <see cref="AppliesTo"/> tells which keys mean anything on a transport.
    /// </para>
    /// <example>
    /// <code>
    /// var builder = new TikConnectionStringBuilder
    /// {
    ///     Transport = TikConnectionType.ApiSsl,
    ///     Host = "192.168.88.1",
    ///     User = "admin",
    ///     Password = "env:ROUTER_PASSWORD",
    ///     ConnectTimeout = TimeSpan.FromSeconds(5),
    /// };
    /// builder.Validate();
    /// string text = builder.ConnectionString;
    /// // transport=ApiSsl;host=192.168.88.1;user=admin;password=env:ROUTER_PASSWORD;connectTimeout=5
    /// </code>
    /// </example>
    /// </remarks>
    public sealed class TikConnectionStringBuilder
    {
        // Canonical key -> its typed value; a key that is not here is not in the string.
        private Dictionary<string, object> _values = new Dictionary<string, object>(StringComparer.Ordinal);

        /// <summary>An empty builder: no key set.</summary>
        public TikConnectionStringBuilder()
        {
        }

        /// <summary>A builder holding the keys of <paramref name="connectionString"/>.</summary>
        /// <param name="connectionString">A connection string, as <see cref="ConnectionString"/> takes it.</param>
        /// <exception cref="ArgumentException">As <see cref="ConnectionString"/>.</exception>
        public TikConnectionStringBuilder(string connectionString)
        {
            SetConnectionStringInternal(connectionString);
        }

        /// <summary>
        /// The keys as a connection string, the passwords as written; setting it replaces every key with those of the
        /// string (an empty string or <c>null</c> clears them).
        /// </summary>
        /// <remarks>
        /// Read: the keys under their canonical names, in a fixed order, a value quoted when it holds <c>;</c>, <c>=</c>,
        /// a quote or edge whitespace. Write: the string is read as
        /// <see cref="TikConnectionSetup.FromConnectionString(string)"/> reads it, except that no password is read; a
        /// string that cannot be read leaves the builder as it was.
        /// </remarks>
        /// <exception cref="ArgumentException">An unknown key, a key and its alias together, or a value of the wrong
        /// kind.</exception>
        public string ConnectionString
        {
            get => Write(maskPasswords: false);
            set => SetConnectionStringInternal(value);
        }

        /// <summary><c>transport</c>: the transport <see cref="TikConnectionSetup.Create()"/> opens.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not a declared <see cref="TikConnectionType"/>.</exception>
        public TikConnectionType? Transport
        {
            get => Get<TikConnectionType?>("transport");
            set => SetEnum("transport", value);
        }

        /// <summary><c>host</c>: the router's host name or IP address — through a RoMON agent, the target's RoMON id.</summary>
        public string? Host { get => Get<string?>("host"); set => Set("host", value); }

        /// <summary><c>routerMac</c>: the router's MAC address, for the MAC-layer transports.</summary>
        public string? RouterMac { get => Get<string?>("routerMac"); set => Set("routerMac", value); }

        /// <summary><c>user</c>: the RouterOS user name.</summary>
        public string? User { get => Get<string?>("user"); set => Set("user", value); }

        /// <summary><c>password</c> as written: the password, or a reference to it (<see cref="TikPassword"/>).</summary>
        public string? Password { get => Get<string?>("password"); set => Set("password", value); }

        /// <summary><c>port</c>: the port, when not the transport's default (<see cref="TikConnectionTypeExtensions.DefaultPort"/>).</summary>
        public int? Port { get => Get<int?>("port"); set => Set("port", value); }

        /// <summary><c>connectTimeout</c> — see <see cref="TikConnectionSetup.ConnectTimeout"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not positive and at most <see cref="int.MaxValue"/> milliseconds,
        /// nor <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>.</exception>
        public TimeSpan? ConnectTimeout { get => Get<TimeSpan?>("connectTimeout"); set => SetTimeout("connectTimeout", value); }

        /// <summary><c>receiveTimeout</c> — see <see cref="TikConnectionSetup.ReceiveTimeout"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">As <see cref="ConnectTimeout"/>.</exception>
        public TimeSpan? ReceiveTimeout { get => Get<TimeSpan?>("receiveTimeout"); set => SetTimeout("receiveTimeout", value); }

        /// <summary><c>sendTimeout</c> — see <see cref="TikConnectionSetup.SendTimeout"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">As <see cref="ConnectTimeout"/>.</exception>
        public TimeSpan? SendTimeout { get => Get<TimeSpan?>("sendTimeout"); set => SetTimeout("sendTimeout", value); }

        /// <summary><c>encoding</c>, written by its web name (<c>utf-8</c>) — see <see cref="TikConnectionSetup.Encoding"/>.</summary>
        public Encoding? Encoding { get => Get<Encoding?>("encoding"); set => Set("encoding", value); }

        /// <summary><c>allowInvalidCertificate</c> — see <see cref="TikConnectionSetup.AllowInvalidCertificate"/>.</summary>
        public bool? AllowInvalidCertificate { get => Get<bool?>("allowInvalidCertificate"); set => Set("allowInvalidCertificate", value); }

        /// <summary><c>certificateFingerprint</c> — see <see cref="TikConnectionSetup.CertificateFingerprint"/>. Its form is
        /// checked by <see cref="Validate"/>.</summary>
        public string? CertificateFingerprint { get => Get<string?>("certificateFingerprint"); set => SetPin("certificateFingerprint", value); }

        /// <summary><c>sshHostKeyFingerprint</c> — see <see cref="TikConnectionSetup.SshHostKeyFingerprint"/>. Its form is
        /// checked by <see cref="Validate"/>.</summary>
        public string? SshHostKeyFingerprint { get => Get<string?>("sshHostKeyFingerprint"); set => SetPin("sshHostKeyFingerprint", value); }

        /// <summary><c>allowLegacyWinboxLogin</c> — see <see cref="TikConnectionSetup.AllowLegacyWinboxLogin"/>.</summary>
        public bool? AllowLegacyWinboxLogin { get => Get<bool?>("allowLegacyWinboxLogin"); set => Set("allowLegacyWinboxLogin", value); }

        /// <summary><c>cancellationMode</c> — see <see cref="TikConnectionSetup.CancellationMode"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not a declared <see cref="TikCancellationMode"/>.</exception>
        public TikCancellationMode? CancellationMode
        {
            get => Get<TikCancellationMode?>("cancellationMode");
            set => SetEnum("cancellationMode", value);
        }

        /// <summary><c>cliReadPageSize</c> — see <see cref="TikConnectionSetup.CliReadPageSize"/>.</summary>
        public int? CliReadPageSize { get => Get<int?>("cliReadPageSize"); set => Set("cliReadPageSize", value); }

        /// <summary><c>cliFieldSeparator</c> — see <see cref="TikConnectionSetup.CliFieldSeparator"/>; <c>""</c> for none,
        /// <c>null</c> for the default.</summary>
        public string? CliFieldSeparator { get => Get<string?>("cliFieldSeparator"); set => Set("cliFieldSeparator", value); }

        /// <summary><c>catalogCachePath</c> — see <see cref="TikConnectionSetup.CatalogCachePath"/>; <c>""</c> for nothing on
        /// disk, <c>null</c> for the default.</summary>
        public string? CatalogCachePath { get => Get<string?>("catalogCachePath"); set => Set("catalogCachePath", value); }

        /// <summary><c>validateWrites</c> — see <see cref="TikConnectionSetup.ValidateWrites"/>.</summary>
        public bool? ValidateWrites { get => Get<bool?>("validateWrites"); set => Set("validateWrites", value); }

        /// <summary><c>sendTagWithSyncCommand</c> — see <see cref="TikConnectionSetup.SendTagWithSyncCommand"/>.</summary>
        public bool? SendTagWithSyncCommand { get => Get<bool?>("sendTagWithSyncCommand"); set => Set("sendTagWithSyncCommand", value); }

        /// <summary><c>debug</c> — see <see cref="TikConnectionSetup.DebugEnabled"/>.</summary>
        public bool? DebugEnabled { get => Get<bool?>("debug"); set => Set("debug", value); }

        /// <summary><c>romon.host</c>: the RoMON agent's host name, IP address or (on the MAC-layer transports) MAC
        /// address. Setting it makes <see cref="Host"/> the target's RoMON id.</summary>
        public string? RomonHost { get => Get<string?>("romon.host"); set => Set("romon.host", value); }

        /// <summary><c>romon.user</c>: the user on the RoMON agent.</summary>
        public string? RomonUser { get => Get<string?>("romon.user"); set => Set("romon.user", value); }

        /// <summary><c>romon.password</c> as written, like <see cref="Password"/>.</summary>
        public string? RomonPassword { get => Get<string?>("romon.password"); set => Set("romon.password", value); }

        /// <summary><c>romon.port</c>: the agent's port, when not the transport's default.</summary>
        public int? RomonPort { get => Get<int?>("romon.port"); set => Set("romon.port", value); }

        /// <summary>
        /// Checks that the keys make a connection, as <see cref="TikConnectionSetup.FromConnectionString(string)"/>
        /// would, without reading the passwords: a user, a host or a MAC, the RoMON keys with their agent and no
        /// <c>routerMac</c>, and the fingerprints in their form.
        /// </summary>
        /// <remarks>Whether the keys fit the transport (a MAC for an IP transport, a RoMON agent for one that cannot
        /// relay) is checked when the connection is created, as for any setup.</remarks>
        /// <exception cref="ArgumentException">The first thing that would make the string refused.</exception>
        public void Validate()
        {
            if (ProblemOf(_values) is string problem)
                throw new ArgumentException(problem, "connectionString");
        }

        /// <summary>
        /// <see cref="Validate"/> without the exception — for a form that checks after every change. Nothing is thrown,
        /// not even internally, so a debugger that breaks on thrown exceptions stays quiet.
        /// </summary>
        /// <param name="problem">The first thing that would make the string refused, as <see cref="Validate"/> words it;
        /// <c>null</c> when there is none.</param>
        /// <returns><c>true</c> when the keys make a connection.</returns>
        public bool TryValidate([MaybeNullWhen(true)] out string problem)
        {
            problem = ProblemOf(_values);
            return problem == null;
        }

        /// <summary>The keys as a connection string, a password written as itself shown as <c>***</c> — safe to log. A
        /// reference (<c>env:</c>, <c>file:</c>, <c>dpapi:</c>) is shown, being no secret of its own.</summary>
        public override string ToString() => Write(maskPasswords: true);

        /// <summary>
        /// Whether <paramref name="key"/> means anything on <paramref name="transport"/>: <c>false</c> for a key the transport
        /// has no use for, such as <c>routerMac</c> on the API or <c>certificateFingerprint</c> on Telnet.
        /// </summary>
        /// <remarks>
        /// The keys every transport uses (<c>transport</c>, <c>host</c>, <c>user</c>, <c>password</c>, <c>port</c>, the
        /// timeouts, <c>encoding</c>, <c>validateWrites</c>, <c>debug</c>) answer <c>true</c> everywhere. The certificate keys
        /// answer <c>true</c> on <see cref="TikConnectionType.ApiSsl"/> and <see cref="TikConnectionType.RestSsl"/> only, and
        /// the <c>romon.</c> keys where <see cref="TikConnectionSetup.SupportsRomon"/> does. Needs no <c>tik4net.ssh</c>.
        /// </remarks>
        /// <param name="transport">The transport.</param>
        /// <param name="key">A key, under its canonical name or an alias, case-insensitive.</param>
        /// <exception cref="ArgumentException"><paramref name="key"/> is not a key.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="transport"/> is not a declared value.</exception>
        public static bool AppliesTo(TikConnectionType transport, string key)
        {
            if (key == null)
                throw new ArgumentNullException(nameof(key));
            TikTransportInfo info = TikTransportInfo.Of(transport);
            bool terminal = transport == TikConnectionType.Telnet || transport == TikConnectionType.Ssh
                || transport == TikConnectionType.MacTelnet || transport == TikConnectionType.WinboxCli
                || transport == TikConnectionType.WinboxCliMac;
            bool winboxNative = transport == TikConnectionType.WinboxNative || transport == TikConnectionType.WinboxNativeMac;
            switch (TikConnectionString.Canonical(key, nameof(key)))
            {
                case "routerMac": return info.MacLayer;
                case "allowInvalidCertificate":
                case "certificateFingerprint": return transport == TikConnectionType.ApiSsl || transport == TikConnectionType.RestSsl;
                case "sshHostKeyFingerprint": return transport == TikConnectionType.Ssh;
                case "allowLegacyWinboxLogin": return winboxNative;
                case "cancellationMode":
                case "cliReadPageSize":
                case "cliFieldSeparator": return terminal;
                case "catalogCachePath": return terminal || winboxNative;
                case "sendTagWithSyncCommand": return transport == TikConnectionType.Api || transport == TikConnectionType.ApiSsl;
                case "romon.host":
                case "romon.user":
                case "romon.password":
                case "romon.port": return info.RelaysRomon;
                default: return true;
            }
        }

        // ── Internals ─────────────────────────────────────────────────────────

        private void SetConnectionStringInternal(string? connectionString)
            => _values = string.IsNullOrEmpty(connectionString)
                ? new Dictionary<string, object>(StringComparer.Ordinal)
                : TikConnectionString.ReadKeys(connectionString!);

        private T Get<T>(string key) => _values.TryGetValue(key, out object? value) ? (T)value : default!;

        private void Set(string key, object? value)
        {
            if (value == null)
                _values.Remove(key);
            else
                _values[key] = value;
        }

        // An empty pin is no pin, as the string reads it.
        private void SetPin(string key, string? value) => Set(key, string.IsNullOrEmpty(value) ? null : value);

        private void SetTimeout(string key, TimeSpan? value)
        {
            if (value is TimeSpan span && !TikConnectionString.IsTimeout(span))
                throw new ArgumentOutOfRangeException(nameof(value), span,
                    $"'{key}' is positive and at most {int.MaxValue} ms, or Timeout.InfiniteTimeSpan for no bound of its own.");
            Set(key, value);
        }

        private void SetEnum<TEnum>(string key, TEnum? value) where TEnum : struct
        {
            if (value is TEnum declared && !Enum.IsDefined(typeof(TEnum), declared))
                throw new ArgumentOutOfRangeException(nameof(value), declared, $"'{key}' is not a declared {typeof(TEnum).Name}.");
            Set(key, value);
        }

        private string Write(bool maskPasswords)
        {
            var parts = new List<string>();
            foreach (string key in TikConnectionString.CanonicalKeys)
            {
                if (!_values.TryGetValue(key, out object? value))
                    continue;
                string text = maskPasswords && (key == "password" || key == "romon.password") && IsSecret((string)value)
                    ? "***"
                    : Text(value);
                parts.Add(key + "=" + TikConnectionString.Quote(text));
            }
            return string.Join(";", parts);
        }

        // The password itself rather than where it is.
        private static bool IsSecret(string password)
        {
            if (password.Length == 0)
                return false;
            var prefix = TikPassword.Split(password, out _);
            return prefix == TikPassword.Prefix.None || prefix == TikPassword.Prefix.Plain;
        }

        private static string Text(object value)
        {
            switch (value)
            {
                case bool b: return b ? "true" : "false";
                case TimeSpan t: return TimeText(t);
                case Encoding e: return e.WebName;
                case int n: return n.ToString(CultureInfo.InvariantCulture);
                default: return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }

        // Seconds, as written by hand ("15", "2.5"), when a whole number of milliseconds; a TimeSpan otherwise.
        private static string TimeText(TimeSpan t)
        {
            if (t == System.Threading.Timeout.InfiniteTimeSpan)
                return "infinite";
            return t.Ticks % TimeSpan.TicksPerMillisecond == 0
                ? ((decimal)t.Ticks / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture)
                : t.ToString("c", CultureInfo.InvariantCulture);
        }

        // ── The keys as a setup ───────────────────────────────────────────────

        /// <summary>
        /// The first thing that makes <paramref name="values"/> no connection, or <c>null</c>: every check the setup's
        /// constructors and setters would make, in the order they would make it, so that what passes here constructs
        /// without an exception. Throws nothing.
        /// </summary>
        internal static string? ProblemOf(Dictionary<string, object> values)
        {
            string? Take(string key) => values.TryGetValue(key, out object? v) ? (string)v : null;
            string? host = Take("host");
            string? mac = Take("routerMac");
            string? romonHost = Take("romon.host");

            if (Take("user") == null)
                return "The connection string has no 'user'.";
            if (host?.Length == 0 || mac?.Length == 0 || romonHost?.Length == 0)
                return $"'{(host?.Length == 0 ? "host" : mac?.Length == 0 ? "routerMac" : "romon.host")}' is empty: leave the key out instead.";
            if (romonHost != null && mac != null)
                return "'routerMac' is not used through a RoMON agent: the MAC-layer session goes to the agent, so give the "
                    + "agent's MAC as 'romon.host'.";
            if (romonHost != null && host == null)
                return "A RoMON connection string names the target's RoMON id as 'host'.";
            if (romonHost != null && !TikMacText.TryParse(host!, out _))
                return $"'host' is the target's RoMON id through an agent: '{host}' is not a MAC address. The expected form is \"AA:BB:CC:DD:EE:FF\".";
            if (host == null && mac == null)
                return "The connection string names neither 'host' nor 'routerMac'.";
            if (mac != null && !TikMacText.TryParse(mac, out _))
                return $"'routerMac': '{mac}' is not a MAC address. The expected form is \"AA:BB:CC:DD:EE:FF\".";
            if (Take("certificateFingerprint") is string pin && pin.Length > 0 && TikFingerprint.TryNormalizeCertificate(pin) == null)
                return "'certificateFingerprint': " + TikFingerprint.CertificateProblem(pin, nameof(TikConnectionSetup.CertificateFingerprint));
            if (Take("sshHostKeyFingerprint") is string sshPin && sshPin.Length > 0 && TikFingerprint.TryNormalizeSshHostKey(sshPin) == null)
                return "'sshHostKeyFingerprint': " + TikFingerprint.SshHostKeyProblem(sshPin, nameof(TikConnectionSetup.SshHostKeyFingerprint));
            if (romonHost != null && Take("romon.user") == null)
                return "A RoMON connection string needs 'romon.user'.";
            if (romonHost == null && (values.ContainsKey("romon.user") || values.ContainsKey("romon.password") || values.ContainsKey("romon.port")))
                return "The RoMON keys need 'romon.host', the agent.";
            return null;
        }

        /// <summary>
        /// The setup <paramref name="values"/> describe — <see cref="TikConnectionSetup.FromConnectionString(string)"/>'s
        /// second half. <see cref="ProblemOf"/> first, so that a string that is no connection says why in one message and
        /// nothing below throws for a reason it already knows.
        /// </summary>
        internal static TikConnectionSetup ToSetupInternal(Dictionary<string, object> values, TikPasswordSources sources,
            bool readPasswords)
        {
            if (ProblemOf(values) is string problem)
                throw new ArgumentException(problem, "connectionString");

            T? Take<T>(string key) where T : class => values.TryGetValue(key, out object? v) ? (T)v : null;
            T? TakeValue<T>(string key) where T : struct => values.TryGetValue(key, out object? v) ? (T)v : (T?)null;
            string ReadPassword(string key) => Take<string>(key) is string text && readPasswords
                ? TikPassword.ResolveInternal(text, sources, key, "connectionString", credentialEntry: false)
                : string.Empty;

            string user = Take<string>("user")!;
            var setup = new TikConnectionSetup(ReadAddress(Take<string>("host"), Take<string>("routerMac"), Take<string>("romon.host")),
                user, ReadPassword("password"), passwordRead: true);

            setup.ConnectionType = TakeValue<TikConnectionType>("transport");
            setup.Port = TakeValue<int>("port");
            if (TakeValue<TimeSpan>("connectTimeout") is TimeSpan connect) setup.ConnectTimeout = connect;
            if (TakeValue<TimeSpan>("receiveTimeout") is TimeSpan receive) setup.ReceiveTimeout = receive;
            if (TakeValue<TimeSpan>("sendTimeout") is TimeSpan send) setup.SendTimeout = send;
            if (Take<Encoding>("encoding") is Encoding encoding) setup.Encoding = encoding;
            if (TakeValue<bool>("allowInvalidCertificate") is bool allowInvalid) setup.AllowInvalidCertificate = allowInvalid;
            setup.CertificateFingerprint = EmptyIsNull(Take<string>("certificateFingerprint"));
            setup.SshHostKeyFingerprint = EmptyIsNull(Take<string>("sshHostKeyFingerprint"));
            if (TakeValue<bool>("allowLegacyWinboxLogin") is bool legacy) setup.AllowLegacyWinboxLogin = legacy;
            if (TakeValue<TikCancellationMode>("cancellationMode") is TikCancellationMode mode) setup.CancellationMode = mode;
            setup.CliReadPageSize = TakeValue<int>("cliReadPageSize");
            if (Take<string>("cliFieldSeparator") is string separator) setup.CliFieldSeparator = EmptyIsNull(separator);
            if (Take<string>("catalogCachePath") is string cache) setup.CatalogCachePath = EmptyIsNull(cache);
            if (TakeValue<bool>("validateWrites") is bool validate) setup.ValidateWrites = validate;
            if (TakeValue<bool>("sendTagWithSyncCommand") is bool tag) setup.SendTagWithSyncCommand = tag;
            setup.DebugEnabled = TakeValue<bool>("debug");

            if (Take<string>("romon.host") is string romonHost)
            {
                setup.RomonAgentSetup = new TikRomonAgentSetup(romonHost, Take<string>("romon.user")!, ReadPassword("romon.password"),
                    passwordRead: true);
                setup.RomonAgentSetup.Port = TakeValue<int>("romon.port");
            }
            return setup;
        }

        // ProblemOf has checked every combination and form, so nothing here throws.
        private static TikRouterAddress ReadAddress(string? host, string? mac, string? romonHost)
        {
            if (romonHost != null)
                return TikRouterAddress.FromRomonId(host!);
            if (host != null && mac != null)
                return TikRouterAddress.FromHostAndMac(host, mac);
            return host != null ? TikRouterAddress.FromHost(host) : TikRouterAddress.FromMac(mac!);
        }

        private static string? EmptyIsNull(string? v) => string.IsNullOrEmpty(v) ? null : v;
    }
}
