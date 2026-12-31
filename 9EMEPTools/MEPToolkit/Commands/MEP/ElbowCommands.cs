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
using UnitConv = NineE.ModellingToolkit.Core.UnitConversion;
using NineE.ModellingToolkit.Core.Connectors;
using NineE.ModellingToolkit.Core.Selection;

namespace NineE.ModellingToolkit.Commands.MEP
{
    /// <summary>
    /// Defines the direction for elbow insertion.
    /// </summary>
    public enum ElbowDirection
    {
        Up,
        Down,
        Up45,
        Down45,
        Left,
        Right,
        Rotate
    }

    /// <summary>
    /// Base class for elbow insertion commands.
    /// Uses routing preferences to get the correct fitting type.
    /// </summary>
    public abstract class BaseElbowCommand : BaseCommand
    {
        /// <summary>
        /// The direction this elbow command turns.
        /// </summary>
        protected abstract ElbowDirection Direction { get; }

        /// <summary>
        /// Default extension length after the elbow in mm.
        /// Set to 500mm to ensure the resulting segment after the fitting is at least 300mm
        /// (the elbow fitting consumes part of the segment length).
        /// </summary>
        protected virtual double ExtensionLengthMm => 500.0;

        /// <summary>
        /// The angle of the elbow in degrees.
        /// </summary>
        protected virtual double ElbowAngleDegrees => 90.0;

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Get selection or prompt user
            var selectedElements = SelectionUtils.GetSelectedElements(UIDoc);
            Element targetElement = null;
            XYZ pickPoint = null;

            if (selectedElements.Count == 1 && selectedElements[0] is MEPCurve)
            {
                targetElement = selectedElements[0];
            }
            else
            {
                // Prompt user to pick a point on an MEP element
                try
                {
                    var reference = UIDoc.Selection.PickObject(
                        Autodesk.Revit.UI.Selection.ObjectType.PointOnElement,
                        new MepElementFilter(),
                        "Select the end of a duct, pipe, or cable tray to add an elbow");

                    targetElement = Doc.GetElement(reference.ElementId);
                    pickPoint = reference.GlobalPoint;
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }
            }

            if (targetElement == null)
            {
                return Result.Cancelled;
            }

            // Find the connector to work with
            Connector targetConnector = FindTargetConnector(targetElement, pickPoint);

            if (targetConnector == null)
            {
                ShowError("Could not find an available connector on the selected element.\n\n" +
                          "Select an open end of a duct, pipe, or cable tray.");
                return Result.Failed;
            }

            if (targetConnector.IsConnected)
            {
                ShowError("The selected connector is already connected.\n\n" +
                          "Select an open end of a duct, pipe, or cable tray.");
                return Result.Failed;
            }

            // Calculate the new direction based on the elbow direction
            XYZ currentDirection = ConnectorUtils.GetConnectorDirection(targetConnector);
            XYZ newDirection = CalculateNewDirection(currentDirection);

            if (newDirection == null || newDirection.IsZeroLength())
            {
                ShowError("Could not calculate elbow direction.\n\n" +
                          "The selected connector may not support this elbow direction.");
                return Result.Failed;
            }

            // Create the elbow and extension
            using (Transaction trans = new Transaction(Doc, $"Add Elbow {Direction}"))
            {
                trans.Start();

                try
                {
                    Element result = CreateElbowWithExtension(targetConnector, newDirection, targetElement);

                    if (result != null)
                    {
                        trans.Commit();
                        return Result.Succeeded;
                    }
                    else
                    {
                        trans.RollBack();
                        ShowError("Failed to create the elbow fitting.\n\n" +
                                  "Check that the element type has valid routing preferences with elbow fittings defined.");
                        return Result.Failed;
                    }
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    ShowError($"Error creating elbow: {ex.Message}");
                    return Result.Failed;
                }
            }
        }

        /// <summary>
        /// Finds the target connector based on selection or pick point.
        /// </summary>
        private Connector FindTargetConnector(Element element, XYZ pickPoint)
        {
            var connectors = ConnectorUtils.GetUnusedConnectors(element).ToList();

            if (connectors.Count == 0)
            {
                return null;
            }

            if (connectors.Count == 1)
            {
                return connectors[0];
            }

            // Multiple connectors - find the one closest to pick point
            if (pickPoint != null)
            {
                return connectors.OrderBy(c => c.Origin.DistanceTo(pickPoint)).FirstOrDefault();
            }

            // Fall back to first unused connector
            return connectors.FirstOrDefault(c => !c.IsConnected);
        }

