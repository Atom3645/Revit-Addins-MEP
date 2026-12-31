using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using PipeAnnotator.Models;
using PipeAnnotator.Services;

namespace PipeAnnotator.UI
{
    /// <summary>
    /// View item for the view list
    /// </summary>
    public class ViewItem : INotifyPropertyChanged
    {
        private bool _isSelected;

        public View View { get; }
        public string DisplayName { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                }
            }
        }

        public bool IsVisible { get; set; } = true;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ViewItem(View view)
        {
            View = view;
            DisplayName = $"{view.ViewType} | {view.Name}";
        }
    }

    public partial class FireProtectionTagDialog : Window
    {
        private readonly Document _doc;
        private readonly View _activeView;
        private readonly List<FamilySymbol> _tagTypes;
        private readonly ObservableCollection<ViewItem> _allViews;
        private readonly ObservableCollection<ViewItem> _filteredViews;

        public FamilySymbol? SelectedTagType { get; private set; }
        public List<View> SelectedViews { get; private set; } = new List<View>();

        public FireProtectionTagDialog(Document doc, View activeView, List<FamilySymbol> tagTypes)
        {
            InitializeComponent();

            _doc = doc;
            _activeView = activeView;
            _tagTypes = tagTypes;

            // Populate tag types
            foreach (var tagType in tagTypes)
            {
                TagTypeComboBox.Items.Add(FireProtectionTagger.GetTagTypeName(tagType));
            }
            TagTypeComboBox.SelectedIndex = 0;

            // Get all taggable views
            var taggableViewTypes = new[]
            {
                ViewType.FloorPlan, ViewType.CeilingPlan, ViewType.EngineeringPlan,
                ViewType.AreaPlan, ViewType.Section, ViewType.Elevation
            };

            var views = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate && taggableViewTypes.Contains(v.ViewType))
                .OrderBy(v => v.ViewType.ToString())
                .ThenBy(v => v.Name)
                .Select(v => new ViewItem(v))
                .ToList();

            _allViews = new ObservableCollection<ViewItem>(views);
            _filteredViews = new ObservableCollection<ViewItem>(views);

            // Select active view by default
            var activeViewItem = _allViews.FirstOrDefault(v => v.View.Id == activeView.Id);
            if (activeViewItem != null)
            {
                activeViewItem.IsSelected = true;
            }

            ViewListBox.ItemsSource = _filteredViews;
            UpdateSelectionCount();
        }

        public TaggingSettings GetSettings()
        {
            var settings = new TaggingSettings();

            if (double.TryParse(MinLengthTextBox.Text, out var minLength))
            {
                settings.MinPipeLengthMm = minLength;
            }

            var keywords = KeywordsTextBox.Text
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(k => k.Trim().ToLowerInvariant())
                .Where(k => !string.IsNullOrEmpty(k))
                .ToList();

            if (keywords.Count > 0)
            {
                settings.FireProtectionKeywords = keywords;
            }

            return settings;
        }

        private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            var filter = FilterTextBox.Text.ToLowerInvariant();

            _filteredViews.Clear();
            foreach (var view in _allViews)
            {
                if (string.IsNullOrEmpty(filter) || view.DisplayName.ToLowerInvariant().Contains(filter))
                {
                    _filteredViews.Add(view);
                }
            }

            UpdateSelectionCount();
        }

        private void UpdateSelectionCount()
        {
            var count = _allViews.Count(v => v.IsSelected);
            SelectionCountText.Text = $"{count} view(s) selected";
        }

        private void SelectAllShown_Click(object sender, RoutedEventArgs e)
        {
            foreach (var view in _filteredViews)
            {
                view.IsSelected = true;
            }
            UpdateSelectionCount();
        }

        private void ClearShown_Click(object sender, RoutedEventArgs e)
        {
            foreach (var view in _filteredViews)
            {
                view.IsSelected = false;
            }
            UpdateSelectionCount();
        }

        private void CurrentViewOnly_Click(object sender, RoutedEventArgs e)
        {
            foreach (var view in _allViews)
            {
                view.IsSelected = view.View.Id == _activeView.Id;
            }
            UpdateSelectionCount();
        }

        private void PlaceTags_Click(object sender, RoutedEventArgs e)
        {
            SelectedViews = _allViews.Where(v => v.IsSelected).Select(v => v.View).ToList();

            if (SelectedViews.Count == 0)
            {
                MessageBox.Show("Please select at least one view.", "No Views Selected",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (TagTypeComboBox.SelectedIndex >= 0)
            {
                SelectedTagType = _tagTypes[TagTypeComboBox.SelectedIndex];
            }

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
