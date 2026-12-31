using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using ClosedXML.Excel;
using Microsoft.Win32;
using SmartSetup.Services;

namespace SmartSetup.UI
{
    /// <summary>
    /// View Maker window for batch creating and duplicating views
    /// </summary>
    public partial class ViewMakerWindow : Window
    {
        private readonly Document _doc;
        private readonly ViewCreatorService _viewCreatorService;

        // Data collections
        private ObservableCollection<LevelItem> _planLevelItems;
        private ObservableCollection<ScopeBoxItem> _threeDScopeBoxItems;
        private ObservableCollection<ViewItem> _duplicateViewItems;
        private List<ViewItem> _allDuplicateViewItems;

        public ViewMakerWindow(Document doc)
        {
            InitializeComponent();
            _doc = doc;
            _viewCreatorService = new ViewCreatorService(doc);

            LoadPlanViewData();
            LoadThreeDViewData();
            LoadDuplicateViewData();

            UpdateSelectionCounts();
        }

        #region Plan Views Tab

        private void LoadPlanViewData()
        {
            // Load levels
            var levels = _viewCreatorService.GetLevels();
            _planLevelItems = new ObservableCollection<LevelItem>(
                levels.Select(l => new LevelItem
                {
                    Level = l,
                    LevelName = l.Name,
                    Elevation = l.Elevation,
                    IsSelected = true
                }));
            PlanLevelsListBox.ItemsSource = _planLevelItems;

            // Load view family types
            LoadPlanViewFamilyTypes();

            // Load view templates
            LoadPlanViewTemplates();

            // Load scope boxes
            var scopeBoxes = _viewCreatorService.GetScopeBoxes();
            PlanScopeBoxComboBox.Items.Clear();
            PlanScopeBoxComboBox.Items.Add(new ComboBoxItem { Content = "(None)", Tag = null });
            foreach (var sb in scopeBoxes)
            {
                PlanScopeBoxComboBox.Items.Add(new ComboBoxItem { Content = sb.Name, Tag = sb });
            }
            PlanScopeBoxComboBox.SelectedIndex = 0;

            UpdatePlanPreviewNames();
        }

        private void LoadPlanViewFamilyTypes()
        {
            var selectedItem = PlanViewTypeComboBox.SelectedItem as ComboBoxItem;
            var viewFamilyTag = selectedItem?.Tag?.ToString() ?? "FloorPlan";

            ViewFamily viewFamily;
            switch (viewFamilyTag)
            {
                case "CeilingPlan":
                    viewFamily = ViewFamily.CeilingPlan;
                    break;
                case "StructuralPlan":
                    viewFamily = ViewFamily.StructuralPlan;
                    break;
                case "AreaPlan":
                    viewFamily = ViewFamily.AreaPlan;
                    break;
                default:
                    viewFamily = ViewFamily.FloorPlan;
                    break;
            }

            var types = _viewCreatorService.GetViewFamilyTypes(viewFamily);
            PlanViewFamilyTypeComboBox.ItemsSource = types;
            if (types.Count > 0)
            {
                PlanViewFamilyTypeComboBox.SelectedIndex = 0;
            }
        }

