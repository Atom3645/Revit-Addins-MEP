using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SmartSetup.Models;
using SmartSetup.Services;

namespace SmartSetup.UI
{
    /// <summary>
    /// Main window for batch sheet creation
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly Document _doc;
        private readonly ExcelReaderService _excelReader;
        private readonly ViewFinderService _viewFinder;
        private readonly SheetCreatorService _sheetCreator;
        private readonly ViewAlignmentService _viewAlignment;

        private ObservableCollection<SheetDefinitionViewModel> _sheetDefinitions;
        private List<FamilySymbol> _titleBlocks;
        private List<ViewSheet> _referenceSheets;

        public MainWindow(Document doc)
        {
            InitializeComponent();

            _doc = doc;
            _excelReader = new ExcelReaderService();
            _viewFinder = new ViewFinderService(doc);
            _sheetCreator = new SheetCreatorService(doc);
            _viewAlignment = new ViewAlignmentService(doc);

            _sheetDefinitions = new ObservableCollection<SheetDefinitionViewModel>();
            SheetsDataGrid.ItemsSource = _sheetDefinitions;

            LoadTitleBlocks();
            LoadReferenceSheets();
            UpdateStatus();
        }

        private void LoadTitleBlocks()
        {
            _titleBlocks = _sheetCreator.GetTitleBlocks();

            TitleBlockComboBox.ItemsSource = _titleBlocks
                .Select(tb => $"{tb.FamilyName}: {tb.Name}")
                .ToList();

            if (_titleBlocks.Count > 0)
            {
                TitleBlockComboBox.SelectedIndex = 0;
            }
        }

        private void LoadReferenceSheets()
        {
            _referenceSheets = _viewAlignment.GetSheetsWithViewports();

            var items = new List<string> { "(None - Use Grid Placement)" };
            items.AddRange(_referenceSheets.Select(s => $"{s.SheetNumber} - {s.Name}"));

            ReferenceSheetComboBox.ItemsSource = items;
            ReferenceSheetComboBox.SelectedIndex = 0;
        }

