using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using SmartSetup.Models;

namespace SmartSetup.Services
{
    /// <summary>
    /// Service for reading sheet definitions from Excel files
    /// </summary>
    public class ExcelReaderService
    {
        // Common keywords to extract from sheet names for view matching
        private static readonly string[] ViewKeywords = new[]
        {
            "FLOOR", "PLAN", "CEILING", "RCP", "REFLECTED", "SECTION", "ELEVATION",
            "DETAIL", "SCHEDULE", "LEGEND", "3D", "ISOMETRIC", "SITE", "ROOF",
            "FOUNDATION", "STRUCTURAL", "MECHANICAL", "ELECTRICAL", "PLUMBING",
            "FIRE", "HVAC", "LIGHTING", "POWER", "LEVEL", "BASEMENT", "GROUND",
            "FIRST", "SECOND", "THIRD", "FOURTH", "FIFTH", "MEZZANINE", "PENTHOUSE",
            "TYPICAL", "ENLARGED", "PARTIAL", "OVERALL", "GENERAL", "NOTES",
            "NORTH", "SOUTH", "EAST", "WEST", "INTERIOR", "EXTERIOR"
        };

        /// <summary>
        /// Read sheet definitions from an Excel file
        /// </summary>
        /// <param name="filePath">Path to Excel file</param>
        /// <param name="errors">List to collect error messages</param>
        /// <returns>List of sheet definitions</returns>
        public List<SheetDefinition> ReadFromExcel(string filePath, out List<string> errors)
        {
            errors = new List<string>();
            var sheets = new List<SheetDefinition>();

            if (!File.Exists(filePath))
            {
                errors.Add($"File not found: {filePath}");
                return sheets;
            }

            try
            {
                using (var workbook = new XLWorkbook(filePath))
                {
                    // Get the first worksheet (or one named "Sheets")
                    IXLWorksheet worksheet = null;

                    if (workbook.Worksheets.TryGetWorksheet("Sheets", out var sheetsWs))
                    {
                        worksheet = sheetsWs;
                    }
                    else if (workbook.Worksheets.TryGetWorksheet("Sheet List", out var sheetListWs))
                    {
                        worksheet = sheetListWs;
                    }
                    else
                    {
                        worksheet = workbook.Worksheets.First();
                    }

                    // Find column indices from header row
                    var columnMap = BuildColumnMap(worksheet, errors);

                    if (!columnMap.ContainsKey("SheetNumber"))
                    {
                        errors.Add("Could not find a 'Sheet Number' column in the Excel file. " +
                                   "Expected column headers: 'Sheet Number', 'Sheet #', '#', or 'Number'");
                        return sheets;
                    }

                    // Read data rows
                    var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

                    for (int row = 2; row <= lastRow; row++)
                    {
                        var sheetDef = ReadSheetRow(worksheet, row, columnMap, errors);
                        if (sheetDef != null)
                        {
                            sheets.Add(sheetDef);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add($"Error reading Excel file: {ex.Message}");
            }

            return sheets;
        }

        /// <summary>
        /// Build a map of column purposes to column indices
        /// </summary>
        private Dictionary<string, int> BuildColumnMap(IXLWorksheet worksheet, List<string> errors)
        {
            var columnMap = new Dictionary<string, int>();
            var lastCol = worksheet.LastColumnUsed()?.ColumnNumber() ?? 1;

            for (int col = 1; col <= lastCol; col++)
            {
                var header = worksheet.Cell(1, col).GetString()?.Trim().ToLowerInvariant() ?? "";

                // Sheet Number column
                if (header.Contains("number") || header == "sheet#" || header == "sheet #" ||
                    header == "#" || header == "no" || header == "no.")
                {
                    if (!columnMap.ContainsKey("SheetNumber"))
                        columnMap["SheetNumber"] = col;
                }
                // Sheet Name column
                else if (header.Contains("name") || header == "title" || header == "sheet name" ||
                         header == "sheet title" || header == "description")
                {
                    if (!columnMap.ContainsKey("SheetName"))
                        columnMap["SheetName"] = col;
                }
                // View Name column (explicit view to place)
                else if (header == "view" || header == "view name" || header == "views")
                {
                    if (!columnMap.ContainsKey("ViewName"))
                        columnMap["ViewName"] = col;
                }
                // Title Block column
                else if (header.Contains("titleblock") || header.Contains("title block") ||
                         header == "tb" || header == "border")
                {
                    if (!columnMap.ContainsKey("TitleBlock"))
                        columnMap["TitleBlock"] = col;
                }
            }

            return columnMap;
        }

        /// <summary>
        /// Read a single sheet definition from a row
        /// </summary>
        private SheetDefinition ReadSheetRow(IXLWorksheet worksheet, int row,
            Dictionary<string, int> columnMap, List<string> errors)
        {
            // Get sheet number (required)
            var sheetNumber = worksheet.Cell(row, columnMap["SheetNumber"]).GetString()?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(sheetNumber))
            {
                return null; // Skip empty rows
            }

            var sheetDef = new SheetDefinition
            {
                SheetNumber = sheetNumber,
                ExcelRow = row
            };

            // Get sheet name
            if (columnMap.TryGetValue("SheetName", out int nameCol))
            {
                sheetDef.SheetName = worksheet.Cell(row, nameCol).GetString()?.Trim() ?? "";
            }

            // Get explicit view name if provided
            if (columnMap.TryGetValue("ViewName", out int viewCol))
            {
                sheetDef.ViewName = worksheet.Cell(row, viewCol).GetString()?.Trim() ?? "";
            }

            // Get title block if provided
            if (columnMap.TryGetValue("TitleBlock", out int tbCol))
            {
                sheetDef.TitleBlockName = worksheet.Cell(row, tbCol).GetString()?.Trim() ?? "";
            }

            // Extract keywords from sheet name for view matching
            sheetDef.Keywords = ExtractKeywords(sheetDef.SheetName, sheetDef.SheetNumber);

            return sheetDef;
        }

        /// <summary>
        /// Extract keywords from sheet name and number for view matching
        /// </summary>
        public List<string> ExtractKeywords(string sheetName, string sheetNumber)
        {
            var keywords = new List<string>();

            if (string.IsNullOrWhiteSpace(sheetName))
                return keywords;

            // Normalize the sheet name
            var normalized = sheetName.ToUpperInvariant();

            // Extract level/floor numbers (e.g., "LEVEL 1", "FLOOR 2", "L01")
            var levelMatch = Regex.Match(normalized, @"(?:LEVEL|FLOOR|L|LVL)\s*(\d+)");
            if (levelMatch.Success)
            {
                keywords.Add($"LEVEL {levelMatch.Groups[1].Value}");
                keywords.Add($"L{levelMatch.Groups[1].Value}");
            }

            // Extract discipline from sheet number prefix (e.g., A-101 = Architectural)
            var disciplinePrefix = ExtractDisciplineFromSheetNumber(sheetNumber);
            if (!string.IsNullOrEmpty(disciplinePrefix))
            {
                keywords.Add(disciplinePrefix);
            }

            // Find matching keywords in the sheet name
            foreach (var keyword in ViewKeywords)
            {
                if (normalized.Contains(keyword))
                {
                    keywords.Add(keyword);
                }
            }

            // Also add significant words from the sheet name
            var words = Regex.Split(normalized, @"[\s\-_,]+")
                .Where(w => w.Length >= 3 && !IsCommonWord(w))
                .ToList();

            foreach (var word in words)
            {
                if (!keywords.Contains(word))
                {
                    keywords.Add(word);
                }
            }

            return keywords.Distinct().ToList();
        }

        /// <summary>
        /// Extract discipline hint from sheet number prefix
        /// </summary>
        private string ExtractDisciplineFromSheetNumber(string sheetNumber)
        {
            if (string.IsNullOrWhiteSpace(sheetNumber))
                return null;

            var prefix = Regex.Match(sheetNumber.ToUpperInvariant(), @"^([A-Z]+)");
            if (!prefix.Success)
                return null;

            switch (prefix.Groups[1].Value)
            {
                case "A": return "ARCHITECTURAL";
                case "S": return "STRUCTURAL";
                case "M": return "MECHANICAL";
                case "E": return "ELECTRICAL";
                case "P": return "PLUMBING";
                case "FP": return "FIRE PROTECTION";
                case "L": return "LANDSCAPE";
                case "C": return "CIVIL";
                case "I": return "INTERIOR";
                case "G": return "GENERAL";
                default: return null;
            }
        }

        /// <summary>
        /// Check if a word is too common to be useful as a keyword
        /// </summary>
        private bool IsCommonWord(string word)
        {
            var common = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "THE", "AND", "FOR", "NEW", "ALL", "SEE", "REF", "TYP", "SIM"
            };
            return common.Contains(word);
        }

        /// <summary>
        /// Create a sample Excel template file
        /// </summary>
        public void CreateTemplateFile(string filePath)
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Sheets");

                // Headers
                worksheet.Cell(1, 1).Value = "Sheet Number";
                worksheet.Cell(1, 2).Value = "Sheet Name";
                worksheet.Cell(1, 3).Value = "View Name";
                worksheet.Cell(1, 4).Value = "Title Block";

                // Style headers
                var headerRange = worksheet.Range(1, 1, 1, 4);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#2F5496");
                headerRange.Style.Font.FontColor = XLColor.White;

                // Sample data
                worksheet.Cell(2, 1).Value = "A-101";
                worksheet.Cell(2, 2).Value = "GROUND FLOOR PLAN";
                worksheet.Cell(2, 3).Value = "";
                worksheet.Cell(2, 4).Value = "";

                worksheet.Cell(3, 1).Value = "A-102";
                worksheet.Cell(3, 2).Value = "FIRST FLOOR PLAN";

                worksheet.Cell(4, 1).Value = "A-201";
                worksheet.Cell(4, 2).Value = "BUILDING ELEVATIONS";

                worksheet.Cell(5, 1).Value = "A-301";
                worksheet.Cell(5, 2).Value = "BUILDING SECTIONS";

                // Auto-fit columns
                worksheet.Columns().AdjustToContents();

                workbook.SaveAs(filePath);
            }
        }
    }
}
