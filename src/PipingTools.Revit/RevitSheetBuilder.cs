using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using PipingIso.Core;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    public static class RevitSheetBuilder
    {
        const double Mm = 1.0 / 304.8;   // mm -> feet

        static readonly Dictionary<string, int> Weights = new Dictionary<string, int>
        {
            ["ISO-PIPE"] = 6, ["ISO-SYMBOL"] = 4, ["ISO-SPOOL"] = 3, ["ISO-DIM"] = 2, ["ISO-WELD"] = 2,
            ["ISO-TEXT"] = 2, ["ISO-FRAME"] = 4, ["ISO-BOM"] = 2
        };

        public static int BuildAll(Document doc, IEnumerable<IsoDrawing> drawings, List<string> warn)
        {
            int made = 0;
            using (var t = new Transaction(doc, "PipingIso: create ISO sheets"))
            {
                t.Start();

                var vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                    .Cast<ViewFamilyType>().FirstOrDefault(x => x.ViewFamily == ViewFamily.Drafting);
                if (vft == null) { warn.Add("No Drafting View type found in the project"); t.RollBack(); return 0; }

                ElementId baseText = doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
                var textTypes = new Dictionary<int, ElementId>();
                var styles = LineStyles(doc);
                var viewNames = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(View))
                    .Cast<View>().Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
                var sheetNums = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(ViewSheet))
                    .Cast<ViewSheet>().Select(s => s.SheetNumber), StringComparer.OrdinalIgnoreCase);

                foreach (var d in drawings)
                {
                    try
                    {
                        string cleanTitle = IsoRunner.SafeFileName(d.Name);
                        string baseName = cleanTitle + (d.SheetCount > 1 ? "-" + d.SheetIndex : "");
                        var view = ViewDrafting.Create(doc, vft.Id);
                        view.Name = Unique(viewNames, "ISO-" + baseName);
                        view.Scale = 1;

                        DrawAllLinesGuaranteed(doc, view, d.Lines, styles);

                        foreach (var c in d.Circles)
                        {
                            Circle(doc, view, c, styles);
                            if (c.Filled)
                                foreach (double k in new[] { 0.66, 0.35 })
                                    Circle(doc, view, new DrawCircle(c.C, c.R * k, c.Layer), styles);
                        }
                        foreach (var pg in d.Polys) Poly(doc, view, pg, styles);
                        foreach (var tx in d.Texts) Note(doc, view, tx, TextType(doc, baseText, tx.Height, textTypes));
                        PlaceLogoImages(doc, view, d.Images);

                        var sheet = ViewSheet.Create(doc, ElementId.InvalidElementId);
                        sheet.SheetNumber = Unique(sheetNums, "ISO-" + (made + 1).ToString("00"));
                        sheet.Name = d.Name;
                        Viewport.Create(doc, sheet.Id, view.Id, new XYZ(d.Width / 2 * Mm, d.Height / 2 * Mm, 0));
                        made++;
                    }
                    catch (Exception ex) { warn.Add($"{d.Name}: {ex.Message}"); }
                }
                t.Commit();
            }
            return made;
        }

        static void DrawAllLinesGuaranteed(Document doc, View v, List<DrawLine> lines, Dictionary<string, GraphicsStyle> st)
        {
            double minFt = Math.Max(0.0028, doc.Application.ShortCurveTolerance * 1.08);
            int i = 0;
            while (i < lines.Count)
            {
                var cur = lines[i];
                XYZ pa = Pt(cur.A), pb = Pt(cur.B);
                if (pa.DistanceTo(pb) >= minFt)
                {
                    SegXYZ(doc, v, pa, pb, st, cur.Layer);
                    i++;
                    continue;
                }

                // ادغام قطعات متوالی کوتاه (مثل زانوها) با خطوط مستقیم پیوسته بالای حد تلورانس رویت
                var chain = new List<XYZ> { pa, pb };
                string lay = cur.Layer;
                int j = i + 1;
                while (j < lines.Count && lines[j].Layer == lay && Pt(lines[j].A).DistanceTo(chain[chain.Count - 1]) < 1e-3)
                {
                    chain.Add(Pt(lines[j].B));
                    j++;
                }

                if (chain.Count >= 3)
                {
                    XYZ last = chain[0];
                    for (int k = 1; k < chain.Count; k++)
                    {
                        if (last.DistanceTo(chain[k]) >= minFt || k == chain.Count - 1)
                        {
                            if (last.DistanceTo(chain[k]) >= minFt)
                            {
                                SegXYZ(doc, v, last, chain[k], st, lay);
                                last = chain[k];
                            }
                            else if (chain[0].DistanceTo(chain[chain.Count - 1]) >= minFt)
                            {
                                SegXYZ(doc, v, chain[0], chain[chain.Count - 1], st, lay);
                            }
                        }
                    }
                }
                else
                {
                    XYZ dir = pb - pa;
                    if (dir.GetLength() > 1e-6)
                    {
                        XYZ mid = (pa + pb) * 0.5;
                        XYZ u = dir.Normalize() * (minFt * 0.52);
                        SegXYZ(doc, v, mid - u, mid + u, st, lay);
                    }
                }
                i = j;
            }
        }

        static string Unique(HashSet<string> used, string name)
        {
            string n = name; int k = 2;
            while (!used.Add(n)) n = $"{name}-{k++}";
            return n;
        }

        static Dictionary<string, GraphicsStyle> LineStyles(Document doc)
        {
            var res = new Dictionary<string, GraphicsStyle>();
            Category lines = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
            if (lines == null) return res;
            foreach (var kv in IsoDrawing.Layers)
            {
                try
                {
                    Category sub = null;
                    foreach (Category sc in lines.SubCategories) if (sc.Name == kv.Key) { sub = sc; break; }
                    if (sub == null) sub = doc.Settings.Categories.NewSubcategory(lines, kv.Key);
                    sub.LineColor = new Color((byte)kv.Value.R, (byte)kv.Value.G, (byte)kv.Value.B);
                    sub.SetLineWeight(Weights.TryGetValue(kv.Key, out var w) ? w : 2, GraphicsStyleType.Projection);
                    res[kv.Key] = sub.GetGraphicsStyle(GraphicsStyleType.Projection);
                }
                catch { }
            }
            return res;
        }

        static ElementId TextType(Document doc, ElementId baseType, double hMm, Dictionary<int, ElementId> cache)
        {
            int key = (int)Math.Round(hMm * 10);
            if (cache.TryGetValue(key, out var cached)) return cached;
            string name = "PISO-RomanS-" + (key / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "mm";
            var tt = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>()
                .FirstOrDefault(x => x.Name == name);
            if (tt == null)
            {
                try
                {
                    var bt = doc.GetElement(baseType) as TextNoteType;
                    tt = bt.Duplicate(name) as TextNoteType;
                }
                catch { }
            }
            if (tt != null)
            {
                try
                {
                    tt.get_Parameter(BuiltInParameter.TEXT_FONT)?.Set("RomanS");
                    tt.get_Parameter(BuiltInParameter.TEXT_SIZE)?.Set(key / 10.0 * 0.82 * Mm);
                    tt.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE)?.Set(0.75);
                    tt.get_Parameter(BuiltInParameter.TEXT_BACKGROUND)?.Set(1);
                    tt.get_Parameter(BuiltInParameter.LEADER_OFFSET_SHEET)?.Set(0.0);
                }
                catch { }
            }
            ElementId id = tt != null ? tt.Id : baseType;
            cache[key] = id;
            return id;
        }

        static XYZ Pt(P2 p) => new XYZ(p.X * Mm, p.Y * Mm, 0);

        static void SegXYZ(Document doc, View v, XYZ pa, XYZ pb, Dictionary<string, GraphicsStyle> st, string layer)
        {
            if (pa.DistanceTo(pb) < doc.Application.ShortCurveTolerance) return;
            try
            {
                var dc = doc.Create.NewDetailCurve(v, Line.CreateBound(pa, pb));
                if (st.TryGetValue(layer, out var gs)) dc.LineStyle = gs;
            }
            catch { }
        }

        static void Seg(Document doc, View v, P2 a, P2 b, Dictionary<string, GraphicsStyle> st, string layer) =>
            SegXYZ(doc, v, Pt(a), Pt(b), st, layer);

        static void Circle(Document doc, View v, DrawCircle c, Dictionary<string, GraphicsStyle> st)
        {
            double r = c.R * Mm, x = c.C.X * Mm, y = c.C.Y * Mm;
            if (r < 0.0015) return;
            try
            {
                var top = Arc.Create(new XYZ(x - r, y, 0), new XYZ(x + r, y, 0), new XYZ(x, y + r, 0));
                var bot = Arc.Create(new XYZ(x - r, y, 0), new XYZ(x + r, y, 0), new XYZ(x, y - r, 0));
                foreach (var arc in new[] { top, bot })
                {
                    var dc = doc.Create.NewDetailCurve(v, arc);
                    if (st.TryGetValue(c.Layer, out var gs)) dc.LineStyle = gs;
                }
            }
            catch { }
        }

        static void Poly(Document doc, View v, DrawPoly p, Dictionary<string, GraphicsStyle> st)
        {
            var pts = p.Pts;
            for (int i = 0; i < pts.Length; i++) Seg(doc, v, pts[i], pts[(i + 1) % pts.Length], st, p.Layer);
        }

        static void Note(Document doc, View v, DrawText t, ElementId typeId)
        {
            try
            {
                string txt = (t.Text ?? "").Replace("°", " DEG").Trim();
                if (string.IsNullOrEmpty(txt)) return;
                var opt = new TextNoteOptions(typeId)
                {
                    HorizontalAlignment = t.Center ? HorizontalTextAlignment.Center : HorizontalTextAlignment.Left,
                    VerticalAlignment = VerticalTextAlignment.Middle,
                    Rotation = t.RotationDeg * Math.PI / 180.0
                };
                TextNote.Create(doc, v.Id, Pt(t.Pos), txt, opt);
            }
            catch { }
        }
        static void PlaceLogoImages(Document doc, View v, List<DrawImage> images)
        {
            if (images == null || images.Count == 0) return;
            foreach (var im in images)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(im.ImagePath) || !System.IO.File.Exists(im.ImagePath)) continue;
                    var opts = new ImageTypeOptions(im.ImagePath, false, ImageTypeSource.Import);
                    var imgType = ImageType.Create(doc, opts);
                    var placeOpts = new ImagePlacementOptions(new XYZ((im.Pos.X + im.Width * 0.5) * Mm, (im.Pos.Y + im.Height * 0.5) * Mm, 0), BoxPlacement.Center);
                    var inst = ImageInstance.Create(doc, v, imgType.Id, placeOpts);
                    if (inst != null)
                    {
                        inst.Width = im.Width * Mm;
                    }
                }
                catch { }
            }
        }
    }
}