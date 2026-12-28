using System;
using System.Collections.Generic;
using tik4net.Connection;

namespace tik4net.Cli
{
    /// <summary>
    /// The commands RouterOS asks about at the console before it acts, and the key that confirms each. The CLI layer
    /// answers the question for these commands, as the binary API and REST never ask it.
    /// </summary>
    /// <remarks>
    /// <c>/system reboot</c> answers its echo with <c>Reboot, yes? [y/N]: </c> and <c>/system shutdown</c> with
    /// <c>Shutdown, yes? [y/N]: </c>, with no prompt until a key answers it — the same text on 6.49.21, 7.21.5 and 7.25.3
    /// (findings-cli §8). Only a command the library builds from its API path is answered: a raw command is sent as written
    /// (<c>CreateRawCommand</c>), and its question stays the caller's. A command is on this list only once its question has
    /// been read on a router; another command that asks is not answered, and runs into the receive deadline.
    /// </remarks>
    internal static class CliConfirmedCommands
    {
        private static readonly Dictionary<string, string> Answers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["/system/reboot"] = "y",
            ["/system/shutdown"] = "y",
        };

        /// <summary>The key that confirms <paramref name="apiPath"/>, or <c>null</c> when the command is not on the list.</summary>
        /// <param name="apiPath">The command in API form, <c>/system/reboot</c>, in any spelling <see cref="TikPath.Normalize"/> reads.</param>
        internal static string? AnswerFor(string apiPath)
            => Answers.TryGetValue(TikPath.Normalize(apiPath), out string? answer) ? answer : null;
    }

    /// <summary>What became of a confirmed command at the console (<see cref="ICliTerminal.SendConfirmedCommandAsync"/>).</summary>
    internal readonly struct CliConfirmedAnswer
    {
        private CliConfirmedAnswer(bool asked, bool stayedUp, string text)
        {
            Asked = asked;
            StayedUp = stayedUp;
            Text = text;
        }

        /// <summary>The router asked its question and the key went out.</summary>
        internal bool Asked { get; }

        /// <summary>After the key the prompt came back: the router did not carry the command out.</summary>
        internal bool StayedUp { get; }

        /// <summary>Not asked: the command's answer, cleaned (a refusal, or nothing). Asked: what followed the key.</summary>
        internal string Text { get; }

        /// <summary>The router answered with a prompt instead of the question; nothing was typed.</summary>
        internal static CliConfirmedAnswer NotAsked(string cleanedAnswer) => new CliConfirmedAnswer(false, false, cleanedAnswer);

        /// <summary>The key went out and the router ended the session, or stopped answering.</summary>
        internal static CliConfirmedAnswer CarriedOut(string afterKey) => new CliConfirmedAnswer(true, false, afterKey);

        /// <summary>The key went out and the prompt came back.</summary>
        internal static CliConfirmedAnswer ReturnedToPrompt(string afterKey) => new CliConfirmedAnswer(true, true, afterKey);
    }
}
