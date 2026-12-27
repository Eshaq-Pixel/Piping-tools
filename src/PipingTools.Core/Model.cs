using System;
using System.Collections.Generic;

namespace PipingIso.Core;

public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public double Dot(Vec3 o) => X * o.X + Y * o.Y + Z * o.Z;
    public Vec3 Cross(Vec3 o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
    public double Length => Math.Sqrt(Dot(this));
    public Vec3 Unit() { var l = Length; return l < 1e-12 ? this : new(X / l, Y / l, Z / l); }
}

public enum CompType { Pipe, Elbow, Tee, Reducer, Valve, Flange, Olet, Support }

public enum ConduitSectionShape
{
    Circular = 0,
    Rectangular = 1,
    Oval = 2
}

public class Component
{
    public CompType Type;
    public string Skey;
    public Vec3 End1, End2;
    public double Bore1, Bore2;
    public Vec3? Centre;
    public Vec3? Branch1;
    public double BranchBore;
    public int AngleHundredths;
    public string ItemCode, Description;
    public string SchClass;
    public string Symbol;
    public string Material;
    public long ElementId;
    public string SpindleDirection;
    public string EndType1 = "BW";
    public string EndType2 = "BW";

    /// <summary>EPC Pipe Support Tag (e.g. GS1A-6-100-001 from VFR Standard Support Generator).</summary>
    public string SupportTag;

    /// <summary>Duct / Conduit cross-section support (Circular, Rectangular W×H, Flat-Oval W×H).</summary>
    public bool IsDuct;
    public ConduitSectionShape Shape = ConduitSectionShape.Circular;
    public double Width1, Height1;
    public double Width2, Height2;
    public double BranchWidth, BranchHeight;
    public double WallThicknessMm;

    public static (double areaMm2, double perimMm, double dhMm, double deqMm) ComputeSectionMetrics(
        ConduitSectionShape shape,
        double diaMm,
        double widthMm,
        double heightMm)
    {
        if (shape == ConduitSectionShape.Rectangular && widthMm > 1.0 && heightMm > 1.0)
        {
            double w = widthMm, h = heightMm;
            double area = w * h;
            double perim = 2.0 * (w + h);
            double dh = (2.0 * w * h) / (w + h);
            // ASHRAE Fundamentals Huebscher Equation for rectangular duct equal-friction circular equivalent:
            double deq = 1.30 * Math.Pow(w * h, 0.625) / Math.Pow(w + h, 0.25);
            return (area, perim, dh, deq);
        }

        if (shape == ConduitSectionShape.Oval && widthMm > 1.0 && heightMm > 1.0)
        {
            double a = Math.Max(widthMm, heightMm); // major axis
            double b = Math.Min(widthMm, heightMm); // minor axis
            double area = (Math.PI * b * b / 4.0) + b * (a - b);
            double perim = Math.PI * b + 2.0 * (a - b);
            double dh = (4.0 * area) / Math.Max(1.0, perim);
            // ASHRAE Fundamentals Flat-Oval equivalent diameter:
            double deq = 1.55 * Math.Pow(area, 0.625) / Math.Pow(Math.Max(1.0, perim), 0.25);
            return (area, perim, dh, deq);
        }

        double d = Math.Max(3.0, diaMm > 0 ? diaMm : Math.Max(widthMm, heightMm));
        double cArea = Math.PI * d * d / 4.0;
        double cPerim = Math.PI * d;
        return (cArea, cPerim, d, d);
    }

    public Component Clone() => (Component)MemberwiseClone();
}

public class PipeLine
{
    public string Reference;
    public List<Component> Items = new();
    public LineInfo Info;
    public List<string> Notes = new();
    /// هدر PIPELINE-REFERENCE در فایل PCF (ATTRIBUTE-FROM-NOZZLE، PIPING-SPEC، ...)
    public Dictionary<string, string> PcfHeader = new(StringComparer.OrdinalIgnoreCase);
    /// ست‌های پیچ خوانده‌شده از PCF (برای گروه‌بندی BOM بر اساس قطر و طول)
    public List<BoltInfo> PcfBolts = new();

    /// <summary>True when extracted from a Revit Mechanical/Industrial Duct system (OST_DuctCurves).</summary>
    public bool IsDuct;
    public ConduitSectionShape DominantShape = ConduitSectionShape.Circular;
    public double DominantWidthMm;
    public double DominantHeightMm;
}

public class BoltInfo
{
    public Vec3 Pos;
    public string Dia = "";
    public double Length;
    public int Qty;
}
