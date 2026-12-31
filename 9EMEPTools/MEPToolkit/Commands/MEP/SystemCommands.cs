using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using NineE.ModellingToolkit.Core;
using UnitConv = NineE.ModellingToolkit.Core.UnitConversion;
using NineE.ModellingToolkit.Core.Connectors;
using NineE.ModellingToolkit.Core.Selection;

namespace NineE.ModellingToolkit.Commands.MEP
{
    /// <summary>
    /// Disconnect Command: Disconnects the selected element from its connected elements.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class DisconnectCommand : BaseCommand
    {
        protected override string CommandName => "Disconnect";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Get selection or prompt user
            var selectedElements = SelectionUtils.GetSelectedElements(UIDoc);
            Element targetElement = null;

            if (selectedElements.Count == 1)
            {
                targetElement = selectedElements[0];
            }
            else
            {
                targetElement = SelectionUtils.PickElement(
                    UIDoc,
                    "Select an element to disconnect",
                    new MepElementFilter());
            }

            if (targetElement == null)
            {
                return Result.Cancelled;
            }

            // Count connected elements before
            var connectedBefore = ConnectorUtils.GetUsedConnectors(targetElement).Count();

            if (connectedBefore == 0)
            {
                // No popup - silently succeed
                return Result.Succeeded;
            }

            // Disconnect
            using (Transaction trans = new Transaction(Doc, "Disconnect Element"))
            {
                trans.Start();
                ConnectorUtils.DisconnectAll(targetElement);
                trans.Commit();
            }

            // No popup for success
            return Result.Succeeded;
        }
    }

    /// <summary>
    /// Delete System Command: Deletes an entire duct or pipe system by selecting one element.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class DeleteSystemCommand : BaseCommand
    {
        protected override string CommandName => "Delete System";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Select an element in the system
            Element startElement = SelectionUtils.PickElement(
                UIDoc,
                "Select any element in the system to delete",
                new MepElementFilter());

            if (startElement == null)
            {
                return Result.Cancelled;
            }

            // Find all connected elements (the whole system)
            var systemElements = ConnectorUtils.GetSystemElements(startElement).ToList();

            if (systemElements.Count == 0)
            {
                ShowError("Could not find any elements in the system.");
                return Result.Failed;
            }

            // Confirm with user
            string elementSummary = GetElementSummary(systemElements);
            bool confirmed = ShowConfirmation(
                $"This will delete {systemElements.Count} element(s):\n\n{elementSummary}\n\n" +
                "This action cannot be undone. Continue?",
                "Delete System Confirmation");

            if (!confirmed)
            {
                return Result.Cancelled;
            }

            // Delete all elements
            using (Transaction trans = new Transaction(Doc, "Delete System"))
            {
                trans.Start();

                int deletedCount = 0;
                foreach (Element elem in systemElements)
                {
                    try
                    {
                        Doc.Delete(elem.Id);
                        deletedCount++;
                    }
                    catch
                    {
                        // Some elements may fail to delete (protected, etc.)
                    }
                }

                trans.Commit();
                // No popup for success
                return Result.Succeeded;
            }
        }

        private string GetElementSummary(IList<Element> elements)
        {
            var grouped = elements
                .GroupBy(e => e.Category?.Name ?? "Unknown")
                .OrderByDescending(g => g.Count())
                .Take(5);

            var lines = grouped.Select(g => $"  - {g.Key}: {g.Count()}");
            string summary = string.Join("\n", lines);

            if (elements.Count > 5)
            {
                summary += $"\n  ... and more";
            }

            return summary;
        }
    }

    /// <summary>
    /// Split Command: Splits a duct or pipe at a specified point.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class SplitCommand : BaseCommand
    {
        protected override string CommandName => "Split";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Select a point on an MEP curve to split
            XYZ splitPoint = null;
            Element elementToSplit = null;

            try
            {
                var reference = UIDoc.Selection.PickObject(
                    Autodesk.Revit.UI.Selection.ObjectType.PointOnElement,
                    new MepCurveFilter(),
                    "Select a point on the duct or pipe to split");

                elementToSplit = Doc.GetElement(reference.ElementId);
                splitPoint = reference.GlobalPoint;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }

            if (elementToSplit == null || !(elementToSplit is MEPCurve mepCurve))
            {
                ShowError("Please select a duct, pipe, or similar MEP element to split.");
                return Result.Failed;
            }

            // Get the curve
            var locCurve = mepCurve.Location as LocationCurve;
            if (locCurve?.Curve == null)
            {
                ShowError("Could not get the geometry of the selected element.");
                return Result.Failed;
            }

            // Project the split point onto the curve
            var curve = locCurve.Curve;
            IntersectionResult projection = curve.Project(splitPoint);

            if (projection == null)
            {
                ShowError("Could not project the split point onto the element.");
                return Result.Failed;
            }

            XYZ projectedPoint = projection.XYZPoint;
            double parameter = projection.Parameter;

            // Check if split point is too close to ends
            double tolerance = UnitConv.FromMillimeters(10); // 10mm minimum segment
            if (parameter < tolerance || (curve.Length - parameter) < tolerance)
            {
                ShowError("The split point is too close to the end of the element.\n\n" +
                          "Select a point further from the ends.");
                return Result.Failed;
            }

            // Split the element
            using (Transaction trans = new Transaction(Doc, "Split Element"))
            {
                trans.Start();

                try
                {
                    // BreakCurve returns the new ElementId (the second half after split)
                    ElementId newElementId = ElementId.InvalidElementId;

                    if (mepCurve is Autodesk.Revit.DB.Plumbing.Pipe)
                    {
                        newElementId = Autodesk.Revit.DB.Plumbing.PlumbingUtils.BreakCurve(
                            Doc, mepCurve.Id, projectedPoint);
                    }
                    else if (mepCurve is Autodesk.Revit.DB.Mechanical.Duct)
                    {
                        newElementId = Autodesk.Revit.DB.Mechanical.MechanicalUtils.BreakCurve(
                            Doc, mepCurve.Id, projectedPoint);
                    }
                    else
                    {
                        // For other MEP curves (conduit, cable tray), we may need different approaches
                        throw new NotSupportedException($"Splitting {mepCurve.GetType().Name} is not yet supported.");
                    }

                    if (newElementId == ElementId.InvalidElementId)
                    {
                        throw new InvalidOperationException("Split operation did not create a new element.");
                    }

                    trans.Commit();
                    // No popup for success
                    return Result.Succeeded;
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    ShowError($"Failed to split element: {ex.Message}");
                    return Result.Failed;
                }
            }
        }
    }

    /// <summary>
    /// Selection filter for MEP curves only (ducts, pipes, etc.).
    /// </summary>
    public class MepCurveFilter : Autodesk.Revit.UI.Selection.ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return elem is MEPCurve;
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Rotate Fitting Command: Rotates the selected fitting 90° or 180°.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class RotateFittingCommand : BaseCommand
    {
        protected override string CommandName => "Rotate Fitting";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Get selection
            var selectedElements = SelectionUtils.GetSelectedElements<FamilyInstance>(UIDoc);
            FamilyInstance fitting = null;

            if (selectedElements.Count == 1)
            {
                fitting = selectedElements[0];
            }
            else
            {
                Element elem = SelectionUtils.PickElement(
                    UIDoc,
                    "Select a fitting to rotate",
                    new FittingFilter());

                fitting = elem as FamilyInstance;
            }

            if (fitting == null)
            {
                return Result.Cancelled;
            }

            // Ask user for rotation angle
            TaskDialog dialog = new TaskDialog("Rotate Fitting")
            {
                MainInstruction = "Select rotation angle",
                MainContent = "Choose how much to rotate the fitting:",
                CommonButtons = TaskDialogCommonButtons.Cancel
            };

            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Rotate 90°", "Quarter turn");
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Rotate 180°", "Half turn (flip)");

            TaskDialogResult result = dialog.Show();

            double rotationDegrees = 0;
            switch (result)
            {
                case TaskDialogResult.CommandLink1:
                    rotationDegrees = 90;
                    break;
                case TaskDialogResult.CommandLink2:
                    rotationDegrees = 180;
                    break;
                default:
                    return Result.Cancelled;
            }

            // Get rotation axis (vertical through fitting center)
            XYZ center = GetFittingCenter(fitting);
            Line rotationAxis = Line.CreateBound(center, center + XYZ.BasisZ);

            // Rotate
            using (Transaction trans = new Transaction(Doc, $"Rotate Fitting {rotationDegrees}°"))
            {
                trans.Start();
                double radians = rotationDegrees * Math.PI / 180.0;
                ElementTransformUtils.RotateElement(Doc, fitting.Id, rotationAxis, radians);
                trans.Commit();
            }

            // No popup for success
            return Result.Succeeded;
        }

        private XYZ GetFittingCenter(FamilyInstance fitting)
        {
            // Try location point first
            if (fitting.Location is LocationPoint locPoint)
            {
                return locPoint.Point;
            }

            // Fall back to bounding box center
            BoundingBoxXYZ bb = fitting.get_BoundingBox(null);
            if (bb != null)
            {
                return (bb.Min + bb.Max) / 2.0;
            }

            // Last resort: origin
            return XYZ.Zero;
        }
    }

    /// <summary>
    /// Selection filter for fittings only.
    /// </summary>
    public class FittingFilter : Autodesk.Revit.UI.Selection.ISelectionFilter
    {
        private static readonly HashSet<long> FittingCategories = new HashSet<long>
        {
            (long)BuiltInCategory.OST_DuctFitting,
            (long)BuiltInCategory.OST_PipeFitting,
            (long)BuiltInCategory.OST_ConduitFitting,
            (long)BuiltInCategory.OST_CableTrayFitting
        };

        public bool AllowElement(Element elem)
        {
            return elem?.Category != null && FittingCategories.Contains(elem.Category.Id.Value);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Remove System Command: Removes the system assignment from selected elements without deleting them.
    /// The elements remain in the model but are no longer part of any MEP system.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class RemoveSystemCommand : BaseCommand
    {
        protected override string CommandName => "Remove System";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Get selection or prompt user
            var selectedElements = SelectionUtils.GetSelectedElements(UIDoc);

            if (selectedElements.Count == 0)
            {
                // Prompt user to select elements
                try
                {
                    var refs = UIDoc.Selection.PickObjects(
                        Autodesk.Revit.UI.Selection.ObjectType.Element,
                        new MepElementFilter(),
                        "Select MEP elements to remove from their system");

                    foreach (var r in refs)
                    {
                        Element elem = Doc.GetElement(r.ElementId);
                        if (elem != null)
                        {
                            selectedElements.Add(elem);
                        }
                    }
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }
            }

            if (selectedElements.Count == 0)
            {
                return Result.Cancelled;
            }

            // Filter to only MEP elements that can have systems
            var mepElements = selectedElements
                .Where(e => e is MEPCurve || IsMepFitting(e))
                .ToList();

            if (mepElements.Count == 0)
            {
                ShowError("No valid MEP elements selected.\n\nSelect ducts, pipes, or fittings.");
                return Result.Failed;
            }

            using (Transaction trans = new Transaction(Doc, "Remove System"))
            {
                trans.Start();

                int removedCount = 0;
                foreach (var elem in mepElements)
                {
                    try
                    {
                        if (RemoveSystemFromElement(elem))
                        {
                            removedCount++;
                        }
                    }
                    catch
                    {
                        // Some elements may fail - continue with others
                    }
                }

                trans.Commit();

                // No popup after operation - as per user request
                return Result.Succeeded;
            }
        }

        /// <summary>
        /// Removes the system assignment from a single element.
        /// </summary>
        private bool RemoveSystemFromElement(Element element)
        {
            bool changed = false;

            // For MEP curves (ducts, pipes), clear the system type parameter
            if (element is MEPCurve mepCurve)
            {
                // For ducts
                if (element is Autodesk.Revit.DB.Mechanical.Duct)
                {
                    Parameter sysParam = element.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM);
                    if (sysParam != null && !sysParam.IsReadOnly)
                    {
                        // Set to invalid element ID to clear the system
                        sysParam.Set(ElementId.InvalidElementId);
                        changed = true;
                    }
                }
                // For pipes
                else if (element is Autodesk.Revit.DB.Plumbing.Pipe)
                {
                    Parameter sysParam = element.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
                    if (sysParam != null && !sysParam.IsReadOnly)
                    {
                        sysParam.Set(ElementId.InvalidElementId);
                        changed = true;
                    }
                }
                // For flex ducts
                else if (element is Autodesk.Revit.DB.Mechanical.FlexDuct)
                {
                    Parameter sysParam = element.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM);
                    if (sysParam != null && !sysParam.IsReadOnly)
                    {
                        sysParam.Set(ElementId.InvalidElementId);
                        changed = true;
                    }
                }
                // For flex pipes
                else if (element is Autodesk.Revit.DB.Plumbing.FlexPipe)
                {
                    Parameter sysParam = element.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
                    if (sysParam != null && !sysParam.IsReadOnly)
                    {
                        sysParam.Set(ElementId.InvalidElementId);
                        changed = true;
                    }
                }
            }
            // For fittings, try to clear system type parameters
            else if (element is FamilyInstance fitting)
            {
                // Try duct system param first
                Parameter ductSysParam = fitting.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM);
                if (ductSysParam != null && !ductSysParam.IsReadOnly &&
                    ductSysParam.AsElementId() != ElementId.InvalidElementId)
                {
                    ductSysParam.Set(ElementId.InvalidElementId);
                    changed = true;
                }

                // Try piping system param
                Parameter pipeSysParam = fitting.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
                if (pipeSysParam != null && !pipeSysParam.IsReadOnly &&
                    pipeSysParam.AsElementId() != ElementId.InvalidElementId)
                {
                    pipeSysParam.Set(ElementId.InvalidElementId);
                    changed = true;
                }
            }

            return changed;
        }

        /// <summary>
        /// Checks if an element is an MEP fitting.
        /// </summary>
        private bool IsMepFitting(Element elem)
        {
            if (elem?.Category == null) return false;

            var catId = elem.Category.Id.Value;
            return catId == (long)BuiltInCategory.OST_DuctFitting ||
                   catId == (long)BuiltInCategory.OST_PipeFitting ||
                   catId == (long)BuiltInCategory.OST_ConduitFitting ||
                   catId == (long)BuiltInCategory.OST_CableTrayFitting;
        }
    }
}
