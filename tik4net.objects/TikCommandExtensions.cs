using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        /// Runs the command as a monitor and passes each row to <paramref name="onLoadItemCallback"/> as an entity, as it
        /// arrives: the typed form of <see cref="ITikCommand.ExecuteWithCallbackAsync"/>. The returned task ends when the
        /// load does; <paramref name="cancellationToken"/> stops it.
        /// </summary>
        /// <remarks>
        /// The callback runs on the transport's thread, not the caller's. The task ends as
        /// <see cref="ITikCommand.ExecuteWithCallbackAsync"/>'s does: completed after the last row; cancelled by the token;
        /// faulted with the router's error, classified as every read throws it, with <see cref="TikCommandFatalException"/>
        /// for a lost connection, or with the exception itself when <paramref name="onLoadItemCallback"/> threw or a row
        /// could not be read into <typeparamref name="TEntity"/>.
        /// </remarks>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="command">Tik command executed to load.</param>
        /// <param name="onLoadItemCallback">Called for each loaded row.</param>
        /// <param name="cancellationToken">Stops the load.</param>
        /// <returns>A task that ends when the load has ended.</returns>
        public static Task LoadWithCallbackAsync<TEntity>(this ITikCommand command,
                    Action<TEntity> onLoadItemCallback,
                    CancellationToken cancellationToken = default)
                    where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            SetReadHints<TEntity>(command);
            Guard.ArgumentNotNull(onLoadItemCallback, nameof(onLoadItemCallback));

            return command.ExecuteWithCallbackAsync(
                reSentence => onLoadItemCallback(MaterializeOne<TEntity>(command, reSentence)), cancellationToken);
        }

        /// <summary>
        /// Listens for changes in the entity list via the RouterOS <c>/listen</c> command until
        /// <paramref name="cancellationToken"/> stops it. Unlike
        /// <see cref="LoadWithCallbackAsync{TEntity}(ITikCommand, Action{TEntity}, CancellationToken)"/>, which uses
        /// <c>/print</c>, this method gets a row only when the list changes — it never ends by itself.
        /// When an item is deleted the router sends <c>=.dead=yes</c>; the optional <paramref name="onDeletedCallback"/>
        /// receives the <c>.id</c> of the deleted item instead of a deserialized entity.
        /// </summary>
        /// <remarks>
        /// Rows that exist when the listen starts are not reported. The transports without server push (REST, the
        /// CLI family, WinBox native) emulate <c>/listen</c> by re-reading the table; they read it once before this
        /// call returns, so a change made after it returns is reported there too, and the call takes as long as
        /// one read of the table. A failure of that read faults the returned task; the call does not throw it. The task
        /// ends as <see cref="LoadWithCallbackAsync{TEntity}(ITikCommand, Action{TEntity}, CancellationToken)"/>'s does.
        /// </remarks>
        /// <typeparam name="TEntity">Entity type whose path was used to build the <c>/listen</c> command.</typeparam>
        /// <param name="command">Command with path ending in <c>/listen</c>.</param>
        /// <param name="onChangeCallback">Called for each changed item.</param>
        /// <param name="onDeletedCallback">Called with the deleted item's <c>.id</c> when <c>=.dead=yes</c> is received. Can be <c>null</c>.</param>
        /// <param name="cancellationToken">Stops the listen.</param>
        /// <returns>A task that ends when the listen has ended.</returns>
        public static Task LoadListenWithCallbackAsync<TEntity>(this ITikCommand command,
            Action<TEntity> onChangeCallback,
            Action<string>? onDeletedCallback = null,
            CancellationToken cancellationToken = default)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(command, nameof(command));
            TikConnectionExtensions.SetHints(command, TikEntityMetadataCache.GetMetadata<TEntity>().LabelHints);
            Guard.ArgumentNotNull(onChangeCallback, nameof(onChangeCallback));

            return command.ExecuteWithCallbackAsync(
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
                }, cancellationToken);
        }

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