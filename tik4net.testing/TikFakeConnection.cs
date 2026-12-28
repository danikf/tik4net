using System;
using System.Collections.Generic;
using System.Net.Security;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;
using tik4net.Objects;
using tik4net.Helpers;

namespace tik4net.Testing
{
    /// <summary>
    /// Fake <see cref="ITikConnection"/> for unit testing — no real router required.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Intercepts at the lowest level (<see cref="CallCommandSync(System.Collections.Generic.IEnumerable{string})"/>) so that all higher-level
    /// code — <see cref="ITikCommand"/> Execute* methods and the O/R mapper extension methods
    /// (<c>LoadAll</c>, <c>Save</c>, <c>Delete</c>, …) — runs through the real parsing and
    /// mapping logic unchanged.
    /// </para>
    /// <para>
    /// Register fake responses with the fluent builder methods before running the code under test:
    /// <list type="bullet">
    ///   <item><see cref="WithResponse(Func{IEnumerable{string},bool},Func{IEnumerable{string},IEnumerable{ITikSentence}})"/> — low-level: match command rows, return raw sentences.</item>
    ///   <item><see cref="WithEntities{TEntity}(TEntity[])"/> — high-level: match the entity load command, auto-serialize entities.</item>
    ///   <item><see cref="WithScalarResponse(Func{IEnumerable{string},bool},string)"/> — match any command that should return a scalar (e.g. /add returning =ret=).</item>
    ///   <item><see cref="WithNonQuery"/> — match any command that should succeed with just !done.</item>
    ///   <item><see cref="WithTrap"/> — simulate router errors.</item>
    /// </list>
    /// </para>
    /// <para>
    /// After the call, inspect <see cref="SentCommands"/> or use <see cref="AssertWasSent(string)"/>
    /// to verify what the code sent.
    /// </para>
    /// <para>
    /// It derives from <see cref="TikConnectionBase"/>, the base of every tik4net transport, so the open state, the
    /// timeouts and their validation, the row events and the factories are the transports' own. What is the fake's is
    /// the script, the record of what was sent, the Safe Mode counters and the capability set.
    /// </para>
    /// <para>
    /// It stands in for the binary API: its commands are API sentences, raw ones included, and its
    /// <see cref="Capabilities"/> are the binary API's by default. It implements every typed connection interface, so a
    /// method taking <see cref="ITikCliConnection"/> or <see cref="ITikRestConnection"/> can be given it; what it does is
    /// the capability set's to say. <see cref="WithCapabilitiesOf"/> gives it another transport's, and a member behind a
    /// flag the set lacks (Safe Mode, the raw calls) throws <see cref="TikConnectionCapabilityNotSupportedException"/>, so
    /// code that reaches a feature by casting rather than by <c>Supports</c> fails here as it would on that router. It
    /// has no menu grammar, so a filter on a field the menu does not have is not refused as a transport refuses it.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var conn = new TikFakeConnection()
    ///     .WithEntities(new IpAddress { Address = "10.0.0.1/24", Interface = "ether1" }.WithId("*1"))
    ///     .WithScalarResponse(rows => rows.First() == "/ip/address/add", "*2")
    ///     .WithNonQuery(rows => rows.First() == "/ip/address/set");
    ///
    /// var list = conn.LoadAll&lt;IpAddress&gt;();
    /// </code>
    /// </example>
    public sealed class TikFakeConnection : TikConnectionBase,
        ITikRawSentenceConnection, ITikSafeModeConnection, ITikTaggedConnection, ITikTlsConnection,
        ITikCancellationModeConnection, ITikMacLayerConnection, tik4net.Cli.ITikCliCompletion,
        ITikApiConnection, ITikRestConnection, ITikCliConnection, ITikMacCliConnection,
        ITikWinboxNativeConnection, ITikWinboxNativeMacConnection
    {
        private readonly List<(Func<IEnumerable<string>, bool> Predicate, Func<IEnumerable<string>, IEnumerable<ITikSentence>> Response)> _handlers
            = new List<(Func<IEnumerable<string>, bool>, Func<IEnumerable<string>, IEnumerable<ITikSentence>>)>();

        private readonly List<string[]> _sentCommands = new List<string[]>();
        private readonly HashSet<string> _cancelledTags = new HashSet<string>();
        private readonly HashSet<string> _runningTags = new HashSet<string>();   // guarded by _cancelledTags
        private TikConnectionCapability _capabilities = DefaultCapabilities.Value;

        // The binary API's flags, read from the transport itself so the two cannot drift apart.
        private static readonly Lazy<TikConnectionCapability> DefaultCapabilities
            = new Lazy<TikConnectionCapability>(() => CapabilitiesOf(TikConnectionType.Api));

        // What no transport's flags may bring in, because the fake cannot back it: it describes no menu, has no command in
        // flight to cancel, and streams only on the net10.0 build.
        private const TikConnectionCapability NotBacked = TikConnectionCapability.MenuSchema
            | TikConnectionCapability.CancelInFlight
#if !NET8_0_OR_GREATER
            | TikConnectionCapability.Streaming
#endif
            ;

        /// <summary>A fake connection, open from creation; it reaches no router.</summary>
        public TikFakeConnection()
            : base(connectionType: null)
        {
            SetOpened();
        }

        // ── Builder methods ────────────────────────────────────────────────────

        /// <summary>
        /// Registers a low-level response handler. The first matching handler (in registration order) wins.
        /// </summary>
        /// <param name="predicate">Returns true when these command rows should trigger this response.</param>
        /// <param name="response">Factory that produces the fake sentences for the given command rows.</param>
        public TikFakeConnection WithResponse(
            Func<IEnumerable<string>, bool> predicate,
            Func<IEnumerable<string>, IEnumerable<ITikSentence>> response)
            => WithResponseInternal(predicate, response);

        /// <summary>
        /// Registers a low-level response handler that always returns the same sentence list.
        /// </summary>
        public TikFakeConnection WithResponse(
            Func<IEnumerable<string>, bool> predicate,
            IEnumerable<ITikSentence> sentences)
        {
            var list = sentences.ToList();
            return WithResponseInternal(predicate, _ => list);
        }

        // Every With… registers its handler here.
        private TikFakeConnection WithResponseInternal(
            Func<IEnumerable<string>, bool> predicate,
            Func<IEnumerable<string>, IEnumerable<ITikSentence>> response)
        {
            _handlers.Add((predicate, response));
            return this;
        }

        /// <summary>
        /// Registers a handler that matches the load command for <typeparamref name="TEntity"/> and
        /// returns the supplied entities serialized to !re sentences via the entity's metadata.
        /// </summary>
        /// <param name="entities">Entities to return. Supports dynamic factories via the overload with <see cref="Func{T}"/>.</param>
        /// <remarks>See <see cref="WithEntities{TEntity}(Func{IEnumerable{TEntity}})"/> for how the read is evaluated.</remarks>
        public TikFakeConnection WithEntities<TEntity>(params TEntity[] entities)
            where TEntity : new()
        {
            return WithEntitiesInternal<TEntity>(() => entities);
        }

        /// <summary>
        /// Registers a handler that matches the load command for <typeparamref name="TEntity"/> and
        /// evaluates <paramref name="entityFactory"/> each time the command is called.
        /// Useful for stateful tests where the entity list changes between calls.
        /// </summary>
        /// <remarks>
        /// <para>The read is answered as a router answers it: the query selects the rows (<c>?name=value</c> by the field's
        /// wire text, <c>?name</c> when the field has a value, <c>?-name</c> when it has none, <c>?&lt;name=</c> and
        /// <c>?&gt;name=</c> by the value — a number, a duration, a rate, an address, a date — or else by its text, and the stack operators <c>?#|</c>, <c>?#&amp;</c>, <c>?#!</c>; what
        /// the query leaves on the stack must all hold), so a typed filter
        /// (<see cref="tik4net.Objects.TikConnectionExtensions.LoadList{TEntity}(ITikConnection, System.Linq.Expressions.Expression{Func{TEntity, bool}})"/>)
        /// is answered too. <c>=.proplist=</c> keeps only the fields it names. A property left unassigned is not printed.</para>
        /// <para>A read this cannot evaluate — another stack operation (<c>?#.</c>, a numbered copy), an operator with nothing
        /// to apply to, or a print argument that changes the rows (<c>count-only</c>, <c>from</c>, <c>where</c>, …) — throws
        /// <see cref="InvalidOperationException"/> rather than answer it wrongly; script such a read with
        /// <see cref="WithResponse(Func{IEnumerable{string},bool},Func{IEnumerable{string},IEnumerable{ITikSentence}})"/>.</para>
        /// </remarks>
        public TikFakeConnection WithEntities<TEntity>(Func<IEnumerable<TEntity>> entityFactory)
            where TEntity : new()
            => WithEntitiesInternal(entityFactory);

        private TikFakeConnection WithEntitiesInternal<TEntity>(Func<IEnumerable<TEntity>> entityFactory)
            where TEntity : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            string commandPath = metadata.EntityPath + metadata.LoadCommand;

            return WithResponseInternal(
                predicate: rows => rows.First() == commandPath,
                response: rows =>
                {
                    var read = TikFakeRead.Parse(rows);
                    var sentences = new List<ITikSentence>();
                    foreach (var entity in entityFactory())
                    {
                        // entity comes from the caller's factory for TEntity : new() — always a real
                        // instance here, but the unconstrained generic parameter reads as possibly-null.
                        var words = metadata.Properties
                            // A null value is a field the router does not print, so the fake leaves the word out
                            // rather than printing it empty — that is what an entity reading it back must see.
                            .Select(p => new { p.FieldName, Value = p.GetEntityValue(entity!) })
                            .Where(p => p.Value != null)
                            .ToDictionary(p => p.FieldName, p => p.Value!);
                        if (read.Matches(words))
                            sentences.Add(new TikFakeReSentence(read.Project(words)));
                    }
                    sentences.Add(new TikFakeDoneSentence());
                    return sentences;
                });
        }

