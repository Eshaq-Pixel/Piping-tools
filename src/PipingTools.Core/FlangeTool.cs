using System;
using System.Collections.Generic;
using System.Linq;

namespace PipingIso.Core;

public static class FlangeTool
{
    public const string Asme150 = "ASME150";
    public const string Asme300 = "ASME300";
    public const string Asme600 = "ASME600";
    public const string Asme900 = "ASME900";
    public const string Pn10 = "PN10";
    public const string Pn16 = "PN16";
    public const string Pn25 = "PN25";
    public const string Pn40 = "PN40";

    public static readonly (string Code, string Display)[] Ratings =
    {
        (Asme150, "ASME B16.5 Class 150"),
        (Asme300, "ASME B16.5 Class 300"),
        (Asme600, "ASME B16.5 Class 600"),
        (Asme900, "ASME B16.5 Class 900"),
        (Pn10,    "EN 1092-1 / DIN PN10"),
        (Pn16,    "EN 1092-1 / DIN PN16"),
        (Pn25,    "EN 1092-1 / DIN PN25"),
        (Pn40,    "EN 1092-1 / DIN PN40")
    };

    static readonly (double nb, double t, int bolts)[] TableAsme150 =
    {
        (15, 11.2, 4), (20, 12.7, 4), (25, 14.3, 4), (32, 15.9, 4), (40, 17.5, 4), (50, 19.1, 4), (65, 22.3, 4),
        (80, 23.9, 4), (90, 23.9, 8), (100, 23.9, 8), (125, 23.9, 8), (150, 25.4, 8), (200, 28.6, 8), (250, 30.2, 12),
        (300, 31.8, 12), (350, 35.1, 12), (400, 36.6, 16), (450, 39.7, 16), (500, 42.9, 20), (600, 47.8, 20)
    };

    static readonly (double nb, double t, int bolts)[] TableAsme300 =
    {
        (15, 14.2, 4), (20, 15.7, 4), (25, 17.5, 4), (32, 19.1, 4), (40, 20.6, 4), (50, 22.4, 8), (65, 25.4, 8),
        (80, 28.4, 8), (100, 31.8, 8), (125, 35.1, 8), (150, 36.6, 12), (200, 41.1, 12), (250, 47.8, 16),
        (300, 50.8, 16), (350, 53.8, 20), (400, 57.2, 20), (450, 60.5, 24), (500, 63.5, 24), (600, 69.9, 24)
    };

    static readonly (double nb, double t, int bolts)[] TableAsme600 =
    {
        (15, 14.2, 4), (20, 15.7, 4), (25, 17.5, 4), (32, 20.6, 4), (40, 22.4, 4), (50, 25.4, 8), (65, 28.4, 8),
        (80, 31.8, 8), (100, 38.1, 8), (125, 44.5, 8), (150, 47.8, 12), (200, 55.6, 12), (250, 63.5, 16),
        (300, 66.5, 20), (350, 69.9, 20), (400, 76.2, 20), (450, 82.6, 20), (500, 88.9, 24), (600, 101.6, 24)
    };

    static readonly (double nb, double t, int bolts)[] TablePn10 =
    {
        (15, 14, 4), (20, 16, 4), (25, 16, 4), (32, 18, 4), (40, 18, 4), (50, 18, 4), (65, 18, 4),
        (80, 20, 8), (100, 20, 8), (125, 22, 8), (150, 22, 8), (200, 24, 8), (250, 26, 12), (300, 26, 12),
        (350, 26, 16), (400, 26, 16), (450, 28, 20), (500, 28, 20), (600, 28, 20)
    };

    static readonly (double nb, double t, int bolts)[] TablePn16 =
    {
        (15, 14, 4), (20, 16, 4), (25, 16, 4), (32, 18, 4), (40, 18, 4), (50, 20, 4), (65, 20, 8),
        (80, 22, 8), (100, 24, 8), (125, 26, 8), (150, 26, 8), (200, 29, 12), (250, 31, 12), (300, 32, 12),
        (350, 35, 16), (400, 37, 16), (450, 40, 20), (500, 42, 20), (600, 48, 20)
    };

    static readonly (double nb, double t, int bolts)[] TablePn25 =
    {
        (15, 16, 4), (20, 18, 4), (25, 18, 4), (32, 20, 4), (40, 20, 4), (50, 22, 4), (65, 22, 8),
        (80, 24, 8), (100, 26, 8), (125, 28, 8), (150, 30, 8), (200, 32, 12), (250, 35, 12), (300, 38, 16),
        (350, 42, 16), (400, 45, 16), (450, 48, 20), (500, 51, 20), (600, 58, 20)
    };

