namespace tik4net.Objects.UserManager
{
    /// <summary>
    /// /user-manager/limitation — User Manager limitations: rate limits, transfer and uptime quotas, which a profile enforces
    /// through <see cref="UserManagerProfileLimitation"/>.
    /// https://help.mikrotik.com/docs/display/ROS/User+Manager
    /// </summary>
    [TikEntity("/user-manager/limitation", MinRouterOs = "7")]
    public class UserManagerLimitation
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the limitation's name.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>download-limit — the download quota in bytes; <c>0</c> = unlimited.</summary>
        [TikProperty("download-limit", WinboxLabel = "Download Limit")]
        public TikField<long?> DownloadLimit { get; set; }

        /// <summary>rate-limit-burst-rx — the burst rate of the user's receive (upload) direction.</summary>
        [TikProperty("rate-limit-burst-rx")]
        public TikField<TikDataRate?> RateLimitBurstRx { get; set; }

        /// <summary>rate-limit-burst-threshold-rx — the burst threshold of the receive direction.</summary>
        [TikProperty("rate-limit-burst-threshold-rx")]
        public TikField<TikDataRate?> RateLimitBurstThresholdRx { get; set; }

        /// <summary>rate-limit-burst-threshold-tx — the burst threshold of the transmit direction.</summary>
        [TikProperty("rate-limit-burst-threshold-tx")]
        public TikField<TikDataRate?> RateLimitBurstThresholdTx { get; set; }

        /// <summary>rate-limit-burst-time-rx — the burst time of the receive direction.</summary>
        [TikProperty("rate-limit-burst-time-rx")]
        public TikField<TikDuration?> RateLimitBurstTimeRx { get; set; }

        /// <summary>rate-limit-burst-time-tx — the burst time of the transmit direction.</summary>
        [TikProperty("rate-limit-burst-time-tx")]
        public TikField<TikDuration?> RateLimitBurstTimeTx { get; set; }

        /// <summary>rate-limit-burst-tx — the burst rate of the user's transmit (download) direction.</summary>
        [TikProperty("rate-limit-burst-tx")]
        public TikField<TikDataRate?> RateLimitBurstTx { get; set; }

        /// <summary>rate-limit-min-rx — the guaranteed (limit-at) rate of the receive direction.</summary>
        [TikProperty("rate-limit-min-rx")]
        public TikField<TikDataRate?> RateLimitMinRx { get; set; }

        /// <summary>rate-limit-min-tx — the guaranteed (limit-at) rate of the transmit direction.</summary>
        [TikProperty("rate-limit-min-tx")]
        public TikField<TikDataRate?> RateLimitMinTx { get; set; }

        /// <summary>rate-limit-priority — the queue priority (1–8) of the user's traffic.</summary>
        [TikProperty("rate-limit-priority", WinboxLabel = "Rate Limit Priority")]
        public TikField<int?> RateLimitPriority { get; set; }

        /// <summary>rate-limit-rx — the rate limit of the user's receive (upload) direction; <c>0</c> = unlimited.</summary>
        [TikProperty("rate-limit-rx")]
        public TikField<TikDataRate?> RateLimitRx { get; set; }

        /// <summary>rate-limit-tx — the rate limit of the user's transmit (download) direction; <c>0</c> = unlimited.</summary>
        [TikProperty("rate-limit-tx")]
        public TikField<TikDataRate?> RateLimitTx { get; set; }

        /// <summary>reset-counters-interval — how often the usage counters restart: <c>disabled</c>, <c>hourly</c>, <c>daily</c>, <c>weekly</c>, <c>monthly</c> or a time interval.</summary>
        [TikProperty("reset-counters-interval", WinboxLabel = "Reset Counters Interval")]
        public TikField<string?> ResetCountersInterval { get; set; }

        /// <summary>reset-counters-start-time — when the first counter period starts (<c>2026-01-01 00:00:00</c>).</summary>
        [TikProperty("reset-counters-start-time", WinboxLabel = "Reset Counters Start Time")]
        public TikField<string?> ResetCountersStartTime { get; set; }

        /// <summary>transfer-limit — the total (upload + download) quota in bytes; <c>0</c> = unlimited.</summary>
        [TikProperty("transfer-limit", WinboxLabel = "Transfer Limit")]
        public TikField<long?> TransferLimit { get; set; }

        /// <summary>upload-limit — the upload quota in bytes; <c>0</c> = unlimited.</summary>
        [TikProperty("upload-limit", WinboxLabel = "Upload Limit")]
        public TikField<long?> UploadLimit { get; set; }

        /// <summary>uptime-limit — the connected-time quota; <c>0s</c> = unlimited.</summary>
        [TikProperty("uptime-limit")]
        public TikField<TikDuration?> UptimeLimit { get; set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
