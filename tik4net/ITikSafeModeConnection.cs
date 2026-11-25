namespace tik4net
{
    /// <summary>
    /// RouterOS <b>Safe Mode</b> bound to this connection: while it is held every configuration change is
    /// recorded, and if the connection drops without a release, RouterOS <b>rolls them all back</b>.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="ITikConnection"/> because safe mode needs a persistent, session-bound
    /// channel and stateless REST has none — the rollback would have nothing to be bound to. A transport that
    /// implements this interface also declares <see cref="TikConnectionCapability.SafeMode"/>, so
    /// <c>connection.Supports(TikConnectionCapability.SafeMode)</c> and
    /// <c>connection is ITikSafeModeConnection</c> answer the same question.
    /// <para>
    /// Safe mode is connection-wide state, not a per-command option: any command issued while it is held
    /// takes part in it, and it must not be driven from two threads.
    /// </para>
    /// <para>The binary API uses the scriptable <c>/safe-mode</c> menu (RouterOS 7.18+); native WinBox uses
    /// the M2 Safe Mode toggle, as WinBox does, on RouterOS 6 too; the CLI terminals use the <c>Ctrl+X</c>/<c>Ctrl+D</c> control keys, which also work
    /// on older RouterOS.</para>
    /// </remarks>
    public interface ITikSafeModeConnection
    {
        /// <summary>
        /// Enters Safe Mode on this connection (mirrors <c>/safe-mode/take</c>, the WebFig "Safe Mode"
        /// button, or the terminal <c>Ctrl+X</c>). Call <see cref="SafeModeRelease"/> to keep the changes,
        /// or <see cref="SafeModeUnroll"/> to discard them immediately. Losing the connection in between rolls them
        /// back — that is what safe mode is for. No-op when this connection already holds safe mode.
        /// </summary>
        /// <exception cref="TikConnectionNotOpenException">Connection is not open.</exception>
        /// <exception cref="TikCommandException">RouterOS refused to take safe mode (e.g. already held by another session).</exception>
        /// <exception cref="TikNoSuchCommandException">Over the binary API, a router before 7.18, which has no
        /// <c>/safe-mode</c> menu; the message names that floor. <see cref="TikConnectionCapabilityExtensions.Supports"/>
        /// answers for the transport, not for the router.</exception>
        void SafeModeTake();

        /// <summary>
        /// Commits the changes made since <see cref="SafeModeTake"/> and leaves Safe Mode (mirrors
        /// <c>/safe-mode/release</c> or a second terminal <c>Ctrl+X</c>). After this the changes are
        /// permanent and a later disconnect no longer reverts them. No-op when safe mode is not held.
        /// </summary>
        /// <exception cref="TikConnectionNotOpenException">Connection is not open.</exception>
        /// <exception cref="TikCommandException">RouterOS reported an error releasing safe mode.</exception>
        void SafeModeRelease();

        /// <summary>
        /// Discards every change made since <see cref="SafeModeTake"/> <b>now</b> and leaves Safe Mode (mirrors
        /// <c>/safe-mode/unroll</c>). No-op when safe mode is not held.
        /// <para>The connection stays open where the transport can unroll in place: the binary API, and a terminal on
        /// a router with the scriptable <c>/safe-mode/unroll</c> (RouterOS 7.18+). A transport that cannot — a terminal
        /// on an older router, whose own discard key ends the session too, and WinBox native, which has only take and
        /// release — closes the connection instead, which unrolls the changes: check <see cref="ITikConnection.IsOpened"/>
        /// and open a new connection to continue.</para>
        /// </summary>
        /// <exception cref="TikConnectionNotOpenException">Connection is not open.</exception>
        /// <exception cref="TikCommandException">RouterOS reported an error rolling back safe mode.</exception>
        void SafeModeUnroll();

        /// <summary>
        /// Whether this connection currently holds Safe Mode. Tracked client-side per connection: <c>true</c>
        /// after <see cref="SafeModeTake"/>, <c>false</c> after <see cref="SafeModeRelease"/> /
        /// <see cref="SafeModeUnroll"/>. Useful in a <c>finally</c> block to decide whether to commit or let
        /// the disconnect roll back.
        /// </summary>
        bool IsSafeModeHeld { get; }
    }
}
