using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects.Tracking;
using tik4net.Helpers;

namespace tik4net.Objects
{
    /// <summary>
    /// Task-based CRUD on the O/R mapper — the counterpart of <see cref="TikConnectionExtensions"/>, one
    /// method per synchronous original.
    /// <code>
    /// var addresses = await connection.LoadAllAsync&lt;IpAddress&gt;(cancellationToken);
    /// addresses[0].Comment = "changed";
    /// await connection.SaveAsync(addresses[0], cancellationToken: cancellationToken);
    /// </code>
    /// </summary>
    /// <remarks>
    /// <para>
    /// These are not re-implementations. Every rule that is not "wait for the router" — how many rows a
    /// load may return and which exception says otherwise, the change-tracker snapshot that lets a later
    /// <c>Save</c> send only what changed, what counts as a create, which fields are unset rather than set,
    /// and that the unsets go out before the set — lives once in <see cref="TikConnectionExtensions"/> and is
    /// called from both halves. The difference between a method here and its twin there is the awaits.
    /// </para>
    /// <para>
    /// Every method dispatches through the <see cref="ITikCommandAsync"/> surface, so a transport that does
    /// not declare <see cref="TikConnectionCapability.AsyncCommands"/> throws
    /// <see cref="TikConnectionCapabilityNotSupportedException"/> rather than block a thread and call the
    /// result asynchronous. What a <see cref="CancellationToken"/> can actually stop differs by transport —
    /// see <see cref="TikConnectionCapability.CancelInFlight"/>.
    /// </para>
    /// <para>
    /// <b>The streaming loads</b> (net10.0) — <c>LoadWithDurationAsync</c> and <c>LoadUntilDoneAsync</c> — return an
    /// <c>IAsyncEnumerable&lt;T&gt;</c> rather than a <see cref="Task"/>, one entity per row as it arrives;
    /// <c>LoadWithDurationAsync</c> needs <see cref="TikConnectionCapability.Streaming"/>.
    /// </para>
    /// <para>
    /// <b>The callback monitors</b> — <see cref="TikConnectionExtensions.LoadWithCallbackAsync{TEntity}"/> and
    /// <see cref="TikConnectionExtensions.LoadListenWithCallbackAsync{TEntity}"/> — live beside the synchronous loads:
    /// their task ends with the monitor, and their <see cref="System.Threading.CancellationToken"/> stops it.
    /// </para>
    /// <para>
    /// <b>The list writers</b> — <see cref="SaveListDifferencesAsync"/>, <see cref="DeleteAllAsync"/> and
    /// <see cref="TikListMerge{TEntity}.SaveAsync"/> — are sequences of commands with no transaction behind them.
    /// They send what their sync originals send, in the same order, and check the token before each command; a
    /// failure or a cancellation part-way leaves the commands already sent applied. Recovery is to reload and run
    /// again: both writers compute from the state they are handed, so a re-run continues from wherever the
    /// router is.
    /// </para>
    /// </remarks>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static partial class TikConnectionAsyncExtensions
    {

        /// <summary>
        /// Loads all entities of the given type. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadAll{TEntity}(ITikConnection)"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>List (or empty list) of loaded entities.</returns>
        public static Task<IList<TEntity>> LoadAllAsync<TEntity>(this ITikConnection connection,
            CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
            => LoadListInternalAsync<TEntity>(connection, cancellationToken, Array.Empty<ITikCommandParameter>());

        /// <summary>
        /// Loads every row with only the fields <paramref name="fields"/> name. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadAll{TEntity}(ITikConnection, Expression{Func{TEntity, object}}[])"/>, which says
        /// what a choice of fields does.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="fields">The fields to load, each a property of the entity itself. None loads the whole row.</param>
        /// <returns>List (or empty list) of loaded entities.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="fields"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">One of <paramref name="fields"/> is not a mapped property of the entity; nothing was sent.</exception>
        public static Task<IList<TEntity>> LoadAllAsync<TEntity>(this ITikConnection connection,
            params Expression<Func<TEntity, object?>>[] fields)
            where TEntity : new()
            => LoadFieldsInternalAsync(connection, NoFilter, CancellationToken.None, fields);

        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="fields">The fields to load, each a property of the entity itself. None loads the whole row.</param>
        /// <inheritdoc cref="LoadAllAsync{TEntity}(ITikConnection, Expression{Func{TEntity, object}}[])"/>
        public static Task<IList<TEntity>> LoadAllAsync<TEntity>(this ITikConnection connection, CancellationToken cancellationToken,
            params Expression<Func<TEntity, object?>>[] fields)
            where TEntity : new()
            => LoadFieldsInternalAsync(connection, NoFilter, cancellationToken, fields);

        private static ITikCommandParameter[] NoFilter(ITikConnection connection) => Array.Empty<ITikCommandParameter>();

        // The awaited twin of TikConnectionExtensions.LoadFieldsInternal. The arguments are read here, not in the async part,
        // so a bad one throws at the call, as in every other load that takes a filter.
        private static Task<IList<TEntity>> LoadFieldsInternalAsync<TEntity>(ITikConnection connection,
            Func<ITikConnection, ITikCommandParameter[]> filter, CancellationToken cancellationToken,
            Expression<Func<TEntity, object?>>[] fields)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            var filterParameters = filter(connection);
            var selection = TikFieldSelection.Of(fields);
            return selection == null
                ? LoadListInternalAsync<TEntity>(connection, cancellationToken, filterParameters)
                : LoadSelectionAsync<TEntity>(connection, filterParameters, selection, cancellationToken);
        }

        private static async Task<IList<TEntity>> LoadSelectionAsync<TEntity>(ITikConnection connection,
            ITikCommandParameter[] filterParameters, TikFieldSelection selection, CancellationToken cancellationToken)
            where TEntity : new()
        {
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection,
                selection.AddTo(connection, filterParameters));
            IEnumerable<ITikReSentence>? rows = selection.CanBeSent
                ? (await command.ExecuteListAsync(cancellationToken).ConfigureAwait(false)).ToList()
                : null;
            if (rows == null || TikFieldSelection.IsCutShort(rows))
                rows = selection.Trim(await TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection, filterParameters)
                    .ExecuteListAsync(cancellationToken).ConfigureAwait(false));

