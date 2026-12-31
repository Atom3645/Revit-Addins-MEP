using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using SmartSetup.Models;
using SmartSetup.Services;

namespace SmartSetup.UI
{
    /// <summary>
    /// Dialog for creating views for sheets
    /// </summary>
    public partial class ViewCreationDialog : Window
    {
        private readonly Document _doc;
        private readonly ViewCreatorService _viewCreator;
        private readonly List<SheetDefinition> _sheets;
        private ObservableCollection<ViewCreationItem> _viewItems;

        private List<Level> _levels;
        private List<ViewFamilyType> _viewFamilyTypes;
        private List<View> _viewTemplates;
        private List<Element> _scopeBoxes;
        private List<string> _viewFamilyNames;

        /// <summary>
        /// Views that were created
        /// </summary>
        public List<ViewPlan> CreatedViews { get; private set; } = new List<ViewPlan>();

        public ViewCreationDialog(Document doc, List<SheetDefinition> sheetsNeedingViews)
        {
            InitializeComponent();

            _doc = doc;
            _viewCreator = new ViewCreatorService(doc);
            _sheets = sheetsNeedingViews;
            _viewItems = new ObservableCollection<ViewCreationItem>();

            LoadComboBoxData();
            LoadSheets();

            ViewsDataGrid.ItemsSource = _viewItems;
            UpdateCounts();
        }

        private void LoadComboBoxData()
        {
            // Levels
            _levels = _viewCreator.GetLevels();
            var levelColumn = ViewsDataGrid.Columns.OfType<DataGridComboBoxColumn>()
                .FirstOrDefault(c => c.Header.ToString() == "Level");
            if (levelColumn != null)
            {
                levelColumn.ItemsSource = _levels.Select(l => l.Name).ToList();
            }

            // View Family Types
            _viewFamilyTypes = _viewCreator.GetPlanViewFamilyTypes();

            // View Type dropdown (simplified)
            _viewFamilyNames = new List<string> { "Floor Plan", "Ceiling Plan", "Structural Plan", "Area Plan" };
            ViewTypeComboBox.ItemsSource = _viewFamilyNames;
            ViewTypeComboBox.SelectedIndex = 0;

            var viewFamilyColumn = ViewsDataGrid.Columns.OfType<DataGridComboBoxColumn>()
                .FirstOrDefault(c => c.Header.ToString() == "View Type");
            if (viewFamilyColumn != null)
            {
                viewFamilyColumn.ItemsSource = _viewFamilyNames;
            }

            // View Family Type dropdown (specific types for selected family)
            UpdateViewFamilyTypeComboBox();

            // View Templates
            _viewTemplates = _viewCreator.GetViewTemplates();
            var templateItems = new List<string> { "(None)" };
            templateItems.AddRange(_viewTemplates.Select(t => t.Name));
            ViewTemplateComboBox.ItemsSource = templateItems;
            ViewTemplateComboBox.SelectedIndex = 0;

            // Scope Boxes
            _scopeBoxes = _viewCreator.GetScopeBoxes();
            var scopeItems = new List<string> { "(None)" };
            scopeItems.AddRange(_scopeBoxes.Select(s => s.Name));
            ScopeBoxComboBox.ItemsSource = scopeItems;
            ScopeBoxComboBox.SelectedIndex = 0;
        }

        private void UpdateViewFamilyTypeComboBox()
        {
            var selectedViewType = ViewTypeComboBox.SelectedItem?.ToString() ?? "Floor Plan";
            ViewFamily family = GetViewFamilyFromName(selectedViewType);

            var types = _viewFamilyTypes.Where(t => t.ViewFamily == family).ToList();
            ViewFamilyTypeComboBox.ItemsSource = types.Select(t => t.Name).ToList();
            if (types.Count > 0)
                ViewFamilyTypeComboBox.SelectedIndex = 0;
        }

