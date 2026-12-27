using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PipingIso.Core;

public class IsoOptions
{
    public double SheetW = 420, SheetH = 297;
    public double Margin = 8, RightStrip = 87;   // ستون راست (BOM و تایتل بلاک) با عرض استاندارد و قابل تنظیم
    public int NorthRotation = 0;
    public string Project = "PROJECT";
    public string Date = DateTime.Now.ToString("yyyy-MM-dd");
    public double TextH = 1.95;
    public double SymbolScale = 1.0;
    public bool WeldDots = true;
    public SymbolDb Symbols;

    public int ForceSheets = 0;
    public double MaxComplexity = 17;      // کالیبره با دو خط مرجع Plant 3D: 47 واحد→3 شیت، 56 واحد→4 شیت
    public double MinScale = 0.022;
    public bool ElevationLabels = true;
    public bool LineLabel = true;
    public bool WeldNumbers = false;
    public bool FieldWeldsAtValves = false;
    public bool CutList = true;
    public string BomStyle = "spec";
    public string FlangeRating = FlangeTool.Asme150;
    public string GasketDescription = "GASKET, FLAT RING, CL 150, ASME B16.21 {ND} NB";
    public string BoltDescription = "STUD BOLT WITH 2 HEAVY HEX NUTS, ASME B18.2 {ND} NB";
    public bool DimSupports = true;
    public string DimMode = "both";
    public TitleBlockConfig Title;
    public List<string> Warnings = new();

    public static IsoOptions ForSheet(string size)
    {
        switch ((size ?? "A3").ToUpperInvariant())
        {
            case "A2": return new IsoOptions { SheetW = 594, SheetH = 420, RightStrip = 120, Margin = 9 };
            case "A4": return new IsoOptions { SheetW = 297, SheetH = 210, RightStrip = 82, Margin = 6 };
            default: return new IsoOptions();
        }
    }
}

public static class IsoLayout
{
    const double C30 = 0.8660254037844386, S30 = 0.5;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static P2 Proj(Vec3 p, double rotDeg)
    {
        double r = rotDeg * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
        double x = p.X * c - p.Y * s, y = p.X * s + p.Y * c;
        return new P2((x - y) * C30, p.Z + (x + y) * S30);
    }

    static Vec3 SpindleDirVec(string dir)
    {
        switch ((dir ?? "UP").ToUpperInvariant())
        {
            case "EAST": return new Vec3(1, 0, 0);
            case "WEST": return new Vec3(-1, 0, 0);
            case "NORTH": return new Vec3(0, 1, 0);
            case "SOUTH": return new Vec3(0, -1, 0);
            case "DOWN": return new Vec3(0, 0, -1);
            default: return new Vec3(0, 0, 1);
        }
    }

    static string Nd(double mm) => Math.Round(mm).ToString("0", Inv);
    // عدد بدون علامت منفی کاذب (مثلاً -0.00 در PCF نباید «+-0» شود)
    // طول برش: مثل Plant 3D به بالا گرد می‌شود (615.06 -> 616)
    static string CutLen(double mm) => Math.Ceiling(mm - 0.01).ToString("0", Inv);
    static string Crd(Vec3 p) => $"{(p.X < 0 ? "W" : "E")} {Rn(Math.Abs(p.X))} / {(p.Y < 0 ? "S" : "N")} {Rn(Math.Abs(p.Y))} / {ElTxt(p.Z)}";
    static string Rn(double v) { double r = Math.Round(v); return r == 0 ? "0" : r.ToString("0", Inv); }
    // سطح: EL -0 برای مقدار منفی/منفی‌صفر، مثل Plant 3D
    static string ElTxt(double z) { double r = Math.Round(z); bool neg = z < 0 || (r == 0 && BitConverter.DoubleToInt64Bits(z) < 0); return "EL " + (neg ? "-" : "+") + Math.Abs(r).ToString("0", Inv); }
    static void Warn(IsoDrawing d, IsoOptions o, string msg) => o.Warnings.Add($"{d.Name} sheet {d.SheetIndex}/{d.SheetCount}: {msg}");
    static string Dash(string v) => string.IsNullOrWhiteSpace(v) ? "-" : v.Trim();
    static bool Near(Vec3 a, Vec3 b, double tol = 1.5) => (a - b).Length < tol;
    static bool Flanged(Component c) => c.Skey != null && c.Skey.EndsWith("FL", StringComparison.OrdinalIgnoreCase);

