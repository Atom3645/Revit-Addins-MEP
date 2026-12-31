using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace _9EModellingToolkit.Commands.MEP
{
    [Transaction(TransactionMode.Manual)]
    public class ChangeTrackerCommand : IExternalCommand
    {
        // File to store baseline data
        private static string GetBaselineFilePath(Document doc)
        {
            string docPath = doc.PathName;
            if (string.IsNullOrEmpty(docPath))
                docPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "9EToolkit", "ChangeTracker");
            else
                docPath = Path.GetDirectoryName(docPath);

            Directory.CreateDirectory(docPath);
            return Path.Combine(docPath, $"{Path.GetFileNameWithoutExtension(doc.Title)}_ChangeBaseline.json");
        }

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Document doc = uidoc.Document;

            try
            {
                // Get all linked models
                var linkInstances = new FilteredElementCollector(doc)
                    .OfClass(typeof(RevitLinkInstance))
                    .Cast<RevitLinkInstance>()
                    .ToList();

                if (linkInstances.Count == 0)
                {
                    TaskDialog.Show("Change Tracker", "No linked models found in this project.");
                    return Result.Cancelled;
                }

                string baselineFile = GetBaselineFilePath(doc);
                bool hasBaseline = File.Exists(baselineFile);

                if (!hasBaseline)
                {
                    // First run - create baseline
                    var result = TaskDialog.Show("Change Tracker",
                        $"No baseline found. Create baseline from {linkInstances.Count} linked model(s)?\n\n" +
                        "This will memorize current element positions for future comparison.",
                        TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No);

                    if (result == TaskDialogResult.Yes)
                    {
                        CreateBaseline(doc, linkInstances, baselineFile);
                        TaskDialog.Show("Change Tracker",
                            $"Baseline created successfully!\n\n" +
                            $"File: {baselineFile}\n\n" +
                            "Reload linked models and run this command again to detect changes.");
                    }
                    return Result.Succeeded;
                }

                // Compare with baseline and show changes
                var changes = CompareWithBaseline(doc, linkInstances, baselineFile);

                if (changes.Added.Count == 0 && changes.Modified.Count == 0 && changes.Deleted.Count == 0)
                {
                    var updateResult = TaskDialog.Show("Change Tracker",
                        "No changes detected in linked models.\n\n" +
                        "Would you like to update the baseline?",
                        TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No);

                    if (updateResult == TaskDialogResult.Yes)
                    {
                        CreateBaseline(doc, linkInstances, baselineFile);
                        TaskDialog.Show("Change Tracker", "Baseline updated.");
                    }
                    return Result.Succeeded;
                }

                // Apply visual changes in dedicated view
                using (Transaction trans = new Transaction(doc, "Change Tracker - Highlight Changes"))
                {
                    trans.Start();

                    View3D trackingView = GetOrCreateTrackingView(doc);
                    ApplyChangeHighlighting(doc, trackingView, changes, linkInstances);

                    trans.Commit();

                    // Switch to the tracking view
                    uidoc.ActiveView = trackingView;
                }

                // Show summary
                string summary = $"=== CHANGE TRACKER RESULTS ===\n\n" +
                    $"Added (Green): {changes.Added.Count} elements\n" +
                    $"Modified (Orange): {changes.Modified.Count} elements\n" +
                    $"Deleted (Red): {changes.Deleted.Count} elements\n\n" +
                    "View: 'Change Tracker' (now active)\n\n" +
                    "Update baseline to clear these highlights?";

                var updateBaseline = TaskDialog.Show("Change Tracker", summary,
                    TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No);

                if (updateBaseline == TaskDialogResult.Yes)
                {
                    CreateBaseline(doc, linkInstances, baselineFile);
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Change Tracker Error", ex.Message + "\n\n" + ex.StackTrace);
                return Result.Failed;
            }
        }

        #region Baseline Management

        private void CreateBaseline(Document doc, List<RevitLinkInstance> linkInstances, string filePath)
        {
            var baseline = new ChangeBaseline
            {
                CreatedDate = DateTime.Now,
                ProjectName = doc.Title,
                Links = new List<LinkBaseline>()
            };

            foreach (var linkInstance in linkInstances)
            {
                Document linkDoc = linkInstance.GetLinkDocument();
                if (linkDoc == null) continue;

                var linkBaseline = new LinkBaseline
                {
                    LinkName = linkDoc.Title,
                    LinkInstanceId = linkInstance.Id.Value,
                    Elements = new List<ElementSnapshot>()
                };

                // Get transform for the link instance
                Transform linkTransform = linkInstance.GetTotalTransform();

                // Collect elements from linked model (focus on MEP and structural)
                var categories = new List<BuiltInCategory>
                {
                    BuiltInCategory.OST_PipeCurves,
                    BuiltInCategory.OST_DuctCurves,
                    BuiltInCategory.OST_CableTray,
                    BuiltInCategory.OST_Conduit,
                    BuiltInCategory.OST_PipeFitting,
                    BuiltInCategory.OST_DuctFitting,
                    BuiltInCategory.OST_MechanicalEquipment,
                    BuiltInCategory.OST_PlumbingFixtures,
                    BuiltInCategory.OST_ElectricalEquipment,
                    BuiltInCategory.OST_ElectricalFixtures,
                    BuiltInCategory.OST_Columns,
                    BuiltInCategory.OST_StructuralColumns,
                    BuiltInCategory.OST_StructuralFraming,
                    BuiltInCategory.OST_Floors,
                    BuiltInCategory.OST_Walls,
                    BuiltInCategory.OST_Ceilings,
                    BuiltInCategory.OST_GenericModel
                };

                var filter = new ElementMulticategoryFilter(categories);
                var elements = new FilteredElementCollector(linkDoc)
                    .WherePasses(filter)
                    .WhereElementIsNotElementType()
                    .ToElements();

                foreach (var elem in elements)
                {
                    var snapshot = CreateElementSnapshot(elem, linkTransform);
                    if (snapshot != null)
                        linkBaseline.Elements.Add(snapshot);
                }

                baseline.Links.Add(linkBaseline);
            }

            // Save to JSON
            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(baseline, options);
            File.WriteAllText(filePath, json);
        }

        private ElementSnapshot CreateElementSnapshot(Element elem, Transform linkTransform)
        {
            if (elem == null) return null;

            var snapshot = new ElementSnapshot
            {
                UniqueId = elem.UniqueId,
                ElementId = elem.Id.Value,
                CategoryName = elem.Category?.Name ?? "Unknown",
                TypeName = elem.GetTypeId() != ElementId.InvalidElementId
                    ? elem.Document.GetElement(elem.GetTypeId())?.Name ?? "Unknown"
                    : "Unknown",
                FamilyName = GetFamilyName(elem)
            };

            // Get bounding box in host coordinates
            BoundingBoxXYZ bb = elem.get_BoundingBox(null);
            if (bb != null)
            {
                XYZ minTransformed = linkTransform.OfPoint(bb.Min);
                XYZ maxTransformed = linkTransform.OfPoint(bb.Max);

                snapshot.BoundingBoxMin = new double[] { minTransformed.X, minTransformed.Y, minTransformed.Z };
                snapshot.BoundingBoxMax = new double[] { maxTransformed.X, maxTransformed.Y, maxTransformed.Z };

                // Calculate centroid
                XYZ center = (minTransformed + maxTransformed) / 2;
                snapshot.CenterPoint = new double[] { center.X, center.Y, center.Z };
            }

            // Get location point if available
            if (elem.Location is LocationPoint lp)
            {
                XYZ pt = linkTransform.OfPoint(lp.Point);
                snapshot.LocationPoint = new double[] { pt.X, pt.Y, pt.Z };
            }
            else if (elem.Location is LocationCurve lc)
            {
                XYZ start = linkTransform.OfPoint(lc.Curve.GetEndPoint(0));
                XYZ end = linkTransform.OfPoint(lc.Curve.GetEndPoint(1));
                snapshot.LocationPoint = new double[] { start.X, start.Y, start.Z };
                snapshot.LocationEndPoint = new double[] { end.X, end.Y, end.Z };
            }

            return snapshot;
        }

        private string GetFamilyName(Element elem)
        {
            if (elem is FamilyInstance fi)
                return fi.Symbol?.Family?.Name ?? "Unknown";
            return elem.GetType().Name;
        }

        #endregion

        #region Change Detection

        private ChangeResults CompareWithBaseline(Document doc, List<RevitLinkInstance> linkInstances, string baselineFile)
        {
            var results = new ChangeResults();

            // Load baseline
            string json = File.ReadAllText(baselineFile);
            var baseline = JsonSerializer.Deserialize<ChangeBaseline>(json);

            foreach (var linkInstance in linkInstances)
            {
                Document linkDoc = linkInstance.GetLinkDocument();
                if (linkDoc == null) continue;

                Transform linkTransform = linkInstance.GetTotalTransform();

                // Find matching baseline
                var linkBaseline = baseline.Links.FirstOrDefault(l => l.LinkName == linkDoc.Title);
                if (linkBaseline == null)
                {
                    // Entire link is new - all elements are additions
                    var allElements = new FilteredElementCollector(linkDoc)
                        .WhereElementIsNotElementType()
                        .Where(e => e.Category != null)
                        .ToList();

                    foreach (var elem in allElements)
                    {
                        results.Added.Add(new ChangeItem
                        {
                            LinkInstanceId = linkInstance.Id,
                            ElementId = new ElementId(elem.Id.Value),
                            UniqueId = elem.UniqueId,
                            ChangeType = "New Link",
                            CategoryName = elem.Category?.Name
                        });
                    }
                    continue;
                }

                // Create lookup of baseline elements by UniqueId
                var baselineDict = linkBaseline.Elements.ToDictionary(e => e.UniqueId, e => e);
                var currentIds = new HashSet<string>();

                // Check current elements against baseline
                var categories = new List<BuiltInCategory>
                {
                    BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_DuctCurves,
                    BuiltInCategory.OST_CableTray, BuiltInCategory.OST_Conduit,
                    BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_DuctFitting,
                    BuiltInCategory.OST_MechanicalEquipment, BuiltInCategory.OST_PlumbingFixtures,
                    BuiltInCategory.OST_ElectricalEquipment, BuiltInCategory.OST_ElectricalFixtures,
                    BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns,
                    BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Floors,
                    BuiltInCategory.OST_Walls, BuiltInCategory.OST_Ceilings, BuiltInCategory.OST_GenericModel
                };

                var filter = new ElementMulticategoryFilter(categories);
                var currentElements = new FilteredElementCollector(linkDoc)
                    .WherePasses(filter)
                    .WhereElementIsNotElementType()
                    .ToElements();

                foreach (var elem in currentElements)
                {
                    currentIds.Add(elem.UniqueId);
                    var currentSnapshot = CreateElementSnapshot(elem, linkTransform);
                    if (currentSnapshot == null) continue;

                    if (baselineDict.TryGetValue(elem.UniqueId, out var baselineSnapshot))
                    {
                        // Element exists - check for modifications
                        var changeDetails = DetectChanges(baselineSnapshot, currentSnapshot);
                        if (changeDetails.Count > 0)
                        {
                            results.Modified.Add(new ChangeItem
                            {
                                LinkInstanceId = linkInstance.Id,
                                ElementId = new ElementId(elem.Id.Value),
                                UniqueId = elem.UniqueId,
                                ChangeType = string.Join(", ", changeDetails),
                                CategoryName = elem.Category?.Name
                            });
                        }
                    }
                    else
                    {
                        // Element is new
                        results.Added.Add(new ChangeItem
                        {
                            LinkInstanceId = linkInstance.Id,
                            ElementId = new ElementId(elem.Id.Value),
                            UniqueId = elem.UniqueId,
                            ChangeType = "Added",
                            CategoryName = elem.Category?.Name
                        });
                    }
                }

                // Check for deleted elements
                foreach (var baselineElem in linkBaseline.Elements)
                {
                    if (!currentIds.Contains(baselineElem.UniqueId))
                    {
                        results.Deleted.Add(new ChangeItem
                        {
                            LinkInstanceId = linkInstance.Id,
                            ElementId = new ElementId(baselineElem.ElementId),
                            UniqueId = baselineElem.UniqueId,
                            ChangeType = "Deleted",
                            CategoryName = baselineElem.CategoryName,
                            DeletedLocation = baselineElem.CenterPoint
                        });
                    }
                }
            }

            return results;
        }

        private List<string> DetectChanges(ElementSnapshot baseline, ElementSnapshot current)
        {
            var changes = new List<string>();
            double tolerance = 10.0 / 304.8; // 10mm tolerance

            // Check type change
            if (baseline.TypeName != current.TypeName)
                changes.Add("Type");

            // Check family change
            if (baseline.FamilyName != current.FamilyName)
                changes.Add("Family");

            // Check position/location
            if (baseline.CenterPoint != null && current.CenterPoint != null)
            {
                double dist = Distance(baseline.CenterPoint, current.CenterPoint);
                if (dist > tolerance)
                    changes.Add($"Moved ({dist * 304.8:F0}mm)");
            }

            // Check size (bounding box)
            if (baseline.BoundingBoxMin != null && baseline.BoundingBoxMax != null &&
                current.BoundingBoxMin != null && current.BoundingBoxMax != null)
            {
                double baselineVolume = CalculateVolume(baseline.BoundingBoxMin, baseline.BoundingBoxMax);
                double currentVolume = CalculateVolume(current.BoundingBoxMin, current.BoundingBoxMax);

                if (Math.Abs(baselineVolume - currentVolume) > tolerance * tolerance * tolerance)
                    changes.Add("Size");
            }

            // Check elevation (Z coordinate)
            if (baseline.CenterPoint != null && current.CenterPoint != null)
            {
                double elevDiff = Math.Abs(baseline.CenterPoint[2] - current.CenterPoint[2]);
                if (elevDiff > tolerance)
                    changes.Add($"Elevation ({elevDiff * 304.8:F0}mm)");
            }

            return changes;
        }

        private double Distance(double[] p1, double[] p2)
        {
            return Math.Sqrt(
                Math.Pow(p1[0] - p2[0], 2) +
                Math.Pow(p1[1] - p2[1], 2) +
                Math.Pow(p1[2] - p2[2], 2));
        }

        private double CalculateVolume(double[] min, double[] max)
        {
            return Math.Abs((max[0] - min[0]) * (max[1] - min[1]) * (max[2] - min[2]));
        }

        #endregion

        #region View and Highlighting

        private View3D GetOrCreateTrackingView(Document doc)
        {
            // Look for existing view
            var existingView = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .FirstOrDefault(v => v.Name == "Change Tracker" && !v.IsTemplate);

            if (existingView != null)
                return existingView;

            // Create new 3D view
            var viewFamilyType = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.ThreeDimensional);

            if (viewFamilyType == null)
                throw new Exception("Cannot find 3D view family type");

            View3D newView = View3D.CreateIsometric(doc, viewFamilyType.Id);
            newView.Name = "Change Tracker";
            newView.DetailLevel = ViewDetailLevel.Fine;

            return newView;
        }

        private void ApplyChangeHighlighting(Document doc, View3D view, ChangeResults changes, List<RevitLinkInstance> linkInstances)
        {
            // Define colors
            Color greenColor = new Color(0, 200, 0);      // Added
            Color orangeColor = new Color(255, 165, 0);   // Modified
            Color redColor = new Color(255, 0, 0);        // Deleted
            Color greyColor = new Color(128, 128, 128);   // Unchanged

            // Create override settings
            var greenOverride = new OverrideGraphicSettings();
            greenOverride.SetProjectionLineColor(greenColor);
            greenOverride.SetSurfaceForegroundPatternColor(greenColor);
            greenOverride.SetCutLineColor(greenColor);

            var orangeOverride = new OverrideGraphicSettings();
            orangeOverride.SetProjectionLineColor(orangeColor);
            orangeOverride.SetSurfaceForegroundPatternColor(orangeColor);
            orangeOverride.SetCutLineColor(orangeColor);

            var redOverride = new OverrideGraphicSettings();
            redOverride.SetProjectionLineColor(redColor);
            redOverride.SetSurfaceForegroundPatternColor(redColor);
            redOverride.SetCutLineColor(redColor);

            var greyOverride = new OverrideGraphicSettings();
            greyOverride.SetProjectionLineColor(greyColor);
            greyOverride.SetSurfaceForegroundPatternColor(greyColor);
            greyOverride.SetHalftone(true);

            // Get solid fill pattern for surface coloring
            var solidFill = new FilteredElementCollector(doc)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .FirstOrDefault(fp => fp.GetFillPattern().IsSolidFill);

            if (solidFill != null)
            {
                greenOverride.SetSurfaceForegroundPatternId(solidFill.Id);
                orangeOverride.SetSurfaceForegroundPatternId(solidFill.Id);
                redOverride.SetSurfaceForegroundPatternId(solidFill.Id);
            }

            // Track all changed element IDs for grey-out
            var changedIds = new HashSet<string>();

            // Apply green to added elements
            foreach (var item in changes.Added)
            {
                changedIds.Add(item.UniqueId);
                try
                {
                    var linkInstance = linkInstances.FirstOrDefault(l => l.Id == item.LinkInstanceId);
                    if (linkInstance != null)
                    {
                        var linkedId = new LinkElementId(item.LinkInstanceId, item.ElementId);
                        view.SetElementOverrides(linkedId.LinkedElementId, greenOverride);
                    }
                }
                catch { }
            }

            // Apply orange to modified elements
            foreach (var item in changes.Modified)
            {
                changedIds.Add(item.UniqueId);
                try
                {
                    var linkInstance = linkInstances.FirstOrDefault(l => l.Id == item.LinkInstanceId);
                    if (linkInstance != null)
                    {
                        var linkedId = new LinkElementId(item.LinkInstanceId, item.ElementId);
                        view.SetElementOverrides(linkedId.LinkedElementId, orangeOverride);
                    }
                }
                catch { }
            }

            // For deleted elements, we need to create placeholder geometry
            // Since the elements no longer exist, we'll create DirectShapes at their last known locations
            foreach (var item in changes.Deleted)
            {
                if (item.DeletedLocation != null)
                {
                    try
                    {
                        CreateDeletedMarker(doc, view, item, redOverride, solidFill?.Id);
                    }
                    catch { }
                }
            }

            // Grey out the link instances themselves (unchanged elements will appear grey)
            foreach (var linkInstance in linkInstances)
            {
                view.SetElementOverrides(linkInstance.Id, greyOverride);
            }
        }

        private void CreateDeletedMarker(Document doc, View3D view, ChangeItem item, OverrideGraphicSettings redOverride, ElementId fillPatternId)
        {
            if (item.DeletedLocation == null) return;

            XYZ center = new XYZ(item.DeletedLocation[0], item.DeletedLocation[1], item.DeletedLocation[2]);
            double markerSize = 500.0 / 304.8; // 500mm marker

            // Create a simple box to mark deleted location
            var profile = new List<Curve>
            {
                Line.CreateBound(new XYZ(center.X - markerSize/2, center.Y - markerSize/2, center.Z),
                                 new XYZ(center.X + markerSize/2, center.Y - markerSize/2, center.Z)),
                Line.CreateBound(new XYZ(center.X + markerSize/2, center.Y - markerSize/2, center.Z),
                                 new XYZ(center.X + markerSize/2, center.Y + markerSize/2, center.Z)),
                Line.CreateBound(new XYZ(center.X + markerSize/2, center.Y + markerSize/2, center.Z),
                                 new XYZ(center.X - markerSize/2, center.Y + markerSize/2, center.Z)),
                Line.CreateBound(new XYZ(center.X - markerSize/2, center.Y + markerSize/2, center.Z),
                                 new XYZ(center.X - markerSize/2, center.Y - markerSize/2, center.Z))
            };

            var curveLoop = CurveLoop.Create(profile);
            var solid = GeometryCreationUtilities.CreateExtrusionGeometry(
                new List<CurveLoop> { curveLoop },
                XYZ.BasisZ,
                markerSize);

            var ds = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_GenericModel));
            ds.SetShape(new GeometryObject[] { solid });
            ds.SetName($"DELETED: {item.CategoryName} ({item.UniqueId.Substring(0, 8)})");

            view.SetElementOverrides(ds.Id, redOverride);
        }

        #endregion

        #region Data Classes

        private class ChangeBaseline
        {
            public DateTime CreatedDate { get; set; }
            public string ProjectName { get; set; }
            public List<LinkBaseline> Links { get; set; }
        }

        private class LinkBaseline
        {
            public string LinkName { get; set; }
            public long LinkInstanceId { get; set; }
            public List<ElementSnapshot> Elements { get; set; }
        }

        private class ElementSnapshot
        {
            public string UniqueId { get; set; }
            public long ElementId { get; set; }
            public string CategoryName { get; set; }
            public string TypeName { get; set; }
            public string FamilyName { get; set; }
            public double[] BoundingBoxMin { get; set; }
            public double[] BoundingBoxMax { get; set; }
            public double[] CenterPoint { get; set; }
            public double[] LocationPoint { get; set; }
            public double[] LocationEndPoint { get; set; }
        }

        private class ChangeResults
        {
            public List<ChangeItem> Added { get; set; } = new List<ChangeItem>();
            public List<ChangeItem> Modified { get; set; } = new List<ChangeItem>();
            public List<ChangeItem> Deleted { get; set; } = new List<ChangeItem>();
        }

        private class ChangeItem
        {
            public ElementId LinkInstanceId { get; set; }
            public ElementId ElementId { get; set; }
            public string UniqueId { get; set; }
            public string ChangeType { get; set; }
            public string CategoryName { get; set; }
            public double[] DeletedLocation { get; set; }
        }

        #endregion
    }
}
