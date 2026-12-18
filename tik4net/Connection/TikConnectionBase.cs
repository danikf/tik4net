using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace tik4net.Connection
{
    /// <summary>
    /// The plumbing every tik4net connection shares, whatever its protocol: the open state, the timeouts and
    /// encoding, the row-trace events, the safe-mode flag and the menu-schema cache. It knows nothing about how a
    /// command reaches the router.
    /// </summary>
    /// <remarks>
    /// Two families derive from it: <see cref="TikCommandConnectionBase"/>, the request→reply transports (REST, the
    /// CLI terminals, WinBox native), and the binary API, whose tagged sentence protocol is its own. A transport
    /// written outside this assembly derives from <see cref="TikCommandConnectionBase"/>; this class cannot be
    /// derived from directly.
    /// </remarks>
    public abstract class TikConnectionBase : ITikConnection, ITikConnectionCapabilities
    {
        // Volatile: the binary API's reader thread clears it when the socket fails, while callers read it.
        private volatile bool _isOpened;
        private volatile bool _lost;

        /// <param name="connectionType">The built-in transport this is; <c>null</c> for one written outside tik4net.</param>
        private protected TikConnectionBase(TikConnectionType? connectionType)
        {
            ConnectionType = connectionType;
        }

        /// <summary>
        /// Which built-in transport this connection is, and so which <see cref="TikTransportInfo"/> row describes it;
        /// <c>null</c> for a transport written outside tik4net, which has no row.
        /// </summary>
        internal TikConnectionType? ConnectionType { get; }

        // ── ITikConnection properties ─────────────────────────────────────────

        /// <inheritdoc/>
        public bool DebugEnabled { get; set; } = System.Diagnostics.Debugger.IsAttached;

        /// <inheritdoc/>
        public bool IsOpened => _isOpened;

        /// <inheritdoc/>
        public Encoding Encoding { get; set; } = Encoding.UTF8;

        /// <inheritdoc/>
        public TimeSpan SendTimeout
        {
            get => TimeSpan.FromMilliseconds(SendTimeoutMs);
            set => SendTimeoutMs = TikTimeouts.ToMilliseconds(value, nameof(value));
        }

        /// <inheritdoc/>
        public TimeSpan ReceiveTimeout
        {
            get => TimeSpan.FromMilliseconds(ReceiveTimeoutMs);
            set => ReceiveTimeoutMs = TikTimeouts.ToMilliseconds(value, nameof(value));
        }

        /// <inheritdoc/>
        public TimeSpan ConnectTimeout
        {
            get => TimeSpan.FromMilliseconds(ConnectTimeoutMs);
            set => ConnectTimeoutMs = TikTimeouts.ToMilliseconds(value, nameof(value));
        }

        // The transports' sockets and read loops count in milliseconds; these are the public timeouts in that unit.
        // Timeout.Infinite (-1; the setters admit nothing else at or below zero) means no bound of our own: the socket's own timeout, and for a connect TikTimeouts.ConnectBoundMs /
        // HandshakeBoundMs (ITikConnection.ConnectTimeout).
        internal int SendTimeoutMs { get; set; } = 30000;
        internal int ReceiveTimeoutMs { get; set; } = 30000;
        internal int ConnectTimeoutMs { get; set; } = 15000;

        /// <inheritdoc/>
        public event EventHandler<TikConnectionCommCallbackEventArgs>? OnReadRow;

        /// <inheritdoc/>
        public event EventHandler<TikConnectionCommCallbackEventArgs>? OnWriteRow;

        // ── Capabilities ──────────────────────────────────────────────────────

        /// <inheritdoc/>
        public abstract TikConnectionCapability Capabilities { get; }

        // ── Transport ─────────────────────────────────────────────────────────

        // Every Open reads the password's prefix here, once (TikPassword: plain: and dpapi: are read, env: and file:
        // refused), and hands the transport the password itself through OpenInternal.

        /// <inheritdoc/>
        /// <remarks>Opens on the transport's default port; a transport written outside tik4net has none — see
        /// <see cref="OpenInternal(string, string, string)"/>.</remarks>
        public void Open(string host, string user, string password)
            => OpenInternal(host, user, TikPassword.ResolveCredential(password, nameof(password)));

        /// <inheritdoc/>
        public void Open(string host, int port, string user, string password)
            => OpenInternal(host, port, user, TikPassword.ResolveCredential(password, nameof(password)));

        /// <inheritdoc/>
        /// <remarks>Opens on the transport's default port; see <see cref="Open(string, string, string)"/>.</remarks>
        public Task OpenAsync(string host, string user, string password,
            CancellationToken cancellationToken = default)
            => OpenInternalAsync(host, user, TikPassword.ResolveCredential(password, nameof(password)), cancellationToken);

        /// <inheritdoc/>
        public Task OpenAsync(string host, int port, string user, string password,
            CancellationToken cancellationToken = default)
            => OpenInternalAsync(host, port, user, TikPassword.ResolveCredential(password, nameof(password)), cancellationToken);

        /// <summary>
        /// Opens the connection on the transport's default port. <paramref name="password"/> is the password itself: the
        /// public <see cref="Open(string, string, string)"/> has already read its prefix.
        /// </summary>
        /// <remarks>A transport written outside tik4net has no default port: override this and
        /// <see cref="OpenInternalAsync(string, string, string, CancellationToken)"/>, or the default throws
        /// <see cref="NotSupportedException"/>.</remarks>
        protected virtual void OpenInternal(string host, string user, string password)
            => OpenInternal(host, DefaultPortOrThrow(), user, password);

        /// <summary>
        /// Opens the connection. <paramref name="password"/> is the password itself: the public
        /// <see cref="Open(string, int, string, string)"/> has already read its prefix (see <see cref="TikPassword"/>).
        /// </summary>
        protected abstract void OpenInternal(string host, int port, string user, string password);

        /// <summary>Async version of <see cref="OpenInternal(string, string, string)"/>.</summary>
        protected virtual Task OpenInternalAsync(string host, string user, string password,
            CancellationToken cancellationToken)
            => OpenInternalAsync(host, DefaultPortOrThrow(), user, password, cancellationToken);

        /// <summary>Async version of <see cref="OpenInternal(string, int, string, string)"/>.</summary>
        protected abstract Task OpenInternalAsync(string host, int port, string user, string password,
            CancellationToken cancellationToken);

        /// <summary>
        /// Opens with a password already read — the setup's, whose constructor read its prefix — so that it is not
        /// escaped only to be read again. A <c>null</c> port is the transport's default.
        /// </summary>
        internal void OpenWithPasswordRead(string host, int? port, string user, string password)
        {
            if (port is int p)
                OpenInternal(host, p, user, password);
            else
                OpenInternal(host, user, password);
        }

        /// <summary>Async version of <see cref="OpenWithPasswordRead"/>.</summary>
        internal Task OpenWithPasswordReadAsync(string host, int? port, string user, string password,
            CancellationToken cancellationToken)
            => port is int p
                ? OpenInternalAsync(host, p, user, password, cancellationToken)
                : OpenInternalAsync(host, user, password, cancellationToken);

        /// <inheritdoc/>
        public void Close() => CloseInternal();

        /// <summary>
        /// Closes the connection: what <see cref="Close"/> and, unless <see cref="DisposeInternal"/> is overridden,
        /// <see cref="Dispose"/> do. Must not throw for a connection that is already closed.
        /// </summary>
        protected abstract void CloseInternal();

        /// <summary>The port the parameterless <c>Open</c> dials: the transport table's, for a built-in transport.</summary>
        private int DefaultPortOrThrow()
            => ConnectionType is TikConnectionType type
                ? TikTransportInfo.Of(type).DefaultPort
                : throw new NotSupportedException(GetType().Name + " has no default port: override OpenInternal(host, "
                    + "user, password) and OpenInternalAsync(host, user, password, cancellationToken), or call the overload "
                    + "that takes a port.");

        // ── Command factory ───────────────────────────────────────────────────

        // The one thing a transport decides; the seven factory overloads below are the same for every transport, and
        // each forwards here. A null commandText is a command whose text the caller sets later. The parameters are
        // given to the command as they are and resolved when it runs, so the command's default format applies to
        // them whether they were passed here or added afterwards.
        private protected abstract ITikCommand CreateCommandInternal(string? commandText,
            TikCommandParameterFormat defaultParameterFormat, ITikCommandParameter[] parameters);

        // Not virtual: a parameter is a value of name, value and format, one class for every transport (it refuses
        // an empty name).
        private static ITikCommandParameter CreateParameterInternal(string name, string? value,
            TikCommandParameterFormat parameterFormat)
            => new TikCommandParameter(name, value, parameterFormat);

        /// <inheritdoc/>
        public ITikCommand CreateCommand()
            => CreateCommandInternal(null, TikCommandParameterFormat.Default, Array.Empty<ITikCommandParameter>());

        /// <inheritdoc/>
        public ITikCommand CreateCommand(string commandText, params ITikCommandParameter[] parameters)
            => CreateCommandInternal(commandText, TikCommandParameterFormat.Default, parameters);

        /// <inheritdoc/>
        public ITikCommand CreateCommand(string commandText, TikCommandParameterFormat defaultParameterFormat,
            params ITikCommandParameter[] parameters)
            => CreateCommandInternal(commandText, defaultParameterFormat, parameters);

        /// <inheritdoc/>
        public ITikCommand CreateCommandAndParameters(string commandText, params string[] parameterNamesAndValues)
            => CreateCommandInternal(commandText, TikCommandParameterFormat.Default,
                TikCommandParameter.FromPairs(parameterNamesAndValues, nameof(parameterNamesAndValues)));

        /// <inheritdoc/>
        public ITikCommand CreateCommandAndParameters(string commandText, TikCommandParameterFormat defaultParameterFormat,
            params string[] parameterNamesAndValues)
            => CreateCommandInternal(commandText, defaultParameterFormat,
                TikCommandParameter.FromPairs(parameterNamesAndValues, nameof(parameterNamesAndValues)));

        /// <inheritdoc/>
        public ITikCommandParameter CreateParameter(string name, string? value)
            => CreateParameterInternal(name, value, TikCommandParameterFormat.Default);

        /// <inheritdoc/>
        public ITikCommandParameter CreateParameter(string name, string? value, TikCommandParameterFormat parameterFormat)
            => CreateParameterInternal(name, value, parameterFormat);

        // ── Open state ────────────────────────────────────────────────────────

        /// <summary>
        /// Tracks whether this connection currently holds Safe Mode. Maintained and reported by the
        /// connections that implement <see cref="ITikSafeModeConnection"/>; it lives here because the bookkeeping
        /// is identical wherever safe mode exists, while the interface deliberately does not — REST cannot bind a
        /// rollback to a connection it does not keep, so it implements neither the interface nor a set of methods
        /// that only throw.
        /// </summary>
        protected bool SafeModeHeld { get; set; }

        /// <summary>
        /// Whether a session the router dropped may be rebuilt underneath the caller (the MAC-layer terminals, WinBox
        /// native). Safe Mode is the one case where it must not be: dropping the session is what rolls Safe Mode's
        /// changes back, so silently opening a new one would hide exactly the event the caller asked to be protected
        /// by, and the new session would not hold Safe Mode either. The caller gets
        /// <see cref="TikConnectionSessionClosedException"/> instead. Nor while an <c>ExecuteWithCallbackAsync</c> runs: the
        /// rebuild exists for the router's idle logout, and a running callback's polls keep the session busy, so a drop
        /// under it is a lost connection (the router or an administrator ended the session), reported to its
        /// <c>errorCallback</c> rather than survived on a new session.
        /// </summary>
        private protected bool SessionRebuildAllowed => !SafeModeHeld && Volatile.Read(ref _runningCallbacks) == 0;

        // How many ExecuteWithCallbackAsync commands run on this connection (TikGenericCommand counts them in and out).
        private int _runningCallbacks;

        /// <summary>An <c>ExecuteWithCallbackAsync</c> starts on this connection; <see cref="CallbackEnded"/> once it ends.</summary>
        internal void CallbackStarted() => Interlocked.Increment(ref _runningCallbacks);

        /// <summary>An <c>ExecuteWithCallbackAsync</c> counted by <see cref="CallbackStarted"/> has ended.</summary>
        internal void CallbackEnded() => Interlocked.Decrement(ref _runningCallbacks);

        /// <summary>
        /// The exception for "the connection was closed while this command was still running", on every transport.
        /// <see cref="TikCommandConnectionBase.ClosedWhileRunning"/> says why it is worded as it is.
        /// </summary>
        /// <param name="inner">Whatever the torn-down transport threw, or reported.</param>
        internal static TikConnectionNotOpenException ClosedWhileRunningException(Exception inner)
            => new TikConnectionNotOpenException(
                "The connection was closed while this command was in flight. Whether the router received "
                + "and executed it is not known — Close does not wait for a running command. Close from the "
                + "thread that owns the connection, or let the command finish first.", inner);

        /// <summary>
        /// The take and release of Safe Mode on every transport that has it: runs <paramref name="act"/> only when Safe
        /// Mode is not already in the wanted state, then records it. A call that would change nothing sends nothing.
        /// </summary>
        /// <param name="take"><c>true</c> to take Safe Mode, <c>false</c> to release it.</param>
        /// <param name="act">What the transport sends; when it throws, the held state is left as it was.</param>
        private protected void SafeModeTransition(bool take, Action act)
        {
            EnsureOpened();
            if (SafeModeHeld == take) return;
            act();
            SafeModeHeld = take;
        }

        /// <summary>
        /// Backs <see cref="ITikMenuSchemaConnection.ValidateWrites"/> on every transport that implements it.
        /// </summary>
        internal bool ValidateWrites { get; set; }

        /// <summary>
        /// Subclasses must call this after a successful login to mark the connection as open.
        /// </summary>
        protected void SetOpened()
        {
            // What the previous open learnt about its router's menus is not true of this one.
            MenuSchemas = new TikMenuSchemaCache();
            _lost = false;
            _isOpened = true;
        }

        /// <summary>The menus described on this open (<see cref="TikMenuSchemaExtensions.DescribeMenu(ITikConnection, string)"/>).</summary>
        internal TikMenuSchemaCache MenuSchemas { get; private set; } = new TikMenuSchemaCache();

        /// <summary>
        /// Subclasses must call this when closing or on a fatal error to mark the connection as closed.
        /// </summary>
        protected void SetClosed() => _isOpened = false;

        /// <summary>
        /// Subclasses call this before closing the connection themselves because it broke (a read that cannot be
        /// brought back in step, a session that cannot be reopened), so that close is not taken for the caller's.
        /// </summary>
        private protected void MarkLost() => _lost = true;

        /// <summary>
        /// True when the connection is closed and the caller closed it: closed, and not marked lost since it was
        /// opened. A running monitor ends quietly on this and reports an error on any other close.
        /// </summary>
        internal bool ClosedByCaller => !_isOpened && !_lost;

        /// <summary>
        /// Throws <see cref="TikConnectionNotOpenException"/> when the connection has not been opened. A transport
        /// that can also tell a session which stopped answering overrides it and adds that check.
        /// </summary>
        protected virtual void EnsureOpened()
        {
            if (!_isOpened)
                throw NotOpen();
        }

        /// <summary>
        /// The transport's name in diagnostics such as "API connection is not open.": its table row's name, or the type's
        /// name for a transport written outside tik4net.
        /// </summary>
        private protected string TransportName
            => ConnectionType is TikConnectionType type ? TikTransportInfo.Of(type).DisplayName : GetType().Name;

        /// <summary>The one "connection is not open" exception every transport throws.</summary>
        private protected TikConnectionNotOpenException NotOpen() => new TikConnectionNotOpenException(TransportName + " connection is not open.");

        // ── IDisposable ────────────────────────────────────────────────────────

        /// <inheritdoc/>
        public void Dispose() => DisposeInternal();

        /// <summary>
        /// Releases the connection: what <see cref="Dispose"/> does. Closes it by default; a transport overrides it
        /// when a connection that is not open can still hold something to release.
        /// </summary>
        protected virtual void DisposeInternal() => CloseInternal();

        // ── Diagnostics ────────────────────────────────────────────────────────

        /// <summary>
        /// True when row-level tracing would be observed by someone — either <see cref="DebugEnabled"/>
        /// is set, or a <see cref="OnReadRow"/>/<see cref="OnWriteRow"/> handler is attached. Subclasses
        /// can gate the (potentially costly) rendering of a trace word behind this so it is only built
        /// when something is actually listening.
        /// </summary>
        protected bool RowTracingEnabled => DebugEnabled || OnReadRow != null || OnWriteRow != null;

        /// <summary>Short tag prefixing <see cref="DebugEnabled"/> trace lines (e.g. <c>MAC-Telnet&gt;&gt;</c>), naming the
        /// channel. The transport's name by default: a built-in transport's own (<c>API</c>, <c>Telnet</c>, <c>WinBox
        /// native</c>…), the type's name for one written outside tik4net, which may override it.</summary>
        protected virtual string DiagnosticPrefix => TransportName;

        /// <summary>Fires <see cref="OnWriteRow"/> and writes a trace line when <see cref="DebugEnabled"/>.</summary>
        protected void FireWriteRow(string word)
        {
            OnWriteRow?.Invoke(this, new TikConnectionCommCallbackEventArgs(word));
            if (DebugEnabled)
                WriteDebugLine(">> ", word);
        }

        /// <summary>Fires <see cref="OnReadRow"/> and writes a (truncated) trace line when <see cref="DebugEnabled"/>.</summary>
        protected void FireReadRow(string word)
        {
            OnReadRow?.Invoke(this, new TikConnectionCommCallbackEventArgs(word));
            if (DebugEnabled)
                WriteDebugLine("<< ", word != null && word.Length > 200 ? word.Substring(0, 200) + "..." : word);
        }

        // Through Trace, not Debug: Debug.WriteLine is [Conditional("DEBUG")] and the package is built in Release, where
        // the call is compiled out and the option did nothing. TRACE is defined in every configuration. A login
        // credential word is redacted as TikWireTrace redacts it — Trace output is the kind that ends up in a file.
        private void WriteDebugLine(string direction, string? word)
        {
            if (Diagnostics.TikWireTrace.IsSecretWord(word))
                word = word!.Substring(0, word.IndexOf('=', 1) + 1) + "<redacted>";
            System.Diagnostics.Trace.WriteLine(DiagnosticPrefix + direction + word);
        }
    }
}
