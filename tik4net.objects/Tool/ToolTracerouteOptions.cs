using System;
using tik4net.Helpers;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// What <c>/tool/traceroute</c> traces, and how. A property left <c>null</c> is not sent, and the router uses its default.
    /// <code>new ToolTracerouteOptions("192.168.4.1") { MaxHops = 10, Timeout = TimeSpan.FromMilliseconds(500) }</code>
    /// </summary>
    /// <remarks>The number of rounds is not an option: it is the <c>count</c> of the verb that takes the options.</remarks>
    public sealed class ToolTracerouteOptions
    {
        /// <summary>What a trace sends, for <see cref="Protocol"/>.</summary>
        public enum ProbeProtocol
        {
            /// <summary>icmp: ICMP echoes, the router's default.</summary>
            Icmp,
            /// <summary>udp: UDP packets to <see cref="ToolTracerouteOptions.Port"/>.</summary>
            Udp,
        }

        /// <summary>Options for a trace to <paramref name="address"/>, with the router's defaults.</summary>
        /// <param name="address">Where to trace: an IPv4 or IPv6 address, or a DNS name.</param>
        /// <exception cref="ArgumentException"><paramref name="address"/> is <see langword="null"/> or empty.</exception>
        public ToolTracerouteOptions(string address)
        {
            Guard.ArgumentNotNullOrEmptyString(address, nameof(address));
            Address = address;
        }

        /// <summary>address: where to trace.</summary>
        public string Address { get; }

        /// <summary>interface: the interface the packets leave by.</summary>
        public string? Interface { get; set; }

        /// <summary>src-address: the address the packets are sent from, one of the router's own.</summary>
        public string? SrcAddress { get; set; }

        /// <summary>vrf: the VRF the address is looked up in. RouterOS 7; on RouterOS 6 use <see cref="RoutingTable"/>.</summary>
        public string? Vrf { get; set; }

        /// <summary>routing-table: the routing table the address is looked up in. RouterOS 6; RouterOS 7 refuses it and has
        /// <see cref="Vrf"/>.</summary>
        public string? RoutingTable { get; set; }

        /// <summary>protocol: what the trace sends.</summary>
        public ProbeProtocol? Protocol { get; set; }

        /// <summary>port: the port a <see cref="ProbeProtocol.Udp"/> trace sends to, 33434 by default.</summary>
        public int? Port { get; set; }

        /// <summary>size: the size of the packet in bytes, 28 to 1500; 56 by default.</summary>
        public int? Size { get; set; }

        /// <summary>dscp: the DSCP value of the packets, 0 to 63.</summary>
        public int? Dscp { get; set; }

        /// <summary>do-not-fragment: forbids splitting the packet on its way.</summary>
        /// <remarks>RouterOS 7 only, and refused over WinBox native: WinBox's traceroute window has no such input.
        /// <c>false</c> is the router's default and is not sent.</remarks>
        public bool? DoNotFragment { get; set; }

        /// <summary>
        /// max-hops: how far to look. A trace that has not reached the address by then ends, with
        /// <see cref="ToolTraceroute.Error"/> on RouterOS 7.
        /// </summary>
        public int? MaxHops { get; set; }

        /// <summary>timeout: how long to wait for one hop's answer; 20 ms to 3 s, 1 s by default.</summary>
        /// <remarks>Every silent hop costs this long, so an unreachable address with the default <see cref="MaxHops"/> can
        /// outlast the connection's receive timeout over REST and the CLI transports. Set both for such an address.</remarks>
        public TimeSpan? Timeout { get; set; }

        /// <summary>use-dns: shows a hop by its DNS name, where it has one, in <see cref="ToolTraceroute.Address"/>.</summary>
        public bool? UseDns { get; set; }

        /// <summary>The command's parameters: the address, every input that is set, and the count when there is one.</summary>
        internal ITikCommandParameter[] ToParameters(ITikConnection connection, int? count)
            => new ToolCommandInputs(connection)
                .Text("address", Address)
                .Number("count", count)
                .Text("interface", Interface)
                .Text("src-address", SrcAddress)
                .Text("vrf", Vrf)
                .Text("routing-table", RoutingTable)
                .Text("protocol", Protocol == null ? null : Protocol == ProbeProtocol.Udp ? "udp" : "icmp")
                .Number("port", Port)
                .Number("size", Size)
                .Number("dscp", Dscp)
                .PresenceFlag("do-not-fragment", DoNotFragment)
                .Number("max-hops", MaxHops)
                .Duration("timeout", Timeout)
                .Flag("use-dns", UseDns)
                .ToArray();
    }
}
