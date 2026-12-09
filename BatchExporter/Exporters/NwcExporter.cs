using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// NWC (Navisworks Cache) export
    /// </summary>
    public class NwcExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.NWC;
        public override string FileExtension => "nwc";

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var nwcSettings = settings.Nwc;

            var options = new NavisworksExportOptions
            {
                ExportScope = NavisworksExportScope.View,
                ViewId = view.Id,
                ExportParts = nwcSettings.ExportParts,
                ExportRoomGeometry = nwcSettings.ExportRoomGeometry,
                ExportRoomAsAttribute = nwcSettings.ExportRoomAsAttribute,
                ExportLinks = nwcSettings.ExportLinks,
                ExportElementIds = nwcSettings.ExportElementIds,
                ExportUrls = nwcSettings.ExportUrls,
                DivideFileIntoLevels = nwcSettings.DivideFileIntoLevels,
                FacetingFactor = nwcSettings.FacetingFactor,
                Coordinates = nwcSettings.Coordinates == NwcCoordinates.Shared
                    ? NavisworksCoordinates.Shared
                    : NavisworksCoordinates.Internal,
                ConvertElementProperties = true,
                FindMissingMaterials = true
            };

            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);

            // NavisworksExportOptions exports to folder with filename
            doc.Export(directory, fileName, options);
        }

        public override IEnumerable<ExportResult> ExportBatch(Document doc, IEnumerable<View> views,
            string outputFolder, ExportSettings settings)
        {
            var results = new List<ExportResult>();
            var subfolder = GetSubfolder(outputFolder, settings);

            foreach (var view in views)
            {
                var viewItem = CreateViewSheetItem(view);
                var fileName = viewItem.GetExportFileName(settings.NamingRule) + ".nwc";
                var outputPath = Path.Combine(subfolder, fileName);

                var result = Export(doc, view, outputPath, settings);
                results.Add(result);
            }

            return results;
        }
    }
}
