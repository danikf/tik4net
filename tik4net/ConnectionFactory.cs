using System;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;
using tik4net.Helpers;

namespace tik4net
{
    /// <summary>
    /// Factory to create and open mikrotik connection of given type.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A thin front for <see cref="TikConnectionSetup"/>: every overload that opens a connection builds a
    /// setup and asks it to do the work, so a connection from here and a connection from a setup are
    /// configured by the same code and differ only in what the caller was able to say. <b>Prefer
    /// <see cref="TikConnectionSetup"/> in new code</b> — the short overloads here take a host, a user and a
    /// password and nothing else, so a certificate policy, a router MAC or a timeout has no parameter to
    /// arrive through.
    /// </para>
    /// <para>
    /// The create and open members are <c>[Obsolete]</c> as a <b>warning</b>, so that new code
    /// finds one entry point; existing code keeps compiling and behaves as before. Each warning names the
    /// <see cref="TikConnectionSetup"/> call that replaces the member. <see cref="RegisterConnectionFactory"/>
    /// is not obsolete: nothing else replaces a registered SSH factory.
    /// </para>
    /// <para>
    /// When you have a setup already, hand it over:
    /// <see cref="OpenConnection(TikConnectionType, TikConnectionSetup)"/> takes one and applies it in full.
    /// That overload is the reason this class is not a dead end — code written against
    /// <c>ConnectionFactory</c> can start stating options without being rewritten around a different entry
    /// point.
    /// </para>
    /// <para>
    /// The two entry points use "create" for opposite things: here <c>CreateConnection</c> returns an unopened
    /// connection and <c>OpenConnection</c> an opened one, while on the setup <c>Create</c> opens and
    /// <c>CreateUnopened</c> does not. <see cref="CreateConnection(TikConnectionType, TikConnectionSetup)"/> is
    /// <see cref="TikConnectionSetup.CreateUnopened(TikConnectionType, Action{ITikConnection})"/>, and
    /// <see cref="OpenConnection(TikConnectionType, TikConnectionSetup)"/> is
    /// <see cref="TikConnectionSetup.Create(TikConnectionType)"/>.
    /// </para>
    /// </remarks>
    public static class ConnectionFactory
    {
        // The messages name the replacement call, so a caller can rewrite the line from the warning alone.
        private const string ObsoletePrefix = "ConnectionFactory is a compatibility shim over TikConnectionSetup, the one entry point. ";
        private const string ObsoleteOpen = ObsoletePrefix + "Use new TikConnectionSetup(host, user, password).Create(connectionType); a port is setup.Port.";
        private const string ObsoleteOpenAsync = ObsoletePrefix + "Use new TikConnectionSetup(host, user, password).CreateAsync(connectionType); a port is setup.Port.";
        private const string ObsoleteWithSetup = ObsoletePrefix + "Use setup.Create(connectionType).";
        private const string ObsoleteWithSetupAsync = ObsoletePrefix + "Use setup.CreateAsync(connectionType).";
        private const string ObsoleteWithSetupUnopened = ObsoletePrefix + "Use setup.CreateUnopened(connectionType).";
        private const string ObsoleteCreateUnopened = ObsoletePrefix + "Use new TikConnectionSetup(host, user, password).CreateUnopened(connectionType), then setup.Open(connection).";

        /// <summary>
        /// Registers a factory for <see cref="TikConnectionType.Ssh"/>, the one type implemented in a satellite package
        /// (<c>tik4net.ssh</c>, which core cannot reference because of its <c>Renci.SshNet</c> dependency); thereafter
        /// <see cref="CreateConnection(TikConnectionType)"/> /
        /// <see cref="OpenConnection(TikConnectionType, string, string, string)"/>
        /// create it like any built-in type. Re-registering the same type replaces the previous factory. The package
        /// registers itself the first time the type is asked for, so a call is needed only to replace its factory.
        /// </summary>
        /// <remarks>
        /// <see cref="TikConnectionType"/> is a closed enum, and every value except
        /// <see cref="TikConnectionType.Ssh"/> is implemented by tik4net itself — so <c>Ssh</c> is the only type
        /// that can be registered, and registering any other is refused rather than silently ignored.
        /// A transport of your own has no <see cref="TikConnectionType"/> value: create it directly and
        /// configure it with <see cref="TikConnectionSetup.ApplyTo"/> (see the wiki's
        /// <i>Writing your own transport</i> page).
        /// </remarks>
        /// <param name="connectionType">The connection type the satellite package implements.</param>
        /// <param name="factory">Creates a fresh, unopened connection instance.</param>
        /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="connectionType"/> is implemented by tik4net itself, or is not a declared
        /// <see cref="TikConnectionType"/> value.
        /// </exception>
        public static void RegisterConnectionFactory(TikConnectionType connectionType, Func<ITikConnection> factory)
            => TikConnectionRegistry.Register(connectionType, factory);

