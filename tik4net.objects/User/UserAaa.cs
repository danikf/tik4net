namespace tik4net.Objects.User
{
    /// <summary>
    /// /user/aaa — authentication, authorization and accounting of router logins against RADIUS (singleton).
    /// https://help.mikrotik.com/docs/display/ROS/User
    /// </summary>
    [TikEntity("/user/aaa", IsSingleton = true)]
    public class UserAaa
    {
        /// <summary>accounting — whether RADIUS accounting is sent for logins.</summary>
        [TikProperty("accounting", WinboxLabel = "Accounting")]
        public TikField<bool?> Accounting { get; set; }

        /// <summary>default-group — the user group of a RADIUS-authenticated user whose reply names no group.</summary>
        [TikProperty("default-group", WinboxLabel = "Default Group")]
        public TikField<string?> DefaultGroup { get; set; }

        /// <summary>exclude-groups — the groups a RADIUS reply may not assign.</summary>
        [TikProperty("exclude-groups", WinboxLabel = "Exclude Groups")]
        public TikField<TikValueList<string>?> ExcludeGroups { get; set; }

        /// <summary>interim-update — the interval of interim RADIUS accounting updates; <c>0s</c> leaves it to the RADIUS server.</summary>
        [TikProperty("interim-update", WinboxLabel = "Interim Update")]
        public TikField<TikDuration?> InterimUpdate { get; set; }

        /// <summary>use-radius — whether router logins are authenticated against RADIUS.</summary>
        [TikProperty("use-radius", WinboxLabel = "Use RADIUS")]
        public TikField<bool?> UseRadius { get; set; }
    }
}
