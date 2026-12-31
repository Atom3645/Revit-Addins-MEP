using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BatchExporter.AccTracker.Models;

namespace BatchExporter.AccTracker.Services
{
    /// <summary>
    /// Collects element data from Revit model for tracker export
    /// </summary>
    public class RevitDataCollector
    {
        private readonly Document _doc;
        private readonly TrackerConfig _config;

        // Unit conversion: Revit internal units are decimal feet
        private const double FeetToMm = 304.8;
        private const double SqFeetToSqM = 0.092903;

        public RevitDataCollector(Document doc, TrackerConfig config)
        {
            _doc = doc;
            _config = config;
        }

        /// <summary>
        /// Collect all tracked elements from the model
        /// </summary>
        public List<TrackerRow> CollectElements()
        {
            var rows = new List<TrackerRow>();

            foreach (var categoryName in _config.TrackedCategories)
            {
                var category = GetBuiltInCategory(categoryName);
                if (category == BuiltInCategory.INVALID) continue;

                var collector = new FilteredElementCollector(_doc)
                    .OfCategory(category)
                    .WhereElementIsNotElementType();

                foreach (Element elem in collector)
                {
                    var row = CreateTrackerRow(elem, categoryName);
                    if (row != null)
                    {
                        rows.Add(row);
                    }
                }
            }

            return rows;
        }

        /// <summary>
        /// Collect elements from a specific category
        /// </summary>
        public List<TrackerRow> CollectCategory(string categoryName)
        {
            var rows = new List<TrackerRow>();
            var category = GetBuiltInCategory(categoryName);
            if (category == BuiltInCategory.INVALID) return rows;

            var collector = new FilteredElementCollector(_doc)
                .OfCategory(category)
                .WhereElementIsNotElementType();

            foreach (Element elem in collector)
            {
                var row = CreateTrackerRow(elem, categoryName);
                if (row != null)
                {
                    rows.Add(row);
                }
            }

            return rows;
        }

        /// <summary>
        /// Create a TrackerRow from a Revit element
        /// </summary>
        private TrackerRow CreateTrackerRow(Element elem, string categoryName)
        {
            if (elem == null) return null;

            var row = new TrackerRow
            {
                ElementId = (int)elem.Id.Value,
                UniqueId = elem.UniqueId,
                Category = categoryName,
                LastUpdatedFromRevit = DateTime.Now
            };

            // Collect all tracked parameters
            foreach (var trackedParam in _config.TrackedParameters)
            {
                var value = GetParameterValue(elem, trackedParam.Name);
                row.Values[trackedParam.Name] = value;
            }

            return row;
        }

        /// <summary>
        /// Get parameter value from element, handling various parameter types
        /// </summary>
        private string GetParameterValue(Element elem, string paramName)
        {
            // Handle special built-in properties
            switch (paramName.ToLower())
            {
                case "type name":
                case "typename":
                    return GetTypeName(elem);

                case "level":
                    return GetLevelName(elem);

                case "category":
                    return elem.Category?.Name ?? "";

                case "family":
                case "family name":
                    return GetFamilyName(elem);
            }

            // Try instance parameter first
            var param = elem.LookupParameter(paramName);

            // If not found, try type parameter
            if (param == null)
            {
                var typeId = elem.GetTypeId();
                if (typeId != ElementId.InvalidElementId)
                {
                    var typeElem = _doc.GetElement(typeId);
                    param = typeElem?.LookupParameter(paramName);
                }
            }

            if (param == null) return "";

            return FormatParameterValue(param);
        }

        /// <summary>
        /// Format parameter value based on storage type, with unit conversion
        /// </summary>
        private string FormatParameterValue(Parameter param)
        {
            if (!param.HasValue) return "";

            switch (param.StorageType)
            {
                case StorageType.String:
                    return param.AsString() ?? "";

                case StorageType.Integer:
                    // Check if it's a yes/no parameter
                    if (param.Definition.GetDataType() == SpecTypeId.Boolean.YesNo)
                    {
                        return param.AsInteger() == 1 ? "Yes" : "No";
                    }
                    return param.AsInteger().ToString();

                case StorageType.Double:
                    return FormatDoubleValue(param);

                case StorageType.ElementId:
                    var elemId = param.AsElementId();
                    if (elemId == ElementId.InvalidElementId) return "";
                    var refElem = _doc.GetElement(elemId);
                    return refElem?.Name ?? elemId.Value.ToString();

                default:
                    return param.AsValueString() ?? "";
            }
        }

