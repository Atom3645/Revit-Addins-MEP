using System;
using Autodesk.Revit.DB;

namespace PipeAnnotator.Models
{
    /// <summary>
    /// Represents a pipe element with computed 2D view coordinates
    /// </summary>
    public class PipeData
    {
        /// <summary>
        /// The Revit element ID value
        /// </summary>
        public int ElementId { get; }

        /// <summary>
        /// Reference to the pipe element
        /// </summary>
        public Element Pipe { get; }

        /// <summary>
        /// Reference for tagging
        /// </summary>
        public Reference PipeReference { get; }

        /// <summary>
        /// Start point in 2D view coordinates (R = right, U = up)
        /// </summary>
        public double R0 { get; }
        public double U0 { get; }

        /// <summary>
        /// End point in 2D view coordinates
        /// </summary>
        public double R1 { get; }
        public double U1 { get; }

        /// <summary>
        /// 3D start and end points
        /// </summary>
        public XYZ Point0 { get; }
        public XYZ Point1 { get; }

        /// <summary>
        /// Half the outer diameter (for clearance calculations)
        /// </summary>
        public double HalfOuterDiameter { get; }

        /// <summary>
        /// True if pipe is more horizontal than vertical in view
        /// </summary>
        public bool IsHorizontal { get; }

        /// <summary>
        /// Pipe length in view coordinates
        /// </summary>
        public double Length { get; }

        /// <summary>
        /// Lateral position (U for horizontal pipes, R for vertical)
        /// </summary>
        public double LateralPosition { get; }

        /// <summary>
        /// Min/max bounds
        /// </summary>
        public double RMin { get; }
        public double RMax { get; }
        public double UMin { get; }
        public double UMax { get; }

        // Tag placement data (set during tagging)
        public IndependentTag? Tag { get; set; }
        public Reference? TagReference { get; set; }
        public double TagHalfWidth { get; set; }
        public double TagHalfHeight { get; set; }
        public double TagExtraWidth { get; set; } // Extra clearance for long text
        public double TagOffsetR { get; set; }
        public double TagOffsetU { get; set; }

        public PipeData(Element pipe, XYZ p0, XYZ p1, XYZ right, XYZ up, double halfOD)
        {
            ElementId = (int)pipe.Id.Value;
            Pipe = pipe;
            PipeReference = new Reference(pipe);

            Point0 = p0;
            Point1 = p1;
            HalfOuterDiameter = halfOD;

            // Project to 2D view coordinates
            R0 = p0.DotProduct(right);
            U0 = p0.DotProduct(up);
            R1 = p1.DotProduct(right);
            U1 = p1.DotProduct(up);

            RMin = Math.Min(R0, R1);
            RMax = Math.Max(R0, R1);
            UMin = Math.Min(U0, U1);
            UMax = Math.Max(U0, U1);

            IsHorizontal = Math.Abs(R1 - R0) >= Math.Abs(U1 - U0);
            Length = Math.Sqrt((R1 - R0) * (R1 - R0) + (U1 - U0) * (U1 - U0));
            LateralPosition = IsHorizontal ? (U0 + U1) / 2.0 : (R0 + R1) / 2.0;
        }

        /// <summary>
        /// Get parameter t (0-1) for a given R coordinate
        /// </summary>
        public double GetParameterAtR(double r)
        {
            if (Math.Abs(R1 - R0) < 1e-9) return 0.5;
            return (r - R0) / (R1 - R0);
        }

        /// <summary>
        /// Get parameter t (0-1) for a given U coordinate
        /// </summary>
        public double GetParameterAtU(double u)
        {
            if (Math.Abs(U1 - U0) < 1e-9) return 0.5;
            return (u - U0) / (U1 - U0);
        }

        /// <summary>
        /// Get 2D point at parameter t
        /// </summary>
        public (double R, double U) GetPointAt(double t)
        {
            return (R0 + (R1 - R0) * t, U0 + (U1 - U0) * t);
        }

        /// <summary>
        /// Get 3D point at parameter t
        /// </summary>
        public XYZ GetPoint3DAt(double t)
        {
            return Point0 + (Point1 - Point0) * t;
        }

        /// <summary>
        /// Get the 2D midpoint
        /// </summary>
        public (double R, double U) Midpoint => GetPointAt(0.5);

        /// <summary>
        /// Get the 3D midpoint
        /// </summary>
        public XYZ Midpoint3D => GetPoint3DAt(0.5);
    }
}
