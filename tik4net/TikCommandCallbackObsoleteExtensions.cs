using System;

namespace tik4net
{
    /// <summary>
    /// The previous name of the callback-based execute, kept only so that 3.x code fails to compile with an
    /// explanation instead of silently binding to something else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>ExecuteAsync(onRow, onError, onDone)</c> returned <c>void</c> and reported its ending through two more
    /// callbacks. Its successor, <see cref="ITikCommand.ExecuteWithCallbackAsync"/>, takes the row callback and a
    /// <see cref="System.Threading.CancellationToken"/> and returns the <see cref="System.Threading.Tasks.Task"/> that
    /// ends with the run, so the old call shape cannot be kept.
    /// </para>
    /// <para>
    /// It is an extension method rather than a member, so that <see cref="ITikCommand"/> — an interface
    /// callers implement — carries only the name that stays.
    /// </para>
    /// </remarks>
    public static class TikCommandCallbackObsoleteExtensions
    {
        private const string Message =
            "Renamed to ExecuteWithCallbackAsync(onRow, cancellationToken): it calls you back on a background thread "
            + "for each row, and its Task ends when the run does; cancel the token to stop it.";

        /// <summary>The 3.x name of <see cref="ITikCommand.ExecuteWithCallbackAsync"/>.</summary>
        /// <param name="command">Unused.</param>
        /// <param name="oneResponseCallback">Unused.</param>
        /// <param name="errorCallback">Unused.</param>
        /// <param name="onDoneCallback">Unused.</param>
        [Obsolete(Message, true)]
        public static void ExecuteAsync(this ITikCommand command,
            Action<ITikReSentence> oneResponseCallback,
            Action<ITikTrapSentence>? errorCallback = null,
            Action? onDoneCallback = null)
            => throw new NotSupportedException(Message);
    }
}
