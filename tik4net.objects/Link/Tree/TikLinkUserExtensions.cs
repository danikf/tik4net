// The /user branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.User;

namespace tik4net.Link
{
    /// <summary>The <c>/user</c> branch of the TikLink tree.</summary>
    public static class TikLinkUserExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/user</c> menu, rows of <see cref="User"/>.</summary>
            public TikLinkList<User> User => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/user</c>.</summary>
        /// <param name="user">The parent node.</param>
        extension(TikLinkList<User> user)
        {
            /// <summary>The <c>/user/aaa</c> settings, <see cref="UserAaa"/>.</summary>
            public TikLinkSingleton<UserAaa> Aaa => new(user.InnerConnection);

            /// <summary>The <c>/user/group</c> menu, rows of <see cref="UserGroup"/>.</summary>
            public TikLinkList<UserGroup> Group => new(user.InnerConnection);

            /// <summary>The <c>/user/settings</c> settings, <see cref="UserSettings"/>.</summary>
            public TikLinkSingleton<UserSettings> Settings => new(user.InnerConnection);

            /// <summary>The <c>/user/ssh-keys</c> menu, rows of <see cref="UserSshKey"/>.</summary>
            public TikLinkList<UserSshKey> SshKeys => new(user.InnerConnection);

        }
    }
}
