using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using BatchExporter.AccTracker.Models;

namespace BatchExporter.AccTracker.Services
{
    /// <summary>
    /// Handles Excel file operations for the tracker
    /// </summary>
    public class ExcelService
    {
        private readonly TrackerConfig _config;

        // Column styling
        private const string HeaderColor = "#2F5496";  // Dark blue
        private const string ReadOnlyColor = "#E7E6E6"; // Light gray
        private const string ChangedColor = "#FFF2CC";  // Light yellow
        private const string ConflictColor = "#F4B183"; // Orange
        private const string NewRowColor = "#C6EFCE";   // Light green

        public ExcelService(TrackerConfig config)
        {
            _config = config;
        }

        /// <summary>
        /// Export Revit data to a new or existing Excel file
        /// </summary>
        public SyncSummary ExportToExcel(List<TrackerRow> rows, string filePath)
        {
            var summary = new SyncSummary();
            summary.RowsReadFromRevit = rows.Count;

            try
            {
                XLWorkbook workbook;
                bool isNewFile = !File.Exists(filePath);

                if (isNewFile)
                {
                    workbook = new XLWorkbook();
                }
                else
                {
                    workbook = new XLWorkbook(filePath);
                }

                // Group rows by category
                var grouped = rows.GroupBy(r => r.Category);

                foreach (var group in grouped)
                {
                    var categoryName = group.Key;
                    var sheetName = GetSheetName(categoryName);
                    var categoryRows = group.ToList();

                    IXLWorksheet sheet;
                    if (workbook.Worksheets.TryGetWorksheet(sheetName, out sheet))
                    {
                        // Update existing sheet
                        UpdateSheet(sheet, categoryRows, summary);
                    }
                    else
                    {
                        // Create new sheet
                        sheet = workbook.Worksheets.Add(sheetName);
                        CreateSheet(sheet, categoryRows);
                        summary.RowsCreatedInExcel += categoryRows.Count;
                    }
                }

                // Create or update changelog sheet if enabled
                if (_config.Sync.LogChanges && summary.Changes.Any())
                {
                    UpdateChangeLog(workbook, summary.Changes);
                }

                workbook.Save();
                workbook.Dispose();
            }
            catch (Exception ex)
            {
                summary.Errors.Add($"Excel error: {ex.Message}");
            }

            return summary;
        }

        /// <summary>
        /// Read data from Excel file for syncing back to Revit/ACC
        /// </summary>
        public List<TrackerRow> ReadFromExcel(string filePath, out List<string> errors)
        {
            errors = new List<string>();
            var rows = new List<TrackerRow>();

            if (!File.Exists(filePath))
            {
                errors.Add($"File not found: {filePath}");
                return rows;
            }

            try
            {
                using (var workbook = new XLWorkbook(filePath))
                {
                    foreach (var categoryName in _config.TrackedCategories)
                    {
                        var sheetName = GetSheetName(categoryName);
                        if (!workbook.Worksheets.TryGetWorksheet(sheetName, out var sheet))
                            continue;

                        var categoryRows = ReadSheet(sheet, categoryName, errors);
                        rows.AddRange(categoryRows);
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add($"Error reading Excel: {ex.Message}");
            }

            return rows;
        }

        /// <summary>
        /// Create a new sheet with headers and data
        /// </summary>
        private void CreateSheet(IXLWorksheet sheet, List<TrackerRow> rows)
        {
            if (!rows.Any()) return;

            var columns = BuildColumnList();
            var headerRow = 1;

            // Create headers
            for (int i = 0; i < columns.Count; i++)
            {
                var cell = sheet.Cell(headerRow, i + 1);
                cell.Value = columns[i].Header;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(HeaderColor);
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }

            // Add data rows
            var dataRow = 2;
            foreach (var row in rows)
            {
                WriteRow(sheet, dataRow, columns, row, false);
                dataRow++;
            }

            // Auto-fit columns
            sheet.Columns().AdjustToContents();

            // Freeze header row
            sheet.SheetView.FreezeRows(1);

            // Add filter
            if (rows.Any())
            {
                var range = sheet.Range(1, 1, dataRow - 1, columns.Count);
                range.SetAutoFilter();
            }
        }

        /// <summary>
        /// Update existing sheet with new data
        /// </summary>
        private void UpdateSheet(IXLWorksheet sheet, List<TrackerRow> rows, SyncSummary summary)
        {
            var columns = BuildColumnList();

            // Find ElementId column
            var elementIdCol = columns.FindIndex(c => c.Header == "ElementId") + 1;
            if (elementIdCol == 0)
            {
                summary.Errors.Add($"Sheet {sheet.Name} missing ElementId column");
                return;
            }

            // Build lookup of existing rows by ElementId
            var existingRows = new Dictionary<int, int>(); // ElementId -> Excel row number
            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;

            for (int row = 2; row <= lastRow; row++)
            {
                var cellValue = sheet.Cell(row, elementIdCol).GetString();
                if (int.TryParse(cellValue, out var elemId))
                {
                    existingRows[elemId] = row;
                }
            }

            // Process each Revit row
            foreach (var row in rows)
            {
                if (existingRows.TryGetValue(row.ElementId, out var excelRow))
                {
                    // Update existing row - check for changes
                    var hasChanges = UpdateRow(sheet, excelRow, columns, row, summary);
                    if (hasChanges)
                    {
                        summary.RowsUpdatedInExcel++;
                    }
                    existingRows.Remove(row.ElementId);
                }
                else
                {
                    // Add new row
                    lastRow++;
                    WriteRow(sheet, lastRow, columns, row, true);
                    summary.RowsCreatedInExcel++;
                }
            }

            // Mark deleted rows (elements no longer in Revit)
            foreach (var deletedRow in existingRows.Values)
            {
                // Don't delete - just mark with strikethrough
                var range = sheet.Row(deletedRow).AsRange();
                range.Style.Font.Strikethrough = true;
                range.Style.Font.FontColor = XLColor.Gray;
                summary.RowsDeletedFromExcel++;
            }
        }

        /// <summary>
        /// Write a single row
        /// </summary>
        private void WriteRow(IXLWorksheet sheet, int rowNum, List<ColumnDef> columns, TrackerRow row, bool isNew)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                var col = columns[i];
                var cell = sheet.Cell(rowNum, i + 1);

                string value = "";
                if (col.SourceProperty != null)
                {
                    value = col.SourceProperty(row);
                }
                else if (col.ParameterName != null && row.Values.ContainsKey(col.ParameterName))
                {
                    value = row.Values[col.ParameterName];
                }

                cell.SetValue(value);

                // Style read-only columns
                if (col.IsReadOnly)
                {
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml(ReadOnlyColor);
                    cell.Style.Protection.Locked = true;
                }

                // Highlight new rows
                if (isNew && _config.Sync.HighlightChanges)
                {
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml(NewRowColor);
                }
            }
        }

