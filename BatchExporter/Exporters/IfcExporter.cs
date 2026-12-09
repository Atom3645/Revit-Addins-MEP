using System;
using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.IFC;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// IFC (Industry Foundation Classes) export
    /// </summary>
    public class IfcExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.IFC;
        public override string FileExtension => "ifc";

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var ifcSettings = settings.Ifc;

            // Create IFC export options
            var options = new IFCExportOptions
            {
                FileVersion = MapIfcVersion(ifcSettings.IfcVersion),
                SpaceBoundaryLevel = 1,
                ExportBaseQuantities = ifcSettings.ExportBaseQuantities,
                WallAndColumnSplitting = true,
                FilterViewId = view.Id // Export only this view's visible elements
            };

            // Set additional properties via IFC export configuration
            options.AddOption("ExportBoundingBox", ifcSettings.ExportBoundingBox.ToString());
            options.AddOption("Export2DElements", ifcSettings.Export2DElements.ToString());
            options.AddOption("ExportLinkedFiles", ifcSettings.ExportLinkedFiles.ToString());
            options.AddOption("IncludeSiteElevation", "true");
            options.AddOption("UseActiveViewGeometry", ifcSettings.UseActiveViewGeometry.ToString());
            options.AddOption("ExportRoomsInView", ifcSettings.ExportRoomsInView.ToString());
            options.AddOption("SitePlacement", ifcSettings.SitePlacement);

            if (!ifcSettings.IncludeSpaces)
            {
                options.AddOption("ExportSpecificSchedules", "false");
            }

            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);

            // Export IFC using the transaction
            using (var trans = new Transaction(doc, "Export IFC"))
            {
                trans.Start();
                doc.Export(directory, fileName, options);
                trans.Commit();
            }
        }

        private IFCVersion MapIfcVersion(string version)
        {
            switch (version?.ToUpperInvariant())
            {
                case "IFC2X3":
                    return IFCVersion.IFC2x3;
                case "IFC4":
                    return IFCVersion.IFC4;
                case "IFC4RV":
                    return IFCVersion.IFC4RV;
                case "IFC4DTV":
                    return IFCVersion.IFC4DTV;
                default:
                    return IFCVersion.IFC4;
            }
        }

        public override IEnumerable<ExportResult> ExportBatch(Document doc, IEnumerable<View> views,
            string outputFolder, ExportSettings settings)
        {
            // For IFC, typically export entire model from 3D view
            // but we'll support per-view export as requested
            var results = new List<ExportResult>();
            var subfolder = GetSubfolder(outputFolder, settings);

            foreach (var view in views)
            {
                // IFC export works best with 3D views
                if (view.ViewType != ViewType.ThreeD)
                {
                    results.Add(ExportResult.Failed(
                        view.Name,
                        Format,
                        "IFC export is recommended for 3D views only"));
                    continue;
                }

                var viewItem = CreateViewSheetItem(view);
                var fileName = viewItem.GetExportFileName(settings.NamingRule) + ".ifc";
                var outputPath = Path.Combine(subfolder, fileName);

                var result = Export(doc, view, outputPath, settings);
                results.Add(result);
            }

            return results;
        }
    }
}
