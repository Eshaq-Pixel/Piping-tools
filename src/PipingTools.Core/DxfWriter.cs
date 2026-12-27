using System;
using System.Globalization;
using System.Text;

namespace PipingIso.Core;

/// <summary>
/// DXF writer, AutoCAD 2004 (AC1018) structure. The fixed sections (HEADER, CLASSES, TABLES, BLOCKS, OBJECTS) come
/// from DxfTemplate (a complete, AutoCAD-valid skeleton); only the ENTITIES are generated here.
/// </summary>
public static class DxfWriter
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string F(double v) => (!double.IsNaN(v) && !double.IsInfinity(v)) ? v.ToString("0.####", Inv) : "0";

    /// <summary>DXF text values: strip control characters; the file itself is written as Windows-1256.</summary>
    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
        {
            if (ch == '\r' || ch == '\n' || ch == '\t') sb.Append(' ');
            else if (ch < 32) continue;
            else sb.Append(ch);
        }
        string t = sb.ToString().Replace("°", " DEG").Trim();
        if (t.Length > 250) t = t.Substring(0, 250);   // DXF group 1 is limited to 255 characters
        return t;
    }

    public static string Write(IsoDrawing d)
    {
        var sb = new StringBuilder(96 * 1024);
        sb.Append(DxfTemplate.Prefix.Replace("@EXTX@", F(Math.Max(d.Width, 1))).Replace("@EXTY@", F(Math.Max(d.Height, 1))));

        int handle = 0x1000;
        string NextH() => (handle++).ToString("X", Inv);
        void P(int code, string val)
        {
            sb.Append(code.ToString(Inv)).Append("\r\n").Append(val ?? "").Append("\r\n");
        }
        void Common(string type, string layer, LayerSpec spec, string subclass)
        {
            P(0, type); P(5, NextH()); P(330, DxfTemplate.ModelSpaceHandle); P(100, "AcDbEntity");
            P(8, layer);
            // CAD screens are usually dark: text, dimensions and frame use ACI 7 (white on dark, black on paper);
            // pipes use a bright blue that stays visible on both backgrounds (the PDF keeps navy).
            switch (spec.Name)
            {
                case "ISO-PIPE": case "ISO-SYMBOL": P(62, "5"); P(420, "3302655"); break;   // 0x3264FF
                case "ISO-SPOOL": P(62, "4"); P(420, "51455"); break;                       // 0x00C8FF
                case "ISO-WELD": P(62, "1"); P(420, "14745600"); break;                     // 0xE10000
                default: P(62, "7"); break;                                                 // FRAME, DIM, TEXT, BOM
            }
            P(100, subclass);
        }

        foreach (var l in d.Lines)
        {
            var spec = IsoDrawing.Layers.TryGetValue(l.Layer, out var s) ? s : IsoDrawing.Layers["ISO-PIPE"];
            Common("LINE", spec.Name, spec, "AcDbLine");
            P(10, F(l.A.X)); P(20, F(l.A.Y)); P(30, "0");
            P(11, F(l.B.X)); P(21, F(l.B.Y)); P(31, "0");
        }

        foreach (var c in d.Circles)
        {
            var spec = IsoDrawing.Layers.TryGetValue(c.Layer, out var s) ? s : IsoDrawing.Layers["ISO-SYMBOL"];
            Common("CIRCLE", spec.Name, spec, "AcDbCircle");
            P(10, F(c.C.X)); P(20, F(c.C.Y)); P(30, "0");
            P(40, F(c.R));
            if (c.Filled)
            {   // filled dot: hexagon of SOLID triangles
                for (int k = 0; k < 6; k++)
                {
                    double a0 = k * Math.PI / 3, a1 = (k + 1) * Math.PI / 3;
                    Common("SOLID", spec.Name, spec, "AcDbTrace");
                    P(10, F(c.C.X)); P(20, F(c.C.Y)); P(30, "0");
                    P(11, F(c.C.X + c.R * Math.Cos(a0))); P(21, F(c.C.Y + c.R * Math.Sin(a0))); P(31, "0");
                    P(12, F(c.C.X + c.R * Math.Cos(a1))); P(22, F(c.C.Y + c.R * Math.Sin(a1))); P(32, "0");
                    P(13, F(c.C.X + c.R * Math.Cos(a1))); P(23, F(c.C.Y + c.R * Math.Sin(a1))); P(33, "0");
                }
            }
        }

        foreach (var pg in d.Polys)
        {
            if (pg.Pts == null || pg.Pts.Length < 3) continue;
            var spec = IsoDrawing.Layers.TryGetValue(pg.Layer, out var s) ? s : IsoDrawing.Layers["ISO-SYMBOL"];
            for (int i = 0; i < pg.Pts.Length; i++)
            {
                var p0 = pg.Pts[i]; var p1 = pg.Pts[(i + 1) % pg.Pts.Length];
                Common("LINE", spec.Name, spec, "AcDbLine");
                P(10, F(p0.X)); P(20, F(p0.Y)); P(30, "0");
                P(11, F(p1.X)); P(21, F(p1.Y)); P(31, "0");
            }
        }

        foreach (var t in d.Texts)
        {
            string txt = Clean(t.Text);
            if (string.IsNullOrWhiteSpace(txt)) continue;
            var spec = IsoDrawing.Layers.TryGetValue(t.Layer, out var s) ? s : IsoDrawing.Layers["ISO-TEXT"];
            double h = t.Height * 0.88;
            Common("TEXT", spec.Name, spec, "AcDbText");
            if (t.Center)
            {   // middle-center: insertion point (10) = alignment point (11)
                P(10, F(t.Pos.X)); P(20, F(t.Pos.Y)); P(30, "0");
                P(40, F(h));
                P(1, txt);
                P(50, F(t.RotationDeg));
                P(41, "0.76");
                P(72, "1");
                P(11, F(t.Pos.X)); P(21, F(t.Pos.Y)); P(31, "0");
                P(100, "AcDbText");
                P(73, "2");
            }
            else
            {
                double by = t.Pos.Y - h * 0.45;
                P(10, F(t.Pos.X)); P(20, F(by)); P(30, "0");
                P(40, F(h));
                P(1, txt);
                P(50, F(t.RotationDeg));
                P(41, "0.76");
                P(100, "AcDbText");
            }
        }

        sb.Append(DxfTemplate.Suffix);
        return sb.ToString();
    }
}
