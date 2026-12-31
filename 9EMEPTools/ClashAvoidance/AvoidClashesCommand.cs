using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using NineE.ModellingToolkit.Core;
using NineE.ModellingToolkit.Core.Connectors;
using NineE.ModellingToolkit.Core.Selection;
using UnitConv = NineE.ModellingToolkit.Core.UnitConversion;

namespace NineE.ModellingToolkit.Commands.Clashes
{
    /// <summary>
    /// Rerouting method for clash avoidance.
    /// </summary>
    public enum RerouteMethod
    {
        GoOver,
        GoUnder,
        GoAround,
        ShortestPath
    }

    /// <summary>
    /// Bend angle type for rerouting.
    /// </summary>
    public enum BendAngle
    {
        Degree90,
        Degree45
    }

    /// <summary>
    /// Settings for clash avoidance rerouting.
    /// </summary>
    public class ClashRerouteSettings
    {
        public RerouteMethod Method { get; set; } = RerouteMethod.GoOver;
        public BendAngle Angle { get; set; } = BendAngle.Degree90;
    }

    /// <summary>
    /// Avoid MEP Clashes Command: Reroutes MEP elements with proper bends to avoid clashes.
    /// Creates actual elbows/fittings and new segments.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class AvoidClashesCommand : BaseCommand
    {
        protected override string CommandName => "Avoid MEP Clashes";

        private List<BoundingBoxXYZ> _obstacleBounds = new List<BoundingBoxXYZ>();
        private List<Element> _elementsToReroute = new List<Element>();
        private ClashRerouteSettings _settings = new ClashRerouteSettings();

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Check if we already have a selection - use those as MEP elements to reroute
            var currentSelection = SelectionUtils.GetSelectedElements(UIDoc);
            var mepInSelection = currentSelection.Where(e => e is MEPCurve).ToList();

            if (mepInSelection.Count > 0)
            {
                // MEP elements already selected - use them directly
                _elementsToReroute = mepInSelection;

                // Auto-detect obstacles (structural elements)
                AutoDetectObstacles();
            }
            else
            {
                // No MEP selected - prompt user to select
                try
                {
                    var refs = UIDoc.Selection.PickObjects(
                        Autodesk.Revit.UI.Selection.ObjectType.Element,
                        new MepElementFilter(),
                        "Select MEP elements to reroute (ducts or pipes)");

                    foreach (var r in refs)
                    {
                        Element elem = Doc.GetElement(r.ElementId);
                        if (elem is MEPCurve)
                        {
                            _elementsToReroute.Add(elem);
                        }
                    }
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }

                if (_elementsToReroute.Count == 0)
                {
                    ShowWarning("No MEP elements selected.");
                    return Result.Cancelled;
                }

                // Auto-detect obstacles
                AutoDetectObstacles();
            }

            if (_obstacleBounds.Count == 0)
            {
                ShowWarning("No obstacles found (structural beams, columns, or walls).\nSelect obstacles manually or add structural elements to the model.");
                return Result.Cancelled;
            }

            // ===== Choose Rerouting Method (simplified to 2 steps) =====
            TaskDialog optionsDialog = new TaskDialog("Avoid Clashes - Options")
            {
                MainInstruction = "Rerouting Options",
                MainContent = $"MEP elements: {_elementsToReroute.Count}\n" +
                              $"Obstacles detected: {_obstacleBounds.Count}",
                CommonButtons = TaskDialogCommonButtons.Cancel
            };

            optionsDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Go OVER with 90° bends");
            optionsDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Go UNDER with 90° bends");
            optionsDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "SHORTEST PATH (auto)");

            TaskDialogResult optionsResult = optionsDialog.Show();

            switch (optionsResult)
            {
                case TaskDialogResult.CommandLink1:
                    _settings.Method = RerouteMethod.GoOver;
                    _settings.Angle = BendAngle.Degree90;
                    break;
                case TaskDialogResult.CommandLink2:
                    _settings.Method = RerouteMethod.GoUnder;
                    _settings.Angle = BendAngle.Degree90;
                    break;
                case TaskDialogResult.CommandLink3:
                    _settings.Method = RerouteMethod.ShortestPath;
                    _settings.Angle = BendAngle.Degree90;
                    break;
                default:
                    return Result.Cancelled;
            }

            // ===== EXECUTE REROUTING =====
            int successCount = 0;
            int failCount = 0;
            List<string> errors = new List<string>();

            using (Transaction trans = new Transaction(Doc, "Avoid MEP Clashes"))
            {
                trans.Start();

                foreach (var element in _elementsToReroute)
                {
                    try
                    {
                        if (RerouteElementWithBends(element))
                        {
                            successCount++;
                        }
                        else
                        {
                            failCount++;
                            errors.Add($"{GetElementName(element)}: No clash or cannot reroute");
                        }
                    }
                    catch (Exception ex)
                    {
                        failCount++;
                        errors.Add($"{GetElementName(element)}: {ex.Message}");
                    }
                }

                if (successCount > 0)
                {
                    trans.Commit();
                }
                else
                {
                    trans.RollBack();
                }
            }

