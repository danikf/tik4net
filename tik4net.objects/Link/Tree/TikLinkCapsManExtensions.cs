// The /caps-man branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.CapsMan;

namespace tik4net.Link
{
    /// <summary>The <c>/caps-man</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkCapsManMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkCapsManMenu(ITikConnection connection)
            : base(connection, "/caps-man")
        {
        }
    }

    /// <summary>The <c>/caps-man</c> branch of the TikLink tree.</summary>
    public static class TikLinkCapsManExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/caps-man</c> menu.</summary>
            public TikLinkCapsManMenu CapsMan => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/caps-man</c>.</summary>
        /// <param name="capsMan">The parent node.</param>
        extension(TikLinkCapsManMenu capsMan)
        {
            /// <summary>The <c>/caps-man/access-list</c> menu, rows of <see cref="CapsManAccessList"/>.</summary>
            public TikLinkOrderedList<CapsManAccessList> AccessList => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/channel</c> menu, rows of <see cref="CapsManChannel"/>.</summary>
            public TikLinkList<CapsManChannel> Channel => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/configuration</c> menu, rows of <see cref="CapsManConfiguration"/>.</summary>
            public TikLinkList<CapsManConfiguration> Configuration => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/datapath</c> menu, rows of <see cref="CapsManDatapath"/>.</summary>
            public TikLinkList<CapsManDatapath> Datapath => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/interface</c> menu, rows of <see cref="CapsManInterface"/>.</summary>
            public TikLinkList<CapsManInterface> Interface => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/manager</c> settings, <see cref="CapsManManager"/>.</summary>
            public TikLinkSingleton<CapsManManager> Manager => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/provisioning</c> menu, rows of <see cref="CapsManProvisioning"/>.</summary>
            public TikLinkOrderedList<CapsManProvisioning> Provisioning => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/registration-table</c> menu, rows of <see cref="CapsManRegistrationTable"/>.</summary>
            public TikLinkDeletableList<CapsManRegistrationTable> RegistrationTable => new(capsMan.InnerConnection);

            /// <summary>The <c>/caps-man/security</c> menu, rows of <see cref="CapsManSecurity"/>.</summary>
            public TikLinkList<CapsManSecurity> Security => new(capsMan.InnerConnection);
        }
    }
}
