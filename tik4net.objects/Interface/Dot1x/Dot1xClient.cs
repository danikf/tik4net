namespace tik4net.Objects.Interface.Dot1x
{
    /// <summary>
    /// /interface/dot1x/client — 802.1X supplicants: the router authenticating itself on an interface to the switch's authenticator
    /// (EAP-TLS, EAP-TTLS, EAP-PEAP, EAP-MSCHAPv2).
    /// https://help.mikrotik.com/docs/display/ROS/Dot1X
    /// </summary>
    [TikEntity("/interface/dot1x/client")]
    public class Dot1xClient
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>anon-identity — the outer (anonymous) identity sent in the EAP tunnel methods.</summary>
        [TikProperty("anon-identity", WinboxLabel = "Anon. Identity")]
        public TikField<string?> AnonIdentity { get; set; }

        /// <summary>certificate — the client certificate (for EAP-TLS), or <c>none</c>.</summary>
        [TikProperty("certificate", WinboxLabel = "Certificate")]
        public TikField<string?> Certificate { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>The values of <see cref="EapMethods"/>.</summary>
        public enum EapMethodsType
        {
            /// <summary>eap-mschapv2</summary>
            [TikEnum("eap-mschapv2")] EapMschapv2,
            /// <summary>eap-peap</summary>
            [TikEnum("eap-peap")] EapPeap,
            /// <summary>eap-tls</summary>
            [TikEnum("eap-tls")] EapTls,
            /// <summary>eap-ttls</summary>
            [TikEnum("eap-ttls")] EapTtls,
        }

        /// <summary>eap-methods — the EAP methods the supplicant offers, in order. The router requires it on add.</summary>
        /// <seealso cref="EapMethodsType"/>
        [TikProperty("eap-methods", WinboxLabel = "EAP Methods")]
        public TikField<TikValueList<EapMethodsType>?> EapMethods { get; set; }

        /// <summary>identity — the identity (user name) the supplicant authenticates as.</summary>
        [TikProperty("identity", WinboxLabel = "Identity")]
        public TikField<string?> Identity { get; set; }

        /// <summary>interface — the interface the supplicant authenticates on.</summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>password — the password for EAP-MSCHAPv2, EAP-TTLS and EAP-PEAP.</summary>
        [TikProperty("password", IsSensitive = true, WinboxLabel = "Password")]
        public TikField<string?> Password { get; set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <summary>status — the authentication state (<c>authenticated</c>, <c>authenticating</c>, <c>rejected</c>, …).</summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status")]
        public TikField<string?> Status { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Interface.Value;
    }
}
