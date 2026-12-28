using System;

namespace TrtEngine
{
    /// <summary>MCS XY 点（mm）。</summary>
    public struct Point2
    {
        public double X { get; set; }
        public double Y { get; set; }

        public Point2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public bool IsFinite
        {
            get { return GeometryMath.IsFinite(X) && GeometryMath.IsFinite(Y); }
        }
    }

    /// <summary>MCS XYZ 点（mm）。</summary>
    public struct Point3
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }

        public Point3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool IsFinite
        {
            get
            {
                return GeometryMath.IsFinite(X)
                    && GeometryMath.IsFinite(Y)
                    && GeometryMath.IsFinite(Z);
            }
        }
    }

    /// <summary>方向/矢量（MCS，单位矢量）。</summary>
    public struct Vec3
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }

        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3 UnitZ
        {
            get { return new Vec3(0.0, 0.0, 1.0); }
        }
    }

    internal static class GeometryMath
    {
        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static double Distance2(Point2 a, Point2 b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public static double Distance3(Point3 a, Point3 b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double dz = b.Z - a.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
