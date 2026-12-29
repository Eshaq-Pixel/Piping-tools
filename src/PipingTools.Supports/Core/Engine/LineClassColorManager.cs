using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace VfrPipeSupport.Core.Engine
{
    public struct LineClassRgb
    {
        public byte R;
        public byte G;
        public byte B;

        public LineClassRgb(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }

        public string ToHex()
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", R, G, B);
        }
    }

    public class ScannedPipeLineClassItem
    {
        public string PipeName { get; set; }
        public string PipeRef { get; set; }
        public string RawPspec { get; set; }
        public string LineClass { get; set; }

        public ScannedPipeLineClassItem()
        {
            PipeName = "";
            PipeRef = "";
            RawPspec = "";
            LineClass = "UNCLASSIFIED";
        }
    }

    /// <summary>
    /// Shared EPC Piping Line Class (Pipe Spec / PSPEC) extractor, persistent RGB color palette,
    /// Navisworks Appearance Profiler XML writer, and automated Navisworks .NWD batch compiler
    /// compatible across AVEVA PDMS 12.1 SP4 (.NET 3.5), AVEVA E3D (.NET 4.0), and Autodesk Revit 2024-2027.
    /// </summary>
    public static class LineClassColorManager
    {
        private static readonly LineClassRgb[] CuratedPalette = new[]
        {
            new LineClassRgb(37, 99, 235),   // Royal Blue
            new LineClassRgb(234, 88, 12),   // Vivid Orange
            new LineClassRgb(13, 148, 136),  // Emerald Teal
            new LineClassRgb(220, 38, 38),   // Crimson Red
            new LineClassRgb(147, 51, 234),  // Vivid Purple
            new LineClassRgb(22, 163, 74),   // Kelly Green
            new LineClassRgb(217, 119, 6),   // Amber Gold
            new LineClassRgb(2, 132, 199),   // Sky Cyan
            new LineClassRgb(219, 39, 119),  // Magenta Rose
            new LineClassRgb(79, 70, 229),   // Indigo
            new LineClassRgb(101, 163, 13),  // Lime Olive
            new LineClassRgb(180, 83, 9),    // Copper Bronze
            new LineClassRgb(8, 145, 178),   // Deep Cyan
            new LineClassRgb(190, 18, 60),   // Ruby
            new LineClassRgb(124, 58, 237),  // Violet
            new LineClassRgb(5, 150, 105)    // Jade
        };

        private static readonly HashSet<string> KnownServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "P", "PG", "PL", "HC", "W", "CW", "CWS", "CWR", "RW", "FW", "BW", "DW", "PW",
            "S", "HS", "MS", "LS", "SC", "COND", "IA", "PA", "N2", "NG", "FG", "G",
            "D", "DR", "CBD", "OWS", "V", "RV", "FL", "O", "LO", "FO", "C", "CA", "AC"
        };

        private static readonly HashSet<string> IgnoredLineTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BW", "SW", "THD", "FLG", "SWG", "RTJ", "CNAF", "PTFE",
            "H", "C", "P", "PP", "N", "NI", "ST", "ET", "LINE", "PIPE", "BRAN"
        };

        public static string DefaultStoragePath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PipingToolsSuite");
                return Path.Combine(dir, "LineClassColors.cfg");
            }
        }

        /// <summary>
        /// Extracts a clean EPC Piping Line Class / Spec code (e.g. "A1A", "B1B", "CS150", "SS316", "150CS")
        /// from an explicit spec attribute (PDMS PSPEC or Revit Pipe Spec parameter), falling back to parsing the Line Number.
        /// </summary>
        public static string ExtractLineClass(string explicitSpec, string lineName, string fallbackPipeType)
        {
            string spec = CleanSpecAttribute(explicitSpec);
            if (!string.IsNullOrEmpty(spec))
                return spec;

            string fromLine = ParseLineClassFromLineNumber(lineName);
            if (!string.IsNullOrEmpty(fromLine))
                return fromLine;

            string fb = CleanSpecAttribute(fallbackPipeType);
            if (!string.IsNullOrEmpty(fb))
                return fb;

            return "UNCLASSIFIED";
        }

        private static string CleanSpecAttribute(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.Length == 0) return "";
            if (s == "=0/0" || s.StartsWith("=0/", StringComparison.Ordinal) ||
                string.Equals(s, "UNSET", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "NULREF", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "-", StringComparison.Ordinal))
                return "";

            // For PDMS hierarchical PSPEC names like "/A1A" or "/PIPING-SPECS/A1A", extract the leaf class code "A1A"
            s = s.TrimStart('/');
            int lastSlash = s.LastIndexOf('/');
            if (lastSlash >= 0 && lastSlash < s.Length - 1)
                s = s.Substring(lastSlash + 1);

            return s.Trim().ToUpperInvariant();
        }

        public static string ParseLineClassFromLineNumber(string lineName)
        {
            if (string.IsNullOrEmpty(lineName)) return "";
            string clean = lineName.Trim().TrimStart('/');
            string[] tokens = clean.Split(new[] { '-', '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2) return "";

            // Scan tokens from right to left and left to right for EPC Piping Class signatures:
            // e.g. "6\"-P-1001-A1A-H" -> "A1A", "100-CW-002-CS150" -> "CS150", "100-P-150CS-BW-001" -> "150CS"
            string bestCandidate = "";
            int bestScore = -1;

            for (int i = 1; i < tokens.Length; i++)
            {
                string t = tokens[i].Trim().ToUpperInvariant();
                if (t.Length < 2 || t.Length > 14) continue;
                if (t.IndexOf('"') >= 0) continue;
                if (t.StartsWith("DN", StringComparison.OrdinalIgnoreCase) && t.Length > 2 && char.IsDigit(t[2])) continue;
                if (IgnoredLineTokens.Contains(t)) continue;
                if (i == 1 && KnownServices.Contains(t)) continue;

                // Skip pure insulation thickness tokens like H50, H25, C40 at end of line number
                if (i == tokens.Length - 1 && (t[0] == 'H' || t[0] == 'C' || t[0] == 'P') && t.Length <= 4 && AllDigits(t.Substring(1)))
                    continue;

                bool hasLetter = false;
                bool hasDigit = false;
                for (int c = 0; c < t.Length; c++)
                {
                    if (char.IsLetter(t[c])) hasLetter = true;
                    else if (char.IsDigit(t[c])) hasDigit = true;
                }

                // Pure integer sequence / area numbers (e.g. "100", "1001", "001") are NOT line classes (unless followed by '#')
                if (!hasLetter && t.IndexOf('#') < 0) continue;

                int score = 0;
                // Classic 3-5 char alphanumeric EPC spec code: A1A, A3B, B1B, C2K, 1A1, CS150, 150CS, SS316
                if (hasLetter && hasDigit)
                {
                    score = 10;
                    if (t.Length >= 3 && t.Length <= 6 && char.IsLetter(t[0]) && char.IsDigit(t[1]))
                        score = 20; // e.g. A1A, B2C, P11
                    else if (t.IndexOf("150", StringComparison.Ordinal) >= 0 ||
                             t.IndexOf("300", StringComparison.Ordinal) >= 0 ||
                             t.IndexOf("600", StringComparison.Ordinal) >= 0 ||
                             t.IndexOf("900", StringComparison.Ordinal) >= 0 ||
                             t.IndexOf("PN", StringComparison.Ordinal) >= 0)
                        score = 18; // e.g. CS150, 150CS, SS300, PN16
                }
                else if (hasLetter && i >= 2)
                {
                    // Pure alpha class like "CS", "SS", "DUPLEX", "GRE" after sequence number
                    if (!KnownServices.Contains(t)) score = 5;
                }

                if (score >= bestScore && score > 0)
                {
                    bestScore = score;
                    bestCandidate = t;
                }
            }

            return bestCandidate;
        }

        private static bool AllDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
                if (!char.IsDigit(s[i])) return false;
            return true;
        }

        public static Dictionary<string, LineClassRgb> LoadSavedColors(string filePath = null)
        {
            string path = string.IsNullOrEmpty(filePath) ? DefaultStoragePath : filePath;
            var map = new Dictionary<string, LineClassRgb>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return map;

            try
            {
                foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                    string[] rgb = line.Substring(eq + 1).Split(',');
                    if (key.Length > 0 && rgb.Length >= 3)
                    {
                        int r, g, b;
                        if (int.TryParse(rgb[0].Trim(), out r) &&
                            int.TryParse(rgb[1].Trim(), out g) &&
                            int.TryParse(rgb[2].Trim(), out b))
                        {
                            map[key] = new LineClassRgb(ClampByte(r), ClampByte(g), ClampByte(b));
                        }
                    }
                }
            }
            catch
            {
            }
            return map;
        }

        public static void SaveColors(IDictionary<string, LineClassRgb> map, string filePath = null)
        {
            if (map == null) return;
            string path = string.IsNullOrEmpty(filePath) ? DefaultStoragePath : filePath;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var lines = new List<string>(map.Count + 2)
                {
                    "# PipingTools Line Class RGB Color Map (R,G,B)"
                };
                var keys = new List<string>(map.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string k in keys)
                {
                    LineClassRgb c = map[k];
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1},{2},{3}", k.ToUpperInvariant(), c.R, c.G, c.B));
                }
                File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        public static LineClassRgb ResolveColor(string lineClass, IDictionary<string, LineClassRgb> overrides)
        {
            string key = string.IsNullOrEmpty(lineClass) ? "UNCLASSIFIED" : lineClass.Trim().ToUpperInvariant();
            LineClassRgb found;
            if (overrides != null && overrides.TryGetValue(key, out found))
                return found;

            return GetDefaultColorForClass(key);
        }

        public static LineClassRgb GetDefaultColorForClass(string lineClass)
        {
            if (string.IsNullOrEmpty(lineClass) || string.Equals(lineClass, "UNCLASSIFIED", StringComparison.OrdinalIgnoreCase))
                return new LineClassRgb(100, 116, 139); // Neutral Slate

            string u = lineClass.Trim().ToUpperInvariant();

            if (u.IndexOf("SS", StringComparison.Ordinal) >= 0 || u.IndexOf("316", StringComparison.Ordinal) >= 0 ||
                u.IndexOf("304", StringComparison.Ordinal) >= 0 || u.EndsWith("X", StringComparison.Ordinal))
                return new LineClassRgb(13, 148, 136); // Stainless Teal

            if (u.IndexOf("900", StringComparison.Ordinal) >= 0 || u.IndexOf("1500", StringComparison.Ordinal) >= 0 ||
                u.IndexOf("2500", StringComparison.Ordinal) >= 0 || u.StartsWith("D", StringComparison.Ordinal) ||
                u.StartsWith("E", StringComparison.Ordinal) || u.StartsWith("F", StringComparison.Ordinal))
                return new LineClassRgb(192, 38, 211); // High-Rating Magenta

            if (u.IndexOf("600", StringComparison.Ordinal) >= 0 || u.StartsWith("C1", StringComparison.Ordinal) ||
                u.StartsWith("C2", StringComparison.Ordinal) || u.StartsWith("C3", StringComparison.Ordinal))
                return new LineClassRgb(220, 38, 38); // 600# Crimson

            if (u.IndexOf("300", StringComparison.Ordinal) >= 0 || u.StartsWith("B", StringComparison.Ordinal))
                return new LineClassRgb(234, 88, 12); // 300# Vivid Orange

            if (u.IndexOf("150", StringComparison.Ordinal) >= 0 || u.StartsWith("A1", StringComparison.Ordinal))
                return new LineClassRgb(37, 99, 235); // 150# Royal Blue

            if (u.IndexOf("LT", StringComparison.Ordinal) >= 0)
                return new LineClassRgb(2, 132, 199); // LTCS Sky Blue

            if (u.IndexOf("P11", StringComparison.Ordinal) >= 0 || u.IndexOf("P22", StringComparison.Ordinal) >= 0 ||
                u.IndexOf("AS", StringComparison.Ordinal) >= 0)
                return new LineClassRgb(217, 119, 6); // Alloy Amber

            // Deterministic FNV-1a index into CuratedPalette for all sub-classes (A2A, A3B, A4A, etc.)
            uint hash = 2166136261u;
            for (int i = 0; i < u.Length; i++)
            {
                hash ^= u[i];
                hash *= 16777619u;
            }
            return CuratedPalette[(int)(hash % (uint)CuratedPalette.Length)];
        }

        /// <summary>
        /// Writes a Navisworks Manage / Simulate Appearance Profiler XML file so Line Class colors
        /// can also be loaded or updated inside Navisworks in 1 click.
        /// </summary>
        public static void WriteNavisworksAppearanceProfilerXml(string xmlPath, IDictionary<string, LineClassRgb> classColors)
        {
            if (string.IsNullOrEmpty(xmlPath) || classColors == null) return;
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\" ?>");
                sb.AppendLine("<!-- PipingTools Navisworks Line Class Color Profile -->");
                sb.AppendLine("<exchange xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">");
                sb.AppendLine("  <appearance_definitions>");
                foreach (var kvp in classColors)
                {
                    if (string.IsNullOrEmpty(kvp.Key)) continue;
                    LineClassRgb c = kvp.Value;
                    string safe = EscapeXml(kvp.Key);
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "    <appearance name=\"LineClass_{0}\" red=\"{1:0.####}\" green=\"{2:0.####}\" blue=\"{3:0.####}\" transparency=\"0\" />\r\n",
                        safe, c.R / 255.0, c.G / 255.0, c.B / 255.0);
                }
                sb.AppendLine("  </appearance_definitions>");
                sb.AppendLine("</exchange>");
                File.WriteAllText(xmlPath, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        /// <summary>
        /// Finds Autodesk Navisworks FiletoolsTaskRunner.exe (or roamer.exe) if installed locally
        /// and compiles one or more .nwc / .rvm files directly into a single combined .nwd file.
        /// </summary>
        public static bool TryCompileToNwdWithNavisworks(IList<string> sourceFiles, string outputNwdPath, out string statusMessage)
        {
            statusMessage = "";
            if (sourceFiles == null || sourceFiles.Count == 0)
            {
                statusMessage = "No source 3D files provided for NWD compilation.";
                return false;
            }

            string taskRunner = FindNavisworksTaskRunnerExe();
            if (string.IsNullOrEmpty(taskRunner))
            {
                statusMessage = "Autodesk Navisworks FiletoolsTaskRunner was not detected on this PC — colored NWC/RVM files & XML color profile are ready to open and save as NWD in Navisworks.";
                return false;
            }

            try
            {
                string outDir = Path.GetDirectoryName(outputNwdPath);
                if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                    Directory.CreateDirectory(outDir);

                string listFile = Path.Combine(Path.GetTempPath(), "pipingtools_nwd_inputs_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".txt");
                File.WriteAllLines(listFile, new List<string>(sourceFiles).ToArray(), Encoding.UTF8);

                var psi = new ProcessStartInfo
                {
                    FileName = taskRunner,
                    Arguments = string.Format("/i \"{0}\" /of \"{1}\" /over", listFile, outputNwdPath),
                    CreateNoWindow = true,
                    UseShellExecute = false
                };

                using (Process proc = Process.Start(psi))
                {
                    if (proc != null)
                        proc.WaitForExit(180000);
                }

                try { if (File.Exists(listFile)) File.Delete(listFile); } catch { }

                if (File.Exists(outputNwdPath))
                {
                    statusMessage = "Compiled unified Navisworks NWD successfully: " + outputNwdPath;
                    return true;
                }

                statusMessage = "Navisworks FiletoolsTaskRunner executed, but NWD file was not produced (verify Navisworks license). Colored NWC/RVM files are ready.";
                return false;
            }
            catch (Exception ex)
            {
                statusMessage = "NWD compile notice: " + ex.Message;
                return false;
            }
        }

        public static string FindNavisworksTaskRunnerExe()
        {
            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string adsk = Path.Combine(progFiles, "Autodesk");
            if (!Directory.Exists(adsk)) return "";

            string[] editions = new[] { "Navisworks Manage ", "Navisworks Simulate " };
            string[] years = new[] { "2027", "2026", "2025", "2024", "2023", "2022", "2021", "2020" };

            foreach (string yr in years)
            {
                foreach (string ed in editions)
                {
                    string candidate = Path.Combine(Path.Combine(adsk, ed + yr), "FiletoolsTaskRunner.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            return "";
        }

        private static string EscapeXml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static byte ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }
    }
}
