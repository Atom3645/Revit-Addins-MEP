using System.Collections.Generic;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// Interface for all export format handlers
    /// </summary>
    public interface IExporter
    {
        /// <summary>
        /// The format this exporter handles
        /// </summary>
        ExportFormat Format { get; }

        /// <summary>
        /// File extension (without dot)
        /// </summary>
        string FileExtension { get; }

        /// <summary>
        /// Exports a single view to the specified path
        /// </summary>
        ExportResult Export(Document doc, View view, string outputPath, ExportSettings settings);

        /// <summary>
        /// Exports multiple views (for formats that support combining)
        /// </summary>
        IEnumerable<ExportResult> ExportBatch(Document doc, IEnumerable<View> views, string outputFolder, ExportSettings settings);

        /// <summary>
        /// Whether this exporter supports combining multiple views into one file
        /// </summary>
        bool SupportsCombinedExport { get; }
    }
}
