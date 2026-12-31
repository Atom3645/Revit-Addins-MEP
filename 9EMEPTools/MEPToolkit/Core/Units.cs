using System;
using Autodesk.Revit.DB;

namespace NineE.ModellingToolkit.Core
{
    /// <summary>
    /// Unit conversion utilities for the 9E Modelling Toolkit.
    /// All public methods work with metric units (mm, m, m²) by default.
    /// Revit internally stores lengths in decimal feet.
    /// </summary>
    public static class UnitConversion
    {
        // Conversion factors
        private const double FeetToMm = 304.8;
        private const double FeetToM = 0.3048;
        private const double MmToFeet = 1.0 / 304.8;
        private const double MToFeet = 1.0 / 0.3048;
        private const double SqFeetToSqM = 0.09290304;
        private const double CuFeetToCuM = 0.028316846592;

        #region Length Conversions

        /// <summary>
        /// Converts Revit internal units (feet) to millimeters.
        /// </summary>
        public static double ToMillimeters(double feet)
        {
            return feet * FeetToMm;
        }

        /// <summary>
        /// Converts Revit internal units (feet) to meters.
        /// </summary>
        public static double ToMeters(double feet)
        {
            return feet * FeetToM;
        }

        /// <summary>
        /// Converts millimeters to Revit internal units (feet).
        /// </summary>
        public static double FromMillimeters(double mm)
        {
            return mm * MmToFeet;
        }

        /// <summary>
        /// Converts meters to Revit internal units (feet).
        /// </summary>
        public static double FromMeters(double m)
        {
            return m * MToFeet;
        }

        /// <summary>
        /// Converts Revit internal units to inches.
        /// </summary>
        public static double ToInches(double feet)
        {
            return feet * 12.0;
        }

        /// <summary>
        /// Converts inches to Revit internal units.
        /// </summary>
        public static double FromInches(double inches)
        {
            return inches / 12.0;
        }

        #endregion

        #region Area Conversions

        /// <summary>
        /// Converts Revit internal area (sq feet) to square meters.
        /// </summary>
        public static double ToSquareMeters(double sqFeet)
        {
            return sqFeet * SqFeetToSqM;
        }

        /// <summary>
        /// Converts square meters to Revit internal area (sq feet).
        /// </summary>
        public static double FromSquareMeters(double sqM)
        {
            return sqM / SqFeetToSqM;
        }

        #endregion

        #region Volume Conversions

        /// <summary>
        /// Converts Revit internal volume (cu feet) to cubic meters.
        /// </summary>
        public static double ToCubicMeters(double cuFeet)
        {
            return cuFeet * CuFeetToCuM;
        }

        /// <summary>
        /// Converts cubic meters to Revit internal volume (cu feet).
        /// </summary>
        public static double FromCubicMeters(double cuM)
        {
            return cuM / CuFeetToCuM;
        }

        #endregion

        #region Formatting

        /// <summary>
        /// Formats a length value from Revit internal units to a display string in mm.
        /// </summary>
        public static string FormatLengthMm(double feet, int decimals = 0)
        {
            double mm = ToMillimeters(feet);
            return $"{mm.ToString($"F{decimals}")} mm";
        }

        /// <summary>
        /// Formats a length value from Revit internal units to a display string in m.
        /// </summary>
        public static string FormatLengthM(double feet, int decimals = 2)
        {
            double m = ToMeters(feet);
            return $"{m.ToString($"F{decimals}")} m";
        }

        /// <summary>
        /// Formats an area value from Revit internal units to a display string in m².
        /// </summary>
        public static string FormatAreaSqM(double sqFeet, int decimals = 2)
        {
            double sqM = ToSquareMeters(sqFeet);
            return $"{sqM.ToString($"F{decimals}")} m²";
        }

        /// <summary>
        /// Formats a diameter/size for MEP elements (commonly shown in mm).
        /// </summary>
        public static string FormatDiameterMm(double feet, int decimals = 0)
        {
            double mm = ToMillimeters(feet);
            // Round to common sizes if close
            double rounded = RoundToCommonSize(mm);
            return $"Ø{rounded.ToString($"F{decimals}")}";
        }

        /// <summary>
        /// Rounds a value to common MEP sizes (100, 125, 150, 200, 250, 300, etc.)
        /// </summary>
        private static double RoundToCommonSize(double mm)
        {
            // Common duct/pipe sizes in mm
            double[] commonSizes = { 50, 63, 75, 80, 100, 125, 150, 160, 200, 250, 300, 315, 350, 400, 450, 500, 560, 600, 630, 700, 710, 800, 900, 1000, 1120, 1250, 1400, 1600 };

            foreach (double size in commonSizes)
            {
                if (Math.Abs(mm - size) < 2.0) // Within 2mm tolerance
                {
                    return size;
                }
            }

            return Math.Round(mm);
        }

        #endregion

        #region XYZ Extensions

        /// <summary>
        /// Converts an XYZ point from Revit internal units to millimeters.
        /// </summary>
        public static XYZ ToMillimeters(XYZ point)
        {
            return new XYZ(
                ToMillimeters(point.X),
                ToMillimeters(point.Y),
                ToMillimeters(point.Z)
            );
        }

        /// <summary>
        /// Converts an XYZ point from millimeters to Revit internal units.
        /// </summary>
        public static XYZ FromMillimeters(XYZ pointMm)
        {
            return new XYZ(
                FromMillimeters(pointMm.X),
                FromMillimeters(pointMm.Y),
                FromMillimeters(pointMm.Z)
            );
        }

        #endregion

        #region Document Units

        /// <summary>
        /// Gets the display unit type for lengths in the given document.
        /// </summary>
        public static bool IsDocumentMetric(Document doc)
        {
#if REVIT2027
            // Revit 2022+ uses ForgeTypeId
            var units = doc.GetUnits();
            var lengthSpec = SpecTypeId.Length;
            var formatOptions = units.GetFormatOptions(lengthSpec);
            var unitTypeId = formatOptions.GetUnitTypeId();

            // Check if it's a metric unit
            return unitTypeId == UnitTypeId.Millimeters ||
                   unitTypeId == UnitTypeId.Centimeters ||
                   unitTypeId == UnitTypeId.Meters;
#else
            // Revit 2021 and earlier
            var units = doc.GetUnits();
            var formatOptions = units.GetFormatOptions(SpecTypeId.Length);
            var unitTypeId = formatOptions.GetUnitTypeId();

            return unitTypeId == UnitTypeId.Millimeters ||
                   unitTypeId == UnitTypeId.Centimeters ||
                   unitTypeId == UnitTypeId.Meters;
#endif
        }

        #endregion
    }
}
