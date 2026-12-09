using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// Base class providing common export functionality
    /// </summary>
    public abstract class BaseExporter : IExporter
    {
        public abstract ExportFormat Format { get; }
        public abstract string FileExtension { get; }
        public virtual bool SupportsCombinedExport => false;

        public ExportResult Export(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var stopwatch = Stopwatch.StartNew();

            try
            {
                // Ensure output directory exists
                var directory = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // Handle existing file
                if (File.Exists(outputPath))
                {
                    if (settings.OverwriteExisting)
                    {
                        File.Delete(outputPath);
                    }
                    else
                    {
                        outputPath = GetUniqueFilePath(outputPath);
                    }
                }

                // Perform the actual export
                DoExport(doc, view, outputPath, settings);

                stopwatch.Stop();

                // Verify export succeeded
                if (File.Exists(outputPath))
                {
                    return ExportResult.Succeeded(view.Name, outputPath, Format, stopwatch.Elapsed);
                }
                else
                {
                    return ExportResult.Failed(view.Name, Format, "Export completed but file was not created");
                }
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                return ExportResult.Failed(view.Name, Format, ex.Message);
            }
        }

        public virtual IEnumerable<ExportResult> ExportBatch(Document doc, IEnumerable<View> views,
            string outputFolder, ExportSettings settings)
        {
            var results = new List<ExportResult>();

            // Use subfolder if enabled
            var targetFolder = GetSubfolder(outputFolder, settings);

            foreach (var view in views)
            {
                var viewItem = CreateViewSheetItem(view);
                var fileName = viewItem.GetExportFileName(settings.NamingRule) + "." + FileExtension;
                var outputPath = Path.Combine(targetFolder, fileName);

                var result = Export(doc, view, outputPath, settings);
                results.Add(result);
            }

            return results;
        }

        /// <summary>
        /// Override in derived classes to perform format-specific export
        /// </summary>
        protected abstract void DoExport(Document doc, View view, string outputPath, ExportSettings settings);

        protected ViewSheetItem CreateViewSheetItem(View view)
        {
            var item = new ViewSheetItem
            {
                Id = view.Id,
                Name = view.Name,
                ViewType = view.ViewType
            };

            if (view is ViewSheet sheet)
            {
                item.IsSheet = true;
                item.Number = sheet.SheetNumber;
                item.Name = sheet.Name;

                // Get revision info if available
                var revisionParam = sheet.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION);
                if (revisionParam != null)
                {
                    item.Revision = revisionParam.AsString() ?? "";
                }
            }
            else
            {
                item.IsSheet = false;
                item.Type = view.ViewType.ToString();
            }

            return item;
        }

        protected string GetUniqueFilePath(string filePath)
        {
            var directory = Path.GetDirectoryName(filePath);
            var fileName = Path.GetFileNameWithoutExtension(filePath);
            var extension = Path.GetExtension(filePath);

            int counter = 1;
            string newPath;
            do
            {
                newPath = Path.Combine(directory, $"{fileName}_{counter}{extension}");
                counter++;
            } while (File.Exists(newPath));

            return newPath;
        }

        protected string GetSubfolder(string baseFolder, ExportSettings settings)
        {
            if (settings.CreateSubfolders)
            {
                var subfolder = Path.Combine(baseFolder, Format.ToString());
                if (!Directory.Exists(subfolder))
                {
                    Directory.CreateDirectory(subfolder);
                }
                return subfolder;
            }
            return baseFolder;
        }
    }
}
