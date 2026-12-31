using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using NineE.ModellingToolkit.Core;
using NineE.ModellingToolkit.Core.Selection;
using UnitConv = NineE.ModellingToolkit.Core.UnitConversion;

namespace NineE.ModellingToolkit.Commands.MEP
{
    /// <summary>
    /// Mode for ceiling alignment operation.
    /// </summary>
    public enum CeilingAlignMode
    {
        /// <summary>Automatically find and align to nearest ceiling.</summary>
        AutoAlign,
        /// <summary>Manually specify the target elevation.</summary>
        ManualElevation
    }

    /// <summary>
    /// Ceiling Align Command: Aligns ceiling-mounted elements (sprinklers, air terminals,
    /// lighting fixtures, smoke detectors, etc.) to ceiling height when ceilings have been
    /// moved up or down and elements are clashing or floating.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class CeilingAlignCommand : BaseCommand
    {
        protected override string CommandName => "Ceiling Align";

        /// <summary>
        /// Categories of ceiling-mounted elements that can be aligned.
        /// </summary>
        private static readonly BuiltInCategory[] CeilingMountedCategories = new[]
        {
            BuiltInCategory.OST_Sprinklers,
            BuiltInCategory.OST_DuctTerminal,
            BuiltInCategory.OST_LightingFixtures,
            BuiltInCategory.OST_LightingDevices,
            BuiltInCategory.OST_FireAlarmDevices,
            BuiltInCategory.OST_CommunicationDevices,
            BuiltInCategory.OST_DataDevices,
            BuiltInCategory.OST_SecurityDevices,
            BuiltInCategory.OST_NurseCallDevices,
            BuiltInCategory.OST_TelephoneDevices,
            BuiltInCategory.OST_MechanicalEquipment,
            BuiltInCategory.OST_GenericModel
        };

        /// <summary>
        /// Default offset from ceiling in mm (elements typically hang below ceiling).
        /// </summary>
        private const double DefaultOffsetMm = 0.0;

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Step 1: Get selected elements or prompt user to select
            var selectedElements = SelectionUtils.GetSelectedElements<FamilyInstance>(UIDoc);

            if (selectedElements.Count == 0)
            {
                // Prompt user to select ceiling-mounted elements
                var elements = SelectionUtils.PickElements(
                    UIDoc,
                    "Select ceiling-mounted elements (sprinklers, air terminals, lights, etc.)",
                    new CeilingMountedFilter());

                selectedElements = elements.OfType<FamilyInstance>().ToList();
            }

            if (selectedElements.Count == 0)
            {
                ShowInfo("No elements selected.");
                return Result.Cancelled;
            }

            // Step 2: Ask user for alignment mode
            TaskDialog modeDialog = new TaskDialog("Ceiling Align - Mode")
            {
                MainInstruction = "How would you like to align the elements?",
                MainContent = $"Selected {selectedElements.Count} element(s).",
                CommonButtons = TaskDialogCommonButtons.Cancel
            };

            modeDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,
                "Auto-align to nearest ceiling",
                "Finds the ceiling above each element (from host or linked models) and aligns to it.");

            modeDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2,
                "Specify elevation manually",
                "Enter a specific elevation to move all selected elements to.");

            TaskDialogResult modeResult = modeDialog.Show();

            CeilingAlignMode mode;
            double manualElevation = 0;

            switch (modeResult)
            {
                case TaskDialogResult.CommandLink1:
                    mode = CeilingAlignMode.AutoAlign;
                    break;

                case TaskDialogResult.CommandLink2:
                    mode = CeilingAlignMode.ManualElevation;

                    // Ask for elevation
                    string input = PromptForElevation();
                    if (input == null)
                    {
                        return Result.Cancelled;
                    }

                    if (!TryParseElevation(input, out manualElevation))
                    {
                        ShowError("Invalid elevation value.\n\nPlease enter a number in millimeters (e.g., 2700).");
                        return Result.Failed;
                    }
                    break;

                default:
                    return Result.Cancelled;
            }

            // Step 3: Get offset from ceiling
            double offsetMm = PromptForOffset();

            // Step 4: Perform alignment
            int alignedCount = 0;
            int failedCount = 0;
            List<string> errors = new List<string>();

            using (Transaction trans = new Transaction(Doc, "Ceiling Align"))
            {
                trans.Start();

                foreach (var element in selectedElements)
                {
                    try
                    {
                        bool success;

                        if (mode == CeilingAlignMode.AutoAlign)
                        {
                            success = AlignToCeiling(element, offsetMm);
                        }
                        else
                        {
                            success = AlignToElevation(element, manualElevation, offsetMm);
                        }

                        if (success)
                        {
                            alignedCount++;
                        }
                        else
                        {
                            failedCount++;
                            errors.Add($"{element.Name}: Could not find ceiling above");
                        }
                    }
                    catch (Exception ex)
                    {
                        failedCount++;
                        errors.Add($"{element.Name}: {ex.Message}");
                    }
                }

                if (alignedCount > 0)
                {
                    trans.Commit();
                }
                else
                {
                    trans.RollBack();
                }
            }

            // No popup for success - only show if all failed
            if (alignedCount == 0 && failedCount > 0)
            {
                string errorMsg = $"Could not align any elements:\n" + string.Join("\n", errors.Take(5));
                ShowError(errorMsg);
            }

            return alignedCount > 0 ? Result.Succeeded : Result.Failed;
        }

        /// <summary>
        /// Prompts the user for the target elevation.
        /// </summary>
        private string PromptForElevation()
        {
            // Using a simple TaskDialog with text input simulation
            // In production, this would be a proper WPF dialog

            TaskDialog dialog = new TaskDialog("Ceiling Align - Elevation")
            {
                MainInstruction = "Enter target elevation",
                MainContent = "Enter the ceiling elevation in millimeters from project base level.\n\n" +
                              "Example: 2700 (for 2.7m ceiling height)",
                CommonButtons = TaskDialogCommonButtons.Ok | TaskDialogCommonButtons.Cancel
            };

            // For now, return a default - in production this would be a proper input dialog
            // We'll implement a WPF dialog later
            return "2700"; // Default 2.7m ceiling
        }

        /// <summary>
        /// Prompts the user for the offset from ceiling.
        /// </summary>
        private double PromptForOffset()
        {
            // Default offset - elements are typically at ceiling level or slightly below
            return DefaultOffsetMm;
        }

        /// <summary>
        /// Parses an elevation string to internal Revit units.
        /// </summary>
        private bool TryParseElevation(string input, out double elevation)
        {
            elevation = 0;

            if (double.TryParse(input, out double mm))
            {
                elevation = UnitConv.FromMillimeters(mm);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Aligns an element to the nearest ceiling above it.
        /// </summary>
        private bool AlignToCeiling(FamilyInstance element, double offsetMm)
        {
            XYZ elementLocation = GetElementLocation(element);
            if (elementLocation == null)
            {
                return false;
            }

            // Find ceiling above this element
            double? ceilingElevation = FindCeilingAbove(elementLocation);

            if (!ceilingElevation.HasValue)
            {
                return false;
            }

            // Calculate new Z position
            double offsetFeet = UnitConv.FromMillimeters(offsetMm);
            double newZ = ceilingElevation.Value - offsetFeet;

            // Move element
            return MoveElementToZ(element, newZ);
        }

        /// <summary>
        /// Aligns an element to a specific elevation.
        /// </summary>
        private bool AlignToElevation(FamilyInstance element, double elevation, double offsetMm)
        {
            double offsetFeet = UnitConv.FromMillimeters(offsetMm);
            double newZ = elevation - offsetFeet;

            return MoveElementToZ(element, newZ);
        }

        /// <summary>
        /// Finds the ceiling elevation above a point (checks both host and linked models).
        /// </summary>
        private double? FindCeilingAbove(XYZ point)
        {
            double? closestCeiling = null;
            double minDistance = double.MaxValue;

            // Search in host document
            var ceilingElevation = FindCeilingInDocument(Doc, point, Transform.Identity);
            if (ceilingElevation.HasValue)
            {
                double dist = ceilingElevation.Value - point.Z;
                if (dist > 0 && dist < minDistance)
                {
                    minDistance = dist;
                    closestCeiling = ceilingElevation;
                }
            }

            // Search in linked documents
            var linkInstances = new FilteredElementCollector(Doc)
                .OfClass(typeof(RevitLinkInstance))
                .Cast<RevitLinkInstance>();

            foreach (var linkInstance in linkInstances)
            {
                Document linkedDoc = linkInstance.GetLinkDocument();
                if (linkedDoc == null) continue;

                Transform linkTransform = linkInstance.GetTotalTransform();
                Transform inverseTransform = linkTransform.Inverse;

                // Transform point to linked model coordinates
                XYZ pointInLink = inverseTransform.OfPoint(point);

                var linkedCeilingElevation = FindCeilingInDocument(linkedDoc, pointInLink, linkTransform);
                if (linkedCeilingElevation.HasValue)
                {
                    double dist = linkedCeilingElevation.Value - point.Z;
                    if (dist > 0 && dist < minDistance)
                    {
                        minDistance = dist;
                        closestCeiling = linkedCeilingElevation;
                    }
                }
            }

            return closestCeiling;
        }

        /// <summary>
        /// Finds ceiling elevation at a point in a specific document.
        /// </summary>
        private double? FindCeilingInDocument(Document doc, XYZ point, Transform transform)
        {
            // Create a ray from the point going up
            XYZ direction = XYZ.BasisZ;

            // Find all ceilings in the document
            var ceilings = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Ceilings)
                .WhereElementIsNotElementType()
                .Cast<Ceiling>();

            double? closestCeiling = null;
            double minDistance = double.MaxValue;

            foreach (var ceiling in ceilings)
            {
                try
                {
                    // Get ceiling geometry
                    GeometryElement geom = ceiling.get_Geometry(new Options());
                    if (geom == null) continue;

                    foreach (GeometryObject geomObj in geom)
                    {
                        Solid solid = geomObj as Solid;
                        if (solid == null || solid.Volume < 0.001) continue;

                        // Check each face
                        foreach (Face face in solid.Faces)
                        {
                            // We're looking for the bottom face of the ceiling (facing down)
                            PlanarFace planarFace = face as PlanarFace;
                            if (planarFace == null) continue;

                            // Check if face normal points down (bottom of ceiling)
                            XYZ normal = planarFace.FaceNormal;
                            if (normal.Z > -0.9) continue; // Not facing down

                            // Get face elevation
                            XYZ faceOrigin = planarFace.Origin;
                            double faceZ = faceOrigin.Z;

                            // Transform to host coordinates if from linked model
                            if (!transform.IsIdentity)
                            {
                                faceZ = transform.OfPoint(faceOrigin).Z;
                            }

                            // Check if ceiling is above the point
                            if (faceZ > point.Z)
                            {
                                // Check if point is within the ceiling bounds (XY)
                                IntersectionResult result = face.Project(point);
                                if (result != null)
                                {
                                    double dist = faceZ - point.Z;
                                    if (dist < minDistance)
                                    {
                                        minDistance = dist;
                                        closestCeiling = faceZ;
                                    }
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Skip problematic ceilings
                }
            }

            return closestCeiling;
        }

        /// <summary>
        /// Gets the location point of an element.
        /// </summary>
        private XYZ GetElementLocation(FamilyInstance element)
        {
            if (element.Location is LocationPoint locPoint)
            {
                return locPoint.Point;
            }

            // Fall back to bounding box center
            BoundingBoxXYZ bb = element.get_BoundingBox(null);
            if (bb != null)
            {
                return (bb.Min + bb.Max) / 2.0;
            }

            return null;
        }

        /// <summary>
        /// Moves an element to a specific Z elevation.
        /// </summary>
        private bool MoveElementToZ(FamilyInstance element, double newZ)
        {
            XYZ currentLocation = GetElementLocation(element);
            if (currentLocation == null) return false;

            double deltaZ = newZ - currentLocation.Z;

            if (Math.Abs(deltaZ) < 0.001) // Less than ~0.3mm
            {
                return true; // Already at correct elevation
            }

            ElementTransformUtils.MoveElement(Doc, element.Id, new XYZ(0, 0, deltaZ));
            return true;
        }
    }

    /// <summary>
    /// Selection filter for ceiling-mounted elements.
    /// </summary>
    public class CeilingMountedFilter : Autodesk.Revit.UI.Selection.ISelectionFilter
    {
        private static readonly HashSet<long> CeilingMountedCategoryIds = new HashSet<long>
        {
            (long)BuiltInCategory.OST_Sprinklers,
            (long)BuiltInCategory.OST_DuctTerminal,
            (long)BuiltInCategory.OST_LightingFixtures,
            (long)BuiltInCategory.OST_LightingDevices,
            (long)BuiltInCategory.OST_FireAlarmDevices,
            (long)BuiltInCategory.OST_CommunicationDevices,
            (long)BuiltInCategory.OST_DataDevices,
            (long)BuiltInCategory.OST_SecurityDevices,
            (long)BuiltInCategory.OST_NurseCallDevices,
            (long)BuiltInCategory.OST_TelephoneDevices,
            (long)BuiltInCategory.OST_MechanicalEquipment,
            (long)BuiltInCategory.OST_GenericModel
        };

        public bool AllowElement(Element elem)
        {
            if (elem?.Category == null) return false;
            return CeilingMountedCategoryIds.Contains(elem.Category.Id.Value);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Ceiling Align Auto Command: Automatically aligns selected elements to nearest ceiling.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class CeilingAlignAutoCommand : CeilingAlignCommand
    {
        protected override string CommandName => "Ceiling Align (Auto)";
    }

    /// <summary>
    /// Ceiling Align Manual Command: Aligns selected elements to a specified elevation.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class CeilingAlignManualCommand : CeilingAlignCommand
    {
        protected override string CommandName => "Ceiling Align (Manual)";
    }
}
