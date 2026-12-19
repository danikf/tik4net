namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/user/group — User Manager user groups: the outer and inner authentication methods their users may use
    /// and the RADIUS attributes sent for them.
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/user/group", MinRouterOs = "7")]
    public class UserManagerUserGroup
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the group's name.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>attributes — RADIUS attributes sent for the group's users, each <c>Name:value</c>.</summary>
        [TikProperty("attributes", WinboxLabel = "Attributes")]
        public TikField<TikValueList<string>?> Attributes { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>The values of <see cref="InnerAuths"/>.</summary>
        public enum InnerAuthsType
        {
            /// <summary>ttls-pap</summary>
            [TikEnum("ttls-pap")] TtlsPap,
            /// <summary>ttls-chap</summary>
            [TikEnum("ttls-chap")] TtlsChap,
            /// <summary>ttls-mschap1</summary>
            [TikEnum("ttls-mschap1")] TtlsMschap1,
            /// <summary>ttls-mschap2</summary>
            [TikEnum("ttls-mschap2")] TtlsMschap2,
            /// <summary>peap-mschap2</summary>
            [TikEnum("peap-mschap2")] PeapMschap2,
        }

        /// <summary>inner-auths — the inner authentication methods allowed inside EAP-TTLS and EAP-PEAP.</summary>
        /// <seealso cref="InnerAuthsType"/>
        [TikProperty("inner-auths", WinboxLabel = "Inner Auths")]
        public TikField<TikValueList<InnerAuthsType>?> InnerAuths { get; set; }

        /// <summary>The values of <see cref="OuterAuths"/>.</summary>
        public enum OuterAuthsType
        {
            /// <summary>pap</summary>
            [TikEnum("pap")] Pap,
            /// <summary>chap</summary>
            [TikEnum("chap")] Chap,
            /// <summary>mschap1</summary>
            [TikEnum("mschap1")] Mschap1,
            /// <summary>mschap2</summary>
            [TikEnum("mschap2")] Mschap2,
            /// <summary>eap-tls</summary>
            [TikEnum("eap-tls")] EapTls,
            /// <summary>eap-ttls</summary>
            [TikEnum("eap-ttls")] EapTtls,
            /// <summary>eap-peap</summary>
            [TikEnum("eap-peap")] EapPeap,
            /// <summary>eap-mschap2</summary>
            [TikEnum("eap-mschap2")] EapMschap2,
        }

        /// <summary>outer-auths — the authentication methods allowed.</summary>
        /// <seealso cref="OuterAuthsType"/>
        [TikProperty("outer-auths", WinboxLabel = "Outer Auths")]
        public TikField<TikValueList<OuterAuthsType>?> OuterAuths { get; set; }

        /// <summary>default — <c>true</c> for the built-in groups (<c>default</c>, <c>default-anonymous</c>).</summary>
        [TikProperty("default", IsReadOnly = true, WinboxLabel = "default")]
        public TikField<bool?> Default { get; private set; }

        /// <summary>default-name — the built-in group's original name.</summary>
        [TikProperty("default-name", IsReadOnly = true)]
        public TikField<string?> DefaultName { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