        /// <summary>
        /// Registers a handler that returns a scalar value (=ret=) in a !done sentence.
        /// Covers commands such as /add that return the new entity id.
        /// </summary>
        public TikFakeConnection WithScalarResponse(
            Func<IEnumerable<string>, bool> predicate,
            string value)
        {
            return WithScalarResponseInternal(predicate, _ => value);
        }

        /// <summary>
        /// Registers a handler that returns a scalar value produced by <paramref name="valueFactory"/>
        /// so the response can depend on the actual command rows (e.g. to extract a field and echo it back).
        /// </summary>
        public TikFakeConnection WithScalarResponse(
            Func<IEnumerable<string>, bool> predicate,
            Func<IEnumerable<string>, string> valueFactory)
            => WithScalarResponseInternal(predicate, valueFactory);

        private TikFakeConnection WithScalarResponseInternal(
            Func<IEnumerable<string>, bool> predicate,
            Func<IEnumerable<string>, string> valueFactory)
        {
            return WithResponseInternal(predicate, rows => new ITikSentence[]
            {
                new TikFakeDoneSentence(new Dictionary<string, string>
                {
                    { TikSpecialProperties.Ret, valueFactory(rows) }
                })
            });
        }

        /// <summary>
        /// Registers a handler that returns just !done (success with no data).
        /// Covers /set, /remove, /move, /reboot, etc.
        /// </summary>
        public TikFakeConnection WithNonQuery(Func<IEnumerable<string>, bool> predicate)
        {
            return WithResponseInternal(predicate, _ => new ITikSentence[] { new TikFakeDoneSentence() });
        }

