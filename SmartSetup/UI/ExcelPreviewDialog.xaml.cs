using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ClosedXML.Excel;
using Autodesk.Revit.DB;
using SmartSetup.Models;
using SmartSetup.Services;

namespace SmartSetup.UI
{
    /// <summary>
    /// Dialog for previewing Excel file and selecting specific rows to import
    /// </summary>
    public partial class ExcelPreviewDialog : Window
    {
        private readonly Document _doc;
        private readonly string _filePath;
        private readonly SheetCreatorService _sheetCreator;
        private readonly ExcelReaderService _excelReader;
        private XLWorkbook _workbook;
        private ObservableCollection<ExcelPreviewRow> _previewRows;
        private List<string> _worksheetNames;

        /// <summary>
        /// The selected sheet definitions to import
        /// </summary>
        public List<SheetDefinition> SelectedSheets { get; private set; }

        public ExcelPreviewDialog(Document doc, string filePath)
        {
            InitializeComponent();

            _doc = doc;
            _filePath = filePath;
            _sheetCreator = new SheetCreatorService(doc);
            _excelReader = new ExcelReaderService();
            _previewRows = new ObservableCollection<ExcelPreviewRow>();
            SelectedSheets = new List<SheetDefinition>();

            FilePathText.Text = Path.GetFileName(filePath);
            PreviewDataGrid.ItemsSource = _previewRows;

            LoadWorkbook();
        }

        private void LoadWorkbook()
        {
            try
            {
                _workbook = new XLWorkbook(_filePath);
                _worksheetNames = _workbook.Worksheets.Select(ws => ws.Name).ToList();

                WorksheetComboBox.ItemsSource = _worksheetNames;

                // Try to find a sheet named "Sheets" or "Sheet List", else use first
                var defaultSheet = _worksheetNames.FirstOrDefault(n =>
                    n.Equals("Sheets", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Sheet List", StringComparison.OrdinalIgnoreCase))
                    ?? _worksheetNames.FirstOrDefault();

                if (defaultSheet != null)
                {
                    WorksheetComboBox.SelectedItem = defaultSheet;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading Excel file:\n{ex.Message}",
                    "Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void WorksheetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (WorksheetComboBox.SelectedItem == null)
                return;

            LoadWorksheet(WorksheetComboBox.SelectedItem.ToString());
        }

        private void LoadWorksheet(string worksheetName)
        {
            _previewRows.Clear();

            try
            {
                var worksheet = _workbook.Worksheet(worksheetName);

                // Build column map from header row
                var columnMap = BuildColumnMap(worksheet);

                if (!columnMap.ContainsKey("SheetNumber"))
                {
                    InfoText.Text = "Warning: Could not find 'Sheet Number' column.";
                    return;
                }

                var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

                for (int row = 2; row <= lastRow; row++)
                {
                    var sheetNumber = GetCellValue(worksheet, row, columnMap, "SheetNumber");

                    if (string.IsNullOrWhiteSpace(sheetNumber))
                        continue;

                    var previewRow = new ExcelPreviewRow
                    {
                        RowNumber = row,
                        SheetNumber = sheetNumber,
                        SheetName = GetCellValue(worksheet, row, columnMap, "SheetName"),
                        ViewName = GetCellValue(worksheet, row, columnMap, "ViewName"),
                        TitleBlockName = GetCellValue(worksheet, row, columnMap, "TitleBlock"),
                        IsSelected = true // Default to selected
                    };

                    // Check if sheet already exists in Revit
                    if (_sheetCreator.SheetExists(sheetNumber))
                    {
                        previewRow.Status = "Exists";
                        previewRow.IsSelected = false; // Don't select existing sheets by default
                    }
                    else
                    {
                        previewRow.Status = "Ready";
                    }

                    previewRow.PropertyChanged += PreviewRow_PropertyChanged;
                    _previewRows.Add(previewRow);
                }

                UpdateCounts();
                InfoText.Text = "";
            }
            catch (Exception ex)
            {
                InfoText.Text = $"Error reading worksheet: {ex.Message}";
            }
        }

        private Dictionary<string, int> BuildColumnMap(IXLWorksheet worksheet)
        {
            var columnMap = new Dictionary<string, int>();
            var lastCol = worksheet.LastColumnUsed()?.ColumnNumber() ?? 1;

            for (int col = 1; col <= lastCol; col++)
            {
                var header = worksheet.Cell(1, col).GetString()?.Trim().ToLowerInvariant() ?? "";

                if (header.Contains("number") || header == "sheet#" || header == "sheet #" ||
                    header == "#" || header == "no" || header == "no.")
                {
                    if (!columnMap.ContainsKey("SheetNumber"))
                        columnMap["SheetNumber"] = col;
                }
                else if (header.Contains("name") || header == "title" || header == "sheet name" ||
                         header == "sheet title" || header == "description")
                {
                    if (!columnMap.ContainsKey("SheetName"))
                        columnMap["SheetName"] = col;
                }
                else if (header == "view" || header == "view name" || header == "views")
                {
                    if (!columnMap.ContainsKey("ViewName"))
                        columnMap["ViewName"] = col;
                }
                else if (header.Contains("titleblock") || header.Contains("title block") ||
                         header == "tb" || header == "border")
                {
                    if (!columnMap.ContainsKey("TitleBlock"))
                        columnMap["TitleBlock"] = col;
                }
            }

            return columnMap;
        }

        private string GetCellValue(IXLWorksheet worksheet, int row, Dictionary<string, int> columnMap, string key)
        {
            if (!columnMap.TryGetValue(key, out int col))
                return "";

            return worksheet.Cell(row, col).GetString()?.Trim() ?? "";
        }

        private void PreviewRow_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ExcelPreviewRow.IsSelected))
            {
                UpdateCounts();
            }
        }

        private void UpdateCounts()
        {
            var total = _previewRows.Count;
            var selected = _previewRows.Count(r => r.IsSelected);
            var existing = _previewRows.Count(r => r.Status == "Exists");

            RowCountText.Text = $"{total} rows found, {existing} already exist in model";
            SelectionCountText.Text = $"{selected} selected for import";
        }

        private void SelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var row in _previewRows)
            {
                row.IsSelected = true;
            }
        }

