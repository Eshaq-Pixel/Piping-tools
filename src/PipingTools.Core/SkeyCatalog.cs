namespace PipingIso.Core;

public class SkeyInfo
{
    public string Code { get; set; }
    public string Description { get; set; }
    public string Category { get; set; }     // Elbow / Bend / Tee / Reducer / Valve / Flange / Union / Coupling
    public string EndType { get; set; }      // BW SW FL SC CP PL
    public string Symbol { get; set; }       // نام نماد در symbols.json (خالی = با هندسه کشیده می‌شود)
    public string Note { get; set; }
}

/// کاتالوگ SKEY: دو حرف اول = نوع قطعه، دو حرف آخر = نوع انتها (طبق Isogen SKEY Reference).
/// مرجع رسمی کامل: https://docs.hexagonppm.com/go/SKEY
public static class SkeyCatalog
{
    public const string ReferenceUrl = "https://docs.hexagonppm.com/go/SKEY";

    static readonly (string code, string name)[] Ends =
    {
        ("BW", "butt weld"), ("SW", "socket weld"), ("FL", "flanged"), ("SC", "screwed"), ("CP", "compression"), ("PL", "plain end")
    };

    // کدهایی که مستقیم در مستندات Isogen دیده شده‌اند
    static readonly HashSet<string> FromDocs = new()
    {
        "ELBW","ETBW","EUBW","ELCP","ETCP","EBSC","ELSC","ETSC","ELSW","ETSW","BEFL","BTFL","BUFL","MIFL","MTFL","MIBW","MTBW","VGFL"
    };

    // کدهای اولت از مرجع ISODRAFT شرکت AVEVA (خانوادهٔ مشابه Isogen)
    static readonly HashSet<string> FromAveva = new() { "WTBW", "SKSW", "THSC", "HCSC", "HCSW", "LABW", "LASW", "LASC", "NISC", "NIPL", "SWBW", "ITFL" };

    /// قابل انتخاب در ستون Kind (Manager > Families)
    public static readonly string[] Kinds =
    {
        "", "Pipe", "Elbow", "Tee", "Cross", "Transition", "Valve", "Strainer", "Safety valve", "Control valve", "Steam trap",
        "Sight glass", "Expansion joint", "Hose", "Spectacle blind", "Instrument", "Flange", "Union", "Coupling", "Olet", "Support"
    };

    /// پیشوند SKEY برای Kindهای خاص (null = Kind پیشوند مشخصی ندارد، مثلاً Valve که از روی نام تشخیص داده می‌شود)
    public static string PrefixForKind(string kind) => kind switch
    {
        "Strainer" => "ST", "Safety valve" => "SV", "Control valve" => "CV", "Steam trap" => "TR", "Sight glass" => "SG",
        "Expansion joint" => "EJ", "Hose" => "HO", "Spectacle blind" => "SB", "Instrument" => "IN", _ => null
    };

    public static string KindForPrefix(string prefix) => prefix switch
    {
        "ST" or "FT" => "Strainer", "SV" => "Safety valve", "CV" or "PR" => "Control valve", "TR" => "Steam trap",
        "SG" => "Sight glass", "EJ" => "Expansion joint", "HO" => "Hose", "SB" => "Spectacle blind", "IN" or "OR" => "Instrument",
        _ => "Valve"
    };

    /// نام یک قطعهٔ درون‌خطی (شیر، استرینر، تله، ...) است، حتی اگر کلمهٔ flanged هم در نامش باشد
    public static bool IsInlineItemName(string name) => TextMatch.Has(name,
        @"strainer|\bfilter|valve|\bprv\b|\bpsv\b|steam\s*trap|\btrap\b|sight|view\s*glass|expansion\s*joint|bellows|\bhose\b|spectacle|orifice|regulat|\bnrv\b|instrument|transmitter|gauge");

