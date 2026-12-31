using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// NWC (Navisworks Cache) export - ProSheets-style settings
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
                // Export Scope
                ExportScope = MapExportScope(nwcSettings.ExportScope),
                ViewId = nwcSettings.ExportScope == NwcExportScope.CurrentView ? view.Id : ElementId.InvalidElementId,

                // Coordinates
                Coordinates = nwcSettings.Coordinates == NwcCoordinates.Shared
                    ? NavisworksCoordinates.Shared
                    : NavisworksCoordinates.Internal,

                // Faceting
                FacetingFactor = nwcSettings.FacetingFactor,

                // Convert Options
                ExportLinks = nwcSettings.ConvertLinks,
                ExportParts = nwcSettings.ConvertParts,
                ExportRoomGeometry = nwcSettings.ConvertRoomGeometry,
                ExportRoomAsAttribute = nwcSettings.ConvertRoomAsAttribute,

                // Element Properties
                ExportElementIds = nwcSettings.ExportElementIds,
                ExportUrls = nwcSettings.ExportUrls,
                ConvertElementProperties = nwcSettings.ConvertElementProperties,

                // Options
                DivideFileIntoLevels = nwcSettings.DivideFileIntoLevels,
                FindMissingMaterials = nwcSettings.FindMissingMaterials
            };

            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);

            // NavisworksExportOptions exports to folder with filename
            doc.Export(directory, fileName, options);
        }

        private NavisworksExportScope MapExportScope(NwcExportScope scope)
        {
            switch (scope)
            {
                case NwcExportScope.EntireProject:
                    return NavisworksExportScope.Model;
                case NwcExportScope.CurrentView:
                    return NavisworksExportScope.View;
                case NwcExportScope.Selection:
                    return NavisworksExportScope.SelectedElements;
                default:
                    return NavisworksExportScope.Model;
            }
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
