using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using SmartSetup.Models;

namespace SmartSetup.Services
{
    /// <summary>
    /// Service for creating sheets and placing views
    /// </summary>
    public class SheetCreatorService
    {
        private readonly Document _doc;
        private List<FamilySymbol> _titleBlocks;
        private List<ViewSheet> _existingSheets;

        public SheetCreatorService(Document doc)
        {
            _doc = doc;
            CacheTitleBlocks();
            CacheExistingSheets();
        }

        /// <summary>
        /// Cache available title blocks
        /// </summary>
        private void CacheTitleBlocks()
        {
            _titleBlocks = new FilteredElementCollector(_doc)
                .OfClass(typeof(FamilySymbol))
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .Cast<FamilySymbol>()
                .OrderBy(t => t.FamilyName)
                .ThenBy(t => t.Name)
                .ToList();
        }

        /// <summary>
        /// Cache existing sheets
        /// </summary>
        private void CacheExistingSheets()
        {
            _existingSheets = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .ToList();
        }

        /// <summary>
        /// Get all available title blocks
        /// </summary>
        public List<FamilySymbol> GetTitleBlocks()
        {
            return _titleBlocks.ToList();
        }

        /// <summary>
        /// Find a title block by name
        /// </summary>
        public FamilySymbol FindTitleBlock(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return _titleBlocks.FirstOrDefault();

            return _titleBlocks.FirstOrDefault(tb =>
                tb.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                $"{tb.FamilyName}: {tb.Name}".Equals(name, StringComparison.OrdinalIgnoreCase) ||
                tb.FamilyName.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Check if a sheet number already exists
        /// </summary>
        public bool SheetExists(string sheetNumber)
        {
            return _existingSheets.Any(s =>
                s.SheetNumber.Equals(sheetNumber, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Get an existing sheet by number
        /// </summary>
        public ViewSheet GetSheetByNumber(string sheetNumber)
        {
            return _existingSheets.FirstOrDefault(s =>
                s.SheetNumber.Equals(sheetNumber, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Create sheets and place views based on definitions
        /// </summary>
        /// <param name="definitions">Sheet definitions to create</param>
        /// <param name="titleBlockId">Title block to use</param>
        /// <param name="placementInfo">View placement info from reference sheet (optional)</param>
        /// <param name="settings">Placement settings</param>
        /// <returns>Summary of creation results</returns>
        public CreationResult CreateSheets(
            List<SheetDefinition> definitions,
            ElementId titleBlockId,
            List<ViewPlacementInfo> placementInfo,
            PlacementSettings settings)
        {
            var result = new CreationResult();

            // Get title block for sizing
            var titleBlock = _doc.GetElement(titleBlockId) as FamilySymbol;
            var sheetSize = GetTitleBlockSize(titleBlock);

            foreach (var def in definitions)
            {
                if (def.Skip)
                {
                    result.Skipped++;
                    continue;
                }

                try
                {
                    // Check if sheet already exists
                    if (SheetExists(def.SheetNumber))
                    {
                        def.Status = "Sheet already exists";
                        def.AlreadyExists = true;
                        result.Skipped++;
                        continue;
                    }

                    // Create the sheet
                    ViewSheet sheet = ViewSheet.Create(_doc, titleBlockId);
                    sheet.SheetNumber = def.SheetNumber;
                    sheet.Name = def.SheetName;

                    result.SheetsCreated++;
                    def.Status = "Created";

                    // Place views on the sheet
                    var viewsToPlace = def.MatchedViews
                        .Where(v => v.IsSelected && !v.AlreadyPlaced)
                        .ToList();

                    if (viewsToPlace.Count > 0)
                    {
                        int viewsPlaced = PlaceViewsOnSheet(
                            sheet,
                            viewsToPlace,
                            placementInfo,
                            sheetSize,
                            settings);

                        result.ViewsPlaced += viewsPlaced;
                        def.Status = $"Created with {viewsPlaced} view(s)";
                    }
                }
                catch (Exception ex)
                {
                    def.Status = $"Error: {ex.Message}";
                    result.Errors.Add($"Sheet {def.SheetNumber}: {ex.Message}");
                }
            }

            // Refresh cache
            CacheExistingSheets();

            return result;
        }

        /// <summary>
        /// Place views on a sheet
        /// </summary>
        private int PlaceViewsOnSheet(
            ViewSheet sheet,
            List<ViewMatchResult> views,
            List<ViewPlacementInfo> placementInfo,
            XYZ sheetSize,
            PlacementSettings settings)
        {
            int placed = 0;

            for (int i = 0; i < views.Count; i++)
            {
                var viewMatch = views[i];
                var viewId = new ElementId((long)viewMatch.ViewId);
                var view = _doc.GetElement(viewId) as View;

                if (view == null)
                    continue;

                try
                {
                    // Calculate placement position
                    XYZ placement = CalculatePlacement(
                        i,
                        views.Count,
                        viewMatch.ViewType,
                        placementInfo,
                        sheetSize,
                        settings);

                    // Create the viewport
                    Viewport.Create(_doc, sheet.Id, viewId, placement);
                    placed++;
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException)
                {
                    // View cannot be placed (might already be on a sheet)
                    viewMatch.AlreadyPlaced = true;
                }
                catch (Exception)
                {
                    // Skip this view
                }
            }

            return placed;
        }

        /// <summary>
        /// Calculate placement position for a view
        /// </summary>
        private XYZ CalculatePlacement(
            int viewIndex,
            int totalViews,
            string viewType,
            List<ViewPlacementInfo> placementInfo,
            XYZ sheetSize,
            PlacementSettings settings)
        {
            // Try to find matching placement from reference
            if (placementInfo != null && placementInfo.Count > 0)
            {
                var matchingPlacement = placementInfo
                    .FirstOrDefault(p => p.ViewType == viewType);

                if (matchingPlacement != null)
                {
                    return new XYZ(matchingPlacement.OffsetX, matchingPlacement.OffsetY, 0);
                }

                // If no type match, use first placement offset
                if (viewIndex < placementInfo.Count)
                {
                    var pi = placementInfo[viewIndex];
                    return new XYZ(pi.OffsetX, pi.OffsetY, 0);
                }
            }

            // Fallback: calculate grid placement
            return CalculateGridPlacement(viewIndex, totalViews, sheetSize, settings);
        }

        /// <summary>
        /// Calculate a grid-based placement for views
        /// </summary>
        private XYZ CalculateGridPlacement(int index, int total, XYZ sheetSize, PlacementSettings settings)
        {
            // Calculate grid dimensions
            int columns = (int)Math.Ceiling(Math.Sqrt(total));
            int rows = (int)Math.Ceiling((double)total / columns);

            // Calculate cell size with margins
            double marginX = sheetSize.X * 0.1; // 10% margin
            double marginY = sheetSize.Y * 0.15; // 15% margin (more at top for title block)

            double usableWidth = sheetSize.X - (2 * marginX);
            double usableHeight = sheetSize.Y - marginY - (sheetSize.Y * 0.1); // Less at bottom

            double cellWidth = usableWidth / columns;
            double cellHeight = usableHeight / rows;

            // Calculate position
            int row = index / columns;
            int col = index % columns;

            // Position from bottom-left, offset for center of cell
            double x = marginX + (col * cellWidth) + (cellWidth / 2);
            double y = (sheetSize.Y * 0.1) + (row * cellHeight) + (cellHeight / 2);

            // Apply fallback offset from settings
            x += settings.FallbackPlacementX / 304.8; // Convert mm to feet
            y += settings.FallbackPlacementY / 304.8;

            return new XYZ(x, y, 0);
        }

        /// <summary>
        /// Get the size of a title block
        /// </summary>
        private XYZ GetTitleBlockSize(FamilySymbol titleBlock)
        {
            if (titleBlock == null)
            {
                // Default A1 size in feet
                return new XYZ(2.76, 1.97, 0); // ~841mm x 594mm
            }

            try
            {
                var bb = titleBlock.get_BoundingBox(null);
                if (bb != null)
                {
                    return new XYZ(
                        Math.Abs(bb.Max.X - bb.Min.X),
                        Math.Abs(bb.Max.Y - bb.Min.Y),
                        0);
                }
            }
            catch
            {
                // Ignore
            }

            // Default A1 size
            return new XYZ(2.76, 1.97, 0);
        }

        /// <summary>
        /// Refresh the service cache
        /// </summary>
        public void RefreshCache()
        {
            CacheTitleBlocks();
            CacheExistingSheets();
        }
    }

    /// <summary>
    /// Result of sheet creation operation
    /// </summary>
    public class CreationResult
    {
        public int SheetsCreated { get; set; }
        public int ViewsPlaced { get; set; }
        public int Skipped { get; set; }
        public List<string> Errors { get; set; } = new List<string>();

        public bool Success => Errors.Count == 0;

        public string Summary
        {
            get
            {
                var msg = $"Created {SheetsCreated} sheet(s) with {ViewsPlaced} view(s) placed.";
                if (Skipped > 0)
                    msg += $" {Skipped} skipped.";
                if (Errors.Count > 0)
                    msg += $" {Errors.Count} error(s).";
                return msg;
            }
        }
    }
}
