using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;

namespace BatchExporter.UI
{
    public partial class CustomFileNameDialog : Window
    {
        private readonly Document _doc;
        private List<ParameterInfo> _allParameters;
        private List<ParameterInfo> _filteredParameters;
        private ObservableCollection<SelectedParameter> _selectedParameters;

        public string ResultNamingRule { get; private set; }

        public CustomFileNameDialog(Document doc)
        {
            InitializeComponent();
            _doc = doc;
            _selectedParameters = new ObservableCollection<SelectedParameter>();
            SelectedParametersList.ItemsSource = _selectedParameters;

            LoadParameters();
            UpdatePreview();
        }

        private void LoadParameters()
        {
            _allParameters = new List<ParameterInfo>();

            // Sheet parameters
            AddSheetParameters();

            // Project Information parameters
            AddProjectParameters();

            // View parameters
            AddViewParameters();

            // Sort and display
            _allParameters = _allParameters.OrderBy(p => p.Category).ThenBy(p => p.Name).ToList();
            _filteredParameters = _allParameters.ToList();
            RefreshParameterList();
        }

        private void AddSheetParameters()
        {
            var sheetParams = new[]
            {
                new ParameterInfo { Name = "Sheet Number", Category = "Sheet", Token = "{SheetNumber}", SampleValue = "A101" },
                new ParameterInfo { Name = "Sheet Name", Category = "Sheet", Token = "{SheetName}", SampleValue = "GROUND FLOOR PLAN" },
                new ParameterInfo { Name = "Current Revision", Category = "Sheet", Token = "{Revision}", SampleValue = "P00" },
                new ParameterInfo { Name = "Current Revision Date", Category = "Sheet", Token = "{RevisionDate}", SampleValue = "2026-12-08" },
                new ParameterInfo { Name = "Current Revision Description", Category = "Sheet", Token = "{RevisionDesc}", SampleValue = "Issued for Construction" },
                new ParameterInfo { Name = "Drawn By", Category = "Sheet", Token = "{DrawnBy}", SampleValue = "JV" },
                new ParameterInfo { Name = "Checked By", Category = "Sheet", Token = "{CheckedBy}", SampleValue = "AS" },
                new ParameterInfo { Name = "Designed By", Category = "Sheet", Token = "{DesignedBy}", SampleValue = "MK" },
                new ParameterInfo { Name = "Approved By", Category = "Sheet", Token = "{ApprovedBy}", SampleValue = "PM" },
                new ParameterInfo { Name = "Sheet Issue Date", Category = "Sheet", Token = "{IssueDate}", SampleValue = "2026-12-08" },
                new ParameterInfo { Name = "Scale", Category = "Sheet", Token = "{Scale}", SampleValue = "1:100" },
            };
            _allParameters.AddRange(sheetParams);

            // Try to get actual sheet parameters from document
            try
            {
                var sheet = new FilteredElementCollector(_doc)
                    .OfClass(typeof(ViewSheet))
                    .Cast<ViewSheet>()
                    .FirstOrDefault();

                if (sheet != null)
                {
                    foreach (Parameter param in sheet.Parameters)
                    {
                        if (param.Definition != null &&
                            !_allParameters.Any(p => p.Name == param.Definition.Name))
                        {
                            var value = GetParameterValue(param);
                            _allParameters.Add(new ParameterInfo
                            {
                                Name = param.Definition.Name,
                                Category = "Sheet",
                                Token = "{" + param.Definition.Name.Replace(" ", "") + "}",
                                SampleValue = string.IsNullOrEmpty(value) ? "(empty)" : value
                            });
                        }
                    }
                }
            }
            catch { }
        }

