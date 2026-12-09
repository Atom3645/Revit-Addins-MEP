using System.ComponentModel;
using Autodesk.Revit.DB;

namespace BatchExporter.Models
{
    /// <summary>
    /// Represents an item in the export preview grid (like ProSheets Create tab)
    /// </summary>
    public class ExportPreviewItem : INotifyPropertyChanged
    {
        private int _progress;
        private string _progressText = "";
        private string _status = "Pending";

        public ElementId ViewId { get; set; }
        public string Number { get; set; }
        public string Name { get; set; }
        public string ExportFormat { get; set; }
        public string SheetSize { get; set; }
        public string Orientation { get; set; }
        public string FileName { get; set; }

        public int Progress
        {
            get => _progress;
            set
            {
                _progress = value;
                OnPropertyChanged(nameof(Progress));
            }
        }

        public string ProgressText
        {
            get => _progressText;
            set
            {
                _progressText = value;
                OnPropertyChanged(nameof(ProgressText));
            }
        }

        public string Status
        {
            get => _status;
            set
            {
                _status = value;
                OnPropertyChanged(nameof(Status));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        /// <summary>
        /// Create preview items from a ViewSheetItem for each selected format
        /// </summary>
        public static ExportPreviewItem FromViewSheetItem(ViewSheetItem item, string format, string namingRule)
        {
            return new ExportPreviewItem
            {
                ViewId = item.Id,
                Number = item.Number ?? item.Name,
                Name = item.Name,
                ExportFormat = format,
                SheetSize = item.SheetSize ?? "Auto",
                Orientation = GetOrientation(item.SheetSize),
                FileName = item.GetExportFileName(namingRule),
                Progress = 0,
                ProgressText = "",
                Status = "Pending"
            };
        }

        private static string GetOrientation(string sheetSize)
        {
            if (string.IsNullOrEmpty(sheetSize)) return "Landscape";

            // Most standard sizes are landscape by default
            return "Landscape";
        }
    }
}
