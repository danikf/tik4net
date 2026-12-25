using System;
using System.Collections.Generic;
using System.Globalization;
using tik4net.Helpers;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// What <c>/tool/torch</c> watches: the interface, and optionally which traffic. A property left <c>null</c> is not sent.
    /// <code>new ToolTorchOptions("ether1") { Port = 443, IpProtocol = "tcp" }</code>
    /// </summary>
    /// <remarks>
    /// <para>
    /// These are the command's inputs, not a query over <see cref="ToolTorch"/>'s fields: <see cref="Port"/> matches either
    /// end of a flow, and torch takes one value for each input, never a list or a range.
    /// </para>
    /// <para>
    /// On RouterOS 6 an input also decides how the rows are split: a flow shows its ports only when <see cref="Port"/> is
    /// sent, its source address only when <see cref="SrcAddress"/> is, and with the interface alone torch reports nothing
    /// but totals. <see cref="PerFlow"/> asks for every flow there. RouterOS 7 splits by flow whatever is sent.
    /// </para>
    /// </remarks>
    public sealed class ToolTorchOptions
    {
        private const string AnyWord = "any";

        /// <summary>Options for a torch on <paramref name="interfaceName"/>, with no filter.</summary>
        /// <param name="interfaceName">The interface to watch. Torch takes exactly one.</param>
        /// <exception cref="ArgumentException"><paramref name="interfaceName"/> is <see langword="null"/> or empty.</exception>
        public ToolTorchOptions(string interfaceName)
        {
            Guard.ArgumentNotNullOrEmptyString(interfaceName, nameof(interfaceName));
            InterfaceName = interfaceName;
        }

        /// <summary>
        /// Options that match all traffic and split it by flow on every RouterOS version: any protocol, any port, any IPv4 and
        /// IPv6 address. Set a property on the result to narrow it.
        /// </summary>
        /// <param name="interfaceName">The interface to watch.</param>
        /// <exception cref="ArgumentException"><paramref name="interfaceName"/> is <see langword="null"/> or empty.</exception>
        public static ToolTorchOptions PerFlow(string interfaceName)
            => PerFlowInternal(interfaceName);

        private static ToolTorchOptions PerFlowInternal(string interfaceName)
            => new ToolTorchOptions(interfaceName)
            {
                SrcAddress = "0.0.0.0/0",
                DstAddress = "0.0.0.0/0",
                SrcAddress6 = "::/0",
                DstAddress6 = "::/0",
                IpProtocol = AnyWord,
                Port = TikValue<int>.FromWire(AnyWord),
            };

        /// <summary>
        /// The router's word <c>any</c>, for <see cref="Port"/>, <see cref="VlanId"/>, <see cref="Dscp"/> and <see cref="Cpu"/>:
        /// every value matches.
        /// </summary>
        public static TikValue<int> Any => TikValue<int>.FromWire(AnyWord);

        /// <summary>interface: the interface to watch.</summary>
        public string InterfaceName { get; }

        /// <summary>src-address: the source IPv4 address or prefix (<c>192.168.4.0/24</c>).</summary>
        public string? SrcAddress { get; set; }

        /// <summary>dst-address: the destination IPv4 address or prefix.</summary>
        public string? DstAddress { get; set; }

        /// <summary>src-address6: the source IPv6 prefix (<c>fe80::/10</c>).</summary>
        public string? SrcAddress6 { get; set; }

        /// <summary>dst-address6: the destination IPv6 prefix.</summary>
        public string? DstAddress6 { get; set; }

        /// <summary>
        /// port: the source or destination port: a number, <see cref="Any"/>, or a service name the router knows
        /// (<c>TikValue&lt;int&gt;.FromWire("winbox")</c>).
        /// </summary>
        /// <remarks>A flow without ports (icmp, igmp) can still be reported; set <see cref="IpProtocol"/> to leave it out.</remarks>
        public TikValue<int>? Port { get; set; }

        /// <summary>ip-protocol: the protocol by name (<c>tcp</c>, <c>icmpv6</c>) or number, or <c>any</c>.</summary>
        public string? IpProtocol { get; set; }

        /// <summary>
        /// mac-protocol: the Ethernet protocol by name (<c>ip</c>, <c>ipv6</c>, <c>arp</c>), or <c>any</c>.
        /// </summary>
        /// <remarks>RouterOS 7 refuses <c>ip</c> on its own (<c>ipv6 classifier and ipv4 mac protocol</c>). WinBox native knows
        /// the names of WinBox's torch window only.</remarks>
        public string? MacProtocol { get; set; }

        /// <summary>vlan-id: the VLAN id, or <see cref="Any"/>.</summary>
        public TikValue<int>? VlanId { get; set; }

        /// <summary>dscp: the DSCP value, 0 to 63, or <see cref="Any"/>.</summary>
        public TikValue<int>? Dscp { get; set; }

        /// <summary>cpu: the router's CPU core that handled the traffic, or <see cref="Any"/>.</summary>
        /// <remarks>Refused over WinBox native: WinBox's torch window has no such input.</remarks>
        public TikValue<int>? Cpu { get; set; }

        /// <summary>The command's parameters: the interface and every input that is set.</summary>
        internal ITikCommandParameter[] ToParameters(ITikConnection connection)
        {
            var result = new List<ITikCommandParameter>();
            void Add(string name, string? value)
            {
                if (value != null)
                    result.Add(connection.CreateParameter(name, value, TikCommandParameterFormat.NameValue));
            }

            Add("interface", InterfaceName);
            Add("src-address", SrcAddress);
            Add("dst-address", DstAddress);
            Add("src-address6", SrcAddress6);
            Add("dst-address6", DstAddress6);
            Add("port", Wire(Port));
            Add("ip-protocol", IpProtocol);
            Add("mac-protocol", MacProtocol);
            Add("vlan-id", Wire(VlanId));
            Add("dscp", Wire(Dscp));
            Add("cpu", Wire(Cpu));
            return result.ToArray();
        }

        private static string? Wire(TikValue<int>? value)
            => value is TikValue<int> set ? set.RawValue ?? set.Value.ToString(CultureInfo.InvariantCulture) : null;
    }
}
