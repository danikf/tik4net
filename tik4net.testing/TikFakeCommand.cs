using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Api;
using tik4net.Connection;
using tik4net.Helpers;

namespace tik4net.Testing
{
    /// <summary>
    /// Fake <see cref="ITikCommand"/> returned by the factories of <see cref="TikFakeConnection"/>
    /// (<see cref="ITikConnection.CreateCommand()"/> and its overloads). It sends what the binary
    /// API's own command sends and reads the scripted answer by the same rules, so a test against it sees the rows, the
    /// values and the exceptions a router-facing command produces.
    /// </summary>
    /// <remarks>
    /// <para>The rows follow the binary API: a parameter without a format of its own takes the command's default, then the
    /// method's — a filter (<c>?name=value</c>) for a read, a value (<c>=name=value</c>) for a write; <c>.tag</c> is sent as
    /// a tag; a path gets its leading <c>/</c>. Every parameter is recorded: the O/R mapper's transport hints travel
    /// beside the parameter list and are not rows.
    /// <c>ExecuteList(fields)</c> and <c>ExecuteScalar(target)</c> add <c>=.proplist=</c>.</para>
    /// <para>The answers follow the shared rules every transport uses: an empty answer is <see cref="TikNoSuchItemException"/>
    /// after a read, <see cref="TikCommandEmptyResponseException"/> after any other verb, and
    /// <see cref="TikAddIdNotReadException"/> after an <c>add</c>; several rows where one is expected are
    /// <see cref="TikCommandUnexpectedResponseException"/> or <see cref="TikCommandAmbiguousResultException"/>.
    /// <c>tik4net.unittests</c>' <c>FakeCommandParityTests</c> holds both against the binary API's command.</para>
    /// <para>One run at a time, as on every transport: a second execute, or a change of the command text or connection,
    /// while it runs is refused with <see cref="InvalidOperationException"/>.</para>
    /// <para>The fake has no wire and nothing to wait for: a bounded read whose script never ends in <c>!done</c> returns
    /// its rows at once, as if its duration had passed.</para>
    /// <para>It derives from <see cref="TikCommandBase"/>, the base of every tik4net command, so its public members, the
    /// running guard, the parameter builders and the argument checks are the transports' own; what is the fake's is how
    /// it sends the rows and reads the scripted answer.</para>
    /// </remarks>
    public sealed class TikFakeCommand : TikCommandBase, ITikTransportHintsCommand
#if NET8_0_OR_GREATER
        , ITikStreamingCommand
#endif
    {
        // The O/R mapper's hints, held so a unit test can read what the mapper set; never recorded as rows, as no
        // transport sends them to the router.
        TikTransportHints ITikTransportHintsCommand.Hints
        {
            get => _hints;
            set => _hints = value ?? TikTransportHints.None;
        }
        private TikTransportHints _hints = TikTransportHints.None;

        internal TikFakeCommand(TikFakeConnection connection, string? commandText,
            TikCommandParameterFormat defaultParameterFormat, IEnumerable<ITikCommandParameter>? parameters)
            : base(connection, commandText, defaultParameterFormat, parameters)
        {
        }

        // The base asks which connection this class runs on: the fake's own.
        private protected override ITikConnection AcceptConnection(ITikConnection value)
        {
            Guard.ArgumentNotNull(value, nameof(value));
            Guard.ArgumentOfType<TikFakeConnection>(value, "value");
            return value;
        }

        private TikFakeConnection FakeConnection => (TikFakeConnection)Connection;

        // ── The rows ──────────────────────────────────────────────────────────

        // ApiCommand.ConstructCommandText, without the filter check against the router's grammar (the fake has none).
        private string[] Rows(TikCommandParameterFormat useCaseDefault, params ITikCommandParameter[] additional)
        {
            foreach (var p in additional)
            {
                if (Parameters.Any(q => q.Name == p.Name))
                    throw new ArgumentException($"Parameter {p.Name} already defined (could not be additionalParameter / proplist / etc.).");
            }

            string text = CommandText;
            if (!text.Contains("\n") && !text.StartsWith("/", StringComparison.Ordinal))
                text = "/" + text;
            var rows = text.Contains("\n")
                ? text.Split('\n').Select(row => row.Trim()).ToList()
                : new List<string> { text };

            foreach (var p in Parameters.Concat(additional))
            {
                if (p.Name.StartsWith("=", StringComparison.Ordinal))
                {
                    rows.Add(p.Name + "=" + p.Value);
                    continue;
                }
                if (p.Name.StartsWith("?", StringComparison.Ordinal))
                {
                    rows.Add(FilterRow(p.Name, p.Value));
                    continue;
                }
                var format = TikParameterFormat.Resolve(p, DefaultParameterFormat, useCaseDefault);
                switch (format)
                {
                    case TikCommandParameterFormat.Filter: rows.Add(FilterRow("?" + p.Name, p.Value)); break;
                    case TikCommandParameterFormat.NameValue: rows.Add("=" + p.Name + "=" + p.Value); break;
                    case TikCommandParameterFormat.Tag: rows.Add(p.Name + "=" + p.Value); break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(useCaseDefault), format, "Unknown " + nameof(TikCommandParameterFormat) + ".");
                }
            }
            return rows.ToArray();
        }