        /// <summary>
        /// Format double values with appropriate unit conversion
        /// </summary>
        private string FormatDoubleValue(Parameter param)
        {
            var value = param.AsDouble();
            var specTypeId = param.Definition.GetDataType();

            // Length parameters: convert feet to mm
            if (specTypeId == SpecTypeId.Length)
            {
                return Math.Round(value * FeetToMm, 1).ToString("F1");
            }

            // Area parameters: convert sq ft to sq m
            if (specTypeId == SpecTypeId.Area)
            {
                return Math.Round(value * SqFeetToSqM, 2).ToString("F2");
            }

            // Volume: convert cubic feet to cubic meters
            if (specTypeId == SpecTypeId.Volume)
            {
                return Math.Round(value * 0.0283168, 3).ToString("F3");
            }

            // Angle: convert radians to degrees
            if (specTypeId == SpecTypeId.Angle)
            {
                return Math.Round(value * (180.0 / Math.PI), 2).ToString("F2");
            }

            // Default: use Revit's formatted string
            return param.AsValueString() ?? value.ToString("F2");
        }

        private string GetTypeName(Element elem)
        {
            var typeId = elem.GetTypeId();
            if (typeId == ElementId.InvalidElementId) return "";
            var typeElem = _doc.GetElement(typeId);
            return typeElem?.Name ?? "";
        }

        private string GetFamilyName(Element elem)
        {
            if (elem is FamilyInstance fi)
            {
                return fi.Symbol?.Family?.Name ?? "";
            }
            return "";
        }

        private string GetLevelName(Element elem)
        {
            // Try Level parameter first
            var levelParam = elem.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM)
                          ?? elem.get_Parameter(BuiltInParameter.ROOM_LEVEL_ID)
                          ?? elem.get_Parameter(BuiltInParameter.SCHEDULE_LEVEL_PARAM);

            if (levelParam != null && levelParam.StorageType == StorageType.ElementId)
            {
                var levelId = levelParam.AsElementId();
                if (levelId != ElementId.InvalidElementId)
                {
                    var level = _doc.GetElement(levelId) as Level;
                    return level?.Name ?? "";
                }
            }

            // For some elements like walls, check the base constraint
            var baseConstraint = elem.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT);
            if (baseConstraint != null && baseConstraint.StorageType == StorageType.ElementId)
            {
                var levelId = baseConstraint.AsElementId();
                if (levelId != ElementId.InvalidElementId)
                {
                    var level = _doc.GetElement(levelId) as Level;
                    return level?.Name ?? "";
                }
            }

