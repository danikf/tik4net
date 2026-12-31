using System;
using System.Threading;

namespace tik4net.Cli
{
    /// <summary>
    /// How many reads on the wire carry their own length: a windowed or counted print, or the schema-store key. While
    /// any is, the MAC-layer datagram-loss heuristic stands down (<c>CliConnectionBase.IsCountedReadInFlight</c>),
    /// because the read itself finds a lost datagram by its count. One per connection, shared by the collaborators
    /// that send such reads.
    /// </summary>
    internal sealed class CliCountedReads
    {
        private int _depth;
        private int _retakeable;

        /// <summary>Whether a counted read is on the wire.</summary>
        internal bool InFlight => Volatile.Read(ref _depth) > 0;

        /// <summary>Whether the read on the wire is a window of more than one row, which its reader takes again with fewer
        /// when the answer is refused as incomplete.</summary>
        internal bool RetakeableWindowInFlight => Volatile.Read(ref _retakeable) > 0;

        /// <summary>Marks a counted read on the wire until the result is disposed.</summary>
        /// <param name="retakeableWindow">See <see cref="RetakeableWindowInFlight"/>.</param>
        internal Scope Enter(bool retakeableWindow = false)
        {
            Interlocked.Increment(ref _depth);
            if (retakeableWindow)
                Interlocked.Increment(ref _retakeable);
            return new Scope(this, retakeableWindow);
        }

        /// <summary>One counted read; disposing it ends it.</summary>
        internal readonly struct Scope : IDisposable
        {
            private readonly CliCountedReads _owner;

            private readonly bool _retakeableWindow;

            internal Scope(CliCountedReads owner, bool retakeableWindow)
            {
                _owner = owner;
                _retakeableWindow = retakeableWindow;
            }

            public void Dispose()
            {
                Interlocked.Decrement(ref _owner._depth);
                if (_retakeableWindow)
                    Interlocked.Decrement(ref _owner._retakeable);
            }
        }
    }
}