        private void AddProjectParameters()
        {
            try
            {
                var projectInfo = _doc.ProjectInformation;
                if (projectInfo != null)
                {
                    // Built-in project info
                    _allParameters.Add(new ParameterInfo
                    {
                        Name = "Project Name",
                        Category = "Project",
                        Token = "{ProjectName}",
                        SampleValue = projectInfo.Name ?? "Project"
                    });

                    _allParameters.Add(new ParameterInfo
                    {
                        Name = "Project Number",
                        Category = "Project",
                        Token = "{ProjectNumber}",
                        SampleValue = projectInfo.Number ?? "P001"
                    });

                    _allParameters.Add(new ParameterInfo
                    {
                        Name = "Client Name",
                        Category = "Project",
                        Token = "{ClientName}",
                        SampleValue = projectInfo.ClientName ?? "Client"
                    });

                    _allParameters.Add(new ParameterInfo
                    {
                        Name = "Building Name",
                        Category = "Project",
                        Token = "{BuildingName}",
                        SampleValue = projectInfo.BuildingName ?? "Building"
                    });

                    _allParameters.Add(new ParameterInfo
                    {
                        Name = "Project Address",
                        Category = "Project",
                        Token = "{Address}",
                        SampleValue = projectInfo.Address ?? "Address"
                    });

                    _allParameters.Add(new ParameterInfo
                    {
                        Name = "Author",
                        Category = "Project",
                        Token = "{Author}",
                        SampleValue = projectInfo.Author ?? "Author"
                    });

                    // Custom project parameters
                    foreach (Parameter param in projectInfo.Parameters)
                    {
                        if (param.Definition != null &&
                            !_allParameters.Any(p => p.Name == param.Definition.Name))
                        {
                            var value = GetParameterValue(param);
                            _allParameters.Add(new ParameterInfo
                            {
                                Name = param.Definition.Name,
                                Category = "Project",
                                Token = "{" + param.Definition.Name.Replace(" ", "") + "}",
                                SampleValue = string.IsNullOrEmpty(value) ? "(empty)" : value
                            });
                        }
                    }
                }
            }
            catch { }

            // Add date/time parameters
            _allParameters.Add(new ParameterInfo
            {
                Name = "Export Date",
                Category = "Project",
                Token = "{Date}",
                SampleValue = DateTime.Now.ToString("yyyy-MM-dd")
            });

            _allParameters.Add(new ParameterInfo
            {
                Name = "Export Time",
                Category = "Project",
                Token = "{Time}",
                SampleValue = DateTime.Now.ToString("HH-mm")
            });
        }

        private void AddViewParameters()
        {
            var viewParams = new[]
            {
                new ParameterInfo { Name = "View Name", Category = "View", Token = "{ViewName}", SampleValue = "Level 1" },
                new ParameterInfo { Name = "View Type", Category = "View", Token = "{ViewType}", SampleValue = "Floor Plan" },
                new ParameterInfo { Name = "View Scale", Category = "View", Token = "{ViewScale}", SampleValue = "1:100" },
                new ParameterInfo { Name = "Detail Level", Category = "View", Token = "{DetailLevel}", SampleValue = "Fine" },
                new ParameterInfo { Name = "Discipline", Category = "View", Token = "{Discipline}", SampleValue = "Coordination" },
                new ParameterInfo { Name = "Phase", Category = "View", Token = "{Phase}", SampleValue = "New Construction" },
            };
            _allParameters.AddRange(viewParams);
        }

        private string GetParameterValue(Parameter param)
        {
            if (param == null || !param.HasValue) return "";

            switch (param.StorageType)
            {
                case StorageType.String:
                    return param.AsString() ?? "";
                case StorageType.Integer:
                    return param.AsInteger().ToString();
                case StorageType.Double:
                    return param.AsDouble().ToString("F2");
                case StorageType.ElementId:
                    return param.AsValueString() ?? "";
                default:
                    return "";
            }
        }

        private void RefreshParameterList()
        {
            ParameterList.Items.Clear();
            foreach (var param in _filteredParameters)
            {
                // Show just the parameter name (cleaner like DiRoots)
                ParameterList.Items.Add(param.Name);
            }
        }

        private void ParameterCategory_Changed(object sender, SelectionChangedEventArgs e)
        {
            ApplyFilters();
        }

        private void ParameterSearch_Changed(object sender, TextChangedEventArgs e)
        {
            ApplyFilters();
        }

        private void ApplyFilters()
        {
            if (_allParameters == null) return;

            var categoryIndex = ParameterCategoryCombo.SelectedIndex;
            var searchText = ParameterSearchBox.Text?.ToLowerInvariant() ?? "";

            _filteredParameters = _allParameters.Where(p =>
            {
                // Category filter
                bool matchesCategory = categoryIndex == 0 ||
                    (categoryIndex == 1 && p.Category == "Sheet") ||
                    (categoryIndex == 2 && p.Category == "Project") ||
                    (categoryIndex == 3 && p.Category == "View");

                // Search filter (fuzzy - all words must be present)
                bool matchesSearch = true;
                if (!string.IsNullOrEmpty(searchText))
                {
                    var searchWords = searchText.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    var paramNameLower = p.Name.ToLowerInvariant();
                    matchesSearch = searchWords.All(word => paramNameLower.Contains(word));
                }

                return matchesCategory && matchesSearch;
            }).ToList();

            RefreshParameterList();
        }

        private void AddParameter_Click(object sender, RoutedEventArgs e)
        {
            if (ParameterList.SelectedIndex < 0) return;

            var selectedIndex = ParameterList.SelectedIndex;
            if (selectedIndex < _filteredParameters.Count)
            {
                var param = _filteredParameters[selectedIndex];

                // Check if already added
                if (_selectedParameters.Any(p => p.Token == param.Token)) return;

                _selectedParameters.Add(new SelectedParameter
                {
                    Name = param.Name,
                    Token = param.Token,
                    SampleValue = param.SampleValue,
                    Prefix = "",
                    Suffix = "",
                    Separator = "-"
                });

                UpdatePreview();
            }
        }