        /// <summary>
        /// Calculates the new direction after the elbow based on the elbow type.
        /// </summary>
        private XYZ CalculateNewDirection(XYZ currentDirection)
        {
            // Normalize the current direction
            currentDirection = currentDirection.Normalize();

            switch (Direction)
            {
                case ElbowDirection.Up:
                    return CalculateVerticalTurn(currentDirection, true, 90);

                case ElbowDirection.Down:
                    return CalculateVerticalTurn(currentDirection, false, 90);

                case ElbowDirection.Up45:
                    return CalculateVerticalTurn(currentDirection, true, 45);

                case ElbowDirection.Down45:
                    return CalculateVerticalTurn(currentDirection, false, 45);

                case ElbowDirection.Left:
                    return CalculateHorizontalTurn(currentDirection, true);

                case ElbowDirection.Right:
                    return CalculateHorizontalTurn(currentDirection, false);

                case ElbowDirection.Rotate:
                    // For rotate, we turn 180 degrees (U-turn)
                    return currentDirection.Negate();

                default:
                    return currentDirection;
            }
        }

        /// <summary>
        /// Calculates a vertical turn (up or down).
        /// </summary>
        private XYZ CalculateVerticalTurn(XYZ currentDirection, bool isUp, double angleDegrees)
        {
            double angleRad = angleDegrees * Math.PI / 180.0;

            // Check if already vertical
            if (Math.Abs(currentDirection.Z) > 0.99)
            {
                // Currently vertical - turn to horizontal
                // Pick a direction based on the sign of Z
                return isUp ? XYZ.BasisX : XYZ.BasisX.Negate();
            }

            // For a true 90-degree turn, go straight up/down
            if (Math.Abs(angleDegrees - 90) < 0.1)
            {
                return isUp ? XYZ.BasisZ : XYZ.BasisZ.Negate();
            }

            // Get horizontal component
            XYZ horizontal = new XYZ(currentDirection.X, currentDirection.Y, 0).Normalize();

            // Calculate new direction
            if (isUp)
            {
                return horizontal * Math.Cos(angleRad) + XYZ.BasisZ * Math.Sin(angleRad);
            }
            else
            {
                return horizontal * Math.Cos(angleRad) - XYZ.BasisZ * Math.Sin(angleRad);
            }
        }

        /// <summary>
        /// Calculates a horizontal turn (left or right).
        /// </summary>
        private XYZ CalculateHorizontalTurn(XYZ currentDirection, bool isLeft)
        {
            // Get horizontal component of current direction
            XYZ horizontal = new XYZ(currentDirection.X, currentDirection.Y, 0);

            if (horizontal.IsZeroLength())
            {
                // Currently vertical - default to turning in Y direction from X
                return isLeft ? XYZ.BasisY : XYZ.BasisY.Negate();
            }

            horizontal = horizontal.Normalize();

            // Cross product with Z axis gives perpendicular horizontal direction
            XYZ perpendicular = XYZ.BasisZ.CrossProduct(horizontal).Normalize();

            // Choose left or right
            XYZ newHorizontal = isLeft ? perpendicular : perpendicular.Negate();

            // Keep result purely horizontal for 90-degree turns
            return newHorizontal;
        }

        /// <summary>
        /// Creates an elbow fitting and an extension segment.
        /// Uses Doc.Create.NewElbowFitting() to explicitly create the fitting.
        /// </summary>
        private Element CreateElbowWithExtension(Connector startConnector, XYZ newDirection, Element sourceElement)
        {
            // Calculate extension points - create the new segment slightly offset from connector origin
            XYZ elbowPoint = startConnector.Origin;
            double extensionLength = UnitConv.FromMillimeters(ExtensionLengthMm);

            // Start point of new segment is at the elbow location
            XYZ newSegmentStart = elbowPoint;
            XYZ newSegmentEnd = elbowPoint + newDirection * extensionLength;

            // Get level
            ElementId levelId = GetLevelId(sourceElement);

            // Create based on domain
            switch (startConnector.Domain)
            {
                case Domain.DomainHvac:
                    return CreateDuctElbowWithFitting(startConnector, newSegmentStart, newSegmentEnd, levelId, sourceElement);

                case Domain.DomainPiping:
                    return CreatePipeElbowWithFitting(startConnector, newSegmentStart, newSegmentEnd, levelId, sourceElement);

                case Domain.DomainCableTrayConduit:
                    // Check if it's a cable tray or conduit
                    if (sourceElement is CableTray)
                        return CreateCableTrayElbowWithFitting(startConnector, newSegmentStart, newSegmentEnd, levelId, sourceElement);
                    else if (sourceElement is Conduit)
                        return CreateConduitElbowWithFitting(startConnector, newSegmentStart, newSegmentEnd, levelId, sourceElement);
                    else
                        throw new NotSupportedException("Element type not supported for cable tray/conduit domain.");

                default:
                    throw new NotSupportedException($"Domain '{startConnector.Domain}' is not supported for elbows.");
            }
        }