        /// <summary>
        /// Creates mikrotik Connection of given type. The connection is <b>not</b> opened and carries the
        /// transport's own defaults.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <returns>Instance of mikrotik Connection.</returns>
        /// <remarks>
        /// The one overload that cannot go through a <see cref="TikConnectionSetup"/>, because a setup is
        /// built around the router address and this method is not told one. The transport defaults it leaves
        /// in place are the same values a setup would apply (15 s connect, 30 s send and receive, UTF-8,
        /// tagged sync commands), so the two routes agree today — but only
        /// <see cref="CreateConnection(TikConnectionType, TikConnectionSetup)"/> promises they will.
        /// </remarks>
        /// <exception cref="InvalidOperationException">
        /// <paramref name="connectionType"/> is <see cref="TikConnectionType.Ssh"/> and the <c>tik4net.ssh</c> package
        /// is not part of the application, or the value is not a declared <see cref="TikConnectionType"/>.
        /// </exception>
        /// <seealso cref="ITikConnection.Open(string, string, string)"/>
        [Obsolete(ObsoleteCreateUnopened)]
        public static ITikConnection CreateConnection(TikConnectionType connectionType)
            => TikConnectionRegistry.Create(connectionType);

        /// <summary>
        /// Creates mikrotik Connection of given type with every option of <paramref name="setup"/> applied,
        /// and does <b>not</b> open it — for a caller who needs to touch the concrete connection type before
        /// the login happens.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <param name="setup">Router coordinates and connection options.</param>
        /// <returns>Configured but unopened instance of mikrotik Connection.</returns>
        /// <exception cref="InvalidOperationException">
        /// The setup does not carry the coordinate this transport addresses the router by — a host for the
        /// IP transports, a host or a MAC for the MAC-layer ones.
        /// </exception>
        [Obsolete(ObsoleteWithSetupUnopened)]
        public static ITikConnection CreateConnection(TikConnectionType connectionType, TikConnectionSetup setup)
        {
            Guard.ArgumentNotNull(setup, nameof(setup));
            return setup.CreateUnopened(connectionType);
        }

        /// <summary>
        /// Creates and opens connection to the specified mikrotik host on default port and perform the logon operation.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <param name="host">The host (name or ip).</param>
        /// <param name="user">The user.</param>
        /// <param name="password">The password. <c>plain:</c> and <c>dpapi:</c> are read as <see cref="TikPassword"/> describes; <c>env:</c> and <c>file:</c> throw <see cref="ArgumentException"/> here — call <see cref="TikPassword.Resolve(string)"/> first, or wrap a user's input in <see cref="TikPassword.Plain"/>.</param>
        /// <returns>Opened instance of mikrotik Connection.</returns>
        /// <seealso cref="ITikConnection.Close"/>
        /// <exception cref="TikConnectionLoginException">Invalid credentials.</exception>
        /// <exception cref="System.Net.Sockets.SocketException">Network connection failed.</exception>
        /// <exception cref="TikCommandTrapException">Some other Tik4Net error.</exception>
        [Obsolete(ObsoleteOpen)]
        public static ITikConnection OpenConnection(TikConnectionType connectionType, string host, string user, string password)
            => SetupFor(host, null, user, password).Create(connectionType);

        /// <summary>
        /// Creates and opens connection to the specified mikrotik host on specified port and perform the logon operation.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <param name="host">The host (name or ip).</param>
        /// <param name="port">TCPIP port.</param>
        /// <param name="user">The user.</param>
        /// <param name="password">The password. <c>plain:</c> and <c>dpapi:</c> are read as <see cref="TikPassword"/> describes; <c>env:</c> and <c>file:</c> throw <see cref="ArgumentException"/> here — call <see cref="TikPassword.Resolve(string)"/> first, or wrap a user's input in <see cref="TikPassword.Plain"/>.</param>
        /// <returns>Opened instance of mikrotik Connection.</returns>
        /// <seealso cref="ITikConnection.Close"/>
        /// <exception cref="TikConnectionLoginException">Invalid credentials.</exception>
        /// <exception cref="System.Net.Sockets.SocketException">Network connection failed.</exception>
        /// <exception cref="TikCommandTrapException">Some other Tik4Net error.</exception>
        [Obsolete(ObsoleteOpen)]
        public static ITikConnection OpenConnection(TikConnectionType connectionType, string host, int port, string user, string password)
            => SetupFor(host, port, user, password).Create(connectionType);

        /// <summary>
        /// Creates and opens a connection of the given type with every option of <paramref name="setup"/>
        /// applied — the full <see cref="TikConnectionSetup"/> surface, reached from this class.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <param name="setup">Router coordinates and connection options.</param>
        /// <returns>Opened instance of mikrotik Connection.</returns>
        /// <remarks>
        /// Identical to <c>setup.Create(connectionType)</c>, and here so that code already written around
        /// <c>ConnectionFactory</c> can state an option without being restructured. New code can call the
        /// setup directly and skip the detour.
        /// </remarks>
        /// <exception cref="TikConnectionLoginException">Invalid credentials.</exception>
        /// <exception cref="System.Net.Sockets.SocketException">Network connection failed.</exception>
        /// <exception cref="TikCommandTrapException">Some other Tik4Net error.</exception>
        [Obsolete(ObsoleteWithSetup)]
        public static ITikConnection OpenConnection(TikConnectionType connectionType, TikConnectionSetup setup)
        {
            Guard.ArgumentNotNull(setup, nameof(setup));
            return setup.Create(connectionType);
        }

