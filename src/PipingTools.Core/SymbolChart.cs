namespace PipingIso.Core;

/// جدول «شکل + معنی» SKEYها و پیش‌نمایش تکی (برای جلوگیری از اشتباه در انتخاب SKEY)
public static class SymbolChart
{
    const double W = 420, H = 297, M = 10;

    static List<string> Wrap(string text, int max)
    {
        var lines = new List<string>(); string cur = "";
        foreach (var w in (text ?? "").Split(' '))
        {
            if ((cur + " " + w).Trim().Length > max && cur.Length > 0) { lines.Add(cur); cur = w; }
            else cur = (cur + " " + w).Trim();
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines.Take(2).ToList();
    }

    /// علامت نوع انتها در سر لوله: BW نقطهٔ جوش، SW مربع، FL دو فلنج، SC رزوه، CP حلقه، PL خط ساده
    static void EndMark(IsoDrawing d, P2 p, P2 dir, string end)
    {
        var n = dir.Perp();
        switch (end)
        {
            case "BW": d.Circle(p, 0.9, "ISO-WELD"); d.Circle(p, 0.45, "ISO-WELD"); break;
            case "SW": d.Rect(p.X - 1.0, p.Y - 1.0, p.X + 1.0, p.Y + 1.0, "ISO-SYMBOL"); break;
            case "FL":
                d.Line(p + n * 3.2, p - n * 3.2, "ISO-SYMBOL");
                d.Line(p - dir * 1.3 + n * 3.2, p - dir * 1.3 - n * 3.2, "ISO-SYMBOL"); break;
            case "SC":
                d.Line(p - dir * 1.6 + n * 1.6, p - dir * 1.6 - n * 1.6, "ISO-SYMBOL");
                d.Line(p - dir * 0.8 + n * 1.6, p - dir * 0.8 - n * 1.6, "ISO-SYMBOL");
                d.Line(p + n * 1.6, p - n * 1.6, "ISO-SYMBOL"); break;
            case "CP": d.Circle(p, 1.8, "ISO-SYMBOL"); break;
            case "PL": d.Line(p + n * 1.6, p - n * 1.6, "ISO-SYMBOL"); break;
        }
    }

    public static void DrawCell(IsoDrawing d, SkeyInfo sk, SymbolDb db, double x, double y, double w, double h)
    {
        d.Rect(x, y, x + w, y + h, "ISO-BOM");
        var c = new P2(x + 27, y + h / 2);
        var ux = new P2(0.8660254, 0.5); var uy = new P2(-0.8660254, 0.5);

        string sym = sk.Symbol;
        if (string.IsNullOrWhiteSpace(sym))
        {
            CompType? t = sk.Category == "Support" ? CompType.Support : sk.Category == "Olet" ? CompType.Olet : sk.Category == "Valve" ? CompType.Valve : sk.Category == "Reducer" ? CompType.Reducer
                        : sk.Category is "Flange" or "Union" or "Coupling" ? CompType.Flange : null;
            if (t != null) sym = db.Resolve(new Component { Type = t.Value, Skey = sk.Code });
        }

        if (sk.Category == "Olet")
        {
            var oc = c + new P2(0, -6);
            d.Line(oc - ux * 20, oc + ux * 20, "ISO-PIPE");
            var top = oc + new P2(0, 16);
            double half = 0;
            if (!string.IsNullOrWhiteSpace(sym) && db.Symbols.TryGetValue(sym, out var osd)) half = osd.Length / 2;
            var mid = oc + new P2(0, 7);
            d.Line(oc, mid - new P2(0, half), "ISO-PIPE"); d.Line(mid + new P2(0, half), top, "ISO-PIPE");
            if (!string.IsNullOrWhiteSpace(sym))
                foreach (var (a, b) in IsoLayout.SymbolSegments(db, sym, mid, new Vec3(0, 0, 1), 0, 1, 1)) d.Line(a, b, "ISO-SYMBOL");
            EndMark(d, top, new P2(0, 1), sk.EndType);
        }
        else if (sk.Category is "Elbow" or "Bend" or "Tee")
        {
            var corner = c + new P2(0, -3);
            bool uShape = sk.Code != null && (sk.Code.StartsWith("EU") || sk.Code.StartsWith("BU"));
            bool conn = sk.Code != null && (sk.Code.StartsWith("ET") || sk.Code.StartsWith("BT") || sk.Code.StartsWith("MT"));
            string e = sk.EndType;
            if (uShape)
            {
                var a1 = corner + ux * 14 + new P2(0, 3); var a2 = corner + ux * 14 - new P2(0, 3);
                d.Line(a1, corner + new P2(0, 3), "ISO-PIPE"); d.Line(corner + new P2(0, 3), corner - new P2(0, 3), "ISO-PIPE");
                d.Line(corner - new P2(0, 3), a2, "ISO-PIPE");
                EndMark(d, a1, ux, e); EndMark(d, a2, ux, e);
            }
            else
            {
                var e1 = corner + ux * 15; var e2 = corner + uy * 15;
                d.Line(e1, corner, "ISO-PIPE"); d.Line(corner, e2, "ISO-PIPE");
                EndMark(d, e1, ux, e); EndMark(d, e2, uy, e);
                if (sk.Category == "Tee") { var e3 = corner - ux * 15; d.Line(corner, e3, "ISO-PIPE"); EndMark(d, e3, ux * -1, e); }
            }
            if (conn) { var b1 = corner + new P2(0, -9); d.Line(corner, b1, "ISO-PIPE"); EndMark(d, b1, new P2(0, -1), e); }
        }
        else
        {
            double len = 0; bool gap = sk.Category is "Valve" or "Reducer";
            if (!string.IsNullOrWhiteSpace(sym) && db.Symbols.TryGetValue(sym, out var sd)) len = sd.Length;
            if (gap && len > 0)
            {
                d.Line(c - ux * 22, c - ux * (len / 2), "ISO-PIPE"); d.Line(c + ux * (len / 2), c + ux * 22, "ISO-PIPE");
            }
            else d.Line(c - ux * 22, c + ux * 22, "ISO-PIPE");
            if (!string.IsNullOrWhiteSpace(sym))
            {
                foreach (var (a, b) in IsoLayout.SymbolSegments(db, sym, c, new Vec3(1, 0, 0), 0, 1, 1)) d.Line(a, b, "ISO-SYMBOL");
                foreach (var poly in IsoLayout.SymbolFills(db, sym, c, new Vec3(1, 0, 0), 0, 1, 1)) d.FillPoly(poly, "ISO-SYMBOL");
            }
            if (sk.Category is "Valve" or "Reducer")
            {
                EndMark(d, c - ux * 22, ux * -1, sk.EndType); EndMark(d, c + ux * 22, ux, sk.EndType);
            }
        }

        double tx = x + 56;
        d.Text(new P2(tx, y + h - 6), sk.Code ?? "", 4.0, 0, false, "ISO-TEXT");
        var wrapped = Wrap(sk.Description, 40);
        for (int i = 0; i < wrapped.Count; i++) d.Text(new P2(tx, y + h - 12 - i * 4), wrapped[i], 2.2, 0, false, "ISO-TEXT");
        d.Text(new P2(tx, y + 4), $"{sk.Category}  END: {sk.EndType}" + (string.IsNullOrWhiteSpace(sym) ? "" : $"  SYM: {sym}"), 1.9, 0, false, "ISO-BOM");
    }

    /// پیش‌نمایش یک SKEY (یک سلول)
    public static IsoDrawing PreviewOf(SkeyInfo sk, SymbolDb db)
    {
        var d = new IsoDrawing { Name = sk.Code, Width = 135, Height = 32 };
        DrawCell(d, sk, db, 1, 1, 133, 30);
        return d;
    }

    /// برگه‌های A3 با همهٔ SKEYها (کد، معنی، شکل)
    public static List<IsoDrawing> Build(IEnumerable<SkeyInfo> skeys, SymbolDb db)
    {
        var list = skeys.ToList();
        int cols = 3; double cw = (W - 2 * M) / cols, ch = 30;
        int rowsPer = (int)((H - 2 * M - 14) / ch), per = cols * rowsPer;
        int pages = Math.Max(1, (int)Math.Ceiling(list.Count / (double)per));
        var res = new List<IsoDrawing>();
        for (int p = 0; p < pages; p++)
        {
            var d = new IsoDrawing { Name = "SKEY chart", Width = W, Height = H, SheetIndex = p + 1, SheetCount = pages };
            d.Rect(M, M, W - M, H - M, "ISO-FRAME");
            d.Text(new P2(M + 4, H - M - 6), "SKEY / SYMBOL CHART", 4.5, 0, false, "ISO-TEXT");
            d.Text(new P2(W - M - 4 - 30, H - M - 6), $"{p + 1} / {pages}", 3, 0, false, "ISO-TEXT");
            d.Text(new P2(M + 110, H - M - 6), "SKEY = 2 chars component type + 2 chars end type (BW SW FL SC CP PL). Reference: docs.hexagonppm.com/go/SKEY", 2.0, 0, false, "ISO-BOM");
            var page = list.Skip(p * per).Take(per).ToList();
            for (int i = 0; i < page.Count; i++)
            {
                int r = i / cols, c = i % cols;
                DrawCell(d, page[i], db, M + c * cw, H - M - 12 - (r + 1) * ch, cw, ch);
            }
            res.Add(d);
        }
        return res;
    }
}
