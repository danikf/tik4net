using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Renci.SshNet;
using Renci.SshNet.Common;
using tik4net.Cli;
using tik4net.Connection;
using tik4net.Diagnostics;

namespace tik4net.Ssh
{
    /// <summary>
    /// Low-level SSH PTY client for RouterOS: SSH.NET performs the transport and authentication, and this opens the
    /// interactive shell (<see cref="ShellStream"/>) in raw terminal modes, settles it to the prompt and closes it.
    /// Every read and write on the shell is <see cref="CliPtySession"/>'s, as on Telnet. Unlike Telnet there is no IAC
    /// negotiation (SSH has none) and no <c>Login:</c>/<c>Password:</c> exchange (SSH.NET authenticates before the shell
    /// starts).
    /// </summary>
    internal sealed class SshShellClient : ICliByteStream
    {
        // Assigned in Connect, not the constructor, and cleared by Close so a disposed client is never reused. Read
        // through Ssh / Shell, which report a use outside that window as not connected rather than as an NRE.
        private SshClient? _ssh;
        private ShellStream? _shell;
        private SshClient Ssh => _ssh ?? throw new InvalidOperationException("The SSH client is not connected.");
        private ShellStream Shell => _shell ?? throw new InvalidOperationException("The SSH shell is not open.");

        // Every read and write after the shell opens: the console over this channel. One Enter is a bare CR: over a
        // PTY a CR LF is two Enters (Telnet's NVT reads it as one).
        private readonly CliPtySession _pty;

        /// <summary>The console over this shell: the terminal the connection holds. Its end and dispose are <see cref="Close"/>.</summary>
        internal CliConsole Terminal => _pty.Terminal;

        internal SshShellClient(Encoding encoding, CliClientTimeouts timeouts)
        {
            _timeouts = timeouts;
            _pty = new CliPtySession(this, encoding ?? Encoding.UTF8, timeouts.ReceiveMs, "SSH", "ssh.pty", CliTerminalText.Enter, Close);
        }

        private readonly CliClientTimeouts _timeouts;

        // ── Connect ───────────────────────────────────────────────────────────

        /// <summary>
        /// Connects and authenticates over SSH, then opens the interactive PTY shell. RouterOS accepts
        /// terminal modifiers appended to the login name (<c>+c</c> = no ANSI colour) for cleaner output;
        /// if the router rejects the suffixed name we retry once with the plain user name.
        /// </summary>
        /// <exception cref="System.Net.Sockets.SocketException">Nothing answered: the port refused the connection,
        /// the host was unreachable, or the connection was not established within the timeout.</exception>
        /// <exception cref="TikConnectionLoginException">The router answered and refused the credentials (the
        /// <see cref="SshAuthenticationException"/> inside).</exception>
        /// <exception cref="TikConnectionHostKeyMismatchException">A <paramref name="hostKeyPin"/> is set and the router's host
        /// key has another fingerprint; refused in the key exchange, before anything of the login is sent.</exception>
        internal void Connect(string host, int port, string user, string password, IPrivateKeySource? key = null,
            string? hostKeyPin = null)
        {
            _hostKeyPin = hostKeyPin;
            try
            {
                _ssh = CreateClient(host, port, RouterOsCliLogin.WithTerminalLoginFlags(user), password, key);
                ConnectOrTimeOut(Ssh);
            }
            catch (SshAuthenticationException)
            {
                // Router rejected the '+c' terminal-flag suffix on the user name — retry plain. A wrong password takes the
                // same route, so it costs two failed logins in the router's log; and a plain login gets a coloured console.
                TikWireTrace.Emit("ssh.login", TikWireDir.Note, "login with terminal flags refused - retrying the plain user name");
                SafeDispose(_ssh);
                _ssh = CreateClient(host, port, user, password, key);
                try { ConnectOrTimeOut(Ssh); }
                catch (SshAuthenticationException ex) { throw new TikConnectionLoginException(ex); }
            }

            // cols/rows 0 → RouterOS uses the cursor-probe negotiation (Vt100State) to size the terminal.
            // Raw terminal modes: the server-side PTY must NOT do its own line discipline, otherwise the
            // control keys we send for Safe Mode are eaten before reaching RouterOS — most importantly
            // Ctrl+D (VEOF) would be turned into channel EOF and tear the session down (SafeModeUnroll),
            // and Ctrl+C (ISIG) into SIGINT. RouterOS runs its own interactive line editor and expects
            // raw keystrokes, exactly like the Telnet byte stream. So disable echo, canonical mode,
            // signal generation, extended input and flow control, letting every byte pass through.
            _shell = Ssh.CreateShellStream("vt100", 0, 0, 4096, 25, 8192, RawTerminalModes);
            Shell.Closed += (_, __) => _shellClosed = true;
        }

