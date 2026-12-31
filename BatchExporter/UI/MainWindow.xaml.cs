using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using BatchExporter.Models;
using BatchExporter.Services;
using Newtonsoft.Json;
using System.IO;

namespace BatchExporter.UI
{
    public partial class MainWindow : Window
    {
        private readonly Document _doc;
        private readonly ViewService _viewService;
        private readonly ExportSettings _settings;
        private readonly ProfileManager _profileManager;
        private ObservableCollection<ViewSheetItem> _allSheets;
        private ObservableCollection<ViewSheetItem> _allViews;
        private ObservableCollection<ViewSheetItem> _currentItems;
        private ObservableCollection<ExportPreviewItem> _exportPreviewItems;
        private CancellationTokenSource _cancellationTokenSource;
        private bool _isExporting;
        private bool _isLoadingProfile;
        private Dictionary<string, List<ElementId>> _sheetSets;
        private string _sheetSetsFilePath;

        public MainWindow(Document doc)
        {
            InitializeComponent();

            _doc = doc;
            _viewService = new ViewService(doc);
            _settings = ExportSettings.Load();
            _profileManager = new ProfileManager();
            _sheetSets = new Dictionary<string, List<ElementId>>();
            _sheetSetsFilePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "BatchExporter", "sheetsets.json");

            InitializeUI();
            LoadViewsAndSheets();
            LoadSheetSets();
            LoadProfiles();
            UpdateNavigationButtons();
        }

        private void InitializeUI()
        {
            OutputFolderBox.Text = _settings.OutputFolder;
            UpdateFilterOptions();
            UpdateNamingPreview();
            LoadFormatIcons();
        }

        private void LoadFormatIcons()
        {
            try
            {
                // Get the add-in folder path
                var assembly = System.Reflection.Assembly.GetExecutingAssembly();
                var addinFolder = System.IO.Path.GetDirectoryName(assembly.Location);
                var iconsFolder = System.IO.Path.Combine(addinFolder, "Resources", "Formats");

                // Load each format icon
                PdfIcon.Source = LoadIconFromFile(System.IO.Path.Combine(iconsFolder, "PDF", "PDF_64.png"));
                DwgIcon.Source = LoadIconFromFile(System.IO.Path.Combine(iconsFolder, "DWG", "DWG_64.png"));
                DgnIcon.Source = LoadIconFromFile(System.IO.Path.Combine(iconsFolder, "DGN", "DGN_64.png"));
                DwfIcon.Source = LoadIconFromFile(System.IO.Path.Combine(iconsFolder, "DWF", "DWF_64.png"));
                NwcIcon.Source = LoadIconFromFile(System.IO.Path.Combine(iconsFolder, "NWC", "NWC_64.png"));
                IfcIcon.Source = LoadIconFromFile(System.IO.Path.Combine(iconsFolder, "IFC", "IFC_64.png"));
                ImgIcon.Source = LoadIconFromFile(System.IO.Path.Combine(iconsFolder, "IMG", "IMG_64.png"));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading icons: {ex.Message}");
            }
        }

