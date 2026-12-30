using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Cli;
using tik4net.Connection;
using tik4net.Helpers;

namespace tik4net.Objects.TikSystem
{
    /// <summary>
    /// The files of <c>/file</c> (<see cref="File"/>) by name: download and upload over the connection itself, byte for byte,
    /// delete, rename, and the directories they are in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Moving a file's content:</b> WinBox native (<see cref="TikConnectionType.WinboxNative"/>, <see cref="TikConnectionType.WinboxNativeMac"/>)
    /// transfers a file as WinBox does, on RouterOS 6 and 7 and with no limit on an upload. Every other transport runs
    /// a script on the router (<see cref="ExecuteCommandExtensions.ExecuteScript"/>), which needs RouterOS 7, and takes an
    /// upload of at most <see cref="MaxScriptUploadSize"/> bytes. For a larger file, or RouterOS 6 without WinBox, use SFTP.
    /// </para>
    /// <para>The whole file is held in memory.</para>
    /// </remarks>
    public static class FileConnectionExtensions
    {
        /// <summary>
        /// The largest file, in bytes, that <see cref="UploadFile"/> sends over a transport other than WinBox native: what
        /// RouterOS takes as the <c>contents</c> of a file.
        /// </summary>
        public const int MaxScriptUploadSize = 60000;

        // /file/read takes a chunk-size of 1..32768.
        private const int MaxReadSize = 32768;
        private const int ChunkSize = 24576;

        // MAC-Telnet loses part of a long answer (the router runs ahead of the client), so it is read in shorter ones.
        private const int MacReadSize = 4096;

        // RouterOS 7.21 lists and opens a file a moment after the command that wrote it has ended.
        private static readonly TimeSpan NewFileDelay = TimeSpan.FromSeconds(2);
        private const int RetryDelayMs = 100;

