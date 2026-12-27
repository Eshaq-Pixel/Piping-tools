using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using PipingIso.Core;
using CoreComp = PipingIso.Core.Component;

namespace PipingIso.Revit
{
    public static class RevitExtractor
    {
        static double Mm(double ft) => UnitUtils.ConvertFromInternalUnits(ft, UnitTypeId.Millimeters);
        static Vec3 V(XYZ p) => new Vec3(Mm(p.X), Mm(p.Y), Mm(p.Z));

        static Vec3 Dir(Connector c)
        {
            try { return new Vec3(c.CoordinateSystem.BasisZ.X, c.CoordinateSystem.BasisZ.Y, c.CoordinateSystem.BasisZ.Z); }
            catch { return new Vec3(1, 0, 0); }
        }

        static double Bore(Connector c)
        {
            try
            {
                if (c.Shape == ConnectorProfileType.Round) return Mm(c.Radius * 2.0);
                return Mm(Math.Max(c.Width, c.Height));
            }
            catch { return 0; }
        }

        static string GetValveSpindleDirection(FamilyInstance valve)
        {
            if (valve == null) return "UP";
            XYZ v = valve.FacingOrientation;
            if (v == null || v.IsZeroLength()) v = valve.HandOrientation;
            if (v == null || v.IsZeroLength()) return "UP";

            v = v.Normalize();
            double ax = Math.Abs(v.X), ay = Math.Abs(v.Y), az = Math.Abs(v.Z);

            if (az >= ax && az >= ay) return v.Z >= 0 ? "UP" : "DOWN";
            if (ax >= ay && ax >= az) return v.X >= 0 ? "EAST" : "WEST";
            return v.Y >= 0 ? "NORTH" : "SOUTH";
        }

        static bool IsOutToIn(Connector c0, Connector c1)
        {
            try
            {
                return c0.Domain == Domain.DomainPiping && c1.Domain == Domain.DomainPiping
                    && c0.Direction == FlowDirectionType.Out && c1.Direction == FlowDirectionType.In;
            }
            catch { return false; }
        }

        static (long, long, long) CellOf(Vec3 p) =>
            ((long)Math.Floor(p.X / 25.0), (long)Math.Floor(p.Y / 25.0), (long)Math.Floor(p.Z / 25.0));

        public static string FamKey(string category, string family, string type) => $"{category}|{family}|{type}";

        static List<Connector> EndConnectors(Element e)
        {
            ConnectorManager cm = null;
            if (e is MEPCurve mc) cm = mc.ConnectorManager;
            else if (e is FamilyInstance fi) cm = fi.MEPModel?.ConnectorManager;
            var list = new List<Connector>();
            if (cm == null) return list;
            foreach (Connector c in cm.Connectors)
            {
                if (c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End)
                    list.Add(c);
            }
            if (list.Count == 0)
            {
                foreach (Connector c in cm.Connectors)
                    if (c.ConnectorType == ConnectorType.End && c.Domain != Domain.DomainElectrical && c.Domain != Domain.DomainHvac)
                        list.Add(c);
            }
            return list;
        }

        public static string ParamText(Document doc, Element e, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string Read(Element x)
            {
                if (x == null) return null;
                Parameter p = x.LookupParameter(name);
                if (p == null || !p.HasValue) return null;
                string s = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString();
                return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            }
            string val = Read(e) ?? Read(doc.GetElement(e.GetTypeId()));
            if (val == null && string.Equals(name, "ISO PID No", StringComparison.OrdinalIgnoreCase))
                val = Read(e) ?? Read(doc.GetElement(e.GetTypeId())) ?? ParamTextFallback(doc, e, "ISO P&ID");
            return val;
        }

        static string ParamTextFallback(Document doc, Element e, string altName)
        {
            if (e == null || string.IsNullOrWhiteSpace(altName)) return null;
            Parameter p = e.LookupParameter(altName) ?? doc.GetElement(e.GetTypeId())?.LookupParameter(altName);
            if (p == null || !p.HasValue) return null;
            string s = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString();
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }

        static void Warn(ExtractResult res, string msg, Element e)
        {
            res.Warnings.Add(msg);
            var issue = new ValidationIssue { Severity = "Warning", Message = msg };
            if (e != null) issue.Ids.Add(e.Id.Value);
            res.Issues.Add(issue);
        }

