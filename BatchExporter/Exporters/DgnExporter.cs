using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// DGN (MicroStation) export
    /// </summary>
    public class DgnExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.DGN;
        public override string FileExtension => "dgn";

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var dgnSettings = settings.Dgn;

            var options = new DGNExportOptions
            {
                FileVersion = dgnSettings.Version == DgnVersion.V8
                    ? DGNFileFormat.DGNVersion8
                    : DGNFileFormat.DGNVersion7,
                HideScopeBox = dgnSettings.HideScopeBox,
                HideReferencePlane = true
            };

            var viewIds = new List<ElementId> { view.Id };
            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);

            doc.Export(directory, fileName, viewIds, options);
        }
    }
}
