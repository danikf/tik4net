namespace tik4net.Objects.Ip.Smb
{
    /// <summary>
    /// /ip/smb/shares — the folders the SMB server shares, by share name.
    /// https://help.mikrotik.com/docs/display/ROS/SMB
    /// </summary>
    [TikEntity("/ip/smb/shares")]
    public class SmbShare
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the name other menus refer to the row by.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>directory — the directory on the router that is shared.</summary>
        [TikProperty("directory", WinboxLabel = "Directory")]
        public TikField<string?> Directory { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>invalid-users — the SMB users that may not use the share (RouterOS 7.22 and later).</summary>
        [TikProperty("invalid-users", WinboxLabel = "Invalid Users", MinRouterOs = "7")]
        public TikField<TikValueList<string>?> InvalidUsers { get; set; }

        /// <summary>max-sessions — how many sessions may use the share at once.</summary>
        [TikProperty("max-sessions", WinboxLabel = "Max Sessions", MaxRouterOs = "6")]
        public TikField<int?> MaxSessions { get; set; }

        /// <summary>read-only — whether the share is read-only.</summary>
        [TikProperty("read-only", WinboxLabel = "Read Only", MinRouterOs = "7")]
        public TikField<bool?> ReadOnly { get; set; }

        /// <summary>require-encryption — whether clients must use SMB encryption (RouterOS 7).</summary>
        [TikProperty("require-encryption", WinboxLabel = "Require Encryption", MinRouterOs = "7")]
        public TikField<bool?> RequireEncryption { get; set; }

        /// <summary>valid-users — the SMB users that may use the share; empty for all (RouterOS 7.22 and later).</summary>
        [TikProperty("valid-users", WinboxLabel = "Valid Users", MinRouterOs = "7")]
        public TikField<TikValueList<string>?> ValidUsers { get; set; }

        /// <summary>default — <c>true</c> for the built-in <c>pub</c> share.</summary>
        [TikProperty("default", IsReadOnly = true)]
        public TikField<bool?> Default { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