            // No popup for success - only show errors if all failed
            if (successCount == 0 && failCount > 0)
            {
                string errorMsg = $"Could not reroute any elements:";
                foreach (var err in errors.Take(5))
                {
                    errorMsg += $"\n• {err}";
                }
                ShowError(errorMsg);
            }

            return successCount > 0 ? Result.Succeeded : Result.Failed;
        }

        /// <summary>
        /// Reroutes an MEP element by creating actual bends and new segments.
        /// </summary>
        private bool RerouteElementWithBends(Element element)
        {
            if (!(element is MEPCurve mepCurve))
                return false;

            LocationCurve locCurve = mepCurve.Location as LocationCurve;
            if (!(locCurve?.Curve is Line line))
                return false;

            // Get element bounding box
            BoundingBoxXYZ mepBB = mepCurve.get_BoundingBox(null);
            if (mepBB == null) return false;

            // Find clashing obstacle
            BoundingBoxXYZ clashZone = null;
            foreach (var obsBB in _obstacleBounds)
            {
                if (BoundingBoxesIntersect(mepBB, obsBB))
                {
                    if (clashZone == null)
                    {
                        clashZone = new BoundingBoxXYZ
                        {
                            Min = new XYZ(obsBB.Min.X, obsBB.Min.Y, obsBB.Min.Z),
                            Max = new XYZ(obsBB.Max.X, obsBB.Max.Y, obsBB.Max.Z)
                        };
                    }
                    else
                    {
                        // Expand to include all clashing obstacles
                        clashZone.Min = new XYZ(
                            Math.Min(clashZone.Min.X, obsBB.Min.X),
                            Math.Min(clashZone.Min.Y, obsBB.Min.Y),
                            Math.Min(clashZone.Min.Z, obsBB.Min.Z));
                        clashZone.Max = new XYZ(
                            Math.Max(clashZone.Max.X, obsBB.Max.X),
                            Math.Max(clashZone.Max.Y, obsBB.Max.Y),
                            Math.Max(clashZone.Max.Z, obsBB.Max.Z));
                    }
                }
            }

            if (clashZone == null)
                return false;

            // Fixed 100mm clearance from obstacle
            double clearance = UnitConv.FromMillimeters(100);
            double elementRadius = Math.Max(mepBB.Max.Z - mepBB.Min.Z,
                                           Math.Max(mepBB.Max.X - mepBB.Min.X, mepBB.Max.Y - mepBB.Min.Y)) / 2;

            // Determine offset direction and amount
            XYZ offsetDir;
            double offsetAmount;

            switch (_settings.Method)
            {
                case RerouteMethod.GoOver:
                    offsetDir = XYZ.BasisZ;
                    offsetAmount = clashZone.Max.Z - mepBB.Min.Z + clearance + elementRadius;
                    break;
                case RerouteMethod.GoUnder:
                    offsetDir = XYZ.BasisZ.Negate();
                    offsetAmount = mepBB.Max.Z - clashZone.Min.Z + clearance + elementRadius;
                    break;
                case RerouteMethod.GoAround:
                    // Go perpendicular to pipe direction
                    XYZ pipeDir = line.Direction.Normalize();
                    offsetDir = XYZ.BasisZ.CrossProduct(pipeDir).Normalize();
                    double halfWidth = (clashZone.Max.X - clashZone.Min.X + clashZone.Max.Y - clashZone.Min.Y) / 4;
                    offsetAmount = halfWidth + clearance + elementRadius;
                    break;
                case RerouteMethod.ShortestPath:
                default:
                    // Calculate which direction is shortest
                    double overDist = clashZone.Max.Z - mepBB.Min.Z + clearance;
                    double underDist = mepBB.Max.Z - clashZone.Min.Z + clearance;
                    if (overDist <= underDist)
                    {
                        offsetDir = XYZ.BasisZ;
                        offsetAmount = overDist + elementRadius;
                    }
                    else
                    {
                        offsetDir = XYZ.BasisZ.Negate();
                        offsetAmount = underDist + elementRadius;
                    }
                    break;
            }

            // Create the reroute
            return CreateRerouteWithFittings(mepCurve, line, clashZone, offsetDir, offsetAmount);
        }

        /// <summary>
        /// Creates a proper reroute with elbows/fittings.
        /// Splits right at the clash zone edges and creates bypass.
        /// </summary>
        private bool CreateRerouteWithFittings(MEPCurve originalCurve, Line originalLine,
            BoundingBoxXYZ clashZone, XYZ offsetDir, double offsetAmount)
        {
            XYZ lineDir = originalLine.Direction.Normalize();
            XYZ start = originalLine.GetEndPoint(0);
            XYZ end = originalLine.GetEndPoint(1);

            // Find where pipe enters and exits the clash zone along its direction
            double entryDist, exitDist;

            // Calculate intersection with clash zone bounding box along pipe direction
            if (Math.Abs(lineDir.X) > 0.5)
            {
                // Pipe runs primarily in X direction
                double sign = lineDir.X > 0 ? 1 : -1;
                entryDist = sign > 0
                    ? (clashZone.Min.X - start.X) / lineDir.X
                    : (clashZone.Max.X - start.X) / lineDir.X;
                exitDist = sign > 0
                    ? (clashZone.Max.X - start.X) / lineDir.X
                    : (clashZone.Min.X - start.X) / lineDir.X;
            }
            else if (Math.Abs(lineDir.Y) > 0.5)
            {
                // Pipe runs primarily in Y direction
                double sign = lineDir.Y > 0 ? 1 : -1;
                entryDist = sign > 0
                    ? (clashZone.Min.Y - start.Y) / lineDir.Y
                    : (clashZone.Max.Y - start.Y) / lineDir.Y;
                exitDist = sign > 0
                    ? (clashZone.Max.Y - start.Y) / lineDir.Y
                    : (clashZone.Min.Y - start.Y) / lineDir.Y;
            }
            else
            {
                // Pipe runs primarily in Z direction - use center approach
                XYZ clashCenter = (clashZone.Min + clashZone.Max) / 2;
                double centerDist = (clashCenter - start).DotProduct(lineDir);
                double halfExtent = UnitConv.FromMillimeters(300);
                entryDist = centerDist - halfExtent;
                exitDist = centerDist + halfExtent;
            }

            // Ensure entry < exit
            if (entryDist > exitDist)
            {
                double temp = entryDist;
                entryDist = exitDist;
                exitDist = temp;
            }

            // Clamp to pipe length with small margin
            double margin = UnitConv.FromMillimeters(50);
            double pipeLength = originalLine.Length;
            entryDist = Math.Max(margin, Math.Min(pipeLength - margin, entryDist));
            exitDist = Math.Max(margin, Math.Min(pipeLength - margin, exitDist));

            // If clash zone is too small, fail
            if (exitDist - entryDist < UnitConv.FromMillimeters(100))
                return false;

            // Calculate the 4 key points for the bypass
            // p1 = where we start going up (at clash entry)
            XYZ p1 = start + lineDir * entryDist;

            // p4 = where we come back down (at clash exit)
            XYZ p4 = start + lineDir * exitDist;

            // p2 = top of vertical rise (elevated above p1)
            XYZ p2 = p1 + offsetDir * offsetAmount;

            // p3 = end of horizontal bypass at elevated level (above p4)
            XYZ p3 = p4 + offsetDir * offsetAmount;

            if (_settings.Angle == BendAngle.Degree45)
            {
                // For 45°, the diagonal travels equal horizontal and vertical distances
                double diagRun = offsetAmount;

                // Adjust p2: at the end of the diagonal up
                p2 = p1 + lineDir * diagRun + offsetDir * offsetAmount;

                // Adjust p3: at the start of the diagonal down
                p3 = p4 - lineDir * diagRun + offsetDir * offsetAmount;

                // Make sure p3 is after p2 (horizontal segment exists)
                if ((p3 - p2).DotProduct(lineDir) < UnitConv.FromMillimeters(100))
                {
                    // Not enough room for 45° - fall back to 90°
                    p2 = p1 + offsetDir * offsetAmount;
                    p3 = p4 + offsetDir * offsetAmount;
                }

                return CreateSegmentChain45(originalCurve, start, p1, p2, p3, p4, end);
            }
            else
            {
                // 90° STEPPED PROFILE
                return CreateSegmentChain90(originalCurve, start, p1, p2, p3, p4, end);
            }
        }

        /// <summary>
        /// Creates a bypass reroute with 90° elbows.
        /// Deletes original, creates 5 segments: start→p1, p1→p2 (up), p2→p3 (over), p3→p4 (down), p4→end
        /// </summary>
        private bool CreateSegmentChain90(MEPCurve original, XYZ start, XYZ p1, XYZ p2, XYZ p3, XYZ p4, XYZ end)
        {
            ElementId levelId = GetLevelId(original);
            ElementId typeId = original.GetTypeId();
            ElementId originalId = original.Id;

            Doc.Regenerate();

            try
            {
                if (original is Duct duct)
                {
                    ElementId systemTypeId = GetDuctSystemTypeId(duct);

                    // Create all 5 segments
                    Duct seg1 = Duct.Create(Doc, systemTypeId, typeId, levelId, start, p1);  // horizontal to entry
                    Duct seg2 = Duct.Create(Doc, systemTypeId, typeId, levelId, p1, p2);     // vertical up
                    Duct seg3 = Duct.Create(Doc, systemTypeId, typeId, levelId, p2, p3);     // horizontal over
                    Duct seg4 = Duct.Create(Doc, systemTypeId, typeId, levelId, p3, p4);     // vertical down
                    Duct seg5 = Duct.Create(Doc, systemTypeId, typeId, levelId, p4, end);    // horizontal to end

                    CopyDuctSize(duct, seg1);
                    CopyDuctSize(duct, seg2);
                    CopyDuctSize(duct, seg3);
                    CopyDuctSize(duct, seg4);
                    CopyDuctSize(duct, seg5);

                    Doc.Regenerate();

                    // Connect with elbows
                    ConnectWithFitting(seg1, seg2);
                    ConnectWithFitting(seg2, seg3);
                    ConnectWithFitting(seg3, seg4);
                    ConnectWithFitting(seg4, seg5);

                    Doc.Delete(originalId);
                    return true;
                }
                else if (original is Pipe pipe)
                {
                    ElementId systemTypeId = GetPipingSystemTypeId(pipe);

                    Pipe seg1 = Pipe.Create(Doc, systemTypeId, typeId, levelId, start, p1);
                    Pipe seg2 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p1, p2);
                    Pipe seg3 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p2, p3);
                    Pipe seg4 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p3, p4);
                    Pipe seg5 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p4, end);

                    CopyPipeSize(pipe, seg1);
                    CopyPipeSize(pipe, seg2);
                    CopyPipeSize(pipe, seg3);
                    CopyPipeSize(pipe, seg4);
                    CopyPipeSize(pipe, seg5);

                    Doc.Regenerate();

                    ConnectWithFitting(seg1, seg2);
                    ConnectWithFitting(seg2, seg3);
                    ConnectWithFitting(seg3, seg4);
                    ConnectWithFitting(seg4, seg5);

                    Doc.Delete(originalId);
                    return true;
                }
                else if (original is CableTray cableTray)
                {
                    CableTray seg1 = CableTray.Create(Doc, typeId, start, p1, levelId);
                    CableTray seg2 = CableTray.Create(Doc, typeId, p1, p2, levelId);
                    CableTray seg3 = CableTray.Create(Doc, typeId, p2, p3, levelId);
                    CableTray seg4 = CableTray.Create(Doc, typeId, p3, p4, levelId);
                    CableTray seg5 = CableTray.Create(Doc, typeId, p4, end, levelId);

                    CopyCableTraySize(cableTray, seg1);
                    CopyCableTraySize(cableTray, seg2);
                    CopyCableTraySize(cableTray, seg3);
                    CopyCableTraySize(cableTray, seg4);
                    CopyCableTraySize(cableTray, seg5);

                    Doc.Regenerate();

                    ConnectWithFitting(seg1, seg2);
                    ConnectWithFitting(seg2, seg3);
                    ConnectWithFitting(seg3, seg4);
                    ConnectWithFitting(seg4, seg5);

                    Doc.Delete(originalId);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }

            return false;
        }

        /// <summary>
        /// Creates a bypass reroute with 45° transitions.
        /// Deletes original, creates 5 segments with 45° diagonal transitions.
        /// </summary>
        private bool CreateSegmentChain45(MEPCurve original, XYZ start, XYZ p1, XYZ p2, XYZ p3, XYZ p4, XYZ end)
        {
            ElementId levelId = GetLevelId(original);
            ElementId typeId = original.GetTypeId();
            ElementId originalId = original.Id;

            Doc.Regenerate();

            try
            {
                if (original is Duct duct)
                {
                    ElementId systemTypeId = GetDuctSystemTypeId(duct);

                    Duct seg1 = Duct.Create(Doc, systemTypeId, typeId, levelId, start, p1);
                    Duct seg2 = Duct.Create(Doc, systemTypeId, typeId, levelId, p1, p2);  // diagonal up
                    Duct seg3 = Duct.Create(Doc, systemTypeId, typeId, levelId, p2, p3);  // horizontal
                    Duct seg4 = Duct.Create(Doc, systemTypeId, typeId, levelId, p3, p4);  // diagonal down
                    Duct seg5 = Duct.Create(Doc, systemTypeId, typeId, levelId, p4, end);

                    CopyDuctSize(duct, seg1);
                    CopyDuctSize(duct, seg2);
                    CopyDuctSize(duct, seg3);
                    CopyDuctSize(duct, seg4);
                    CopyDuctSize(duct, seg5);

                    Doc.Regenerate();

                    ConnectWithFitting(seg1, seg2);
                    ConnectWithFitting(seg2, seg3);
                    ConnectWithFitting(seg3, seg4);
                    ConnectWithFitting(seg4, seg5);

                    Doc.Delete(originalId);
                    return true;
                }
                else if (original is Pipe pipe)
                {
                    ElementId systemTypeId = GetPipingSystemTypeId(pipe);

                    Pipe seg1 = Pipe.Create(Doc, systemTypeId, typeId, levelId, start, p1);
                    Pipe seg2 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p1, p2);
                    Pipe seg3 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p2, p3);
                    Pipe seg4 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p3, p4);
                    Pipe seg5 = Pipe.Create(Doc, systemTypeId, typeId, levelId, p4, end);

                    CopyPipeSize(pipe, seg1);
                    CopyPipeSize(pipe, seg2);
                    CopyPipeSize(pipe, seg3);
                    CopyPipeSize(pipe, seg4);
                    CopyPipeSize(pipe, seg5);

                    Doc.Regenerate();

                    ConnectWithFitting(seg1, seg2);
                    ConnectWithFitting(seg2, seg3);
                    ConnectWithFitting(seg3, seg4);
                    ConnectWithFitting(seg4, seg5);

                    Doc.Delete(originalId);
                    return true;
                }
                else if (original is CableTray cableTray)
                {
                    CableTray seg1 = CableTray.Create(Doc, typeId, start, p1, levelId);
                    CableTray seg2 = CableTray.Create(Doc, typeId, p1, p2, levelId);
                    CableTray seg3 = CableTray.Create(Doc, typeId, p2, p3, levelId);
                    CableTray seg4 = CableTray.Create(Doc, typeId, p3, p4, levelId);
                    CableTray seg5 = CableTray.Create(Doc, typeId, p4, end, levelId);

                    CopyCableTraySize(cableTray, seg1);
                    CopyCableTraySize(cableTray, seg2);
                    CopyCableTraySize(cableTray, seg3);
                    CopyCableTraySize(cableTray, seg4);
                    CopyCableTraySize(cableTray, seg5);

                    Doc.Regenerate();

                    ConnectWithFitting(seg1, seg2);
                    ConnectWithFitting(seg2, seg3);
                    ConnectWithFitting(seg3, seg4);
                    ConnectWithFitting(seg4, seg5);

                    Doc.Delete(originalId);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }

            return false;
        }

        /// <summary>
        /// Connects two MEP curves with an elbow fitting.
        /// Uses approach from Ribbit: find END connectors, match by proximity, verify creation.
        /// </summary>
        private void ConnectWithFitting(MEPCurve curve1, MEPCurve curve2)
        {
            try
            {
                // Get the shared endpoint between the two curves
                LocationCurve loc1 = curve1.Location as LocationCurve;
                LocationCurve loc2 = curve2.Location as LocationCurve;
                if (loc1?.Curve == null || loc2?.Curve == null) return;

                // Find the endpoint of curve1 closest to any endpoint of curve2
                XYZ c1Start = loc1.Curve.GetEndPoint(0);
                XYZ c1End = loc1.Curve.GetEndPoint(1);
                XYZ c2Start = loc2.Curve.GetEndPoint(0);
                XYZ c2End = loc2.Curve.GetEndPoint(1);

                // Find which endpoints are closest (the junction point)
                double minDist = double.MaxValue;
                XYZ junctionPoint = null;

                foreach (var p1 in new[] { c1Start, c1End })
                {
                    foreach (var p2 in new[] { c2Start, c2End })
                    {
                        double d = p1.DistanceTo(p2);
                        if (d < minDist)
                        {
                            minDist = d;
                            junctionPoint = (p1 + p2) / 2; // Midpoint of the two nearest endpoints
                        }
                    }
                }

                if (junctionPoint == null) return;

                // Find the open END connectors closest to the junction
                Connector conn1 = GetOpenEndConnectorNear(curve1, junctionPoint);
                Connector conn2 = GetOpenEndConnectorNear(curve2, junctionPoint);

                if (conn1 != null && conn2 != null && !conn1.IsConnected && !conn2.IsConnected)
                {
                    // Create elbow fitting - Revit uses routing preferences to pick the right fitting type
                    FamilyInstance fitting = Doc.Create.NewElbowFitting(conn1, conn2);

                    // Verify the fitting was created and connected
                    if (fitting == null)
                    {
                        // Fallback: try direct connection (for straight connections)
                        try { conn1.ConnectTo(conn2); } catch { }
                    }
                }
            }
            catch
            {
                // Silently fail - the segments are still created even if fitting fails
            }
        }

        /// <summary>
        /// Gets the open END connector on a curve nearest to a given point.
        /// END connectors are at the physical ends of the MEP curve (not branch connectors).
        /// </summary>
        private Connector GetOpenEndConnectorNear(MEPCurve curve, XYZ point)
        {
            ConnectorSet connectors = curve.ConnectorManager?.Connectors;
            if (connectors == null) return null;

            Connector nearest = null;
            double minDist = double.MaxValue;

            foreach (Connector c in connectors)
            {
                // Only consider END type connectors that are not connected
                if (c.ConnectorType == ConnectorType.End && !c.IsConnected)
                {
                    double dist = c.Origin.DistanceTo(point);
                    if (dist < minDist)
                    {
                        minDist = dist;
                        nearest = c;
                    }
                }
            }

            return nearest;
        }

        /// <summary>
        /// Gets the nearest unconnected connector from one curve to another (legacy method).
        /// </summary>
        private Connector GetNearestUnconnectedConnector(MEPCurve fromCurve, MEPCurve toCurve)
        {
            ConnectorSet connectors = fromCurve.ConnectorManager?.Connectors;
            if (connectors == null) return null;

            LocationCurve loc = toCurve.Location as LocationCurve;
            if (loc?.Curve == null) return null;
            XYZ targetCenter = loc.Curve.Evaluate(0.5, true);

            Connector nearest = null;
            double minDist = double.MaxValue;

            foreach (Connector c in connectors)
            {
                if (!c.IsConnected)
                {
                    double dist = c.Origin.DistanceTo(targetCenter);
                    if (dist < minDist)
                    {
                        minDist = dist;
                        nearest = c;
                    }
                }
            }

            return nearest;
        }

        /// <summary>
        /// Copies duct dimensions from source to target.
        /// </summary>
        private void CopyDuctSize(Duct source, Duct target)
        {
            if (source == null || target == null) return;

            try
            {
                // For round ducts
                Parameter diamParam = source.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                if (diamParam != null && diamParam.HasValue)
                {
                    target.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM)?.Set(diamParam.AsDouble());
                }

                // For rectangular ducts
                Parameter widthParam = source.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
                Parameter heightParam = source.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM);
                if (widthParam != null && widthParam.HasValue)
                {
                    target.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM)?.Set(widthParam.AsDouble());
                }
                if (heightParam != null && heightParam.HasValue)
                {
                    target.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)?.Set(heightParam.AsDouble());
                }
            }
            catch { }
        }

        /// <summary>
        /// Copies pipe diameter from source to target.
        /// </summary>
        private void CopyPipeSize(Pipe source, Pipe target)
        {
            if (source == null || target == null) return;

            try
            {
                Parameter diamParam = source.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (diamParam != null && diamParam.HasValue)
                {
                    target.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM)?.Set(diamParam.AsDouble());
                }
            }
            catch { }
        }

        /// <summary>
        /// Copies cable tray dimensions from source to target.
        /// </summary>
        private void CopyCableTraySize(CableTray source, CableTray target)
        {
            if (source == null || target == null) return;

            try
            {
                Parameter widthParam = source.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM);
                Parameter heightParam = source.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM);

                if (widthParam != null && widthParam.HasValue)
                {
                    target.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM)?.Set(widthParam.AsDouble());
                }
                if (heightParam != null && heightParam.HasValue)
                {
                    target.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM)?.Set(heightParam.AsDouble());
                }
            }
            catch { }
        }

        /// <summary>
        /// Gets the duct system type ID from a duct.
        /// </summary>
        private ElementId GetDuctSystemTypeId(Duct duct)
        {
            // Try to get from the duct's system parameter
            Parameter sysParam = duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM);
            if (sysParam != null && sysParam.AsElementId() != ElementId.InvalidElementId)
            {
                return sysParam.AsElementId();
            }

            // Fall back to first mechanical system type
            var systemType = new FilteredElementCollector(Doc)
                .OfClass(typeof(MechanicalSystemType))
                .FirstOrDefault();
            return systemType?.Id ?? ElementId.InvalidElementId;
        }

        /// <summary>
        /// Gets the piping system type ID from a pipe.
        /// </summary>
        private ElementId GetPipingSystemTypeId(Pipe pipe)
        {
            // Try to get from the pipe's system parameter
            Parameter sysParam = pipe.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
            if (sysParam != null && sysParam.AsElementId() != ElementId.InvalidElementId)
            {
                return sysParam.AsElementId();
            }

            // Fall back to first piping system type
            var systemType = new FilteredElementCollector(Doc)
                .OfClass(typeof(PipingSystemType))
                .FirstOrDefault();
            return systemType?.Id ?? ElementId.InvalidElementId;
        }

        /// <summary>
        /// Gets level ID for an element.
        /// </summary>
        private ElementId GetLevelId(Element element)
        {
            if (element.LevelId != ElementId.InvalidElementId)
                return element.LevelId;

            Parameter refLevel = element.get_Parameter(BuiltInParameter.RBS_START_LEVEL_PARAM);
            if (refLevel != null && refLevel.AsElementId() != ElementId.InvalidElementId)
                return refLevel.AsElementId();

            var level = new FilteredElementCollector(Doc)
                .OfClass(typeof(Level))
                .FirstOrDefault() as Level;
            return level?.Id ?? ElementId.InvalidElementId;
        }

        #region Selection Helpers

        /// <summary>
        /// Auto-detects obstacles by collecting structural elements that could clash with MEP.
        /// </summary>
        private void AutoDetectObstacles()
        {
            // Collect structural beams
            var beams = new FilteredElementCollector(Doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .WhereElementIsNotElementType()
                .ToList();

            foreach (var beam in beams)
            {
                var bb = beam.get_BoundingBox(null);
                if (bb != null) _obstacleBounds.Add(bb);
            }

            // Collect structural columns
            var columns = new FilteredElementCollector(Doc)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WhereElementIsNotElementType()
                .ToList();

            foreach (var col in columns)
            {
                var bb = col.get_BoundingBox(null);
                if (bb != null) _obstacleBounds.Add(bb);
            }

            // Collect walls
            var walls = new FilteredElementCollector(Doc)
                .OfCategory(BuiltInCategory.OST_Walls)
                .WhereElementIsNotElementType()
                .ToList();

            foreach (var wall in walls)
            {
                var bb = wall.get_BoundingBox(null);
                if (bb != null) _obstacleBounds.Add(bb);
            }

            // Also check linked models for structural elements
            var links = new FilteredElementCollector(Doc)
                .OfClass(typeof(RevitLinkInstance))
                .Cast<RevitLinkInstance>()
                .ToList();

            foreach (var linkInstance in links)
            {
                Document linkedDoc = linkInstance.GetLinkDocument();
                if (linkedDoc == null) continue;

                Transform linkTransform = linkInstance.GetTotalTransform();

                // Get structural elements from linked model
                var linkedBeams = new FilteredElementCollector(linkedDoc)
                    .OfCategory(BuiltInCategory.OST_StructuralFraming)
                    .WhereElementIsNotElementType()
                    .ToList();

                foreach (var beam in linkedBeams)
                {
                    var bb = beam.get_BoundingBox(null);
                    if (bb != null)
                    {
                        BoundingBoxXYZ transformedBB = new BoundingBoxXYZ
                        {
                            Min = linkTransform.OfPoint(bb.Min),
                            Max = linkTransform.OfPoint(bb.Max)
                        };
                        _obstacleBounds.Add(transformedBB);
                    }
                }

                var linkedColumns = new FilteredElementCollector(linkedDoc)
                    .OfCategory(BuiltInCategory.OST_StructuralColumns)
                    .WhereElementIsNotElementType()
                    .ToList();

                foreach (var col in linkedColumns)
                {
                    var bb = col.get_BoundingBox(null);
                    if (bb != null)
                    {
                        BoundingBoxXYZ transformedBB = new BoundingBoxXYZ
                        {
                            Min = linkTransform.OfPoint(bb.Min),
                            Max = linkTransform.OfPoint(bb.Max)
                        };
                        _obstacleBounds.Add(transformedBB);
                    }
                }
            }
        }

        private void SelectHostObstacles()
        {
            try
            {
                var refs = UIDoc.Selection.PickObjects(
                    Autodesk.Revit.UI.Selection.ObjectType.Element,
                    "Select obstacle elements");

                foreach (var r in refs)
                {
                    Element elem = Doc.GetElement(r.ElementId);
                    if (elem != null)
                    {
                        var bb = elem.get_BoundingBox(null);
                        if (bb != null) _obstacleBounds.Add(bb);
                    }
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { }
        }

        private void SelectLinkedObstacles()
        {
            try
            {
                var references = UIDoc.Selection.PickObjects(
                    Autodesk.Revit.UI.Selection.ObjectType.LinkedElement,
                    "Select obstacles in linked model");

                foreach (var reference in references)
                {
                    RevitLinkInstance linkInstance = Doc.GetElement(reference.ElementId) as RevitLinkInstance;
                    if (linkInstance == null) continue;

                    Document linkedDoc = linkInstance.GetLinkDocument();
                    if (linkedDoc == null) continue;

                    Element linkedElement = linkedDoc.GetElement(reference.LinkedElementId);
                    if (linkedElement == null) continue;

                    var bb = linkedElement.get_BoundingBox(null);
                    if (bb != null)
                    {
                        Transform linkTransform = linkInstance.GetTotalTransform();
                        BoundingBoxXYZ transformedBB = new BoundingBoxXYZ
                        {
                            Min = linkTransform.OfPoint(bb.Min),
                            Max = linkTransform.OfPoint(bb.Max)
                        };
                        _obstacleBounds.Add(transformedBB);
                    }
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { }
        }

        private void UseSelectionAsObstacles()
        {
            var selectedElements = SelectionUtils.GetSelectedElements(UIDoc);
            foreach (var elem in selectedElements)
            {
                var bb = elem.get_BoundingBox(null);
                if (bb != null) _obstacleBounds.Add(bb);
            }
        }

        #endregion

        private bool BoundingBoxesIntersect(BoundingBoxXYZ bb1, BoundingBoxXYZ bb2)
        {
            return bb1.Min.X <= bb2.Max.X && bb1.Max.X >= bb2.Min.X &&
                   bb1.Min.Y <= bb2.Max.Y && bb1.Max.Y >= bb2.Min.Y &&
                   bb1.Min.Z <= bb2.Max.Z && bb1.Max.Z >= bb2.Min.Z;
        }

        private string GetElementName(Element element)
        {
            string name = element.Name;
            if (string.IsNullOrEmpty(name))
                name = element.Category?.Name ?? "Element";
            return $"{name} (ID: {element.Id.Value})";
        }
    }

    /// <summary>
    /// Quick Clash Check Command.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ClashCheckCommand : BaseCommand
    {
        protected override string CommandName => "Clash Check";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            var obstacles = SelectionUtils.GetSelectedElements(UIDoc);

            if (obstacles.Count == 0)
            {
                ShowWarning("Select obstacle elements first, then run Clash Check.");
                return Result.Cancelled;
            }

            var mepElements = new FilteredElementCollector(Doc)
                .OfClass(typeof(MEPCurve))
                .WhereElementIsNotElementType()
                .ToList();

            List<ElementId> clashingIds = new List<ElementId>();

            foreach (var obstacle in obstacles)
            {
                BoundingBoxXYZ obstacleBB = obstacle.get_BoundingBox(null);
                if (obstacleBB == null) continue;

                foreach (var mep in mepElements)
                {
                    if (obstacles.Any(o => o.Id == mep.Id)) continue;

                    BoundingBoxXYZ mepBB = mep.get_BoundingBox(null);
                    if (mepBB == null) continue;

                    if (BoundingBoxesIntersect(obstacleBB, mepBB))
                    {
                        if (!clashingIds.Contains(mep.Id))
                            clashingIds.Add(mep.Id);
                    }
                }
            }

            // Select clashing elements (no popup)
            if (clashingIds.Count > 0)
            {
                UIDoc.Selection.SetElementIds(clashingIds);
            }

            return Result.Succeeded;
        }

        private bool BoundingBoxesIntersect(BoundingBoxXYZ bb1, BoundingBoxXYZ bb2)
        {
            return bb1.Min.X <= bb2.Max.X && bb1.Max.X >= bb2.Min.X &&
                   bb1.Min.Y <= bb2.Max.Y && bb1.Max.Y >= bb2.Min.Y &&
                   bb1.Min.Z <= bb2.Max.Z && bb1.Max.Z >= bb2.Min.Z;
        }
    }

    /// <summary>
    /// Clash Report Command.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class ClashReportCommand : BaseCommand
    {
        protected override string CommandName => "Clash Report";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            var structuralElements = new FilteredElementCollector(Doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .WhereElementIsNotElementType()
                .ToList();

            structuralElements.AddRange(new FilteredElementCollector(Doc)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WhereElementIsNotElementType());

            var mepElements = new FilteredElementCollector(Doc)
                .OfClass(typeof(MEPCurve))
                .WhereElementIsNotElementType()
                .ToList();

            int clashCount = 0;
            Dictionary<string, int> clashByCategory = new Dictionary<string, int>();

            foreach (var structural in structuralElements)
            {
                BoundingBoxXYZ structBB = structural.get_BoundingBox(null);
                if (structBB == null) continue;

                foreach (var mep in mepElements)
                {
                    BoundingBoxXYZ mepBB = mep.get_BoundingBox(null);
                    if (mepBB == null) continue;

                    if (BoundingBoxesIntersect(structBB, mepBB))
                    {
                        clashCount++;
                        string category = mep.Category?.Name ?? "Unknown";
                        if (!clashByCategory.ContainsKey(category))
                            clashByCategory[category] = 0;
                        clashByCategory[category]++;
                    }
                }
            }

            string report = $"MEP vs Structural Clash Report\n" +
                           $"==============================\n\n" +
                           $"Structural elements: {structuralElements.Count}\n" +
                           $"MEP elements: {mepElements.Count}\n\n" +
                           $"Total clashes: {clashCount}\n\n";

            if (clashByCategory.Count > 0)
            {
                report += "By MEP category:\n";
                foreach (var kvp in clashByCategory.OrderByDescending(k => k.Value))
                    report += $"  • {kvp.Key}: {kvp.Value}\n";
            }

            ShowInfo(report);
            return Result.Succeeded;
        }

        private bool BoundingBoxesIntersect(BoundingBoxXYZ bb1, BoundingBoxXYZ bb2)
        {
            return bb1.Min.X <= bb2.Max.X && bb1.Max.X >= bb2.Min.X &&
                   bb1.Min.Y <= bb2.Max.Y && bb1.Max.Y >= bb2.Min.Y &&
                   bb1.Min.Z <= bb2.Max.Z && bb1.Max.Z >= bb2.Min.Z;
        }
    }
}
