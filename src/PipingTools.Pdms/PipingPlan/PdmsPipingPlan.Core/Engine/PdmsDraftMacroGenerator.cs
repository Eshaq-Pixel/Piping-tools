using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.Core.Engine
{
    /// <summary>
    /// Generates a native AVEVA PDMS 12.1 SP4 DRAFT macro (.mac) creating the complete Piping Plan
    /// hierarchy inside PDMS Draft:
    ///   DEPT -> REGI -> DRWG -> SHEE (ISO A0/A1/A2/A3) -> IDLI (Drawlist of Design Zones)
    ///   -> VIEW (Plan Looking Down with exact E/N/EL LIMITS & VSCALE)
    ///   -> Optional VIEW (SECTION A-A elevation/pipe-rack cut)
    ///   -> LAYE (Match Lines, Title Block, General Notes, Piping & Equipment TEXP annotations)
    ///   -> UPDATE DESIGN -> Optional PLOT DXF.
    /// </summary>
    public static class PdmsDraftMacroGenerator
    {
        public static void Export(ComputedPipingPlan plan, PlantModelData model, string filePath, string optionalDxfPlotPath)
        {
            File.WriteAllText(filePath, Generate(plan, model, optionalDxfPlotPath), Encoding.ASCII);
        }

        public static string Generate(ComputedPipingPlan plan, PlantModelData model, string optionalDxfPlotPath)
        {
            var sb = new StringBuilder(16384);
            var cfg = plan.Settings;
            var sh = plan.Sheet;
            var b = sh.ActiveBounds;

            string dept = CleanPdmsName(cfg.DraftDeptName, "/DEPT-PIPING-PLANS");
            string regi = CleanPdmsName(cfg.DraftRegiName, "/REGI-AREA-100");
            string drwg = CleanPdmsName(cfg.DrawingNumber, "/PIPING-PLAN-001");
            string shee = drwg + "-S1";
            string idli = drwg + "-IDLI";

            sb.AppendLine("$* ==========================================================================");
            sb.AppendLine("$* AVEVA PDMS 12.1 SP4 DRAFT - Automated PIPING PLAN Drawing Generator");
            sb.AppendFormat("$* Drawing : {0} | Rev {1} | ISO {2} | Scale 1:{3:0}\r\n",
                cfg.DrawingNumber, cfg.Revision, cfg.SheetSize, sh.ScaleDenom);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "$* Area    : E {0:0}..{1:0} | N {2:0}..{3:0} | EL {4:0}..{5:0} mm\r\n",
                b.EMin, b.EMax, b.NMin, b.NMax, b.ElMin, b.ElMax);
            sb.AppendLine("$* Run this macro inside AVEVA PDMS DRAFT module.");
            sb.AppendLine("$* ==========================================================================");
            sb.AppendLine("ONERROR CONTINUE");

            // 1. Ensure DEPT and REGI exist
            sb.AppendFormat("{0}\r\n", dept);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  WORLD");
            sb.AppendFormat("  NEW DEPT {0}\r\n", dept);
            sb.AppendLine("  PURP 'PIPE'");
            sb.AppendLine("ENDHANDLE");

            sb.AppendFormat("{0}\r\n", regi);
            sb.AppendLine("HANDLE ANY");
            sb.AppendFormat("  {0}\r\n", dept);
            sb.AppendFormat("  NEW REGI {0}\r\n", regi);
            sb.AppendLine("  PURP 'PIPE'");
            sb.AppendLine("ENDHANDLE");

            // 2. Create Drawlist (IDLI) in a LIBY / IDLI library for selected Design Zones
            sb.AppendFormat("{0}\r\n", dept);
            sb.AppendFormat("NEW LIBY {0}-LIB\r\n", dept);
            sb.AppendLine("HANDLE ANY");
            sb.AppendFormat("  {0}-LIB\r\n", dept);
            sb.AppendLine("ENDHANDLE");
            sb.AppendFormat("NEW IDLI {0}\r\n", idli);
            sb.AppendLine("HANDLE ANY");
            sb.AppendFormat("  {0}\r\n", idli);
            sb.AppendLine("ENDHANDLE");
            if (model != null && model.IncludedZones != null && model.IncludedZones.Count > 0)
            {
                foreach (string z in model.IncludedZones)
                {
                    string zn = z.StartsWith("/") ? z : ("/" + z);
                    sb.AppendFormat("NEW ADDE\r\n");
                    sb.AppendFormat("DDNM {0}\r\n", zn);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendFormat("  $* Zone {0} not found in current MDB\r\n", zn);
                    sb.AppendLine("ENDHANDLE");
                }
            }

            // 3. Create DRWG and SHEE
            sb.AppendFormat("{0}\r\n", regi);
            sb.AppendFormat("NEW DRWG {0}\r\n", drwg);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  NEW DRWG");
            sb.AppendLine("ENDHANDLE");
            sb.AppendFormat("TITL '{0}'\r\n", Esc(cfg.DrawingTitle));
            sb.AppendFormat("DATE '{0}'\r\n", DateTime.Now.ToString("yyyy-MM-dd"));
            sb.AppendLine("!drwgRef = !!CE");

            sb.AppendFormat("NEW SHEE {0}\r\n", shee);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  NEW SHEE");
            sb.AppendLine("ENDHANDLE");
            sb.AppendFormat(CultureInfo.InvariantCulture, "SIZE X {0:0} Y {1:0}\r\n", sh.SheetW, sh.SheetH);
            sb.AppendFormat("TITL '{0} - REV {1}'\r\n", Esc(cfg.DrawingTitle), Esc(cfg.Revision));
            sb.AppendLine("!sheeRef = !!CE");

            // 4. Create Primary PLAN VIEW (Looking Down, Universal Hidden Line, Exact Volume LIMITS & Scale)
            double vpCx = sh.PlanViewX + sh.PlanViewW * 0.5;
            double vpCy = sh.PlanViewY + sh.PlanViewH * 0.5;
            sb.AppendLine("$!sheeRef");
            sb.AppendFormat("NEW VIEW {0}-PLAN\r\n", drwg);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  NEW VIEW");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("TITL 'PIPING PLAN'");
            sb.AppendLine("TYPE UNI");
            sb.AppendLine("DIR D");
            sb.AppendFormat(CultureInfo.InvariantCulture, "VSCALE 1/{0:0}\r\n", sh.ScaleDenom);
            sb.AppendFormat(CultureInfo.InvariantCulture, "SIZE X {0:0.##} Y {1:0.##}\r\n", sh.PlanViewW, sh.PlanViewH);
            sb.AppendFormat(CultureInfo.InvariantCulture, "XYPOS X {0:0.##} Y {1:0.##}\r\n", vpCx, vpCy);
            sb.AppendFormat("IDLN {0}\r\n", idli);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "LIMITS E {0:0}mm N {1:0}mm U {2:0}mm TO E {3:0}mm N {4:0}mm U {5:0}mm\r\n",
                b.EMin, b.NMin, b.ElMin, b.EMax, b.NMax, b.ElMax);
            sb.AppendLine("LFRA ON");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("!planViewRef = !!CE");

            // 5. Optional SECTION A-A VIEW
            if (cfg.IncludeSectionCutA && sh.HasSectionView)
            {
                double svCx = sh.SecViewX + sh.SecViewW * 0.5;
                double svCy = sh.SecViewY + sh.SecViewH * 0.5;
                double cut = cfg.SectionCutCoordMm;
                double halfD = Math.Max(500.0, cfg.SectionCutDepthMm * 0.5);

                sb.AppendLine("$!sheeRef");
                sb.AppendFormat("NEW VIEW {0}-SECAA\r\n", drwg);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  NEW VIEW");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("TITL 'SECTION A-A'");
                sb.AppendLine("TYPE UNI");
                sb.AppendLine(cfg.SectionCutIsEastWest ? "DIR N" : "DIR E");
                sb.AppendFormat(CultureInfo.InvariantCulture, "VSCALE 1/{0:0}\r\n", sh.ScaleDenom);
                sb.AppendFormat(CultureInfo.InvariantCulture, "SIZE X {0:0.##} Y {1:0.##}\r\n", sh.SecViewW, sh.SecViewH);
                sb.AppendFormat(CultureInfo.InvariantCulture, "XYPOS X {0:0.##} Y {1:0.##}\r\n", svCx, svCy);
                sb.AppendFormat("IDLN {0}\r\n", idli);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                if (cfg.SectionCutIsEastWest)
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "LIMITS E {0:0}mm N {1:0}mm U {2:0}mm TO E {3:0}mm N {4:0}mm U {5:0}mm\r\n",
                        b.EMin, cut - halfD, Math.Min(0, b.ElMin), b.EMax, cut + halfD, b.ElMax + 1000);
                }
                else
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "LIMITS E {0:0}mm N {1:0}mm U {2:0}mm TO E {3:0}mm N {4:0}mm U {5:0}mm\r\n",
                        cut - halfD, b.NMin, Math.Min(0, b.ElMin), cut + halfD, b.NMax, b.ElMax + 1000);
                }
            }

            // 6. Sheet Overlay NOTE (Title Block, Match Lines, General Notes, Annotations)
            sb.AppendLine("$!sheeRef");
            sb.AppendLine("NEW NOTE");
            sb.AppendLine("PURP 'TITL'");
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "NEW TEXP\r\nBTEX '{0} | REV {1} | SCALE 1:{2:0}'\r\nCHHEIGHT 4\r\nXYPOS X {3:0.##} Y {4:0.##}\r\n",
                Esc(cfg.DrawingNumber), Esc(cfg.Revision), sh.ScaleDenom, sh.SidePanelX + 5, sh.FrameY + 12);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "NEW TEXP\r\nBTEX '{0}'\r\nCHHEIGHT 3.2\r\nXYPOS X {1:0.##} Y {2:0.##}\r\n",
                Esc(cfg.DrawingTitle), sh.SidePanelX + 5, sh.FrameY + 70);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "NEW TEXP\r\nBTEX 'AREA: {0} | EL. {1} TO EL. {2}'\r\nCHHEIGHT 2.5\r\nXYPOS X {3:0.##} Y {4:0.##}\r\n",
                Esc(cfg.AreaUnit), Point3D.FormatElevationM(b.ElMin), Point3D.FormatElevationM(b.ElMax),
                sh.SidePanelX + 5, sh.FrameY + 62);

            // Match line texts
            if (cfg.ShowMatchLines)
            {
                double xMid = 0.5 * (sh.WorldEToPaperX(b.EMin) + sh.WorldEToPaperX(b.EMax));
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "NEW TEXP\r\nBTEX 'M.L. N {0:0} - CONT. ON {1}'\r\nCHHEIGHT 2.8\r\nXYPOS X {2:0.##} Y {3:0.##}\r\n",
                    b.NMax, Esc(cfg.MatchLineNorthDwg), xMid, sh.WorldNToPaperY(b.NMax) + 3);
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "NEW TEXP\r\nBTEX 'M.L. N {0:0} - CONT. ON {1}'\r\nCHHEIGHT 2.8\r\nXYPOS X {2:0.##} Y {3:0.##}\r\n",
                    b.NMin, Esc(cfg.MatchLineSouthDwg), xMid, sh.WorldNToPaperY(b.NMin) - 5);
            }

            // General notes on sheet
            double ny = sh.FrameY + sh.FrameH - 18;
            foreach (string note in cfg.GeneralNotes)
            {
                if (ny < sh.FrameY + 210) break;
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "NEW TEXP\r\nBTEX '{0}'\r\nCHHEIGHT 2.0\r\nXYPOS X {1:0.##} Y {2:0.##}\r\n",
                    Esc(note), sh.SidePanelX + 4, ny);
                ny -= 5.0;
            }

            // 7. Piping & Equipment Annotation Layer under Plan View
            sb.AppendLine("$!planViewRef");
            sb.AppendLine("NEW LAYE");
            sb.AppendLine("PURP 'PIPE'");
            int count = 0;
            foreach (var lb in plan.Labels)
            {
                if (count++ >= 120) break; // keep macro snappy inside Draft
                string full = string.IsNullOrEmpty(lb.SubText) ? lb.Text : (lb.Text + " (" + lb.SubText + ")");
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "NEW TEXP\r\nBTEX '{0}'\r\nCHHEIGHT {1:0.#}\r\nXYPOS X {2:0.##} Y {3:0.##}\r\n",
                    Esc(full), Math.Max(1.8, lb.TextHeightMm), lb.PaperX, lb.PaperY);
            }

            // 8. Refresh 3D Design Projection in Draft Sheet
            sb.AppendLine("$!sheeRef");
            sb.AppendLine("UPDATE DESIGN");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  $* Update Design requires active Design MDB in Draft");
            sb.AppendLine("ENDHANDLE");

            if (!string.IsNullOrEmpty(optionalDxfPlotPath))
            {
                string norm = optionalDxfPlotPath.Replace("\\", "/");
                sb.AppendFormat("PLOT CE DXF '{0}'\r\n", norm);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
            }

            return sb.ToString();
        }

        private static string CleanPdmsName(string raw, string fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            var sb = new StringBuilder();
            foreach (char c in raw.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '/') sb.Append(c);
                else if (c == ' ') sb.Append('-');
            }
            string s = sb.ToString();
            if (string.IsNullOrEmpty(s)) return fallback;
            return s.StartsWith("/") ? s : ("/" + s);
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c == '\'') sb.Append("''");
                else if (c >= 32 && c <= 126) sb.Append(c);
                else sb.Append(' ');
            }
            return sb.ToString().Trim();
        }
    }
}
