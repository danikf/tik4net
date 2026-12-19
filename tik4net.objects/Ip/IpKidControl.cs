namespace tik4net.Objects.Ip
{
    /// <summary>
    /// /ip/kid-control — Kid Control profiles: the hours of the week during which a person's devices may use the internet, and
    /// their rate limit.
    /// https://help.mikrotik.com/docs/display/ROS/Kid+Control
    /// </summary>
    [TikEntity("/ip/kid-control")]
    public class IpKidControl
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the profile's name (a person), which the devices refer to.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>fri — the time ranges of Friday during which internet access is allowed (<c>8h-20h</c>, several comma-separated).</summary>
        [TikProperty("fri", WinboxLabel = "Fri")]
        public TikField<string?> Fri { get; set; }

        /// <summary>mon — the time ranges of Monday during which internet access is allowed.</summary>
        [TikProperty("mon", WinboxLabel = "Mon")]
        public TikField<string?> Mon { get; set; }

        /// <summary>rate-limit — the rate limit of the person's devices, upload/download (<c>1M/2M</c>).</summary>
        [TikProperty("rate-limit", WinboxLabel = "Rate Limit")]
        public TikField<TikRatePair?> RateLimit { get; set; }

        /// <summary>sat — the time ranges of Saturday during which internet access is allowed.</summary>
        [TikProperty("sat", WinboxLabel = "Sat")]
        public TikField<string?> Sat { get; set; }

        /// <summary>sun — the time ranges of Sunday during which internet access is allowed.</summary>
        [TikProperty("sun", WinboxLabel = "Sun")]
        public TikField<string?> Sun { get; set; }

        /// <summary>thu — the time ranges of Thursday during which internet access is allowed.</summary>
        [TikProperty("thu", WinboxLabel = "Thu")]
        public TikField<string?> Thu { get; set; }

        /// <summary>tue — the time ranges of Tuesday during which internet access is allowed.</summary>
        [TikProperty("tue", WinboxLabel = "Tue")]
        public TikField<string?> Tue { get; set; }

        /// <summary>tur-fri — the time ranges of Friday during which <c>rate-limit</c> does not apply (time-unlimited rate).</summary>
        [TikProperty("tur-fri")]
        public TikField<string?> TurFri { get; set; }

        /// <summary>tur-mon — the time ranges of Monday during which <c>rate-limit</c> does not apply.</summary>
        [TikProperty("tur-mon")]
        public TikField<string?> TurMon { get; set; }

        /// <summary>tur-sat — the time ranges of Saturday during which <c>rate-limit</c> does not apply.</summary>
        [TikProperty("tur-sat")]
        public TikField<string?> TurSat { get; set; }

        /// <summary>tur-sun — the time ranges of Sunday during which <c>rate-limit</c> does not apply.</summary>
        [TikProperty("tur-sun")]
        public TikField<string?> TurSun { get; set; }

        /// <summary>tur-thu — the time ranges of Thursday during which <c>rate-limit</c> does not apply.</summary>
        [TikProperty("tur-thu")]
        public TikField<string?> TurThu { get; set; }

        /// <summary>tur-tue — the time ranges of Tuesday during which <c>rate-limit</c> does not apply.</summary>
        [TikProperty("tur-tue")]
        public TikField<string?> TurTue { get; set; }

        /// <summary>tur-wed — the time ranges of Wednesday during which <c>rate-limit</c> does not apply.</summary>
        [TikProperty("tur-wed")]
        public TikField<string?> TurWed { get; set; }

        /// <summary>wed — the time ranges of Wednesday during which internet access is allowed.</summary>
        [TikProperty("wed", WinboxLabel = "Wed")]
        public TikField<string?> Wed { get; set; }

        /// <summary>blocked — <c>true</c> while access is blocked by the schedule.</summary>
        [TikProperty("blocked", IsReadOnly = true, WinboxLabel = "blocked")]
        public TikField<bool?> Blocked { get; private set; }

        /// <summary>pause-left — how long the current pause still lasts.</summary>
        [TikProperty("pause-left", IsReadOnly = true)]
        public TikField<TikDuration?> PauseLeft { get; private set; }

        /// <summary>pause-till — when the current pause ends.</summary>
        [TikProperty("pause-till", IsReadOnly = true, WinboxLabel = "Pause Till")]
        public TikField<string?> PauseTill { get; private set; }

        /// <summary>paused — <c>true</c> while the profile is paused with the <c>pause</c> verb.</summary>
        [TikProperty("paused", IsReadOnly = true, WinboxLabel = "paused")]
        public TikField<bool?> Paused { get; private set; }

        /// <summary>rate-limited — <c>true</c> while the rate limit applies.</summary>
        [TikProperty("rate-limited", IsReadOnly = true, WinboxLabel = "rate limited")]
        public TikField<bool?> RateLimited { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