        private System.Windows.Media.Imaging.BitmapImage LoadIconFromFile(string path)
        {
            if (!System.IO.File.Exists(path)) return null;

            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        private void LoadViewsAndSheets()
        {
            try
            {
                _allSheets = new ObservableCollection<ViewSheetItem>();
                _allViews = null; // Lazy load views only when needed

                // OPTIMIZATION: Get ALL titleblocks in ONE collector call, then build a lookup
                var titleBlocksBySheet = new Dictionary<ElementId, FamilyInstance>();
                var allTitleBlocks = new FilteredElementCollector(_doc)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .OfClass(typeof(FamilyInstance))
                    .Cast<FamilyInstance>()
                    .ToList();

                foreach (var tb in allTitleBlocks)
                {
                    var ownerViewId = tb.OwnerViewId;
                    if (ownerViewId != null && ownerViewId != ElementId.InvalidElementId)
                    {
                        titleBlocksBySheet[ownerViewId] = tb;
                    }
                }

                // Load sheets - now much faster since we already have all titleblocks
                foreach (var sheet in _viewService.GetAllSheets())
                {
                    // Get sheet size from pre-loaded titleblocks
                    if (titleBlocksBySheet.TryGetValue(sheet.Id, out var titleBlock))
                    {
                        var widthParam = titleBlock.get_Parameter(BuiltInParameter.SHEET_WIDTH);
                        var heightParam = titleBlock.get_Parameter(BuiltInParameter.SHEET_HEIGHT);
                        if (widthParam != null && heightParam != null)
                        {
                            double widthMm = widthParam.AsDouble() * 304.8;
                            double heightMm = heightParam.AsDouble() * 304.8;
                            sheet.SheetSize = GetPaperSizeName(widthMm, heightMm);
                        }
                    }
                    _allSheets.Add(sheet);
                }

                // Show sheets by default (views loaded lazily when user switches)
                _currentItems = new ObservableCollection<ViewSheetItem>(_allSheets);
                ViewDataGrid.ItemsSource = _currentItems;

                UpdateSelectionCount();
                StatusText.Text = $"Loaded {_allSheets.Count} sheets";
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error loading views: {ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadViewsIfNeeded()
        {
            if (_allViews != null) return; // Already loaded

            _allViews = new ObservableCollection<ViewSheetItem>();
            foreach (var view in _viewService.GetAllViews())
            {
                _allViews.Add(view);
            }
            StatusText.Text = $"Loaded {_allSheets.Count} sheets and {_allViews.Count} views";
        }

        private string GetPaperSizeName(double widthMm, double heightMm)
        {
            // Normalize dimensions for comparison
            double w = Math.Min(widthMm, heightMm);
            double h = Math.Max(widthMm, heightMm);

            // ISO A series (with tolerance)
            if (IsApproxSize(w, h, 841, 1189, 50)) return "A0";
            if (IsApproxSize(w, h, 594, 841, 50)) return "A1";
            if (IsApproxSize(w, h, 420, 594, 30)) return "A2";
            if (IsApproxSize(w, h, 297, 420, 20)) return "A3";
            if (IsApproxSize(w, h, 210, 297, 15)) return "A4";

            // ISO B series
            if (IsApproxSize(w, h, 1000, 1414, 50)) return "B0";
            if (IsApproxSize(w, h, 707, 1000, 50)) return "B1";
            if (IsApproxSize(w, h, 500, 707, 30)) return "B2";
            if (IsApproxSize(w, h, 353, 500, 20)) return "B3";

            // ANSI sizes (US)
            if (IsApproxSize(w, h, 216, 279, 15)) return "ANSI A";
            if (IsApproxSize(w, h, 279, 432, 20)) return "ANSI B";
            if (IsApproxSize(w, h, 432, 559, 25)) return "ANSI C";
            if (IsApproxSize(w, h, 559, 864, 30)) return "ANSI D";
            if (IsApproxSize(w, h, 864, 1118, 50)) return "ANSI E";

            // Arch sizes (US Architectural)
            if (IsApproxSize(w, h, 229, 305, 15)) return "Arch A";
            if (IsApproxSize(w, h, 305, 457, 20)) return "Arch B";
            if (IsApproxSize(w, h, 457, 610, 25)) return "Arch C";
            if (IsApproxSize(w, h, 610, 914, 30)) return "Arch D";
            if (IsApproxSize(w, h, 914, 1219, 50)) return "Arch E";
            if (IsApproxSize(w, h, 762, 1067, 40)) return "Arch E1";

            // Show in ProSheets format: PS_WIDTHxHEIGHT (like DiRoots)
            return $"PS_{widthMm:F0}x{heightMm:F0}";
        }

        private bool IsApproxSize(double w, double h, double targetW, double targetH, double tolerance = 10)
        {
            return (Math.Abs(w - targetW) < tolerance && Math.Abs(h - targetH) < tolerance) ||
                   (Math.Abs(w - targetH) < tolerance && Math.Abs(h - targetW) < tolerance);
        }

        private void LoadSheetSets()
        {
            try
            {
                // First, load from Revit's native ViewSheetSet collection
                var revitSheetSets = new FilteredElementCollector(_doc)
                    .OfClass(typeof(ViewSheetSet))
                    .Cast<ViewSheetSet>()
                    .Where(s => !string.IsNullOrEmpty(s.Name))
                    .ToList();

                foreach (var revitSet in revitSheetSets)
                {
                    if (!_sheetSets.ContainsKey(revitSet.Name))
                    {
                        // Get sheets from the Revit ViewSheetSet
                        var sheetIds = new List<ElementId>();
                        foreach (Autodesk.Revit.DB.View view in revitSet.Views)
                        {
                            if (view is ViewSheet)
                            {
                                sheetIds.Add(view.Id);
                            }
                        }
                        if (sheetIds.Any())
                        {
                            _sheetSets[revitSet.Name] = sheetIds;
                        }
                    }
                }

                // Then load from local cache file (for backward compatibility)
                if (File.Exists(_sheetSetsFilePath))
                {
                    var json = File.ReadAllText(_sheetSetsFilePath);
                    var data = JsonConvert.DeserializeObject<Dictionary<string, List<long>>>(json);
                    if (data != null)
                    {
                        foreach (var kvp in data)
                        {
                            if (!_sheetSets.ContainsKey(kvp.Key))
                            {
                                _sheetSets[kvp.Key] = kvp.Value.Select(id => new ElementId(id)).ToList();
                            }
                        }
                    }
                }

                // Add all sets to combo
                foreach (var setName in _sheetSets.Keys.OrderBy(n => n))
                {
                    SheetSetCombo.Items.Add(new ComboBoxItem { Content = setName });
                }
            }
            catch { }
        }

        private void SaveSheetSetsToFile()
        {
            try
            {
                var directory = Path.GetDirectoryName(_sheetSetsFilePath);
                if (!Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                var data = _sheetSets.ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value.Select(id => id.Value).ToList()
                );
                var json = JsonConvert.SerializeObject(data, Formatting.Indented);
                File.WriteAllText(_sheetSetsFilePath, json);
            }
            catch { }
        }

        #region Profile Management

        private void LoadProfiles()
        {
            ProfileCombo.Items.Clear();
            ProfileCombo.Items.Add(new ComboBoxItem { Content = "(Custom)" });

            foreach (var profileName in _profileManager.ProfileNames.OrderBy(n => n))
            {
                ProfileCombo.Items.Add(new ComboBoxItem { Content = profileName });
            }

            ProfileCombo.SelectedIndex = 0;
        }

        private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingProfile || ProfileCombo.SelectedIndex <= 0) return;

            var selectedItem = ProfileCombo.SelectedItem as ComboBoxItem;
            if (selectedItem == null) return;

            var profileName = selectedItem.Content.ToString();
            var profile = _profileManager.GetProfile(profileName);

            if (profile != null)
            {
                _isLoadingProfile = true;
                try
                {
                    ApplyProfileToUI(profile);
                }
                finally
                {
                    _isLoadingProfile = false;
                }
            }
        }

        private void SaveProfile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new InputDialog("Save Profile", "Enter a name for this profile:");
            dialog.Owner = this;

            if (dialog.ShowDialog() == true)
            {
                var profileName = dialog.ResponseText;
                if (string.IsNullOrWhiteSpace(profileName)) return;

                // Create profile from current UI settings
                UpdateSettingsFromUI();
                var profile = _profileManager.CreateFromSettings(profileName, _settings);
                _profileManager.SaveProfile(profile);

                LoadProfiles();

                // Select the new profile
                for (int i = 0; i < ProfileCombo.Items.Count; i++)
                {
                    var item = ProfileCombo.Items[i] as ComboBoxItem;
                    if (item?.Content.ToString() == profileName)
                    {
                        ProfileCombo.SelectedIndex = i;
                        break;
                    }
                }

                System.Windows.MessageBox.Show($"Profile '{profileName}' saved successfully.",
                    "Profile Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            if (ProfileCombo.SelectedIndex <= 0)
            {
                System.Windows.MessageBox.Show("Please select a profile to delete.",
                    "No Profile Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selectedItem = ProfileCombo.SelectedItem as ComboBoxItem;
            if (selectedItem == null) return;

            var profileName = selectedItem.Content.ToString();
            var result = System.Windows.MessageBox.Show(
                $"Delete profile '{profileName}'?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _profileManager.DeleteProfile(profileName);
                LoadProfiles();
            }
        }

        private void ApplyProfileToUI(ExportProfile profile)
        {
            // Apply format selections
            PdfToggle.IsChecked = profile.SelectedFormats.HasFlag(ExportFormat.PDF);
            DwgToggle.IsChecked = profile.SelectedFormats.HasFlag(ExportFormat.DWG);
            DgnToggle.IsChecked = profile.SelectedFormats.HasFlag(ExportFormat.DGN);
            DwfToggle.IsChecked = profile.SelectedFormats.HasFlag(ExportFormat.DWF);
            NwcToggle.IsChecked = profile.SelectedFormats.HasFlag(ExportFormat.NWC);
            IfcToggle.IsChecked = profile.SelectedFormats.HasFlag(ExportFormat.IFC);
            ImgToggle.IsChecked = profile.SelectedFormats.HasFlag(ExportFormat.PNG) ||
                                   profile.SelectedFormats.HasFlag(ExportFormat.JPG);

            // Apply naming rule
            NamingRuleCombo.Text = profile.NamingRule;

            // Apply output folder if set
            if (!string.IsNullOrEmpty(profile.OutputFolder))
            {
                OutputFolderBox.Text = profile.OutputFolder;
            }

            // Apply organization (using radio buttons now)
            if (profile.Organization == OutputOrganization.ByFormat)
            {
                SubfolderRadio.IsChecked = true;
            }
            else
            {
                FlatFolderRadio.IsChecked = true;
            }

            // Apply format-specific settings
            if (profile.Pdf != null)
            {
                PdfCombineFiles.IsChecked = profile.Pdf.CombineIntoSingleFile;
                PdfHideScopeBoxes.IsChecked = profile.Pdf.HideScopeBoxes;
                PdfHideRefPlanes.IsChecked = profile.Pdf.HideReferencePlanes;
                PdfHideCropBoundaries.IsChecked = profile.Pdf.HideCropBoundaries;
            }

            UpdateFormatSettingsTabs();
            UpdateNamingPreview();
        }

        #endregion

        #region Selection Tab Events

        private void ViewTypeRadio_Changed(object sender, RoutedEventArgs e)
        {
            if (_allSheets == null) return;

            // Update filter options based on selection
            UpdateFilterOptions();

            if (SheetsRadio.IsChecked == true)
            {
                _currentItems = new ObservableCollection<ViewSheetItem>(_allSheets);
            }
            else
            {
                // Lazy load views on first switch
                LoadViewsIfNeeded();
                _currentItems = new ObservableCollection<ViewSheetItem>(_allViews);
            }

            ViewDataGrid.ItemsSource = _currentItems;
            ApplyFilters();
            UpdateSelectionCount();
        }

        private void UpdateFilterOptions()
        {
            if (FilterCombo == null) return;

            FilterCombo.Items.Clear();
            FilterCombo.Items.Add(new ComboBoxItem { Content = "All", IsSelected = true });

            if (SheetsRadio.IsChecked == true)
            {
                // Sheet-specific filters
                FilterCombo.Items.Add(new ComboBoxItem { Content = "By Discipline" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "With Revisions" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "No Revisions" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "A0 Size" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "A1 Size" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "A2 Size" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "A3 Size" });
            }
            else
            {
                // View-specific filters
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Floor Plans" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Ceiling Plans" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Sections" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Elevations" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "3D Views" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Detail Views" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Drafting Views" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Legends" });
                FilterCombo.Items.Add(new ComboBoxItem { Content = "Schedules" });
            }

            FilterCombo.SelectedIndex = 0;
        }

        private void FilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyFilters();
        }

        private void SheetSetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SheetSetCombo.SelectedIndex <= 0) return; // "All Sheets"

            var selectedItem = SheetSetCombo.SelectedItem as ComboBoxItem;
            if (selectedItem == null) return;

            var setName = selectedItem.Content.ToString();
            if (_sheetSets.TryGetValue(setName, out var elementIds))
            {
                // Deselect all first
                foreach (var item in _currentItems)
                    item.IsSelected = false;

                // Select items in the set
                foreach (var item in _currentItems)
                {
                    if (elementIds.Contains(item.Id))
                        item.IsSelected = true;
                }
                UpdateSelectionCount();
            }
        }

        private void SaveSheetSet_Click(object sender, RoutedEventArgs e)
        {
            var selectedSheets = _currentItems.Where(x => x.IsSelected && x.IsSheet).ToList();
            if (!selectedSheets.Any())
            {
                System.Windows.MessageBox.Show("Please select at least one sheet to save as a set.\n(Sheet sets only work with sheets, not views)",
                    "No Sheets Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dialog = new InputDialog("Save Sheet Set", "Enter a name for this sheet set:\n(This will be saved to Revit and available in native Print/Export)");
            if (dialog.ShowDialog() == true)
            {
                var setName = dialog.ResponseText;
                if (string.IsNullOrWhiteSpace(setName)) return;

                try
                {
                    // Save to Revit's native ViewSheetSet
                    SaveToRevitSheetSet(setName, selectedSheets);

                    // Also save to local cache for quick access
                    _sheetSets[setName] = selectedSheets.Select(x => x.Id).ToList();
                    SaveSheetSetsToFile();

                    // Add to combo if not exists
                    bool exists = false;
                    foreach (ComboBoxItem item in SheetSetCombo.Items)
                    {
                        if (item.Content?.ToString() == setName)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        SheetSetCombo.Items.Add(new ComboBoxItem { Content = setName });
                    }

                    System.Windows.MessageBox.Show($"Sheet set '{setName}' saved with {selectedSheets.Count} sheets.\n\nThis set is now available in:\n• Batch Exporter\n• Revit Print → Selected Views/Sheets\n• Revit Export → DWG/PDF",
                        "Sheet Set Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"Error saving sheet set: {ex.Message}",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void SaveToRevitSheetSet(string setName, List<ViewSheetItem> sheets)
        {
            using (Transaction trans = new Transaction(_doc, "Create Sheet Set"))
            {
                trans.Start();

                try
                {
                    // Get the PrintManager to access ViewSheetSetting
                    var printManager = _doc.PrintManager;
                    var viewSheetSetting = printManager.ViewSheetSetting;

                    // Check if a set with this name already exists
                    var existingSettings = new FilteredElementCollector(_doc)
                        .OfClass(typeof(ViewSheetSet))
                        .Cast<ViewSheetSet>()
                        .ToList();

                    ViewSheetSet existingSet = existingSettings.FirstOrDefault(s => s.Name == setName);

                    // Create a ViewSet with our sheets
                    var viewSet = new ViewSet();
                    foreach (var sheetItem in sheets)
                    {
                        var sheet = _doc.GetElement(sheetItem.Id) as ViewSheet;
                        if (sheet != null)
                        {
                            viewSet.Insert(sheet);
                        }
                    }

                    // Set the current view set
                    viewSheetSetting.CurrentViewSheetSet.Views = viewSet;

                    if (existingSet != null)
                    {
                        // Update existing set - delete and recreate
                        viewSheetSetting.CurrentViewSheetSet = existingSet;
                        viewSheetSetting.CurrentViewSheetSet.Views = viewSet;
                        viewSheetSetting.Save();
                    }
                    else
                    {
                        // Save as new set
                        viewSheetSetting.SaveAs(setName);
                    }

                    trans.Commit();
                }
                catch
                {
                    trans.RollBack();
                    throw;
                }
            }
        }

        private void DeleteSheetSet_Click(object sender, RoutedEventArgs e)
        {
            if (SheetSetCombo.SelectedIndex <= 0) return;

            var selectedItem = SheetSetCombo.SelectedItem as ComboBoxItem;
            if (selectedItem == null) return;

            var setName = selectedItem.Content.ToString();
            var result = System.Windows.MessageBox.Show($"Delete sheet set '{setName}'?\n\nThis will also remove it from Revit's native sheet sets.",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    // Delete from Revit's native ViewSheetSet
                    DeleteRevitSheetSet(setName);

                    // Delete from local cache
                    _sheetSets.Remove(setName);
                    SaveSheetSetsToFile();
                    SheetSetCombo.Items.Remove(selectedItem);
                    SheetSetCombo.SelectedIndex = 0;
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"Error deleting sheet set: {ex.Message}",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void DeleteRevitSheetSet(string setName)
        {
            var existingSet = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSheetSet))
                .Cast<ViewSheetSet>()
                .FirstOrDefault(s => s.Name == setName);

            if (existingSet != null)
            {
                using (Transaction trans = new Transaction(_doc, "Delete Sheet Set"))
                {
                    trans.Start();
                    try
                    {
                        _doc.Delete(existingSet.Id);
                        trans.Commit();
                    }
                    catch
                    {
                        trans.RollBack();
                        throw;
                    }
                }
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplyFilters();
        }

        private void ApplyFilters()
        {
            if (_allSheets == null) return;

            // Get source - lazy load views if switching to views
            ObservableCollection<ViewSheetItem> source;
            if (SheetsRadio.IsChecked == true)
            {
                source = _allSheets;
            }
            else
            {
                LoadViewsIfNeeded();
                source = _allViews;
            }
            if (source == null) return;

            var searchText = SearchBox.Text?.ToLowerInvariant() ?? "";
            var filterIndex = FilterCombo?.SelectedIndex ?? 0;

            var filtered = source.Where(item =>
            {
                // Fuzzy search - all words must be present in name OR number (any order)
                if (!string.IsNullOrEmpty(searchText))
                {
                    var searchWords = searchText.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    var nameAndNumber = ((item.Name ?? "") + " " + (item.Number ?? "")).ToLowerInvariant();
                    if (!searchWords.All(word => nameAndNumber.Contains(word)))
                        return false;
                }

                // Apply filter combo selection
                if (filterIndex > 0)
                {
                    var filterItem = FilterCombo.Items[filterIndex] as ComboBoxItem;
                    var filterText = filterItem?.Content.ToString() ?? "";

                    if (SheetsRadio.IsChecked == true)
                    {
                        // Sheet filters
                        switch (filterText)
                        {
                            case "With Revisions":
                                return !string.IsNullOrEmpty(item.Revision);
                            case "No Revisions":
                                return string.IsNullOrEmpty(item.Revision);
                            case "A0 Size":
                                return item.SheetSize == "A0";
                            case "A1 Size":
                                return item.SheetSize == "A1";
                            case "A2 Size":
                                return item.SheetSize == "A2";
                            case "A3 Size":
                                return item.SheetSize == "A3";
                        }
                    }
                    else
                    {
                        // View filters
                        switch (filterText)
                        {
                            case "Floor Plans":
                                return item.ViewTypeName == "FloorPlan";
                            case "Ceiling Plans":
                                return item.ViewTypeName == "CeilingPlan";
                            case "Sections":
                                return item.ViewTypeName == "Section";
                            case "Elevations":
                                return item.ViewTypeName == "Elevation";
                            case "3D Views":
                                return item.ViewTypeName == "ThreeD";
                            case "Detail Views":
                                return item.ViewTypeName == "Detail";
                            case "Drafting Views":
                                return item.ViewTypeName == "DraftingView";
                            case "Legends":
                                return item.ViewTypeName == "Legend";
                            case "Schedules":
                                return item.ViewTypeName == "Schedule";
                        }
                    }
                }

                return true;
            });

            _currentItems = new ObservableCollection<ViewSheetItem>(filtered);
            ViewDataGrid.ItemsSource = _currentItems;
            UpdateSelectionCount();
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _currentItems)
                item.IsSelected = true;
            UpdateSelectionCount();
        }

        private void SelectNone_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _currentItems)
                item.IsSelected = false;
            UpdateSelectionCount();
        }

        private void InvertSelection_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _currentItems)
                item.IsSelected = !item.IsSelected;
            UpdateSelectionCount();
        }

        private void CustomFileName_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new CustomFileNameDialog(_doc);
            dialog.Owner = this;

            if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.ResultNamingRule))
            {
                // Apply the naming rule to selected items
                var selectedItems = _currentItems.Where(x => x.IsSelected).ToList();

                if (selectedItems.Any())
                {
                    foreach (var item in selectedItems)
                    {
                        // Build custom file name from rule
                        item.CustomFileName = BuildFileNameFromRule(dialog.ResultNamingRule, item);
                    }
                    ViewDataGrid.Items.Refresh();
                }
                else
                {
                    // Also update the naming rule combo for future exports
                    NamingRuleCombo.Text = dialog.ResultNamingRule;
                    UpdateNamingPreview();
                }
            }
        }

        private string BuildFileNameFromRule(string rule, ViewSheetItem item)
        {
            var result = rule
                .Replace("{SheetNumber}", item.Number ?? "")
                .Replace("{SheetName}", item.Name ?? "")
                .Replace("{ViewName}", item.Name ?? "")
                .Replace("{Revision}", item.Revision ?? "")
                .Replace("{ViewType}", item.ViewTypeName ?? "")
                .Replace("{ViewScale}", item.ViewScale ?? "")
                .Replace("{DetailLevel}", item.DetailLevel ?? "")
                .Replace("{Discipline}", item.Discipline ?? "")
                .Replace("{Phase}", "");

            // Project info
            try
            {
                var projectInfo = _doc.ProjectInformation;
                if (projectInfo != null)
                {
                    result = result
                        .Replace("{ProjectName}", projectInfo.Name ?? "")
                        .Replace("{ProjectNumber}", projectInfo.Number ?? "")
                        .Replace("{ClientName}", projectInfo.ClientName ?? "")
                        .Replace("{BuildingName}", projectInfo.BuildingName ?? "")
                        .Replace("{Address}", projectInfo.Address ?? "")
                        .Replace("{Author}", projectInfo.Author ?? "");
                }
            }
            catch { }

            // Date/time
            result = result
                .Replace("{Date}", DateTime.Now.ToString("yyyy-MM-dd"))
                .Replace("{Time}", DateTime.Now.ToString("HH-mm"));

            return result;
        }

        private void ViewDataGrid_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Get the clicked element
            var element = e.OriginalSource as FrameworkElement;
            if (element == null) return;

            // Find the DataGridRow
            DataGridRow row = null;
            var current = element;
            while (current != null && row == null)
            {
                row = current as DataGridRow;
                current = System.Windows.Media.VisualTreeHelper.GetParent(current) as FrameworkElement;
            }

            if (row != null)
            {
                var item = row.Item as ViewSheetItem;
                if (item != null)
                {
                    // Check if clicking on the Custom File Name column (allow editing)
                    var cell = GetDataGridCell(element);
                    if (cell != null && cell.Column?.Header?.ToString() == "Custom File Name")
                    {
                        return; // Allow normal editing behavior
                    }

                    // Toggle selection - single click does both select and tick
                    item.IsSelected = !item.IsSelected;
                    UpdateSelectionCount();
                    UpdateHeaderCheckbox();
                    e.Handled = true;
                }
            }
        }

