// The /certificate branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.Certificate;

namespace tik4net.Link
{
    /// <summary>The <c>/certificate</c> branch of the TikLink tree.</summary>
    public static class TikLinkCertificateExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/certificate</c> menu, rows of <see cref="Certificate"/>.</summary>
            public TikLinkList<Certificate> Certificate => new(link.InnerConnection);
        }
    }
}
