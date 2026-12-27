using System;
using System.Collections.Generic;
using System.Linq;

namespace PipingIso.Core;

public class AsmeSpecSuggestion
{
    public string Kind { get; set; } = "";
    public string SubType { get; set; } = "";
    public string Skey { get; set; } = "";
    public string EndConnection { get; set; } = "BW";
    public string FacingOrTrim { get; set; } = "";
    public string AsmeStandard { get; set; } = "";
    public string MaterialGrade { get; set; } = "";
    public string SchOrClass { get; set; } = "";
    public string ItemCodePrefix { get; set; } = "";
    public string DescriptionTemplate { get; set; } = "";
}

public record AsmeDimensionRow(
    string Nps,
    int Dn,
    double OdMm,
    double Sch40Thk,
    double Sch80Thk,
    double Elbow90LrMm,
    double TeeCenterToEndMm,
    double FlangeOd150Mm,
    string Bolts150,
    double GateValveFl150Mm);

public static class AsmeAssistant
{
    // جدول مرجع ابعاد استاندارد ASME B36.10 / B16.9 / B16.5 / B16.10
    public static readonly AsmeDimensionRow[] StandardDimensions =
    {
        new("1/2\"", 15,  21.3,  2.77, 3.73,  38.0,  25.0,  90.0, "4 x 1/2\"",  108.0),
        new("3/4\"", 20,  26.7,  2.87, 3.91,  38.0,  29.0, 100.0, "4 x 1/2\"",  117.0),
        new("1\"",   25,  33.4,  3.38, 4.55,  38.0,  38.0, 110.0, "4 x 1/2\"",  127.0),
        new("1-1/2\"",40, 48.3,  3.68, 5.08,  57.0,  57.0, 125.0, "4 x 1/2\"",  165.0),
        new("2\"",   50,  60.3,  3.91, 5.54,  76.0,  64.0, 150.0, "4 x 5/8\"",  178.0),
        new("2-1/2\"",65, 73.0,  5.16, 7.01,  95.0,  76.0, 180.0, "4 x 5/8\"",  190.0),
        new("3\"",   80,  88.9,  5.49, 7.62, 114.0,  86.0, 190.0, "4 x 5/8\"",  203.0),
        new("4\"",  100, 114.3,  6.02, 8.56, 152.0, 105.0, 230.0, "8 x 5/8\"",  229.0),
        new("6\"",  150, 168.3,  7.11,10.97, 229.0, 143.0, 280.0, "8 x 3/4\"",  267.0),
        new("8\"",  200, 219.1,  8.18,12.70, 305.0, 178.0, 345.0, "8 x 3/4\"",  292.0),
        new("10\"", 250, 273.1,  9.27,15.09, 381.0, 216.0, 405.0, "12 x 7/8\"", 330.0),
        new("12\"", 300, 323.9,  9.53,17.48, 457.0, 254.0, 485.0, "12 x 7/8\"", 356.0),
        new("14\"", 350, 355.6,  9.53,19.05, 533.0, 279.0, 535.0, "12 x 1\"",   381.0),
        new("16\"", 400, 406.4,  9.53,21.44, 610.0, 305.0, 595.0, "16 x 1\"",   406.0),
        new("18\"", 450, 457.0,  9.53,23.83, 686.0, 343.0, 635.0, "16 x 1-1/8\"",432.0),
        new("20\"", 500, 508.0,  9.53,26.19, 762.0, 381.0, 700.0, "20 x 1-1/8\"",457.0),
        new("24\"", 600, 610.0,  9.53,30.96, 914.0, 432.0, 815.0, "20 x 1-1/4\"",508.0)
    };