        // A query word, as the API writes it: a null value is the bare word ('?comment', '?-comment', '?#|'), an empty one
        // the comparison with the empty string.
        private static string FilterRow(string prefixedName, string? value)
            => value == null ? prefixedName : prefixedName + "=" + value;

        private static ITikCommandParameter[] Only(ITikCommandParameter? p)
            => p == null ? new ITikCommandParameter[0] : new[] { p };

        private T Run<T>(TikCommandParameterFormat useCaseDefault, ITikCommandParameter[] additional, Func<IList<ITikSentence>, T> interpret)
        {
            EnsureCommandTextSet();
            BeginRun();
            try
            {
                return interpret(FakeConnection.Dispatch(Rows(useCaseDefault, additional)));
            }
            finally
            {
                EndRun();
            }
        }

        private string Verb => TikPath.Verb(CommandText);

        // ── Reading the answer: ApiCommand's rules over the fake's sentences ──

        private void ThrowOnError(IEnumerable<ITikSentence> sentences)
        {
            foreach (var sentence in sentences)
            {
                if (sentence is ITikTrapSentence trap)
                    throw TikTrapClassifier.ToException(TikTrapClassifier.Classify(trap.Message), this, trap);
                if (sentence is TikFakeFatalSentence fatal)
                    throw new TikCommandFatalException(this, fatal.Message);
            }
        }

        private void EnsureDone(ITikSentence sentence)
        {
            if (!(sentence is ITikDoneSentence))
                throw new TikCommandUnexpectedResponseException("!done sentence expected as result.", this, sentence);
        }

        private void EnsureOneRowAndDone(IList<ITikSentence> answer)
        {
            if (answer.Count != 2)
            {
                if (answer.Count == 1 && answer[0] is ITikDoneSentence)
                    throw new TikNoSuchItemException(this);
                throw new TikCommandUnexpectedResponseException(
                    $"Command expected 1x !re and 1x !done sentences as response, but got {answer.Count} response sentences.", this, answer);
            }
            if (!(answer[0] is ITikReSentence))
                throw new TikCommandUnexpectedResponseException("!re sentence expected as result.", this, answer[0]);
            EnsureDone(answer[1]);
        }

        private object? NonQuery(IList<ITikSentence> answer)
        {
            // !fatal means the router ended the session after running the command (/quit): success.
            if (answer.Any(s => s is TikFakeFatalSentence))
                return null;
            ThrowOnError(answer);
            if (answer.Count == 0)
                throw new TikCommandUnexpectedResponseException("!done sentence expected as result.", this, answer);
            EnsureDone(answer[answer.Count - 1]);
            return null;
        }