        private System.Windows.Controls.DataGridCell GetDataGridCell(FrameworkElement element)
        {
            var current = element;
            while (current != null)
            {
                if (current is System.Windows.Controls.DataGridCell cell)
                    return cell;
                current = System.Windows.Media.VisualTreeHelper.GetParent(current) as FrameworkElement;
            }
            return null;
        }

        private void SelectAllCheckBox_Click(object sender, RoutedEventArgs e)
        {
            var checkbox = sender as System.Windows.Controls.CheckBox;
            if (checkbox == null) return;

            bool selectAll = checkbox.IsChecked == true;
            foreach (var item in _currentItems)
            {
                item.IsSelected = selectAll;
            }
            UpdateSelectionCount();
        }

        private void UpdateHeaderCheckbox()
        {
            // Find the header checkbox and update its state
            var headerCheckbox = FindVisualChild<System.Windows.Controls.CheckBox>(ViewDataGrid, "SelectAllCheckBox");
            if (headerCheckbox != null)
            {
                int selectedCount = _currentItems.Count(x => x.IsSelected);
                if (selectedCount == 0)
                    headerCheckbox.IsChecked = false;
                else if (selectedCount == _currentItems.Count)
                    headerCheckbox.IsChecked = true;
                else
                    headerCheckbox.IsChecked = null; // Indeterminate
            }
        }

