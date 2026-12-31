using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using SmartSetup.Models;

namespace SmartSetup.Services
{
    /// <summary>
    /// Service for finding and matching views to sheet definitions
    /// </summary>
    public class ViewFinderService
    {
        private readonly Document _doc;
        private List<View> _allViews;
        private Dictionary<ElementId, string> _viewPlacementMap; // ViewId -> Sheet Number

        public ViewFinderService(Document doc)
        {
            _doc = doc;
            CacheViews();
        }

        /// <summary>
        /// Cache all valid views and their placement status
        /// </summary>
        private void CacheViews()
        {
            // Get all placeable views
            _allViews = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate &&
                            v.CanBePrinted &&
                            !(v is ViewSheet) &&
                            !(v is ViewSchedule) && // Schedules are placed differently
                            v.ViewType != ViewType.DrawingSheet)
                .OrderBy(v => v.ViewType.ToString())
                .ThenBy(v => v.Name)
                .ToList();

            // Build view placement map
            _viewPlacementMap = new Dictionary<ElementId, string>();

            var viewports = new FilteredElementCollector(_doc)
                .OfClass(typeof(Viewport))
                .Cast<Viewport>()
                .ToList();

            foreach (var vp in viewports)
            {
                var sheet = _doc.GetElement(vp.SheetId) as ViewSheet;
                if (sheet != null)
                {
                    _viewPlacementMap[vp.ViewId] = sheet.SheetNumber;
                }
            }
        }

        /// <summary>
        /// Get all placeable views
        /// </summary>
        public List<View> GetAllPlaceableViews()
        {
            return _allViews.ToList();
        }

        /// <summary>
        /// Check if a view is already placed on a sheet
        /// </summary>
        public bool IsViewPlaced(ElementId viewId, out string sheetNumber)
        {
            return _viewPlacementMap.TryGetValue(viewId, out sheetNumber);
        }

        /// <summary>
        /// Find matching views for a sheet definition
        /// </summary>
        public List<ViewMatchResult> FindMatchingViews(SheetDefinition sheet, bool fuzzyMatch = true)
        {
            var results = new List<ViewMatchResult>();

            // If explicit view name is provided, try exact match first
            if (!string.IsNullOrWhiteSpace(sheet.ViewName))
            {
                var explicitMatches = FindViewsByName(sheet.ViewName);
                foreach (var view in explicitMatches)
                {
                    results.Add(CreateMatchResult(view, 100)); // 100% match for explicit
                }

                if (results.Count > 0)
                    return results;
            }

            // Otherwise, match by keywords
            foreach (var view in _allViews)
            {
                int score = CalculateMatchScore(view, sheet.Keywords, sheet.SheetNumber, fuzzyMatch);

                if (score > 0)
                {
                    results.Add(CreateMatchResult(view, score));
                }
            }

            // Sort by score descending
            return results.OrderByDescending(r => r.MatchScore).ToList();
        }

        /// <summary>
        /// Find views by exact or partial name match
        /// </summary>
        public List<View> FindViewsByName(string viewName)
        {
            var results = new List<View>();
            var searchName = viewName.Trim().ToUpperInvariant();

            // Exact match first
            var exactMatch = _allViews.FirstOrDefault(v =>
                v.Name.Equals(viewName, StringComparison.OrdinalIgnoreCase));

            if (exactMatch != null)
            {
                results.Add(exactMatch);
                return results;
            }

            // Partial match
            results = _allViews.Where(v =>
                v.Name.ToUpperInvariant().Contains(searchName) ||
                searchName.Contains(v.Name.ToUpperInvariant()))
                .ToList();

            return results;
        }

        /// <summary>
        /// Calculate match score between a view and keywords
        /// </summary>
        private int CalculateMatchScore(View view, List<string> keywords, string sheetNumber, bool fuzzyMatch)
        {
            if (keywords == null || keywords.Count == 0)
                return 0;

            int score = 0;
            var viewName = view.Name.ToUpperInvariant();
            var viewType = view.ViewType.ToString().ToUpperInvariant();

            // Check each keyword
            foreach (var keyword in keywords)
            {
                var kw = keyword.ToUpperInvariant();

                // Direct match in view name (high value)
                if (viewName.Contains(kw))
                {
                    score += 20;
                }
                // Match in view type
                else if (viewType.Contains(kw))
                {
                    score += 10;
                }
                // Fuzzy match (partial word match)
                else if (fuzzyMatch)
                {
                    // Check for partial matches
                    var viewWords = Regex.Split(viewName, @"[\s\-_]+");
                    foreach (var word in viewWords)
                    {
                        if (word.StartsWith(kw) || kw.StartsWith(word))
                        {
                            score += 5;
                            break;
                        }
                    }
                }
            }

            // Bonus for view type matching common patterns
            score += GetViewTypeBonus(view.ViewType, keywords);

            // Bonus for level/floor matching
            score += GetLevelMatchBonus(view, keywords);

            // Bonus for discipline matching (from sheet number prefix)
            score += GetDisciplineBonus(view, sheetNumber);

            // Normalize score to 0-100
            int maxPossibleScore = keywords.Count * 20 + 30; // Max keyword matches + bonuses
            int normalizedScore = (int)Math.Min(100, (score * 100.0 / maxPossibleScore));

            return normalizedScore;
        }

