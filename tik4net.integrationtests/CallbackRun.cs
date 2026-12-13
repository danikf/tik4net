using System;
using System.Threading;
using System.Threading.Tasks;

namespace tik4net.integrationtests
{
    /// <summary>
    /// A running <c>ExecuteWithCallbackAsync</c> / <c>Load…WithCallbackAsync</c> together with the token that stops it,
    /// for the tests that start a monitor, look at what arrives, and stop it.
    /// </summary>
    internal sealed class CallbackRun : IDisposable
    {
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private CallbackRun(Func<CancellationToken, Task> start)
        {
            Task = start(_cts.Token);
        }

        /// <summary>Starts the run, handing <paramref name="start"/> the token that <see cref="Stop"/> cancels.</summary>
        internal static CallbackRun Start(Func<CancellationToken, Task> start) => new CallbackRun(start);

        internal Task Task { get; }

        /// <summary>True until the run has ended, however it ended.</summary>
        internal bool IsRunning => !Task.IsCompleted;

        /// <summary>The exception the run ended with, or <c>null</c> (still running, completed or cancelled).</summary>
        internal Exception Error => Task.IsFaulted ? Task.Exception.InnerException : null;

        /// <summary>Cancels the run and waits until it has ended; false when it is still running after <paramref name="timeout"/>.</summary>
        internal bool Stop(TimeSpan? timeout = null)
        {
            _cts.Cancel();
            return Ended(timeout ?? TimeSpan.FromSeconds(30));
        }

        /// <summary>Waits until the run has ended by itself; false when it is still running after <paramref name="timeout"/>.</summary>
        /// <remarks>
        /// Polls <see cref="System.Threading.Tasks.Task.IsCompleted"/> rather than blocking in <c>Task.Wait</c>: a run's
        /// task runs its continuations asynchronously, and on .NET Framework that wakes a blocked <c>Wait</c> through the
        /// thread pool too, which can be starved for seconds. A faulted or cancelled run has ended as well.
        /// </remarks>
        internal bool Ended(TimeSpan timeout) => SpinWait.SpinUntil(() => Task.IsCompleted, timeout);

        public void Dispose()
        {
            Stop();
            _cts.Dispose();
        }
    }
}