        public static ExtractResult Extract(Document doc, ProjectSettings st, bool overwriteInfo = false)
        {
            var res = new ExtractResult();

            var elems = new Dictionary<long, Element>();
            foreach (Element e in new FilteredElementCollector(doc).OfClass(typeof(Pipe)))
                elems[e.Id.Value] = e;
            foreach (var bic in new[] { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory })
                foreach (Element e in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType())
                    elems[e.Id.Value] = e;

            var parent = elems.Keys.ToDictionary(k => k, k => k);
            long Find(long x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(long a, long b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }

            foreach (var kv in elems)
                foreach (var c in EndConnectors(kv.Value))
                    foreach (Connector r in c.AllRefs)
                    {
                        if (r.ConnectorType != ConnectorType.End && r.ConnectorType != ConnectorType.Curve) continue;
                        long oid = r.Owner.Id.Value;
                        if (oid != kv.Key && elems.ContainsKey(oid)) Union(kv.Key, oid);
                    }

            var allEnds = new List<(long id, Vec3 pt)>();
            foreach (var kv in elems)
                foreach (var c in EndConnectors(kv.Value))
                    allEnds.Add((kv.Key, V(c.Origin)));

            var cells = new Dictionary<(long, long, long), List<int>>();
            for (int i = 0; i < allEnds.Count; i++)
            {
                var k = CellOf(allEnds[i].pt);
                if (!cells.TryGetValue(k, out var lst)) cells[k] = lst = new List<int>();
                lst.Add(i);
            }
            for (int i = 0; i < allEnds.Count; i++)
            {
                var k = CellOf(allEnds[i].pt);
                for (long dx = -1; dx <= 1; dx++)
                    for (long dy = -1; dy <= 1; dy++)
                        for (long dz = -1; dz <= 1; dz++)
                        {
                            if (!cells.TryGetValue((k.Item1 + dx, k.Item2 + dy, k.Item3 + dz), out var near)) continue;
                            foreach (int j in near)
                                if (j > i && allEnds[i].id != allEnds[j].id && (allEnds[i].pt - allEnds[j].pt).Length < 25.0)
                                    Union(allEnds[i].id, allEnds[j].id);
                        }
            }

            var hostOf = new Dictionary<long, Pipe>();
            foreach (var kv in elems)
            {
                var tap = kv.Value as FamilyInstance;
                if (tap == null || !IsOlet(tap, st)) continue;
                var host = FindHost(tap, elems);
                if (host != null) { hostOf[kv.Key] = host; Union(kv.Key, host.Id.Value); }
            }

            foreach (var kv in elems)
            {
                var sup = kv.Value as FamilyInstance;
                if (sup == null || sup.Category == null || sup.Category.BuiltInCategory != BuiltInCategory.OST_PipeAccessory) continue;
                if (!IsSupport(sup, st, EndConnectors(sup).Count)) continue;
                var sh = FindSupportHost(sup, elems, st);
                if (sh != null) { hostOf[kv.Key] = sh; Union(kv.Key, sh.Id.Value); }
            }

            int seq = 0;
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var noDesc = new HashSet<string>();

            foreach (var g in elems.Keys.GroupBy(Find).OrderBy(x => x.Min()))
            {
                var line = new PipeLine();
                var ids = new List<long>();
                string name = null;
                var noParam = new List<long>();
                foreach (long id in g)
                {
                    var e = elems[id];
                    ids.Add(id);
                    string ln = ParamText(doc, e, st.LineNumberParam);
                    if (ln == null) noParam.Add(id);
                    name = name ?? ln;
                    try
                    {
                        var comp = Build(doc, e, st, res, noDesc, hostOf);
                        if (comp != null) line.Items.Add(comp);
                    }
                    catch (Exception ex)
                    {
                        Warn(res, $"[{e.Id.Value}] {e.Name}: skipped ({ex.Message})", e);
                    }
                }
                if (name == null)
                    foreach (long id in g)
                    {
                        name = elems[id].get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString();
                        if (!string.IsNullOrWhiteSpace(name)) break;
                    }
                if (line.Items.Count == 0) continue;

                seq++;
                name = string.IsNullOrWhiteSpace(name) ? $"LINE-{seq:000}" : Sanitize(name);
                string unique = name; int k = 2;
                while (!usedNames.Add(unique)) unique = $"{name}-{k++}";
                line.Reference = unique;

                if (noParam.Count > 0)
                {
                    var issue = new ValidationIssue { Severity = "Warning", Ids = noParam,
                        Message = $"Line {unique}: {noParam.Count} element(s) have no '{st.LineNumberParam}' value (system name used)" };
                    res.Issues.Add(issue);
                }

                var info = st.GetOrAddLine(unique);
                foreach (var f in LineInfo.Fields)
                {
                    if (!overwriteInfo && !string.IsNullOrWhiteSpace(info.Get(f))) continue;
                    if (!st.InfoParams.TryGetValue(f, out var pn) || string.IsNullOrWhiteSpace(pn)) continue;
                    foreach (long id in g)
                    {
                        string t = ParamText(doc, elems[id], pn);
                        if (t != null) { info.Set(f, t); break; }
                    }
                }
                line.Info = info;
                res.Members[unique] = ids;
                res.Lines.Add(line);
            }

            if (noDesc.Count > 0)
                res.Issues.Add(new ValidationIssue { Severity = "Info",
                    Message = $"{noDesc.Count} family/type(s) have no Description (default text is used): " + string.Join(", ", noDesc.Take(6)) });

            res.Lines = res.Lines.OrderBy(l => l.Reference, StringComparer.OrdinalIgnoreCase).ToList();
            return res;
        }

        static FamilyEntry Overlay(Document doc, Element e, FamilyEntry en)
        {
            FamilyEntry o = null;
            foreach (var spec in IsoParams.Component)
            {
                string v = ParamText(doc, e, spec.Name);
                if (v == null) continue;
                if (o == null) o = en != null ? en.Clone() : new FamilyEntry();
                IsoParams.SetValue(o, spec.Key, v);
            }
            return o ?? en;
        }

        static string Sanitize(string s)
        {
            foreach (char ch in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_');
            return s.Replace(' ', '_');
        }

        static bool HasFlangedNeighbor(Connector c0, Connector c1)
        {
            foreach (var c in new[] { c0, c1 })
            {
                if (c == null) continue;
                try
                {
                    foreach (Connector r in c.AllRefs)
                    {
                        var owner = r.Owner;
                        if (owner == null) continue;
                        string oname = (owner.Name ?? "").ToLowerInvariant();
                        if (owner is Pipe p)
                        {
                            string ptn = (p.PipeType?.Name ?? "").ToLowerInvariant();
                            if (ptn.Contains("flange") && !ptn.Contains("non")) return true;
                        }
                        if (owner is FamilyInstance fi)
                        {
                            string fn = ((fi.Symbol?.Family?.Name ?? "") + " " + oname).ToLowerInvariant();
                            if (fn.Contains("flange") || TextMatch.Has(fn, @"\bwn\b|\bwnrf") || fn.Contains("slip") || fn.Contains("blind"))
                                return true;
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        static CoreComp Build(Document doc, Element e, ProjectSettings st, ExtractResult res, HashSet<string> noDesc, Dictionary<long, Pipe> hostOf)
        {
            var cons = EndConnectors(e);
            string tag = $"[{e.Id.Value}] {e.Name}";

            if (e is Pipe pipe)
            {
                if (cons.Count < 2) { Warn(res, tag + ": pipe without two connectors skipped", e); return null; }
                string typeName = pipe.PipeType?.Name ?? "";
                var en = Overlay(doc, e, st.FindFamily(FamKey("Pipe", "", typeName)));
                if (en != null && en.Ignore) return null;
                var pc = new CoreComp
                {
                    Type = CompType.Pipe,
                    End1 = V(cons[0].Origin), End2 = V(cons[1].Origin),
                    Bore1 = Bore(cons[0]), Bore2 = Bore(cons[1]), ElementId = e.Id.Value,
                    EndType1 = "BW", EndType2 = "BW"
                };
                ComponentNaming.Apply(pc, en, $"PIPE {typeName} {{ND}} NB", "PIPE", st);
                return pc;
            }

            var fi = e as FamilyInstance;
            if (fi == null) return null;
            string fam = fi.Symbol?.Family?.Name ?? "", typ = fi.Symbol?.Name ?? "";
            string fullLower = $"{fam} {typ}".ToLowerInvariant();
            var bic = fi.Category?.BuiltInCategory;

            if (bic == BuiltInCategory.OST_PipeAccessory)
            {
                if (IsSupport(fi, st, cons.Count))
                {
                    var sen = Overlay(doc, e, st.FindFamily(FamKey("PipeAccessory", fam, typ)));
                    if (sen != null && sen.Ignore) return null;
                    var supComp = BuildSupport(doc, fi, hostOf, res, tag, e);
                    if (supComp != null)
                    {
                        if (!string.IsNullOrWhiteSpace(supComp.SupportTag))
                        {
                            // Preserve exact VFR Standard Pipe Support Tag, SKEY & EPC Description unless explicitly overridden in Family settings
                            if (sen != null)
                            {
                                if (!string.IsNullOrWhiteSpace(sen.Skey)) supComp.Skey = sen.Skey;
                                if (!string.IsNullOrWhiteSpace(sen.Symbol)) supComp.Symbol = sen.Symbol;
                                if (!string.IsNullOrWhiteSpace(sen.Material)) supComp.Material = sen.Material;
                            }
                        }
                        else
                        {
                            ComponentNaming.Apply(supComp, sen, $"{fam} {typ}", supComp.Skey ?? "SPRT", st);
                        }
                    }
                    return supComp;
                }
                if (cons.Count < 2) { Warn(res, tag + $": valve with {cons.Count} piping connectors is not supported", e); return null; }
                var en = Overlay(doc, e, st.FindFamily(FamKey("PipeAccessory", fam, typ)));
                if (en != null && en.Ignore) return null;
                if (en == null || string.IsNullOrWhiteSpace(en.Description)) noDesc.Add(fam + " : " + typ);
                Connector c0 = cons[0], c1 = cons[1];
                if (IsOutToIn(c0, c1)) { var tmp = c0; c0 = c1; c1 = tmp; }

                double accLen = (V(c0.Origin) - V(c1.Origin)).Length;
                if (AccessoryIsFlange(en, fullLower) && accLen <= 95.0 && !SkeyCatalog.IsInlineItemName(fullLower))
                {
                    string afSkey = TextMatch.Has(fullLower, @"\bslip|\bsorf\b|\bso\b") ? "FLSO" : "FLWN";
                    var fc = new CoreComp
                    {
                        Type = CompType.Flange, Skey = afSkey,
                        End1 = V(c0.Origin), End2 = V(c1.Origin),
                        Bore1 = Bore(c0), Bore2 = Bore(c1), ElementId = e.Id.Value,
                        EndType1 = "FL", EndType2 = "BW"
                    };
                    ComponentNaming.Apply(fc, en, afSkey == "FLSO" ? st.FlangeDescEff().Replace("FLANGE, WN", "FLANGE, SO") : st.FlangeDescEff(), afSkey, st);
                    return fc;
                }

                // تفکیک دقیق Gate Valve (VVFL) از Globe/Check/Ball
                string vPre = SkeyCatalog.PrefixForKind(en?.Kind) ?? SkeyCatalog.ValvePrefixFromName(fullLower);   // gate / globe / check / ball / butterfly / plug / needle / diaphragm / angle / strainer / safety / control / trap ...
                bool isFlanged = fullLower.Contains("flang") || fullLower.Contains("wafer") || fullLower.Contains("pn10")
                              || fullLower.Contains("pn16") || fullLower.Contains("pn25") || fullLower.Contains("pn40")
                              || fullLower.Contains("cl150") || fullLower.Contains("cl300") || fullLower.Contains("150#")
                              || TextMatch.Has(fullLower, @"\bfig\b|\bfig\s*\d") || HasFlangedNeighbor(c0, c1);
                string defaultSkey = vPre + (isFlanged ? "FL" : TextMatch.Has(fullLower, @"\bsocket|\bsw\b") ? "SW" : "BW");

                var vc = new CoreComp
                {
                    Type = CompType.Valve, Skey = defaultSkey,
                    End1 = V(c0.Origin), End2 = V(c1.Origin),
                    Bore1 = Bore(c0), Bore2 = Bore(c1), ElementId = e.Id.Value,
                    SpindleDirection = GetValveSpindleDirection(fi),
                    EndType1 = isFlanged ? "FL" : "BW",
                    EndType2 = isFlanged ? "FL" : "BW"
                };
                if (en != null && (en.Skey == "FLWN" || en.Skey == "FLSO" || (en.Description ?? "").StartsWith("FLANGE", StringComparison.OrdinalIgnoreCase)))
                {
                    en = en.Clone();
                    en.Skey = defaultSkey;
                    en.ItemCode = defaultSkey;
                    en.Description = $"{fam} {typ} {{ND}} NB";
                }
                ComponentNaming.Apply(vc, en, $"{fam} {typ} {{ND}} NB", defaultSkey, st);
                if (isFlanged && vc.Skey != null && vc.Skey.EndsWith("BW", StringComparison.OrdinalIgnoreCase))
                    vc.Skey = vc.Skey.Substring(0, vc.Skey.Length - 2) + "FL";
                return vc;
            }

            var fen = Overlay(doc, e, st.FindFamily(FamKey("PipeFitting", fam, typ)));
            if (fen != null && fen.Ignore) return null;
            if (fen == null || string.IsNullOrWhiteSpace(fen.Description)) noDesc.Add(fam + " : " + typ);

            if (IsOlet(fi, st))
            {
                var olet = BuildOlet(fi, cons, hostOf, res, tag, e);
                if (olet != null) ComponentNaming.Apply(olet, fen, "OLET {ND} NB", "WTBW", st);
                return olet;
            }

            var part = (fi.MEPModel as MechanicalFitting)?.PartType ?? PartType.Undefined;
            string partStr = part.ToString();
            bool nameFlange = fullLower.Contains("flange") || fullLower.Contains("wnrf") || fullLower.Contains("sorf")
                           || fullLower.Contains("weld neck") || fullLower.Contains("slip-on") || fullLower.Contains("slip on")
                           || fullLower.Contains("union") || fullLower.Contains("coupling");
            bool isFlangeFamily = partStr.IndexOf("Flange", StringComparison.OrdinalIgnoreCase) >= 0
                               || partStr.IndexOf("Union", StringComparison.OrdinalIgnoreCase) >= 0
                               || (nameFlange && !SkeyCatalog.IsInlineItemName(fullLower));
            if (fen != null && !string.IsNullOrWhiteSpace(fen.Kind))      // Kind chosen by hand wins
                isFlangeFamily = fen.Kind == "Flange" || fen.Kind == "Union" || fen.Kind == "Coupling";

            // CAP (end cap / plug): one-connector fitting that closes the pipe end
            bool isCapFam = part == PartType.Cap
                         || (fen != null && fen.Kind == "Cap")
                         || ((fen == null || string.IsNullOrWhiteSpace(fen.Kind)) && TextMatch.Has(fullLower, @"\b(end\s*)?cap\b|\bplug\b|\bbull\s*plug\b"));
            if (isCapFam) isFlangeFamily = false;

            CoreComp comp = null; string def = null, pre = null;
            string fSkey = fullLower.Contains("union") ? "UNSW" : fullLower.Contains("coupling") ? "COSW" : TextMatch.Has(fullLower, @"\bslip|\bsorf\b|\bso\b") ? "FLSO" : TextMatch.Has(fullLower, @"\bsocket|\bsw\b") ? "FLSW" : "FLWN";
            string flSk = fSkey.StartsWith("FL", StringComparison.Ordinal) ? fSkey : "FLWN";   // flange type detected from the family name
            if (isCapFam && cons.Count >= 1)
            {
                Vec3 p0 = V(cons[0].Origin), tip;
                if (cons.Count >= 2 && (V(cons[1].Origin) - p0).Length > 1.0) tip = V(cons[1].Origin);
                else
                {
                    double capLen = Math.Max(15.0, Math.Min(60.0, Bore(cons[0]) * 0.5));
                    Vec3 away = Dir(cons[0]) * -1.0;               // body lies behind the connector (connector Z points out of the part)
                    try
                    {
                        foreach (Connector r in cons[0].AllRefs)
                        {
                            var mc = r.Owner as Autodesk.Revit.DB.MEPCurve;
                            if (mc == null) continue;
                            Vec3 far = p0; double bestD = -1;
                            foreach (Connector pc in mc.ConnectorManager.Connectors)
                            {
                                var q = V(pc.Origin); double dd = (q - p0).Length;
                                if (dd > bestD) { bestD = dd; far = q; }
                            }
                            if (bestD > 1.0) { away = (p0 - far).Unit(); break; }
                        }
                    }
                    catch { }
                    tip = p0 + away * capLen;
                }
                string cEnd = TextMatch.Has(fullLower, @"thread|screw|\bnpt\b|\bsc\b") ? "SC" : TextMatch.Has(fullLower, @"socket|\bsw\b") ? "SW" : "BW";
                string cSk = (fen != null && !string.IsNullOrWhiteSpace(fen.Skey) && fen.Skey.StartsWith("CA", StringComparison.OrdinalIgnoreCase)) ? fen.Skey : "CA" + cEnd;
                comp = new CoreComp
                {
                    Type = CompType.Flange, Skey = cSk, Symbol = "CAP",
                    End1 = p0, End2 = tip,
                    Bore1 = Bore(cons[0]), Bore2 = Bore(cons[0]), ElementId = e.Id.Value,
                    EndType1 = cEnd, EndType2 = cEnd
                };
                def = "CAP {ND} NB"; pre = cSk;
            }
            else if (isFlangeFamily && cons.Count >= 2)
            {
                double b1 = Bore(cons[0]), b2 = Bore(cons[1]);
                double refBore = Math.Max(b1, b2);
                foreach (var c in cons)
                {
                    try
                    {
                        foreach (Connector r in c.AllRefs)
                        {
                            if (r.Owner == null || r.Owner.Id == e.Id) continue;
                            double rb = Bore(r);
                            if (rb > refBore) refBore = rb;
                        }
                    }
                    catch { }
                }
                if (refBore >= 15.0)
                {
                    if (b1 < 15.0 || Math.Abs(b1 - refBore) > 5.0) b1 = refBore;
                    if (b2 < 15.0 || Math.Abs(b2 - refBore) > 5.0) b2 = refBore;
                }
                comp = new CoreComp
                {
                    Type = CompType.Flange, Skey = fSkey,
                    End1 = V(cons[0].Origin), End2 = V(cons[1].Origin),
                    Bore1 = b1, Bore2 = b2, ElementId = e.Id.Value,
                    EndType1 = "FL", EndType2 = "BW"
                };
                def = flSk == "FLSO" ? st.FlangeDescEff().Replace("FLANGE, WN", "FLANGE, SO") : st.FlangeDescEff();
                pre = fSkey;
            }
            else if (isFlangeFamily && cons.Count == 1)
            {
                double nb = Bore(cons[0]);
                try
                {
                    foreach (Connector r in cons[0].AllRefs)
                    {
                        if (r.Owner != null && r.Owner.Id != e.Id)
                        {
                            double rb = Bore(r);
                            if (rb > nb) nb = rb;
                        }
                    }
                }
                catch { }
                double t = FlangeTool.Thickness(nb, st.FlangeRating);
                Vec3 p0 = V(cons[0].Origin);
                Vec3 d0 = Dir(cons[0]);
                comp = new CoreComp
                {
                    Type = CompType.Flange, Skey = flSk,
                    End1 = p0, End2 = p0 + d0 * t,
                    Bore1 = nb, Bore2 = nb, ElementId = e.Id.Value,
                    EndType1 = "FL", EndType2 = "BW"
                };
                def = flSk == "FLSO" ? st.FlangeDescEff().Replace("FLANGE, WN", "FLANGE, SO") : st.FlangeDescEff();
                pre = flSk;
            }
            else
            {
                switch (part)
                {
                    case PartType.Elbow: comp = BuildElbow(fi, cons, res, tag, e); def = "ELBOW {ANGLE} DEG {ND} NB"; pre = "ELBW"; break;
                    case PartType.Tee: comp = BuildTee(fi, cons, res, tag, e); def = "TEE {ND} NB"; pre = "TEBW"; break;
                    case PartType.Transition:
                        if (cons.Count >= 2) { comp = MakeReducer(fi, cons); def = "REDUCER CONCENTRIC {ND} NB"; pre = "RCBW"; }
                        break;
                    default:
                        if (cons.Count == 3)
                        {
                            comp = BuildTee(fi, cons, res, tag, e); def = "TEE {ND} NB"; pre = "TEBW";
                        }
                        else if (cons.Count >= 2)
                        {
                            double dot = Dir(cons[0]).Dot(Dir(cons[1]));
                            double len = (V(cons[0].Origin) - V(cons[1].Origin)).Length;
                            if (dot > -0.995) { comp = BuildElbow(fi, cons, res, tag, e); def = "ELBOW {ANGLE} DEG {ND} NB"; pre = "ELBW"; }
                            else if (Math.Abs(Bore(cons[0]) - Bore(cons[1])) > 0.5) { comp = MakeReducer(fi, cons); def = "REDUCER CONCENTRIC {ND} NB"; pre = "RCBW"; }
                            else if (len > 1.0 && len <= 85.0)
                            {
                                comp = new CoreComp
                                {
                                    Type = CompType.Flange, Skey = flSk,
                                    End1 = V(cons[0].Origin), End2 = V(cons[1].Origin),
                                    Bore1 = Bore(cons[0]), Bore2 = Bore(cons[1]), ElementId = e.Id.Value,
                                    EndType1 = "FL", EndType2 = "BW"
                                };
                                def = flSk == "FLSO" ? st.FlangeDescEff().Replace("FLANGE, WN", "FLANGE, SO") : st.FlangeDescEff();
                                pre = flSk;
                            }
                        }
                        break;
                }
            }
            if (comp == null)
            {
                if (part != PartType.Elbow && part != PartType.Tee)
                    Warn(res, tag + $": fitting type {part} is not supported", e);
                return null;
            }
            ComponentNaming.Apply(comp, fen, def, pre, st);
            if (comp.Type == CompType.Flange && pre == "FLSO")
            {
                comp.Skey = "FLSO";
                if (!string.IsNullOrEmpty(comp.ItemCode) && comp.ItemCode.StartsWith("FLWN", StringComparison.OrdinalIgnoreCase))
                    comp.ItemCode = "FLSO" + comp.ItemCode.Substring(4);
                if (!string.IsNullOrEmpty(comp.Description) && comp.Description.Contains("FLANGE, WN"))
                    comp.Description = comp.Description.Replace("FLANGE, WN", "FLANGE, SO");
            }
            else if (comp.Type == CompType.Flange && pre == "FLWN")
            {
                comp.Skey = "FLWN";
                if (!string.IsNullOrEmpty(comp.ItemCode) && comp.ItemCode.StartsWith("FLSO", StringComparison.OrdinalIgnoreCase))
                    comp.ItemCode = "FLWN" + comp.ItemCode.Substring(4);
                if (!string.IsNullOrEmpty(comp.Description) && comp.Description.Contains("FLANGE, SO"))
                    comp.Description = comp.Description.Replace("FLANGE, SO", "FLANGE, WN");
            }
            return comp;
        }

        static bool IsOlet(FamilyInstance fi, ProjectSettings st)
        {
            if (fi.Category == null || fi.Category.BuiltInCategory != BuiltInCategory.OST_PipeFitting) return false;
            var en = Overlay(fi.Document, fi, st.FindFamily(FamKey("PipeFitting", fi.Symbol?.Family?.Name ?? "", fi.Symbol?.Name ?? "")));
            if (en != null && string.Equals(en.Role, "Olet", StringComparison.OrdinalIgnoreCase)) return true;
            if (en != null && string.Equals(en.Role, "Tee", StringComparison.OrdinalIgnoreCase)) return false;
            string part = (fi.MEPModel as MechanicalFitting)?.PartType.ToString() ?? "";
            string fn = ((fi.Symbol?.Family?.Name ?? "") + " " + (fi.Symbol?.Name ?? "")).ToLowerInvariant();
            return part.IndexOf("Tap", StringComparison.OrdinalIgnoreCase) >= 0
                || part.IndexOf("Spud", StringComparison.OrdinalIgnoreCase) >= 0
                || fn.Contains("olet");
        }

        static Connector BranchConnector(FamilyInstance fi)
        {
            var cons = EndConnectors(fi);
            return cons.FirstOrDefault(c => c.IsConnected) ?? cons.FirstOrDefault();
        }

        static Pipe FindHost(FamilyInstance fi, Dictionary<long, Element> elems)
        {
            var br = BranchConnector(fi);
            if (br == null) return null;
            XYZ origin = (fi.Location as LocationPoint)?.Point ?? br.Origin;
            XYZ bdir = br.CoordinateSystem.BasisZ;
            Pipe best = null; double bestD = double.MaxValue;
            foreach (var el in elems.Values)
            {
                var p = el as Pipe;
                if (p == null) continue;
                var curve = (p.Location as LocationCurve)?.Curve;
                if (curve == null) continue;
                var dir = (curve.GetEndPoint(1) - curve.GetEndPoint(0)).Normalize();
                if (Math.Abs(dir.DotProduct(bdir)) > 0.99) continue;
                var ir = curve.Project(origin);
                if (ir == null) continue;
                double tol = Math.Max(p.Diameter, 0.5);
                if (ir.Distance < tol && ir.Distance < bestD) { bestD = ir.Distance; best = p; }
            }
            return best;
        }

        static CoreComp BuildOlet(FamilyInstance fi, List<Connector> cons, Dictionary<long, Pipe> hostOf,
                                  ExtractResult res, string tag, Element e)
        {
            if (cons.Count == 0) { Warn(res, tag + ": tap has no connector", e); return null; }
            Pipe host;
            if (!hostOf.TryGetValue(fi.Id.Value, out host)) { Warn(res, tag + ": no host pipe found for this tap (olet skipped)", e); return null; }
            var hc = EndConnectors(host);
            if (hc.Count < 2) { Warn(res, tag + ": host pipe has no connectors", e); return null; }

            Connector br = BranchConnector(fi);
            Vec3 h1 = V(hc[0].Origin), h2 = V(hc[1].Origin);
            Vec3 bp = V(br.Origin), bdir = Dir(br);
            var centre = Geometry.LineIntersect(bp, bdir, h1, (h2 - h1).Unit());
            if (centre == null) { Warn(res, tag + ": olet centre could not be computed", e); return null; }

            return new CoreComp
            {
                Type = CompType.Olet, Skey = "WTBW",
                End1 = centre.Value, End2 = bp, Centre = centre, Branch1 = bp,
                Bore1 = Bore(hc[0]), Bore2 = Bore(br), BranchBore = Bore(br),
                ElementId = fi.Id.Value, EndType1 = "BW", EndType2 = "BW"
            };
        }

        /// Pipe accessory that is a flange: the Kind set in Manager > Families wins, otherwise the name
        /// (a name that also describes a valve / strainer / trap ... is NOT a flange even if it says "flanged").
        static bool AccessoryIsFlange(FamilyEntry en, string fullLower)
        {
            if (en != null && !string.IsNullOrWhiteSpace(en.Kind))
                return string.Equals(en.Kind, "Flange", StringComparison.OrdinalIgnoreCase);
            return fullLower.Contains("flange") && !SkeyCatalog.IsInlineItemName(fullLower);
        }

        static bool IsSupport(FamilyInstance fi, ProjectSettings st, int connectorCount)
        {
            var en = Overlay(fi.Document, fi, st.FindFamily(FamKey("PipeAccessory", fi.Symbol?.Family?.Name ?? "", fi.Symbol?.Name ?? "")));
            if (en != null)
            {
                if (string.Equals(en.Role, "Valve", StringComparison.OrdinalIgnoreCase)) return false;
                if (string.Equals(en.Role, "Support", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(en.Kind, "Support", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return connectorCount == 0;
        }

        static XYZ SupportPoint(FamilyInstance fi)
        {
            var lp = fi.Location as LocationPoint;
            if (lp != null) return lp.Point;
            var lc = fi.Location as LocationCurve;
            if (lc != null) return lc.Curve.Evaluate(0.5, true);
            var bb = fi.get_BoundingBox(null);
            return bb != null ? (bb.Min + bb.Max) / 2.0 : XYZ.Zero;
        }

        static Pipe FindSupportHost(FamilyInstance fi, Dictionary<long, Element> elems, ProjectSettings st)
        {
            XYZ origin = SupportPoint(fi);
            string vfrStd = ParamText(fi.Document, fi, "VFR_StandardCode");
            string vfrLine = ParamText(fi.Document, fi, "VFR_LineNumber");
            bool isVfr = !string.IsNullOrWhiteSpace(vfrStd) || (fi.Symbol?.Family?.Name ?? "").StartsWith("VFR_", StringComparison.OrdinalIgnoreCase);
            double maxMm = isVfr ? Math.Max(st.SupportSearchMm, 850.0) : Math.Max(st.SupportSearchMm, 50.0);
            double maxFt = maxMm / 304.8;

            Pipe best = null;
            double bestScore = double.MaxValue;
            foreach (var el in elems.Values)
            {
                var p = el as Pipe;
                if (p == null) continue;
                var curve = (p.Location as LocationCurve)?.Curve;
                if (curve == null) continue;
                var ir = curve.Project(origin);
                if (ir == null || ir.Distance >= maxFt) continue;

                double score = ir.Distance;
                if (!string.IsNullOrWhiteSpace(vfrLine))
                {
                    string pLine = ParamText(fi.Document, p, st.LineNumberParam)
                                ?? p.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString() ?? "";
                    if (!string.IsNullOrWhiteSpace(pLine) && string.Equals(pLine.Trim(), vfrLine.Trim(), StringComparison.OrdinalIgnoreCase))
                        score *= 0.25; // Prefer exact line match when parallel pipes are close on a rack
                }
                if (score < bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        static (string skey, string symbol) ClassifySupportSkeyAndSymbol(string stdCode, string famAndType)
        {
            string u = (stdCode ?? "").Trim().ToUpperInvariant();
            string fn = (famAndType ?? "").ToUpperInvariant();
            if (u.StartsWith("AS") || u.StartsWith("AF") || fn.Contains("ANCHOR"))
                return ("SPAN", "ANCHOR");
            if (u.StartsWith("GS") || u.StartsWith("DS") || fn.Contains("GUIDE") || fn.Contains("STOP"))
                return ("SPGD", "GUIDE");
            if ((u.Length >= 2 && u[0] == 'S' && char.IsDigit(u[1])) || fn.Contains("SPRING"))
                return ("SPSP", "SPRING");
            if (u.StartsWith("HS") || u.StartsWith("RCH") || fn.Contains("HANGER") || fn.Contains("CLEVIS") || fn.Contains("ROD"))
                return ("SPHG", "HANGER");
            return ("SPRT", "REST");
        }

        static CoreComp BuildSupport(Document doc, FamilyInstance fi, Dictionary<long, Pipe> hostOf, ExtractResult res, string tag, Element e)
        {
            Pipe host;
            if (!hostOf.TryGetValue(fi.Id.Value, out host)) { Warn(res, tag + ": support is not near any pipe (skipped; raise the search radius in Settings)", e); return null; }
            var curve = (host.Location as LocationCurve)?.Curve;
            if (curve == null) return null;
            var ir = curve.Project(SupportPoint(fi));
            if (ir == null) return null;
            var hc = EndConnectors(host);
            double bore = hc.Count > 0 ? Bore(hc[0]) : 0;
            Vec3 pt = V(ir.XYZPoint);

            string vfrStd = ParamText(doc, fi, "VFR_StandardCode");
            string vfrTag = ParamText(doc, fi, "VFR_SupportTag") ?? ParamText(doc, fi, "Mark");
            string vfrSub = ParamText(doc, fi, "VFR_SubType");
            string famTyp = $"{fi.Symbol?.Family?.Name} {fi.Symbol?.Name}".Trim();

            if (string.IsNullOrWhiteSpace(vfrStd) && (fi.Symbol?.Family?.Name ?? "").StartsWith("VFR_", StringComparison.OrdinalIgnoreCase))
                vfrStd = (fi.Symbol.Family.Name).Substring(4);

            var (skey, symbol) = ClassifySupportSkeyAndSymbol(vfrStd, famTyp);

            var comp = new CoreComp
            {
                Type = CompType.Support,
                Skey = skey,
                Symbol = symbol,
                End1 = pt,
                End2 = pt,
                Bore1 = bore,
                Bore2 = bore,
                ElementId = fi.Id.Value,
                Material = "CS"
            };

            if (!string.IsNullOrWhiteSpace(vfrStd) || !string.IsNullOrWhiteSpace(vfrTag))
            {
                string cleanTag = !string.IsNullOrWhiteSpace(vfrTag) ? vfrTag.Trim() : $"VFR-{vfrStd}-{Math.Round(bore):0}";
                string subTxt = !string.IsNullOrWhiteSpace(vfrSub) ? $" (TYPE-{vfrSub})" : "";
                comp.SupportTag = cleanTag;
                comp.ItemCode = !string.IsNullOrWhiteSpace(vfrStd) ? $"STD-{vfrStd}" : cleanTag;
                comp.Description = !string.IsNullOrWhiteSpace(vfrStd)
                    ? $"PIPE SUPPORT, STD {vfrStd}{subTxt}, TAG: {cleanTag}"
                    : $"PIPE SUPPORT, TAG: {cleanTag}";
            }

            return comp;
        }

        static CoreComp MakeReducer(FamilyInstance fi, List<Connector> cons)
        {
            return new CoreComp
            {
                Type = CompType.Reducer, Skey = "RCBW",
                End1 = V(cons[0].Origin), End2 = V(cons[1].Origin),
                Bore1 = Bore(cons[0]), Bore2 = Bore(cons[1]), ElementId = fi.Id.Value,
                EndType1 = "BW", EndType2 = "BW"
            };
        }

        static CoreComp BuildElbow(FamilyInstance fi, List<Connector> c, ExtractResult res, string tag, Element e)
        {
            if (c.Count < 2) { Warn(res, tag + ": elbow must have two connectors", e); return null; }
            Vec3 p1 = V(c[0].Origin), p2 = V(c[1].Origin);
            Vec3 d1 = Dir(c[0]), d2 = Dir(c[1]);

            double dot = Math.Max(-1, Math.Min(1, d1.Dot(d2)));
            double between = Math.Acos(dot) * 180.0 / Math.PI;
            double bend = 180.0 - between;

            var centre = Geometry.LineIntersect(p1, d1, p2, d2);
            if (centre == null) { Warn(res, tag + ": elbow centre could not be computed (parallel connectors)", e); return null; }

            return new CoreComp
            {
                Type = CompType.Elbow, Skey = "ELBW",
                End1 = p1, End2 = p2, Bore1 = Bore(c[0]), Bore2 = Bore(c[1]),
                Centre = centre, AngleHundredths = (int)Math.Round(bend * 100),
                ElementId = fi.Id.Value, EndType1 = "BW", EndType2 = "BW"
            };
        }

        static CoreComp BuildTee(FamilyInstance fi, List<Connector> c, ExtractResult res, string tag, Element e)
        {
            if (c.Count != 3) { Warn(res, tag + $": tee/cross with {c.Count} connectors is not supported", e); return null; }

            int ra = 0, rb = 1; double best = double.MaxValue;
            for (int i = 0; i < 3; i++)
                for (int j = i + 1; j < 3; j++)
                {
                    double d = Dir(c[i]).Dot(Dir(c[j]));
                    if (d < best) { best = d; ra = i; rb = j; }
                }
            int br = 3 - ra - rb;

            Vec3 r1 = V(c[ra].Origin), r2 = V(c[rb].Origin), b = V(c[br].Origin);
            return new CoreComp
            {
                Type = CompType.Tee, Skey = "TEBW",
                End1 = r1, End2 = r2, Bore1 = Bore(c[ra]), Bore2 = Bore(c[rb]),
                Centre = Geometry.ProjectOnLine(r1, r2, b),
                Branch1 = b, BranchBore = Bore(c[br]),
                ElementId = fi.Id.Value, EndType1 = "BW", EndType2 = "BW"
            };
        }
    }
}