        /// <summary>
        /// Get bonus score for view type matching keywords
        /// </summary>
        private int GetViewTypeBonus(ViewType viewType, List<string> keywords)
        {
            var kwSet = new HashSet<string>(keywords.Select(k => k.ToUpperInvariant()));

            switch (viewType)
            {
                case ViewType.FloorPlan:
                    if (kwSet.Contains("FLOOR") || kwSet.Contains("PLAN"))
                        return 10;
                    break;
                case ViewType.CeilingPlan:
                    if (kwSet.Contains("CEILING") || kwSet.Contains("RCP") || kwSet.Contains("REFLECTED"))
                        return 10;
                    break;
                case ViewType.Section:
                    if (kwSet.Contains("SECTION"))
                        return 10;
                    break;
                case ViewType.Elevation:
                    if (kwSet.Contains("ELEVATION"))
                        return 10;
                    break;
                case ViewType.ThreeD:
                    if (kwSet.Contains("3D") || kwSet.Contains("ISOMETRIC"))
                        return 10;
                    break;
                case ViewType.Detail:
                    if (kwSet.Contains("DETAIL"))
                        return 10;
                    break;
            }

            return 0;
        }

        /// <summary>
        /// Get bonus for level matching between view and keywords
        /// </summary>
        private int GetLevelMatchBonus(View view, List<string> keywords)
        {
            // Try to get the view's level
            Level viewLevel = null;

            if (view is ViewPlan viewPlan)
            {
                // In Revit 2025+, GenLevel returns Level directly
                viewLevel = viewPlan.GenLevel;
            }

            if (viewLevel == null)
                return 0;

            var levelName = viewLevel.Name.ToUpperInvariant();

            foreach (var keyword in keywords)
            {
                var kw = keyword.ToUpperInvariant();
                if (levelName.Contains(kw) || kw.Contains(levelName))
                {
                    return 15; // Strong bonus for level match
                }

                // Check for level number match
                var levelNumMatch = Regex.Match(levelName, @"(\d+)");
                var kwNumMatch = Regex.Match(kw, @"(\d+)");

                if (levelNumMatch.Success && kwNumMatch.Success &&
                    levelNumMatch.Groups[1].Value == kwNumMatch.Groups[1].Value)
                {
                    return 10;
                }
            }

            return 0;
        }

        /// <summary>
        /// Get bonus for discipline matching based on sheet number
        /// </summary>
        private int GetDisciplineBonus(View view, string sheetNumber)
        {
            if (string.IsNullOrWhiteSpace(sheetNumber))
                return 0;

            // Extract discipline from sheet number
            var prefix = Regex.Match(sheetNumber.ToUpperInvariant(), @"^([A-Z]+)");
            if (!prefix.Success)
                return 0;

            var viewName = view.Name.ToUpperInvariant();
            var disc = prefix.Groups[1].Value;

            // Check if view name contains discipline-related keywords
            switch (disc)
            {
                case "M":
                    if (viewName.Contains("MECHANICAL") || viewName.Contains("HVAC") ||
                        viewName.Contains("DUCT") || viewName.Contains("PIPING"))
                        return 10;
                    break;
                case "E":
                    if (viewName.Contains("ELECTRICAL") || viewName.Contains("LIGHTING") ||
                        viewName.Contains("POWER"))
                        return 10;
                    break;
                case "P":
                    if (viewName.Contains("PLUMBING") || viewName.Contains("SANITARY") ||
                        viewName.Contains("WATER"))
                        return 10;
                    break;
                case "S":
                    if (viewName.Contains("STRUCTURAL") || viewName.Contains("FRAMING"))
                        return 10;
                    break;
                case "FP":
                    if (viewName.Contains("FIRE") || viewName.Contains("SPRINKLER"))
                        return 10;
                    break;
            }

            return 0;
        }

        /// <summary>
        /// Create a ViewMatchResult from a view
        /// </summary>
        private ViewMatchResult CreateMatchResult(View view, int score)
        {
            var result = new ViewMatchResult
            {
                ViewId = (int)view.Id.Value,
                ViewName = view.Name,
                ViewType = view.ViewType.ToString(),
                MatchScore = score,
                IsSelected = score >= 70 // Auto-select high confidence matches
            };

            if (_viewPlacementMap.TryGetValue(view.Id, out string placedSheet))
            {
                result.AlreadyPlaced = true;
                result.PlacedOnSheet = placedSheet;
                result.IsSelected = false; // Don't auto-select already placed views
            }

            return result;
        }

        /// <summary>
        /// Refresh the view cache (call after creating new views)
        /// </summary>
        public void RefreshCache()
        {
            CacheViews();
        }
    }
}
