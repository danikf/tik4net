using System;
using System.Threading;

namespace tik4net.Connection
{
    /// <summary>A public <see cref="TimeSpan"/> timeout in the milliseconds the sockets and read loops count in.</summary>
    internal static class TikTimeouts
    {
        /// <summary>The rule every connection timeout setter states, in its exception message.</summary>
        internal const string Rule =
            "A timeout is positive and at most Int32.MaxValue milliseconds, or Timeout.InfiniteTimeSpan for no bound of its own.";

        /// <summary>
        /// Checks a connection timeout as <c>HttpClient.Timeout</c> does: positive and at most <see cref="int.MaxValue"/>
        /// milliseconds, or <see cref="Timeout.InfiniteTimeSpan"/>. Anything else throws, so the getter returns what was
        /// set.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Zero, negative and not infinite, or longer than
        /// <see cref="int.MaxValue"/> milliseconds.</exception>
        internal static TimeSpan Check(TimeSpan value, string paramName)
            => value == Timeout.InfiniteTimeSpan || (value > TimeSpan.Zero && value.TotalMilliseconds <= int.MaxValue)
                ? value
                : throw new ArgumentOutOfRangeException(paramName, value, Rule);

        /// <summary>
        /// A checked timeout in the milliseconds the sockets and read loops count in: <see cref="Timeout.InfiniteTimeSpan"/>
        /// is <see cref="Timeout.Infinite"/> (-1, which every consumer reads as "no bound of our own"), and a positive span
        /// rounds up, so a sub-millisecond one never becomes 0.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">As <see cref="Check"/>.</exception>
        internal static int ToMilliseconds(TimeSpan value, string paramName)
            => Check(value, paramName) == Timeout.InfiniteTimeSpan
                ? Timeout.Infinite
                : (int)Math.Min(Math.Ceiling(value.TotalMilliseconds), int.MaxValue);

        /// <summary>
        /// The bound for a TCP connect: <paramref name="connectMs"/>, or none of our own when it is ≤ 0, which leaves the
        /// connect to the OS (Windows gives up after about 21 s).
        /// </summary>
        internal static int ConnectBoundMs(int connectMs) => connectMs > 0 ? connectMs : Timeout.Infinite;

        /// <summary>
        /// The bound for a step of the open that nothing else bounds (a TLS handshake, a login exchange, the MAC-layer login,
        /// REST's probe): <paramref name="connectMs"/>, or the receive timeout when it is ≤ 0, so an open never waits
        /// forever unless both are.
        /// </summary>
        /// <remarks>"No bound" is <see cref="int.MaxValue"/>, not <see cref="Timeout.Infinite"/>: the login loops compare
        /// elapsed time against the bound, and a -1 there would end them before they start.</remarks>
        internal static int HandshakeBoundMs(int connectMs, int receiveMs)
            => connectMs > 0 ? connectMs : receiveMs > 0 ? receiveMs : int.MaxValue;
    }
}
