using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace tik4net
{
    /// <summary>
    /// The <see cref="ITikCommand"/> members 5.0 removed, kept only so that 4.x code fails to compile with the replacement
    /// in the message (CS0619) instead of "does not contain a definition" (CS1061).
    /// </summary>
    /// <remarks>
    /// Each is <c>[Obsolete(..., error: true)]</c> and hidden from IntelliSense, so it is never called; the body throws
    /// should it be reached by reflection.
    /// </remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class TikCommandRemovedMemberExtensions
    {
        private const string CallbackMessage =
            "Replaced in 5.0 by ExecuteWithCallbackAsync(onRow, cancellationToken): the returned Task ends when the run "
            + "does (completed; cancelled by the token; faulted with the router's error, a lost connection or the row "
            + "callback's exception), so errorCallback and onDoneCallback are the task's outcome.";

        private const string CancelMessage =
            "Replaced in 5.0: pass a CancellationToken to ExecuteWithCallbackAsync (or LoadWithCallbackAsync / "
            + "LoadListenWithCallbackAsync) and cancel it — from any thread, the row callback included — then await the "
            + "returned Task to wait until the run has stopped (task.Wait(timeout) for a bounded wait).";

        private const string DurationMessage =
            "Removed in 5.0. Call ExecuteListWithDuration(duration) and catch TikCommandAbortException: its Message is the "
            + "abort reason, its InnerException the cause, and its ReceivedRows the rows read before the abort.";

        private static NotSupportedException Removed(string message) => new NotSupportedException(message);

        /// <summary>Replaced in 5.0 by <see cref="ITikCommand.ExecuteWithCallbackAsync"/>.</summary>
        /// <param name="command">Unused.</param>
        /// <param name="oneResponseCallback">Unused.</param>
        /// <param name="errorCallback">Unused.</param>
        /// <param name="onDoneCallback">Unused.</param>
        [Obsolete(CallbackMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void ExecuteWithCallback(this ITikCommand command, Action<ITikReSentence> oneResponseCallback,
            Action<ITikTrapSentence>? errorCallback = null, Action? onDoneCallback = null) => throw Removed(CallbackMessage);

        /// <summary>Replaced in 5.0: cancel the token passed to <see cref="ITikCommand.ExecuteWithCallbackAsync"/>.</summary>
        /// <param name="command">Unused.</param>
        [Obsolete(CancelMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void Cancel(this ITikCommand command) => throw Removed(CancelMessage);

        /// <summary>Replaced in 5.0: cancel the token passed to <see cref="ITikCommand.ExecuteWithCallbackAsync"/> and await its task.</summary>
        /// <param name="command">Unused.</param>
        [Obsolete(CancelMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void CancelAndJoin(this ITikCommand command) => throw Removed(CancelMessage);

        /// <summary>Replaced in 5.0: cancel the token passed to <see cref="ITikCommand.ExecuteWithCallbackAsync"/> and wait for its task.</summary>
        /// <param name="command">Unused.</param>
        /// <param name="timeout">Unused.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(CancelMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static bool CancelAndJoin(this ITikCommand command, TimeSpan timeout) => throw Removed(CancelMessage);

        /// <summary>Removed in 5.0: call <see cref="ITikCommand.ExecuteListWithDuration(TimeSpan)"/> and catch
        /// <see cref="TikCommandAbortException"/>, whose <see cref="TikCommandAbortException.ReceivedRows"/> are the partial result.</summary>
        /// <param name="command">Unused.</param>
        /// <param name="duration">Unused.</param>
        /// <param name="wasAborted">Never set.</param>
        /// <param name="abortReason">Never set.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(DurationMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static IEnumerable<ITikReSentence> ExecuteListWithDuration(this ITikCommand command, TimeSpan duration,
            out bool wasAborted, out string? abortReason) => throw Removed(DurationMessage);
    }
}
