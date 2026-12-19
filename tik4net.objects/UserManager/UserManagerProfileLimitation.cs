namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/profile-limitation — the link between a profile and a limitation: which limitation applies to a profile's
    /// users, on which days and hours.
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/profile-limitation", MinRouterOs = "7")]
    public class UserManagerProfileLimitation
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>from-time — the time of day the limitation starts to apply.</summary>
        [TikProperty("from-time", WinboxLabel = "From Time")]
        public TikField<TikDuration?> FromTime { get; set; }

        /// <summary>limitation — the limitation (<see cref="UserManagerLimitation"/>) that applies.</summary>
        [TikProperty("limitation", WinboxLabel = "Limitation")]
        public TikField<string?> Limitation { get; set; }

        /// <summary>profile — the profile (<see cref="UserManagerProfile"/>) it applies to.</summary>
        [TikProperty("profile", WinboxLabel = "Profile")]
        public TikField<string?> Profile { get; set; }

        /// <summary>till-time — the time of day the limitation stops applying.</summary>
        [TikProperty("till-time", WinboxLabel = "Till Time")]
        public TikField<TikDuration?> TillTime { get; set; }

        /// <summary>The values of <see cref="Weekdays"/>.</summary>
        public enum WeekdaysType
        {
            /// <summary>sunday</summary>
            [TikEnum("sunday")] Sunday,
            /// <summary>monday</summary>
            [TikEnum("monday")] Monday,
            /// <summary>tuesday</summary>
            [TikEnum("tuesday")] Tuesday,
            /// <summary>wednesday</summary>
            [TikEnum("wednesday")] Wednesday,
            /// <summary>thursday</summary>
            [TikEnum("thursday")] Thursday,
            /// <summary>friday</summary>
            [TikEnum("friday")] Friday,
            /// <summary>saturday</summary>
            [TikEnum("saturday")] Saturday,
        }

        /// <summary>weekdays — the days of the week the limitation applies on.</summary>
        /// <seealso cref="WeekdaysType"/>
        [TikProperty("weekdays", WinboxLabel = "Weekdays")]
        public TikField<TikValueList<WeekdaysType>?> Weekdays { get; set; }

        /// <inheritdoc/>
        public override string? ToString() => Profile.Value + " " + Limitation.Value;
    }
}