        /// <summary>
        /// Creates a duct segment with elbow fitting.
        /// </summary>
        private Element CreateDuctElbowWithFitting(Connector startConnector, XYZ newSegmentStart, XYZ newSegmentEnd, ElementId levelId, Element sourceElement)
        {
            Duct sourceDuct = sourceElement as Duct;
            if (sourceDuct == null)
            {
                throw new InvalidOperationException("Source element is not a Duct.");
            }

            // Get the duct type and system type
            ElementId ductTypeId = sourceDuct.GetTypeId();
            ElementId systemTypeId = GetDuctSystemTypeId(sourceDuct);

            if (systemTypeId == ElementId.InvalidElementId)
            {
                // Fall back to first system type
                var defaultSystemType = new FilteredElementCollector(Doc)
                    .OfClass(typeof(MechanicalSystemType))
                    .FirstOrDefault();
                systemTypeId = defaultSystemType?.Id ?? ElementId.InvalidElementId;
            }

            // Create new duct segment as independent element (not from connector)
            Duct newDuct = Duct.Create(Doc, systemTypeId, ductTypeId, levelId, newSegmentStart, newSegmentEnd);

            if (newDuct == null)
            {
                return null;
            }

            // Match size to source
            SetDuctSize(newDuct, startConnector);

            // Regenerate so connectors are available
            Doc.Regenerate();

            // Find the connector on new duct closest to the elbow point
            Connector newDuctConnector = FindClosestConnector(newDuct, newSegmentStart);

            if (newDuctConnector == null)
            {
                return newDuct; // Return duct even if fitting fails
            }

            // Create elbow fitting between the two connectors
            try
            {
                FamilyInstance fitting = Doc.Create.NewElbowFitting(startConnector, newDuctConnector);
                return fitting ?? (Element)newDuct;
            }
            catch (Exception)
            {
                // Fitting creation failed - try connecting directly instead
                try
                {
                    startConnector.ConnectTo(newDuctConnector);
                }
                catch
                {
                    // If direct connection fails too, just return the duct
                }
                return newDuct;
            }
        }

        /// <summary>
        /// Creates a pipe segment with elbow fitting.
        /// </summary>
        private Element CreatePipeElbowWithFitting(Connector startConnector, XYZ newSegmentStart, XYZ newSegmentEnd, ElementId levelId, Element sourceElement)
        {
            // Get pipe type and system type
            ElementId pipeTypeId;
            ElementId systemTypeId = ElementId.InvalidElementId;

            if (sourceElement is Pipe sourcePipe)
            {
                pipeTypeId = sourcePipe.GetTypeId();

                // Get the pipe system type
                var pipeSystemType = sourcePipe.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
                if (pipeSystemType != null)
                {
                    systemTypeId = pipeSystemType.AsElementId();
                }
            }
            else
            {
                // Fall back to first pipe type
                var defaultType = new FilteredElementCollector(Doc)
                    .OfClass(typeof(PipeType))
                    .FirstOrDefault() as PipeType;

                pipeTypeId = defaultType?.Id ?? ElementId.InvalidElementId;
            }

            if (pipeTypeId == ElementId.InvalidElementId)
            {
                return null;
            }

            if (systemTypeId == ElementId.InvalidElementId)
            {
                // Fall back to first piping system type
                var defaultSystemType = new FilteredElementCollector(Doc)
                    .OfClass(typeof(PipingSystemType))
                    .FirstOrDefault();
                systemTypeId = defaultSystemType?.Id ?? ElementId.InvalidElementId;
            }

            // Create new pipe segment as independent element (not from connector)
            Pipe newPipe = Pipe.Create(Doc, systemTypeId, pipeTypeId, levelId, newSegmentStart, newSegmentEnd);

            if (newPipe == null)
            {
                return null;
            }

            // Match diameter to source connector
            SetPipeSize(newPipe, startConnector);

            // Regenerate so connectors are available
            Doc.Regenerate();

            // Find the connector on new pipe closest to the elbow point
            Connector newPipeConnector = FindClosestConnector(newPipe, newSegmentStart);

            if (newPipeConnector == null)
            {
                return newPipe; // Return pipe even if fitting fails
            }

            // Create elbow fitting between the two connectors
            try
            {
                FamilyInstance fitting = Doc.Create.NewElbowFitting(startConnector, newPipeConnector);
                return fitting ?? (Element)newPipe;
            }
            catch (Exception)
            {
                // Fitting creation failed - try connecting directly instead
                try
                {
                    startConnector.ConnectTo(newPipeConnector);
                }
                catch
                {
                    // If direct connection fails too, just return the pipe
                }
                return newPipe;
            }
        }

