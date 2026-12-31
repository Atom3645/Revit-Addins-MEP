using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;

namespace SmartSetup.Services
{
    /// <summary>
    /// Service for creating views in Revit
    /// </summary>
    public class ViewCreatorService
    {
        private readonly Document _doc;
        private List<Level> _levels;
        private List<ViewFamilyType> _viewFamilyTypes;
        private List<View> _viewTemplates;

        public ViewCreatorService(Document doc)
        {
            _doc = doc;
            CacheLevels();
            CacheViewFamilyTypes();
            CacheViewTemplates();
        }

        private void CacheLevels()
        {
            _levels = new FilteredElementCollector(_doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();
        }

        private void CacheViewFamilyTypes()
        {
            _viewFamilyTypes = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .OrderBy(v => v.ViewFamily.ToString())
                .ThenBy(v => v.Name)
                .ToList();
        }

        private void CacheViewTemplates()
        {
            _viewTemplates = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.IsTemplate)
                .OrderBy(v => v.ViewType.ToString())
                .ThenBy(v => v.Name)
                .ToList();
        }

        /// <summary>
        /// Get all levels in the project
        /// </summary>
        public List<Level> GetLevels()
        {
            return _levels.ToList();
        }

        /// <summary>
        /// Get view family types for a specific view family
        /// </summary>
        public List<ViewFamilyType> GetViewFamilyTypes(ViewFamily? family = null)
        {
            if (family == null)
                return _viewFamilyTypes.ToList();

            return _viewFamilyTypes
                .Where(v => v.ViewFamily == family.Value)
                .ToList();
        }

        /// <summary>
        /// Get plan view family types (Floor, Ceiling, Area, Structural)
        /// </summary>
        public List<ViewFamilyType> GetPlanViewFamilyTypes()
        {
            return _viewFamilyTypes
                .Where(v => v.ViewFamily == ViewFamily.FloorPlan ||
                            v.ViewFamily == ViewFamily.CeilingPlan ||
                            v.ViewFamily == ViewFamily.AreaPlan ||
                            v.ViewFamily == ViewFamily.StructuralPlan)
                .ToList();
        }

        /// <summary>
        /// Get view templates, optionally filtered by view type
        /// </summary>
        public List<View> GetViewTemplates(ViewType? viewType = null)
        {
            if (viewType == null)
                return _viewTemplates.ToList();

            return _viewTemplates
                .Where(v => v.ViewType == viewType.Value)
                .ToList();
        }

        /// <summary>
        /// Try to find a matching level from keywords
        /// </summary>
        public Level FindLevelFromKeywords(List<string> keywords)
        {
            if (keywords == null || keywords.Count == 0)
                return null;

            foreach (var keyword in keywords)
            {
                var kw = keyword.ToUpperInvariant();

                // Try exact level name match
                var exactMatch = _levels.FirstOrDefault(l =>
                    l.Name.ToUpperInvariant() == kw);
                if (exactMatch != null)
                    return exactMatch;

                // Try level number match (e.g., "LEVEL 1" matches "Level 1")
                var levelNumMatch = Regex.Match(kw, @"(?:LEVEL|L|LVL|FLOOR|FL)\s*(\d+)");
                if (levelNumMatch.Success)
                {
                    var levelNum = levelNumMatch.Groups[1].Value;
                    var numMatch = _levels.FirstOrDefault(l =>
                        Regex.IsMatch(l.Name, $@"(?:LEVEL|L|LVL|FLOOR|FL)\s*{levelNum}\b", RegexOptions.IgnoreCase) ||
                        l.Name.Equals($"Level {levelNum}", StringComparison.OrdinalIgnoreCase));
                    if (numMatch != null)
                        return numMatch;
                }

                // Try common level name patterns
                if (kw.Contains("GROUND") || kw.Contains("MAIN") || kw == "00" || kw == "0")
                {
                    var groundLevel = _levels.FirstOrDefault(l =>
                        l.Name.ToUpperInvariant().Contains("GROUND") ||
                        l.Name.ToUpperInvariant().Contains("MAIN") ||
                        l.Name == "Level 0" ||
                        l.Name == "Level 00");
                    if (groundLevel != null)
                        return groundLevel;
                }

                if (kw.Contains("BASEMENT") || kw.Contains("LOWER"))
                {
                    var basementLevel = _levels.FirstOrDefault(l =>
                        l.Name.ToUpperInvariant().Contains("BASEMENT") ||
                        l.Name.ToUpperInvariant().Contains("LOWER") ||
                        l.Elevation < 0);
                    if (basementLevel != null)
                        return basementLevel;
                }

                if (kw.Contains("ROOF") || kw.Contains("TOP"))
                {
                    var roofLevel = _levels.LastOrDefault(l =>
                        l.Name.ToUpperInvariant().Contains("ROOF") ||
                        l.Name.ToUpperInvariant().Contains("TOP"));
                    if (roofLevel != null)
                        return roofLevel;
                }

                // Partial match
                var partialMatch = _levels.FirstOrDefault(l =>
                    l.Name.ToUpperInvariant().Contains(kw) ||
                    kw.Contains(l.Name.ToUpperInvariant()));
                if (partialMatch != null)
                    return partialMatch;
            }

            return null;
        }

