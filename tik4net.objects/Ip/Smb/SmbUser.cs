namespace tik4net.Objects.Ip.Smb
{
    /// <summary>
    /// /ip/smb/users — the accounts that can log in to the SMB server, and whether each is read-only.
    /// https://help.mikrotik.com/docs/display/ROS/SMB
    /// </summary>
    [TikEntity("/ip/smb/users")]
    public class SmbUser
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

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>password — the user's password.</summary>
        [TikProperty("password", IsSensitive = true, WinboxLabel = "Password")]
        public TikField<string?> Password { get; set; }

        /// <summary>read-only — whether the user may only read.</summary>
        [TikProperty("read-only", WinboxLabel = "Read Only")]
        public TikField<bool?> ReadOnly { get; set; }

        /// <summary>default — <c>true</c> for the built-in <c>guest</c> user.</summary>
        [TikProperty("default", IsReadOnly = true)]
        public TikField<bool?> Default { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
