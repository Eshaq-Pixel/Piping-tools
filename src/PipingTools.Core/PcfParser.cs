using System.Globalization;

namespace PipingIso.Core;

public class PcfParseResult
{
    public List<PipeLine> Lines = new();
    public List<string> Warnings = new();
}

/// خواندن PCF (هر فایل PCF از هر نرم‌افزاری) به مدل داخلی
public static class PcfParser
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static PcfParseResult ParseFile(string path) => Parse(File.ReadAllText(path));

    public static PcfParseResult Parse(string text)
    {
        var res = new PcfParseResult();
        PipeLine cur = null;
        Component c = null;
        BoltInfo bolt = null;
        bool skipIndentedBlock = false; // جلوگیری از نشت خطوط GASKET یا بلوک‌های ناشناخته به PcfHeader
        double bl = 1;                  // ضریب تبدیل طول پیچ به mm
        var ends = new List<(Vec3 p, double bore)>();
        double cs = 1, bs = 1;          // ضریب تبدیل مختصات و قطر به mm
        int lineNo = 0;

        void Flush()
        {
            if (c == null) return;
            if (c.Type == CompType.Support)
            {
                if (ends.Count >= 1) { c.End1 = ends[0].p; c.End2 = ends[0].p; c.Bore1 = ends[0].bore; c.Bore2 = ends[0].bore; (cur ??= NewLine(res, "LINE")).Items.Add(c); }
                else res.Warnings.Add("SUPPORT without CO-ORDS skipped");
            }
            else if (c.Type == CompType.Olet)
            {
                if (c.Centre != null && c.Branch1 != null)
                {
                    c.End1 = c.Centre.Value; c.End2 = c.Branch1.Value; c.Bore2 = c.BranchBore; c.Bore1 = c.BranchBore;
                    (cur ??= NewLine(res, "LINE")).Items.Add(c);
                }
                else res.Warnings.Add("OLET without CENTRE-POINT / BRANCH1-POINT skipped");
            }
            else if (ends.Count >= 2)
            {
                c.End1 = ends[0].p; c.Bore1 = ends[0].bore;
                c.End2 = ends[1].p; c.Bore2 = ends[1].bore;
                (cur ??= NewLine(res, "LINE")).Items.Add(c);
            }
            else res.Warnings.Add($"{c.Type} (خط {c.ElementId}) کمتر از دو END-POINT دارد و رد شد");
            c = null; ends.Clear();
        }

        foreach (var raw in text.Split('\n'))
        {
            lineNo++;
            string line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;
            bool indented = char.IsWhiteSpace(line[0]);
            var tok = line.Trim().Split((char[])null, 2, StringSplitOptions.RemoveEmptyEntries);
            string key = tok[0].ToUpperInvariant();
            string val = tok.Length > 1 ? tok[1].Trim() : "";

            if (!indented)
            {
                Flush();
                CommitBolt();
                skipIndentedBlock = false;
                switch (key)
                {
                    case "UNITS-CO-ORDS": cs = val.ToUpperInvariant().StartsWith("INCH") ? 25.4 : 1; break;
                    case "UNITS-BOLT-LENGTH": bl = val.ToUpperInvariant().StartsWith("INCH") ? 25.4 : 1; break;
                    case "BOLT": bolt = new BoltInfo(); break;
                    case "GASKET": skipIndentedBlock = true; break;   // از فلنج‌ها محاسبه می‌شود
                    case "UNITS-BORE": bs = val.ToUpperInvariant().StartsWith("INCH") ? 25.4 : 1; break;
                    case "PIPELINE-REFERENCE": cur = NewLine(res, val); break;
                    case "PIPE": Start(CompType.Pipe); break;
                    case "ELBOW": case "BEND": Start(CompType.Elbow); break;
                    case "TEE": Start(CompType.Tee); break;
                    case "REDUCER-CONCENTRIC": case "REDUCER-ECCENTRIC": Start(CompType.Reducer); break;
                    case "VALVE": Start(CompType.Valve); break;
                    case "OLET": Start(CompType.Olet); break;
                    case "SUPPORT": Start(CompType.Support); break;
                    case "FLANGE": case "UNION": case "COUPLING": case "CAP": Start(CompType.Flange); if (key == "CAP") c.Symbol = "CAP"; break;
                    default:
                        skipIndentedBlock = true;
                        if (!key.StartsWith("ISOGEN-") && !key.StartsWith("UNITS-"))
                            res.Warnings.Add($"خط {lineNo}: جزء {key} پشتیبانی نمی‌شود و رد شد");
                        break;
                }
            }
            else if (skipIndentedBlock)
            {
                // Ignore attributes inside GASKET or unsupported PCF records
            }
            else if (c != null)
            {
                switch (key)
                {
                    case "END-POINT":
                        if (TryVec(val, out var ep, out var eb)) ends.Add((ep * cs, eb * bs));
                        else res.Warnings.Add($"خط {lineNo}: END-POINT نامعتبر");
                        break;
                    case "CO-ORDS":
                        if (TryVec(val, out var sp, out var sb)) ends.Add((sp * cs, sb * bs));
                        break;
                    case "CENTRE-POINT":
                    case "CENTER-POINT":
                        if (TryVec(val, out var cp, out _)) c.Centre = cp * cs;
                        break;
                    case "BRANCH1-POINT":
                        if (TryVec(val, out var bp, out var bb)) { c.Branch1 = bp * cs; c.BranchBore = bb * bs; }
                        break;
                    case "SKEY": c.Skey = val; break;
                    case "ITEM-CODE": c.ItemCode = val; break;
                    case "ITEM-DESCRIPTION": c.Description = val; break;
                    case "MATERIAL-IDENTIFIER": c.Material = val; break;
                    case "TAG":
                    case "NAME":
                    case "SUPPORT-TAG":
                        if (string.IsNullOrWhiteSpace(c.SupportTag)) c.SupportTag = val;
                        break;
                    case "COMPONENT-ATTRIBUTE2":
                        if (val.StartsWith("BOMCOLUMN_SCHClass_", StringComparison.OrdinalIgnoreCase))
                            c.SchClass = val.Substring("BOMCOLUMN_SCHClass_".Length).Trim();
                        break;
                    case "COMPONENT-ATTRIBUTE3":
                        if (c.Type == CompType.Support && string.IsNullOrWhiteSpace(c.SupportTag))
                            c.SupportTag = val;
                        break;
                    case "SPINDLE-DIRECTION":
                    case "DIRECTION":
                        if (string.IsNullOrWhiteSpace(c.SpindleDirection)) c.SpindleDirection = val;
                        break;
                    case "ANGLE": if (int.TryParse(val, NumberStyles.Integer, Inv, out var an)) c.AngleHundredths = an; break;
                    case "UNIQUE-COMPONENT-IDENTIFIER":
                    {
                        string idPart = val.Contains('-') ? val.Substring(0, val.IndexOf('-')) : val;
                        if (long.TryParse(idPart, NumberStyles.Integer, Inv, out var id)) c.ElementId = id;
                        break;
                    }
                }
            }
            else if (bolt != null)
            {
                switch (key)
                {
                    case "CO-ORDS": if (TryVec(val, out var bpos, out _)) bolt.Pos = bpos * cs; break;
                    case "BOLT-DIA": bolt.Dia = val; break;
                    case "BOLT-LENGTH": if (double.TryParse(val, NumberStyles.Float, Inv, out var blen)) bolt.Length = blen * bl; break;
                    case "BOLT-QUANTITY": if (int.TryParse(val, NumberStyles.Integer, Inv, out var bq)) bolt.Qty = bq; break;
                }
            }
            else if (cur != null)
            {
                cur.PcfHeader[key] = val;
            }

            void CommitBolt()
            {
                if (bolt == null) return;
                (cur ??= NewLine(res, "LINE")).PcfBolts.Add(bolt);
                bolt = null;
            }

            void Start(CompType t)
            {
                cur ??= NewLine(res, "LINE");
                c = new Component { Type = t };
            }
        }
        Flush();
        if (bolt != null) (cur ??= NewLine(res, "LINE")).PcfBolts.Add(bolt);
        foreach (var l in res.Lines.Where(x => x.PcfHeader.Count > 0))
        {
            var h = l.PcfHeader;
            l.Info ??= new LineInfo { Name = l.Reference };
            if (h.TryGetValue("ATTRIBUTE-FROM-NOZZLE", out var fn) && string.IsNullOrWhiteSpace(l.Info.FromNozzle)) l.Info.FromNozzle = fn;
            if (h.TryGetValue("ATTRIBUTE-TO-NOZZLE", out var tn) && string.IsNullOrWhiteSpace(l.Info.ToNozzle)) l.Info.ToNozzle = tn;
            if (h.TryGetValue("PIPING-SPEC", out var ps) && string.IsNullOrWhiteSpace(l.Info.PipeSpec)) l.Info.PipeSpec = ps;
        }
        // قطر لولهٔ اصلی برای اولت‌ها: از لوله‌ای که مرکز اولت روی آن است
        foreach (var l in res.Lines)
            foreach (var o in l.Items.Where(x => x.Type == CompType.Olet && x.Centre.HasValue))
            {
                var host = l.Items.FirstOrDefault(p => p.Type == CompType.Pipe && Geometry.DistToSeg(o.Centre.Value, p.End1, p.End2) < Math.Max(15.0, p.Bore1 * 0.65));
                if (host != null) o.Bore1 = host.Bore1;
            }
        return res;
    }

    static PipeLine NewLine(PcfParseResult r, string name)
    {
        var l = new PipeLine { Reference = string.IsNullOrWhiteSpace(name) ? "LINE" : name.Trim() };
        r.Lines.Add(l);
        return l;
    }

    static bool TryVec(string s, out Vec3 v, out double bore)
    {
        v = default; bore = 0;
        var t = s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (t.Length < 3) return false;
        if (!double.TryParse(t[0], NumberStyles.Float, Inv, out var x) ||
            !double.TryParse(t[1], NumberStyles.Float, Inv, out var y) ||
            !double.TryParse(t[2], NumberStyles.Float, Inv, out var z)) return false;
        v = new Vec3(x, y, z);
        if (t.Length > 3) double.TryParse(t[3], NumberStyles.Float, Inv, out bore);
        return true;
    }
}