        /// <summary>
        /// Registers a handler that returns a !trap sentence followed by !done, simulating a router error.
        /// </summary>
        /// <remarks>
        /// The <c>Execute*</c> methods throw what a transport throws for the same <paramref name="message"/>:
        /// <see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/>,
        /// <see cref="TikAlreadyHaveSuchItemException"/>, or the base <see cref="TikCommandTrapException"/> for any other text.
        /// <c>ExecuteWithCallback</c> / <c>LoadWithCallback</c> report it to the error callback and, as on every transport,
        /// do not call <c>onDone</c> after it.
        /// </remarks>
        /// <param name="predicate">Matches the command rows to trap.</param>
        /// <param name="message">Error message (e.g. "no such item", "already have such item").</param>
        /// <param name="categoryCode">Optional MikroTik error category code.</param>
        public TikFakeConnection WithTrap(
            Func<IEnumerable<string>, bool> predicate,
            string message,
            string? categoryCode = null)
        {
            return WithResponseInternal(predicate, _ => new ITikSentence[]
            {
                new TikFakeTrapSentence(message, categoryCode),
                new TikFakeDoneSentence()
            });
        }

        /// <summary>
        /// Registers a handler that answers with the router ending the session (<c>!fatal</c>), as a router does for
        /// <c>/quit</c>. See <see cref="TikFakeFatalSentence"/> for what each command makes of it.
        /// </summary>
        /// <param name="predicate">Matches the command rows to answer so.</param>
        /// <param name="message">Why the session ended.</param>
        public TikFakeConnection WithFatal(Func<IEnumerable<string>, bool> predicate, string message)
            => WithResponseInternal(predicate, _ => new ITikSentence[] { new TikFakeFatalSentence(message) });

