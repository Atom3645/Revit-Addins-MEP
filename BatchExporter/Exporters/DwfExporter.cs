using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// DWF/DWFx export
    /// </summary>
    public class DwfExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.DWF;
        public override string FileExtension => "dwf";

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var dwfSettings = settings.Dwf;

            var options = new DWFExportOptions
            {
                ExportObjectData = dwfSettings.ExportObjectData,
                ExportingAreas = dwfSettings.ExportRoomsAndAreas,
                MergedViews = false,
                ImageFormat = dwfSettings.ImageFormat == DwfImageFormat.Lossless
                    ? DWFImageFormat.Lossless
                    : DWFImageFormat.Lossy,
                ImageQuality = DWFImageQuality.High,
                CropBoxVisible = false
            };

            // DWF export requires ViewSet, not ICollection<ElementId>
            var viewSet = new ViewSet();
            viewSet.Insert(view);

            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);

            // Ensure directory exists
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            doc.Export(directory, fileName, viewSet, options);
        }
    }
}
