using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/user/monitor — what one User Manager user has used so far: uptime and traffic over all its sessions,
    /// and how many sessions are open now. WinBox shows the same values on the user's Status tab. Read it with
    /// <see cref="UserManagerUserMonitorConnectionExtensions.GetUserManagerUserMonitorSnapshot"/>.
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/user/monitor", LoadCommand = "", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue,
        SupportedOperations = TikEntityOperations.None, MinRouterOs = "7")]
    public class UserManagerUserMonitor
    {
        /// <summary>total-uptime — the time the user has been connected, over all its sessions.</summary>
        [TikProperty("total-uptime", IsReadOnly = true, WinboxLabel = "Total Uptime")]
        public TikField<TikDuration?> TotalUptime { get; private set; }

        /// <summary>total-download — bytes the user has downloaded, over all its sessions.</summary>
        [TikProperty("total-download", IsReadOnly = true, WinboxLabel = "Total Download")]
        public TikField<long?> TotalDownload { get; private set; }

        /// <summary>total-upload — bytes the user has uploaded, over all its sessions.</summary>
        [TikProperty("total-upload", IsReadOnly = true, WinboxLabel = "Total Upload")]
        public TikField<long?> TotalUpload { get; private set; }

        /// <summary>active-sessions — the user's sessions open now.</summary>
        [TikProperty("active-sessions", IsReadOnly = true, WinboxLabel = "Active Sessions")]
        public TikField<int?> ActiveSessions { get; private set; }

        /// <summary>active-sub-sessions — the sub-sessions open now.</summary>
        [TikProperty("active-sub-sessions", IsReadOnly = true, WinboxLabel = "Active Sub Sessions")]
        public TikField<int?> ActiveSubSessions { get; private set; }

        /// <summary>attributes-details — the RADIUS attributes the user gets, from itself, its group and its profiles.</summary>
        [TikProperty("attributes-details", IsReadOnly = true)]
        public TikField<string?> AttributesDetails { get; private set; }

        /// <summary>Uptime and traffic in one line.</summary>
        public override string ToString()
            => $"{TotalUptime.Value}, {TotalDownload.Value} B down, {TotalUpload.Value} B up, {ActiveSessions.Value} active";
    }

    /// <summary>
    /// Connection extension class for <see cref="UserManagerUserMonitor"/>.
    /// </summary>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public static class UserManagerUserMonitorConnectionExtensions
    {
        /// <summary>
        /// Reads what <paramref name="user"/> has used so far (<c>/user-manager/user/monitor numbers=… once</c>).
        /// </summary>
        /// <remarks>The router names the user by its <c>.id</c> here and answers "no such item" to a user name, so the
        /// user is a row loaded from <c>/user-manager/user</c>.</remarks>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="user">The user, as loaded from the router.</param>
        /// <exception cref="ArgumentException"><paramref name="user"/> has no <c>.id</c>: it was not loaded from the router.</exception>
        public static UserManagerUserMonitor GetUserManagerUserMonitorSnapshot(this ITikConnection connection, UserManagerUser user)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadSingle<UserManagerUserMonitor>(
                connection.CreateParameter("numbers", IdOf(user), TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        /// <summary>
        /// Async counterpart of <see cref="GetUserManagerUserMonitorSnapshot(ITikConnection, UserManagerUser)"/>: the same
        /// one-shot read, awaited (needs <see cref="TikConnectionCapability.AsyncCommands"/>).
        /// </summary>
        /// <param name="connection">Connection to the router.</param>
        /// <param name="user">The user, as loaded from the router.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <exception cref="ArgumentException"><paramref name="user"/> has no <c>.id</c>: it was not loaded from the router.</exception>
        public static Task<UserManagerUserMonitor> GetUserManagerUserMonitorSnapshotAsync(this ITikConnection connection, UserManagerUser user,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.LoadSingleAsync<UserManagerUserMonitor>(cancellationToken,
                connection.CreateParameter("numbers", IdOf(user), TikCommandParameterFormat.NameValue),
                connection.CreateParameter("once", "", TikCommandParameterFormat.NameValue));
        }

        private static string IdOf(UserManagerUser user)
        {
            Guard.ArgumentNotNull(user, nameof(user));
            if (string.IsNullOrEmpty(user.Id))
                throw new ArgumentException("The user has no .id: load it from /user-manager/user first.", nameof(user));
            return user.Id!;
        }
    }
}
