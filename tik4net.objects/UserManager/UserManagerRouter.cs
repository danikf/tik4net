namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/router — the NAS devices (RADIUS clients) allowed to ask User Manager: their address and shared secret.
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/router", MinRouterOs = "7")]
    public class UserManagerRouter
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the NAS's name.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>address — the NAS's IP address, from which its RADIUS requests come.</summary>
        [TikProperty("address", WinboxLabel = "Address")]
        public TikField<string?> Address { get; set; }

        /// <summary>coa-port — the NAS's port for CoA and Disconnect requests.</summary>
        [TikProperty("coa-port", WinboxLabel = "CoA Port")]
        public TikField<int?> CoaPort { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>The values of <see cref="Protocol"/>.</summary>
        public enum ProtocolType
        {
            /// <summary>radsec</summary>
            [TikEnum("radsec")] Radsec,
            /// <summary>udp</summary>
            [TikEnum("udp")] Udp,
        }

        /// <summary>protocol — how the NAS talks to User Manager: <c>udp</c> (RADIUS) or <c>radsec</c> (RouterOS 7.22 and later).</summary>
        /// <seealso cref="ProtocolType"/>
        [TikProperty("protocol", WinboxLabel = "Protocol")]
        public TikField<ProtocolType?> Protocol { get; set; }

        /// <summary>shared-secret — the RADIUS shared secret of the NAS.</summary>
        [TikProperty("shared-secret", IsSensitive = true, WinboxLabel = "Shared Secret")]
        public TikField<string?> SharedSecret { get; set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