        private T FindVisualChild<T>(DependencyObject parent, string name) where T : FrameworkElement
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T element && element.Name == name)
                    return element;

                var result = FindVisualChild<T>(child, name);
                if (result != null)
                    return result;
            }
            return null;
        }

        private void UpdateSelectionCount()
        {
            var allItems = SheetsRadio?.IsChecked == true ? _allSheets : _allViews;
            int count = allItems?.Count(x => x.IsSelected) ?? 0;
            int total = allItems?.Count ?? 0;
            SelectionCount.Text = $"{count} of {total} items selected";
        }

        #endregion

        #region Format Tab Events

        private void FormatToggle_Changed(object sender, RoutedEventArgs e)
        {
            UpdateFormatSettingsTabs();
        }

        private void UpdateFormatSettingsTabs()
        {
            // Guard against calls during XAML initialization
            if (FormatSettingsTabs == null || PdfToggle == null) return;

            // Show/hide settings tabs based on selected formats
            if (PdfSettingsTab != null) PdfSettingsTab.Visibility = PdfToggle.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            if (DwgSettingsTab != null) DwgSettingsTab.Visibility = DwgToggle.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            if (DgnSettingsTab != null) DgnSettingsTab.Visibility = DgnToggle.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            if (DwfSettingsTab != null) DwfSettingsTab.Visibility = DwfToggle.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            if (NwcSettingsTab != null) NwcSettingsTab.Visibility = NwcToggle.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            if (IfcSettingsTab != null) IfcSettingsTab.Visibility = IfcToggle.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            if (ImgSettingsTab != null) ImgSettingsTab.Visibility = ImgToggle.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

            // Select first visible tab
            foreach (TabItem tab in FormatSettingsTabs.Items)
            {
                if (tab.Visibility == System.Windows.Visibility.Visible)
                {
                    FormatSettingsTabs.SelectedItem = tab;
                    break;
                }
            }
        }

        #endregion

        #region Create Tab Events

        private void BrowseFolder_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select output folder";
                dialog.SelectedPath = OutputFolderBox.Text;

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    OutputFolderBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void NamingRuleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateNamingPreview();
        }

        private void InsertParameter_Click(object sender, RoutedEventArgs e)
        {
            // Open the custom file name dialog for more comprehensive parameter selection
            var dialog = new CustomFileNameDialog(_doc);
            dialog.Owner = this;

            if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.ResultNamingRule))
            {
                NamingRuleCombo.Text = dialog.ResultNamingRule;
                UpdateNamingPreview();
            }
        }

        private void UpdateNamingPreview()
        {
            if (NamingPreview == null || NamingRuleCombo == null) return;

            var rule = NamingRuleCombo.Text ?? "{SheetNumber} - {SheetName}";
            var preview = rule
                .Replace("{SheetNumber}", "P24127-9EG-ZZZ-GF-M")
                .Replace("{SheetName}", "GROUND FLOOR WATER SUPPLY LAYOUT")
                .Replace("{ViewName}", "Floor Plan")
                .Replace("{Revision}", "P00")
                .Replace("{ProjectName}", "Project")
                .Replace("{Date}", DateTime.Now.ToString("yyyy-MM-dd"))
                .Replace("{Size}", "A1")
                .Replace("{IssuedBy}", "")
                .Replace("{IssuedTo}", "");

            NamingPreview.Text = $"Preview: {preview}.pdf";
        }

        private void UpdateSummary()
        {
            // Summary is now handled by PopulateExportPreviewGrid()
            PopulateExportPreviewGrid();
        }

        #endregion

        #region Navigation

        private void UpdateNavigationButtons()
        {
            int currentTab = WizardTabs.SelectedIndex;

            BackButton.IsEnabled = currentTab > 0;
            BackButton.Visibility = currentTab > 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

            if (currentTab == 2) // Export tab
            {
                NextButton.Visibility = System.Windows.Visibility.Collapsed;
                ExportButton.Visibility = System.Windows.Visibility.Visible;
                PopulateExportPreviewGrid();
            }
            else
            {
                NextButton.Visibility = System.Windows.Visibility.Visible;
                ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            }

            // Footer status
            var allItems = SheetsRadio?.IsChecked == true ? _allSheets : _allViews;
            int selectedCount = allItems?.Count(x => x.IsSelected) ?? 0;
            FooterStatus.Text = $"{selectedCount} items selected";
        }

        private void PopulateExportPreviewGrid()
        {
            var allItems = SheetsRadio?.IsChecked == true ? _allSheets : _allViews;
            var selectedItems = allItems?.Where(x => x.IsSelected).ToList() ?? new List<ViewSheetItem>();

            // Get selected formats
            var formats = new List<string>();
            if (PdfToggle.IsChecked == true) formats.Add("PDF");
            if (DwgToggle.IsChecked == true) formats.Add("DWG");
            if (DgnToggle.IsChecked == true) formats.Add("DGN");
            if (DwfToggle.IsChecked == true) formats.Add("DWF");
            if (NwcToggle.IsChecked == true) formats.Add("NWC");
            if (IfcToggle.IsChecked == true) formats.Add("IFC");
            if (ImgToggle.IsChecked == true) formats.Add("IMG");

            // Get naming rule
            var namingRule = NamingRuleCombo?.Text ?? "{SheetNumber} - {SheetName}";

            // Create preview items for each selected item and format
            _exportPreviewItems = new ObservableCollection<ExportPreviewItem>();

            foreach (var item in selectedItems)
            {
                foreach (var format in formats)
                {
                    _exportPreviewItems.Add(ExportPreviewItem.FromViewSheetItem(item, format, namingRule));
                }
            }

            ExportPreviewGrid.ItemsSource = _exportPreviewItems;

            // Update summary text
            ExportSummaryText.Text = $"{selectedItems.Count} sheets and 0 views selected. Total: {_exportPreviewItems.Count}";
            ExportProgressText.Text = "Completed 0%";
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (WizardTabs.SelectedIndex > 0)
            {
                WizardTabs.SelectedIndex--;
                UpdateNavigationButtons();
            }
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            // Validate current tab
            if (WizardTabs.SelectedIndex == 0) // Selection tab
            {
                var allItems = SheetsRadio?.IsChecked == true ? _allSheets : _allViews;
                if (allItems == null || !allItems.Any(x => x.IsSelected))
                {
                    System.Windows.MessageBox.Show("Please select at least one item to export.",
                        "No Selection", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            else if (WizardTabs.SelectedIndex == 1) // Format tab
            {
                bool anyFormat = PdfToggle.IsChecked == true || DwgToggle.IsChecked == true ||
                                 DgnToggle.IsChecked == true || DwfToggle.IsChecked == true ||
                                 NwcToggle.IsChecked == true || IfcToggle.IsChecked == true ||
                                 ImgToggle.IsChecked == true;
                if (!anyFormat)
                {
                    System.Windows.MessageBox.Show("Please select at least one export format.",
                        "No Format Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            if (WizardTabs.SelectedIndex < 2)
            {
                WizardTabs.SelectedIndex++;
                UpdateNavigationButtons();
            }
        }

        #endregion

        #region Export

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (_isExporting) return;

            // Validate
            if (_exportPreviewItems == null || !_exportPreviewItems.Any())
            {
                System.Windows.MessageBox.Show("Please select at least one item to export.",
                    "No Selection", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrEmpty(OutputFolderBox.Text))
            {
                System.Windows.MessageBox.Show("Please select an output folder.",
                    "No Output Folder", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Ensure output folder exists
            if (!Directory.Exists(OutputFolderBox.Text))
            {
                try
                {
                    Directory.CreateDirectory(OutputFolderBox.Text);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"Cannot create output folder: {ex.Message}",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            // Update settings from UI
            UpdateSettingsFromUI();
            _settings.Save();

            // Start export
            _isExporting = true;
            _cancellationTokenSource = new CancellationTokenSource();

            // Update UI
            ExportButton.IsEnabled = false;

            try
            {
                // Get selected view items
                var allItems = SheetsRadio?.IsChecked == true ? _allSheets : _allViews;
                var selectedItems = allItems?.Where(x => x.IsSelected).ToList();

                var exportService = new ExportService(_doc);
                int totalCount = _exportPreviewItems.Count;
                int currentCount = 0;

                exportService.ProgressChanged += (s, args) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        currentCount++;
                        int percent = (currentCount * 100) / totalCount;
                        ExportProgressText.Text = $"Completed {percent}%";

                        // Update the specific preview item
                        if (currentCount <= _exportPreviewItems.Count)
                        {
                            var previewItem = _exportPreviewItems[currentCount - 1];
                            previewItem.Progress = 100;
                            previewItem.ProgressText = "Done";
                            previewItem.Status = "Complete";
                        }
                    });
                };

                var summary = exportService.Export(selectedItems, _settings, _cancellationTokenSource.Token);

                // Mark all as complete
                foreach (var item in _exportPreviewItems)
                {
                    item.Progress = 100;
                    item.ProgressText = "Done";
                }
                ExportProgressText.Text = "Completed 100%";

                ShowExportResults(summary);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Export failed: {ex.Message}",
                    "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _isExporting = false;
                ExportButton.IsEnabled = true;
                _cancellationTokenSource?.Dispose();
            }
        }

        private void UpdateSettingsFromUI()
        {
            _settings.OutputFolder = OutputFolderBox.Text;
            _settings.NamingRule = NamingRuleCombo?.Text ?? "{SheetNumber} - {SheetName}";
            _settings.CreateSubfolders = SubfolderRadio?.IsChecked == true;
            _settings.OverwriteExisting = OverwriteCheck?.IsChecked == true;

            // Build format flags
            ExportFormat formats = ExportFormat.None;
            if (PdfToggle.IsChecked == true) formats |= ExportFormat.PDF;
            if (DwgToggle.IsChecked == true) formats |= ExportFormat.DWG;
            if (DgnToggle.IsChecked == true) formats |= ExportFormat.DGN;
            if (DwfToggle.IsChecked == true) formats |= ExportFormat.DWF;
            if (NwcToggle.IsChecked == true) formats |= ExportFormat.NWC;
            if (IfcToggle.IsChecked == true) formats |= ExportFormat.IFC;
            if (ImgToggle.IsChecked == true) formats |= ExportFormat.PNG;

            _settings.SelectedFormats = formats;

            // PDF settings
            _settings.Pdf.CombineIntoSingleFile = PdfCombineFiles.IsChecked == true;
            _settings.Pdf.HideScopeBoxes = PdfHideScopeBoxes.IsChecked == true;
            _settings.Pdf.HideReferencePlanes = PdfHideRefPlanes.IsChecked == true;
            _settings.Pdf.HideCropBoundaries = PdfHideCropBoundaries.IsChecked == true;
            _settings.Pdf.HideUnreferencedViewTags = PdfHideUnrefTags.IsChecked == true;
            _settings.Pdf.RasterQuality = PdfRasterProcessing.IsChecked == true;

            // DWG settings
            _settings.Dwg.DwgVersion = (DwgVersion)DwgVersion.SelectedIndex;
            _settings.Dwg.Unit = (DwgUnit)DwgUnits.SelectedIndex;
            _settings.Dwg.ExportViewsOnSheetsAsXrefs = DwgExportXrefs?.IsChecked == true;
            _settings.Dwg.BindImagesAsOLE = DwgBindImages?.IsChecked == true;
            _settings.Dwg.CleanPcpFiles = DwgCleanPcp?.IsChecked == true;

            // DWF settings
            _settings.Dwf.ExportAsDwfx = DwfFormatDwfx?.IsChecked == true;
            _settings.Dwf.ExportObjectData = DwfExportObjectData?.IsChecked == true;
            _settings.Dwf.ExportRoomsAndAreas = DwfExportAreas?.IsChecked == true;
            _settings.Dwf.MergeViews = DwfMergeViews?.IsChecked == true;
            _settings.Dwf.ImageFormat = DwfImageFormat?.SelectedIndex == 1 ? Models.DwfImageFormat.Lossy : Models.DwfImageFormat.Lossless;
            _settings.Dwf.ImageQuality = (Models.DwfImageQuality)(DwfImageQuality?.SelectedIndex ?? 2);

            // NWC settings - Export Scope
            if (NwcScopeEntireProject?.IsChecked == true) _settings.Nwc.ExportScope = NwcExportScope.EntireProject;
            else if (NwcScopeCurrentView?.IsChecked == true) _settings.Nwc.ExportScope = NwcExportScope.CurrentView;
            else if (NwcScopeSelection?.IsChecked == true) _settings.Nwc.ExportScope = NwcExportScope.Selection;

            if (NwcCoordsShared?.IsChecked == true) _settings.Nwc.Coordinates = NwcCoordinates.Shared;
            else if (NwcCoordsInternal?.IsChecked == true) _settings.Nwc.Coordinates = NwcCoordinates.Internal;

            _settings.Nwc.FacetingFactor = NwcFaceting?.Value ?? 1.0;

            // NWC Convert Options
            _settings.Nwc.ConvertLinks = NwcConvertLinks?.IsChecked == true;
            _settings.Nwc.ConvertLinkedCAD = NwcConvertLinkedCAD?.IsChecked == true;
            _settings.Nwc.ConvertParts = NwcConvertParts?.IsChecked == true;
            _settings.Nwc.ConvertRoomGeometry = NwcConvertRoomGeometry?.IsChecked == true;
            _settings.Nwc.ConvertRoomAsAttribute = NwcConvertRoomAttr?.IsChecked == true;

            // NWC Element Properties
            _settings.Nwc.ExportElementIds = NwcExportElementIds?.IsChecked == true;
            _settings.Nwc.ExportUrls = NwcExportUrls?.IsChecked == true;
            _settings.Nwc.ConvertElementProperties = NwcExportProperties?.IsChecked == true;

            // NWC Options
            _settings.Nwc.DivideFileIntoLevels = NwcDivideByLevels?.IsChecked == true;
            _settings.Nwc.ExportRooms = NwcExportRooms?.IsChecked == true;
            _settings.Nwc.FindMissingMaterials = NwcFindMissing?.IsChecked == true;

            // NWC View Geometry
            _settings.Nwc.UseViewGeometry = NwcUseViewGeometry?.IsChecked == true;
            _settings.Nwc.ExportScopeBoxes = NwcExportScopeBox?.IsChecked == true;
            _settings.Nwc.ExportRefPlanes = NwcExportRefPlanes?.IsChecked == true;

            // IFC settings - Version & File Type
            _settings.Ifc.Version = (IfcVersion)IfcVersion.SelectedIndex;
            _settings.Ifc.FileType = (IfcFileType)IfcFileType.SelectedIndex;
            _settings.Ifc.PhaseToExport = (IfcPhaseExport)IfcPhaseToExport.SelectedIndex;
            _settings.Ifc.SpaceBoundaries = (IfcSpaceBoundaryLevel)IfcSpaceBoundaries.SelectedIndex;

            // IFC General Options
            _settings.Ifc.SplitWallsColumnsByLevel = IfcSplitWallsColumns?.IsChecked == true;
            _settings.Ifc.IncludeSteelElements = IfcIncludeSteelElements?.IsChecked == true;
            _settings.Ifc.ExportBaseQuantities = IfcExportBaseQuantities?.IsChecked == true;
            _settings.Ifc.ExportBoundingBox = IfcExportBoundingBox?.IsChecked == true;
            _settings.Ifc.Export2DPlanViewElements = IfcExport2DPlanViewElements?.IsChecked == true;
            _settings.Ifc.ExportLinkedFilesAsSeparate = IfcExportLinkedFiles?.IsChecked == true;
            _settings.Ifc.ExportOnlyVisibleElements = IfcExportOnlyVisibleElements?.IsChecked == true;
            _settings.Ifc.ExportRoomsIn3DViews = IfcExportRoomsInView?.IsChecked == true;
            _settings.Ifc.ExportPartsAsBuildingElements = IfcExportPartsAsBuildingElements?.IsChecked == true;
            _settings.Ifc.ExportSolidModels = IfcExportSolidModelRep?.IsChecked == true;
            _settings.Ifc.UseActiveViewGeometry = IfcUseActiveViewGeometry?.IsChecked == true;
            _settings.Ifc.UseFamilyTypeNameForIfcType = IfcUseFamilyTypeNameForIfcType?.IsChecked == true;
            _settings.Ifc.UseRevitNameAsEntityName = IfcUseVisibleRevitNameAsEntityName?.IsChecked == true;

            // IFC Coordinates
            if (IfcCoordsShared?.IsChecked == true) _settings.Ifc.CoordinateBase = IfcCoordinateBase.SharedCoordinates;
            else if (IfcCoordsSurveyPoint?.IsChecked == true) _settings.Ifc.CoordinateBase = IfcCoordinateBase.SurveyPoint;
            else if (IfcCoordsProjectBase?.IsChecked == true) _settings.Ifc.CoordinateBase = IfcCoordinateBase.ProjectBasePoint;
            else if (IfcCoordsInternal?.IsChecked == true) _settings.Ifc.CoordinateBase = IfcCoordinateBase.InternalOrigin;

            _settings.Ifc.IncludeSiteElevation = IfcIncludeSiteElevation?.IsChecked == true;

            // IFC Property Sets
            _settings.Ifc.ExportIFCCommonPropertySets = IfcExportIFCCommonPropertySets?.IsChecked == true;
            _settings.Ifc.ExportRevitPropertySets = IfcExportRevitPropertySets?.IsChecked == true;
            _settings.Ifc.ExportSchedulesAsPsets = IfcExportSchedulesAsPsets?.IsChecked == true;
            _settings.Ifc.ExportUserDefinedPsets = IfcExportUserDefinedPsets?.IsChecked == true;
            _settings.Ifc.ExportParameterMappingTable = IfcExportParameterMappingTable?.IsChecked == true;

            // IFC Level of Detail
            _settings.Ifc.LevelOfDetail = (IfcLevelOfDetail)(IfcLevelOfDetail?.SelectedIndex ?? 2);

            // Image settings
            _settings.Image.PixelSize = int.Parse(((ComboBoxItem)ImgPixelSize.SelectedItem)?.Content.ToString() ?? "4096");
        }

        private void ShowExportResults(ExportSummary summary)
        {
            var message = $"Export Complete!\n\n" +
                         $"✓ Succeeded: {summary.SuccessCount}\n" +
                         $"✗ Failed: {summary.FailureCount}\n" +
                         $"Duration: {summary.TotalDuration:mm\\:ss}";

            if (summary.Errors.Any())
            {
                message += $"\n\nErrors:\n" + string.Join("\n", summary.Errors.Take(5));
                if (summary.Errors.Count > 5)
                {
                    message += $"\n...and {summary.Errors.Count - 5} more";
                }
            }

            var result = System.Windows.MessageBox.Show(
                message + "\n\nOpen output folder?",
                "Export Complete",
                MessageBoxButton.YesNo,
                summary.FailureCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

            if (result == MessageBoxResult.Yes || OpenFolderCheck.IsChecked == true)
            {
                System.Diagnostics.Process.Start("explorer.exe", _settings.OutputFolder);
            }

            if (summary.FailureCount == 0)
            {
                DialogResult = true;
                Close();
            }
        }

        #endregion
    }

    // Simple input dialog for saving sheet sets
    public class InputDialog : Window
    {
        private System.Windows.Controls.TextBox _textBox;
        public string ResponseText { get; private set; }

        public InputDialog(string title, string prompt)
        {
            Title = title;
            Width = 350;
            Height = 150;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;

            var grid = new System.Windows.Controls.Grid { Margin = new Thickness(15) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 10) };
            System.Windows.Controls.Grid.SetRow(label, 0);
            grid.Children.Add(label);

            _textBox = new System.Windows.Controls.TextBox { Margin = new Thickness(0, 0, 0, 15) };
            System.Windows.Controls.Grid.SetRow(_textBox, 1);
            grid.Children.Add(_textBox);

            var buttonPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
            var okButton = new System.Windows.Controls.Button { Content = "OK", Width = 75, Margin = new Thickness(0, 0, 10, 0) };
            okButton.Click += (s, e) => { ResponseText = _textBox.Text; DialogResult = true; };
            var cancelButton = new System.Windows.Controls.Button { Content = "Cancel", Width = 75 };
            cancelButton.Click += (s, e) => { DialogResult = false; };
            buttonPanel.Children.Add(okButton);
            buttonPanel.Children.Add(cancelButton);
            System.Windows.Controls.Grid.SetRow(buttonPanel, 2);
            grid.Children.Add(buttonPanel);

            Content = grid;
        }
    }
}
