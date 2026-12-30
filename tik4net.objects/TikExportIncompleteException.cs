namespace tik4net.Objects
{
    /// <summary>
    /// The router could not export a part of its configuration: the text of <see cref="ExportCommandExtensions.Export"/>
    /// has an <c>#error exporting</c> line in place of a menu. The rest of it is in <see cref="ExportedText"/>.
    /// </summary>
    public class TikExportIncompleteException : TikConnectionException
    {
        internal TikExportIncompleteException(string errorLine, string exportedText)
            : base("The export is incomplete: " + errorLine)
        {
            ExportedText = exportedText;
        }

        /// <summary>The whole text the router returned, its <c>#error exporting</c> lines included.</summary>
        public string ExportedText { get; }
    }
}
