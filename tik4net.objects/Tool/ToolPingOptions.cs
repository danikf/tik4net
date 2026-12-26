using System;
using tik4net.Helpers;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// What <c>/ping</c> pings, and how. A property left <c>null</c> is not sent, and the router uses its default.
    /// <code>new ToolPingOptions("192.168.4.1") { Size = 1400, DoNotFragment = true }</code>
    /// </summary>
    /// <remarks>The number of echoes is not an option: it is the <c>count</c> of the verb that takes the options.</remarks>
    public sealed class ToolPingOptions
    {
        /// <summary>Options for a ping of <paramref name="address"/>, with the router's defaults.</summary>
        /// <param name="address">What to ping: an IPv4 or IPv6 address, a DNS name or a MAC address.</param>
        /// <exception cref="ArgumentException"><paramref name="address"/> is <see langword="null"/> or empty.</exception>
        public ToolPingOptions(string address)
        {
            Guard.ArgumentNotNullOrEmptyString(address, nameof(address));
            Address = address;
        }

        /// <summary>address: what to ping.</summary>
        public string Address { get; }

        /// <summary>interface: the interface the echoes leave by.</summary>
        /// <remarks>RouterOS 7 refuses an interface that is not running.</remarks>
        public string? Interface { get; set; }

        /// <summary>
        /// src-address: the address the echoes are sent from. It has to be one of the router's own; with any other the
        /// router sends nothing and every row comes back without a <see cref="ToolPing.Time"/>.
        /// </summary>
        public string? SrcAddress { get; set; }

        /// <summary>vrf: the VRF the address is looked up in. RouterOS 7; on RouterOS 6 use <see cref="RoutingTable"/>.</summary>
        public string? Vrf { get; set; }

        /// <summary>routing-table: the routing table the address is looked up in. RouterOS 6; RouterOS 7 refuses it and has
        /// <see cref="Vrf"/>.</summary>
        public string? RoutingTable { get; set; }

        /// <summary>size: the size of the IP packet in bytes, its headers included; 28 to 65535, 56 by default.</summary>
        public int? Size { get; set; }

        /// <summary>ttl: the time to live the echoes leave with, 1 to 255.</summary>
        public int? Ttl { get; set; }

        /// <summary>dscp: the DSCP value of the echoes, 0 to 63.</summary>
        public int? Dscp { get; set; }

        /// <summary>
        /// do-not-fragment: forbids splitting the packet on its way. With <see cref="Size"/> it finds the path's MTU.
        /// </summary>
        /// <remarks><c>false</c> is the router's default and is not sent: the API takes the word with any value as a yes.</remarks>
        public bool? DoNotFragment { get; set; }

        /// <summary>interval: the time from one echo to the next, which is also how long a reply is waited for; 10 ms to 5 s,
        /// 1 s by default.</summary>
        public TimeSpan? Interval { get; set; }

        /// <summary>arp-ping: asks with ARP instead of ICMP, for a host on the same network that does not answer a ping. Needs
        /// <see cref="Interface"/>.</summary>
        /// <remarks><see cref="ToolPing.Host"/> is then the MAC address that answered; over WinBox native it is the address
        /// pinged.
        /// An ARP reply carries no id, so ARP pings of one host that run at once on a router take each other's replies.</remarks>
        public bool? ArpPing { get; set; }

        /// <summary>The command's parameters: the address, every input that is set, and the count when there is one.</summary>
        internal ITikCommandParameter[] ToParameters(ITikConnection connection, int? count)
            => new ToolCommandInputs(connection)
                .Text("address", Address)
                .Number("count", count)
                .Text("interface", Interface)
                .Text("src-address", SrcAddress)
                .Text("vrf", Vrf)
                .Text("routing-table", RoutingTable)
                .Number("size", Size)
                .Number("ttl", Ttl)
                .Number("dscp", Dscp)
                .PresenceFlag("do-not-fragment", DoNotFragment)
                .Duration("interval", Interval)
                .Flag("arp-ping", ArpPing)
                .ToArray();
    }
}
