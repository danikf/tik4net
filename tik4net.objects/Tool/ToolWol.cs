using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// This tool is introduced in RouterOS since v3.23 and can send the Wake on LAN MagicPacket to any MAC address of your choosing. If the target device supports WOL, it should wake from sleep. Secure WOL is not supported.
    /// 
    /// </summary>
    public static class ToolWol
    {
        /// <summary>
        /// The WOL tool will send a UDP MagicPacket to the Broadcast address with the MAC address embedded in it.
        /// By default, the magic packet will be sent as an IP broadcast out the default gateway interface, but if you want, you can tell the command to use a specific <paramref name="iface"/>.
        /// </summary>
        /// <param name="connection">Open connection to use.</param>
        /// <param name="macAddress">MAC of the waked up device</param>
        /// <param name="iface">Optional: interface name to use</param>
        /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is null; nothing is sent.</exception>
        public static void ExecuteWol(this ITikConnection connection, MacAddress macAddress, string? iface=null)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(macAddress, nameof(macAddress));
            ExecuteWolInternal(connection, macAddress, iface);
        }

        private static void ExecuteWolInternal(ITikConnection connection, MacAddress macAddress, string? iface)
        {
            var command = BuildWolCommand(connection, macAddress, iface);

            // "At most one row", because the transports genuinely disagree here (all verified live):
            //   binary API  → "!re" with no words, then "!done"  ⇒ one empty row
            //   CLI family  → the command prints nothing         ⇒ no rows
            // ExecuteSingleRow() therefore fails on the CLI transports and ExecuteNonQuery() fails on the API
            // ("Single response sentence expected" — it sees !re AND !done). OrDefault accepts both.
            command.ExecuteSingleRowOrDefault();
        }

        /// <summary>
        /// The WOL tool will send a UDP MagicPacket to the Broadcast address with the MAC address embedded in it.
        /// By default, the magic packet will be sent as an IP broadcast out the default gateway interface, but if you want, you can tell the command to use a specific <paramref name="iface"/>.
        /// </summary>
        /// <param name="connection">Open connection to use.</param>
        /// <param name="macAddress">MAC of the waked up device in format FF:FF:FF:FF:FF:FF</param>
        /// <param name="iface">Optional: interface name to use</param>
        /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is null; nothing is sent.</exception>
        /// <exception cref="ArgumentException"><paramref name="macAddress"/> is empty or not a MAC address; nothing is sent.</exception>
        public static void ExecuteWol(this ITikConnection connection, string macAddress, string? iface = null)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(macAddress, nameof(macAddress));
            var mac = new MacAddress(macAddress);

            ExecuteWolInternal(connection, mac, iface);
        }

        /// <summary>
        /// Sends the Wake-on-LAN magic packet to <paramref name="macAddress"/>, as <see cref="ExecuteWol(ITikConnection, MacAddress, string?)"/>
        /// does, awaited.
        /// </summary>
        /// <param name="connection">Open connection to use.</param>
        /// <param name="macAddress">MAC of the waked up device</param>
        /// <param name="iface">Optional: interface name to use</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is null; nothing is sent.</exception>
        public static Task ExecuteWolAsync(this ITikConnection connection, MacAddress macAddress, string? iface = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(macAddress, nameof(macAddress));
            return ExecuteWolInternalAsync(connection, macAddress, iface, cancellationToken);
        }

        /// <summary>
        /// Sends the Wake-on-LAN magic packet to <paramref name="macAddress"/>, as <see cref="ExecuteWol(ITikConnection, string, string?)"/>
        /// does, awaited.
        /// </summary>
        /// <param name="connection">Open connection to use.</param>
        /// <param name="macAddress">MAC of the waked up device in format FF:FF:FF:FF:FF:FF</param>
        /// <param name="iface">Optional: interface name to use</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <exception cref="ArgumentNullException"><paramref name="macAddress"/> is null; nothing is sent.</exception>
        /// <exception cref="ArgumentException"><paramref name="macAddress"/> is empty or not a MAC address; nothing is sent.</exception>
        public static Task ExecuteWolAsync(this ITikConnection connection, string macAddress, string? iface = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(macAddress, nameof(macAddress));
            var mac = new MacAddress(macAddress);
            return ExecuteWolInternalAsync(connection, mac, iface, cancellationToken);
        }

        private static ITikCommand BuildWolCommand(ITikConnection connection, MacAddress macAddress, string? iface)
        {
            var command = connection.CreateCommandAndParameters("/tool/wol", TikCommandParameterFormat.NameValue, "mac", macAddress.Address);
            if (!string.IsNullOrEmpty(iface))
                command.AddParameterAndValues("interface", iface!); // IsNullOrEmpty isn't NotNullWhen-annotated on netstandard2.0
            return command;
        }

        // At most one row, as ExecuteWolInternal explains.
        private static Task ExecuteWolInternalAsync(ITikConnection connection, MacAddress macAddress, string? iface,
            CancellationToken cancellationToken)
            => BuildWolCommand(connection, macAddress, iface).ExecuteSingleRowOrDefaultAsync(cancellationToken);
    }
}