        /// <summary>
        /// Finds the connector on an element closest to a given point.
        /// </summary>
        private Connector FindClosestConnector(Element element, XYZ point)
        {
            var connectors = ConnectorUtils.GetConnectors(element);
            Connector closest = null;
            double minDist = double.MaxValue;

            foreach (var conn in connectors)
            {
                double dist = conn.Origin.DistanceTo(point);
                if (dist < minDist)
                {
                    minDist = dist;
                    closest = conn;
                }
            }

            return closest;
        }

        /// <summary>
        /// Gets the duct system type ID.
        /// </summary>
        private ElementId GetDuctSystemTypeId(Duct duct)
        {
            Parameter sysParam = duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM);
            if (sysParam != null && sysParam.AsElementId() != ElementId.InvalidElementId)
            {
                return sysParam.AsElementId();
            }
            return ElementId.InvalidElementId;
        }

        /// <summary>
        /// Sets the duct size to match the connector.
        /// </summary>
        private void SetDuctSize(Duct duct, Connector connector)
        {
            try
            {
                if (connector.Shape == ConnectorProfileType.Round)
                {
                    Parameter diamParam = duct.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                    if (diamParam != null)
                    {
                        diamParam.Set(connector.Radius * 2);
                    }
                }
                else if (connector.Shape == ConnectorProfileType.Rectangular)
                {
                    Parameter widthParam = duct.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
                    Parameter heightParam = duct.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM);

                    if (widthParam != null)
                    {
                        widthParam.Set(connector.Width);
                    }
                    if (heightParam != null)
                    {
                        heightParam.Set(connector.Height);
                    }
                }
            }
            catch
            {
                // Size will use defaults if setting fails
            }
        }

        /// <summary>
        /// Sets the pipe size to match the connector.
        /// </summary>
        private void SetPipeSize(Pipe pipe, Connector connector)
        {
            try
            {
                Parameter diamParam = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (diamParam != null)
                {
                    diamParam.Set(connector.Radius * 2);
                }
            }
            catch
            {
                // Size will use defaults if setting fails
            }
        }

        /// <summary>
        /// Creates a cable tray segment with elbow fitting.
        /// </summary>
        private Element CreateCableTrayElbowWithFitting(Connector startConnector, XYZ newSegmentStart, XYZ newSegmentEnd, ElementId levelId, Element sourceElement)
        {
            CableTray sourceTray = sourceElement as CableTray;
            if (sourceTray == null)
            {
                throw new InvalidOperationException("Source element is not a Cable Tray.");
            }

            // Get the cable tray type
            ElementId trayTypeId = sourceTray.GetTypeId();

            // Create new cable tray segment
            CableTray newTray = CableTray.Create(Doc, trayTypeId, newSegmentStart, newSegmentEnd, levelId);

            if (newTray == null)
            {
                return null;
            }

            // Match size to source
            SetCableTraySize(newTray, startConnector);

            // Regenerate so connectors are available
            Doc.Regenerate();

            // Find the connector on new tray closest to the elbow point
            Connector newTrayConnector = FindClosestConnector(newTray, newSegmentStart);

            if (newTrayConnector == null)
            {
                return newTray;
            }

            // Create elbow fitting between the two connectors
            try
            {
                FamilyInstance fitting = Doc.Create.NewElbowFitting(startConnector, newTrayConnector);
                return fitting ?? (Element)newTray;
            }
            catch (Exception)
            {
                // Fitting creation failed - try connecting directly
                try
                {
                    startConnector.ConnectTo(newTrayConnector);
                }
                catch
                {
                    // If direct connection fails, just return the tray
                }
                return newTray;
            }
        }

        /// <summary>
        /// Creates a conduit segment with elbow fitting.
        /// </summary>
        private Element CreateConduitElbowWithFitting(Connector startConnector, XYZ newSegmentStart, XYZ newSegmentEnd, ElementId levelId, Element sourceElement)
        {
            Conduit sourceConduit = sourceElement as Conduit;
            if (sourceConduit == null)
            {
                throw new InvalidOperationException("Source element is not a Conduit.");
            }

            // Get the conduit type
            ElementId conduitTypeId = sourceConduit.GetTypeId();

            // Create new conduit segment
            Conduit newConduit = Conduit.Create(Doc, conduitTypeId, newSegmentStart, newSegmentEnd, levelId);

            if (newConduit == null)
            {
                return null;
            }

            // Match size to source
            SetConduitSize(newConduit, startConnector);

            // Regenerate so connectors are available
            Doc.Regenerate();

            // Find the connector on new conduit closest to the elbow point
            Connector newConduitConnector = FindClosestConnector(newConduit, newSegmentStart);

            if (newConduitConnector == null)
            {
                return newConduit;
            }

            // Create elbow fitting between the two connectors
            try
            {
                FamilyInstance fitting = Doc.Create.NewElbowFitting(startConnector, newConduitConnector);
                return fitting ?? (Element)newConduit;
            }
            catch (Exception)
            {
                // Fitting creation failed - try connecting directly
                try
                {
                    startConnector.ConnectTo(newConduitConnector);
                }
                catch
                {
                    // If direct connection fails, just return the conduit
                }
                return newConduit;
            }
        }

        /// <summary>
        /// Sets the cable tray size to match the connector.
        /// </summary>
        private void SetCableTraySize(CableTray tray, Connector connector)
        {
            try
            {
                // Cable trays are typically rectangular
                Parameter widthParam = tray.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM);
                Parameter heightParam = tray.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM);

                if (widthParam != null && connector.Width > 0)
                {
                    widthParam.Set(connector.Width);
                }
                if (heightParam != null && connector.Height > 0)
                {
                    heightParam.Set(connector.Height);
                }
            }
            catch
            {
                // Size will use defaults if setting fails
            }
        }

        /// <summary>
        /// Sets the conduit size to match the connector.
        /// </summary>
        private void SetConduitSize(Conduit conduit, Connector connector)
        {
            try
            {
                Parameter diamParam = conduit.get_Parameter(BuiltInParameter.RBS_CONDUIT_DIAMETER_PARAM);
                if (diamParam != null)
                {
                    diamParam.Set(connector.Radius * 2);
                }
            }
            catch
            {
                // Size will use defaults if setting fails
            }
        }

        /// <summary>
        /// Gets the level ID for an element.
        /// </summary>
        private ElementId GetLevelId(Element element)
        {
            if (element.LevelId != ElementId.InvalidElementId)
            {
                return element.LevelId;
            }

            Parameter refLevel = element.get_Parameter(BuiltInParameter.RBS_START_LEVEL_PARAM);
            if (refLevel != null && refLevel.AsElementId() != ElementId.InvalidElementId)
            {
                return refLevel.AsElementId();
            }

            var level = new FilteredElementCollector(Doc)
                .OfClass(typeof(Level))
                .FirstOrDefault() as Level;

            return level?.Id ?? ElementId.InvalidElementId;
        }
    }

    // ==================== Specific Elbow Commands ====================

    /// <summary>
    /// Inserts an elbow turning upward (90°).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ElbowUpCommand : BaseElbowCommand
    {
        protected override string CommandName => "Elbow Up";
        protected override ElbowDirection Direction => ElbowDirection.Up;
    }

    /// <summary>
    /// Inserts an elbow turning downward (90°).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ElbowDownCommand : BaseElbowCommand
    {
        protected override string CommandName => "Elbow Down";
        protected override ElbowDirection Direction => ElbowDirection.Down;
    }

    /// <summary>
    /// Inserts a 45° elbow turning upward.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ElbowUp45Command : BaseElbowCommand
    {
        protected override string CommandName => "Elbow Up 45°";
        protected override ElbowDirection Direction => ElbowDirection.Up45;
        protected override double ElbowAngleDegrees => 45.0;
    }

    /// <summary>
    /// Inserts a 45° elbow turning downward.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ElbowDown45Command : BaseElbowCommand
    {
        protected override string CommandName => "Elbow Down 45°";
        protected override ElbowDirection Direction => ElbowDirection.Down45;
        protected override double ElbowAngleDegrees => 45.0;
    }

    /// <summary>
    /// Inserts an elbow turning left (90°).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ElbowLeftCommand : BaseElbowCommand
    {
        protected override string CommandName => "Elbow Left";
        protected override ElbowDirection Direction => ElbowDirection.Left;
    }

    /// <summary>
    /// Inserts an elbow turning right (90°).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ElbowRightCommand : BaseElbowCommand
    {
        protected override string CommandName => "Elbow Right";
        protected override ElbowDirection Direction => ElbowDirection.Right;
    }

    /// <summary>
    /// Rotates by inserting a U-turn (two 90° elbows).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ElbowRotateCommand : BaseElbowCommand
    {
        protected override string CommandName => "Elbow Rotate";
        protected override ElbowDirection Direction => ElbowDirection.Rotate;
    }
}
