// The export verbs of the TikLink tree: every menu that holds configuration exports itself, as /ip/firewall/export does
// on the console. LinkTreeTests holds each node to its own path.

using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// The export verbs of the TikLink nodes: <c>connection.Link.Ip.Firewall.ExportToFile("firewall")</c>. Each is the
    /// verb of the same name in <see cref="ExportCommandExtensions"/> with the menu of the node.
    /// </summary>
    public static class TikLinkExportExtensions
    {
        /// <summary>The export verbs.</summary>
        /// <param name="node">The menu to export, with everything under it; <c>connection.Link</c> is the whole configuration.</param>
        extension(ITikLinkExportable node)
        {
            /// <summary>Returns the configuration of this menu as a RouterOS script; <see cref="ExportCommandExtensions.Export"/>.</summary>
            /// <param name="showSensitive">Include passwords and keys.</param>
            /// <returns>The script text.</returns>
            /// <exception cref="TikExportIncompleteException">The router could not export a part of the configuration.</exception>
            public string Export(bool showSensitive = false)
                => node.InnerConnection.Export(node.ExportPath, showSensitive);

            /// <summary>Returns the configuration of this menu as a RouterOS script; <see cref="ExportCommandExtensions.ExportAsync"/>.</summary>
            /// <param name="showSensitive">Include passwords and keys.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            /// <returns>The script text.</returns>
            /// <exception cref="TikExportIncompleteException">The router could not export a part of the configuration.</exception>
            public Task<string> ExportAsync(bool showSensitive = false, CancellationToken cancellationToken = default(CancellationToken))
                => node.InnerConnection.ExportAsync(node.ExportPath, showSensitive, cancellationToken);

            /// <summary>Exports the configuration of this menu to <c><paramref name="name"/>.rsc</c> on the router;
            /// <see cref="ExportCommandExtensions.ExportToFile(ITikConnection, string, string, bool)"/>.</summary>
            /// <param name="name">The file name without <c>.rsc</c>.</param>
            /// <param name="showSensitive">Include passwords and keys.</param>
            public void ExportToFile(string name, bool showSensitive = false)
            {
                if (node.ExportPath == null)
                    node.InnerConnection.ExportToFile(name, showSensitive);
                else
                    node.InnerConnection.ExportToFile(node.ExportPath, name, showSensitive);
            }

            /// <summary>Exports the configuration of this menu to <c><paramref name="name"/>.rsc</c> on the router;
            /// <see cref="ExportCommandExtensions.ExportToFileAsync(ITikConnection, string, string, bool, CancellationToken)"/>.</summary>
            /// <param name="name">The file name without <c>.rsc</c>.</param>
            /// <param name="showSensitive">Include passwords and keys.</param>
            /// <param name="cancellationToken">Cancels the command.</param>
            public Task ExportToFileAsync(string name, bool showSensitive = false, CancellationToken cancellationToken = default(CancellationToken))
                => node.ExportPath == null
                    ? node.InnerConnection.ExportToFileAsync(name, showSensitive, cancellationToken)
                    : node.InnerConnection.ExportToFileAsync(node.ExportPath, name, showSensitive, cancellationToken);
        }

        /// <summary>The path an entity's node exports: the entity's own.</summary>
        internal static string PathOf<TEntity>()
            => typeof(TEntity).GetCustomAttribute<TikEntityAttribute>()?.EntityPath
               ?? throw new ArgumentException("Missing TikEntityAttribute on " + typeof(TEntity).Name + " definition.");
    }
}
