using System;
using System.Collections.Generic;

namespace PipingIso.Core;

public record DrawLine(P2 A, P2 B, string Layer);
public record DrawCircle(P2 C, double R, string Layer, bool Filled = false);
public record DrawPoly(P2[] Pts, string Layer);
public record DrawText(P2 Pos, string Text, double Height, double RotationDeg, bool Center, string Layer);
public record DrawImage(P2 Pos, double Width, double Height, string ImagePath);
public record LayerSpec(string Name, byte R, byte G, byte B, short Aci, double WidthMm);

public class IsoDrawing
{
    public double Scale;   // مقیاس نهایی شیت (میلی‌متر کاغذ به ازای هر میلی‌متر مدل) برای سنجش خوانایی
    public string Name = "ISO";
    public double Width = 420, Height = 297;
    public int SheetIndex = 1, SheetCount = 1;

    public readonly List<DrawLine> Lines = new();
    public readonly List<DrawCircle> Circles = new();
    public readonly List<DrawPoly> Polys = new();
    public readonly List<DrawText> Texts = new();
    public readonly List<DrawImage> Images = new();

    public static readonly Dictionary<string, LayerSpec> Layers = new()
    {
        ["ISO-FRAME"]  = new("ISO-FRAME",  45,  45,  45,  7, 0.18),
        ["ISO-PIPE"]   = new("ISO-PIPE",   0,   0,   128, 5, 0.35),
        ["ISO-SYMBOL"] = new("ISO-SYMBOL", 0,   0,   128, 5, 0.25),
        ["ISO-SPOOL"]  = new("ISO-SPOOL",  0,   115, 255, 5, 0.18),
        ["ISO-DIM"]    = new("ISO-DIM",    0,   0,   0,   7, 0.14),
        ["ISO-WELD"]   = new("ISO-WELD",   225, 0,   0,   1, 0.16),
        ["ISO-TEXT"]   = new("ISO-TEXT",   20,  20,  20,  7, 0.15),
        ["ISO-BOM"]    = new("ISO-BOM",    20,  20,  20,  7, 0.15),
    };

    public void Line(P2 a, P2 b, string layer = "ISO-PIPE") => Lines.Add(new(a, b, layer));
    public void Circle(P2 c, double r, string layer = "ISO-SYMBOL", bool filled = false) => Circles.Add(new(c, r, layer, filled));
    public void FillPoly(P2[] pts, string layer = "ISO-SYMBOL") => Polys.Add(new(pts, layer));
    public void Image(P2 pos, double w, double h, string path)
    {
        if (!string.IsNullOrWhiteSpace(path)) Images.Add(new(pos, w, h, path));
    }
    public void Text(P2 pos, string text, double h = 2.0, double rot = 0, bool center = false, string layer = "ISO-TEXT")
    {
        if (!string.IsNullOrEmpty(text)) Texts.Add(new(pos, text, h, rot, center, layer));
    }

    public void Rect(double x0, double y0, double x1, double y1, string layer = "ISO-FRAME")
    {
        var a = new P2(x0, y0); var b = new P2(x1, y0); var c = new P2(x1, y1); var d = new P2(x0, y1);
        Line(a, b, layer); Line(b, c, layer); Line(c, d, layer); Line(d, a, layer);
    }
}