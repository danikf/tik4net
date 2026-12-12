using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node for a menu whose rows can be read and removed but not written (<c>/ip/firewall/connection</c>,
    /// <c>/ppp/active</c>, the registration tables): <see cref="TikLinkReadOnlyList{TEntity}"/> plus the mapper's delete verbs.
    /// </summary>
    /// <typeparam name="TEntity">The entity of the menu.</typeparam>
    public class TikLinkDeletableList<TEntity> : TikLinkReadOnlyList<TEntity>
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the verbs send their commands over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkDeletableList(ITikConnection connection)
            : base(connection)
        {
        }

        /// <summary>Removes the row; <see cref="TikConnectionExtensions.Delete{TEntity}"/>.</summary>
        /// <param name="entity">The row, identified by its <c>.id</c>.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void Delete(TEntity entity)
            => InnerConnection.Delete(entity);

        /// <summary>Removes the row; <see cref="TikConnectionAsyncExtensions.DeleteAsync{TEntity}"/>.</summary>
        /// <param name="entity">The row, identified by its <c>.id</c>.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.DeleteAsync(entity, cancellationToken);

        /// <summary>Removes the row with this <c>.id</c>; <see cref="TikConnectionExtensions.DeleteById{TEntity}"/>.</summary>
        /// <param name="id">The row's <c>.id</c>.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void DeleteById(string id)
            => InnerConnection.DeleteById<TEntity>(id);

        /// <summary>Removes the row with this <c>.id</c>; <see cref="TikConnectionAsyncExtensions.DeleteByIdAsync{TEntity}"/>.</summary>
        /// <param name="id">The row's <c>.id</c>.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task DeleteByIdAsync(string id, CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.DeleteByIdAsync<TEntity>(id, cancellationToken);
    }
}
