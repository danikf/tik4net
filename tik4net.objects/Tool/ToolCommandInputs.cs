using System;
using System.Collections.Generic;
using System.Globalization;

namespace tik4net.Objects.Tool
{
    /// <summary>
    /// The name=value parameters of a command whose inputs are an options class: an input that is <c>null</c> is not sent.
    /// </summary>
    internal sealed class ToolCommandInputs
    {
        private readonly ITikConnection _connection;
        private readonly List<ITikCommandParameter> _parameters = new List<ITikCommandParameter>();

        internal ToolCommandInputs(ITikConnection connection)
        {
            _connection = connection;
        }

        internal ToolCommandInputs Text(string name, string? value)
        {
            if (value != null)
                _parameters.Add(_connection.CreateParameter(name, value, TikCommandParameterFormat.NameValue));
            return this;
        }

        internal ToolCommandInputs Number(string name, int? value)
            => Text(name, value?.ToString(CultureInfo.InvariantCulture));

        internal ToolCommandInputs Flag(string name, bool? value)
            => Text(name, value is bool set ? (set ? "yes" : "no") : null);

        /// <summary>An input the API reads by its presence: any value sets it, <c>no</c> included, so false is not sent.</summary>
        internal ToolCommandInputs PresenceFlag(string name, bool? value)
            => Text(name, value == true ? "yes" : null);

        internal ToolCommandInputs Duration(string name, TimeSpan? value)
            => Text(name, value is TimeSpan set ? TikDuration.FromTimeSpan(set).ToString() : null);

        internal ITikCommandParameter[] ToArray() => _parameters.ToArray();
    }
}
