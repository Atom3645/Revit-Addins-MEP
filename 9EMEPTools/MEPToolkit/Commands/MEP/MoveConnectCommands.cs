using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using NineE.ModellingToolkit.Core;
using NineE.ModellingToolkit.Core.Connectors;
using NineE.ModellingToolkit.Core.Selection;

namespace NineE.ModellingToolkit.Commands.MEP
{
    /// <summary>
    /// Move Connect Command: Moves an element and connects it to another element's connector.
    /// Workflow: Run command → Pick element to move → Pick target connector
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class MoveConnectCommand : BaseCommand
    {
        protected override string CommandName => "Move Connect";

        /// <summary>
        /// Whether to also align the element's orientation to match the target.
        /// </summary>
        protected virtual bool AlignOrientation => false;

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Step 1: Select the element to move
            Element elementToMove = SelectionUtils.PickElement(
                UIDoc,
                "Select the element to move",
                new HasConnectorsFilter());

            if (elementToMove == null)
            {
                return Result.Cancelled;
            }

            // Step 2: Select the target connector location
            XYZ targetPoint = null;
            Element targetElement = null;
            Connector targetConnector = null;

            try
            {
                var reference = UIDoc.Selection.PickObject(
                    Autodesk.Revit.UI.Selection.ObjectType.PointOnElement,
                    new HasConnectorsFilter(),
                    "Select the target connector to connect to");

                targetElement = Doc.GetElement(reference.ElementId);
                targetPoint = reference.GlobalPoint;

                // Find the nearest connector to the picked point
                targetConnector = ConnectorUtils.GetNearestConnector(targetElement, targetPoint);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }

            if (targetConnector == null)
            {
                ShowError("Could not find a connector at the selected location.");
                return Result.Failed;
            }

            // Find the best connector on the element to move
            var moveConnectors = ConnectorUtils.GetConnectors(elementToMove).ToList();
            if (moveConnectors.Count == 0)
            {
                ShowError("The selected element has no connectors.");
                return Result.Failed;
            }

            // Find compatible connector
            Connector sourceConnector = FindCompatibleConnector(moveConnectors, targetConnector);

            if (sourceConnector == null)
            {
                ShowError("No compatible connector found on the element to move.\n\n" +
                          "The connectors may be of different types (duct vs. pipe) or shapes.");
                return Result.Failed;
            }

            // Calculate the move
            XYZ moveVector = targetConnector.Origin - sourceConnector.Origin;

            // Execute the move and connect
            using (Transaction trans = new Transaction(Doc, CommandName))
            {
                trans.Start();

                try
                {
                    // Move the element
                    ElementTransformUtils.MoveElement(Doc, elementToMove.Id, moveVector);

                    // Optionally align orientation
                    if (AlignOrientation)
                    {
                        AlignElementToConnector(elementToMove, sourceConnector, targetConnector);
                    }

                    // Connect the connectors (re-get connector after move)
                    var movedConnector = ConnectorUtils.GetNearestConnector(
                        Doc.GetElement(elementToMove.Id),
                        targetConnector.Origin);

                    if (movedConnector != null && !movedConnector.IsConnected)
                    {
                        movedConnector.ConnectTo(targetConnector);
                    }

                    trans.Commit();
                    return Result.Succeeded;
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    ShowError($"Failed to move and connect: {ex.Message}");
                    return Result.Failed;
                }
            }
        }

        /// <summary>
        /// Finds a compatible connector on the source element for the target connector.
        /// </summary>
        private Connector FindCompatibleConnector(IList<Connector> sourceConnectors, Connector targetConnector)
        {
            // First, try to find an unused compatible connector
            var compatibleUnused = sourceConnectors
                .Where(c => !c.IsConnected && ConnectorUtils.AreConnectorsCompatible(c, targetConnector))
                .OrderBy(c => c.Origin.DistanceTo(targetConnector.Origin))
                .FirstOrDefault();

            if (compatibleUnused != null)
            {
                return compatibleUnused;
            }

            // Fall back to any compatible connector
            return sourceConnectors
                .Where(c => ConnectorUtils.AreConnectorsCompatible(c, targetConnector))
                .OrderBy(c => c.Origin.DistanceTo(targetConnector.Origin))
                .FirstOrDefault();
        }

