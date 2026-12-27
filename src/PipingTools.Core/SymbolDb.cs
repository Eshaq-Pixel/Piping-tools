#if !NETFRAMEWORK
using System.Text.Json;
#endif

namespace PipingIso.Core;

public class CircleDef
{
    public double[] Center { get; set; } = { 0, 0, 0 };
    public double Radius { get; set; } = 1;
    public string Plane { get; set; } = "xy";      // xy | xz | yz  (در قاب محلی نماد)
}

public class SymbolDef
{
    public double Length { get; set; } = 10;
    public double[][][] Lines { get; set; } = Array.Empty<double[][]>();
    public double[][][] Fills { get; set; } = Array.Empty<double[][]>();
    public List<CircleDef> Circles { get; set; } = new();
}

public class SymbolMap
{
    public string Skey { get; set; }     // پیشوند SKEY (مثلاً VV)
    public string Type { get; set; }     // Valve / Reducer / Flange ...
    public string Symbol { get; set; }
}

public class ElbowSettings
{
    public string Style { get; set; } = "arc";     // arc | miter
    public double Radius { get; set; } = 3.5;
}

/// پایگاه نمادها: هر نماد فقط چند پلی‌لاین سه‌بعدی در قاب محلی (x=محور لوله، y=بالا/ساقه، z=کنار).
/// نمادها مستقیم به ایزو تصویر می‌شوند، پس دایره‌ها خودکار بیضی ایزومتریک می‌شوند.
public class SymbolDb
{
    public ElbowSettings Elbow { get; set; } = new();
    public double WeldRadius { get; set; } = 0.9;
    public Dictionary<string, SymbolDef> Symbols { get; set; } = new();
    public List<SymbolMap> Map { get; set; } = new();

    static SymbolDb _default;
    public static SymbolDb Default() => _default ??= FromJson(SymbolDefaults.Json);
    public static SymbolDb Load(string path) => FromJson(File.ReadAllText(path));

#if NETFRAMEWORK
    public static SymbolDb FromJson(string json)
    {
        var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        return ser.Deserialize<SymbolDb>(json) ?? new SymbolDb();
    }
#else
    static readonly JsonSerializerOptions Opt = new()
    { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

    public static SymbolDb FromJson(string json) => JsonSerializer.Deserialize<SymbolDb>(json, Opt) ?? new SymbolDb();
#endif

    /// نام نماد مناسب برای یک قطعه (اول SKEY طولانی‌تر، بعد نوع قطعه)
    public string Resolve(Component c)
    {
        if (!string.IsNullOrWhiteSpace(c.Symbol) && Symbols.ContainsKey(c.Symbol)) return c.Symbol;
        SymbolMap best = null;
        foreach (var m in Map)
        {
            if (!string.IsNullOrEmpty(m.Skey) && !string.IsNullOrEmpty(c.Skey) &&
                c.Skey.StartsWith(m.Skey, StringComparison.OrdinalIgnoreCase))
                if (best == null || (best.Skey?.Length ?? 0) < m.Skey.Length) best = m;
        }
        if (best != null) return best.Symbol;
        foreach (var m in Map)
            if (string.IsNullOrEmpty(m.Skey) && string.Equals(m.Type, c.Type.ToString(), StringComparison.OrdinalIgnoreCase))
                return m.Symbol;
        return null;
    }

    public List<List<double[]>> FillPolys(string name)
    {
        var res = new List<List<double[]>>();
        if (name == null || !Symbols.TryGetValue(name, out var s)) return res;
        foreach (var pl in s.Fills) res.Add(pl.ToList());
        return res;
    }

    /// پلی‌لاین‌های نماد (دایره‌ها به چندضلعی ۲۴تایی تبدیل می‌شوند)
    public List<List<double[]>> Polylines(string name)
    {
        var res = new List<List<double[]>>();
        if (name == null || !Symbols.TryGetValue(name, out var s)) return res;
        foreach (var pl in s.Lines) res.Add(pl.ToList());
        foreach (var c in s.Circles)
        {
            var pts = new List<double[]>();
            for (int i = 0; i <= 24; i++)
            {
                double a = i * 2 * Math.PI / 24, u = c.Radius * Math.Cos(a), v = c.Radius * Math.Sin(a);
                double x = c.Center[0], y = c.Center[1], z = c.Center[2];
                pts.Add(c.Plane switch
                {
                    "xz" => new[] { x + u, y, z + v },
                    "yz" => new[] { x, y + u, z + v },
                    _ => new[] { x + u, y + v, z }
                });
            }
            res.Add(pts);
        }
        return res;
    }
}
