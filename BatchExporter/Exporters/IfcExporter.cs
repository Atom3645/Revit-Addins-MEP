using System;
using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.IFC;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// IFC (Industry Foundation Classes) export - Revit native settings
    /// </summary>
    public class IfcExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.IFC;
        public override string FileExtension => "ifc";

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var ifcSettings = settings.Ifc;

            // Create IFC export options with comprehensive settings
            var options = new IFCExportOptions
            {
                FileVersion = MapIfcVersion(ifcSettings.Version),
                SpaceBoundaryLevel = MapSpaceBoundaryLevel(ifcSettings.SpaceBoundaries),
                ExportBaseQuantities = ifcSettings.ExportBaseQuantities,
                WallAndColumnSplitting = ifcSettings.SplitWallsColumnsByLevel,
                FilterViewId = ifcSettings.ExportOnlyVisibleElements ? view.Id : ElementId.InvalidElementId
            };

            // General Options
            options.AddOption("ExportBoundingBox", ifcSettings.ExportBoundingBox.ToString());
            options.AddOption("Export2DElements", ifcSettings.Export2DPlanViewElements.ToString());
            options.AddOption("ExportLinkedFiles", ifcSettings.ExportLinkedFilesAsSeparate.ToString());
            options.AddOption("UseActiveViewGeometry", ifcSettings.UseActiveViewGeometry.ToString());
            options.AddOption("ExportRoomsInView", ifcSettings.ExportRoomsIn3DViews.ToString());
            options.AddOption("ExportPartsAsBuildingElements", ifcSettings.ExportPartsAsBuildingElements.ToString());
            options.AddOption("UseFamilyAndTypeNameForReference", ifcSettings.UseFamilyTypeNameForIfcType.ToString());
            options.AddOption("IncludeSteelElements", ifcSettings.IncludeSteelElements.ToString());

            // Coordinates
            options.AddOption("SitePlacement", MapCoordinateBase(ifcSettings.CoordinateBase));
            options.AddOption("IncludeSiteElevation", ifcSettings.IncludeSiteElevation.ToString());

            // Property Sets
            options.AddOption("ExportIFCCommonPropertySets", ifcSettings.ExportIFCCommonPropertySets.ToString());
            options.AddOption("ExportInternalRevitPropertySets", ifcSettings.ExportRevitPropertySets.ToString());
            options.AddOption("ExportSchedulesAsPsets", ifcSettings.ExportSchedulesAsPsets.ToString());
            options.AddOption("ExportUserDefinedPsets", ifcSettings.ExportUserDefinedPsets.ToString());

            // Level of Detail for tessellation
            options.AddOption("TessellationLevelOfDetail", MapLevelOfDetail(ifcSettings.LevelOfDetail));

            // Determine file extension based on file type
            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);
            var extension = GetFileExtension(ifcSettings.FileType);

            // Update output path with correct extension
            outputPath = Path.Combine(directory, fileName + extension);

            // Export IFC using the transaction
            using (var trans = new Transaction(doc, "Export IFC"))
            {
                trans.Start();
                doc.Export(directory, fileName, options);
                trans.Commit();
            }
        }

        private IFCVersion MapIfcVersion(IfcVersion version)
        {
            switch (version)
            {
                case Models.IfcVersion.IFC2x2:
                    return IFCVersion.IFC2x2;
                case Models.IfcVersion.IFC2x3CoordinationView:
                    return IFCVersion.IFC2x3CV2;
                case Models.IfcVersion.IFC2x3CoordinationView2:
                    return IFCVersion.IFC2x3CV2;
                case Models.IfcVersion.IFC2x3GSAConceptDesign:
                    return IFCVersion.IFCCOBIE;
                case Models.IfcVersion.IFC2x3BasicFMHandover:
                    return IFCVersion.IFC2x3FM;
                case Models.IfcVersion.IFC4ReferenceView:
                    return IFCVersion.IFC4RV;
                case Models.IfcVersion.IFC4DesignTransferView:
                    return IFCVersion.IFC4DTV;
                default:
                    return IFCVersion.IFC4RV;
            }
        }

        private int MapSpaceBoundaryLevel(IfcSpaceBoundaryLevel level)
        {
            switch (level)
            {
                case IfcSpaceBoundaryLevel.None:
                    return 0;
                case IfcSpaceBoundaryLevel.FirstLevel:
                    return 1;
                case IfcSpaceBoundaryLevel.SecondLevel:
                    return 2;
                default:
                    return 0;
            }
        }

        private string MapCoordinateBase(IfcCoordinateBase coordBase)
        {
            switch (coordBase)
            {
                case IfcCoordinateBase.SharedCoordinates:
                    return "SharedCoordinates";
                case IfcCoordinateBase.SurveyPoint:
                    return "SurveyPoint";
                case IfcCoordinateBase.ProjectBasePoint:
                    return "ProjectBasedPoint";
                case IfcCoordinateBase.InternalOrigin:
                    return "InternalCoordinates";
                default:
                    return "SharedCoordinates";
            }
        }

        private string MapLevelOfDetail(IfcLevelOfDetail lod)
        {
            switch (lod)
            {
                case IfcLevelOfDetail.ExtraLow:
                    return "0.25";
                case IfcLevelOfDetail.Low:
                    return "0.5";
                case IfcLevelOfDetail.Medium:
                    return "0.75";
                case IfcLevelOfDetail.High:
                    return "1.0";
                default:
                    return "0.75";
            }
        }

        private string GetFileExtension(IfcFileType fileType)
        {
            switch (fileType)
            {
                case IfcFileType.IFC:
                    return ".ifc";
                case IfcFileType.IFCXML:
                    return ".ifcxml";
                case IfcFileType.ZippedIFC:
                    return ".ifczip";
                case IfcFileType.ZippedIFCXML:
                    return ".ifczip";
                default:
                    return ".ifc";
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
                var extension = GetFileExtension(settings.Ifc.FileType);
                var fileName = viewItem.GetExportFileName(settings.NamingRule) + extension;
                var outputPath = Path.Combine(subfolder, fileName);

                var result = Export(doc, view, outputPath, settings);
                results.Add(result);
            }

            return results;
        }
    }
}
