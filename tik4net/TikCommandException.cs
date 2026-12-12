using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using tik4net.Connection;
using tik4net.Helpers;

namespace tik4net
{
    /// <summary>
    /// Exception thrown if any error is returned from mikrotik router call or if any command related error occurs.
    /// </summary>
    /// <remarks>
    /// The message and <see cref="ToString"/> include the command's parameters, configured secrets among them (a failed
    /// <c>/ppp/secret/add</c> shows its <c>password=</c>): treat a logged exception like a wire trace. Only the login's
    /// own password is rendered as <c>***</c>.
    /// </remarks>
    public abstract class TikCommandException : TikConnectionException
    {
        /// <summary>
        /// Command which throws error.
        /// </summary>
        public ITikCommand Command { get; }

        /// <summary>
        /// Creates the exception for <paramref name="command"/> with the given message.
        /// </summary>
        /// <param name="command">The command that failed.</param>
        /// <param name="message">The exception message.</param>
        protected TikCommandException(ITikCommand command, string message)
            : base(message)
        {
            Command = command;
        }

        // Library-internal: only the library's own exceptions have an original to hand on.
        private protected TikCommandException(ITikCommand command, string message, Exception? innerException)
            : base(message, innerException)
        {
            Command = command;
        }

        /// <summary>
        /// Returns exception description.
        /// </summary>
        /// <returns>Exception description.</returns>
        public override string ToString()
        {
            return
                (Command?.ToString() ?? "<no command>")
                + "\nMESSAGE: " + Message
                + "\n" + base.ToString();
        }
    }

    /// <summary>Where a <see cref="TikUnknownFieldException"/> was raised.</summary>
    public enum TikUnknownFieldUse
    {
        /// <summary>A read's filter named a field the menu does not have; the read was not sent.</summary>
        Filter,

        /// <summary>
        /// An entity write carried a field the menu takes under none of its names; nothing was sent
        /// (<see cref="TikConnectionSetup.ValidateWrites"/>).
        /// </summary>
        Write,

        /// <summary>
        /// An entity write cleared a field the router can set but not clear (not in
        /// <see cref="TikMenuSchema.UnsetFields"/>: a firewall rule's <c>action</c>); nothing was sent
        /// (<see cref="TikConnectionSetup.ValidateWrites"/>).
        /// </summary>
        Unset,
    }

    /// <summary>
    /// A filter or an entity write named fields the router says the menu does not have (its own
    /// <c>/console/inspect</c>, Tab completion or WinBox catalog) — or, for <see cref="TikUnknownFieldUse.Unset"/>, fields
    /// it cannot clear — and the command was not sent. <see cref="Fields"/> names every one.
    /// </summary>
    public class TikUnknownFieldException : TikCommandException
    {
        /// <summary>The fields the menu does not have.</summary>
        public IReadOnlyList<string> Fields { get; }

        /// <summary>Whether a filter or a write named them.</summary>
        public TikUnknownFieldUse Use { get; }

        internal TikUnknownFieldException(ITikCommand command, IReadOnlyList<string> fields, TikUnknownFieldUse use)
            : base(command, use == TikUnknownFieldUse.Unset
                  ? "Unset of " + (fields.Count == 1 ? "field " : "fields ") + string.Join(", ", fields) + ", which "
                    + TikPath.Parent(command.CommandText) + " cannot clear on this router; nothing was sent."
                  : (use == TikUnknownFieldUse.Filter ? "Filter on " : "Write of ")
                    + (fields.Count == 1 ? "field " : "fields ") + string.Join(", ", fields) + ", which "
                    + TikPath.Parent(command.CommandText) + " does not have on this router; nothing was sent.")
        {
            Fields = fields;
            Use = use;
        }
    }