        private string? Scalar(IList<ITikSentence> answer, string? target, bool allowDefault, string? defaultValue)
        {
            ThrowOnError(answer);
            if (answer.Count == 1)
            {
                EnsureDone(answer[0]);
                var ret = ((ITikDoneSentence)answer[0]).GetResponseWordOrDefault(null);
                if (ret != null)
                    return ret;
                return TikCommandResult.EmptyScalar(this, Verb, allowDefault, defaultValue, "answered !done without a =ret= value");
            }
            if (answer.Count == 2)
            {
                EnsureOneRowAndDone(answer);
                var row = (ITikReSentence)answer[0];
                return target != null
                    ? TikCommandResult.FieldOfRow(row, target, allowDefault, defaultValue)
                    : TikCommandResult.ScalarOfRow(this, row, Verb, allowDefault, defaultValue);
            }
            throw new TikCommandUnexpectedResponseException(
                "Single !done response or exactly one !re sentences expected. (1x!done or 1x!re + 1x!done )", this, answer);
        }

        private string? RunScalar(string? target, bool allowDefault, string? defaultValue)
        {
            var targetParameter = target != null
                ? new TikCommandParameter(TikSpecialProperties.Proplist, target, TikCommandParameterFormat.NameValue)
                : null;
            return Run(ApiCommand.ScalarParameterFormat(CommandText, Parameters), Only(targetParameter),
                answer => Scalar(answer, target, allowDefault, defaultValue));
        }

        private IList<ITikReSentence> List(IList<ITikSentence> answer)
        {
            ThrowOnError(answer);
            if (answer.Count == 0)
                throw new TikCommandUnexpectedResponseException("!done sentence expected as result.", this, answer);
            for (int i = 0; i < answer.Count - 1; i++)
            {
                if (!(answer[i] is ITikReSentence))
                    throw new TikCommandUnexpectedResponseException("!re sentence expected as result.", this, answer[i]);
            }
            EnsureDone(answer[answer.Count - 1]);
            var rows = answer.Take(answer.Count - 1).Cast<ITikReSentence>().ToList();
            // get answers in the !done's =ret= word, as ApiCommand reads it.
            if (rows.Count == 0 && Verb == "get")
                return TikGetResult.FromRet(Parameters, ((ITikDoneSentence)answer[answer.Count - 1]).GetResponseWordOrDefault(null))
                    .Cast<ITikReSentence>().ToList();
            return rows;
        }

        // ── The extension points of TikCommandBase ────────────────────────────
        // The public members are the base's; each reaches one of these.

        private protected override void ExecuteNonQueryInternal()
            => Run(TikCommandParameterFormat.NameValue, new ITikCommandParameter[0], NonQuery);

        private protected override string? ExecuteScalarInternal(string? target, bool throwIfMissing, string? defaultValue)
            => RunScalar(target, allowDefault: !throwIfMissing, defaultValue);

        // The row the list answers, by the 0 / 1 / many rule, as the binary API's command reads it.
        private protected override ITikReSentence? ExecuteSingleRowInternal(bool throwIfMissing)
            => TikCommandResult.SingleRow(this, ExecuteListInternal(new string[0]), throwIfMissing);

        private protected override IList<ITikReSentence> ExecuteListInternal(string[] proplistFields)
            => Run(TikGetResult.ListParameterFormat(CommandText), Only(FieldListParameter(proplistFields)), List);

        // ── Bounded reads ─────────────────────────────────────────────────────
        //
        // The binary API runs these through its callback engine, so the parameters go as values, the 'interrupted' trap of
        // a cancel is not an error, and the read ends on the first trap, !fatal or !done.

        private enum Ending { Done, Trap, ConnectionLost, StillRunning }

        private sealed class BoundedAnswer
        {
            public readonly List<ITikReSentence> Rows = new List<ITikReSentence>();
            public Ending Ending = Ending.StillRunning;
            public ITikTrapSentence? Trap;
            public TikFakeFatalSentence? Fatal;
        }

        private static bool IsCancelTrap(ITikTrapSentence trap) => trap.CategoryCode == "2" && trap.Message == "interrupted";

        private static BoundedAnswer Bounded(IEnumerable<ITikSentence> answer)
        {
            var result = new BoundedAnswer();
            foreach (var sentence in answer)
            {
                switch (sentence)
                {
                    case ITikReSentence row:
                        result.Rows.Add(row);
                        continue;
                    case ITikTrapSentence trap when !IsCancelTrap(trap):
                        result.Trap = trap;
                        result.Ending = Ending.Trap;
                        return result;
                    case TikFakeFatalSentence fatal:
                        result.Fatal = fatal;
                        result.Ending = Ending.ConnectionLost;
                        return result;
                    case ITikDoneSentence _:
                        result.Ending = Ending.Done;
                        return result;
                }
            }
            return result;
        }

