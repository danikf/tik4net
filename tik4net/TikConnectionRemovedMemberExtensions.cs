using System;
using System.ComponentModel;

namespace tik4net
{
    /// <summary>
    /// The <see cref="ITikConnection"/> members 5.0 removed, kept only so that 4.x code fails to compile with the
    /// replacement in the message (CS0619) instead of "does not contain a definition" (CS1061).
    /// </summary>
    /// <remarks>
    /// Each is <c>[Obsolete(..., error: true)]</c> and hidden from IntelliSense, so it is never called; the body throws
    /// should it be reached by reflection.
    /// </remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class TikConnectionRemovedMemberExtensions
    {
        private const string CreateCommandFormatMessage =
            "Removed in 5.0. Call CreateCommand() and set DefaultParameterFormat, or pass the format with the command "
            + "text: CreateCommand(commandText, defaultParameterFormat, parameters).";

        /// <summary>Removed in 5.0: call <see cref="ITikConnection.CreateCommand()"/> and set
        /// <see cref="ITikCommand.DefaultParameterFormat"/>.</summary>
        /// <param name="connection">Unused.</param>
        /// <param name="defaultParameterFormat">Unused.</param>
        /// <returns>Never returns.</returns>
        [Obsolete(CreateCommandFormatMessage, true)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static ITikCommand CreateCommand(this ITikConnection connection,
            TikCommandParameterFormat defaultParameterFormat)
            => throw new NotSupportedException(CreateCommandFormatMessage);
    }
}
