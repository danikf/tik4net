namespace tik4net.Objects.Ip
{
    /// <summary>
    /// /ip/tftp — the TFTP server's rules: which requested file names, from which addresses, are served from which file on
    /// the router, and whether writes are allowed. Rules are matched in order.
    /// https://help.mikrotik.com/docs/display/ROS/TFTP
    /// </summary>
    [TikEntity("/ip/tftp", IsOrdered = true)]
    public class IpTftp
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>allow — whether matching requests are served; <c>false</c> refuses them.</summary>
        [TikProperty("allow", DefaultValue = "yes", WinboxLabel = "Allow")]
        public TikField<bool?> Allow { get; set; }

        /// <summary>allow-overwrite — whether a write may overwrite an existing file.</summary>
        [TikProperty("allow-overwrite")]
        public TikField<bool?> AllowOverwrite { get; set; }

        /// <summary>allow-rollover — whether the block number may wrap around, for files larger than 65535 blocks.</summary>
        [TikProperty("allow-rollover")]
        public TikField<bool?> AllowRollover { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>ip-addresses — the client addresses (prefixes or ranges) the rule applies to; empty for all.</summary>
        [TikProperty("ip-addresses", WinboxLabel = "IP Addresses")]
        public TikField<TikValueList<string>?> IpAddresses { get; set; }

        /// <summary>read-only — whether only reads are allowed.</summary>
        [TikProperty("read-only", DefaultValue = "yes", WinboxLabel = "Read Only")]
        public TikField<bool?> ReadOnly { get; set; }

        /// <summary>reading-window-size — the read window: <c>none</c>, <c>pipelining</c> or a number of blocks (RFC 7440).</summary>
        [TikProperty("reading-window-size")]
        public TikField<string?> ReadingWindowSize { get; set; }

        /// <summary>real-filename — the file on the router served for the request; may use <c>\0</c> for the requested name.</summary>
        [TikProperty("real-filename", WinboxLabel = "Real Filename")]
        public TikField<string?> RealFilename { get; set; }

        /// <summary>req-filename — the requested file name to match, a regular expression.</summary>
        [TikProperty("req-filename", WinboxLabel = "Req. Filename")]
        public TikField<string?> ReqFilename { get; set; }

        /// <summary>hits — how many requests matched the rule.</summary>
        [TikProperty("hits", IsReadOnly = true, WinboxLabel = "Hits")]
        public TikField<long?> Hits { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => ReqFilename.Value;
    }
}