        private BoundedAnswer RunBounded()
            => Run(TikCommandParameterFormat.NameValue, new ITikCommandParameter[0], Bounded);

        private TikCommandTrapException TrapException(ITikTrapSentence trap)
            => TikTrapClassifier.ToException(TikTrapClassifier.Classify(trap.Message), this, trap);

        private TikCommandFatalException FatalException(TikFakeFatalSentence fatal)
            => new TikCommandFatalException(this, string.IsNullOrEmpty(fatal.Message)
                ? "Connection has been closed."
                : "Connection has been closed: " + fatal.Message);

        private static string FatalReason(TikFakeFatalSentence fatal)
            => string.IsNullOrEmpty(fatal.Message) ? "Connection has been closed" : fatal.Message;

        // The script never ending in !done is, for an until-done read without a bound, InvalidOperationException: on a
        // router the read would never return.
        private protected override IList<ITikReSentence> ExecuteListWithDurationInternal(TimeSpan duration)
        {
            var read = RunBounded();
            switch (read.Ending)
            {
                case Ending.Trap:
                    throw new TikCommandAbortException(this, read.Trap!.Message, TrapException(read.Trap), read.Rows);
                case Ending.ConnectionLost:
                    throw new TikCommandAbortException(this, FatalReason(read.Fatal!), FatalException(read.Fatal!), read.Rows);
                default:
                    return read.Rows;
            }
        }

        // The timeout is checked already; Timeout.InfiniteTimeSpan is none.
        private protected override IList<ITikReSentence> ExecuteListUntilDoneInternal(TimeSpan timeout)
        {
            var read = RunBounded();
            switch (read.Ending)
            {
                case Ending.Trap:
                    throw TrapException(read.Trap!);
                case Ending.ConnectionLost:
                    throw FatalException(read.Fatal!);
                case Ending.StillRunning:
                    throw NeverEnds(timeout == Timeout.InfiniteTimeSpan ? (TimeSpan?)null : timeout, read.Rows);
                default:
                    return read.Rows;
            }
        }