        /// <summary>
        /// Update a row and detect changes
        /// </summary>
        private bool UpdateRow(IXLWorksheet sheet, int rowNum, List<ColumnDef> columns, TrackerRow row, SyncSummary summary)
        {
            var hasChanges = false;

            for (int i = 0; i < columns.Count; i++)
            {
                var col = columns[i];
                if (col.IsReadOnly && col.SourceProperty == null) continue; // Skip read-only except system columns

                var cell = sheet.Cell(rowNum, i + 1);
                var oldValue = cell.GetString();

                string newValue = "";
                if (col.SourceProperty != null)
                {
                    newValue = col.SourceProperty(row);
                }
                else if (col.ParameterName != null && row.Values.ContainsKey(col.ParameterName))
                {
                    newValue = row.Values[col.ParameterName];
                }

                if (oldValue != newValue)
                {
                    // For read-only columns from Revit, just update
                    if (col.IsReadOnly)
                    {
                        cell.SetValue(newValue);
                        hasChanges = true;
                    }
                    else
                    {
                        // For editable columns, this might be a conflict
                        // For now, Revit wins - but log the change
                        summary.Changes.Add(new TrackerChange
                        {
                            Timestamp = DateTime.Now,
                            Source = "Revit",
                            ElementId = row.ElementId,
                            Category = row.Category,
                            ParameterName = col.Header,
                            OldValue = oldValue,
                            NewValue = newValue,
                            User = Environment.UserName
                        });

                        cell.SetValue(newValue);

                        if (_config.Sync.HighlightChanges)
                        {
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(ChangedColor);
                        }

                        hasChanges = true;
                    }
                }
            }

            return hasChanges;
        }

