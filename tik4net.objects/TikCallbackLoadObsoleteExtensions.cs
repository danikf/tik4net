using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace tik4net.Objects
{
    /// <summary>
    /// The earlier names of the callback loads, kept only so that 3.x and 4.x code fails to compile with the replacement
    /// in the message (CS0619) instead of binding to something else or reporting no definition at all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 3.x called them <c>LoadAsync</c> / <c>LoadListenAsync</c>, 4.x <c>LoadWithCallback</c> /
    /// <c>LoadListenWithCallback</c>. Both returned a running <see cref="ITikCommand"/> or <c>void</c>, were stopped through
    /// the command, and reported their ending through two more callbacks. Since 5.0 they are
    /// <c>LoadWithCallbackAsync</c> / <c>LoadListenWithCallbackAsync</c>: they take a
    /// <see cref="System.Threading.CancellationToken"/> that stops the load and return the
    /// <see cref="System.Threading.Tasks.Task"/> that ends with it, faulted with what the error callback used to receive.
    /// </para>
    /// <para>
    /// Each is <c>[Obsolete(..., error: true)]</c> and hidden from IntelliSense, so it is never called; the body throws
    /// should it be reached by reflection.
    /// </para>
    /// </remarks>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class TikCallbackLoadObsoleteExtensions
    {
        private const string LoadMessage =
            "Replaced in 5.0 by LoadWithCallbackAsync(onItem, cancellationToken, filters…): cancel the token to stop the "
            + "load and await the returned Task, which ends when the load does and faults with what onException received.";

        private const string ListenMessage =
            "Replaced in 5.0 by LoadListenWithCallbackAsync(onChange, onDeleted, cancellationToken, filters…): cancel the "
            + "token to stop listening and await the returned Task, which faults with what onException received.";

        private static NotSupportedException Removed(string message) => new NotSupportedException(message);

        /// <summary>The 3.x name of <see cref="TikConnectionExtensions.LoadWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="connection">Unused.</param>
        /// <param name="onLoadItemCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        /// <param name="parameters">Unused.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(LoadMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static ITikCommand LoadAsync<TEntity>(this ITikConnection connection,
            Action<TEntity> onLoadItemCallback, Action<Exception>? onExceptionCallback = null,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
            => throw Removed(LoadMessage);

        /// <summary>The 3.x name of <see cref="TikConnectionExtensions.LoadListenWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="connection">Unused.</param>
        /// <param name="onChangeCallback">Unused.</param>
        /// <param name="onDeletedCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        /// <param name="parameters">Unused.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(ListenMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static ITikCommand LoadListenAsync<TEntity>(this ITikConnection connection,
            Action<TEntity> onChangeCallback,
            Action<string>? onDeletedCallback = null,
            Action<Exception>? onExceptionCallback = null,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
            => throw Removed(ListenMessage);

        /// <summary>The 3.x name of <see cref="TikCommandExtensions.LoadWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="command">Unused.</param>
        /// <param name="onLoadItemCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        /// <param name="onDoneCallback">Unused.</param>
        [Obsolete(LoadMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void LoadAsync<TEntity>(this ITikCommand command,
            Action<TEntity> onLoadItemCallback,
            Action<Exception>? onExceptionCallback = null,
            Action? onDoneCallback = null)
            where TEntity : new()
            => throw Removed(LoadMessage);

        /// <summary>The 3.x name of <see cref="TikCommandExtensions.LoadListenWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="command">Unused.</param>
        /// <param name="onChangeCallback">Unused.</param>
        /// <param name="onDeletedCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        [Obsolete(ListenMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void LoadListenAsync<TEntity>(this ITikCommand command,
            Action<TEntity> onChangeCallback,
            Action<string>? onDeletedCallback = null,
            Action<Exception>? onExceptionCallback = null)
            where TEntity : new()
            => throw Removed(ListenMessage);

        /// <summary>The 4.x name of <see cref="TikConnectionExtensions.LoadWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="connection">Unused.</param>
        /// <param name="onLoadItemCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        /// <param name="parameters">Unused.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(LoadMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static ITikCommand LoadWithCallback<TEntity>(this ITikConnection connection,
            Action<TEntity> onLoadItemCallback, Action<Exception>? onExceptionCallback = null,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
            => throw Removed(LoadMessage);

        /// <summary>The 4.x name of <see cref="TikConnectionExtensions.LoadWithCallbackAsync{TEntity}"/>, with <c>onDone</c>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="connection">Unused.</param>
        /// <param name="onLoadItemCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        /// <param name="onDoneCallback">Unused.</param>
        /// <param name="parameters">Unused.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(LoadMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static ITikCommand LoadWithCallback<TEntity>(this ITikConnection connection,
            Action<TEntity> onLoadItemCallback, Action<Exception>? onExceptionCallback, Action? onDoneCallback,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
            => throw Removed(LoadMessage);

        /// <summary>The 4.x name of <see cref="TikConnectionExtensions.LoadListenWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="connection">Unused.</param>
        /// <param name="onChangeCallback">Unused.</param>
        /// <param name="onDeletedCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        /// <param name="parameters">Unused.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(ListenMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static ITikCommand LoadListenWithCallback<TEntity>(this ITikConnection connection,
            Action<TEntity> onChangeCallback,
            Action<string>? onDeletedCallback = null,
            Action<Exception>? onExceptionCallback = null,
            params ITikCommandParameter[] parameters)
            where TEntity : new()
            => throw Removed(ListenMessage);

        /// <summary>The 4.x name of <see cref="TikCommandExtensions.LoadWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="command">Unused.</param>
        /// <param name="onLoadItemCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        /// <param name="onDoneCallback">Unused.</param>
        [Obsolete(LoadMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void LoadWithCallback<TEntity>(this ITikCommand command,
            Action<TEntity> onLoadItemCallback,
            Action<Exception>? onExceptionCallback = null,
            Action? onDoneCallback = null)
            where TEntity : new()
            => throw Removed(LoadMessage);

        /// <summary>The 4.x name of <see cref="TikCommandExtensions.LoadListenWithCallbackAsync{TEntity}"/>.</summary>
        /// <typeparam name="TEntity">Unused.</typeparam>
        /// <param name="command">Unused.</param>
        /// <param name="onChangeCallback">Unused.</param>
        /// <param name="onDeletedCallback">Unused.</param>
        /// <param name="onExceptionCallback">Unused.</param>
        [Obsolete(ListenMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void LoadListenWithCallback<TEntity>(this ITikCommand command,
            Action<TEntity> onChangeCallback,
            Action<string>? onDeletedCallback = null,
            Action<Exception>? onExceptionCallback = null)
            where TEntity : new()
            => throw Removed(ListenMessage);
    }
}
