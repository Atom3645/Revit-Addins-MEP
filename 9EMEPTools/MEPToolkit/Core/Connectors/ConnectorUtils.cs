using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Electrical;

namespace NineE.ModellingToolkit.Core.Connectors
{
    /// <summary>
    /// Utility methods for working with MEP connectors.
    /// </summary>
    public static class ConnectorUtils
    {
        /// <summary>
        /// Gets all connectors from an element.
        /// </summary>
        public static IEnumerable<Connector> GetConnectors(Element element)
        {
            if (element == null) yield break;

            ConnectorManager cm = GetConnectorManager(element);
            if (cm == null) yield break;

            foreach (Connector connector in cm.Connectors)
            {
                yield return connector;
            }
        }

        /// <summary>
        /// Gets all unused (not connected) connectors from an element.
        /// </summary>
        public static IEnumerable<Connector> GetUnusedConnectors(Element element)
        {
            return GetConnectors(element).Where(c => !c.IsConnected);
        }

        /// <summary>
        /// Gets all used (connected) connectors from an element.
        /// </summary>
        public static IEnumerable<Connector> GetUsedConnectors(Element element)
        {
            return GetConnectors(element).Where(c => c.IsConnected);
        }

        /// <summary>
        /// Gets the connector manager for an element.
        /// </summary>
        public static ConnectorManager GetConnectorManager(Element element)
        {
            if (element is FamilyInstance fi)
            {
                return fi.MEPModel?.ConnectorManager;
            }
            else if (element is MEPCurve mepCurve)
            {
                return mepCurve.ConnectorManager;
            }

            return null;
        }

        /// <summary>
        /// Gets the connector at a specific end of an MEP curve (duct, pipe, etc.).
        /// </summary>
        public static Connector GetConnectorAtEnd(MEPCurve curve, int endIndex)
        {
            var connectors = GetConnectors(curve).ToList();

            if (connectors.Count < 2 || endIndex < 0 || endIndex > 1)
                return null;

            // MEP curves typically have 2 connectors at their ends
            // Sort by position along the curve
            var line = (curve.Location as LocationCurve)?.Curve as Line;
            if (line == null) return connectors.FirstOrDefault();

            var sorted = connectors.OrderBy(c => line.Project(c.Origin).Parameter).ToList();
            return sorted[endIndex];
        }

        /// <summary>
        /// Gets the connector closest to a given point.
        /// </summary>
        public static Connector GetNearestConnector(Element element, XYZ point)
        {
            Connector nearest = null;
            double minDist = double.MaxValue;

            foreach (var connector in GetConnectors(element))
            {
                double dist = connector.Origin.DistanceTo(point);
                if (dist < minDist)
                {
                    minDist = dist;
                    nearest = connector;
                }
            }

            return nearest;
        }

        /// <summary>
        /// Gets the connector that is connected to another specific connector.
        /// </summary>
        public static Connector GetConnectedConnector(Connector connector)
        {
            if (connector == null || !connector.IsConnected)
                return null;

            foreach (Connector other in connector.AllRefs)
            {
                if (other.Owner.Id != connector.Owner.Id &&
                    other.ConnectorType == ConnectorType.End)
                {
                    return other;
                }
            }

            return null;
        }

        /// <summary>
        /// Gets all elements connected to this element through its connectors.
        /// </summary>
        public static IEnumerable<Element> GetConnectedElements(Element element)
        {
            var visited = new HashSet<ElementId>();

            foreach (var connector in GetUsedConnectors(element))
            {
                foreach (Connector other in connector.AllRefs)
                {
                    if (other.Owner.Id != element.Id && !visited.Contains(other.Owner.Id))
                    {
                        visited.Add(other.Owner.Id);
                        yield return other.Owner;
                    }
                }
            }
        }

        /// <summary>
        /// Gets all elements in the same system/run as this element (recursively).
        /// </summary>
        public static IEnumerable<Element> GetSystemElements(Element startElement)
        {
            var visited = new HashSet<ElementId>();
            var queue = new Queue<Element>();

            queue.Enqueue(startElement);
            visited.Add(startElement.Id);

            while (queue.Count > 0)
            {
                Element current = queue.Dequeue();
                yield return current;

                foreach (Element connected in GetConnectedElements(current))
                {
                    if (!visited.Contains(connected.Id))
                    {
                        visited.Add(connected.Id);
                        queue.Enqueue(connected);
                    }
                }
            }
        }

        /// <summary>
        /// Disconnects all connectors of an element.
        /// </summary>
        public static void DisconnectAll(Element element)
        {
            foreach (var connector in GetUsedConnectors(element).ToList())
            {
                foreach (Connector other in connector.AllRefs)
                {
                    if (other.Owner.Id != element.Id)
                    {
                        try
                        {
                            connector.DisconnectFrom(other);
                        }
                        catch
                        {
                            // Some connectors may not support disconnection
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Gets the system type of a connector (Duct, Pipe, etc.).
        /// </summary>
        public static Domain GetConnectorDomain(Connector connector)
        {
            if (connector == null) return Domain.DomainUndefined;
            return connector.Domain;
        }

        /// <summary>
        /// Checks if a connector is compatible with another connector (same domain/shape).
        /// </summary>
        public static bool AreConnectorsCompatible(Connector c1, Connector c2)
        {
            if (c1 == null || c2 == null) return false;

            // Must be same domain (duct, pipe, etc.)
            if (c1.Domain != c2.Domain) return false;

            // For ducts, check shape compatibility
            if (c1.Domain == Domain.DomainHvac)
            {
                if (c1.Shape != c2.Shape) return false;
            }

            return true;
        }

        /// <summary>
        /// Gets the direction vector of a connector (the direction it "points").
        /// </summary>
        public static XYZ GetConnectorDirection(Connector connector)
        {
            if (connector == null) return XYZ.Zero;

            // The connector's CoordinateSystem Z axis is the outward-facing direction
            return connector.CoordinateSystem.BasisZ;
        }

        /// <summary>
        /// Calculates the rotation needed to align one direction to another.
        /// </summary>
        public static double GetRotationAngle(XYZ fromDirection, XYZ toDirection, XYZ axis)
        {
            // Project directions onto plane perpendicular to axis
            XYZ from2D = fromDirection - axis.DotProduct(fromDirection) * axis;
            XYZ to2D = toDirection - axis.DotProduct(toDirection) * axis;

            if (from2D.IsZeroLength() || to2D.IsZeroLength())
                return 0;

            from2D = from2D.Normalize();
            to2D = to2D.Normalize();

            double dot = from2D.DotProduct(to2D);
            dot = Math.Max(-1, Math.Min(1, dot)); // Clamp to valid range

            double angle = Math.Acos(dot);

            // Determine sign of angle using cross product
            XYZ cross = from2D.CrossProduct(to2D);
            if (cross.DotProduct(axis) < 0)
                angle = -angle;

            return angle;
        }
    }
}
