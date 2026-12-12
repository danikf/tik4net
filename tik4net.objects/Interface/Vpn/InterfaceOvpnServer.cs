namespace tik4net.Objects.Interface.Vpn
{
    /// <summary>
    /// /interface/ovpn-server: the OpenVPN server bindings — a static interface per user, so the tunnel of that user's session has a name
    /// that firewall rules and queues can refer to before the user connects. While the user is connected the
    /// binding is <c>running</c>; a connected user with no binding gets a dynamic interface instead.
    /// The servers themselves are <see cref="OvpnServer"/> (/interface/ovpn-server/server).
    /// </summary>
    [TikEntity("/interface/ovpn-server")]
    public class InterfaceOvpnServer
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the interface name the binding gives the user's tunnel.</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>user — the PPP user (<c>/ppp/secret</c> name) whose tunnel takes this interface. The router requires it on add.</summary>
        [TikProperty("user", WinboxLabel = "User")]
        public TikField<string?> User { get; set; }

        /// <summary>disabled — when <c>true</c>, the binding is not used.</summary>
        [TikProperty("disabled", DefaultValue = "no")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>comment — a free-text note on the binding.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>running — <c>true</c> while the user is connected through this binding.</summary>
        [TikProperty("running", IsReadOnly = true)]
        public TikField<bool?> Running { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Name.Value;
    }
}
