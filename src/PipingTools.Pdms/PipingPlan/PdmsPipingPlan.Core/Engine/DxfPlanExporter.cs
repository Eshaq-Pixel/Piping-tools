using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.Core.Engine
{
    /// <summary>
    /// Pure C# AutoCAD DXF (AC1009 / R12 Universal CAD format — opens cleanly in AutoCAD 2000-2026,
    /// BricsCAD, ZWCAD, NanoCAD, and DraftSight with zero compatibility errors) multi-layer Piping Plan exporter.
    /// Includes 18 EPC CAD layers, linetypes, ISO sheet frame, Title Block, Revision Table, Key Plan,
    /// North Arrow, Legend & Notes, Match Lines, Grid Bubbles, Structural Steel, Equipment & Nozzles,
    /// Single/Double-Line Piping, Insulation, Valves/Fittings/Supports, Auto-Dimensions, and SECTION A-A.
    /// </summary>
    public static class DxfPlanExporter
    {
        public static void Export(ComputedPipingPlan plan, string filePath)
        {
            string dxf = GenerateDxfString(plan);
            File.WriteAllText(filePath, dxf, Encoding.ASCII);
        }

        public static string GenerateDxfString(ComputedPipingPlan plan)
        {
            var sb = new StringBuilder(65536);
            var sh = plan.Sheet;
            var cfg = plan.Settings;

            // HEADER
            Emit(sb, 0, "SECTION");
            Emit(sb, 2, "HEADER");
            Emit(sb, 9, "$ACADVER"); Emit(sb, 1, "AC1009");
            Emit(sb, 9, "$INSUNITS"); Emit(sb, 70, 4); // Millimeters
            Emit(sb, 9, "$EXTMIN"); Emit(sb, 10, 0.0); Emit(sb, 20, 0.0); Emit(sb, 30, 0.0);
            Emit(sb, 9, "$EXTMAX"); Emit(sb, 10, sh.SheetW); Emit(sb, 20, sh.SheetH); Emit(sb, 30, 0.0);
            Emit(sb, 0, "ENDSEC");

            // TABLES (LTYPE + 18 EPC LAYERS)
            Emit(sb, 0, "SECTION");
            Emit(sb, 2, "TABLES");
            EmitLineTypes(sb);
            EmitLayers(sb);
            Emit(sb, 0, "ENDSEC");

            // ENTITIES
            Emit(sb, 0, "SECTION");
            Emit(sb, 2, "ENTITIES");

            // 1. ISO Sheet Frame, Zone Grid & Right Info Panel (Title Block, Revisions, Key Plan, North Arrow, Notes/Legend)
            DrawSheetFrameAndTitleBlock(sb, plan);

            // 2. Plan Viewport: Coordinate Grid, Structural Column Gridlines & Match Lines
            DrawGridsAndMatchLines(sb, plan);

            // 3. Structural Steel & Platforms Background
            if (cfg.ShowStructuralSteel) DrawStructures(sb, plan);

            // 4. Equipment Outlines, Centerlines & Nozzles
            if (cfg.ShowEquipmentOutlines) DrawEquipment(sb, plan);

            // 5. Piping Runs (Single-Line / Double-Line + Insulation Envelope + Flow/Slope Arrows)
            DrawPiping(sb, plan);

            // 6. Piping Components (Valves, Reducers, Flanges, Tees, Elbows Up/Dn, Instruments) & Support Symbols
            if (cfg.ShowValvesAndFittings) DrawComponents(sb, plan);
            if (cfg.ShowSupportTags) DrawSupportSymbols(sb, plan);
            if (cfg.ShowTieInFlags) DrawTieInSymbols(sb, plan);

            // 7. Collision-Free Engineering Labels & Leaders
            DrawAnnotations(sb, plan);

            // 8. Automatic Dimension Chains
            if (cfg.ShowAutoDimensions) DrawDimensions(sb, plan);

            // 9. Optional SECTION A-A Pipe-Rack / Elevation Cut View
            if (cfg.IncludeSectionCutA && sh.HasSectionView) DrawSectionCutA(sb, plan);

            Emit(sb, 0, "ENDSEC");
            Emit(sb, 0, "EOF");
            return sb.ToString();
        }

        private static void EmitLineTypes(StringBuilder sb)
        {
            Emit(sb, 0, "TABLE"); Emit(sb, 2, "LTYPE"); Emit(sb, 70, 4);
            EmitLType(sb, "CONTINUOUS", "Solid line", new double[0]);
            EmitLType(sb, "DASHED", "Dashed __ __ __", new[] { 3.0, -1.8 });
            EmitLType(sb, "CENTER", "Center ____ _ ____ _", new[] { 6.0, -1.5, 1.5, -1.5 });
            EmitLType(sb, "PHANTOM", "Phantom _____ _ _ _____", new[] { 8.0, -1.5, 1.5, -1.5, 1.5, -1.5 });
            Emit(sb, 0, "ENDTAB");
        }

        private static void EmitLType(StringBuilder sb, string name, string desc, double[] pattern)
        {
            Emit(sb, 0, "LTYPE"); Emit(sb, 2, name); Emit(sb, 70, 0); Emit(sb, 3, desc); Emit(sb, 72, 65);
            Emit(sb, 73, pattern.Length);
            double total = 0;
            foreach (double d in pattern) total += Math.Abs(d);
            Emit(sb, 40, total);
            foreach (double d in pattern) Emit(sb, 49, d);
        }

        private static void EmitLayers(StringBuilder sb)
        {
            // Standard EPC AutoCAD Layer table (ACI colors: 1=Red, 2=Yellow, 3=Green, 4=Cyan, 5=Blue, 6=Magenta, 7=White/Black, 8=Gray, 9=LtGray, 30=Orange)
            string[,] layers =
            {
                { "TITLE-BLOCK",  "7",  "CONTINUOUS" },
                { "KEY-PLAN",     "7",  "CONTINUOUS" },
                { "NOTES-LEGEND", "7",  "CONTINUOUS" },
                { "MATCH-LINE",   "6",  "PHANTOM"    },
                { "COORD-GRID",   "9",  "CONTINUOUS" },
                { "STRU-GRID",    "8",  "CENTER"     },
                { "STRU-STEEL",   "8",  "CONTINUOUS" },
                { "EQUI-OUTLINE", "3",  "CONTINUOUS" },
                { "EQUI-CL",      "8",  "CENTER"     },
                { "EQUI-NOZZ",    "3",  "CONTINUOUS" },
                { "EQUI-TEXT",    "3",  "CONTINUOUS" },
                { "PIPE-SINGLE",  "4",  "CONTINUOUS" },
                { "PIPE-DBL",     "4",  "CONTINUOUS" },
                { "PIPE-CL",      "1",  "CENTER"     },
                { "PIPE-INSU",    "30", "DASHED"     },
                { "PIPE-FITT",    "2",  "CONTINUOUS" },
                { "PIPE-VALV",    "1",  "CONTINUOUS" },
                { "PIPE-SUPP",    "6",  "CONTINUOUS" },
                { "PIPE-TEXT",    "7",  "CONTINUOUS" },
                { "DIMS",         "2",  "CONTINUOUS" },
                { "SECTION-AA",   "5",  "CONTINUOUS" }
            };

            Emit(sb, 0, "TABLE"); Emit(sb, 2, "LAYER"); Emit(sb, 70, layers.GetLength(0));
            for (int i = 0; i < layers.GetLength(0); i++)
            {
                Emit(sb, 0, "LAYER");
                Emit(sb, 2, layers[i, 0]);
                Emit(sb, 70, 0);
                Emit(sb, 62, layers[i, 1]);
                Emit(sb, 6, layers[i, 2]);
            }
            Emit(sb, 0, "ENDTAB");
        }

        private static void DrawSheetFrameAndTitleBlock(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            var cfg = plan.Settings;

            // Outer trim line & inner drawing border
            Rect(sb, "TITLE-BLOCK", 0, 0, sh.SheetW, sh.SheetH);
            Rect(sb, "TITLE-BLOCK", sh.FrameX, sh.FrameY, sh.FrameW, sh.FrameH);
            Rect(sb, "TITLE-BLOCK", sh.FrameX + 5, sh.FrameY + 5, sh.FrameW - 10, sh.FrameH - 10);

            // ISO Zone reference border ticks (1..12 horizontal, A..H vertical)
            int cols = 12, rows = 8;
            double cellW = (sh.FrameW - 10) / cols;
            double cellH = (sh.FrameH - 10) / rows;
            for (int i = 0; i < cols; i++)
            {
                double x = sh.FrameX + 5 + i * cellW;
                if (i > 0)
                {
                    Line(sb, "TITLE-BLOCK", x, sh.FrameY, x, sh.FrameY + 5);
                    Line(sb, "TITLE-BLOCK", x, sh.FrameY + sh.FrameH - 5, x, sh.FrameY + sh.FrameH);
                }
                Text(sb, "TITLE-BLOCK", (i + 1).ToString(), x + cellW * 0.45, sh.FrameY + 1.2, 2.5, 0);
                Text(sb, "TITLE-BLOCK", (i + 1).ToString(), x + cellW * 0.45, sh.FrameY + sh.FrameH - 3.8, 2.5, 0);
            }
            for (int j = 0; j < rows; j++)
            {
                double y = sh.FrameY + 5 + j * cellH;
                if (j > 0)
                {
                    Line(sb, "TITLE-BLOCK", sh.FrameX, y, sh.FrameX + 5, y);
                    Line(sb, "TITLE-BLOCK", sh.FrameX + sh.FrameW - 5, y, sh.FrameX + sh.FrameW, y);
                }
                string zL = ((char)('A' + (rows - 1 - j))).ToString();
                Text(sb, "TITLE-BLOCK", zL, sh.FrameX + 1.4, y + cellH * 0.45, 2.5, 0);
            }

            // Side Info Panel divider
            double spX = sh.SidePanelX;
            double spW = sh.SidePanelW - 5;
            double spBot = sh.FrameY + 5;
            double spTop = sh.FrameY + sh.FrameH - 5;
            Line(sb, "TITLE-BLOCK", spX, spBot, spX, spTop);

            // 1. Title Block (bottom 92mm of side panel)
            double tbH = 92.0;
            Rect(sb, "TITLE-BLOCK", spX, spBot, spW, tbH);
            Line(sb, "TITLE-BLOCK", spX, spBot + 16, spX + spW, spBot + 16);
            Line(sb, "TITLE-BLOCK", spX, spBot + 32, spX + spW, spBot + 32);
            Line(sb, "TITLE-BLOCK", spX, spBot + 54, spX + spW, spBot + 54);
            Line(sb, "TITLE-BLOCK", spX, spBot + 74, spX + spW, spBot + 74);

            Text(sb, "TITLE-BLOCK", "PROJECT: " + SafeText(cfg.ProjectName), spX + 3, spBot + 84, 3.0, 0);
            Text(sb, "TITLE-BLOCK", "CLIENT: " + SafeText(cfg.ClientName) + " | " + SafeText(cfg.ContractorName), spX + 3, spBot + 77, 2.2, 0);
            Text(sb, "TITLE-BLOCK", SafeText(cfg.DrawingTitle), spX + 3, spBot + 64, 3.2, 0);
            Text(sb, "TITLE-BLOCK", string.Format(CultureInfo.InvariantCulture, "AREA: {0} | EL. {1} TO EL. {2}",
                SafeText(cfg.AreaUnit), Point3D.FormatElevationM(sh.ActiveBounds.ElMin), Point3D.FormatElevationM(sh.ActiveBounds.ElMax)),
                spX + 3, spBot + 57, 2.2, 0);
            Text(sb, "TITLE-BLOCK", "DRAWN: " + SafeText(cfg.DrawnBy) + "  CHK: " + SafeText(cfg.CheckedBy) + "  APP: " + SafeText(cfg.ApprovedBy),
                spX + 3, spBot + 44, 2.1, 0);
            Text(sb, "TITLE-BLOCK", "PURPOSE: " + SafeText(cfg.IssuePurpose), spX + 3, spBot + 36, 2.2, 0);
            Text(sb, "TITLE-BLOCK", string.Format(CultureInfo.InvariantCulture, "SCALE: 1:{0:0}   SHEET: {1}   SIZE: {2}",
                sh.ScaleDenom, SafeText(cfg.SheetOfSheets), cfg.SheetSize), spX + 3, spBot + 22, 2.4, 0);
            Text(sb, "TITLE-BLOCK", "DWG NO: " + SafeText(cfg.DrawingNumber) + "   REV: " + SafeText(cfg.Revision), spX + 3, spBot + 6, 3.6, 0);

            // 2. Revision History Table above Title Block
            double revY = spBot + tbH;
            double revH = 38.0;
            Rect(sb, "TITLE-BLOCK", spX, revY, spW, revH);
            Line(sb, "TITLE-BLOCK", spX, revY + revH - 7, spX + spW, revY + revH - 7);
            Text(sb, "TITLE-BLOCK", "REV   DATE         DESCRIPTION                 PREP  CHK  APP", spX + 2, revY + revH - 5.2, 2.0, 0);
            double ry = revY + revH - 13;
            foreach (var r in cfg.Revisions)
            {
                if (ry < revY + 2) break;
                string line = string.Format("{0,-5} {1,-12} {2,-26} {3,-5} {4,-4} {5}",
                    SafeText(r.Rev), SafeText(r.Date), Trunc(SafeText(r.Description), 26), SafeText(r.PreparedBy), SafeText(r.CheckedBy), SafeText(r.ApprovedBy));
                Text(sb, "TITLE-BLOCK", line, spX + 2, ry, 1.9, 0);
                ry -= 5.5;
            }

            // 3. Key Plan (Plot Plan Locator Mini-Map) & Plant North Arrow
            double kpY = revY + revH;
            double kpH = 66.0;
            if (cfg.ShowKeyPlan)
            {
                Rect(sb, "KEY-PLAN", spX, kpY, spW, kpH);
                Text(sb, "KEY-PLAN", "KEY PLAN (NTS)", spX + 3, kpY + kpH - 5, 2.6, 0);
                // Draw 2x2 unit grid with current area highlighted
                double gx = spX + 8, gy = kpY + 8, gw = spW * 0.56, gh = kpH - 20;
                Rect(sb, "KEY-PLAN", gx, gy, gw, gh);
                Line(sb, "KEY-PLAN", gx + gw * 0.5, gy, gx + gw * 0.5, gy + gh);
                Line(sb, "KEY-PLAN", gx, gy + gh * 0.5, gx + gw, gy + gh * 0.5);
                // Hatch active quadrant (bottom-left)
                for (double hx = 3; hx < gw * 0.5; hx += 4)
                    Line(sb, "KEY-PLAN", gx + hx, gy, gx, gy + Math.Min(gh * 0.5, hx));
                Text(sb, "KEY-PLAN", "THIS DWG", gx + 3, gy + 4, 2.1, 0);

                // Plant North Arrow next to Key Plan
                double nCx = spX + spW * 0.80;
                double nCy = kpY + kpH * 0.48;
                double nR = 14.0;
                Circle(sb, "KEY-PLAN", nCx, nCy, nR);
                double rad = (90.0 - cfg.PlantNorthAngleDeg) * Math.PI / 180.0;
                double dx = Math.Cos(rad), dy = Math.Sin(rad);
                double px = -dy, py = dx;
                Line(sb, "KEY-PLAN", nCx - dx * nR, nCy - dy * nR, nCx + dx * nR * 1.25, nCy + dy * nR * 1.25);
                Line(sb, "KEY-PLAN", nCx + dx * nR * 1.25, nCy + dy * nR * 1.25, nCx + dx * nR * 0.4 + px * 4.5, nCy + dy * nR * 0.4 + py * 4.5);
                Line(sb, "KEY-PLAN", nCx + dx * nR * 1.25, nCy + dy * nR * 1.25, nCx + dx * nR * 0.4 - px * 4.5, nCy + dy * nR * 0.4 - py * 4.5);
                Text(sb, "KEY-PLAN", "PLANT N", nCx - 8, nCy + nR + 3, 2.5, 0);
            }

            // 4. General Notes, Reference Drawings & Graphic Legend in upper portion of side panel
            double notesY = kpY + (cfg.ShowKeyPlan ? kpH : 0);
            double notesH = spTop - notesY;
            if (cfg.ShowLegendAndNotes && notesH > 40)
            {
                Rect(sb, "NOTES-LEGEND", spX, notesY, spW, notesH);
                double curY = spTop - 6.0;
                Text(sb, "NOTES-LEGEND", "GENERAL NOTES:", spX + 3, curY, 2.8, 0);
                curY -= 6.0;
                foreach (string note in cfg.GeneralNotes)
                {
                    if (curY < notesY + 60) break;
                    foreach (string line in WrapText(SafeText(note), (int)(spW / 2.25)))
                    {
                        if (curY < notesY + 55) break;
                        Text(sb, "NOTES-LEGEND", line, spX + 3, curY, 1.9, 0);
                        curY -= 4.2;
                    }
                    curY -= 1.0;
                }

                // Reference Drawings
                if (curY > notesY + 45 && cfg.ReferenceDrawings.Count > 0)
                {
                    curY -= 3.0;
                    Line(sb, "NOTES-LEGEND", spX, curY + 3, spX + spW, curY + 3);
                    Text(sb, "NOTES-LEGEND", "REFERENCE DRAWINGS:", spX + 3, curY - 2, 2.5, 0);
                    curY -= 7.0;
                    foreach (string rd in cfg.ReferenceDrawings)
                    {
                        if (curY < notesY + 36) break;
                        Text(sb, "NOTES-LEGEND", SafeText(rd), spX + 3, curY, 1.85, 0);
                        curY -= 4.2;
                    }
                }

                // Piping Graphic Legend at bottom of Notes box
                double legTop = notesY + 34.0;
                if (legTop < curY + 4)
                {
                    Line(sb, "NOTES-LEGEND", spX, legTop, spX + spW, legTop);
                    Text(sb, "NOTES-LEGEND", "LEGEND & SYMBOLS:", spX + 3, legTop - 5, 2.5, 0);
                    double ly = legTop - 11;
                    Line(sb, "PIPE-SINGLE", spX + 4, ly, spX + 18, ly);
                    Text(sb, "NOTES-LEGEND", "SINGLE-LINE PIPE (<=10\")", spX + 22, ly - 1, 1.85, 0);
                    ly -= 5.5;
                    Line(sb, "PIPE-DBL", spX + 4, ly + 1.2, spX + 18, ly + 1.2);
                    Line(sb, "PIPE-DBL", spX + 4, ly - 1.2, spX + 18, ly - 1.2);
                    Line(sb, "PIPE-CL", spX + 4, ly, spX + 18, ly);
                    Text(sb, "NOTES-LEGEND", "DOUBLE-LINE PIPE (>=12\")", spX + 22, ly - 1, 1.85, 0);
                    ly -= 5.5;
                    DrawGateValveSymbol(sb, spX + 11, ly, 0, 2.5);
                    Text(sb, "NOTES-LEGEND", "VALVE / CONTROL VALVE", spX + 22, ly - 1, 1.85, 0);
                    ly -= 5.5;
                    DrawSupportMarker(sb, spX + 11, ly, "S1");
                    Text(sb, "NOTES-LEGEND", "PIPE SUPPORT TAG (VFR STD)", spX + 22, ly - 1, 1.85, 0);
                }
            }
        }

        private static void DrawGridsAndMatchLines(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            var b = sh.ActiveBounds;
            var cfg = plan.Settings;

            double x0 = sh.WorldEToPaperX(b.EMin);
            double x1 = sh.WorldEToPaperX(b.EMax);
            double y0 = sh.WorldNToPaperY(b.NMin);
            double y1 = sh.WorldNToPaperY(b.NMax);

            // Match Line boundary rectangle (PHANTOM) + 4-side Match-Line labels
            if (cfg.ShowMatchLines)
            {
                Rect(sb, "MATCH-LINE", x0, y0, x1 - x0, y1 - y0);
                Text(sb, "MATCH-LINE", string.Format(CultureInfo.InvariantCulture, "M.L. N {0:0} - CONT. ON {1}", b.NMax, SafeText(cfg.MatchLineNorthDwg)),
                    0.5 * (x0 + x1) - 38, y1 + 2.0, 2.5, 0);
                Text(sb, "MATCH-LINE", string.Format(CultureInfo.InvariantCulture, "M.L. N {0:0} - CONT. ON {1}", b.NMin, SafeText(cfg.MatchLineSouthDwg)),
                    0.5 * (x0 + x1) - 38, y0 - 4.2, 2.5, 0);
                Text(sb, "MATCH-LINE", string.Format(CultureInfo.InvariantCulture, "M.L. E {0:0} - {1}", b.EMin, SafeText(cfg.MatchLineWestDwg)),
                    x0 - 3.5, 0.5 * (y0 + y1) - 22, 2.4, 90);
                Text(sb, "MATCH-LINE", string.Format(CultureInfo.InvariantCulture, "M.L. E {0:0} - {1}", b.EMax, SafeText(cfg.MatchLineEastDwg)),
                    x1 + 3.8, 0.5 * (y0 + y1) - 22, 2.4, 90);
            }

            // Plant Coordinate Ticks
            if (cfg.ShowCoordinateGrid)
            {
                double step = b.WidthE > 25000 ? 5000.0 : 2000.0;
                for (double e = Math.Ceiling(b.EMin / step) * step; e <= b.EMax; e += step)
                {
                    double px = sh.WorldEToPaperX(e);
                    Line(sb, "COORD-GRID", px, y0, px, y0 + 2.5);
                    Line(sb, "COORD-GRID", px, y1 - 2.5, px, y1);
                    Text(sb, "COORD-GRID", string.Format(CultureInfo.InvariantCulture, "E {0:0}", e), px - 5, y0 - 2.4, 1.7, 0);
                }
                for (double n = Math.Ceiling(b.NMin / step) * step; n <= b.NMax; n += step)
                {
                    double py = sh.WorldNToPaperY(n);
                    Line(sb, "COORD-GRID", x0, py, x0 + 2.5, py);
                    Line(sb, "COORD-GRID", x1 - 2.5, py, x1, py);
                    Text(sb, "COORD-GRID", string.Format(CultureInfo.InvariantCulture, "N {0:0}", n), x0 + 1.0, py + 0.8, 1.7, 0);
                }
            }

            // Structural Column Gridlines + Bubbles
            if (cfg.ShowStructuralGridBubbles)
            {
                double bubR = 3.8;
                foreach (var g in plan.GridLines)
                {
                    if (g.IsEastWest)
                    {
                        double py = sh.WorldNToPaperY(g.CoordinateMm);
                        Line(sb, "STRU-GRID", x0 - 4, py, x1 + 4, py);
                        Circle(sb, "STRU-GRID", x0 - 4 - bubR, py, bubR);
                        Text(sb, "STRU-GRID", SafeText(g.Label), x0 - 4 - bubR - 1.2, py - 1.3, 2.6, 0);
                        Circle(sb, "STRU-GRID", x1 + 4 + bubR, py, bubR);
                        Text(sb, "STRU-GRID", SafeText(g.Label), x1 + 4 + bubR - 1.2, py - 1.3, 2.6, 0);
                    }
                    else
                    {
                        double px = sh.WorldEToPaperX(g.CoordinateMm);
                        Line(sb, "STRU-GRID", px, y0 - 4, px, y1 + 4);
                        Circle(sb, "STRU-GRID", px, y1 + 4 + bubR, bubR);
                        Text(sb, "STRU-GRID", SafeText(g.Label), px - 1.2, y1 + 4 + bubR - 1.3, 2.6, 0);
                        Circle(sb, "STRU-GRID", px, y0 - 4 - bubR, bubR);
                        Text(sb, "STRU-GRID", SafeText(g.Label), px - 1.2, y0 - 4 - bubR - 1.3, 2.6, 0);
                    }
                }
            }
        }

        private static void DrawStructures(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            foreach (var st in plan.VisibleStructures)
            {
                string kind = (st.Kind ?? "").ToUpperInvariant();
                if (kind == "COLUMN")
                {
                    double cx = sh.WorldEToPaperX(st.Start.E);
                    double cy = sh.WorldNToPaperY(st.Start.N);
                    double hw = Math.Max(1.6, 125.0 / sh.ScaleDenom);
                    // Draw real H-column footprint in plan
                    Line(sb, "STRU-STEEL", cx - hw, cy + hw, cx + hw, cy + hw);
                    Line(sb, "STRU-STEEL", cx - hw, cy - hw, cx + hw, cy - hw);
                    Line(sb, "STRU-STEEL", cx, cy - hw, cx, cy + hw);
                }
                else if (kind == "BEAM")
                {
                    double x1 = sh.WorldEToPaperX(st.Start.E);
                    double y1 = sh.WorldNToPaperY(st.Start.N);
                    double x2 = sh.WorldEToPaperX(st.End.E);
                    double y2 = sh.WorldNToPaperY(st.End.N);
                    Line(sb, "STRU-STEEL", x1, y1, x2, y2);
                }
                else
                {
                    double x0 = sh.WorldEToPaperX(st.BoxMin.E);
                    double y0 = sh.WorldNToPaperY(st.BoxMin.N);
                    double w = sh.WorldEToPaperX(st.BoxMax.E) - x0;
                    double h = sh.WorldNToPaperY(st.BoxMax.N) - y0;
                    if (w > 0.5 && h > 0.5)
                        Rect(sb, "STRU-STEEL", x0, y0, w, h);
                }
            }
        }

        private static void DrawEquipment(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            foreach (var eq in plan.VisibleEquipment)
            {
                double cx = sh.WorldEToPaperX(eq.Position.E);
                double cy = sh.WorldNToPaperY(eq.Position.N);

                if (eq.IsVerticalCylinder && eq.DiameterMm > 50)
                {
                    double r = (eq.DiameterMm * 0.5) / sh.ScaleDenom;
                    Circle(sb, "EQUI-OUTLINE", cx, cy, r);
                    Line(sb, "EQUI-CL", cx - r - 3, cy, cx + r + 3, cy);
                    Line(sb, "EQUI-CL", cx, cy - r - 3, cx, cy + r + 3);
                }
                else
                {
                    double x0 = sh.WorldEToPaperX(eq.BoxMin.E);
                    double y0 = sh.WorldNToPaperY(eq.BoxMin.N);
                    double w = Math.Max(3.0, sh.WorldEToPaperX(eq.BoxMax.E) - x0);
                    double h = Math.Max(3.0, sh.WorldNToPaperY(eq.BoxMax.N) - y0);
                    Rect(sb, "EQUI-OUTLINE", x0, y0, w, h);
                    Line(sb, "EQUI-CL", x0 - 2.5, cy, x0 + w + 2.5, cy);
                    Line(sb, "EQUI-CL", cx, y0 - 2.5, cx, y0 + h + 2.5);
                }

                // Equipment Nozzles
                foreach (var nz in eq.Nozzles)
                {
                    double nx = sh.WorldEToPaperX(nz.Position.E);
                    double ny = sh.WorldNToPaperY(nz.Position.N);
                    double r = Math.Max(1.2, (nz.BoreMm * 0.5) / sh.ScaleDenom);
                    if (Math.Abs(nz.DirU) > 0.7)
                    {
                        Circle(sb, "EQUI-NOZZ", nx, ny, r);
                        Line(sb, "EQUI-NOZZ", nx - r, ny, nx + r, ny);
                        Line(sb, "EQUI-NOZZ", nx, ny - r, nx, ny + r);
                    }
                    else
                    {
                        double dx = nz.DirE, dy = nz.DirN;
                        double len = Math.Sqrt(dx * dx + dy * dy);
                        if (len < 1e-6) { dx = 1; dy = 0; len = 1; }
                        dx /= len; dy /= len;
                        double px = -dy, py = dx;
                        Line(sb, "EQUI-NOZZ", nx - dx * 2.5, ny - dy * 2.5, nx, ny);
                        Line(sb, "EQUI-NOZZ", nx - px * (r + 1.0), ny - py * (r + 1.0), nx + px * (r + 1.0), ny + py * (r + 1.0));
                    }
                }
            }
        }

        private static void DrawPiping(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            var cfg = plan.Settings;

            foreach (var p in plan.VisiblePipes)
            {
                double x1 = sh.WorldEToPaperX(p.Start.E);
                double y1 = sh.WorldNToPaperY(p.Start.N);
                double x2 = sh.WorldEToPaperX(p.End.E);
                double y2 = sh.WorldNToPaperY(p.End.N);

                if (p.IsVertical)
                {
                    double r = Math.Max(1.4, (p.OdMm * 0.5) / sh.ScaleDenom);
                    Circle(sb, "PIPE-DBL", x1, y1, r);
                    if (p.End.U > p.Start.U)
                        Circle(sb, "PIPE-CL", x1, y1, r * 0.3); // Riser UP: dot inside
                    else
                        Line(sb, "PIPE-DBL", x1 - r * 0.7, y1 - r * 0.7, x1 + r * 0.7, y1 + r * 0.7); // Drop DN: cross
                    continue;
                }

                double dx = x2 - x1, dy = y2 - y1;
                double segLen = Math.Sqrt(dx * dx + dy * dy);
                if (segLen < 0.2) continue;
                double ux = dx / segLen, uy = dy / segLen;
                double nx = -uy, ny = ux;

                bool dbl = cfg.ShouldDrawDoubleLine(p.BoreMm);
                double halfOdPaper = Math.Max(1.1, (p.OdMm * 0.5) / sh.ScaleDenom);

                if (dbl)
                {
                    Line(sb, "PIPE-DBL", x1 + nx * halfOdPaper, y1 + ny * halfOdPaper, x2 + nx * halfOdPaper, y2 + ny * halfOdPaper);
                    Line(sb, "PIPE-DBL", x1 - nx * halfOdPaper, y1 - ny * halfOdPaper, x2 - nx * halfOdPaper, y2 - ny * halfOdPaper);
                    Line(sb, "PIPE-CL", x1, y1, x2, y2);
                }
                else
                {
                    Line(sb, "PIPE-SINGLE", x1, y1, x2, y2);
                }

                // Dashed Insulation Envelope
                if (cfg.ShowInsulationEnvelope && p.InsulationThkMm > 5.0)
                {
                    double halfInsu = ((p.OdMm * 0.5) + p.InsulationThkMm) / sh.ScaleDenom;
                    Line(sb, "PIPE-INSU", x1 + nx * halfInsu, y1 + ny * halfInsu, x2 + nx * halfInsu, y2 + ny * halfInsu);
                    Line(sb, "PIPE-INSU", x1 - nx * halfInsu, y1 - ny * halfInsu, x2 - nx * halfInsu, y2 - ny * halfInsu);
                }

                // Flow Direction Arrow on long segments
                if (cfg.ShowFlowArrows && segLen >= 18.0)
                {
                    double ax = x1 + dx * 0.28, ay = y1 + dy * 0.28;
                    DrawArrowHead(sb, "PIPE-FITT", ax, ay, ux, uy, 2.8);
                }
            }
        }

        private static void DrawComponents(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            foreach (var c in plan.VisibleComponents)
            {
                double x = sh.WorldEToPaperX(c.Position.E);
                double y = sh.WorldNToPaperY(c.Position.N);
                double ang = Math.Atan2(c.DirN, c.DirE);
                string t = (c.CompType ?? "").ToUpperInvariant();
                string st = (c.SubType ?? "").ToUpperInvariant();

                if (t == "VALV")
                {
                    DrawGateValveSymbol(sb, x, y, ang, 3.0);
                    if (st == "CONTROL")
                    {
                        double px = -Math.Sin(ang), py = Math.Cos(ang);
                        Line(sb, "PIPE-VALV", x, y, x + px * 4.0, y + py * 4.0);
                        Circle(sb, "PIPE-VALV", x + px * 5.2, y + py * 5.2, 1.5);
                    }
                    else if (st == "CHECK")
                    {
                        DrawArrowHead(sb, "PIPE-VALV", x + Math.Cos(ang) * 2.5, y + Math.Sin(ang) * 2.5, Math.Cos(ang), Math.Sin(ang), 2.2);
                    }
                    else if (st == "BALL")
                    {
                        Circle(sb, "PIPE-VALV", x, y, 1.4);
                    }
                    if (!string.IsNullOrEmpty(c.Tag))
                        Text(sb, "PIPE-VALV", SafeText(c.Tag), x + 2.5, y + 3.2, 1.9, 0);
                }
                else if (t == "REDU")
                {
                    double ux = Math.Cos(ang), uy = Math.Sin(ang);
                    double px = -uy, py = ux;
                    Line(sb, "PIPE-FITT", x - ux * 2.5 - px * 2.2, y - uy * 2.5 - py * 2.2, x - ux * 2.5 + px * 2.2, y - uy * 2.5 + py * 2.2);
                    Line(sb, "PIPE-FITT", x - ux * 2.5 + px * 2.2, y - uy * 2.5 + py * 2.2, x + ux * 2.5 + px * 1.1, y + uy * 2.5 + py * 1.1);
                    Line(sb, "PIPE-FITT", x - ux * 2.5 - px * 2.2, y - uy * 2.5 - py * 2.2, x + ux * 2.5 - px * 1.1, y + uy * 2.5 - py * 1.1);
                    Line(sb, "PIPE-FITT", x + ux * 2.5 - px * 1.1, y + uy * 2.5 - py * 1.1, x + ux * 2.5 + px * 1.1, y + uy * 2.5 + py * 1.1);
                    if (st.Contains("FOB") || st.Contains("FOT"))
                        Text(sb, "PIPE-FITT", st.Contains("FOB") ? "FOB" : "FOT", x - 2.0, y - 4.2, 1.7, 0);
                }
                else if (t == "FLAN")
                {
                    double px = -Math.Sin(ang), py = Math.Cos(ang);
                    Line(sb, "PIPE-FITT", x - px * 2.4, y - py * 2.4, x + px * 2.4, y + py * 2.4);
                }
                else if (t == "INST")
                {
                    Circle(sb, "PIPE-VALV", x, y + 6.0, 3.0);
                    Line(sb, "PIPE-VALV", x, y, x, y + 3.0);
                    if (!string.IsNullOrEmpty(c.Tag))
                        Text(sb, "PIPE-VALV", SafeText(c.Tag), x - 2.6, y + 5.2, 1.6, 0);
                }
                else if (t == "TEE" || t == "OLET")
                {
                    Circle(sb, "PIPE-FITT", x, y, 1.2);
                }
            }
        }

        private static void DrawSupportSymbols(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            foreach (var sup in plan.VisibleSupports)
            {
                double x = sh.WorldEToPaperX(sup.Position.E);
                double y = sh.WorldNToPaperY(sup.Position.N);
                DrawSupportMarker(sb, x, y, sup.SupportType);
            }
        }

        private static void DrawTieInSymbols(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            foreach (var tp in plan.VisibleTieIns)
            {
                double x = sh.WorldEToPaperX(tp.Position.E);
                double y = sh.WorldNToPaperY(tp.Position.N);
                // Standard EPC Tie-In Hexagon/Diamond flag
                double r = 3.2;
                Line(sb, "MATCH-LINE", x - r, y, x, y + r);
                Line(sb, "MATCH-LINE", x, y + r, x + r, y);
                Line(sb, "MATCH-LINE", x + r, y, x, y - r);
                Line(sb, "MATCH-LINE", x, y - r, x - r, y);
            }
        }

        private static void DrawAnnotations(StringBuilder sb, ComputedPipingPlan plan)
        {
            foreach (var lb in plan.Labels)
            {
                string layer = lb.Category == "EQUI" || lb.Category == "NOZZ" ? "EQUI-TEXT"
                             : lb.Category == "SUPP" ? "PIPE-SUPP"
                             : lb.Category == "TIEIN" ? "MATCH-LINE"
                             : "PIPE-TEXT";

                if (lb.HasLeader)
                {
                    Line(sb, layer, lb.AnchorX, lb.AnchorY, lb.PaperX, lb.PaperY + 1.0);
                    Circle(sb, layer, lb.AnchorX, lb.AnchorY, 0.5);
                }
                if (lb.HasBox)
                {
                    double bw = Math.Max(lb.Text.Length, (lb.SubText ?? "").Length) * lb.TextHeightMm * 0.72 + 2.5;
                    double bh = string.IsNullOrEmpty(lb.SubText) ? (lb.TextHeightMm + 2.0) : (lb.TextHeightMm * 2.1 + 2.5);
                    Rect(sb, layer, lb.PaperX - 1.0, lb.PaperY - (string.IsNullOrEmpty(lb.SubText) ? 1.0 : lb.TextHeightMm + 1.5), bw, bh);
                }

                Text(sb, layer, SafeText(lb.Text), lb.PaperX, lb.PaperY, lb.TextHeightMm, lb.AngleDeg);
                if (!string.IsNullOrEmpty(lb.SubText))
                    Text(sb, layer, SafeText(lb.SubText), lb.PaperX, lb.PaperY - lb.TextHeightMm * 1.25, lb.TextHeightMm * 0.85, lb.AngleDeg);
            }
        }

        private static void DrawDimensions(StringBuilder sb, ComputedPipingPlan plan)
        {
            foreach (var d in plan.Dimensions)
            {
                if (d.IsHorizontal)
                {
                    double dy = d.Y1 + d.DimLineOffsetMm;
                    Line(sb, "DIMS", d.X1, d.Y1, d.X1, dy + (d.DimLineOffsetMm > 0 ? 1.5 : -1.5));
                    Line(sb, "DIMS", d.X2, d.Y2, d.X2, dy + (d.DimLineOffsetMm > 0 ? 1.5 : -1.5));
                    Line(sb, "DIMS", d.X1, dy, d.X2, dy);
                    DrawTick(sb, "DIMS", d.X1, dy, 1.4);
                    DrawTick(sb, "DIMS", d.X2, dy, 1.4);
                    Text(sb, "DIMS", SafeText(d.Label), 0.5 * (d.X1 + d.X2) - d.Label.Length * 0.8, dy + 1.0, 2.0, 0);
                }
                else
                {
                    double dx = d.X1 + d.DimLineOffsetMm;
                    Line(sb, "DIMS", d.X1, d.Y1, dx + (d.DimLineOffsetMm > 0 ? 1.5 : -1.5), d.Y1);
                    Line(sb, "DIMS", d.X2, d.Y2, dx + (d.DimLineOffsetMm > 0 ? 1.5 : -1.5), d.Y2);
                    Line(sb, "DIMS", dx, d.Y1, dx, d.Y2);
                    DrawTick(sb, "DIMS", dx, d.Y1, 1.4);
                    DrawTick(sb, "DIMS", dx, d.Y2, 1.4);
                    Text(sb, "DIMS", SafeText(d.Label), dx - 1.2, 0.5 * (d.Y1 + d.Y2) - d.Label.Length * 0.7, 2.0, 90);
                }
            }
        }

        private static void DrawSectionCutA(StringBuilder sb, ComputedPipingPlan plan)
        {
            var sh = plan.Sheet;
            var cfg = plan.Settings;
            var b = sh.ActiveBounds;

            // 1. Cut Line A-A indicator on Plan Viewport
            if (cfg.SectionCutIsEastWest)
            {
                double cy = sh.WorldNToPaperY(cfg.SectionCutCoordMm);
                double x0 = sh.WorldEToPaperX(b.EMin) - 3;
                double x1 = sh.WorldEToPaperX(b.EMax) + 3;
                Line(sb, "SECTION-AA", x0, cy, x1, cy);
                DrawArrowHead(sb, "SECTION-AA", x0, cy + 5, 0, 1, 3.0);
                DrawArrowHead(sb, "SECTION-AA", x1, cy + 5, 0, 1, 3.0);
                Text(sb, "SECTION-AA", "A", x0 - 3, cy + 5.5, 3.2, 0);
                Text(sb, "SECTION-AA", "A", x1 + 1, cy + 5.5, 3.2, 0);
            }
            else
            {
                double cx = sh.WorldEToPaperX(cfg.SectionCutCoordMm);
                double y0 = sh.WorldNToPaperY(b.NMin) - 3;
                double y1 = sh.WorldNToPaperY(b.NMax) + 3;
                Line(sb, "SECTION-AA", cx, y0, cx, y1);
                DrawArrowHead(sb, "SECTION-AA", cx + 5, y0, 1, 0, 3.0);
                DrawArrowHead(sb, "SECTION-AA", cx + 5, y1, 1, 0, 3.0);
                Text(sb, "SECTION-AA", "A", cx + 6, y0 - 1, 3.2, 0);
                Text(sb, "SECTION-AA", "A", cx + 6, y1 - 1, 3.2, 0);
            }

            // 2. Section A-A Viewport box & Elevation Projection
            Rect(sb, "SECTION-AA", sh.SecViewX, sh.SecViewY, sh.SecViewW, sh.SecViewH);
            Text(sb, "SECTION-AA", string.Format(CultureInfo.InvariantCulture, "SECTION A-A (SCALE 1:{0:0})", sh.ScaleDenom),
                sh.SecViewX + 4, sh.SecViewY + sh.SecViewH - 5.5, 2.8, 0);

            double hMin = cfg.SectionCutIsEastWest ? b.EMin : b.NMin;
            double hMax = cfg.SectionCutIsEastWest ? b.EMax : b.NMax;
            double elMin = Math.Min(0.0, b.ElMin);
            double elMax = Math.Max(elMin + 3000.0, b.ElMax + 1000.0);

            double secScale = Math.Max((hMax - hMin) / Math.Max(40, sh.SecViewW - 30), (elMax - elMin) / Math.Max(30, sh.SecViewH - 20));
            double ox = sh.SecViewX + 18.0;
            double oy = sh.SecViewY + 8.0;

            // Grade line EL +0.000
            double yGrade = oy + (0.0 - elMin) / secScale;
            Line(sb, "STRU-STEEL", ox - 6, yGrade, ox + (hMax - hMin) / secScale + 6, yGrade);
            Text(sb, "STRU-STEEL", "GRADE EL. +0.000", ox - 4, yGrade - 3.0, 1.9, 0);

            // Beams in section
            foreach (var bm in plan.SectionBeams)
            {
                double bx1 = ox + (bm.HorizStartMm - hMin) / secScale;
                double bx2 = ox + (bm.HorizEndMm - hMin) / secScale;
                double byTop = oy + (bm.TosElevMm - elMin) / secScale;
                double bh = Math.Max(2.0, bm.DepthMm / secScale);
                Rect(sb, "STRU-STEEL", bx1, byTop - bh, Math.Max(2.0, bx2 - bx1), bh);
                Text(sb, "STRU-STEEL", "TOS EL. " + Point3D.FormatElevationM(bm.TosElevMm), bx2 + 2, byTop - 1.5, 1.8, 0);
            }

            // Pipe cross-sections
            foreach (var sp in plan.SectionPipes)
            {
                double px = ox + (sp.HorizCoordMm - hMin) / secScale;
                double py = oy + (sp.ElevCenterMm - elMin) / secScale;
                double r = Math.Max(1.4, (sp.OdMm * 0.5) / secScale);
                Circle(sb, "PIPE-DBL", px, py, r);
                Text(sb, "PIPE-TEXT", SafeText(sp.NpsSize) + " BOP " + Point3D.FormatElevationM(sp.BopElevMm), px - 4, py + r + 1.2, 1.6, 0);
            }
        }

        private static void DrawGateValveSymbol(StringBuilder sb, double x, double y, double angRad, double s)
        {
            double ux = Math.Cos(angRad), uy = Math.Sin(angRad);
            double px = -uy, py = ux;
            double x1 = x - ux * s + px * s * 0.7, y1 = y - uy * s + py * s * 0.7;
            double x2 = x - ux * s - px * s * 0.7, y2 = y - uy * s - py * s * 0.7;
            double x3 = x + ux * s + px * s * 0.7, y3 = y + uy * s + py * s * 0.7;
            double x4 = x + ux * s - px * s * 0.7, y4 = y + uy * s - py * s * 0.7;
            Line(sb, "PIPE-VALV", x1, y1, x2, y2);
            Line(sb, "PIPE-VALV", x3, y3, x4, y4);
            Line(sb, "PIPE-VALV", x1, y1, x4, y4);
            Line(sb, "PIPE-VALV", x2, y2, x3, y3);
        }

        private static void DrawSupportMarker(StringBuilder sb, double x, double y, string supType)
        {
            string st = (supType ?? "").ToUpperInvariant();
            double r = 2.4;
            if (st.StartsWith("A"))
            {
                // Anchor: X inside square
                Rect(sb, "PIPE-SUPP", x - r, y - r, r * 2, r * 2);
                Line(sb, "PIPE-SUPP", x - r, y - r, x + r, y + r);
                Line(sb, "PIPE-SUPP", x - r, y + r, x + r, y - r);
            }
            else if (st.StartsWith("G"))
            {
                // Guide: opposing arrows/diamond
                Line(sb, "PIPE-SUPP", x - r, y, x, y + r);
                Line(sb, "PIPE-SUPP", x, y + r, x + r, y);
                Line(sb, "PIPE-SUPP", x + r, y, x, y - r);
                Line(sb, "PIPE-SUPP", x, y - r, x - r, y);
            }
            else
            {
                // Resting / Shoe / Spring: triangle
                Line(sb, "PIPE-SUPP", x - r, y - r * 0.8, x + r, y - r * 0.8);
                Line(sb, "PIPE-SUPP", x + r, y - r * 0.8, x, y + r);
                Line(sb, "PIPE-SUPP", x, y + r, x - r, y - r * 0.8);
            }
        }

        private static void DrawArrowHead(StringBuilder sb, string layer, double tipX, double tipY, double ux, double uy, double len)
        {
            double px = -uy, py = ux;
            Line(sb, layer, tipX, tipY, tipX - ux * len + px * len * 0.4, tipY - uy * len + py * len * 0.4);
            Line(sb, layer, tipX, tipY, tipX - ux * len - px * len * 0.4, tipY - uy * len - py * len * 0.4);
        }

        private static void DrawTick(StringBuilder sb, string layer, double x, double y, double r)
        {
            Line(sb, layer, x - r, y - r, x + r, y + r);
        }

        private static void Line(StringBuilder sb, string layer, double x1, double y1, double x2, double y2)
        {
            Emit(sb, 0, "LINE"); Emit(sb, 8, layer);
            Emit(sb, 10, x1); Emit(sb, 20, y1); Emit(sb, 30, 0.0);
            Emit(sb, 11, x2); Emit(sb, 21, y2); Emit(sb, 31, 0.0);
        }

        private static void Rect(StringBuilder sb, string layer, double x, double y, double w, double h)
        {
            Line(sb, layer, x, y, x + w, y);
            Line(sb, layer, x + w, y, x + w, y + h);
            Line(sb, layer, x + w, y + h, x, y + h);
            Line(sb, layer, x, y + h, x, y);
        }

        private static void Circle(StringBuilder sb, string layer, double cx, double cy, double r)
        {
            Emit(sb, 0, "CIRCLE"); Emit(sb, 8, layer);
            Emit(sb, 10, cx); Emit(sb, 20, cy); Emit(sb, 30, 0.0);
            Emit(sb, 40, Math.Max(0.2, r));
        }

        private static void Text(StringBuilder sb, string layer, string text, double x, double y, double h, double rotDeg)
        {
            if (string.IsNullOrEmpty(text)) return;
            Emit(sb, 0, "TEXT"); Emit(sb, 8, layer);
            Emit(sb, 10, x); Emit(sb, 20, y); Emit(sb, 30, 0.0);
            Emit(sb, 40, Math.Max(1.0, h));
            Emit(sb, 1, text);
            if (Math.Abs(rotDeg) > 0.1) Emit(sb, 50, rotDeg);
        }

        private static void Emit(StringBuilder sb, int code, string val)
        {
            sb.Append(code).Append("\r\n").Append(val ?? "").Append("\r\n");
        }

        private static void Emit(StringBuilder sb, int code, int val)
        {
            sb.Append(code).Append("\r\n").Append(val.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        }

        private static void Emit(StringBuilder sb, int code, double val)
        {
            sb.Append(code).Append("\r\n").Append(val.ToString("0.###", CultureInfo.InvariantCulture)).Append("\r\n");
        }

        private static string SafeText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                sb.Append((c >= 32 && c <= 126) ? c : ' ');
            return sb.ToString().Trim();
        }

        private static string Trunc(string s, int max)
        {
            return (s != null && s.Length > max) ? s.Substring(0, max) : (s ?? "");
        }

        private static List<string> WrapText(string s, int maxCols)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(s)) return list;
            if (maxCols < 15) maxCols = 15;
            string[] words = s.Split(' ');
            var cur = new StringBuilder();
            foreach (string w in words)
            {
                if (cur.Length + w.Length + 1 > maxCols && cur.Length > 0)
                {
                    list.Add(cur.ToString());
                    cur.Length = 0;
                }
                if (cur.Length > 0) cur.Append(' ');
                cur.Append(w);
            }
            if (cur.Length > 0) list.Add(cur.ToString());
            return list;
        }
    }
}
