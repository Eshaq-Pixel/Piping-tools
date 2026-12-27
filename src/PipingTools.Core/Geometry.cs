using System;

namespace PipingIso.Core;

public readonly record struct P2(double X, double Y)
{
    public static P2 operator +(P2 a, P2 b) => new(a.X + b.X, a.Y + b.Y);
    public static P2 operator -(P2 a, P2 b) => new(a.X - b.X, a.Y - b.Y);
    public static P2 operator *(P2 a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public double Dot(P2 b) => X * b.X + Y * b.Y;
    public P2 Unit() { var l = Length; return l < 1e-12 ? this : new(X / l, Y / l); }
    public P2 Perp() => new(-Y, X);
}

public static class Geometry
{
    public static double DistToSeg(Vec3 p, Vec3 a, Vec3 b)
    {
        var ab = b - a; double l2 = ab.Dot(ab);
        if (l2 < 1e-12) return (p - a).Length;
        double t = Math.Max(0, Math.Min(1, (p - a).Dot(ab) / l2));
        return (p - (a + ab * t)).Length;
    }

    public static Vec3? LineIntersect(Vec3 p1, Vec3 d1, Vec3 p2, Vec3 d2)
    {
        var cross = d1.Cross(d2);
        if (cross.Length < 1e-6) return null;
        var v = p2 - p1;
        double t = v.Cross(d2).Dot(cross) / cross.Dot(cross);
        return p1 + d1 * t;
    }

    public static Vec3 ProjectOnLine(Vec3 a, Vec3 b, Vec3 p)
    {
        var ab = b - a; double l2 = ab.Dot(ab);
        if (l2 < 1e-12) return a;
        double t = Math.Max(0, Math.Min(1, (p - a).Dot(ab) / l2));
        return a + ab * t;
    }
}