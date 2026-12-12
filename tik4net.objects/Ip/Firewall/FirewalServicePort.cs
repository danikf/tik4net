using System;
using System.Collections.Generic;

namespace tik4net.Objects.Ip.Firewall
{
    /// <summary>
    /// /ip/firewall/address-list
    /// </summary>
    [TikEntity("/ip/firewall/service-port", SupportedOperations = TikEntityOperations.Set)]
    public class FirewalServicePort
    {
        /// <summary>
        /// .id: primary key of row
        /// </summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name
        /// </summary>
        [TikProperty("name", IsReadOnly = true, WinboxLabel = "Name")]
        public TikField<string?> Name { get; private set; }

        /// <summary>
        /// name
        /// </summary>
        [TikProperty("ports", WinboxLabel = "Ports")]
        public TikField<TikValueList<TikPortRange>?> Ports { get; set; }

        /// <summary>
        /// disabled
        /// </summary>
        [TikProperty("disabled")]
        public TikField<bool?> Disabled { get; set; }
    }
}
