using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PipingIso.Core;

public static class SvgExporter
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string F(double v) => v.ToString("0.###", Inv);
    static string Esc(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    public static string Write(IsoDrawing d)
    {
        double H = d.Height;
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {F(d.Width)} {F(H)}\" width=\"{F(d.Width * 4)}\" height=\"{F(H * 4)}\" font-family=\"Helvetica, Arial, sans-serif\" data-page=\"{d.SheetIndex}\" data-pages=\"{d.SheetCount}\">");
        sb.Append($"<rect width=\"{F(d.Width)}\" height=\"{F(H)}\" fill=\"#fff\"/>");
        if (d.Images != null)
        {
            foreach (var im in d.Images)
            {
                try
                {
                    if (!File.Exists(im.ImagePath)) continue;
                    string b64 = Convert.ToBase64String(File.ReadAllBytes(im.ImagePath));
                    string mime = im.ImagePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
                    sb.Append($"<image x=\"{F(im.Pos.X)}\" y=\"{F(H - im.Pos.Y - im.Height)}\" width=\"{F(im.Width)}\" height=\"{F(im.Height)}\" preserveAspectRatio=\"xMidYMid meet\" href=\"data:{mime};base64,{b64}\"/>");
                }
                catch { }
            }
        }
        foreach (var layer in IsoDrawing.Layers.Values)
        {
            string rgb = $"rgb({layer.R},{layer.G},{layer.B})";
            var lines = d.Lines.Where(l => l.Layer == layer.Name).ToList();
            if (lines.Count > 0)
            {
                sb.Append($"<path fill=\"none\" stroke=\"{rgb}\" stroke-width=\"{F(layer.WidthMm)}\" stroke-linecap=\"round\" stroke-linejoin=\"round\" d=\"");
                foreach (var l in lines) sb.Append($"M{F(l.A.X)} {F(H - l.A.Y)}L{F(l.B.X)} {F(H - l.B.Y)}");
                sb.Append("\"/>");
            }
            foreach (var c in d.Circles.Where(c => c.Layer == layer.Name))
                sb.Append($"<circle cx=\"{F(c.C.X)}\" cy=\"{F(H - c.C.Y)}\" r=\"{F(c.R)}\" fill=\"{(c.Filled ? rgb : "none")}\" stroke=\"{rgb}\" stroke-width=\"{F(layer.WidthMm)}\"/>");
            foreach (var p in d.Polys.Where(p => p.Layer == layer.Name))
                sb.Append($"<polygon fill=\"{rgb}\" points=\"{string.Join(" ", p.Pts.Select(q => F(q.X) + "," + F(H - q.Y)))}\"/>");
            foreach (var t in d.Texts.Where(t => t.Layer == layer.Name))
            {
                double x = t.Pos.X, y = H - t.Pos.Y;
                string rot = Math.Abs(t.RotationDeg) > 1e-6 ? $" transform=\"rotate({F(-t.RotationDeg)} {F(x)} {F(y)})\"" : "";
                sb.Append($"<text x=\"{F(x)}\" y=\"{F(y)}\" font-size=\"{F(t.Height)}\" fill=\"{rgb}\" text-anchor=\"{(t.Center ? "middle" : "start")}\" dominant-baseline=\"central\"{rot}>{Esc(t.Text)}</text>");
            }
        }
        sb.Append("</svg>");
        return sb.ToString();
    }
}