        private void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Excel Files (*.xlsx;*.xls)|*.xlsx;*.xls|CSV Files (*.csv)|*.csv|All Files (*.*)|*.*",
                Title = "Import Sheet List from Excel"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                try
                {
                    var sheets = _excelReader.ReadFromExcel(openFileDialog.FileName, out var errors);

                    if (errors.Count > 0)
                    {
                        MessageBox.Show(
                            string.Join("\n", errors),
                            "Import Warnings",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }

                    if (sheets.Count > 0)
                    {
                        // Ask to replace or append
                        if (_sheetDefinitions.Count > 0)
                        {
                            var result = MessageBox.Show(
                                $"Imported {sheets.Count} sheets. Replace existing list or append?",
                                "Import",
                                MessageBoxButton.YesNoCancel,
                                MessageBoxImage.Question);

                            if (result == MessageBoxResult.Yes)
                            {
                                _sheetDefinitions.Clear();
                            }
                            else if (result == MessageBoxResult.Cancel)
                            {
                                return;
                            }
                        }

                        foreach (var sheet in sheets)
                        {
                            // Check if sheet already exists in Revit
                            sheet.AlreadyExists = _sheetCreator.SheetExists(sheet.SheetNumber);
                            if (sheet.AlreadyExists)
                            {
                                sheet.Status = "Already exists";
                                sheet.Skip = true;
                            }

                            _sheetDefinitions.Add(new SheetDefinitionViewModel(sheet));
                        }

                        UpdateStatus();
                    }
                    else
                    {
                        MessageBox.Show(
                            "No valid sheet data found in the file.",
                            "Import",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        $"Error importing file:\n{ex.Message}",
                        "Import Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        private void PreviewButton_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Excel Files (*.xlsx;*.xls)|*.xlsx;*.xls|All Files (*.*)|*.*",
                Title = "Select Excel File to Preview"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                try
                {
                    var previewDialog = new ExcelPreviewDialog(_doc, openFileDialog.FileName)
                    {
                        Owner = this
                    };

                    if (previewDialog.ShowDialog() == true && previewDialog.SelectedSheets.Count > 0)
                    {
                        // Ask to replace or append if there's existing data
                        if (_sheetDefinitions.Count > 0)
                        {
                            var result = MessageBox.Show(
                                $"Import {previewDialog.SelectedSheets.Count} selected sheets. Replace existing list or append?",
                                "Import",
                                MessageBoxButton.YesNoCancel,
                                MessageBoxImage.Question);

                            if (result == MessageBoxResult.Yes)
                            {
                                _sheetDefinitions.Clear();
                            }
                            else if (result == MessageBoxResult.Cancel)
                            {
                                return;
                            }
                        }

                        foreach (var sheet in previewDialog.SelectedSheets)
                        {
                            _sheetDefinitions.Add(new SheetDefinitionViewModel(sheet));
                        }

                        UpdateStatus();

                        MessageBox.Show(
                            $"Imported {previewDialog.SelectedSheets.Count} sheet(s) from preview.",
                            "Import Complete",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        $"Error opening preview:\n{ex.Message}",
                        "Preview Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        private void AddRowButton_Click(object sender, RoutedEventArgs e)
        {
            _sheetDefinitions.Add(new SheetDefinitionViewModel(new SheetDefinition()));
            UpdateStatus();
        }

        private void RemoveRowButton_Click(object sender, RoutedEventArgs e)
        {
            if (SheetsDataGrid.SelectedItem is SheetDefinitionViewModel selected)
            {
                _sheetDefinitions.Remove(selected);
                UpdateStatus();
            }
            else
            {
                MessageBox.Show("Please select a row to remove.", "No Selection", MessageBoxButton.OK);
            }
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            if (_sheetDefinitions.Count > 0)
            {
                var result = MessageBox.Show(
                    "Clear all sheet definitions?",
                    "Confirm Clear",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    _sheetDefinitions.Clear();
                    UpdateStatus();
                }
            }
        }

        private void AutoMatchButton_Click(object sender, RoutedEventArgs e)
        {
            if (_sheetDefinitions.Count == 0)
            {
                MessageBox.Show("No sheets to match. Import or add sheets first.", "No Sheets", MessageBoxButton.OK);
                return;
            }

            int matchedCount = 0;

            foreach (var sheetVm in _sheetDefinitions)
            {
                if (sheetVm.Skip || sheetVm.AlreadyExists)
                    continue;

                var matches = _viewFinder.FindMatchingViews(sheetVm.Definition, true);
                sheetVm.Definition.MatchedViews = matches;

                // Auto-select high confidence matches
                var selectedViews = matches.Where(m => m.IsSelected).ToList();
                if (selectedViews.Count > 0)
                {
                    matchedCount++;
                }

                sheetVm.RefreshViewsDescription();
            }

            MessageBox.Show(
                $"Found view matches for {matchedCount} of {_sheetDefinitions.Count} sheets.\n\n" +
                "Click 'Select...' on each row to review and modify matches.",
                "Auto-Match Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            UpdateStatus();
        }

        private void CreateViewsButton_Click(object sender, RoutedEventArgs e)
        {
            if (_sheetDefinitions.Count == 0)
            {
                MessageBox.Show("No sheets defined. Import or add sheets first.", "No Sheets", MessageBoxButton.OK);
                return;
            }

            // Find sheets that need views (no views matched or selected)
            var sheetsNeedingViews = _sheetDefinitions
                .Where(s => !s.Skip && !s.AlreadyExists)
                .Where(s => !s.Definition.MatchedViews.Any(v => v.IsSelected))
                .Select(s => s.Definition)
                .ToList();

            if (sheetsNeedingViews.Count == 0)
            {
                // Ask if they want to create views for all sheets anyway
                var result = MessageBox.Show(
                    "All sheets already have views matched.\n\n" +
                    "Do you want to create additional views for all sheets anyway?",
                    "Create Views",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    sheetsNeedingViews = _sheetDefinitions
                        .Where(s => !s.Skip && !s.AlreadyExists)
                        .Select(s => s.Definition)
                        .ToList();
                }
                else
                {
                    return;
                }
            }

            // Show view creation dialog
            var dialog = new ViewCreationDialog(_doc, sheetsNeedingViews)
            {
                Owner = this
            };

            if (dialog.ShowDialog() == true && dialog.CreatedViews.Count > 0)
            {
                // Refresh view finder cache
                _viewFinder.RefreshCache();

                // Update the UI
                foreach (var sheetVm in _sheetDefinitions)
                {
                    sheetVm.RefreshViewsDescription();
                }

                UpdateStatus();
            }
        }

        private void ViewMakerButton_Click(object sender, RoutedEventArgs e)
        {
            // Open the View Maker dialog
            var dialog = new ViewMakerWindow(_doc)
            {
                Owner = this
            };

            dialog.ShowDialog();

            // Refresh view finder cache after creating views
            _viewFinder.RefreshCache();

            // Re-run auto-match for sheets that don't have views selected
            foreach (var sheetVm in _sheetDefinitions.Where(s => !s.Skip && !s.AlreadyExists))
            {
                if (!sheetVm.Definition.MatchedViews.Any(v => v.IsSelected))
                {
                    var matches = _viewFinder.FindMatchingViews(sheetVm.Definition, true);
                    sheetVm.Definition.MatchedViews = matches;
                    sheetVm.RefreshViewsDescription();
                }
            }

            UpdateStatus();
        }

        private void SelectViewsButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var sheetVm = button?.DataContext as SheetDefinitionViewModel;

            if (sheetVm == null)
                return;

            // If no matches yet, run auto-match for this sheet
            if (sheetVm.Definition.MatchedViews.Count == 0)
            {
                var matches = _viewFinder.FindMatchingViews(sheetVm.Definition, true);
                sheetVm.Definition.MatchedViews = matches;
            }

            // Show view selection dialog
            var dialog = new ViewSelectionDialog(
                _doc,
                sheetVm.Definition,
                _viewFinder.GetAllPlaceableViews())
            {
                Owner = this
            };

            if (dialog.ShowDialog() == true)
            {
                sheetVm.RefreshViewsDescription();
            }
        }

        private void ExportTemplateButton_Click(object sender, RoutedEventArgs e)
        {
            var saveFileDialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                Title = "Save Template",
                FileName = "SheetList_Template.xlsx"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    _excelReader.CreateTemplateFile(saveFileDialog.FileName);
                    MessageBox.Show(
                        "Template exported successfully.",
                        "Export Complete",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        $"Error exporting template:\n{ex.Message}",
                        "Export Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        private void CreateButton_Click(object sender, RoutedEventArgs e)
        {
            // Validate
            var validSheets = _sheetDefinitions
                .Where(s => !s.Skip && !s.AlreadyExists && !string.IsNullOrWhiteSpace(s.SheetNumber))
                .ToList();

            if (validSheets.Count == 0)
            {
                MessageBox.Show(
                    "No valid sheets to create. Please add sheets with sheet numbers.",
                    "No Sheets",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (TitleBlockComboBox.SelectedIndex < 0)
            {
                MessageBox.Show(
                    "Please select a title block.",
                    "No Title Block",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var confirm = MessageBox.Show(
                $"Create {validSheets.Count} sheet(s)?",
                "Confirm Creation",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
                return;

            try
            {
                // Get selected title block
                var titleBlock = _titleBlocks[TitleBlockComboBox.SelectedIndex];

                // Get placement info from reference sheet (if selected)
                List<ViewPlacementInfo> placementInfo = null;
                if (ReferenceSheetComboBox.SelectedIndex > 0)
                {
                    var refSheet = _referenceSheets[ReferenceSheetComboBox.SelectedIndex - 1];
                    placementInfo = _viewAlignment.GetPlacementFromReferenceSheet(refSheet.Id);
                }

                // Create placement settings
                var settings = new PlacementSettings();

                // Create sheets with transaction
                using (var trans = new Transaction(_doc, "Create Sheets"))
                {
                    trans.Start();

                    var definitions = validSheets.Select(vm => vm.Definition).ToList();
                    var result = _sheetCreator.CreateSheets(
                        definitions,
                        titleBlock.Id,
                        placementInfo,
                        settings);

                    trans.Commit();

                    // Update status in UI
                    foreach (var vm in validSheets)
                    {
                        vm.RefreshStatus();
                    }

                    // Show result
                    var message = result.Summary;
                    if (result.Errors.Count > 0)
                    {
                        message += "\n\nErrors:\n" + string.Join("\n", result.Errors.Take(5));
                        if (result.Errors.Count > 5)
                            message += $"\n... and {result.Errors.Count - 5} more";
                    }

                    MessageBox.Show(
                        message,
                        "Sheet Creation Complete",
                        MessageBoxButton.OK,
                        result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);

                    if (result.SheetsCreated > 0)
                    {
                        DialogResult = true;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Error creating sheets:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void UpdateStatus()
        {
            var total = _sheetDefinitions.Count;
            var toCreate = _sheetDefinitions.Count(s => !s.Skip && !s.AlreadyExists);
            var withViews = _sheetDefinitions.Count(s =>
                !s.Skip && !s.AlreadyExists &&
                s.Definition.MatchedViews.Any(v => v.IsSelected));

            StatusText.Text = $"{total} sheet(s) listed, {toCreate} to create, {withViews} with views matched";
        }
    }

    /// <summary>
    /// ViewModel wrapper for SheetDefinition with INotifyPropertyChanged
    /// </summary>
    public class SheetDefinitionViewModel : INotifyPropertyChanged
    {
        public SheetDefinition Definition { get; }

        public SheetDefinitionViewModel(SheetDefinition definition)
        {
            Definition = definition;
        }

        public bool Skip
        {
            get => Definition.Skip;
            set
            {
                Definition.Skip = value;
                OnPropertyChanged(nameof(Skip));
            }
        }

        public string SheetNumber
        {
            get => Definition.SheetNumber;
            set
            {
                Definition.SheetNumber = value;
                OnPropertyChanged(nameof(SheetNumber));
            }
        }

        public string SheetName
        {
            get => Definition.SheetName;
            set
            {
                Definition.SheetName = value;
                // Update keywords when name changes
                var reader = new ExcelReaderService();
                Definition.Keywords = reader.ExtractKeywords(value, Definition.SheetNumber);
                OnPropertyChanged(nameof(SheetName));
            }
        }

        public bool AlreadyExists => Definition.AlreadyExists;

        public string ViewsDescription
        {
            get
            {
                var selected = Definition.MatchedViews.Count(v => v.IsSelected);
                return selected > 0 ? $"{selected} view(s)" : "<None>";
            }
        }

        public string Status => Definition.Status;

        public void RefreshViewsDescription()
        {
            OnPropertyChanged(nameof(ViewsDescription));
        }

        public void RefreshStatus()
        {
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(AlreadyExists));
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