        // ── Assertion helpers ──────────────────────────────────────────────────

        /// <summary>All command row arrays that were sent through this connection, in order.</summary>
        public IReadOnlyList<string[]> SentCommands
        {
            get { lock (_sentCommands) return _sentCommands.ToList().AsReadOnly(); }
        }

        /// <summary>Throws if no sent command had <paramref name="commandText"/> as its first row.</summary>
        public void AssertWasSent(string commandText)
        {
            lock (_sentCommands)
            {
                if (!_sentCommands.Any(rows => rows.Length > 0 && rows[0] == commandText))
                    throw new InvalidOperationException(
                        $"Expected command '{commandText}' was not sent. " +
                        $"Sent commands: {string.Join(", ", _sentCommands.Select(r => r.FirstOrDefault() ?? "(empty)"))}");
            }
        }

        /// <summary>Throws if no sent command satisfies <paramref name="predicate"/>.</summary>
        public void AssertWasSent(Func<string[], bool> predicate)
        {
            lock (_sentCommands)
            {
                if (!_sentCommands.Any(predicate))
                    throw new InvalidOperationException("Expected command matching predicate was not sent.");
            }
        }

        /// <summary>Returns how many times a command with the given first row was sent.</summary>
        public int GetCallCount(string commandText)
        {
            lock (_sentCommands)
                return _sentCommands.Count(rows => rows.Length > 0 && rows[0] == commandText);
        }

        // ── Internal helpers ───────────────────────────────────────────────────

        internal void CancelTag(string tag)
        {
            lock (_cancelledTags)
            {
                _cancelledTags.Add(tag);
                Monitor.PulseAll(_cancelledTags);
            }
        }

        // ── Capabilities ───────────────────────────────────────────────────────

        /// <summary>
        /// What this fake supports (<see cref="WithCapabilities"/> and <see cref="WithCapabilitiesOf"/> set it); by default
        /// the binary API's flags, as <see cref="WithCapabilitiesOf"/> gives them for <see cref="TikConnectionType.Api"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// In the default set, <see cref="TikConnectionCapability.Listen"/> is the callback
        /// <c>ExecuteWithCallback</c>/<c>LoadWithCallback</c> pattern, <see cref="TikConnectionCapability.AsyncCommands"/>
        /// the <c>Execute*Async</c> surface, completing synchronously (see <see cref="TikFakeCommand"/>),
        /// <see cref="TikConnectionCapability.SafeMode"/> is recorded, not performed (the counters below), and
        /// <see cref="TikConnectionCapability.Streaming"/>, on the net10.0 build, yields the scripted rows and then ends as
        /// the binary API's stream does. <see cref="TikConnectionCapability.Tagging"/> is the
        /// <see cref="SendTagWithSyncCommand"/> setting, which the fake records.
        /// </para>
        /// <para>
        /// Set it with <see cref="WithCapabilitiesOf"/> to stand in for another transport, or with
        /// <see cref="WithCapabilities"/> to test how your code behaves against one that lacks something — clearing
        /// <see cref="TikConnectionCapability.AsyncCommands"/>, for instance, makes <c>ExecuteListAsync</c> throw
        /// <see cref="TikConnectionCapabilityNotSupportedException"/> here exactly as it would over a CLI
        /// transport. A member behind a cleared flag throws the same: <see cref="SafeModeTake"/>,
        /// <see cref="SafeModeRelease"/> and <see cref="SafeModeUnroll"/> without
        /// <see cref="TikConnectionCapability.SafeMode"/>, <c>CallCommandSync</c>, <c>CallCommandAsync</c> and
        /// <c>CreateRawCommand</c> without <see cref="TikConnectionCapability.RawCommand"/>.
        /// </para>
        /// </remarks>
        public override TikConnectionCapability Capabilities => _capabilities;

