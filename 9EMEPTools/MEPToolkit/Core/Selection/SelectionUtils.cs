using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace NineE.ModellingToolkit.Core.Selection
{
    /// <summary>
    /// Utility methods for element selection in Revit.
    /// </summary>
    public static class SelectionUtils
    {
        /// <summary>
        /// Gets the currently selected elements.
        /// </summary>
        public static IList<Element> GetSelectedElements(UIDocument uidoc)
        {
            var elements = new List<Element>();
            var selection = uidoc.Selection.GetElementIds();

            foreach (ElementId id in selection)
            {
                Element elem = uidoc.Document.GetElement(id);
                if (elem != null)
                {
                    elements.Add(elem);
                }
            }

            return elements;
        }

        /// <summary>
        /// Gets the currently selected elements of a specific type.
        /// </summary>
        public static IList<T> GetSelectedElements<T>(UIDocument uidoc) where T : Element
        {
            return GetSelectedElements(uidoc).OfType<T>().ToList();
        }

        /// <summary>
        /// Prompts the user to select a single element.
        /// </summary>
        public static Element PickElement(UIDocument uidoc, string prompt)
        {
            try
            {
                Reference reference = uidoc.Selection.PickObject(
                    ObjectType.Element,
                    prompt);

                return uidoc.Document.GetElement(reference.ElementId);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>
        /// Prompts the user to select a single element with a filter.
        /// </summary>
        public static Element PickElement(UIDocument uidoc, string prompt, ISelectionFilter filter)
        {
            try
            {
                Reference reference = uidoc.Selection.PickObject(
                    ObjectType.Element,
                    filter,
                    prompt);

                return uidoc.Document.GetElement(reference.ElementId);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>
        /// Prompts the user to select multiple elements.
        /// </summary>
        public static IList<Element> PickElements(UIDocument uidoc, string prompt)
        {
            try
            {
                var references = uidoc.Selection.PickObjects(
                    ObjectType.Element,
                    prompt);

                return references.Select(r => uidoc.Document.GetElement(r.ElementId)).ToList();
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return new List<Element>();
            }
        }

        /// <summary>
        /// Prompts the user to select multiple elements with a filter.
        /// </summary>
        public static IList<Element> PickElements(UIDocument uidoc, string prompt, ISelectionFilter filter)
        {
            try
            {
                var references = uidoc.Selection.PickObjects(
                    ObjectType.Element,
                    filter,
                    prompt);

                return references.Select(r => uidoc.Document.GetElement(r.ElementId)).ToList();
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return new List<Element>();
            }
        }

        /// <summary>
        /// Prompts the user to pick a point in the model.
        /// </summary>
        public static XYZ PickPoint(UIDocument uidoc, string prompt)
        {
            try
            {
                return uidoc.Selection.PickPoint(prompt);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>
        /// Prompts the user to pick a point on an element.
        /// </summary>
        public static XYZ PickPointOnElement(UIDocument uidoc, string prompt)
        {
            try
            {
                Reference reference = uidoc.Selection.PickObject(
                    ObjectType.PointOnElement,
                    prompt);

                return reference.GlobalPoint;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>
        /// Sets the current selection to the specified elements.
        /// </summary>
        public static void SetSelection(UIDocument uidoc, IEnumerable<Element> elements)
        {
            var ids = elements.Select(e => e.Id).ToList();
            uidoc.Selection.SetElementIds(ids);
        }

        /// <summary>
        /// Sets the current selection to the specified element IDs.
        /// </summary>
        public static void SetSelection(UIDocument uidoc, IEnumerable<ElementId> elementIds)
        {
            uidoc.Selection.SetElementIds(elementIds.ToList());
        }

        /// <summary>
        /// Clears the current selection.
        /// </summary>
        public static void ClearSelection(UIDocument uidoc)
        {
            uidoc.Selection.SetElementIds(new List<ElementId>());
        }
    }

    #region Selection Filters

    /// <summary>
    /// Selection filter for MEP elements (ducts, pipes, fittings, etc.).
    /// </summary>
    public class MepElementFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return elem is MEPCurve ||
                   (elem is FamilyInstance fi && fi.MEPModel != null);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Selection filter for ducts only.
    /// </summary>
    public class DuctFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return elem is Autodesk.Revit.DB.Mechanical.Duct ||
                   (elem is FamilyInstance fi &&
                    fi.Category?.Id.Value == (long)BuiltInCategory.OST_DuctFitting);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Selection filter for pipes only.
    /// </summary>
    public class PipeFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return elem is Autodesk.Revit.DB.Plumbing.Pipe ||
                   (elem is FamilyInstance fi &&
                    fi.Category?.Id.Value == (long)BuiltInCategory.OST_PipeFitting);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Selection filter for elements that have connectors.
    /// </summary>
    public class HasConnectorsFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return Connectors.ConnectorUtils.GetConnectors(elem).Any();
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Selection filter for elements of specific categories.
    /// </summary>
    public class CategoryFilter : ISelectionFilter
    {
        private readonly HashSet<long> _categoryIds;

        public CategoryFilter(params BuiltInCategory[] categories)
        {
            _categoryIds = new HashSet<long>(categories.Select(c => (long)c));
        }

        public bool AllowElement(Element elem)
        {
            return elem?.Category != null && _categoryIds.Contains(elem.Category.Id.Value);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    #endregion
}