    /// <summary>
    /// Exception thrown if any error is returned from mikrotik router call. (!TRAP)
    /// </summary>
    /// <seealso cref="ITikTrapSentence"/>
    public class TikCommandTrapException : TikCommandException
    {
        /// <summary>
        /// Code of the error. Never null: <c>-1</c> when the router named no category, as on every trap sentence.
        /// </summary>
        /// <seealso cref="ITikTrapSentence.CategoryCode"/>
        public string Code { get; }

        /// <summary>
        /// Code description of the error. Never null: <c>category not provided</c> when the router named no category,
        /// as on every trap sentence.
        /// </summary>
        /// <seealso cref="ITikTrapSentence.CategoryDescription"/>
        public string CodeDescription { get; }

        /// <summary>
        /// .ctor <see cref="Code"/> and <see cref="CodeDescription"/> are set from <paramref name="trapSentence"/>.
        /// </summary>
        /// <param name="command">Command that throws exception.</param>
        /// <param name="trapSentence">Error=trap sentence returned from mikrotik router as response to <paramref name="command"/> call.</param>
        public TikCommandTrapException(ITikCommand command, ITikTrapSentence trapSentence)
            : base(command, trapSentence.Message)
        {
            Code = trapSentence.CategoryCode;
            CodeDescription = trapSentence.CategoryDescription;
        }

        // Library-internal: a refusal a transport makes for the router, carrying the client-side reason underneath.
        internal TikCommandTrapException(ITikCommand command, ITikTrapSentence trapSentence, Exception? innerException)
            : base(command, trapSentence.Message, innerException)
        {
            Code = trapSentence.CategoryCode;
            CodeDescription = trapSentence.CategoryDescription;
        }

        /// <summary>
        /// .ctor. <see cref="Code"/> and <see cref="CodeDescription"/> are <c>-1</c> / <c>category not provided</c>,
        /// as for a trap sentence that names no category.
        /// </summary>
        /// <param name="command">Command that throws exception.</param>
        /// <param name="message">Additional message</param>
        protected TikCommandTrapException(ITikCommand command, string message)
            : base(command, message)
        {
            Code = TikTrapSentenceResult.NoCategoryCode;
            CodeDescription = TikTrapSentenceResult.NoCategoryDescription;
        }
    }

    /// <summary>
    /// Exception thrown when invalid command is performed (invalid syntax). ('no such command' message from API)
    /// </summary>
    public class TikNoSuchCommandException : TikCommandTrapException
    {
        /// <summary>
        /// Creates the exception from the <c>!trap</c> the router returned for <paramref name="command"/>.
        /// </summary>
        /// <param name="command">The command that failed.</param>
        /// <param name="trapSentence">Error=trap sentence returned from mikrotik router as response to <paramref name="command"/> call.</param>
        public TikNoSuchCommandException(ITikCommand command, ITikTrapSentence trapSentence) : base(command, trapSentence)
        {
        }

        // Library-internal: the router's refusal restated with what the client knows about it, the original underneath.
        internal TikNoSuchCommandException(ITikCommand command, ITikTrapSentence trapSentence, Exception? innerException)
            : base(command, trapSentence, innerException)
        {
        }
    }


    /// <summary>
    /// Exception thrown when the <b>client</b> could not address an API path on the active transport — the
    /// router was never asked.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The transport that throws it is native WinBox M2, which needs a path → M2 handler mapping (from the
    /// router's <c>.jg</c> menu catalog, a <c>PathAlias</c> or a <c>PathOverride</c>) before it can send anything
    /// at all.
    /// </para>
    /// <para>
    /// It derives from <see cref="TikNoSuchCommandException"/> because the practical consequence is the same —
    /// the command cannot be run — but the <b>cause is ours, not the router's</b>. A plain
    /// <see cref="TikNoSuchCommandException"/> means the router itself refused ("no such command", e.g. a
    /// RouterOS package that is not installed); this one means our mapping does not cover the path, and the
    /// same command very likely works on the API and CLI transports. Callers that report "the router does not
    /// have this feature" must catch this type first and say something else, otherwise a gap in tik4net is
    /// reported as a fact about the router (which is how 142 unmapped-path skips hid behind "the required
    /// RouterOS package may not be installed").
    /// </para>
    /// </remarks>
    /// <seealso cref="tik4net.WinboxNative.WinboxNativeConnection.PathAlias(string, string)"/>
    public class TikPathNotMappedException : TikNoSuchCommandException
    {
        /// <summary>The API path that could not be mapped, e.g. <c>/interface/eoip</c>.</summary>
        public string ApiPath { get; }

