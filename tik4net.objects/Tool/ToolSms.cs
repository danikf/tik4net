namespace tik4net.Objects.Tool
{
    /// <summary>
    /// /tool/sms — the SMS settings of an LTE/3G modem (singleton): which port and channel receive SMS, the secret and the
    /// allowed numbers for SMS commands. Sending is the <c>send</c> verb.
    /// https://help.mikrotik.com/docs/display/ROS/SMS
    /// </summary>
    [TikEntity("/tool/sms", IsSingleton = true)]
    public class ToolSms
    {
        /// <summary>allowed-number — the phone numbers SMS commands are accepted from; empty for any.</summary>
        [TikProperty("allowed-number")]
        public TikField<string?> AllowedNumber { get; set; }

        /// <summary>auto-erase — whether received SMS are erased from the modem once read (RouterOS 6).</summary>
        [TikProperty("auto-erase", WinboxLabel = "Auto Erase", MaxRouterOs = "6")]
        public TikField<bool?> AutoErase { get; set; }

        /// <summary>channel — the modem channel SMS is received on.</summary>
        [TikProperty("channel", WinboxLabel = "Channel")]
        public TikField<long?> Channel { get; set; }

        /// <summary>polling — whether the modem is polled for new SMS instead of notifying.</summary>
        [TikProperty("polling", MinRouterOs = "7")]
        public TikField<bool?> Polling { get; set; }

        /// <summary>port — the modem port (an LTE interface or a serial port), or <c>none</c>.</summary>
        [TikProperty("port", WinboxLabel = "Port")]
        public TikField<string?> Port { get; set; }

        /// <summary>receive-enabled — whether received SMS are read into the inbox (and SMS commands run).</summary>
        [TikProperty("receive-enabled", WinboxLabel = "Receive Enabled")]
        public TikField<bool?> ReceiveEnabled { get; set; }

        /// <summary>remove-sent-sms-after-send — whether a sent SMS is removed from the modem's storage.</summary>
        [TikProperty("remove-sent-sms-after-send", MinRouterOs = "7")]
        public TikField<bool?> RemoveSentSmsAfterSend { get; set; }

        /// <summary>secret — the secret an SMS command must start with.</summary>
        [TikProperty("secret", IsSensitive = true, WinboxLabel = "Secret")]
        public TikField<string?> Secret { get; set; }

        /// <summary>sim-pin — the SIM PIN.</summary>
        [TikProperty("sim-pin", IsSensitive = true, WinboxLabel = "SIM PIN")]
        public TikField<string?> SimPin { get; set; }

        /// <summary>The values of <see cref="SmsStorage"/>.</summary>
        public enum SmsStorageType
        {
            /// <summary>modem</summary>
            [TikEnum("modem")] Modem,
            /// <summary>sim</summary>
            [TikEnum("sim")] Sim,
        }

        /// <summary>sms-storage — where received SMS are stored: on the SIM or in the modem.</summary>
        /// <seealso cref="SmsStorageType"/>
        [TikProperty("sms-storage", MinRouterOs = "7")]
        public TikField<SmsStorageType?> SmsStorage { get; set; }

        /// <summary>last-ussd — the reply to the last USSD request.</summary>
        [TikProperty("last-ussd", IsReadOnly = true)]
        public TikField<string?> LastUssd { get; private set; }

        /// <summary>status — the SMS service's state.</summary>
        [TikProperty("status", IsReadOnly = true)]
        public TikField<string?> Status { get; private set; }
    }
}
