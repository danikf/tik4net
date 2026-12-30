using System;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects.TikSystem
{
    /// <summary>
    /// The <c>/system/backup/save</c> command: saves the router's configuration to a <c>.backup</c> file. It has no entity
    /// and returns nothing; the file is a row of <c>/file</c>.
    /// </summary>
    public static class SystemBackupSaveCommandExtensions
    {
        private const string Command = "/system/backup/save";

        /// <summary>
        /// Saves the router's configuration to the file <c><paramref name="name"/>.backup</c> (<c>/system/backup/save</c>),
        /// encrypted with <paramref name="password"/> when one is given.
        /// </summary>
        /// <remarks>
        /// The method returns once the command has ended. RouterOS 7.21 lists the file a moment later;
        /// <see cref="FileConnectionExtensions.DownloadFile"/> waits for it. Without a password the file is not encrypted (RouterOS 6.43 and
        /// later). An existing file of the same name is replaced. On WinBox native the command is the Files window's
        /// <i>Backup</i>.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file name without <c>.backup</c>; <see langword="null"/> lets the router name it after its
        /// identity and the date.</param>
        /// <param name="password">The password that encrypts the file; <see langword="null"/> leaves it unencrypted.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public static void SaveBackup(this ITikConnection connection, string? name = null, string? password = null)
            => BuildCommand(connection, name, password).ExecuteNonQuery();

        /// <summary>Saves the router's configuration to a <c>.backup</c> file; see <see cref="SaveBackup"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file name without <c>.backup</c>; <see langword="null"/> lets the router name it.</param>
        /// <param name="password">The password that encrypts the file; <see langword="null"/> leaves it unencrypted.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public static Task SaveBackupAsync(this ITikConnection connection, string? name = null, string? password = null,
            CancellationToken cancellationToken = default(CancellationToken))
            => BuildCommand(connection, name, password).ExecuteNonQueryAsync(cancellationToken);

        private static ITikCommand BuildCommand(ITikConnection connection, string? name, string? password)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            var command = connection.CreateCommand(Command);
            if (name != null)
                command.AddParameter("name", name);
            if (password != null)
                command.AddParameter("password", password);
            return command;
        }
    }
}
