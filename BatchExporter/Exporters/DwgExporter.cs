using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// DWG (AutoCAD) export
    /// </summary>
    public class DwgExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.DWG;
        public override string FileExtension => "dwg";

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var dwgSettings = settings.Dwg;

            // Get or create export options
            DWGExportOptions options = GetExportOptions(doc, dwgSettings);

            var viewIds = new List<ElementId> { view.Id };
            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);

            // Export the DWG
            doc.Export(directory, fileName, viewIds, options);
        }

        private DWGExportOptions GetExportOptions(Document doc, DwgSettings dwgSettings)
        {
            DWGExportOptions options;

            // Try to use existing export setup if specified
            if (!string.IsNullOrEmpty(dwgSettings.ExportSetupName))
            {
                var existingSetup = GetExportSetup(doc, dwgSettings.ExportSetupName);
                if (existingSetup != null)
                {
                    options = existingSetup.GetDWGExportOptions();
                }
                else
                {
                    options = CreateDefaultOptions(dwgSettings);
                }
            }
            else
            {
                options = CreateDefaultOptions(dwgSettings);
            }

            return options;
        }

        private DWGExportOptions CreateDefaultOptions(DwgSettings dwgSettings)
        {
            var options = new DWGExportOptions
            {
                MergedViews = dwgSettings.MergeViews,
                SharedCoords = dwgSettings.SharedCoordinates,
                FileVersion = MapDwgVersion(dwgSettings.DwgVersion),
                TargetUnit = MapUnit(dwgSettings.Unit),
                ExportOfSolids = SolidGeometry.ACIS,
                LineScaling = LineScaling.PaperSpace,
                PropOverrides = PropOverrideMode.ByEntity,
                HideReferencePlane = true,
                HideScopeBox = true,
                PreserveCoincidentLines = true
            };

            return options;
        }

        private ExportDWGSettings GetExportSetup(Document doc, string setupName)
        {
            var collector = new FilteredElementCollector(doc)
                .OfClass(typeof(ExportDWGSettings));

            foreach (ExportDWGSettings setup in collector)
            {
                if (setup.Name.Equals(setupName, StringComparison.OrdinalIgnoreCase))
                {
                    return setup;
                }
            }

            return null;
        }

        private ACADVersion MapDwgVersion(DwgVersion version)
        {
            return version switch
            {
                DwgVersion.AutoCAD2007 => ACADVersion.R2007,
                DwgVersion.AutoCAD2010 => ACADVersion.R2010,
                DwgVersion.AutoCAD2013 => ACADVersion.R2013,
                DwgVersion.AutoCAD2018 => ACADVersion.R2018,
                _ => ACADVersion.R2018
            };
        }

        private ExportUnit MapUnit(DwgUnit unit)
        {
            return unit switch
            {
                DwgUnit.Foot => ExportUnit.Foot,
                DwgUnit.Inch => ExportUnit.Inch,
                DwgUnit.Meter => ExportUnit.Meter,
                DwgUnit.Centimeter => ExportUnit.Centimeter,
                DwgUnit.Millimeter => ExportUnit.Millimeter,
                _ => ExportUnit.Millimeter
            };
        }
    }
}
