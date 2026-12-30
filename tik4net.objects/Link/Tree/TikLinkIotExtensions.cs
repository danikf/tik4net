using tik4net.Objects.Iot;

// The /iot branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

namespace tik4net.Link
{
    /// <summary>The <c>/iot</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIotMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIotMenu(ITikConnection connection)
            : base(connection, "/iot")
        {
        }
    }

    /// <summary>The <c>/iot/mqtt</c> menu of the TikLink tree.</summary>
    public sealed class TikLinkIotMqttMenu : TikLinkMenu
    {
        /// <summary>The menu over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the menu's children send their commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkIotMqttMenu(ITikConnection connection)
            : base(connection, "/iot/mqtt")
        {
        }
    }

    /// <summary>The <c>/iot</c> branch of the TikLink tree.</summary>
    public static class TikLinkIotExtensions
    {

        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/iot</c> menu.</summary>
            public TikLinkIotMenu Iot => new(link.InnerConnection);

        }

        /// <summary>The children of <c>/iot</c>.</summary>
        /// <param name="iot">The parent node.</param>
        extension(TikLinkIotMenu iot)
        {
            /// <summary>The <c>/iot/mqtt</c> menu.</summary>
            public TikLinkIotMqttMenu Mqtt => new(iot.InnerConnection);

        }

        /// <summary>The children of <c>/iot/mqtt</c>.</summary>
        /// <param name="mqtt">The parent node.</param>
        extension(TikLinkIotMqttMenu mqtt)
        {
            /// <summary>The <c>/iot/mqtt/brokers</c> menu, rows of <see cref="MqttBroker"/>.</summary>
            public TikLinkList<MqttBroker> Brokers => new(mqtt.InnerConnection);

        }
    }
}
