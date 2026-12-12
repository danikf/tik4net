using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace tik4net
{
    /// <summary>
    /// Provides ADO.NET like api to mikrotik router. Should be used inside of opened <seealso cref="ITikConnection"/>.
    /// </summary>
    /// <remarks>
    /// The members come in five groups: the command's state, its parameters, the one-shot executes
    /// (<see cref="ExecuteNonQuery"/>, <c>ExecuteScalar*</c>, <c>ExecuteSingleRow*</c>, <see cref="ExecuteList"/>), the
    /// bounded reads (<see cref="ExecuteListWithDuration"/>, <c>ExecuteListUntilDone</c>), and the monitor
    /// (<see cref="ExecuteWithCallbackAsync"/>, whose task ends with the run and whose token stops it). The overloads of a
    /// group answer the same way on every transport. The Task-based twins are the <c>Execute*Async</c> extension methods
    /// (<see cref="TikCommandAsyncExtensions"/>).
    /// </remarks>
    /// <seealso cref="ITikConnection"/>
    /// <seealso cref="ITikConnection.CreateCommand()"/>
    /// <seealso cref="TikCommandTrapException"/>
    /// <seealso cref="TikCommandFatalException"/>
    /// <seealso cref="TikCommandAbortException"/>
    public interface ITikCommand
    {
        /// <summary>
        /// The connection that created the command, and the only one it runs on. It is fixed when the command is created.
        /// </summary>
        ITikConnection Connection { get; }

        /// <summary>
        /// Command sent to the router, in MikroTik API format — usually just the path and verb
        /// (<c>/ip/address/print</c>), with the words supplied through <see cref="Parameters"/>.
        /// </summary>
        /// <remarks>
        /// It may also carry the <b>whole sentence, one word per line</b>:
        /// <c>"/ip/address/print\n?address=10.0.0.1/24"</c>. Those rows are parsed into
        /// <see cref="Parameters"/> and appended to any added directly, and blank lines are ignored.
        /// <para>
        /// Off the binary API a row that is neither a parameter (<c>=name=value</c>, <c>?name=value</c>,
        /// <c>?name</c>) nor an API sentence marker (<c>.tag</c>, <c>.proplist</c>, which those transports
        /// cannot express and skip) raises an <see cref="System.ArgumentException"/> naming it. The binary
        /// API instead puts the row on the wire and lets the router judge it, which comes back as a trap.
        /// Either way a malformed row is reported, never dropped.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">Set while the command runs (<see cref="IsRunning"/>).</exception>
        string CommandText { get; set; }

        /// <summary>
        /// True when command is already running: from the start of an execute until it returns, and for
        /// <see cref="ExecuteWithCallbackAsync"/> until the run ends, however it ends (done, error, cancel, connection
        /// lost). A second execute while the command runs throws <see cref="InvalidOperationException"/> on every
        /// transport, and so does a change of <see cref="CommandText"/>.
        /// </summary>
        /// <seealso cref="ExecuteWithCallbackAsync"/>
        bool IsRunning { get; }

        /// <summary>
        /// Parameters of command (without '=') or filter of query (without '?').
        /// </summary>
        IList<ITikCommandParameter> Parameters { get; }

        /// <summary>
        /// Default value, how will be command parameters formatted in mikrotik request. Could be overridden per parameter.
        /// </summary>
        TikCommandParameterFormat DefaultParameterFormat { get; set; }

        /// <summary>
        /// Runs <see cref="CommandText"/> on the router and discards any rows it returns, as ADO.NET's
        /// <c>DbCommand.ExecuteNonQuery</c> does; it throws only when the command failed.
        /// </summary>
        /// <remarks>
        /// A command that prints (a <c>print</c>, a script's output, the progress rows of
        /// <c>/system/package/update/download</c>) succeeds on every transport, and its output is dropped. A router error
        /// is still the matching <see cref="TikCommandTrapException"/> subclass, even after rows. <c>/system/reboot</c>
        /// succeeds: the router answers it before it closes the session.
        /// <para>
        /// A connection that ends under the command for any other reason does not: the write may never have reached
        /// the router. A <see cref="ITikConnection.Close"/> on another thread throws
        /// <see cref="TikConnectionNotOpenException"/>, and a lost connection <see cref="TikCommandFatalException"/>
        /// with the cause as its <see cref="Exception.InnerException"/>. Either way, treat the write as unknown rather
        /// than failed.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">The connection was lost before the router answered.</exception>
        /// <exception cref="TikConnectionNotOpenException">The connection was closed on another thread while the command was in flight.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">The answer did not end the way the protocol ends a command (no !done).</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikNoSuchItemException">Invalid item (bad id/name etc.). Mikrotik API message: 'no such item'.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException">Duplicate item (a duplicate id, name, …). Mikrotik API message: 'already have such item'.</exception>
        void ExecuteNonQuery();

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and ensures that operation returns one value (=ret parameter) or single value in single !re row, which is returned as result.
        /// An unformatted parameter of a <c>print</c> is a filter, as through <see cref="ExecuteList"/>, unless the parameters name one of print's own arguments (<c>count-only</c>, <c>detail</c>, …).
        /// </summary>
        /// <remarks>
        /// On a one-row answer with no <c>=ret=</c> the value is the row's one field other than <c>.id</c> and <c>.tag</c>;
        /// a row with no such field answers its <c>.id</c>. A row with more than one throws
        /// <see cref="TikCommandUnexpectedResponseException"/> on every transport: the order of a row's fields is the
        /// transport's, so name the field with <see cref="ExecuteScalar(string)"/>.
        /// </remarks>
        /// <returns>Value returned by router.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.), or a row with more than one value field.</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikNoSuchItemException">Invalid item (bad id/name etc.). Mikrotik API message: 'no such item'.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException">Duplicate item (a duplicate id, name, …). Mikrotik API message: 'already have such item'.</exception>
        /// <exception cref="TikCommandEmptyResponseException">Command succeeded but returned no value at all (bare !done without =ret=, or empty CLI output) - use <see cref="ExecuteNonQuery"/> for commands that print nothing.</exception>
        string ExecuteScalar();

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and ensures that operation returns single value (<paramref name="target"/> field) in single !re row, which is returned as result.
        /// Useful to return one value from one selected row (for example .id of searched record).
        /// </summary>
        /// <param name="target">Name of returned field.</param>
        /// <returns>Value returned by router.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikNoSuchItemException">Invalid item (bad id/name etc.). Mikrotik API message: 'no such item'.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException">Duplicate item (a duplicate id, name, …). Mikrotik API message: 'already have such item'.</exception>
        /// <exception cref="TikCommandEmptyResponseException">Command succeeded but returned no value at all (bare !done without =ret=, or empty CLI output) - use <see cref="ExecuteNonQuery"/> for commands that print nothing.</exception>
        /// <exception cref="TikSentenceException">The row the router returned has no <paramref name="target"/> field (for example a field name the menu does not have), on every transport.</exception>
        string ExecuteScalar(string target);

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and returns one value (=ret parameter) or single value in single !re row, which is returned as result. If value is not found, than returns <c>null</c>.
        /// </summary>
        /// <remarks>
        /// On a one-row answer with no <c>=ret=</c> the value is the row's one field other than <c>.id</c> and <c>.tag</c>;
        /// a row with no such field answers its <c>.id</c>. A row with more than one still throws
        /// <see cref="TikCommandUnexpectedResponseException"/> on every transport: the order of a row's fields is the
        /// transport's, so name the field with <see cref="ExecuteScalar(string)"/>.
        /// </remarks>
        /// <returns>Value returned by router or <c>null</c>.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException">Duplicate item (a duplicate id, name, …). Mikrotik API message: 'already have such item'.</exception>
        string? ExecuteScalarOrDefault();

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and returns one value (=ret parameter) or single value in single !re row, which is returned as result. If value is not found, than returns <paramref name="defaultValue"/>.
        /// </summary>
        /// <remarks>
        /// On a one-row answer with no <c>=ret=</c> the value is the row's one field other than <c>.id</c> and <c>.tag</c>;
        /// a row with no such field answers its <c>.id</c>. A row with more than one still throws
        /// <see cref="TikCommandUnexpectedResponseException"/> on every transport: the order of a row's fields is the
        /// transport's, so name the field with <see cref="ExecuteScalar(string)"/>.
        /// </remarks>
        /// <returns>Value returned by router or <paramref name="defaultValue"/>.</returns>
        /// <inheritdoc cref="ExecuteScalarOrDefault()" path="/exception"/>
        string? ExecuteScalarOrDefault(string? defaultValue);

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and returns one value (=ret parameter) or single value in single !re row, which is returned as result. If value is not found, than returns <paramref name="defaultValue"/>.
        /// Useful to return one value from one selected row (for example .id of searched record).
        /// </summary>
        /// <remarks>
        /// To name a field without a default, pass <c>null</c>: <c>ExecuteScalarOrDefault(null, target)</c>. A
        /// <c>null</c> <paramref name="target"/> reads the row's one value field, as <see cref="ExecuteScalarOrDefault(string)"/>
        /// does; the async <c>ExecuteScalarOrDefaultAsync(defaultValue, target)</c> takes the same two arguments.
        /// </remarks>
        /// <param name="defaultValue">Value returned when matching record was not found, or when the row the router returned has no <paramref name="target"/> field; <c>null</c> for none.</param>
        /// <param name="target">Name of returned field, or <c>null</c> for the row's one value field (see <see cref="ExecuteScalar()"/>).</param>
        /// <returns>Value returned by router or <paramref name="defaultValue"/>.</returns>
        /// <inheritdoc cref="ExecuteScalarOrDefault()" path="/exception"/>
        string? ExecuteScalarOrDefault(string? defaultValue, string? target);

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and ensures that operation returns exactly one row (1x !re and 1x !done) as result.
        /// </summary>
        /// <remarks>
        /// The row is the one <see cref="ExecuteList"/> answers: a <c>get</c>'s unformatted parameters are sent as values and
        /// its <c>=ret=</c> is read into the row, on every transport.
        /// </remarks>
        /// <returns>Content of !re sentence.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikNoSuchItemException">Invalid item (bad id/name etc.). Mikrotik API message: 'no such item'.</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        ITikReSentence ExecuteSingleRow();

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and ensures that operation returns exactly one row (1x !re and 1x !done) as result. If not, <c>null</c> is returned.
        /// A router error (<c>!trap</c>) still throws.
        /// </summary>
        /// <returns>Content of !re sentence or null.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        ITikReSentence? ExecuteSingleRowOrDefault();

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and returns all result sentences (all !re sentences) as result.
        /// </summary>
        /// <param name="proplistFields">The fields to return, sent as one <c>.proplist</c> parameter; every transport
        /// returns only these. None (<c>ExecuteList()</c>) returns every field the router prints.</param>
        /// <returns>List of !re sentences</returns>
        /// <remarks>
        /// The rows are read in full before the method returns, so enumerating or indexing the list sends nothing.
        /// <para>A <c>get</c> answers with one row of one field, named after its <c>value-name</c>, or <c>ret</c> — the
        /// whole row as one <c>as-value</c> string — without one; a row that is not there, or a field it leaves unset,
        /// is no rows. The same on every transport: the binary API, which puts the value in the <c>!done</c>'s
        /// <c>=ret=</c>, is read into that row. An unformatted parameter of a <c>get</c> is sent as a value
        /// (<c>=value-name=name</c>), of any other read as a filter.</para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="proplistFields"/> is null.</exception>
        /// <exception cref="ArgumentException">The command already has its own <c>.proplist</c> parameter: name the fields there or here, not both. Thrown before anything is sent.</exception>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        IList<ITikReSentence> ExecuteList(params string[] proplistFields);

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and returns all result sentences (all !re sentences) which are returned during <paramref name="duration"/>.
        /// After this period, the command is cancelled on the router and the read waits until it has stopped.
        /// Throws <see cref="TikCommandAbortException"/> if command is aborted before <paramref name="duration"/>.
        /// Returns data if command ends before <paramref name="duration"/> (!done received).
        /// </summary>
        /// <param name="duration">How long will method wait for results. A negative value is zero.</param>
        /// <returns>List of !re sentences read.</returns>
        /// <remarks>If no error occurs, calling this method blocks calling thread for <paramref name="duration"/>.
        /// A command that ends earlier (<c>!done</c>, <c>!trap</c> or a lost connection) returns as soon as it ends.
        /// <para>
        /// A router error or a lost connection ends the read with <see cref="TikCommandAbortException"/>, whose message is
        /// the router's trap message or the connection's reason, whose <see cref="Exception.InnerException"/> is the
        /// cause: the classified trap (<see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/>, … or
        /// <see cref="TikCommandTrapException"/>), or a <see cref="TikCommandFatalException"/>, and whose
        /// <see cref="TikCommandAbortException.ReceivedRows"/> are the rows read before it. Catch it to keep a partial
        /// result.
        /// </para></remarks>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandAbortException">The router answered with an error, or the connection was lost, before the
        /// duration ran out; the cause is the <see cref="Exception.InnerException"/>, the rows read before it are
        /// <see cref="TikCommandAbortException.ReceivedRows"/>.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport does not declare <see cref="TikConnectionCapability.Streaming"/>.</exception>
        IList<ITikReSentence> ExecuteListWithDuration(TimeSpan duration);

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and returns all result sentences collected until the router sends <c>!done</c>,
        /// however long that takes.
        /// Unlike <see cref="ExecuteListWithDuration(TimeSpan)"/>, this method does NOT send <c>/cancel</c> — it is intended for commands that terminate themselves
        /// (e.g. <c>/tool/traceroute count=N</c>, <c>/tool/ping count=N</c>).
        /// </summary>
        /// <remarks>
        /// <see cref="ExecuteListUntilDone(TimeSpan)"/> with <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>. Off the
        /// binary API the read is the transport's print of the command, which ends when the command does.
        /// </remarks>
        /// <returns>List of all <c>!re</c> sentences received before <c>!done</c>.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running.</exception>
        /// <exception cref="TikCommandTrapException">The router answered with an error (<c>!trap</c>), classified as on every
        /// other read: <see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/> or
        /// <see cref="TikAlreadyHaveSuchItemException"/> where the message says so, else the base type.</exception>
        /// <exception cref="TikCommandFatalException">The connection was lost (or the router ended the session) before the
        /// command finished.</exception>
        IList<ITikReSentence> ExecuteListUntilDone();

        /// <summary>
        /// Executes given <see cref="CommandText"/> on router and returns all result sentences collected until the router sends <c>!done</c>,
        /// or throws when <paramref name="timeout"/> elapses first.
        /// Unlike <see cref="ExecuteListWithDuration(TimeSpan)"/>, this method does NOT send <c>/cancel</c> — it is intended for commands that terminate themselves
        /// (e.g. <c>/tool/traceroute count=N</c>, <c>/tool/ping count=N</c>).
        /// </summary>
        /// <remarks>
        /// Off the binary API the read is the transport's print of the command, which ends when the command does, and
        /// the timeout is honoured on every transport that declares <see cref="TikConnectionCapability.AsyncCommands"/>
        /// (every built-in one): the read runs under the deadline, which ends it as the transport cancels a command in
        /// flight. On a CLI connection that is its <see cref="TikCancellationMode"/>: under
        /// <see cref="TikCancellationMode.Cooperative"/> (the default) the router's command is let run out and the
        /// exception comes when it has, leaving the terminal in step; under
        /// <see cref="TikCancellationMode.AbandonAndClose"/> it comes at the deadline and the connection is closed. A
        /// custom transport without <see cref="TikConnectionCapability.AsyncCommands"/> cannot be interrupted, so there
        /// the timeout is not honoured and the call is <see cref="ExecuteList"/>.
        /// <para>Over REST a deadline on a command that never ends (<c>/tool/torch</c>) leaves that user and source address with no
        /// answer from the router for about a minute, new connections included: it is the router's session, not the client's.
        /// Give such a command a <c>duration</c> where the next request cannot wait.</para>
        /// </remarks>
        /// <param name="timeout">
        /// Safety timeout: positive, or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> to wait as
        /// <see cref="ExecuteListUntilDone()"/> does. If the command has not ended within this period it is cancelled and
        /// <see cref="TikCommandAbortException"/> is thrown.
        /// </param>
        /// <returns>List of all <c>!re</c> sentences received before <c>!done</c>.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero, or negative and not infinite.
        /// Thrown before anything is sent.</exception>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running.</exception>
        /// <exception cref="TikCommandTrapException">The router answered with an error (<c>!trap</c>), classified as on every
        /// other read: <see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/> or
        /// <see cref="TikAlreadyHaveSuchItemException"/> where the message says so, else the base type.</exception>
        /// <exception cref="TikCommandAbortException">Command did not finish within <paramref name="timeout"/>; on the binary
        /// API its <see cref="TikCommandAbortException.ReceivedRows"/> are the rows read until then.</exception>
        /// <exception cref="TikCommandFatalException">The connection was lost (or the router ended the session) before the
        /// command finished.</exception>
        IList<ITikReSentence> ExecuteListUntilDone(TimeSpan timeout);

        /// <summary>
        /// Runs <see cref="CommandText"/> on the router as a monitor: each row the command returns is passed to
        /// <paramref name="onRow"/> as it arrives, and the returned task ends when the run does.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The run goes on until the command ends by itself, until <paramref name="cancellationToken"/> is cancelled, or
        /// until the connection ends, however long it stays quiet: <see cref="ITikConnection.ReceiveTimeout"/> does not
        /// apply to it, on any transport. A <c>/listen</c> on a table nobody changes keeps listening. On the binary API,
        /// TCP keepalive finds a router that went away without closing the socket, about two minutes after its last byte.
        /// </para>
        /// <para>
        /// <b>Stopping.</b> Cancel the token, from any thread, <paramref name="onRow"/> included: the router is asked to
        /// stop the command (the binary API sends <c>/cancel</c>, WinBox native the window's cancel command, a polled
        /// monitor stops before its next poll, a monitor the CLI transports stream — <c>ping</c>, <c>traceroute</c> — is
        /// interrupted with Ctrl-C), no further row reaches <paramref name="onRow"/>, and the task ends once the command
        /// has stopped. The token is the caller's own, created before the call, so a callback that stops its own run
        /// ("stop after the first N rows") needs nothing the call returns:
        /// <code>
        /// using var cts = new CancellationTokenSource();
        /// int n = 0;
        /// await command.ExecuteWithCallbackAsync(row => { if (++n == 3) cts.Cancel(); }, cts.Token);
        /// </code>
        /// A token cancelled already sends nothing.
        /// </para>
        /// <para>
        /// <b>How the task ends</b>, the same on every transport: it completes when the command ended by itself, or when
        /// the caller closed the connection; it is cancelled (<see cref="OperationCanceledException"/>) when the token
        /// stopped it; it faults with the router's error, classified as every read throws it
        /// (<see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/>, … or
        /// <see cref="TikCommandTrapException"/>), with <see cref="TikCommandFatalException"/> for a lost connection, and
        /// with the exception itself when <paramref name="onRow"/> threw. A callback that throws stops the run as a cancel
        /// does, so the connection stays usable. A cancel the router never answers faults the task with that failure
        /// (<see cref="TikConnectionReceiveTimeoutException"/>). When the task ends the command no longer runs, so it may
        /// be run again at once.
        /// </para>
        /// <para>
        /// <paramref name="onRow"/> runs on the transport's thread, not the caller's. The code after the <c>await</c>
        /// resumes on the caller's context as any <c>await</c> does; on <c>net10.0</c>, <c>ExecuteMonitorAsync</c>
        /// (<c>TikCommandStreamingExtensions</c>) hands the rows to an <c>await foreach</c>, whose body runs there too. To
        /// wait synchronously, <c>GetAwaiter().GetResult()</c> or <c>Wait(timeout)</c> the task. The O/R mapper's typed
        /// form is <c>LoadWithCallbackAsync</c> / <c>LoadListenWithCallbackAsync</c>.
        /// </para>
        /// </remarks>
        /// <param name="onRow">Called for each row, on the transport's thread.</param>
        /// <param name="cancellationToken">Stops the run.</param>
        /// <returns>A task that ends when the run has ended.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="onRow"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Command text not set, or the command is already running. Thrown by
        /// the call, before anything is sent.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport does not declare
        /// <see cref="TikConnectionCapability.Listen"/>. Thrown by the call.</exception>
        Task ExecuteWithCallbackAsync(Action<ITikReSentence> onRow, CancellationToken cancellationToken = default);

        /// <summary>
        /// Adds new instance of parameter to <see cref="Parameters"/> list. Type of parameter is resolved from parameter name or from command type.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Parameter value</param>
        /// <returns>Instance of added parameter.</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is empty; nothing is added.</exception>
        ITikCommandParameter AddParameter(string name, string? value);

        /// <summary>
        /// Adds new instance of parameter to <see cref="Parameters"/> list with specified <paramref name="parameterFormat"/>.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Parameter value</param>
        /// <param name="parameterFormat">How will be parameter formatted in mikrotik command.</param>
        /// <returns>Instance of added parameter.</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is empty; nothing is added.</exception>
        ITikCommandParameter AddParameter(string name, string? value, TikCommandParameterFormat parameterFormat);

        /// <summary>
        /// Adds new instance of parameter to <see cref="Parameters"/> list. Type of parameter is resolved from parameter name or from command type.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Parameter value</param>
        /// <returns>Command - builder pattern.</returns>
        ITikCommand WithParameter(string name, string? value);

        /// <summary>
        /// Adds new instance of parameter to <see cref="Parameters"/> list with specified <paramref name="parameterFormat"/>.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Parameter value</param>
        /// <param name="parameterFormat">How will be parameter formatted in mikrotik command.</param>
        /// <returns>Command - builder pattern.</returns>
        ITikCommand WithParameter(string name, string? value, TikCommandParameterFormat parameterFormat);

        /// <summary>
        /// Adds newly created instances of <see cref="ITikCommand.Parameters"/>.
        /// </summary>
        /// <param name="parameterNamesAndValues">Name and value of parameters for command. (name, value, name2, value2, ..., name9, value9, ...). Type of parameter is resolved from parameter name or from command type.</param>
        /// <returns>List of created parameters.</returns>
        /// <exception cref="ArgumentException">An unpaired last name (an odd number of items), or an empty name; nothing is added.</exception>
        IEnumerable<ITikCommandParameter> AddParameterAndValues(params string[] parameterNamesAndValues);
    }
}
