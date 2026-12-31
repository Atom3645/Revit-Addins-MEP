using System;
using System.Collections.Generic;

namespace BatchExporter.AccTracker.Models
{
    /// <summary>
    /// Represents a single row in the tracker spreadsheet
    /// </summary>
    public class TrackerRow
    {
        // Revit identification
        public int ElementId { get; set; }
        public string UniqueId { get; set; }
        public string Category { get; set; }

        // Parameter values (key = parameter name)
        public Dictionary<string, string> Values { get; set; } = new Dictionary<string, string>();

        // Tracking metadata
        public DateTime LastUpdatedFromRevit { get; set; }
        public DateTime LastUpdatedFromExcel { get; set; }
        public string LastModifiedBy { get; set; }

        // Sync status
        public SyncStatus RevitSyncStatus { get; set; } = SyncStatus.None;
        public SyncStatus AccSyncStatus { get; set; } = SyncStatus.None;

        // ACC integration
        public string AccIssueId { get; set; }  // If linked to an ACC issue
        public string AccDocumentUrn { get; set; }  // If linked to an ACC document
    }

    public enum SyncStatus
    {
        None,
        Pending,
        Synced,
        Error,
        Conflict  // Both Revit and Excel changed
    }

    /// <summary>
    /// Change record for the changelog
    /// </summary>
    public class TrackerChange
    {
        public DateTime Timestamp { get; set; }
        public string Source { get; set; }  // "Revit", "Excel", "ACC"
        public int ElementId { get; set; }
        public string Category { get; set; }
        public string ParameterName { get; set; }
        public string OldValue { get; set; }
        public string NewValue { get; set; }
        public string User { get; set; }
    }

    /// <summary>
    /// Summary of a sync operation
    /// </summary>
    public class SyncSummary
    {
        public int RowsReadFromRevit { get; set; }
        public int RowsUpdatedInExcel { get; set; }
        public int RowsCreatedInExcel { get; set; }
        public int RowsDeletedFromExcel { get; set; }
        public int RowsUpdatedInRevit { get; set; }
        public int IssuesCreatedInAcc { get; set; }
        public int IssuesUpdatedInAcc { get; set; }
        public int Conflicts { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
        public List<TrackerChange> Changes { get; set; } = new List<TrackerChange>();
        public TimeSpan Duration { get; set; }

        public bool HasErrors => Errors.Count > 0;
        public bool HasConflicts => Conflicts > 0;
    }
}
