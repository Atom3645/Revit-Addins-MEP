using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BatchExporter.AccTracker.Models;
using BatchExporter.AccTracker.Services;
using Microsoft.Win32;

namespace BatchExporter.AccTracker.UI
{
    /// <summary>
    /// Interaction logic for TrackerWindow.xaml
    /// </summary>
    public partial class TrackerWindow : Window
    {
        private readonly UIDocument _uidoc;
        private readonly Document _doc;
        private TrackerConfig _config;
        private TrackerService _trackerService;
        private ObservableCollection<TrackedParameter> _parameters;

        public TrackerWindow(UIDocument uidoc)
        {
            InitializeComponent();

            _uidoc = uidoc;
            _doc = uidoc.Document;

            LoadConfig();
            InitializeUI();
        }

        private void LoadConfig()
        {
            _config = TrackerConfig.Load();
            _trackerService = new TrackerService(_doc, _config);

            // Wire up events
            _trackerService.StatusChanged += (s, msg) => UpdateStatus(msg);
            _trackerService.ProgressChanged += (s, pct) => UpdateProgress(pct);
        }

        private void InitializeUI()
        {
            // Excel path
            txtExcelPath.Text = _config.ExcelFilePath;

            // Categories
            foreach (ListBoxItem item in lstCategories.Items)
            {
                item.IsSelected = _config.TrackedCategories.Contains(item.Content.ToString());
            }

            // Parameters
            _parameters = new ObservableCollection<TrackedParameter>(_config.TrackedParameters);
            dgParameters.ItemsSource = _parameters;

            // ACC Settings
            txtClientId.Text = _config.Acc.ClientId;
            txtClientSecret.Password = _config.Acc.ClientSecret;
            chkCreateIssues.IsChecked = _config.Acc.CreateIssues;
            chkUpdateDocAttributes.IsChecked = _config.Acc.UpdateDocumentAttributes;
        }

        #region Sync Actions

        private async void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateExcelPath()) return;

            SetBusy(true);
            SaveCurrentConfig();

