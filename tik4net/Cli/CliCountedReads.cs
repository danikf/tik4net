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

        /// <summary>Whether a counted read is on the wire.</summary>
        internal bool InFlight => Volatile.Read(ref _depth) > 0;

        /// <summary>Marks a counted read on the wire until the result is disposed.</summary>
        internal Scope Enter()
        {
            Interlocked.Increment(ref _depth);
            return new Scope(this);
        }

        /// <summary>One counted read; disposing it ends it.</summary>
        internal readonly struct Scope : IDisposable
        {
            private readonly CliCountedReads _owner;

            internal Scope(CliCountedReads owner) => _owner = owner;

            public void Dispose() => Interlocked.Decrement(ref _owner._depth);
        }
    }
}
