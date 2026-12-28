using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;
using tik4net.Objects.Tracking;
using tik4net.Helpers;

namespace tik4net.Objects
{
    /// <summary>
    /// Main mapper extension - extends <see cref="ITikConnection"/>.
    /// Supports CRUD and move functions.
    /// <para>
    /// <list type="bullet">
    /// <listheader>Load:</listheader>
    /// <item><see cref="LoadAll{TEntity}(ITikConnection)"/></item>
    /// <item><see cref="LoadById"/></item>
    /// <item><see cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])"/></item>
    /// <item><see cref="LoadWithDuration"/></item>
    /// <item><see cref="LoadWithCallbackAsync{TEntity}"/></item>
    /// <item><see cref="LoadListenWithCallbackAsync{TEntity}"/></item>
    /// </list>
    /// </para>
    /// 
    /// <para>
    /// <list type="bullet">
    /// <listheader>Save:</listheader>
    /// <item><see cref="Save"/> (Insert/Update)</item>
    /// <item><see cref="SaveListDifferences"/> (Insert/Update/Delete)</item>
    /// </list>
    /// </para>
    /// 
    /// <para>
    /// <list type="bullet">
    /// <listheader>Delete:</listheader>
    /// <item><see cref="Delete"/></item>
    /// </list>
    /// </para>
    /// 
    /// <para>
    /// <list type="bullet">
    /// <listheader>Move:</listheader>
    /// <item><see cref="Move"/></item>
    /// <item><see cref="MoveToEnd"/></item>
    /// </list>
    /// </para>
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static partial class TikConnectionExtensions
    {
        /// <summary>
        /// Alias to <see cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])"/> without filter.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <returns>The loaded entities, as a list (empty when nothing matched). The read is over when this returns:
        /// enumerating the list again, or indexing it, sends nothing to the router.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        public static IList<TEntity> LoadAll<TEntity>(this ITikConnection connection)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadListInternal<TEntity>(connection, Array.Empty<ITikCommandParameter>());
        }

