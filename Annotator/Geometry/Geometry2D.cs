using System;
using System.Collections.Generic;

namespace PipeAnnotator.Geometry
{
    /// <summary>
    /// 2D geometry utilities for tag placement calculations
    /// </summary>
    public static class Geometry2D
    {
        /// <summary>
        /// A 2D point
        /// </summary>
        public readonly struct Point2D
        {
            public readonly double X;
            public readonly double Y;

            public Point2D(double x, double y)
            {
                X = x;
                Y = y;
            }

            public static Point2D operator +(Point2D a, Point2D b) => new Point2D(a.X + b.X, a.Y + b.Y);
            public static Point2D operator -(Point2D a, Point2D b) => new Point2D(a.X - b.X, a.Y - b.Y);
            public static Point2D operator *(Point2D p, double s) => new Point2D(p.X * s, p.Y * s);

            public double DistanceTo(Point2D other) => Math.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));
        }

        /// <summary>
        /// An axis-aligned rectangle
        /// </summary>
        public readonly struct Rect2D
        {
            public readonly double XMin;
            public readonly double YMin;
            public readonly double XMax;
            public readonly double YMax;

            public Rect2D(double xMin, double yMin, double xMax, double yMax)
            {
                XMin = xMin;
                YMin = yMin;
                XMax = xMax;
                YMax = yMax;
            }

            public double Width => XMax - XMin;
            public double Height => YMax - YMin;
            public Point2D Center => new Point2D((XMin + XMax) / 2, (YMin + YMax) / 2);

            public bool Overlaps(Rect2D other)
            {
                return !(XMax <= other.XMin || other.XMax <= XMin ||
                         YMax <= other.YMin || other.YMax <= YMin);
            }

            public bool Contains(Point2D p)
            {
                return p.X >= XMin && p.X <= XMax && p.Y >= YMin && p.Y <= YMax;
            }

            public Rect2D Expand(double margin)
            {
                return new Rect2D(XMin - margin, YMin - margin, XMax + margin, YMax + margin);
            }
        }

        /// <summary>
        /// Check if a line segment intersects a rectangle (Liang-Barsky algorithm)
        /// </summary>
        public static bool SegmentIntersectsRect(Point2D a, Point2D b, Rect2D rect)
        {
            double x0 = a.X, y0 = a.Y;
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;

            double[] p = { -dx, dx, -dy, dy };
            double[] q = { x0 - rect.XMin, rect.XMax - x0, y0 - rect.YMin, rect.YMax - y0 };

            double t0 = 0.0, t1 = 1.0;

            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-12)
                {
                    if (q[i] < 0) return false;
                }
                else
                {
                    double t = q[i] / p[i];
                    if (p[i] < 0)
                    {
                        if (t > t1) return false;
                        if (t > t0) t0 = t;
                    }
                    else
                    {
                        if (t < t0) return false;
                        if (t < t1) t1 = t;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Clip a segment to a rectangle, returns parameter range or null
        /// </summary>
        public static (double t0, double t1)? ClipSegmentToRect(Point2D a, Point2D b, Rect2D rect)
        {
            double x0 = a.X, y0 = a.Y;
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;

            double[] p = { -dx, dx, -dy, dy };
            double[] q = { x0 - rect.XMin, rect.XMax - x0, y0 - rect.YMin, rect.YMax - y0 };

            double t0 = 0.0, t1 = 1.0;

            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-12)
                {
                    if (q[i] < 0) return null;
                }
                else
                {
                    double t = q[i] / p[i];
                    if (p[i] < 0)
                    {
                        t0 = Math.Max(t0, t);
                    }
                    else
                    {
                        t1 = Math.Min(t1, t);
                    }
                    if (t0 > t1) return null;
                }
            }

            return (t0, t1);
        }

        /// <summary>
        /// Check if two line segments properly cross (not just touch)
        /// </summary>
        public static bool SegmentsCross(Point2D a, Point2D b, Point2D c, Point2D d)
        {
            double orient(Point2D p1, Point2D p2, Point2D p3)
            {
                return (p2.X - p1.X) * (p3.Y - p1.Y) - (p2.Y - p1.Y) * (p3.X - p1.X);
            }

            double o1 = orient(a, b, c);
            double o2 = orient(a, b, d);
            double o3 = orient(c, d, a);
            double o4 = orient(c, d, b);

            return (o1 * o2 < 0) && (o3 * o4 < 0);
        }

        /// <summary>
        /// Get bounding box of a segment
        /// </summary>
        public static Rect2D SegmentBounds(Point2D a, Point2D b)
        {
            return new Rect2D(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }
    }

    /// <summary>
    /// Simple spatial hash grid for fast collision detection
    /// </summary>
    public class SpatialGrid<T>
    {
        private readonly double _cellSize;
        private readonly Dictionary<(int, int), List<(T item, Geometry2D.Rect2D bounds)>> _cells;

        public SpatialGrid(double cellSize)
        {
            _cellSize = cellSize;
            _cells = new Dictionary<(int, int), List<(T, Geometry2D.Rect2D)>>();
        }

        private (int i0, int i1, int j0, int j1) GetCellRange(Geometry2D.Rect2D bounds)
        {
            return (
                (int)Math.Floor(bounds.XMin / _cellSize),
                (int)Math.Floor(bounds.XMax / _cellSize),
                (int)Math.Floor(bounds.YMin / _cellSize),
                (int)Math.Floor(bounds.YMax / _cellSize)
            );
        }

        public void Add(T item, Geometry2D.Rect2D bounds)
        {
            var (i0, i1, j0, j1) = GetCellRange(bounds);
            for (int i = i0; i <= i1; i++)
            {
                for (int j = j0; j <= j1; j++)
                {
                    var key = (i, j);
                    if (!_cells.TryGetValue(key, out var list))
                    {
                        list = new List<(T, Geometry2D.Rect2D)>();
                        _cells[key] = list;
                    }
                    list.Add((item, bounds));
                }
            }
        }

        public IEnumerable<(T item, Geometry2D.Rect2D bounds)> Query(Geometry2D.Rect2D bounds)
        {
            var seen = new HashSet<T>();
            var (i0, i1, j0, j1) = GetCellRange(bounds);

            for (int i = i0; i <= i1; i++)
            {
                for (int j = j0; j <= j1; j++)
                {
                    if (_cells.TryGetValue((i, j), out var list))
                    {
                        foreach (var entry in list)
                        {
                            if (seen.Add(entry.item))
                            {
                                yield return entry;
                            }
                        }
                    }
                }
            }
        }

        public void Clear()
        {
            _cells.Clear();
        }
    }
}