        /// <summary>
        /// Sets <see cref="Capabilities"/> to the union of <paramref name="capabilities"/>, replacing what it was: none
        /// given is none at all. To add a flag, name the current set too —
        /// <c>fake.WithCapabilities(fake.Capabilities, TikConnectionCapability.Streaming)</c>; to remove one, give what is
        /// left — <c>fake.WithCapabilities(fake.Capabilities &amp; ~TikConnectionCapability.AsyncCommands)</c>.
        /// </summary>
        /// <returns>This fake, for chaining.</returns>
        /// <seealso cref="WithCapabilitiesOf"/>
        /// <exception cref="ArgumentNullException"><paramref name="capabilities"/> is null.</exception>
        /// <exception cref="ArgumentException">The union holds <see cref="TikConnectionCapability.MenuSchema"/>: the fake
        /// cannot describe a menu, and a flag it could not back would fail later with an exception no transport throws.
        /// Nothing is changed.</exception>
        public TikFakeConnection WithCapabilities(params TikConnectionCapability[] capabilities)
        {
            Guard.ArgumentNotNull(capabilities, nameof(capabilities));
            var value = TikConnectionCapability.None;
            foreach (var capability in capabilities)
                value |= capability;
            if ((value & TikConnectionCapability.MenuSchema) != 0)
                throw new ArgumentException("TikFakeConnection cannot describe a menu, so it cannot declare "
                    + "TikConnectionCapability.MenuSchema.", nameof(capabilities));
            _capabilities = value;
            return this;
        }

        /// <summary>
        /// Sets <see cref="Capabilities"/> to the flags <paramref name="connectionType"/> declares, read from that transport
        /// (no router is reached), less what the fake cannot back: <see cref="TikConnectionCapability.MenuSchema"/>,
        /// <see cref="TikConnectionCapability.CancelInFlight"/>, and <see cref="TikConnectionCapability.Streaming"/> on the
        /// netstandard2.0 build.
        /// </summary>
        /// <remarks>
        /// The interfaces the fake implements stay the same; what changes is what it does behind them. With
        /// <see cref="TikConnectionType.Rest"/>, for instance, <c>Supports(TikConnectionCapability.SafeMode)</c> is false and
        /// <see cref="SafeModeTake"/> throws <see cref="TikConnectionCapabilityNotSupportedException"/>. The commands are
        /// still binary-API sentences: this sets what the fake does, not the language it is scripted in.
        /// </remarks>
        /// <param name="connectionType">The transport to stand in for.</param>
        /// <returns>This fake, for chaining.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="connectionType"/> is
        /// <see cref="TikConnectionType.Ssh"/> and the <c>tik4net.ssh</c> package cannot be loaded, or the value is not a
        /// declared <see cref="TikConnectionType"/>. Nothing is changed.</exception>
        public TikFakeConnection WithCapabilitiesOf(TikConnectionType connectionType)
        {
            _capabilities = CapabilitiesOf(connectionType);
            return this;
        }

        private static TikConnectionCapability CapabilitiesOf(TikConnectionType connectionType)
        {
            using (var transport = TikConnectionRegistry.Create(connectionType))
                return ((ITikConnectionCapabilities)transport).Capabilities & ~NotBacked;
        }

        // ── ITikConnection ─────────────────────────────────────────────────────
        // The state, the timeouts, Encoding, DebugEnabled and the row events are TikConnectionBase's.

        /// <summary>Opens the fake again after <see cref="TikConnectionBase.Close"/>; it reaches no router.</summary>
        protected override void OpenInternal(string host, string user, string password) => SetOpened();

        /// <summary>Opens the fake again after <see cref="TikConnectionBase.Close"/>; it reaches no router.</summary>
        protected override void OpenInternal(string host, int port, string user, string password) => SetOpened();

        /// <summary>Opens the fake again after <see cref="TikConnectionBase.Close"/> — and an already-cancelled token throws.</summary>
        /// <remarks>
        /// The cancellation check is not ceremony: a double that ignored the token would let a test of
        /// "cancel the open" pass while the real connection throws, which is the one thing a test double must
        /// never do.
        /// </remarks>
        protected override Task OpenInternalAsync(string host, string user, string password,
            CancellationToken cancellationToken)
            => OpenFakeAsync(cancellationToken);

        /// <inheritdoc cref="OpenInternalAsync(string, string, string, CancellationToken)"/>
        protected override Task OpenInternalAsync(string host, int port, string user, string password,
            CancellationToken cancellationToken)
            => OpenFakeAsync(cancellationToken);

