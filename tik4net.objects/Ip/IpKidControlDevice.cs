namespace tik4net.Objects.Ip
{
    /// <summary>
    /// /ip/kid-control/device — the devices (by MAC address) assigned to a Kid Control profile (<see cref="IpKidControl"/>),
    /// and their traffic counters.
    /// https://help.mikrotik.com/docs/display/ROS/Kid+Control
    /// </summary>
    [TikEntity("/ip/kid-control/device")]
    public class IpKidControlDevice
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the device's name.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>mac-address — the device's MAC address.</summary>
        [TikProperty("mac-address", WinboxLabel = "MAC Address")]
        public TikField<string?> MacAddress { get; set; }

        /// <summary>user — the Kid Control profile (<see cref="IpKidControl"/>) the device belongs to.</summary>
        [TikProperty("user", WinboxLabel = "User")]
        public TikField<string?> User { get; set; }

        /// <summary>activity — what the device is doing, as far as the router can tell (the site last used).</summary>
        [TikProperty("activity", IsReadOnly = true, WinboxLabel = "Activity")]
        public TikField<string?> Activity { get; private set; }

        /// <summary>blocked — <c>true</c> while the device is blocked.</summary>
        [TikProperty("blocked", IsReadOnly = true, WinboxLabel = "blocked")]
        public TikField<bool?> Blocked { get; private set; }

        /// <summary>bytes-down — bytes downloaded by the device.</summary>
        [TikProperty("bytes-down", IsReadOnly = true, WinboxLabel = "Bytes Down")]
        public TikField<long?> BytesDown { get; private set; }

        /// <summary>bytes-up — bytes uploaded by the device.</summary>
        [TikProperty("bytes-up", IsReadOnly = true, WinboxLabel = "Bytes Up")]
        public TikField<long?> BytesUp { get; private set; }

        /// <summary>dynamic — &lt;c&gt;true&lt;/c&gt; when the router created the row itself (a service or a protocol); it goes away with its source.</summary>
        [TikProperty("dynamic", IsReadOnly = true)]
        public TikField<bool?> Dynamic { get; private set; }

        /// <summary>idle-time — how long the device has been idle.</summary>
        [TikProperty("idle-time", IsReadOnly = true)]
        public TikField<TikDuration?> IdleTime { get; private set; }

        /// <summary>inactive — &lt;c&gt;true&lt;/c&gt; when the row is not in effect.</summary>
        [TikProperty("inactive", IsReadOnly = true)]
        public TikField<bool?> Inactive { get; private set; }

        /// <summary>ip-address — the device's current IP address.</summary>
        [TikProperty("ip-address", IsReadOnly = true, WinboxLabel = "IP Address")]
        public TikField<string?> IpAddress { get; private set; }

        /// <summary>limited — <c>true</c> while the device's rate is limited.</summary>
        [TikProperty("limited", IsReadOnly = true)]
        public TikField<bool?> Limited { get; private set; }

        /// <summary>rate-down — the device's current download rate.</summary>
        [TikProperty("rate-down", IsReadOnly = true, WinboxLabel = "Rate Down")]
        public TikField<string?> RateDown { get; private set; }

        /// <summary>rate-up — the device's current upload rate.</summary>
        [TikProperty("rate-up", IsReadOnly = true, WinboxLabel = "Rate Up")]
        public TikField<string?> RateUp { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
