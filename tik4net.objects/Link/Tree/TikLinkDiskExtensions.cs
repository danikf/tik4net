using tik4net.Objects;

// The /disk branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

namespace tik4net.Link
{
    /// <summary>The <c>/disk</c> branch of the TikLink tree.</summary>
    public static class TikLinkDiskExtensions
    {

        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/disk</c> menu, rows of <see cref="Disk"/>.</summary>
            public TikLinkList<Disk> Disk => new(link.InnerConnection);

        }
    }
}
