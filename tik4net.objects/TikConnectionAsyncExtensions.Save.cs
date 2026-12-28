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
    public static partial class TikConnectionAsyncExtensions
    {
        /// <summary>
        /// Creates or updates the entity. Async counterpart of
        /// <see cref="TikConnectionExtensions.Save{TEntity}(ITikConnection, TEntity, IEnumerable{string}, TikSaveMode)"/>,
        /// with the same create/update, unset and change-tracking rules — they are the same code.
        /// </summary>
        /// <typeparam name="TEntity">Saved entity type.</typeparam>
        /// <param name="connection">Tik connection used to save.</param>
        /// <param name="entity">Saved entity.</param>
        /// <param name="usedFieldsFilter">List of field names (on mikrotik) which should be modified. If not null, only listed fields are modified.</param>
        /// <param name="saveMode">Controls which fields are sent — see <see cref="TikSaveMode"/>.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public static Task SaveAsync<TEntity>(this ITikConnection connection, TEntity entity,
            IEnumerable<string>? usedFieldsFilter = null,
            TikSaveMode saveMode = TikSaveMode.Default,
            CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
            => SaveInternalAsync(connection, entity, usedFieldsFilter, saveMode, cancellationToken);

        internal static async Task SaveInternalAsync<TEntity>(ITikConnection connection, TEntity entity,
            IEnumerable<string>? usedFieldsFilter, TikSaveMode saveMode, CancellationToken cancellationToken)
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            string? id = TikConnectionExtensions.ResolveSaveId(entity, metadata);

            // Guarded per branch, exactly as the sync Save - see the note there.
            if (TikConnectionExtensions.IsCreate(metadata, id))
            {
                TikConnectionExtensions.EnsureSupported(metadata, TikEntityOperations.Add);
                var createCmd = TikConnectionExtensions.BuildCreateCommand(connection, entity, metadata, usedFieldsFilter);
                string newId = await createCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                TikConnectionExtensions.FinishCreate(connection, entity, metadata, newId);
                return;
            }

            TikConnectionExtensions.EnsureSupported(metadata, TikEntityOperations.Set);

            if (TikConnectionExtensions.NeedsFilterResolution(metadata, usedFieldsFilter))
            {
                var resolution = TikConnectionExtensions.ResolveUpdateFilter(connection, entity, metadata, saveMode);
                if (resolution.Kind == TikConnectionExtensions.UpdateFilterKind.NothingChanged)
                    return; // nothing changed — skip the API call
                if (resolution.Kind == TikConnectionExtensions.UpdateFilterKind.NeedsUnmodifiedEntity)
                {
                    // id: non-null for a non-singleton here, same reasoning as the sync Save (see its note).
                    var unmodifiedEntity = metadata.IsSingleton
                        ? await LoadSingleInternalAsync<TEntity>(connection, cancellationToken, Array.Empty<ITikCommandParameter>()).ConfigureAwait(false)
                        : await LoadByIdInternalAsync<TEntity>(connection, id!, cancellationToken).ConfigureAwait(false);
                    usedFieldsFilter = TikConnectionExtensions.FullUpdateFields(connection, entity, metadata, unmodifiedEntity);
                }
                else
                    usedFieldsFilter = resolution.Filter;
            }

            var update = TikConnectionExtensions.BuildUpdateCommands(connection, entity, metadata, usedFieldsFilter, id);
            foreach (var unsetCmd in update.UnsetCommands)
                await unsetCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (update.SetCommand != null)
                await update.SetCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            TikChangeTracker.For(connection).ResetSnapshot(entity, metadata);
        }

        /// <summary>
        /// Loads the row <paramref name="filter"/> selects; when there is none, adds the row <paramref name="create"/> builds.
        /// Async counterpart of
        /// <see cref="TikConnectionExtensions.LoadOrCreate{TEntity}(ITikConnection, Expression{Func{TEntity, bool}}, Func{TEntity})"/>,
        /// with the same rules, and the same way to know whether the row was found or added.
        /// <para>
        /// <b>Not a transaction, and not atomic.</b> It is a load followed by a save, two separate commands: another client
        /// can add the same row between them. Where the router keeps the row unique, the add is then refused with
        /// <see cref="TikAlreadyHaveSuchItemException"/>; where it does not, there are <b>two rows</b>. Nothing is caught,
        /// retried or undone.
        /// </para>
        /// </summary>
        /// <typeparam name="TEntity">Entity type.</typeparam>
        /// <param name="connection">Tik connection used to load and save.</param>
        /// <param name="filter">The row to look for, as comparisons of the row's fields with values.</param>
        /// <param name="create">Builds the row to add. Called only when no row matched.</param>
        /// <param name="cancellationToken">Cancels the commands. When it fires during the add, the row may have been added.</param>
        /// <returns>The row found, as loaded; or the row <paramref name="create"/> built, with its new <c>.id</c>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="filter"/> or
        /// <paramref name="create"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no query form on the router; nothing was sent.</exception>
        /// <exception cref="InvalidOperationException">The entity's menu has no <c>add</c>; nothing was sent. Or
        /// <paramref name="create"/> returned <c>null</c> or a row that already has an <c>.id</c>; nothing was added.</exception>
        /// <exception cref="TikCommandAmbiguousResultException">More than one row matches the filter; nothing was added.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException">The router refused the add: it holds a row that collides with the new one.</exception>
        /// <exception cref="TikAddIdNotReadException">The row was added and its <c>.id</c> did not come back.</exception>
        public static Task<TEntity> LoadOrCreateAsync<TEntity>(this ITikConnection connection,
            Expression<Func<TEntity, bool>> filter, Func<TEntity> create,
            CancellationToken cancellationToken = default(CancellationToken))
            where TEntity : new()
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(create, nameof(create));
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var query = TikFilterTranslator.Translate(connection, filter);
            TikConnectionExtensions.EnsureSupported(metadata, TikEntityOperations.Add);
            return LoadOrCreateInternalAsync(connection, metadata, query, create, cancellationToken);
        }

        private static async Task<TEntity> LoadOrCreateInternalAsync<TEntity>(ITikConnection connection, TikEntityMetadata metadata,
            ITikCommandParameter[] query, Func<TEntity> create, CancellationToken cancellationToken)
            where TEntity : new()
        {
            var found = await LoadSingleOrDefaultInternalAsync<TEntity>(connection, cancellationToken, query).ConfigureAwait(false);
            if (found != null)
                return found;

            var row = TikConnectionExtensions.BuildMissingRow(metadata, create);
            await SaveInternalAsync(connection, row, null, TikSaveMode.Default, cancellationToken).ConfigureAwait(false);
            return row;
        }

        /// <summary>
        /// Deletes the entity. Async counterpart of
        /// <see cref="TikConnectionExtensions.Delete{TEntity}(ITikConnection, TEntity)"/>.
        /// </summary>
        /// <typeparam name="TEntity">Deleted entity type.</typeparam>
        /// <param name="connection">Tik connection used to delete.</param>
        /// <param name="entity">Entity to delete (must carry its <c>.id</c>).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <exception cref="ArgumentException">Entity has no <c>.id</c>.</exception>
        public static Task DeleteAsync<TEntity>(this ITikConnection connection, TEntity entity,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return DeleteInternalAsync(connection, entity, cancellationToken);
        }

        internal static Task DeleteInternalAsync<TEntity>(ITikConnection connection, TEntity entity, CancellationToken cancellationToken)
            => TikConnectionExtensions.BuildDeleteCommand(connection, entity).ExecuteNonQueryAsync(cancellationToken);

        /// <summary>
        /// Deletes the row with the given <c>.id</c>, without loading it first. Async counterpart of
        /// <see cref="TikConnectionExtensions.DeleteById{TEntity}(ITikConnection, string)"/>.
        /// </summary>
        /// <typeparam name="TEntity">Entity type whose menu the row is in.</typeparam>
        /// <param name="connection">Tik connection used to delete.</param>
        /// <param name="id">The row's <c>.id</c>.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="id"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="id"/> is empty.</exception>
        /// <exception cref="InvalidOperationException">The entity's menu has no <c>remove</c>, or the entity has no
        /// <c>.id</c> property (a singleton).</exception>
        public static Task DeleteByIdAsync<TEntity>(this ITikConnection connection, string id,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));

            return TikConnectionExtensions.BuildDeleteByIdCommand<TEntity>(connection, id)
                .ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