            var entities = TikCommandExtensions.Materialize<TEntity>(command, rows);
            TikConnectionExtensions.RegisterSnapshots(connection, entities, TikEntityMetadataCache.GetMetadata<TEntity>(), command);
            return entities;
        }

        /// <summary>
        /// Loads an entity list, optionally filtered. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadList{TEntity}(ITikConnection, ITikCommandParameter[])"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="filterParameters">Optional list of filter parameters (interpreted as connected with AND).</param>
        /// <returns>List (or empty list) of loaded entities.</returns>
        /// <remarks>
        /// The token comes before the filters, so a filtered call passes it first —
        /// <c>LoadListAsync&lt;T&gt;(cancellationToken, filter1, filter2)</c> — or names the filters without a token:
        /// <c>LoadListAsync&lt;T&gt;(filterParameters: new[] { filter1, filter2 })</c>. <c>LoadListAsync&lt;T&gt;(filter)</c> does not
        /// compile, since the first argument after the connection is the token.
        /// </remarks>
        public static Task<IList<TEntity>> LoadListAsync<TEntity>(this ITikConnection connection,
            CancellationToken cancellationToken = default(CancellationToken),
            params ITikCommandParameter[] filterParameters)
            where TEntity : new()
            => LoadListInternalAsync<TEntity>(connection, cancellationToken, filterParameters);

        /// <summary>
        /// Runs the entity's command as a monitor and hands each row to <paramref name="onRow"/>, until the command ends by itself
        /// or <paramref name="cancellationToken"/> stops it: behind the entity helpers' <c>…MonitorAsync</c>
        /// (<c>PingMonitorAsync</c>, <c>TorchMonitorAsync</c>, …), as <c>LoadMonitorAsync</c> is behind their <c>…StreamAsync</c>.
        /// </summary>
        /// <exception cref="TikConnectionCapabilityNotSupportedException">The transport has no <see cref="TikConnectionCapability.Listen"/>.</exception>
        internal static Task LoadMonitorWithCallbackAsync<TEntity>(ITikConnection connection, Action<TEntity> onRow,
            CancellationToken cancellationToken, params ITikCommandParameter[] parameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(onRow, nameof(onRow));
            connection.Require(TikConnectionCapability.Listen, "a monitored command");
            return connection.LoadWithCallbackAsync(onRow, cancellationToken, parameters);
        }

        // The argument check is inside the async body, so a null connection faults the task, as it always has.
        internal static async Task<IList<TEntity>> LoadListInternalAsync<TEntity>(ITikConnection connection,
            CancellationToken cancellationToken, ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection, filterParameters);
            var entities = await command.LoadListAsync<TEntity>(cancellationToken).ConfigureAwait(false);

            TikConnectionExtensions.RegisterSnapshots(connection, entities, metadata, command);
            return entities;
        }

        /// <summary>
        /// Loads exactly one entity. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadSingle{TEntity}(ITikConnection, ITikCommandParameter[])"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entity type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="filterParameters">Optional list of filter parameters (interpreted as connected with AND).</param>
        /// <returns>The single loaded entity.</returns>
        /// <exception cref="TikNoSuchItemException">No row returned.</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        /// <remarks>
        /// The token comes before the filters, so a filtered call passes it first —
        /// <c>LoadSingleAsync&lt;T&gt;(cancellationToken, filter1, filter2)</c> — or names the filters without a token:
        /// <c>LoadSingleAsync&lt;T&gt;(filterParameters: new[] { filter1, filter2 })</c>. <c>LoadSingleAsync&lt;T&gt;(filter)</c> does not
        /// compile, since the first argument after the connection is the token.
        /// </remarks>
        public static Task<TEntity> LoadSingleAsync<TEntity>(this ITikConnection connection,
            CancellationToken cancellationToken = default(CancellationToken),
            params ITikCommandParameter[] filterParameters)
            where TEntity : new()
            => LoadSingleInternalAsync<TEntity>(connection, cancellationToken, filterParameters);

        internal static async Task<TEntity> LoadSingleInternalAsync<TEntity>(ITikConnection connection,
            CancellationToken cancellationToken, ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection, filterParameters);
            var entities = await command.LoadListAsync<TEntity>(cancellationToken).ConfigureAwait(false);

            return TikConnectionExtensions.ExactlyOne(connection, command, entities, metadata);
        }

        /// <summary>
        /// Loads at most one entity. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadSingleOrDefault{TEntity}(ITikConnection, ITikCommandParameter[])"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entity type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="filterParameters">Optional list of filter parameters (interpreted as connected with AND).</param>
        /// <returns>The single loaded entity, or the type default when nothing matched.</returns>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        /// <remarks>
        /// The token comes before the filters, so a filtered call passes it first —
        /// <c>LoadSingleOrDefaultAsync&lt;T&gt;(cancellationToken, filter1, filter2)</c> — or names the filters without a token:
        /// <c>LoadSingleOrDefaultAsync&lt;T&gt;(filterParameters: new[] { filter1, filter2 })</c>. <c>LoadSingleOrDefaultAsync&lt;T&gt;(filter)</c> does not
        /// compile, since the first argument after the connection is the token.
        /// </remarks>
        public static Task<TEntity?> LoadSingleOrDefaultAsync<TEntity>(this ITikConnection connection,
            CancellationToken cancellationToken = default(CancellationToken),
            params ITikCommandParameter[] filterParameters)
            where TEntity : new()
            => LoadSingleOrDefaultInternalAsync<TEntity>(connection, cancellationToken, filterParameters);

        internal static async Task<TEntity?> LoadSingleOrDefaultInternalAsync<TEntity>(ITikConnection connection,
            CancellationToken cancellationToken, ITikCommandParameter[] filterParameters)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection, filterParameters);
            var entities = await command.LoadListAsync<TEntity>(cancellationToken).ConfigureAwait(false);

            return TikConnectionExtensions.AtMostOne(connection, command, entities, metadata);
        }

        /// <summary>
        /// Loads the rows <paramref name="filter"/> selects, filtered on the router. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadList{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>, which says what a
        /// filter may say.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The rows to load, as comparisons of the row's fields with values.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>List (or empty list) of loaded entities.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="filter"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router; nothing was sent.</exception>
        public static Task<IList<TEntity>> LoadListAsync<TEntity>(this ITikConnection connection,
            Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadListInternalAsync<TEntity>(connection, cancellationToken, TikFilterTranslator.Translate(connection, filter));
        }

        /// <summary>
        /// Loads the rows <paramref name="filter"/> selects, filtered on the router, with only the fields <paramref name="fields"/>
        /// name. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadList{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, Expression{Func{TEntity, object}}[])"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entities type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The rows to load, as comparisons of the row's fields with values.</param>
        /// <param name="fields">The fields to load, each a property of the entity itself. None loads the whole row.</param>
        /// <returns>List (or empty list) of loaded entities.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="filter"/> or
        /// <paramref name="fields"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router, or one of
        /// <paramref name="fields"/> is not a mapped property of the entity; nothing was sent.</exception>
        public static Task<IList<TEntity>> LoadListAsync<TEntity>(this ITikConnection connection,
            Expression<Func<TEntity, bool>> filter, params Expression<Func<TEntity, object?>>[] fields)
            where TEntity : new()
            => LoadFieldsInternalAsync(connection, c => TikFilterTranslator.Translate(c, filter), CancellationToken.None, fields);

        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The rows to load, as comparisons of the row's fields with values.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="fields">The fields to load, each a property of the entity itself. None loads the whole row.</param>
        /// <inheritdoc cref="LoadListAsync{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, Expression{Func{TEntity, object}}[])"/>
        public static Task<IList<TEntity>> LoadListAsync<TEntity>(this ITikConnection connection,
            Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken, params Expression<Func<TEntity, object?>>[] fields)
            where TEntity : new()
            => LoadFieldsInternalAsync(connection, c => TikFilterTranslator.Translate(c, filter), cancellationToken, fields);

        /// <summary>
        /// Loads the one row <paramref name="filter"/> selects, filtered on the router. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadSingle{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entity type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The row to load, as comparisons of the row's fields with values.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The single loaded entity.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="filter"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router; nothing was sent.</exception>
        /// <exception cref="TikNoSuchItemException">No row returned.</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        public static Task<TEntity> LoadSingleAsync<TEntity>(this ITikConnection connection,
            Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadSingleInternalAsync<TEntity>(connection, cancellationToken, TikFilterTranslator.Translate(connection, filter));
        }

        /// <summary>
        /// Loads the row <paramref name="filter"/> selects, filtered on the router, or the type default when no row matches.
        /// Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadSingleOrDefault{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entity type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="filter">The row to load, as comparisons of the row's fields with values.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The single loaded entity, or the type default when nothing matched.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="filter"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router; nothing was sent.</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row returned.</exception>
        public static Task<TEntity?> LoadSingleOrDefaultAsync<TEntity>(this ITikConnection connection,
            Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return LoadSingleOrDefaultInternalAsync<TEntity>(connection, cancellationToken, TikFilterTranslator.Translate(connection, filter));
        }

        /// <summary>
        /// Loads the entity with the given <c>.id</c>. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadById{TEntity}(ITikConnection, string)"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entity type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="id">Entity id.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The loaded entity.</returns>
        /// <exception cref="TikNoSuchItemException">No entity with that id.</exception>
        public static Task<TEntity> LoadByIdAsync<TEntity>(this ITikConnection connection, string id,
            CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
            => LoadByIdInternalAsync<TEntity>(connection, id, cancellationToken);

        internal static async Task<TEntity> LoadByIdInternalAsync<TEntity>(ITikConnection connection, string id,
            CancellationToken cancellationToken)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection,
                connection.CreateParameter(TikSpecialProperties.Id, id));
            var entities = await command.LoadListAsync<TEntity>(cancellationToken).ConfigureAwait(false);

            return TikConnectionExtensions.ExactlyOne(connection, command, entities, metadata);
        }

        /// <summary>
        /// Loads the entity with the given name. Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadByName{TEntity}(ITikConnection, string)"/>.
        /// </summary>
        /// <typeparam name="TEntity">Loaded entity type.</typeparam>
        /// <param name="connection">Tik connection used to load.</param>
        /// <param name="name">Entity name.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The loaded entity.</returns>
        /// <remarks>For a row that may not exist, <c>LoadSingleOrDefaultAsync(x =&gt; x.Name == name)</c> returns <c>null</c>
        /// instead of throwing: <see cref="LoadSingleOrDefaultAsync{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, CancellationToken)"/>.</remarks>
        /// <exception cref="TikNoSuchItemException">No entity with that name.</exception>
        public static async Task<TEntity> LoadByNameAsync<TEntity>(this ITikConnection connection, string name,
            CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var command = TikConnectionExtensions.CreateLoadCommandWithFilter<TEntity>(connection,
                connection.CreateParameter("name", name));
            var entities = await command.LoadListAsync<TEntity>(cancellationToken).ConfigureAwait(false);

            return TikConnectionExtensions.ExactlyOne(connection, command, entities, metadata);
        }
    }
}