            try
            {
                var summary = _config.Sync.LogChanges
                    ? _trackerService.ExportToExcel()
                    : _trackerService.ExportToExcel();

                ShowSummary("Export Complete", summary);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Export failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ImportFromExcel_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateExcelPath()) return;
            if (!File.Exists(_config.ExcelFilePath))
            {
                MessageBox.Show("Excel file not found. Export to Excel first.", "File Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var result = MessageBox.Show(
                "This will update Revit elements with values from Excel.\n\nThis action cannot be undone. Continue?",
                "Confirm Import",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;

            SetBusy(true);
            SaveCurrentConfig();

            try
            {
                // Need to run in a transaction
                using (var trans = new Transaction(_doc, "Import from Excel"))
                {
                    trans.Start();

                    var summary = _trackerService.ImportFromExcel();

                    if (summary.HasErrors)
                    {
                        trans.RollBack();
                        ShowSummary("Import Failed", summary);
                    }
                    else
                    {
                        trans.Commit();
                        ShowSummary("Import Complete", summary);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Import failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void SyncToAcc_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateAccSettings()) return;
            if (!File.Exists(_config.ExcelFilePath))
            {
                MessageBox.Show("Excel file not found. Export to Excel first.", "File Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SetBusy(true);
            SaveCurrentConfig();

            try
            {
                var summary = await _trackerService.SyncToAccAsync();
                ShowSummary("ACC Sync Complete", summary);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"ACC sync failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void FullSync_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateExcelPath()) return;

            SetBusy(true);
            SaveCurrentConfig();

            try
            {
                var summary = await _trackerService.FullSyncAsync();
                ShowSummary("Full Sync Complete", summary);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Sync failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        #endregion

        #region ACC Settings

        private async void TestConnection_Click(object sender, RoutedEventArgs e)
        {
            SaveCurrentConfig();

            if (string.IsNullOrEmpty(_config.Acc.ClientId) || string.IsNullOrEmpty(_config.Acc.ClientSecret))
            {
                txtConnectionStatus.Text = "❌ Enter credentials first";
                return;
            }

            txtConnectionStatus.Text = "Testing...";

            try
            {
                var success = await _trackerService.TestAccConnectionAsync();

                if (success)
                {
                    txtConnectionStatus.Text = "✅ Connected";

                    // Load hubs
                    var hubs = await _trackerService.GetAccHubsAsync();
                    cboHub.ItemsSource = hubs;

                    if (!string.IsNullOrEmpty(_config.Acc.AccountId))
                    {
                        cboHub.SelectedItem = hubs.FirstOrDefault(h => h.Id == _config.Acc.AccountId);
                    }
                }
                else
                {
                    txtConnectionStatus.Text = "❌ Failed";
                }
            }
            catch (Exception ex)
            {
                txtConnectionStatus.Text = $"❌ {ex.Message}";
            }
        }

        private async void Hub_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cboHub.SelectedItem is AccHub hub)
            {
                _config.Acc.AccountId = hub.Id;

                try
                {
                    var projects = await _trackerService.GetAccProjectsAsync(hub.Id);
                    cboProject.ItemsSource = projects;

                    if (!string.IsNullOrEmpty(_config.Acc.ProjectId))
                    {
                        cboProject.SelectedItem = projects.FirstOrDefault(p => p.Id == _config.Acc.ProjectId);
                    }
                }
                catch (Exception ex)
                {
                    UpdateStatus($"Error loading projects: {ex.Message}");
                }
            }
        }

        private async void Project_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cboProject.SelectedItem is AccProject project)
            {
                _config.Acc.ProjectId = project.Id;

                try
                {
                    var issueTypes = await _trackerService.GetAccIssueTypesAsync();
                    cboIssueType.ItemsSource = issueTypes;

                    if (!string.IsNullOrEmpty(_config.Acc.IssueTypeId))
                    {
                        cboIssueType.SelectedItem = issueTypes.FirstOrDefault(t => t.Id == _config.Acc.IssueTypeId);
                    }
                }
                catch (Exception ex)
                {
                    UpdateStatus($"Error loading issue types: {ex.Message}");
                }
            }
        }

        #endregion

        #region UI Helpers

        private void BrowseExcel_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                Title = "Select Excel Tracker File",
                FileName = string.IsNullOrEmpty(txtExcelPath.Text) ? "ElementTracker.xlsx" : Path.GetFileName(txtExcelPath.Text)
            };

            if (!string.IsNullOrEmpty(txtExcelPath.Text))
            {
                dialog.InitialDirectory = Path.GetDirectoryName(txtExcelPath.Text);
            }

            if (dialog.ShowDialog() == true)
            {
                txtExcelPath.Text = dialog.FileName;
                _config.ExcelFilePath = dialog.FileName;
            }
        }

        private void OpenExcel_Click(object sender, RoutedEventArgs e)
        {
            if (File.Exists(_config.ExcelFilePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _config.ExcelFilePath,
                    UseShellExecute = true
                });
            }
            else
            {
                MessageBox.Show("Excel file not found. Export first.", "File Not Found", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void AddCommonParams_Click(object sender, RoutedEventArgs e)
        {
            var commonParams = new List<TrackedParameter>
            {
                new TrackedParameter { Name = "Assembly Code", ExcelColumn = "Assembly Code" },
                new TrackedParameter { Name = "Assembly Description", ExcelColumn = "Assembly Desc" },
                new TrackedParameter { Name = "Manufacturer", ExcelColumn = "Manufacturer" },
                new TrackedParameter { Name = "Model", ExcelColumn = "Model" },
                new TrackedParameter { Name = "Cost", ExcelColumn = "Cost" },
                new TrackedParameter { Name = "URL", ExcelColumn = "URL" }
            };

            foreach (var param in commonParams)
            {
                if (!_parameters.Any(p => p.Name == param.Name))
                {
                    _parameters.Add(param);
                }
            }
        }

        private void ResetParams_Click(object sender, RoutedEventArgs e)
        {
            var defaultConfig = new TrackerConfig();
            _parameters.Clear();
            foreach (var param in defaultConfig.TrackedParameters)
            {
                _parameters.Add(param);
            }
        }

        private void SaveSettings_Click(object sender, RoutedEventArgs e)
        {
            SaveCurrentConfig();
            _config.Save();
            UpdateStatus("Settings saved.");
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            SaveCurrentConfig();
            _config.Save();
            Close();
        }

        private void SaveCurrentConfig()
        {
            // Excel path
            _config.ExcelFilePath = txtExcelPath.Text;

            // Categories
            _config.TrackedCategories.Clear();
            foreach (ListBoxItem item in lstCategories.Items)
            {
                if (item.IsSelected)
                {
                    _config.TrackedCategories.Add(item.Content.ToString());
                }
            }

            // Parameters
            _config.TrackedParameters = _parameters.ToList();

            // ACC Settings
            _config.Acc.ClientId = txtClientId.Text;
            _config.Acc.ClientSecret = txtClientSecret.Password;
            _config.Acc.CreateIssues = chkCreateIssues.IsChecked ?? false;
            _config.Acc.UpdateDocumentAttributes = chkUpdateDocAttributes.IsChecked ?? false;

            if (cboHub.SelectedItem is AccHub hub)
            {
                _config.Acc.AccountId = hub.Id;
            }

            if (cboProject.SelectedItem is AccProject project)
            {
                _config.Acc.ProjectId = project.Id;
            }

            if (cboIssueType.SelectedItem is AccIssueType issueType)
            {
                _config.Acc.IssueTypeId = issueType.Id;
            }

            // Recreate service with updated config
            _trackerService?.Dispose();
            _trackerService = new TrackerService(_doc, _config);
            _trackerService.StatusChanged += (s, msg) => UpdateStatus(msg);
            _trackerService.ProgressChanged += (s, pct) => UpdateProgress(pct);
        }

        private bool ValidateExcelPath()
        {
            if (string.IsNullOrWhiteSpace(txtExcelPath.Text))
            {
                MessageBox.Show("Please select an Excel file path.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var dir = Path.GetDirectoryName(txtExcelPath.Text);
            if (!Directory.Exists(dir))
            {
                MessageBox.Show("The selected directory does not exist.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            _config.ExcelFilePath = txtExcelPath.Text;
            return true;
        }

        private bool ValidateAccSettings()
        {
            if (string.IsNullOrEmpty(_config.Acc.ClientId) || string.IsNullOrEmpty(_config.Acc.ClientSecret))
            {
                MessageBox.Show("Please enter APS credentials in ACC Settings tab.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (string.IsNullOrEmpty(_config.Acc.ProjectId))
            {
                MessageBox.Show("Please select an ACC project.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            return true;
        }

        private void SetBusy(bool busy)
        {
            Dispatcher.Invoke(() =>
            {
                btnExportToExcel.IsEnabled = !busy;
                btnImportFromExcel.IsEnabled = !busy;
                btnSyncToAcc.IsEnabled = !busy;
                btnFullSync.IsEnabled = !busy;

                if (!busy)
                {
                    progressBar.Value = 0;
                    txtProgress.Text = "";
                }
            });
        }

        private void UpdateStatus(string message)
        {
            Dispatcher.Invoke(() => txtStatus.Text = message);
        }

        private void UpdateProgress(int percent)
        {
            Dispatcher.Invoke(() =>
            {
                progressBar.Value = percent;
                txtProgress.Text = $"{percent}%";
            });
        }

        private void ShowSummary(string title, SyncSummary summary)
        {
            var message = $"Duration: {summary.Duration.TotalSeconds:F1}s\n\n";

            if (summary.RowsReadFromRevit > 0)
                message += $"• Read from Revit: {summary.RowsReadFromRevit}\n";
            if (summary.RowsCreatedInExcel > 0)
                message += $"• Created in Excel: {summary.RowsCreatedInExcel}\n";
            if (summary.RowsUpdatedInExcel > 0)
                message += $"• Updated in Excel: {summary.RowsUpdatedInExcel}\n";
            if (summary.RowsDeletedFromExcel > 0)
                message += $"• Marked deleted: {summary.RowsDeletedFromExcel}\n";
            if (summary.RowsUpdatedInRevit > 0)
                message += $"• Updated in Revit: {summary.RowsUpdatedInRevit}\n";
            if (summary.IssuesCreatedInAcc > 0)
                message += $"• Issues created in ACC: {summary.IssuesCreatedInAcc}\n";
            if (summary.IssuesUpdatedInAcc > 0)
                message += $"• Issues updated in ACC: {summary.IssuesUpdatedInAcc}\n";

            if (summary.HasErrors)
            {
                message += $"\n⚠️ Errors ({summary.Errors.Count}):\n";
                foreach (var error in summary.Errors.Take(5))
                {
                    message += $"  • {error}\n";
                }
                if (summary.Errors.Count > 5)
                {
                    message += $"  ... and {summary.Errors.Count - 5} more\n";
                }
            }

            var icon = summary.HasErrors ? MessageBoxImage.Warning : MessageBoxImage.Information;
            MessageBox.Show(message, title, MessageBoxButton.OK, icon);
        }

        #endregion

        protected override void OnClosed(EventArgs e)
        {
            _trackerService?.Dispose();
            base.OnClosed(e);
        }
    }
}
