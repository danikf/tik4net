using tik4net.Objects.Ip.DhcpServer;

namespace tik4net.Objects.Ipv6.DhcpServer
{
    /// <summary>
    /// /ipv6/dhcp-server/option — DHCPv6 options the server can send: a code and a value, referenced by name from a server.
    /// https://help.mikrotik.com/docs/display/ROS/DHCP
    /// </summary>
    [TikEntity("/ipv6/dhcp-server/option")]
    public class Ipv6DhcpServerOption
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name: Descriptive name of the option
        /// </summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>
        /// code: dhcp option code. All codes are available at http://www.iana.org/assignments/bootp-dhcp-parameters
        /// </summary>
        [TikProperty("code", WinboxLabel = "Code")]
        public TikField<string?> Code { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment", MinRouterOs = "7")]
        public TikField<string?> Comment { get; set; }

        /// <summary>
        /// value
        /// Parameter's value.
        /// Starting from v6.8 available data types for options are:
        ///  0xXXXX - hex string (works also in v5)
        ///  'XXXXX' - string (works also in v5 but without ' ' around the text)
        ///  $(XXXXX) - variable (currently there are no variables for server)
        ///  '10.10.10.10' - IP address
        ///  s'10.10.10.10' - IP address converted to string
        ///  '10' - decimal number
        ///  s'10' - decimal number converted to string
        /// Now it is also possible to combine data types into one, for example:
        /// "0x01'vards'$(HOSTNAME)"
        /// For example if HOSTNAME is 'kvm', then raw value will be 0x0176617264736b766d
        /// </summary>
        [TikProperty("value", WinboxLabel = "Value")]
        public TikField<string?> Value { get; set; }

        /// <summary>
        /// raw-value: Read only field which shows raw dhcp option value (the format actually sent out)
        /// </summary>
        [TikProperty("raw-value", IsReadOnly = true, WinboxLabel = "Raw Value")]
        public TikField<string?> RawValue { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
