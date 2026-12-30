using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Cli;
using tik4net.Connection;
using tik4net.Helpers;

namespace tik4net.Objects
{
    /// <summary>
    /// The <c>/export</c> command: the router's configuration as a script, returned as text (<see cref="Export"/>) or
    /// written to a file on the router (<see cref="ExportToFile(ITikConnection, string, bool)"/>). It has no entity.
    /// </summary>
    /// <remarks>
    /// Secrets are left out unless asked for, on RouterOS 6 as well, where the console's own default is to include them.
    /// WinBox native has no window that exports: both throw <see cref="TikPathNotMappedException"/> there and send nothing.
    /// </remarks>
    public static class ExportCommandExtensions
    {
        private const string HideSensitive = "hide-sensitive";   // RouterOS 7's default and still accepted there
        private const string ShowSensitive = "show-sensitive";   // RouterOS 7 only: 6 shows the secrets without it
        private const string ErrorLine = "#error exporting";

        /// <summary>
        /// Returns the configuration of <paramref name="menu"/>, or of the whole router, as a RouterOS script.
        /// </summary>
        /// <remarks>
        /// <para>The text is what the router prints, lines separated by CR LF; it starts with a comment naming the date and the
        /// version, so two exports of an unchanged router differ in that line.</para>
        /// <para>
        /// The export runs inside one command, so a large configuration has to end within
        /// <see cref="TikConnectionSetup.ReceiveTimeout"/>. RouterOS 7 returns it over the API, REST and the CLI transports;
        /// RouterOS 6 over the CLI transports only. Elsewhere use <see cref="ExportToFile(ITikConnection, string, bool)"/>.
        /// </para>
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="menu">The menu to export with everything below it, e.g. <c>/ip/firewall</c>; <see langword="null"/>
        /// exports the whole configuration.</param>
        /// <param name="showSensitive">Include passwords and keys. The user needs the <c>sensitive</c> policy.</param>
        /// <returns>The script text.</returns>
        /// <exception cref="ArgumentException"><paramref name="menu"/> is not a menu path. Nothing is sent.</exception>
        /// <exception cref="TikExportIncompleteException">The router could not export a part of the configuration; the
        /// exception carries the text.</exception>
        /// <exception cref="TikNoSuchCommandException">The router has no such menu, or no export in it.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the export: a missing policy, or RouterOS 6 over the
        /// API.</exception>
        /// <exception cref="TikPathNotMappedException">The connection is WinBox native.</exception>
        public static string Export(this ITikConnection connection, string? menu = null, bool showSensitive = false)
            => ExportInternal(connection, menu, showSensitive, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the configuration of <paramref name="menu"/>, or of the whole router, as a RouterOS script; see
        /// <see cref="Export"/>.
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="menu">The menu to export, e.g. <c>/ip/firewall</c>; <see langword="null"/> exports everything.</param>
        /// <param name="showSensitive">Include passwords and keys.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <returns>The script text.</returns>
        /// <exception cref="ArgumentException"><paramref name="menu"/> is not a menu path. Nothing is sent.</exception>
        /// <exception cref="TikExportIncompleteException">The router could not export a part of the configuration.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the export.</exception>
        public static Task<string> ExportAsync(this ITikConnection connection, string? menu = null, bool showSensitive = false,
            CancellationToken cancellationToken = default(CancellationToken))
            => ExportInternal(connection, menu, showSensitive, cancellationToken);

        /// <summary>
        /// Exports the whole configuration to the file
        /// <c><paramref name="name"/>.rsc</c> on the router. RouterOS 6 and 7.
        /// </summary>
        /// <remarks>
        /// The file is a row of <c>/file</c>; get it with
        /// <see cref="tik4net.Objects.TikSystem.FileConnectionExtensions.DownloadFile"/>. A file of that name is replaced.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file name without <c>.rsc</c>.</param>
        /// <param name="showSensitive">Include passwords and keys. The user needs the <c>sensitive</c> policy.</param>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the export.</exception>
        /// <exception cref="TikPathNotMappedException">The connection is WinBox native.</exception>
        public static void ExportToFile(this ITikConnection connection, string name, bool showSensitive = false)
            => ExportToFileInternal(connection, name, null, showSensitive, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>
        /// Exports the whole configuration to the file
        /// <c><paramref name="name"/>.rsc</c> on the router; see
        /// <see cref="ExportToFile(ITikConnection, string, bool)"/>.
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file name without <c>.rsc</c>.</param>
        /// <param name="showSensitive">Include passwords and keys. The user needs the <c>sensitive</c> policy.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the export.</exception>
        /// <exception cref="TikPathNotMappedException">The connection is WinBox native.</exception>
        public static Task ExportToFileAsync(this ITikConnection connection, string name, bool showSensitive = false,
            CancellationToken cancellationToken = default(CancellationToken))
            => ExportToFileInternal(connection, name, null, showSensitive, cancellationToken);

        /// <summary>
        /// Exports the configuration of <paramref name="menu"/>, with everything below it, to the file
        /// <c><paramref name="name"/>.rsc</c> on the router. RouterOS 6 and 7.
        /// </summary>
        /// <remarks>
        /// The file is a row of <c>/file</c>; get it with
        /// <see cref="tik4net.Objects.TikSystem.FileConnectionExtensions.DownloadFile"/>. A file of that name is replaced.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="menu">The menu to export, e.g. <c>/ip/firewall</c>.</param>
        /// <param name="name">The file name without <c>.rsc</c>.</param>
        /// <param name="showSensitive">Include passwords and keys. The user needs the <c>sensitive</c> policy.</param>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty, or
        /// <paramref name="menu"/> is not a menu path. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchCommandException">The router has no such menu, or no export in it.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the export.</exception>
        /// <exception cref="TikPathNotMappedException">The connection is WinBox native.</exception>
        public static void ExportToFile(this ITikConnection connection, string menu, string name, bool showSensitive = false)
            => ExportToFileInternal(connection, name, menu ?? string.Empty, showSensitive, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>
        /// Exports the configuration of <paramref name="menu"/>, with everything below it, to the file
        /// <c><paramref name="name"/>.rsc</c> on the router; see
        /// <see cref="ExportToFile(ITikConnection, string, string, bool)"/>.
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="menu">The menu to export, e.g. <c>/ip/firewall</c>.</param>
        /// <param name="name">The file name without <c>.rsc</c>.</param>
        /// <param name="showSensitive">Include passwords and keys. The user needs the <c>sensitive</c> policy.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty, or
        /// <paramref name="menu"/> is not a menu path. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchCommandException">The router has no such menu, or no export in it.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the export.</exception>
        /// <exception cref="TikPathNotMappedException">The connection is WinBox native.</exception>
        public static Task ExportToFileAsync(this ITikConnection connection, string menu, string name, bool showSensitive = false,
            CancellationToken cancellationToken = default(CancellationToken))
            => ExportToFileInternal(connection, name, menu ?? string.Empty, showSensitive, cancellationToken);

        private static async Task<string> ExportInternal(ITikConnection connection, string? menu, bool showSensitive,
            CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            string path = MenuPath(menu);
            RefuseWinboxNative(connection, path);

            string text;
            try
            {
                text = await connection.ExecuteScriptAsync(path + "/export " + Sensitivity(showSensitive), cancellationToken).ConfigureAwait(false);
            }
            catch (TikCommandTrapException) when (IsConsole(connection))
            {
                // RouterOS 6 has no as-string, but its console prints the export. It refuses show-sensitive, its default.
                string line = ConsolePath(path) + (showSensitive ? "" : " " + HideSensitive);
                text = await ((ITikCliConnection)connection).CreateRawCommand(line).ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            }

            // A script that fails returns its message as its output; an export always starts with its comment.
            if (!text.StartsWith("#", StringComparison.Ordinal))
                throw TikTrapClassifier.ToException(TikTrapClassifier.Classify(text), connection.CreateCommand(path + "/export"),
                    new TikTrapSentenceResult(text.Trim()));

            string? error = text.Split('\n').FirstOrDefault(l => l.StartsWith(ErrorLine, StringComparison.OrdinalIgnoreCase));
            return error == null ? text : throw new TikExportIncompleteException(error.Trim(), text);
        }

        private static async Task ExportToFileInternal(ITikConnection connection, string name, string? menu, bool showSensitive,
            CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));
            string path = MenuPath(menu);
            RefuseWinboxNative(connection, path);

            try { await Send(Sensitivity(showSensitive)).ConfigureAwait(false); }
            catch (TikCommandTrapException ex) when (showSensitive && IsUnknownArgument(ex))
            {
                await Send(null).ConfigureAwait(false);   // RouterOS 6: the secrets are in without a flag
            }

            Task Send(string? flag)
            {
                ITikCommand command;
                if (IsConsole(connection))
                {
                    command = ((ITikCliConnection)connection).CreateRawCommand(ConsolePath(path) + " file=\"" + CliCommandBuilder.EscapeInsideQuotes(name) + "\""
                        + (flag == null ? "" : " " + flag));
                }
                else
                {
                    command = connection.CreateCommandAndParameters(path + "/export", "file", name);
                    if (flag != null)
                        command.AddParameter(flag, string.Empty);
                }
                return command.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        // TikFakeConnection stands in for every transport at once; it gets the API's form.
        private static bool IsConsole(ITikConnection connection) => connection is ITikCliConnection && !(connection is ITikApiConnection);

        private static void RefuseWinboxNative(ITikConnection connection, string path)
        {
            if (connection is ITikWinboxNativeConnection && !(connection is ITikApiConnection))
                throw new TikPathNotMappedException(connection.CreateCommand(path + "/export"), path + "/export",
                    "WinBox native has no window that exports the configuration, so nothing was sent. Export over the API, REST or a "
                    + "CLI transport; WinBox CLI (TikConnectionType.WinboxCli) uses the same port and login.");
        }

        private static string Sensitivity(bool show) => show ? ShowSensitive : HideSensitive;

        // The binary API's and the console's complaint about an argument the command does not have.
        private static bool IsUnknownArgument(TikCommandTrapException ex)
            => ex.Message.Contains("unknown parameter") || ex.Message.Contains("expected end of command");

        // The path goes into a script and a console line, so it may hold nothing but menu words.
        private static string MenuPath(string? menu)
        {
            if (menu == null)
                return string.Empty;
            string[] words = menu.Split(new[] { '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool valid = menu.StartsWith("/", StringComparison.Ordinal) && words.Length > 0
                && words.All(w => w.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'));
            return valid
                ? "/" + string.Join("/", words)
                : throw new ArgumentException("'" + menu + "' is not a menu path such as '/ip/firewall'.", nameof(menu));
        }

        // RouterOS 6 reads a menu path with spaces only.
        private static string ConsolePath(string path) => "/" + (path.TrimStart('/') + "/export").TrimStart('/').Replace('/', ' ');
    }
}