    static readonly (double nb, double t, int bolts)[] TablePn40 =
    {
        (15, 16, 4), (20, 18, 4), (25, 18, 4), (32, 20, 4), (40, 20, 4), (50, 22, 4), (65, 24, 8),
        (80, 26, 8), (100, 28, 8), (125, 30, 8), (150, 34, 8), (200, 38, 12), (250, 42, 12), (300, 46, 16),
        (350, 50, 16), (400, 54, 16), (450, 57, 20), (500, 60, 20), (600, 68, 20)
    };

    public const string StockFlangeAsme = "FLANGE, WN, RF, CL 150, ASME B16.5 {ND} NB";
    public const string StockGasketAsme = "GASKET, FLAT RING, CL 150, ASME B16.21 {ND} NB";
    public const string StockBoltAsme = "STUD BOLT WITH 2 HEAVY HEX NUTS, ASME B18.2 {ND} NB";
    static readonly string[] StockTexts =
    {
        StockFlangeAsme, StockGasketAsme, StockBoltAsme,
        "GASKET, FLAT RING, CL 150 {ND} NB", "STUD BOLT SET WITH 2 HEAVY HEX NUTS {ND} NB"
    };
    public static bool IsStockAsme(string text) => StockTexts.Contains(text);

    public static string Normalize(string rating)
    {
        string r = (rating ?? "").Trim().ToUpperInvariant();
        if (Ratings.Any(x => x.Code == r)) return r;
        if (r.Contains("300")) return Asme300;
        if (r.Contains("600")) return Asme600;
        if (r.Contains("900")) return Asme900;
        if (r.Contains("PN10")) return Pn10;
        if (r.Contains("PN16")) return Pn16;
        if (r.Contains("PN25")) return Pn25;
        if (r.Contains("PN40")) return Pn40;
        return Asme150;
    }

    public static int IndexOf(string rating)
    {
        string norm = Normalize(rating);
        for (int i = 0; i < Ratings.Length; i++)
        {
            if (Ratings[i].Code == norm) return i;
        }
        return 0;
    }

    public static bool IsEnPn(string rating) => Normalize(rating).StartsWith("PN", StringComparison.Ordinal);

    public static string ShortRating(string rating) => Normalize(rating) switch
    {
        Asme300 => "CL300", Asme600 => "CL600", Asme900 => "CL900",
        Pn10 => "PN10", Pn16 => "PN16", Pn25 => "PN25", Pn40 => "PN40",
        _ => "CL150"
    };

    public static string DefaultFlangeDesc(string rating)
    {
        string r = Normalize(rating);
        if (IsEnPn(r)) return $"FLANGE, WN, RF, {r}, EN 1092-1 {{ND}} NB";
        string cl = r.Replace("ASME", "CL ");
        return $"FLANGE, WN, RF, {cl}, ASME B16.5 {{ND}} NB";
    }

    public static string DefaultGasketDesc(string rating)
    {
        string r = Normalize(rating);
        if (IsEnPn(r)) return $"GASKET, FLAT RING, {r}, EN 1514-1 {{ND}} NB";
        string cl = r.Replace("ASME", "CL ");
        return $"GASKET, FLAT RING, {cl}, ASME B16.21 {{ND}} NB";
    }

    public static string DefaultBoltDesc(string rating)
    {
        string r = Normalize(rating);
        if (IsEnPn(r)) return $"STUD BOLT SET, {r}, EN 1515-4 {{ND}} NB";
        return StockBoltAsme;
    }

    static (double nb, double t, int bolts)[] GetTable(string rating) => Normalize(rating) switch
    {
        Asme300 => TableAsme300,
        Asme600 or Asme900 => TableAsme600,
        Pn10 => TablePn10,
        Pn16 => TablePn16,
        Pn25 => TablePn25,
        Pn40 => TablePn40,
        _ => TableAsme150
    };

    static (double nb, double t, int bolts) Nearest(double nb, string rating) =>
        GetTable(rating).OrderBy(r => Math.Abs(r.nb - nb)).First();
    public static double Thickness(double nbMm, string rating = Asme150) => Nearest(nbMm, rating).t;
    public static int Bolts(double nbMm, string rating = Asme150) => Nearest(nbMm, rating).bolts;

    static bool Near(Vec3 a, Vec3 b, double tol = 1.5) => (a - b).Length < tol;