        private ViewFamily GetViewFamilyFromName(string name)
        {
            switch (name)
            {
                case "Ceiling Plan": return ViewFamily.CeilingPlan;
                case "Structural Plan": return ViewFamily.StructuralPlan;
                case "Area Plan": return ViewFamily.AreaPlan;
                default: return ViewFamily.FloorPlan;
            }
        }

        private string GetViewFamilyDisplayName(ViewFamily family)
        {
            switch (family)
            {
                case ViewFamily.CeilingPlan: return "Ceiling Plan";
                case ViewFamily.StructuralPlan: return "Structural Plan";
                case ViewFamily.AreaPlan: return "Area Plan";
                default: return "Floor Plan";
            }
        }

        private void LoadSheets()
        {
            foreach (var sheet in _sheets)
            {
                var item = new ViewCreationItem
                {
                    SheetDefinition = sheet,
                    SheetInfo = $"{sheet.SheetNumber} - {sheet.SheetName}",
                    ShouldCreate = true,
                    Status = "Ready"
                };

                // Auto-detect level from keywords
                if (AutoDetectLevelCheckBox.IsChecked == true)
                {
                    var level = _viewCreator.FindLevelFromKeywords(sheet.Keywords);
                    if (level != null)
                    {
                        item.SelectedLevel = level.Name;
                    }
                    else if (_levels.Count > 0)
                    {
                        item.SelectedLevel = _levels[0].Name;
                    }
                }

                // Auto-detect view type from keywords
                if (AutoDetectViewTypeCheckBox.IsChecked == true)
                {
                    var family = _viewCreator.DetermineViewFamily(sheet.Keywords);
                    item.SelectedViewFamily = GetViewFamilyDisplayName(family);
                }
                else
                {
                    item.SelectedViewFamily = "Floor Plan";
                }

                // Generate view name
                var selectedLevel = _levels.FirstOrDefault(l => l.Name == item.SelectedLevel);
                var viewFamily = GetViewFamilyFromName(item.SelectedViewFamily);
                item.ViewName = _viewCreator.GenerateViewName(sheet.SheetName, selectedLevel, viewFamily);

                item.PropertyChanged += ViewItem_PropertyChanged;
                _viewItems.Add(item);
            }
        }

