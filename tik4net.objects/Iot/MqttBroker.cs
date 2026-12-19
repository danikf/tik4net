namespace tik4net.Objects.Iot
{
    /// <summary>
    /// /iot/mqtt/brokers — the MQTT brokers the router publishes to and subscribes at: address, port, credentials, TLS and
    /// the client id. Needs the <c>iot</c> package.
    /// https://help.mikrotik.com/docs/display/ROS/MQTT
    /// </summary>
    /// <remarks>
    /// Removing a broker that was added since the router last booted never completes: the router logs
    /// <c>removing broker</c>, its <c>mqtt</c> process pins one CPU core, and <c>/iot/mqtt</c> answers nothing on any
    /// transport until the router reboots. A broker that existed before the boot is removed normally. Measured on
    /// RouterOS 7.21.5 and 7.25.3, over the API and the CLI alike.
    /// </remarks>
    [TikEntity("/iot/mqtt/brokers", MinRouterOs = "7")]
    public class MqttBroker
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the broker's name, which the publish and subscribe verbs refer to.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>address — the broker's address or host name.</summary>
        [TikProperty("address", WinboxLabel = "Address")]
        public TikField<string?> Address { get; set; }

        /// <summary>auto-connect — whether the router connects at startup and reconnects.</summary>
        [TikProperty("auto-connect", WinboxLabel = "Auto connect")]
        public TikField<bool?> AutoConnect { get; set; }

        /// <summary>certificate — the client certificate for TLS, or <c>none</c>.</summary>
        [TikProperty("certificate", WinboxLabel = "Certificate")]
        public TikField<string?> Certificate { get; set; }

        /// <summary>client-id — the MQTT client id.</summary>
        [TikProperty("client-id", WinboxLabel = "Client Id")]
        public TikField<string?> ClientId { get; set; }

        /// <summary>keep-alive — the MQTT keep-alive interval in seconds.</summary>
        [TikProperty("keep-alive", WinboxLabel = "Keep alive")]
        public TikField<int?> KeepAlive { get; set; }

        /// <summary>parallel-scripts-limit — how many subscription scripts may run at once, or <c>off</c>.</summary>
        [TikProperty("parallel-scripts-limit")]
        public TikField<string?> ParallelScriptsLimit { get; set; }

        /// <summary>password — the broker password.</summary>
        [TikProperty("password", WinboxLabel = "Password")]
        public TikField<string?> Password { get; set; }

        /// <summary>port — the broker's port (1883, or 8883 with TLS).</summary>
        [TikProperty("port", WinboxLabel = "Port")]
        public TikField<int?> Port { get; set; }

        /// <summary>ssl — whether the connection uses TLS.</summary>
        [TikProperty("ssl", WinboxLabel = "SSL")]
        public TikField<bool?> Ssl { get; set; }

        /// <summary>username — the broker user name.</summary>
        [TikProperty("username", WinboxLabel = "Username")]
        public TikField<string?> Username { get; set; }

        /// <summary>will-message — the Last Will message.</summary>
        [TikProperty("will-message", WinboxLabel = "Will message")]
        public TikField<string?> WillMessage { get; set; }

        /// <summary>will-qos — the Last Will QoS level (0–2).</summary>
        [TikProperty("will-qos")]
        public TikField<int?> WillQos { get; set; }

        /// <summary>will-retain — whether the Last Will message is retained.</summary>
        [TikProperty("will-retain")]
        public TikField<bool?> WillRetain { get; set; }

        /// <summary>will-topic — the Last Will topic.</summary>
        [TikProperty("will-topic", WinboxLabel = "Will topic")]
        public TikField<string?> WillTopic { get; set; }

        /// <summary>connected — <c>true</c> while the router is connected to the broker.</summary>
        [TikProperty("connected", IsReadOnly = true, WinboxLabel = "connected")]
        public TikField<bool?> Connected { get; private set; }

        /// <summary>message — the last error from the broker connection.</summary>
        [TikProperty("message", IsReadOnly = true)]
        public TikField<string?> Message { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
