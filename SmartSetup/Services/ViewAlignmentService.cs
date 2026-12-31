using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using SmartSetup.Models;

namespace SmartSetup.Services
{
    /// <summary>
    /// Service for aligning views on sheets based on a reference sheet
    /// </summary>
    public class ViewAlignmentService
    {
        private readonly Document _doc;

        public ViewAlignmentService(Document doc)
        {
            _doc = doc;
        }

        /// <summary>
        /// Get all sheets with viewports
        /// </summary>
        public List<ViewSheet> GetSheetsWithViewports()
        {
            var sheetsWithViewports = new HashSet<ElementId>();

            // Find all viewport sheet IDs
            var viewports = new FilteredElementCollector(_doc)
                .OfClass(typeof(Viewport))
                .Cast<Viewport>()
                .ToList();

            foreach (var vp in viewports)
            {
                sheetsWithViewports.Add(vp.SheetId);
            }

            // Get the sheets
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => sheetsWithViewports.Contains(s.Id))
                .OrderBy(s => s.SheetNumber)
                .ToList();
        }

        /// <summary>
        /// Get placement info from a reference sheet
        /// </summary>
        /// <param name="referenceSheetId">The reference sheet ElementId</param>
        /// <returns>List of view placement positions relative to sheet origin</returns>
        public List<ViewPlacementInfo> GetPlacementFromReferenceSheet(ElementId referenceSheetId)
        {
            var placements = new List<ViewPlacementInfo>();

            var sheet = _doc.GetElement(referenceSheetId) as ViewSheet;
            if (sheet == null)
                return placements;

            // Get all viewports on this sheet
            var viewportIds = sheet.GetAllViewports();

            foreach (ElementId vpId in viewportIds)
            {
                var viewport = _doc.GetElement(vpId) as Viewport;
                if (viewport == null)
                    continue;

                var view = _doc.GetElement(viewport.ViewId) as View;
                if (view == null)
                    continue;

                // Get the viewport center point
                var center = viewport.GetBoxCenter();

                var placementInfo = new ViewPlacementInfo
                {
                    ViewType = view.ViewType.ToString(),
                    OffsetX = center.X,
                    OffsetY = center.Y,
                    SourceViewportId = (int)viewport.Id.Value,
                    SourceViewId = (int)view.Id.Value,
                    Scale = view.Scale
                };

                placements.Add(placementInfo);
            }

            return placements;
        }

        /// <summary>
        /// Align viewports on target sheets to match a reference sheet
        /// </summary>
        /// <param name="referenceSheetId">The reference sheet to align to</param>
        /// <param name="targetSheetIds">The sheets to align</param>
        /// <param name="alignmentPoint">Which point to use for alignment</param>
        /// <param name="pinAfterAlign">Whether to pin views after alignment</param>
        /// <returns>Number of viewports aligned</returns>
        public int AlignViewportsToReference(
            ElementId referenceSheetId,
            List<ElementId> targetSheetIds,
            AlignmentPoint alignmentPoint = AlignmentPoint.Center,
            bool pinAfterAlign = false)
        {
            int alignedCount = 0;

            // Get reference viewport positions
            var referenceSheet = _doc.GetElement(referenceSheetId) as ViewSheet;
            if (referenceSheet == null)
                return 0;

            var referenceViewports = GetViewportsWithPositions(referenceSheet, alignmentPoint);
            if (referenceViewports.Count == 0)
                return 0;

            // For each target sheet
            foreach (var targetSheetId in targetSheetIds)
            {
                if (targetSheetId == referenceSheetId)
                    continue;

                var targetSheet = _doc.GetElement(targetSheetId) as ViewSheet;
                if (targetSheet == null)
                    continue;

                var targetViewports = GetViewportsWithPositions(targetSheet, alignmentPoint);

                // Try to match and align viewports
                foreach (var targetVp in targetViewports)
                {
                    // Find best matching reference viewport (by view type)
                    var matchingRef = FindBestMatchingViewport(targetVp, referenceViewports);
                    if (matchingRef == null)
                        continue;

                    // Calculate move vector
                    var moveVector = new XYZ(
                        matchingRef.AlignPoint.X - targetVp.AlignPoint.X,
                        matchingRef.AlignPoint.Y - targetVp.AlignPoint.Y,
                        0);

                    // Skip if already aligned (within tolerance)
                    if (moveVector.GetLength() < 0.001) // ~0.3mm tolerance
                        continue;

                    // Move the viewport
                    ElementTransformUtils.MoveElement(_doc, targetVp.Viewport.Id, moveVector);
                    alignedCount++;

                    // Pin if requested
                    if (pinAfterAlign)
                    {
                        targetVp.Viewport.Pinned = true;
                    }
                }
            }

            return alignedCount;
        }