        /// <summary>
        /// Aligns the element's orientation to match the target connector.
        /// </summary>
        protected void AlignElementToConnector(Element element, Connector sourceConnector, Connector targetConnector)
        {
            // Get directions
            XYZ sourceDirection = ConnectorUtils.GetConnectorDirection(sourceConnector);
            XYZ targetDirection = ConnectorUtils.GetConnectorDirection(targetConnector);

            // Target should face opposite to source (they connect head-on)
            XYZ desiredDirection = targetDirection.Negate();

            // Calculate rotation angle
            double angle = ConnectorUtils.GetRotationAngle(sourceDirection, desiredDirection, XYZ.BasisZ);

            if (Math.Abs(angle) > 0.001) // More than ~0.05 degrees
            {
                // Rotate around the connection point
                Line axis = Line.CreateBound(
                    targetConnector.Origin,
                    targetConnector.Origin + XYZ.BasisZ);

                ElementTransformUtils.RotateElement(Doc, element.Id, axis, angle);
            }
        }
    }

    /// <summary>
    /// Move Connect Align Command: Moves an element, connects it, and aligns its orientation.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class MoveConnectAlignCommand : MoveConnectCommand
    {
        protected override string CommandName => "Move Connect Align";
        protected override bool AlignOrientation => true;
    }

    /// <summary>
    /// Align 3D Command: Aligns second-picked element to match first-picked element's slope, elevation, and axis.
    /// Workflow: Run command → Pick SOURCE (stays) → Pick TARGET (aligns to source)
    /// No popup after operation.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class Align3DCommand : BaseCommand
    {
        protected override string CommandName => "Align 3D";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Step 1: Pick the SOURCE element (reference - this one stays put)
            Element sourceElement = null;
            XYZ sourcePoint = null;

            try
            {
                var sourceRef = UIDoc.Selection.PickObject(
                    Autodesk.Revit.UI.Selection.ObjectType.PointOnElement,
                    new MepElementFilter(),
                    "Pick SOURCE (reference - stays in place)");

                sourceElement = Doc.GetElement(sourceRef.ElementId);
                sourcePoint = sourceRef.GlobalPoint;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }

            if (sourceElement == null)
            {
                return Result.Cancelled;
            }

            // Step 2: Pick single TARGET element (will align to source)
            Element targetElement = null;
            XYZ targetPoint = null;

            try
            {
                var targetRef = UIDoc.Selection.PickObject(
                    Autodesk.Revit.UI.Selection.ObjectType.PointOnElement,
                    new MepElementFilter(),
                    "Pick TARGET (will align to source)");

                targetElement = Doc.GetElement(targetRef.ElementId);
                targetPoint = targetRef.GlobalPoint;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }

            if (targetElement == null || targetElement.Id == sourceElement.Id)
            {
                return Result.Cancelled;
            }

            // Get source properties (slope, elevation, axis)
            MEPCurve sourceCurve = sourceElement as MEPCurve;
            MEPCurve targetCurve = targetElement as MEPCurve;

            if (sourceCurve == null || targetCurve == null)
            {
                ShowError("Both elements must be MEP curves (ducts, pipes, etc.).");
                return Result.Failed;
            }

            using (Transaction trans = new Transaction(Doc, "Align 3D"))
            {
                trans.Start();

                try
                {
                    AlignCurveToSource(sourceCurve, sourcePoint, targetCurve, targetPoint);
                    trans.Commit();
                    // No popup - as requested
                    return Result.Succeeded;
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    ShowError($"Failed to align: {ex.Message}");
                    return Result.Failed;
                }
            }
        }

        /// <summary>
        /// Aligns target curve to match source's CENTERLINE - orientation, elevation, axis, and position.
        /// Works in 3D views AND floor plan views.
        /// </summary>
        private void AlignCurveToSource(MEPCurve sourceCurve, XYZ sourcePoint, MEPCurve targetCurve, XYZ targetPoint)
        {
            LocationCurve sourceLocCurve = sourceCurve.Location as LocationCurve;
            LocationCurve targetLocCurve = targetCurve.Location as LocationCurve;

            if (sourceLocCurve?.Curve == null || targetLocCurve?.Curve == null)
            {
                throw new InvalidOperationException("Could not get curve geometry.");
            }

            Curve sourceCurveGeom = sourceLocCurve.Curve;
            Curve targetCurveGeom = targetLocCurve.Curve;

            // Get source direction (normalized, accounts for slope)
            XYZ sourceDir = (sourceCurveGeom.GetEndPoint(1) - sourceCurveGeom.GetEndPoint(0)).Normalize();
            XYZ targetDir = (targetCurveGeom.GetEndPoint(1) - targetCurveGeom.GetEndPoint(0)).Normalize();

            // Get target endpoints
            XYZ targetStart = targetCurveGeom.GetEndPoint(0);
            XYZ targetEnd = targetCurveGeom.GetEndPoint(1);

            // Find closest point on source centerline to target pick point
            XYZ closestPointOnSource = GetClosestPointOnCurve(sourceCurveGeom, targetPoint);

            // Step 1: Align axis (rotate target to match source direction in plan)
            XYZ sourceHorizontal = new XYZ(sourceDir.X, sourceDir.Y, 0);
            XYZ targetHorizontal = new XYZ(targetDir.X, targetDir.Y, 0);

            if (!sourceHorizontal.IsZeroLength() && !targetHorizontal.IsZeroLength())
            {
                sourceHorizontal = sourceHorizontal.Normalize();
                targetHorizontal = targetHorizontal.Normalize();

                // Calculate rotation angle in plan (around Z axis)
                double angle = Math.Atan2(
                    sourceHorizontal.X * targetHorizontal.Y - sourceHorizontal.Y * targetHorizontal.X,
                    sourceHorizontal.X * targetHorizontal.X + sourceHorizontal.Y * targetHorizontal.Y);

                if (Math.Abs(angle) > 0.001) // More than ~0.05 degrees
                {
                    // Rotate around target's center point
                    XYZ targetCenter = (targetStart + targetEnd) / 2;
                    Line rotAxis = Line.CreateBound(targetCenter, targetCenter + XYZ.BasisZ);
                    ElementTransformUtils.RotateElement(Doc, targetCurve.Id, rotAxis, -angle);

                    // Re-get curve after rotation
                    Doc.Regenerate();
                    targetLocCurve = targetCurve.Location as LocationCurve;
                    targetCurveGeom = targetLocCurve.Curve;
                    targetStart = targetCurveGeom.GetEndPoint(0);
                    targetEnd = targetCurveGeom.GetEndPoint(1);
                }
            }

            // Step 2: ALIGN CENTERLINES - move target perpendicular to its direction
            // so its centerline aligns with the source centerline
            {
                // Re-read current state
                targetLocCurve = targetCurve.Location as LocationCurve;
                targetCurveGeom = targetLocCurve.Curve;
                targetStart = targetCurveGeom.GetEndPoint(0);
                targetEnd = targetCurveGeom.GetEndPoint(1);
                XYZ targetCenter = (targetStart + targetEnd) / 2;

                // Find the closest point on SOURCE line to target center (this gives us where target should be)
                XYZ closestOnSource = GetClosestPointOnCurve(sourceCurveGeom, targetCenter);

                // Calculate perpendicular offset (in horizontal plane for plan view compatibility)
                XYZ offset = closestOnSource - targetCenter;

                // For plan views: use full XY offset; for 3D: use perpendicular component only
                // We want to align both horizontally AND vertically to match centerlines
                // Apply horizontal offset (perpendicular to target direction)
                XYZ currentDir = (targetEnd - targetStart).Normalize();
                XYZ horizontal = new XYZ(currentDir.X, currentDir.Y, 0);

                if (!horizontal.IsZeroLength())
                {
                    horizontal = horizontal.Normalize();
                    XYZ perpendicular = new XYZ(-horizontal.Y, horizontal.X, 0); // perpendicular in XY plane

                    // Project offset onto perpendicular direction (horizontal centerline alignment)
                    double perpOffset = offset.X * perpendicular.X + offset.Y * perpendicular.Y;

                    if (Math.Abs(perpOffset) > 0.001)
                    {
                        XYZ moveVector = perpendicular * perpOffset;
                        ElementTransformUtils.MoveElement(Doc, targetCurve.Id, moveVector);
                        Doc.Regenerate();
                    }
                }
            }

            // Step 3: Match elevation - move target so centerline aligns vertically with source
            {
                targetLocCurve = targetCurve.Location as LocationCurve;
                targetCurveGeom = targetLocCurve.Curve;
                targetStart = targetCurveGeom.GetEndPoint(0);
                targetEnd = targetCurveGeom.GetEndPoint(1);
                XYZ targetCenter = (targetStart + targetEnd) / 2;

                // Find closest point on source to target center for elevation reference
                XYZ closestOnSource = GetClosestPointOnCurve(sourceCurveGeom, targetCenter);

                double deltaZ = closestOnSource.Z - targetCenter.Z;

                if (Math.Abs(deltaZ) > 0.001)
                {
                    ElementTransformUtils.MoveElement(Doc, targetCurve.Id, new XYZ(0, 0, deltaZ));
                    Doc.Regenerate();
                }
            }

            // Step 4: Match slope - adjust target endpoints to have same slope as source
            double sourceSlope = GetCurveSlope(sourceCurveGeom);

            if (Math.Abs(sourceSlope) > 0.0001) // Source has slope
            {
                // Re-get current target curve
                targetLocCurve = targetCurve.Location as LocationCurve;
                targetCurveGeom = targetLocCurve.Curve;
                targetStart = targetCurveGeom.GetEndPoint(0);
                targetEnd = targetCurveGeom.GetEndPoint(1);

                // Calculate new endpoints with matching slope
                double run = Math.Sqrt(Math.Pow(targetEnd.X - targetStart.X, 2) + Math.Pow(targetEnd.Y - targetStart.Y, 2));
                double newRise = run * sourceSlope;

                // Adjust Z based on slope from midpoint
                XYZ midPoint = (targetStart + targetEnd) / 2;
                double halfRise = newRise / 2;

                XYZ newStart = new XYZ(targetStart.X, targetStart.Y, midPoint.Z - halfRise);
                XYZ newEnd = new XYZ(targetEnd.X, targetEnd.Y, midPoint.Z + halfRise);

                // Create new curve with adjusted endpoints
                Line newLine = Line.CreateBound(newStart, newEnd);
                targetLocCurve.Curve = newLine;
            }
        }

        /// <summary>
        /// Gets the closest point on a curve to a given point.
        /// </summary>
        private XYZ GetClosestPointOnCurve(Curve curve, XYZ point)
        {
            if (curve is Line line)
            {
                XYZ lineDir = line.Direction.Normalize();
                XYZ startToPoint = point - line.GetEndPoint(0);
                double param = startToPoint.DotProduct(lineDir);
                double lineLength = line.Length;
                param = Math.Max(0, Math.Min(lineLength, param));
                return line.GetEndPoint(0) + lineDir * param;
            }

            IntersectionResult result = curve.Project(point);
            return result?.XYZPoint ?? curve.Evaluate(0.5, true);
        }

        /// <summary>
        /// Gets the slope of a curve (rise/run).
        /// </summary>
        private double GetCurveSlope(Curve curve)
        {
            XYZ start = curve.GetEndPoint(0);
            XYZ end = curve.GetEndPoint(1);
            double run = Math.Sqrt(Math.Pow(end.X - start.X, 2) + Math.Pow(end.Y - start.Y, 2));
            double rise = end.Z - start.Z;
            return Math.Abs(run) < 0.001 ? 0 : rise / run;
        }
    }

    /// <summary>
    /// Branch Align Command: Aligns second-picked element to first-picked element's elevation.
    /// Workflow: Run command → Pick SOURCE (stays) → Pick TARGET (moves to source elevation)
    /// No popup after operation.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class BranchAlignCommand : BaseCommand
    {
        protected override string CommandName => "Branch Align";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Step 1: Pick the SOURCE element (reference - picks whole element/centerline)
            Element sourceElement = null;

            try
            {
                var sourceRef = UIDoc.Selection.PickObject(
                    Autodesk.Revit.UI.Selection.ObjectType.Element,
                    new MepElementFilter(),
                    "Pick SOURCE element (reference - stays in place)");

                sourceElement = Doc.GetElement(sourceRef.ElementId);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }

            if (sourceElement == null)
            {
                return Result.Cancelled;
            }

            // Step 2: Pick the TARGET element (will move to source elevation)
            Element targetElement = null;

            try
            {
                var targetRef = UIDoc.Selection.PickObject(
                    Autodesk.Revit.UI.Selection.ObjectType.Element,
                    new MepElementFilter(),
                    "Pick TARGET element (will move to source elevation)");

                targetElement = Doc.GetElement(targetRef.ElementId);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }

            if (targetElement == null || targetElement.Id == sourceElement.Id)
            {
                return Result.Cancelled;
            }

            // Both elements should be MEP curves
            MEPCurve sourceCurve = sourceElement as MEPCurve;
            MEPCurve targetCurve = targetElement as MEPCurve;

            if (sourceCurve == null || targetCurve == null)
            {
                ShowError("Both elements must be MEP curves (ducts, pipes, etc.).");
                return Result.Failed;
            }

            using (Transaction trans = new Transaction(Doc, "Branch Align"))
            {
                trans.Start();

                try
                {
                    LocationCurve sourceLocCurve = sourceCurve.Location as LocationCurve;
                    LocationCurve targetLocCurve = targetCurve.Location as LocationCurve;

                    if (sourceLocCurve?.Curve == null || targetLocCurve?.Curve == null)
                    {
                        trans.RollBack();
                        ShowError("Could not get curve geometry.");
                        return Result.Failed;
                    }

                    // Get centerline midpoints
                    XYZ sourceMidpoint = sourceLocCurve.Curve.Evaluate(0.5, true);
                    XYZ targetMidpoint = targetLocCurve.Curve.Evaluate(0.5, true);

                    // Find the closest point on source centerline to target centerline
                    XYZ closestPointOnSource = GetClosestPointOnCurve(sourceLocCurve.Curve, targetMidpoint);

                    // Calculate Z offset to align target centerline to source centerline elevation
                    double sourceZ = closestPointOnSource.Z;
                    double targetZ = targetMidpoint.Z;
                    double deltaZ = sourceZ - targetZ;

                    // Move target to match source elevation
                    if (Math.Abs(deltaZ) > 0.001) // > 0.3mm
                    {
                        ElementTransformUtils.MoveElement(Doc, targetElement.Id, new XYZ(0, 0, deltaZ));
                    }

                    trans.Commit();
                    // No popup - as requested
                    return Result.Succeeded;
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    ShowError($"Failed to align: {ex.Message}");
                    return Result.Failed;
                }
            }
        }

        /// <summary>
        /// Gets the closest point on a curve to a given point.
        /// </summary>
        private XYZ GetClosestPointOnCurve(Curve curve, XYZ point)
        {
            if (curve is Line line)
            {
                XYZ lineDir = line.Direction.Normalize();
                XYZ startToPoint = point - line.GetEndPoint(0);
                double param = startToPoint.DotProduct(lineDir);
                double lineLength = line.Length;
                param = Math.Max(0, Math.Min(lineLength, param));
                return line.GetEndPoint(0) + lineDir * param;
            }

            IntersectionResult result = curve.Project(point);
            return result?.XYZPoint ?? curve.Evaluate(0.5, true);
        }
    }
}
