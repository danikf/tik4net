using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects.Ip.Dns
{
    /// <summary>
    /// ip/dns: This menu provides a list with all address (DNS type "A") records stored on the server 
    /// </summary>
    [TikEntity("/ip/dns/cache", SupportedOperations = TikEntityOperations.None)]
    public class DnsCache
    {
        /// <summary>
        /// .id: primary key of row
        /// </summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// address
        /// IP address of the host
        /// </summary>
        [TikProperty("address", IsReadOnly = true)]
        public TikField<string?> Address { get; private set; }

        /// <summary>
        /// name
        /// DNS name of the host
        /// </summary>
        [TikProperty("name", IsReadOnly = true, WinboxLabel = "Name")]
        public TikField<string?> Name { get; private set; }

        /// <summary>
        /// ttl
        /// remaining time-to-live for the record
        /// </summary>
        [TikProperty("ttl", IsReadOnly = true, WinboxLabel = "TTL")]
        public TikField<TikDuration?> Ttl { get; private set; }

        /// <summary>
        /// clears internal DNS cache
        /// </summary>
        [Obsolete("Use connection.FlushDnsCache().", false)]
        public static void Flush(ITikConnection connection)
        {
            DnsCacheConnectionExtensions.FlushDnsCache(connection);
        }
    }

    /// <summary>
    /// Connection extension class for <see cref="DnsCache"/>
    /// </summary>
    public static class DnsCacheConnectionExtensions
    {
        private const string FlushCommand = "/ip/dns/cache/flush";

        /// <summary>
        /// Clears the router's DNS cache (<c>/ip/dns/cache/flush</c>).
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public static void FlushDnsCache(this ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            connection.CreateCommand(FlushCommand).ExecuteNonQuery();
        }

        /// <summary>
        /// Clears the router's DNS cache (<c>/ip/dns/cache/flush</c>); see <see cref="FlushDnsCache"/>.
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public static Task FlushDnsCacheAsync(this ITikConnection connection, CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            return connection.CreateCommand(FlushCommand).ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
