using System;
using System.Collections.Generic;
using System.Globalization;

namespace VfrPipeSupport.Core.Data
{
    public class PipeSizeInfo
    {
        public string Nps { get; set; }
        public double Inches { get; set; }
        public int DnMm { get; set; }
        public double OdMm { get; set; }
        public double StdWallThkMm { get; set; }
        public string DefaultTrunnionNps { get; set; }

        public PipeSizeInfo(string nps, double inches, int dnMm, double odMm, double stdWallThkMm, string trunnionNps)
        {
            Nps = nps;
            Inches = inches;
            DnMm = dnMm;
            OdMm = odMm;
            StdWallThkMm = stdWallThkMm;
            DefaultTrunnionNps = trunnionNps;
        }
    }

    /// <summary>
    /// Standard ASME B36.10M / B36.19M pipe sizes, STD wall thickness, and trunnion mapping per P0206-000000-VFR-DRW-PD-001.
    /// </summary>
    public static class PipeSizeTable
    {
        private static readonly List<PipeSizeInfo> _sizes = new List<PipeSizeInfo>
        {
            new PipeSizeInfo("1/2\"",   0.5,   15,   21.3,  2.77, "1/2\""),
            new PipeSizeInfo("3/4\"",   0.75,  20,   26.7,  2.87, "3/4\""),
            new PipeSizeInfo("1\"",     1.0,   25,   33.4,  3.38, "1\""),
            new PipeSizeInfo("1-1/4\"", 1.25,  32,   42.2,  3.56, "1\""),
            new PipeSizeInfo("1-1/2\"", 1.5,   40,   48.3,  3.68, "1\""),
            new PipeSizeInfo("2\"",     2.0,   50,   60.3,  3.91, "1-1/2\""),
            new PipeSizeInfo("2-1/2\"", 2.5,   65,   73.0,  5.16, "2\""),
            new PipeSizeInfo("3\"",     3.0,   80,   88.9,  5.49, "2\""),
            new PipeSizeInfo("3-1/2\"", 3.5,   90,  101.6,  5.74, "2\""),
            new PipeSizeInfo("4\"",     4.0,  100,  114.3,  6.02, "2\""),
            new PipeSizeInfo("5\"",     5.0,  125,  141.3,  6.55, "3\""),
            new PipeSizeInfo("6\"",     6.0,  150,  168.3,  7.11, "4\""),
            new PipeSizeInfo("8\"",     8.0,  200,  219.1,  8.18, "4\""),
            new PipeSizeInfo("10\"",   10.0,  250,  273.1,  9.27, "6\""),
            new PipeSizeInfo("12\"",   12.0,  300,  323.9,  9.53, "8\""),
            new PipeSizeInfo("14\"",   14.0,  350,  355.6,  9.53, "8\""),
            new PipeSizeInfo("16\"",   16.0,  400,  406.4,  9.53, "10\""),
            new PipeSizeInfo("18\"",   18.0,  450,  457.2,  9.53, "10\""),
            new PipeSizeInfo("20\"",   20.0,  500,  508.0,  9.53, "12\""),
            new PipeSizeInfo("22\"",   22.0,  550,  558.8,  9.53, "12\""),
            new PipeSizeInfo("24\"",   24.0,  600,  609.6,  9.53, "12\""),
            new PipeSizeInfo("26\"",   26.0,  650,  660.4,  9.53, "14\""),
            new PipeSizeInfo("28\"",   28.0,  700,  711.2,  9.53, "14\""),
            new PipeSizeInfo("30\"",   30.0,  750,  762.0,  9.53, "16\""),
            new PipeSizeInfo("32\"",   32.0,  800,  812.8,  9.53, "16\""),
            new PipeSizeInfo("34\"",   34.0,  850,  863.6,  9.53, "18\""),
            new PipeSizeInfo("36\"",   36.0,  900,  914.4,  9.53, "18\""),
            new PipeSizeInfo("40\"",   40.0, 1000, 1016.0,  9.53, "20\""),
            new PipeSizeInfo("42\"",   42.0, 1050, 1066.8,  9.53, "20\""),
            new PipeSizeInfo("48\"",   48.0, 1200, 1219.2,  9.53, "24\""),
            new PipeSizeInfo("52\"",   52.0, 1300, 1320.8,  9.53, "24\""),
            new PipeSizeInfo("60\"",   60.0, 1500, 1524.0,  9.53, "24\""),
            new PipeSizeInfo("66\"",   66.0, 1650, 1676.4,  9.53, "24\""),
            new PipeSizeInfo("68\"",   68.0, 1700, 1727.2,  9.53, "24\""),
            new PipeSizeInfo("80\"",   80.0, 2000, 2032.0,  9.53, "24\"")
        };