    public static bool IsFlangedValve(Component c)
    {
        if (c.Type != CompType.Valve) return false;
        string sk = (c.Skey ?? "").ToUpperInvariant();
        if (sk.EndsWith("FL") || sk.Contains("FL")) return true;
        if (string.Equals(c.EndType1, "FL", StringComparison.OrdinalIgnoreCase)
            || string.Equals(c.EndType2, "FL", StringComparison.OrdinalIgnoreCase))
            return true;
        // threaded / socket valves are never treated as flanged
        if (sk.EndsWith("SC") || sk.EndsWith("SW") || sk.EndsWith("TH") || sk.EndsWith("NPT"))
            return false;
        string d = (c.Description ?? "").ToLowerInvariant();
        if (d.Contains("thread") || d.Contains("socket") || d.Contains("npt") || d.Contains("screw"))
            return false;
        return d.Contains("flang") || d.Contains("pn10") || d.Contains("pn16") || d.Contains("pn25")
            || d.Contains("pn40") || d.Contains("cl150") || d.Contains("cl 150") || d.Contains("cl300")
            || d.Contains("cl 300") || d.Contains("cl600") || d.Contains("class 150") || d.Contains("class 300")
            || d.Contains("fig205") || d.Contains("wafer") || d.Contains("raised face") || d.Contains(" rf ")
            || d.Contains("asme b16.34") || d.Contains("asme b16.5");
    }

    public static string FlangeSkeyFromSettings(ProjectSettings st, out string desc)
    {
        string skey = "FLWN";
        var fam = st?.FindFamily(st.FlangeFamilyKey ?? "");
        if (fam == null && st != null)
            fam = st.Families.FirstOrDefault(x => !x.Ignore && x.EndType == "FL" && !string.IsNullOrEmpty(x.Skey) && x.Skey.StartsWith("FL", StringComparison.OrdinalIgnoreCase));
        if (fam != null && (fam.Skey == "FLSO" || fam.Skey == "FLSW" || fam.Skey == "FLWN"))
            skey = fam.Skey;

        desc = st?.FlangeDescEff() ?? DefaultFlangeDesc(null);
        if (skey == "FLSO") desc = desc.Replace("FLANGE, WN", "FLANGE, SO");
        else if (skey == "FLSW") desc = desc.Replace("FLANGE, WN", "FLANGE, SW");
        return skey;
    }

    public static PipeLine Apply(PipeLine line, ProjectSettings st)
    {
        var items = line.Items.Select(c => c.Clone()).ToList();
        var added = new List<Component>();
        var notes = new List<string>();
        string flDesc;
        string flSkey = FlangeSkeyFromSettings(st, out flDesc);

        foreach (var v in items.Where(c => c.Type == CompType.Valve).ToList())
        {
            Vec3 vAxis = (v.End2 - v.End1).Unit();
            foreach (bool first in new[] { true, false })
            {
                Vec3 face = first ? v.End1 : v.End2;
                Vec3 outDir = first ? vAxis * -1 : vAxis;
                double nb = first ? v.Bore1 : v.Bore2;

                if (items.Concat(added).Any(c => c.Type == CompType.Flange && (Near(c.End1, face, 2.0) || Near(c.End2, face, 2.0))))
                {
                    if (v.Skey != null && v.Skey.Length >= 4 && !v.Skey.EndsWith("FL", StringComparison.OrdinalIgnoreCase))
                        v.Skey = v.Skey.Substring(0, v.Skey.Length - 2) + "FL";
                    continue;
                }

                Component gapPipe = null;
                Vec3 pipeNearEnd = default;

                foreach (var p in items.Where(x => x.Type == CompType.Pipe))
                {
                    foreach (var pe in new[] { p.End1, p.End2 })
                    {
                        Vec3 diff = pe - face;
                        double dist = diff.Length;
                        double proj = diff.Dot(outDir);
                        double lateral = (diff - outDir * proj).Length;
                        if (dist >= 4.0 && dist <= 65.0 && proj > 2.0 && lateral < 3.0)
                        {
                            gapPipe = p; pipeNearEnd = pe; break;
                        }
                    }
                    if (gapPipe != null) break;
                }

                if (gapPipe != null)
                {
                    if (v.Skey != null && v.Skey.Length >= 4)
                        v.Skey = v.Skey.Substring(0, v.Skey.Length - 2) + "FL";
                    else v.Skey = "VVFL";

                    var f = new Component
                    {
                        Type = CompType.Flange, Skey = flSkey, Description = flDesc,
                        End1 = pipeNearEnd, End2 = face,
                        Bore1 = nb, Bore2 = nb,
                        ElementId = v.ElementId, Material = v.Material, SchClass = v.SchClass
                    };
                    added.Add(f);
                    continue;
                }

                if (st != null && st.AutoFlanges && IsFlangedValve(v))
                {
                    if (v.Skey != null && v.Skey.Length >= 4)
                        v.Skey = v.Skey.Substring(0, v.Skey.Length - 2) + "FL";

                    double t = Thickness(nb, st?.FlangeRating);
                    Vec3 far;
                    bool pipeHere = items.Any(c => c.Type == CompType.Pipe && (Near(c.End1, face) || Near(c.End2, face)) && (c.End2 - c.End1).Length > t + 20);
                    if (!pipeHere && items.Any(c => !ReferenceEquals(c, v) && c.Type != CompType.Pipe && c.Type != CompType.Support
                                                    && (Near(c.End1, face, 2.0) || Near(c.End2, face, 2.0))))
                    {
                        notes.Add($"valve [{v.ElementId}] on DN{Math.Round(nb)}: no flange added on this side because a fitting or valve is directly connected - add a pipe spacer, or insert the flange in the model");
                        continue;
                    }
                    var pipe = items.FirstOrDefault(c => c.Type == CompType.Pipe && (Near(c.End1, face) || Near(c.End2, face))
                                                         && (c.End2 - c.End1).Length > t + 20);
                    if (pipe != null)
                    {
                        if (Near(pipe.End1, face)) { pipe.End1 = face + (pipe.End2 - pipe.End1).Unit() * t; far = pipe.End1; }
                        else { pipe.End2 = face + (pipe.End1 - pipe.End2).Unit() * t; far = pipe.End2; }
                    }
                    else far = face + outDir * t;

                    var f = new Component
                    {
                        Type = CompType.Flange, Skey = flSkey, Description = flDesc, End1 = far, End2 = face, Bore1 = nb, Bore2 = nb,
                        ElementId = v.ElementId, Material = v.Material, SchClass = v.SchClass
                    };
                    added.Add(f);
                }
            }
        }

        items.AddRange(added);
        return new PipeLine { Reference = line.Reference, Items = items, Info = line.Info, PcfBolts = line.PcfBolts, Notes = line.Notes.Concat(notes).ToList() };
    }
}

