namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager — the User Manager's own settings (singleton): whether the built-in RADIUS server runs, its ports, the
    /// certificate and the accounting interval. User Manager is RouterOS's RADIUS server with users, profiles and limits,
    /// for hotspot, PPP, wireless and login authentication; it needs the <c>user-manager</c> package (RouterOS 7 = User
    /// Manager 5).
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager", IsSingleton = true, MinRouterOs = "7")]
    public class UserManagerSettings
    {
        /// <summary>accounting-port — the UDP port of the RADIUS accounting service.</summary>
        [TikProperty("accounting-port", WinboxLabel = "Accounting Port")]
        public TikField<int?> AccountingPort { get; set; }

        /// <summary>authentication-port — the UDP port of the RADIUS authentication service.</summary>
        [TikProperty("authentication-port", WinboxLabel = "Authentication Port")]
        public TikField<int?> AuthenticationPort { get; set; }

        /// <summary>certificate — the certificate for EAP-TLS, EAP-TTLS and EAP-PEAP, or <c>none</c>.</summary>
        [TikProperty("certificate", WinboxLabel = "Certificate")]
        public TikField<string?> Certificate { get; set; }

        /// <summary>enabled — whether the User Manager's RADIUS server runs.</summary>
        [TikProperty("enabled", WinboxLabel = "Enabled")]
        public TikField<bool?> Enabled { get; set; }

        /// <summary>radsec-certificate — the certificate for RadSec (RADIUS over TLS), or <c>none</c>.</summary>
        [TikProperty("radsec-certificate", WinboxLabel = "RadSec Certificate")]
        public TikField<string?> RadsecCertificate { get; set; }

        /// <summary>The values of <see cref="RequireMessageAuth"/>.</summary>
        public enum RequireMessageAuthType
        {
            /// <summary>no</summary>
            [TikEnum("no")] No,
            /// <summary>yes-access-request</summary>
            [TikEnum("yes-access-request")] YesAccessRequest,
        }

        /// <summary>require-message-auth — whether an Access-Request must carry Message-Authenticator (the Blast-RADIUS protection; RouterOS 7.22 and later).</summary>
        /// <seealso cref="RequireMessageAuthType"/>
        [TikProperty("require-message-auth", WinboxLabel = "Require Message Auth")]
        public TikField<RequireMessageAuthType?> RequireMessageAuth { get; set; }

        /// <summary>use-profiles — whether users need a profile (<see cref="UserManagerUserProfile"/>) to authenticate; <c>false</c> authenticates every user with a password, and only limits apply.</summary>
        [TikProperty("use-profiles", WinboxLabel = "Use Profiles")]
        public TikField<bool?> UseProfiles { get; set; }
    }
}