        private void ViewItem_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewCreationItem.ShouldCreate))
            {
                UpdateCounts();
            }
        }

        private void ViewTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateViewFamilyTypeComboBox();
        }

        private void ApplyToAllButton_Click(object sender, RoutedEventArgs e)
        {
            var viewType = ViewTypeComboBox.SelectedItem?.ToString() ?? "Floor Plan";

            foreach (var item in _viewItems)
            {
                item.SelectedViewFamily = viewType;
            }
        }

        private void AutoDetectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _viewItems)
            {
                // Auto-detect level
                var level = _viewCreator.FindLevelFromKeywords(item.SheetDefinition.Keywords);
                if (level != null)
                {
                    item.SelectedLevel = level.Name;
                }

                // Auto-detect view type
                var family = _viewCreator.DetermineViewFamily(item.SheetDefinition.Keywords);
                item.SelectedViewFamily = GetViewFamilyDisplayName(family);

                // Update view name
                var selectedLevel = _levels.FirstOrDefault(l => l.Name == item.SelectedLevel);
                item.ViewName = _viewCreator.GenerateViewName(
                    item.SheetDefinition.SheetName,
                    selectedLevel,
                    family);
            }
        }

        private void SelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _viewItems)
            {
                item.ShouldCreate = true;
            }
        }

        private void SelectNoneButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _viewItems)
            {
                item.ShouldCreate = false;
            }
        }

        private void UpdateCounts()
        {
            var selected = _viewItems.Count(i => i.ShouldCreate);
            SelectionCountText.Text = $"{selected} of {_viewItems.Count} views to create";
            CreateViewsButton.IsEnabled = selected > 0;
        }

        private void CreateViewsButton_Click(object sender, RoutedEventArgs e)
        {
            var itemsToCreate = _viewItems.Where(i => i.ShouldCreate && i.Status != "Created").ToList();

            if (itemsToCreate.Count == 0)
            {
                MessageBox.Show("No views selected for creation.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Get selected view family type
            var selectedViewTypeName = ViewFamilyTypeComboBox.SelectedItem?.ToString();
            var viewFamilyType = _viewFamilyTypes.FirstOrDefault(t => t.Name == selectedViewTypeName);

            // Get selected view template
            View viewTemplate = null;
            if (ViewTemplateComboBox.SelectedIndex > 0)
            {
                viewTemplate = _viewTemplates[ViewTemplateComboBox.SelectedIndex - 1];
            }

            // Get selected scope box
            Element scopeBox = null;
            if (ScopeBoxComboBox.SelectedIndex > 0)
            {
                scopeBox = _scopeBoxes[ScopeBoxComboBox.SelectedIndex - 1];
            }

            int created = 0;
            int errors = 0;

            using (var trans = new Transaction(_doc, "Create Views"))
            {
                trans.Start();

                foreach (var item in itemsToCreate)
                {
                    try
                    {
                        // Get level
                        var level = _levels.FirstOrDefault(l => l.Name == item.SelectedLevel);
                        if (level == null)
                        {
                            item.Status = "No Level";
                            errors++;
                            continue;
                        }

                        // Get view family type for this item's view type
                        var itemViewFamily = GetViewFamilyFromName(item.SelectedViewFamily);
                        var itemVft = _viewFamilyTypes.FirstOrDefault(t => t.ViewFamily == itemViewFamily);
                        if (itemVft == null)
                        {
                            item.Status = "No VFT";
                            errors++;
                            continue;
                        }

                        // Create the view
                        var newView = _viewCreator.CreatePlanView(
                            level,
                            itemVft,
                            item.ViewName,
                            viewTemplate,
                            scopeBox);

                        item.CreatedView = newView;
                        item.Status = "Created";
                        CreatedViews.Add(newView);
                        created++;

                        // Update the sheet definition with the new view match
                        item.SheetDefinition.MatchedViews.Add(new ViewMatchResult
                        {
                            ViewId = (int)newView.Id.Value,
                            ViewName = newView.Name,
                            ViewType = newView.ViewType.ToString(),
                            MatchScore = 100,
                            IsSelected = true,
                            AlreadyPlaced = false
                        });
                    }
                    catch (Exception ex)
                    {
                        item.Status = "Error";
                        item.ErrorMessage = ex.Message;
                        errors++;
                    }
                }

                trans.Commit();
            }

            InfoText.Text = $"Created {created} view(s). {errors} error(s).";

            if (created > 0)
            {
                MessageBox.Show(
                    $"Successfully created {created} view(s).\n\n" +
                    "The views have been automatically matched to their sheets.",
                    "Views Created",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            UpdateCounts();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = CreatedViews.Count > 0;
            Close();
        }
    }

    /// <summary>
    /// Item for view creation list
    /// </summary>
    public class ViewCreationItem : INotifyPropertyChanged
    {
        private bool _shouldCreate;
        private string _viewName;
        private string _selectedLevel;
        private string _selectedViewFamily;
        private string _status;

        public SheetDefinition SheetDefinition { get; set; }
        public string SheetInfo { get; set; }
        public ViewPlan CreatedView { get; set; }
        public string ErrorMessage { get; set; }

        public bool ShouldCreate
        {
            get => _shouldCreate;
            set { _shouldCreate = value; OnPropertyChanged(nameof(ShouldCreate)); }
        }

        public string ViewName
        {
            get => _viewName;
            set { _viewName = value; OnPropertyChanged(nameof(ViewName)); }
        }

        public string SelectedLevel
        {
            get => _selectedLevel;
            set { _selectedLevel = value; OnPropertyChanged(nameof(SelectedLevel)); }
        }

        public string SelectedViewFamily
        {
            get => _selectedViewFamily;
            set { _selectedViewFamily = value; OnPropertyChanged(nameof(SelectedViewFamily)); }
        }

        public string Status
        {
            get => _status;
            set { _status = value; OnPropertyChanged(nameof(Status)); }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
