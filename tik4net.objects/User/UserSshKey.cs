namespace tik4net.Objects.User
{
    /// <summary>
    /// /user/ssh-keys — the public SSH keys a router user can log in with instead of a password.
    /// Keys are added with the <c>import</c> verb from a file; the list itself only shows and removes them.
    /// https://help.mikrotik.com/docs/display/ROS/User
    /// </summary>
    [TikEntity("/user/ssh-keys", SupportedOperations = TikEntityOperations.Add | TikEntityOperations.Remove)]
    public class UserSshKey
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>info — the comment part of the key (often the owner's <c>user@host</c>).</summary>
        [TikProperty("info", WinboxLabel = "Info", MinRouterOs = "7")]
        public TikField<string?> Info { get; set; }

        /// <summary>key — the public key, as in an OpenSSH <c>authorized_keys</c> line (RouterOS 7.22 and later: a key can be added directly).</summary>
        [TikProperty("key", WinboxLabel = "Key", MinRouterOs = "7")]
        public TikField<string?> Key { get; set; }

        /// <summary>user — the router user the key logs in as.</summary>
        [TikProperty("user", WinboxLabel = "User")]
        public TikField<string?> User { get; set; }

        /// <summary>bits — the key length in bits.</summary>
        [TikProperty("bits", IsReadOnly = true, WinboxLabel = "Bits")]
        public TikField<int?> Bits { get; private set; }

        /// <summary>fingerprint — the key's fingerprint.</summary>
        [TikProperty("fingerprint", IsReadOnly = true, WinboxLabel = "Fingerprint", MinRouterOs = "7")]
        public TikField<string?> Fingerprint { get; private set; }

        /// <summary>key-owner — the comment part of the key (RouterOS 6; RouterOS 7: <c>info</c>).</summary>
        [TikProperty("key-owner", IsReadOnly = true, WinboxLabel = "Key Owner", MaxRouterOs = "6")]
        public TikField<string?> KeyOwner { get; private set; }

        /// <summary>key-type — the key type (<c>rsa</c>, <c>ed25519</c>, …).</summary>
        [TikProperty("key-type", IsReadOnly = true, WinboxLabel = "Key Type", MinRouterOs = "7")]
        public TikField<string?> KeyType { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => User.Value + " " + Fingerprint.Value;
    }
}
