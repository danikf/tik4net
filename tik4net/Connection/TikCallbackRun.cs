using System;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Diagnostics;

namespace tik4net.Connection
{
    /// <summary>
    /// One <c>ExecuteWithCallbackAsync</c> run as the caller sees it, the same on every transport: the caller's row
    /// callback, the <see cref="Task"/> that ends with the run, and the token that stops it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A command starts the run on its own engine (the binary API's tag pump, a polled monitor's worker, the fake's
    /// thread) with the three hooks this class hands it: <see cref="Rows"/>, <see cref="Error"/> and <see cref="Ended"/>,
    /// and gives back how to stop it (<see cref="Started"/>). The task completes in <see cref="Ended"/> only, once the
    /// command no longer runs, so whatever awaits it may run the command again at once.
    /// </para>
    /// <para>
    /// How the run ended decides how the task ends: by itself, or because the caller closed the connection — completed;
    /// stopped by the caller's token — <see cref="TaskStatus.Canceled"/>; a router error — faulted with the classified
    /// trap (<see cref="TikTrapClassifier"/>); a lost connection — faulted with <see cref="TikCommandFatalException"/>; the
    /// caller's row callback threw — faulted with that exception. The first reason recorded wins.
    /// </para>
    /// <para>
    /// <b>The caller's code never throws into a transport.</b> A row callback runs inside a transport's read, and an
    /// exception let through there left a terminal mid-command for the next one to misread, or ended a background
    /// thread and the process with it. So <see cref="Rows"/> catches it and stops the run, and the task reports it.
    /// </para>
    /// <para>
    /// The stop the caller's token asks for is sent on a thread of its own, not the thread pool's, so that a pool with
    /// no thread to spare (on .NET Framework it adds one only every half second or so) cannot hold a cancel back:
    /// <see cref="CancellationTokenSource.Cancel()"/> returns at once from any thread, the run's own callback included, and a stop that fails (a router that never
    /// answers the cancel) faults the task with that failure rather than throwing out of <c>Cancel()</c>. The stop after a
    /// row callback threw is sent at once, on the transport's thread. Continuations run asynchronously, never on the
    /// transport's thread.
    /// </para>
    /// </remarks>
    internal sealed class TikCallbackRun
    {
        internal const string TraceChannel = "callback";

        private readonly ITikCommand _command;
        private readonly CancellationToken _cancellationToken;
        private readonly TaskCompletionSource<object?> _completion =
            new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        private CancellationTokenRegistration _registration;
        private Action? _stop;
        private Exception? _failure;
        private int _stopRequested;
        private int _stopDispatched;
        private int _ended;

        internal TikCallbackRun(ITikCommand command, CancellationToken cancellationToken)
        {
            _command = command;
            _cancellationToken = cancellationToken;
        }

        /// <summary>Completes when the run has ended, however it ended.</summary>
        internal Task Task => _completion.Task;

        private bool Stopping => Volatile.Read(ref _stopRequested) != 0 || Volatile.Read(ref _ended) != 0
            || _cancellationToken.IsCancellationRequested;

        /// <summary>
        /// The caller's row callback as the transport may call it: rows after a stop was asked for are dropped, and an
        /// exception from it ends the run with that exception.
        /// </summary>
        internal Action<ITikReSentence> Rows(Action<ITikReSentence> onRow)
            => row =>
            {
                if (Stopping)
                    return;
                try
                {
                    onRow(row);
                }
                catch (Exception ex)
                {
                    // Stopped here, on the transport's thread, before it reads on: a streamed CLI monitor is interrupted
                    // before its next line rather than run to its count.
                    Trace("the row callback threw; stopping the command: " + ex);
                    Fail(ex);
                    RequestStop(inline: true);
                }
            };

        /// <summary>The transport's report of an error: it ends the run, and the run is stopped should it go on.</summary>
        internal void Error(ITikTrapSentence trap)
        {
            Fail(ToException(trap));
            RequestStop();
        }

        /// <summary>
        /// The transport's report that the run is over and the command no longer runs. Called once, on every ending.
        /// </summary>
        internal void Ended()
        {
            if (Interlocked.Exchange(ref _ended, 1) != 0)
                return;
            _registration.Dispose();
            var failure = Volatile.Read(ref _failure);
            if (failure != null)
                _completion.TrySetException(failure);
            else if (_cancellationToken.IsCancellationRequested)
                _completion.TrySetCanceled(_cancellationToken);
            else
                _completion.TrySetResult(null);
        }

        /// <summary>
        /// Hands over how to stop the run, once the transport has started it: the caller's token now stops it, and a stop
        /// asked for before this (a row callback that threw on the first row) is sent.
        /// </summary>
        internal void Started(Action stop)
        {
            Volatile.Write(ref _stop, stop);
            if (Volatile.Read(ref _stopRequested) != 0)
                Dispatch(stop, inline: false);
            if (_cancellationToken.CanBeCanceled && Volatile.Read(ref _ended) == 0)
                _registration = _cancellationToken.Register(() => RequestStop(inline: false));
        }

        private void Fail(Exception exception) => Interlocked.CompareExchange(ref _failure, exception, null);

        private void RequestStop(bool inline = false)
        {
            if (Interlocked.Exchange(ref _stopRequested, 1) != 0)
                return;
            var stop = Volatile.Read(ref _stop);
            if (stop != null)
                Dispatch(stop, inline);
        }

        // inline: on the calling thread, which is the transport's own (a row callback that threw); otherwise on a thread
        // of its own, so the caller's Cancel() returns at once, a failing stop cannot throw out of it, and a starved
        // thread pool cannot delay it. A stop is sent once per run, so the thread is cheap.
        private void Dispatch(Action stop, bool inline)
        {
            if (Interlocked.Exchange(ref _stopDispatched, 1) != 0 || Volatile.Read(ref _ended) != 0)
                return;
            if (inline)
                Stop(stop);
            else
                new Thread(() => Stop(stop)) { IsBackground = true, Name = "tik4net callback stop" }.Start();
        }

        private void Stop(Action stop)
        {
            if (Volatile.Read(ref _ended) != 0)
                return;
            try
            {
                stop();
            }
            catch (Exception ex)
            {
                // The run may not end now: a router that never answered the cancel is a connection in trouble.
                Trace("stopping the command failed: " + ex);
                _completion.TrySetException(ex);
            }
        }

        // A trap the router sent is classified as every command's trap is; one built from an exception is that
        // exception, and a lost connection (an exception that is not a command error) is TikCommandFatalException.
        private Exception ToException(ITikTrapSentence trap)
        {
            var cause = (trap as TikTrapSentenceResult)?.Cause;
            if (cause is TikCommandException)
                return cause;
            if (cause != null)
                return new TikCommandFatalException(_command, trap.Message, cause);
            return TikTrapClassifier.ToException(TikTrapClassifier.Classify(trap.Message), _command, trap);
        }

        private static void Trace(string note)
        {
            if (TikWireTrace.Enabled)
                TikWireTrace.Emit(TraceChannel, TikWireDir.Note, note);
        }
    }
}
