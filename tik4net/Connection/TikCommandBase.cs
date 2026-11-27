using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Connection
{
    /// <summary>
    /// What every tik4net command shares: the command's state (connection, command text, parameters, default
    /// format), the one-run-at-a-time guard, the parameter builders, <see cref="ToString"/>, and every public member of
    /// <see cref="ITikCommand"/> and <see cref="ITikCommandAsync"/>. How a command is sent and answered is each class's
    /// own: the binary API's command writes API sentences, the command of <see cref="TikCommandConnectionBase"/> hands a
    /// descriptor to its transport's hooks, and <c>tik4net.testing</c>'s <c>TikFakeCommand</c> answers from its script.
    /// </summary>
    /// <remarks>
    /// Public so that the fake command can derive from it; its constructor is <c>private protected</c>, so it cannot be
    /// derived from outside tik4net. Each public member is not virtual and forwards to one <c>private protected</c>
    /// <c>*Internal</c> method, the extension point a command class implements; no public member calls another.
    /// </remarks>
    public abstract class TikCommandBase : ITikCommand, ITikCommandAsync
    {
        private readonly List<ITikCommandParameter> _parameters = new List<ITikCommandParameter>();
        private readonly ITikConnection _connection;
        private string _commandText = "";            // empty until set; EnsureCommandTextSet guards the execute paths
        private int _running;                         // 1 while a run holds the command: set and cleared only by BeginRun / EndRun

        /// <summary>
        /// The one constructor. <paramref name="commandText"/> may be null (a command whose text is set later), and
        /// <paramref name="parameters"/> are added as they are.
        /// </summary>
        private protected TikCommandBase(ITikConnection connection, string? commandText,
            TikCommandParameterFormat defaultParameterFormat, IEnumerable<ITikCommandParameter>? parameters)
        {
            DefaultParameterFormat = defaultParameterFormat;
            _connection = AcceptConnection(connection);   // a type check, touching no state of the derived class
            if (commandText != null)
                CommandText = commandText;
            if (parameters != null)
                _parameters.AddRange(parameters);
        }

        // ── State ─────────────────────────────────────────────────────────────

        /// <inheritdoc/>
        public ITikConnection Connection => _connection;

        /// <inheritdoc/>
        public string CommandText
        {
            get { return _commandText; }
            set
            {
                EnsureNotRunning();
                _commandText = value;
            }
        }

        /// <inheritdoc/>
        public IList<ITikCommandParameter> Parameters => _parameters;

        /// <inheritdoc/>
        public TikCommandParameterFormat DefaultParameterFormat { get; set; }

        /// <inheritdoc/>
        public bool IsRunning => Volatile.Read(ref _running) != 0;

        /// <summary>The connection this class can run on, or the exception for one it cannot.</summary>
        private protected abstract ITikConnection AcceptConnection(ITikConnection value);

        /// <summary>A parameter: one class for every transport, which refuses an empty name.</summary>
        private protected static ITikCommandParameter CreateParameter(string name, string? value,
            TikCommandParameterFormat format)
            => new TikCommandParameter(name, value, format);

        // ── Guards ────────────────────────────────────────────────────────────
        // One run at a time on every transport: a second execute, or a change of what the command is, while it runs is
        // refused with the same message. The check and the set are one atomic step, so two threads racing to execute
        // cannot both pass. Only the outermost method of a delegation begins a run, and the run that began it ends it
        // (for a callback command, the thread that delivers its end).

        private protected void EnsureConnectionSet()
        {
            if (_connection == null)
                throw new InvalidOperationException("Connection is not assigned.");
        }

        private protected void EnsureCommandTextSet()
        {
            if (string.IsNullOrWhiteSpace(_commandText))
                throw new InvalidOperationException("CommandText is not set.");
        }

        private protected void EnsureNotRunning()
        {
            if (IsRunning)
                throw new InvalidOperationException("Command is already running.");
        }

        private protected void BeginRun()
        {
            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
                throw new InvalidOperationException("Command is already running.");
        }

        private protected void EndRun() => Volatile.Write(ref _running, 0);

        // ── Parameters ────────────────────────────────────────────────────────

        // Every public member forwards to one *Internal method; none calls another public member.

        /// <inheritdoc/>
        public ITikCommandParameter AddParameter(string name, string? value)
            => AddParameterInternal(name, value, TikCommandParameterFormat.Default);

        /// <inheritdoc/>
        public ITikCommandParameter AddParameter(string name, string? value, TikCommandParameterFormat parameterFormat)
            => AddParameterInternal(name, value, parameterFormat);

        /// <inheritdoc/>
        public ITikCommand WithParameter(string name, string? value)
        {
            AddParameterInternal(name, value, TikCommandParameterFormat.Default);
            return this;
        }

        /// <inheritdoc/>
        public ITikCommand WithParameter(string name, string? value, TikCommandParameterFormat parameterFormat)
        {
            AddParameterInternal(name, value, parameterFormat);
            return this;
        }

        /// <inheritdoc/>
        public IEnumerable<ITikCommandParameter> AddParameterAndValues(params string[] parameterNamesAndValues)
            => AddParameterAndValuesInternal(parameterNamesAndValues);

        private ITikCommandParameter AddParameterInternal(string name, string? value, TikCommandParameterFormat format)
        {
            var parameter = CreateParameter(name, value, format);
            _parameters.Add(parameter);
            return parameter;
        }

        /// <summary>
        /// Adds <c>name, value, name, value, …</c>, paired as <c>CreateCommandAndParameters</c> pairs them
        /// (<see cref="TikCommandParameter.FromPairs"/>): an unpaired last name or an empty name is refused before
        /// anything is added.
        /// </summary>
        private IEnumerable<ITikCommandParameter> AddParameterAndValuesInternal(string[] parameterNamesAndValues)
        {
            var added = TikCommandParameter.FromPairs(parameterNamesAndValues, nameof(parameterNamesAndValues));
            _parameters.AddRange(added);
            return added;
        }

        /// <summary>
        /// The <c>.proplist</c> parameter <c>ExecuteList(fields)</c> adds: one comma-joined field list, or none for no
        /// fields. A command that already has its own <c>.proplist</c> is refused before anything is sent: the fields
        /// are named in one place.
        /// </summary>
        /// <exception cref="ArgumentException">The command already has a <c>.proplist</c> parameter.</exception>
        private protected ITikCommandParameter? FieldListParameter(string[]? proplistFields)
        {
            if (proplistFields == null || proplistFields.Length == 0)
                return null;
            if (_parameters.Any(p => p.Name == TikSpecialProperties.Proplist))
                throw new ArgumentException("The command already has a .proplist parameter; name the fields either "
                    + "there or in ExecuteList(…), not both.", nameof(proplistFields));
            return CreateParameter(TikSpecialProperties.Proplist, string.Join(",", proplistFields),
                TikCommandParameterFormat.NameValue);
        }

        /// <summary>The command text and its parameters, a login credential shown as <c>***</c>.</summary>
        public override string ToString()
            => CommandText + " PARAMS: " + string.Join("; ", _parameters.Select(p => $"{p.Name}:{TikCommandParameter.Shown(p)}"));

        // ── Execute ───────────────────────────────────────────────────────────
        // The public members are not virtual: each forwards to the *Internal method the two command classes implement.

        /// <inheritdoc/>
        public void ExecuteNonQuery() => ExecuteNonQueryInternal();

        // throwIfMissing: true never lets ExecuteScalarInternal return null: it returns a value or throws.
        /// <inheritdoc/>
        public string ExecuteScalar() => ExecuteScalarInternal(null, throwIfMissing: true, defaultValue: null)!;

        /// <inheritdoc/>
        public string ExecuteScalar(string target) => ExecuteScalarInternal(target, throwIfMissing: true, defaultValue: null)!;

        /// <inheritdoc/>
        public string? ExecuteScalarOrDefault() => ExecuteScalarInternal(null, throwIfMissing: false, defaultValue: null);

        /// <inheritdoc/>
        public string? ExecuteScalarOrDefault(string? defaultValue)
            => ExecuteScalarInternal(null, throwIfMissing: false, defaultValue: defaultValue);

        /// <inheritdoc/>
        public string? ExecuteScalarOrDefault(string? defaultValue, string? target)
            => ExecuteScalarInternal(target, throwIfMissing: false, defaultValue: defaultValue);

        // throwIfMissing: true never lets ExecuteSingleRowInternal return null.
        /// <inheritdoc/>
        public ITikReSentence ExecuteSingleRow() => ExecuteSingleRowInternal(throwIfMissing: true)!;

        /// <inheritdoc/>
        public ITikReSentence? ExecuteSingleRowOrDefault() => ExecuteSingleRowInternal(throwIfMissing: false);

        /// <inheritdoc/>
        public IList<ITikReSentence> ExecuteList(params string[] proplistFields)
        {
            Guard.ArgumentNotNull(proplistFields, nameof(proplistFields));
            return ExecuteListInternal(proplistFields);
        }

        /// <inheritdoc/>
        public IList<ITikReSentence> ExecuteListWithDuration(TimeSpan duration) => ExecuteListWithDurationInternal(duration);

        /// <inheritdoc/>
        public IList<ITikReSentence> ExecuteListUntilDone() => ExecuteListUntilDoneInternal(Timeout.InfiniteTimeSpan);

        /// <inheritdoc/>
        public IList<ITikReSentence> ExecuteListUntilDone(TimeSpan timeout)
        {
            TikTimeSpans.ToWaitMilliseconds(timeout, nameof(timeout));   // positive or infinite, before anything is sent
            return ExecuteListUntilDoneInternal(timeout);
        }

        /// <inheritdoc/>
        public Task ExecuteWithCallbackAsync(Action<ITikReSentence> onRow, CancellationToken cancellationToken = default)
            => ExecuteWithCallbackInternalAsync(onRow, cancellationToken);

        // ── Execute, async (ITikCommandAsync) ─────────────────────────────────
        // The same way: each public member forwards to one *InternalAsync method. They are reached through the
        // Execute*Async extensions on ITikCommand, which apply the fail-closed AsyncCommands check first.

        /// <inheritdoc/>
        public Task ExecuteNonQueryAsync(CancellationToken cancellationToken = default)
            => ExecuteNonQueryInternalAsync(cancellationToken);

        // throwIfMissing: true never lets ExecuteScalarInternalAsync complete with null.
        /// <inheritdoc/>
        public Task<string> ExecuteScalarAsync(CancellationToken cancellationToken = default)
            => ExecuteScalarInternalAsync(null, throwIfMissing: true, defaultValue: null, cancellationToken)!;

        /// <inheritdoc/>
        public Task<string> ExecuteScalarAsync(string target, CancellationToken cancellationToken = default)
            => ExecuteScalarInternalAsync(target, throwIfMissing: true, defaultValue: null, cancellationToken)!;

        /// <inheritdoc/>
        public Task<string?> ExecuteScalarOrDefaultAsync(string? defaultValue = null, string? target = null,
            CancellationToken cancellationToken = default)
            => ExecuteScalarInternalAsync(target, throwIfMissing: false, defaultValue, cancellationToken);

        // throwIfMissing: true never lets ExecuteSingleRowInternalAsync complete with null.
        /// <inheritdoc/>
        public Task<ITikReSentence> ExecuteSingleRowAsync(CancellationToken cancellationToken = default)
            => ExecuteSingleRowInternalAsync(throwIfMissing: true, cancellationToken)!;

        /// <inheritdoc/>
        public Task<ITikReSentence?> ExecuteSingleRowOrDefaultAsync(CancellationToken cancellationToken = default)
            => ExecuteSingleRowInternalAsync(throwIfMissing: false, cancellationToken);

        /// <inheritdoc/>
        public Task<IList<ITikReSentence>> ExecuteListAsync(CancellationToken cancellationToken = default)
            => ExecuteListInternalAsync(Array.Empty<string>(), cancellationToken);

        /// <inheritdoc/>
        public Task<IList<ITikReSentence>> ExecuteListAsync(string[] proplistFields,
            CancellationToken cancellationToken = default)
        {
            Guard.ArgumentNotNull(proplistFields, nameof(proplistFields));
            return ExecuteListInternalAsync(proplistFields, cancellationToken);
        }

        // ── The extension points ──────────────────────────────────────────────

        private protected abstract void ExecuteNonQueryInternal();

        /// <summary>The scalar of every <c>ExecuteScalar*</c>: <paramref name="target"/> null reads the row's one value
        /// field; with <paramref name="throwIfMissing"/> false a missing value is <paramref name="defaultValue"/>.</summary>
        private protected abstract string? ExecuteScalarInternal(string? target, bool throwIfMissing, string? defaultValue);

        /// <summary>The row <c>ExecuteList</c> answers, by the 0 / 1 / many rule (<see cref="TikCommandResult.SingleRow"/>).</summary>
        private protected abstract ITikReSentence? ExecuteSingleRowInternal(bool throwIfMissing);

        /// <summary>The list read; an empty <paramref name="proplistFields"/> sends no <c>.proplist</c>.</summary>
        private protected abstract IList<ITikReSentence> ExecuteListInternal(string[] proplistFields);

        private protected abstract IList<ITikReSentence> ExecuteListWithDurationInternal(TimeSpan duration);

        /// <summary>The until-done read; <paramref name="timeout"/> is checked already, and
        /// <see cref="Timeout.InfiniteTimeSpan"/> means no bound.</summary>
        private protected abstract IList<ITikReSentence> ExecuteListUntilDoneInternal(TimeSpan timeout);

        /// <summary>Async <see cref="ExecuteNonQueryInternal"/>.</summary>
        private protected abstract Task ExecuteNonQueryInternalAsync(CancellationToken cancellationToken);

        /// <summary>Async <see cref="ExecuteScalarInternal"/>.</summary>
        private protected abstract Task<string?> ExecuteScalarInternalAsync(string? target, bool throwIfMissing,
            string? defaultValue, CancellationToken cancellationToken);

        /// <summary>Async <see cref="ExecuteSingleRowInternal"/>.</summary>
        private protected abstract Task<ITikReSentence?> ExecuteSingleRowInternalAsync(bool throwIfMissing,
            CancellationToken cancellationToken);

        /// <summary>Async <see cref="ExecuteListInternal"/>; an empty <paramref name="proplistFields"/> sends no
        /// <c>.proplist</c>.</summary>
        private protected abstract Task<IList<ITikReSentence>> ExecuteListInternalAsync(string[] proplistFields,
            CancellationToken cancellationToken);

        /// <summary>
        /// The callback run of every command class: a token cancelled already sends nothing; otherwise the class starts the
        /// run on its engine (<see cref="StartCallbackRun"/>) and <see cref="TikCallbackRun"/> turns its ending into the task.
        /// </summary>
        private Task ExecuteWithCallbackInternalAsync(Action<ITikReSentence> onRow, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(onRow, nameof(onRow));
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled(cancellationToken);
            var run = new TikCallbackRun(this, cancellationToken);
            run.Started(StartCallbackRun(run.Rows(onRow), run.Error, run.Ended));
            return run.Task;
        }

        /// <summary>
        /// Starts the callback run on the class's engine and returns how to stop it (asks the router to, without waiting).
        /// <paramref name="onEnded"/> is called once, on every ending, after the command has stopped running; an error is
        /// reported to <paramref name="onError"/> before it. A start that fails throws, with the command not running.
        /// </summary>
        private protected abstract Action StartCallbackRun(Action<ITikReSentence> onRow, Action<ITikTrapSentence> onError,
            Action onEnded);
    }
}