        /// <summary>
        /// Determine the best view family based on keywords
        /// </summary>
        public ViewFamily DetermineViewFamily(List<string> keywords)
        {
            if (keywords == null || keywords.Count == 0)
                return ViewFamily.FloorPlan;

            var kwSet = new HashSet<string>(keywords.Select(k => k.ToUpperInvariant()));

            // Check for ceiling/RCP
            if (kwSet.Any(k => k.Contains("CEILING") || k.Contains("RCP") || k.Contains("REFLECTED")))
                return ViewFamily.CeilingPlan;

            // Check for structural
            if (kwSet.Any(k => k.Contains("STRUCTURAL") || k.Contains("FRAMING")))
                return ViewFamily.StructuralPlan;

            // Check for area
            if (kwSet.Any(k => k.Contains("AREA")))
                return ViewFamily.AreaPlan;

            // Default to floor plan
            return ViewFamily.FloorPlan;
        }

        /// <summary>
        /// Create a plan view
        /// </summary>
        public ViewPlan CreatePlanView(
            Level level,
            ViewFamilyType viewFamilyType,
            string viewName,
            View viewTemplate = null,
            Element scopeBox = null)
        {
            if (level == null)
                throw new ArgumentNullException(nameof(level), "Level is required to create a plan view");

            if (viewFamilyType == null)
                throw new ArgumentNullException(nameof(viewFamilyType), "View Family Type is required");

            // Check if view with this name already exists
            var existingView = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .FirstOrDefault(v => v.Name.Equals(viewName, StringComparison.OrdinalIgnoreCase));

            if (existingView != null)
            {
                // Return existing view or throw?
                throw new InvalidOperationException($"A view named '{viewName}' already exists.");
            }

            // Create the view
            ViewPlan newView = ViewPlan.Create(_doc, viewFamilyType.Id, level.Id);

            // Set the name
            try
            {
                newView.Name = viewName;
            }
            catch
            {
                // Name might conflict, append level name
                newView.Name = $"{viewName} - {level.Name}";
            }

            // Apply view template if provided
            if (viewTemplate != null)
            {
                newView.ViewTemplateId = viewTemplate.Id;
            }

            // Apply scope box if provided
            if (scopeBox != null)
            {
                var scopeBoxParam = newView.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);
                if (scopeBoxParam != null && !scopeBoxParam.IsReadOnly)
                {
                    scopeBoxParam.Set(scopeBox.Id);
                }
            }

            return newView;
        }

        /// <summary>
        /// Generate a view name from sheet information
        /// </summary>
        public string GenerateViewName(string sheetName, Level level, ViewFamily viewFamily)
        {
            // Clean up sheet name
            var baseName = sheetName.Trim();

            // If sheet name doesn't include level info, add it
            if (level != null && !baseName.ToUpperInvariant().Contains(level.Name.ToUpperInvariant()))
            {
                // Check if it has generic level references
                if (!Regex.IsMatch(baseName, @"LEVEL|FLOOR|L\d|LVL", RegexOptions.IgnoreCase))
                {
                    baseName = $"{baseName} - {level.Name}";
                }
            }

            // Add view type suffix if not present
            switch (viewFamily)
            {
                case ViewFamily.CeilingPlan:
                    if (!baseName.ToUpperInvariant().Contains("RCP") &&
                        !baseName.ToUpperInvariant().Contains("CEILING"))
                    {
                        baseName = $"{baseName} RCP";
                    }
                    break;
                case ViewFamily.StructuralPlan:
                    if (!baseName.ToUpperInvariant().Contains("STRUCTURAL") &&
                        !baseName.ToUpperInvariant().Contains("FRAMING"))
                    {
                        baseName = $"{baseName} - Structural";
                    }
                    break;
            }

            return baseName;
        }

        /// <summary>
        /// Get all scope boxes
        /// </summary>
        public List<Element> GetScopeBoxes()
        {
            return new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_VolumeOfInterest)
                .WhereElementIsNotElementType()
                .OrderBy(e => e.Name)
                .ToList();
        }

        /// <summary>
        /// Refresh cached data
        /// </summary>
        public void RefreshCache()
        {
            CacheLevels();
            CacheViewFamilyTypes();
            CacheViewTemplates();
        }
    }
}
