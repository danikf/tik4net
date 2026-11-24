using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using tik4net.Connection;
using tik4net.Helpers;
using tik4net.WireTextFormats;

namespace tik4net.Objects
{
    /// <summary>
    /// Main mapper extension - extends <see cref="ITikCommand"/>.
    /// Supports Load metods - maps command results to entities.
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class TikCommandExtensions
    {
        /// <summary>
        /// Loads entity list from given command.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <returns>The loaded entities, as a list (empty when nothing matched). The read is over when this returns:
        /// enumerating the list again, or indexing it, sends nothing to the router.</returns>
        /// <seealso cref="LoadSingle{TEntity}(ITikCommand)"/>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        public static IList<TEntity> LoadList<TEntity>(this ITikCommand command)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            SetReadHints<TEntity>(command);

            var responseSentences = command.ExecuteList();

            return Materialize<TEntity>(command, responseSentences);
        }

        /// <summary>
        /// Alias to <see cref="LoadList{TEntity}(ITikCommand)"/>, ensures that result contains exactly one row.
        /// </summary>
        /// <param name="command">Command</param>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <returns>Loaded single entity.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikNoSuchItemException">Invalid item (bad id/name etc.). Mikrotik API message: 'no such item'.</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        public static TEntity LoadSingle<TEntity>(this ITikCommand command)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            SetReadHints<TEntity>(command);

