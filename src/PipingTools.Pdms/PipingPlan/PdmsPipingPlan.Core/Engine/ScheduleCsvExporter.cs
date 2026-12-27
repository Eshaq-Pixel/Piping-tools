using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.Core.Engine
{
    /// <summary>
    /// Exports EPC Piping Plan companion schedules in Excel-ready UTF-8 BOM CSV format:
    /// 1. Line List on Drawing
    /// 2. Equipment & Nozzle Schedule
    /// 3. Valve & Inline Instrument Schedule
    /// 4. Pipe Support Tag Schedule
    /// </summary>
    public static class ScheduleCsvExporter
    {
        public static List<string> ExportAll(ComputedPipingPlan plan, string outputDir)
        {
            if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);
            string prefix = SafeFilePrefix(plan.Settings.DrawingNumber);
            var files = new List<string>();

            string f1 = Path.Combine(outputDir, prefix + "_Line_List.csv");
            ExportLineList(plan, f1);
            files.Add(f1);

            string f2 = Path.Combine(outputDir, prefix + "_Equipment_Nozzle_Schedule.csv");
            ExportEquipmentNozzles(plan, f2);
            files.Add(f2);

            string f3 = Path.Combine(outputDir, prefix + "_Valve_Instrument_List.csv");
            ExportValvesAndInstruments(plan, f3);
            files.Add(f3);

            string f4 = Path.Combine(outputDir, prefix + "_Pipe_Support_List.csv");
            ExportSupports(plan, f4);
            files.Add(f4);

            return files;
        }

        private static void ExportLineList(ComputedPipingPlan plan, string path)
        {
            var byLine = new Dictionary<string, List<PipeSegmentItem>>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in plan.VisiblePipes)
            {
                string key = string.IsNullOrEmpty(p.LineName) ? "(UNNAMED)" : p.LineName;
                if (!byLine.ContainsKey(key)) byLine[key] = new List<PipeSegmentItem>();
                byLine[key].Add(p);
            }

            var sb = new StringBuilder();
            sb.AppendLine("Drawing No,Line Number,NPS,Bore (mm),OD (mm),Insulation (mm),Spec,Min BOP EL (m),Max BOP EL (m),Sloped,Length on Sheet (m)");
            foreach (var kv in byLine)
            {
                double minBop = double.MaxValue, maxBop = double.MinValue, totalLen = 0;
                bool sloped = false;
                var first = kv.Value[0];
                foreach (var s in kv.Value)
                {
                    totalLen += s.Length3DMm / 1000.0;
                    if (s.BopElevMm < minBop) minBop = s.BopElevMm;
                    if (s.BopElevMm > maxBop) maxBop = s.BopElevMm;
                    if (s.IsSloped) sloped = true;
                }
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0.#},{4:0.#},{5:0.#},{6},{7},{8},{9},{10:0.00}\r\n",
                    Esc(plan.Settings.DrawingNumber), Esc(kv.Key), Esc(first.NpsSize), first.BoreMm, first.OdMm,
                    first.InsulationThkMm, Esc(first.PipeSpec), Point3D.FormatElevationM(minBop),
                    Point3D.FormatElevationM(maxBop), sloped ? "YES" : "NO", totalLen);
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static void ExportEquipmentNozzles(ComputedPipingPlan plan, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Drawing No,Equipment Tag,Description,Equip E (mm),Equip N (mm),Tangent EL (m),Nozzle Tag,Nozzle Size,Rating,Nozzle E (mm),Nozzle N (mm),Nozzle EL (m)");
            foreach (var eq in plan.VisibleEquipment)
            {
                if (eq.Nozzles.Count == 0)
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0},{4:0},{5},,,,,,\r\n",
                        Esc(plan.Settings.DrawingNumber), Esc(eq.Tag), Esc(eq.Description),
                        eq.Position.E, eq.Position.N, Point3D.FormatElevationM(eq.TangentElevMm));
                }
                else
                {
                    foreach (var nz in eq.Nozzles)
                    {
                        sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0},{4:0},{5},{6},{7},{8},{9:0},{10:0},{11}\r\n",
                            Esc(plan.Settings.DrawingNumber), Esc(eq.Tag), Esc(eq.Description),
                            eq.Position.E, eq.Position.N, Point3D.FormatElevationM(eq.TangentElevMm),
                            Esc(nz.Tag), Esc(nz.NpsSize), Esc(nz.Rating),
                            nz.Position.E, nz.Position.N, Point3D.FormatElevationM(nz.Position.U));
                    }
                }
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static void ExportValvesAndInstruments(ComputedPipingPlan plan, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Drawing No,Type,SubType,Tag,Line Number,Bore (mm),E (mm),N (mm),EL (m)");
            foreach (var c in plan.VisibleComponents)
            {
                string t = (c.CompType ?? "").ToUpperInvariant();
                if (t != "VALV" && t != "INST") continue;
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5:0},{6:0},{7:0},{8}\r\n",
                    Esc(plan.Settings.DrawingNumber), Esc(t), Esc(c.SubType), Esc(c.Tag), Esc(c.LineName),
                    c.BoreMm, c.Position.E, c.Position.N, Point3D.FormatElevationM(c.Position.U));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static void ExportSupports(ComputedPipingPlan plan, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Drawing No,Support Tag,Support Standard,Line Number,E (mm),N (mm),EL (m)");
            foreach (var s in plan.VisibleSupports)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4:0},{5:0},{6}\r\n",
                    Esc(plan.Settings.DrawingNumber), Esc(s.Tag), Esc(s.SupportType), Esc(s.LineName),
                    s.Position.E, s.Position.N, Point3D.FormatElevationM(s.Position.U));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Contains(",") || s.Contains("\"") || s.Contains("\n"))
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        private static string SafeFilePrefix(string s)
        {
            if (string.IsNullOrEmpty(s)) return "PIPING_PLAN";
            var sb = new StringBuilder();
            foreach (char c in s)
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.ToString();
        }
    }
}
