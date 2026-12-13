// The /log branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>The <c>/log</c> branch of the TikLink tree.</summary>
    public static class TikLinkLogExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/log</c> menu, rows of <see cref="Log"/>.</summary>
            public TikLinkReadOnlyList<Log> Log => new(link.InnerConnection);
        }
    }
}
