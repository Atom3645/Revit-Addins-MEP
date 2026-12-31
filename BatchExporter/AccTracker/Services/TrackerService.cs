using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Autodesk.Revit.DB;
using BatchExporter.AccTracker.Models;

namespace BatchExporter.AccTracker.Services
{
    /// <summary>
    /// Main orchestrator for Revit ↔ Excel ↔ ACC synchronization
    /// </summary>
    public class TrackerService : IDisposable
    {
        private readonly Document _doc;
        private readonly TrackerConfig _config;
        private readonly RevitDataCollector _revitCollector;
        private readonly ExcelService _excelService;
        private readonly AccApiService _accService;

        public event EventHandler<string> StatusChanged;
        public event EventHandler<int> ProgressChanged;

        public TrackerService(Document doc, TrackerConfig config)
        {
            _doc = doc;
            _config = config;
            _revitCollector = new RevitDataCollector(doc, config);
            _excelService = new ExcelService(config);
            _accService = new AccApiService(config);
        }

        /// <summary>
        /// Export Revit data to Excel (Revit → Excel)
        /// </summary>
        public SyncSummary ExportToExcel()
        {
            var stopwatch = Stopwatch.StartNew();
            var summary = new SyncSummary();

            try
            {
                OnStatusChanged("Collecting elements from Revit...");

                // Collect data from Revit
                var rows = _revitCollector.CollectElements();
                summary.RowsReadFromRevit = rows.Count;

                OnStatusChanged($"Found {rows.Count} elements. Writing to Excel...");

                // Export to Excel
                var excelSummary = _excelService.ExportToExcel(rows, _config.ExcelFilePath);

                // Merge summaries
                summary.RowsCreatedInExcel = excelSummary.RowsCreatedInExcel;
                summary.RowsUpdatedInExcel = excelSummary.RowsUpdatedInExcel;
                summary.RowsDeletedFromExcel = excelSummary.RowsDeletedFromExcel;
                summary.Changes = excelSummary.Changes;
                summary.Errors.AddRange(excelSummary.Errors);

                OnStatusChanged("Export complete!");
            }
            catch (Exception ex)
            {
                summary.Errors.Add($"Export error: {ex.Message}");
                OnStatusChanged($"Error: {ex.Message}");
            }

            stopwatch.Stop();
            summary.Duration = stopwatch.Elapsed;

            return summary;
        }

        /// <summary>
        /// Import changes from Excel back to Revit (Excel → Revit)
        /// Must be called within a Revit transaction
        /// </summary>
        public SyncSummary ImportFromExcel()
        {
            var stopwatch = Stopwatch.StartNew();
            var summary = new SyncSummary();

            try
            {
                OnStatusChanged("Reading Excel file...");

                // Read from Excel
                var excelRows = _excelService.ReadFromExcel(_config.ExcelFilePath, out var readErrors);
                summary.Errors.AddRange(readErrors);

                if (!excelRows.Any())
                {
                    OnStatusChanged("No data found in Excel.");
                    return summary;
                }

                OnStatusChanged($"Found {excelRows.Count} rows. Comparing with Revit...");

                // Get current Revit data for comparison
                var revitRows = _revitCollector.CollectElements();
                var revitLookup = revitRows.ToDictionary(r => r.ElementId);

                int processed = 0;
                int total = excelRows.Count;

                foreach (var excelRow in excelRows)
                {
                    processed++;
                    OnProgressChanged((processed * 100) / total);

                    if (!revitLookup.TryGetValue(excelRow.ElementId, out var revitRow))
                    {
                        // Element no longer exists in Revit
                        continue;
                    }

                    // Find parameters that changed in Excel
                    var changedParams = new Dictionary<string, string>();

                    foreach (var param in _config.TrackedParameters.Where(p => !p.IsReadOnly))
                    {
                        var excelValue = excelRow.Values.TryGetValue(param.Name, out var ev) ? ev : "";
                        var revitValue = revitRow.Values.TryGetValue(param.Name, out var rv) ? rv : "";

                        if (excelValue != revitValue)
                        {
                            changedParams[param.Name] = excelValue;

                            summary.Changes.Add(new TrackerChange
                            {
                                Timestamp = DateTime.Now,
                                Source = "Excel",
                                ElementId = excelRow.ElementId,
                                Category = excelRow.Category,
                                ParameterName = param.Name,
                                OldValue = revitValue,
                                NewValue = excelValue,
                                User = Environment.UserName
                            });
                        }
                    }

                    // Update Revit element if there are changes
                    if (changedParams.Any())
                    {
                        if (_revitCollector.UpdateElement(excelRow.ElementId, changedParams, out var error))
                        {
                            summary.RowsUpdatedInRevit++;
                        }
                        else if (!string.IsNullOrEmpty(error))
                        {
                            summary.Errors.Add(error);
                        }
                    }
                }

                OnStatusChanged($"Updated {summary.RowsUpdatedInRevit} elements in Revit.");
            }
            catch (Exception ex)
            {
                summary.Errors.Add($"Import error: {ex.Message}");
                OnStatusChanged($"Error: {ex.Message}");
            }

            stopwatch.Stop();
            summary.Duration = stopwatch.Elapsed;

            return summary;
        }

