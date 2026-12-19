namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/user — User Manager users: the name and password a client authenticates with, and the group that decides
    /// which authentication methods and RADIUS attributes apply. A user gets its service from the profiles assigned to it
    /// (<see cref="UserManagerUserProfile"/>).
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/user", MinRouterOs = "7")]
    public class UserManagerUser
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the user name a client authenticates with.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>attributes — extra RADIUS attributes sent in the Access-Accept, each <c>Name:value</c> (<c>Mikrotik-Rate-Limit:1M/2M</c>).</summary>
        [TikProperty("attributes", WinboxLabel = "Attributes")]
        public TikField<TikValueList<string>?> Attributes { get; set; }

        /// <summary>caller-id — the Calling-Station-Id (MAC address, phone number) the user may log in from; <c>bind</c> binds it on the first login, empty allows any.</summary>
        [TikProperty("caller-id", WinboxLabel = "Caller ID")]
        public TikField<string?> CallerId { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment", WinboxLabel = "Comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled", WinboxLabel = "Disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>group — the user group (<see cref="UserManagerUserGroup"/>) that decides the allowed authentication methods.</summary>
        [TikProperty("group", WinboxLabel = "Group")]
        public TikField<string?> Group { get; set; }

        /// <summary>otp-secret — the TOTP secret, for a one-time password appended to the password (RouterOS 7).</summary>
        [TikProperty("otp-secret", IsSensitive = true, WinboxLabel = "OTP Secret")]
        public TikField<string?> OtpSecret { get; set; }

        /// <summary>password — the user's password.</summary>
        [TikProperty("password", IsSensitive = true, WinboxLabel = "Password")]
        public TikField<string?> Password { get; set; }

        /// <summary>shared-users — how many sessions of the user may be active at once, or <c>unlimited</c>.</summary>
        [TikProperty("shared-users", WinboxLabel = "Shared Users")]
        public TikField<string?> SharedUsers { get; set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