    static double Orient(P2 a, P2 b, P2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    static bool Cross(P2 a, P2 b, P2 c, P2 d)
    {
        const double e = 1e-6;
        double o1 = Orient(a, b, c), o2 = Orient(a, b, d), o3 = Orient(c, d, a), o4 = Orient(c, d, b);
        return ((o1 > e && o2 < -e) || (o1 < -e && o2 > e)) && ((o3 > e && o4 < -e) || (o3 < -e && o4 > e));
    }
    static double DistPtSeg(P2 p, P2 a, P2 b)
    {
        var ab = b - a; double l2 = ab.X * ab.X + ab.Y * ab.Y;
        if (l2 < 1e-12) return (p - a).Length;
        double t = Math.Max(0, Math.Min(1, ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / l2));
        return (p - (a + ab * t)).Length;
    }

    class Bom { public int Id; public string Code, Desc, Nd, Sch, Cat; public bool IsPipe; public double Qty; }
    class Part { public List<Component> Items; public List<(Vec3 pt, Vec3 other, string text)> Conts = new(); }
    class SheetCtx { public int Index = 1, Count = 1; public List<(Vec3 pt, Vec3 other, string text)> Conts = new(); public Vec3? FromPt, ToPt; }

    static (double ax0, double ax1, double ay0, double ay1) Area(IsoOptions o)
    {
        double xs = o.SheetW - o.Margin - o.RightStrip;
        return (o.Margin + 8, xs - 8, o.Margin + 40, o.SheetH - o.Margin - 8);
    }

    public static IsoDrawing Build(PipeLine line, IsoOptions o) => BuildSheets(line, o)[0];

    public static List<IsoDrawing> BuildSheets(PipeLine rawLine, IsoOptions o)
    {
        var line = rawLine;
        var (lineFrom, lineTo) = LineEnds(line.Items);
        bool forcedCount = (line.Info != null && line.Info.Sheets > 0) || o.ForceSheets > 0;
        List<IsoDrawing> res = null; int minTarget = 0, prevCount = 0;
        // خوانایی اولویت اول است: اگر مقیاس بدترین شیت از حداقل مجاز کمتر شد، تعداد شیت‌ها یکی یکی بیشتر می‌شود
        for (int attempt = 0; attempt < 10; attempt++)
        {
            var parts = Split(line, o, minTarget);
            var cur = new List<IsoDrawing>();
            for (int i = 0; i < parts.Count; i++)
            {
                var pl = new PipeLine { Reference = line.Reference, Items = parts[i].Items, Info = line.Info, PcfBolts = line.PcfBolts };
                cur.Add(BuildSheet(pl, o, new SheetCtx { Index = i + 1, Count = parts.Count, Conts = parts[i].Conts, FromPt = lineFrom, ToPt = lineTo }));
            }
            if (attempt > 0 && parts.Count <= prevCount) break;      // دیگر قابل تقسیم نیست
            res = cur; prevCount = parts.Count;
            double worst = cur.Where(r => r.Scale > 0).Select(r => r.Scale).DefaultIfEmpty(1).Min();
            if (Environment.GetEnvironmentVariable("ISO_DEBUG") != null) Console.Error.WriteLine($"  attempt {attempt}: sheets={parts.Count} worstScale={worst:0.0000} min={o.MinScale:0.0000}");
            if (forcedCount || o.MinScale <= 0 || worst >= o.MinScale || parts.Count >= 12) break;
            minTarget = parts.Count + 1;
        }
        return res;
    }

    // ابتدا (FROM) و انتهای (TO) واقعی کل خط: سر آزاد اولین قطعه، و آخرین سر آزاد در مسیر اصلی (بدون ورود به شاخه‌های سه‌راهی)
    static (Vec3? from, Vec3? to) LineEnds(List<Component> items)
    {
        int n = items.Count;
        int first = items.FindIndex(x => x.Type != CompType.Support && x.Type != CompType.Olet);
        if (first < 0) return (null, null);
        bool Free(Component c, Vec3 p) => !items.Any(x => !ReferenceEquals(x, c) && x.Type != CompType.Support && EndsOf(x).Any(e => Near(e.p, p, 3.0)));
        Vec3? from = Free(items[first], items[first].End1) ? items[first].End1 : null;
        var seen = new bool[n]; var order = new List<int>();
        void W(int u)
        {
            seen[u] = true; order.Add(u);
            for (int v = 0; v < n; v++)
            {
                if (seen[v] || items[v].Type == CompType.Support) continue;
                if (!EndsOf(items[u]).Any(a => EndsOf(items[v]).Any(b => Near(a.p, b.p, 3.0)))) continue;
                if (items[u].Type == CompType.Tee && items[u].Branch1 is Vec3 bp && EndsOf(items[v]).Any(e => Near(e.p, bp, 3.0))) continue;
                W(v);
            }
        }
        W(first);
        Vec3? to = null;
        for (int k = order.Count - 1; k >= 0 && to == null; k--)
        {
            var c = items[order[k]];
            foreach (var e in new[] { c.End2, c.End1 })
                if (Free(c, e) && !(from is Vec3 f && Near(f, e, 3.0))) { to = e; break; }
        }
        return (from, to);
    }

    // مسیرهای مستقیم (لوله+شیر+فلنج+تبدیل هم‌راستا) با امتداد تا مرکز زانو؛ برای مثلث‌های شیب و کادر احاطه‌کننده
    static List<(Vec3 pmin, Vec3 pmax)> RunExtents(List<Component> items)
    {
        int cnt = items.Count;
        var par = Enumerable.Range(0, cnt).ToArray();
        int Find(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
        bool Inl(Component c) => c.Type is CompType.Pipe or CompType.Valve or CompType.Flange or CompType.Reducer;
        Vec3 U(Component c) => (c.End2 - c.End1).Unit();
        for (int i = 0; i < cnt; i++)
        {
            if (!Inl(items[i])) continue;
            for (int j = i + 1; j < cnt; j++)
            {
                if (!Inl(items[j])) continue;
                var ci = items[i]; var cj = items[j];
                bool touch = Near(ci.End1, cj.End1, 5.0) || Near(ci.End1, cj.End2, 5.0) || Near(ci.End2, cj.End1, 5.0) || Near(ci.End2, cj.End2, 5.0);
                if (touch && Math.Abs(U(ci).Dot(U(cj))) > 0.99) par[Find(i)] = Find(j);
            }
        }
        var res = new List<(Vec3, Vec3)>();
        foreach (var g in Enumerable.Range(0, cnt).Where(i => Inl(items[i])).GroupBy(Find))
        {
            var members = g.ToList();
            int pi = members.FindIndex(i => items[i].Type == CompType.Pipe);
            if (pi < 0) pi = 0;
            var p0 = items[members[pi]];
            var axis = U(p0); var org = p0.End1;
            Vec3 pmin = org, pmax = org; double tmin = 0, tmax = 0;
            foreach (int i in members)
                foreach (var e in new[] { items[i].End1, items[i].End2 })
                {
                    double t = (e - org).Dot(axis);
                    if (t < tmin) { tmin = t; pmin = e; }
                    if (t > tmax) { tmax = t; pmax = e; }
                }
            foreach (var el in items.Where(x => (x.Type == CompType.Elbow || x.Type == CompType.Tee) && x.Centre != null))
            {
                if (Near(el.End1, pmin, 5.0) || Near(el.End2, pmin, 5.0) || (el.Branch1 is Vec3 b1 && Near(b1, pmin, 5.0)))
                {
                    var v = el.Centre.Value - pmin;
                    if ((v - axis * v.Dot(axis)).Length < 3.0) pmin = el.Centre.Value;
                }
                if (Near(el.End1, pmax, 5.0) || Near(el.End2, pmax, 5.0) || (el.Branch1 is Vec3 b2 && Near(b2, pmax, 5.0)))
                {
                    var v = el.Centre.Value - pmax;
                    if ((v - axis * v.Dot(axis)).Length < 3.0) pmax = el.Centre.Value;
                }
            }
            res.Add((pmin, pmax));
        }
        return res;
    }


    static List<(Vec3 p, Vec3 other)> EndsOf(Component c)
    {
        var l = new List<(Vec3, Vec3)> { (c.End1, c.Centre ?? c.End2), (c.End2, c.Centre ?? c.End1) };
        if (c.Branch1 is Vec3 b) l.Add((b, c.Centre ?? c.End1));
        return l;
    }

    static List<Part> Split(PipeLine line, IsoOptions o, int minTarget = 0)
    {
        var items = line.Items; int n = items.Count;
        var single = new List<Part> { new Part { Items = items } };
        int forced = line.Info != null && line.Info.Sheets > 0 ? line.Info.Sheets : o.ForceSheets;
        if (n < 4 || forced == 1) return single;
        if (forced <= 0 && o.MinScale <= 0 && o.MaxComplexity <= 0 && minTarget <= 1) return single;

        var ends = items.Select(EndsOf).ToList();
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        var links = new List<(int i, int j, Vec3 p, Vec3 oi, Vec3 oj)>();
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                foreach (var ei in ends[i]) foreach (var ej in ends[j])
                    if (Near(ei.p, ej.p, 3.0)) { adj[i].Add(j); adj[j].Add(i); links.Add((i, j, ei.p, ei.other, ej.other)); }

        AddOletHosts(items, adj);

        double Wt(Component c) => c.Type == CompType.Flange ? 0.12
                                : c.Type == CompType.Support ? 0.15
                                : c.Type == CompType.Pipe ? 0.85
                                : c.Type == CompType.Tee ? 1.5
                                : c.Type == CompType.Valve ? 1.1 : 1.0;

        double totalW = items.Sum(Wt);
        int targetSheets = forced > 1 ? Math.Min(forced, Math.Max(2, n / 4))
                         : o.MaxComplexity > 0 && totalW > o.MaxComplexity ? (int)Math.Ceiling(totalW / o.MaxComplexity)
                         : 1;
        if (forced <= 0 && minTarget > targetSheets) targetSheets = minTarget;
        if (targetSheets <= 1) return single;

        double cap = totalW / targetSheets * 1.15;

        // پیمایش پیوسته شاخه‌ای (اول مسیر اصلی کامل می‌شود، سپس انشعابات سه‌راهی در شیت‌های بعدی)
        int SubtreeSize(int start, int block, HashSet<int> vis)
        {
            if (!vis.Add(start)) return 0;
            int cnt = 1;
            foreach (int nb in adj[start])
                if (nb != block && !vis.Contains(nb) && vis.Count < 60)
                    cnt += SubtreeSize(nb, start, vis);
            return cnt;
        }

        // وزن زیردرخت (برای نگه‌داشتن یک شاخه فرعی کامل در یک شیت)
        double SubtreeW(int start, int block, HashSet<int> vis)
        {
            if (!vis.Add(start)) return 0;
            double w = Wt(items[start]);
            foreach (int nb in adj[start])
                if (nb != block && !vis.Contains(nb) && vis.Count < 80)
                    w += SubtreeW(nb, start, vis);
            return w;
        }
        // آیا v از طریق نقطه انشعاب (BRANCH1) به سه‌راهی u وصل است؟
        bool ViaBranch(int u, int v) => items[u].Type == CompType.Tee && items[u].Branch1 is Vec3 bp
                                         && EndsOf(items[v]).Any(e => Near(e.p, bp, 3.0));
        // تقسیم شیت مثل Plant 3D: هر شاخه سه‌راهی با همه زیرشاخه‌هایش یک بلوک است (اگر جا دارد در یک شیت می‌ماند)،
        // مسیر اصلی بر حسب وزن به تکه‌های متوازن روی لوله‌ی مستقیم بریده می‌شود
        var group = Enumerable.Repeat(-1, n).ToArray();
        var assigned = new bool[n];
        var blocks = new List<List<int>>();

        void WalkFull(int u, int parent, List<int> acc)
        {
            assigned[u] = true; acc.Add(u);
            foreach (int v in adj[u].Distinct())
                if (!assigned[v] && v != parent) WalkFull(v, u, acc);
        }
        void WalkMain(int u, int parent, List<int> chain, List<(int u, int v)> br)
        {
            assigned[u] = true; chain.Add(u);
            foreach (int v in adj[u].Distinct())
            {
                if (assigned[v] || v == parent) continue;
                if (ViaBranch(u, v)) br.Add((u, v)); else WalkMain(v, u, chain, br);
            }
        }
        void MakeBlocks(int start, int parent)
        {
            double w = SubtreeW(start, parent, new HashSet<int>());
            if (parent >= 0 && w <= cap * 1.25)
            {
                var acc = new List<int>(); WalkFull(start, parent, acc); blocks.Add(acc); return;
            }
            var chain = new List<int>(); var br = new List<(int u, int v)>();
            WalkMain(start, parent, chain, br);
            double chainW = chain.Sum(ix => Wt(items[ix]));
            int k = Math.Max(1, (int)Math.Ceiling(chainW / cap));
            double chunkCap = chainW / k * 1.05;
            var cur = new List<int>(); double cw = 0; int prevIdx = -1;
            foreach (int idx in chain)
            {
                bool canCut = items[idx].Type == CompType.Pipe && prevIdx >= 0
                              && items[prevIdx].Type != CompType.Flange && items[prevIdx].Type != CompType.Valve;
                // مثل Plant 3D: برش ترجیحاً کنار ردیوسر (تغییر سایز) است، پس کمی زودتر مجاز می‌شود
                bool nearRed = prevIdx >= 0 && items[prevIdx].Type == CompType.Reducer;
                if (canCut && (cw >= chunkCap || (nearRed && cw >= chunkCap * 0.65)) && blocks.Count + 1 < 12) { blocks.Add(cur); cur = new List<int>(); cw = 0; }
                cur.Add(idx); cw += Wt(items[idx]); prevIdx = idx;
            }
            if (cur.Count > 0) blocks.Add(cur);
            foreach (var (u, v) in br)
                if (!assigned[v]) MakeBlocks(v, u);
        }

        int startNode = Enumerable.Range(0, n)
            .Where(i => items[i].Type != CompType.Support)
            .OrderBy(i => adj[i].Distinct().Count())
            .FirstOrDefault();
        MakeBlocks(startNode, -1);
        for (int i = 0; i < n; i++)
            if (!assigned[i]) MakeBlocks(i, -1);
        for (int bi = 0; bi < blocks.Count; bi++)
            foreach (int ix in blocks[bi]) group[ix] = bi;

        // مرحله کلیدی Plant 3D: تضمین اینکه هر شیت ۱۰۰٪ یک گراف پیوسته است (هیچ تکه لوله جداافتاده‌ای در گوشه شیت نماند!)
        var finalGroups = new List<List<int>>();
        foreach (var g in Enumerable.Range(0, n).GroupBy(i => group[i]).OrderBy(g => g.Key))
        {
            var set = new HashSet<int>(g);
            var visited = new HashSet<int>();
            var comps = new List<List<int>>();
            foreach (int node in set)
            {
                if (visited.Contains(node)) continue;
                var comp = new List<int>();
                var q = new Queue<int>();
                q.Enqueue(node); visited.Add(node);
                while (q.Count > 0)
                {
                    int cur = q.Dequeue();
                    comp.Add(cur);
                    foreach (int nb in adj[cur])
                        if (set.Contains(nb) && visited.Add(nb)) q.Enqueue(nb);
                }
                comps.Add(comp);
            }
            foreach (var comp in comps)
                finalGroups.Add(comp);
        }

        // ادغام قطعات خیلی کوچک (کمتر از ۳ المان مثل یک فلنج یا تکه لوله تنها) با شیتِ همسایه متصل به آن
        for (int gi = finalGroups.Count - 1; gi >= 0; gi--)
        {
            double gw = finalGroups[gi].Sum(idx => Wt(items[idx]));
            if (finalGroups.Count > 1 && (finalGroups[gi].Count <= 2 || gw < 1.8))
            {
                int targetG = -1;
                foreach (int u in finalGroups[gi])
                {
                    foreach (int nb in adj[u])
                    {
                        int ng = finalGroups.FindIndex(lst => lst.Contains(nb));
                        if (ng >= 0 && ng != gi) { targetG = ng; break; }
                    }
                    if (targetG >= 0) break;
                }
                if (targetG < 0)
                {   // قطعه جدا‌افتاده (بدون اتصال): به سبک‌ترین شیت دیگر اضافه شود، نه شیت جدا
                    double best = double.MaxValue;
                    for (int g2 = 0; g2 < finalGroups.Count; g2++)
                    {
                        if (g2 == gi) continue;
                        double w2 = finalGroups[g2].Sum(idx => Wt(items[idx]));
                        if (w2 < best) { best = w2; targetG = g2; }
                    }
                }
                if (targetG >= 0)
                {
                    finalGroups[targetG].AddRange(finalGroups[gi]);
                    finalGroups.RemoveAt(gi);
                }
            }
        }

        // تعداد شیت‌ها از هدف بیشتر است (مثلاً PCF ناپیوسته): سبک‌ترین گروه را در سبک‌ترین گروه دیگر ادغام کن تا وزن از cap*1.5 نگذرد
        double GW(List<int> g) => g.Sum(idx => Wt(items[idx]));
        while (finalGroups.Count > targetSheets)
        {
            // قطعات متصل تا cap*1.5 ادغام می‌شوند؛ قطعات بی‌ارتباط (جدا از هم) فقط اگر مجموع وزن کم باشد، چون خوانایی اولویت دارد
            bool LinkedG(List<int> g1, List<int> g2) => links.Any(l => (g1.Contains(l.i) && g2.Contains(l.j)) || (g1.Contains(l.j) && g2.Contains(l.i)));
            List<int> small = null, other = null;
            foreach (var cs in finalGroups.OrderBy(GW))
            {
                var cand = finalGroups.Where(g => g != cs && GW(cs) + GW(g) <= (LinkedG(cs, g) ? cap * 1.5 : cap * 0.55)).OrderBy(GW).FirstOrDefault();
                if (cand != null) { small = cs; other = cand; break; }
            }
            if (small == null) break;
            other.AddRange(small); finalGroups.Remove(small);
        }

        if (Environment.GetEnvironmentVariable("ISO_DEBUG") != null) { Console.Error.WriteLine($"target={targetSheets} cap={cap:0.0} totalW={totalW:0.0}"); for (int gi = 0; gi < finalGroups.Count; gi++) Console.Error.WriteLine($"  group {gi}: n={finalGroups[gi].Count} w={finalGroups[gi].Sum(ix => Wt(items[ix])):0.0} bore={string.Join(",", finalGroups[gi].Select(ix => Nd(items[ix].Bore1)).Distinct())}"); }
        if (Environment.GetEnvironmentVariable("ISO_DEBUG") != null)
            foreach (var l in links) { int gi = finalGroups.FindIndex(g => g.Contains(l.i)), gj = finalGroups.FindIndex(g => g.Contains(l.j)); if (gi != gj) Console.Error.WriteLine($"  link g{gi}-g{gj} {items[l.i].Type}/{items[l.j].Type} {Nd(items[l.i].Bore1)}"); }
        if (finalGroups.Count <= 1) return single;

        for (int gi = 0; gi < finalGroups.Count; gi++)
            foreach (int i in finalGroups[gi]) group[i] = gi;

        var parts = finalGroups.Select(g => new Part { Items = g.OrderBy(i => i).Select(i => items[i]).ToList() }).ToList();
        foreach (var l in links)
        {
            int gi = group[l.i], gj = group[l.j];
            if (gi == gj) continue;
            parts[gi].Conts.Add((l.p, l.oi, $"CONT'D ON DWG# {line.Reference}-{gj + 1}"));
            parts[gj].Conts.Add((l.p, l.oj, $"CONT'D FROM DWG# {line.Reference}-{gi + 1}"));
        }
        return parts;
    }
    internal static Vec3 UpFor(Vec3 u, double rot, Vec3? customUp = null)
    {
        if (customUp is Vec3 cu && cu.Length > 0.1)
        {
            var cp = cu - u * u.Dot(cu);
            if (cp.Length > 0.15) return cp.Unit();
        }
        var z = new Vec3(0, 0, 1); var p = z - u * u.Dot(z);
        if (p.Length < 0.2) { var x = new Vec3(1, 0, 0); p = x - u * u.Dot(x); }
        p = p.Unit();
        if (Proj(p, rot).Y < -1e-6) p = p * -1;
        return p;
    }

    internal static List<(P2 a, P2 b)> SymbolSegments(SymbolDb db, string name, P2 centre, Vec3 u, double rot, double scale, double sx, Vec3? customUp = null)
    {
        var res = new List<(P2, P2)>();
        var up = UpFor(u, rot, customUp); var side = u.Cross(up).Unit();
        P2 M(double[] q) => centre + Proj(u * (q[0] * scale * sx) + up * (q[1] * scale) + side * (q[2] * scale), rot);
        foreach (var pl in db.Polylines(name))
            for (int i = 0; i + 1 < pl.Count; i++) res.Add((M(pl[i]), M(pl[i + 1])));
        return res;
    }

    internal static bool IsCap(Component c) => c != null && c.Type == CompType.Flange && (c.Symbol == "CAP" || (c.Skey ?? "").StartsWith("CA", StringComparison.OrdinalIgnoreCase) || (c.Description ?? "").StartsWith("CAP", StringComparison.OrdinalIgnoreCase));
    static string CatOf(CompType t) => t == CompType.Pipe ? "PIPE" : t == CompType.Flange ? "FLANGES"
                                    : t == CompType.Valve ? "VALVES / IN-LINE ITEMS" : "FITTINGS";

    internal static List<P2[]> SymbolFills(SymbolDb db, string name, P2 centre, Vec3 u, double rot, double scale, double sx, Vec3? customUp = null)
    {
        return new List<P2[]>();
    }

    static List<string> WrapText(string text, int max, int maxLines)
    {
        var lines = new List<string>(); string cur = "";
        foreach (var w in (text ?? "").Split(' '))
        {
            if ((cur + " " + w).Trim().Length > max && cur.Length > 0) { lines.Add(cur); cur = w; }
            else cur = (cur + " " + w).Trim();
        }
        if (cur.Length > 0) lines.Add(cur);
        if (lines.Count > maxLines) { lines = lines.Take(maxLines).ToList(); }
        return lines;
    }

    static double DrawBomSpec(IsoDrawing d, IsoOptions o, List<Bom> bom, double titleH, int spoolCount)
    {
        double x0 = o.SheetW - o.Margin - o.RightStrip + 2, w = o.RightStrip - 4;
        double top = o.SheetH - o.Margin - 3, limit = o.Margin + titleH + (o.CutList ? 34.0 : 3.0);
        double availH = Math.Max(45.0, top - limit);
        double xDesc = x0 + 9.5, xNs = x0 + w - 29, xCode = x0 + w - 21.5, xQty = x0 + w - 7.2;   // ستون توضیح قطعه پهن‌تر
        string[] sections = { "FABRICATION MATERIALS", "ERECTION MATERIALS" };
        string[][] cats = { new[] { "PIPE", "FITTINGS", "BOLTS", "SUPPORTS" }, new[] { "FLANGES", "GASKETS", "VALVES / IN-LINE ITEMS" } };

        int totalCats = cats.SelectMany(x => x).Count(cat => bom.Any(b => b.Cat == cat));
        double estH = bom.Count * 5.5 + totalCats * 4.8 + 26.0;
        double sc = estH > availH ? Math.Max(0.62, availH / estH) : 1.0;
        double th = 1.68 * Math.Max(0.76, sc);
        double lineStep = 2.80 * sc;
        int maxChars = (int)((xNs - xDesc - 2) / (0.556 * th));
        int maxLines = sc < 0.78 ? 1 : 2;

        double y = top;
        for (int s = 0; s < 2; s++)
        {
            var secRows = bom.Where(b => cats[s].Contains(b.Cat)).ToList();
            if (secRows.Count == 0) continue;
            if (y - 16 * sc < o.Margin + titleH + 3) break;
            double tw = 0.68 * 2.15 * sections[s].Length + 7.5;
            d.Rect(x0 + 1, y - 5.0 * sc, x0 + 1 + tw, y, "ISO-BOM");
            d.Text(new P2(x0 + 3.0, y - 2.5 * sc), sections[s], 2.10 * Math.Max(0.82, sc), 0, false, "ISO-BOM");
            y -= 7.6 * sc;
            d.Text(new P2(x0 + 1, y), "PT NO", 1.65 * Math.Max(0.8, sc), 0, false, "ISO-BOM");
            d.Text(new P2(xDesc, y), "COMPONENT DESCRIPTION", 1.65 * Math.Max(0.8, sc), 0, false, "ISO-BOM");
            d.Text(new P2(xNs, y), "N.S.", 1.65 * Math.Max(0.8, sc), 0, false, "ISO-BOM");
            d.Text(new P2(xCode, y), "ITEM CODE", 1.65 * Math.Max(0.8, sc), 0, false, "ISO-BOM");
            d.Text(new P2(xQty, y), "QTY", 1.65 * Math.Max(0.8, sc), 0, false, "ISO-BOM");
            d.Line(new P2(x0 + 1, y - 1.5 * sc), new P2(x0 + w, y - 1.5 * sc), "ISO-BOM");
            y -= 4.4 * sc;
            foreach (var cat in cats[s])
            {
                var rows = secRows.Where(b => b.Cat == cat).ToList();
                if (rows.Count == 0) continue;
                if (y - 7 * sc < o.Margin + titleH + 3) break;
                d.Text(new P2(xDesc, y), cat, 1.90 * Math.Max(0.8, sc), 0, false, "ISO-BOM");
                d.Line(new P2(xDesc, y - 1.2 * sc), new P2(xDesc + 0.66 * 1.95 * cat.Length + 3, y - 1.2 * sc), "ISO-BOM");
                y -= 3.8 * sc;
                foreach (var b in rows)
                {
                    var lines = WrapText(b.Desc, maxChars, maxLines);
                    double rowH = Math.Max(1, lines.Count) * lineStep + 1.1 * sc;
                    if (y - rowH < o.Margin + titleH + 3) { Warn(d, o, "spec BOM does not fit on the sheet (rows left out)"); d.Text(new P2(xDesc, y), "...", th, 0, false, "ISO-BOM"); return y - 2; }
                    d.Text(new P2(x0 + 1.5, y), b.Id.ToString(Inv), th, 0, false, "ISO-BOM");
                    for (int li = 0; li < lines.Count; li++) d.Text(new P2(xDesc, y - li * lineStep), lines[li], th * 0.96, 0, false, "ISO-BOM");
                    d.Text(new P2(xNs, y), b.Nd ?? "", th, 0, false, "ISO-BOM");
                    string codeStr = b.Code ?? "";
                    if (codeStr.Length > 13) codeStr = codeStr.Substring(0, 13);
                    d.Text(new P2(xCode, y), codeStr, th * 0.96, 0, false, "ISO-BOM");
                    d.Text(new P2(xQty, y), b.IsPipe ? Math.Max(0.1, b.Qty / 1000).ToString("0.0", Inv) + "M" : b.Qty.ToString("0", Inv), th, 0, false, "ISO-BOM");
                    y -= rowH;
                }
                y -= 0.7 * sc;
            }
            y -= 2.0 * sc;
        }
        if (y - 7 * sc > o.Margin + titleH + 3 && spoolCount > 0)
        {
            string spTxt = "PIPE SPOOLS: " + string.Join(" ", Enumerable.Range(1, Math.Min(spoolCount, 8)).Select(i => $"[{i}]"));
            d.Text(new P2(x0 + 2, y - 1.5), spTxt, 1.80, 0, false, "ISO-BOM");
            y -= 4.8 * sc;
        }
        return y;
    }

    static double DrawCutSpec(IsoDrawing d, IsoOptions o, List<(int no, string nd, double len, bool e1, bool e2)> cut, double top, double limit)
    {
        double x0 = o.SheetW - o.Margin - o.RightStrip + 2, w = o.RightStrip - 4, half = w / 2;
        double cf = Math.Min(1.0, half / 56.0);   // ستون‌های جدول Cut Length متناسب با عرض ستون راست
        int pairs = Math.Max(1, (cut.Count + 1) / 2);
        double avail = Math.Max(14.0, top - limit - 9.0);
        double rowStep = Math.Min(3.2, Math.Max(2.1, avail / pairs));
        double th = Math.Min(1.90, rowStep * 0.62);

        double tw = 0.68 * 2.15 * "CUT PIPE LENGTH".Length + 7.5;
        d.Rect(x0 + 1, top - 5.0, x0 + 1 + tw, top, "ISO-BOM");
        d.Text(new P2(x0 + 3.0, top - 2.5), "CUT PIPE LENGTH", 2.10, 0, false, "ISO-BOM");
        double y = top - 8.0;
        for (int k = 0; k < 2; k++)
        {
            double xo = x0 + k * half;
            d.Text(new P2(xo + 1, y), "PIECE NO", 1.60, 0, false, "ISO-BOM");
            d.Text(new P2(xo + 15 * cf, y), "CUT LENGTH", 1.60, 0, false, "ISO-BOM");
            d.Text(new P2(xo + 33 * cf, y), "N.S.", 1.60, 0, false, "ISO-BOM");
            d.Text(new P2(xo + 43 * cf, y), "REMARKS", 1.60, 0, false, "ISO-BOM");
        }
        d.Line(new P2(x0 + 1, y - 1.5), new P2(x0 + w, y - 1.5), "ISO-BOM");
        y -= 3.6;
        int rowsPerSet = (int)Math.Max(1, (y - limit) / rowStep);
        var left = cut.Where((c, i) => i % 2 == 0).Take(rowsPerSet).ToList();
        var right = cut.Where((c, i) => i % 2 == 1).Take(rowsPerSet).ToList();
        void Rows(List<(int no, string nd, double len, bool e1, bool e2)> rows, double xo)
        {
            double yy = y;
            foreach (var r in rows)
            {
                d.Text(new P2(xo + 1, yy), "<" + r.no + ">", th, 0, false, "ISO-BOM");
                d.Text(new P2(xo + 16 * cf, yy), CutLen(r.len), th, 0, false, "ISO-BOM");
                d.Text(new P2(xo + 33 * cf, yy), r.nd, th, 0, false, "ISO-BOM");
                yy -= rowStep;
            }
        }
        Rows(left, x0); Rows(right, x0 + half);
        double bottom = y - Math.Max(left.Count, right.Count) * rowStep;
        int shown = left.Count + right.Count;
        if (shown < cut.Count)
        {
            Warn(d, o, $"cut list truncated ({shown}/{cut.Count} pieces shown)");
            d.Text(new P2(x0 + 1.5, bottom - 2.5), $"... +{cut.Count - shown} more", 1.8, 0, false, "ISO-BOM");
        }
        return bottom;
    }

    internal static IEnumerable<(P2 a, P2 b)> CutSeg(P2 a, P2 b, P2 c, P2 u, double h)
    {
        var ab = b - a; double len = ab.Length;
        if (len < 1e-9) { yield return (a, b); yield break; }
        var dir = ab * (1 / len);
        double cross = dir.X * u.Y - dir.Y * u.X;
        double off = Math.Abs((a.X - c.X) * u.Y - (a.Y - c.Y) * u.X);
        if (Math.Abs(cross) > 0.12 || off > 1.2) { yield return (a, b); yield break; }
        double ta = (a.X - c.X) * u.X + (a.Y - c.Y) * u.Y, tb = (b.X - c.X) * u.X + (b.Y - c.Y) * u.Y;
        double lo = Math.Min(ta, tb), hi = Math.Max(ta, tb);
        if (hi <= -h + 1e-6 || lo >= h - 1e-6) { yield return (a, b); yield break; }
        if (lo < -h - 0.05) yield return (c + u * lo, c + u * (-h));
        if (hi > h + 0.05) yield return (c + u * h, c + u * hi);
    }

    static void AddOletHosts(List<Component> items, List<int>[] adj)
    {
        for (int i = 0; i < items.Count; i++)
        {
            bool isSup = items[i].Type == CompType.Support;
            Vec3? at = items[i].Type == CompType.Olet ? items[i].Centre : isSup ? items[i].End1 : (Vec3?)null;
            if (at == null) continue;
            bool linked = false;
            for (int j = 0; j < items.Count; j++)
            {
                if (i == j || items[j].Type == CompType.Support) continue;
                bool validHost = isSup
                    ? (items[j].Type == CompType.Pipe || items[j].Type == CompType.Elbow || items[j].Type == CompType.Tee)
                    : items[j].Type == CompType.Pipe;
                if (!validHost) continue;
                double tol = isSup ? Math.Max(35.0, Math.Max(items[j].Bore1, 50.0) * 0.85) : Math.Max(3.0, items[j].Bore1 * 0.55);
                if (Geometry.DistToSeg(at.Value, items[j].End1, items[j].End2) <= tol)
                {
                    adj[i].Add(j);
                    adj[j].Add(i);
                    linked = true;
                }
            }
            if (isSup && !linked)
            {
                int bestJ = -1;
                double bestD = 600.0;
                for (int j = 0; j < items.Count; j++)
                {
                    if (i == j || items[j].Type == CompType.Support) continue;
                    double d = Geometry.DistToSeg(at.Value, items[j].End1, items[j].End2);
                    if (d < bestD) { bestD = d; bestJ = j; }
                }
                if (bestJ >= 0) { adj[i].Add(bestJ); adj[bestJ].Add(i); }
            }
        }
    }

    static List<int> TraversalOrder(List<Component> items)
    {
        int n = items.Count;
        var ends = items.Select(EndsOf).ToList();
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                foreach (var ei in ends[i]) foreach (var ej in ends[j])
                    if (Near(ei.p, ej.p)) { adj[i].Add(j); adj[j].Add(i); }
        AddOletHosts(items, adj);
        var order = new List<int>(); var seen = new bool[n];
        foreach (int s0 in Enumerable.Range(0, n).OrderBy(i => adj[i].Distinct().Count()))
        {
            if (seen[s0]) continue;
            var q = new Queue<int>(); q.Enqueue(s0); seen[s0] = true;
            while (q.Count > 0)
            {
                int a = q.Dequeue(); order.Add(a);
                foreach (int b in adj[a].OrderBy(x => x)) if (!seen[b]) { seen[b] = true; q.Enqueue(b); }
            }
        }
        return order;
    }

    static P2 DrawPlant3DContinuation(IsoDrawing d, P2 startPt, P2 outDir, List<(P2 a, P2 b)> occ)
    {
        outDir = outDir.Unit();
        if (outDir.Length < 1e-4) outDir = new P2(1, -0.5).Unit();
        P2 perp = outDir.Perp();

        double cur = 0.8;
        for (int i = 0; i < 3; i++)
        {
            P2 p0 = startPt + outDir * cur;
            P2 p1 = startPt + outDir * (cur + 1.8);
            d.Line(p0, p1, "ISO-SYMBOL");
            occ.Add((p0, p1));
            cur += 2.8;
        }

        P2 waveCenter = startPt + outDir * (cur + 0.5);
        double wHalf = 2.2;
        double amp = 0.85;
        P2 w0 = waveCenter - perp * wHalf;
        P2 w1 = waveCenter - perp * (wHalf * 0.5) + outDir * amp;
        P2 w2 = waveCenter;
        P2 w3 = waveCenter + perp * (wHalf * 0.5) - outDir * amp;
        P2 w4 = waveCenter + perp * wHalf;
        d.Line(w0, w1, "ISO-TEXT");
        d.Line(w1, w2, "ISO-TEXT");
        d.Line(w2, w3, "ISO-TEXT");
        d.Line(w3, w4, "ISO-TEXT");
        occ.Add((w0, w4));
        return waveCenter;
    }

    static IsoDrawing BuildSheet(PipeLine line, IsoOptions o, SheetCtx ctx)
    {
        var db = o.Symbols ?? SymbolDb.Default();
        var d = new IsoDrawing { Name = line.Reference, Width = o.SheetW, Height = o.SheetH, SheetIndex = ctx.Index, SheetCount = ctx.Count };
        var items = line.Items;
        var seq = TraversalOrder(items).Select(i => items[i]).ToList();
        double rot = o.NorthRotation;
        DrawFrame(d, o);
        TitleBlock(d, o, line, ctx);

        var warp = BuildAxisWarp(items);
        var pts = new List<P2>();
        foreach (var c in items)
        {
            pts.Add(Proj(warp(c.End1), rot)); pts.Add(Proj(warp(c.End2), rot));
            if (c.Centre is Vec3 cc) pts.Add(Proj(warp(cc), rot));
            if (c.Branch1 is Vec3 bb) pts.Add(Proj(warp(bb), rot));
            // اضافه کردن رئوس مثلث‌های شیب به کادر احاطه‌کننده تا هرگز از کادر شیت بیرون نزنند
            if (c.Type == CompType.Pipe)
            {
                Vec3 dv = c.End2 - c.End1;
                double dx = Math.Abs(dv.X), dy = Math.Abs(dv.Y), dz = Math.Abs(dv.Z);
                if (dz > 8.0 && Math.Sqrt(dx * dx + dy * dy) > 8.0)
                {
                    Vec3 pHigh = c.End1.Z >= c.End2.Z ? c.End1 : c.End2;
                    Vec3 pLow = c.End1.Z < c.End2.Z ? c.End1 : c.End2;
                    pts.Add(Proj(warp(new Vec3(pHigh.X, pHigh.Y, pLow.Z)), rot));
                }
                else if (dx > 8.0 && dy > 8.0)
                {
                    pts.Add(Proj(warp(new Vec3(c.End1.X, c.End2.Y, c.End1.Z)), rot));
                    pts.Add(Proj(warp(new Vec3(c.End2.X, c.End1.Y, c.End1.Z)), rot));
                }
            }
        }
        foreach (var (rmin, rmax) in RunExtents(items))
        {
            Vec3 dv2 = rmax - rmin;
            double rdx = Math.Abs(dv2.X), rdy = Math.Abs(dv2.Y), rdz = Math.Abs(dv2.Z);
            if (((rdx > 8.0 ? 1 : 0) + (rdy > 8.0 ? 1 : 0) + (rdz > 8.0 ? 1 : 0)) < 2) continue;
            bool vs = rdz > 8.0;
            pts.Add(Proj(warp(rmin), rot)); pts.Add(Proj(warp(rmax), rot));
        }
        var (ax0, ax1, ay0, ay1) = Area(o);
        P2 northPos = new P2(ax0 + 13, ay1 - 13);
        NorthArrow(d, northPos, o);
        if (pts.Count == 0) return d;

        double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
        double minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
        double bw = maxX - minX, bh = maxY - minY;
        double aw = ax1 - ax0 - 48, ah = ay1 - ay0 - 44;
        double s = 0.22;
        if (bw > 1e-6) s = Math.Min(s, aw / bw);
        if (bh > 1e-6) s = Math.Min(s, ah / bh);
        d.Scale = s;
        var bc = new P2((minX + maxX) / 2, (minY + maxY) / 2);
        var ac = new P2((ax0 + ax1) / 2 + 4, (ay0 + ay1) / 2 - 2);
        P2 PpBase(Vec3 v) => ac + (Proj(warp(v), rot) - bc) * s;
        // مسیرهای مورب و مستقیم: تنظیم طول تصویری شیرها (معمولی و پروانه‌ای)، فلنج‌ها و تبدیل‌ها روی کاغذ
        // تا نماد شیرها هرگز بیش از حد کشیده یا جمع نشود و خطوط شاهد دایمنشن دقیقاً روی دو سر شیر/تبدیل بنشینند
        var diagChains = new List<(Vec3 A, Vec3 B, P2 pa, P2 pb)>();
        var allRunExtents = RunExtents(items);
        foreach (var (rmin, rmax) in allRunExtents)
        {
            Vec3 dvr = rmax - rmin;
            if (((Math.Abs(dvr.X) > 8.0 ? 1 : 0) + (Math.Abs(dvr.Y) > 8.0 ? 1 : 0) + (Math.Abs(dvr.Z) > 8.0 ? 1 : 0)) < 2) continue;
            diagChains.Add((rmin, rmax, PpBase(rmin), PpBase(rmax)));
        }
        P2 PpDiag(Vec3 v)
        {
            foreach (var ch in diagChains)
            {
                var ab = ch.B - ch.A; double L2 = ab.Dot(ab);
                if (L2 < 1.0) continue;
                double t = (v - ch.A).Dot(ab) / L2;
                if (t >= -0.001 && t <= 1.001 && (v - (ch.A + ab * t)).Length < 4.0) return ch.pa + (ch.pb - ch.pa) * t;
            }
            return PpBase(v);
        }

        var subRunMaps = new List<(Vec3 A, Vec3 axis3, double L3, P2 pa, P2 dir2, double L2, double[] u3, double[] d2)>();
        foreach (var (rmin, rmax) in allRunExtents)
        {
            Vec3 dvr = rmax - rmin;
            double fullL3 = dvr.Length;
            if (fullL3 < 5.0) continue;
            Vec3 axis3 = dvr * (1.0 / fullL3);
            bool isDiag = ((Math.Abs(dvr.X) > 8.0 ? 1 : 0) + (Math.Abs(dvr.Y) > 8.0 ? 1 : 0) + (Math.Abs(dvr.Z) > 8.0 ? 1 : 0)) >= 2;
            bool hasDiagValve = isDiag && items.Any(x => x.Type == CompType.Valve && Geometry.DistToSeg((x.End1 + x.End2) * 0.5, rmin, rmax) < 4.0);
            if (!hasDiagValve) continue;

            // نقاط انشعاب میانی (مرکز سه‌راهی و اولت) ثابت می‌مانند تا شاخه‌های فرعی هرگز از خط اصلی جدا نشوند
            var pinTs = new List<double> { 0.0, fullL3 };
            foreach (var c in items)
            {
                if ((c.Type == CompType.Tee || c.Type == CompType.Olet || c.Type == CompType.Elbow) && c.Centre is Vec3 cc)
                {
                    double tc = (cc - rmin).Dot(axis3);
                    if (tc > 3.0 && tc < fullL3 - 3.0 && (cc - (rmin + axis3 * tc)).Length < 4.0)
                        pinTs.Add(tc);
                }
            }
            pinTs.Sort();
            var pins = new List<double> { pinTs[0] };
            for (int i = 1; i < pinTs.Count; i++)
                if (pinTs[i] - pins[pins.Count - 1] > 3.0) pins.Add(pinTs[i]);
            pins[pins.Count - 1] = fullL3;

            for (int pi = 0; pi + 1 < pins.Count; pi++)
            {
                Vec3 subA = rmin + axis3 * pins[pi];
                Vec3 subB = rmin + axis3 * pins[pi + 1];
                double L3 = pins[pi + 1] - pins[pi];
                if (L3 < 5.0) continue;
                P2 pa = PpDiag(subA), pb = PpDiag(subB);
                double L2 = (pb - pa).Length;
                if (L2 < 2.0) continue;
                P2 dir2 = (pb - pa) * (1.0 / L2);

                var ts = new List<double> { 0.0, L3 };
                void AddT(Vec3 p)
                {
                    double t = (p - subA).Dot(axis3);
                    if (t >= -2.0 && t <= L3 + 2.0 && (p - (subA + axis3 * t)).Length < 4.0)
                        ts.Add(Math.Max(0.0, Math.Min(L3, t)));
                }
                foreach (var c in items)
                {
                    AddT(c.End1); AddT(c.End2);
                    if (c.Centre is Vec3 cc) AddT(cc);
                    if (c.Branch1 is Vec3 bb) AddT(bb);
                }
                ts.Sort();
                var u3 = new List<double> { ts[0] };
                for (int i = 1; i < ts.Count; i++)
                    if (ts[i] - u3[u3.Count - 1] > 0.8) u3.Add(ts[i]);
                u3[u3.Count - 1] = L3;

                int m = u3.Count - 1;
                if (m <= 1)
                {
                    subRunMaps.Add((subA, axis3, L3, pa, dir2, L2, new[] { 0.0, L3 }, new[] { 0.0, L2 }));
                    continue;
                }

                var baseW = new double[m];
                var fixedW = new double[m];
                var isFixed = new bool[m];

                for (int k = 0; k < m; k++)
                {
                    double seg3 = u3[k + 1] - u3[k];
                    Vec3 pMid = subA + axis3 * ((u3[k] + u3[k + 1]) * 0.5);
                    if (isDiag)
                        baseW[k] = Math.Pow(Math.Max(1.0, seg3), 0.72);
                    else
                        baseW[k] = Math.Max(0.5, (PpDiag(subA + axis3 * u3[k + 1]) - PpDiag(subA + axis3 * u3[k])).Length);

                    var vComp = items.FirstOrDefault(x => x.Type == CompType.Valve
                        && (x.End2 - x.End1).Length > 1.0
                        && Geometry.DistToSeg(pMid, x.End1, x.End2) < 3.0);
                    if (vComp != null)
                    {
                        bool bfly = (vComp.Skey ?? "").ToUpperInvariant().StartsWith("VF") || (vComp.Description ?? "").ToLowerInvariant().Contains("butterfly");
                        double vLen3 = Math.Max(1.0, (vComp.End2 - vComp.End1).Length);
                        fixedW[k] = (bfly ? 5.6 : 7.2) * o.SymbolScale * (seg3 / vLen3);
                        isFixed[k] = true;
                        continue;
                    }

                    var fComp = items.FirstOrDefault(x => x.Type == CompType.Flange && !IsCap(x)
                        && (x.End2 - x.End1).Length > 0.5
                        && Geometry.DistToSeg(pMid, x.End1, x.End2) < 3.0);
                    if (fComp != null)
                    {
                        bool nearValve = items.Any(v2 => v2.Type == CompType.Valve && (Near(v2.End1, fComp.End1, 5.0) || Near(v2.End1, fComp.End2, 5.0) || Near(v2.End2, fComp.End1, 5.0) || Near(v2.End2, fComp.End2, 5.0)));
                        double fLen3 = Math.Max(1.0, (fComp.End2 - fComp.End1).Length);
                        fixedW[k] = (nearValve ? 1.5 : 2.5) * o.SymbolScale * (seg3 / fLen3);
                        isFixed[k] = true;
                        continue;
                    }

                    var rComp = items.FirstOrDefault(x => x.Type == CompType.Reducer
                        && (x.End2 - x.End1).Length > 1.0
                        && Geometry.DistToSeg(pMid, x.End1, x.End2) < 3.0);
                    if (rComp != null)
                    {
                        double rLen3 = Math.Max(1.0, (rComp.End2 - rComp.End1).Length);
                        fixedW[k] = 6.0 * o.SymbolScale * (seg3 / rLen3);
                        isFixed[k] = true;
                        continue;
                    }
                }

                double sumFixed = 0, sumFree = 0;
                for (int k = 0; k < m; k++)
                {
                    if (isFixed[k]) sumFixed += fixedW[k];
                    else sumFree += baseW[k];
                }

                var finalW = new double[m];
                if (sumFree <= 1e-6)
                {
                    double sc = sumFixed > 1e-6 ? L2 / sumFixed : 1.0;
                    for (int k = 0; k < m; k++) finalW[k] = (isFixed[k] ? fixedW[k] : 1.0) * sc;
                }
                else
                {
                    double maxFixed = L2 * 0.58;
                    double fScale = sumFixed > maxFixed && sumFixed > 1e-6 ? maxFixed / sumFixed : 1.0;
                    double remL2 = Math.Max(0.0, L2 - sumFixed * fScale);
                    for (int k = 0; k < m; k++)
                        finalW[k] = isFixed[k] ? fixedW[k] * fScale : remL2 * (baseW[k] / sumFree);
                }

                var d2 = new double[u3.Count];
                d2[0] = 0.0;
                for (int k = 0; k < m; k++) d2[k + 1] = d2[k] + finalW[k];
                subRunMaps.Add((subA, axis3, L3, pa, dir2, L2, u3.ToArray(), d2));
            }
        }

        P2 Pp(Vec3 v)
        {
            foreach (var rm in subRunMaps)
            {
                double t = (v - rm.A).Dot(rm.axis3);
                if (t < -1.5 || t > rm.L3 + 1.5) continue;
                if ((v - (rm.A + rm.axis3 * t)).Length >= 3.5) continue;
                double tc = Math.Max(0.0, Math.Min(rm.L3, t));
                int lo = 0, hi = rm.u3.Length - 1;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2;
                    if (rm.u3[mid] <= tc) lo = mid; else hi = mid;
                }
                double span3 = rm.u3[hi] - rm.u3[lo];
                double frac = span3 < 1e-6 ? 0.0 : (tc - rm.u3[lo]) / span3;
                double pos2 = rm.d2[lo] + frac * (rm.d2[hi] - rm.d2[lo]);
                return rm.pa + rm.dir2 * pos2;
            }
            return PpDiag(v);
        }
        P2 Sd(Vec3 v) => Proj(v, rot).Unit();

        var bom = new List<Bom>();
        var byKey = new Dictionary<string, Bom>();
        Bom Tag(Component c)
        {
            string nd = Nd(c.Bore1);
            if (c.Type == CompType.Reducer)
            {
                double bMax = Math.Max(c.Bore1, c.Bore2), bMin = Math.Min(c.Bore1, c.Bore2);
                nd = Nd(bMax) + "x" + Nd(bMin);
            }
            if ((c.Type == CompType.Tee || c.Type == CompType.Olet) && Math.Abs(c.Bore1 - c.BranchBore) > 0.5) nd += "x" + Nd(c.BranchBore);

            string desc = ProjectSettings.ResolveTokens(c.Description, c);
            string itemCode = ProjectSettings.ResolveTokens(c.ItemCode ?? "", c);
            if (c.Type == CompType.Valve && Flanged(c) && itemCode.IndexOf("BW", StringComparison.OrdinalIgnoreCase) >= 0)
                itemCode = itemCode.Replace("BW", "FL").Replace("bw", "fl");
            if (!string.IsNullOrEmpty(itemCode) && !itemCode.Contains("-"))
                itemCode = $"{itemCode}-{nd}";

            string key = $"{c.Type}|{itemCode}|{desc}|{nd}|{c.SchClass}";
            if (!byKey.TryGetValue(key, out var b))
            {
                b = new Bom { Id = bom.Count + 1, Code = itemCode, Nd = nd, Sch = c.SchClass, Cat = IsCap(c) ? "FITTINGS" : CatOf(c.Type), IsPipe = c.Type == CompType.Pipe,
                              Desc = string.IsNullOrEmpty(desc) ? (itemCode != "" ? itemCode : c.Type.ToString()) : desc };
                bom.Add(b); byKey[key] = b;
            }
            b.Qty += c.Type == CompType.Pipe ? (c.End2 - c.End1).Length : 1;
            return b;
        }

        Bom TagSupport(Component c)
        {
            string desc = ProjectSettings.ResolveTokens(c.Description, c);
            string key = $"SUP|{c.Skey}|{desc}";
            if (!byKey.TryGetValue(key, out var b))
            {
                b = new Bom { Id = bom.Count + 1, Code = c.ItemCode ?? c.Skey, Nd = Nd(c.Bore1), Cat = "SUPPORTS",
                              Desc = string.IsNullOrEmpty(desc) ? (c.Skey ?? "SUPPORT") : desc };
                bom.Add(b); byKey[key] = b;
            }
            b.Qty += 1;
            return b;
        }

        var occ = new List<(P2 a, P2 b)>();
        var deferredLabels = new List<Action>();   // برچسب‌های کم‌اولویت: بعد از دایمنشن‌ها جای‌گذاری می‌شوند
        var placedCircles = new List<(P2 c, double r)>();
        placedCircles.Add((northPos, 15.0));

        void Seg(P2 a, P2 b, string layer) { d.Line(a, b, layer); occ.Add((a, b)); }
        int HitCount(P2 a, P2 b) { int n = 0; foreach (var (c, e) in occ) if (Cross(a, b, c, e)) n++; return n; }
        bool NearAny(P2 p, double r) { foreach (var (c, e) in occ) if (DistPtSeg(p, c, e) < r) return true; return false; }
        (P2, P2)[] BoxEdges(P2 c, P2 dir, double len, double h)
        {
            var nn = dir.Perp(); var hl = dir * (len / 2); var hh = nn * (h * 0.72);
            var a0 = c - hl - hh; var b0 = c + hl - hh; var c0 = c + hl + hh; var d0 = c - hl + hh;
            return new[] { (a0, b0), (b0, c0), (c0, d0), (d0, a0) };
        }
        double BoxCost(P2 c, P2 dir, double len, double h)
        {
            double cost = 0;
            foreach (var (e1, e2) in BoxEdges(c, dir, len, h)) cost += 160 * HitCount(e1, e2);
            cost += 160 * HitCount(c - dir * (len / 2), c + dir * (len / 2));
            if (NearAny(c, h * 0.95)) cost += 110;
            foreach (var (pc, pr) in placedCircles)
            {
                double dist = DistPtSeg(pc, c - dir * (len / 2), c + dir * (len / 2));
                if (dist < pr + h * 0.85) cost += 250 + (pr + h - dist) * 40;
            }
            return cost + OutPen(c - dir * (len / 2)) + OutPen(c + dir * (len / 2));
        }
        void AddBox(P2 c, P2 dir, double len, double h)
        {
            foreach (var e in BoxEdges(c, dir, len, h)) occ.Add(e);
            occ.Add((c - dir * (len / 2), c + dir * (len / 2)));
            placedCircles.Add((c, Math.Max(len * 0.45, h * 0.8)));
        }
        double OutPen(P2 p) => (p.X < ax0 || p.X > ax1 || p.Y < ay0 || p.Y > ay1) ? 140 : 0;

        int SegNear(P2 s1, P2 s2, double r)
        {
            int cnt = 0;
            for (int i = 0; i <= 4; i++) if (NearAny(s1 + (s2 - s1) * (i / 4.0), r)) cnt++;
            return cnt;
        }

        void DrawLeaderArrow(P2 tip, P2 fromPt, string layer = "ISO-TEXT")
        {
            P2 dir = (tip - fromPt).Unit();
            if (dir.Length < 1e-4) return;
            P2 nrm = dir.Perp();
            double arrowLen = 1.60;
            double arrowWidth = 0.65;
            P2 a1 = tip - dir * arrowLen + nrm * arrowWidth;
            P2 a2 = tip - dir * arrowLen - nrm * arrowWidth;
            d.FillPoly(new[] { tip, a1, a2 }, layer);
        }

        void PlaceTag(P2 anchor, string text, double r, double th, P2 pref, string layer, double[] dists, bool square = false, bool leader = true)
        {
            pref = pref.Unit();
            var dl = new List<double>(dists);
            double lastD = dists[dists.Length - 1];
            dl.Add(lastD + 5); dl.Add(lastD + 10); dl.Add(lastD + 16); dl.Add(lastD + 22);
            double best = double.MaxValue; P2 bestC = anchor + pref * dists[0];
            double hw = Math.Max(r, 0.33 * th * text.Length + 1.2);
            double bh = (r + 0.5) / 0.65, bl = 2 * hw + 1.0;
            for (int k = 0; k < 24; k++)
                foreach (double dist in dl)
                {
                    double ang = k * Math.PI / 12;
                    var dv = new P2(Math.Cos(ang), Math.Sin(ang));
                    var c = anchor + dv * dist;
                    double cost = dist * 0.45 + (1 - (dv.X * pref.X + dv.Y * pref.Y)) * 4.0;
                    if (leader) cost += 120 * HitCount(anchor, c);
                    cost += BoxCost(c, new P2(1, 0), bl, bh);
                    foreach (var (pc, pr) in placedCircles)
                        if ((pc - c).Length < hw + pr + 2.0) cost += 300;
                    if (cost < best) { best = cost; bestC = c; }
                }
            var dir = (bestC - anchor).Unit();
            double drawDist = (bestC - anchor).Length;
            if (leader || drawDist > 6.5)
            {
                P2 endPt = bestC - dir * (square ? r * 1.05 : r);
                d.Line(anchor, endPt, layer);
                occ.Add((anchor, endPt));
                DrawLeaderArrow(anchor, endPt, layer);
            }
            if (square) { d.Rect(bestC.X - hw, bestC.Y - r, bestC.X + hw, bestC.Y + r, layer); AddBox(bestC, new P2(1, 0), bl, bh); }
            else { d.Circle(bestC, r, layer); AddBox(bestC, new P2(1, 0), bl, bh); }
            d.Text(bestC, text, th, 0, true, layer);
        }

        bool PlaceLabel(P2 anchor, string txt, double h, P2 pref, string layer, bool leader, double[] dists, bool optional = false)
        {
            double tl = 0.56 * h * txt.Length; pref = pref.Unit();
            var dl = new List<double>(dists);
            double lastD = dists[dists.Length - 1];
            dl.Add(lastD + 5); dl.Add(lastD + 10); dl.Add(lastD + 16);
            double best = double.MaxValue; P2 bestC = anchor + pref * dists[0];
            var hx = new P2(1, 0);
            for (int k = 0; k < 24; k++)
                foreach (double dist in dl)
                {
                    double ang = k * Math.PI / 12;
                    var dv = new P2(Math.Cos(ang), Math.Sin(ang));
                    var c = anchor + dv * dist + new P2(dv.X * tl / 2, 0);
                    double cost = dist * 0.45 + (1 - (dv.X * pref.X + dv.Y * pref.Y)) * 3.5;
                    cost += BoxCost(c, hx, tl + (optional ? 3.6 : 1.4), h * (optional ? 1.9 : 1.1)) + (leader ? 110 * HitCount(anchor, c) : optional ? 260 * HitCount(anchor, c) : 0) + (optional ? 40 * SegNear(c - hx * (tl / 2), c + hx * (tl / 2), h * 1.1) : 0);
                    if (cost < best) { best = cost; bestC = c; }
                }
            if (optional && best >= (dists.Length > 4 ? 330 : 200)) return false;
            d.Text(bestC, txt, h, 0, true, layer);
            var b1 = bestC - new P2(tl / 2, 0); var b2 = bestC + new P2(tl / 2, 0);
            AddBox(bestC, hx, tl + 1.4, h * 1.1);
            if (!leader && optional && (bestC - anchor).Length > 11) leader = true;
            if (leader)
            {
                var end = new P2(Math.Max(b1.X, Math.Min(b2.X, anchor.X)), bestC.Y + (anchor.Y > bestC.Y ? h * 0.7 : -h * 0.7));
                d.Line(anchor, end, layer);
                occ.Add((anchor, end));
                DrawLeaderArrow(anchor, end, layer);
            }
            return true;
        }

        /// درج دو خطی برای سرِ خط لوله‌کشی: خط اول مختصات، خط دوم دقیقاً زیر آن FROM / TO NOZZLE
        void PlaceTwoLineEndLabel(P2 anchor, string line1Coords, string line2Nozzle, double h, P2 pref, string layer, double[] dists)
        {
            if (string.IsNullOrWhiteSpace(line2Nozzle))
            {
                PlaceLabel(anchor, line1Coords, h, pref, layer, true, dists, false);
                return;
            }
            double len1 = 0.56 * h * line1Coords.Length;
            double len2 = 0.56 * h * line2Nozzle.Length;
            double tl = Math.Max(len1, len2);
            double totalH = h * 2.4;
            pref = pref.Unit();
            var dl = new List<double>(dists);
            double lastD = dists[dists.Length - 1];
            dl.Add(lastD + 6); dl.Add(lastD + 12); dl.Add(lastD + 18); dl.Add(lastD + 26); dl.Add(lastD + 36);
            double best = double.MaxValue; P2 bestC = anchor + pref * dists[0];
            var hx = new P2(1, 0);
            for (int k = 0; k < 36; k++)
                foreach (double dist in dl)
                {
                    double ang = k * Math.PI / 18;
                    var dv = new P2(Math.Cos(ang), Math.Sin(ang));
                    var c = anchor + dv * dist + new P2(dv.X * tl / 2, 0);
                    double cost = dist * 0.45 + (1 - (dv.X * pref.X + dv.Y * pref.Y)) * 3.5;
                    cost += BoxCost(c, hx, tl + 4.5, totalH + 3.0) + 130 * HitCount(anchor, c) + 60 * SegNear(anchor, c, 1.8) + 90 * SegNear(c - hx * (tl / 2), c + hx * (tl / 2), totalH * 0.8);
                    if (cost < best) { best = cost; bestC = c; }
                }
            P2 pos1 = bestC + new P2(0, h * 0.65);
            P2 pos2 = bestC - new P2(0, h * 0.75);
            d.Text(pos1, line1Coords, h, 0, true, layer);
            d.Text(pos2, line2Nozzle, h, 0, true, layer);
            AddBox(bestC, hx, tl + 1.6, totalH);
            var b1 = bestC - new P2(tl / 2, 0); var b2 = bestC + new P2(tl / 2, 0);
            var end = new P2(Math.Max(b1.X, Math.Min(b2.X, anchor.X)), bestC.Y + (anchor.Y > bestC.Y ? totalH * 0.55 : -totalH * 0.55));
            d.Line(anchor, end, layer);
            occ.Add((anchor, end));
            DrawLeaderArrow(anchor, end, layer);
        }

        bool PlaceAlong(P2 a, P2 z, string txt, double h)
        {
            double tl = 0.56 * h * txt.Length, len = (z - a).Length;
            if (len < tl + 10) return false;
            var dir = (z - a).Unit(); var nrm = SideNormal(dir);
            double best = double.MaxValue; P2 bestC = default;
            foreach (double t in new[] { 0.5, 0.35, 0.65, 0.25, 0.75 })
                foreach (double sg in new[] { 1.0, -1.0 })
                {
                    if (len * t < tl / 2 + 2 || len * (1 - t) < tl / 2 + 2) continue;
                    var c = a + dir * (len * t) + nrm * (sg * h * 1.65);
                    var s1 = c - dir * (tl / 2); var s2 = c + dir * (tl / 2);
                    double cost = BoxCost(c, dir, tl + 1.2, h) + 35 * SegNear(s1, s2, h * 0.75 + 0.5) + Math.Abs(t - 0.5) * 10 + (sg < 0 ? 2 : 0);
                    if (cost >= 130) continue;
                    if (cost < best) { best = cost; bestC = c; }
                }
            if (best == double.MaxValue) return false;
            double angd = Math.Atan2(dir.Y, dir.X) * 180 / Math.PI;
            if (angd > 90) angd -= 180; else if (angd <= -90) angd += 180;
            d.Text(bestC, txt, h, angd, true, "ISO-TEXT");
            AddBox(bestC, dir, tl + 1.2, h);
            return true;
        }

        void DrawSymbol(string name, P2 centre, Vec3 u, bool flip, double sx, Vec3? customUp = null)
        {
            if (flip) u = u * -1;
            foreach (var (p1, p2) in SymbolSegments(db, name, centre, u, rot, o.SymbolScale, sx, customUp)) Seg(p1, p2, "ISO-SYMBOL");
        }

        // محاسبه بردار عمود یکنواخت بر جهت دو بعدی خط لوله برای خطوط سوکت، رزوه، تبدیل و فلنج
        P2 IsoPerp(P2 dir2D)
        {
            P2 u = dir2D.Unit();
            if (u.Length < 1e-4) u = new P2(0.866, 0.5);
            return SideNormal(u);
        }

        // تشخیص دقیق بردار جهت ۲بعدی لوله/تبدیل متصل به یک گره برای تراز صددرصدی علامت رزوه (SC) و سوکت (SW)
        P2 PortDir2D(Vec3 pt3, Vec3 fallbackOther3)
        {
            var conn = items.FirstOrDefault(x => x.Type is CompType.Pipe or CompType.Reducer or CompType.Valve or CompType.Flange
                && (Near(x.End1, pt3, 3.0) || Near(x.End2, pt3, 3.0)));
            if (conn != null)
            {
                P2 d2 = (Pp(conn.End2) - Pp(conn.End1)).Unit();
                if (d2.Length > 1e-4) return d2;
            }
            P2 fb = (Pp(pt3) - Pp(fallbackOther3)).Unit();
            return fb.Length > 1e-4 ? fb : new P2(0.866, 0.5);
        }

        // ترسیم مهندسی و عمود بر خط لوله برای اتصال سوکت‌ولد (SW) و رزوه‌ای (SC)
        var endMarkPts = new List<P2>();
        void DrawEndConnectionMark2D(P2 pt, P2 dir2D, string endType, bool offsetOutward = false)
        {
            if (string.IsNullOrEmpty(endType)) return;
            if (endMarkPts.Any(q => (q - pt).Length < 1.6)) return;   // یک نشانه برای هر اتصال
            endMarkPts.Add(pt);
            P2 u = dir2D.Unit();
            if (u.Length < 1e-4) u = new P2(0.866, 0.5);
            P2 n = IsoPerp(u);
            double s = o.SymbolScale;
            if (endType == "SC")
            {
                // نماد مهندسی رزوه (Threaded / Screwed - SC): سه خط موازی ظریف عمود بر محور واقعی لوله و چسبیده به لبه المان
                double h = 1.50 * s;
                double[] offsets = offsetOutward
                    ? new[] { 0.18 * s, 0.52 * s, 0.86 * s }
                    : new[] { -0.34 * s, 0.0, 0.34 * s };
                foreach (double off in offsets)
                {
                    P2 tc = pt + u * off;
                    d.Line(tc - n * h, tc + n * h, "ISO-WELD");
                }
            }
            else if (endType == "SW")
            {
                // کادر متعامد هم‌راستا با لوله برای Socket Weld چسبیده به لبه المان
                double hw = 0.55 * s, hh = 1.35 * s;
                P2 centerPt = offsetOutward ? pt + u * (0.60 * s) : pt;
                P2 c1 = centerPt - u * hw - n * hh;
                P2 c2 = centerPt + u * hw - n * hh;
                P2 c3 = centerPt + u * hw + n * hh;
                P2 c4 = centerPt - u * hw + n * hh;
                d.Line(c1, c2, "ISO-WELD"); d.Line(c2, c3, "ISO-WELD");
                d.Line(c3, c4, "ISO-WELD"); d.Line(c4, c1, "ISO-WELD");
            }
        }

        static string DetectCompEndType(Component c)
        {
            if (c == null) return "BW";
            string sk = (c.Skey ?? "").ToUpperInvariant();
            if (c.Type == CompType.Valve)
            {   // شیر رزوه‌ای: توصیف قطعه "Threaded/Screwed" باشد حتی اگر SKEY/نوع سر BW ثبت شده، علامت رزوه دو سر شیر رسم می‌شود
                string vd = (c.Description ?? "").ToLowerInvariant();
                if ((vd.Contains("threaded") || vd.Contains("screwed")) && !vd.Contains("flanged") && !vd.Contains("butt weld")) return "SC";
            }
            if (sk.Length >= 4)
            {
                string suf = sk.Substring(sk.Length - 2);
                if (suf == "BW" || suf == "SW" || suf == "SC" || suf == "FL" || suf == "CP" || suf == "PL")
                    return suf;
            }
            if (!string.IsNullOrEmpty(c.EndType1) && c.EndType1 != "BW") return c.EndType1;
            string desc = (c.Description ?? "").ToLowerInvariant();
            if (!desc.Contains("butt weld") && (desc.Contains("threaded") || desc.Contains("screwed") || desc.Contains("npt"))) return "SC";
            if (!desc.Contains("butt weld") && desc.Contains("socket")) return "SW";
            return "BW";
        }

        void DrawCap2D(P2 jt, P2 axis)
        {
            P2 perp = IsoPerp(axis);
            double h = 2.0 * o.SymbolScale, bulge = 2.3 * o.SymbolScale;
            P2 prev = jt + perp * h;
            for (int i = 1; i <= 10; i++)
            {
                double ang = Math.PI * i / 10.0;
                P2 q = jt + perp * (h * Math.Cos(ang)) + axis * (bulge * Math.Sin(ang));
                Seg(prev, q, "ISO-SYMBOL"); prev = q;
            }
            Seg(jt - perp * h, jt + perp * h, "ISO-SYMBOL");
        }

        void DrawSingleFlange2D(P2 facePt, P2 weldPt, P2 axis2D, bool isSlipOn)
        {
            P2 dirToPipe = (weldPt - facePt).Unit();
            if (dirToPipe.Length < 1e-4) dirToPipe = axis2D;
            P2 perp = IsoPerp(dirToPipe);
            double plateH = 2.35 * o.SymbolScale;
            Seg(facePt, weldPt, "ISO-PIPE");
            Seg(facePt - perp * plateH, facePt + perp * plateH, "ISO-SYMBOL");

            if (isSlipOn)
            {
                P2 backPlate = facePt + dirToPipe * (0.9 * o.SymbolScale);
                Seg(backPlate - perp * (plateH * 0.85), backPlate + perp * (plateH * 0.85), "ISO-SYMBOL");
            }
            else
            {
                double len = 2.2 * o.SymbolScale;
                P2 wEnd = facePt + dirToPipe * len;
                double neckBaseH = 1.40 * o.SymbolScale;
                Seg(facePt - perp * neckBaseH, wEnd, "ISO-SYMBOL");
                Seg(facePt + perp * neckBaseH, wEnd, "ISO-SYMBOL");
            }
        }

        (P2 vFaceL, P2 vFaceR, P2 wLeft, P2 wRight, double clipHalf) DrawValveAndFlangesUnified(P2 centre, P2 axis2D, Component vComp, double valveHalfLen, bool hasFlanges, bool isSlipOn)
        {
            string sk = (vComp.Skey ?? "").ToUpperInvariant();
            string descLower = (vComp.Description ?? "").ToLowerInvariant();
            bool isStrainer = sk.StartsWith("ST") || sk.StartsWith("FT") || descLower.Contains("strainer") || descLower.Contains("filter");
            bool isButterfly = sk.StartsWith("VF") || descLower.Contains("butterfly");
            bool isCheck = sk.StartsWith("VC") || descLower.Contains("check");
            bool isBall = sk.StartsWith("VB") || descLower.Contains("ball");
            bool isGlobe = sk.StartsWith("VG") || descLower.Contains("globe");

            string dirStr = string.IsNullOrWhiteSpace(vComp.SpindleDirection) ? "EAST" : vComp.SpindleDirection.ToUpperInvariant();
            Vec3 sVec = SpindleDirVec(dirStr);
            Vec3 pipeAxis = (vComp.End2 - vComp.End1).Unit();
            if (Math.Abs(sVec.Dot(pipeAxis)) > 0.9) sVec = UpFor(pipeAxis, rot);
            P2 sp2D = Sd(sVec);
            if (Math.Abs(sp2D.X * axis2D.X + sp2D.Y * axis2D.Y) > 0.88)
                sp2D = SideNormal(axis2D);

            P2 perp = IsoPerp(axis2D);
            double w = 2.15 * o.SymbolScale;

            if (isStrainer)
            {
                // نماد تک‌خطی و استاندارد Y-Strainer (بدون خطوط موازی اضافی)
                P2 sStart = centre - axis2D * valveHalfLen;
                P2 sEnd = centre + axis2D * valveHalfLen;
                double endCapH = 1.85 * o.SymbolScale;
                Seg(sStart, sEnd, "ISO-SYMBOL");
                Seg(sStart - perp * endCapH, sStart + perp * endCapH, "ISO-SYMBOL");
                Seg(sEnd - perp * endCapH, sEnd + perp * endCapH, "ISO-SYMBOL");

                P2 branchSide = (sp2D.Length > 0.1 ? sp2D : perp).Unit();
                P2 legDir = (axis2D * 0.55 + branchSide * 0.84).Unit();
                P2 legRoot = centre - axis2D * (valveHalfLen * 0.20);
                P2 legTip = legRoot + legDir * (4.4 * o.SymbolScale);
                P2 legCap = legDir.Perp() * (1.60 * o.SymbolScale);
                Seg(legRoot, legTip, "ISO-SYMBOL");
                Seg(legTip - legCap, legTip + legCap, "ISO-SYMBOL");
            }
            else if (isButterfly)
            {
                valveHalfLen = Math.Max(1.85 * o.SymbolScale, valveHalfLen);
                P2 bL1 = centre - axis2D * valveHalfLen + perp * w;
                P2 bL2 = centre - axis2D * valveHalfLen - perp * w;
                P2 bR1 = centre + axis2D * valveHalfLen + perp * w;
                P2 bR2 = centre + axis2D * valveHalfLen - perp * w;
                Seg(bL1, bL2, "ISO-SYMBOL");
                Seg(bR1, bR2, "ISO-SYMBOL");
                Seg(bL2 + perp * (w * 0.25), bR1 - perp * (w * 0.25), "ISO-SYMBOL");
                d.Circle(centre, 0.75 * o.SymbolScale, "ISO-SYMBOL", true);

                double stemLen = 4.5 * o.SymbolScale;
                double wheelHalf = 1.8 * o.SymbolScale;
                P2 tip = centre + sp2D * stemLen;
                P2 wPerp = sp2D.Perp();
                Seg(centre, tip, "ISO-SYMBOL");
                Seg(tip - wPerp * wheelHalf, tip + wPerp * wheelHalf, "ISO-SYMBOL");
                PlaceLabel(tip, $"OPERATOR {dirStr}", 1.60, sp2D, "ISO-TEXT", false, new[] { 3.8, 6.0, 8.5 });
            }
            else if (isCheck)
            {
                // نماد استاندارد Check Valve (NRV) با فلش جهت جریان کوچک روی بدنه
                P2 L1 = centre - axis2D * valveHalfLen + perp * w;
                P2 L2 = centre - axis2D * valveHalfLen - perp * w;
                P2 R1 = centre + axis2D * valveHalfLen + perp * w;
                P2 R2 = centre + axis2D * valveHalfLen - perp * w;
                Seg(L1, L2, "ISO-SYMBOL");
                Seg(L1, centre + axis2D * valveHalfLen, "ISO-SYMBOL");
                Seg(L2, centre + axis2D * valveHalfLen, "ISO-SYMBOL");
                Seg(R1, R2, "ISO-SYMBOL");
                d.Circle(centre + axis2D * valveHalfLen, 0.65 * o.SymbolScale, "ISO-SYMBOL", true);

                // فلش کوچک جهت جریان داخل چک‌والو
                P2 fStart = centre - axis2D * 1.5;
                P2 fTip = centre + axis2D * 1.5;
                P2 fNrm = axis2D.Perp();
                Seg(fStart, fTip, "ISO-SYMBOL");
                Seg(fTip, fTip - axis2D * 1.2 + fNrm * 0.7, "ISO-SYMBOL");
                Seg(fTip, fTip - axis2D * 1.2 - fNrm * 0.7, "ISO-SYMBOL");
            }
            else
            {
                P2 L1 = centre - axis2D * valveHalfLen + perp * w;
                P2 L2 = centre - axis2D * valveHalfLen - perp * w;
                P2 R1 = centre + axis2D * valveHalfLen + perp * w;
                P2 R2 = centre + axis2D * valveHalfLen - perp * w;

                Seg(L1, L2, "ISO-SYMBOL");
                Seg(L1, R2, "ISO-SYMBOL");
                Seg(L2, R1, "ISO-SYMBOL");
                Seg(R1, R2, "ISO-SYMBOL");

                if (isGlobe)
                    d.Circle(centre, 0.95 * o.SymbolScale, "ISO-SYMBOL", true);
                else if (isBall)
                    d.Circle(centre, 1.15 * o.SymbolScale, "ISO-SYMBOL", false);
                else
                    Seg(centre - perp * (w * 0.65), centre + perp * (w * 0.65), "ISO-SYMBOL");

                double stemLen = 4.6 * o.SymbolScale;
                double wheelHalf = 1.9 * o.SymbolScale;
                P2 tip = centre + sp2D * stemLen;
                P2 wPerp = sp2D.Perp();
                Seg(centre, tip, "ISO-SYMBOL");
                Seg(tip - wPerp * wheelHalf, tip + wPerp * wheelHalf, "ISO-SYMBOL");
                PlaceLabel(tip, $"OPERATOR {dirStr}", 1.60, sp2D, "ISO-TEXT", false, new[] { 3.8, 6.0, 8.5 });
            }

            if (!hasFlanges)
            {
                P2 vFaceL = centre - axis2D * valveHalfLen;
                P2 vFaceR = centre + axis2D * valveHalfLen;
                placedCircles.Add((centre, valveHalfLen + 2.2));
                return (vFaceL, vFaceR, vFaceL, vFaceR, valveHalfLen);
            }

            double gap = 0.65 * o.SymbolScale;
            double plateH = 2.35 * o.SymbolScale;
            double flgLen = isSlipOn ? 0.95 * o.SymbolScale : 2.15 * o.SymbolScale;
            double neckH = 1.35 * o.SymbolScale;

            foreach (double sgn in new[] { -1.0, 1.0 })
            {
                P2 dirOut = axis2D * sgn;
                P2 flgFace = centre + dirOut * (valveHalfLen + gap);
                P2 weldTip = flgFace + dirOut * flgLen;

                Seg(flgFace - perp * plateH, flgFace + perp * plateH, "ISO-SYMBOL");
                if (isSlipOn)
                {
                    Seg(weldTip - perp * (plateH * 0.85), weldTip + perp * (plateH * 0.85), "ISO-SYMBOL");
                }
                else
                {
                    Seg(flgFace - perp * neckH, weldTip, "ISO-SYMBOL");
                    Seg(flgFace + perp * neckH, weldTip, "ISO-SYMBOL");
                }
            }

            double totalHalf = valveHalfLen + gap + flgLen;
            placedCircles.Add((centre, totalHalf + 1.8));
            P2 vL = centre - axis2D * valveHalfLen;
            P2 vR = centre + axis2D * valveHalfLen;
            P2 wL = centre - axis2D * totalHalf;
            P2 wR = centre + axis2D * totalHalf;
            return (vL, vR, wL, wR, totalHalf);
        }

        void DrawFlangePair2D(P2 joint2D, P2 w1, P2 w2, bool isSo1, bool isSo2)
        {
            P2 axis2D = (w2 - w1).Unit();
            if (axis2D.Length < 1e-4) axis2D = new P2(0.866, 0.5);
            P2 perp = IsoPerp(axis2D);
            double scale = o.SymbolScale;
            double plateH = 2.35 * scale;
            double gap = 0.35 * scale;

            P2 face1 = joint2D - axis2D * gap;
            P2 face2 = joint2D + axis2D * gap;

            Seg(w1, face1, "ISO-PIPE");
            Seg(w2, face2, "ISO-PIPE");

            Seg(face1 - perp * plateH, face1 + perp * plateH, "ISO-SYMBOL");
            Seg(face2 - perp * plateH, face2 + perp * plateH, "ISO-SYMBOL");

            d.Circle(joint2D, 0.55 * scale, "ISO-SYMBOL", true);

            if (isSo1)
            {
                P2 back1 = face1 - axis2D * (0.9 * scale);
                Seg(back1 - perp * (plateH * 0.85), back1 + perp * (plateH * 0.85), "ISO-SYMBOL");
            }
            else
            {
                double neckH = 1.35 * scale;
                Seg(face1 - perp * neckH, w1, "ISO-SYMBOL");
                Seg(face1 + perp * neckH, w1, "ISO-SYMBOL");
            }

            if (isSo2)
            {
                P2 back2 = face2 + axis2D * (0.9 * scale);
                Seg(back2 - perp * (plateH * 0.85), back2 + perp * (plateH * 0.85), "ISO-SYMBOL");
            }
            else
            {
                double neckH = 1.35 * scale;
                Seg(face2 - perp * neckH, w2, "ISO-SYMBOL");
                Seg(face2 + perp * neckH, w2, "ISO-SYMBOL");
            }
        }

        var anchors = new List<(P2 anchor, P2 pref, Bom row, bool isPipe, Component comp)>();
        var pipes = new List<(Component c, P2 a, P2 z)>();
        var clips = new List<(P2 c, P2 u, double h)>();
        var supports = new List<(P2 at, Component c, Bom row)>();
        var taggedValveFlanges = new HashSet<Component>();
        var handledFlangePairs = new HashSet<Component>();
        var capWeldPts = new List<P2>();
        var valveWeldPoints2D = new List<(P2 c, double r, P2 vFaceL, P2 vFaceR, P2 wL, P2 wR, bool hasFlanges, Component comp, Component flgL, Component flgR)>();
        var reducerWeldPoints2D = new List<(P2 c, double r, P2 r1, P2 r2, Component comp)>();

        P2 PpSnap(Vec3 v)
        {
            foreach (var vw in valveWeldPoints2D)
            {
                if (vw.hasFlanges)
                {
                    if (Near(v, vw.comp.End1, 3.5)) return vw.vFaceL;
                    if (Near(v, vw.comp.End2, 3.5)) return vw.vFaceR;
                    if (vw.flgL != null && (Near(v, vw.flgL.End1, 3.5) || Near(v, vw.flgL.End2, 3.5))) return vw.wL;
                    if (vw.flgR != null && (Near(v, vw.flgR.End1, 3.5) || Near(v, vw.flgR.End2, 3.5))) return vw.wR;
                }
                else
                {
                    if (Near(v, vw.comp.End1, 3.5)) return vw.wL;
                    if (Near(v, vw.comp.End2, 3.5)) return vw.wR;
                }
            }
            foreach (var rw in reducerWeldPoints2D)
            {
                if (Near(v, rw.comp.End1, 3.5)) return rw.r1;
                if (Near(v, rw.comp.End2, 3.5)) return rw.r2;
            }
            foreach (var cwp in capWeldPts)
            {
                P2 c2 = Pp(v);
                if ((c2 - cwp).Length < 3.0) return cwp;
            }
            return Pp(v);
        }

        foreach (var c in seq)
        {
            if (c.Type == CompType.Support)
            {
                var hostPipe = items.FirstOrDefault(x => x.Type == CompType.Pipe && Geometry.DistToSeg(c.End1, x.End1, x.End2) < 5.0);
                P2 sat = Pp(c.End1);
                P2 pDir2D = hostPipe != null ? (Pp(hostPipe.End2) - Pp(hostPipe.End1)).Unit() : new P2(0.866, 0.5);
                if (pDir2D.Length < 1e-4) pDir2D = new P2(0.866, 0.5);
                DrawSupportAligned2D(d, sat, pDir2D, c, db, o.SymbolScale, occ);
                supports.Add((sat, c, TagSupport(c)));
                continue;
            }
            var row = Tag(c);
            P2 a = Pp(c.End1), z = Pp(c.End2);
            P2 anchor = (a + z) * 0.5, pref = new P2(0, 1);
            Vec3 u3 = (c.End2 - c.End1).Unit();

            switch (c.Type)
            {
                case CompType.Pipe:
                    Seg(a, z, "ISO-PIPE");
                    pipes.Add((c, a, z));
                    if ((z - a).Length > 1e-6) pref = SideNormal((z - a).Unit()) * -1;
                    break;

                case CompType.Elbow:
                    if (c.Centre is Vec3 ec)
                    {
                        var pc = Pp(ec); anchor = pc;
                        var ua = (a - pc).Unit(); var uz = (z - pc).Unit();
                        double lenA = (a - pc).Length, lenZ = (z - pc).Length;
                        if (false && db.Elbow.Style == "arc" && Math.Min(lenA, lenZ) > 2.6) // زانویی همیشه گوشه‌تیز (مثل Plant 3D)
                        {
                            double r = Math.Min(db.Elbow.Radius, Math.Min(lenA, lenZ) * 0.45);
                            P2 p0 = pc + ua * r, p1 = pc + uz * r;
                            Seg(a, p0, "ISO-PIPE");
                            P2 qMid = p0 * 0.25 + pc * 0.5 + p1 * 0.25;
                            Seg(p0, qMid, "ISO-PIPE");
                            Seg(qMid, p1, "ISO-PIPE");
                            Seg(p1, z, "ISO-PIPE");
                        }
                        else { Seg(a, pc, "ISO-PIPE"); Seg(pc, z, "ISO-PIPE"); }
                        var sum = ua + uz;
                        pref = sum.Length < 1e-6 ? SideNormal(ua) : sum.Unit() * -1;
                    }
                    else Seg(a, z, "ISO-PIPE");
                    break;

                case CompType.Tee:
                    Seg(a, z, "ISO-PIPE");
                    if (c.Centre is Vec3 tc)
                    {
                        var pc = Pp(tc); anchor = pc;
                        if (c.Branch1 is Vec3 tb)
                        {
                            var pb = Pp(tb); Seg(pc, pb, "ISO-PIPE");
                            var nrm = (z - a).Unit().Perp(); var bd = (pb - pc).Unit();
                            pref = (nrm.X * bd.X + nrm.Y * bd.Y) > 0 ? nrm * -1 : nrm;
                        }
                    }
                    break;

                case CompType.Olet:
                {
                    var osym = db.Resolve(c);
                    double olen = (z - a).Length;
                    anchor = (a + z) * 0.5;
                    if (osym == null || olen < 1e-6) { Seg(a, z, "ISO-PIPE"); break; }
                    double ohalf = (db.Symbols.TryGetValue(osym, out var osd) ? osd.Length : 5) * o.SymbolScale / 2;
                    var oaxis = (z - a).Unit();
                    DrawSymbol(osym, anchor, (c.End2 - c.End1).Unit(), false, 1);
                    if (olen > 2 * ohalf) { Seg(a, anchor - oaxis * ohalf, "ISO-PIPE"); Seg(anchor + oaxis * ohalf, z, "ISO-PIPE"); }
                    clips.Add((anchor, oaxis, ohalf));
                    break;
                }

                case CompType.Reducer:
                case CompType.Valve:
                case CompType.Flange:
                {
                    var sym = db.Resolve(c);
                    double plen = (z - a).Length;
                    bool flangedValve = FlangeTool.IsFlangedValve(c);
                    var adjValve = c.Type == CompType.Flange
                        ? items.FirstOrDefault(v2 => v2.Type == CompType.Valve && (Near(v2.End1, c.End1, 5.0) || Near(v2.End1, c.End2, 5.0) || Near(v2.End2, c.End1, 5.0) || Near(v2.End2, c.End2, 5.0)))
                        : null;

                    if (c.Type == CompType.Flange)
                    {
                        if (handledFlangePairs.Contains(c)) break;
                        if (adjValve != null)
                        {
                            Seg(a, z, "ISO-PIPE");
                            if (!taggedValveFlanges.Add(adjValve)) break;
                            anchor = Pp((adjValve.End1 + adjValve.End2) * 0.5);
                            if ((z - a).Length > 1e-6) pref = SideNormal((z - a).Unit());
                            break;
                        }
                        var adjFlange = items.FirstOrDefault(f2 => !ReferenceEquals(f2, c) && f2.Type == CompType.Flange && (Near(f2.End1, c.End1, 5.0) || Near(f2.End1, c.End2, 5.0) || Near(f2.End2, c.End1, 5.0) || Near(f2.End2, c.End2, 5.0)));
                        if (adjFlange != null)
                        {
                            Vec3 joint3D = Near(c.End1, adjFlange.End1, 5.0) || Near(c.End1, adjFlange.End2, 5.0) ? c.End1 : c.End2;
                            P2 joint2D = Pp(joint3D);
                            Vec3 outer3D_c = Near(c.End1, joint3D, 1.0) ? c.End2 : c.End1;
                            Vec3 outer3D_f2 = Near(adjFlange.End1, joint3D, 1.0) ? adjFlange.End2 : adjFlange.End1;
                            P2 w1 = Pp(outer3D_c);
                            P2 w2 = Pp(outer3D_f2);
                            bool isSo1 = (c.Skey ?? "").Equals("FLSO", StringComparison.OrdinalIgnoreCase) || (c.Description ?? "").IndexOf("SLIP", StringComparison.OrdinalIgnoreCase) >= 0 || (c.Description ?? "").Contains("FLANGE, SO");
                            bool isSo2 = (adjFlange.Skey ?? "").Equals("FLSO", StringComparison.OrdinalIgnoreCase) || (adjFlange.Description ?? "").IndexOf("SLIP", StringComparison.OrdinalIgnoreCase) >= 0 || (adjFlange.Description ?? "").Contains("FLANGE, SO");
                            DrawFlangePair2D(joint2D, w1, w2, isSo1, isSo2);
                            handledFlangePairs.Add(c);
                            handledFlangePairs.Add(adjFlange);
                            anchor = joint2D;
                            if ((w2 - w1).Length > 1e-6) pref = SideNormal((w2 - w1).Unit());
                            break;
                        }
                    }
                    if (IsCap(c))
                    {   // CAP: انتهای لوله با علامت «D» (نیم‌بیضی) مثل Plant 3D؛ جوش در محل اتصال
                        bool endAtA = items.Any(q => !ReferenceEquals(q, c) && (Near(q.End1, c.End1, 5.0) || Near(q.End2, c.End1, 5.0)));
                        P2 jt = endAtA ? a : z, tipPt = endAtA ? z : a;
                        var cdir = (tipPt - jt);
                        if (cdir.Length < 1e-6)
                        {
                            var nb = items.FirstOrDefault(q => !ReferenceEquals(q, c) && q.Type == CompType.Pipe && (Near(q.End1, endAtA ? c.End1 : c.End2, 5.0) || Near(q.End2, endAtA ? c.End1 : c.End2, 5.0)));
                            cdir = nb != null ? (Near(nb.End1, endAtA ? c.End1 : c.End2, 5.0) ? Pp(nb.End1) - Pp(nb.End2) : Pp(nb.End2) - Pp(nb.End1)) : new P2(1, 0);
                        }
                        cdir = cdir.Unit();
                        DrawCap2D(tipPt, cdir);
                        if (cdir.Length > 0) Seg(jt, tipPt, "ISO-PIPE");
                        capWeldPts.Add(jt);
                        anchor = jt; pref = SideNormal(cdir);
                        break;
                    }
                    if (sym == null) { Seg(a, z, "ISO-PIPE"); break; }
                    double symLen = (db.Symbols.TryGetValue(sym, out var sd) ? sd.Length : 10) * o.SymbolScale;
                    if (c.Type == CompType.Flange)
                    {
                        Seg(a, z, "ISO-PIPE");
                        bool isSo = (c.Skey ?? "").Equals("FLSO", StringComparison.OrdinalIgnoreCase) || (c.Description ?? "").IndexOf("SLIP", StringComparison.OrdinalIgnoreCase) >= 0 || (c.Description ?? "").Contains("FLANGE, SO");
                        DrawSingleFlange2D(a, z, (z - a).Unit(), isSo);
                    }
                    else if (c.Type == CompType.Valve)
                    {
                        Seg(a, z, "ISO-PIPE");
                        var axis = plen > 1e-6 ? (z - a).Unit() : Sd(u3);
                        pref = SideNormal(axis) * -1;
                        var connFlanges = items.Where(f2 => f2.Type == CompType.Flange && (Near(f2.End1, c.End1, 5.0) || Near(f2.End2, c.End1, 5.0) || Near(f2.End1, c.End2, 5.0) || Near(f2.End2, c.End2, 5.0))).ToList();
                        bool hasFlanges = flangedValve || connFlanges.Count > 0;
                        bool isSlipOn = connFlanges.Any(f2 => (f2.Skey ?? "").Equals("FLSO", StringComparison.OrdinalIgnoreCase) || (f2.Description ?? "").IndexOf("SLIP", StringComparison.OrdinalIgnoreCase) >= 0 || (f2.Description ?? "").Contains("FLANGE, SO"));
                        // تناسب استاندارد نماد شیر (جلوگیری از کشیدگی بیش از حد شیرهای بلند و حفظ تطابق دقیق با خطوط شاهد دایمنشن)
                        bool bfly = (c.Skey ?? "").ToUpperInvariant().StartsWith("VF") || (c.Description ?? "").ToLowerInvariant().Contains("butterfly");
                        double vMin = (bfly ? 1.95 : 2.85) * o.SymbolScale;
                        double vMax = (bfly ? 2.45 : 3.55) * o.SymbolScale;
                        double vHalf = Math.Max(vMin, Math.Min(plen / 2 - (hasFlanges ? 0.65 * o.SymbolScale : 0), vMax));
                        var (vFaceL, vFaceR, wL, wR, totalClipHalf) = DrawValveAndFlangesUnified(anchor, axis, c, vHalf, hasFlanges, isSlipOn);
                        var flgL = connFlanges.FirstOrDefault(f => Near(f.End1, c.End1, 5.0) || Near(f.End2, c.End1, 5.0));
                        var flgR = connFlanges.FirstOrDefault(f => Near(f.End1, c.End2, 5.0) || Near(f.End2, c.End2, 5.0));
                        valveWeldPoints2D.Add((anchor, totalClipHalf + 1.4, vFaceL, vFaceR, wL, wR, hasFlanges, c, flgL, flgR));
                        clips.Add((anchor, axis, totalClipHalf));
                    }
                    else
                    {
                        Seg(a, z, "ISO-PIPE");
                        var axis = plen > 1e-6 ? (z - a).Unit() : Sd(u3);
                        P2 ra = a, rz = z;
                        double redHalf = symLen / 2;
                        if (c.Type == CompType.Reducer && plen > 1.5)
                        {   // ذوزنقه‌ی ردیوسر دقیقاً بین دو سر المان؛ سرجوش‌ها و علامت‌های رزوه بیرون از لبه‌های ذوزنقه روی لوله می‌نشینند
                            double hBig = 2.1 * o.SymbolScale, hSmall = hBig * Math.Max(0.35, Math.Min(0.8, Math.Min(c.Bore1, c.Bore2) / Math.Max(1.0, Math.Max(c.Bore1, c.Bore2))));
                            P2 nn = IsoPerp(axis);
                            double h1 = c.Bore1 >= c.Bore2 ? hBig : hSmall, h2 = c.Bore1 >= c.Bore2 ? hSmall : hBig;
                            double maxRl = 7.5 * o.SymbolScale;
                            if (plen > maxRl) { P2 rm = (a + z) * 0.5; ra = rm - axis * (maxRl / 2); rz = rm + axis * (maxRl / 2); }
                            Seg(ra + nn * h1, rz + nn * h2, "ISO-SYMBOL"); Seg(ra - nn * h1, rz - nn * h2, "ISO-SYMBOL");
                            Seg(ra + nn * h1, ra - nn * h1, "ISO-SYMBOL"); Seg(rz + nn * h2, rz - nn * h2, "ISO-SYMBOL");
                            redHalf = Math.Min(plen, maxRl) / 2;
                        }
                        else
                        {
                            DrawSymbol(sym, anchor, u3, c.Type == CompType.Reducer && c.Bore1 < c.Bore2, 1);
                            ra = anchor - axis * redHalf;
                            rz = anchor + axis * redHalf;
                        }
                        if (c.Type == CompType.Reducer)
                            reducerWeldPoints2D.Add((anchor, redHalf + 1.4, ra, rz, c));
                        pref = SideNormal(axis) * -1;
                        clips.Add((anchor, axis, redHalf));
                    }
                    break;
                }
            }
            if (c.Type == CompType.Pipe && (z - a).Length < 16.0) continue;
            anchors.Add((anchor, pref, row, c.Type == CompType.Pipe, c));
        }

        {
            int cnt = items.Count;
            var par = Enumerable.Range(0, cnt).ToArray();
            int Find(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
            bool Inl(Component c) => c.Type is CompType.Pipe or CompType.Valve or CompType.Flange or CompType.Reducer;
            Vec3 U(Component c) => (c.End2 - c.End1).Unit();
            for (int i = 0; i < cnt; i++)
            {
                if (!Inl(items[i])) continue;
                for (int j = i + 1; j < cnt; j++)
                {
                    if (!Inl(items[j])) continue;
                    var ci = items[i]; var cj = items[j];
                    bool touch = Near(ci.End1, cj.End1, 5.0) || Near(ci.End1, cj.End2, 5.0) || Near(ci.End2, cj.End1, 5.0) || Near(ci.End2, cj.End2, 5.0);
                    if (touch && Math.Abs(U(ci).Dot(U(cj))) > 0.99) par[Find(i)] = Find(j);
                }
            }

            foreach (var g in Enumerable.Range(0, cnt).Where(i => Inl(items[i])).GroupBy(Find))
            {
                var members = g.ToList();
                int pi = members.FindIndex(i => items[i].Type == CompType.Pipe);
                if (pi < 0) continue;
                var p0 = items[members[pi]];
                var axis = U(p0); var org = p0.End1;
                Vec3 pmin = org, pmax = org; double tmin = 0, tmax = 0;
                foreach (int i in members)
                    foreach (var e in new[] { items[i].End1, items[i].End2 })
                    {
                        double t = (e - org).Dot(axis);
                        if (t < tmin) { tmin = t; pmin = e; }
                        if (t > tmax) { tmax = t; pmax = e; }
                    }

                foreach (var el in items.Where(x => x.Type == CompType.Elbow && x.Centre != null))
                {
                    if (Near(el.End1, pmin, 5.0) || Near(el.End2, pmin, 5.0)) pmin = el.Centre.Value;
                    if (Near(el.End1, pmax, 5.0) || Near(el.End2, pmax, 5.0)) pmax = el.Centre.Value;
                }

                Vec3 dv = pmax - pmin;
                double dx = Math.Abs(dv.X), dy = Math.Abs(dv.Y), dz = Math.Abs(dv.Z);
                int nonZero = (dx > 8.0 ? 1 : 0) + (dy > 8.0 ? 1 : 0) + (dz > 8.0 ? 1 : 0);
                if (nonZero < 2) continue;

                P2 pa = Pp(pmin), pz = Pp(pmax);
                if ((pz - pa).Length < 11.0) continue;

                bool isVertSkew = dz > 8.0;
                Vec3 cOption1 = isVertSkew ? new Vec3(pmax.X, pmax.Y, pmin.Z) : new Vec3(pmin.X, pmax.Y, pmin.Z);
                Vec3 cOption2 = isVertSkew ? new Vec3(pmin.X, pmin.Y, pmax.Z) : new Vec3(pmax.X, pmin.Y, pmin.Z);
                P2 pc1 = Pp(cOption1), pc2 = Pp(cOption2);
                int hits1 = HitCount(pa, pc1) + HitCount(pc1, pz);
                int hits2 = HitCount(pa, pc2) + HitCount(pc2, pz);
                P2 pc = hits2 < hits1 ? pc2 : pc1;
                // مثلث آفست مثل Plant 3D کوچک و کنار ابتدای لوله رسم می‌شود (نه به اندازه‌ی کل لوله) تا مقیاس شیت را خراب نکند
                double legMax = Math.Max((pa - pc).Length, (pz - pc).Length);
                if (legMax > 26.0) { double kk = 26.0 / legMax; pc = pa + (pc - pa) * kk; pz = pa + (pz - pa) * kk; }

                Seg(pa, pc, "ISO-FRAME");
                Seg(pc, pz, "ISO-FRAME");

                P2 uCA = (pa - pc).Unit() * 2.2;
                P2 uCZ = (pz - pc).Unit() * 2.2;
                d.Line(pc + uCA, pc + uCA * 0.5 + uCZ * 0.5, "ISO-DIM");
                d.Line(pc + uCZ, pc + uCA * 0.5 + uCZ * 0.5, "ISO-DIM");

                double horiz = Math.Sqrt(dx * dx + dy * dy);
                double angDeg = isVertSkew
                    ? Math.Atan2(dz, horiz) * 180.0 / Math.PI
                    : Math.Atan2(Math.Min(dx, dy), Math.Max(dx, dy)) * 180.0 / Math.PI;
                string planeChar = isVertSkew ? "V" : "H";
                string angLabel = $"{Math.Round(angDeg):0} DEG {planeChar}";

                P2 uPipe = (pz - pa).Unit();
                P2 uRef = (pc - pa).Unit();
                for (int hi = 1; hi <= 4; hi++)
                {
                    double hd = 3.0 + hi * 1.9;
                    d.Line(pa + uPipe * hd, pa + uRef * hd, "ISO-FRAME");
                }

                double arcR = 9.0;
                P2 arcP1 = pa + uPipe * arcR;
                P2 arcP2 = pa + uRef * arcR;
                P2 arcMid = pa + (uPipe + uRef).Unit() * (arcR * 1.05);
                d.Line(arcP1, arcMid, "ISO-DIM");
                d.Line(arcMid, arcP2, "ISO-DIM");
                P2 angTxtPos = pa + (uPipe + uRef).Unit() * (arcR + 3.4);
                d.Text(angTxtPos, angLabel, 1.65, 0, true, "ISO-TEXT");
                AddBox(angTxtPos, new P2(1, 0), 0.56 * 1.65 * angLabel.Length + 2.0, 2.5);
            }
        }

        int freeEndIndex = 0;
        int fromNozIdx = 0;
        int toNozIdx = 0;
        var fromNozzles = (line.Info?.FromNozzle ?? "")
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();
        var toNozzles = (line.Info?.ToNozzle ?? "")
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();

        foreach (var (pc, pa, pz) in pipes)
        {
            foreach (var (end3, end2, other2) in new[] { (pc.End1, pa, pz), (pc.End2, pz, pa) })
            {
                bool isFree = !items.Any(x => !ReferenceEquals(x, pc) && x.Type != CompType.Support && EndsOf(x).Any(e => Near(e.p, end3, 3.0)))
                           && !ctx.Conts.Any(ct => Near(ct.pt, end3, 3.0));
                if (isFree)
                {
                    freeEndIndex++;
                    P2 outDir = (end2 - other2).Unit();
                    if (outDir.Length < 1e-4) outDir = new P2(1, -0.5).Unit();
                    bool isFromEnd = ctx.FromPt is Vec3 fpt && Near(fpt, end3, 3.0);
                    bool isToEnd = ctx.ToPt is Vec3 tpt && Near(tpt, end3, 3.0);

                    string nozName = null;
                    bool isFromType = false;
                    if (isFromEnd)
                    {
                        isFromType = true;
                        if (fromNozzles.Count > 0)
                            nozName = fromNozzles[Math.Min(fromNozIdx++, fromNozzles.Count - 1)];
                    }
                    else if (isToEnd || toNozzles.Count > 0)
                    {
                        isFromType = false;
                        if (toNozzles.Count > 0)
                        {
                            if (toNozIdx < toNozzles.Count)
                                nozName = toNozzles[toNozIdx++];
                            else if (isToEnd)
                                nozName = toNozzles[toNozzles.Count - 1];
                        }
                    }

                    P2 labelAnchor = end2;
                    string coordOnly = Crd(end3);
                    if (!string.IsNullOrWhiteSpace(nozName))
                    {
                        labelAnchor = DrawPlant3DContinuation(d, end2, outDir, occ);
                        string line2Nozzle = (isFromType ? "FROM NOZZLE: " : "TO NOZZLE: ") + nozName.Trim();
                        PlaceTwoLineEndLabel(labelAnchor, coordOnly, line2Nozzle, 1.85, outDir, "ISO-TEXT", new[] { 7.5, 11.5, 16.0 });
                    }
                    else
                    {
                        PlaceTwoLineEndLabel(labelAnchor, "OPEN END  " + coordOnly, null, 1.85, outDir, "ISO-TEXT", new[] { 7.5, 11.5, 16.0 });
                    }
                }
            }
        }

        foreach (var fg in items.Where(c => c.Type == CompType.Flange && c.Skey != null && c.Skey.StartsWith("FL", StringComparison.OrdinalIgnoreCase))
                                .GroupBy(c => Nd(c.Bore1)))
        {
            int joints = FlangeJoints.Joints(items, fg); string ndt = fg.Key;
            bom.Add(new Bom { Id = bom.Count + 1, Cat = "GASKETS", Code = "GASK-" + ndt, Nd = ndt, Qty = joints,
                              Desc = (o.GasketDescription ?? "GASKET {ND} NB").Replace("{ND}", ndt) });
            string boltDesc = (o.BoltDescription ?? "BOLT SET {ND} NB").Replace("{ND}", ndt);
            // ست‌های پیچ خوانده‌شده از PCF که روی سطح فلنج‌های همین گروه‌اند → ردیف جدا برای هر قطر×طول (مثل Plant 3D: 3/4"x165 و 3/4"x240)
            var pcfSets = (line.PcfBolts ?? new List<BoltInfo>())
                .Where(bt => fg.Any(f => Near(f.End1, bt.Pos, 3.0) || Near(f.End2, bt.Pos, 3.0))).ToList();
            if (pcfSets.Count > 0)
            {
                foreach (var bg in pcfSets.GroupBy(bt => (bt.Dia, len: Math.Round(bt.Length))).OrderBy(g => g.Key.len))
                    bom.Add(new Bom { Id = bom.Count + 1, Cat = "BOLTS", Code = "BOLT-" + ndt, Nd = (bg.Key.Dia + "\"x" + bg.Key.len.ToString("0", Inv)), Qty = bg.Sum(bt => bt.Qty),
                                      Desc = boltDesc });
            }
            else
                bom.Add(new Bom { Id = bom.Count + 1, Cat = "BOLTS", Code = "BOLT-" + ndt, Nd = ndt, Qty = FlangeJoints.BoltSets(items, fg) * FlangeTool.Bolts(fg.First().Bore1, o.FlangeRating),
                                  Desc = boltDesc });
        }
        if (o.BomStyle != "spec") bom.RemoveAll(b => b.Cat == "SUPPORTS");
        {
            string[] catOrder = { "PIPE", "FITTINGS", "BOLTS", "SUPPORTS", "FLANGES", "GASKETS", "VALVES / IN-LINE ITEMS" };
            var ordered = bom.OrderBy(b => Array.IndexOf(catOrder, b.Cat)).ThenBy(b => b.Id).ToList();
            for (int bi = 0; bi < ordered.Count; bi++) ordered[bi].Id = bi + 1;
            bom = ordered;
        }

        if (clips.Count > 0)
        {
            var keep = new List<DrawLine>();
            foreach (var l in d.Lines)
            {
                if (l.Layer != "ISO-PIPE") { keep.Add(l); continue; }
                var pieces = new List<(P2 a, P2 b)> { (l.A, l.B) };
                foreach (var cl in clips) pieces = pieces.SelectMany(pc => CutSeg(pc.a, pc.b, cl.c, cl.u, cl.h)).ToList();
                foreach (var pc in pieces) keep.Add(new DrawLine(pc.a, pc.b, "ISO-PIPE"));
            }
            d.Lines.Clear(); d.Lines.AddRange(keep);
            occ.Clear(); foreach (var l in d.Lines) occ.Add((l.A, l.B));
        }

        var welds = new List<(P2 pos, bool field)>();
        if (o.WeldDots)
        {
            string lineWeldMode = (line.Info?.WeldType ?? "Shop").Trim().ToUpperInvariant();
            bool forceAllField = lineWeldMode.StartsWith("FIELD") || lineWeldMode == "FW";
            bool autoFieldAtFlange = o.FieldWeldsAtValves || lineWeldMode.StartsWith("AUTO");

            void DrawWeldMark(P2 wp, bool isField)
            {
                d.Circle(wp, 0.72, "ISO-WELD", true);
                if (isField)
                {
                    d.Line(wp - new P2(1.45, 1.45), wp + new P2(1.45, 1.45), "ISO-WELD");
                    d.Line(wp - new P2(1.45, -1.45), wp + new P2(1.45, -1.45), "ISO-WELD");
                }
                welds.Add((wp, isField));
            }

            string JointEndTypeAt(Component comp, Vec3 endPt3)
            {
                string et = DetectCompEndType(comp);
                if (et == "SC" || et == "SW") return et;
                foreach (var other in items)
                {
                    if (ReferenceEquals(other, comp) || other.Type == CompType.Support) continue;
                    if (Near(other.End1, endPt3, 3.0) || Near(other.End2, endPt3, 3.0) || (other.Branch1 is Vec3 ob && Near(ob, endPt3, 3.0)))
                    {
                        string oet = DetectCompEndType(other);
                        if (oet == "SC" || oet == "SW") return oet;
                    }
                }
                return et;
            }

            foreach (var cwp in capWeldPts) DrawWeldMark(cwp, forceAllField);
            foreach (var vw in valveWeldPoints2D)
            {
                if (!vw.hasFlanges)
                {   // شیر بدون فلنج: علامت رزوه/سوکت بیرون از بدنه شیر (روی لوله متصل) قرار می‌گیرد تا روی مثلث‌های شیر نیفتد
                    var vax = (vw.wR - vw.wL).Unit();
                    string et1 = JointEndTypeAt(vw.comp, vw.comp.End1);
                    string et2 = JointEndTypeAt(vw.comp, vw.comp.End2);
                    if (et1 == "SC" || et1 == "SW") DrawEndConnectionMark2D(vw.wL, vax * -1, et1, true);
                    else DrawWeldMark(vw.wL, forceAllField);

                    if (et2 == "SC" || et2 == "SW") DrawEndConnectionMark2D(vw.wR, vax, et2, true);
                    else DrawWeldMark(vw.wR, forceAllField);
                    continue;
                }
                bool isFw = forceAllField || autoFieldAtFlange;
                DrawWeldMark(vw.wL, isFw);
                DrawWeldMark(vw.wR, isFw);
            }

            foreach (var rw in reducerWeldPoints2D)
            {   // تبدیل (Reducer): علامت رزوه/سوکت بیرون از دو قاعده ذوزنقه (روی لوله‌های طرفین) قرار می‌گیرد
                var rax = (rw.r2 - rw.r1).Unit();
                string et1 = JointEndTypeAt(rw.comp, rw.comp.End1);
                string et2 = JointEndTypeAt(rw.comp, rw.comp.End2);
                if (et1 == "SC" || et1 == "SW") DrawEndConnectionMark2D(rw.r1, rax * -1, et1, true);
                else DrawWeldMark(rw.r1, forceAllField);

                if (et2 == "SC" || et2 == "SW") DrawEndConnectionMark2D(rw.r2, rax, et2, true);
                else DrawWeldMark(rw.r2, forceAllField);
            }

            var ends = new List<(Vec3 p, int i)>();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Type is CompType.Support or CompType.Valve or CompType.Flange or CompType.Reducer) continue;
                ends.Add((items[i].End1, i)); ends.Add((items[i].End2, i));
                if (items[i].Branch1 is Vec3 br) ends.Add((br, i));
            }
            for (int x = 0; x < ends.Count; x++)
                for (int w2 = x + 1; w2 < ends.Count; w2++)
                {
                    if (ends[x].i == ends[w2].i || !Near(ends[x].p, ends[w2].p, 2.5)) continue;
                    var cx = items[ends[x].i]; var cy = items[ends[w2].i];
                    var jpos = Pp(ends[x].p);
                    if (valveWeldPoints2D.Any(vw => (jpos - vw.c).Length < vw.r)) continue;
                    if (reducerWeldPoints2D.Any(rw => (jpos - rw.c).Length < rw.r)) continue;

                    string ex = DetectCompEndType(cx), ey = DetectCompEndType(cy);
                    string jt = ex == "SC" || ey == "SC" ? "SC" : ex == "SW" || ey == "SW" ? "SW" : "BW";
                    Vec3 fbOther = Near(cx.End1, ends[x].p, 3.0) ? (cx.Centre ?? cx.End2) : (cx.Centre ?? cx.End1);
                    P2 jdir2D = PortDir2D(ends[x].p, fbOther);
                    if (jt == "SC" || jt == "SW")
                    {
                        var fitComp = (cx.Type is CompType.Elbow or CompType.Tee) ? cx
                                    : ((cy.Type is CompType.Elbow or CompType.Tee) ? cy : null);
                        if (fitComp?.Centre is Vec3 fc)
                        {
                            P2 pc = Pp(fc);
                            P2 legVec = jpos - pc;
                            double legDist = legVec.Length;
                            double targetDist = 2.4 * o.SymbolScale;
                            if (legDist > targetDist && legDist > 1e-4)
                                jpos = pc + legVec.Unit() * targetDist;
                        }
                        DrawEndConnectionMark2D(jpos, jdir2D, jt, false);
                    }
                    else
                    {
                        DrawWeldMark(jpos, forceAllField);
                    }
                }
            welds = welds.OrderBy(w => w.pos.X).ThenBy(w => w.pos.Y).ToList();
        }

        Vec3 ExtendToCenterOrWeld(Vec3 pipeEnd, Vec3 pipeOther)
        {
            var axis = (pipeEnd - pipeOther).Unit();
            foreach (var c in items)
            {
                if ((c.Type == CompType.Elbow || c.Type == CompType.Tee) && c.Centre != null)
                {
                    if (Near(c.End1, pipeEnd, 2.5) || Near(c.End2, pipeEnd, 2.5) || (c.Branch1 is Vec3 b && Near(b, pipeEnd, 2.5)))
                    {
                        var v = c.Centre.Value - pipeEnd;
                        if ((v - axis * v.Dot(axis)).Length < 2.5) return c.Centre.Value;
                    }
                }
            }
            return pipeEnd;
        }

        // =========================================================================
        //  سیستم دایمنشن‌گذاری استاندارد Plant 3D (دو ردیفه هم‌سمت: Tier 1 = اجزا ، Tier 2 = کل شاخه)
        // =========================================================================
        var segRuns = new List<(Vec3 a, Vec3 b, double len, int tier)>();
        string dimMode = (o.DimMode ?? "both").ToLowerInvariant();

        // گروه‌بندی قطعات هم‌راستا در هر شاخه (Pipe + Flange + Valve + Reducer)
        int cntAll = items.Count;
        var parRun = Enumerable.Range(0, cntAll).ToArray();
        int FindRun(int x) { while (parRun[x] != x) { parRun[x] = parRun[parRun[x]]; x = parRun[x]; } return x; }
        bool IsInlineComp(Component c) => c.Type is CompType.Pipe or CompType.Valve or CompType.Flange or CompType.Reducer;
        Vec3 UnitDir(Component c) => (c.End2 - c.End1).Unit();
        for (int i = 0; i < cntAll; i++)
        {
            if (!IsInlineComp(items[i])) continue;
            for (int j = i + 1; j < cntAll; j++)
            {
                if (!IsInlineComp(items[j])) continue;
                var ci = items[i]; var cj = items[j];
                bool touch = Near(ci.End1, cj.End1, 3.5) || Near(ci.End1, cj.End2, 3.5) || Near(ci.End2, cj.End1, 3.5) || Near(ci.End2, cj.End2, 3.5);
                if (touch && Math.Abs(UnitDir(ci).Dot(UnitDir(cj))) > 0.992) parRun[FindRun(i)] = FindRun(j);
            }
        }

        foreach (var g in Enumerable.Range(0, cntAll).Where(i => IsInlineComp(items[i])).GroupBy(FindRun))
        {
            var members = g.ToList();
            int pi = members.FindIndex(i => items[i].Type == CompType.Pipe);
            if (pi < 0) continue;
            var p0 = items[members[pi]];
            var axis = UnitDir(p0); var org = p0.End1;
            Vec3 pmin = org, pmax = org; double tmin = double.MaxValue, tmax = double.MinValue;
            foreach (int i in members)
                foreach (var e in new[] { items[i].End1, items[i].End2 })
                {
                    double t = (e - org).Dot(axis);
                    if (t < tmin) { tmin = t; pmin = e; }
                    if (t > tmax) { tmax = t; pmax = e; }
                }
            var branchStart = ExtendToCenterOrWeld(pmin, pmax);
            var branchEnd = ExtendToCenterOrWeld(pmax, pmin);

            // جمع‌آوری نقاط شکست روی شاخه (مرکز سه‌راهی/زانو، ابتدا و انتهای تبدیل، شیر+فلنج، ساپورت و اولت)
            var breakPts = new List<Vec3> { branchStart, branchEnd };
            foreach (int i in members)
            {
                var mc = items[i];
                if (mc.Type == CompType.Reducer || mc.Type == CompType.Valve)
                {
                    breakPts.Add(mc.End1);
                    breakPts.Add(mc.End2);
                }
            }
            // اگر سه‌راهی در وسط این شاخه است، مرکز سه‌راهی را هم به عنوان نقطه دایمنشن اضافه کن (مشابه Plant 3D)
            foreach (var tee in items.Where(x => x.Type == CompType.Tee && x.Centre != null))
            {
                if (Geometry.DistToSeg(tee.Centre.Value, branchStart, branchEnd) < 3.0)
                    breakPts.Add(tee.Centre.Value);
            }
            foreach (var sup in items.Where(x => (x.Type == CompType.Olet && x.Centre != null) || (o.DimSupports && x.Type == CompType.Support)))
            {
                Vec3 spt = sup.Type == CompType.Olet ? sup.Centre.Value : sup.End1;
                double supTol = sup.Type == CompType.Support ? 8.0 : 3.0;
                if (Geometry.DistToSeg(spt, branchStart, branchEnd) < supTol)
                    breakPts.Add(sup.Type == CompType.Support ? branchStart + axis * (spt - branchStart).Dot(axis) : spt);   // ساپورت روی محور لوله تصویر می‌شود
            }

            // مرتب‌سازی نقاط در امتداد محور شاخه و حذف نقاط تکراری
            var sortedPts = breakPts
                .OrderBy(pt => (pt - branchStart).Dot(axis))
                .Aggregate(new List<Vec3>(), (lst, pt) =>
                {
                    if (lst.Count == 0 || (lst[lst.Count - 1] - pt).Length > 3.0) lst.Add(pt);
                    return lst;
                });

            if (dimMode != "run")
            {
                for (int k = 0; k + 1 < sortedPts.Count; k++)
                {
                    double segL = (sortedPts[k + 1] - sortedPts[k]).Length;
                    if (segL >= 5.0)
                        segRuns.Add((sortedPts[k], sortedPts[k + 1], segL, 1));
                }
            }

            // اگر شاخه بیش از ۱ قطعه دارد (مثلاً لوله + تبدیل یا لوله + شیر)، دایمنشن کلی (Overall Tier 2) را هم دقیقاً مثل Plant 3D اضافه کن
            double totalBranchLen = (branchEnd - branchStart).Length;
            if (dimMode == "run" || (dimMode == "both" && sortedPts.Count > 2 && totalBranchLen > 150.0))
            {
                segRuns.Add((branchStart, branchEnd, totalBranchLen, sortedPts.Count > 2 ? 2 : 1));
            }
        }

        double th = o.TextH;
        // ذخیره جهت انتخاب‌شده برای هر شاخه تا دایمنشن‌های Tier 1 و Tier 2 دقیقاً در یک طرف لوله بیفتند (مشابه Plant 3D)
        var branchSideMemory = new List<(P2 dir, P2 mid, P2 chosenE)>();

        // ---- دایمنشن‌ها: گروه‌بندی بر اساس امتداد؛ هر گروه (قطعات هم‌خط + دایمنشن کلی) همه در یک طرف و روی ردیف‌های هم‌تراز ----
        var dimGroups = new List<(Vec3 a, Vec3 dir3, List<(Vec3 a, Vec3 b, double len)> segs, (Vec3 a, Vec3 b, double len)? overall)>();
        foreach (var r in segRuns.Where(r => r.tier == 1 && (r.b - r.a).Length > 1e-6))
        {
            var d3 = (r.b - r.a).Unit(); int gi = -1;
            for (int k = 0; k < dimGroups.Count; k++)
            {
                var g = dimGroups[k];
                if (g.overall != null) continue;
                var v = r.a - g.a;
                if (Math.Abs(g.dir3.Dot(d3)) > 0.992 && (v - g.dir3 * v.Dot(g.dir3)).Length < 3.0) { gi = k; break; }
            }
            if (gi < 0) dimGroups.Add((r.a, d3, new List<(Vec3, Vec3, double)> { (r.a, r.b, r.len) }, null));
            else dimGroups[gi].segs.Add((r.a, r.b, r.len));
        }
        foreach (var r in segRuns.Where(r => r.tier == 2))
        {
            int gi = dimGroups.FindIndex(g => g.overall == null && g.segs.Count > 0 && Geometry.DistToSeg(g.segs[0].a, r.a, r.b) < 3.0 && Geometry.DistToSeg(g.segs[0].b, r.a, r.b) < 3.0);
            if (gi >= 0) dimGroups[gi] = (dimGroups[gi].a, dimGroups[gi].dir3, dimGroups[gi].segs, (r.a, r.b, r.len));
            else dimGroups.Add((r.a, (r.b - r.a).Unit(), new List<(Vec3, Vec3, double)>(), (r.a, r.b, r.len)));
        }
        var familySide = new Dictionary<int, P2>();   // هر خانواده‌ی جهت → یک طرف ثابت
        // مرکز نقشه: دایمنشن‌ها ترجیحاً به سمت بیرونِ نقشه می‌روند تا همه‌ی دایمنشن‌ها یک طرفه و دور از خود لوله‌کشی باشند
        P2 dimCen = default; { int cn = 0; foreach (var pp0 in pipes) { dimCen = dimCen + (pp0.a + pp0.z) * 0.5; cn++; } if (cn > 0) dimCen = dimCen * (1.0 / cn); }
        double AngOf(P2 dv) { double an = Math.Atan2(dv.Y, dv.X) * 180 / Math.PI; if (an > 90) an -= 180; else if (an <= -90) an += 180; return an; }

        foreach (var grp in dimGroups.OrderByDescending(g => g.overall?.len ?? g.segs.Sum(x => x.len)))
        {
            var allRuns = new List<(Vec3 a, Vec3 b, double len, int tier)>();
            foreach (var sg in grp.segs) allRuns.Add((sg.a, sg.b, sg.len, 1));
            if (grp.overall is var ov && ov != null) allRuns.Add((ov.Value.a, ov.Value.b, ov.Value.len, 2));
            allRuns = allRuns.Where(r => { double pl = (PpSnap(r.b) - PpSnap(r.a)).Length; return (pl >= 3.8 && r.len >= 5.0) || (pl >= 1.0 && r.len >= 40.0); }).ToList();   // طول کوتاه شیر هم دایمنشن می‌گیرد
            if (allRuns.Count == 0) continue;
            var ref2 = (PpSnap(grp.overall?.b ?? grp.segs.Last().b) - PpSnap(grp.overall?.a ?? grp.segs[0].a));
            if (ref2.Length < 1e-6) continue;
            var gdir = ref2.Unit();
            int fam = (int)Math.Round(((Math.Atan2(gdir.Y, gdir.X) * 180 / Math.PI + 180) % 180) / 15.0) % 12;
            bool hasOverall = allRuns.Any(r => r.tier == 2);
            double outerGap = 8.0;
            double bestCost = double.MaxValue; P2 bestE = IsoPerp(gdir); double bestOff = 9.0;
            foreach (var axv in new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1) })
                foreach (double sg in new[] { 1.0, -1.0 })
                {
                    var e = Sd(axv * sg);
                    if (Math.Abs(e.X * gdir.Y - e.Y * gdir.X) < 0.32) continue;
                    foreach (double off in new[] { 8.0, 11.0, 14.5, 18.5, 23.0, 28.0 })
                    {
                        double cost = off * 0.8 + (e.Y < 0 ? 2.5 : 0);
                        if (familySide.TryGetValue(fam, out var fe)) { if ((fe.X * e.X + fe.Y * e.Y) > 0.9) cost -= 90; else cost += 60; }   // هم‌خانواده = دقیقاً همان طرف
                        else if (familySide.Values.Any(fv => (fv.X * e.X + fv.Y * e.Y) > 0.9)) cost -= 25;               // هم‌طرف با سایر دایمنشن‌ها
                        { var gm = (PpSnap(allRuns[0].a) + PpSnap(allRuns[0].b)) * 0.5 - dimCen; if (gm.X * e.X + gm.Y * e.Y > 0) cost -= 12; }  // سمت بیرونی نقشه
                        foreach (var run in allRuns)
                        {
                            double o2 = run.tier == 2 ? off + outerGap : off;
                            P2 p = PpSnap(run.a), q = PpSnap(run.b);
                            var dd = (q - p).Unit();
                            if (Math.Abs(e.X * dd.Y - e.Y * dd.X) < 0.2) { cost += 400; continue; }
                            P2 p2 = p + e * o2, q2 = q + e * o2;
                            cost += 140 * HitCount(p + e * 1.2, p2) + 140 * HitCount(q + e * 1.2, q2) + 140 * HitCount(p2, q2);
                            double tl0 = 0.56 * th * Nd(run.len).Length;
                            var tc = (p2 + q2) * 0.5 + e * (th * 0.75);
                            var tdv = new P2(Math.Cos(AngOf(dd) * Math.PI / 180), Math.Sin(AngOf(dd) * Math.PI / 180));
                            cost += 0.6 * BoxCost(tc, tdv, tl0 + 1.4, th);
                            cost += OutPen(p2) + OutPen(q2);
                        }
                        if (cost < bestCost) { bestCost = cost; bestE = e; bestOff = off; }
                    }
                }
            familySide[fam] = bestE;

