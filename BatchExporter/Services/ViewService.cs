using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BatchExporter.Models;

namespace BatchExporter.Services
{
    /// <summary>
    /// Service for collecting and filtering views and sheets
    /// </summary>
    public class ViewService
    {
        private readonly Document _doc;

        public ViewService(Document doc)
        {
            _doc = doc;
        }

        /// <summary>
        /// Gets all exportable sheets from the document
        /// </summary>
        public IEnumerable<ViewSheetItem> GetAllSheets()
        {
            var collector = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => !s.IsPlaceholder);

            foreach (var sheet in collector.OrderBy(s => s.SheetNumber))
            {
                yield return CreateViewSheetItem(sheet);
            }
        }

        /// <summary>
        /// Gets all exportable views (excluding sheets, templates, etc.)
        /// </summary>
        public IEnumerable<ViewSheetItem> GetAllViews()
        {
            var collector = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate &&
                            !(v is ViewSheet) &&
                            v.CanBePrinted);

            foreach (var view in collector.OrderBy(v => v.ViewType.ToString()).ThenBy(v => v.Name))
            {
                yield return CreateViewSheetItem(view);
            }
        }

        /// <summary>
        /// Gets all 3D views (useful for IFC/NWC export)
        /// </summary>
        public IEnumerable<ViewSheetItem> Get3DViews()
        {
            var collector = new FilteredElementCollector(_doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .Where(v => !v.IsTemplate && v.CanBePrinted);

            foreach (var view in collector.OrderBy(v => v.Name))
            {
                yield return CreateViewSheetItem(view);
            }
        }

        /// <summary>
        /// Gets views by specific types
        /// </summary>
        public IEnumerable<ViewSheetItem> GetViewsByType(params ViewType[] viewTypes)
        {
            var typeSet = new HashSet<ViewType>(viewTypes);

            var collector = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate &&
                            !(v is ViewSheet) &&
                            v.CanBePrinted &&
                            typeSet.Contains(v.ViewType));

            foreach (var view in collector.OrderBy(v => v.Name))
            {
                yield return CreateViewSheetItem(view);
            }
        }

        /// <summary>
        /// Gets sheets containing specific views (by view name filter)
        /// </summary>
        public IEnumerable<ViewSheetItem> GetSheetsByViewNameFilter(string filter)
        {
            var allSheets = GetAllSheets().ToList();

            // Filter sheets that have views matching the filter
            // This is a simplified implementation
            return allSheets.Where(s =>
                s.Name.ToLowerInvariant().Contains(filter.ToLowerInvariant()) ||
                s.Number.ToLowerInvariant().Contains(filter.ToLowerInvariant()));
        }

        private ViewSheetItem CreateViewSheetItem(View view)
        {
            var item = new ViewSheetItem
            {
                Id = view.Id,
                Name = view.Name,
                ViewType = view.ViewType,
                IsSheet = false,
                Type = view.ViewType.ToString(),
                ViewTypeName = view.ViewType.ToString()
            };

            // Get view discipline/category
            var categoryParam = view.get_Parameter(BuiltInParameter.VIEW_DISCIPLINE);
            if (categoryParam != null)
            {
                item.Category = categoryParam.AsValueString() ?? "";
                item.Discipline = categoryParam.AsValueString() ?? "";
            }

            // Get view scale
            var scaleParam = view.get_Parameter(BuiltInParameter.VIEW_SCALE_PULLDOWN_METRIC);
            if (scaleParam != null && scaleParam.HasValue)
            {
                var scaleValue = view.Scale;
                item.ViewScale = scaleValue > 0 ? $"1:{scaleValue}" : "As Indicated";
            }
            else
            {
                try
                {
                    var scaleValue = view.Scale;
                    item.ViewScale = scaleValue > 0 ? $"1:{scaleValue}" : "";
                }
                catch
                {
                    item.ViewScale = "";
                }
            }

            // Get detail level
            var detailLevel = view.DetailLevel;
            switch (detailLevel)
            {
                case ViewDetailLevel.Coarse:
                    item.DetailLevel = "Coarse";
                    break;
                case ViewDetailLevel.Medium:
                    item.DetailLevel = "Medium";
                    break;
                case ViewDetailLevel.Fine:
                    item.DetailLevel = "Fine";
                    break;
                default:
                    item.DetailLevel = detailLevel.ToString();
                    break;
            }

            return item;
        }

        private ViewSheetItem CreateViewSheetItem(ViewSheet sheet)
        {
            var item = new ViewSheetItem
            {
                Id = sheet.Id,
                Name = sheet.Name,
                Number = sheet.SheetNumber,
                ViewType = ViewType.DrawingSheet,
                IsSheet = true,
                Type = "Sheet"
            };

            // Get revision info
            var revisionParam = sheet.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION);
            if (revisionParam != null)
            {
                item.Revision = revisionParam.AsString() ?? "";
            }

            // Try to get IssuedBy/IssuedTo from project parameters if they exist
            // (These are not built-in parameters in Revit 2025+)
            try
            {
                var issuedByParam = sheet.LookupParameter("Issued By");
                if (issuedByParam != null)
                {
                    item.IssuedBy = issuedByParam.AsString() ?? "";
                }

                var issuedToParam = sheet.LookupParameter("Issued To");
                if (issuedToParam != null)
                {
                    item.IssuedTo = issuedToParam.AsString() ?? "";
                }
            }
            catch
            {
                // Parameters may not exist
            }

            return item;
        }

        /// <summary>
        /// Gets distinct view types in the document
        /// </summary>
        public IEnumerable<string> GetAvailableViewTypes()
        {
            return GetAllViews()
                .Select(v => v.Type)
                .Distinct()
                .OrderBy(t => t);
        }

        /// <summary>
        /// Gets distinct categories/disciplines
        /// </summary>
        public IEnumerable<string> GetAvailableCategories()
        {
            return GetAllViews()
                .Where(v => !string.IsNullOrEmpty(v.Category))
                .Select(v => v.Category)
                .Distinct()
                .OrderBy(c => c);
        }
    }
}
