namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/user-profile — the profiles assigned to users: which user has which profile, since when and in which state
    /// (running, used, waiting).
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/user-profile", SupportedOperations = TikEntityOperations.Add | TikEntityOperations.Remove, MinRouterOs = "7")]
    public class UserManagerUserProfile
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>profile — the profile (<see cref="UserManagerProfile"/>) assigned.</summary>
        [TikProperty("profile", WinboxLabel = "Profile")]
        public TikField<string?> Profile { get; set; }

        /// <summary>user — the user (<see cref="UserManagerUser"/>) it is assigned to.</summary>
        [TikProperty("user", WinboxLabel = "User")]
        public TikField<string?> User { get; set; }

        /// <summary>end-time — when the profile's validity ends.</summary>
        [TikProperty("end-time", IsReadOnly = true, WinboxLabel = "End Time")]
        public TikField<string?> EndTime { get; private set; }

        /// <summary>state — the assignment's state: <c>running-active</c>, <c>running</c>, <c>waiting</c>, <c>used</c>, ….</summary>
        [TikProperty("state", IsReadOnly = true, WinboxLabel = "State")]
        public TikField<string?> State { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => User.Value + " " + Profile.Value;
    }
}
