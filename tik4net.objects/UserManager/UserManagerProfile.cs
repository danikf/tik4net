namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/profile — User Manager profiles: a service plan (name, price, validity) that is assigned to users and
    /// limited by the limitations linked to it (<see cref="UserManagerProfileLimitation"/>).
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/profile", MinRouterOs = "7")]
    public class UserManagerProfile
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the profile's name.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>name-for-users — the profile's name as shown to users (in the user portal).</summary>
        [TikProperty("name-for-users", WinboxLabel = "Name For Users")]
        public TikField<string?> NameForUsers { get; set; }

        /// <summary>override-shared-users — how many sessions a user of this profile may have at once, overriding the user's <c>shared-users</c>; <c>off</c> keeps the user's.</summary>
        [TikProperty("override-shared-users", WinboxLabel = "Override Shared Users")]
        public TikField<string?> OverrideSharedUsers { get; set; }

        /// <summary>price — the profile's price, a decimal number as the router prints it (<c>9.90</c>).</summary>
        [TikProperty("price", WinboxLabel = "Price")]
        public TikField<string?> Price { get; set; }

        /// <summary>The values of <see cref="StartsWhen"/>.</summary>
        public enum StartsWhenType
        {
            /// <summary>assigned</summary>
            [TikEnum("assigned")] Assigned,
            /// <summary>first-auth</summary>
            [TikEnum("first-auth")] FirstAuth,
        }

        /// <summary>starts-when — when the profile's validity starts: when it is assigned, or at the user's first authentication.</summary>
        /// <seealso cref="StartsWhenType"/>
        [TikProperty("starts-when", WinboxLabel = "Starts When")]
        public TikField<StartsWhenType?> StartsWhen { get; set; }

        /// <summary>validity — how long the profile is valid once started, or <c>unlimited</c>. The router requires it on add.</summary>
        [TikProperty("validity", WinboxLabel = "Validity")]
        public TikField<TikDuration?> Validity { get; set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