        private void SelectNoneButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var row in _previewRows)
            {
                row.IsSelected = false;
            }
        }

        private void SelectNewOnlyButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var row in _previewRows)
            {
                row.IsSelected = row.Status != "Exists";
            }
        }

        private void InvertSelectionButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var row in _previewRows)
            {
                row.IsSelected = !row.IsSelected;
            }
        }

        private void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            var selectedRows = _previewRows.Where(r => r.IsSelected).ToList();

            if (selectedRows.Count == 0)
            {
                MessageBox.Show("No rows selected for import.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Convert to SheetDefinitions
            SelectedSheets = selectedRows.Select(row =>
            {
                var def = new SheetDefinition
                {
                    SheetNumber = row.SheetNumber,
                    SheetName = row.SheetName,
                    ViewName = row.ViewName,
                    TitleBlockName = row.TitleBlockName,
                    ExcelRow = row.RowNumber,
                    AlreadyExists = row.Status == "Exists"
                };

                // Extract keywords
                def.Keywords = _excelReader.ExtractKeywords(def.SheetName, def.SheetNumber);

                if (def.AlreadyExists)
                {
                    def.Status = "Already exists";
                    def.Skip = true;
                }

                return def;
            }).ToList();

            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _workbook?.Dispose();
        }
    }

    /// <summary>
    /// Row item for Excel preview
    /// </summary>
    public class ExcelPreviewRow : INotifyPropertyChanged
    {
        private bool _isSelected;

        public int RowNumber { get; set; }
        public string SheetNumber { get; set; } = "";
        public string SheetName { get; set; } = "";
        public string ViewName { get; set; } = "";
        public string TitleBlockName { get; set; } = "";
        public string Status { get; set; } = "";

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged(nameof(IsSelected));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