        private void ParameterList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            AddParameter_Click(sender, e);
        }

        private void RemoveParameter_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedParametersList.SelectedIndex >= 0)
            {
                _selectedParameters.RemoveAt(SelectedParametersList.SelectedIndex);
                UpdatePreview();
            }
        }

        private void MoveUp_Click(object sender, RoutedEventArgs e)
        {
            int index = SelectedParametersList.SelectedIndex;
            if (index > 0)
            {
                var item = _selectedParameters[index];
                _selectedParameters.RemoveAt(index);
                _selectedParameters.Insert(index - 1, item);
                SelectedParametersList.SelectedIndex = index - 1;
                UpdatePreview();
            }
        }

        private void MoveDown_Click(object sender, RoutedEventArgs e)
        {
            int index = SelectedParametersList.SelectedIndex;
            if (index >= 0 && index < _selectedParameters.Count - 1)
            {
                var item = _selectedParameters[index];
                _selectedParameters.RemoveAt(index);
                _selectedParameters.Insert(index + 1, item);
                SelectedParametersList.SelectedIndex = index + 1;
                UpdatePreview();
            }
        }

        private void MoveTop_Click(object sender, RoutedEventArgs e)
        {
            int index = SelectedParametersList.SelectedIndex;
            if (index > 0)
            {
                var item = _selectedParameters[index];
                _selectedParameters.RemoveAt(index);
                _selectedParameters.Insert(0, item);
                SelectedParametersList.SelectedIndex = 0;
                UpdatePreview();
            }
        }

        private void MoveBottom_Click(object sender, RoutedEventArgs e)
        {
            int index = SelectedParametersList.SelectedIndex;
            if (index >= 0 && index < _selectedParameters.Count - 1)
            {
                var item = _selectedParameters[index];
                _selectedParameters.RemoveAt(index);
                _selectedParameters.Add(item);
                SelectedParametersList.SelectedIndex = _selectedParameters.Count - 1;
                UpdatePreview();
            }
        }

        private void SeparatorCombo_Changed(object sender, SelectionChangedEventArgs e)
        {
            UpdatePreview();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            UpdatePreview();
        }

        private void ParameterOption_Changed(object sender, EventArgs e)
        {
            UpdatePreview();
        }

        private void ParameterOption_Changed(object sender, SelectionChangedEventArgs e)
        {
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            if (_selectedParameters == null || _selectedParameters.Count == 0)
            {
                PreviewText.Text = "(No parameters selected)";
                return;
            }

            var parts = new List<string>();
            for (int i = 0; i < _selectedParameters.Count; i++)
            {
                var p = _selectedParameters[i];
                var part = p.Prefix + p.SampleValue + p.Suffix;
                parts.Add(part);
            }

            // Join with separators
            var result = "";
            for (int i = 0; i < parts.Count; i++)
            {
                result += parts[i];
                if (i < parts.Count - 1)
                {
                    result += _selectedParameters[i].Separator ?? "-";
                }
            }

            PreviewText.Text = result + ".pdf";
        }

        private string BuildNamingRule()
        {
            if (_selectedParameters == null || _selectedParameters.Count == 0)
                return "{SheetNumber} - {SheetName}";

            var parts = new List<string>();
            for (int i = 0; i < _selectedParameters.Count; i++)
            {
                var p = _selectedParameters[i];
                var part = p.Prefix + p.Token + p.Suffix;
                parts.Add(part);
            }

            var result = "";
            for (int i = 0; i < parts.Count; i++)
            {
                result += parts[i];
                if (i < parts.Count - 1)
                {
                    result += _selectedParameters[i].Separator ?? "-";
                }
            }

            return result;
        }

        private void OK_Click(object sender, RoutedEventArgs e)
        {
            ResultNamingRule = BuildNamingRule();
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }

    public class ParameterInfo
    {
        public string Name { get; set; }
        public string Category { get; set; }
        public string Token { get; set; }
        public string SampleValue { get; set; }
    }

    public class SelectedParameter : INotifyPropertyChanged
    {
        private string _prefix;
        private string _suffix;
        private string _separator;

        public string Name { get; set; }
        public string Token { get; set; }
        public string SampleValue { get; set; }

        public string Prefix
        {
            get => _prefix;
            set { _prefix = value; OnPropertyChanged(); }
        }

        public string Suffix
        {
            get => _suffix;
            set { _suffix = value; OnPropertyChanged(); }
        }

        public string Separator
        {
            get => _separator;
            set { _separator = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