        private Task OpenFakeAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SetOpened();
            return Task.CompletedTask;
        }

        /// <summary>
        /// Closes the fake: later commands throw <see cref="TikConnectionNotOpenException"/>, and a running
        /// <c>ExecuteWithCallbackAsync</c> ends, as the caller's own close ends it on every transport.
        /// </summary>
        protected override void CloseInternal()
        {
            SetClosed();
            string[] running;
            lock (_cancelledTags)
                running = _runningTags.ToArray();
            foreach (var tag in running)
                CancelTag(tag);
        }

        /// <summary>Number of times <see cref="SafeModeTake"/> was called (for test assertions).</summary>
        public int SafeModeTakeCount { get; private set; }

        /// <summary>Number of times <see cref="SafeModeRelease"/> was called (for test assertions).</summary>
        public int SafeModeReleaseCount { get; private set; }

        /// <summary>Number of times <see cref="SafeModeUnroll"/> was called (for test assertions).</summary>
        public int SafeModeUnrollCount { get; private set; }

        /// <summary>True between a <see cref="SafeModeTake"/> and its matching release/unroll (client-side bookkeeping).</summary>
        public bool IsSafeModeHeld => SafeModeHeld;

        /// <summary>Records a safe-mode take. No router involved — just bookkeeping for tests.</summary>
        /// <exception cref="TikConnectionCapabilityNotSupportedException"><see cref="Capabilities"/> lacks
        /// <see cref="TikConnectionCapability.SafeMode"/>.</exception>
        public void SafeModeTake()
        {
            this.Require(TikConnectionCapability.SafeMode, nameof(SafeModeTake));
            SafeModeTakeCount++;
            SafeModeHeld = true;
        }

        /// <summary>Records a safe-mode release (commit).</summary>
        /// <exception cref="TikConnectionCapabilityNotSupportedException"><see cref="Capabilities"/> lacks
        /// <see cref="TikConnectionCapability.SafeMode"/>.</exception>
        public void SafeModeRelease()
        {
            this.Require(TikConnectionCapability.SafeMode, nameof(SafeModeRelease));
            SafeModeReleaseCount++;
            SafeModeHeld = false;
        }

        /// <summary>Records a safe-mode unroll (rollback).</summary>
        /// <exception cref="TikConnectionCapabilityNotSupportedException"><see cref="Capabilities"/> lacks
        /// <see cref="TikConnectionCapability.SafeMode"/>.</exception>
        public void SafeModeUnroll()
        {
            this.Require(TikConnectionCapability.SafeMode, nameof(SafeModeUnroll));
            SafeModeUnrollCount++;
            SafeModeHeld = false;
        }

        // The factories are TikConnectionBase's: each builds the fake's command here, with the core parameter class.
        private protected override ITikCommand CreateCommandInternal(string? commandText,
            TikCommandParameterFormat defaultParameterFormat, ITikCommandParameter[] parameters)
            => new TikFakeCommand(this, commandText, defaultParameterFormat, parameters);

        /// <inheritdoc/>
        public IEnumerable<ITikSentence> CallCommandSync(params string[] commandRows)
            => CallCommandSyncInternal(commandRows);

        /// <summary>
        /// Core intercept point. Looks up the first matching registered handler and returns its sentences.
        /// Throws <see cref="InvalidOperationException"/> if no handler matches — which helps catch
        /// unregistered commands early in tests.
        /// </summary>
        /// <exception cref="TikConnectionNotOpenException">The fake was closed.</exception>
        /// <exception cref="TikConnectionCapabilityNotSupportedException"><see cref="Capabilities"/> lacks
        /// <see cref="TikConnectionCapability.RawCommand"/>.</exception>
        public IEnumerable<ITikSentence> CallCommandSync(IEnumerable<string> commandRows)
            => CallCommandSyncInternal(commandRows);

        private IList<ITikSentence> CallCommandSyncInternal(IEnumerable<string> commandRows)
        {
            this.Require(TikConnectionCapability.RawCommand, nameof(CallCommandSync));
            return Dispatch(commandRows.ToArray());
        }

        // Every command goes through here, the commands' own and the raw ones: the open check, the record, the row events,
        // and the first handler that matches.
        internal IList<ITikSentence> Dispatch(string[] rows)
        {
            EnsureOpened();
            lock (_sentCommands)
                _sentCommands.Add(rows);
            if (RowTracingEnabled)
                foreach (var row in rows)
                    FireWriteRow(row);

            var handler = _handlers.FirstOrDefault(h => h.Predicate(rows));
            if (handler.Response == null)
                throw new InvalidOperationException(
                    $"TikFakeConnection: no handler registered for command '{rows.FirstOrDefault()}'. " +
                    "Register one via WithResponse / WithEntities / WithScalarResponse / WithNonQuery / WithTrap / WithFatal.");
            var answer = handler.Response(rows).ToList();

            if (RowTracingEnabled)
                foreach (var sentence in answer)
                    foreach (var word in WordsOf(sentence))
                        FireReadRow(word);
            return answer;
        }

        private static IEnumerable<string> WordsOf(ITikSentence sentence)
        {
            yield return sentence is ITikReSentence ? "!re"
                : sentence is ITikDoneSentence ? "!done"
                : sentence is ITikTrapSentence ? "!trap"
                : sentence is TikFakeFatalSentence ? "!fatal"
                : "!" + sentence.GetType().Name;
            foreach (var word in sentence.Words)
                yield return "=" + word.Key + "=" + word.Value;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The fake answers from memory, so there is nothing to await — but it still has to OFFER the
        /// awaitable shape, or a consumer's <c>await conn.CallCommandAsync(...)</c> could not be tested
        /// against it, which is the whole point of this class. The token is honoured before the answer is
        /// produced, matching the one guarantee every real transport makes.
        /// </remarks>
        public Task<IList<ITikSentence>> CallCommandAsync(string[] commandRows,
            CancellationToken cancellationToken = default(CancellationToken))
            => CallCommandInternalAsync(commandRows, cancellationToken);

        /// <inheritdoc/>
        public Task<IList<ITikSentence>> CallCommandAsync(IEnumerable<string> commandRows,
            CancellationToken cancellationToken = default(CancellationToken))
            => CallCommandInternalAsync(commandRows, cancellationToken);

        private Task<IList<ITikSentence>> CallCommandInternalAsync(IEnumerable<string> commandRows, CancellationToken cancellationToken)
        {
            this.Require(TikConnectionCapability.RawCommand, nameof(CallCommandAsync));
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<IList<ITikSentence>>(Dispatch(commandRows.ToArray()));
        }

        // The callback form: the answer is delivered on a background thread, one sentence at a time. A command that has not
        // ended (no !done or !fatal delivered: cancelled part-way, or a script that stops short of one, as a running monitor
        // does) runs until it is cancelled or the connection closed, and then ends in a !done, as the binary API ends a
        // cancelled command. TikFakeCommand.ExecuteWithCallback is the one caller.
        internal Thread CallCommandAsync(IEnumerable<string> commandRows, string tag, Action<ITikSentence> oneResponseCallback)
        {
            var sentences = Dispatch(commandRows.ToArray());
            lock (_cancelledTags)
                _runningTags.Add(tag);

            var thread = new Thread(() =>
            {
                try
                {
                    foreach (var sentence in sentences)
                    {
                        bool cancelled;
                        lock (_cancelledTags)
                            cancelled = _cancelledTags.Contains(tag);
                        if (cancelled) break;
                        oneResponseCallback(sentence);
                        if (sentence is ITikDoneSentence || sentence is TikFakeFatalSentence)
                            return;
                    }

                    lock (_cancelledTags)
                        while (!_cancelledTags.Contains(tag))
                            Monitor.Wait(_cancelledTags);
                    oneResponseCallback(new TikFakeDoneSentence());
                }
                finally
                {
                    lock (_cancelledTags)
                    {
                        _runningTags.Remove(tag);
                        _cancelledTags.Remove(tag);
                    }
                }
            });
            thread.IsBackground = true;
            thread.Start();
            return thread;
        }

        // ── The option facets, so the fake satisfies the composite connection interfaces ──────
        //
        // The wiki tells people to prefer a typed connection - `ITikCliConnection cli =
        // setup.CreateTelnetConnection()` - over a runtime Supports() check, because it turns a missing
        // feature into a compile error. A method taking ITikApiConnection or ITikCliConnection needs a double
        // it can be given, so the fake implements every facet and every composite. It is not claiming to BE an
        // API or a CLI connection - a double stands in for whatever the code under test asked for, and the
        // capability set (Capabilities, set per test with WithCapabilitiesOf or WithCapabilities) is still the thing
        // that answers "can it". The settings below are recorded whatever the flags say: TikConnectionSetup writes them
        // on every open, and a setting is not a use of the feature.

        /// <summary>Per-command tagging. Settable; the fake does not act on it.</summary>
        public bool SendTagWithSyncCommand { get; set; } = true;

        /// <summary>TLS option. Settable so a test can assert configuration; no TLS is involved.</summary>
        public bool AllowInvalidCertificate { get; set; }

        /// <summary>TLS option. Settable so a test can assert configuration; no TLS is involved.</summary>
        public RemoteCertificateValidationCallback? CertificateValidationCallback { get; set; }

        /// <summary>TLS option. Settable so a test can assert configuration; no TLS is involved.</summary>
        public string? CertificateFingerprint { get; set; }

        /// <summary>What a mid-command cancel costs on a terminal. Settable; the fake has no terminal.</summary>
        public TikCancellationMode CancellationMode { get; set; } = TikCancellationMode.Cooperative;

        /// <summary>Router MAC for the MAC-layer transports. Settable; the fake reaches no router.</summary>
        public string? RouterMac { get; set; }

        /// <summary>CLI read window, refused when negative as on a CLI connection. Settable; the fake reads no terminal.</summary>
        public int CliReadPageSize
        {
            get => _cliReadPageSize;
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value),
                        "CliReadPageSize is a row count; use 0 to read each table in a single command.");
                _cliReadPageSize = value;
            }
        }

        private int _cliReadPageSize;

        /// <summary>CLI field separator, validated as on a CLI connection. Settable; the fake reads no terminal.</summary>
        public string? CliFieldSeparator
        {
            get => _cliFieldSeparator;
            set
            {
                tik4net.Cli.CliCommandBuilder.ValidateFieldSeparator(value);
                _cliFieldSeparator = value;
            }
        }

        private string? _cliFieldSeparator = TikConnectionSetup.DefaultCliFieldSeparator;

        /// <summary>Where a CLI or WinBox native connection caches the router's menu catalog. Settable; <c>null</c> by
        /// default, and the fake writes nothing there.</summary>
        public string? CatalogCachePath { get; set; }

        /// <summary>WinBox native's pre-6.43 login. Settable; the fake logs in to nothing.</summary>
        public bool AllowLegacyWinboxLogin { get; set; }

        /// <summary>
        /// Tab-completion answers this fake will give, keyed by the partial input. A test that exercises
        /// completion scripts it here; anything unscripted completes to nothing rather than throwing,
        /// because "the router offered no completion" is a real answer and not an error.
        /// </summary>
        public readonly Dictionary<string, IReadOnlyList<string>> Completions
            = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        /// <inheritdoc/>
        public IReadOnlyList<string> CompleteCli(string partialInput) => CompleteCliInternal(partialInput);

        /// <inheritdoc/>
        public string CompleteCliRaw(string partialInput)
            => string.Join(" ", CompleteCliInternal(partialInput));

        private IReadOnlyList<string> CompleteCliInternal(string partialInput)
            => Completions.TryGetValue(partialInput ?? string.Empty, out var tokens)
                ? tokens
                : new string[0];

        /// <summary>Address WinBox-native fields by their GUI label. Settable; the fake maps nothing.</summary>
        public bool UseGuiNames { get; set; }

        /// <summary>
        /// How many handlers the WinBox `.jg` catalog loaded. Zero on a real connection means silent
        /// degradation to a seed table, so a test asserting on that path can script it here.
        /// </summary>
        public int CatalogHandlerCount { get; set; }

        /// <summary>The WinBox-native path aliases set on this fake (<c>apiPath → winboxMenuPath</c>); the fake maps nothing with them.</summary>
        public IDictionary<string, string> PathAliases { get; } = new Dictionary<string, string>();

        /// <summary>The WinBox-native path overrides set on this fake (<c>apiPath → handler</c>); the fake maps nothing with them.</summary>
        public IDictionary<string, int[]> PathOverrides { get; } = new Dictionary<string, int[]>();

        /// <summary>The WinBox-native field overrides set on this fake (<c>(apiPath, apiName) → key</c>); the fake maps nothing with them.</summary>
        public IDictionary<(string ApiPath, string ApiName), int> FieldOverrides { get; } = new Dictionary<(string, string), int>();

        /// <summary>Records the alias in <see cref="PathAliases"/>, so a test can assert what code under test configured.</summary>
        public void PathAlias(string apiPath, string winboxMenuPath) => PathAliases[apiPath] = winboxMenuPath;

        /// <summary>Records the override in <see cref="PathOverrides"/>.</summary>
        public void PathOverride(string apiPath, int[] handler) => PathOverrides[apiPath] = handler;

        /// <summary>Records the override in <see cref="FieldOverrides"/>.</summary>
        public void FieldOverride(string apiPath, string apiName, int key) => FieldOverrides[(apiPath, apiName)] = key;
    }
}