        private void LoadPlanViewTemplates()
        {
            var selectedItem = PlanViewTypeComboBox.SelectedItem as ComboBoxItem;
            var viewFamilyTag = selectedItem?.Tag?.ToString() ?? "FloorPlan";

            ViewType viewType;
            switch (viewFamilyTag)
            {
                case "CeilingPlan":
                    viewType = ViewType.CeilingPlan;
                    break;
                case "StructuralPlan":
                    viewType = ViewType.EngineeringPlan;
                    break;
                case "AreaPlan":
                    viewType = ViewType.AreaPlan;
                    break;
                default:
                    viewType = ViewType.FloorPlan;
                    break;
            }

            var templates = _viewCreatorService.GetViewTemplates(viewType);
            PlanViewTemplateComboBox.Items.Clear();
            PlanViewTemplateComboBox.Items.Add(new ComboBoxItem { Content = "(None)", Tag = null });
            foreach (var t in templates)
            {
                PlanViewTemplateComboBox.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t });
            }
            PlanViewTemplateComboBox.SelectedIndex = 0;
        }

        private void PlanViewTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            LoadPlanViewFamilyTypes();
            LoadPlanViewTemplates();
            UpdatePlanPreviewNames();
        }

        private void PlanNamingPatternComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;

            var selectedItem = PlanNamingPatternComboBox.SelectedItem as ComboBoxItem;
            var isCustom = selectedItem?.Content?.ToString() == "Custom...";

            PlanCustomPatternTextBox.Visibility = isCustom ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            PlanPatternHelpText.Visibility = isCustom ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

            UpdatePlanPreviewNames();
        }

        private void UpdatePlanPreviewNames()
        {
            if (_planLevelItems == null) return;

            var pattern = GetPlanNamingPattern();
            var viewType = GetPlanViewTypeName();

            foreach (var item in _planLevelItems)
            {
                item.PreviewName = GenerateViewName(pattern, item.LevelName, item.Level.Elevation, viewType);
            }
        }

        private string GetPlanNamingPattern()
        {
            var selectedItem = PlanNamingPatternComboBox.SelectedItem as ComboBoxItem;
            var content = selectedItem?.Content?.ToString() ?? "{Level Name}";

            if (content == "Custom...")
            {
                return PlanCustomPatternTextBox.Text;
            }

            return content;
        }

        private string GetPlanViewTypeName()
        {
            var selectedItem = PlanViewTypeComboBox.SelectedItem as ComboBoxItem;
            return selectedItem?.Content?.ToString() ?? "Floor Plan";
        }

        private string GenerateViewName(string pattern, string levelName, double elevationFeet, string viewType)
        {
            var elevationM = Math.Round(elevationFeet * 0.3048, 2);
            var levelNumber = ExtractLevelNumber(levelName);

            return pattern
                .Replace("{Level Name}", levelName)
                .Replace("{Level Number}", levelNumber)
                .Replace("{View Type}", viewType)
                .Replace("{Elevation}", $"{elevationM:F2}m");
        }

        private string ExtractLevelNumber(string levelName)
        {
            var match = System.Text.RegularExpressions.Regex.Match(levelName, @"\d+");
            return match.Success ? match.Value : "0";
        }

        private void PlanSelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _planLevelItems)
            {
                item.IsSelected = true;
            }
            UpdateSelectionCounts();
        }

        private void PlanSelectNoneButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _planLevelItems)
            {
                item.IsSelected = false;
            }
            UpdateSelectionCounts();
        }

        #endregion

        #region 3D Views Tab

        private void LoadThreeDViewData()
        {
            // Load 3D view family types
            var types = _viewCreatorService.GetViewFamilyTypes(ViewFamily.ThreeDimensional);
            ThreeDViewFamilyTypeComboBox.ItemsSource = types;
            if (types.Count > 0)
            {
                ThreeDViewFamilyTypeComboBox.SelectedIndex = 0;
            }

            // Load 3D view templates
            var templates = _viewCreatorService.GetViewTemplates(ViewType.ThreeD);
            ThreeDViewTemplateComboBox.Items.Clear();
            ThreeDViewTemplateComboBox.Items.Add(new ComboBoxItem { Content = "(None)", Tag = null });
            foreach (var t in templates)
            {
                ThreeDViewTemplateComboBox.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t });
            }
            ThreeDViewTemplateComboBox.SelectedIndex = 0;

            // Load scope boxes
            var scopeBoxes = _viewCreatorService.GetScopeBoxes();
            _threeDScopeBoxItems = new ObservableCollection<ScopeBoxItem>(
                scopeBoxes.Select(sb => new ScopeBoxItem
                {
                    ScopeBox = sb,
                    Name = sb.Name,
                    IsSelected = true,
                    PreviewName = $"3D - {sb.Name}"
                }));
            ThreeDScopeBoxListBox.ItemsSource = _threeDScopeBoxItems;
        }

        private void ThreeDSelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _threeDScopeBoxItems)
            {
                item.IsSelected = true;
            }
            UpdateSelectionCounts();
        }

        private void ThreeDSelectNoneButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _threeDScopeBoxItems)
            {
                item.IsSelected = false;
            }
            UpdateSelectionCounts();
        }

        #endregion

        #region Duplicate Views Tab

        private void LoadDuplicateViewData()
        {
            // Load all placeable views (not templates, not sheets)
            var views = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate &&
                            v.ViewType != ViewType.DrawingSheet &&
                            v.ViewType != ViewType.Schedule &&
                            v.ViewType != ViewType.ProjectBrowser &&
                            v.ViewType != ViewType.SystemBrowser &&
                            v.ViewType != ViewType.Undefined)
                .OrderBy(v => v.ViewType.ToString())
                .ThenBy(v => v.Name)
                .ToList();

            _allDuplicateViewItems = views.Select(v => new ViewItem
            {
                View = v,
                ViewName = v.Name,
                ViewTypeName = v.ViewType.ToString(),
                IsSelected = false
            }).ToList();

            _duplicateViewItems = new ObservableCollection<ViewItem>(_allDuplicateViewItems);
            DuplicateViewsListBox.ItemsSource = _duplicateViewItems;

            // Load view templates for duplicate
            var templates = _viewCreatorService.GetViewTemplates();
            DuplicateTemplateComboBox.Items.Clear();
            DuplicateTemplateComboBox.Items.Add(new ComboBoxItem { Content = "(Keep Original)", Tag = null });
            foreach (var t in templates)
            {
                DuplicateTemplateComboBox.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t });
            }
            DuplicateTemplateComboBox.SelectedIndex = 0;

            UpdateDuplicatePreviewNames();
        }

        private void DuplicateFilterTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            FilterDuplicateViews();
        }

        private void DuplicateSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            FilterDuplicateViews();
        }

        private void FilterDuplicateViews()
        {
            if (_allDuplicateViewItems == null) return;

            var filterType = (DuplicateFilterTypeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All Views";
            var searchText = DuplicateSearchTextBox.Text?.ToLowerInvariant() ?? "";

            var filtered = _allDuplicateViewItems.Where(v =>
            {
                // Type filter
                if (filterType != "All Views")
                {
                    var matchesType = filterType switch
                    {
                        "Floor Plans" => v.View.ViewType == ViewType.FloorPlan,
                        "Ceiling Plans" => v.View.ViewType == ViewType.CeilingPlan,
                        "Sections" => v.View.ViewType == ViewType.Section,
                        "Elevations" => v.View.ViewType == ViewType.Elevation,
                        "3D Views" => v.View.ViewType == ViewType.ThreeD,
                        _ => true
                    };
                    if (!matchesType) return false;
                }

                // Search filter
                if (!string.IsNullOrEmpty(searchText))
                {
                    return v.ViewName.ToLowerInvariant().Contains(searchText);
                }

                return true;
            });

            _duplicateViewItems = new ObservableCollection<ViewItem>(filtered);
            DuplicateViewsListBox.ItemsSource = _duplicateViewItems;
        }

        private void UpdateDuplicatePreviewNames()
        {
            if (_allDuplicateViewItems == null) return;

            var prefix = DuplicatePrefixTextBox?.Text ?? "";
            var suffix = DuplicateSuffixTextBox?.Text ?? " - Copy";

            foreach (var item in _allDuplicateViewItems)
            {
                item.PreviewName = $"{prefix}{item.ViewName}{suffix}";
            }
        }

        private void DuplicateSelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _duplicateViewItems)
            {
                item.IsSelected = true;
            }
            UpdateSelectionCounts();
        }

        private void DuplicateSelectNoneButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _duplicateViewItems)
            {
                item.IsSelected = false;
            }
            UpdateSelectionCounts();
        }

        #endregion

        #region Selection Counts

        private void UpdateSelectionCounts()
        {
            if (_planLevelItems != null)
            {
                var count = _planLevelItems.Count(i => i.IsSelected);
                PlanSelectionCountText.Text = $"{count} of {_planLevelItems.Count} levels selected";
            }

            if (_threeDScopeBoxItems != null)
            {
                var count = _threeDScopeBoxItems.Count(i => i.IsSelected);
                ThreeDSelectionCountText.Text = $"{count} of {_threeDScopeBoxItems.Count} scope boxes selected";
            }

            if (_duplicateViewItems != null)
            {
                var totalSelected = _allDuplicateViewItems?.Count(i => i.IsSelected) ?? 0;
                DuplicateSelectionCountText.Text = $"{totalSelected} views selected";
            }
        }

        #endregion

        #region Create Views

        private void CreateButton_Click(object sender, RoutedEventArgs e)
        {
            var currentTab = MainTabControl.SelectedIndex;

            try
            {
                switch (currentTab)
                {
                    case 0: // Plan Views
                        CreatePlanViews();
                        break;
                    case 1: // 3D Views
                        Create3DViews();
                        break;
                    case 2: // Duplicate Views
                        DuplicateViews();
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error creating views:\n\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CreatePlanViews()
        {
            var selectedLevels = _planLevelItems.Where(l => l.IsSelected).ToList();
            if (selectedLevels.Count == 0)
            {
                MessageBox.Show("Please select at least one level.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var viewFamilyType = PlanViewFamilyTypeComboBox.SelectedItem as ViewFamilyType;
            if (viewFamilyType == null)
            {
                MessageBox.Show("Please select a View Family Type.", "Missing Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var templateItem = PlanViewTemplateComboBox.SelectedItem as ComboBoxItem;
            var viewTemplate = templateItem?.Tag as View;

            var scopeBoxItem = PlanScopeBoxComboBox.SelectedItem as ComboBoxItem;
            var scopeBox = scopeBoxItem?.Tag as Element;

            var skipExisting = PlanSkipExistingCheckBox.IsChecked == true;
            var pattern = GetPlanNamingPattern();
            var viewType = GetPlanViewTypeName();

            int created = 0;
            int skipped = 0;
            var errors = new List<string>();

            using (var trans = new Transaction(_doc, "Create Plan Views"))
            {
                trans.Start();

                foreach (var levelItem in selectedLevels)
                {
                    var viewName = GenerateViewName(pattern, levelItem.LevelName, levelItem.Elevation, viewType);

                    // Check if view exists
                    var existingView = new FilteredElementCollector(_doc)
                        .OfClass(typeof(View))
                        .Cast<View>()
                        .FirstOrDefault(v => v.Name.Equals(viewName, StringComparison.OrdinalIgnoreCase));

                    if (existingView != null)
                    {
                        if (skipExisting)
                        {
                            skipped++;
                            continue;
                        }
                        else
                        {
                            // Generate unique name
                            viewName = $"{viewName} ({DateTime.Now:HHmmss})";
                        }
                    }

                    try
                    {
                        var newView = ViewPlan.Create(_doc, viewFamilyType.Id, levelItem.Level.Id);
                        newView.Name = viewName;

                        if (viewTemplate != null)
                        {
                            newView.ViewTemplateId = viewTemplate.Id;
                        }

                        if (scopeBox != null)
                        {
                            var scopeBoxParam = newView.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);
                            if (scopeBoxParam != null && !scopeBoxParam.IsReadOnly)
                            {
                                scopeBoxParam.Set(scopeBox.Id);
                            }
                        }

                        created++;
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"{levelItem.LevelName}: {ex.Message}");
                    }
                }

                trans.Commit();
            }

            var message = $"Created {created} view(s).";
            if (skipped > 0) message += $"\nSkipped {skipped} existing view(s).";
            if (errors.Count > 0) message += $"\n\nErrors:\n{string.Join("\n", errors.Take(5))}";

            StatusText.Text = message;
            MessageBox.Show(message, "Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Create3DViews()
        {
            var viewFamilyType = ThreeDViewFamilyTypeComboBox.SelectedItem as ViewFamilyType;
            if (viewFamilyType == null)
            {
                MessageBox.Show("Please select a 3D View Family Type.", "Missing Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var templateItem = ThreeDViewTemplateComboBox.SelectedItem as ComboBoxItem;
            var viewTemplate = templateItem?.Tag as View;

            int created = 0;
            var errors = new List<string>();

            using (var trans = new Transaction(_doc, "Create 3D Views"))
            {
                trans.Start();

                if (ThreeDSingleRadio.IsChecked == true)
                {
                    // Create single 3D view
                    var viewName = ThreeDViewNameTextBox.Text;
                    if (string.IsNullOrWhiteSpace(viewName))
                    {
                        viewName = "3D View";
                    }

                    try
                    {
                        var newView = View3D.CreateIsometric(_doc, viewFamilyType.Id);
                        newView.Name = GetUniqueViewName(viewName);

                        if (viewTemplate != null)
                        {
                            newView.ViewTemplateId = viewTemplate.Id;
                        }

                        created++;
                    }
                    catch (Exception ex)
                    {
                        errors.Add(ex.Message);
                    }
                }
                else
                {
                    // Create per scope box
                    var selectedScopeBoxes = _threeDScopeBoxItems.Where(s => s.IsSelected).ToList();
                    if (selectedScopeBoxes.Count == 0)
                    {
                        trans.RollBack();
                        MessageBox.Show("Please select at least one scope box.", "No Selection",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    foreach (var scopeBoxItem in selectedScopeBoxes)
                    {
                        var viewName = $"3D - {scopeBoxItem.Name}";

                        try
                        {
                            var newView = View3D.CreateIsometric(_doc, viewFamilyType.Id);
                            newView.Name = GetUniqueViewName(viewName);

                            // Apply scope box
                            var scopeBoxParam = newView.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);
                            if (scopeBoxParam != null && !scopeBoxParam.IsReadOnly)
                            {
                                scopeBoxParam.Set(scopeBoxItem.ScopeBox.Id);
                            }

                            if (viewTemplate != null)
                            {
                                newView.ViewTemplateId = viewTemplate.Id;
                            }

                            created++;
                        }
                        catch (Exception ex)
                        {
                            errors.Add($"{scopeBoxItem.Name}: {ex.Message}");
                        }
                    }
                }

                trans.Commit();
            }

            var message = $"Created {created} 3D view(s).";
            if (errors.Count > 0) message += $"\n\nErrors:\n{string.Join("\n", errors.Take(5))}";

            StatusText.Text = message;
            MessageBox.Show(message, "Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void DuplicateViews()
        {
            var selectedViews = _allDuplicateViewItems.Where(v => v.IsSelected).ToList();
            if (selectedViews.Count == 0)
            {
                MessageBox.Show("Please select at least one view to duplicate.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var duplicateTypeItem = DuplicateTypeComboBox.SelectedItem as ComboBoxItem;
            var duplicateTypeStr = duplicateTypeItem?.Content?.ToString() ?? "Duplicate";

            ViewDuplicateOption duplicateOption;
            switch (duplicateTypeStr)
            {
                case "Duplicate with Detailing":
                    duplicateOption = ViewDuplicateOption.WithDetailing;
                    break;
                case "Duplicate as Dependent":
                    duplicateOption = ViewDuplicateOption.AsDependent;
                    break;
                default:
                    duplicateOption = ViewDuplicateOption.Duplicate;
                    break;
            }

            var templateItem = DuplicateTemplateComboBox.SelectedItem as ComboBoxItem;
            var viewTemplate = templateItem?.Tag as View;

            var prefix = DuplicatePrefixTextBox.Text ?? "";
            var suffix = DuplicateSuffixTextBox.Text ?? " - Copy";

            int created = 0;
            var errors = new List<string>();

            using (var trans = new Transaction(_doc, "Duplicate Views"))
            {
                trans.Start();

                foreach (var viewItem in selectedViews)
                {
                    var newName = $"{prefix}{viewItem.ViewName}{suffix}";

                    try
                    {
                        var newViewId = viewItem.View.Duplicate(duplicateOption);
                        var newView = _doc.GetElement(newViewId) as View;

                        if (newView != null)
                        {
                            newView.Name = GetUniqueViewName(newName);

                            if (viewTemplate != null)
                            {
                                newView.ViewTemplateId = viewTemplate.Id;
                            }

                            created++;
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"{viewItem.ViewName}: {ex.Message}");
                    }
                }

                trans.Commit();
            }

            var message = $"Duplicated {created} view(s).";
            if (errors.Count > 0) message += $"\n\nErrors:\n{string.Join("\n", errors.Take(5))}";

            StatusText.Text = message;
            MessageBox.Show(message, "Complete", MessageBoxButton.OK, MessageBoxImage.Information);

            // Refresh the list
            LoadDuplicateViewData();
        }

        private string GetUniqueViewName(string baseName)
        {
            var existingNames = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Select(v => v.Name.ToUpperInvariant())
                .ToHashSet();

            if (!existingNames.Contains(baseName.ToUpperInvariant()))
            {
                return baseName;
            }

            int counter = 1;
            string newName;
            do
            {
                newName = $"{baseName} ({counter++})";
            } while (existingNames.Contains(newName.ToUpperInvariant()));

            return newName;
        }

        #endregion

        #region Excel Export/Import

        /// <summary>
        /// Export current view creation settings to Excel for batch editing
        /// </summary>
        public void ExportToExcel(string filePath)
        {
            var currentTab = MainTabControl.SelectedIndex;

            using (var workbook = new XLWorkbook())
            {
                switch (currentTab)
                {
                    case 0: // Plan Views
                        ExportPlanViewsToExcel(workbook);
                        break;
                    case 1: // 3D Views
                        Export3DViewsToExcel(workbook);
                        break;
                    case 2: // Duplicate Views
                        ExportDuplicateViewsToExcel(workbook);
                        break;
                }

                workbook.SaveAs(filePath);
            }
        }

        private void ExportPlanViewsToExcel(XLWorkbook workbook)
        {
            var ws = workbook.Worksheets.Add("Plan Views");

            // Headers
            ws.Cell(1, 1).Value = "Create";
            ws.Cell(1, 2).Value = "Level Name";
            ws.Cell(1, 3).Value = "Elevation (m)";
            ws.Cell(1, 4).Value = "View Name";
            ws.Cell(1, 5).Value = "View Type";
            ws.Cell(1, 6).Value = "View Family Type";
            ws.Cell(1, 7).Value = "View Template";
            ws.Cell(1, 8).Value = "Scope Box";

            // Style headers
            var headerRange = ws.Range(1, 1, 1, 8);
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightBlue;

            // Data
            int row = 2;
            var viewType = GetPlanViewTypeName();
            var viewFamilyType = (PlanViewFamilyTypeComboBox.SelectedItem as ViewFamilyType)?.Name ?? "";
            var templateItem = PlanViewTemplateComboBox.SelectedItem as ComboBoxItem;
            var template = templateItem?.Content?.ToString() ?? "(None)";
            var scopeBoxItem = PlanScopeBoxComboBox.SelectedItem as ComboBoxItem;
            var scopeBox = scopeBoxItem?.Content?.ToString() ?? "(None)";

            foreach (var item in _planLevelItems)
            {
                ws.Cell(row, 1).Value = item.IsSelected ? "Yes" : "No";
                ws.Cell(row, 2).Value = item.LevelName;
                ws.Cell(row, 3).Value = Math.Round(item.Elevation * 0.3048, 2);
                ws.Cell(row, 4).Value = item.PreviewName;
                ws.Cell(row, 5).Value = viewType;
                ws.Cell(row, 6).Value = viewFamilyType;
                ws.Cell(row, 7).Value = template;
                ws.Cell(row, 8).Value = scopeBox;
                row++;
            }

            ws.Columns().AdjustToContents();
        }

        private void Export3DViewsToExcel(XLWorkbook workbook)
        {
            var ws = workbook.Worksheets.Add("3D Views");

            ws.Cell(1, 1).Value = "Create";
            ws.Cell(1, 2).Value = "Scope Box";
            ws.Cell(1, 3).Value = "View Name";
            ws.Cell(1, 4).Value = "View Family Type";
            ws.Cell(1, 5).Value = "View Template";

            var headerRange = ws.Range(1, 1, 1, 5);
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightBlue;

            int row = 2;
            var viewFamilyType = (ThreeDViewFamilyTypeComboBox.SelectedItem as ViewFamilyType)?.Name ?? "";
            var templateItem = ThreeDViewTemplateComboBox.SelectedItem as ComboBoxItem;
            var template = templateItem?.Content?.ToString() ?? "(None)";

            foreach (var item in _threeDScopeBoxItems)
            {
                ws.Cell(row, 1).Value = item.IsSelected ? "Yes" : "No";
                ws.Cell(row, 2).Value = item.Name;
                ws.Cell(row, 3).Value = item.PreviewName;
                ws.Cell(row, 4).Value = viewFamilyType;
                ws.Cell(row, 5).Value = template;
                row++;
            }

            ws.Columns().AdjustToContents();
        }

        private void ExportDuplicateViewsToExcel(XLWorkbook workbook)
        {
            var ws = workbook.Worksheets.Add("Duplicate Views");

            ws.Cell(1, 1).Value = "Duplicate";
            ws.Cell(1, 2).Value = "Original View Name";
            ws.Cell(1, 3).Value = "View Type";
            ws.Cell(1, 4).Value = "New View Name";
            ws.Cell(1, 5).Value = "Duplicate Type";
            ws.Cell(1, 6).Value = "Apply Template";

            var headerRange = ws.Range(1, 1, 1, 6);
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightBlue;

            int row = 2;
            var duplicateType = (DuplicateTypeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Duplicate";
            var templateItem = DuplicateTemplateComboBox.SelectedItem as ComboBoxItem;
            var template = templateItem?.Content?.ToString() ?? "(Keep Original)";

            foreach (var item in _allDuplicateViewItems)
            {
                ws.Cell(row, 1).Value = item.IsSelected ? "Yes" : "No";
                ws.Cell(row, 2).Value = item.ViewName;
                ws.Cell(row, 3).Value = item.ViewTypeName;
                ws.Cell(row, 4).Value = item.PreviewName;
                ws.Cell(row, 5).Value = duplicateType;
                ws.Cell(row, 6).Value = template;
                row++;
            }

            ws.Columns().AdjustToContents();
        }

        /// <summary>
        /// Import view creation settings from Excel
        /// </summary>
        public void ImportFromExcel(string filePath)
        {
            using (var workbook = new XLWorkbook(filePath))
            {
                var ws = workbook.Worksheets.FirstOrDefault();
                if (ws == null)
                {
                    MessageBox.Show("No worksheets found in the Excel file.", "Import Error",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var sheetName = ws.Name.ToLowerInvariant();

                if (sheetName.Contains("plan"))
                {
                    ImportPlanViewsFromExcel(ws);
                    MainTabControl.SelectedIndex = 0;
                }
                else if (sheetName.Contains("3d"))
                {
                    Import3DViewsFromExcel(ws);
                    MainTabControl.SelectedIndex = 1;
                }
                else if (sheetName.Contains("duplicate"))
                {
                    ImportDuplicateViewsFromExcel(ws);
                    MainTabControl.SelectedIndex = 2;
                }
            }
        }

        private void ImportPlanViewsFromExcel(IXLWorksheet ws)
        {
            int row = 2;
            while (!ws.Cell(row, 2).IsEmpty())
            {
                var levelName = ws.Cell(row, 2).GetString();
                var create = ws.Cell(row, 1).GetString()?.ToLowerInvariant() == "yes";
                var viewName = ws.Cell(row, 4).GetString();

                var levelItem = _planLevelItems.FirstOrDefault(l =>
                    l.LevelName.Equals(levelName, StringComparison.OrdinalIgnoreCase));

                if (levelItem != null)
                {
                    levelItem.IsSelected = create;
                    if (!string.IsNullOrEmpty(viewName))
                    {
                        levelItem.PreviewName = viewName;
                    }
                }

                row++;
            }

            UpdateSelectionCounts();
        }

        private void Import3DViewsFromExcel(IXLWorksheet ws)
        {
            int row = 2;
            while (!ws.Cell(row, 2).IsEmpty())
            {
                var scopeBoxName = ws.Cell(row, 2).GetString();
                var create = ws.Cell(row, 1).GetString()?.ToLowerInvariant() == "yes";
                var viewName = ws.Cell(row, 3).GetString();

                var scopeBoxItem = _threeDScopeBoxItems.FirstOrDefault(s =>
                    s.Name.Equals(scopeBoxName, StringComparison.OrdinalIgnoreCase));

                if (scopeBoxItem != null)
                {
                    scopeBoxItem.IsSelected = create;
                    if (!string.IsNullOrEmpty(viewName))
                    {
                        scopeBoxItem.PreviewName = viewName;
                    }
                }

                row++;
            }

            UpdateSelectionCounts();
        }

        private void ImportDuplicateViewsFromExcel(IXLWorksheet ws)
        {
            int row = 2;
            while (!ws.Cell(row, 2).IsEmpty())
            {
                var originalName = ws.Cell(row, 2).GetString();
                var duplicate = ws.Cell(row, 1).GetString()?.ToLowerInvariant() == "yes";
                var newName = ws.Cell(row, 4).GetString();

                var viewItem = _allDuplicateViewItems.FirstOrDefault(v =>
                    v.ViewName.Equals(originalName, StringComparison.OrdinalIgnoreCase));

                if (viewItem != null)
                {
                    viewItem.IsSelected = duplicate;
                    if (!string.IsNullOrEmpty(newName))
                    {
                        viewItem.PreviewName = newName;
                    }
                }

                row++;
            }

            FilterDuplicateViews();
            UpdateSelectionCounts();
        }

        #endregion

        #region Window Buttons

        private void ExportToExcelButton_Click(object sender, RoutedEventArgs e)
        {
            var saveDialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                Title = "Export View List to Excel",
                FileName = $"ViewMaker_Export_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx"
            };

            if (saveDialog.ShowDialog() == true)
            {
                try
                {
                    ExportToExcel(saveDialog.FileName);
                    StatusText.Text = $"Exported to {Path.GetFileName(saveDialog.FileName)}";
                    MessageBox.Show($"Successfully exported to:\n{saveDialog.FileName}",
                        "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error exporting to Excel:\n\n{ex.Message}",
                        "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ImportFromExcelButton_Click(object sender, RoutedEventArgs e)
        {
            var openDialog = new OpenFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                Title = "Import View List from Excel"
            };

            if (openDialog.ShowDialog() == true)
            {
                try
                {
                    ImportFromExcel(openDialog.FileName);
                    StatusText.Text = $"Imported from {Path.GetFileName(openDialog.FileName)}";
                    MessageBox.Show("Successfully imported view settings from Excel.",
                        "Import Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error importing from Excel:\n\n{ex.Message}",
                        "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        #endregion
    }

    #region Data Models

    public class LevelItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _previewName;

        public Level Level { get; set; }
        public string LevelName { get; set; }
        public double Elevation { get; set; }

        public string ElevationDisplay => $"{Math.Round(Elevation * 0.3048, 2):F2} m";

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }

        public string PreviewName
        {
            get => _previewName;
            set
            {
                _previewName = value;
                OnPropertyChanged(nameof(PreviewName));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public class ScopeBoxItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _previewName;

        public Element ScopeBox { get; set; }
        public string Name { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }

        public string PreviewName
        {
            get => _previewName;
            set
            {
                _previewName = value;
                OnPropertyChanged(nameof(PreviewName));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public class ViewItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _previewName;

        public View View { get; set; }
        public string ViewName { get; set; }
        public string ViewTypeName { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }

        public string PreviewName
        {
            get => _previewName;
            set
            {
                _previewName = value;
                OnPropertyChanged(nameof(PreviewName));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    #endregion
}