        /// <summary>
        /// Get viewports with their alignment points
        /// </summary>
        private List<ViewportInfo> GetViewportsWithPositions(ViewSheet sheet, AlignmentPoint alignPoint)
        {
            var result = new List<ViewportInfo>();

            var viewportIds = sheet.GetAllViewports();
            foreach (ElementId vpId in viewportIds)
            {
                var viewport = _doc.GetElement(vpId) as Viewport;
                if (viewport == null)
                    continue;

                var view = _doc.GetElement(viewport.ViewId) as View;
                if (view == null)
                    continue;

                var outline = viewport.GetBoxOutline();
                var alignPointXYZ = GetAlignmentPoint(outline, alignPoint);

                result.Add(new ViewportInfo
                {
                    Viewport = viewport,
                    View = view,
                    ViewType = view.ViewType,
                    Outline = outline,
                    AlignPoint = alignPointXYZ
                });
            }

            return result;
        }

        /// <summary>
        /// Calculate alignment point from viewport outline
        /// </summary>
        private XYZ GetAlignmentPoint(Outline outline, AlignmentPoint alignPoint)
        {
            var min = outline.MinimumPoint;
            var max = outline.MaximumPoint;

            switch (alignPoint)
            {
                case AlignmentPoint.TopLeft:
                    return new XYZ(min.X, max.Y, 0);
                case AlignmentPoint.TopRight:
                    return new XYZ(max.X, max.Y, 0);
                case AlignmentPoint.BottomLeft:
                    return new XYZ(min.X, min.Y, 0);
                case AlignmentPoint.BottomRight:
                    return new XYZ(max.X, min.Y, 0);
                case AlignmentPoint.Center:
                default:
                    return new XYZ(
                        (min.X + max.X) / 2,
                        (min.Y + max.Y) / 2,
                        0);
            }
        }

        /// <summary>
        /// Find the best matching reference viewport for a target viewport
        /// </summary>
        private ViewportInfo FindBestMatchingViewport(ViewportInfo target, List<ViewportInfo> references)
        {
            // First try exact view type match
            var typeMatch = references.FirstOrDefault(r => r.ViewType == target.ViewType);
            if (typeMatch != null)
                return typeMatch;

            // Fall back to first viewport if only one reference
            if (references.Count == 1)
                return references[0];

            // Try to match by similar view type
            var similarTypes = GetSimilarViewTypes(target.ViewType);
            foreach (var similar in similarTypes)
            {
                var match = references.FirstOrDefault(r => r.ViewType == similar);
                if (match != null)
                    return match;
            }

            // Default to first reference
            return references.FirstOrDefault();
        }

        /// <summary>
        /// Get view types that are similar/compatible
        /// </summary>
        private List<ViewType> GetSimilarViewTypes(ViewType viewType)
        {
            switch (viewType)
            {
                case ViewType.FloorPlan:
                    return new List<ViewType> { ViewType.CeilingPlan, ViewType.AreaPlan, ViewType.EngineeringPlan };
                case ViewType.CeilingPlan:
                    return new List<ViewType> { ViewType.FloorPlan, ViewType.AreaPlan };
                case ViewType.Section:
                    return new List<ViewType> { ViewType.Elevation, ViewType.Detail };
                case ViewType.Elevation:
                    return new List<ViewType> { ViewType.Section };
                default:
                    return new List<ViewType>();
            }
        }

        /// <summary>
        /// Helper class to hold viewport information
        /// </summary>
        private class ViewportInfo
        {
            public Viewport Viewport { get; set; }
            public View View { get; set; }
            public ViewType ViewType { get; set; }
            public Outline Outline { get; set; }
            public XYZ AlignPoint { get; set; }
        }
    }

    /// <summary>
    /// Alignment point options
    /// </summary>
    public enum AlignmentPoint
    {
        TopLeft,
        TopRight,
        Center,
        BottomLeft,
        BottomRight
    }
}
