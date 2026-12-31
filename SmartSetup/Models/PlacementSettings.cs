using System;

namespace SmartSetup.Models
{
    /// <summary>
    /// Settings for view placement on sheets
    /// </summary>
    public class PlacementSettings
    {
        /// <summary>
        /// ElementId of the reference sheet to copy placement from
        /// </summary>
        public int ReferenceSheetId { get; set; } = -1;

        /// <summary>
        /// Reference sheet number for display
        /// </summary>
        public string ReferenceSheetNumber { get; set; } = "";

        /// <summary>
        /// Default title block family type to use
        /// </summary>
        public string DefaultTitleBlock { get; set; } = "";

        /// <summary>
        /// ElementId of the default title block type
        /// </summary>
        public int DefaultTitleBlockId { get; set; } = -1;

        /// <summary>
        /// How to handle views already placed on other sheets
        /// </summary>
        public DuplicateViewHandling DuplicateHandling { get; set; } = DuplicateViewHandling.Skip;

        /// <summary>
        /// Whether to create views that don't exist
        /// </summary>
        public bool CreateMissingViews { get; set; } = false;

        /// <summary>
        /// View template to apply to created views
        /// </summary>
        public string ViewTemplate { get; set; } = "";

        /// <summary>
        /// ElementId of the view template
        /// </summary>
        public int ViewTemplateId { get; set; } = -1;

        /// <summary>
        /// Minimum match score to auto-select a view (0-100)
        /// </summary>
        public int MinMatchScore { get; set; } = 70;

        /// <summary>
        /// Whether to use fuzzy matching for view names
        /// </summary>
        public bool UseFuzzyMatching { get; set; } = true;

        /// <summary>
        /// Fallback placement position X (from sheet center, in mm)
        /// </summary>
        public double FallbackPlacementX { get; set; } = 0;

        /// <summary>
        /// Fallback placement position Y (from sheet center, in mm)
        /// </summary>
        public double FallbackPlacementY { get; set; } = 50;
    }

    /// <summary>
    /// How to handle views that are already placed on sheets
    /// </summary>
    public enum DuplicateViewHandling
    {
        /// <summary>
        /// Skip the view, don't place it
        /// </summary>
        Skip,

        /// <summary>
        /// Create a duplicate/dependent view and place that
        /// </summary>
        CreateDuplicate,

        /// <summary>
        /// Move the view from the existing sheet to the new one
        /// </summary>
        Move
    }

    /// <summary>
    /// Stores view placement position relative to titleblock
    /// </summary>
    public class ViewPlacementInfo
    {
        /// <summary>
        /// View type this placement applies to
        /// </summary>
        public string ViewType { get; set; } = "";

        /// <summary>
        /// X offset from titleblock origin (in feet, Revit internal units)
        /// </summary>
        public double OffsetX { get; set; }

        /// <summary>
        /// Y offset from titleblock origin (in feet, Revit internal units)
        /// </summary>
        public double OffsetY { get; set; }

        /// <summary>
        /// Original viewport ElementId from reference sheet
        /// </summary>
        public int SourceViewportId { get; set; }

        /// <summary>
        /// Original view ElementId from reference sheet
        /// </summary>
        public int SourceViewId { get; set; }

        /// <summary>
        /// View scale from reference
        /// </summary>
        public int Scale { get; set; } = 100;
    }
}
