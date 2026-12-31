using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Autodesk.Revit.DB;
using PipeAnnotator.Models;
using PipeAnnotator.Services;

namespace PipeAnnotator.UI
{
    public partial class WaterSupplyTagDialog : Window
    {
        private readonly Document _doc;
        private readonly View _activeView;
        private readonly List<FamilySymbol> _tagTypes;

        public FamilySymbol? SelectedTagType { get; private set; }

        public WaterSupplyTagDialog(Document doc, View activeView, List<FamilySymbol> tagTypes)
        {
            InitializeComponent();

            _doc = doc;
            _activeView = activeView;
            _tagTypes = tagTypes;

            ActiveViewText.Text = $"Active view: {activeView.Name}";

            // Populate tag types
            foreach (var tagType in tagTypes)
            {
                TagTypeComboBox.Items.Add(FireProtectionTagger.GetTagTypeName(tagType));
            }
            TagTypeComboBox.SelectedIndex = 0;
        }

        public TaggingSettings GetSettings()
        {
            var settings = new TaggingSettings();

            // Parse numeric values with defaults
            settings.MinPipeLengthMm = ParseDouble(MinLengthTextBox.Text, 300);
            settings.LeaderLengthMm = ParseDouble(LeaderLengthTextBox.Text, 750);
            settings.MaxLeaderLengthMm = ParseDouble(MaxLeaderTextBox.Text, 1000);
            settings.MaxTagsPerStack = (int)ParseDouble(MaxStackTextBox.Text, 6);
            settings.StackGapMm = ParseDouble(StackGapTextBox.Text, 100);
            settings.ClusterRadiusMm = ParseDouble(ClusterRadiusTextBox.Text, 3500);

            // Parse keywords
            var includeKeywords = KeywordsTextBox.Text
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(k => k.Trim().ToLowerInvariant())
                .Where(k => !string.IsNullOrEmpty(k))
                .ToList();

            if (includeKeywords.Count > 0)
            {
                settings.WaterSupplyKeywords = includeKeywords;
            }

            var excludeKeywords = ExcludeKeywordsTextBox.Text
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(k => k.Trim().ToLowerInvariant())
                .Where(k => !string.IsNullOrEmpty(k))
                .ToList();

            if (excludeKeywords.Count > 0)
            {
                settings.ExcludeKeywords = excludeKeywords;
            }

            return settings;
        }

        private static double ParseDouble(string text, double defaultValue)
        {
            return double.TryParse(text, out var value) ? value : defaultValue;
        }

        private void PlaceTags_Click(object sender, RoutedEventArgs e)
        {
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
