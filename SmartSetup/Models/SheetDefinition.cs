using System.Collections.Generic;

namespace SmartSetup.Models
{
    /// <summary>
    /// Represents a sheet definition from the Excel import
    /// </summary>
    public class SheetDefinition
    {
        /// <summary>
        /// Sheet number (e.g., "A-101", "M-001")
        /// </summary>
        public string SheetNumber { get; set; } = "";

        /// <summary>
        /// Sheet name/title (e.g., "GROUND FLOOR PLAN", "MECHANICAL LAYOUT")
        /// </summary>
        public string SheetName { get; set; } = "";

        /// <summary>
        /// Keywords extracted from sheet name for view matching
        /// </summary>
        public List<string> Keywords { get; set; } = new List<string>();

        /// <summary>
        /// Optional: explicitly specified view name to place
        /// </summary>
        public string ViewName { get; set; } = "";

        /// <summary>
        /// Optional: title block family name to use
        /// </summary>
        public string TitleBlockName { get; set; } = "";

        /// <summary>
        /// Row number in Excel for error reporting
        /// </summary>
        public int ExcelRow { get; set; }

        /// <summary>
        /// Whether this sheet already exists in the model
        /// </summary>
        public bool AlreadyExists { get; set; }

        /// <summary>
        /// Whether to skip creating this sheet
        /// </summary>
        public bool Skip { get; set; }

        /// <summary>
        /// Status message for UI display
        /// </summary>
        public string Status { get; set; } = "";

        /// <summary>
        /// The matched view(s) for this sheet
        /// </summary>
        public List<ViewMatchResult> MatchedViews { get; set; } = new List<ViewMatchResult>();
    }

    /// <summary>
    /// Result of view matching for a sheet
    /// </summary>
    public class ViewMatchResult
    {
        /// <summary>
        /// Revit ElementId of the matched view
        /// </summary>
        public int ViewId { get; set; }

        /// <summary>
        /// View name in Revit
        /// </summary>
        public string ViewName { get; set; } = "";

        /// <summary>
        /// View type (FloorPlan, CeilingPlan, Section, etc.)
        /// </summary>
        public string ViewType { get; set; } = "";

        /// <summary>
        /// Match confidence score (0-100)
        /// </summary>
        public int MatchScore { get; set; }

        /// <summary>
        /// Whether this view is already placed on another sheet
        /// </summary>
        public bool AlreadyPlaced { get; set; }

        /// <summary>
        /// Sheet number where this view is already placed (if any)
        /// </summary>
        public string PlacedOnSheet { get; set; } = "";

        /// <summary>
        /// Whether this match was selected for placement
        /// </summary>
        public bool IsSelected { get; set; }
    }
}
