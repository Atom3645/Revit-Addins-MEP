using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using BatchExporter.Exporters;
using BatchExporter.Models;
using ModelImageFileType = BatchExporter.Models.ImageFileType;

namespace BatchExporter.Services
{
    /// <summary>
    /// Orchestrates the export process across multiple formats
    /// </summary>
    public class ExportService
    {
        private readonly Document _doc;
        private readonly Dictionary<ExportFormat, IExporter> _exporters;

        public event EventHandler<ExportProgressEventArgs> ProgressChanged;
        public event EventHandler<ExportCompleteEventArgs> ExportComplete;

        public ExportService(Document doc)
        {
            _doc = doc;
            _exporters = InitializeExporters();
        }

        private Dictionary<ExportFormat, IExporter> InitializeExporters()
        {
            return new Dictionary<ExportFormat, IExporter>
            {
                { ExportFormat.PDF, new PdfExporter() },
                { ExportFormat.DWG, new DwgExporter() },
                { ExportFormat.DGN, new DgnExporter() },
                { ExportFormat.DWF, new DwfExporter() },
                { ExportFormat.NWC, new NwcExporter() },
                { ExportFormat.IFC, new IfcExporter() },
                { ExportFormat.PNG, new ImageExporter(ModelImageFileType.PNG) },
                { ExportFormat.JPG, new ImageExporter(ModelImageFileType.JPG) },
                { ExportFormat.TIFF, new ImageExporter(ModelImageFileType.TIFF) }
            };
        }

        /// <summary>
        /// Exports selected views to all selected formats
        /// </summary>
        public ExportSummary Export(IEnumerable<ViewSheetItem> selectedItems, ExportSettings settings,
            CancellationToken cancellationToken = default)
        {
            var summary = new ExportSummary();
            var items = selectedItems.Where(x => x.IsSelected).ToList();

            if (!items.Any())
            {
                summary.Errors.Add("No views or sheets selected for export");
                return summary;
            }

            // Get the views from the document
            var views = items
                .Select(item => _doc.GetElement(item.Id) as View)
                .Where(v => v != null)
                .ToList();

            // Get selected formats
            var formats = GetSelectedFormats(settings.SelectedFormats);

            int totalOperations = views.Count * formats.Count;
            int currentOperation = 0;

            foreach (var format in formats)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    summary.WasCancelled = true;
                    break;
                }

                if (!_exporters.TryGetValue(format, out var exporter))
                {
                    summary.Errors.Add($"No exporter available for format: {format}");
                    continue;
                }

                try
                {
                    var results = exporter.ExportBatch(_doc, views, settings.OutputFolder, settings);

                    foreach (var result in results)
                    {
                        currentOperation++;

                        if (result.Success)
                        {
                            summary.SuccessCount++;
                            summary.Results.Add(result);
                        }
                        else
                        {
                            summary.FailureCount++;
                            summary.Errors.Add($"{result.ViewName} ({format}): {result.ErrorMessage}");
                        }

                        OnProgressChanged(currentOperation, totalOperations,
                            $"Exporting {result.ViewName} to {format}...");
                    }
                }
                catch (Exception ex)
                {
                    summary.Errors.Add($"Error exporting to {format}: {ex.Message}");
                }
            }

            OnExportComplete(summary);
            return summary;
        }

        private List<ExportFormat> GetSelectedFormats(ExportFormat selectedFormats)
        {
            var formats = new List<ExportFormat>();

            foreach (ExportFormat format in Enum.GetValues(typeof(ExportFormat)))
            {
                if (format != ExportFormat.None &&
                    format != ExportFormat.AllImages &&
                    format != ExportFormat.AllCAD &&
                    format != ExportFormat.All &&
                    selectedFormats.HasFlag(format))
                {
                    formats.Add(format);
                }
            }

            return formats;
        }

        protected virtual void OnProgressChanged(int current, int total, string message)
        {
            ProgressChanged?.Invoke(this, new ExportProgressEventArgs
            {
                Current = current,
                Total = total,
                Message = message,
                PercentComplete = total > 0 ? (current * 100) / total : 0
            });
        }

        protected virtual void OnExportComplete(ExportSummary summary)
        {
            ExportComplete?.Invoke(this, new ExportCompleteEventArgs { Summary = summary });
        }
    }

    public class ExportProgressEventArgs : EventArgs
    {
        public int Current { get; set; }
        public int Total { get; set; }
        public int PercentComplete { get; set; }
        public string Message { get; set; }
    }

    public class ExportCompleteEventArgs : EventArgs
    {
        public ExportSummary Summary { get; set; }
    }

    public class ExportSummary
    {
        public int SuccessCount { get; set; }
        public int FailureCount { get; set; }
        public bool WasCancelled { get; set; }
        public List<ExportResult> Results { get; set; } = new List<ExportResult>();
        public List<string> Errors { get; set; } = new List<string>();

        public TimeSpan TotalDuration => TimeSpan.FromTicks(
            Results.Sum(r => r.Duration.Ticks));
    }
}
