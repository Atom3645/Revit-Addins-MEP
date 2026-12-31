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
    /// Bloom Command: Extends duct or pipe from all available connectors of a selected element.
    /// This is the flagship command for starting 3D MEP routing from equipment.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class BloomCommand : BaseCommand
    {
        protected override string CommandName => "Bloom";

        /// <summary>
        /// Default extension length in mm (will be converted to feet internally).
        /// </summary>
        private const double DefaultExtensionLengthMm = 300.0;

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Get current selection or prompt user to select
            var selectedElements = SelectionUtils.GetSelectedElements(UIDoc);
            Element targetElement = null;

            if (selectedElements.Count == 1)
            {
                targetElement = selectedElements[0];
            }
            else
            {
                // Prompt user to select an element with connectors
                targetElement = SelectionUtils.PickElement(
                    UIDoc,
                    "Select an element with connectors (VAV, equipment, fitting, etc.)",
                    new HasConnectorsFilter());
            }

            if (targetElement == null)
            {
                return Result.Cancelled;
            }

            // Get all unused connectors
            var unusedConnectors = ConnectorUtils.GetUnusedConnectors(targetElement).ToList();

            if (unusedConnectors.Count == 0)
            {
                ShowInfo("The selected element has no available connectors to extend from.\n\n" +
                         "All connectors are either already connected or the element has no MEP connectors.");
                return Result.Cancelled;
            }

            // Extension length in internal units (feet)
            double extensionLength = UnitConv.FromMillimeters(DefaultExtensionLengthMm);

            // Create extensions
            int createdCount = 0;
            List<string> errors = new List<string>();

            using (Transaction trans = new Transaction(Doc, "Bloom - Extend from Connectors"))
            {
                trans.Start();

                foreach (var connector in unusedConnectors)
                {
                    try
                    {
                        Element created = CreateExtension(connector, extensionLength);
                        if (created != null)
                        {
                            createdCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"Connector at {FormatPoint(connector.Origin)}: {ex.Message}");
                    }
                }

                if (createdCount > 0)
                {
                    trans.Commit();
                }
                else
                {
                    trans.RollBack();
                }
            }

            // Report results - no popup for success, only errors
            if (createdCount > 0)
            {
                return Result.Succeeded;
            }
            else
            {
                ShowError("Could not create any extensions.\n\n" +
                          string.Join("\n", errors.Take(5)));
                return Result.Failed;
            }
        }

        /// <summary>
        /// Creates an extension (duct or pipe) from a connector.
        /// </summary>
        private Element CreateExtension(Connector connector, double length)
        {
            if (connector == null) return null;

            // Get the direction to extend (opposite of connector direction)
            XYZ direction = ConnectorUtils.GetConnectorDirection(connector);
            XYZ startPoint = connector.Origin;
            XYZ endPoint = startPoint + direction * length;

            // Create the appropriate element type based on connector domain
            switch (connector.Domain)
            {
                case Domain.DomainHvac:
                    return CreateDuct(connector, startPoint, endPoint);

                case Domain.DomainPiping:
                    return CreatePipe(connector, startPoint, endPoint);

                case Domain.DomainCableTrayConduit:
                    // Handle cable tray and conduit
                    if (connector.Owner is CableTray)
                        return CreateCableTray(connector, startPoint, endPoint);
                    else if (connector.Owner is Conduit)
                        return CreateConduit(connector, startPoint, endPoint);
                    else
                        throw new NotSupportedException("Connector owner type not supported for cable tray/conduit.");

                case Domain.DomainElectrical:
                    throw new NotSupportedException("Electrical connectors (non-cable tray) are not yet supported.");

                default:
                    throw new NotSupportedException($"Connector domain '{connector.Domain}' is not supported.");
            }
        }

        /// <summary>
        /// Creates a duct segment from a connector.
        /// </summary>
        private Element CreateDuct(Connector connector, XYZ startPoint, XYZ endPoint)
        {
            // Get the duct type from the connected element's system
            Element owner = connector.Owner;
            ElementId ductTypeId = GetDuctTypeId(connector);
            ElementId levelId = GetLevelId(owner);

            if (ductTypeId == ElementId.InvalidElementId)
            {
                // Use default duct type
                var defaultType = new FilteredElementCollector(Doc)
                    .OfClass(typeof(DuctType))
                    .FirstOrDefault() as DuctType;

                if (defaultType == null)
                    throw new InvalidOperationException("No duct type found in the project.");

                ductTypeId = defaultType.Id;
            }

            // Create the duct
            Duct duct = Duct.Create(Doc, ductTypeId, levelId, connector, endPoint);

            if (duct != null)
            {
                // Set size to match connector
                SetDuctSize(duct, connector);
            }

            return duct;
        }

        /// <summary>
        /// Creates a pipe segment from a connector.
        /// </summary>
        private Element CreatePipe(Connector connector, XYZ startPoint, XYZ endPoint)
        {
            // Get the pipe type from the connected element's system
            Element owner = connector.Owner;
            ElementId pipeTypeId = GetPipeTypeId(connector);
            ElementId levelId = GetLevelId(owner);

            if (pipeTypeId == ElementId.InvalidElementId)
            {
                // Use default pipe type
                var defaultType = new FilteredElementCollector(Doc)
                    .OfClass(typeof(PipeType))
                    .FirstOrDefault() as PipeType;

                if (defaultType == null)
                    throw new InvalidOperationException("No pipe type found in the project.");

                pipeTypeId = defaultType.Id;
            }

            // Create the pipe using the connector-based overload
            Pipe pipe = Pipe.Create(Doc, pipeTypeId, levelId, connector, endPoint);

            return pipe;
        }

        /// <summary>
        /// Gets the duct type ID - tries to match owner's type or find one from system.
        /// Note: MechanicalSystem.GetTypeId() returns MechanicalSystemType, not DuctType!
        /// We need the actual DuctType ID for Duct.Create().
        /// </summary>
        private ElementId GetDuctTypeId(Connector connector)
        {
            try
            {
                // If owner is a duct, use its type
                if (connector.Owner is Duct ownerDuct)
                {
                    return ownerDuct.GetTypeId();
                }

                // If owner is a duct fitting or equipment, try to find a duct in the system
                var mepSystem = connector.MEPSystem;
                if (mepSystem is MechanicalSystem mechSystem)
                {
                    var ductNetwork = mechSystem.DuctNetwork;
                    if (ductNetwork != null)
                    {
                        foreach (Element elem in ductNetwork)
                        {
                            if (elem is Duct duct)
                            {
                                return duct.GetTypeId();
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore - will use default
            }

            return ElementId.InvalidElementId;
        }

        /// <summary>
        /// Gets the pipe type ID - tries to match owner's type or find one from system.
        /// Note: PipingSystem.GetTypeId() returns PipingSystemType, not PipeType!
        /// We need the actual PipeType ID for Pipe.Create().
        /// </summary>
        private ElementId GetPipeTypeId(Connector connector)
        {
            try
            {
                // If owner is a pipe, use its type
                if (connector.Owner is Pipe ownerPipe)
                {
                    return ownerPipe.GetTypeId();
                }

                // If owner is a pipe fitting or equipment, try to find a pipe in the system
                var mepSystem = connector.MEPSystem;
                if (mepSystem is PipingSystem pipingSystem)
                {
                    var pipingNetwork = pipingSystem.PipingNetwork;
                    if (pipingNetwork != null)
                    {
                        foreach (Element elem in pipingNetwork)
                        {
                            if (elem is Pipe pipe)
                            {
                                return pipe.GetTypeId();
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore - will use default
            }

            return ElementId.InvalidElementId;
        }

        /// <summary>
        /// Gets the level ID for an element.
        /// </summary>
        private ElementId GetLevelId(Element element)
        {
            // Try to get level from element
            if (element.LevelId != ElementId.InvalidElementId)
            {
                return element.LevelId;
            }

            // Try Reference Level parameter
            Parameter refLevel = element.get_Parameter(BuiltInParameter.RBS_START_LEVEL_PARAM);
            if (refLevel != null && refLevel.AsElementId() != ElementId.InvalidElementId)
            {
                return refLevel.AsElementId();
            }

            // Fall back to first level in project
            var level = new FilteredElementCollector(Doc)
                .OfClass(typeof(Level))
                .FirstOrDefault() as Level;

            return level?.Id ?? ElementId.InvalidElementId;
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
                    // Set diameter
                    Parameter diamParam = duct.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                    if (diamParam != null)
                    {
                        diamParam.Set(connector.Radius * 2);
                    }
                }
                else if (connector.Shape == ConnectorProfileType.Rectangular)
                {
                    // Set width and height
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
        /// Formats a point for display (in mm).
        /// </summary>
        private string FormatPoint(XYZ point)
        {
            var mm = UnitConv.ToMillimeters(point);
            return $"({mm.X:F0}, {mm.Y:F0}, {mm.Z:F0})";
        }

        /// <summary>
        /// Creates a cable tray segment from a connector.
        /// </summary>
        private Element CreateCableTray(Connector connector, XYZ startPoint, XYZ endPoint)
        {
            Element owner = connector.Owner;
            ElementId levelId = GetLevelId(owner);

            // Get type from owner if it's a cable tray
            ElementId trayTypeId = ElementId.InvalidElementId;
            if (owner is CableTray ownerTray)
            {
                trayTypeId = ownerTray.GetTypeId();
            }

            if (trayTypeId == ElementId.InvalidElementId)
            {
                // Use default cable tray type
                var defaultType = new FilteredElementCollector(Doc)
                    .OfClass(typeof(CableTrayType))
                    .FirstOrDefault() as CableTrayType;

                if (defaultType == null)
                    throw new InvalidOperationException("No cable tray type found in the project.");

                trayTypeId = defaultType.Id;
            }

            // Create the cable tray using connector-based method
            CableTray tray = CableTray.Create(Doc, trayTypeId, connector.Origin, endPoint, levelId);

            if (tray != null)
            {
                // Set size to match connector
                SetCableTraySize(tray, connector);

                // Connect to the original connector
                try
                {
                    var trayConnectors = ConnectorUtils.GetConnectors(tray);
                    var nearestConn = trayConnectors.OrderBy(c => c.Origin.DistanceTo(connector.Origin)).FirstOrDefault();
                    if (nearestConn != null && !nearestConn.IsConnected)
                    {
                        nearestConn.ConnectTo(connector);
                    }
                }
                catch
                {
                    // Connection may fail - tray is still created
                }
            }

            return tray;
        }

        /// <summary>
        /// Creates a conduit segment from a connector.
        /// </summary>
        private Element CreateConduit(Connector connector, XYZ startPoint, XYZ endPoint)
        {
            Element owner = connector.Owner;
            ElementId levelId = GetLevelId(owner);

            // Get type from owner if it's a conduit
            ElementId conduitTypeId = ElementId.InvalidElementId;
            if (owner is Conduit ownerConduit)
            {
                conduitTypeId = ownerConduit.GetTypeId();
            }

            if (conduitTypeId == ElementId.InvalidElementId)
            {
                // Use default conduit type
                var defaultType = new FilteredElementCollector(Doc)
                    .OfClass(typeof(ConduitType))
                    .FirstOrDefault() as ConduitType;

                if (defaultType == null)
                    throw new InvalidOperationException("No conduit type found in the project.");

                conduitTypeId = defaultType.Id;
            }

            // Create the conduit
            Conduit conduit = Conduit.Create(Doc, conduitTypeId, connector.Origin, endPoint, levelId);

            if (conduit != null)
            {
                // Set size to match connector
                SetConduitSize(conduit, connector);

                // Connect to the original connector
                try
                {
                    var conduitConnectors = ConnectorUtils.GetConnectors(conduit);
                    var nearestConn = conduitConnectors.OrderBy(c => c.Origin.DistanceTo(connector.Origin)).FirstOrDefault();
                    if (nearestConn != null && !nearestConn.IsConnected)
                    {
                        nearestConn.ConnectTo(connector);
                    }
                }
                catch
                {
                    // Connection may fail - conduit is still created
                }
            }

            return conduit;
        }

        /// <summary>
        /// Sets the cable tray size to match the connector.
        /// </summary>
        private void SetCableTraySize(CableTray tray, Connector connector)
        {
            try
            {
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
    }
}
