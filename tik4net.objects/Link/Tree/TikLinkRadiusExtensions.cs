// The /radius branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.Radius;

namespace tik4net.Link
{
    /// <summary>The <c>/radius</c> branch of the TikLink tree.</summary>
    public static class TikLinkRadiusExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/radius</c> menu, rows of <see cref="Radius"/>.</summary>
            public TikLinkOrderedList<Radius> Radius => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/radius</c>.</summary>
        /// <param name="radius">The parent node.</param>
        extension(TikLinkOrderedList<Radius> radius)
        {
            /// <summary>The <c>/radius/incoming</c> settings, <see cref="RadiusIncoming"/>.</summary>
            public TikLinkSingleton<RadiusIncoming> Incoming => new(radius.InnerConnection);
        }
    }
}