        /// <summary>Downloads the file <paramref name="name"/> and returns its content.</summary>
        /// <remarks>
        /// A file that a command has just written may not be readable at once, so a missing file is looked for again for
        /// two seconds before the exception. See <see cref="FileConnectionExtensions"/> for what each transport can do.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file's name with its extension and directory, as <see cref="File.Name"/> has it
        /// (<c>before-upgrade.backup</c>, <c>flash/setup.rsc</c>).</param>
        /// <returns>The file's bytes; empty for an empty file.</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such file.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the read: a directory, a missing policy, or RouterOS 6
        /// on a transport other than WinBox native.</exception>
        public static byte[] DownloadFile(this ITikConnection connection, string name)
            => DownloadInternal(connection, name, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>Downloads the file <paramref name="name"/> and returns its content; see <see cref="DownloadFile"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file's name with its extension and directory.</param>
        /// <param name="cancellationToken">Cancels the download.</param>
        /// <returns>The file's bytes; empty for an empty file.</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such file.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the read.</exception>
        public static Task<byte[]> DownloadFileAsync(this ITikConnection connection, string name,
            CancellationToken cancellationToken = default(CancellationToken))
            => DownloadInternal(connection, name, cancellationToken);

        /// <summary>
        /// Uploads <paramref name="content"/> as the file <paramref name="name"/>, replacing a file of that name.
        /// </summary>
        /// <remarks>
        /// An upload that fails half way leaves an incomplete file on the router, except over WinBox native, which removes it.
        /// On RouterOS 7 a directory in <paramref name="name"/> that is missing is created; RouterOS 6 refuses the upload.
        /// See <see cref="FileConnectionExtensions"/> for what each transport can do.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file's name with its extension and, on a router with flash, its directory.</param>
        /// <param name="content">The file's bytes; may be empty.</param>
        /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>. Nothing is sent.</exception>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty, or
        /// <paramref name="content"/> is over <see cref="MaxScriptUploadSize"/> on a transport other than WinBox native. Nothing
        /// is sent.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the write: a missing policy, a full disk, or RouterOS 6
        /// on a transport other than WinBox native.</exception>
        public static void UploadFile(this ITikConnection connection, string name, byte[] content)
            => UploadInternal(connection, name, content, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>
        /// Uploads <paramref name="content"/> as the file <paramref name="name"/>, replacing a file of that name; see
        /// <see cref="UploadFile"/>.
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file's name with its extension and, on a router with flash, its directory.</param>
        /// <param name="content">The file's bytes; may be empty.</param>
        /// <param name="cancellationToken">Cancels the upload, which leaves an incomplete file except over WinBox native.</param>
        /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>. Nothing is sent.</exception>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty, or
        /// <paramref name="content"/> is too large for the transport. Nothing is sent.</exception>
        /// <exception cref="TikCommandTrapException">The router refused the write.</exception>
        public static Task UploadFileAsync(this ITikConnection connection, string name, byte[] content,
            CancellationToken cancellationToken = default(CancellationToken))
            => UploadInternal(connection, name, content, cancellationToken);

        /// <summary>Deletes the file <paramref name="name"/>.</summary>
        /// <remarks>
        /// A file that a command has just written may not be listed at once, so a missing file is looked for again for two
        /// seconds before the exception. A directory is not deleted: use <see cref="DeleteDirectory"/>.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file's name with its extension and directory, as <see cref="File.Name"/> has it.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such file, or <paramref name="name"/> is a directory.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: a missing policy.</exception>
        public static void DeleteFile(this ITikConnection connection, string name)
            => DeleteInternal(connection, name, directory: false, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>Deletes the file <paramref name="name"/>; see <see cref="DeleteFile"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The file's name with its extension and directory, as <see cref="File.Name"/> has it.</param>
        /// <param name="cancellationToken">Cancels the wait for the answer; the file may be deleted all the same.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such file, or <paramref name="name"/> is a directory.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: a missing policy.</exception>
        public static Task DeleteFileAsync(this ITikConnection connection, string name,
            CancellationToken cancellationToken = default(CancellationToken))
            => DeleteInternal(connection, name, directory: false, cancellationToken);

        /// <summary>Renames or moves the file or directory <paramref name="name"/> to <paramref name="newName"/>.</summary>
        /// <remarks>
        /// Needs RouterOS 7. A directory takes its content along. A directory in <paramref name="newName"/> that is
        /// missing is created. A file that a command has just written is waited for, as in <see cref="DeleteFile"/>.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The present name with its extension and directory.</param>
        /// <param name="newName">The whole new name, with its extension and directory: <c>archive/monday.backup</c>.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such file or directory.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException"><paramref name="newName"/> exists; it is not replaced.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: RouterOS 6, or a missing policy.</exception>
        public static void RenameFile(this ITikConnection connection, string name, string newName)
            => RenameInternal(connection, name, newName, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>Renames or moves the file or directory <paramref name="name"/> to <paramref name="newName"/>; see <see cref="RenameFile"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The present name with its extension and directory.</param>
        /// <param name="newName">The whole new name, with its extension and directory: <c>archive/monday.backup</c>.</param>
        /// <param name="cancellationToken">Cancels the wait for the answer; the file may be renamed all the same.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such file or directory.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException"><paramref name="newName"/> exists; it is not replaced.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: RouterOS 6, or a missing policy.</exception>
        public static Task RenameFileAsync(this ITikConnection connection, string name, string newName,
            CancellationToken cancellationToken = default(CancellationToken))
            => RenameInternal(connection, name, newName, cancellationToken);

        /// <summary>Creates the directory <paramref name="name"/>, with the directories above it.</summary>
        /// <remarks>Needs RouterOS 7.</remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The directory's name, with the directories above it: <c>backups/2026</c>.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException">A directory or a file of that name exists.</exception>
        /// <exception cref="TikNoSuchCommandException">The router runs RouterOS 6, which cannot create a directory.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: a missing policy.</exception>
        public static void CreateDirectory(this ITikConnection connection, string name)
            => CreateDirectoryInternal(connection, name, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>Creates the directory <paramref name="name"/>, with the directories above it; see <see cref="CreateDirectory"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The directory's name, with the directories above it: <c>backups/2026</c>.</param>
        /// <param name="cancellationToken">Cancels the wait for the answer; the directory may be created all the same.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikAlreadyHaveSuchItemException">A directory or a file of that name exists.</exception>
        /// <exception cref="TikNoSuchCommandException">The router runs RouterOS 6, which cannot create a directory.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: a missing policy.</exception>
        public static Task CreateDirectoryAsync(this ITikConnection connection, string name,
            CancellationToken cancellationToken = default(CancellationToken))
            => CreateDirectoryInternal(connection, name, cancellationToken);

        /// <summary>Deletes the directory <paramref name="name"/> <b>with everything in it</b>.</summary>
        /// <remarks>
        /// RouterOS deletes a directory that is not empty without asking. A file is not deleted: use <see cref="DeleteFile"/>.
        /// </remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The directory's name, with the directories above it.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such directory, or <paramref name="name"/> is a file.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: a missing policy.</exception>
        public static void DeleteDirectory(this ITikConnection connection, string name)
            => DeleteInternal(connection, name, directory: true, CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>Deletes the directory <paramref name="name"/> <b>with everything in it</b>; see <see cref="DeleteDirectory"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The directory's name, with the directories above it.</param>
        /// <param name="cancellationToken">Cancels the wait for the answer; the directory may be deleted all the same.</param>
        /// <exception cref="ArgumentException">A name is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no such directory, or <paramref name="name"/> is a file.</exception>
        /// <exception cref="TikCommandTrapException">The router refused: a missing policy.</exception>
        public static Task DeleteDirectoryAsync(this ITikConnection connection, string name,
            CancellationToken cancellationToken = default(CancellationToken))
            => DeleteInternal(connection, name, directory: true, cancellationToken);

        private static async Task<byte[]> DownloadInternal(ITikConnection connection, string name, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));

            if (connection is ITikFileTransferConnection native)
                return await OnceTheFileIsThere(() => Read(() => native.DownloadFileAsync(name, cancellationToken)), cancellationToken).ConfigureAwait(false);

            // TikFakeConnection stands in for every transport at once; it gets the API's size.
            int size = connection is ITikMacCliConnection && !(connection is ITikApiConnection) ? MacReadSize : ChunkSize;
            byte[] chunk = await OnceTheFileIsThere(() => Read(() => ReadChunk(connection, name, 0, size, cancellationToken)), cancellationToken).ConfigureAwait(false);
            using (var content = new MemoryStream())
            {
                content.Write(chunk, 0, chunk.Length);
                while (chunk.Length == size)   // a shorter one is the end; at the end exactly, the next is empty
                {
                    chunk = await ReadChunk(connection, name, content.Length, size, cancellationToken).ConfigureAwait(false);
                    content.Write(chunk, 0, chunk.Length);
                }
                return content.ToArray();
            }

            // The router answers "not enough permissions" for a file whose directory does not exist, so /file has to say which it is.
            async Task<byte[]> Read(Func<Task<byte[]>> read)
            {
                try { return await read().ConfigureAwait(false); }
                catch (TikCommandTrapException ex) when (IsNotPermitted(ex))
                {
                    if (await FindRowOrNull(connection, name, cancellationToken).ConfigureAwait(false) == null)
                        throw NoSuchRow(connection, "/file/read", name, "does not exist");
                    throw;
                }
            }
        }

        // The router's error 9, as a script prints it and as WinBox native reports it.
        private static bool IsNotPermitted(TikCommandTrapException ex)
            => ex.Message.Contains("not enough permissions") || ex.Message.Contains("0xFE0009");

        private static async Task<byte[]> ReadChunk(ITikConnection connection, string name, long offset, int size, CancellationToken cancellationToken)
        {
            // Base64, because a value on the wire is text: the API and REST would decode the bytes, a terminal rewrite them.
            string script = ":put [:convert (" + ReadExpression(Quoted(name), offset, size) + ") to=base64]";
            string output = await RunScript(connection, script, "/file/read", name, cancellationToken).ConfigureAwait(false);
            try { return Convert.FromBase64String(output); }
            catch (FormatException) { throw Refused(connection, "/file/read", name, output); }
        }

        private static async Task UploadInternal(ITikConnection connection, string name, byte[] content, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));
            Guard.ArgumentNotNull(content, nameof(content));

            if (connection is ITikFileTransferConnection native)
            {
                try { await native.UploadFileAsync(name, content, cancellationToken).ConfigureAwait(false); }
                catch (TikCommandTrapException ex) when (IsNotPermitted(ex) && name.LastIndexOf('/') > 0)
                {
                    // This is also the answer for a missing directory, which /file/add creates for the other transports.
                    try { await CreateDirectoryInternal(connection, name.Substring(0, name.LastIndexOf('/')), cancellationToken).ConfigureAwait(false); }
                    catch (TikCommandTrapException) { throw ex; }   // it exists, or RouterOS 6: the first refusal stands
                    await native.UploadFileAsync(name, content, cancellationToken).ConfigureAwait(false);
                }
                return;
            }

            if (content.Length > MaxScriptUploadSize)
                throw new ArgumentException("The file has " + content.Length.ToString(CultureInfo.InvariantCulture) + " bytes; RouterOS takes at most "
                    + MaxScriptUploadSize.ToString(CultureInfo.InvariantCulture) + " over this transport. Upload it over WinBox native "
                    + "(TikConnectionType.WinboxNative) or SFTP.", nameof(content));

            int sent = 0;
            do
            {
                int length = Math.Min(ChunkSize, content.Length - sent);
                string chunk = "[:convert \"" + Convert.ToBase64String(content, sent, length) + "\" from=base64 to=raw]";
                int offset = sent;
                string script = offset == 0 ? CreateScript(name, chunk) : AppendScript(name, chunk, offset);
                async Task<bool> Send()
                {
                    string output = await RunScript(connection, script, "/file/add", name, cancellationToken).ConfigureAwait(false);
                    return output == Done ? true : throw Refused(connection, "/file/add", name, output);
                }
                if (offset == 0)
                    await Send().ConfigureAwait(false);
                else
                    await OnceTheFileIsThere(Send, cancellationToken).ConfigureAwait(false);
                sent += length;
            }
            while (sent < content.Length);
        }

        // ── The rows of /file ───────────────────────────────────────────────────

        private static async Task DeleteInternal(ITikConnection connection, string name, bool directory, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));

            var row = await FindRow(connection, name, "/file/remove", cancellationToken).ConfigureAwait(false);
            // The router deletes a directory with its content for the same command, so the caller has to have meant one.
            if (IsDirectory(row) != directory)
                throw NoSuchRow(connection, "/file/remove", name, directory ? "is a file, not a directory" : "is a directory, not a file");
            await connection.CreateCommandAndParameters("/file/remove", TikSpecialProperties.Id, row.GetId())
                .ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task RenameInternal(ITikConnection connection, string name, string newName, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));
            Guard.ArgumentNotNullOrEmptyString(newName, nameof(newName));

