// The /file branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects.TikSystem;

namespace tik4net.Link
{
    /// <summary>The <c>/file</c> branch of the TikLink tree.</summary>
    public static class TikLinkFileExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/file</c> menu, rows of <see cref="File"/>.</summary>
            public TikLinkList<File> File => new(link.InnerConnection);
        }

        /// <summary>The verbs of the <c>/file</c> menu beyond its rows: files and directories by name.</summary>
        /// <param name="files">The menu node.</param>
        extension(TikLinkList<File> files)
        {
            /// <summary>Downloads the file <paramref name="name"/>; <see cref="FileConnectionExtensions.DownloadFile"/>.</summary>
            /// <param name="name">The file's name with its extension and directory.</param>
            /// <returns>The file's bytes.</returns>
            /// <exception cref="TikNoSuchItemException">The router has no such file.</exception>
            public byte[] Download(string name)
                => files.InnerConnection.DownloadFile(name);

            /// <summary>Downloads the file <paramref name="name"/>; <see cref="FileConnectionExtensions.DownloadFileAsync"/>.</summary>
            /// <param name="name">The file's name with its extension and directory.</param>
            /// <param name="cancellationToken">Cancels the download.</param>
            /// <returns>The file's bytes.</returns>
            /// <exception cref="TikNoSuchItemException">The router has no such file.</exception>
            public Task<byte[]> DownloadAsync(string name, CancellationToken cancellationToken = default(CancellationToken))
                => files.InnerConnection.DownloadFileAsync(name, cancellationToken);

            /// <summary>Uploads <paramref name="content"/> as the file <paramref name="name"/>, replacing one of that name;
            /// <see cref="FileConnectionExtensions.UploadFile"/>.</summary>
            /// <param name="name">The file's name with its extension and directory.</param>
            /// <param name="content">The file's bytes; at most <see cref="FileConnectionExtensions.MaxScriptUploadSize"/> except
            /// over WinBox native.</param>
            public void Upload(string name, byte[] content)
                => files.InnerConnection.UploadFile(name, content);

            /// <summary>Uploads <paramref name="content"/> as the file <paramref name="name"/>, replacing one of that name;
            /// <see cref="FileConnectionExtensions.UploadFileAsync"/>.</summary>
            /// <param name="name">The file's name with its extension and directory.</param>
            /// <param name="content">The file's bytes; at most <see cref="FileConnectionExtensions.MaxScriptUploadSize"/> except
            /// over WinBox native.</param>
            /// <param name="cancellationToken">Cancels the upload.</param>
            public Task UploadAsync(string name, byte[] content, CancellationToken cancellationToken = default(CancellationToken))
                => files.InnerConnection.UploadFileAsync(name, content, cancellationToken);

            /// <summary>Deletes the file <paramref name="name"/>, not a directory; <see cref="FileConnectionExtensions.DeleteFile"/>.</summary>
            /// <param name="name">The file's name with its extension and directory.</param>
            public void Delete(string name)
                => files.InnerConnection.DeleteFile(name);

            /// <summary>Deletes the file <paramref name="name"/>, not a directory; <see cref="FileConnectionExtensions.DeleteFileAsync"/>.</summary>
            /// <param name="name">The file's name with its extension and directory.</param>
            /// <param name="cancellationToken">Cancels the wait for the answer.</param>
            public Task DeleteAsync(string name, CancellationToken cancellationToken = default(CancellationToken))
                => files.InnerConnection.DeleteFileAsync(name, cancellationToken);

            /// <summary>Renames or moves a file or directory (RouterOS 7); <see cref="FileConnectionExtensions.RenameFile"/>.</summary>
            /// <param name="name">The present name with its extension and directory.</param>
            /// <param name="newName">The whole new name.</param>
            public void Rename(string name, string newName)
                => files.InnerConnection.RenameFile(name, newName);

            /// <summary>Renames or moves a file or directory (RouterOS 7); <see cref="FileConnectionExtensions.RenameFileAsync"/>.</summary>
            /// <param name="name">The present name with its extension and directory.</param>
            /// <param name="newName">The whole new name.</param>
            /// <param name="cancellationToken">Cancels the wait for the answer.</param>
            public Task RenameAsync(string name, string newName, CancellationToken cancellationToken = default(CancellationToken))
                => files.InnerConnection.RenameFileAsync(name, newName, cancellationToken);

            /// <summary>Creates a directory, with the ones above it (RouterOS 7); <see cref="FileConnectionExtensions.CreateDirectory"/>.</summary>
            /// <param name="name">The directory's name, with the directories above it.</param>
            public void CreateDirectory(string name)
                => files.InnerConnection.CreateDirectory(name);

            /// <summary>Creates a directory, with the ones above it (RouterOS 7); <see cref="FileConnectionExtensions.CreateDirectoryAsync"/>.</summary>
            /// <param name="name">The directory's name, with the directories above it.</param>
            /// <param name="cancellationToken">Cancels the wait for the answer.</param>
            public Task CreateDirectoryAsync(string name, CancellationToken cancellationToken = default(CancellationToken))
                => files.InnerConnection.CreateDirectoryAsync(name, cancellationToken);

            /// <summary>Deletes a directory <b>with everything in it</b>; <see cref="FileConnectionExtensions.DeleteDirectory"/>.</summary>
            /// <param name="name">The directory's name, with the directories above it.</param>
            public void DeleteDirectory(string name)
                => files.InnerConnection.DeleteDirectory(name);

            /// <summary>Deletes a directory <b>with everything in it</b>; <see cref="FileConnectionExtensions.DeleteDirectoryAsync"/>.</summary>
            /// <param name="name">The directory's name, with the directories above it.</param>
            /// <param name="cancellationToken">Cancels the wait for the answer.</param>
            public Task DeleteDirectoryAsync(string name, CancellationToken cancellationToken = default(CancellationToken))
                => files.InnerConnection.DeleteDirectoryAsync(name, cancellationToken);
        }
    }
}
