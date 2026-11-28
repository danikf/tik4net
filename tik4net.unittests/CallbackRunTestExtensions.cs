#nullable enable

using System;
using System.Threading.Tasks;

namespace tik4net.unittests
{
    /// <summary>Reading the outcome of an <c>ExecuteWithCallbackAsync</c> task in a synchronous test.</summary>
    internal static class CallbackRunTestExtensions
    {
        /// <summary>Waits until the run has ended, however it ended; false when it is still running after <paramref name="timeout"/>.</summary>
        /// <remarks>
        /// Polls <see cref="Task.IsCompleted"/> rather than blocking in <see cref="Task.Wait(TimeSpan)"/>: a run's task
        /// runs its continuations asynchronously, and on .NET Framework that wakes a blocked <c>Wait</c> through the thread
        /// pool too, which the parallel unit tests can starve for seconds. The task's state is set at once.
        /// </remarks>
        internal static bool Ended(this Task run, TimeSpan timeout)
            => System.Threading.SpinWait.SpinUntil(() => run.IsCompleted, timeout);

        /// <summary>The exception a faulted run ended with, or <c>null</c>.</summary>
        internal static Exception? Error(this Task run) => run.IsFaulted ? run.Exception!.InnerException : null;
    }
}