        /// <summary>
        /// Creates the exception for <paramref name="command"/>, naming the unmapped <paramref name="apiPath"/>.
        /// </summary>
        /// <param name="command">Command that throws exception.</param>
        /// <param name="apiPath">API path the transport could not map.</param>
        /// <param name="message">Description of the gap and how to bridge it.</param>
        public TikPathNotMappedException(ITikCommand command, string apiPath, string message)
            : base(command, new TikTrapSentenceResult(message))
        {
            ApiPath = apiPath;
        }
    }

    /// <summary>
    /// Exception thrown when item with identifier was not found. ('no such item' message from API)
    /// </summary>
    public class TikNoSuchItemException : TikCommandTrapException
    {
        /// <summary>
        /// Creates the exception from the <c>!trap</c> the router returned for <paramref name="command"/>.
        /// </summary>
        /// <param name="command">The command that failed.</param>
        /// <param name="trapSentence">Error=trap sentence returned from mikrotik router as response to <paramref name="command"/> call.</param>
        public TikNoSuchItemException(ITikCommand command, ITikTrapSentence trapSentence) : base(command, trapSentence)
        {
        }

        /// <summary>
        /// Creates the exception for <paramref name="command"/> when the router returned no row, with the message <c>no such item</c>.
        /// </summary>
        public TikNoSuchItemException(ITikCommand command)
            : base(command, $"no such item\n{command}")
        {
        }
    }

    /// <summary>
    /// Exception thrown when item with identifier alraedy exists. (e.q. 'already have device with such name' or 'failure: already have such address' message from API)
    /// </summary>
    public class TikAlreadyHaveSuchItemException : TikCommandTrapException
    {
        /// <summary>
        /// Creates the exception from the <c>!trap</c> the router returned for <paramref name="command"/>.
        /// </summary>
        /// <param name="command">The command that failed.</param>
        /// <param name="trapSentence">Error=trap sentence returned from mikrotik router as response to <paramref name="command"/> call.</param>
        public TikAlreadyHaveSuchItemException(ITikCommand command, ITikTrapSentence trapSentence) : base(command, trapSentence)
        {
        }
    }   

    /// <summary>
    /// Exception thrown when the router ends the session with <c>!fatal</c>, or when the connection is lost
    /// while a command is waiting for its answer.
    /// </summary>
    /// <remarks>
    /// On the binary API a lost connection is reported this way to every command still waiting, and the
    /// message says which of three things ended it: the router or the network (<c>connection lost: …</c>),
    /// the caller closing the connection, or a fault <b>on this machine</b> — an exception on the client's own
    /// reader thread, such as an assembly that failed to load. In the last case the original exception is the
    /// <see cref="Exception.InnerException"/>, and it is where the diagnosis is.
    /// </remarks>
    public class TikCommandFatalException : TikCommandException
    {
        /// <summary>
        /// Creates the exception for <paramref name="command"/> with the message that says what ended the connection.
        /// </summary>
        /// <param name="command">The command that failed.</param>
        /// <param name="message">The exception message.</param>
        public TikCommandFatalException(ITikCommand command, string message)
            : base(command, message)
        {
        }

        internal TikCommandFatalException(ITikCommand command, string message, Exception? innerException)
            : base(command, message, innerException)
        {
        }
    }

