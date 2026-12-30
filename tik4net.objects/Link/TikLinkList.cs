using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node for a configuration menu of rows (<c>/ip/address</c>): reads, deletes, and the mapper's write verbs.
    /// The update pattern is load, set properties, <see cref="Save"/> — with change tracking it sends what changed.
    /// </summary>
    /// <remarks>
    /// <see cref="TikLink.OfList{TEntity}"/> returns this type for any entity that is not a singleton; a verb the entity's menu does not offer
    /// (its <c>SupportedOperations</c>) is refused when called, as by the mapper.
    /// </remarks>
    /// <typeparam name="TEntity">The entity of the menu.</typeparam>
    public class TikLinkList<TEntity> : TikLinkDeletableList<TEntity>, ITikLinkExportable
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the verbs send their commands over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkList(ITikConnection connection)
            : base(connection)
        {
        }

        string? ITikLinkExportable.ExportPath => TikLinkExportExtensions.PathOf<TEntity>();

        /// <summary>
        /// Adds the row (an empty <c>.id</c>) or updates it; <see cref="TikConnectionExtensions.Save{TEntity}"/>.
        /// </summary>
        /// <param name="entity">The row.</param>
        /// <param name="usedFieldsFilter">The fields to write; <see langword="null"/> writes every one the mode selects.</param>
        /// <param name="saveMode">How an update chooses its fields; <see cref="TikSaveMode.Default"/> is <see cref="TikDefaults.SaveMode"/>.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void Save(TEntity entity, IEnumerable<string>? usedFieldsFilter = null, TikSaveMode saveMode = TikSaveMode.Default)
            => InnerConnection.Save(entity, usedFieldsFilter, saveMode);

        /// <summary>
        /// Adds the row (an empty <c>.id</c>) or updates it; <see cref="TikConnectionAsyncExtensions.SaveAsync{TEntity}"/>.
        /// </summary>
        /// <param name="entity">The row.</param>
        /// <param name="usedFieldsFilter">The fields to write; <see langword="null"/> writes every one the mode selects.</param>
        /// <param name="saveMode">How an update chooses its fields; <see cref="TikSaveMode.Default"/> is <see cref="TikDefaults.SaveMode"/>.</param>
        /// <param name="cancellationToken">Cancels the commands.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task SaveAsync(TEntity entity, IEnumerable<string>? usedFieldsFilter = null, TikSaveMode saveMode = TikSaveMode.Default,
            CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.SaveAsync(entity, usedFieldsFilter, saveMode, cancellationToken);

        /// <summary>
        /// Loads the row <paramref name="filter"/> selects; when there is none, adds the row <paramref name="create"/> builds.
        /// <b>Not atomic</b>: a load and then a save, so another client can add the same row between the two;
        /// <see cref="TikConnectionExtensions.LoadOrCreate{TEntity}"/>.
        /// </summary>
        /// <param name="filter">The row to look for, as comparisons of the row's fields with values.</param>
        /// <param name="create">Builds the row to add. Called only when no row matched.</param>
        /// <returns>The row found, unchanged; or the row added, with its new <c>.id</c>.</returns>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity LoadOrCreate(Expression<Func<TEntity, bool>> filter, Func<TEntity> create)
            => InnerConnection.LoadOrCreate(filter, create);

        /// <summary>
        /// Loads the row <paramref name="filter"/> selects; when there is none, adds the row <paramref name="create"/> builds.
        /// <b>Not atomic</b>: a load and then a save, so another client can add the same row between the two;
        /// <see cref="TikConnectionAsyncExtensions.LoadOrCreateAsync{TEntity}"/>.
        /// </summary>
        /// <param name="filter">The row to look for, as comparisons of the row's fields with values.</param>
        /// <param name="create">Builds the row to add. Called only when no row matched.</param>
        /// <param name="cancellationToken">Cancels the commands. When it fires during the add, the row may have been added.</param>
        /// <returns>The row found, unchanged; or the row added, with its new <c>.id</c>.</returns>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity> LoadOrCreateAsync(Expression<Func<TEntity, bool>> filter, Func<TEntity> create,
            CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadOrCreateAsync(filter, create, cancellationToken);

        /// <summary>
        /// Writes the difference between two states of the menu's rows: adds, updates and removes;
        /// <see cref="TikConnectionExtensions.SaveListDifferences{TEntity}"/>.
        /// </summary>
        /// <param name="modifiedList">The rows as they should be.</param>
        /// <param name="unmodifiedList">The rows as they were loaded.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void SaveListDifferences(IEnumerable<TEntity> modifiedList, IEnumerable<TEntity> unmodifiedList)
            => InnerConnection.SaveListDifferences(modifiedList, unmodifiedList);

        /// <summary>
        /// Writes the difference between two states of the menu's rows: adds, updates and removes;
        /// <see cref="TikConnectionAsyncExtensions.SaveListDifferencesAsync{TEntity}"/>.
        /// </summary>
        /// <param name="modifiedList">The rows as they should be.</param>
        /// <param name="unmodifiedList">The rows as they were loaded.</param>
        /// <param name="cancellationToken">Cancels the commands.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task SaveListDifferencesAsync(IEnumerable<TEntity> modifiedList, IEnumerable<TEntity> unmodifiedList,
            CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.SaveListDifferencesAsync(modifiedList, unmodifiedList, cancellationToken);

        /// <summary>
        /// A merge of the expected rows into the original ones, set up through its fluent API and written by its
        /// <see cref="TikListMerge{TEntity}.Save"/>; <see cref="TikConnectionExtensions.CreateMerge{TEntity}"/>.
        /// </summary>
        /// <param name="expected">The rows as they should be (missing ones are added, different ones updated).</param>
        /// <param name="original">The rows on the router (surplus ones are removed).</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TikListMerge<TEntity> CreateMerge(IEnumerable<TEntity> expected, IEnumerable<TEntity> original)
            => InnerConnection.CreateMerge(expected, original);
    }
}
