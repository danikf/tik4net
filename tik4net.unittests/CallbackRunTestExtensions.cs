#nullable enable

using System;
using System.Threading.Tasks;

namespace tik4net.unittests
{
    /// <summary>Reading the outcome of an <c>ExecuteWithCallbackAsync</c> task in a synchronous test.</summary>
    internal static class CallbackRunTestExtensions
    {
        /// <summary>Waits until the run has ended, however it ended; false when it is still running after <paramref name="timeout"/>.</summary>
        internal static bool Ended(this Task run, TimeSpan timeout)
        {
            try
            {
                return run.Wait(timeout);
            }
            catch (AggregateException)
            {
                return true;   // faulted or cancelled: it has ended
            }
        }

        /// <summary>The exception a faulted run ended with, or <c>null</c>.</summary>
        internal static Exception? Error(this Task run) => run.IsFaulted ? run.Exception!.InnerException : null;
    }
}
