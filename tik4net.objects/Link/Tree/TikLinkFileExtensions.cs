// The /file branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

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
    }
}
