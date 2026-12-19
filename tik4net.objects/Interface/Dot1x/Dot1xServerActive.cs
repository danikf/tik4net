namespace tik4net.Objects.Interface.Dot1x
{
    /// <summary>
    /// /interface/dot1x/server/active — the sessions authenticated by the 802.1X authenticators (read-only).
    /// https://help.mikrotik.com/docs/display/ROS/Dot1X
    /// </summary>
    [TikEntity("/interface/dot1x/server/active", SupportedOperations = TikEntityOperations.Remove)]
    public class Dot1xServerActive
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>auth-info — how the session was authenticated.</summary>
        [TikProperty("auth-info", IsReadOnly = true, WinboxLabel = "Auth. Info")]
        public TikField<string?> AuthInfo { get; private set; }

        /// <summary>client-mac — the MAC address of the authenticated device.</summary>
        [TikProperty("client-mac", IsReadOnly = true)]
        public TikField<string?> ClientMac { get; private set; }

        /// <summary>interface — the port the device is on.</summary>
        [TikProperty("interface", IsReadOnly = true, WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; private set; }

        /// <summary>session-id — the accounting session id.</summary>
        [TikProperty("session-id", IsReadOnly = true, WinboxLabel = "Session ID")]
        public TikField<string?> SessionId { get; private set; }

        /// <summary>username — the user name the device authenticated as.</summary>
        [TikProperty("username", IsReadOnly = true, WinboxLabel = "Username")]
        public TikField<string?> Username { get; private set; }

        /// <summary>vlan-id — the VLAN the RADIUS server assigned, if any.</summary>
        [TikProperty("vlan-id", IsReadOnly = true, WinboxLabel = "VLAN ID")]
        public TikField<int?> VlanId { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Interface.Value + " " + ClientMac.Value;
    }
}