        /// <summary>
        /// Creates and opens connection to the specified mikrotik host on default port and perform the logon operation.
        /// Async version.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <param name="host">The host (name or ip).</param>
        /// <param name="user">The user.</param>
        /// <param name="password">The password. <c>plain:</c> and <c>dpapi:</c> are read as <see cref="TikPassword"/> describes; <c>env:</c> and <c>file:</c> throw <see cref="ArgumentException"/> here — call <see cref="TikPassword.Resolve(string)"/> first, or wrap a user's input in <see cref="TikPassword.Plain"/>.</param>
        /// <param name="cancellationToken">Cancels the open; how far it reaches is the transport's answer.</param>
        /// <returns>Opened instance of mikrotik Connection.</returns>
        /// <seealso cref="ITikConnection.Close"/>
        /// <seealso cref="TikConnectionLoginException">Invalid credentials.</seealso>
        /// <seealso cref="System.Net.Sockets.SocketException">Network connection failed.</seealso>
        /// <seealso cref="TikCommandTrapException">Some other Tik4Net error.</seealso>
        [Obsolete(ObsoleteOpenAsync)]
        public static Task<ITikConnection> OpenConnectionAsync(TikConnectionType connectionType, string host, string user, string password,
            CancellationToken cancellationToken = default)
            => SetupFor(host, null, user, password).CreateAsync(connectionType, cancellationToken);

        /// <summary>
        /// Creates and opens connection to the specified mikrotik host on specified port and perform the logon operation.
        /// Async version.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <param name="host">The host (name or ip).</param>
        /// <param name="port">TCPIP port.</param>
        /// <param name="user">The user.</param>
        /// <param name="password">The password. <c>plain:</c> and <c>dpapi:</c> are read as <see cref="TikPassword"/> describes; <c>env:</c> and <c>file:</c> throw <see cref="ArgumentException"/> here — call <see cref="TikPassword.Resolve(string)"/> first, or wrap a user's input in <see cref="TikPassword.Plain"/>.</param>
        /// <param name="cancellationToken">Cancels the open; how far it reaches is the transport's answer.</param>
        /// <returns>Opened instance of mikrotik Connection.</returns>
        /// <seealso cref="ITikConnection.Close"/>
        /// <seealso cref="TikConnectionLoginException">Invalid credentials.</seealso>
        /// <seealso cref="System.Net.Sockets.SocketException">Network connection failed.</seealso>
        /// <seealso cref="TikCommandTrapException">Some other Tik4Net error.</seealso>
        [Obsolete(ObsoleteOpenAsync)]
        public static Task<ITikConnection> OpenConnectionAsync(TikConnectionType connectionType, string host, int port, string user, string password,
            CancellationToken cancellationToken = default)
            => SetupFor(host, port, user, password).CreateAsync(connectionType, cancellationToken);

        /// <summary>
        /// Creates and opens a connection of the given type with every option of <paramref name="setup"/>
        /// applied. Async version of <see cref="OpenConnection(TikConnectionType, TikConnectionSetup)"/>.
        /// </summary>
        /// <param name="connectionType">Type of technology used to connect to mikrotik router.</param>
        /// <param name="setup">Router coordinates and connection options.</param>
        /// <param name="cancellationToken">Cancels the open; how far it reaches is the transport's answer.</param>
        /// <returns>Opened instance of mikrotik Connection.</returns>
        [Obsolete(ObsoleteWithSetupAsync)]
        public static Task<ITikConnection> OpenConnectionAsync(TikConnectionType connectionType, TikConnectionSetup setup,
            CancellationToken cancellationToken = default)
        {
            Guard.ArgumentNotNull(setup, nameof(setup));
            return setup.CreateAsync(connectionType, cancellationToken);
        }

        // The whole content of the four short overloads: a setup carrying nothing but the coordinates.
        // Written once so they cannot drift into applying different defaults from each other — which is
        // exactly what this class did before it went through TikConnectionSetup at all, each overload
        // opening a connection by hand and inheriting whatever that transport happened to default to.
        //
        // FromHost, not the implicit string conversion: these overloads have always documented the
        // parameter as "the host (name or ip)", and the conversion guesses between host and MAC. A router
        // whose host name is bare hexadecimal has no business being read as a MAC address here.
        private static TikConnectionSetup SetupFor(string host, int? port, string user, string password)
        {
            Guard.ArgumentNotNullOrEmptyString(host, nameof(host));
            return new TikConnectionSetup(TikRouterAddress.FromHost(host), user, password) { Port = port };
        }
    }
}
