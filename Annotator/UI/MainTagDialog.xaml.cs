using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using PipeAnnotator.Models;
using PipeAnnotator.Services;

namespace PipeAnnotator.UI
{
    public partial class MainTagDialog : Window
    {
        private readonly Document _doc;
        private readonly View _activeView;
        private readonly List<FamilySymbol> _tagTypes;
        private readonly ObservableCollection<ViewItem> _allViews;
        private readonly ObservableCollection<ViewItem> _filteredViews;

        public FamilySymbol? FireProtectionTagType { get; private set; }
        public FamilySymbol? WaterSupplyTagType { get; private set; }
        public List<View> SelectedViews { get; private set; } = new List<View>();
        public bool TagFireProtection => FireProtectionCheckBox.IsChecked == true;
        public bool TagWaterSupply => WaterSupplyCheckBox.IsChecked == true;

        public MainTagDialog(Document doc, List<View> views, List<FamilySymbol> tagTypes, View activeView)
        {
            InitializeComponent();

            _doc = doc;
            _activeView = activeView;
            _tagTypes = tagTypes;

            // Populate tag type combos
            foreach (var tagType in tagTypes)
            {
                var name = FireProtectionTagger.GetTagTypeName(tagType);
                FireTagTypeComboBox.Items.Add(name);
                WaterTagTypeComboBox.Items.Add(name);
            }
            if (tagTypes.Count > 0)
            {
                FireTagTypeComboBox.SelectedIndex = 0;
                WaterTagTypeComboBox.SelectedIndex = 0;
            }

            // Create view items
            _allViews = new ObservableCollection<ViewItem>(views.Select(v => new ViewItem(v)));
            _filteredViews = new ObservableCollection<ViewItem>(_allViews);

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
            var settings = new TaggingSettings
            {
                MinPipeLengthMm = ParseDouble(MinLengthTextBox.Text, 300),
                LeaderLengthMm = ParseDouble(LeaderLengthTextBox.Text, 750),
                MaxLeaderLengthMm = ParseDouble(MaxLeaderTextBox.Text, 1000),
                MaxTagsPerStack = (int)ParseDouble(MaxStackTextBox.Text, 6),
                StackGapMm = ParseDouble(StackGapTextBox.Text, 100),
                ClusterRadiusMm = ParseDouble(ClusterRadiusTextBox.Text, 3500),
                SkipAlreadyTagged = SkipTaggedCheckBox.IsChecked == true,
                SkipRisers = SkipRisersCheckBox.IsChecked == true
            };

            return settings;
        }

        private static double ParseDouble(string text, double defaultValue)
        {
            return double.TryParse(text, out var value) ? value : defaultValue;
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

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var view in _filteredViews)
            {
                view.IsSelected = true;
            }
            UpdateSelectionCount();
        }

        private void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var view in _filteredViews)
            {
                view.IsSelected = false;
            }
            UpdateSelectionCount();
        }

        private void CurrentView_Click(object sender, RoutedEventArgs e)
        {
            foreach (var view in _allViews)
            {
                view.IsSelected = view.View.Id == _activeView.Id;
            }
            UpdateSelectionCount();
        }

        private void TagPipes_Click(object sender, RoutedEventArgs e)
        {
            if (!TagFireProtection && !TagWaterSupply)
            {
                MessageBox.Show("Please select at least one system to tag.", "No System Selected",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SelectedViews = _allViews.Where(v => v.IsSelected).Select(v => v.View).ToList();

            if (SelectedViews.Count == 0)
            {
                MessageBox.Show("Please select at least one view.", "No Views Selected",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (TagFireProtection && FireTagTypeComboBox.SelectedIndex >= 0)
            {
                FireProtectionTagType = _tagTypes[FireTagTypeComboBox.SelectedIndex];
            }

            if (TagWaterSupply && WaterTagTypeComboBox.SelectedIndex >= 0)
            {
                WaterSupplyTagType = _tagTypes[WaterTagTypeComboBox.SelectedIndex];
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