    public static readonly Dictionary<string, string[]> MaterialGradesByGroup = new()
    {
        ["Pipe"] = new[]
        {
            "ASTM A106 GR.B (CS Seamless)",
            "ASTM A53 GR.B (CS ERW/Seamless)",
            "API 5L GR.B / X52 (Line Pipe)",
            "ASTM A333 GR.6 (LTCS)",
            "ASTM A312 TP304/304L (SS)",
            "ASTM A312 TP316/316L (SS)"
        },
        ["WroughtFitting"] = new[]
        {
            "ASTM A234 GR.WPB (CS)",
            "ASTM A420 GR.WPL6 (LTCS)",
            "ASTM A403 GR.WP304/304L (SS)",
            "ASTM A403 GR.WP316/316L (SS)",
            "ASTM A234 GR.WP11 (Alloy)"
        },
        ["Forged"] = new[]
        {
            "ASTM A105N (CS Forged)",
            "ASTM A350 GR.LF2 CL.1 (LTCS)",
            "ASTM A182 GR.F304/304L (SS)",
            "ASTM A182 GR.F316/316L (SS)",
            "ASTM A182 GR.F11 CL.2 (Alloy)"
        },
        ["CastValve"] = new[]
        {
            "ASTM A216 GR.WCB (CS Cast)",
            "ASTM A352 GR.LCB/LCC (LTCS Cast)",
            "ASTM A351 GR.CF8 (SS 304 Cast)",
            "ASTM A351 GR.CF8M (SS 316 Cast)",
            "ASTM A105N (Forged Body <= 2\")",
            "ASTM A182 GR.F316 (Forged SS <= 2\")"
        }
    };

    public static readonly string[] Schedules =
    {
        "SCH 40", "SCH 80", "SCH STD", "SCH XS", "SCH 10", "SCH 20", "SCH 30", "SCH 60",
        "SCH 100", "SCH 120", "SCH 140", "SCH 160", "SCH XXS", "SCH 10S", "SCH 40S", "SCH 80S"
    };

    public static readonly string[] FlangeClasses =
    {
        "CL 150", "CL 300", "CL 600", "CL 900", "CL 1500", "CL 2500"
    };

    public static readonly string[] ForgedRatings =
    {
        "CL 3000", "CL 6000", "CL 9000"
    };

    public static readonly string[] ValveDesignOptions =
    {
        "",
        "BB, OS&Y, TRIM 8 (API 600/602)",
        "WB, OS&Y, TRIM 8",
        "FULL BORE, FLOATING, FIRE SAFE (API 608)",
        "TRUNNION MOUNTED, FULL BORE (API 6D)",
        "SWING TYPE, BOLTED COVER",
        "DUAL PLATE WAFER (API 594)",
        "LUG TYPE, GEAR OPERATED (API 609)",
        "WAFER TYPE, LEVER OPERATED (API 609)"
    };

    public static string[] GetStandardsFor(string kind, string endConn)
    {
        endConn = (endConn ?? "BW").ToUpperInvariant();
        return kind switch
        {
            "Pipe" => new[] { "ASME B36.10M", "ASME B36.19M" },
            "Elbow" or "Tee" or "Cross" or "Transition" or "Cap" => endConn is "SW" or "SC"
                ? new[] { "ASME B16.11" }
                : new[] { "ASME B16.9", "ASME B16.28 (SR Elbow)" },
            "Union" or "Coupling" => new[] { "ASME B16.11", "MSS SP-83 (Union)" },
            "Flange" => new[] { "ASME B16.5", "ASME B16.47 SER.A", "ASME B16.47 SER.B", "ASME B16.36 (Orifice)" },
            "Olet" => new[] { "MSS SP-97" },
            "Spectacle blind" => new[] { "ASME B16.48" },
            "Valve" or "Safety valve" or "Control valve" => new[]
            {
                "ASME B16.34 / B16.10",
                "API 600 / ASME B16.34",
                "API 602 / ASME B16.34",
                "API 6D / ASME B16.10",
                "API 608 / ASME B16.34",
                "API 609 / ASME B16.34",
                "API 594 / ASME B16.34"
            },
            "Strainer" or "Steam trap" or "Sight glass" or "Instrument" => new[] { "ASME B16.34", "MFR STD" },
            _ => new[] { "ASME B31.3" }
        };
    }

