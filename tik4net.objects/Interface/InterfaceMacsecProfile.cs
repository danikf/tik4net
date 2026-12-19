namespace tik4net.Objects.Interface
{
    /// <summary>
    /// /interface/macsec/profile — MACsec profiles: the key-server priority and the other settings a MACsec interface
    /// (<see cref="InterfaceMacsec"/>) refers to by name.
    /// https://help.mikrotik.com/docs/display/ROS/MACsec
    /// </summary>
    [TikEntity("/interface/macsec/profile", MinRouterOs = "7")]
    public class InterfaceMacsecProfile
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the name other menus refer to the row by.</summary>
        [TikProperty("name")]
        public TikField<string?> Name { get; set; }

        /// <summary>The values of <see cref="Ciphers"/>.</summary>
        public enum CiphersType
        {
            /// <summary>aes-gcm-128</summary>
            [TikEnum("aes-gcm-128")] AesGcm128,
            /// <summary>aes-gcm-xpn-128</summary>
            [TikEnum("aes-gcm-xpn-128")] AesGcmXpn128,
        }

        /// <summary>ciphers — the cipher suite used. The router requires it on add.</summary>
        /// <seealso cref="CiphersType"/>
        [TikProperty("ciphers", MinRouterOs = "7.22")]
        public TikField<CiphersType?> Ciphers { get; set; }

        /// <summary>server-priority — the key-server priority: of the two peers, the one with the lower number becomes the key server.</summary>
        [TikProperty("server-priority")]
        public TikField<int?> ServerPriority { get; set; }

        /// <summary>default — <c>true</c> for the built-in profile.</summary>
        [TikProperty("default", IsReadOnly = true)]
        public TikField<bool?> Default { get; private set; }

        /// <summary>default-name — the built-in profile's original name.</summary>
        [TikProperty("default-name", IsReadOnly = true)]
        public TikField<string?> DefaultName { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