            var row = await FindRow(connection, name, "/file/set", cancellationToken).ConfigureAwait(false);
            await connection.CreateCommandAndParameters("/file/set", TikSpecialProperties.Id, row.GetId(), "name", newName)
                .ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task CreateDirectoryInternal(ITikConnection connection, string name, CancellationToken cancellationToken)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));

            await connection.CreateCommandAndParameters("/file/add", "name", name, "type", "directory")
                .ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        // Only the id and the type: a row's contents can be 4 kB each.
        private static Task<ITikReSentence> FindRow(ITikConnection connection, string name, string forCommand, CancellationToken cancellationToken)
            => OnceTheFileIsThere(async () => await FindRowOrNull(connection, name, cancellationToken).ConfigureAwait(false)
                ?? throw NoSuchRow(connection, forCommand, name, "does not exist"), cancellationToken);

        private static async Task<ITikReSentence?> FindRowOrNull(ITikConnection connection, string name, CancellationToken cancellationToken)
        {
            var print = connection.CreateCommand("/file/print", TikCommandParameterFormat.Filter);
            print.AddParameter("name", name);
            var rows = await print.ExecuteListAsync(new[] { TikSpecialProperties.Id, "type" }, cancellationToken).ConfigureAwait(false);
            return rows.Count > 0 ? rows[0] : null;
        }

        // 'disk' is the row of a mounted disk or of the flash.
        private static bool IsDirectory(ITikReSentence row)
        {
            string type = row.GetResponseFieldOrDefault("type", "");
            return type == "directory" || type == "disk";
        }

        private static TikNoSuchItemException NoSuchRow(ITikConnection connection, string command, string name, string why)
            => new TikNoSuchItemException(ErrorCommand(connection, command, name), new TikTrapSentenceResult("no such item: '" + name + "' " + why));

        // ── The scripts ─────────────────────────────────────────────────────────

        // A script that fails ends with its message as the last line, not with a trap, so each says when it got through.
        private const string Done = "ok";
        private const string NoSuchFile = "no such file";

        private static string CreateScript(string name, string chunk)
            => ":local n " + Quoted(name) + ";:local c " + chunk + ";:local i [/file/find name=$n];"
               + ":if ([:len $i]>0) do={/file/set $i contents=$c} else={/file/add name=$n contents=$c};:put " + Done;

        // RouterOS has no append, so the file is read back and written whole; it is never over MaxScriptUploadSize.
        private static string AppendScript(string name, string chunk, int size)
        {
            var script = new StringBuilder(":local n ").Append(Quoted(name)).Append(";:local i [/file/find name=$n];")
                .Append(":if ([:len $i]=0) do={:error \"").Append(NoSuchFile).Append("\"};/file/set $i contents=(");
            for (int offset = 0; offset < size; offset += MaxReadSize)
                script.Append('(').Append(ReadExpression("$n", offset, MaxReadSize)).Append(").");
            return script.Append(chunk).Append(");:put ").Append(Done).ToString();
        }

        private static string ReadExpression(string name, long offset, int size)
            => "[/file/read file=" + name + " offset=" + offset.ToString(CultureInfo.InvariantCulture)
               + " chunk-size=" + size.ToString(CultureInfo.InvariantCulture) + " as-value]->\"data\"";

        private static string Quoted(string name) => "\"" + CliCommandBuilder.EscapeInsideQuotes(name) + "\"";

        // The command an error names is the /file one: the script holds the content of an upload.
        private static async Task<string> RunScript(ITikConnection connection, string script, string command, string name,
            CancellationToken cancellationToken)
        {
            try { return await connection.ExecuteScriptAsync(script, cancellationToken).ConfigureAwait(false); }
            catch (TikCommandTrapException ex) when (!(ex is TikPathNotMappedException))
            {
                throw new TikCommandTrapException(ErrorCommand(connection, command, name), new TikTrapSentenceResult(
                    ex.Message + ". The transfer runs a script (/execute as-string), which needs RouterOS 7. "
                    + "On RouterOS 6 use WinBox native (TikConnectionType.WinboxNative) or SFTP."));
            }
        }

        private static TikCommandTrapException Refused(ITikConnection connection, string command, string name, string output)
        {
            var trap = new TikTrapSentenceResult(output.Trim());
            var errorCommand = ErrorCommand(connection, command, name);
            // 7.x: "failure: no such file" and "input does not match any value of file", for the same missing file.
            bool missing = output.Contains(NoSuchFile) || output.Contains("does not match any value of file");
            return missing ? new TikNoSuchItemException(errorCommand, trap) : new TikCommandTrapException(errorCommand, trap);
        }

        private static ITikCommand ErrorCommand(ITikConnection connection, string command, string name)
            => connection.CreateCommandAndParameters(command, command == "/file/read" ? "file" : "name", name);

        private static async Task<T> OnceTheFileIsThere<T>(Func<Task<T>> transfer, CancellationToken cancellationToken)
        {
            var waited = Stopwatch.StartNew();
            while (true)
            {
                try { return await transfer().ConfigureAwait(false); }
                catch (TikNoSuchItemException) when (waited.Elapsed < NewFileDelay) { }
                await Task.Delay(RetryDelayMs, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
