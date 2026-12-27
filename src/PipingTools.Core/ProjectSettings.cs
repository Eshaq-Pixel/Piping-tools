using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PipingIso.Core;

public class LineInfo
{
    public string Name { get; set; } = "";
    public bool Include { get; set; } = true;
    public int Sheets { get; set; } = 0;
    public string Service { get; set; } = "";
    public string PipeSpec { get; set; } = "";
    public string Pressure { get; set; } = "";
    public string Temperature { get; set; } = "";
    public string PidNo { get; set; } = "";
    public string InsulationSpec { get; set; } = "";
    public string InsulationThk { get; set; } = "";
    public string FromNozzle { get; set; } = "";
    public string ToNozzle { get; set; } = "";
    public string WeldType { get; set; } = "Shop"; // Shop | Field | Auto

    public static readonly string[] Fields = { "Service", "PipeSpec", "Pressure", "Temperature", "PidNo", "InsulationSpec", "InsulationThk", "FromNozzle", "ToNozzle", "WeldType" };

    public string Get(string f)
    {
        switch (f)
        {
            case "Service": return Service;
            case "PipeSpec": return PipeSpec;
            case "Pressure": return Pressure;
            case "Temperature": return Temperature;
            case "PidNo": return PidNo;
            case "InsulationSpec": return InsulationSpec;
            case "InsulationThk": return InsulationThk;
            case "FromNozzle": return FromNozzle;
            case "ToNozzle": return ToNozzle;
            case "WeldType": return string.IsNullOrWhiteSpace(WeldType) ? "Shop" : WeldType;
            default: return null;
        }
    }

    public void Set(string f, string v)
    {
        switch (f)
        {
            case "Service": Service = v; break;
            case "PipeSpec": PipeSpec = v; break;
            case "Pressure": Pressure = v; break;
            case "Temperature": Temperature = v; break;
            case "PidNo": PidNo = v; break;
            case "InsulationSpec": InsulationSpec = v; break;
            case "InsulationThk": InsulationThk = v; break;
            case "FromNozzle": FromNozzle = v; break;
            case "ToNozzle": ToNozzle = v; break;
            case "WeldType": WeldType = string.IsNullOrWhiteSpace(v) ? "Shop" : v.Trim(); break;
        }
    }
}

