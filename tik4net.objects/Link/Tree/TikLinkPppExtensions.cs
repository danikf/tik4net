// The /ppp branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.Ppp;

namespace tik4net.Link
{
    /// <summary>The <c>/ppp</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkPppMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkPppMenu(ITikConnection connection)
            : base(connection, "/ppp")
        {
        }
    }

    /// <summary>The <c>/ppp</c> branch of the TikLink tree.</summary>
    public static class TikLinkPppExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/ppp</c> menu.</summary>
            public TikLinkPppMenu Ppp => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/ppp</c>.</summary>
        /// <param name="ppp">The parent node.</param>
        extension(TikLinkPppMenu ppp)
        {
            /// <summary>The <c>/ppp/aaa</c> settings, <see cref="PppAaa"/>.</summary>
            public TikLinkSingleton<PppAaa> Aaa => new(ppp.InnerConnection);

            /// <summary>The <c>/ppp/active</c> menu, rows of <see cref="PppActive"/>.</summary>
            public TikLinkDeletableList<PppActive> Active => new(ppp.InnerConnection);

            /// <summary>The <c>/ppp/profile</c> menu, rows of <see cref="PppProfile"/>.</summary>
            public TikLinkList<PppProfile> Profile => new(ppp.InnerConnection);

            /// <summary>The <c>/ppp/secret</c> menu, rows of <see cref="PppSecret"/>.</summary>
            public TikLinkList<PppSecret> Secret => new(ppp.InnerConnection);
        }
    }
}
