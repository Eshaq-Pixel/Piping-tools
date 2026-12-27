namespace PipingIso.Core;

public class IsoParamSpec
{
    public string Key, Name, Description;
    public Guid Guid;
    public bool IsType;          // true = پارامتر Type (روی Family/Type)، false = پارامتر Instance
}

/// تعریف پارامترهای مشترک (Shared Parameters) این افزونه. GUIDها ثابت‌اند و نباید عوض شوند،
/// تا پارامترها بین پروژه‌ها و Familyها یکی بمانند.
public static class IsoParams
{
    public const string Group = "PipingISO";

    static IsoParamSpec P(string key, string name, string guid, bool isType, string desc) =>
        new IsoParamSpec { Key = key, Name = name, Guid = new Guid(guid), IsType = isType, Description = desc };

    /// پارامترهای سطح خط (Instance روی لوله، فیتینگ، اکسسوری)
    public static readonly IsoParamSpec[] Line =
    {
        P("LineNumber", "ISO Line Number", "cf40bb98-6a12-4c71-9243-92b0e9d2a561", false, "Line number used to group pipes into one isometric"),
        P("Service", "ISO Service", "cc83d924-526a-497c-94c2-2832764ae134", false, "Service / fluid for the title block"),
        P("PipeSpec", "ISO Pipe Spec", "80967da7-e9bc-4aff-872a-206e1e347cc3", false, "Pipe specification for the title block"),
        P("Pressure", "ISO Max Pressure", "457b04c4-825f-45fa-86dd-1de745b3017f", false, "Max design pressure for the title block"),
        P("Temperature", "ISO Max Temperature", "acaa8509-f6a1-4e54-80dc-f28e0c86b4fb", false, "Max design temperature for the title block"),
        P("PidNo", "ISO PID No", "d64720db-100f-4813-a3fd-20297184195f", false, "P&ID drawing number for the title block"),
        P("InsulationSpec", "ISO Insulation Spec", "b38089b9-a6ad-470a-ad84-f311f439ce11", false, "Insulation specification for the title block"),
        P("InsulationThk", "ISO Insulation Thk", "c9cda1eb-945c-48bb-a4cc-c9872c86dff3", false, "Insulation thickness for the title block"),
        P("FromNozzle", "ISO From Nozzle", "e48387cc-4b2f-4f27-a687-28281643b70a", false, "Start nozzle / equipment tag for the title block"),
        P("ToNozzle", "ISO To Nozzle", "6ba1680a-3f69-400d-8feb-28589343c856", false, "End nozzle / equipment tag for the title block"),
        P("WeldType", "ISO Weld Type", "7ca2680a-4f69-400d-9feb-38589343c857", false, "Shop / Field / Auto weld type for the line"),
    };

    /// پارامترهای سطح قطعه (Type روی Family/Type)
    public static readonly IsoParamSpec[] Component =
    {
        P("Skey", "ISO SKEY", "e5e308c5-5dc2-4a16-b821-dd1d7b804914", true, "Isogen symbol key (e.g. VVBW, ELBW, WTBW)"),
        P("ItemCode", "ISO Item Code", "f5bc32d6-bec6-4384-a019-de368fefac14", true, "Item code for BOM / PCF (tokens: {ND})"),
        P("Description", "ISO Description", "297911d5-fd1a-48ff-8448-bebac9c54c11", true, "Description for BOM / PCF (tokens: {ND} {ANGLE})"),
        P("Material", "ISO Material", "d6e90548-a116-440b-8d71-3452fc9d8f5a", true, "Material identifier"),
        P("SchClass", "ISO Sch Class", "18ef1b71-c080-48b9-835c-71f594741d7d", true, "Schedule / class (BOM column)"),
        P("EndType", "ISO End Type", "b22fdc93-9b55-4035-b1fb-e66a30732aec", true, "BW / SW / FL / SC / CP / PL"),
        P("Role", "ISO Role", "3ba516ab-5045-4ad4-b1ce-d523b627e9da", true, "Olet | Tee | Support | Valve (overrides automatic detection)"),
        P("Symbol", "ISO Symbol", "5f07de65-6714-4db6-b50d-7c3dbd20cde2", true, "Symbol name from symbols.json (empty = from SKEY)"),
    };

    public static IEnumerable<IsoParamSpec> All => Line.Concat(Component);

    public static string NameOf(string key) => All.FirstOrDefault(x => x.Key == key)?.Name;

    /// نام پارامترهای تنظیمات را روی نام‌های این افزونه می‌گذارد
    public static void ApplyNames(ProjectSettings st)
    {
        st.LineNumberParam = NameOf("LineNumber");
        st.InfoParams = new Dictionary<string, string>();
        foreach (var f in LineInfo.Fields) { var n = NameOf(f); if (!string.IsNullOrEmpty(n)) st.InfoParams[f] = n; }
    }

    public static string GetValue(FamilyEntry en, string key) => key switch
    {
        "Skey" => en.Skey, "ItemCode" => en.ItemCode, "Description" => en.Description, "Material" => en.Material,
        "SchClass" => en.SchClass, "EndType" => en.EndType, "Role" => en.Role, "Symbol" => en.Symbol, _ => null
    };

    public static void SetValue(FamilyEntry en, string key, string v)
    {
        switch (key)
        {
            case "Skey": en.Skey = v; break; case "ItemCode": en.ItemCode = v; break;
            case "Description": en.Description = v; break; case "Material": en.Material = v; break;
            case "SchClass": en.SchClass = v; break; case "EndType": en.EndType = v; break;
            case "Role": en.Role = v; break; case "Symbol": en.Symbol = v; break;
        }
    }
}
