using tik4net.Objects.UserManager;

// The /user-manager branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

namespace tik4net.Link
{
    /// <summary>The <c>/user-manager</c> branch of the TikLink tree.</summary>
    public static class TikLinkUserManagerExtensions
    {

        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/user-manager</c> settings, <see cref="UserManagerSettings"/>.</summary>
            public TikLinkSingleton<UserManagerSettings> UserManager => new(link.InnerConnection);

        }

        /// <summary>The children of <c>/user-manager</c>.</summary>
        /// <param name="userManager">The parent node.</param>
        extension(TikLinkSingleton<UserManagerSettings> userManager)
        {
            /// <summary>The <c>/user-manager/attribute</c> menu, rows of <see cref="UserManagerAttribute"/>.</summary>
            public TikLinkList<UserManagerAttribute> Attribute => new(userManager.InnerConnection);

            /// <summary>The <c>/user-manager/limitation</c> menu, rows of <see cref="UserManagerLimitation"/>.</summary>
            public TikLinkList<UserManagerLimitation> Limitation => new(userManager.InnerConnection);

            /// <summary>The <c>/user-manager/profile</c> menu, rows of <see cref="UserManagerProfile"/>.</summary>
            public TikLinkList<UserManagerProfile> Profile => new(userManager.InnerConnection);

            /// <summary>The <c>/user-manager/profile-limitation</c> menu, rows of <see cref="UserManagerProfileLimitation"/>.</summary>
            public TikLinkList<UserManagerProfileLimitation> ProfileLimitation => new(userManager.InnerConnection);

            /// <summary>The <c>/user-manager/router</c> menu, rows of <see cref="UserManagerRouter"/>.</summary>
            public TikLinkList<UserManagerRouter> Router => new(userManager.InnerConnection);

            /// <summary>The <c>/user-manager/session</c> menu, rows of <see cref="UserManagerSession"/>.</summary>
            public TikLinkDeletableList<UserManagerSession> Session => new(userManager.InnerConnection);

            /// <summary>The <c>/user-manager/user</c> menu, rows of <see cref="UserManagerUser"/>.</summary>
            public TikLinkList<UserManagerUser> User => new(userManager.InnerConnection);

            /// <summary>The <c>/user-manager/user-profile</c> menu, rows of <see cref="UserManagerUserProfile"/>.</summary>
            public TikLinkList<UserManagerUserProfile> UserProfile => new(userManager.InnerConnection);

        }

        /// <summary>The children of <c>/user-manager/user</c>.</summary>
        /// <param name="user">The parent node.</param>
        extension(TikLinkList<UserManagerUser> user)
        {
            /// <summary>The <c>/user-manager/user/group</c> menu, rows of <see cref="UserManagerUserGroup"/>.</summary>
            public TikLinkList<UserManagerUserGroup> Group => new(user.InnerConnection);

        }
    }
}
