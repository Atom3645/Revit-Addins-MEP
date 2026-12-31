using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using SmartSetup.Services;

namespace SmartSetup.UI
{
    /// <summary>
    /// Dialog for selecting a reference sheet for view alignment
    /// </summary>
    public partial class ReferenceSheetDialog : Window
    {
        private readonly Document _doc;
        private readonly ViewAlignmentService _alignmentService;
        private List<SheetInfo> _sheets;

        /// <summary>
        /// The selected reference sheet ID
        /// </summary>
        public ElementId SelectedSheetId { get; private set; }

        public ReferenceSheetDialog(Document doc)
        {
            InitializeComponent();

            _doc = doc;
            _alignmentService = new ViewAlignmentService(doc);

            LoadSheets();

            SheetsListView.SelectionChanged += SheetsListView_SelectionChanged;
        }

        private void LoadSheets()
        {
            var sheets = _alignmentService.GetSheetsWithViewports();

            _sheets = sheets.Select(s => new SheetInfo
            {
                Id = s.Id,
                SheetNumber = s.SheetNumber,
                Name = s.Name,
                ViewCount = s.GetAllViewports().Count
            })
            .OrderBy(s => s.SheetNumber)
            .ToList();

            SheetsListView.ItemsSource = _sheets;
        }

        private void SheetsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SheetsListView.SelectedItem is SheetInfo selected)
            {
                // Get placement info for preview
                var placements = _alignmentService.GetPlacementFromReferenceSheet(selected.Id);

                if (placements.Count > 0)
                {
                    var viewTypes = placements
                        .GroupBy(p => p.ViewType)
                        .Select(g => $"{g.Key}: {g.Count()}")
                        .ToList();

                    InfoText.Text = $"This sheet has {placements.Count} viewport(s):\n" +
                                    string.Join(", ", viewTypes) +
                                    "\n\nView positions from this sheet will be used as alignment reference.";
                }
                else
                {
                    InfoText.Text = "This sheet has no viewports.";
                }
            }
            else
            {
                InfoText.Text = "Select a sheet to see view placement details.";
            }
        }

        private void SetReferenceButton_Click(object sender, RoutedEventArgs e)
        {
            if (SheetsListView.SelectedItem is SheetInfo selected)
            {
                SelectedSheetId = selected.Id;

                MessageBox.Show(
                    $"Reference sheet set to: {selected.SheetNumber} - {selected.Name}\n\n" +
                    "New sheets will use this sheet's view positions for alignment.",
                    "Reference Set",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                DialogResult = true;
                Close();
            }
            else
            {
                MessageBox.Show(
                    "Please select a sheet first.",
                    "No Selection",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        /// <summary>
        /// Helper class for sheet info display
        /// </summary>
        private class SheetInfo
        {
            public ElementId Id { get; set; }
            public string SheetNumber { get; set; }
            public string Name { get; set; }
            public int ViewCount { get; set; }
        }
    }
}