public static class FlangeJoints
{
    static bool Touch(Vec3 p, Component c) =>
        (c.End1 - p).Length < 15.0 || (c.End2 - p).Length < 15.0 || (c.Branch1 is Vec3 b && (b - p).Length < 15.0);

    public static bool IsWaferValve(Component c)
    {
        if (c == null || c.Type != CompType.Valve) return false;
        string sk = (c.Skey ?? "").ToUpperInvariant();
        string desc = (c.Description ?? "").ToLowerInvariant();
        if (sk.StartsWith("VF") && !desc.Contains("double flanged")) return true;
        return desc.Contains("wafer") || sk == "SBFL" || sk.StartsWith("OR");
    }

    static double GasketWeight(List<Component> all, Component f, Vec3 e)
    {
        bool valve = false, flange = false;
        foreach (var c in all)
        {
            if (ReferenceEquals(c, f) || c.Type == CompType.Support || !Touch(e, c)) continue;
            if (c.Type == CompType.Valve) valve = true;
            else if (c.Type == CompType.Flange) flange = true;
        }
        return valve ? 1.0 : flange ? 0.5 : 0.0;
    }

    static double BoltWeight(List<Component> all, Component f, Vec3 e)
    {
        Component adjValve = null;
        bool flange = false;
        foreach (var c in all)
        {
            if (ReferenceEquals(c, f) || c.Type == CompType.Support || !Touch(e, c)) continue;
            if (c.Type == CompType.Valve) adjValve = c;
            else if (c.Type == CompType.Flange) flange = true;
        }
        if (adjValve != null)
        {
            return IsWaferValve(adjValve) ? 0.5 : 1.0;
        }
        return flange ? 0.5 : 0.0;
    }

    public static int Joints(IEnumerable<Component> all, IEnumerable<Component> flanges)
    {
        var list = all.ToList();
        double sum = 0;
        foreach (var f in flanges) sum += GasketWeight(list, f, f.End1) + GasketWeight(list, f, f.End2);
        return Math.Max(1, (int)Math.Round(sum));
    }

    public static int BoltSets(IEnumerable<Component> all, IEnumerable<Component> flanges)
    {
        var list = all.ToList();
        double sum = 0;
        foreach (var f in flanges) sum += BoltWeight(list, f, f.End1) + BoltWeight(list, f, f.End2);
        return Math.Max(1, (int)Math.Round(sum));
    }
}