        // Set when the server closes the channel. A closed ShellStream has no data available and no read to
        // return 0 from, so without this a read would wait the whole receive deadline out on a session that is gone.
        private volatile bool _shellClosed;

        // DataAvailable of a stream whose channel has closed can throw rather than answer false.
        private bool ShellHasData()
        {
            try { return Shell.DataAvailable; }
            catch (ObjectDisposedException) { _shellClosed = true; return false; }
        }

        // The session has ended and nothing it delivered is left to read.
        private bool ShellClosedAndDrained => (_shellClosed || SessionGone()) && !ShellHasData();

        // The SSH session's TCP connection has ended. RouterOS closes it on a reboot without closing the channel first, so
        // the shell's Closed event never comes and the read waited out its whole deadline: measured on 7.25.3 (2026-12-13),
        // IsConnected false within 250 ms of "system will reboot shortly", and neither Closed nor ErrorOccurred within 45 s.
        private bool SessionGone()
        {
            try { return _ssh?.IsConnected != true; }
            catch (ObjectDisposedException) { return true; }
        }

        // PTY modes that make the server pass bytes through untouched (see Connect). Value 0 = off.
        private static readonly IDictionary<TerminalModes, uint> RawTerminalModes = new Dictionary<TerminalModes, uint>
        {
            { TerminalModes.ECHO,   0 }, // no PTY echo (RouterOS echoes at the application level)
            { TerminalModes.ICANON, 0 }, // no line buffering / special EOF/EOL handling
            { TerminalModes.ISIG,   0 }, // Ctrl+C/Ctrl+\ delivered as bytes, not signals
            { TerminalModes.IEXTEN, 0 }, // no extended input processing
            { TerminalModes.IXON,   0 }, // no XON/XOFF output flow control
            { TerminalModes.IXOFF,  0 }, // no XON/XOFF input flow control
            { TerminalModes.ICRNL,  0 }, // do not translate CR→NL on input
            { TerminalModes.INLCR,  0 }, // do not translate NL→CR on input
            { TerminalModes.OPOST,  0 }, // no output post-processing
        };

        // SSH.NET reports a refused port as the SocketException itself, but a connection that is not
        // established in time as its own SshOperationTimeoutException. That one is turned into the
        // SocketException the binary API and Telnet throw for the same case, so a timeout is a network failure
        // on every transport rather than — wrapped by the connection's open — a login failure on this one.
        private void ConnectOrTimeOut(SshClient client)
        {
            try
            {
                client.Connect();
            }
            catch (SshOperationTimeoutException)
            {
                SafeDispose(client);
                throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.TimedOut);
            }
            catch (SshConnectionException ex) when (_refusedHostKey != null)
            {
                // SSH.NET ends the key exchange with "Key exchange negotiation failed" when CanTrust is false.
                SafeDispose(client);
                throw new TikConnectionHostKeyMismatchException("SSH", _hostKeyPin!, _refusedHostKey, ex);
            }
        }

        // The pinned host-key fingerprint (canonical SHA256: form), or null to accept any host key; and the fingerprint
        // of a host key it refused, for the exception.
        private string? _hostKeyPin;
        private string? _refusedHostKey;

        // Decides in the key exchange, before the user name, the password or the key is sent.
        private void CheckHostKey(object? sender, HostKeyEventArgs e)
        {
            string presented = TikFingerprint.OfSshHostKey(e.HostKey);
            if (string.Equals(presented, _hostKeyPin, StringComparison.Ordinal))
                return;
            _refusedHostKey = presented;
            e.CanTrust = false;
        }