    /// حدس پیشوند SKEY (دو حرف اول) از نام Family/Type یک قطعهٔ درون‌خطی (شیر، استرینر، تله، ...). پیش‌فرض: VV (گیت).
    public static string ValvePrefixFromName(string name)
    {
        string t = (name ?? "").ToLowerInvariant();
        bool Has(string pattern) => TextMatch.Has(t, pattern);
        if (Has(@"strainer")) return "ST";
        if (Has(@"\bfilter")) return "FT";
        if (Has(@"safety|relief|\bprv\b|\bpsv\b|\bprsv\b")) return "SV";
        if (Has(@"control")) return "CV";
        if (Has(@"regulat")) return "PR";
        if (Has(@"steam\s*trap|\btrap\b")) return "TR";
        if (Has(@"sight|view\s*glass")) return "SG";
        if (Has(@"expansion\s*joint|bellows")) return "EJ";
        if (Has(@"\bhose\b|flexible")) return "HO";
        if (Has(@"spectacle|figure\s*8")) return "SB";
        if (Has(@"orifice")) return "OR";
        if (Has(@"gate")) return "VV";
        if (Has(@"globe")) return "VG";
        if (Has(@"check|\bnrv\b|non.?return")) return "VC";
        if (Has(@"ball")) return "VB";
        if (Has(@"butterfly|\bbfly\b")) return "VF";
        if (Has(@"\bplug\b")) return "VP";
        if (Has(@"needle")) return "VN";
        if (Has(@"diaphragm")) return "VD";
        if (Has(@"\bangle\b")) return "VA";
        if (Has(@"instrument|transmitter|gauge|meter")) return "IN";
        return "VV";
    }

