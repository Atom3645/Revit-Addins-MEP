using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace BatchExporter.AccTracker.Models
{
    /// <summary>
    /// Configuration for the ACC-Excel Tracker
    /// </summary>
    public class TrackerConfig
    {
        // Excel file path
        public string ExcelFilePath { get; set; } = "";

        // Categories to track (BuiltInCategory names)
        public List<string> TrackedCategories { get; set; } = new List<string>
        {
            "Doors",
            "Windows",
            "Walls",
            "Rooms",
            "Mechanical Equipment",
            "Plumbing Fixtures"
        };

        // Parameters to export from Revit
        public List<TrackedParameter> TrackedParameters { get; set; } = new List<TrackedParameter>
        {
            new TrackedParameter { Name = "Mark", ExcelColumn = "Mark", IsIdentifier = true },
            new TrackedParameter { Name = "Comments", ExcelColumn = "Comments", SyncToAcc = true },
            new TrackedParameter { Name = "Type Name", ExcelColumn = "Type", IsReadOnly = true },
            new TrackedParameter { Name = "Level", ExcelColumn = "Level", IsReadOnly = true },
            new TrackedParameter { Name = "Area", ExcelColumn = "Area (m²)", IsReadOnly = true },
            new TrackedParameter { Name = "Width", ExcelColumn = "Width (mm)", IsReadOnly = true },
            new TrackedParameter { Name = "Height", ExcelColumn = "Height (mm)", IsReadOnly = true }
        };

        // ACC Integration settings
        public AccSettings Acc { get; set; } = new AccSettings();

        // Sync behavior
        public SyncSettings Sync { get; set; } = new SyncSettings();

        private static string ConfigFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "BatchExporter",
            "tracker_config.json");

        public void Save()
        {
            var directory = Path.GetDirectoryName(ConfigFilePath);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonConvert.SerializeObject(this, Formatting.Indented);
            File.WriteAllText(ConfigFilePath, json);
        }

        public static TrackerConfig Load()
        {
            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    var json = File.ReadAllText(ConfigFilePath);
                    return JsonConvert.DeserializeObject<TrackerConfig>(json) ?? new TrackerConfig();
                }
            }
            catch
            {
                // Return default on error
            }
            return new TrackerConfig();
        }
    }

    /// <summary>
    /// Definition of a parameter to track
    /// </summary>
    public class TrackedParameter
    {
        public string Name { get; set; }
        public string ExcelColumn { get; set; }
        public bool IsIdentifier { get; set; } = false;  // Used to match rows between Revit and Excel
        public bool IsReadOnly { get; set; } = false;    // Read-only from Revit, never updated from Excel
        public bool SyncToAcc { get; set; } = false;     // Should this value sync to ACC as an issue/attribute?
        public string AccField { get; set; } = "";       // ACC field mapping (e.g., "issue.description")
    }

    /// <summary>
    /// ACC API configuration
    /// </summary>
    public class AccSettings
    {
        public string ClientId { get; set; } = "";
        public string ClientSecret { get; set; } = "";  // Stored encrypted in production
        public string AccountId { get; set; } = "";     // ACC Hub/Account ID (b.xxx)
        public string ProjectId { get; set; } = "";     // ACC Project ID
        public string AccessToken { get; set; } = "";   // Current OAuth token
        public DateTime TokenExpiry { get; set; } = DateTime.MinValue;

        // What to sync to ACC
        public bool CreateIssues { get; set; } = true;
        public bool UpdateDocumentAttributes { get; set; } = false;
        public string IssueTypeId { get; set; } = "";   // ACC Issue Type GUID
        public string IssueSubtypeId { get; set; } = "";
    }

    /// <summary>
    /// Sync behavior settings
    /// </summary>
    public class SyncSettings
    {
        public bool AutoCreateSheet { get; set; } = true;    // Create Excel sheet if missing
        public string SheetNamePattern { get; set; } = "{Category}";  // Sheet name per category
        public bool IncludeElementId { get; set; } = true;
        public bool IncludeUniqueId { get; set; } = true;
        public bool HighlightChanges { get; set; } = true;   // Highlight cells that changed
        public bool LogChanges { get; set; } = true;         // Create a changelog sheet
        public string ChangeLogSheetName { get; set; } = "_ChangeLog";
    }
}
