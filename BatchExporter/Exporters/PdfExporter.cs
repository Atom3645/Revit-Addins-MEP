using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// PDF export using Revit's native PDF export (Revit 2022+)
    /// </summary>
    public class PdfExporter : BaseExporter
    {
        public override ExportFormat Format => ExportFormat.PDF;
        public override string FileExtension => "pdf";
        public override bool SupportsCombinedExport => true;

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var pdfSettings = settings.Pdf;
            var directory = Path.GetDirectoryName(outputPath);
            var fileName = Path.GetFileNameWithoutExtension(outputPath);

            // Ensure directory exists
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Create export options
            var options = new PDFExportOptions
            {
                FileName = fileName,
                Combine = false,
                ColorDepth = pdfSettings.ColorMode ? ColorDepthType.Color : ColorDepthType.GrayScale,
                HideScopeBoxes = pdfSettings.HideScopeBoxes,
                HideCropBoundaries = pdfSettings.HideCropBoundaries,
                HideUnreferencedViewTags = pdfSettings.HideUnreferencedViewTags,
                MaskCoincidentLines = true,
                ViewLinksInBlue = false,
                ReplaceHalftoneWithThinLines = false
            };

            // Set paper size if not auto
            if (pdfSettings.PaperSize != PdfPaperSize.Auto)
            {
                options.PaperFormat = MapPaperSize(pdfSettings.PaperSize);
            }

            var viewIds = new List<ElementId> { view.Id };

            // Export the PDF - Revit's Export method returns nothing but creates the file
            doc.Export(directory, viewIds, options);
        }

        public override IEnumerable<ExportResult> ExportBatch(Document doc, IEnumerable<View> views,
            string outputFolder, ExportSettings settings)
        {
            var pdfSettings = settings.Pdf;
            var viewsList = views.ToList();
            var results = new List<ExportResult>();

            // If combining into single PDF
            if (pdfSettings.CombineIntoSingleFile && viewsList.Count > 1)
            {
                try
                {
                    var targetFolder = GetSubfolder(outputFolder, settings);
                    var combinedPath = Path.Combine(targetFolder, pdfSettings.CombinedFileName + ".pdf");

                    // Ensure directory exists
                    if (!Directory.Exists(targetFolder))
                    {
                        Directory.CreateDirectory(targetFolder);
                    }

                    var options = new PDFExportOptions
                    {
                        FileName = pdfSettings.CombinedFileName,
                        Combine = true,
                        ColorDepth = pdfSettings.ColorMode ? ColorDepthType.Color : ColorDepthType.GrayScale,
                        HideScopeBoxes = pdfSettings.HideScopeBoxes,
                        HideCropBoundaries = pdfSettings.HideCropBoundaries,
                        HideUnreferencedViewTags = pdfSettings.HideUnreferencedViewTags,
                        MaskCoincidentLines = true
                    };

                    var viewIds = viewsList.Select(v => v.Id).ToList();
                    doc.Export(targetFolder, viewIds, options);

                    if (File.Exists(combinedPath))
                    {
                        results.Add(ExportResult.Succeeded(
                            $"Combined ({viewsList.Count} views)",
                            combinedPath,
                            Format,
                            TimeSpan.Zero));
                    }
                    else
                    {
                        results.Add(ExportResult.Failed(
                            $"Combined ({viewsList.Count} views)",
                            Format,
                            "Combined PDF was not created"));
                    }
                }
                catch (Exception ex)
                {
                    results.Add(ExportResult.Failed("Combined PDF", Format, ex.Message));
                }
            }
            else
            {
                // Export individually
                foreach (var view in viewsList)
                {
                    var viewItem = CreateViewSheetItem(view);
                    var fileName = viewItem.GetExportFileName(settings.NamingRule) + ".pdf";
                    var subfolder = GetSubfolder(outputFolder, settings);
                    var outputPath = Path.Combine(subfolder, fileName);

                    var result = Export(doc, view, outputPath, settings);
                    results.Add(result);
                }
            }

            return results;
        }

        private ExportPaperFormat MapPaperSize(PdfPaperSize size)
        {
            return size switch
            {
                PdfPaperSize.A0 => ExportPaperFormat.ISO_A0,
                PdfPaperSize.A1 => ExportPaperFormat.ISO_A1,
                PdfPaperSize.A2 => ExportPaperFormat.ISO_A2,
                PdfPaperSize.A3 => ExportPaperFormat.ISO_A3,
                PdfPaperSize.A4 => ExportPaperFormat.ISO_A4,
                PdfPaperSize.ANSI_A => ExportPaperFormat.ANSI_A,
                PdfPaperSize.ANSI_B => ExportPaperFormat.ANSI_B,
                PdfPaperSize.ANSI_C => ExportPaperFormat.ANSI_C,
                PdfPaperSize.ANSI_D => ExportPaperFormat.ANSI_D,
                PdfPaperSize.ANSI_E => ExportPaperFormat.ANSI_E,
                PdfPaperSize.ARCH_A => ExportPaperFormat.ARCH_A,
                PdfPaperSize.ARCH_B => ExportPaperFormat.ARCH_B,
                PdfPaperSize.ARCH_C => ExportPaperFormat.ARCH_C,
                PdfPaperSize.ARCH_D => ExportPaperFormat.ARCH_D,
                PdfPaperSize.ARCH_E => ExportPaperFormat.ARCH_E,
                _ => ExportPaperFormat.Default
            };
        }
    }
}
