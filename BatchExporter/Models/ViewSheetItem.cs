using System.ComponentModel;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;

namespace BatchExporter.Models
{
    /// <summary>
    /// Represents a view or sheet for selection in the export dialog
    /// </summary>
    public class ViewSheetItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _customFileName;

        public ElementId Id { get; set; }
        public string Name { get; set; }
        public string Number { get; set; }
        public string Type { get; set; }
        public string Category { get; set; }
        public string Revision { get; set; }
        public string IssuedBy { get; set; }
        public string IssuedTo { get; set; }
        public bool IsSheet { get; set; }
        public ViewType ViewType { get; set; }
        public string SheetSize { get; set; }

        // Additional view properties
        public string ViewTypeName { get; set; }  // For filtering: "FloorPlan", "Section", etc.
        public string ViewScale { get; set; }     // e.g., "1:100"
        public string DetailLevel { get; set; }   // "Coarse", "Medium", "Fine"
        public string Discipline { get; set; }    // "Architectural", "Structural", etc.

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CustomFileName
        {
            get => _customFileName;
            set
            {
                if (_customFileName != value)
                {
                    _customFileName = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Display name combining number and name
        /// </summary>
        public string DisplayName => IsSheet
            ? $"{Number} - {Name}"
            : Name;

        /// <summary>
        /// Creates export filename based on naming rule or custom file name
        /// </summary>
        public string GetExportFileName(string namingRule, string projectName = "", string currentDate = "")
        {
            // Use custom file name if provided
            if (!string.IsNullOrWhiteSpace(CustomFileName))
            {
                return SanitizeFileName(CustomFileName);
            }

            if (string.IsNullOrEmpty(namingRule))
            {
                return SanitizeFileName(DisplayName);
            }

            string result = namingRule
                .Replace("{SheetNumber}", Number ?? "")
                .Replace("{SheetName}", Name ?? "")
                .Replace("{ViewName}", Name ?? "")
                .Replace("{Revision}", Revision ?? "")
                .Replace("{IssuedBy}", IssuedBy ?? "")
                .Replace("{IssuedTo}", IssuedTo ?? "")
                .Replace("{Type}", Type ?? "")
                .Replace("{Category}", Category ?? "")
                .Replace("{ProjectName}", projectName ?? "")
                .Replace("{Date}", currentDate ?? "")
                .Replace("{Size}", SheetSize ?? "");

            return SanitizeFileName(result);
        }

        private string SanitizeFileName(string fileName)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars())
            {
                fileName = fileName.Replace(c, '_');
            }
            // Also remove curly braces that might remain from unresolved placeholders
            fileName = fileName.Replace("{", "").Replace("}", "");
            return fileName.Trim();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