    /// <summary>
    /// Exception thrown if command has been aborted.
    /// </summary>
    /// <remarks>
    /// A bounded read reports how it ended badly with this exception — <c>ExecuteListWithDuration(TimeSpan)</c>,
    /// <c>ExecuteListUntilDone</c>'s timeout, and the streamed reads of <c>ITikStreamingCommand</c> on
    /// net10.0. When the read was ended by the router or the network rather than by the clock, the cause is the
    /// <see cref="Exception.InnerException"/>: the router's trap, classified as every command's trap is
    /// (<see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/>, … or the base
    /// <see cref="TikCommandTrapException"/>), or a <see cref="TikCommandFatalException"/> for a lost connection. The
    /// message is the trap's or the connection's own. A timeout, a duration's normal end and a cancel carry no inner
    /// exception.
    /// <para>
    /// The rows the read had received before it was aborted are <see cref="ReceivedRows"/>, so a caller who can use a
    /// partial result catches this exception and reads them. A streamed read has handed its rows over already, and
    /// carries none.
    /// </para>
    /// </remarks>
    public class TikCommandAbortException : TikCommandException
    {
        private static readonly IReadOnlyList<ITikReSentence> NoRows = new ITikReSentence[0];

        /// <summary>
        /// Creates the exception for <paramref name="command"/> with the message the abort was reported with.
        /// </summary>
        /// <param name="command">The command that failed.</param>
        /// <param name="message">The exception message.</param>
        public TikCommandAbortException(ITikCommand command, string message)
            : base(command, message)
        {
            ReceivedRows = NoRows;
        }

        // A bounded read that a router trap or a lost connection ended carries the classified trap or the
        // TikCommandFatalException as its InnerException, and the rows it had read.
        internal TikCommandAbortException(ITikCommand command, string message, Exception? innerException,
            IEnumerable<ITikReSentence>? receivedRows = null)
            : base(command, message, innerException)
        {
            ReceivedRows = receivedRows == null ? NoRows : new List<ITikReSentence>(receivedRows).AsReadOnly();
        }

        /// <summary>
        /// The rows the read received before it was aborted, in the order they came; empty when there were none, and for
        /// a streamed read, which has handed them over already.
        /// </summary>
        public IReadOnlyList<ITikReSentence> ReceivedRows { get; }
    }

