using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using PipingIso.Core;

namespace PipingIso.App;

class Loaded { public int Id; public string Name; public PipeLine Line; }

/// سرور محلی کوچک (فقط localhost): رابط وب + موتور ایزو. هیچ داده‌ای از سیستم شما خارج نمی‌شود.
public class Server
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly List<Loaded> _lines = new();
    readonly List<string> _warnings = new();
    int _next = 1;
    readonly Dictionary<string, List<IsoDrawing>> _cache = new();
    string _symbolsJson = SymbolDefaults.Json;

    public void Run(int port, bool openBrowser)
    {
        HttpListener l = null;
        for (int p = port; p < port + 15; p++)
        {
            var t = new HttpListener();
            t.Prefixes.Add($"http://localhost:{p}/");
            try { t.Start(); l = t; port = p; break; } catch (HttpListenerException) { }
        }
        if (l == null) { Console.WriteLine("No free port found."); return; }

        string url = $"http://localhost:{port}/";
        Console.WriteLine($"Piping ISO running at {url}   (Ctrl+C to quit)");
        if (openBrowser)
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }

        while (true)
        {
            var ctx = l.GetContext();
            try { Handle(ctx); }
            catch (Exception ex)
            {
                try { Send(ctx, 500, "application/json", JsonSerializer.Serialize(new { error = ex.Message })); } catch { }
            }
        }
    }

    // ---------------- routing ----------------
    void Handle(HttpListenerContext c)
    {
        var req = c.Request; string path = req.Url.AbsolutePath; var q = req.QueryString;
        // جلوگیری از فرم‌های نوشته‌شده در سایت‌های دیگر: POST فقط از localhost قبول است
        if (req.HttpMethod == "POST")
        {
            string origin = req.Headers["Origin"];
            if (!string.IsNullOrEmpty(origin) && !origin.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase)
                && !origin.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase))
            { Send(c, 403, "text/plain", "forbidden"); return; }
        }
        switch (path)
        {
            case "/": Send(c, 200, "text/html; charset=utf-8", Res("index.html")); break;

            case "/api/lines": Json(c, LinesJson()); break;

            case "/api/upload":
            {
                using var doc = JsonDocument.Parse(ReadBody(req));
                foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
                    Add(f.GetProperty("name").GetString(), f.GetProperty("text").GetString());
                Json(c, LinesJson()); break;
            }
            case "/api/sample": Add("sample.pcf", Res("sample.pcf")); Json(c, LinesJson()); break;
            case "/api/clear": _lines.Clear(); _warnings.Clear(); _cache.Clear(); Json(c, LinesJson()); break;

            case "/api/svg":
            {
                var (ln, o) = Get(q);
                var sheets = Sheets(ln, q, o);
                int pg = Math.Max(1, Math.Min(sheets.Count, int.Parse(q["page"] ?? "1", Inv)));
                Send(c, 200, "image/svg+xml; charset=utf-8", SvgExporter.Write(sheets[pg - 1])); break;
            }
            case "/api/dxf":
            {
                var (ln, o) = Get(q);
                var sheets = Sheets(ln, q, o);
                int pg = Math.Max(1, Math.Min(sheets.Count, int.Parse(q["page"] ?? "1", Inv)));
                string nm = Safe(ln.Name) + (sheets.Count > 1 ? $"_S{pg}" : "");
                File(c, nm + ".dxf", "application/dxf", TextEncodings.Dxf.GetBytes(DxfWriter.Write(sheets[pg - 1]))); break;
            }
            case "/api/pdf":
            {
                var (ln, o) = Get(q);
                File(c, Safe(ln.Name) + ".pdf", "application/pdf", PdfExporter.Write(Sheets(ln, q, o))); break;
            }
            case "/api/zip":
            {
                var ms = new MemoryStream();
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var ln in _lines)
                    {
                        var o = BuildOpts(q);
                        var sheets = Sheets(ln, q, o);
                        string b = Safe(ln.Name) + (_lines.Count(x => x.Name == ln.Name) > 1 ? "_" + ln.Id : "");
                        for (int i = 0; i < sheets.Count; i++)
                            Entry(zip, b + (sheets.Count > 1 ? $"_S{i + 1}" : "") + ".dxf", TextEncodings.Dxf.GetBytes(DxfWriter.Write(sheets[i])));
                        Entry(zip, b + ".pdf", PdfExporter.Write(sheets));
                    }
                File(c, "ISO-all.zip", "application/zip", ms.ToArray()); break;
            }

            case "/api/symbols":
                if (req.HttpMethod == "POST")
                {
                    string body = ReadBody(req);
                    try { SymbolDb.FromJson(body); _symbolsJson = body; _cache.Clear(); Json(c, "{\"ok\":true}"); }
                    catch (Exception ex) { Json(c, JsonSerializer.Serialize(new { error = ex.Message })); }
                }
                else Send(c, 200, "application/json; charset=utf-8", _symbolsJson);
                break;
            case "/api/symbols/reset": _symbolsJson = SymbolDefaults.Json; _cache.Clear(); Json(c, "{\"ok\":true}"); break;

            default: Send(c, 404, "text/plain", "not found"); break;
        }
    }

    // ---------------- helpers ----------------
    void Add(string file, string text)
    {
        var res = PcfParser.Parse(text);
        foreach (var w in res.Warnings) _warnings.Add($"{file}: {w}");
        foreach (var line in res.Lines)
            _lines.Add(new Loaded { Id = _next++, Name = line.Reference, Line = line });
        _cache.Clear();
    }

    string LinesJson() => JsonSerializer.Serialize(new
    {
        lines = _lines.Select(l => new { id = l.Id, name = l.Name, items = l.Line.Items.Count }),
        warnings = _warnings
    });

    (Loaded, IsoOptions) Get(NameValueCollection q)
    {
        int id = int.Parse(q["id"] ?? "0", Inv);
        var ln = _lines.FirstOrDefault(x => x.Id == id) ?? throw new Exception("line not found");
        return (ln, BuildOpts(q));
    }

    /// نتیجهٔ چیدمان هر خط با همان تنظیمات کش می‌شود (پیش‌نمایش، DXF، PDF و ZIP تکرار محاسبه نشوند)
    List<IsoDrawing> Sheets(Loaded ln, NameValueCollection q, IsoOptions o)
    {
        string key = ln.Id + "|" + string.Join("&", q.AllKeys.OrderBy(k => k).Select(k => k + "=" + q[k]));
        if (!_cache.TryGetValue(key, out var sheets))
        {
            sheets = IsoLayout.BuildSheets(Prep(ln.Line), o);
            _cache[key] = sheets;
        }
        return sheets;
    }

    /// خط خام PCF (بدون تنظیمات پروژه) با پیش‌فرض فلنج خودکار آماده می‌شود
    static PipeLine Prep(PipeLine line) => new ProjectSettings { AutoFlanges = true }.Prepare(line);

    IsoOptions BuildOpts(NameValueCollection q)
    {
        var o = IsoOptions.ForSheet(q["sheet"] ?? "A3");
        o.NorthRotation = int.Parse(q["north"] ?? "0", Inv);
        o.TextH = double.Parse(q["textH"] ?? "2.5", Inv);
        o.SymbolScale = double.Parse(q["symbolScale"] ?? "1", Inv);
        o.WeldDots = q["weld"] != "0";
        o.WeldNumbers = q["weldNo"] == "1";
        o.FieldWeldsAtValves = q["fieldValve"] == "1";
        o.ElevationLabels = q["el"] != "0";
        o.LineLabel = q["lineLabel"] != "0";
        o.CutList = q["cut"] != "0";
        o.DimMode = string.IsNullOrEmpty(q["dim"]) ? "segments" : q["dim"];
        o.MinScale = double.Parse(q["minPerM"] ?? "15", Inv) / 1000.0;
        if (!string.IsNullOrWhiteSpace(q["project"])) o.Project = q["project"];
        var db = SymbolDb.FromJson(_symbolsJson);
        if (!string.IsNullOrEmpty(q["elbow"])) db.Elbow.Style = q["elbow"];
        o.Symbols = db;
        return o;
    }

    static string Safe(string s)
    {
        foreach (char ch in Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_');
        return s.Replace(' ', '_');
    }

    static void Entry(ZipArchive z, string name, byte[] data)
    {
        var e = z.CreateEntry(name);
        using var s = e.Open(); s.Write(data, 0, data.Length);
    }

    static string ReadBody(HttpListenerRequest r)
    {
        if (r.ContentLength64 > 50_000_000) throw new Exception("request too large");
        using var sr = new StreamReader(r.InputStream, Encoding.UTF8);
        return sr.ReadToEnd();
    }

    static string Res(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                      ?? throw new Exception("resource missing: " + name);
        using var sr = new StreamReader(s, Encoding.UTF8);
        return sr.ReadToEnd();
    }

    static void Json(HttpListenerContext c, string json) => Send(c, 200, "application/json; charset=utf-8", json);
    static void Send(HttpListenerContext c, int code, string type, string body) => Send(c, code, type, Encoding.UTF8.GetBytes(body));
    static void Send(HttpListenerContext c, int code, string type, byte[] data)
    {
        c.Response.StatusCode = code; c.Response.ContentType = type;
        c.Response.ContentLength64 = data.Length;
        c.Response.OutputStream.Write(data, 0, data.Length);
        c.Response.OutputStream.Close();
    }
    static void File(HttpListenerContext c, string name, string type, byte[] data)
    {
        c.Response.AddHeader("Content-Disposition", $"attachment; filename=\"{name}\"");
        Send(c, 200, type, data);
    }
}
