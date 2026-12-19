namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/session — the sessions User Manager accounted: user, NAS, addresses, times and the traffic of each, active
    /// and finished. Read-only; finished sessions can be removed.
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/session", SupportedOperations = TikEntityOperations.Remove, MinRouterOs = "7")]
    public class UserManagerSession
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>acct-multi-session-id — the Acct-Multi-Session-Id the NAS sent.</summary>
        [TikProperty("acct-multi-session-id", IsReadOnly = true, WinboxLabel = "Acct Multi Session ID")]
        public TikField<string?> AcctMultiSessionId { get; private set; }

        /// <summary>acct-session-id — the Acct-Session-Id the NAS sent.</summary>
        [TikProperty("acct-session-id", IsReadOnly = true, WinboxLabel = "Acct Session ID")]
        public TikField<string?> AcctSessionId { get; private set; }

        /// <summary>active — <c>true</c> while the session is open.</summary>
        [TikProperty("active", IsReadOnly = true, WinboxLabel = "active")]
        public TikField<bool?> Active { get; private set; }

        /// <summary>calling-station-id — the client's Calling-Station-Id (its MAC address, for hotspot and PPPoE).</summary>
        [TikProperty("calling-station-id", IsReadOnly = true, WinboxLabel = "Calling Station ID")]
        public TikField<string?> CallingStationId { get; private set; }

        /// <summary>download — bytes the user downloaded in the session.</summary>
        [TikProperty("download", IsReadOnly = true, WinboxLabel = "Download")]
        public TikField<long?> Download { get; private set; }

        /// <summary>ended — when the session ended.</summary>
        [TikProperty("ended", IsReadOnly = true, WinboxLabel = "Ended")]
        public TikField<string?> Ended { get; private set; }

        /// <summary>last-accounting-packet — when the last accounting packet for the session arrived, as the router prints it.</summary>
        [TikProperty("last-accounting-packet", IsReadOnly = true, WinboxLabel = "Last Accounting Packet")]
        public TikField<string?> LastAccountingPacket { get; private set; }

        /// <summary>nas-identifier — the NAS-Identifier of the NAS the session is on.</summary>
        [TikProperty("nas-identifier", IsReadOnly = true, WinboxLabel = "NAS Identifier", MinRouterOs = "7.22")]
        public TikField<string?> NasIdentifier { get; private set; }

        /// <summary>nas-ip-address — the NAS-IP-Address of the NAS the session is on.</summary>
        [TikProperty("nas-ip-address", IsReadOnly = true, WinboxLabel = "NAS IP Address")]
        public TikField<string?> NasIpAddress { get; private set; }

        /// <summary>nas-port-id — the NAS-Port-Id (the NAS's interface) of the session.</summary>
        [TikProperty("nas-port-id", IsReadOnly = true, WinboxLabel = "NAS Port ID")]
        public TikField<string?> NasPortId { get; private set; }

        /// <summary>nas-port-type — the NAS-Port-Type of the session (<c>ethernet</c>, <c>wireless-802.11</c>, …).</summary>
        [TikProperty("nas-port-type", IsReadOnly = true, WinboxLabel = "NAS Port Type")]
        public TikField<string?> NasPortType { get; private set; }

        /// <summary>started — when the session started.</summary>
        [TikProperty("started", IsReadOnly = true, WinboxLabel = "Started")]
        public TikField<string?> Started { get; private set; }

        /// <summary>status — the session's state as accounting reported it (<c>start</c>, <c>interim</c>, <c>stop</c>, …).</summary>
        [TikProperty("status", IsReadOnly = true, WinboxLabel = "Status")]
        public TikField<string?> Status { get; private set; }

        /// <summary>terminate-cause — why the session ended (<c>User-Request</c>, <c>Idle-Timeout</c>, …).</summary>
        [TikProperty("terminate-cause", IsReadOnly = true, WinboxLabel = "Terminate Cause")]
        public TikField<string?> TerminateCause { get; private set; }

        /// <summary>upload — bytes the user uploaded in the session.</summary>
        [TikProperty("upload", IsReadOnly = true, WinboxLabel = "Upload")]
        public TikField<long?> Upload { get; private set; }

        /// <summary>uptime — how long the session lasted, or has lasted so far.</summary>
        [TikProperty("uptime", IsReadOnly = true, WinboxLabel = "Uptime")]
        public TikField<TikDuration?> Uptime { get; private set; }

        /// <summary>user — the user (<see cref="UserManagerUser"/>) of the session.</summary>
        [TikProperty("user", IsReadOnly = true, WinboxLabel = "User")]
        public TikField<string?> User { get; private set; }

        /// <summary>user-address — the IP address the user had in the session.</summary>
        [TikProperty("user-address", IsReadOnly = true, WinboxLabel = "User Address")]
        public TikField<string?> UserAddress { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => User.Value + " " + UserAddress.Value;
    }
}