        /// <summary>
        /// Read all rows from a sheet
        /// </summary>
        private List<TrackerRow> ReadSheet(IXLWorksheet sheet, string category, List<string> errors)
        {
            var rows = new List<TrackerRow>();
            var columns = BuildColumnList();

            // Build column index map from header row
            var headerRow = sheet.Row(1);
            var columnMap = new Dictionary<string, int>(); // Header -> column index

            for (int col = 1; col <= sheet.LastColumnUsed()?.ColumnNumber(); col++)
            {
                var header = sheet.Cell(1, col).GetString();
                if (!string.IsNullOrEmpty(header))
                {
                    columnMap[header] = col;
                }
            }

            // Find required columns
            if (!columnMap.ContainsKey("ElementId"))
            {
                errors.Add($"Sheet {sheet.Name} missing ElementId column");
                return rows;
            }

            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;

            for (int rowNum = 2; rowNum <= lastRow; rowNum++)
            {
                var row = sheet.Row(rowNum);

                // Skip struck-through rows (deleted)
                if (row.Style.Font.Strikethrough) continue;

                var elemIdStr = sheet.Cell(rowNum, columnMap["ElementId"]).GetString();
                if (!int.TryParse(elemIdStr, out var elemId)) continue;

                var trackerRow = new TrackerRow
                {
                    ElementId = elemId,
                    Category = category,
                    LastUpdatedFromExcel = DateTime.Now
                };

                // Read UniqueId if present
                if (columnMap.TryGetValue("UniqueId", out var uidCol))
                {
                    trackerRow.UniqueId = sheet.Cell(rowNum, uidCol).GetString();
                }

                // Read parameter values
                foreach (var param in _config.TrackedParameters)
                {
                    if (columnMap.TryGetValue(param.ExcelColumn, out var paramCol))
                    {
                        var value = sheet.Cell(rowNum, paramCol).GetString();
                        trackerRow.Values[param.Name] = value;
                    }
                }

                rows.Add(trackerRow);
            }

            return rows;
        }

        /// <summary>
        /// Update or create the changelog sheet
        /// </summary>
        private void UpdateChangeLog(XLWorkbook workbook, List<TrackerChange> changes)
        {
            var sheetName = _config.Sync.ChangeLogSheetName;

            IXLWorksheet sheet;
            int nextRow;

            if (workbook.Worksheets.TryGetWorksheet(sheetName, out sheet))
            {
                nextRow = (sheet.LastRowUsed()?.RowNumber() ?? 1) + 1;
            }
            else
            {
                sheet = workbook.Worksheets.Add(sheetName);
                // Create headers
                var headers = new[] { "Timestamp", "Source", "Category", "ElementId", "Parameter", "Old Value", "New Value", "User" };
                for (int i = 0; i < headers.Length; i++)
                {
                    var cell = sheet.Cell(1, i + 1);
                    cell.Value = headers[i];
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml(HeaderColor);
                    cell.Style.Font.FontColor = XLColor.White;
                }
                nextRow = 2;
            }

            // Add changes
            foreach (var change in changes)
            {
                sheet.Cell(nextRow, 1).Value = change.Timestamp.ToString("yyyy-MM-dd HH:mm:ss");
                sheet.Cell(nextRow, 2).Value = change.Source;
                sheet.Cell(nextRow, 3).Value = change.Category;
                sheet.Cell(nextRow, 4).Value = change.ElementId;
                sheet.Cell(nextRow, 5).Value = change.ParameterName;
                sheet.Cell(nextRow, 6).Value = change.OldValue;
                sheet.Cell(nextRow, 7).Value = change.NewValue;
                sheet.Cell(nextRow, 8).Value = change.User;
                nextRow++;
            }

            sheet.Columns().AdjustToContents();
        }

        /// <summary>
        /// Build the list of columns for the Excel sheet
        /// </summary>
        private List<ColumnDef> BuildColumnList()
        {
            var columns = new List<ColumnDef>();

            // System columns first
            if (_config.Sync.IncludeElementId)
            {
                columns.Add(new ColumnDef { Header = "ElementId", IsReadOnly = true, SourceProperty = r => r.ElementId.ToString() });
            }

            if (_config.Sync.IncludeUniqueId)
            {
                columns.Add(new ColumnDef { Header = "UniqueId", IsReadOnly = true, SourceProperty = r => r.UniqueId });
            }

            // Add tracked parameters
            foreach (var param in _config.TrackedParameters)
            {
                columns.Add(new ColumnDef
                {
                    Header = param.ExcelColumn,
                    ParameterName = param.Name,
                    IsReadOnly = param.IsReadOnly,
                    SyncToAcc = param.SyncToAcc
                });
            }

            // Metadata columns
            columns.Add(new ColumnDef { Header = "Last Updated", IsReadOnly = true, SourceProperty = r => r.LastUpdatedFromRevit.ToString("yyyy-MM-dd HH:mm") });

            return columns;
        }

        private string GetSheetName(string categoryName)
        {
            var name = _config.Sync.SheetNamePattern.Replace("{Category}", categoryName);
            // Excel sheet names max 31 chars
            if (name.Length > 31) name = name.Substring(0, 31);
            // Remove invalid characters
            name = new string(name.Where(c => !":\\/?*[]".Contains(c)).ToArray());
            return name;
        }

        /// <summary>
        /// Column definition for Excel export
        /// </summary>
        private class ColumnDef
        {
            public string Header { get; set; }
            public string ParameterName { get; set; }
            public bool IsReadOnly { get; set; }
            public bool SyncToAcc { get; set; }
            public Func<TrackerRow, string> SourceProperty { get; set; }
        }
    }
}