    /// <summary>
    /// Thrown when an <c>add</c> reached the router but its new <c>.id</c> could not be read back.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The row has very likely been created.</b> That is what separates this from an add that failed: the
    /// router did not refuse anything — it answered, and the answer did not contain an id. Every transport throws
    /// it for that answer, from <c>ExecuteScalar</c> and <c>ExecuteScalarOrDefault</c> alike. It is seen on the CLI
    /// transports, where the response is an unframed byte stream terminated by a stable prompt, so a reply that
    /// arrives after the read has settled is lost rather than delayed, and the row it describes stays on the
    /// router with nothing referring to it.
    /// </para>
    /// <para>
    /// It is an exception rather than an add that returns an empty id: an entity with no
    /// <see cref="TikSpecialProperties.Id"/> gives the caller's own cleanup nothing to delete, and the row
    /// survives the process that made it. A caller that catches this should <b>look the row up by a field it
    /// set</b> (a name or a comment it chose) rather than assume nothing happened — retrying the add blindly
    /// creates a second row.
    /// </para>
    /// <para>
    /// The message carries what the router actually said, because the difference between "nothing arrived"
    /// and "something arrived that was not an id" is the whole diagnosis.
    /// </para>
    /// </remarks>
    public class TikAddIdNotReadException : TikCommandUnexpectedResponseException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TikAddIdNotReadException"/> class.
        /// </summary>
        /// <param name="message">The exception message.</param>
        /// <param name="command">The add command that was sent.</param>
        /// <param name="response">What the router answered.</param>
        public TikAddIdNotReadException(string message, ITikCommand command, ITikSentence response)
            : base(message, command, response)
        {
        }
    }

    /// <summary>
    /// Exception thrown if command returns unexpected error/fault.
    /// </summary>
    public class TikCommandUnexpectedResponseException : TikCommandException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TikCommandUnexpectedResponseException"/> class.
        /// </summary>
        /// <param name="message">The exception message.</param>
        /// <param name="command">The command sent to target.</param>
        /// <param name="response">The response from target.</param>
        public TikCommandUnexpectedResponseException(string message, ITikCommand command, ITikSentence response)
            : base(command, FormatMessage(message, command, new ITikSentence[] { response }))
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="TikCommandUnexpectedResponseException"/> class.
        /// </summary>
        /// <param name="message">The exception message.</param>
        /// <param name="command">The command sent to target.</param>
        /// <param name="responseList">The response from target.</param>
        public TikCommandUnexpectedResponseException(string message, ITikCommand command, IEnumerable<ITikSentence> responseList)
            : base(command, FormatMessage(message, command, responseList))
        {
        }

        private static string FormatMessage(string message, ITikCommand command, IEnumerable<ITikSentence> responseList)
        {
            Guard.ArgumentNotNull(message, nameof(message));
            StringBuilder result = new StringBuilder();
            result.AppendLine(message);
            if (command != null)
            {
                result.AppendLine("  COMMAND: " + command.CommandText);
                foreach (ITikCommandParameter param in command.Parameters)
                {
                    result.AppendLine("    " + param.ToString() + "    Format: " + param.ParameterFormat);
                }
            }

            if (responseList != null)
            {
                result.AppendLine("  RESPONSE:");
                foreach (ITikSentence sentence in responseList)
                {
                    result.AppendLine("    " + sentence.ToString());
                }
            }

            return result.ToString();
        }
    }

    /// <summary>
    /// Exception thrown when a value was requested (<see cref="ITikCommand.ExecuteScalar()"/>) from a command
    /// that the router accepted <b>without returning anything</b>. This is not an error reported by the router —
    /// it means the command produced no output at all, which is exactly what a successful write
    /// (<c>set</c>/<c>unset</c>/<c>remove</c>/<c>enable</c>/<c>comment</c>/…) does on every transport.
    /// <para>
    /// Use <see cref="ITikCommand.ExecuteNonQuery()"/> for commands that return nothing, or
    /// <see cref="ITikCommand.ExecuteScalarOrDefault()"/> when a value is optional.
    /// </para>
    /// <para>
    /// Distinct from <see cref="TikNoSuchItemException"/> ("no such item"): nothing is missing here. The
    /// item exists and the command succeeded — it simply had no value to return.
    /// </para>
    /// </summary>
    public class TikCommandEmptyResponseException : TikCommandException
    {
        /// <summary>
        /// Creates the exception for <paramref name="command"/>, appending the command to <paramref name="message"/>.
        /// </summary>
        /// <param name="command">Command that throws exception.</param>
        /// <param name="message">Description of what was expected and what the router returned instead.</param>
        public TikCommandEmptyResponseException(ITikCommand command, string message)
            : base(command, $"{message}\n{command}")
        {
        }
    }

    /// <summary>
    /// Exception thrown when exactly one item is expected but more than one was returned.
    /// </summary>
    public class TikCommandAmbiguousResultException : TikCommandException
    {
        /// <summary>
        /// Creates the exception for <paramref name="command"/> when more than one row was returned.
        /// </summary>
        public TikCommandAmbiguousResultException(ITikCommand command)
            : base(command, $"only one response item expected\n{command}")
        {
        }

        /// <summary>
        /// Creates the exception for <paramref name="command"/>, giving the number of rows returned.
        /// </summary>
        public TikCommandAmbiguousResultException(ITikCommand command, int ambiguousItemsCnt)
            : base(command, $"only one response item expected, returned {ambiguousItemsCnt} items\n{command}")
        {
        }
    }
}
