using tik4net.Connection;

namespace tik4net
{
    /// <summary>
    /// Facts about a <see cref="TikConnectionType"/> that hold without a connection.
    /// </summary>
    public static class TikConnectionTypeExtensions
    {
        /// <summary>
        /// The port a connection of this type dials when no port is given (<see cref="TikConnectionSetup.Port"/> is
        /// <c>null</c>): 8728 for <see cref="TikConnectionType.Api"/>, 8729 for <see cref="TikConnectionType.ApiSsl"/>,
        /// 80 / 443 for REST, 22 for SSH, 23 for Telnet, 8291 for the WinBox transports over TCP. For the MAC-layer
        /// transports (<see cref="TikConnectionType.MacTelnet"/>, <see cref="TikConnectionType.WinboxCliMac"/>,
        /// <see cref="TikConnectionType.WinboxNativeMac"/>) it is the MAC layer's UDP port, 20561.
        /// </summary>
        /// <param name="type">The connection type.</param>
        /// <returns>The default port of <paramref name="type"/>.</returns>
        /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="type"/> is not a declared value.</exception>
        public static int DefaultPort(this TikConnectionType type) => TikTransportInfo.Of(type).DefaultPort;
    }
}