        /// <summary>
        /// Loads every row with only the fields <paramref name="fields"/> name:
        /// <c>connection.LoadAll&lt;FirewallAddressList&gt;(x =&gt; x.List, x =&gt; x.Address)</c>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="fields">The fields to load, each a property of the entity itself. None loads the whole row.</param>
        /// <returns>The loaded entities, as a list (empty when the menu has no rows).</returns>
        /// <remarks>
        /// <para>
        /// A property that was not chosen is <see cref="TikFieldState.Absent"/>, the same as one the router did not print. The
        /// <c>.id</c> is always loaded, so the row can be changed, saved and deleted: a <c>Save</c> sends the fields you
        /// changed, chosen or not, and leaves the others as they are on the router. Two kinds of field have to be among the
        /// chosen ones to be saved, and are refused otherwise, as the router's <c>set</c> keeps members it is not told about:
        /// a firewall rule's <c>tcp-flags</c> and a user group's <c>policy</c>.
        /// </para>
        /// <para>
        /// The binary API and REST send the list to the router (<c>.proplist</c>), so only the chosen fields travel. The CLI
        /// transports and WinBox native read the whole row and drop the rest; the result is the same. So does a read of an
        /// entity without an <c>.id</c>. RouterOS 6 drops every field after the first one it does not have; the load notices
        /// and reads the rows once more, whole.
        /// </para>
        /// <para>
        /// Do not use such rows as the expected ones of a <see cref="TikListMerge{TEntity}"/> that compares a field they were
        /// not loaded with: an absent expected value unsets the field.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="fields"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">One of <paramref name="fields"/> is not a mapped property of the entity
        /// (<c>x =&gt; x.Name.Value</c>, <c>x =&gt; x</c>); nothing was sent.</exception>
        /// <inheritdoc cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static IList<TEntity> LoadAll<TEntity>(this ITikConnection connection, params Expression<Func<TEntity, object?>>[] fields)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadFieldsInternal<TEntity>(connection, Array.Empty<ITikCommandParameter>(), TikFieldSelection.Of(fields));
        }

        /// <summary>
        /// Alias to <see cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])"/> optionally with filter, ensures that result contains exactly one row.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filterParameters">Optional list of filter parameters (interpreted as connected with AND)</param>
        /// <returns>Loaded single entity.</returns>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikNoSuchItemException">Invalid item (bad id/name etc.). Mikrotik API message: 'no such item'.</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        public static TEntity LoadSingle<TEntity>(this ITikConnection connection, params ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadSingleInternal<TEntity>(connection, filterParameters);
        }

        internal static TEntity LoadSingleInternal<TEntity>(ITikConnection connection, ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection, filterParameters);
            var entities = command.LoadList<TEntity>();

            return ExactlyOne(connection, command, entities, metadata);
        }

        /// <summary>
        /// Alias to <see cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])"/>, optionally filtered; returns the one row,
        /// or the type default when nothing matched.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filterParameters">Optional list of filter parameters (interpreted as connected with AND)</param>
        /// <returns>The loaded entity, or the type default when nothing matched.</returns>
        /// <inheritdoc cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static TEntity? LoadSingleOrDefault<TEntity>(this ITikConnection connection, params ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadSingleOrDefaultInternal<TEntity>(connection, filterParameters);
        }

        internal static TEntity? LoadSingleOrDefaultInternal<TEntity>(ITikConnection connection, ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection, filterParameters);
            var entities = command.LoadList<TEntity>();

            return AtMostOne(connection, command, entities, metadata);
        }

        /// <summary>
        /// Loads entity with specified id. Throws <see cref="TikNoSuchItemException"/> when no row matches.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="id">Entity id.</param>
        /// <returns>The loaded entity.</returns>
        /// <inheritdoc cref="LoadSingle{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static TEntity LoadById<TEntity>(this ITikConnection connection, string id)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadByIdInternal<TEntity>(connection, id);
        }

        internal static TEntity LoadByIdInternal<TEntity>(ITikConnection connection, string id)
            where TEntity : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection, connection.CreateParameter(TikSpecialProperties.Id, id));
            var candidates = command.LoadList<TEntity>();

            return ExactlyOne(connection, command, candidates, metadata);
        }

        /// <summary>
        /// Loads entity with specified name. Throws <see cref="TikNoSuchItemException"/> when no row matches.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="name">Entity name.</param>
        /// <returns>The loaded entity.</returns>
        /// <remarks>For a row that may not exist, <c>LoadSingleOrDefault(x =&gt; x.Name == name)</c> returns <c>null</c>
        /// instead of throwing: <see cref="LoadSingleOrDefault{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.</remarks>
        /// <inheritdoc cref="LoadSingle{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static TEntity LoadByName<TEntity>(this ITikConnection connection, string name)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection, connection.CreateParameter("name", name));
            var candidates = command.LoadList<TEntity>();

            return ExactlyOne(connection, command, candidates, metadata);
        }

        /// <summary>
        /// Loads entity list. Could be filtered with <paramref name="filterParameters"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filterParameters">Optional list of filter parameters (interpreted as connected with AND)</param>
        /// <returns>The loaded entities, as a list (empty when nothing matched). The read is over when this returns:
        /// enumerating the list again, or indexing it, sends nothing to the router.</returns>
        /// <seealso cref="TikCommandExtensions.LoadList{TEntity}(ITikCommand)"/>
        /// <exception cref="InvalidOperationException">Connection or command text not set. Command is already running. Connection is not opened. Invalid response from API.</exception>
        /// <exception cref="TikCommandTrapException">!trap returned from API call.</exception>
        /// <exception cref="TikCommandFatalException">!fatal returned from API call.</exception>
        /// <exception cref="TikCommandUnexpectedResponseException">Unexpected response from mikrotik (multiple returned rows, missing !done row etc.)</exception>
        /// <exception cref="TikNoSuchCommandException">Invalid mikrotik command (syntax error). Mikrotik API message: 'no such command'</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        public static IList<TEntity> LoadList<TEntity>(this ITikConnection connection, params ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadListInternal<TEntity>(connection, filterParameters);
        }

        internal static IList<TEntity> LoadListInternal<TEntity>(ITikConnection connection, ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection, filterParameters);
            var entities = command.LoadList<TEntity>();
            RegisterSnapshots(connection, entities, metadata, command);
            return entities;
        }

        /// <summary>
        /// Loads the rows <paramref name="filter"/> selects, filtered on the router.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The rows to load, as comparisons of the row's fields with values:
        /// <c>x =&gt; x.List == "blocked" &amp;&amp; x.Disabled == false</c>.</param>
        /// <returns>The loaded entities, as a list (empty when nothing matched).</returns>
        /// <remarks>
        /// <para>
        /// The filter is translated into the router's query and <b>the router does the filtering</b>: only the rows it
        /// selects come back, and the answer is the one the same lambda gives over the loaded rows. A field is compared with
        /// a value — <c>==</c>, <c>!=</c>, <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c> — the value spelled as a save
        /// writes it (an enum's router word, a bool's <c>yes</c>/<c>no</c>); <c>== null</c> asks for the rows without a
        /// value, <c>!= null</c> and <c>x.Field.IsPresent</c> for those with one, and <c>x.Field.State ==
        /// TikFieldState.Absent</c> is <c>== null</c>. Comparisons are joined by <c>&amp;&amp;</c>, <c>||</c> and <c>!</c>.
        /// </para>
        /// <para>
        /// A part that does not read the row — a captured variable, <c>name == null</c> — is evaluated first, in C#'s order,
        /// and folded: <c>x =&gt; name == null || x.Name == name</c> sends no filter or <c>?name=…</c>. A filter that folds to
        /// <c>false</c> still makes the one call and returns no row.
        /// </para>
        /// <para>
        /// Anything else is refused with <see cref="ArgumentException"/> before a word is sent: a method call such as
        /// <c>StartsWith</c> (the router cannot match a prefix or a pattern), <c>.Value</c>, two fields compared, a list
        /// field, an ordering (<c>&lt;</c>, <c>&gt;</c>, …) of a text, a bool, an enum or a <see cref="TikRatePair"/>. Put
        /// those in a LINQ <c>Where</c> after the load, which runs in your program:
        /// <c>LoadList&lt;T&gt;(x =&gt; x.List == "a").Where(x =&gt; x.Comment.Value?.StartsWith("b") == true)</c>.
        /// </para>
        /// <para>
        /// So is any filter on a menu with one row (<c>/system/resource</c>) and on a command (<c>/ping</c>, a monitor): RouterOS
        /// does not filter those. Load the row, or run the command, and compare in your program.
        /// </para>
        /// <para>
        /// Durations, rates, numbers and dates are ordered by their value. RouterOS 6 orders its dates by their text, so there
        /// <c>&lt;</c> and <c>&gt;</c> of a date belong in a <c>Where</c> too; <c>==</c> works on both.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="filter"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router.</exception>
        /// <inheritdoc cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static IList<TEntity> LoadList<TEntity>(this ITikConnection connection, Expression<Func<TEntity, bool>> filter)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadListInternal<TEntity>(connection, TikFilterTranslator.Translate(connection, filter));
        }

        /// <summary>
        /// Loads the rows <paramref name="filter"/> selects, filtered on the router, with only the fields <paramref name="fields"/>
        /// name: <c>connection.LoadList&lt;FirewallAddressList&gt;(x =&gt; x.List == "blocked", x =&gt; x.Address)</c>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The rows to load, as comparisons of the row's fields with values. It may read a field that is
        /// not among <paramref name="fields"/>.</param>
        /// <param name="fields">The fields to load, each a property of the entity itself. None loads the whole row.</param>
        /// <returns>The loaded entities, as a list (empty when nothing matched).</returns>
        /// <remarks>
        /// What a filter may say: <see cref="LoadList{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>. What a choice of
        /// fields does: <see cref="LoadAll{TEntity}(ITikConnection, Expression{Func{TEntity, object}}[])"/>.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="filter"/> or
        /// <paramref name="fields"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router, or one of
        /// <paramref name="fields"/> is not a mapped property of the entity; nothing was sent.</exception>
        /// <inheritdoc cref="LoadList{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static IList<TEntity> LoadList<TEntity>(this ITikConnection connection, Expression<Func<TEntity, bool>> filter,
            params Expression<Func<TEntity, object?>>[] fields)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadFieldsInternal<TEntity>(connection, TikFilterTranslator.Translate(connection, filter), TikFieldSelection.Of(fields));
        }

        // A load of chosen fields. The command that carries the choice also describes the rows to the diagnostics and the
        // change tracker when they had to be read whole (TikFieldSelection says when).
        private static IList<TEntity> LoadFieldsInternal<TEntity>(ITikConnection connection, ITikCommandParameter[] filterParameters,
            TikFieldSelection? selection)
            where TEntity : new()
        {
            if (selection == null)
                return LoadListInternal<TEntity>(connection, filterParameters);

            var command = CreateLoadCommandWithFilter<TEntity>(connection, selection.AddTo(connection, filterParameters));
            IEnumerable<ITikReSentence>? rows = selection.CanBeSent ? command.ExecuteList().ToList() : null;
            if (rows == null || TikFieldSelection.IsCutShort(rows))
                rows = selection.Trim(CreateLoadCommandWithFilter<TEntity>(connection, filterParameters).ExecuteList());

            var entities = TikCommandExtensions.Materialize<TEntity>(command, rows);
            RegisterSnapshots(connection, entities, TikEntityMetadataCache.GetMetadata<TEntity>(), command);
            return entities;
        }

        /// <summary>
        /// Loads the one row <paramref name="filter"/> selects, filtered on the router. Throws <see cref="TikNoSuchItemException"/>
        /// when no row matches.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The row to load, as comparisons of the row's fields with values.</param>
        /// <returns>The loaded entity.</returns>
        /// <remarks>What a filter may say: <see cref="LoadList{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.</remarks>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="filter"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router.</exception>
        /// <inheritdoc cref="LoadSingle{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static TEntity LoadSingle<TEntity>(this ITikConnection connection, Expression<Func<TEntity, bool>> filter)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadSingleInternal<TEntity>(connection, TikFilterTranslator.Translate(connection, filter));
        }

        /// <summary>
        /// Loads the row <paramref name="filter"/> selects, filtered on the router, or the type default when no row matches.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The row to load, as comparisons of the row's fields with values.</param>
        /// <returns>The loaded entity, or the type default when nothing matched.</returns>
        /// <remarks>What a filter may say: <see cref="LoadList{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.</remarks>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="filter"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router.</exception>
        /// <inheritdoc cref="LoadSingleOrDefault{TEntity}(ITikConnection, ITikCommandParameter[])" path="/exception"/>
        public static TEntity? LoadSingleOrDefault<TEntity>(this ITikConnection connection, Expression<Func<TEntity, bool>> filter)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadSingleOrDefaultInternal<TEntity>(connection, TikFilterTranslator.Translate(connection, filter));
        }

        /// <summary>
        /// Calls command and reads all returned rows for given <paramref name="duration"/>.
        /// After this period calls cancel to mikrotik router and returns all loaded rows.
        /// Throws exception if any 'trap' row occurs.
        /// Rows are tracked like any loaded entity, so <c>Save</c> sends only what changed.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="duration">Loading period. A negative value is zero.</param>
        /// <param name="parameters">Optional list of filters/parameters (interpreted as connected with AND)</param>
        /// <returns>The loaded entities, as a list (empty when nothing matched). The read is over when this returns:
        /// enumerating the list again, or indexing it, sends nothing to the router.</returns>
        /// <seealso cref="TikCommandExtensions.LoadWithDuration{TEntity}(ITikCommand, TimeSpan)"/>
        /// <inheritdoc cref="LoadAll{TEntity}(ITikConnection)" path="/exception"/>
        public static IList<TEntity> LoadWithDuration<TEntity>(this ITikConnection connection, TimeSpan duration, params ITikCommandParameter[] parameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection, parameters);
            var entities = command.LoadWithDuration<TEntity>(duration);
            RegisterSnapshots(connection, entities, metadata, command);
            return entities;
        }

        /// <summary>
        /// Loads <typeparamref name="TEntity"/> rows as a monitor, passing each to <paramref name="onLoadItemCallback"/> as
        /// it arrives, until the load ends or <paramref name="cancellationToken"/> stops it. Each entity is tracked as any
        /// loaded entity, so a later <c>Save</c> sends only what changed.
        /// </summary>
        /// <remarks>
        /// The command-level <see cref="TikCommandExtensions.LoadWithCallbackAsync{TEntity}(ITikCommand, Action{TEntity}, CancellationToken)"/>
        /// over the entity's <c>print</c> with <paramref name="parameters"/> as filters (connected with AND); the task
        /// ends as its does. The callback runs on the transport's thread, not the caller's.
        /// </remarks>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="onLoadItemCallback">Called for each loaded row.</param>
        /// <param name="cancellationToken">Stops the load.</param>
        /// <param name="parameters">Optional list of filters/parameters (interpreted as connected with AND)</param>
        /// <returns>A task that ends when the load has ended.</returns>
        public static Task LoadWithCallbackAsync<TEntity>(this ITikConnection connection,
            Action<TEntity> onLoadItemCallback, CancellationToken cancellationToken = default,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(onLoadItemCallback, nameof(onLoadItemCallback));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection, parameters);
            var tracker = TikChangeTracker.For(connection);
            var trackedFields = GetProplistFields(command, metadata);

            return command.LoadWithCallbackAsync<TEntity>(
                entity => {
                    tracker.TakeSnapshot(entity, metadata, trackedFields);
                    onLoadItemCallback(entity);
                },
                cancellationToken);
        }

        /// <summary>
        /// Listens for real-time changes in the entity list until <paramref name="cancellationToken"/> stops it.
        /// Builds a <c>/listen</c> command from the entity's API path and runs it via
        /// <see cref="TikCommandExtensions.LoadListenWithCallbackAsync{TEntity}(ITikCommand, Action{TEntity}, Action{string}, CancellationToken)"/>.
        /// The command gets a row whenever an item is added, changed, or removed; it never ends by itself.
        /// </summary>
        /// <remarks>
        /// Rows that exist when the listen starts are not reported. The transports without server push (REST, the
        /// CLI family, WinBox native) emulate <c>/listen</c> by re-reading the table; they read it once before this
        /// call returns, so a change made after it returns is reported there too, and the call takes as long as
        /// one read of the table. A failure of that read faults the returned task; the call does not throw it.
        /// </remarks>
        /// <typeparam name="TEntity">Entity type to listen to (must have a <c>[TikEntity]</c> attribute).</typeparam>
        /// <param name="connection">Active connection.</param>
        /// <param name="onChangeCallback">Called for each changed or added item.</param>
        /// <param name="onDeletedCallback">Called with the <c>.id</c> of a deleted item. Can be <c>null</c>.</param>
        /// <param name="cancellationToken">Stops the listen.</param>
        /// <param name="parameters">Optional query filters applied to the listen command.</param>
        /// <returns>A task that ends when the listen has ended.</returns>
        public static Task LoadListenWithCallbackAsync<TEntity>(this ITikConnection connection,
            Action<TEntity> onChangeCallback,
            Action<string>? onDeletedCallback = null,
            CancellationToken cancellationToken = default,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(onChangeCallback, nameof(onChangeCallback));

            var command = CreateListenCommandWithFilter<TEntity>(connection, parameters);
            return command.LoadListenWithCallbackAsync<TEntity>(onChangeCallback, onDeletedCallback, cancellationToken);
        }

        internal static ITikCommand CreateListenCommandWithFilter<TEntity>(ITikConnection connection, params ITikCommandParameter[] parameters)
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            ITikCommand command = connection.CreateCommand(metadata.EntityPath + "/listen", metadata.LoadDefaultParameterFormat);
            SetHints(command, metadata.LabelHints);

            if (parameters != null)
            {
                foreach (ITikCommandParameter param in parameters)
                    command.Parameters.Add(param);
            }

            return command;
        }

        // ── Shared between the synchronous loads above and their Task-based twins ──────────────────
        //
        // internal, not private: TikConnectionAsyncExtensions calls exactly these. What differs between a
        // Load and a LoadAsync is one await — everything around it (how many rows are acceptable, which
        // exception says so, and the change-tracker snapshot that makes a later Save able to send only what
        // changed) has to stay identical, and the only way to be sure of that is for there to be one copy.

        /// <summary>Requires exactly one row, and snapshots it for the change tracker.</summary>
        internal static TEntity ExactlyOne<TEntity>(ITikConnection connection, ITikCommand command,
            IList<TEntity> entities, TikEntityMetadata metadata)
        {
            var entity = TikCommandExtensions.ExactlyOneRow(command, entities);
            TikChangeTracker.For(connection).TakeSnapshot(entity, metadata, GetProplistFields(command, metadata));
            return entity;
        }

        /// <summary>Allows an empty result, and snapshots the row when there is one.</summary>
        internal static TEntity? AtMostOne<TEntity>(ITikConnection connection, ITikCommand command,
            IList<TEntity> entities, TikEntityMetadata metadata)
        {
            var entity = TikCommandExtensions.AtMostOneRow(command, entities);
            if (entities.Count == 1)
                TikChangeTracker.For(connection).TakeSnapshot(entity, metadata, GetProplistFields(command, metadata));
            return entity;
        }

        /// <summary>
        /// Registers snapshots for a batch of freshly loaded entities.
        /// </summary>
        internal static void RegisterSnapshots<TEntity>(ITikConnection connection, IList<TEntity> entities,
            TikEntityMetadata metadata, ITikCommand command)
        {
            var tracker = TikChangeTracker.For(connection);
            var trackedFields = GetProplistFields(command, metadata);
            foreach (var entity in entities)
                tracker.TakeSnapshot(entity, metadata, trackedFields);
        }

        /// <summary>
        /// Returns the set of field names that were sent as <c>.proplist</c> in the command,
        /// or <c>null</c> when the load was a full load (no proplist, or proplist covers all fields).
        /// </summary>
        private static IEnumerable<string>? GetProplistFields(ITikCommand command, TikEntityMetadata metadata)
        {
            var proplistParam = command.Parameters
                .FirstOrDefault(p => p.Name == TikSpecialProperties.Proplist);
            if (proplistParam == null)
                return null;

            var fields = new HashSet<string>(
                proplistParam.Value!.Split(','),   // a .proplist parameter always carries its field list; only a bare '?name' filter has a null Value
                StringComparer.OrdinalIgnoreCase);

            // IncludeProplist=true sends all entity fields — treat as full load
            bool isFullLoad = metadata.Properties.All(p => fields.Contains(p.FieldName));
            return isFullLoad ? null : (IEnumerable<string>)fields;
        }

        // The entity's transport hints (TikEntityMetadata.ReadHints / LabelHints) on a command of tik4net's own: what the
        // CLI transports and WinBox native need to read or write the entity, beside the command's words. A command that
        // carries none — the binary API's, which needs none, or a caller's own — is left as it is.
        internal static void SetHints(ITikCommand command, TikTransportHints hints)
        {
            if (command is ITikTransportHintsCommand carrier)
                carrier.Hints = hints;
        }

        // The rows of the entity's full load as the transport sent them, read with the entity's hints adjusted: what
        // TikEntityTransportCheck (tik4net.testing) uses to measure which option a field needs, and to look for a field
        // read under another name. Nothing is materialized, tracked or reported to a diagnostics sink.
        internal static IList<ITikReSentence> LoadSentencesWithHints<TEntity>(ITikConnection connection,
            Func<TikTransportHints, TikTransportHints> adjustHints)
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = CreateLoadCommandWithFilter<TEntity>(connection);
            SetHints(command, adjustHints(metadata.ReadHints));
            return command.ExecuteList().ToList();
        }

        internal static ITikCommand CreateLoadCommandWithFilter<TEntity> (ITikConnection connection, params ITikCommandParameter[] parameters)
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();

            ITikCommand command = connection.CreateCommand(metadata.EntityPath + metadata.LoadCommand, metadata.LoadDefaultParameterFormat);

            // =detail=, for an entity that still sets the obsolete option