        public static IList<PipeSizeInfo> AllSizes
        {
            get { return _sizes; }
        }

        public static PipeSizeInfo FromBoreMm(double boreMm)
        {
            PipeSizeInfo best = _sizes[5]; // 2" fallback
            double bestDiff = double.MaxValue;
            foreach (var s in _sizes)
            {
                double diff = Math.Abs(s.DnMm - boreMm);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = s;
                }
            }
            return best;
        }

        public static PipeSizeInfo FromOdMm(double odMm)
        {
            PipeSizeInfo best = _sizes[11]; // 6" fallback
            double bestDiff = double.MaxValue;
            foreach (var s in _sizes)
            {
                double diff = Math.Abs(s.OdMm - odMm);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = s;
                }
            }
            return best;
        }

        /// <summary>
        /// Resolves exact PipeSizeInfo from AVEVA PDMS / E3D bore text (handles inch units like "3in", "1.5in", "6\"",
        /// metric bores like "80mm", "150mm", raw numeric value + unit flag, measured OD in mm, and EPC line-tag fallback).
        /// </summary>
        public static PipeSizeInfo FromAvevaBore(string boreRaw, double boreValueMm, double odMm)
        {
            return FromAvevaBore(boreRaw, boreValueMm, odMm, null, false);
        }

        public static PipeSizeInfo FromAvevaBore(string boreRaw, double boreNumeric, double odMm, string pipeLineName, bool boreUnitIsInch)
        {
            if (!string.IsNullOrEmpty(boreRaw))
            {
                string raw = boreRaw.Trim();
                string low = raw.ToLowerInvariant();
                if (low.Contains("in") || low.Contains("\""))
                {
                    string numPart = low.Replace("inches", "").Replace("inch", "").Replace("in", "").Replace("\"", "").Trim();
                    double inches;
                    if (double.TryParse(numPart, NumberStyles.Any, CultureInfo.InvariantCulture, out inches) && inches > 0.1)
                        return FromNps(inches.ToString(CultureInfo.InvariantCulture));
                    return FromNps(numPart);
                }
                if (low.Contains("mm"))
                {
                    string numPart = low.Replace("mm", "").Trim();
                    double mmVal;
                    if (double.TryParse(numPart, NumberStyles.Any, CultureInfo.InvariantCulture, out mmVal) && mmVal >= 10.0)
                        return FromBoreMm(mmVal);
                }
            }

            if (boreNumeric > 0.1)
            {
                if (boreUnitIsInch)
                    return FromNps(boreNumeric.ToString(CultureInfo.InvariantCulture));

                // If we also have OD, use OD to disambiguate ambiguous values (e.g. 12 = 12" vs DN15)
                if (odMm >= 18.0)
                {
                    PipeSizeInfo byMm = FromBoreMm(boreNumeric);
                    PipeSizeInfo byIn = FromNps(boreNumeric.ToString(CultureInfo.InvariantCulture));
                    if (Math.Abs(byIn.OdMm - odMm) < Math.Abs(byMm.OdMm - odMm))
                        return byIn;
                    return byMm;
                }

                if (boreNumeric >= 12.0)
                    return FromBoreMm(boreNumeric);

                // Small un-suffixed value (0.5 .. 10) -> inches
                return FromNps(boreNumeric.ToString(CultureInfo.InvariantCulture));
            }

            if (odMm >= 18.0)
                return FromOdMm(odMm);

            PipeSizeInfo fromName;
            if (TryParseFromLineName(pipeLineName, out fromName))
                return fromName;

            return _sizes[11]; // 6" default
        }

        /// <summary>
        /// Parses nominal pipe size from standard EPC line numbers such as:
        /// "/CWS-03\"-042-53-A1P-N", "/100-P-6\"-A150", "/LINE-1-1/2\"-CS", "/200-DN150-K".
        /// </summary>
        public static bool TryParseFromLineName(string lineName, out PipeSizeInfo info)
        {
            info = null;
            if (string.IsNullOrEmpty(lineName)) return false;

            string s = lineName.Trim();

            // Pattern 1: explicit inch quote e.g. -03"- or -6"- or -1-1/2"- or -0.75"-
            int qIdx = s.IndexOf('"');
            if (qIdx > 0)
            {
                int start = qIdx - 1;
                while (start >= 0 && (char.IsDigit(s[start]) || s[start] == '/' || s[start] == '.'))
                    start--;
                // Allow mixed fraction like 1-1/2"
                if (start >= 1 && s[start] == '-' && char.IsDigit(s[start - 1]))
                {
                    int maybeSlash = s.IndexOf('/', start, qIdx - start);
                    if (maybeSlash > start)
                    {
                        start--;
                        while (start >= 0 && char.IsDigit(s[start])) start--;
                    }
                }
                string token = s.Substring(start + 1, qIdx - start - 1).TrimStart('0');
                if (string.IsNullOrEmpty(token)) token = "0";
                double inches = ParseInches(token);
                if (inches >= 0.4 && inches <= 80.0)
                {
                    info = FromNps(token);
                    return true;
                }
            }

            // Pattern 2: explicit DN token e.g. DN80, DN150
            string up = s.ToUpperInvariant();
            int dnIdx = up.IndexOf("DN", StringComparison.Ordinal);
            if (dnIdx >= 0 && dnIdx + 2 < up.Length && char.IsDigit(up[dnIdx + 2]))
            {
                int end = dnIdx + 2;
                while (end < up.Length && char.IsDigit(up[end])) end++;
                double dn;
                if (double.TryParse(up.Substring(dnIdx + 2, end - dnIdx - 2), NumberStyles.Any, CultureInfo.InvariantCulture, out dn) && dn >= 15 && dn <= 2000)
                {
                    info = FromBoreMm(dn);
                    return true;
                }
            }

            return false;
        }

        public static PipeSizeInfo FromNps(string nps)
        {
            if (string.IsNullOrEmpty(nps)) return _sizes[11]; // 6"
            string clean = nps.Trim().Replace("''", "\"").Replace(" ", "");
            if (!clean.EndsWith("\"")) clean += "\"";

            foreach (var s in _sizes)
            {
                if (string.Equals(s.Nps, clean, StringComparison.OrdinalIgnoreCase))
                    return s;
            }

            double val = ParseInches(nps);
            PipeSizeInfo best = _sizes[11];
            double bestDiff = double.MaxValue;
            foreach (var s in _sizes)
            {
                double diff = Math.Abs(s.Inches - val);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = s;
                }
            }
            return best;
        }

        public static double ParseInches(string nps)
        {
            if (string.IsNullOrEmpty(nps)) return 6.0;
            string s = nps.Trim().Replace("\"", "").Replace("'", "").Trim();
            if (s.Contains("-"))
            {
                string[] parts = s.Split('-');
                double whole = 0;
                double.TryParse(parts[0], NumberStyles.Any, CultureInfo.InvariantCulture, out whole);
                return whole + ParseFraction(parts[1]);
            }
            if (s.Contains("/"))
                return ParseFraction(s);

            double d = 6.0;
            double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out d);
            return d;
        }

        private static double ParseFraction(string frac)
        {
            string[] parts = frac.Split('/');
            if (parts.Length == 2)
            {
                double num, den;
                if (double.TryParse(parts[0], NumberStyles.Any, CultureInfo.InvariantCulture, out num) &&
                    double.TryParse(parts[1], NumberStyles.Any, CultureInfo.InvariantCulture, out den) &&
                    den > 0)
                {
                    return num / den;
                }
            }
            return 0.0;
        }

        /// <summary>
        /// Shoe height table per sheets AS1, AS3, DS1, DS3, DS7, DS8, GS1, GS3, S1:
        /// up to 75mm -> H=100 (b), 76..125 -> H=150 (c), 126..175 -> H=200 (d), 176+ -> H=250 (e).
        /// </summary>
        public static string GetShoeHeightCode(double insulationThicknessMm)
        {
            if (insulationThicknessMm <= 75.0) return "b";
            if (insulationThicknessMm <= 125.0) return "c";
            if (insulationThicknessMm <= 175.0) return "d";
            return "e";
        }

        public static double GetShoeHeightFromCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return 100.0;
            switch (code.Trim().ToLowerInvariant())
            {
                case "b": return 100.0;
                case "c": return 150.0;
                case "d": return 200.0;
                case "e": return 250.0;
                default: return 100.0;
            }
        }

        /// <summary>
        /// Formats NPS for PDMS element naming (no quotes or slashes in PDMS names!).
        /// E.g., "1-1/2\"" -> "1.5IN" or "01.5", "6\"" -> "6", "12\"" -> "12".
        /// For display tag (STEX on ATTA), standard coding uses e.g. 6, 1.5, 0.75 or 6".
        /// </summary>
        public static string FormatSizeForCode(string nps)
        {
            if (string.IsNullOrEmpty(nps)) return "6";
            string clean = nps.Trim().Replace("\"", "");
            // Safe for PDMS/Isodraft tag coding (avoid quotes & slashes in PDMS element names)
            if (clean == "1/2") return "0.5";
            if (clean == "3/4") return "0.75";
            if (clean == "1-1/4") return "1.25";
            if (clean == "1-1/2") return "1.5";
            if (clean == "2-1/2") return "2.5";
            if (clean == "3-1/2") return "3.5";
            return clean;
        }
    }
}
