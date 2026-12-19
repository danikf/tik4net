namespace tik4net.Objects.Ip
{
    /// <summary>
    /// /ip/smb — the SMB (Windows file sharing) server's global settings (singleton).
    /// https://help.mikrotik.com/docs/display/ROS/SMB
    /// </summary>
    [TikEntity("/ip/smb", IsSingleton = true)]
    public class IpSmb
    {
        /// <summary>allow-guests — whether guests may connect without an account (RouterOS 6).</summary>
        [TikProperty("allow-guests", WinboxLabel = "Allow Guests", MaxRouterOs = "6")]
        public TikField<bool?> AllowGuests { get; set; }

        /// <summary>comment — the server description shown to clients.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>domain — the workgroup / domain name.</summary>
        [TikProperty("domain", WinboxLabel = "Domain")]
        public TikField<string?> Domain { get; set; }

        /// <summary>enabled — whether the server runs: <c>yes</c>, <c>no</c> or <c>auto</c> (runs while a share exists; RouterOS 7.22 and later). Earlier versions read <c>true</c> / <c>false</c>.</summary>
        [TikProperty("enabled", WinboxLabel = "Enabled")]
        public TikField<string?> Enabled { get; set; }

        /// <summary>interfaces — the interfaces the server listens on, or <c>all</c>.</summary>
        [TikProperty("interfaces", WinboxLabel = "Interfaces")]
        public TikField<TikValueList<string>?> Interfaces { get; set; }

        /// <summary>status — the server state.</summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status", MinRouterOs = "7")]
        public TikField<string?> Status { get; private set; }
    }
}
