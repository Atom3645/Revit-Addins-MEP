using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// DWF/DWFx export - supports both formats
    /// </summary>
    public class DwfExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.DWF;
        public override string FileExtension => _useDwfx ? "dwfx" : "dwf";
        public override bool SupportsCombinedExport => true;

        private bool _useDwfx = false;

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var dwfSettings = settings.Dwf;
            _useDwfx = dwfSettings.ExportAsDwfx;

            var options = CreateExportOptions(dwfSettings);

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

        public override IEnumerable<ExportResult> ExportBatch(Document doc, IEnumerable<View> views,
            string outputFolder, ExportSettings settings)
        {
            var dwfSettings = settings.Dwf;
            _useDwfx = dwfSettings.ExportAsDwfx;
            var viewsList = views.ToList();
            var results = new List<ExportResult>();

            // If merging views into single file
            if (dwfSettings.MergeViews && viewsList.Count > 1)
            {
                try
                {
                    var targetFolder = GetSubfolder(outputFolder, settings);
                    var extension = _useDwfx ? "dwfx" : "dwf";
                    var combinedPath = Path.Combine(targetFolder, $"Combined_Export.{extension}");

                    if (!Directory.Exists(targetFolder))
                    {
                        Directory.CreateDirectory(targetFolder);
                    }

                    var options = CreateExportOptions(dwfSettings);
                    options.MergedViews = true;

                    var viewSet = new ViewSet();
                    foreach (var view in viewsList)
                    {
                        viewSet.Insert(view);
                    }

                    doc.Export(targetFolder, "Combined_Export", viewSet, options);

                    if (File.Exists(combinedPath))
                    {
                        results.Add(ExportResult.Succeeded(
                            $"Combined ({viewsList.Count} views)",
                            combinedPath,
                            Format,
                            System.TimeSpan.Zero));
                    }
                    else
                    {
                        results.Add(ExportResult.Failed(
                            $"Combined ({viewsList.Count} views)",
                            Format,
                            "Combined DWF was not created"));
                    }
                }
                catch (System.Exception ex)
                {
                    results.Add(ExportResult.Failed("Combined DWF", Format, ex.Message));
                }
            }
            else
            {
                // Export individually
                var targetFolder = GetSubfolder(outputFolder, settings);
                foreach (var view in viewsList)
                {
                    var viewItem = CreateViewSheetItem(view);
                    var extension = _useDwfx ? "dwfx" : "dwf";
                    var fileName = viewItem.GetExportFileName(settings.NamingRule) + "." + extension;
                    var outputPath = Path.Combine(targetFolder, fileName);

                    var result = Export(doc, view, outputPath, settings);
                    results.Add(result);
                }
            }

            return results;
        }

        private DWFExportOptions CreateExportOptions(DwfSettings dwfSettings)
        {
            return new DWFExportOptions
            {
                ExportObjectData = dwfSettings.ExportObjectData,
                ExportingAreas = dwfSettings.ExportRoomsAndAreas,
                MergedViews = dwfSettings.MergeViews,
                ImageFormat = dwfSettings.ImageFormat == DwfImageFormat.Lossless
                    ? DWFImageFormat.Lossless
                    : DWFImageFormat.Lossy,
                ImageQuality = MapImageQuality(dwfSettings.ImageQuality),
                CropBoxVisible = false
            };
        }

        private DWFImageQuality MapImageQuality(DwfImageQuality quality)
        {
            return quality switch
            {
                DwfImageQuality.Low => DWFImageQuality.Low,
                DwfImageQuality.Medium => DWFImageQuality.Medium,
                DwfImageQuality.High => DWFImageQuality.High,
                _ => DWFImageQuality.High
            };
        }
    }
}