#pragma warning disable CS0618
            if (metadata.IncludeDetails)
                command.AddParameter("detail", "", TikCommandParameterFormat.NameValue);
#pragma warning restore CS0618
            // How tik4net's own transports read the entity (the CLI's stats merge, :serialize, show-sensitive and flag
            // fields; WinBox native's labels): beside the words, never one of them.
            SetHints(command, metadata.ReadHints);
            //.proplist
            if (metadata.IncludeProplist && parameters?.Any(p => p.Name == TikSpecialProperties.Proplist) != true)
                command.AddParameter(TikSpecialProperties.Proplist, string.Join(",", metadata.Properties
                    .SelectMany(prop => new[] { prop.FieldName }.Concat(prop.AlternateNames)).ToArray()), TikCommandParameterFormat.NameValue);
            //filter
            //parameters
            if (parameters != null)
            {
                foreach (ITikCommandParameter param in parameters)
                {
                    command.Parameters.Add(param);
                }
            }

            return command;
        }

        /// <summary>
        /// Returns the <see cref="TikChangeTracker"/> bound to this connection.
        /// The tracker is created on first access and released when the connection is GC'd.
        /// Use it for advanced diff inspection or to opt entities in/out of tracking.
        /// </summary>
        public static TikChangeTracker ChangeTracker(this ITikConnection connection)
            => TikChangeTracker.For(connection);
    }
}
