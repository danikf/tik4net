using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node for a menu of rows that can only be read (<c>/log</c>, <c>/ip/neighbor</c>): the O/R mapper's read
    /// verbs bound to <typeparamref name="TEntity"/>. Each verb is one call of the mapper verb of the same name.
    /// </summary>
    /// <remarks>
    /// The node is deliberately not <see cref="IEnumerable{T}"/>: <c>list.Where(…)</c> would bind to LINQ-to-objects and
    /// download the whole table. A filter goes to the router through <see cref="LoadList(Expression{Func{TEntity, bool}})"/>.
    /// </remarks>
    /// <typeparam name="TEntity">The entity of the menu.</typeparam>
    public class TikLinkReadOnlyList<TEntity>
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the verbs send their commands over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkReadOnlyList(ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            InnerConnection = connection;
        }

        /// <summary>The connection the verbs send their commands over.</summary>
        public ITikConnection InnerConnection { get; }

        /// <summary>All rows of the menu; <see cref="TikConnectionExtensions.LoadAll{TEntity}(ITikConnection)"/>.</summary>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public IList<TEntity> LoadAll()
            => InnerConnection.LoadAll<TEntity>();

        /// <summary>
        /// All rows of the menu with only the chosen fields, and the <c>.id</c>;
        /// <see cref="TikConnectionExtensions.LoadAll{TEntity}(ITikConnection, Expression{Func{TEntity, object}}[])"/>.
        /// </summary>
        /// <param name="fields">The fields to load, each a property of the entity; none loads the whole row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public IList<TEntity> LoadAll(params Expression<Func<TEntity, object?>>[] fields)
            => InnerConnection.LoadAll(fields);

        /// <summary>All rows of the menu; <see cref="TikConnectionAsyncExtensions.LoadAllAsync{TEntity}(ITikConnection, CancellationToken)"/>.</summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<IList<TEntity>> LoadAllAsync(CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadAllAsync<TEntity>(cancellationToken);

        /// <summary>
        /// All rows of the menu with only the chosen fields, and the <c>.id</c>;
        /// <see cref="TikConnectionAsyncExtensions.LoadAllAsync{TEntity}(ITikConnection, Expression{Func{TEntity, object}}[])"/>.
        /// </summary>
        /// <param name="fields">The fields to load, each a property of the entity; none loads the whole row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<IList<TEntity>> LoadAllAsync(params Expression<Func<TEntity, object?>>[] fields)
            => InnerConnection.LoadAllAsync(fields);

        /// <summary>
        /// All rows of the menu with only the chosen fields, and the <c>.id</c>;
        /// <see cref="TikConnectionAsyncExtensions.LoadAllAsync{TEntity}(ITikConnection, CancellationToken, Expression{Func{TEntity, object}}[])"/>.
        /// </summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <param name="fields">The fields to load, each a property of the entity; none loads the whole row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<IList<TEntity>> LoadAllAsync(CancellationToken cancellationToken, params Expression<Func<TEntity, object?>>[] fields)
            => InnerConnection.LoadAllAsync(cancellationToken, fields);

        /// <summary>
        /// The rows that match <paramref name="filter"/>, filtered on the router;
        /// <see cref="TikConnectionExtensions.LoadList{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words; a part that cannot be translated throws.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public IList<TEntity> LoadList(Expression<Func<TEntity, bool>> filter)
            => InnerConnection.LoadList(filter);

        /// <summary>
        /// The rows that match <paramref name="filter"/>, with only the chosen fields and the <c>.id</c>;
        /// <see cref="TikConnectionExtensions.LoadList{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, Expression{Func{TEntity, object}}[])"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words; a part that cannot be translated throws.</param>
        /// <param name="fields">The fields to load, each a property of the entity; none loads the whole row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public IList<TEntity> LoadList(Expression<Func<TEntity, bool>> filter, params Expression<Func<TEntity, object?>>[] fields)
            => InnerConnection.LoadList(filter, fields);

        /// <summary>
        /// The rows that match the query words <paramref name="filterParameters"/>;
        /// <see cref="TikConnectionExtensions.LoadList{TEntity}(ITikConnection, ITikCommandParameter[])"/>.
        /// </summary>
        /// <param name="filterParameters">The filter as command parameters; none loads every row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public IList<TEntity> LoadList(params ITikCommandParameter[] filterParameters)
            => InnerConnection.LoadList<TEntity>(filterParameters);

        /// <summary>
        /// The rows that match <paramref name="filter"/>, filtered on the router;
        /// <see cref="TikConnectionAsyncExtensions.LoadListAsync{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, CancellationToken)"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words; a part that cannot be translated throws.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<IList<TEntity>> LoadListAsync(Expression<Func<TEntity, bool>> filter,
            CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadListAsync(filter, cancellationToken);

        /// <summary>
        /// The rows that match <paramref name="filter"/>, with only the chosen fields and the <c>.id</c>;
        /// <see cref="TikConnectionAsyncExtensions.LoadListAsync{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, Expression{Func{TEntity, object}}[])"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words; a part that cannot be translated throws.</param>
        /// <param name="fields">The fields to load, each a property of the entity; none loads the whole row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<IList<TEntity>> LoadListAsync(Expression<Func<TEntity, bool>> filter, params Expression<Func<TEntity, object?>>[] fields)
            => InnerConnection.LoadListAsync(filter, fields);

        /// <summary>
        /// The rows that match <paramref name="filter"/>, with only the chosen fields and the <c>.id</c>;
        /// <see cref="TikConnectionAsyncExtensions.LoadListAsync{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, CancellationToken, Expression{Func{TEntity, object}}[])"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words; a part that cannot be translated throws.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <param name="fields">The fields to load, each a property of the entity; none loads the whole row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<IList<TEntity>> LoadListAsync(Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken,
            params Expression<Func<TEntity, object?>>[] fields)
            => InnerConnection.LoadListAsync(filter, cancellationToken, fields);

        /// <summary>
        /// The rows that match the query words <paramref name="filterParameters"/>;
        /// <see cref="TikConnectionAsyncExtensions.LoadListAsync{TEntity}(ITikConnection, CancellationToken, ITikCommandParameter[])"/>.
        /// </summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <param name="filterParameters">The filter as command parameters; none loads every row.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<IList<TEntity>> LoadListAsync(CancellationToken cancellationToken = default(CancellationToken),
            params ITikCommandParameter[] filterParameters)
            => InnerConnection.LoadListAsync<TEntity>(cancellationToken, filterParameters);

        /// <summary>The row with this <c>.id</c>; <see cref="TikConnectionExtensions.LoadById{TEntity}"/>.</summary>
        /// <param name="id">The row's <c>.id</c>.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity LoadById(string id)
            => InnerConnection.LoadById<TEntity>(id);

        /// <summary>The row with this <c>.id</c>; <see cref="TikConnectionAsyncExtensions.LoadByIdAsync{TEntity}"/>.</summary>
        /// <param name="id">The row's <c>.id</c>.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity> LoadByIdAsync(string id, CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadByIdAsync<TEntity>(id, cancellationToken);

        /// <summary>
        /// The row with this <c>name</c>; <see cref="TikConnectionExtensions.LoadByName{TEntity}"/>. An entity without a
        /// <c>name</c> field is refused at run time, as by the mapper. For a row that may not exist, use
        /// <see cref="LoadSingleOrDefault(Expression{Func{TEntity, bool}})"/>.
        /// </summary>
        /// <param name="name">The row's <c>name</c>.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity LoadByName(string name)
            => InnerConnection.LoadByName<TEntity>(name);

        /// <summary>
        /// The row with this <c>name</c>; <see cref="TikConnectionAsyncExtensions.LoadByNameAsync{TEntity}"/>. For a row that
        /// may not exist, use <see cref="LoadSingleOrDefaultAsync(Expression{Func{TEntity, bool}}, CancellationToken)"/>.
        /// </summary>
        /// <param name="name">The row's <c>name</c>.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity> LoadByNameAsync(string name, CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadByNameAsync<TEntity>(name, cancellationToken);

        /// <summary>
        /// The one row that matches <paramref name="filter"/>; throws unless exactly one does.
        /// <see cref="TikConnectionExtensions.LoadSingle{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity LoadSingle(Expression<Func<TEntity, bool>> filter)
            => InnerConnection.LoadSingle(filter);

        /// <summary>
        /// The one row that matches <paramref name="filterParameters"/>; throws unless exactly one does.
        /// <see cref="TikConnectionExtensions.LoadSingle{TEntity}(ITikConnection, ITikCommandParameter[])"/>.
        /// </summary>
        /// <param name="filterParameters">The filter as command parameters.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity LoadSingle(params ITikCommandParameter[] filterParameters)
            => InnerConnection.LoadSingle<TEntity>(filterParameters);

        /// <summary>
        /// The one row that matches <paramref name="filter"/>; throws unless exactly one does.
        /// <see cref="TikConnectionAsyncExtensions.LoadSingleAsync{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, CancellationToken)"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity> LoadSingleAsync(Expression<Func<TEntity, bool>> filter,
            CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadSingleAsync(filter, cancellationToken);

        /// <summary>
        /// The one row that matches <paramref name="filterParameters"/>; throws unless exactly one does.
        /// <see cref="TikConnectionAsyncExtensions.LoadSingleAsync{TEntity}(ITikConnection, CancellationToken, ITikCommandParameter[])"/>.
        /// </summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <param name="filterParameters">The filter as command parameters.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity> LoadSingleAsync(CancellationToken cancellationToken = default(CancellationToken),
            params ITikCommandParameter[] filterParameters)
            => InnerConnection.LoadSingleAsync<TEntity>(cancellationToken, filterParameters);

        /// <summary>
        /// The one row that matches <paramref name="filter"/>, or <see langword="null"/> when none does; throws when more do.
        /// <see cref="TikConnectionExtensions.LoadSingleOrDefault{TEntity}(ITikConnection, Expression{Func{TEntity, bool}})"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity? LoadSingleOrDefault(Expression<Func<TEntity, bool>> filter)
            => InnerConnection.LoadSingleOrDefault(filter);

        /// <summary>
        /// The one row that matches <paramref name="filterParameters"/>, or <see langword="null"/> when none does; throws
        /// when more do. <see cref="TikConnectionExtensions.LoadSingleOrDefault{TEntity}(ITikConnection, ITikCommandParameter[])"/>.
        /// </summary>
        /// <param name="filterParameters">The filter as command parameters.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity? LoadSingleOrDefault(params ITikCommandParameter[] filterParameters)
            => InnerConnection.LoadSingleOrDefault<TEntity>(filterParameters);

        /// <summary>
        /// The one row that matches <paramref name="filter"/>, or <see langword="null"/> when none does; throws when more do.
        /// <see cref="TikConnectionAsyncExtensions.LoadSingleOrDefaultAsync{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, CancellationToken)"/>.
        /// </summary>
        /// <param name="filter">The filter, translated whole into query words.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity?> LoadSingleOrDefaultAsync(Expression<Func<TEntity, bool>> filter,
            CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadSingleOrDefaultAsync(filter, cancellationToken);

        /// <summary>
        /// The one row that matches <paramref name="filterParameters"/>, or <see langword="null"/> when none does; throws
        /// when more do. <see cref="TikConnectionAsyncExtensions.LoadSingleOrDefaultAsync{TEntity}(ITikConnection, CancellationToken, ITikCommandParameter[])"/>.
        /// </summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <param name="filterParameters">The filter as command parameters.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity?> LoadSingleOrDefaultAsync(CancellationToken cancellationToken = default(CancellationToken),
            params ITikCommandParameter[] filterParameters)
            => InnerConnection.LoadSingleOrDefaultAsync<TEntity>(cancellationToken, filterParameters);
    }
}
