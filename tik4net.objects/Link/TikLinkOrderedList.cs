using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node for a menu whose row order matters (<c>/ip/firewall/filter</c>): <see cref="TikLinkList{TEntity}"/>
    /// plus the mapper's move verbs.
    /// </summary>
    /// <typeparam name="TEntity">The entity of the menu.</typeparam>
    public sealed class TikLinkOrderedList<TEntity> : TikLinkList<TEntity>
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the verbs send their commands over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkOrderedList(ITikConnection connection)
            : base(connection)
        {
        }

        /// <summary>Moves the row before another; <see cref="TikConnectionExtensions.Move{TEntity}"/>.</summary>
        /// <param name="entityToMove">The row to move.</param>
        /// <param name="entityToMoveBefore">The row it is placed before.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void Move(TEntity entityToMove, TEntity entityToMoveBefore)
            => InnerConnection.Move(entityToMove, entityToMoveBefore);

        /// <summary>Moves the row before another; <see cref="TikConnectionAsyncExtensions.MoveAsync{TEntity}"/>.</summary>
        /// <param name="entityToMove">The row to move.</param>
        /// <param name="entityToMoveBefore">The row it is placed before.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task MoveAsync(TEntity entityToMove, TEntity entityToMoveBefore, CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.MoveAsync(entityToMove, entityToMoveBefore, cancellationToken);

        /// <summary>Moves the row to the end of the menu; <see cref="TikConnectionExtensions.MoveToEnd{TEntity}"/>.</summary>
        /// <param name="entityToMove">The row to move.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void MoveToEnd(TEntity entityToMove)
            => InnerConnection.MoveToEnd(entityToMove);

        /// <summary>Moves the row to the end of the menu; <see cref="TikConnectionAsyncExtensions.MoveToEndAsync{TEntity}"/>.</summary>
        /// <param name="entityToMove">The row to move.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task MoveToEndAsync(TEntity entityToMove, CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.MoveToEndAsync(entityToMove, cancellationToken);
    }
}
