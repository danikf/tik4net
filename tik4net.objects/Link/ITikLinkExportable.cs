namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node whose menu holds configuration, so the router can export it: the root, a pure menu, a list that
    /// can be written and a settings menu. The verbs are extension methods, <c>Export</c> and <c>ExportToFile</c>
    /// (<see cref="TikLinkExportExtensions"/>).
    /// </summary>
    /// <remarks>
    /// A read-only list and a list whose rows can only be removed are not exportable: the router has no <c>export</c> in
    /// those menus. <see cref="tik4net.Objects.ExportCommandExtensions"/> takes any menu by its path.
    /// </remarks>
    public interface ITikLinkExportable
    {
        /// <summary>The connection the export is sent over.</summary>
        ITikConnection InnerConnection { get; }

        /// <summary>The router path of the menu, e.g. <c>/ip/firewall</c>; <see langword="null"/> for the root.</summary>
        string? ExportPath { get; }
    }
}