    public static (string subName, string defaultSkey, string defaultEnd)[] GetSubTypes(string kind) => kind switch
    {
        "Pipe" => new[]
        {
            ("PIPE, SEAMLESS", "", "PL"),
            ("PIPE, ERW", "", "PL"),
            ("PIPE, EFW", "", "PL")
        },
        "Elbow" => new[]
        {
            ("ELBOW, {ANGLE} DEG LR", "ELBW", "BW"),
            ("ELBOW, 90 DEG LR", "ELBW", "BW"),
            ("ELBOW, 45 DEG LR", "ELBW", "BW"),
            ("ELBOW, 90 DEG SR", "ELBW", "BW"),
            ("ELBOW, 180 DEG RETURN LR", "EUBW", "BW"),
            ("ELBOW, 90 DEG SW", "ELSW", "SW"),
            ("ELBOW, 45 DEG SW", "ELSW", "SW"),
            ("ELBOW, 90 DEG THD (NPT)", "ELSC", "SC"),
            ("ELBOW, 45 DEG THD (NPT)", "ELSC", "SC"),
            ("MITER BEND", "MIBW", "BW")
        },
        "Tee" => new[]
        {
            ("TEE, EQUAL", "TEBW", "BW"),
            ("TEE, REDUCING", "TEBW", "BW"),
            ("TEE, SOCKET WELD", "TESW", "SW"),
            ("TEE, THREADED (NPT)", "TESC", "SC")
        },
        "Cross" => new[]
        {
            ("CROSS, EQUAL", "CRBW", "BW"),
            ("CROSS, SOCKET WELD", "CRSW", "SW")
        },
        "Transition" => new[]
        {
            ("REDUCER, CONCENTRIC", "RCBW", "BW"),
            ("REDUCER, ECCENTRIC", "REBW", "BW"),
            ("SWAGE NIPPLE, CONCENTRIC", "RCSW", "SW"),
            ("SWAGE NIPPLE, ECCENTRIC", "RESW", "SW")
        },
        "Cap" => new[]
        {
            ("CAP, BUTT WELD", "CABW", "BW"),
            ("CAP, SOCKET WELD", "CASW", "SW"),
            ("CAP, THREADED (NPT)", "CASC", "SC")
        },
        "Flange" => new[]
        {
            ("FLANGE, WELD NECK (WN)", "FLWN", "FL"),
            ("FLANGE, SLIP-ON (SO)", "FLSO", "FL"),
            ("FLANGE, SOCKET WELD (SW)", "FLSW", "FL"),
            ("FLANGE, BLIND (BL)", "FLBL", "FL"),
            ("FLANGE, THREADED (THD)", "FLSC", "FL"),
            ("FLANGE, LAP JOINT (LJ)", "FLLJ", "FL"),
            ("FLANGE, ORIFICE WN", "FLOR", "FL"),
            ("FLANGE, REDUCING", "FLRD", "FL")
        },
        "Valve" => new[]
        {
            ("GATE VALVE", "VVFL", "FL"),
            ("GLOBE VALVE", "VGFL", "FL"),
            ("BALL VALVE", "VBFL", "FL"),
            ("CHECK VALVE, SWING", "VCFL", "FL"),
            ("CHECK VALVE, DUAL PLATE WAFER", "VCFL", "FL"),
            ("CHECK VALVE, PISTON/LIFT", "VCSW", "SW"),
            ("BUTTERFLY VALVE", "VFFL", "FL"),
            ("PLUG VALVE", "VPFL", "FL"),
            ("NEEDLE VALVE", "VNSW", "SW"),
            ("DIAPHRAGM VALVE", "VDFL", "FL")
        },
        "Olet" => new[]
        {
            ("WELDOLET", "WTBW", "BW"),
            ("SOCKOLET", "SKSW", "SW"),
            ("THREDOLET (NPT)", "THSC", "SC"),
            ("LATROLET", "LABW", "BW"),
            ("SWEEPOLET", "SWBW", "BW"),
            ("NIPOLET", "NISC", "SC"),
            ("HALF COUPLING, SW", "HCSW", "SW"),
            ("HALF COUPLING, THD", "HCSC", "SC")
        },
        "Coupling" => new[]
        {
            ("FULL COUPLING, SW", "COSW", "SW"),
            ("FULL COUPLING, THD (NPT)", "COSC", "SC")
        },
        "Union" => new[]
        {
            ("UNION, SOCKET WELD", "UNSW", "SW"),
            ("UNION, THREADED (NPT)", "UNSC", "SC")
        },
        "Strainer" => new[]
        {
            ("Y-STRAINER", "STFL", "FL"),
            ("BASKET STRAINER", "STFL", "FL"),
            ("T-STRAINER", "STBW", "BW")
        },
        "Spectacle blind" => new[]
        {
            ("SPECTACLE BLIND (FIG-8)", "SBFL", "FL"),
            ("SPADE & SPACER", "SBFL", "FL")
        },
        "Safety valve" => new[]
        {
            ("PRESSURE SAFETY VALVE (PSV)", "SVFL", "FL"),
            ("PRESSURE RELIEF VALVE (PRV)", "SVFL", "FL")
        },
        "Control valve" => new[]
        {
            ("CONTROL VALVE, GLOBE TYPE", "CVFL", "FL"),
            ("PRESSURE REGULATING VALVE", "PRFL", "FL")
        },
        "Steam trap" => new[]
        {
            ("STEAM TRAP, INVERTED BUCKET", "TRSW", "SW"),
            ("STEAM TRAP, THERMODYNAMIC", "TRSW", "SW"),
            ("STEAM TRAP, FLOAT & THERMOSTATIC", "TRFL", "FL")
        },
        _ => new[] { ((kind ?? "ITEM").ToUpperInvariant(), "", "BW") }
    };

