using System;
using System.Threading;
using tik4net.Diagnostics;

namespace tik4net.Connection
{
    /// <summary>
    /// One <c>ExecuteWithCallback</c> run as the caller sees it: the caller's three callbacks, called the same way on
    /// every transport. <c>onDone</c> fires when the command ends without an error (it finished, or the caller's
    /// <c>Cancel()</c> or <c>Close()</c> stopped it), and not after an error, which reaches <c>errorCallback</c> alone.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The caller's code never throws into a transport.</b> A row callback runs inside a transport's read — the
    /// binary API's tag pump, a polled monitor's worker, a terminal read that is still taking a ping's lines — and an
    /// exception let through there left the terminal mid-command for the next one to misread, or ended a background
    /// thread and the process with it. So <see cref="Rows"/> catches it, and the run ends the way every other
    /// failure ends one: the command is stopped as <c>Cancel()</c> stops it (the connection stays in step), no
    /// further row is delivered, and <c>errorCallback</c> receives one trap naming the exception. An exception from
    /// <c>errorCallback</c> or <c>onDone</c>, which are the run's last word, is caught and written to the wire trace
    /// (channel <c>callback</c>): the monitor has already ended and there is nothing left to deliver it to.
    /// </para>
    /// <para>
    /// The commands wrap the caller's callbacks with this rather than changing the engines underneath: the API's
    /// bounded reads and the polling monitor engine keep their own <c>onDone</c>, which means "ended" there.
    /// </para>
    /// </remarks>
    internal sealed class TikCallbackEnding
    {
        private const string TraceChannel = "callback";

        private volatile bool _errorReported;
        private int _rowCallbackFailed;

        /// <summary>True once the caller's row callback has thrown: the run is ending because of it.</summary>
        internal bool RowCallbackFailed => Volatile.Read(ref _rowCallbackFailed) != 0;

        /// <summary>
        /// The caller's row callback as the transport may call it: an exception from it is reported once through
        /// <paramref name="errorCallback"/>, <paramref name="stop"/> stops the command, and later rows are dropped.
        /// </summary>
        /// <param name="oneResponseCallback">The caller's row callback.</param>
        /// <param name="errorCallback">The caller's error callback, if any.</param>
        /// <param name="stop">Stops the command the way the command's own <c>Cancel()</c> does.</param>
        internal Action<ITikReSentence> Rows(Action<ITikReSentence>? oneResponseCallback,
            Action<ITikTrapSentence>? errorCallback, Action stop)
            => row =>
            {
                if (oneResponseCallback == null || RowCallbackFailed)
                    return;
                try
                {
                    oneResponseCallback(row);
                }
                catch (Exception ex)
                {
                    if (Interlocked.Exchange(ref _rowCallbackFailed, 1) != 0)
                        return;
                    Trace("the row callback threw; stopping the command: " + ex);
                    Report(RowCallbackTrap(ex), errorCallback);
                    try { stop(); }
                    catch (Exception stopFailure)
                    {
                        // The command ends anyway: a cancel that could not be sent means the connection is going, and
                        // its loss ends the run.
                        Trace("stopping the command after its row callback threw failed: " + stopFailure);
                    }
                }
            };

        /// <summary>
        /// Records that an error was reported, then passes it to the caller's callback, if any. After the row
        /// callback has failed, the run is ending because of that, and a later error is not reported.
        /// </summary>
        internal void Error(ITikTrapSentence trap, Action<ITikTrapSentence>? errorCallback)
        {
            if (RowCallbackFailed)
                return;
            Report(trap, errorCallback);
        }

        /// <summary>Calls the caller's <paramref name="onDoneCallback"/> unless an error was reported in this run.</summary>
        internal void Done(Action? onDoneCallback)
        {
            if (_errorReported || onDoneCallback == null)
                return;
            try { onDoneCallback(); }
            catch (Exception ex) { Trace("onDoneCallback threw, after the run had ended: " + ex); }
        }

        private void Report(ITikTrapSentence trap, Action<ITikTrapSentence>? errorCallback)
        {
            _errorReported = true;
            if (errorCallback == null)
                return;
            try { errorCallback(trap); }
            catch (Exception ex) { Trace("errorCallback threw, after the run had ended: " + ex); }
        }

        /// <summary>The trap a row callback's exception is reported as; it keeps the exception (<see cref="RowCallbackExceptionOf"/>).</summary>
        internal static TikTrapSentenceResult RowCallbackTrap(Exception ex) => new RowCallbackFailure(ex);

        /// <summary>
        /// The exception <paramref name="trap"/> reports when it is a row callback's (<see cref="RowCallbackTrap"/>), else
        /// <c>null</c> — for a layer whose error callback takes an <see cref="Exception"/> (the O/R mapper's
        /// <c>LoadWithCallback</c>), which hands the caller their own exception rather than a trap restating it.
        /// </summary>
        internal static Exception? RowCallbackExceptionOf(ITikTrapSentence trap) => (trap as RowCallbackFailure)?.Exception;

        private sealed class RowCallbackFailure : TikTrapSentenceResult
        {
            internal RowCallbackFailure(Exception exception)
                : base("The row callback threw " + FromException(exception).Message
                    + "; the command was stopped and no further rows are delivered.")
            {
                Exception = exception;
            }

            internal Exception Exception { get; }
        }

        private static void Trace(string note)
        {
            if (TikWireTrace.Enabled)
                TikWireTrace.Emit(TraceChannel, TikWireDir.Note, note);
        }
    }
}
