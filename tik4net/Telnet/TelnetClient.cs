using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Cli;
using tik4net.Connection;

namespace tik4net.Telnet
{
    /// <summary>
    /// Low-level Telnet TCP client for RouterOS: the TCP connect, the interactive login and the close, with IAC option
    /// negotiation filtered out of every received chunk (<see cref="TelnetNegotiator"/>). Every read and write after the
    /// connect — commands, VT100 replies, paging prevention, echo and prompt removal — is the console's: a
    /// <see cref="CliConsole"/> over the <see cref="CliPtySession"/> carrier.
    /// </summary>
    internal sealed class TelnetClient : ICliByteStream
    {
        // Assigned by Connect(), called right after construction; read through TcpClient / Stream, which report a use
        // before it as not connected rather than as an NRE.
        private TcpClient? _tcpClient;
        private NetworkStream? _stream;
        private TcpClient TcpClient => _tcpClient ?? throw new InvalidOperationException("The Telnet socket is not connected.");
        private NetworkStream Stream => _stream ?? throw new InvalidOperationException("The Telnet socket is not connected.");
        private readonly Encoding _encoding;
        private readonly Func<int> _receiveTimeout;
        // Read at each use rather than taken once: ITikConnection.ReceiveTimeout may change on an open connection,
        // and the API and REST honour that per command.
        private int ReceiveTimeoutMs => _receiveTimeout();

        // Every read and write after the connect: the console over this socket, IAC negotiation filtered and
        // answered on the way in. One Enter is CR LF, which the Telnet NVT reads as one.
        private readonly CliPtySession _pty;

        /// <summary>The console over this socket: the terminal the connection holds. Its end and dispose are <see cref="Close"/>.</summary>
        internal CliConsole Terminal => _pty.Terminal;

        internal TelnetClient(Encoding encoding, CliClientTimeouts timeouts)
        {
            _encoding = encoding ?? Encoding.UTF8;
            _receiveTimeout = timeouts.ReceiveMs;
            _connectTimeoutMs = timeouts.ConnectMs;
            _sendTimeoutMs = timeouts.SendMs;
            _pty = new CliPtySession(this, _encoding, _receiveTimeout, "Telnet", "telnet.sock", CliTerminalText.TelnetEnter, Close,
                TelnetNegotiator.FilterAndRespond, TelnetNegotiator.EscapeData);
        }

        private readonly int _connectTimeoutMs;

        // Separate from ReceiveTimeoutMs. They are two different questions - how long the router may take
        // to answer, and how long a write may block - and ITikConnection exposes them as two properties, so
        // honouring one with the other would make SendTimeout a setting the caller can change with no effect.
        private readonly int _sendTimeoutMs;

        // ── Connect ───────────────────────────────────────────────────────────

        internal void Connect(string host, int port)
        {
            _tcpClient = new TcpClient { NoDelay = true };
            try
            {
                TikTcp.Connect(TcpClient, host, port, _connectTimeoutMs);
            }
            catch
            {
                TcpClient.Close();
                throw;
            }

            _stream = TcpClient.GetStream();
            Stream.ReadTimeout = ReceiveTimeoutMs;
            Stream.WriteTimeout = _sendTimeoutMs > 0 ? _sendTimeoutMs : Timeout.Infinite;
        }

        // ── Login ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Performs the RouterOS interactive login. The RouterOS-specific prompt/nag/error semantics
        /// live in the shared <see cref="RouterOsCliLogin"/> (reused by all PTY transports); this
        /// method only supplies the Telnet byte I/O primitives.
        /// </summary>
        internal async Task LoginAsync(string user, string password, CancellationToken ct)
        {
            await RouterOsCliLogin.LoginAsync(
                user, password,
                useTerminalFlags: true,
                readUntil: _pty.ReadUntilAsync,
                sendLine: _pty.SendLineAsync,
                sendBytes: _pty.SendBytesAsync,
                ct: ct).ConfigureAwait(false);
            _pty.AtShell = true;

            // RouterOS performs a VT100 cursor-probe / redraw right after login and emits the shell
            // prompt a *second* time. LoginAsync returns on the first prompt; if we don't consume the
            // residual redraw it leaks into the first command's read and is mistaken for that command's
            // completion → empty output. Drain until the stream goes quiet. (See Docs/findings-winbox-terminal.md §3.)
            await _pty.Terminal.DrainAsync(RouterOsCliLogin.PostLoginDrainMs, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// From the agent's shell, continues this terminal into a RoMON target through <c>/tool romon ssh</c>
        /// (<see cref="CliPtySession.EnterRomonAsync"/>). Every command after it runs on the target.
        /// </summary>
        /// <returns>The agent's own RoMON id.</returns>
        internal Task<string> EnterRomonAsync(RomonRelayTarget target, CancellationToken ct)
            => _pty.EnterRomonAsync(target, ct);

        /// <summary>Whether the console stands at a shell prompt (<see cref="CliPtySession.AtShell"/>); settable for a test
        /// that starts from a logged-in terminal.</summary>
        internal bool AtShell { get => _pty.AtShell; set => _pty.AtShell = value; }

        // ── Close / Dispose ───────────────────────────────────────────────────

        /// <summary>Asks RouterOS to leave the console (<c>/quit</c>), then closes the socket.</summary>
        /// <param name="answerSafeModeQuestion">The session holds Safe Mode: <c>/quit</c>'s question is answered with
        /// <c>y</c>, and the socket is closed only once the router has ended the session
        /// (<see cref="CliPtySession.EndSession"/>).</param>
        internal void Close(bool answerSafeModeQuestion = false)
        {
            // Asking RouterOS to exit releases the interactive session on the router at once rather than when the TCP
            // connection times out.
            if (_stream != null)
                _pty.EndSession(answerSafeModeQuestion);
            try { _stream?.Close(); } catch { /* ignore */ }
            try { _tcpClient?.Close(); } catch { /* ignore */ }
        }

        // ── ICliByteStream ────────────────────────────────────────────────────

        bool ICliByteStream.HasData => Stream.DataAvailable;

        Task<int> ICliByteStream.ReadAsync(byte[] buffer, CancellationToken ct)
            => Stream.ReadAsync(buffer, 0, buffer.Length, ct);

        int ICliByteStream.Read(byte[] buffer) => Stream.Read(buffer, 0, buffer.Length);

        // DataAvailable stays false once the router has closed, so a close never arrives as a 0 read here: the socket is
        // readable with nothing to read instead.
        bool ICliByteStream.ClosedAndDrained
        {
            get
            {
                try
                {
                    Socket socket = TcpClient.Client;
                    return socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0;
                }
                catch (ObjectDisposedException) { return true; }
                catch (SocketException) { return true; }
            }
        }

        Task ICliByteStream.WriteAsync(byte[] bytes, CancellationToken ct)
            => Stream.WriteAsync(bytes, 0, bytes.Length, ct);

        // Bounded by the stream's WriteTimeout (the connection's SendTimeout), which a synchronous write honours.
        void ICliByteStream.Write(byte[] bytes) => Stream.Write(bytes, 0, bytes.Length);
    }
}
