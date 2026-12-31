using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace tik4net
{
    /// <summary>
    /// The root of every tik4net exception: connection, login and command errors all derive from it.
    /// </summary>
    /// <remarks>
    /// The O/R mapper's two value checks are the exception: <c>TikUnparsedValueException</c> and
    /// <c>TikStrictValueException</c> report a value already read into an entity, not anything the router or the
    /// connection did, and derive from <see cref="InvalidOperationException"/>.
    /// </remarks>
    public abstract class TikConnectionException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionException"/> class.
        /// </summary>
        protected TikConnectionException()
            : base()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionException"/> class.
        /// </summary>
        /// <param name="message">The message.</param>
        protected TikConnectionException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionException"/> class.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <param name="innerException">The inner exception, if any.</param>
        protected TikConnectionException(string message, Exception? innerException)
            : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Exception when command is performed via not opened <see cref="ITikConnection"/>.
    /// </summary>
    public class TikConnectionNotOpenException : TikConnectionException
    {
        /// <summary>
        /// Creates the exception with the given message.
        /// </summary>
        /// <param name="message">The exception message.</param>
        public TikConnectionNotOpenException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// As above, keeping whatever the torn-down transport threw.
        /// </summary>
        /// <remarks>
        /// Used when a <c>Close</c> on another thread pulls the socket out from under a running command: the
        /// framework exception that produced (an <see cref="ObjectDisposedException"/>, an
        /// <see cref="System.IO.IOException"/>) is worth keeping for a bug report, while the type the caller
        /// catches should still be a <see cref="TikConnectionException"/>.
        /// </remarks>
        /// <param name="message">Diagnostic message.</param>
        /// <param name="innerException">The underlying transport failure.</param>
        public TikConnectionNotOpenException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Exception when an open failed: the login was refused or did not complete, or a step of the open after the
    /// login failed.
    /// </summary>
    /// <remarks>
    /// Every failure of <see cref="ITikConnection.Open(string, string, string)"/> that is not one of the exceptions
    /// it lets through as themselves arrives as this type. The message says which part failed: it begins
    /// <c>Cannot log in.</c> for the login and <c>Cannot open the connection.</c> for a step after it, such as
    /// WinBox native's menu catalog.
    /// </remarks>
    public class TikConnectionLoginException : TikConnectionException
    {
        /// <summary>
        /// Creates the exception wrapping the failure that refused the login; its message is appended.
        /// </summary>
        public TikConnectionLoginException(Exception innerException)
            : base("Cannot log in. " + innerException.Message, innerException)
        {
        }

        /// <summary>
        /// An open that failed after the router accepted the login. Its message does not say the login failed,
        /// because it did not.
        /// </summary>
        internal static TikConnectionLoginException AfterLogin(Exception innerException)
            => new TikConnectionLoginException("Cannot open the connection. " + innerException.Message, innerException);

        /// <summary>
        /// Initializes a new instance for a subclass that composes its own message and has no underlying
        /// exception to carry — the router refusing a login is a reply, not a failure of something else.
        /// </summary>
        /// <param name="message">The complete message.</param>
        protected TikConnectionLoginException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance for a subclass that composes its own message AND has an underlying
        /// exception worth keeping — a login that timed out replaces the timeout with a description of
        /// what the session had done, and the timeout stays reachable underneath it.
        /// </summary>
        /// <param name="message">The complete message.</param>
        /// <param name="innerException">The exception this one replaces.</param>
        protected TikConnectionLoginException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Thrown when the router refused the login in its own words, and went on refusing it. Carries the
    /// router's verbatim message in <see cref="RouterMessage"/>.
    /// </summary>
    /// <remarks>
    /// <para>This is <b>not</b> reported on the router's first refusal. RouterOS occasionally refuses a
    /// login whose credentials are correct — measured on 7.23.2, about one EC-SRP5 login in one to two
    /// hundred, on every transport carrying that handshake (WinBox refuses inside the handshake with
    /// <c>"invalid user name or password (6)"</c>; MAC-Telnet completes the handshake and only then
    /// writes <c>"Login failed, incorrect username or password"</c> to the terminal and hangs up). The
    /// identical request, replayed 50 ms later, is accepted — nine replays out of nine.</para>
    /// <para>The connection therefore retries a bounded number of times by itself, and this exception is
    /// what is left when the refusal did <b>not</b> clear. So by the time a caller sees it, retrying is
    /// the one thing already known not to help: treat it as a credential failure, not as something to
    /// loop on.</para>
    /// <para>It derives from <see cref="TikConnectionLoginException"/>, so code that already catches that
    /// is unaffected.</para>
    /// </remarks>
    public class TikConnectionLoginRefusedException : TikConnectionLoginException
    {
        /// <summary>The router's own refusal text, verbatim — the router speaking, not our wording.</summary>
        public string RouterMessage { get; }

        /// <summary>Which login the router refused, e.g. <c>"WinBox"</c> or <c>"MAC-Telnet"</c>.</summary>
        public string Transport { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionLoginRefusedException"/> class.
        /// </summary>
        /// <param name="transport">Which login was refused, for the message.</param>
        /// <param name="routerMessage">The router's refusal text, verbatim.</param>
        public TikConnectionLoginRefusedException(string transport, string routerMessage)
            : base("Cannot log in. The router refused the " + transport + " login: \"" + routerMessage + "\".")
        {
            Transport     = transport;
            RouterMessage = routerMessage;
        }
    }

    /// <summary>
    /// Thrown when the router opened the session and then answered nothing at all to a correctly-formed
    /// login handshake — as opposed to <see cref="TikConnectionLoginRefusedException"/>, where it answered
    /// and said no.
    /// </summary>
    /// <remarks>
    /// A MAC-layer login reaches this only once the router has ACKNOWLEDGED the session start, so the
    /// router is demonstrably answering us and the silence is about the handshake rather than about
    /// reachability. Seen on RouterOS 7.24 roughly once per few hundred logins, and it clears on the next
    /// attempt — see <c>TikOpenRetry</c>, which treats it the same way it treats a refusal.
    /// <para><see cref="WaitDescription"/> carries what the session had done by then — whether our
    /// handshake packet was ever taken, how many resends were spent on it, what did arrive — because
    /// "timed out" on its own cannot tell a router that never took our bytes from one that took them and
    /// said nothing.</para>
    /// </remarks>
    public class TikConnectionLoginNoAnswerException : TikConnectionLoginException
    {
        /// <summary>Which login went unanswered, e.g. <c>"MAC-Telnet"</c>.</summary>
        public string Transport { get; }

        /// <summary>What the session had done by the time the wait expired.</summary>
        public string WaitDescription { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionLoginNoAnswerException"/> class.
        /// </summary>
        /// <param name="transport">Which login went unanswered, for the message.</param>
        /// <param name="waitDescription">What the session had done by the time the wait expired.</param>
        /// <param name="innerException">The timeout this replaces.</param>
        public TikConnectionLoginNoAnswerException(string transport, string waitDescription,
            Exception innerException)
            : base("Cannot log in. The router opened the " + transport
                   + " session and then answered nothing to the login handshake (" + waitDescription + ").",
                   innerException)
        {
            Transport       = transport;
            WaitDescription = waitDescription;
        }
    }

    /// <summary>
    /// Thrown when the peer on the other end of the socket is not speaking the protocol this connection
    /// is speaking — most often the plain binary API pointed at the API-SSL port, or the reverse.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is deliberately NOT a <see cref="TikConnectionSSLErrorException"/>: that one means TLS was
    /// negotiated and went wrong (an untrusted certificate, no common protocol version), whereas this one
    /// means there is no TLS on that port at all — or, in the other direction, that there is TLS where
    /// plain API words were sent. The two need opposite fixes, and a single "connection closed" told
    /// nobody which they were looking at.
    /// </para>
    /// <para>
    /// The router closing the connection mid-handshake is the only symptom either mistake produces, so the
    /// message names the port that was used and what normally listens there. A closed port raises
    /// <see cref="System.Net.Sockets.SocketException"/> instead and never reaches here.
    /// </para>
    /// </remarks>
    public class TikConnectionProtocolMismatchException : TikConnectionException
    {
        /// <summary>The TCP port that was connected to.</summary>
        public int Port { get; }

        /// <summary>Whether this connection tried to negotiate TLS (<c>ApiSsl</c>) or not (<c>Api</c>).</summary>
        public bool TlsAttempted { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionProtocolMismatchException"/> class.
        /// </summary>
        /// <param name="port">The TCP port that was connected to.</param>
        /// <param name="tlsAttempted">Whether TLS was attempted (<c>ApiSsl</c>) or not (<c>Api</c>).</param>
        /// <param name="plainPort">The port that serves the plain binary API on a default RouterOS.</param>
        /// <param name="sslPort">The port that serves API-SSL on a default RouterOS.</param>
        /// <param name="symptom">
        /// What was actually observed, as one sentence — the peer closed the socket, or it never answered.
        /// The advice that follows is derived from <paramref name="port"/>; this is the evidence for it.
        /// </param>
        /// <param name="innerException">The I/O failure this replaces, if there was one.</param>
        public TikConnectionProtocolMismatchException(int port, bool tlsAttempted,
            int plainPort, int sslPort, string symptom, Exception? innerException)
            : base(BuildMessage(port, tlsAttempted, plainPort, sslPort, symptom), innerException)
        {
            Port = port;
            TlsAttempted = tlsAttempted;
        }

        // REST's: its symptom is an HTTP answer, and the API's advice about ports and services does not apply.
        internal TikConnectionProtocolMismatchException(int port, bool tlsAttempted, string message)
            : base(message + " See https://github.com/danikf/tik4net/wiki/Exception-handling.", null)
        {
            Port = port;
            TlsAttempted = tlsAttempted;
        }

        private static string BuildMessage(int port, bool tlsAttempted, int plainPort, int sslPort,
            string symptom)
        {
            // The likeliest single cause, named outright, because the port usually settles it.
            string likely;
            if (tlsAttempted && port == plainPort)
                likely = " Port " + plainPort.ToString(CultureInfo.InvariantCulture)
                       + " is the PLAIN API port — use TikConnectionType.Api for it, or connect to "
                       + sslPort.ToString(CultureInfo.InvariantCulture) + " for API-SSL.";
            else if (!tlsAttempted && port == sslPort)
                likely = " Port " + sslPort.ToString(CultureInfo.InvariantCulture)
                       + " is the API-SSL port — use TikConnectionType.ApiSsl for it, or connect to "
                       + plainPort.ToString(CultureInfo.InvariantCulture) + " for the plain API.";
            else if (tlsAttempted)
                likely = " Check that /ip/service has 'api-ssl' enabled on this port AND a certificate"
                       + " assigned to it — without a certificate RouterOS accepts the connection and then"
                       + " drops it exactly like this.";
            else
                likely = " Check that /ip/service has 'api' enabled on this port, and that whatever answers"
                       + " there is RouterOS rather than another service.";

            // The address list applies to both directions — a client outside it is dropped exactly like a
            // wrong port. The user's group policy only matters once a login is actually attempted.
            string alsoCheck = " Also check the address list on /ip/service"
                             + (tlsAttempted ? "." : ", and that the user's group has the 'api' policy.");

            return symptom + likely + alsoCheck
                 + " See https://github.com/danikf/tik4net/wiki/Exception-handling.";
        }
    }

    /// <summary>
    /// Thrown when API-SSL is not properly implemented on mikrotik.
    /// See https://github.com/danikf/tik4net/wiki/SSL-connection for details.
    /// </summary>
    public class TikConnectionSSLErrorException : TikConnectionException
    {
        /// <summary>
        /// Creates the exception wrapping the TLS failure; its message is appended.
        /// </summary>
        public TikConnectionSSLErrorException(Exception innerException)
            : base("API-SSL error (see https://github.com/danikf/tik4net/wiki/SSL-connection). " + innerException.Message, innerException)
        {
        }
    }

    /// <summary>
    /// Thrown by <c>Open</c> when the router's identity does not match the pinned fingerprint: its SSH host key against
    /// <see cref="TikConnectionSetup.SshHostKeyFingerprint"/>, or its TLS certificate (API-SSL, REST-SSL) against
    /// <see cref="TikConnectionSetup.CertificateFingerprint"/>. Nothing was sent after the handshake, the password
    /// included.
    /// </summary>
    /// <remarks>
    /// Either the router's key or certificate was replaced (a reinstall, a new certificate, <c>/ip ssh
    /// regenerate-host-key</c>), or something between this client and the router is answering in its place. The
    /// exception cannot tell the two apart; compare <see cref="ActualFingerprint"/> with what the router itself shows
    /// (<c>/ip ssh print</c>, <c>/certificate print</c>) over a path you trust. Both fingerprints are public values, so
    /// the message carries them.
    /// </remarks>
    public class TikConnectionHostKeyMismatchException : TikConnectionException
    {
        /// <summary>The transport whose handshake was refused: <c>"SSH"</c>, <c>"API-SSL"</c> or <c>"REST-SSL"</c>.</summary>
        public string Transport { get; }

        /// <summary>The pinned fingerprint, in its canonical form (<c>SHA256:…</c> for SSH, lowercase hex for TLS).</summary>
        public string ExpectedFingerprint { get; }

        /// <summary>The fingerprint the peer presented, in the same form as <see cref="ExpectedFingerprint"/>.</summary>
        public string ActualFingerprint { get; }

        /// <summary>Creates the exception for a refused handshake.</summary>
        /// <param name="transport">The transport whose handshake was refused.</param>
        /// <param name="expectedFingerprint">The pinned fingerprint.</param>
        /// <param name="actualFingerprint">The fingerprint the peer presented.</param>
        /// <param name="innerException">The handshake failure the refusal caused, or <c>null</c>.</param>
        public TikConnectionHostKeyMismatchException(string transport, string expectedFingerprint, string actualFingerprint,
            Exception? innerException = null)
            : base(transport + ": the router's " + (transport == "SSH" ? "host key" : "certificate") + " fingerprint is "
                   + actualFingerprint + ", not the pinned " + expectedFingerprint
                   + ". Either the router's " + (transport == "SSH" ? "host key" : "certificate")
                   + " changed, or something else is answering in its place; nothing was sent.", innerException)
        {
            Transport = transport;
            ExpectedFingerprint = expectedFingerprint;
            ActualFingerprint = actualFingerprint;
        }
    }

    /// <summary>
    /// Thrown when no response is received from the router within the configured
    /// <see cref="ITikConnection.ReceiveTimeout"/>. Distinct from a bare socket <see cref="System.IO.IOException"/>
    /// so callers can tell a stuck/unreachable peer apart from other I/O failures (e.g. connection reset).
    /// </summary>
    /// <remarks>
    /// On the binary API the <see cref="Exception.Message"/> also reports what the socket had been doing:
    /// how many bytes and complete sentences the connection has received, and how long ago each of those
    /// last happened. Read the two ages together — they name three different faults. Both as old as the
    /// timeout: nothing arrived at all — which is not the same as the router having sent nothing, and the
    /// router's own <c>/ip/firewall/connection</c> row settles which, by counting the bytes it believes it
    /// sent. Last byte recent, last sentence old: a reply is still being
    /// delivered and the deadline is too short rather than the connection broken. Both recent: the
    /// connection is busy and this command's <c>.tag</c> is the one not being served.
    /// <para>
    /// It also reports how many bytes are waiting <b>unread in the socket buffer</b>. The three counts above
    /// are the client's own; this one is the operating system's, and it is the only one that can say the
    /// router did answer and the client failed to collect it.
    /// </para>
    /// <para>
    /// On a terminal transport (Telnet, SSH, MAC-Telnet, WinBox CLI) the rest of the answer is still on its way when
    /// this is thrown, so the connection first brings itself back in step: Ctrl-C stops the command, and a marker the
    /// router prints proves the next read starts at its own prompt. The connection stays open and the next command
    /// reads its own answer; only when the marker never comes back is it closed. The timed-out command itself may
    /// have run in part.
    /// </para>
    /// <para>
    /// A terminal transport also throws it when the answer stops because the connection closed under it — the router
    /// ended the session, or a frame broke off part-way. The message then says so and how long the read ran, rather
    /// than that the deadline passed, and the connection is closed: there is nothing left to bring back in step.
    /// When the connection had closed before the command could be written, the message says the command did not run,
    /// and <see cref="Exception.InnerException"/>, when there is one, is the carrier's own refusal.
    /// </para>
    /// </remarks>
    public class TikConnectionReceiveTimeoutException : TikConnectionException
    {
        /// <summary>The configured receive timeout that elapsed.</summary>
        public TimeSpan Timeout { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionReceiveTimeoutException"/> class.
        /// </summary>
        /// <param name="timeout">The configured receive timeout that elapsed.</param>
        /// <param name="innerException">The underlying socket timeout exception.</param>
        public TikConnectionReceiveTimeoutException(TimeSpan timeout, Exception innerException)
            : base($"No response received from the router within {(long)timeout.TotalMilliseconds} ms.", innerException)
        {
            Timeout = timeout;
        }

        /// <summary>
        /// Initializes a new instance with an explicit <paramref name="message"/>, for the case where a
        /// <b>partial</b> response arrived — the terminal transports can receive plenty of bytes and still
        /// never reach the end of the answer, which the default "no response received" wording would
        /// misdescribe. See <see cref="PartialResponse"/>.
        /// </summary>
        /// <param name="timeout">The configured receive timeout that elapsed.</param>
        /// <param name="message">Diagnostic message describing what was and was not received.</param>
        /// <param name="partialResponse">The incomplete text received before the timeout, if any.</param>
        /// <param name="innerException">The underlying exception, if any.</param>
        public TikConnectionReceiveTimeoutException(TimeSpan timeout, string message,
                                                    string? partialResponse = null, Exception? innerException = null)
            : base(message, innerException)
        {
            Timeout = timeout;
            PartialResponse = partialResponse;
        }

        /// <summary>
        /// The incomplete response received before the timeout, or <c>null</c> when nothing arrived (or the
        /// transport does not capture it). Exposed here rather than <i>returned as a successful result</i>: a
        /// truncated read is indistinguishable from a short one, so handing this text back would let a
        /// half-read table silently become "the table". Kept on the exception so a caller that wants the
        /// partial data can still reach it — deliberately, rather than by suppressing the error.
        /// </summary>
        public string? PartialResponse { get; }
    }

    /// <summary>
    /// Thrown when the router's session is no longer usable while the connection object is still open,
    /// so a command was never executed.
    /// </summary>
    /// <remarks>
    /// <para>The case this exists for is an idle MAC-layer session: RouterOS logs an idle terminal session
    /// out after roughly 30 seconds and says so in its own log (<c>user … logged out via mac-telnet</c>). It
    /// does not close the UDP socket and it sends no error, so from the client side the session simply
    /// stops answering — and without this type that surfaces as a full <see cref="ITikConnection.ReceiveTimeout"/>
    /// worth of waiting followed by "nothing was received", which names the symptom and not the cause.
    /// The same happens to a WinBox-MAC session carrying structured M2 rather than a terminal.</para>
    /// <para>It is only thrown when the router <b>never acknowledged the command's bytes</b>, which is what
    /// makes it safe to say the command did not run: the MAC layer acknowledges what it carries, so an
    /// unacknowledged command cannot have reached the router. The transport re-opens the session and retries
    /// once by itself; this exception means that retry also failed, or that the command was not one that may
    /// be retried — WinBox native over MAC re-runs a READ, never an <c>add</c>/<c>set</c>, and
    /// nothing is re-run while Safe Mode is held (dropping the session is what rolls Safe Mode back).</para>
    /// <para>The binary API raises it for a different reason, and does not reconnect for you: a session that
    /// has answered <b>nothing at all</b> to two commands in a row is treated as no longer answering, and the
    /// third command is refused instead of sent. The socket is still open and RouterOS still executes what it
    /// receives — it is the replies that stop — so sending would risk a write that ran and could not be
    /// confirmed, and would cost another full <see cref="ITikConnection.ReceiveTimeout"/> to learn nothing.
    /// Refusing is why "did not run" is a statement of fact here too: this command was never written. The
    /// message carries the reader's byte and sentence counters, so it says whether the router went quiet or
    /// the client stopped collecting. Recover by opening a new connection — a fresh session to the same
    /// router is unaffected — and note that this is not the same as a partial read, which is
    /// <see cref="TikConnectionReceiveTimeoutException"/>.</para>
    /// </remarks>
    public class TikConnectionSessionClosedException : TikConnectionException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionSessionClosedException"/> class.
        /// </summary>
        /// <param name="message">Diagnostic message naming the transport and what the router did.</param>
        /// <param name="innerException">The underlying failure, if any.</param>
        public TikConnectionSessionClosedException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }

        /// <summary>
        /// The terminal transports' report of a command the router never acknowledged, so it did not run:
        /// <c>"&lt;transport&gt;: the router stopped acknowledging this session — it did not take the bytes of '…', so the
        /// command did not run. &lt;why&gt;"</c>.
        /// </summary>
        /// <param name="transport">The transport's name, e.g. <c>"MAC-Telnet"</c>.</param>
        /// <param name="sentCommand">The command, or <c>null</c> for the last request.</param>
        /// <param name="why">What the transport knows about how such a session goes silent.</param>
        internal static TikConnectionSessionClosedException NotAcknowledged(string transport, string? sentCommand, string why)
            => new TikConnectionSessionClosedException(
                transport + ": the router stopped acknowledging this session — it did not take the bytes of "
                // netstandard2.0's string.IsNullOrEmpty isn't annotated NotNullWhen, so the compiler can't narrow.
                + (string.IsNullOrEmpty(sentCommand) ? "the last request" : "'" + sentCommand!.Trim() + "'")
                + ", so the command did not run. " + why);
    }

    /// <summary>
    /// Thrown when a response arrived whole and well-formed but is not, or cannot be trusted to be, the
    /// complete answer. Retry the command.
    /// </summary>
    /// <remarks>
    /// <para>Two situations raise it.</para>
    /// <para><b>A CLI read whose rows disagree with the router's own count of them.</b> Every print over a
    /// CLI transport ends with the router's count of the records in its answer — a window of a paged read
    /// (<see cref="ITikCliPagedReadConnection"/>) with the ids it held, any other read with its record count
    /// — and the records read back must match it. When they do not, or the count never arrived, rows were
    /// lost on the way (or one was split), and the read is refused — a window that came back short only after it was
    /// taken again with fewer rows, down to one. This check is exact.
    /// <see cref="LostDatagrams"/> is <c>0</c> here; the message names the read and both counts, and
    /// <see cref="PartialResponse"/> holds the answer that was refused.</para>
    /// <para><b>A MAC-layer response, other than a read, delivered across datagram loss.</b> The MAC-layer
    /// carrier is UDP with a cumulative byte counter. When a
    /// datagram is lost the client holds its acknowledgement at the last contiguous byte so the router
    /// resends — and measured on 7.24, RouterOS answers a retransmission episode by <b>discarding a run of
    /// its own terminal output and carrying on with an unbroken counter</b>. The response then ends
    /// normally, at a real shell prompt, with rows missing from the middle and nothing in the stream to say
    /// so: one measured read of a 1672-row table returned 413 rows, contiguous by counter, spliced
    /// mid-record where the skip happened.</para>
    /// <para>A read is protected from that by the count above. For any other command there is no count to
    /// check, so the loss cannot be detected from the response — only the packet loss that causes it can,
    /// and that is what this exception then reports. It does not mean the answer <i>is</i> short; it means
    /// nothing here can promise it is not. Only an answer of at least 32 KiB is refused this way: RouterOS
    /// drops output only past about 70 KB of an answer, so a shorter one that ends at a prompt is whole.</para>
    /// <para>Either way, retry the command: the loss is transient, and an answer that arrives without it is
    /// exact. For a table too large to read comfortably, prefer a transport that is not on the MAC
    /// layer.</para>
    /// </remarks>
    public class TikConnectionResponseIncompleteException : TikConnectionException
    {
        /// <summary>
        /// How many datagrams were dropped for missing predecessors while this response arrived; <c>0</c> when
        /// the refusal came from a read's row count rather than from packet loss.
        /// </summary>
        public int LostDatagrams { get; }

        /// <summary>The response text that did arrive — exposed for diagnosis, never as a result.</summary>
        public string? PartialResponse { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionResponseIncompleteException"/> class.
        /// </summary>
        /// <param name="message">Diagnostic message naming the transport, the command and the loss.</param>
        /// <param name="lostDatagrams">How many datagrams were dropped while the response arrived.</param>
        /// <param name="partialResponse">The text that did arrive, if the transport captured it.</param>
        /// <param name="innerException">The underlying failure, if any.</param>
        public TikConnectionResponseIncompleteException(string message, int lostDatagrams,
                                                        string? partialResponse = null,
                                                        Exception? innerException = null)
            : base(message, innerException)
        {
            LostDatagrams = lostDatagrams;
            PartialResponse = partialResponse;
        }
    }

    /// <summary>
    /// Thrown when a feature is invoked on a transport that does not report the required
    /// <see cref="TikConnectionCapability"/>. Check <see cref="ITikConnection"/> support up front with
    /// <see cref="TikConnectionCapabilityExtensions.Supports"/> to avoid it. See the
    /// <see href="https://github.com/danikf/tik4net/wiki/Connection-types-and-capabilities">capability matrix</see>
    /// for which transport supports what.
    /// </summary>
    public class TikConnectionCapabilityNotSupportedException : TikConnectionException
    {
        /// <summary>The capability the active transport does not support.</summary>
        public TikConnectionCapability Capability { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikConnectionCapabilityNotSupportedException"/> class.
        /// </summary>
        /// <param name="capability">The capability the transport does not support.</param>
        /// <param name="message">The message.</param>
        public TikConnectionCapabilityNotSupportedException(TikConnectionCapability capability, string message)
            : base(message)
        {
            Capability = capability;
        }
    }

    /// <summary>
    /// Thrown when the router answers with a sentence type this version of the library does not know —
    /// something other than <c>!re</c>, <c>!done</c>, <c>!trap</c>, <c>!fatal</c> or <c>!empty</c>.
    /// </summary>
    /// <remarks>
    /// This is a <b>forward-compatibility</b> signal, not a bug in the caller's code: RouterOS has added a
    /// sentence type before (<c>!empty</c> arrived in 7.18) and can do so again, and a client that predates
    /// the addition has no way to know what the new one means.
    /// <para>
    /// It is a <see cref="TikConnectionException"/> so that it is caught by code already handling connection
    /// failures. It replaces a bare <see cref="NotImplementedException"/>, which said nothing about which
    /// sentence had arrived and read as "the library author forgot to finish this" rather than "your router
    /// is newer than your client" — and, being outside the tik4net hierarchy, escaped every
    /// <c>catch (TikConnectionException)</c> a caller had written.
    /// </para>
    /// </remarks>
    public class TikUnknownSentenceTypeException : TikConnectionException
    {
        /// <summary>The sentence name the router sent, e.g. <c>!something-new</c>.</summary>
        public string SentenceName { get; }

        /// <summary>
        /// The words that followed it, so the unknown sentence can be reported without reproducing it.
        /// Empty when the sentence carried none.
        /// </summary>
        public IReadOnlyList<string> Words { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikUnknownSentenceTypeException"/> class.
        /// </summary>
        /// <param name="sentenceName">The unrecognised sentence name.</param>
        /// <param name="words">The words the sentence carried.</param>
        public TikUnknownSentenceTypeException(string sentenceName, IReadOnlyList<string>? words = null)
            : base("Router sent sentence type '" + sentenceName + "', which this version of tik4net does not "
                   + "know. This usually means the router is running a newer RouterOS than the library was "
                   + "written against. Words: "
                   + (words == null || words.Count == 0 ? "(none)" : string.Join(" ", words)))
        {
            SentenceName = sentenceName;
            Words = words ?? Array.Empty<string>();
        }
    }
}
