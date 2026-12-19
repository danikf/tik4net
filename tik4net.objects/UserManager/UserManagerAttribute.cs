namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/attribute — the RADIUS attributes User Manager knows (vendor, type, value type), which groups and profiles
    /// refer to by name; the standard ones are built in.
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/attribute", MinRouterOs = "7")]
    public class UserManagerAttribute
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the attribute's name, by which users and groups refer to it (<c>Mikrotik-Rate-Limit</c>).</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>The values of <see cref="PacketTypes"/>.</summary>
        public enum PacketTypesType
        {
            /// <summary>access-accept</summary>
            [TikEnum("access-accept")] AccessAccept,
            /// <summary>access-challenge</summary>
            [TikEnum("access-challenge")] AccessChallenge,
        }

        /// <summary>packet-types — the RADIUS packets the attribute may be sent in.</summary>
        /// <seealso cref="PacketTypesType"/>
        [TikProperty("packet-types", WinboxLabel = "Packet Types")]
        public TikField<TikValueList<PacketTypesType>?> PacketTypes { get; set; }

        /// <summary>type-id — the attribute's type number (within the vendor).</summary>
        [TikProperty("type-id", WinboxLabel = "Type ID")]
        public TikField<int?> TypeId { get; set; }

        /// <summary>The values of <see cref="ValueType"/>.</summary>
        public enum ValueTypeType
        {
            /// <summary>hex</summary>
            [TikEnum("hex")] Hex,
            /// <summary>ip-address</summary>
            [TikEnum("ip-address")] IpAddress,
            /// <summary>ip6-prefix</summary>
            [TikEnum("ip6-prefix")] Ip6Prefix,
            /// <summary>macro</summary>
            [TikEnum("macro")] Macro,
            /// <summary>string</summary>
            [TikEnum("string")] String,
            /// <summary>uint32</summary>
            [TikEnum("uint32")] Uint32,
        }

        /// <summary>value-type — how the attribute's value is encoded.</summary>
        /// <seealso cref="ValueTypeType"/>
        [TikProperty("value-type", WinboxLabel = "Value Type")]
        public TikField<ValueTypeType?> ValueType { get; set; }

        /// <summary>vendor-id — the vendor the attribute belongs to: <c>standard</c>, <c>Mikrotik</c>, <c>Microsoft</c>, <c>Cisco</c> or a vendor number.</summary>
        [TikProperty("vendor-id", WinboxLabel = "Vendor ID")]
        public TikField<string?> VendorId { get; set; }

        /// <summary>default — <c>true</c> for a built-in attribute.</summary>
        [TikProperty("default", IsReadOnly = true)]
        public TikField<bool?> Default { get; private set; }

        /// <summary>default-name — the built-in attribute's original name.</summary>
        [TikProperty("default-name", IsReadOnly = true)]
        public TikField<string?> DefaultName { get; private set; }

        /// <summary>standard-name — the attribute's name in the RADIUS standard, for a built-in one.</summary>
        [TikProperty("standard-name", IsReadOnly = true, WinboxLabel = "Standard Name")]
        public TikField<string?> StandardName { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
