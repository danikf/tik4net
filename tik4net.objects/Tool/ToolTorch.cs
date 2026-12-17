using System;
using System.Collections.Generic;
using System.Globalization;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// /tool/torch (R/O). Should be loaded via async API.
    /// </summary>
    [TikEntity("/tool/torch", LoadCommand = "", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None, IncludeProplist = false)]
    public class ToolTorch
    {
        /// <summary>
        /// src-address
        /// </summary>
        [TikProperty("src-address", IsReadOnly = true)]
        public TikField<string?> SrcAddress { get; private set; }

        /// <summary>
        /// dst-address
        /// </summary>
        [TikProperty("dst-address", IsReadOnly = true)]
        public TikField<string?> DstAddress { get; private set; }

        /// <summary>
        /// ip-protocol
        /// </summary>
        [TikProperty("ip-protocol", IsReadOnly = true)]
        public TikField<string?> IpProtocol { get; private set; }

        /// <summary>
        /// src-port: the port number; absent on a flow without ports (icmp). The binary API adds the service name of a port it knows,
        /// <c>5678 (discovery)</c>; the CLI and WinBox native transports report the number alone.
        /// </summary>
        [TikProperty("src-port", IsReadOnly = true)]
        public TikField<string?> SrcPort { get; private set; }

        /// <summary>
        /// dst-port: the port number; absent on a flow without ports (icmp). The binary API adds the service name of a port it knows,
        /// <c>5678 (discovery)</c>; the CLI and WinBox native transports report the number alone.
        /// </summary>
        [TikProperty("dst-port", IsReadOnly = true)]
        public TikField<string?> DstPort { get; private set; }

        /// <summary>
        /// tx: Transmit rate of this flow in the row's <see cref="SectionNr"/>, in bits per second.
        /// </summary>
        [TikProperty("tx", IsReadOnly = true)]
        public TikField<long?> Tx { get; private set; }

        /// <summary>
        /// rx: Receive rate of this flow in the row's <see cref="SectionNr"/>, in bits per second.
        /// </summary>
        [TikProperty("rx", IsReadOnly = true)]
        public TikField<long?> Rx { get; private set; }

        /// <summary>
        /// tx-packets: Transmit rate of this flow in the row's <see cref="SectionNr"/>, in packets per second.
        /// </summary>
        [TikProperty("tx-packets", IsReadOnly = true)]
        public TikField<long?> TxPackets { get; private set; }

        /// <summary>
        /// rx-packets: Receive rate of this flow in the row's <see cref="SectionNr"/>, in packets per second.
        /// </summary>
        [TikProperty("rx-packets", IsReadOnly = true)]
        public TikField<long?> RxPackets { get; private set; }

        /// <summary>
        /// .section – time-slice index assigned by RouterOS torch (one section ≈ one second).
        /// Present in every row including the aggregate total row (the one without src-address).
        /// </summary>
        [TikProperty(".section", IsReadOnly = true)]
        public TikField<long?> SectionNr { get; private set; }

        private static string FormatAddress(string? ip, string? port)
        {
            return (ip + ":" + port).PadRight(21); // string concatenation is null-safe (treats null as "")
        }

        /// <summary>
        /// ToString override to make life more easy.
        /// </summary>
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1} -> {2} ({3}/{4})",
                (IpProtocol.GetValueOrDefault() ?? "").PadRight(10),
                FormatAddress(SrcAddress.GetValueOrDefault(), SrcPort.GetValueOrDefault()),
                FormatAddress(DstAddress.GetValueOrDefault(), DstPort.GetValueOrDefault()),
                Tx, Rx);
        }
    }
}
