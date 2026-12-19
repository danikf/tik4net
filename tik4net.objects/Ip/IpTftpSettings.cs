namespace tik4net.Objects.Ip
{
    /// <summary>
    /// /ip/tftp/settings — the TFTP server's global settings (singleton).
    /// https://help.mikrotik.com/docs/display/ROS/TFTP
    /// </summary>
    [TikEntity("/ip/tftp/settings", IsSingleton = true)]
    public class IpTftpSettings
    {
        /// <summary>max-block-size — the largest block size the server agrees to (512, 1454, 4096 or 8192 bytes).</summary>
        [TikProperty("max-block-size", WinboxLabel = "Max Block Size")]
        public TikField<int?> MaxBlockSize { get; set; }

        /// <summary>vrf — the VRF the TFTP server listens in.</summary>
        [TikProperty("vrf", MinRouterOs = "7.22")]
        public TikField<string?> Vrf { get; set; }
    }
}
