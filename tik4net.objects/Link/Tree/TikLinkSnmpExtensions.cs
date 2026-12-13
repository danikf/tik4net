// The /snmp branch of the TikLink tree (ARCHITECTURE rule 13). Hand-maintained; LinkTreeTests holds it to the entities'
// [TikEntity] attributes and Docs/link-tree.md records it.

using tik4net.Objects.Snmp;

namespace tik4net.Link
{
    /// <summary>The <c>/snmp</c> branch of the TikLink tree.</summary>
    public static class TikLinkSnmpExtensions
    {
        /// <summary>The children of <c>connection.Link</c>.</summary>
        /// <param name="link">The parent node.</param>
        extension(TikLink link)
        {
            /// <summary>The <c>/snmp</c> settings, <see cref="Snmp"/>.</summary>
            public TikLinkSingleton<Snmp> Snmp => new(link.InnerConnection);
        }

        /// <summary>The children of <c>/snmp</c>.</summary>
        /// <param name="snmp">The parent node.</param>
        extension(TikLinkSingleton<Snmp> snmp)
        {
            /// <summary>The <c>/snmp/community</c> menu, rows of <see cref="SnmpCommunity"/>.</summary>
            public TikLinkList<SnmpCommunity> Community => new(snmp.InnerConnection);
        }
    }
}