public class FamilyEntry
{
    public string Key { get; set; } = "";
    public string Category { get; set; } = "";
    public string Family { get; set; } = "";
    public string Type { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Role { get; set; } = "";
    public string Skey { get; set; } = "";
    public string Symbol { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public string Description { get; set; } = "";
    public string Material { get; set; } = "";
    public string SchClass { get; set; } = "";
    public string EndType { get; set; } = "";
    public bool Ignore { get; set; } = false;

    public FamilyEntry Clone() => (FamilyEntry)MemberwiseClone();
}

public class ProjectSettings
{
    public string LineNumberParam { get; set; } = "ISO Line Number";
    public Dictionary<string, string> InfoParams = new()
    {
        ["Service"] = "ISO Service",
        ["PipeSpec"] = "ISO Pipe Spec",
        ["Pressure"] = "ISO Max Pressure",
        ["Temperature"] = "ISO Max Temperature",
        ["PidNo"] = "ISO PID No",
        ["InsulationSpec"] = "ISO Insulation Spec",
        ["InsulationThk"] = "ISO Insulation Thk",
        ["FromNozzle"] = "ISO From Nozzle",
        ["ToNozzle"] = "ISO To Nozzle",
        ["WeldType"] = "ISO Weld Type"
    };
    public string Project { get; set; } = "";
    public string OutputDir { get; set; } = "";
    public string Sheet { get; set; } = "A3";
    public int North { get; set; } = 0;
    public string ElbowStyle { get; set; } = "";
    public string DimMode { get; set; } = "segments";
    public bool AutoFlanges { get; set; } = true;
    public string FlangeRating { get; set; } = FlangeTool.Asme150;
    public string FlangeFamilyKey { get; set; } = "";
    public bool FlangeSwapEnds { get; set; } = false;
    public string BomStyle { get; set; } = "spec";
    public int ForceSheets { get; set; } = 0;
    public double MinPerM { get; set; } = 20;
    public double TextH { get; set; } = 2.0;
    public double SymbolScale { get; set; } = 1.0;
    public bool WeldDots { get; set; } = true;
    public bool WeldNumbers { get; set; } = false;
    public bool FieldWeldsAtValves { get; set; } = false;
    public bool ElevationLabels { get; set; } = true;
    public bool LineLabel { get; set; } = true;
    public bool CutList { get; set; } = true;
    public bool DimSupports { get; set; } = true;
    public double SupportSearchMm { get; set; } = 300;

    public List<LineInfo> Lines = new();
    public List<FamilyEntry> Families = new();
    public List<SkeyInfo> Skeys = SkeyCatalog.Default();
    public TitleBlockConfig TitleBlock = new();

    public LineInfo GetOrAddLine(string name)
    {
        var l = Lines.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (l == null) { l = new LineInfo { Name = name }; Lines.Add(l); }
        return l;
    }

    public static string ResolveTokens(string text, Component c)
    {
        if (string.IsNullOrEmpty(text) || c == null) return text ?? "";
        var inv = CultureInfo.InvariantCulture;
        string nd = Math.Round(c.Bore1).ToString("0", inv);
        if (c.Type == CompType.Reducer)
            nd = Math.Round(Math.Max(c.Bore1, c.Bore2)).ToString("0", inv) + "x" + Math.Round(Math.Min(c.Bore1, c.Bore2)).ToString("0", inv);
        else if ((c.Type == CompType.Tee || c.Type == CompType.Olet) && c.BranchBore > 0.5 && Math.Abs(c.Bore1 - c.BranchBore) > 0.5)
            nd = Math.Round(c.Bore1).ToString("0", inv) + "x" + Math.Round(c.BranchBore).ToString("0", inv);
        string ang = (c.AngleHundredths > 0 ? Math.Round(c.AngleHundredths / 100.0) : 90).ToString("0", inv);
        return text.Replace("{ND}", nd).Replace("{ANGLE}", ang);
    }

    public PipeLine Prepare(PipeLine pl)
    {
        var info = pl.Info ?? GetOrAddLine(pl.Reference);
        var saved = GetOrAddLine(pl.Reference);
        foreach (var f in LineInfo.Fields)
        {
            if (string.IsNullOrWhiteSpace(info.Get(f)) && !string.IsNullOrWhiteSpace(saved.Get(f)))
                info.Set(f, saved.Get(f));
            else if (!string.IsNullOrWhiteSpace(info.Get(f)))
                saved.Set(f, info.Get(f));
        }

        var p = new PipeLine { Reference = pl.Reference, Items = pl.Items.Select(x => x.Clone()).ToList(), Info = info, PcfBolts = pl.PcfBolts };
        foreach (var c in p.Items)
        {
            var f = FindFamily(c);
            if (f != null)
            {
                if (!string.IsNullOrEmpty(f.Skey)) c.Skey = f.Skey;
                if (!string.IsNullOrEmpty(f.Symbol)) c.Symbol = f.Symbol;
                if (!string.IsNullOrEmpty(f.ItemCode)) c.ItemCode = f.ItemCode;
                if (!string.IsNullOrEmpty(f.Description)) c.Description = f.Description;
                if (!string.IsNullOrEmpty(f.Material)) c.Material = f.Material;
                if (!string.IsNullOrEmpty(f.SchClass)) c.SchClass = f.SchClass;
            }
            c.Description = ResolveTokens(c.Description, c);
            c.ItemCode = ResolveTokens(c.ItemCode, c);
            if (!string.IsNullOrEmpty(c.ItemCode) && !c.ItemCode.Contains("-") && !(c.Type == CompType.Support && !string.IsNullOrWhiteSpace(c.SupportTag)))
            {
                string nd = Math.Round(c.Bore1).ToString("0", CultureInfo.InvariantCulture);
                c.ItemCode = $"{c.ItemCode}-{nd}";
            }
        }
        // Auto-add companion flanges at valve ends when enabled (was never wired before)
        p = FlangeTool.Apply(p, this);
        return p;
    }

    public FamilyEntry FindFamily(Component c) => null;
    public FamilyEntry FindFamily(string key) => Families.FirstOrDefault(x => x.Key == key);
    public SkeyInfo FindSkey(string code) => Skeys.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
    public void ResetSkeys() => Skeys = SkeyCatalog.Default();

    public string FlangeDescEff() => FlangeTool.DefaultFlangeDesc(FlangeRating);
    public string GasketDescription = "GASKET, FLAT RING, CL 150, ASME B16.21 {ND} NB";
    public string BoltDescription = "STUD BOLT WITH 2 HEAVY HEX NUTS, ASME B18.2 {ND} NB";
    public string BoltDescEff() => BoltDescription;
    public string GasketDescEff() => GasketDescription;

    public IsoOptions ToIsoOptions(string title)
    {
        var o = IsoOptions.ForSheet(Sheet);
        o.NorthRotation = North;
        o.Project = string.IsNullOrWhiteSpace(Project) ? title : Project;
        o.TextH = TextH;
        o.SymbolScale = SymbolScale;
        o.WeldDots = WeldDots;
        o.WeldNumbers = WeldNumbers;
        o.FieldWeldsAtValves = FieldWeldsAtValves;
        o.ElevationLabels = ElevationLabels;
        o.LineLabel = LineLabel;
        o.CutList = CutList;
        o.BomStyle = BomStyle;
        o.FlangeRating = FlangeRating;
        o.GasketDescription = GasketDescription;
        o.BoltDescription = BoltDescription;
        o.DimSupports = DimSupports;
        o.DimMode = DimMode;
        o.ForceSheets = ForceSheets;
        if (MinPerM > 0) o.MinScale = MinPerM / 1000.0;
        o.Title = TitleBlock;
        if (TitleBlock != null && TitleBlock.WidthMm >= 70.0 && TitleBlock.WidthMm <= 200.0)
            o.RightStrip = TitleBlock.WidthMm;
        return o;
    }

#if NETFRAMEWORK
    static System.Web.Script.Serialization.JavaScriptSerializer MakeSerializer() =>
        new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };

    public string ToJson() => MakeSerializer().Serialize(this);
    public static ProjectSettings FromJson(string json)
    {
        var st = MakeSerializer().Deserialize<ProjectSettings>(json) ?? new ProjectSettings();
        st.MergeDefaultSkeys();
        st.TitleBlock ??= new TitleBlockConfig();
        st.TitleBlock.SanitizeLegacyDefaults();
        return st;
    }
#else
    static readonly System.Text.Json.JsonSerializerOptions JsonOpt = new System.Text.Json.JsonSerializerOptions { WriteIndented = true, IncludeFields = true };

    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(this, JsonOpt);
    public static ProjectSettings FromJson(string json)
    {
        var st = System.Text.Json.JsonSerializer.Deserialize<ProjectSettings>(json, JsonOpt) ?? new ProjectSettings();
        st.MergeDefaultSkeys();
        st.TitleBlock ??= new TitleBlockConfig();
        st.TitleBlock.SanitizeLegacyDefaults();
        return st;
    }
#endif

    public void MergeDefaultSkeys()
    {
        Skeys ??= new List<SkeyInfo>();
        foreach (var d in SkeyCatalog.Default())
            if (!Skeys.Any(x => string.Equals(x.Code, d.Code, StringComparison.OrdinalIgnoreCase)))
                Skeys.Add(d);
    }
    public string ExportProfile() => ToJson();
    public void ImportProfile(string json)
    {
        var o = FromJson(json);
        if (o != null)
        {
            LineNumberParam = o.LineNumberParam; InfoParams = o.InfoParams ?? InfoParams;
            Project = o.Project; OutputDir = o.OutputDir; Sheet = o.Sheet; North = o.North;
            ElbowStyle = o.ElbowStyle; DimMode = o.DimMode; AutoFlanges = o.AutoFlanges;
            FlangeRating = o.FlangeRating; FlangeFamilyKey = o.FlangeFamilyKey; FlangeSwapEnds = o.FlangeSwapEnds;
            BomStyle = o.BomStyle; ForceSheets = o.ForceSheets; MinPerM = o.MinPerM;
            TextH = o.TextH; SymbolScale = o.SymbolScale; WeldDots = o.WeldDots; WeldNumbers = o.WeldNumbers;
            FieldWeldsAtValves = o.FieldWeldsAtValves; ElevationLabels = o.ElevationLabels; LineLabel = o.LineLabel;
            CutList = o.CutList; DimSupports = o.DimSupports; SupportSearchMm = o.SupportSearchMm;
            Lines = o.Lines ?? Lines; Families = o.Families ?? Families; Skeys = o.Skeys ?? Skeys; TitleBlock = o.TitleBlock ?? TitleBlock;
        }
    }
}