    public static AsmeSpecSuggestion SuggestFromFamily(string kind, string familyName, string typeName, string currentSkey)
    {
        string full = $"{familyName} {typeName}".ToLowerInvariant();
        bool Has(string pat) => TextMatch.Has(full, pat);

        if (string.IsNullOrWhiteSpace(kind))
            kind = GuessKindFromText(full);

        string end = "BW";
        if (Has(@"socket|\bsw\b|sockolet|s\.w")) end = "SW";
        else if (Has(@"thread|thd|\bsc\b|npt|screw|thredolet")) end = "SC";
        else if (Has(@"flang|\bfl\b|wnrf|sorf|blrf|wafer|lug\b")) end = "FL";
        else if (kind is "Valve" or "Flange" or "Strainer" or "Spectacle blind" or "Safety valve" or "Control valve") end = "FL";
        else if (kind == "Pipe") end = "PL";

        var subTypes = GetSubTypes(kind);
        var chosenSub = subTypes.First();

        if (kind == "Elbow")
        {
            if (Has(@"45"))
                chosenSub = end == "SW"
                    ? subTypes.FirstOrDefault(x => x.subName.Contains("45") && x.defaultEnd == "SW")
                    : subTypes.First(x => x.subName.Contains("45"));
            else if (Has(@"180|return"))
                chosenSub = subTypes.First(x => x.subName.Contains("180"));
            else if (Has(@"short|\bsr\b"))
                chosenSub = subTypes.First(x => x.subName.Contains("SR"));
            else if (end == "SW")
                chosenSub = subTypes.First(x => x.defaultEnd == "SW");
            else if (end == "SC")
                chosenSub = subTypes.First(x => x.defaultEnd == "SC");
        }
        else if (kind == "Transition")
        {
            if (Has(@"ecc")) chosenSub = subTypes.First(x => x.subName.Contains("ECCENTRIC"));
            else chosenSub = subTypes.First(x => x.subName.Contains("CONCENTRIC"));
        }
        else if (kind == "Tee")
        {
            if (Has(@"red")) chosenSub = subTypes.First(x => x.subName.Contains("REDUCING"));
            else if (end == "SW") chosenSub = subTypes.First(x => x.defaultEnd == "SW");
            else if (end == "SC") chosenSub = subTypes.First(x => x.defaultEnd == "SC");
        }
        else if (kind == "Flange")
        {
            if (Has(@"slip|\bso\b|sorf")) chosenSub = subTypes.First(x => x.defaultSkey == "FLSO");
            else if (Has(@"blind|\bbl\b|blrf")) chosenSub = subTypes.First(x => x.defaultSkey == "FLBL");
            else if (Has(@"socket|\bsw\b")) chosenSub = subTypes.First(x => x.defaultSkey == "FLSW");
            else if (Has(@"thread|thd|\bsc\b")) chosenSub = subTypes.First(x => x.defaultSkey == "FLSC");
            else if (Has(@"lap|\blj\b")) chosenSub = subTypes.First(x => x.defaultSkey == "FLLJ");
            else if (Has(@"orifice")) chosenSub = subTypes.First(x => x.defaultSkey == "FLOR");
        }
        else if (kind == "Valve")
        {
            string vp = SkeyCatalog.ValvePrefixFromName(full);
            string skey = vp + end;
            var match = subTypes.FirstOrDefault(x => x.defaultSkey.StartsWith(vp, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(match.subName))
                chosenSub = ("GATE VALVE", skey, end);
            else
                chosenSub = (match.subName, skey, end);
        }
        else if (kind == "Olet")
        {
            if (Has(@"sock")) { chosenSub = subTypes.First(x => x.defaultSkey == "SKSW"); end = "SW"; }
            else if (Has(@"thred|thread")) { chosenSub = subTypes.First(x => x.defaultSkey == "THSC"); end = "SC"; }
            else if (Has(@"latr")) { chosenSub = subTypes.First(x => x.defaultSkey == "LABW"); end = "BW"; }
            else if (Has(@"sweep")) { chosenSub = subTypes.First(x => x.defaultSkey == "SWBW"); end = "BW"; }
            else if (Has(@"nip")) { chosenSub = subTypes.First(x => x.defaultSkey == "NISC"); end = "SC"; }
        }

        // Guard against default tuple from FirstOrDefault
        if (string.IsNullOrEmpty(chosenSub.subName) && subTypes.Length > 0)
            chosenSub = subTypes[0];

        bool isSS316 = Has(@"316|ss316|cf8m");
        bool isSS304 = !isSS316 && Has(@"304|ss304|stainless|\bss\b|cf8");
        bool isLTCS = Has(@"ltcs|a333|wpl6|lf2|lcb");

        string matGroup = GetMaterialGroup(kind, end);
        string[] grades = MaterialGradesByGroup[matGroup];
        string grade = grades[0];
        if (isSS316) grade = grades.FirstOrDefault(g => g.Contains("316") || g.Contains("CF8M")) ?? grades[0];
        else if (isSS304) grade = grades.FirstOrDefault(g => g.Contains("304") || g.Contains("CF8")) ?? grades[0];
        else if (isLTCS) grade = grades.FirstOrDefault(g => g.Contains("LTCS")) ?? grades[0];

        string schClass = GetDefaultSchOrClass(kind, end, full, isSS316 || isSS304);
        string std = GetStandardsFor(kind, end)[0];
        if (kind == "Pipe" && (isSS316 || isSS304)) std = "ASME B36.19M";

        string extra = "";
        if (kind is "Flange" or "Spectacle blind" || (kind == "Valve" && end == "FL"))
            extra = Has(@"rtj") ? "RTJ" : Has(@"flat|\bff\b") ? "FF" : "RF";

        string finalSkey = !string.IsNullOrWhiteSpace(currentSkey) ? currentSkey : chosenSub.defaultSkey;

        var res = new AsmeSpecSuggestion
        {
            Kind = kind,
            SubType = chosenSub.subName,
            Skey = finalSkey,
            EndConnection = end,
            FacingOrTrim = extra,
            AsmeStandard = std,
            MaterialGrade = CleanMaterialName(grade),
            SchOrClass = schClass,
            ItemCodePrefix = string.IsNullOrWhiteSpace(finalSkey) ? "PIPE" : finalSkey
        };

        res.DescriptionTemplate = BuildDescription(res);
        return res;
    }

    public static string GetMaterialGroup(string kind, string end)
    {
        if (kind == "Pipe") return "Pipe";
        if (kind is "Flange" or "Olet" or "Union" or "Coupling" or "Spectacle blind") return "Forged";
        if (kind is "Valve" or "Strainer" or "Safety valve" or "Control valve" or "Steam trap") return "CastValve";
        if (end is "SW" or "SC") return "Forged";
        return "WroughtFitting";
    }

    static string GetDefaultSchOrClass(string kind, string end, string text, bool isSS)
    {
        if (TextMatch.Has(text, @"1500")) return "CL 1500";
        if (TextMatch.Has(text, @"900")) return "CL 900";
        if (TextMatch.Has(text, @"600")) return "CL 600";
        if (TextMatch.Has(text, @"300\b|cl300|300#") && !TextMatch.Has(text, @"3000")) return "CL 300";
        if (TextMatch.Has(text, @"150\b|cl150|150#")) return "CL 150";
        if (TextMatch.Has(text, @"6000")) return "CL 6000";
        if (TextMatch.Has(text, @"3000")) return "CL 3000";
        if (TextMatch.Has(text, @"sch\s*80|\bxs\b")) return isSS ? "SCH 80S" : "SCH 80";
        if (TextMatch.Has(text, @"sch\s*160")) return "SCH 160";
        if (TextMatch.Has(text, @"sch\s*10")) return isSS ? "SCH 10S" : "SCH 10";

        if (kind is "Flange" or "Spectacle blind" || end == "FL") return "CL 150";
        if (end is "SW" or "SC" || kind is "Union" or "Coupling") return "CL 3000";
        return isSS ? "SCH 40S" : "SCH 40";
    }

    public static string CleanMaterialName(string rawGrade)
    {
        if (string.IsNullOrWhiteSpace(rawGrade)) return "ASTM A234 GR.WPB";
        int idx = rawGrade.IndexOf('(');
        return idx > 0 ? rawGrade.Substring(0, idx).Trim() : rawGrade.Trim();
    }

    public static string BuildDescription(AsmeSpecSuggestion s, string valveDesign = "")
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(s.SubType))
            parts.Add(s.SubType.Trim());

