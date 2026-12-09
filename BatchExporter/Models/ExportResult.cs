using System;

namespace BatchExporter.Models
{
    /// <summary>
    /// Result of a single export operation
    /// </summary>
    public class ExportResult
    {
        public bool Success { get; set; }
        public string FileName { get; set; }
        public string FilePath { get; set; }
        public ExportFormat Format { get; set; }
        public string ViewName { get; set; }
        public string ErrorMessage { get; set; }
        public TimeSpan Duration { get; set; }

        public static ExportResult Succeeded(string viewName, string filePath, ExportFormat format, TimeSpan duration)
        {
            return new ExportResult
            {
                Success = true,
                ViewName = viewName,
                FilePath = filePath,
                FileName = System.IO.Path.GetFileName(filePath),
                Format = format,
                Duration = duration
            };
        }

        public static ExportResult Failed(string viewName, ExportFormat format, string errorMessage)
        {
            return new ExportResult
            {
                Success = false,
                ViewName = viewName,
                Format = format,
                ErrorMessage = errorMessage
            };
        }
    }
}
