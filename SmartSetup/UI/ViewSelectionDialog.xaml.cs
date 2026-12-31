using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using SmartSetup.Models;

namespace SmartSetup.UI
{
    /// <summary>
    /// Dialog for selecting views to place on a sheet
    /// </summary>
    public partial class ViewSelectionDialog : Window
    {
        private readonly Document _doc;
        private readonly SheetDefinition _sheetDefinition;
        private readonly List<View> _allViews;
        private ObservableCollection<ViewSelectionItem> _viewItems;
        private List<ViewSelectionItem> _allViewItems;

        public ViewSelectionDialog(Document doc, SheetDefinition sheetDefinition, List<View> allViews)
        {
            InitializeComponent();

            _doc = doc;
            _sheetDefinition = sheetDefinition;
            _allViews = allViews;

            HeaderText.Text = $"Select Views for: {sheetDefinition.SheetNumber} - {sheetDefinition.SheetName}";
            KeywordsText.Text = string.Join(", ", sheetDefinition.Keywords);

            LoadViews();
        }

        private void LoadViews()
        {
            _allViewItems = new List<ViewSelectionItem>();

            // Add matched views first (sorted by score)
            var matchedViewIds = new HashSet<long>(_sheetDefinition.MatchedViews.Select(m => (long)m.ViewId));

            foreach (var match in _sheetDefinition.MatchedViews.OrderByDescending(m => m.MatchScore))
            {
                _allViewItems.Add(new ViewSelectionItem(match));
            }

            // Add remaining views (not in matches)
            foreach (var view in _allViews)
            {
                if (!matchedViewIds.Contains(view.Id.Value))
                {
                    var item = new ViewSelectionItem(view);
                    _allViewItems.Add(item);
                }
            }

            ApplyFilter();
        }

        private void ApplyFilter()
        {
            var filter = FilterTextBox.Text?.Trim().ToLowerInvariant() ?? "";
            var showAll = ShowAllCheckBox.IsChecked == true;

            IEnumerable<ViewSelectionItem> filtered = _allViewItems;

            // If not showing all, only show matches or selected
            if (!showAll)
            {
                filtered = filtered.Where(v => v.MatchScore > 0 || v.IsSelected);
            }

            // Apply text filter
            if (!string.IsNullOrEmpty(filter))
            {
                filtered = filtered.Where(v =>
                    v.ViewName.ToLowerInvariant().Contains(filter) ||
                    v.ViewType.ToLowerInvariant().Contains(filter));
            }

            _viewItems = new ObservableCollection<ViewSelectionItem>(filtered);
            ViewsListView.ItemsSource = _viewItems;
        }

        private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplyFilter();
        }

        private void ShowAllCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            ApplyFilter();
        }

        private void ViewCheckBox_Click(object sender, RoutedEventArgs e)
        {
            // Update underlying match result
            var checkbox = sender as CheckBox;
            var item = checkbox?.DataContext as ViewSelectionItem;

            if (item != null)
            {
                var match = _sheetDefinition.MatchedViews.FirstOrDefault(m => m.ViewId == item.ViewId);
                if (match != null)
                {
                    match.IsSelected = item.IsSelected;
                }
                else if (item.IsSelected)
                {
                    // Add as new match
                    _sheetDefinition.MatchedViews.Add(new ViewMatchResult
                    {
                        ViewId = item.ViewId,
                        ViewName = item.ViewName,
                        ViewType = item.ViewType,
                        MatchScore = 0,
                        IsSelected = true,
                        AlreadyPlaced = item.AlreadyPlaced,
                        PlacedOnSheet = item.PlacedOnSheet
                    });
                }
            }
        }

        private void SelectAllMatches_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _allViewItems.Where(v => v.MatchScore >= 50 && !v.AlreadyPlaced))
            {
                item.IsSelected = true;
            }
            ApplyFilter();
        }

        private void ClearSelection_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in _allViewItems)
            {
                item.IsSelected = false;
            }
            ApplyFilter();
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            // Update all match results with current selections
            foreach (var item in _allViewItems)
            {
                var match = _sheetDefinition.MatchedViews.FirstOrDefault(m => m.ViewId == item.ViewId);
                if (match != null)
                {
                    match.IsSelected = item.IsSelected;
                }
                else if (item.IsSelected)
                {
                    _sheetDefinition.MatchedViews.Add(new ViewMatchResult
                    {
                        ViewId = item.ViewId,
                        ViewName = item.ViewName,
                        ViewType = item.ViewType,
                        MatchScore = 0,
                        IsSelected = true,
                        AlreadyPlaced = item.AlreadyPlaced,
                        PlacedOnSheet = item.PlacedOnSheet
                    });
                }
            }

            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }

    /// <summary>
    /// View item for selection list
    /// </summary>
    public class ViewSelectionItem : INotifyPropertyChanged
    {
        private bool _isSelected;

        public int ViewId { get; set; }
        public string ViewName { get; set; }
        public string ViewType { get; set; }
        public int MatchScore { get; set; }
        public bool AlreadyPlaced { get; set; }
        public string PlacedOnSheet { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }

        public string MatchScoreDisplay => MatchScore > 0 ? $"{MatchScore}%" : "-";

        public string PlacementStatus
        {
            get
            {
                if (AlreadyPlaced)
                    return $"On {PlacedOnSheet}";
                return "Available";
            }
        }

        public ViewSelectionItem(ViewMatchResult match)
        {
            ViewId = match.ViewId;
            ViewName = match.ViewName;
            ViewType = match.ViewType;
            MatchScore = match.MatchScore;
            AlreadyPlaced = match.AlreadyPlaced;
            PlacedOnSheet = match.PlacedOnSheet;
            IsSelected = match.IsSelected;
        }

        public ViewSelectionItem(View view)
        {
            ViewId = (int)view.Id.Value;
            ViewName = view.Name;
            ViewType = view.ViewType.ToString();
            MatchScore = 0;
            AlreadyPlaced = false;
            PlacedOnSheet = "";
            IsSelected = false;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