    public static List<SkeyInfo> Default()
    {
        var l = new List<SkeyInfo>();
        void Add(string code, string desc, string cat, string sym = "", string note = null)
        {
            string end = code.Substring(code.Length - 2);
            l.Add(new SkeyInfo
            {
                Code = code, Description = desc, Category = cat, EndType = end, Symbol = sym,
                Note = note ?? (FromDocs.Contains(code) ? "Isogen reference" : FromAveva.Contains(code) ? "AVEVA ISODRAFT reference - verify with Isogen" : "Common convention - verify with your SKEY standard")
            });
        }

        // --- زانو و خم ---
        Add("ELBW", "Elbow 90/45 - butt weld", "Elbow");
        Add("ETBW", "Elbow - butt weld, with a connection", "Elbow");
        Add("EUBW", "Elbow 180 return (U) - butt weld", "Elbow");
        Add("ELSW", "Elbow - socket weld", "Elbow");
        Add("ETSW", "Elbow - socket weld, with a connection", "Elbow");
        Add("ELSC", "Elbow - screwed, female ends", "Elbow");
        Add("EBSC", "Elbow - screwed, male ends", "Elbow");
        Add("ETSC", "Elbow - screwed, with a connection", "Elbow");
        Add("ELCP", "Elbow - compression", "Elbow");
        Add("ETCP", "Elbow - compression, with a connection", "Elbow");
        Add("BEFL", "Bend - flanged (all angles)", "Bend");
        Add("BTFL", "Bend - flanged, with a connection", "Bend");
        Add("BUFL", "Bend - flanged, 180 return (U)", "Bend");
        Add("MIFL", "Bend - miter, flanged", "Bend");
        Add("MIBW", "Bend - miter, butt weld", "Bend");

        // --- سه‌راهی ---
        foreach (var (e, n) in Ends.Where(x => x.code != "PL")) Add("TE" + e, "Tee - " + n, "Tee");

        // --- تبدیل ---
        foreach (var (e, n) in Ends) Add("RC" + e, "Reducer concentric - " + n, "Reducer", "REDUCER");
        foreach (var (e, n) in Ends) Add("RE" + e, "Reducer eccentric - " + n, "Reducer", "REDUCER_ECC");

        // --- شیرها ---
        var valves = new (string p, string name, string sym)[]
        {
            ("VV","Gate valve","GATE"), ("VG","Globe valve","GLOBE"), ("VC","Check valve","CHECK"),
            ("VB","Ball valve","BALL"), ("VF","Butterfly valve","BUTTERFLY"), ("VP","Plug valve","PLUG"),
            ("VN","Needle valve","NEEDLE"), ("VD","Diaphragm valve","DIAPHRAGM")
        };
        foreach (var v in valves)
            foreach (var (e, n) in Ends.Where(x => x.code is "BW" or "SW" or "FL" or "SC"))
                Add(v.p + e, v.name + " - " + n, "Valve", v.sym);
        Add("XVFL", "Multi-part valve (control / safety / special) - flanged", "Valve", "CONTROL");
        Add("XVBW", "Multi-part valve (control / safety / special) - butt weld", "Valve", "CONTROL");

        // --- more valves, strainers and in-line items (category "Valve" = in-line symbol with a gap in the pipe) ---
        const string conv = "Added by convention (2 letters = item, 2 letters = end) - not verified against the Isogen SKEY reference; edit it in the SKEY catalog if your standard differs";
        var inline = new (string p, string name, string sym, string[] ends)[]
        {
            ("VA", "Angle valve",                          "GLOBE",      new[] { "BW", "SW", "FL", "SC" }),
            ("ST", "Strainer (Y / basket)",                "STRAINER",   new[] { "BW", "SW", "FL", "SC" }),
            ("FT", "Filter",                               "STRAINER",   new[] { "BW", "SW", "FL", "SC" }),
            ("SV", "Safety / relief valve",                "SAFETY",     new[] { "BW", "SW", "FL", "SC" }),
            ("CV", "Control valve",                        "CONTROL",    new[] { "BW", "SW", "FL", "SC" }),
            ("PR", "Pressure regulator / reducing valve",  "CONTROL",    new[] { "BW", "SW", "FL", "SC" }),
            ("TR", "Steam trap",                           "TRAP",       new[] { "BW", "SW", "FL", "SC" }),
            ("SG", "Sight glass",                          "SIGHT",      new[] { "SW", "FL", "SC" }),
            ("EJ", "Expansion joint / bellows",            "BELLOWS",    new[] { "BW", "FL" }),
            ("HO", "Flexible hose",                        "HOSE",       new[] { "FL", "SC", "CP" }),
            ("SB", "Spectacle blind",                      "SPECTACLE",  new[] { "FL" }),
            ("IN", "In-line instrument (flow meter, etc.)", "INSTRUMENT", new[] { "BW", "SW", "FL", "SC" }),
            ("OR", "Orifice plate / flow element",         "INSTRUMENT", new[] { "FL" }),
        };
        foreach (var it in inline)
            foreach (var e in it.ends)
            {
                string en = Ends.First(x => x.code == e).name;
                Add(it.p + e, it.name + " - " + en, "Valve", it.sym, conv);
            }

        // --- اولت‌ها (Tap در Revit) ---
        Add("WTBW", "Olet - weldolet, butt weld", "Olet", "WELDOLET");
        Add("SKSW", "Olet - sockolet, socket weld", "Olet", "SOCKOLET");
        Add("THSC", "Olet - thredolet, screwed", "Olet", "THREDOLET");
        Add("HCSC", "Olet - half coupling, screwed", "Olet", "HALF_COUPLING");
        Add("HCSW", "Olet - half coupling, socket weld", "Olet", "HALF_COUPLING");
        Add("LABW", "Olet - latrolet, butt weld", "Olet", "WELDOLET");
        Add("LASW", "Olet - latrolet, socket weld", "Olet", "SOCKOLET");
        Add("LASC", "Olet - latrolet, screwed", "Olet", "THREDOLET");
        Add("NISC", "Olet - nipolet, screwed", "Olet", "NIPOLET");
        Add("NIPL", "Olet - nipolet, plain end", "Olet", "NIPOLET");
        Add("SWBW", "Olet - sweepolet, butt weld", "Olet", "WELDOLET");
        Add("ITFL", "Olet - instrument connection, flanged", "Olet", "NIPOLET");

        // --- ساپورت‌ها: کد داخلی این برنامه؛ SKEY رسمی ساپورت در Isogen تأیید نشده، با استاندارد خودتان عوض کنید ---
        void Sup(string code, string desc, string sym) => l.Add(new SkeyInfo
        {
            Code = code, Description = desc, Category = "Support", EndType = "", Symbol = sym,
            Note = "Internal code - Isogen support SKEY not verified, replace with your standard"
        });
        Sup("SPRT", "Support - rest / shoe (under the pipe)", "REST");
        Sup("SPHG", "Support - hanger (rod from above)", "HANGER");
        Sup("SPSP", "Support - spring hanger", "SPRING");
        Sup("SPGD", "Support - guide (lateral restraint)", "GUIDE");
        Sup("SPAN", "Support - anchor (fixed point)", "ANCHOR");

        // --- فلنج، یونیون، کوپلینگ ---
        Add("FLWN", "Flange - weld neck", "Flange", "FLANGE_WN");
        Add("FLSO", "Flange - slip-on", "Flange", "FLANGE_SO");
        Add("FLSW", "Flange - socket weld", "Flange", "FLANGE");
        Add("FLSC", "Flange - screwed", "Flange", "FLANGE");
        Add("FLLJ", "Flange - lap joint", "Flange", "FLANGE");
        Add("FLBL", "Flange - blind", "Flange", "FLANGE");
        Add("FLOR", "Flange - orifice", "Flange", "FLANGE", "Added by convention - not verified against the Isogen SKEY reference");
        Add("FLRD", "Flange - reducing", "Flange", "FLANGE", "Added by convention - not verified against the Isogen SKEY reference");
        Add("UNSC", "Union - screwed", "Union", "UNION");
        Add("UNSW", "Union - socket weld", "Union", "UNION");
        Add("COSW", "Coupling - socket weld", "Coupling", "COUPLING");
        Add("COSC", "Coupling - screwed", "Coupling", "COUPLING");
        return l;
    }
}
