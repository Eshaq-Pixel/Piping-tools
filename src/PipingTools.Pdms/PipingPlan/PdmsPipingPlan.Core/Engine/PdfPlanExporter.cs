using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.Core.Engine
{
    /// <summary>
    /// Zero-dependency pure C# Vector PDF 1.4 exporter (.NET 3.5 compatible) producing crisp,
    /// full-scale ISO A0/A1/A2/A3 Piping Plan sheets ready for plotting or email review.
    /// </summary>
    public static class PdfPlanExporter
    {
        private const double MmToPt = 72.0 / 25.4;

        public static void Export(ComputedPipingPlan plan, string filePath)
        {
            byte[] pdfBytes = GeneratePdfBytes(plan);
            File.WriteAllBytes(filePath, pdfBytes);
        }

        public static byte[] GeneratePdfBytes(ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            var cfg = plan.Settings;
            var c = new StringBuilder(65536);

            // White background
            c.AppendFormat(CultureInfo.InvariantCulture, "1 1 1 rg 0 0 {0:0.##} {1:0.##} re f\n", sh.SheetW * MmToPt, sh.SheetH * MmToPt);

            // 1. Border & Title Block
            SetStroke(c, 0.05, 0.05, 0.05, 0.55);
            Rect(c, sh.FrameX, sh.FrameY, sh.FrameW, sh.FrameH);
            SetStroke(c, 0.1, 0.1, 0.1, 0.30);
            Rect(c, sh.FrameX + 5, sh.FrameY + 5, sh.FrameW - 10, sh.FrameH - 10);

            double spX = sh.SidePanelX;
            double spW = sh.SidePanelW - 5;
            double spBot = sh.FrameY + 5;
            double spTop = sh.FrameY + sh.FrameH - 5;
            Line(c, spX, spBot, spX, spTop);

            // Title block box
            double tbH = 92.0;
            SetStroke(c, 0.05, 0.05, 0.05, 0.45);
            Rect(c, spX, spBot, spW, tbH);
            Line(c, spX, spBot + 16, spX + spW, spBot + 16);
            Line(c, spX, spBot + 32, spX + spW, spBot + 32);
            Line(c, spX, spBot + 54, spX + spW, spBot + 54);
            Line(c, spX, spBot + 74, spX + spW, spBot + 74);

            SetFill(c, 0.05, 0.12, 0.25);
            Text(c, "PROJECT: " + SafePdf(cfg.ProjectName), spX + 3, spBot + 83, 3.0, 0);
            Text(c, "CLIENT: " + SafePdf(cfg.ClientName), spX + 3, spBot + 77, 2.2, 0);
            Text(c, SafePdf(cfg.DrawingTitle), spX + 3, spBot + 63, 3.1, 0);
            Text(c, string.Format(CultureInfo.InvariantCulture, "AREA: {0} | EL. {1} TO {2}",
                SafePdf(cfg.AreaUnit), Point3D.FormatElevationM(sh.ActiveBounds.ElMin), Point3D.FormatElevationM(sh.ActiveBounds.ElMax)),
                spX + 3, spBot + 56.5, 2.1, 0);
            Text(c, "DRAWN: " + SafePdf(cfg.DrawnBy) + " | CHK: " + SafePdf(cfg.CheckedBy) + " | APP: " + SafePdf(cfg.ApprovedBy),
                spX + 3, spBot + 44, 2.0, 0);
            Text(c, "PURPOSE: " + SafePdf(cfg.IssuePurpose), spX + 3, spBot + 36, 2.1, 0);
            Text(c, string.Format(CultureInfo.InvariantCulture, "SCALE 1:{0:0} | SHEET {1} | ISO {2}",
                sh.ScaleDenom, SafePdf(cfg.SheetOfSheets), cfg.SheetSize), spX + 3, spBot + 22, 2.3, 0);
            SetFill(c, 0.72, 0.08, 0.08);
            Text(c, SafePdf(cfg.DrawingNumber) + "   REV " + SafePdf(cfg.Revision), spX + 3, spBot + 6, 3.6, 0);

            // Key Plan + North Arrow
            double kpY = spBot + tbH + 38.0;
            double kpH = 62.0;
            SetStroke(c, 0.1, 0.1, 0.1, 0.3);
            Rect(c, spX, spBot + tbH, spW, 38.0);
            SetFill(c, 0.1, 0.1, 0.1);
            Text(c, "REV  DATE        DESCRIPTION                 PREP", spX + 2, spBot + tbH + 32, 2.0, 0);
            double ry = spBot + tbH + 25;
            foreach (var r in cfg.Revisions)
            {
                if (ry < spBot + tbH + 3) break;
                Text(c, string.Format("{0,-4} {1,-11} {2,-25} {3}", SafePdf(r.Rev), SafePdf(r.Date), Trunc(SafePdf(r.Description), 25), SafePdf(r.PreparedBy)),
                    spX + 2, ry, 1.9, 0);
                ry -= 5.5;
            }

            if (cfg.ShowKeyPlan)
            {
                Rect(c, spX, kpY, spW, kpH);
                Text(c, "KEY PLAN & PLANT NORTH", spX + 3, kpY + kpH - 5, 2.4, 0);
                double nCx = spX + spW * 0.78, nCy = kpY + kpH * 0.45, nR = 13.0;
                Circle(c, nCx, nCy, nR);
                Line(c, nCx, nCy - nR, nCx, nCy + nR * 1.25);
                Line(c, nCx, nCy + nR * 1.25, nCx - 4, nCy + nR * 0.45);
                Line(c, nCx, nCy + nR * 1.25, nCx + 4, nCy + nR * 0.45);
                Text(c, "N", nCx - 1.5, nCy + nR + 3, 2.8, 0);
            }

            // General Notes
            double nY = kpY + (cfg.ShowKeyPlan ? kpH : 0);
            if (cfg.ShowLegendAndNotes && spTop - nY > 30)
            {
                Rect(c, spX, nY, spW, spTop - nY);
                double cy = spTop - 6;
                Text(c, "GENERAL NOTES:", spX + 3, cy, 2.5, 0);
                cy -= 6;
                foreach (string note in cfg.GeneralNotes)
                {
                    if (cy < nY + 6) break;
                    Text(c, Trunc(SafePdf(note), 68), spX + 3, cy, 1.8, 0);
                    cy -= 4.4;
                }
            }

            // 2. Plan Grids & Match Lines
            var b = sh.ActiveBounds;
            double x0 = sh.WorldEToPaperX(b.EMin), x1 = sh.WorldEToPaperX(b.EMax);
            double y0 = sh.WorldNToPaperY(b.NMin), y1 = sh.WorldNToPaperY(b.NMax);

            if (cfg.ShowMatchLines)
            {
                SetDash(c, "[6 2 1.5 2] 0 d");
                SetStroke(c, 0.58, 0.12, 0.52, 0.45);
                Rect(c, x0, y0, x1 - x0, y1 - y0);
                SetDash(c, "[] 0 d");
                SetFill(c, 0.58, 0.12, 0.52);
                Text(c, "M.L. N " + Math.Round(b.NMax) + " - " + SafePdf(cfg.MatchLineNorthDwg), 0.5 * (x0 + x1) - 32, y1 + 2.0, 2.3, 0);
                Text(c, "M.L. N " + Math.Round(b.NMin) + " - " + SafePdf(cfg.MatchLineSouthDwg), 0.5 * (x0 + x1) - 32, y0 - 4.0, 2.3, 0);
            }

            if (cfg.ShowStructuralGridBubbles)
            {
                SetDash(c, "[5 2 1 2] 0 d");
                SetStroke(c, 0.55, 0.55, 0.55, 0.22);
                SetFill(c, 0.25, 0.25, 0.25);
                foreach (var g in plan.GridLines)
                {
                    if (g.IsEastWest)
                    {
                        double py = sh.WorldNToPaperY(g.CoordinateMm);
                        Line(c, x0 - 4, py, x1 + 4, py);
                        SetDash(c, "[] 0 d");
                        Circle(c, x0 - 7.5, py, 3.5);
                        Text(c, SafePdf(g.Label), x0 - 8.5, py - 1.2, 2.4, 0);
                        SetDash(c, "[5 2 1 2] 0 d");
                    }
                    else
                    {
                        double px = sh.WorldEToPaperX(g.CoordinateMm);
                        Line(c, px, y0 - 4, px, y1 + 4);
                        SetDash(c, "[] 0 d");
                        Circle(c, px, y1 + 7.5, 3.5);
                        Text(c, SafePdf(g.Label), px - 1.0, y1 + 6.4, 2.4, 0);
                        SetDash(c, "[5 2 1 2] 0 d");
                    }
                }
                SetDash(c, "[] 0 d");
            }

            // 3. Structural Steel
            if (cfg.ShowStructuralSteel)
            {
                SetStroke(c, 0.50, 0.52, 0.56, 0.25);
                foreach (var st in plan.VisibleStructures)
                {
                    if (string.Equals(st.Kind, "COLUMN", StringComparison.OrdinalIgnoreCase))
                    {
                        double cx = sh.WorldEToPaperX(st.Start.E), cy = sh.WorldNToPaperY(st.Start.N);
                        Rect(c, cx - 1.8, cy - 1.8, 3.6, 3.6);
                    }
                    else if (string.Equals(st.Kind, "BEAM", StringComparison.OrdinalIgnoreCase))
                    {
                        Line(c, sh.WorldEToPaperX(st.Start.E), sh.WorldNToPaperY(st.Start.N),
                            sh.WorldEToPaperX(st.End.E), sh.WorldNToPaperY(st.End.N));
                    }
                    else
                    {
                        double rx = sh.WorldEToPaperX(st.BoxMin.E), ry2 = sh.WorldNToPaperY(st.BoxMin.N);
                        Rect(c, rx, ry2, sh.WorldEToPaperX(st.BoxMax.E) - rx, sh.WorldNToPaperY(st.BoxMax.N) - ry2);
                    }
                }
            }

            // 4. Equipment
            if (cfg.ShowEquipmentOutlines)
            {
                SetStroke(c, 0.10, 0.48, 0.24, 0.45);
                foreach (var eq in plan.VisibleEquipment)
                {
                    double cx = sh.WorldEToPaperX(eq.Position.E), cy = sh.WorldNToPaperY(eq.Position.N);
                    if (eq.IsVerticalCylinder && eq.DiameterMm > 50)
                        Circle(c, cx, cy, (eq.DiameterMm * 0.5) / sh.ScaleDenom);
                    else
                    {
                        double rx = sh.WorldEToPaperX(eq.BoxMin.E), ry2 = sh.WorldNToPaperY(eq.BoxMin.N);
                        Rect(c, rx, ry2, Math.Max(3, sh.WorldEToPaperX(eq.BoxMax.E) - rx), Math.Max(3, sh.WorldNToPaperY(eq.BoxMax.N) - ry2));
                    }
                }
            }

            // 5. Piping Runs
            foreach (var p in plan.VisiblePipes)
            {
                double px1 = sh.WorldEToPaperX(p.Start.E), py1 = sh.WorldNToPaperY(p.Start.N);
                double px2 = sh.WorldEToPaperX(p.End.E), py2 = sh.WorldNToPaperY(p.End.N);
                if (p.IsVertical)
                {
                    SetStroke(c, 0.04, 0.32, 0.65, 0.50);
                    Circle(c, px1, py1, Math.Max(1.3, (p.OdMm * 0.5) / sh.ScaleDenom));
                    continue;
                }
                double dx = px2 - px1, dy = py2 - py1, len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 0.2) continue;
                double nx = -dy / len, ny = dx / len;
                bool dbl = cfg.ShouldDrawDoubleLine(p.BoreMm);
                double hOd = Math.Max(1.0, (p.OdMm * 0.5) / sh.ScaleDenom);

                if (dbl)
                {
                    SetStroke(c, 0.04, 0.32, 0.65, 0.48);
                    Line(c, px1 + nx * hOd, py1 + ny * hOd, px2 + nx * hOd, py2 + ny * hOd);
                    Line(c, px1 - nx * hOd, py1 - ny * hOd, px2 - nx * hOd, py2 - ny * hOd);
                    SetDash(c, "[4 1.5 1 1.5] 0 d");
                    SetStroke(c, 0.78, 0.12, 0.12, 0.22);
                    Line(c, px1, py1, px2, py2);
                    SetDash(c, "[] 0 d");
                }
                else
                {
                    SetStroke(c, 0.04, 0.32, 0.65, 0.65);
                    Line(c, px1, py1, px2, py2);
                }

                if (cfg.ShowInsulationEnvelope && p.InsulationThkMm > 5)
                {
                    double hIn = ((p.OdMm * 0.5) + p.InsulationThkMm) / sh.ScaleDenom;
                    SetDash(c, "[2.5 1.8] 0 d");
                    SetStroke(c, 0.85, 0.42, 0.08, 0.22);
                    Line(c, px1 + nx * hIn, py1 + ny * hIn, px2 + nx * hIn, py2 + ny * hIn);
                    Line(c, px1 - nx * hIn, py1 - ny * hIn, px2 - nx * hIn, py2 - ny * hIn);
                    SetDash(c, "[] 0 d");
                }
            }

            // 6. Valves & Supports
            SetStroke(c, 0.78, 0.10, 0.10, 0.40);
            foreach (var comp in plan.VisibleComponents)
            {
                if (!string.Equals(comp.CompType, "VALV", StringComparison.OrdinalIgnoreCase)) continue;
                double vx = sh.WorldEToPaperX(comp.Position.E), vy = sh.WorldNToPaperY(comp.Position.N);
                Line(c, vx - 2.5, vy - 1.8, vx + 2.5, vy + 1.8);
                Line(c, vx - 2.5, vy + 1.8, vx + 2.5, vy - 1.8);
                Line(c, vx - 2.5, vy - 1.8, vx - 2.5, vy + 1.8);
                Line(c, vx + 2.5, vy - 1.8, vx + 2.5, vy + 1.8);
            }

            // 7. Labels & Dimensions
            SetFill(c, 0.08, 0.08, 0.08);
            SetStroke(c, 0.28, 0.28, 0.28, 0.20);
            foreach (var lb in plan.Labels)
            {
                if (lb.HasLeader) Line(c, lb.AnchorX, lb.AnchorY, lb.PaperX, lb.PaperY + 0.8);
                Text(c, SafePdf(lb.Text), lb.PaperX, lb.PaperY, lb.TextHeightMm, lb.AngleDeg);
                if (!string.IsNullOrEmpty(lb.SubText))
                    Text(c, SafePdf(lb.SubText), lb.PaperX, lb.PaperY - lb.TextHeightMm * 1.2, lb.TextHeightMm * 0.85, lb.AngleDeg);
            }

            SetStroke(c, 0.55, 0.35, 0.05, 0.22);
            SetFill(c, 0.48, 0.28, 0.02);
            foreach (var d in plan.Dimensions)
            {
                if (d.IsHorizontal)
                {
                    double dy = d.Y1 + d.DimLineOffsetMm;
                    Line(c, d.X1, d.Y1, d.X1, dy); Line(c, d.X2, d.Y2, d.X2, dy); Line(c, d.X1, dy, d.X2, dy);
                    Text(c, SafePdf(d.Label), 0.5 * (d.X1 + d.X2) - 4, dy + 1.0, 2.0, 0);
                }
                else
                {
                    double dx = d.X1 + d.DimLineOffsetMm;
                    Line(c, d.X1, d.Y1, dx, d.Y1); Line(c, d.X2, d.Y2, dx, d.Y2); Line(c, dx, d.Y1, dx, d.Y2);
                    Text(c, SafePdf(d.Label), dx - 1.2, 0.5 * (d.Y1 + d.Y2) - 3, 2.0, 90);
                }
            }

            // 8. Section A-A Box
            if (cfg.IncludeSectionCutA && sh.HasSectionView)
            {
                SetStroke(c, 0.12, 0.24, 0.65, 0.40);
                Rect(c, sh.SecViewX, sh.SecViewY, sh.SecViewW, sh.SecViewH);
                SetFill(c, 0.12, 0.24, 0.65);
                Text(c, "SECTION A-A", sh.SecViewX + 4, sh.SecViewY + sh.SecViewH - 5.5, 2.8, 0);
            }

            // Assemble valid PDF 1.4 byte stream with xref table
            byte[] streamData = Encoding.ASCII.GetBytes(c.ToString());
            using (var ms = new MemoryStream())
            using (var w = new StreamWriter(ms, Encoding.ASCII))
            {
                w.NewLine = "\n";
                var offsets = new List<long>();
                w.WriteLine("%PDF-1.4");
                w.Flush();

                offsets.Add(ms.Position);
                w.WriteLine("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj"); w.Flush();

                offsets.Add(ms.Position);
                w.WriteLine("2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj"); w.Flush();

                offsets.Add(ms.Position);
                w.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:0.##} {1:0.##}] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >> endobj",
                    sh.SheetW * MmToPt, sh.SheetH * MmToPt));
                w.Flush();

                offsets.Add(ms.Position);
                w.WriteLine("4 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj"); w.Flush();

                offsets.Add(ms.Position);
                w.WriteLine("5 0 obj << /Length " + streamData.Length + " >> stream"); w.Flush();
                ms.Write(streamData, 0, streamData.Length);
                w.WriteLine("\nendstream endobj"); w.Flush();

                long xrefPos = ms.Position;
                w.WriteLine("xref");
                w.WriteLine("0 " + (offsets.Count + 1));
                w.WriteLine("0000000000 65535 f ");
                foreach (long off in offsets)
                    w.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:0000000000} 00000 n ", off));
                w.WriteLine("trailer << /Size " + (offsets.Count + 1) + " /Root 1 0 R >>");
                w.WriteLine("startxref");
                w.WriteLine(xrefPos.ToString(CultureInfo.InvariantCulture));
                w.WriteLine("%%EOF");
                w.Flush();
                return ms.ToArray();
            }
        }

        private static void SetStroke(StringBuilder c, double r, double g, double b, double lwMm)
        {
            c.AppendFormat(CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###} RG {3:0.###} w\n", r, g, b, lwMm * MmToPt);
        }

        private static void SetFill(StringBuilder c, double r, double g, double b)
        {
            c.AppendFormat(CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###} rg\n", r, g, b);
        }

        private static void SetDash(StringBuilder c, string dashCmd)
        {
            c.AppendLine(dashCmd);
        }

        private static void Line(StringBuilder c, double x1, double y1, double x2, double y2)
        {
            c.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} m {2:0.##} {3:0.##} l S\n",
                x1 * MmToPt, y1 * MmToPt, x2 * MmToPt, y2 * MmToPt);
        }

        private static void Rect(StringBuilder c, double x, double y, double w, double h)
        {
            c.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2:0.##} {3:0.##} re S\n",
                x * MmToPt, y * MmToPt, w * MmToPt, h * MmToPt);
        }

        private static void Circle(StringBuilder c, double cx, double cy, double r)
        {
            const double k = 0.55228475;
            double x = cx * MmToPt, y = cy * MmToPt, rr = Math.Max(0.2, r) * MmToPt, kr = k * rr;
            c.AppendFormat(CultureInfo.InvariantCulture,
                "{0:0.##} {1:0.##} m {2:0.##} {3:0.##} {4:0.##} {5:0.##} {6:0.##} {7:0.##} c {8:0.##} {9:0.##} {10:0.##} {11:0.##} {12:0.##} {13:0.##} c {14:0.##} {15:0.##} {16:0.##} {17:0.##} {18:0.##} {19:0.##} c {20:0.##} {21:0.##} {22:0.##} {23:0.##} {0:0.##} {1:0.##} c S\n",
                x + rr, y,
                x + rr, y + kr, x + kr, y + rr, x, y + rr,
                x - kr, y + rr, x - rr, y + kr, x - rr, y,
                x - rr, y - kr, x - kr, y - rr, x, y - rr,
                x + kr, y - rr, x + rr, y - kr);
        }

        private static void Text(StringBuilder c, string txt, double x, double y, double hMm, double angleDeg)
        {
            if (string.IsNullOrEmpty(txt)) return;
            double ptH = Math.Max(3.5, hMm * MmToPt * 1.15);
            double rad = angleDeg * Math.PI / 180.0;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            c.AppendFormat(CultureInfo.InvariantCulture,
                "BT /F1 {0:0.##} Tf {1:0.####} {2:0.####} {3:0.####} {4:0.####} {5:0.##} {6:0.##} Tm ({7}) Tj ET\n",
                ptH, cos, sin, -sin, cos, x * MmToPt, y * MmToPt, EscPdf(txt));
        }

        private static string SafePdf(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
                sb.Append((ch >= 32 && ch <= 126) ? ch : ' ');
            return sb.ToString().Trim();
        }

        private static string EscPdf(string s)
        {
            return s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }

        private static string Trunc(string s, int max)
        {
            return (s != null && s.Length > max) ? s.Substring(0, max) : (s ?? "");
        }
    }
}