        private Exception NeverEnds(TimeSpan? timeout, IList<ITikReSentence> rows)
            => timeout.HasValue
                ? new TikCommandAbortException(this, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Command did not finish within {0} second(s).", timeout.Value.TotalSeconds), null, rows)
                : (Exception)new InvalidOperationException("The scripted answer never ends in !done, so on a router this "
                    + "read would never return. Give it a timeout, or end the script with !done.");

        // ── ITikCommandAsync ──────────────────────────────────────────────────
        //
        // The fake has no wire, so every one of these completes synchronously — awaiting them never yields, and a test can
        // assert on the result immediately after. The token is honoured before dispatch, the one point that has a meaning
        // here; with nothing in flight to cancel, TikFakeConnection declares AsyncCommands but not CancelInFlight.

        private protected override Task ExecuteNonQueryInternalAsync(CancellationToken cancellationToken)
            => Completed(() => { ExecuteNonQueryInternal(); return (object?)null; }, cancellationToken);

        private protected override Task<string?> ExecuteScalarInternalAsync(string? target, bool throwIfMissing,
            string? defaultValue, CancellationToken cancellationToken)
            => Completed(() => ExecuteScalarInternal(target, throwIfMissing, defaultValue), cancellationToken);

        private protected override Task<ITikReSentence?> ExecuteSingleRowInternalAsync(bool throwIfMissing,
            CancellationToken cancellationToken)
            => Completed(() => ExecuteSingleRowInternal(throwIfMissing), cancellationToken);

        private protected override Task<IList<ITikReSentence>> ExecuteListInternalAsync(string[] proplistFields,
            CancellationToken cancellationToken)
            => Completed(() => ExecuteListInternal(proplistFields), cancellationToken);

        /// <summary>
        /// Runs the synchronous body and reports its outcome through an already-completed <see cref="Task{T}"/> —
        /// exceptions included, so <c>await</c> throws exactly what the synchronous call would.
        /// </summary>
        private static Task<T> Completed<T>(Func<T> body, CancellationToken cancellationToken)
        {
            var tcs = new TaskCompletionSource<T>();
            if (cancellationToken.IsCancellationRequested)
            {
                tcs.SetCanceled();
                return tcs.Task;
            }
            try
            {
                tcs.SetResult(body());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
            return tcs.Task;
        }

#if NET8_0_OR_GREATER
        // ── ITikStreamingCommand ──────────────────────────────────────────────
        //
        // Reached only when a test adds TikConnectionCapability.Streaming to the fake's flags. The rows come first, then
        // the ending, as on the binary API: a trap or a lost connection ends the stream with TikCommandAbortException.

        /// <inheritdoc/>
        public IAsyncEnumerable<ITikReSentence> ExecuteListWithDurationAsync(TimeSpan duration,
            CancellationToken cancellationToken = default)
            => Stream(null, cancellationToken);

        /// <inheritdoc/>
        public IAsyncEnumerable<ITikReSentence> ExecuteListUntilDoneAsync(CancellationToken cancellationToken = default)
            => Stream(Timeout.InfiniteTimeSpan, cancellationToken);

        /// <inheritdoc/>
        public IAsyncEnumerable<ITikReSentence> ExecuteListUntilDoneAsync(TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            TikTimeSpans.ToWaitMilliseconds(timeout, nameof(timeout));   // before the iterator: thrown by the call
            return Stream(timeout, cancellationToken);
        }

        // untilDone: null for a duration read (no !done is a normal end); the timeout of an until-done read otherwise.
        private async IAsyncEnumerable<ITikReSentence> Stream(TimeSpan? untilDone,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = RunBounded();
            foreach (var row in read.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }
            await Task.CompletedTask.ConfigureAwait(false);
            switch (read.Ending)
            {
                case Ending.Trap:
                    throw new TikCommandAbortException(this, read.Trap!.Message, TrapException(read.Trap));
                case Ending.ConnectionLost:
                    throw new TikCommandAbortException(this, FatalReason(read.Fatal!), FatalException(read.Fatal!));
                case Ending.StillRunning when untilDone.HasValue:
                    throw NeverEnds(untilDone == Timeout.InfiniteTimeSpan ? (TimeSpan?)null : untilDone, new ITikReSentence[0]);
            }
        }
#endif

        // ── Callbacks ─────────────────────────────────────────────────────────

        // The callback run is the base's (TikCallbackRun turns the fake thread's ending into the task); this starts it.
        private protected override Action StartCallbackRun(Action<ITikReSentence> onRow, Action<ITikTrapSentence> onError,
            Action onEnded)
        {
            EnsureCommandTextSet();
            BeginRun();
            // This run's tag and end: the stop handed back names this run only.
            string tag = Guid.NewGuid().ToString();
            int ended = 0;
            void Ended()
            {
                if (Interlocked.Exchange(ref ended, 1) != 0)
                    return;
                EndRun();
                onEnded();
            }
            try
            {
                FakeConnection.CallCommandAsync(Rows(TikCommandParameterFormat.NameValue), tag, sentence =>
                {
                    switch (sentence)
                    {
                        case ITikReSentence row:
                            onRow(row);
                            break;
                        case ITikTrapSentence trap:
                            if (!IsCancelTrap(trap))   // the cancel's own trap is not an error
                                onError(trap);
                            break;
                        case TikFakeFatalSentence fatal:
                            onError(new TikTrapSentenceResult(fatal.Message, cause: FatalException(fatal)));
                            Ended();
                            break;
                        case ITikDoneSentence _:
                            Ended();
                            break;
                    }
                });
            }
            catch
            {
                if (Interlocked.Exchange(ref ended, 1) == 0)
                    EndRun();   // the start failed: the call throws, and there is no run to end
                throw;
            }
            return () =>
            {
                if (Volatile.Read(ref ended) == 0)
                    FakeConnection.CancelTag(tag);
            };
        }
    }
}

