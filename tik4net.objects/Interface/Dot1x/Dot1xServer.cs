namespace tik4net.Objects.Interface.Dot1x
{
    /// <summary>
    /// /interface/dot1x/server — 802.1X authenticators: ports on which the router (a switch) requires the attached device to
    /// authenticate, against RADIUS, and the MAC-auth fallback.
    /// https://help.mikrotik.com/docs/display/ROS/Dot1X
    /// </summary>
    [TikEntity("/interface/dot1x/server")]
    public class Dot1xServer
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>accounting — whether RADIUS accounting is sent for the port's sessions.</summary>
        [TikProperty("accounting", DefaultValue = "yes", WinboxLabel = "Accounting")]
        public TikField<bool?> Accounting { get; set; }

        /// <summary>auth-timeout — how long the authenticator waits for the RADIUS server.</summary>
        [TikProperty("auth-timeout", DefaultValue = "1m", WinboxLabel = "Auth. Timeout")]
        public TikField<TikDuration?> AuthTimeout { get; set; }

        /// <summary>The values of <see cref="AuthTypes"/>.</summary>
        public enum AuthTypesType
        {
            /// <summary>dot1x</summary>
            [TikEnum("dot1x")] Dot1x,
            /// <summary>mac-auth</summary>
            [TikEnum("mac-auth")] MacAuth,
        }

        /// <summary>auth-types — the authentication types used on the port: <c>dot1x</c> and/or <c>mac-auth</c>.</summary>
        /// <seealso cref="AuthTypesType"/>
        [TikProperty("auth-types", DefaultValue = "dot1x", WinboxLabel = "Auth. Types")]
        public TikField<TikValueList<AuthTypesType>?> AuthTypes { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>guest-vlan-id — the VLAN a device that does not answer 802.1X is put in.</summary>
        [TikProperty("guest-vlan-id", WinboxLabel = "Guest VLAN ID", MinRouterOs = "7")]
        public TikField<int?> GuestVlanId { get; set; }

        /// <summary>interface — the port (or interface list) that requires authentication.</summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>interim-update — the interval of interim RADIUS accounting updates.</summary>
        [TikProperty("interim-update", WinboxLabel = "Interim Update")]
        public TikField<TikDuration?> InterimUpdate { get; set; }

        /// <summary>The values of <see cref="MacAuthMode"/>.</summary>
        public enum MacAuthModeType
        {
            /// <summary>mac-as-username</summary>
            [TikEnum("mac-as-username")] MacAsUsername,
            /// <summary>mac-as-username-and-password</summary>
            [TikEnum("mac-as-username-and-password")] MacAsUsernameAndPassword,
        }

        /// <summary>mac-auth-mode — for MAC authentication: the MAC address as user name only, or as user name and password.</summary>
        /// <seealso cref="MacAuthModeType"/>
        [TikProperty("mac-auth-mode", WinboxLabel = "MAC Auth. Mode")]
        public TikField<MacAuthModeType?> MacAuthMode { get; set; }

        /// <summary>radius-mac-format — how the MAC address is spelled to RADIUS (<c>XX:XX:XX:XX:XX:XX</c>, <c>xxxxxxxxxxxx</c>, …).</summary>
        [TikProperty("radius-mac-format", WinboxLabel = "RADIUS MAC Format")]
        public TikField<string?> RadiusMacFormat { get; set; }

        /// <summary>reauth-period — how often an authenticated device must authenticate again.</summary>
        [TikProperty("reauth-period", MinRouterOs = "7.22")]
        public TikField<TikDuration?> ReauthPeriod { get; set; }

        /// <summary>reauth-timeout — how long the authenticator waits for the device during reauthentication.</summary>
        [TikProperty("reauth-timeout", WinboxLabel = "Reauth. Timeout", MinRouterOs = "7")]
        public TikField<TikDuration?> ReauthTimeout { get; set; }

        /// <summary>reject-vlan-id — the VLAN a device whose authentication was rejected is put in.</summary>
        [TikProperty("reject-vlan-id", WinboxLabel = "Reject VLAN ID")]
        public TikField<int?> RejectVlanId { get; set; }

        /// <summary>retrans-timeout — the interval of EAP request retransmissions to the device.</summary>
        [TikProperty("retrans-timeout", DefaultValue = "30s", WinboxLabel = "Retrans. Timeout")]
        public TikField<TikDuration?> RetransTimeout { get; set; }

        /// <summary>server-fail-vlan-id — the VLAN devices are put in while the RADIUS server is unreachable.</summary>
        [TikProperty("server-fail-vlan-id", WinboxLabel = "Server Fail VLAN ID", MinRouterOs = "7")]
        public TikField<int?> ServerFailVlanId { get; set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Interface.Value;
    }
}
