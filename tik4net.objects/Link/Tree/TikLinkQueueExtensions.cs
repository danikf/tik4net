// The /queue branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.Queue;

namespace tik4net.Link
{
    /// <summary>The <c>/queue</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkQueueMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkQueueMenu(ITikConnection connection)
            : base(connection, "/queue")
        {
        }
    }

    /// <summary>The <c>/queue</c> branch of the TikLink tree.</summary>
    public static class TikLinkQueueExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/queue</c> menu.</summary>
            public TikLinkQueueMenu Queue => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/queue</c>.</summary>
        /// <param name="queue">The parent node.</param>
        extension(TikLinkQueueMenu queue)
        {
            /// <summary>The <c>/queue/simple</c> menu, rows of <see cref="QueueSimple"/>.</summary>
            public TikLinkOrderedList<QueueSimple> Simple => new(queue.InnerConnection);

            /// <summary>The <c>/queue/tree</c> menu, rows of <see cref="QueueTree"/>.</summary>
            public TikLinkList<QueueTree> Tree => new(queue.InnerConnection);

            /// <summary>The <c>/queue/type</c> menu, rows of <see cref="QueueType"/>.</summary>
            public TikLinkList<QueueType> Type => new(queue.InnerConnection);
        }
    }
}