        /// <summary>
        /// Reads <see cref="ITikSshKeyConnection.SshPrivateKey"/> once, before connecting, so a key that cannot be read
        /// (a wrong passphrase, an unknown format) is reported as that rather than as a refused login.
        /// </summary>
        internal static IPrivateKeySource ReadPrivateKey(string keyText, string? passphrase)
        {
            try
            {
                using (var stream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(keyText)))
                    return new PrivateKeyFile(stream, passphrase);
            }
            catch (Exception ex)
            {
                throw new ArgumentException("SshPrivateKey could not be read: " + ex.Message
                    + " It must be the text of an OpenSSH or PEM private key file, with SshPrivateKeyPassphrase when it is encrypted.",
                    "SshPrivateKey", ex);
            }
        }

        private SshClient CreateClient(string host, int port, string user, string password, IPrivateKeySource? key)
        {
            // With a key: the key first, and the password second only when one was given — an empty password would be
            // one more refused attempt in the router's log.
            var methods = new List<AuthenticationMethod>();
            if (key != null)
                methods.Add(new PrivateKeyAuthenticationMethod(user, key));
            if (key == null || !string.IsNullOrEmpty(password))
                methods.Add(new PasswordAuthenticationMethod(user, password ?? string.Empty));
            // SSH.NET bounds its TCP connect and its handshake with the one value, so ConnectTimeout <= 0 gives both the
            // receive timeout (TikTimeouts.HandshakeBoundMs) rather than an immediate failure.
            var info = new ConnectionInfo(host, port, user, methods.ToArray())
            {
                Timeout = TimeSpan.FromMilliseconds(TikTimeouts.HandshakeBoundMs(_timeouts.ConnectMs, _timeouts.ReceiveMs())),
            };
            var client = new SshClient(info);
            if (_hostKeyPin != null)
                client.HostKeyReceived += CheckHostKey;
            return client;
        }

        /// <summary>
        /// Settles the freshly-opened shell to a usable prompt: dismisses the RouterOS "change your
        /// password" nag with Ctrl-C and drains the post-login VT100 redraw. The shared
        /// <see cref="RouterOsCliLogin.ResolveToPromptAsync"/> owns the RouterOS-specific semantics;
        /// SSH skips the Login:/Password: exchange because SSH.NET already authenticated.
        /// </summary>
        internal async Task SettleAfterConnectAsync(CancellationToken ct)
        {
            await RouterOsCliLogin.ResolveToPromptAsync(_pty.ReadUntilAsync, _pty.SendBytesAsync, ct, transport: "SSH").ConfigureAwait(false);
            _pty.AtShell = true;

            // RouterOS performs a VT100 cursor-probe / redraw right after the shell opens and may emit the
            // prompt a second time; consume the residual so it does not leak into the first command's read.
            await _pty.Terminal.DrainAsync(RouterOsCliLogin.PostLoginDrainMs, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// From the agent's shell, continues this terminal into a RoMON target through <c>/tool romon ssh</c>
        /// (<see cref="CliPtySession.EnterRomonAsync"/>). Every command after it runs on the target.
        /// </summary>
        /// <returns>The agent's own RoMON id.</returns>
        internal Task<string> EnterRomonAsync(RomonRelayTarget target, CancellationToken ct)
            => _pty.EnterRomonAsync(target, ct);

        // ── Close / Dispose ───────────────────────────────────────────────────

        /// <summary>Asks RouterOS to leave the console (<c>/quit</c>), then tears the shell down.</summary>
        /// <param name="answerSafeModeQuestion">The session holds Safe Mode: <c>/quit</c>'s question is answered with
        /// <c>y</c> after one Enter, and the shell is torn down only once the router has ended the session
        /// (<see cref="CliPtySession.EndSession"/>).</param>
        internal void Close(bool answerSafeModeQuestion = false)
        {
            // Asking RouterOS to exit releases the interactive session on the router at once.
            if (_shell != null)
                _pty.EndSession(answerSafeModeQuestion);
            try { _shell?.Dispose(); } catch { /* ignore */ }
            try { if (_ssh?.IsConnected == true) Ssh.Disconnect(); } catch { /* ignore */ }
            SafeDispose(_ssh);
            _ssh = null;
            _shell = null;
        }

        private static void SafeDispose(SshClient? client)
        {
            try { client?.Dispose(); } catch { /* ignore */ }
        }

        // ── ICliByteStream ────────────────────────────────────────────────────

        bool ICliByteStream.HasData => ShellHasData();

        // SSH.NET's Read returns what is buffered; it is only called while data is available, so it does not block.
        Task<int> ICliByteStream.ReadAsync(byte[] buffer, CancellationToken ct)
            => Task.FromResult(Shell.Read(buffer, 0, buffer.Length));

        int ICliByteStream.Read(byte[] buffer) => Shell.Read(buffer, 0, buffer.Length);

        bool ICliByteStream.ClosedAndDrained => ShellClosedAndDrained;

        Task ICliByteStream.WriteAsync(byte[] bytes, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ((ICliByteStream)this).Write(bytes);
            return Task.CompletedTask;
        }

        // SSH.NET's write is synchronous: the async one above is this one.
        void ICliByteStream.Write(byte[] bytes)
        {
            try
            {
                Shell.Write(bytes, 0, bytes.Length);
                Shell.Flush();
            }
            catch (ObjectDisposedException)
            {
                // The server closed the channel; the PTY session reports the write as the closed connection it is.
                _shellClosed = true;
                throw;
            }
        }
    }
}
