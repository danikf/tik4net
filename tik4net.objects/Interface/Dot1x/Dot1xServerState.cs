namespace tik4net.Objects.Interface.Dot1x
{
    /// <summary>
    /// /interface/dot1x/server/state — the authorization state of each 802.1X authenticator port (read-only).
    /// https://help.mikrotik.com/docs/display/ROS/Dot1X
    /// </summary>
    [TikEntity("/interface/dot1x/server/state", SupportedOperations = TikEntityOperations.None)]
    public class Dot1xServerState
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>interface — the authenticator port.</summary>
        [TikProperty("interface", IsReadOnly = true, WinboxLabel = "Interface")]
        public TikField<string?> Interface { get; private set; }

        /// <summary>status — the port's authorization state.</summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status")]
        public TikField<string?> Status { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Interface.Value + " " + Status.Value;
    }
}