        string facing = CleanMaterialName(s.FacingOrTrim ?? "");
        string endDesc = s.EndConnection switch
        {
            "BW" => "BW",
            "SW" => "SW",
            "SC" => "THD (NPT)",
            "FL" => !string.IsNullOrWhiteSpace(facing) ? $"FLANGED {facing}" : "FLANGED RF",
            "PL" => "BE",
            _ => s.EndConnection
        };

        if (s.Kind == "Flange")
        {
            if (!string.IsNullOrWhiteSpace(facing))
                parts.Add(facing);
        }
        else if (!string.IsNullOrWhiteSpace(endDesc) &&
                 (s.SubType ?? "").IndexOf(endDesc.Split(' ')[0], StringComparison.OrdinalIgnoreCase) < 0)
        {
            parts.Add(endDesc);
        }

        if (!string.IsNullOrWhiteSpace(s.SchOrClass))
            parts.Add(s.SchOrClass.Trim());

        if (!string.IsNullOrWhiteSpace(valveDesign))
            parts.Add(CleanMaterialName(valveDesign));

        if (!string.IsNullOrWhiteSpace(s.MaterialGrade))
            parts.Add(CleanMaterialName(s.MaterialGrade));

        if (!string.IsNullOrWhiteSpace(s.AsmeStandard))
            parts.Add(CleanMaterialName(s.AsmeStandard));

        return string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    static string GuessKindFromText(string full)
    {
        if (TextMatch.Has(full, @"elbow|bend")) return "Elbow";
        if (TextMatch.Has(full, @"\btee\b")) return "Tee";
        if (TextMatch.Has(full, @"reducer|swage|transition")) return "Transition";
        if (TextMatch.Has(full, @"flange")) return "Flange";
        if (TextMatch.Has(full, @"cap\b")) return "Cap";
        if (TextMatch.Has(full, @"olet|weldolet|sockolet|thredolet")) return "Olet";
        if (SkeyCatalog.IsInlineItemName(full))
            return SkeyCatalog.KindForPrefix(SkeyCatalog.ValvePrefixFromName(full));
        return "Pipe";
    }
}
