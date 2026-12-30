using System.Threading;
using System.Threading.Tasks;

namespace tik4net.Connection
{
    /// <summary>
    /// A transport that moves files with a protocol of its own (WinBox native's Files window). The mapper's
    /// <c>DownloadFile</c> / <c>UploadFile</c> use it where it is implemented and a script on every other transport.
    /// </summary>
    internal interface ITikFileTransferConnection
    {
        /// <summary>Reads the file <paramref name="name"/> whole.</summary>
        /// <exception cref="TikNoSuchItemException">The router has no such file.</exception>
        Task<byte[]> DownloadFileAsync(string name, CancellationToken cancellationToken);

        /// <summary>Writes <paramref name="content"/> to the file <paramref name="name"/>, replacing an existing one.</summary>
        Task UploadFileAsync(string name, byte[] content, CancellationToken cancellationToken);
    }
}
