using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PipingIso.Core;

/// <summary>
/// High-precision Vector PDF 1.4 Exporter with WinAnsiEncoding support (° / Ø / ± / × / ² / ³)
/// and embedded Title-Block raster logo images (/XObject /Subtype /Image /DCTDecode).
/// </summary>
public static class PdfExporter
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const double K = 72.0 / 25.4;   // mm -> pt

    static string F(double v) => v.ToString("0.###", Inv);

    public static byte[] Write(IsoDrawing d) => Write(new[] { d });

    public static byte[] Write(IEnumerable<IsoDrawing> drawings)
    {
        var pages = drawings.ToList();
        var ms = new MemoryStream();
        var offs = new List<long>();
        void W(string s) { var b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); }
        void WB(byte[] b) { ms.Write(b, 0, b.Length); }

        // Pre-encode any valid title-block logo images once across pages
        var imageMap = new Dictionary<string, (int objId, int wPx, int hPx, byte[] jpegBytes)>(StringComparer.OrdinalIgnoreCase);
        int nextObj = 4; // 1 = Catalog, 2 = Pages, 3 = Font Helvetica (WinAnsiEncoding)
        var pageObjIds = new int[pages.Count];
        var contentObjIds = new int[pages.Count];

        for (int i = 0; i < pages.Count; i++)
        {
            pageObjIds[i] = nextObj++;
            contentObjIds[i] = nextObj++;
            if (pages[i].Images == null) continue;
            foreach (var im in pages[i].Images)
            {
                if (string.IsNullOrWhiteSpace(im.ImagePath) || imageMap.ContainsKey(im.ImagePath)) continue;
                if (!File.Exists(im.ImagePath)) continue;
                try
                {
                    using (var srcBmp = new Bitmap(im.ImagePath))
                    using (var whiteBg = new Bitmap(srcBmp.Width, srcBmp.Height, PixelFormat.Format24bppRgb))
                    {
                        using (var g = Graphics.FromImage(whiteBg))
                        {
                            g.Clear(Color.White);
                            g.DrawImage(srcBmp, 0, 0, srcBmp.Width, srcBmp.Height);
                        }
                        using (var jms = new MemoryStream())
                        {
                            whiteBg.Save(jms, ImageFormat.Jpeg);
                            imageMap[im.ImagePath] = (nextObj++, whiteBg.Width, whiteBg.Height, jms.ToArray());
                        }
                    }
                }
                catch { }
            }
        }

        int totalObjs = nextObj - 1;
        var objOffsets = new long[totalObjs + 1];

        void BeginObj(int id)
        {
            objOffsets[id] = ms.Position;
            W($"{id} 0 obj\n");
        }
        void EndObj() => W("\nendobj\n");
        void WriteTextObj(int id, string body)
        {
            BeginObj(id);
            W(body);
            EndObj();
        }

        W("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");
        WriteTextObj(1, "<< /Type /Catalog /Pages 2 0 R >>");
        string kids = string.Join(" ", pageObjIds.Select(id => $"{id} 0 R"));
        WriteTextObj(2, $"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>");
        WriteTextObj(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");

        var xObjNamesByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int imgIdx = 1;
        foreach (var kv in imageMap)
        {
            xObjNamesByPath[kv.Key] = $"Im{imgIdx++}";
            var info = kv.Value;
            BeginObj(info.objId);
            W($"<< /Type /XObject /Subtype /Image /Width {info.wPx} /Height {info.hPx} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {info.jpegBytes.Length} >>\nstream\n");
            WB(info.jpegBytes);
            W("\nendstream");
            EndObj();
        }

        for (int i = 0; i < pages.Count; i++)
        {
            var d = pages[i];
            string content = Content(d, xObjNamesByPath);
            byte[] contentBytes = Encoding.ASCII.GetBytes(content);

            string xObjDict = "";
            if (d.Images != null && d.Images.Count > 0)
            {
                var refs = new List<string>();
                foreach (var p in d.Images.Select(x => x.ImagePath).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (imageMap.TryGetValue(p, out var inf) && xObjNamesByPath.TryGetValue(p, out var xName))
                        refs.Add($"/{xName} {inf.objId} 0 R");
                }
                if (refs.Count > 0)
                    xObjDict = $" /XObject << {string.Join(" ", refs)} >>";
            }

            WriteTextObj(
                pageObjIds[i],
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {F(d.Width * K)} {F(d.Height * K)}] /Contents {contentObjIds[i]} 0 R /Resources << /Font << /F1 3 0 R >>{xObjDict} >> >>");

            BeginObj(contentObjIds[i]);
            W($"<< /Length {contentBytes.Length} >>\nstream\n");
            WB(contentBytes);
            W("endstream");
            EndObj();
        }

        long xref = ms.Position;
        W($"xref\n0 {totalObjs + 1}\n0000000000 65535 f \n");
        for (int id = 1; id <= totalObjs; id++)
            W($"{objOffsets[id]:D10} 00000 n \n");
        W($"trailer\n<< /Size {totalObjs + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    static string Content(IsoDrawing d, Dictionary<string, string> xObjNamesByPath)
    {
        var cs = new StringBuilder();

        if (d.Images != null)
        {
            foreach (var im in d.Images)
            {
                if (string.IsNullOrWhiteSpace(im.ImagePath) || !xObjNamesByPath.TryGetValue(im.ImagePath, out var xName))
                    continue;
                cs.Append($"q {F(im.Width * K)} 0 0 {F(im.Height * K)} {F(im.Pos.X * K)} {F(im.Pos.Y * K)} cm /{xName} Do Q\n");
            }
        }

        foreach (var layer in IsoDrawing.Layers.Values)
        {
            var lines = d.Lines.Where(l => l.Layer == layer.Name).ToList();
            var circles = d.Circles.Where(c => c.Layer == layer.Name).ToList();
            var texts = d.Texts.Where(t => t.Layer == layer.Name).ToList();
            var polys = d.Polys.Where(p => p.Layer == layer.Name).ToList();
            if (lines.Count + circles.Count + texts.Count + polys.Count == 0) continue;

            // Guarantee dark print legibility if a layer accidentally has near-white RGB (>235)
            double rCol = layer.R, gCol = layer.G, bCol = layer.B;
            if (rCol > 235 && gCol > 235 && bCol > 235) { rCol = 25; gCol = 25; bCol = 25; }

            string rgb = $"{F(rCol / 255.0)} {F(gCol / 255.0)} {F(bCol / 255.0)}";
            cs.Append($"{rgb} RG {rgb} rg {F(layer.WidthMm * K)} w 1 J 1 j\n");

            foreach (var l in lines)
                cs.Append($"{F(l.A.X * K)} {F(l.A.Y * K)} m {F(l.B.X * K)} {F(l.B.Y * K)} l S\n");

            foreach (var c in circles)
            {
                double x = c.C.X * K, y = c.C.Y * K, r = c.R * K, k = 0.5523 * r;
                cs.Append($"{F(x + r)} {F(y)} m ");
                cs.Append($"{F(x + r)} {F(y + k)} {F(x + k)} {F(y + r)} {F(x)} {F(y + r)} c ");
                cs.Append($"{F(x - k)} {F(y + r)} {F(x - r)} {F(y + k)} {F(x - r)} {F(y)} c ");
                cs.Append($"{F(x - r)} {F(y - k)} {F(x - k)} {F(y - r)} {F(x)} {F(y - r)} c ");
                cs.Append($"{F(x + k)} {F(y - r)} {F(x + r)} {F(y - k)} {F(x + r)} {F(y)} c {(c.Filled ? "f" : "S")}\n");
            }

            foreach (var p in polys)
            {
                if (p.Pts.Length < 3) continue;
                cs.Append($"{F(p.Pts[0].X * K)} {F(p.Pts[0].Y * K)} m ");
                for (int i = 1; i < p.Pts.Length; i++) cs.Append($"{F(p.Pts[i].X * K)} {F(p.Pts[i].Y * K)} l ");
                cs.Append("h f\n");
            }

            foreach (var t in texts)
            {
                double h = t.Height * K;
                double a = t.RotationDeg * Math.PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
                double w = 0.556 * h * (t.Text ?? "").Length;
                double dx = t.Center ? -w / 2 : 0, dy = -0.35 * h;
                double px = t.Pos.X * K + dx * ca - dy * sa;
                double py = t.Pos.Y * K + dx * sa + dy * ca;
                cs.Append($"BT /F1 {F(h)} Tf {F(ca)} {F(sa)} {F(-sa)} {F(ca)} {F(px)} {F(py)} Tm ({EscWinAnsi(t.Text)}) Tj ET\n");
            }
        }
        return cs.ToString();
    }

    static string EscWinAnsi(string s)
    {
        var b = new StringBuilder();
        foreach (char ch in s ?? "")
        {
            if (ch == '(' || ch == ')' || ch == '\\')
            {
                b.Append('\\').Append(ch);
            }
            else if (ch >= 32 && ch <= 126)
            {
                b.Append(ch);
            }
            else if (ch >= 160 && ch <= 255)
            {
                // ISO-8859-1 / WinAnsi direct range (includes °=0xB0, ±=0xB1, ²=0xB2, ³=0xB3, µ=0xB5, ×=0xD7, Ø=0xD8, ø=0xF8)
                b.Append('\\').Append(Convert.ToString((int)ch, 8).PadLeft(3, '0'));
            }
            else
            {
                switch (ch)
                {
                    case '•': b.Append("\\225"); break;
                    case '–': b.Append("\\226"); break;
                    case '—': b.Append("\\227"); break;
                    case 'Δ': b.Append("d"); break;
                    case '≈': b.Append("~"); break;
                    default:  b.Append('?'); break;
                }
            }
        }
        return b.ToString();
    }
}
