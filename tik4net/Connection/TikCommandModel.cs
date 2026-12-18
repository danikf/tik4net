using System.Collections.Generic;
using tik4net.Helpers;

namespace tik4net.Connection
{
    /// <summary>
    /// The command parameter (name/value/format) of every transport: what <c>CreateParameter</c> and
    /// <c>AddParameter</c> build, on the binary API and on <see cref="TikCommandConnectionBase"/> alike.
    /// </summary>
    internal class TikCommandParameter : ITikCommandParameter
    {
        /// <inheritdoc/>
        public string Name { get; set; }
        /// <inheritdoc/>
        public string? Value { get; set; }
        /// <inheritdoc/>
        public TikCommandParameterFormat ParameterFormat { get; set; }

        /// <exception cref="System.ArgumentException"><paramref name="name"/> is empty: no transport can send a
        /// nameless word. A bare <c>?name</c> filter has a null <paramref name="value"/>, not an empty name.</exception>
        internal TikCommandParameter(string name, string? value, TikCommandParameterFormat format = TikCommandParameterFormat.Default)
        {
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));
            Name = name;
            Value = value;
            ParameterFormat = format;
        }

        /// <summary>
        /// A login credential: its value is sent, but never rendered — <see cref="ToString"/> and every text that lists a
        /// command's parameters (an exception's <c>Message</c> and <c>ToString()</c>) show <c>***</c> instead. Set only
        /// on the login commands; a configured secret in an ordinary command is rendered like any value.
        /// </summary>
        internal bool IsSecret { get; set; }

        /// <summary>
        /// The parameters of <c>name, value, name, value, …</c>, each without a format of its own: the one pairing of
        /// <c>CreateCommandAndParameters</c> and <c>AddParameterAndValues</c>. An unpaired last name is refused, and so
        /// is an empty name, before any parameter is returned.
        /// </summary>
        /// <exception cref="System.ArgumentException">The last name has no value, or a name is empty.</exception>
        internal static ITikCommandParameter[] FromPairs(string[] namesAndValues, string argumentName)
        {
            Guard.ArgumentNotNull(namesAndValues, argumentName);
            Guard.NamesAndValuesArePaired(namesAndValues, argumentName);
            var parameters = new ITikCommandParameter[namesAndValues.Length / 2];
            for (int i = 0; i < parameters.Length; i++)
                parameters[i] = new TikCommandParameter(namesAndValues[i * 2], namesAndValues[i * 2 + 1]);
            return parameters;
        }

        /// <summary>The value as a text about the command may show it: <c>***</c> for a <see cref="IsSecret"/> parameter.</summary>
        internal static string? Shown(ITikCommandParameter parameter)
            => parameter is TikCommandParameter { IsSecret: true } ? "***" : parameter.Value;

        /// <inheritdoc/>
        public override string ToString() => $"{Name}={Shown(this)}";
    }

    /// <summary>
    /// Transport-neutral <c>!re</c> record sentence backed by a field dictionary.
    /// Produced by command connections that build records in-memory (CLI parsing, native M2 decode).
    /// </summary>
    /// <remarks>
    /// Public because it is what a transport's <c>RunPrint</c> hook returns: writing a transport means
    /// constructing these from whatever the router sent.
    /// </remarks>
    public class TikRecordSentence : ITikReSentence
    {
        private readonly Dictionary<string, string> _fields;

        /// <summary>Wraps a field dictionary as one <c>!re</c> record.</summary>
        /// <param name="fields">
        /// The record's fields, keyed by RouterOS field name. Held by reference rather than copied — the
        /// records a read produces are on a hot path — so do not modify it after handing it over.
        /// </param>
        public TikRecordSentence(Dictionary<string, string> fields)
        {
            _fields = fields;
        }

        /// <inheritdoc/>
        public IReadOnlyDictionary<string, string> Words => _fields;

        /// <summary>
        /// Replaces one field's value — for a transport correcting a spelling once it knows which menu the
        /// record came from, which is later than the parse that built it.
        /// </summary>
        internal void SetField(string fieldName, string value) => _fields[fieldName] = value;

        /// <inheritdoc/>
        public string Tag => string.Empty;

        /// <inheritdoc/>
        public string GetId() => GetResponseFieldInternal(TikSpecialProperties.Id);

        /// <inheritdoc/>
        public string GetResponseField(string fieldName) => GetResponseFieldInternal(fieldName);

        private string GetResponseFieldInternal(string fieldName)
        {
            if (_fields.TryGetValue(fieldName, out var v))
                return v;
            throw new TikSentenceException($"Missing field '{fieldName}'.", this);
        }

        /// <inheritdoc/>
        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(defaultValue))]
        public string? GetResponseFieldOrDefault(string fieldName, string? defaultValue)
            => _fields.TryGetValue(fieldName, out var v) ? v : defaultValue;

        /// <inheritdoc/>
        public bool TryGetResponseField(string fieldName, out string fieldValue)
        {
            bool found = _fields.TryGetValue(fieldName, out var v);
            fieldValue = v!; // null only when found is false; interface contract leaves the out value unspecified in that case
            return found;
        }
    }

    /// <summary>
    /// Transport-neutral <c>!done</c> sentence with an optional return value.
    /// </summary>
    internal class TikDoneSentenceResult : ITikDoneSentence
    {
        private readonly string? _ret;

        internal TikDoneSentenceResult(string? ret = null)
        {
            _ret = ret;
        }

        /// <inheritdoc/>
        public IReadOnlyDictionary<string, string> Words
        {
            get
            {
                var d = new Dictionary<string, string>();
                if (_ret != null)
                    d[TikSpecialProperties.Ret] = _ret;
                return d;
            }
        }

        /// <inheritdoc/>
        public string Tag => string.Empty;

        /// <inheritdoc/>
        public string GetResponseWord()
        {
            if (_ret == null)
                throw new TikSentenceException("No return value in !done.", this);
            return _ret;
        }

        /// <inheritdoc/>
        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(defaultValue))]
        public string? GetResponseWordOrDefault(string? defaultValue) => _ret ?? defaultValue;
    }

    /// <summary>
    /// Transport-neutral <c>!trap</c> error sentence.
    /// </summary>
    internal class TikTrapSentenceResult : ITikTrapSentence
    {
        /// <inheritdoc/>
        public string Message { get; }
        /// <inheritdoc/>
        public string CategoryCode { get; }
        /// <inheritdoc/>
        public string CategoryDescription { get; }

        /// <summary>
        /// The code and description <see cref="ITikTrapSentence"/> uses for "the router did not say which
        /// category this was", copied from the binary API's own answer.
        /// </summary>
        /// <remarks>
        /// The API transport reads <c>category</c> off the wire and falls back to <c>-1</c> /
        /// <c>category not provided</c>; the other ten transports have no category at all, so they answer
        /// the same rather than handing out a null from behind a non-nullable property. Answering
        /// differently would make a caller's error handling branch on which transport produced the trap,
        /// which is the one thing the transport-neutral sentence model exists to avoid.
        /// </remarks>
        internal const string NoCategoryCode = "-1";
        internal const string NoCategoryDescription = "category not provided";

        internal TikTrapSentenceResult(string message, string? categoryCode = null, string? categoryDescription = null,
            System.Exception? cause = null)
        {
            Message = message;
            CategoryCode = categoryCode ?? NoCategoryCode;
            CategoryDescription = categoryDescription ?? NoCategoryDescription;
            Cause = cause;
        }

        /// <summary>
        /// The exception this trap was built from (<see cref="FromException"/>), or <c>null</c> for a trap the router
        /// sent. A callback run reports it as itself rather than as a trap restating it.
        /// </summary>
        internal System.Exception? Cause { get; }

        /// <summary>
        /// Builds the trap a background monitor/async worker reports when its poll threw. The exception object
        /// itself cannot cross the callback (the contract is a trap sentence), so this is the only copy of the
        /// reason that survives — and <c>ex.Message</c> alone loses the half that says WHOSE fault it was: a
        /// router trap, a socket error and a <c>NullReferenceException</c> in our own decoder all reach the
        /// caller as an unattributed sentence (the same defect fixed in <c>ApiConnection</c>'s synthetic
        /// <c>!fatal</c>). Exceptions that already carry the router's own wording keep it verbatim; anything
        /// else is prefixed with its type and carries its inner exception.
        /// </summary>
        internal static TikTrapSentenceResult FromException(System.Exception ex)
        {
            if (ex == null) return new TikTrapSentenceResult("unknown error");
            // A trap exception's message IS the router's own wording (TikNoSuchItemException and friends all
            // derive from it) — prefixing it with a CLR type name would only obscure it.
            if (ex is TikCommandTrapException)
                return new TikTrapSentenceResult(ex.Message, cause: ex);

            string text = ex.GetType().Name + ": " + ex.Message;
            for (var inner = ex.InnerException; inner != null; inner = inner.InnerException)
                text += " -> " + inner.GetType().Name + ": " + inner.Message;
            return new TikTrapSentenceResult(text, cause: ex);
        }

        /// <inheritdoc/>
        public IReadOnlyDictionary<string, string> Words
            => new Dictionary<string, string> { ["message"] = Message ?? string.Empty };

        /// <inheritdoc/>
        public string Tag => string.Empty;
    }

    /// <summary>
    /// Lightweight descriptor passed from <see cref="TikGenericCommand"/> to the connection's
    /// CRUD hooks. Avoids exposing the full command internals to the connection.
    /// </summary>
    /// <remarks>
    /// Public because it is the argument every <c>Run*</c> hook on
    /// <see cref="TikCommandConnectionBase"/> receives: it is the whole input a transport is given.
    /// </remarks>
    public sealed class TikCommandDescriptor
    {
        /// <summary>The command path/verb, in RouterOS API form (<c>/ip/address/print</c>).</summary>
        public string CommandText { get; }

        /// <summary>The command's parameters — filters (<c>?</c>) and name/value words (<c>=</c>).</summary>
        public IList<ITikCommandParameter> Parameters { get; }

        /// <summary>
        /// When <c>true</c>, <see cref="CommandText"/> is a <b>raw</b> transport-dialect payload that must be sent
        /// verbatim, bypassing the structured CLI builder/mapper (see <c>CreateRawCommand</c> and the
        /// <see cref="TikConnectionCapability.RawCommand"/> capability). <see cref="Parameters"/> is ignored.
        /// </summary>
        public bool IsRaw { get; }

        /// <summary>
        /// Raw-mode convenience: when <c>true</c>, the transport wraps the raw payload so it materialises a
        /// machine-readable <c>as-value</c> line (CLI: <c>:put [ … as-value]</c>) before parsing. No effect when
        /// <see cref="IsRaw"/> is <c>false</c>.
        /// </summary>
        public bool WrapAsValue { get; }

        /// <summary>
        /// How tik4net's own transports read or write the entity the command is for — facts the O/R mapper takes from
        /// the entity's attributes, carried beside <see cref="Parameters"/> so that every parameter is a word for the
        /// router. <see cref="TikTransportHints.None"/> for a raw command and for a descriptor built with the public
        /// constructor.
        /// </summary>
        internal TikTransportHints Hints { get; }

        /// <summary>Creates a descriptor for one command. It carries no transport hints.</summary>
        /// <param name="commandText">The command path/verb in API form.</param>
        /// <param name="parameters">The command's parameters; may be empty, never null.</param>
        /// <param name="isRaw">See <see cref="IsRaw"/>.</param>
        /// <param name="wrapAsValue">See <see cref="WrapAsValue"/>.</param>
        public TikCommandDescriptor(string commandText, IList<ITikCommandParameter> parameters,
            bool isRaw = false, bool wrapAsValue = false)
            : this(commandText, parameters, isRaw, wrapAsValue, TikTransportHints.None)
        {
        }

        // No default for the hints: a descriptor derived from another one is built with With(...), and one with no
        // parent names TikTransportHints.None (DescriptorHintsSourceScanTests holds shipping code to that).
        internal TikCommandDescriptor(string commandText, IList<ITikCommandParameter> parameters,
            bool isRaw, bool wrapAsValue, TikTransportHints hints)
        {
            CommandText = commandText;
            Parameters = parameters;
            IsRaw = isRaw;
            WrapAsValue = wrapAsValue;
            Hints = hints ?? TikTransportHints.None;
        }

        /// <summary>
        /// This descriptor with the given parts replaced and the rest — <see cref="IsRaw"/>, <see cref="WrapAsValue"/>
        /// and the hints included — kept. The one way a descriptor is derived from another, so a rebuild cannot drop
        /// the hints.
        /// </summary>
        internal TikCommandDescriptor With(string? commandText = null, IList<ITikCommandParameter>? parameters = null,
            TikTransportHints? hints = null)
            => new TikCommandDescriptor(commandText ?? CommandText, parameters ?? Parameters, IsRaw, WrapAsValue,
                hints ?? Hints);
    }

    /// <summary>
    /// Implemented by command objects that can carry a <b>raw</b> pass-through flag (see
    /// <c>CreateRawCommand</c>). Lets the (assembly-internal) factory mark a command raw without widening the
    /// public <see cref="ITikCommand"/> surface. Transports that cannot send a string-raw payload do not
    /// implement <see cref="ITikRawSentenceConnection"/>, which the factory extends, so a raw command is never
    /// built for them.
    /// </summary>
    internal interface ITikRawCommand
    {
        /// <summary>Send <see cref="ITikCommand.CommandText"/> verbatim in the transport dialect, no builder.</summary>
        bool IsRaw { get; set; }
        /// <summary>Wrap the raw payload so it yields an <c>as-value</c> line before parsing (CLI convenience).</summary>
        bool WrapAsValue { get; set; }
    }
}