        /// <summary>
        /// Sync Excel data to ACC (Excel → ACC)
        /// </summary>
        public async Task<SyncSummary> SyncToAccAsync()
        {
            var stopwatch = Stopwatch.StartNew();
            var summary = new SyncSummary();

            try
            {
                OnStatusChanged("Reading Excel file...");

                // Read from Excel
                var excelRows = _excelService.ReadFromExcel(_config.ExcelFilePath, out var readErrors);
                summary.Errors.AddRange(readErrors);

                if (!excelRows.Any())
                {
                    OnStatusChanged("No data found in Excel.");
                    return summary;
                }

                // Filter to rows that need ACC sync
                var rowsToSync = excelRows
                    .Where(r => r.Values.Any(v =>
                        _config.TrackedParameters.Any(p => p.SyncToAcc && p.Name == v.Key)))
                    .ToList();

                OnStatusChanged($"Syncing {rowsToSync.Count} rows to ACC...");

                // Sync to ACC
                var accSummary = await _accService.SyncToAccAsync(rowsToSync);

                summary.IssuesCreatedInAcc = accSummary.IssuesCreatedInAcc;
                summary.IssuesUpdatedInAcc = accSummary.IssuesUpdatedInAcc;
                summary.Errors.AddRange(accSummary.Errors);

                OnStatusChanged($"Created {summary.IssuesCreatedInAcc} issues, updated {summary.IssuesUpdatedInAcc} issues.");
            }
            catch (Exception ex)
            {
                summary.Errors.Add($"ACC sync error: {ex.Message}");
                OnStatusChanged($"Error: {ex.Message}");
            }

            stopwatch.Stop();
            summary.Duration = stopwatch.Elapsed;

            return summary;
        }

        /// <summary>
        /// Full bidirectional sync: Revit → Excel → ACC
        /// </summary>
        public async Task<SyncSummary> FullSyncAsync()
        {
            var stopwatch = Stopwatch.StartNew();
            var summary = new SyncSummary();

            // Step 1: Export Revit to Excel
            OnStatusChanged("Step 1/3: Exporting Revit to Excel...");
            var exportSummary = ExportToExcel();
            MergeSummary(summary, exportSummary);

            // Step 2: (Optional) Import Excel changes to Revit
            // This would require a transaction, so it's handled separately

            // Step 3: Sync to ACC
            if (_config.Acc.CreateIssues && !string.IsNullOrEmpty(_config.Acc.ProjectId))
            {
                OnStatusChanged("Step 2/3: Syncing to ACC...");
                var accSummary = await SyncToAccAsync();
                MergeSummary(summary, accSummary);
            }

            OnStatusChanged("Sync complete!");

            stopwatch.Stop();
            summary.Duration = stopwatch.Elapsed;

            return summary;
        }

        /// <summary>
        /// Test ACC connection
        /// </summary>
        public async Task<bool> TestAccConnectionAsync()
        {
            OnStatusChanged("Testing ACC connection...");

            var success = await _accService.AuthenticateAsync();
            if (success)
            {
                OnStatusChanged("ACC connection successful!");
            }
            else
            {
                OnStatusChanged("ACC connection failed. Check credentials.");
            }

            return success;
        }

        /// <summary>
        /// Get available ACC hubs
        /// </summary>
        public async Task<List<AccHub>> GetAccHubsAsync()
        {
            return await _accService.GetHubsAsync();
        }

        /// <summary>
        /// Get available ACC projects
        /// </summary>
        public async Task<List<AccProject>> GetAccProjectsAsync(string hubId)
        {
            return await _accService.GetProjectsAsync(hubId);
        }

        /// <summary>
        /// Get available issue types
        /// </summary>
        public async Task<List<AccIssueType>> GetAccIssueTypesAsync()
        {
            return await _accService.GetIssueTypesAsync();
        }

        private void MergeSummary(SyncSummary target, SyncSummary source)
        {
            target.RowsReadFromRevit += source.RowsReadFromRevit;
            target.RowsCreatedInExcel += source.RowsCreatedInExcel;
            target.RowsUpdatedInExcel += source.RowsUpdatedInExcel;
            target.RowsDeletedFromExcel += source.RowsDeletedFromExcel;
            target.RowsUpdatedInRevit += source.RowsUpdatedInRevit;
            target.IssuesCreatedInAcc += source.IssuesCreatedInAcc;
            target.IssuesUpdatedInAcc += source.IssuesUpdatedInAcc;
            target.Conflicts += source.Conflicts;
            target.Errors.AddRange(source.Errors);
            target.Changes.AddRange(source.Changes);
        }

        protected virtual void OnStatusChanged(string message)
        {
            StatusChanged?.Invoke(this, message);
        }

        protected virtual void OnProgressChanged(int percent)
        {
            ProgressChanged?.Invoke(this, percent);
        }

        public void Dispose()
        {
            _accService?.Dispose();
        }
    }
}