            return ExactlyOneRow(command, Materialize<TEntity>(command, command.ExecuteList()));
        }

        /// <summary>
        /// Alias to <see cref="LoadList{TEntity}(ITikCommand)"/> without filter, ensures that result contains exactly one row.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="command">Command</param>
        /// <returns>Loaded single entity or null.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        public static TEntity? LoadSingleOrDefault<TEntity>(this ITikCommand command)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            SetReadHints<TEntity>(command);

            return AtMostOneRow(command, Materialize<TEntity>(command, command.ExecuteList()));
        }

        /// <summary>
        /// Calls command and reads all returned rows for given <paramref name="duration"/>.
        /// After this period calls cancel to mikrotik router and returns all loaded rows.
        /// Throws exception if any 'trap' row occurs.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="command">Tik command executed to load.</param>
        /// <param name="duration">Loading period. A negative value is zero.</param>
        /// <returns>The loaded entities, as a list (empty when nothing matched). The read is over when this returns:
        /// enumerating the list again, or indexing it, sends nothing to the router.</returns>
        /// <seealso cref="ITikCommand.ExecuteListWithDuration(TimeSpan)"/>
        /// <inheritdoc cref="LoadList{TEntity}(ITikCommand)" path="/exception"/>
        public static IList<TEntity> LoadWithDuration<TEntity>(this ITikCommand command, TimeSpan duration)
                    where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            SetReadHints<TEntity>(command);

            var responseSentences = command.ExecuteListWithDuration(duration);

            return Materialize<TEntity>(command, responseSentences);
        }

        /// <summary>
        /// Calls command and starts background reading thread. After that returns control to calling thread.
        /// All read rows are returned as callbacks (<paramref name="onLoadItemCallback"/>, <paramref name="onExceptionCallback"/>) from loading thread.
        /// REMARKS: if you want to propagate loaded values to GUI, you should use some kind of synchronization or Invoke, because 
        /// callbacks are called from non-ui thread.
        /// The running load can be terminated by <see cref="ITikCommand.Cancel"/> or <see cref="ITikCommand.CancelAndJoin()"/> call. 
        /// Command is returned as result of the method.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="command">Tik command executed to load.</param>
        /// <param name="onLoadItemCallback">Callback called for each loaded !re row</param>
        /// <param name="onExceptionCallback">Callback called when the router answers with an error (<c>!trap</c>): it receives the router's trap, classified as every command's trap is: a <see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/> or <see cref="TikAlreadyHaveSuchItemException"/> where the message says so, else a <see cref="TikCommandTrapException"/>. If <paramref name="onLoadItemCallback"/> throws, or a row cannot be read into <typeparamref name="TEntity"/>, the load is stopped as <see cref="ITikCommand.Cancel"/> stops it and this receives that exception itself (<see cref="ITikCommand.ExecuteWithCallback"/>).</param>
        /// <param name="onDoneCallback">Callback called once when the load ends without an error: after the last row, or when <see cref="ITikCommand.Cancel"/> or the caller's own <see cref="ITikConnection.Close"/> stopped it. It is not called after an error, which reaches <paramref name="onExceptionCallback"/> instead; cleanup that must run on every ending belongs in both, or after <see cref="ITikCommand.CancelAndJoin()"/> on the calling thread.</param>
        public static void LoadWithCallback<TEntity>(this ITikCommand command,
                    Action<TEntity> onLoadItemCallback,
                    Action<Exception>? onExceptionCallback = null,
                    Action? onDoneCallback = null)
                    where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            SetReadHints<TEntity>(command);
            Guard.ArgumentNotNull(onLoadItemCallback, nameof(onLoadItemCallback));

            command.ExecuteWithCallback(
                reSentence => onLoadItemCallback(MaterializeOne<TEntity>(command, reSentence)),
                trapSentence =>
                {
                    if (onExceptionCallback != null)
                        onExceptionCallback(ToException(command, trapSentence));
                },
                () =>
                {
                    if (onDoneCallback != null)
                        onDoneCallback();
                });
        }

        /// <summary>
        /// Starts asynchronous listening for changes in the entity list via the RouterOS <c>/listen</c> command.
        /// Unlike <see cref="LoadWithCallback{TEntity}(ITikCommand, Action{TEntity}, Action{Exception}, Action)"/> which uses <c>/print</c>,
        /// this method sends <c>!re</c> sentences only when the list changes — it never sends <c>!done</c>.
        /// Stop by calling <see cref="ITikCommand.Cancel"/> or <see cref="ITikCommand.CancelAndJoin()"/>.
        /// When an item is deleted the router sends <c>=.dead=yes</c>; the optional <paramref name="onDeletedCallback"/>
        /// receives the <c>.id</c> of the deleted item instead of a deserialized entity.
        /// </summary>
        /// <remarks>
        /// Rows that exist when the listen starts are not reported. The transports without server push (REST, the
        /// CLI family, WinBox native) emulate <c>/listen</c> by re-reading the table; they read it once before this
        /// call returns, so a change made after it returns is reported there too, and the call takes as long as
        /// one read of the table. A failure of that read arrives through <paramref name="onExceptionCallback"/>;
        /// the call does not throw it.
        /// </remarks>
        /// <typeparam name="TEntity">Entity type whose path was used to build the <c>/listen</c> command.</typeparam>
        /// <param name="command">Command with path ending in <c>/listen</c>.</param>
        /// <param name="onChangeCallback">Called for each changed item.</param>
        /// <param name="onDeletedCallback">Called with the deleted item's <c>.id</c> when <c>=.dead=yes</c> is received. Can be <c>null</c>.</param>
        /// <param name="onExceptionCallback">Called when a <c>!trap</c> is received, with the router's trap, classified as every command's trap is: a <see cref="TikNoSuchItemException"/>, <see cref="TikNoSuchCommandException"/> or <see cref="TikAlreadyHaveSuchItemException"/> where the message says so, else a <see cref="TikCommandTrapException"/>. If <paramref name="onChangeCallback"/> or <paramref name="onDeletedCallback"/> throws, or a row cannot be read into <typeparamref name="TEntity"/>, the listen is stopped as <see cref="ITikCommand.Cancel"/> stops it and this receives that exception itself (<see cref="ITikCommand.ExecuteWithCallback"/>).</param>
        public static void LoadListenWithCallback<TEntity>(this ITikCommand command,
            Action<TEntity> onChangeCallback,
            Action<string>? onDeletedCallback = null,
            Action<Exception>? onExceptionCallback = null)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            TikConnectionExtensions.SetHints(command, TikEntityMetadataCache.GetMetadata<TEntity>().LabelHints);
            Guard.ArgumentNotNull(onChangeCallback, nameof(onChangeCallback));

            command.ExecuteWithCallback(
                reSentence =>
                {
                    // RouterOS documents =.dead=yes but sends =.dead=true in practice — accept both
                    if (TikBoolText.IsTrue(reSentence.GetResponseFieldOrDefault(".dead", null)))
                    {
                        if (onDeletedCallback != null)
                            onDeletedCallback(reSentence.GetResponseField(TikSpecialProperties.Id));
                    }
                    else
                    {
                        onChangeCallback(MaterializeOne<TEntity>(command, reSentence));
                    }
                },
                trapSentence =>
                {
                    if (onExceptionCallback != null)
                        onExceptionCallback(ToException(command, trapSentence));
                });
        }

        // What a load's onExceptionCallback receives: the caller's own exception when the row callback (or the read of a row
        // into the entity) threw and ended the load, else the router's trap classified as every command's trap is.
        private static Exception ToException(ITikCommand command, ITikTrapSentence trap)
            => TikCallbackEnding.RowCallbackExceptionOf(trap)
               ?? TikTrapClassifier.ToException(TikTrapClassifier.Classify(trap.Message), command, trap);

        // The entity's read hints on a load command (TikEntityMetadata.ReadHints), set unconditionally: hints are a
        // function of the entity type, so a command reused for a second entity type gets that type's, and a hand-built
        // command loaded here reads over the CLI transports as connection.LoadList<TEntity>() does.
        internal static void SetReadHints<TEntity>(ITikCommand command)
            => TikConnectionExtensions.SetHints(command, TikEntityMetadataCache.GetMetadata<TEntity>().ReadHints);

        // The row-count rule of every single-row load, the command-level ones here and in
        // TikObjectsCommandAsyncExtensions as well as TikConnectionExtensions.ExactlyOne / AtMostOne, which add
        // only the change-tracker snapshot. One copy, so "no row" and "more than one" cannot mean different
        // things on different load paths.

        /// <summary>Requires exactly one row.</summary>
        internal static TEntity ExactlyOneRow<TEntity>(ITikCommand command, IList<TEntity> entities)
        {
            if (entities.Count == 0)
                throw new TikNoSuchItemException(command);
            if (entities.Count > 1)
                throw new TikCommandAmbiguousResultException(command, entities.Count);
            return entities[0];
        }

        /// <summary>Allows an empty result: the type default when nothing matched.</summary>
        internal static TEntity? AtMostOneRow<TEntity>(ITikCommand command, IList<TEntity> entities)
        {
            if (entities.Count == 0)
                return default(TEntity);
            if (entities.Count > 1)
                throw new TikCommandAmbiguousResultException(command, entities.Count);
            return entities[0];
        }

        /// <summary>
        /// Materializes a whole read and reports it to the connection's <see cref="ITikEntityDiagnostics"/>. Internal
        /// rather than private so the Task-based half of the mapper (<see cref="TikObjectsCommandAsyncExtensions"/>) reads
        /// through this same method — an async load that materialized rows its own way would be a second mapper.
        /// </summary>
        internal static List<TEntity> Materialize<TEntity>(ITikCommand command, IEnumerable<ITikReSentence> sentences)
            where TEntity : new()
        {
            var rows = sentences as IReadOnlyList<ITikReSentence> ?? sentences.ToList();
            var entities = rows.Select(sentence => CreateObject<TEntity>(sentence)).ToList();
            TikEntityDiagnosticsExtensions.Report(command, rows, entities, isComplete: true);
            return entities;
        }

        // One row of a callback or listen read: reported on its own, with no end of the read to judge "every row" by.
        private static TEntity MaterializeOne<TEntity>(ITikCommand command, ITikReSentence sentence)
            where TEntity : new()
        {
            var entity = CreateObject<TEntity>(sentence);
            TikEntityDiagnosticsExtensions.Report(command, new[] { sentence }, new[] { entity }, isComplete: false);
            return entity;
        }

        internal static TEntity CreateObject<TEntity>(ITikReSentence sentence)
            where TEntity : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();

            TEntity result = new TEntity();
            foreach (var property in metadata.Properties)
            {
                property.SetEntityValue(result, GetValueFromSentence(sentence, property, result));
            }

            return result;
        }

        private static string? GetValueFromSentence(ITikReSentence sentence, TikEntityPropertyAccessor property, object entity)
        {
            // A field RouterOS prints under another name on another version: the first name the row carries,
            // remembered so a save goes out under it (TikPropertyAttribute.AlternateNames).
            if (property.AlternateNames.Count > 0)
            {
                string? nameRead = property.NameInSentence(sentence);
                if (nameRead != null)
                {
                    if (nameRead != property.FieldName)
                        TikEntityNotes.NamesRead.Record(entity, property.FieldName, nameRead);
                    return sentence.GetResponseField(nameRead);
                }
                // None of the names: the same outcome as a missing FieldName below.
            }

            // The .id throws when the row lacks it; any other field the row lacks reads Absent.
            return property.IsMandatory
                ? sentence.GetResponseField(property.FieldName)
                : sentence.GetResponseFieldOrDefault(property.FieldName, null);
        }
    }
}