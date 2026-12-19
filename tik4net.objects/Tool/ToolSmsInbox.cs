namespace tik4net.Objects.Tool
{
    /// <summary>
    /// /tool/sms/inbox — the SMS messages received by the modem (read-only; a message can be removed).
    /// https://help.mikrotik.com/docs/display/ROS/SMS
    /// </summary>
    [TikEntity("/tool/sms/inbox", SupportedOperations = TikEntityOperations.Remove)]
    public class ToolSmsInbox
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>message — the message text.</summary>
        [TikProperty("message", IsReadOnly = true, WinboxLabel = "Message")]
        public TikField<string?> Message { get; private set; }

        /// <summary>pdu — the raw PDU, for a message the router cannot decode.</summary>
        [TikProperty("pdu", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> Pdu { get; private set; }

        /// <summary>phone — the sender's number.</summary>
        [TikProperty("phone", IsReadOnly = true, WinboxLabel = "Phone")]
        public TikField<string?> Phone { get; private set; }

        /// <summary>source — the modem port the message came from (RouterOS 7).</summary>
        [TikProperty("source", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> Source { get; private set; }

        /// <summary>timestamp — when the message was sent, as the router prints it.</summary>
        [TikProperty("timestamp", IsReadOnly = true, WinboxLabel = "Timestamp")]
        public TikField<string?> Timestamp { get; private set; }

        /// <summary>type — the message type (<c>class-0</c>, <c>class-1</c>, …).</summary>
        [TikProperty("type", IsReadOnly = true, WinboxLabel = "Type")]
        public TikField<string?> Type { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Phone.Value + ": " + Message.Value;
    }
}