            return "";
        }

        /// <summary>
        /// Map category name to BuiltInCategory
        /// </summary>
        private BuiltInCategory GetBuiltInCategory(string categoryName)
        {
            var categoryMap = new Dictionary<string, BuiltInCategory>(StringComparer.OrdinalIgnoreCase)
            {
                { "Doors", BuiltInCategory.OST_Doors },
                { "Windows", BuiltInCategory.OST_Windows },
                { "Walls", BuiltInCategory.OST_Walls },
                { "Rooms", BuiltInCategory.OST_Rooms },
                { "Floors", BuiltInCategory.OST_Floors },
                { "Ceilings", BuiltInCategory.OST_Ceilings },
                { "Roofs", BuiltInCategory.OST_Roofs },
                { "Stairs", BuiltInCategory.OST_Stairs },
                { "Railings", BuiltInCategory.OST_StairsRailing },
                { "Columns", BuiltInCategory.OST_Columns },
                { "Structural Columns", BuiltInCategory.OST_StructuralColumns },
                { "Structural Framing", BuiltInCategory.OST_StructuralFraming },
                { "Structural Foundations", BuiltInCategory.OST_StructuralFoundation },
                { "Furniture", BuiltInCategory.OST_Furniture },
                { "Casework", BuiltInCategory.OST_Casework },
                { "Plumbing Fixtures", BuiltInCategory.OST_PlumbingFixtures },
                { "Mechanical Equipment", BuiltInCategory.OST_MechanicalEquipment },
                { "Electrical Equipment", BuiltInCategory.OST_ElectricalEquipment },
                { "Electrical Fixtures", BuiltInCategory.OST_ElectricalFixtures },
                { "Lighting Fixtures", BuiltInCategory.OST_LightingFixtures },
                { "Fire Alarm Devices", BuiltInCategory.OST_FireAlarmDevices },
                { "Communication Devices", BuiltInCategory.OST_CommunicationDevices },
                { "Data Devices", BuiltInCategory.OST_DataDevices },
                { "Ducts", BuiltInCategory.OST_DuctCurves },
                { "Pipes", BuiltInCategory.OST_PipeCurves },
                { "Conduits", BuiltInCategory.OST_Conduit },
                { "Cable Trays", BuiltInCategory.OST_CableTray },
                { "Duct Fittings", BuiltInCategory.OST_DuctFitting },
                { "Pipe Fittings", BuiltInCategory.OST_PipeFitting },
                { "Air Terminals", BuiltInCategory.OST_DuctTerminal },
                { "Sprinklers", BuiltInCategory.OST_Sprinklers },
                { "Curtain Walls", BuiltInCategory.OST_Walls },
                { "Curtain Panels", BuiltInCategory.OST_CurtainWallPanels },
                { "Generic Models", BuiltInCategory.OST_GenericModel },
                { "Specialty Equipment", BuiltInCategory.OST_SpecialityEquipment },
                { "Parking", BuiltInCategory.OST_Parking },
                { "Planting", BuiltInCategory.OST_Planting },
                { "Site", BuiltInCategory.OST_Site },
                { "Topography", BuiltInCategory.OST_Topography },
                { "Areas", BuiltInCategory.OST_Areas },
                { "Spaces", BuiltInCategory.OST_MEPSpaces }
            };

            return categoryMap.TryGetValue(categoryName, out var cat) ? cat : BuiltInCategory.INVALID;
        }

        /// <summary>
        /// Update Revit element from Excel values
        /// </summary>
        public bool UpdateElement(int elementId, Dictionary<string, string> newValues, out string errorMessage)
        {
            errorMessage = "";
            var elem = _doc.GetElement(new ElementId((long)elementId));
            if (elem == null)
            {
                errorMessage = $"Element {elementId} not found in model";
                return false;
            }

            var updated = false;
            foreach (var kvp in newValues)
            {
                var trackedParam = _config.TrackedParameters
                    .FirstOrDefault(p => p.Name == kvp.Key);

                // Skip read-only parameters
                if (trackedParam == null || trackedParam.IsReadOnly) continue;

                var param = elem.LookupParameter(kvp.Key);
                if (param == null || param.IsReadOnly) continue;

                try
                {
                    if (SetParameterValue(param, kvp.Value))
                    {
                        updated = true;
                    }
                }
                catch (Exception ex)
                {
                    errorMessage = $"Error setting {kvp.Key}: {ex.Message}";
                }
            }

            return updated;
        }

        /// <summary>
        /// Set parameter value from string
        /// </summary>
        private bool SetParameterValue(Parameter param, string value)
        {
            if (param.IsReadOnly) return false;

            switch (param.StorageType)
            {
                case StorageType.String:
                    param.Set(value);
                    return true;

                case StorageType.Integer:
                    if (param.Definition.GetDataType() == SpecTypeId.Boolean.YesNo)
                    {
                        var boolVal = value.Equals("Yes", StringComparison.OrdinalIgnoreCase)
                                   || value.Equals("True", StringComparison.OrdinalIgnoreCase)
                                   || value == "1";
                        param.Set(boolVal ? 1 : 0);
                        return true;
                    }
                    if (int.TryParse(value, out var intVal))
                    {
                        param.Set(intVal);
                        return true;
                    }
                    break;

                case StorageType.Double:
                    if (double.TryParse(value, out var dblVal))
                    {
                        // Convert from display units back to internal units
                        var specTypeId = param.Definition.GetDataType();
                        if (specTypeId == SpecTypeId.Length)
                        {
                            dblVal = dblVal / FeetToMm;  // mm to feet
                        }
                        else if (specTypeId == SpecTypeId.Area)
                        {
                            dblVal = dblVal / SqFeetToSqM;  // sq m to sq ft
                        }
                        param.Set(dblVal);
                        return true;
                    }
                    break;
            }

            return false;
        }
    }
}