            P2 pMinBaseline = PpSnap(grp.overall?.a ?? grp.segs[0].a);
            P2 qMaxBaseline = PpSnap(grp.overall?.b ?? grp.segs.Last().b);
            P2 runBaselineDir = (qMaxBaseline - pMinBaseline).Unit();
            if (runBaselineDir.Length < 1e-4) runBaselineDir = gdir;

            foreach (var run in allRuns.OrderBy(r => r.tier))
            {
                P2 pRaw = PpSnap(run.a), qRaw = PpSnap(run.b);
                P2 p = pMinBaseline + runBaselineDir * ((pRaw - pMinBaseline).Dot(runBaselineDir));
                P2 q = pMinBaseline + runBaselineDir * ((qRaw - pMinBaseline).Dot(runBaselineDir));
                var dir = runBaselineDir;
                string txt = Nd(run.len);
                double tl = 0.56 * th * txt.Length;
                double off = run.tier == 2 ? bestOff + outerGap : bestOff;
                P2 P2_ = p + bestE * off, Q2_ = q + bestE * off;
                d.Line(p + bestE * 0.7, P2_ + bestE * 1.3, "ISO-DIM");
                d.Line(q + bestE * 0.7, Q2_ + bestE * 1.3, "ISO-DIM");
                double dlen = (Q2_ - P2_).Length;
                double ang = AngOf(dir);
                var td = new P2(Math.Cos(ang * Math.PI / 180), Math.Sin(ang * Math.PI / 180));
                d.Line(P2_, Q2_, "ISO-DIM");
                occ.Add((P2_, Q2_));
                occ.Add((p + bestE * 0.7, P2_ + bestE * 1.3));
                occ.Add((q + bestE * 0.7, Q2_ + bestE * 1.3));
                var tk = (dir + bestE).Unit() * 1.5;      // علامت مایل انتهای دایمنشن مثل Plant 3D
                d.Line(P2_ - tk, P2_ + tk, "ISO-DIM"); d.Line(Q2_ - tk, Q2_ + tk, "ISO-DIM");
                // متن موازی خط دایمنشن؛ برای دایمنشن‌های کوتاه مثل شیر پروانه‌ای، تا جای ممکن وسط دو خط شاهد و در صورت کمبود جا با خط رابط بالای مرکز قرار می‌گیرد
                var cands = new List<P2> { (P2_ + Q2_) * 0.5 + bestE * (th * 0.75) };
                if (dlen < tl + 1.2)
                {
                    cands.Clear();
                    cands.Add(Q2_ + dir * (tl / 2 + 1.8) + bestE * (th * 0.75));
                    cands.Add(P2_ - dir * (tl / 2 + 1.8) + bestE * (th * 0.75));
                    cands.Add((P2_ + Q2_) * 0.5 + bestE * (th * 1.85));
                }
                P2 tpos = cands[0]; double tbest = double.MaxValue;
                for (int ci = 0; ci < cands.Count; ci++)
                {
                    double cc = BoxCost(cands[ci], td, tl + 1.2, th) + ci * 3;
                    if (cc < tbest) { tbest = cc; tpos = cands[ci]; }
                }
                d.Text(tpos, txt, th * 0.94, ang, true, "ISO-TEXT");
                AddBox(tpos, td, tl + 1.2, th);
            }
        }
        foreach (var act in deferredLabels) act();
        deferredLabels.Clear();
        // رسم فلش جهت جریان (Flow Direction Arrow) روی بلندترین لوله‌ها
        if (pipes.Count > 0)
        {
            foreach (var fp in pipes.OrderByDescending(x => (x.z - x.a).Length).Take(2))
            {
                double flen = (fp.z - fp.a).Length;
                if (flen < 32.0) continue;
                P2 fdir = (fp.z - fp.a).Unit();
                P2 fnrm = fdir.Perp();
                P2 fmid = fp.a + fdir * (flen * 0.22);
                P2 tip = fmid + fdir * 2.2;
                P2 tail = fmid - fdir * 1.6;
                d.FillPoly(new[] { tip, tail + fnrm * 1.05, tail - fnrm * 1.05 }, "ISO-PIPE");
            }
        }

        foreach (var ct in ctx.Conts)
        {
            var an = Pp(ct.pt);
            var outward = (Pp(ct.other) - an).Unit() * -1;
            P2 waveEnd = DrawPlant3DContinuation(d, an, outward, occ);
            string coordOnly = Crd(ct.pt);
            PlaceTwoLineEndLabel(waveEnd, coordOnly, ct.text, 1.85, outward, "ISO-TEXT", new[] { 7.5, 11.5, 16.0 });
        }

        if (o.ElevationLabels && pipes.Count > 0)
        {
            string EL(double z) => ElTxt(z);
            var horiz = pipes.Where(p => Math.Abs(p.c.End2.Z - p.c.End1.Z) < 1.0 && (p.c.End2 - p.c.End1).Length > 1)
                             .GroupBy(p => Math.Round(p.c.End1.Z)).ToList();
            if (horiz.Count > 0)
                foreach (var g in horiz)
                {
                    var best = g.OrderByDescending(p => (p.z - p.a).Length).First();
                    if ((best.z - best.a).Length < 14) continue;
                    var an = best.a + (best.z - best.a) * 0.45;
                    PlaceLabel(an, EL(best.c.End1.Z), 2.0, SideNormal((best.z - best.a).Unit()), "ISO-TEXT", true, new[] { 7.5, 11.5, 15.5 });
                }
            else
            {
                var best = pipes.OrderByDescending(p => (p.z - p.a).Length).First();
                bool aTop = best.c.End1.Z > best.c.End2.Z;
                PlaceLabel(aTop ? best.a : best.z, EL(Math.Max(best.c.End1.Z, best.c.End2.Z)), 2.0, new P2(1, 0), "ISO-TEXT", true, new[] { 7.5, 11.5, 15.5 });
            }
        }

        if (o.LineLabel && pipes.Count > 0)
        {
            string rawRef = (line.Reference ?? "").Trim();
            while (rawRef.EndsWith("-")) rawRef = rawRef.Substring(0, rawRef.Length - 1).Trim();
            if (string.IsNullOrEmpty(rawRef)) rawRef = "LINE";

            var ordered = pipes.OrderByDescending(p => (p.z - p.a).Length).ToList();
            bool placed = false;
            foreach (var p in ordered.Take(3))
            {
                string labelText = $"{rawRef}-{Nd(p.c.Bore1)}";
                if (PlaceAlong(p.a, p.z, labelText, 1.70))
                {
                    placed = true;
                    break;
                }
            }
            if (!placed && ordered.Count > 0)
            {
                var f0 = ordered[0];
                P2 midPt = (f0.a + f0.z) * 0.5;
                P2 prefDir = SideNormal((f0.z - f0.a).Unit());
                PlaceLabel(midPt, $"{rawRef}-{Nd(f0.c.Bore1)}", 1.70, prefDir, "ISO-TEXT", true, new[] { 6.0, 9.5, 14.0 });
            }
            var f1 = ordered[0];
            if ((f1.z - f1.a).Length > 1e-6)
                PlaceLabel(f1.a + (f1.z - f1.a) * 0.16, $"{Nd(f1.c.Bore1)} NS", 1.70, SideNormal((f1.z - f1.a).Unit()) * -1, "ISO-TEXT", false, new[] { 4.5, 6.5, 9.0 }, true);
        }

        var placedTags = new List<(P2 pt, int id, bool isPipe)>();
        foreach (var an in anchors)
        {
            double minDist = an.isPipe ? 28.0 : 12.0;
            if (placedTags.Any(pt => pt.id == an.row.Id && (pt.pt - an.anchor).Length < minDist))
                continue;
            placedTags.Add((an.anchor, an.row.Id, an.isPipe));

            string tagText = an.row.Id.ToString(Inv);
            if (an.comp.Type == CompType.Flange)
            {
                var bRow = bom.FirstOrDefault(x => x.Cat == "BOLTS" && x.Nd == an.row.Nd);
                var gRow = bom.FirstOrDefault(x => x.Cat == "GASKETS" && x.Nd == an.row.Nd);
                if (bRow != null && gRow != null)
                    tagText = $"F{an.row.Id} B{bRow.Id} G{gRow.Id}";
            }

            if (an.isPipe) PlaceTag(an.anchor, tagText, 1.95, 1.80, an.pref, "ISO-TEXT", new[] { 4.0, 6.0, 8.5 }, true, false);
            else
            {
                PlaceTag(an.anchor, tagText, 1.95, 1.80, an.pref, "ISO-TEXT", new[] { 6.5, 9.5, 13.5 }, true, true);
                if (an.comp.Type == CompType.Reducer && !string.IsNullOrEmpty(an.row.Nd))
                {
                    PlaceLabel(an.anchor, an.row.Nd.ToUpperInvariant() + " NS", 1.65, an.pref * -1, "ISO-TEXT", false, new[] { 4.5, 7.0, 9.5 }, true);
                }
            }
        }

        for (int si = 0; si < supports.Count; si++)
        {
            string sBadge = o.BomStyle == "spec" ? $"S{supports[si].row.Id}" : $"S{si + 1}";
            PlaceTag(supports[si].at, sBadge, 2.8, 1.9, new P2(0.6, -0.8), "ISO-TEXT", new[] { 8.0, 12.0, 16.0 });
            if (!string.IsNullOrWhiteSpace(supports[si].c.SupportTag))
            {
                PlaceLabel(supports[si].at, supports[si].c.SupportTag.Trim(), 1.65, new P2(0.8, -0.6), "ISO-TEXT", true, new[] { 9.5, 13.5, 17.5 });
            }
        }

        if (o.WeldNumbers)
            for (int k = 0; k < welds.Count; k++)
                PlaceTag(welds[k].pos, (k + 1).ToString(Inv), 1.9, 1.5, new P2(0.7, -0.7), "ISO-WELD", new[] { 5.0, 8.0, 11.0 });

        var cut = new List<(int no, string nd, double len, bool e1, bool e2)>();
        for (int i = 0; i < pipes.Count; i++)
        {
            var pp = pipes[i];
            bool Conn(Vec3 pt) => items.Any(x => !ReferenceEquals(x, pp.c) && !Flanged(x) && EndsOf(x).Any(e => Near(e.p, pt)));
            cut.Add((i + 1, Nd(pp.c.Bore1), (pp.c.End2 - pp.c.End1).Length, Conn(pp.c.End1), Conn(pp.c.End2)));
            if (o.CutList && (pp.z - pp.a).Length > 9)
                PlaceLabel((pp.a + pp.z) * 0.5, $"<{i + 1}>", 1.85, SideNormal((pp.z - pp.a).Unit()) * -1, "ISO-SPOOL", false, new[] { 4.2, 6.8, 9.5 }, true);
        }

        int spoolCount = CountSpools(items);

        DrawIndustrialFooter(d, o, line, bom, welds, supports.Select(s => s.c).ToList());
        double titleH = TitleHeight(o, line, ctx);
        double lim = o.Margin + titleH + 4;
        double tx = o.SheetW - o.Margin - o.RightStrip + 2.5;
        if (o.BomStyle == "spec")
        {
            double ys = DrawBomSpec(d, o, bom, titleH, spoolCount) - 3;
            if (o.CutList && cut.Count > 0 && ys > lim + 14) DrawCutSpec(d, o, cut, ys + 1, lim);
            return d;
        }
        double bottom = DrawBom(d, o, bom, titleH);
        double y = bottom - 6;
        if (o.WeldNumbers && welds.Count > 0 && y > lim)
        {
            int field = welds.Count(w => w.field);
            d.Text(new P2(tx, y), $"WELDS   SHOP: {welds.Count - field}   FIELD: {field}", 2.2, 0, false, "ISO-BOM");
            y -= 8;
        }
        if (o.CutList && cut.Count > 0 && y > lim + 16) y = DrawCutList(d, o, cut, y + 2, lim) - 6;
        if (supports.Count > 0 && y > lim + 16)
        {
            var srows = supports.Select((s2, i) => new[]
            {
                $"S{i + 1}",
                ResolveSupportKind(s2.c, db),
                !string.IsNullOrWhiteSpace(s2.c.SupportTag)
                    ? $"{s2.c.SupportTag} — {s2.c.Description}"
                    : (string.IsNullOrEmpty(s2.c.Description) ? (s2.c.Skey ?? "") : s2.c.Description)
            }).ToList();
            DrawSupportList(d, o, srows, y + 2, lim);
        }
        return d;
    }

    static int CountSpools(List<Component> items)
    {
        var idx = Enumerable.Range(0, items.Count)
            .Where(i => items[i].Type != CompType.Flange && items[i].Type != CompType.Valve && items[i].Type != CompType.Support).ToList();
        var par = Enumerable.Range(0, items.Count).ToArray();
        int Find(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
        for (int a = 0; a < idx.Count; a++)
            for (int b = a + 1; b < idx.Count; b++)
            {
                var ea = EndsOf(items[idx[a]]); var eb = EndsOf(items[idx[b]]);
                if (ea.Any(p => eb.Any(q => Near(p.p, q.p)))) par[Find(idx[a])] = Find(idx[b]);
            }
        return Math.Max(1, idx.Select(Find).Distinct().Count());
    }

    static P2 SideNormal(P2 dir)
    {
        var n = dir.Perp();
        if (n.Y < -1e-6 || (Math.Abs(n.Y) <= 1e-6 && n.X < 0)) n = n * -1;
        return n;
    }

    static TitleBlockConfig Cfg(IsoOptions o) => o.Title ?? TitleBlockConfig.Default();

    /// تشخیص نوع ساپورت (REST, ANCHOR, GUIDE, HANGER, SPRING) از روی SKEY، Symbol یا Description
    static string ResolveSupportKind(Component c, SymbolDb db = null)
    {
        string sk = (c?.Skey ?? "").ToUpperInvariant();
        string sym = (c?.Symbol ?? (db?.Resolve(c) ?? "")).ToUpperInvariant();
        string desc = (c?.Description ?? "").ToUpperInvariant();
        string tag = (c?.SupportTag ?? c?.ItemCode ?? "").ToUpperInvariant();
        if (sk == "SPAN" || sym == "ANCHOR" || desc.Contains("ANCHOR") || desc.Contains("FIX") || tag.StartsWith("AS") || tag.StartsWith("AF")) return "ANCHOR";
        if (sk == "SPGD" || sym == "GUIDE" || desc.Contains("GUIDE") || desc.Contains("STOP") || tag.StartsWith("GS") || tag.StartsWith("DS")) return "GUIDE";
        if (sk == "SPSP" || sym == "SPRING" || desc.Contains("SPRING") || (tag.Length >= 2 && tag[0] == 'S' && char.IsDigit(tag[1]))) return "SPRING";
        if (sk == "SPHG" || sym == "HANGER" || desc.Contains("HANGER") || desc.Contains("ROD") || desc.Contains("CLEVIS") || tag.StartsWith("HS") || tag.StartsWith("RCH")) return "HANGER";
        return "REST";
    }

    /// ترسیم نماد ساپورت روی نقشه یا در Legend دقیقاً هم‌زاویه با بردار ۲بعدی لوله (pipeDir2D)
    static void DrawSupportAligned2D(IsoDrawing d, P2 at, P2 pipeDir2D, Component c, SymbolDb db, double scale, List<(P2 a, P2 b)> occ = null, string layer = "ISO-SYMBOL")
    {
        P2 u = pipeDir2D.Unit();
        if (u.Length < 1e-4) u = new P2(1, 0);
        // بردار عمود به سمت پایین صفحه (زیر لوله برای Shoe/Rest و بالای لوله برای Hanger)
        P2 n = u.Perp();
        if (n.Y > 0) n = n * -1; // n به سمت پایینِ لوله اشاره می‌کند

        void L(P2 a, P2 b)
        {
            d.Line(a, b, layer);
            occ?.Add((a, b));
        }

        string kind = ResolveSupportKind(c, db);
        double s = scale;

        switch (kind)
        {
            case "ANCHOR":
            {
                // نماد Anchor: مربع + ضربدر هم‌راستا با زاویه لوله + پایه زیر آن
                double hw = 2.1 * s, hh = 1.8 * s;
                P2 p1 = at - u * hw - n * hh;
                P2 p2 = at + u * hw - n * hh;
                P2 p3 = at + u * hw + n * hh;
                P2 p4 = at - u * hw + n * hh;
                L(p1, p2); L(p2, p3); L(p3, p4); L(p4, p1);
                L(p1, p3); L(p2, p4);
                P2 stemEnd = at + n * (3.2 * s);
                L(at + n * hh, stemEnd);
                L(stemEnd - u * (2.4 * s), stemEnd + u * (2.4 * s));
                break;
            }
            case "GUIDE":
            {
                // نماد Guide: دو خط موازی در دو طرف لوله + دو فلش/خط راهنما عمود بر لوله
                double gw = 2.2 * s, gh = 1.5 * s;
                L(at - u * gw - n * gh, at + u * gw - n * gh);
                L(at - u * gw + n * gh, at + u * gw + n * gh);
                L(at - u * gw - n * gh, at - u * gw + n * gh);
                L(at + u * gw - n * gh, at + u * gw + n * gh);
                P2 basePt = at + n * (3.2 * s);
                L(at + n * gh, basePt);
                L(basePt - u * (2.2 * s), basePt + u * (2.2 * s));
                break;
            }
            case "HANGER":
            {
                // نماد Hanger: میله آویز به سمت بالا + حلقه دور لوله + سقف
                P2 up = n * -1;
                d.Circle(at, 0.95 * s, layer);
                P2 topPt = at + up * (4.2 * s);
                L(at + up * (0.95 * s), topPt);
                L(topPt - u * (2.1 * s), topPt + u * (2.1 * s));
                break;
            }
            case "SPRING":
            {
                // نماد Spring Hanger: فنر زیگزاگ به سمت بالا + سقف
                P2 up = n * -1;
                P2 p0 = at + up * (0.8 * s);
                P2 p1 = at + up * (1.5 * s) + u * (1.1 * s);
                P2 p2 = at + up * (2.3 * s) - u * (1.1 * s);
                P2 p3 = at + up * (3.1 * s) + u * (1.1 * s);
                P2 p4 = at + up * (3.8 * s);
                P2 topPt = at + up * (4.6 * s);
                L(at, p0); L(p0, p1); L(p1, p2); L(p2, p3); L(p3, p4); L(p4, topPt);
                L(topPt - u * (2.1 * s), topPt + u * (2.1 * s));
                break;
            }
            default: // REST / SHOE
            {
                // نماد Rest / Shoe: نشیمن‌گاه موازی با زاویه لوله + ستون عمود بر لوله + کفی موازی با لوله
                double padW = 2.0 * s, legL = 3.2 * s, baseW = 2.5 * s;
                P2 padCenter = at + n * (0.65 * s);
                P2 baseCenter = at + n * legL;
                L(padCenter - u * padW, padCenter + u * padW);
                L(padCenter, baseCenter);
                L(baseCenter - u * baseW, baseCenter + u * baseW);
                break;
            }
        }
    }

    static string Tokens(string t, IsoOptions o, PipeLine line, SheetCtx ctx)
    {
        if (string.IsNullOrEmpty(t)) return "";
        var i = line.Info;
        var c = Cfg(o);
        return t.Replace("{LINE}", line.Reference).Replace("{PROJECT}", o.Project).Replace("{DATE}", o.Date)
                .Replace("{SHEET}", ctx.Index.ToString()).Replace("{SHEETS}", ctx.Count.ToString())
                .Replace("{SERVICE}", i?.Service).Replace("{PIPESPEC}", i?.PipeSpec).Replace("{PRESSURE}", i?.Pressure)
                .Replace("{TEMPERATURE}", i?.Temperature).Replace("{PIDNO}", i?.PidNo)
                .Replace("{FROM}", i?.FromNozzle).Replace("{TO}", i?.ToNozzle)
                .Replace("{CLIENT}", c.Client).Replace("{CONSULTANT}", c.Consultant)
                .Replace("{JOB}", c.JobNumber).Replace("{REV}", c.CurrentRev);
    }

    static string FieldValue(TitleRow r, IsoOptions o, PipeLine line, SheetCtx ctx)
    {
        var i = line.Info;
        var c = Cfg(o);
        switch ((r.Field ?? "").ToUpperInvariant())
        {
            case "LINE": return line.Reference;
            case "PROJECT": return o.Project;
            case "DATE": return o.Date;
            case "SCALE": return "N.T.S.";
            case "SHEET": return $"{ctx.Index} OF {ctx.Count}";
            case "SERVICE": return i?.Service;
            case "PIPESPEC": return i?.PipeSpec;
            case "PRESSURE": return i?.Pressure;
            case "TEMPERATURE": return i?.Temperature;
            case "PIDNO": return i?.PidNo;
            case "INSULATIONSPEC": return i?.InsulationSpec;
            case "INSULATIONTHK": return i?.InsulationThk;
            case "FROMNOZZLE": return i?.FromNozzle;
            case "TONOZZLE": return i?.ToNozzle;
            case "CLIENT": return c.Client;
            case "CONSULTANT": return c.Consultant;
            case "PROJECTTITLE": return c.ProjectTitle;
            case "DRAWINGTITLE": return c.DrawingTitle;
            case "DOCUMENTNO": return string.IsNullOrWhiteSpace(c.DocumentNo) ? line.Reference : c.DocumentNo;
            case "JOBNUMBER": return c.JobNumber;
            case "REV": return c.CurrentRev;
            case "TEXT": return Tokens(r.Text, o, line, ctx);
            default: return null;
        }
    }

    static List<(string label, string value)> TitleRows(IsoOptions o, PipeLine line, SheetCtx ctx)
    {
        var rows = new List<(string, string)>();
        foreach (var r in Cfg(o).Rows)
        {
            if (!r.Visible) continue;
            string v = FieldValue(r, o, line, ctx);
            if (r.HideEmpty && string.IsNullOrWhiteSpace(v)) continue;
            rows.Add((r.Label ?? "", v ?? ""));
        }
        return rows;
    }

    static List<RevisionEntry> Revs(IsoOptions o)
    {
        var list = (Cfg(o).Revisions ?? new List<RevisionEntry>()).Where(r => r != null).ToList();
        return list.Skip(Math.Max(0, list.Count - 4)).ToList();
    }
    static List<RefDocEntry> Refs(IsoOptions o)
    {
        var list = (Cfg(o).RefDocs ?? new List<RefDocEntry>()).Where(r => r != null && (!string.IsNullOrWhiteSpace(r.Title) || !string.IsNullOrWhiteSpace(r.DocNo))).ToList();
        return list.Skip(Math.Max(0, list.Count - 10)).ToList();
    }

    static double TitleHeight(IsoOptions o, PipeLine line, SheetCtx ctx)
    {
        double mainBlockH = 40.0;
        int revRows = Math.Max(4, Revs(o).Count + 1);
        double revBlockH = 4.2 + revRows * 3.4;
        var customRows = TitleRows(o, line, ctx);
        return mainBlockH + revBlockH + customRows.Count * 3.8;
    }

    public static IsoDrawing BuildTitleBlockPreview(IsoOptions o, PipeLine sampleLine = null)
    {
        var line = sampleLine ?? new PipeLine
        {
            Reference = "",
            Info = new LineInfo { Name = "", Service = "", PipeSpec = "", Pressure = "", Temperature = "" }
        };
        var ctx = new SheetCtx { Index = 1, Count = 1 };
        double th = TitleHeight(o, line, ctx);
        double w = o.RightStrip + 12;
        double h = th + 12;
        var previewOpts = new IsoOptions
        {
            SheetW = w, SheetH = h, Margin = 5, RightStrip = o.RightStrip,
            Project = o.Project, Date = o.Date, Title = o.Title
        };
        var d = new IsoDrawing { Name = "TitleBlockPreview", Width = w, Height = h, SheetIndex = 1, SheetCount = 1 };
        TitleBlock(d, previewOpts, line, ctx);

        double x0 = previewOpts.SheetW - previewOpts.Margin - previewOpts.RightStrip;
        double x1 = previewOpts.SheetW - previewOpts.Margin;
        double y0 = previewOpts.Margin;
        d.Line(new P2(x0, y0 - 3.8), new P2(x1, y0 - 3.8), "ISO-FRAME");
        string[] nums = { "12", "13", "14", "15" };
        double step = (x1 - x0) / 4.5;
        for (int i = 0; i < 4; i++)
        {
            double xm = x0 + (i + 0.5) * step;
            d.Text(new P2(xm, y0 - 1.9), nums[i], 1.45, 0, true, "ISO-TEXT");
            d.Line(new P2(x0 + (i + 1) * step, y0), new P2(x0 + (i + 1) * step, y0 - 3.8), "ISO-FRAME");
        }
        string sz = o.SheetW > 500 ? "A2" : o.SheetW < 350 ? "A4" : "A3";
        d.Text(new P2(x0 + 4 * step + 1.8, y0 - 1.9), $"SIZE: {sz}", 1.50, 0, false, "ISO-TEXT");
        return d;
    }

    static void DrawFrame(IsoDrawing d, IsoOptions o)
    {
        double m = o.Margin;
        double b = 3.8;
        double x0 = m, y0 = m, x1 = o.SheetW - m, y1 = o.SheetH - m;

        d.Rect(x0, y0, x1, y1, "ISO-FRAME");
        d.Rect(x0 - b, y0 - b, x1 + b, y1 + b, "ISO-FRAME");

        double xs = o.SheetW - o.Margin - o.RightStrip;
        d.Line(new P2(xs, y0), new P2(xs, y1), "ISO-FRAME");

        int nCols = 16;
        double colW = (x1 - x0) / nCols;
        for (int i = 0; i < nCols; i++)
        {
            double cx = x0 + i * colW;
            if (i > 0)
            {
                d.Line(new P2(cx, y1), new P2(cx, y1 + b), "ISO-FRAME");
                d.Line(new P2(cx, y0 - b), new P2(cx, y0), "ISO-FRAME");
            }
            string num = (i + 1).ToString(Inv);
            d.Text(new P2(cx + colW * 0.5, y1 + b * 0.5), num, 1.45, 0, true, "ISO-TEXT");

            if (i == nCols - 1)
            {
                string szName = o.SheetW > 500 ? "A2" : o.SheetW < 350 ? "A4" : "A3";
                d.Text(new P2(cx + colW * 0.5, y0 - b * 0.5), $"SIZE: {szName}", 1.45, 0, true, "ISO-TEXT");
            }
            else
            {
                d.Text(new P2(cx + colW * 0.5, y0 - b * 0.5), num, 1.45, 0, true, "ISO-TEXT");
            }
        }

        string[] rows = { "A", "B", "C", "D", "E", "F", "G", "H" };
        double rowH = (y1 - y0) / rows.Length;
        for (int j = 0; j < rows.Length; j++)
        {
            double ry = y1 - j * rowH;
            if (j > 0)
            {
                d.Line(new P2(x0 - b, ry), new P2(x0, ry), "ISO-FRAME");
                d.Line(new P2(x1, ry), new P2(x1 + b, ry), "ISO-FRAME");
            }
            d.Text(new P2(x0 - b * 0.5, ry - rowH * 0.5), rows[j], 1.45, 0, true, "ISO-TEXT");
            d.Text(new P2(x1 + b * 0.5, ry - rowH * 0.5), rows[j], 1.45, 0, true, "ISO-TEXT");
        }
    }

    static void NorthArrow(IsoDrawing d, P2 c, IsoOptions o)
    {
        var u = (Proj(new Vec3(0, 1, 0), o.NorthRotation)).Unit();
        var p = u.Perp();
        double r = 8.5;
        d.Circle(c, r, "ISO-TEXT");
        d.Circle(c, r * 0.82, "ISO-FRAME");
        d.Line(c - p * (r * 0.75), c + p * (r * 0.75), "ISO-FRAME");
        d.Line(c - u * (r * 0.82), c + u * (r * 1.12), "ISO-TEXT");

        P2 tip = c + u * (r * 1.12);
        P2 basePt = c + u * (r * 0.15);
        P2 wL = c + u * (r * 0.35) + p * 2.3;
        P2 wR = c + u * (r * 0.35) - p * 2.3;
        d.FillPoly(new[] { tip, wL, basePt }, "ISO-TEXT");
        d.Line(tip, wR, "ISO-TEXT");
        d.Line(wR, basePt, "ISO-TEXT");
        d.Line(tip, wL, "ISO-TEXT");
        d.Line(wL, basePt, "ISO-TEXT");
        d.Circle(c, 0.9, "ISO-TEXT", true);
        d.Text(c + u * (r + 3.4), "N", o.TextH * 1.3, 0, true, "ISO-TEXT");
    }

    /// تبدیل خودکار تصویر لوگوی انتخابی کاربر به خطوط برداری ظریف برای نمایش در PDF، DWG/DXF و Revit
    static bool TryVectorizeImageLogo(IsoDrawing d, double x, double y, double w, double h, string imagePath)
    {
        try
        {
            using var bmp = new System.Drawing.Bitmap(imagePath);
            if (bmp.Width < 2 || bmp.Height < 2) return false;

            double aspect = (double)bmp.Width / bmp.Height;
            double drawW = w, drawH = h;
            if (w / h > aspect) drawW = h * aspect;
            else drawH = w / aspect;
            double ox = x + (w - drawW) * 0.5;
            double oy = y + (h - drawH) * 0.5;

            int gridY = 26;
            int gridX = Math.Max(16, Math.Min(68, (int)Math.Round(gridY * aspect)));
            double stepX = drawW / gridX;
            double stepY = drawH / gridY;

            bool IsDark(int gx, int gy)
            {
                int px = Math.Min(bmp.Width - 1, (int)((gx + 0.5) * bmp.Width / gridX));
                int py = Math.Min(bmp.Height - 1, (int)((gy + 0.5) * bmp.Height / gridY));
                var c = bmp.GetPixel(px, py);
                if (c.A < 65) return false;
                int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                return lum < 185;
            }

            int segs = 0;
            for (int r = 0; r < gridY; r++)
            {
                int c = 0;
                while (c < gridX)
                {
                    if (!IsDark(c, r)) { c++; continue; }
                    int start = c;
                    while (c < gridX && IsDark(c, r)) c++;
                    double lx0 = ox + start * stepX;
                    double lx1 = ox + c * stepX;
                    double ly = oy + drawH - (r + 0.5) * stepY;
                    if (lx1 - lx0 < 0.25) lx1 = lx0 + 0.25;
                    d.Line(new P2(lx0, ly), new P2(lx1, ly), "ISO-TEXT");
                    segs++;
                }
            }
            return segs > 0;
        }
        catch { return false; }
    }

    static void DrawLogoBox(IsoDrawing d, double x, double y, double w, double h, string imagePath, string fallbackType)
    {
        if (!string.IsNullOrWhiteSpace(imagePath) && System.IO.File.Exists(imagePath))
        {
            d.Image(new P2(x, y), w, h, imagePath);
            TryVectorizeImageLogo(d, x, y, w, h, imagePath);
        }
    }

    static void TitleBlock(IsoDrawing d, IsoOptions o, PipeLine line, SheetCtx ctx)
    {
        var cfg = Cfg(o);
        double x0 = o.SheetW - o.Margin - o.RightStrip;
        double x1 = o.SheetW - o.Margin;
        double y0 = o.Margin;
        double totalW = x1 - x0;

        double mainH = 40.0;
        double yMainTop = y0 + mainH;
        double xMidSplit = x0 + totalW * 0.42;

        d.Rect(x0, y0, x1, yMainTop, "ISO-FRAME");
        d.Line(new P2(xMidSplit, y0), new P2(xMidSplit, yMainTop), "ISO-FRAME");

        // --- الف) سمت چپ: جدول REFERENCE DOCUMENTS ---
        double yRefTitleBot = yMainTop - 5.5;
        double yRefHdrBot = yRefTitleBot - 5.5;
        double xRefColSplit = x0 + (xMidSplit - x0) * 0.48;

        d.Line(new P2(x0, yRefTitleBot), new P2(xMidSplit, yRefTitleBot), "ISO-FRAME");
        d.Line(new P2(x0, yRefHdrBot), new P2(xMidSplit, yRefHdrBot), "ISO-FRAME");
        d.Line(new P2(xRefColSplit, y0), new P2(xRefColSplit, yRefTitleBot), "ISO-FRAME");

        d.Text(new P2((x0 + xMidSplit) / 2, (yMainTop + yRefTitleBot) / 2), "REFERENCE DOCUMENTS", 1.55, 0, true, "ISO-TEXT");
        d.Text(new P2((x0 + xRefColSplit) / 2, (yRefTitleBot + yRefHdrBot) / 2), "DOCUMENT NO.", 1.25, 0, true, "ISO-TEXT");
        d.Text(new P2((xRefColSplit + xMidSplit) / 2, (yRefTitleBot + yRefHdrBot) / 2), "TITLE", 1.25, 0, true, "ISO-TEXT");

        int refTotalRows = 9;
        double refRowH = (yRefHdrBot - y0) / refTotalRows;
        var refs = Refs(o);
        for (int r = 0; r < refTotalRows; r++)
        {
            double ryBot = yRefHdrBot - (r + 1) * refRowH;
            if (r < refTotalRows - 1)
                d.Line(new P2(x0, ryBot), new P2(xMidSplit, ryBot), "ISO-FRAME");

            if (r < refs.Count)
            {
                double ryMid = ryBot + refRowH * 0.5;
                string dn = refs[r].DocNo ?? "";
                d.Text(new P2((x0 + xRefColSplit) / 2, ryMid), dn, 1.02, 0, true, "ISO-TEXT");

                var tLines = WrapText(refs[r].Title ?? "", 24, 2);
                if (tLines.Count == 1)
                    d.Text(new P2(xRefColSplit + 1.0, ryMid), tLines[0], 1.02, 0, false, "ISO-TEXT");
                else if (tLines.Count >= 2)
                {
                    d.Text(new P2(xRefColSplit + 1.0, ryMid + 0.85), tLines[0], 0.98, 0, false, "ISO-TEXT");
                    d.Text(new P2(xRefColSplit + 1.0, ryMid - 0.85), tLines[1], 0.98, 0, false, "ISO-TEXT");
                }
            }
        }

        // --- ب) سمت راست: Client, Consultant, Project Title, Drawing Title, Scale/DocNo/Sheet/Rev ---
        double yClientBot = yMainTop - 8.8;
        double yConsBot   = yClientBot - 9.2;
        double yProjBot   = yConsBot - 8.2;
        double yDwgBot    = yProjBot - 8.2;
        double yScaleMid  = y0 + 2.8;

        d.Line(new P2(xMidSplit, yClientBot), new P2(x1, yClientBot), "ISO-FRAME");
        d.Line(new P2(xMidSplit, yConsBot), new P2(x1, yConsBot), "ISO-FRAME");
        d.Line(new P2(xMidSplit, yProjBot), new P2(x1, yProjBot), "ISO-FRAME");
        d.Line(new P2(xMidSplit, yDwgBot), new P2(x1, yDwgBot), "ISO-FRAME");
        d.Line(new P2(xMidSplit, yScaleMid), new P2(x1, yScaleMid), "ISO-FRAME");

        double rightW = x1 - xMidSplit;

        // ۱) Client
        d.Text(new P2(xMidSplit + 1.2, yMainTop - 2.3), "Client:", 1.45, 0, false, "ISO-TEXT");
        bool hasClientLogo = !string.IsNullOrWhiteSpace(cfg.ClientLogoPath) && System.IO.File.Exists(cfg.ClientLogoPath);
        if (hasClientLogo)
            DrawLogoBox(d, xMidSplit + rightW * 0.14, yClientBot + 1.2, rightW * 0.34, 7.0, cfg.ClientLogoPath, "client");
        if (!string.IsNullOrWhiteSpace(cfg.Client))
        {
            double clientX = hasClientLogo ? xMidSplit + rightW * 0.51 : xMidSplit + rightW * 0.55;
            d.Text(new P2(clientX, (yMainTop + yClientBot) / 2 - 0.3), cfg.Client.Replace("\n", " "), 1.55, 0, !hasClientLogo, "ISO-TEXT");
        }

        // ۲) Consultant (بدون لوگوی پیش‌فرض؛ متن بالاتر و وسط‌چین در فضای سمت راست)
        d.Text(new P2(xMidSplit + 1.2, yClientBot - 2.3), "Consultant:", 1.45, 0, false, "ISO-TEXT");
        bool hasConsLogo = !string.IsNullOrWhiteSpace(cfg.ConsultantLogoPath) && System.IO.File.Exists(cfg.ConsultantLogoPath);
        if (hasConsLogo)
            DrawLogoBox(d, xMidSplit + rightW * 0.22, yConsBot + 1.1, rightW * 0.18, 7.2, cfg.ConsultantLogoPath, "consultant");
        var consParts = (cfg.Consultant ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (consParts.Length == 0) consParts = new[] { "Vista Faraz Rayvarz", "Project Management and Engineering Co." };
        if (hasConsLogo)
        {
            d.Text(new P2(xMidSplit + rightW * 0.43, yClientBot - 2.8), consParts[0], 1.48, 0, false, "ISO-TEXT");
            if (consParts.Length > 1)
            {
                var subCons = WrapText(string.Join(" ", consParts.Skip(1)), 30, 2);
                for (int sc = 0; sc < subCons.Count; sc++)
                    d.Text(new P2(xMidSplit + rightW * 0.43, yClientBot - 5.3 - sc * 2.1), subCons[sc], 1.12, 0, false, "ISO-TEXT");
            }
        }
        else
        {
            double consCenterX = xMidSplit + rightW * 0.58;
            d.Text(new P2(consCenterX, yClientBot - 3.1), consParts[0], 1.55, 0, true, "ISO-TEXT");
            if (consParts.Length > 1)
            {
                var subCons = WrapText(string.Join(" ", consParts.Skip(1)), 42, 2);
                for (int sc = 0; sc < subCons.Count; sc++)
                    d.Text(new P2(consCenterX, yClientBot - 6.0 - sc * 2.0), subCons[sc], 1.18, 0, true, "ISO-TEXT");
            }
        }

        // ۳) Project Title
        d.Text(new P2(xMidSplit + 1.2, yConsBot - 2.3), "Project Title:", 1.45, 0, false, "ISO-TEXT");
        var projLines = (cfg.ProjectTitle ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (projLines.Length == 1)
            d.Text(new P2((xMidSplit + x1) / 2 + 3, (yConsBot + yProjBot) / 2 - 0.4), projLines[0], 1.65, 0, true, "ISO-TEXT");
        else if (projLines.Length > 1)
        {
            d.Text(new P2((xMidSplit + x1) / 2 + 3, yConsBot - 4.0), projLines[0], 1.60, 0, true, "ISO-TEXT");
            d.Text(new P2((xMidSplit + x1) / 2 + 3, yConsBot - 7.3), projLines[1], 1.60, 0, true, "ISO-TEXT");
        }

        // ۴) Drawing Title
        d.Text(new P2(xMidSplit + 1.2, yProjBot - 2.3), "Drawing Title:", 1.45, 0, false, "ISO-TEXT");
        if (!string.IsNullOrWhiteSpace(cfg.DrawingSubTitle))
            d.Text(new P2((xMidSplit + x1) / 2 + 4, yProjBot - 4.2), cfg.DrawingSubTitle, 1.50, 0, true, "ISO-TEXT");
        if (!string.IsNullOrWhiteSpace(cfg.DrawingTitle))
            d.Text(new P2((xMidSplit + x1) / 2 + 4, yProjBot - 7.8), cfg.DrawingTitle, 1.45, 0, true, "ISO-TEXT");

        // ۵) نوار پایین (Scale | Document No | Sheet | Rev.)
        double xScaleCol = xMidSplit + 12.5;
        double xSheetCol = x1 - 17.5;
        double xRevCol   = x1 - 6.8;
        d.Line(new P2(xScaleCol, y0), new P2(xScaleCol, yDwgBot), "ISO-FRAME");
        d.Line(new P2(xSheetCol, y0), new P2(xSheetCol, yDwgBot), "ISO-FRAME");
        d.Line(new P2(xRevCol, y0), new P2(xRevCol, yDwgBot), "ISO-FRAME");

        double yRowTopMid = (yDwgBot + yScaleMid) / 2;
        double yRowBotMid = (yScaleMid + y0) / 2;

        d.Text(new P2((xMidSplit + xScaleCol) / 2, yRowTopMid), "Scale", 1.25, 0, true, "ISO-TEXT");
        d.Text(new P2((xMidSplit + xScaleCol) / 2, yRowBotMid), "N.T.S.", 1.25, 0, true, "ISO-TEXT");

        if (!string.IsNullOrWhiteSpace(cfg.DocumentNo))
            d.Text(new P2((xScaleCol + xSheetCol) / 2, yRowBotMid), cfg.DocumentNo, 1.25, 0, true, "ISO-TEXT");

        d.Text(new P2((xSheetCol + xRevCol) / 2, yRowTopMid), "Sheet", 1.25, 0, true, "ISO-TEXT");
        d.Text(new P2((xSheetCol + xRevCol) / 2, yRowBotMid), $"{ctx.Index} OF {ctx.Count}", 1.25, 0, true, "ISO-TEXT");

        d.Text(new P2((xRevCol + x1) / 2, yRowTopMid), "Rev.", 1.25, 0, true, "ISO-TEXT");
        if (!string.IsNullOrWhiteSpace(cfg.CurrentRev))
            d.Text(new P2((xRevCol + x1) / 2, yRowBotMid), cfg.CurrentRev, 1.35, 0, true, "ISO-TEXT");

        // --- بخش بالایی: جدول ۸ ستونه REVISIONS ---
        var revs = Revs(o);
        int numRevDataRows = Math.Max(4, revs.Count + 1);
        double revRowH = 3.4;
        double revHdrH = 4.2;
        double yRevTop = yMainTop + revHdrH + numRevDataRows * revRowH;

        d.Rect(x0, yMainTop, x1, yRevTop, "ISO-FRAME");
        double yRevHdrTop = yMainTop + revHdrH;
        d.Line(new P2(x0, yRevHdrTop), new P2(x1, yRevHdrTop), "ISO-FRAME");

        double[] colFracs = { 0.055, 0.115, 0.250, 0.116, 0.116, 0.116, 0.116, 0.116 };
        double[] colX = new double[9];
        colX[0] = x0;
        for (int c = 0; c < 8; c++)
        {
            colX[c + 1] = colX[c] + totalW * colFracs[c];
            if (c < 7) d.Line(new P2(colX[c + 1], yMainTop), new P2(colX[c + 1], yRevTop), "ISO-FRAME");
        }
        colX[8] = x1;

        double ymHdr = yMainTop + revHdrH * 0.5;
        d.Text(new P2((colX[0] + colX[1]) / 2, ymHdr), "REV", 1.25, 0, true, "ISO-TEXT");
        d.Text(new P2((colX[1] + colX[2]) / 2, ymHdr), "DATE", 1.25, 0, true, "ISO-TEXT");
        d.Text(new P2((colX[2] + colX[3]) / 2, ymHdr), "DESCRIPTION", 1.25, 0, true, "ISO-TEXT");

        void TwoLineHdr(double xa, double xb, string topTxt, string botTxt)
        {
            d.Text(new P2((xa + xb) / 2, yMainTop + revHdrH * 0.68), topTxt, 1.12, 0, true, "ISO-TEXT");
            d.Text(new P2((xa + xb) / 2, yMainTop + revHdrH * 0.28), botTxt, 1.05, 0, true, "ISO-TEXT");
        }
        TwoLineHdr(colX[3], colX[4], "DRAW.", "BY");
        TwoLineHdr(colX[4], colX[5], "DESG.", "BY");
        TwoLineHdr(colX[5], colX[6], "CHKD.", "Pro.Eng.Mgr.");
        TwoLineHdr(colX[6], colX[7], "APPR.", "Eng.Mgr.");
        TwoLineHdr(colX[7], colX[8], "AUTH.", "BY");

        for (int r = 0; r < numRevDataRows; r++)
        {
            double ryBot = yRevHdrTop + r * revRowH;
            double ryTop = ryBot + revRowH;
            if (r < numRevDataRows - 1)
                d.Line(new P2(x0, ryTop), new P2(x1, ryTop), "ISO-FRAME");

            if (r < revs.Count)
            {
                var rv = revs[r];
                double yc = (ryBot + ryTop) / 2;
                d.Text(new P2((colX[0] + colX[1]) / 2, yc), rv.Rev ?? "", 1.25, 0, true, "ISO-TEXT");
                d.Text(new P2((colX[1] + colX[2]) / 2, yc), rv.Date ?? "", 1.20, 0, true, "ISO-TEXT");
                d.Text(new P2((colX[2] + colX[3]) / 2, yc), rv.Description ?? "", 1.20, 0, true, "ISO-TEXT");
                d.Text(new P2((colX[3] + colX[4]) / 2, yc), !string.IsNullOrEmpty(rv.DrawBy) ? rv.DrawBy : (rv.By ?? ""), 1.20, 0, true, "ISO-TEXT");
                d.Text(new P2((colX[4] + colX[5]) / 2, yc), rv.DesgBy ?? "", 1.20, 0, true, "ISO-TEXT");
                d.Text(new P2((colX[5] + colX[6]) / 2, yc), rv.ChkdBy ?? "", 1.20, 0, true, "ISO-TEXT");
                d.Text(new P2((colX[6] + colX[7]) / 2, yc), rv.ApprBy ?? "", 1.20, 0, true, "ISO-TEXT");
                d.Text(new P2((colX[7] + colX[8]) / 2, yc), rv.AuthBy ?? "", 1.20, 0, true, "ISO-TEXT");
            }
        }

        double curTop = yRevTop;
        var customRows = TitleRows(o, line, ctx);
        if (customRows.Count > 0)
        {
            double crh = 3.8;
            double cTop = curTop + customRows.Count * crh;
            d.Rect(x0, curTop, x1, cTop, "ISO-FRAME");
            d.Line(new P2(x0 + 32, curTop), new P2(x0 + 32, cTop), "ISO-FRAME");
            for (int i = 0; i < customRows.Count; i++)
            {
                if (i > 0) d.Line(new P2(x0, curTop + i * crh), new P2(x1, curTop + i * crh), "ISO-FRAME");
                double yc = cTop - crh * (i + 0.5);
                d.Text(new P2(x0 + 1.8, yc), customRows[i].label, 1.45, 0, false, "ISO-TEXT");
                string v = customRows[i].value ?? "";
                d.Text(new P2(x0 + 34.0, yc), v, 1.55, 0, false, "ISO-TEXT");
            }
        }
    }

    static double Table(IsoDrawing d, double x0, double top, double rh, double[] cw, string caption,
                        string[] header, List<string[]> rows, double th)
    {
        double w = cw.Sum(); int total = 2 + rows.Count;
        for (int r = 0; r <= total; r++) d.Line(new P2(x0, top - r * rh), new P2(x0 + w, top - r * rh), "ISO-BOM");
        d.Line(new P2(x0, top), new P2(x0, top - total * rh), "ISO-BOM");
        d.Line(new P2(x0 + w, top), new P2(x0 + w, top - total * rh), "ISO-BOM");
        double cx = x0;
        for (int i = 1; i < cw.Length; i++) { cx += cw[i - 1]; d.Line(new P2(cx, top - rh), new P2(cx, top - total * rh), "ISO-BOM"); }
        d.Text(new P2(x0 + w / 2, top - rh * 0.5), caption, th + 0.2, 0, true, "ISO-BOM");
        void Cells(int r, string[] t, bool center)
        {
            double x = x0, yc = top - rh * (r + 0.5);
            for (int i = 0; i < cw.Length; i++)
            {
                string txt = t[i] ?? "";
                int maxc = (int)((cw[i] - 3) / (0.556 * th));
                if (txt.Length > maxc) txt = txt.Substring(0, Math.Max(maxc, 0));
                d.Text(new P2(center ? x + cw[i] / 2 : x + 1.5, yc), txt, th, 0, center, "ISO-BOM");
                x += cw[i];
            }
        }
        Cells(1, header, true);
        for (int i = 0; i < rows.Count; i++) Cells(2 + i, rows[i], false);
        return top - total * rh;
    }

    static double DrawBom(IsoDrawing d, IsoOptions o, List<Bom> bom, double titleH)
    {
        double x0 = o.SheetW - o.Margin - o.RightStrip + 1, w = o.RightStrip - 2;
        double top = o.SheetH - o.Margin - 2, rh = 6;
        double[] cw = { 10, 18, 16, 24, w - 68 };
        int maxRows = (int)((top - (o.Margin + titleH + 4)) / rh) - 2;
        var rows = bom.Take(Math.Max(maxRows, 0)).Select(b => new[]
        {
            b.Id.ToString(Inv),
            b.IsPipe ? (b.Qty / 1000).ToString("0.0", Inv) + "M" : b.Qty.ToString("0", Inv),
            b.Nd, b.Sch ?? "", b.Desc
        }).ToList();
        double bottomB = Table(d, x0, top, rh, cw, "BILL OF MATERIALS", new[] { "ID", "QTY", "ND", "SCH/CLASS", "DESCRIPTION" }, rows, 2.2);
        if (rows.Count < bom.Count)
        {
            Warn(d, o, $"BOM truncated ({rows.Count}/{bom.Count} rows shown)");
            d.Text(new P2(x0 + 1.5, bottomB - 3), $"... +{bom.Count - rows.Count} more", 2.0, 0, false, "ISO-BOM");
        }
        return bottomB;
    }

    static void DrawSupportList(IsoDrawing d, IsoOptions o, List<string[]> rows, double top, double limit)
    {
        double x0 = o.SheetW - o.Margin - o.RightStrip + 1, w = o.RightStrip - 2, rh = 5.5;
        double[] cw = { 14, 30, w - 44 };
        int maxRows = (int)((top - limit) / rh) - 2;
        if (maxRows < 1) return;
        var shown = rows.Take(maxRows).ToList();
        Table(d, x0, top, rh, cw, "SUPPORT LIST", new[] { "ID", "TYPE", "DESCRIPTION" }, shown, 2.0);
        if (shown.Count < rows.Count) Warn(d, o, $"support list truncated ({shown.Count}/{rows.Count})");
    }

    static double DrawCutList(IsoDrawing d, IsoOptions o, List<(int no, string nd, double len, bool e1, bool e2)> cut, double top, double limit)
    {
        double x0 = o.SheetW - o.Margin - o.RightStrip + 1, w = o.RightStrip - 2, rh = 5.5;
        double[] cw = { 14, 30, 16, 34, w - 94 };
        int maxRows = (int)((top - limit) / rh) - 2;
        if (maxRows < 1) return top;
        var rows = cut.Take(maxRows).Select(c => new[]
        {
            c.no.ToString(Inv), CutLen(c.len) + "MM", c.nd, c.e1 ? "BEVEL" : "", c.e2 ? "BEVEL" : ""
        }).ToList();
        double bottom = Table(d, x0, top, rh, cw, "CUT PIECE LIST", new[] { "ID", "LENGTH", "ND", "END1", "END2" }, rows, 2.0);
        if (rows.Count < cut.Count)
            d.Text(new P2(x0 + 1.5, bottom - 3), $"... +{cut.Count - rows.Count} more", 2.0, 0, false, "ISO-BOM");
        return bottom;
    }

    static Func<Vec3, Vec3> BuildAxisWarp(List<Component> items)
    {
        if (items.Count == 0) return v => v;

        bool hasDiagXY = true;

        var xs = new List<double>();
        var ys = new List<double>();
        var zs = new List<double>();

        void Collect(Vec3 p) { xs.Add(p.X); ys.Add(p.Y); zs.Add(p.Z); }
        foreach (var c in items)
        {
            Collect(c.End1); Collect(c.End2);
            if (c.Centre is Vec3 cc) Collect(cc);
            if (c.Branch1 is Vec3 bb) Collect(bb);
        }

        

        Func<double, double> Make1D(List<double> raw, bool gentle)
        {
            raw.Sort();
            var u = new List<double> { raw[0] };
            for (int i = 1; i < raw.Count; i++)
                if (raw[i] - u[u.Count - 1] > 1.5) u.Add(raw[i]);

            if (u.Count < 2) return val => val;

            var mapped = new double[u.Count];
            mapped[0] = 0;
            for (int i = 1; i < u.Count; i++)
            {
                double d = u[i] - u[i - 1];
                double w;
                if (gentle)
                {
                    if (d < 160.0) w = d * 2.1;
                    else if (d <= 1400.0) w = 336.0 + (d - 160.0) * 0.90;
                    else w = 1452.0 + Math.Pow(d - 1400.0, 0.72) * 6.0;
                }
                else
                {
                    if (d < 15.0) w = d * 1.4;
                    else if (d < 90.0) w = 135.0 + (d - 15.0) * 1.6;
                    else if (d < 360.0) w = 255.0 + (d - 90.0) * 0.95;
                    else if (d <= 1100.0) w = 510.0 + (d - 360.0) * 0.65;
                    else w = 990.0 + Math.Pow(d - 1100.0, 0.62) * 9.5;
                }
                mapped[i] = mapped[i - 1] + w;
            }

            return val =>
            {
                if (val <= u[0]) return mapped[0] + (val - u[0]);
                if (val >= u[u.Count - 1]) return mapped[u.Count - 1] + (val - u[u.Count - 1]);
                int lo = 0, hi = u.Count - 1;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2;
                    if (u[mid] <= val) lo = mid; else hi = mid;
                }
                double span = u[hi] - u[lo];
                double t = span < 1e-6 ? 0 : (val - u[lo]) / span;
                return mapped[lo] + t * (mapped[hi] - mapped[lo]);
            };
        }

        var wx = Make1D(xs, hasDiagXY);
        var wy = Make1D(ys, hasDiagXY);
        var wz = Make1D(zs, false);

        return v => new Vec3(wx(v.X), wy(v.Y), wz(v.Z));
    }

    static void DrawIndustrialFooter(IsoDrawing d, IsoOptions o, PipeLine line, List<Bom> bom, List<(P2 pos, bool field)> welds, List<Component> supportComps = null)
    {
        var cfg = Cfg(o);
        double xLeft = o.Margin;
        double xSplit = o.SheetW - o.Margin - o.RightStrip;
        double yBot = o.Margin;
        double boxH = 31.0;
        double yTop = yBot + boxH;
        double totalW = xSplit - xLeft;

        d.Line(new P2(xLeft, yTop), new P2(xSplit, yTop), "ISO-FRAME");
        double xNotesEnd = xLeft + totalW * 0.54;
        double xCondEnd = xLeft + totalW * 0.81;
        d.Line(new P2(xNotesEnd, yBot), new P2(xNotesEnd, yTop), "ISO-FRAME");
        d.Line(new P2(xCondEnd, yBot), new P2(xCondEnd, yTop), "ISO-FRAME");

        int fwCount = welds.Count(w => w.field);
        int swCount = welds.Count - fwCount;
        d.Text(new P2(xLeft + 2.0, yTop - 2.8), $"GENERAL NOTE:   (WELDS -> SHOP: {swCount} , FIELD: {fwCount})", 1.75, 0, false, "ISO-TEXT");
        string[] notes = {
            "1. ROOT GAPS OF BUTT WELD FITTINGS ARE NOT INCLUDED IN DIMENSIONS.",
            "2. CONTRACTOR IS RESPONSIBLE FOR FIELD WELDS & 150mm PIPE TOLERANCE.",
            "3. PIPING ROUTING & ELEVATIONS FOR 1-1/2\" & SMALLER TO BE CHECKED.",
            "4. FIELD SUPPORT TO BE SELECTED BY CONTRACTOR FOR 1-1/2\" & SMALLER.",
            "5. DIMENSIONS OF SPECIAL ITEMS SHALL BE CHECKED BEFORE PRE-FAB."
        };
        for (int i = 0; i < notes.Length; i++)
            d.Text(new P2(xLeft + 2.0, yTop - 6.0 - i * 3.1), notes[i], 1.42, 0, false, "ISO-TEXT");

        // شناسایی داینامیک انواع ساپورت موجود در این خط (REST, ANCHOR, GUIDE, HANGER, SPRING)
        var supKinds = (supportComps ?? new List<Component>())
            .Select(c => ResolveSupportKind(c, o.Symbols))
            .Distinct()
            .Take(2)
            .ToList();
        if (supKinds.Count == 0) supKinds.Add("REST");

        string supHeader = supKinds.Count == 1 ? $"SUPPORT ({supKinds[0]})" : $"{supKinds[0]} / {supKinds[1]}";

        double yLeg = yBot + 11.5;
        d.Line(new P2(xLeft, yLeg), new P2(xNotesEnd, yLeg), "ISO-FRAME");
        string[] legTitles = { "SHOP WELD", "FIELD WELD", "SOCKET WELD", "SCREWED", supHeader };
        double lw = (xNotesEnd - xLeft) / legTitles.Length;
        for (int i = 0; i < legTitles.Length; i++)
        {
            double lx = xLeft + i * lw;
            if (i > 0) d.Line(new P2(lx, yBot), new P2(lx, yLeg), "ISO-FRAME");
            d.Text(new P2(lx + lw / 2, yLeg - 2.3), legTitles[i], 1.32, 0, true, "ISO-TEXT");
            P2 sc = new P2(lx + lw / 2, yBot + 4.2);

            if (i < 4)
            {
                d.Line(sc - new P2(4.0, 0), sc + new P2(4.0, 0), "ISO-PIPE");
                if (i == 0) d.Circle(sc, 0.85, "ISO-WELD", true);
                else if (i == 1) { d.Circle(sc, 0.75, "ISO-WELD", true); d.Line(sc - new P2(1.6, 1.6), sc + new P2(1.6, 1.6), "ISO-WELD"); d.Line(sc - new P2(1.6, -1.6), sc + new P2(1.6, -1.6), "ISO-WELD"); }
                else if (i == 2) { d.Rect(sc.X - 1.4, sc.Y - 1.8, sc.X + 1.4, sc.Y + 1.8, "ISO-WELD"); }
                else if (i == 3)
                {
                    for (int ti = -1; ti <= 1; ti++)
                        d.Line(sc + new P2(ti * 0.9, -1.8), sc + new P2(ti * 0.9, 1.8), "ISO-WELD");
                }
            }
            else
            {
                // ترسیم داینامیک یک یا دو نوع ساپورت در کادر Legend پایین صفحه
                if (supKinds.Count == 1)
                {
                    P2 symPt = sc + new P2(0, 1.1);
                    d.Line(symPt - new P2(4.2, 0), symPt + new P2(4.2, 0), "ISO-PIPE");
                    var dummy = new Component { Type = CompType.Support, Symbol = supKinds[0] };
                    DrawSupportAligned2D(d, symPt, new P2(1, 0), dummy, o.Symbols, 0.78);
                }
                else
                {
                    for (int sk = 0; sk < 2; sk++)
                    {
                        P2 symPt = new P2(lx + lw * (sk == 0 ? 0.28 : 0.72), yBot + 5.2);
                        d.Line(symPt - new P2(2.8, 0), symPt + new P2(2.8, 0), "ISO-PIPE");
                        var dummy = new Component { Type = CompType.Support, Symbol = supKinds[sk] };
                        DrawSupportAligned2D(d, symPt, new P2(1, 0), dummy, o.Symbols, 0.65);
                    }
                }
            }
        }

        var inf = line.Info;
        string[,] conds = {
            { "CONDITION", "DESIGN", "OPER." },
            { "PRESSURE (barg)", Dash(inf?.Pressure), "-" },
            { "TEMPERATURE (C)", Dash(inf?.Temperature), "-" },
            { "PRESS. TEST / FLUID", Dash(cfg.TestPressure), Dash(cfg.TestFluid) },
            { "RADIOGRAPHY / PAINT", Dash(cfg.Radiography), Dash(cfg.PaintCode) },
            { "INSULATION (TYPE/THK)", Dash(inf?.InsulationSpec), Dash(inf?.InsulationThk) },
            { "TRACING / STRESS", Dash(cfg.SteamTracing), Dash(cfg.StressAnalysis) }
        };
        int nRows = 7;
        double crh = boxH / nRows;
        double cw1 = (xCondEnd - xNotesEnd) * 0.54;
        double cw2 = (xCondEnd - xNotesEnd - cw1) / 2.0;
        d.Line(new P2(xNotesEnd + cw1, yBot), new P2(xNotesEnd + cw1, yTop), "ISO-FRAME");
        d.Line(new P2(xNotesEnd + cw1 + cw2, yBot), new P2(xNotesEnd + cw1 + cw2, yTop), "ISO-FRAME");
        for (int r = 0; r < nRows; r++)
        {
            double ry = yTop - r * crh;
            if (r > 0) d.Line(new P2(xNotesEnd, ry), new P2(xCondEnd, ry), "ISO-FRAME");
            double cy = ry - crh * 0.5;
            d.Text(new P2(xNotesEnd + 1.2, cy), conds[r, 0], 1.35, 0, false, "ISO-TEXT");
            d.Text(new P2(xNotesEnd + cw1 + cw2 * 0.5, cy), conds[r, 1], 1.35, 0, true, "ISO-TEXT");
            d.Text(new P2(xNotesEnd + cw1 + cw2 * 1.5, cy), conds[r, 2], 1.35, 0, true, "ISO-TEXT");
        }

        double xMid = (xCondEnd + xSplit) / 2;
        double yJobSplit = yTop - 11.0;
        double yLineSplit = yBot + 13.5;
        d.Line(new P2(xCondEnd, yJobSplit), new P2(xSplit, yJobSplit), "ISO-FRAME");
        d.Line(new P2(xCondEnd, yLineSplit), new P2(xSplit, yLineSplit), "ISO-FRAME");

        d.Text(new P2(xCondEnd + 1.5, yTop - 3.0), "JOB NUMBER:", 1.40, 0, false, "ISO-TEXT");
        d.Text(new P2(xMid, yTop - 7.8), Dash(cfg.JobNumber), 1.75, 0, true, "ISO-TEXT");

        d.Text(new P2(xCondEnd + 1.5, yJobSplit - 3.0), "LINE NO:", 1.40, 0, false, "ISO-TEXT");
        string lref = line.Reference ?? "";
        if (lref.Length > 20) lref = lref.Substring(0, 20);
        d.Text(new P2(xMid, yJobSplit - 8.0), lref, 1.75, 0, true, "ISO-TEXT");

        d.Text(new P2(xCondEnd + 1.5, yLineSplit - 3.2), "SPEC: " + Dash(inf?.PipeSpec), 1.38, 0, false, "ISO-TEXT");
        d.Text(new P2(xCondEnd + 1.5, yLineSplit - 7.4), "FROM: " + Dash(inf?.FromNozzle), 1.38, 0, false, "ISO-TEXT");
        d.Text(new P2(xCondEnd + 1.5, yLineSplit - 11.4), "TO:   " + Dash(inf?.ToNozzle), 1.38, 0, false, "ISO-TEXT");
    }
}