namespace tik4net.Objects.User
{
    /// <summary>
    /// /user/settings — the router-wide password policy (singleton).
    /// https://help.mikrotik.com/docs/display/ROS/User
    /// </summary>
    [TikEntity("/user/settings", IsSingleton = true, MinRouterOs = "7")]
    public class UserSettings
    {
        /// <summary>minimum-categories — how many character categories (lower case, upper case, digits, symbols) a password must contain.</summary>
        [TikProperty("minimum-categories", WinboxLabel = "Minimum Categories")]
        public TikField<int?> MinimumCategories { get; set; }

        /// <summary>minimum-password-length — the minimum password length.</summary>
        [TikProperty("minimum-password-length", WinboxLabel = "Minimum Password Length")]
        public TikField<int?> MinimumPasswordLength { get; set; }
    }
}
