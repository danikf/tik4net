namespace tik4net.Objects.Interface
{
    /// <summary>
    /// /interface/macsec — MACsec (IEEE 802.1AE) interfaces: an encrypted, authenticated layer-2 link on top of an Ethernet
    /// interface, keyed by a pre-shared CAK/CKN or by 802.1X.
    /// https://help.mikrotik.com/docs/display/ROS/MACsec
    /// </summary>
    [TikEntity("/interface/macsec", MinRouterOs = "7")]
    public class InterfaceMacsec
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the name other menus refer to the row by.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>cak — the pre-shared Connectivity Association Key (hex, 32 or 64 digits); with <c>ckn</c>, keys the link without 802.1X.</summary>
        [TikProperty("cak", IsSensitive = true, WinboxLabel = "CAK")]
        public TikField<string?> Cak { get; set; }

        /// <summary>ckn — the Connectivity Association Key Name (hex) that goes with <c>cak</c>.</summary>
        [TikProperty("ckn", WinboxLabel = "CKN")]
        public TikField<string?> Ckn { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>interface — the Ethernet interface the MACsec link runs on.</summary>
        [TikProperty("interface", WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; set; }

        /// <summary>mtu — the layer-3 MTU of the MACsec interface.</summary>
        [TikProperty("mtu", DefaultValue = "1468", WinboxLabel = "MTU")]
        public TikField<int?> Mtu { get; set; }

        /// <summary>profile — the MACsec profile (<see cref="InterfaceMacsecProfile"/>) the interface uses.</summary>
        [TikProperty("profile", WinboxLabel = "Profile")]
        public TikField<string?> Profile { get; set; }

        /// <summary>hw-offloaded — <c>true</c> when the encryption runs in the switch chip.</summary>
        [TikProperty("hw-offloaded", IsReadOnly = true, WinboxLabel = "Hw. Offloaded")]
        public TikField<bool?> HwOffloaded { get; private set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true, WinboxLabel = "inactive")]
        public TikField<bool?> Inactive { get; private set; }

        /// <summary>running — &lt;c&gt;true&lt;/c&gt; while the interface is up.</summary>
        [TikProperty("running", IsReadOnly = true, WinboxLabel = "running")]
        public TikField<bool?> Running { get; private set; }

        /// <summary>rx-bad-tag — frames received with an invalid SecTAG.</summary>
        [TikProperty("rx-bad-tag", IsReadOnly = true)]
        public TikField<long?> RxBadTag { get; private set; }

        /// <summary>rx-no-sci — frames received with an unknown SCI.</summary>
        [TikProperty("rx-no-sci", IsReadOnly = true)]
        public TikField<long?> RxNoSci { get; private set; }

        /// <summary>rx-no-tag — frames received without a SecTAG.</summary>
        [TikProperty("rx-no-tag", IsReadOnly = true)]
        public TikField<long?> RxNoTag { get; private set; }

        /// <summary>rx-overrun — frames dropped because the decryption engine was overrun.</summary>
        [TikProperty("rx-overrun", IsReadOnly = true)]
        public TikField<long?> RxOverrun { get; private set; }

        /// <summary>rx-sa-invalid — frames received invalid, per receive SA.</summary>
        [TikProperty("rx-sa-invalid", IsReadOnly = true)]
        public TikField<long?> RxSaInvalid { get; private set; }

        /// <summary>rx-sa-not-using-sa — frames received for a receive SA not in use.</summary>
        [TikProperty("rx-sa-not-using-sa", IsReadOnly = true)]
        public TikField<long?> RxSaNotUsingSa { get; private set; }

        /// <summary>rx-sa-not-valid — frames received not valid, per receive SA.</summary>
        [TikProperty("rx-sa-not-valid", IsReadOnly = true)]
        public TikField<long?> RxSaNotValid { get; private set; }

        /// <summary>rx-sa-ok — frames received valid, per receive SA.</summary>
        [TikProperty("rx-sa-ok", IsReadOnly = true)]
        public TikField<long?> RxSaOk { get; private set; }

        /// <summary>rx-sa-unused-sa — frames received for an unused receive SA.</summary>
        [TikProperty("rx-sa-unused-sa", IsReadOnly = true)]
        public TikField<long?> RxSaUnusedSa { get; private set; }

        /// <summary>rx-sc-decrypted-byte — bytes decrypted on the receive channel.</summary>
        [TikProperty("rx-sc-decrypted-byte", IsReadOnly = true)]
        public TikField<long?> RxScDecryptedByte { get; private set; }

        /// <summary>rx-sc-delayed — frames received delayed (replay window).</summary>
        [TikProperty("rx-sc-delayed", IsReadOnly = true)]
        public TikField<long?> RxScDelayed { get; private set; }

        /// <summary>rx-sc-invalid — frames received invalid on the receive channel.</summary>
        [TikProperty("rx-sc-invalid", IsReadOnly = true)]
        public TikField<long?> RxScInvalid { get; private set; }

        /// <summary>rx-sc-late — frames received late (replay protection).</summary>
        [TikProperty("rx-sc-late", IsReadOnly = true)]
        public TikField<long?> RxScLate { get; private set; }

        /// <summary>rx-sc-not-using-sa — frames received for an SA not in use on the receive channel.</summary>
        [TikProperty("rx-sc-not-using-sa", IsReadOnly = true)]
        public TikField<long?> RxScNotUsingSa { get; private set; }

        /// <summary>rx-sc-not-valid — frames received not valid on the receive channel.</summary>
        [TikProperty("rx-sc-not-valid", IsReadOnly = true)]
        public TikField<long?> RxScNotValid { get; private set; }

        /// <summary>rx-sc-ok — frames received valid on the receive channel.</summary>
        [TikProperty("rx-sc-ok", IsReadOnly = true)]
        public TikField<long?> RxScOk { get; private set; }

        /// <summary>rx-sc-unchecked — frames received unchecked on the receive channel.</summary>
        [TikProperty("rx-sc-unchecked", IsReadOnly = true)]
        public TikField<long?> RxScUnchecked { get; private set; }

        /// <summary>rx-sc-unused-sa — frames received for an unused SA on the receive channel.</summary>
        [TikProperty("rx-sc-unused-sa", IsReadOnly = true)]
        public TikField<long?> RxScUnusedSa { get; private set; }

        /// <summary>rx-sc-validated-byte — bytes validated on the receive channel.</summary>
        [TikProperty("rx-sc-validated-byte", IsReadOnly = true)]
        public TikField<long?> RxScValidatedByte { get; private set; }

        /// <summary>rx-unknown-sci — frames received with an unknown SCI.</summary>
        [TikProperty("rx-unknown-sci", IsReadOnly = true)]
        public TikField<long?> RxUnknownSci { get; private set; }

        /// <summary>rx-untagged — untagged frames received.</summary>
        [TikProperty("rx-untagged", IsReadOnly = true)]
        public TikField<long?> RxUntagged { get; private set; }

        /// <summary>status — the key agreement state.</summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status")]
        public TikField<string?> Status { get; private set; }

        /// <summary>tx-sa-encrypted — frames encrypted, per transmit SA.</summary>
        [TikProperty("tx-sa-encrypted", IsReadOnly = true)]
        public TikField<long?> TxSaEncrypted { get; private set; }

        /// <summary>tx-sa-protected — frames integrity-protected, per transmit SA.</summary>
        [TikProperty("tx-sa-protected", IsReadOnly = true)]
        public TikField<long?> TxSaProtected { get; private set; }

        /// <summary>tx-sc-encrypted-byte — bytes encrypted on the transmit channel.</summary>
        [TikProperty("tx-sc-encrypted-byte", IsReadOnly = true)]
        public TikField<long?> TxScEncryptedByte { get; private set; }

        /// <summary>tx-sc-encrypted-packet — frames encrypted on the transmit channel.</summary>
        [TikProperty("tx-sc-encrypted-packet", IsReadOnly = true)]
        public TikField<long?> TxScEncryptedPacket { get; private set; }

        /// <summary>tx-sc-protected-byte — bytes integrity-protected on the transmit channel.</summary>
        [TikProperty("tx-sc-protected-byte", IsReadOnly = true)]
        public TikField<long?> TxScProtectedByte { get; private set; }

        /// <summary>tx-sc-protected-packet — frames integrity-protected on the transmit channel.</summary>
        [TikProperty("tx-sc-protected-packet", IsReadOnly = true)]
        public TikField<long?> TxScProtectedPacket { get; private set; }

        /// <summary>tx-too-long — frames too long to transmit.</summary>
        [TikProperty("tx-too-long", IsReadOnly = true)]
        public TikField<long?> TxTooLong { get; private set; }

        /// <summary>tx-untagged — untagged frames transmitted.</summary>
        [TikProperty("tx-untagged", IsReadOnly = true)]
        public TikField<long?> TxUntagged { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
