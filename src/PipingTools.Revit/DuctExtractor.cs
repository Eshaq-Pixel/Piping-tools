using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using PipingIso.Core;
using CoreComp = PipingIso.Core.Component;

namespace PipingIso.Revit
{
    /// <summary>
    /// Extracts Revit HVAC & Industrial Duct Networks (Duct, FlexDuct, DuctFitting, DuctAccessory Dampers,
    /// Air Terminals/Diffusers, and DuctInsulation) with exact Circular, Rectangular (W×H), and Flat-Oval (W×H)
    /// cross-sections for 3D CFD Hydraulic Analysis and 3D FEA Structural/Thermal Stress Analysis.
    /// </summary>
    public static class DuctExtractor
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static double Mm(double ft) => UnitUtils.ConvertFromInternalUnits(ft, UnitTypeId.Millimeters);
        static Vec3 V(XYZ p) => new Vec3(Mm(p.X), Mm(p.Y), Mm(p.Z));

        static Vec3 Dir(Connector c)
        {
            try { return new Vec3(c.CoordinateSystem.BasisZ.X, c.CoordinateSystem.BasisZ.Y, c.CoordinateSystem.BasisZ.Z); }
            catch { return new Vec3(1, 0, 0); }
        }

        public static double SmacnaSheetThicknessMm(double maxDimMm)
        {
            if (maxDimMm <= 300) return 0.55;  // 26 Gauge
            if (maxDimMm <= 750) return 0.70;  // 24 Gauge
            if (maxDimMm <= 1350) return 0.85; // 22 Gauge
            if (maxDimMm <= 2100) return 1.00; // 20 Gauge
            if (maxDimMm <= 2400) return 1.31; // 18 Gauge
            return 1.61;                       // 16 Gauge
        }

        static (ConduitSectionShape shape, double wMm, double hMm, double dhMm) ReadConnectorSection(Connector c)
        {
            try
            {
                if (c.Shape == ConnectorProfileType.Rectangular)
                {
                    double w = Math.Max(25.0, Mm(c.Width));
                    double h = Math.Max(25.0, Mm(c.Height));
                    var (_, _, dh, _) = CoreComp.ComputeSectionMetrics(ConduitSectionShape.Rectangular, 0, w, h);
                    return (ConduitSectionShape.Rectangular, w, h, dh);
                }
                if (c.Shape == ConnectorProfileType.Oval)
                {
                    double w = Math.Max(25.0, Mm(c.Width));
                    double h = Math.Max(25.0, Mm(c.Height));
                    var (_, _, dh, _) = CoreComp.ComputeSectionMetrics(ConduitSectionShape.Oval, 0, w, h);
                    return (ConduitSectionShape.Oval, w, h, dh);
                }
                double d = c.Radius > 0 ? Math.Max(25.0, Mm(c.Radius * 2.0)) : Math.Max(25.0, Mm(Math.Max(c.Width, c.Height)));
                return (ConduitSectionShape.Circular, d, d, d);
            }
            catch
            {
                return (ConduitSectionShape.Circular, 250.0, 250.0, 250.0);
            }
        }

        static List<Connector> HvacEndConnectors(Element e)
        {
            ConnectorManager cm = null;
            if (e is MEPCurve mc) cm = mc.ConnectorManager;
            else if (e is FamilyInstance fi) cm = fi.MEPModel?.ConnectorManager;
            var list = new List<Connector>();
            if (cm == null) return list;
            foreach (Connector c in cm.Connectors)
            {
                if (c.Domain == Domain.DomainHvac && (c.ConnectorType == ConnectorType.End || c.ConnectorType == ConnectorType.Curve))
                    list.Add(c);
            }
            return list;
        }

        static (long, long, long) CellOf(Vec3 p) =>
            ((long)Math.Floor(p.X / 35.0), (long)Math.Floor(p.Y / 35.0), (long)Math.Floor(p.Z / 35.0));

        public static List<PipeLine> ExtractDuctLines(Document doc, ProjectSettings st = null, ICollection<ElementId> filterIds = null)
        {
            var result = new List<PipeLine>();
            if (doc == null) return result;

            HashSet<long> allowed = filterIds != null && filterIds.Count > 0
                ? new HashSet<long>(filterIds.Select(id => id.Value))
                : null;

            var elems = new Dictionary<long, Element>();
            foreach (Element e in new FilteredElementCollector(doc).OfClass(typeof(Duct)))
                if (allowed == null || allowed.Contains(e.Id.Value)) elems[e.Id.Value] = e;
            foreach (Element e in new FilteredElementCollector(doc).OfClass(typeof(FlexDuct)))
                if (allowed == null || allowed.Contains(e.Id.Value)) elems[e.Id.Value] = e;

            foreach (var bic in new[] { BuiltInCategory.OST_DuctFitting, BuiltInCategory.OST_DuctAccessory, BuiltInCategory.OST_DuctTerminal })
            {
                foreach (Element e in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType())
                {
                    if (allowed == null || allowed.Contains(e.Id.Value))
                        elems[e.Id.Value] = e;
                }
            }

            if (elems.Count == 0) return result;

            var parent = elems.Keys.ToDictionary(k => k, k => k);
            long Find(long x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(long a, long b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }

            foreach (var kv in elems)
            {
                foreach (var c in HvacEndConnectors(kv.Value))
                {
                    foreach (Connector r in c.AllRefs)
                    {
                        if (r.Owner == null) continue;
                        long oid = r.Owner.Id.Value;
                        if (oid != kv.Key && elems.ContainsKey(oid)) Union(kv.Key, oid);
                    }
                }
            }

            // Spatial endpoint snap (35mm) for slightly disconnected duct fittings
            var allEnds = new List<(long id, Vec3 pt)>();
            foreach (var kv in elems)
                foreach (var c in HvacEndConnectors(kv.Value))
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
                                if (j > i && allEnds[i].id != allEnds[j].id && (allEnds[i].pt - allEnds[j].pt).Length < 35.0)
                                    Union(allEnds[i].id, allEnds[j].id);
                        }
            }

            // Link Duct Takeoff / Tap fittings onto host Duct centerline
            var tapHosts = new Dictionary<long, Duct>();
            foreach (var kv in elems)
            {
                var fi = kv.Value as FamilyInstance;
                if (fi == null || fi.Category?.BuiltInCategory != BuiltInCategory.OST_DuctFitting) continue;
                var part = (fi.MEPModel as MechanicalFitting)?.PartType ?? PartType.Undefined;
                var cons = HvacEndConnectors(fi);
                if (part.ToString().IndexOf("Tap", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    part.ToString().IndexOf("Spud", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cons.Count == 1)
                {
                    if (part == PartType.Cap) continue;
                    XYZ org = (fi.Location as LocationPoint)?.Point ?? (cons.Count > 0 ? cons[0].Origin : null);
                    if (org == null) continue;
                    Duct bestHost = null;
                    double bestDist = double.MaxValue;
                    foreach (var cand in elems.Values.OfType<Duct>())
                    {
                        var curve = (cand.Location as LocationCurve)?.Curve;
                        if (curve == null) continue;
                        var ir = curve.Project(org);
                        if (ir == null) continue;
                        double tolFt = 2.0; // up to ~600mm half-width of large rectangular trunk duct
                        if (ir.Distance < tolFt && ir.Distance < bestDist)
                        {
                            bestDist = ir.Distance;
                            bestHost = cand;
                        }
                    }
                    if (bestHost != null)
                    {
                        tapHosts[kv.Key] = bestHost;
                        Union(kv.Key, bestHost.Id.Value);
                    }
                }
            }

            int seq = 0;
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var grp in elems.Keys.GroupBy(Find).OrderBy(g => g.Min()))
            {
                var line = new PipeLine { IsDuct = true };
                string sysName = null;
                string sysType = null;
                double maxInsulMm = 0.0;

                foreach (long id in grp)
                {
                    Element e = elems[id];
                    if (string.IsNullOrWhiteSpace(sysName))
                    {
                        sysName = (st != null ? RevitExtractor.ParamText(doc, e, st.LineNumberParam) : null)
                               ?? e.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString();
                    }
                    if (string.IsNullOrWhiteSpace(sysType))
                    {
                        sysType = e.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsValueString()
                               ?? e.get_Parameter(BuiltInParameter.RBS_SYSTEM_CLASSIFICATION_PARAM)?.AsString();
                    }

                    try
                    {
                        var insIds = InsulationLiningBase.GetInsulationIds(doc, e.Id);
                        if (insIds != null)
                        {
                            foreach (var iid in insIds)
                            {
                                if (doc.GetElement(iid) is InsulationLiningBase ins)
                                    maxInsulMm = Math.Max(maxInsulMm, Mm(ins.Thickness));
                            }
                        }
                    }
                    catch { }

                    var comp = BuildDuctComponent(e, tapHosts);
                    if (comp != null) line.Items.Add(comp);
                }

                if (line.Items.Count == 0) continue;

                // Determine dominant cross-section weighted by duct segment length
                var dominant = line.Items
                    .OrderByDescending(c => (c.Type == CompType.Pipe ? 3.0 : 1.0) * Math.Max(100.0, (c.End2 - c.End1).Length))
                    .First();
                line.DominantShape = dominant.Shape;
                line.DominantWidthMm = dominant.Width1;
                line.DominantHeightMm = dominant.Height1;

                seq++;
                string rawSys = string.IsNullOrWhiteSpace(sysName) ? $"HVAC-SYS-{seq:00}" : sysName.Trim();
                string sizeBadge = dominant.Shape == ConduitSectionShape.Rectangular
                    ? $"{Math.Round(dominant.Width1):0}x{Math.Round(dominant.Height1):0}"
                    : dominant.Shape == ConduitSectionShape.Oval
                        ? $"OVAL-{Math.Round(dominant.Width1):0}x{Math.Round(dominant.Height1):0}"
                        : $"Ø{Math.Round(dominant.Bore1):0}";

                string baseRef = $"[DUCT] {rawSys} ({sizeBadge})";
                string uniqueRef = baseRef;
                int dup = 2;
                while (!usedNames.Add(uniqueRef))
                    uniqueRef = $"[DUCT] {rawSys}-{dup++} ({sizeBadge})";

                line.Reference = uniqueRef;
                line.Info = new LineInfo
                {
                    Name = uniqueRef,
                    Service = string.IsNullOrWhiteSpace(sysType) ? "HVAC AIR" : sysType.Trim(),
                    PipeSpec = "SMACNA-GALV",
                    Pressure = "0.01", // 1000 Pa (0.01 bar) default HVAC static class
                    Temperature = "20",
                    InsulationThk = maxInsulMm > 0.5 ? Math.Round(maxInsulMm).ToString("0", Inv) : "0"
                };

                result.Add(line);
            }

            return result.OrderBy(l => l.Reference, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static CoreComp BuildDuctComponent(Element e, Dictionary<long, Duct> tapHosts)
        {
            var cons = HvacEndConnectors(e).Where(c => c.ConnectorType == ConnectorType.End).ToList();
            if (cons.Count == 0) cons = HvacEndConnectors(e);

            if (e is Duct || e is FlexDuct)
            {
                if (cons.Count < 2) return null;
                var s0 = ReadConnectorSection(cons[0]);
                var s1 = ReadConnectorSection(cons[1]);
                bool isFlex = e is FlexDuct;
                string typeName = e.Name ?? (isFlex ? "FLEX DUCT" : "DUCT");
                double maxDim = Math.Max(Math.Max(s0.wMm, s0.hMm), s0.dhMm);
                string dimTxt = s0.shape == ConduitSectionShape.Circular
                    ? $"Ø{Math.Round(s0.dhMm):0}"
                    : $"{Math.Round(s0.wMm):0}x{Math.Round(s0.hMm):0}";

                return new CoreComp
                {
                    Type = CompType.Pipe,
                    IsDuct = true,
                    Shape = s0.shape,
                    Skey = isFlex ? "FLXD" : "DUCT",
                    End1 = V(cons[0].Origin),
                    End2 = V(cons[1].Origin),
                    Bore1 = s0.dhMm,
                    Bore2 = s1.dhMm,
                    Width1 = s0.wMm,
                    Height1 = s0.hMm,
                    Width2 = s1.wMm,
                    Height2 = s1.hMm,
                    WallThicknessMm = SmacnaSheetThicknessMm(maxDim),
                    Description = $"{(isFlex ? "FLEX DUCT" : "DUCT")} {typeName} {dimTxt}",
                    Material = "GALV",
                    ElementId = e.Id.Value
                };
            }

            var fi = e as FamilyInstance;
            if (fi == null) return null;
            var bic = fi.Category?.BuiltInCategory;
            string fam = fi.Symbol?.Family?.Name ?? "";
            string typ = fi.Symbol?.Name ?? "";
            string fullLower = $"{fam} {typ}".ToLowerInvariant();

            // Air Terminal (Diffuser / Grille): expose as short open discharge/return terminal so Kirchhoff Multi-Outlet sees every diffuser!
            if (bic == BuiltInCategory.OST_DuctTerminal)
            {
                if (cons.Count < 1) return null;
                var s0 = ReadConnectorSection(cons[0]);
                Vec3 p0 = V(cons[0].Origin);
                Vec3 away = Dir(cons[0]) * -1.0;
                if (away.Length < 1e-3) away = new Vec3(0, 0, -1);
                return new CoreComp
                {
                    Type = CompType.Flange,
                    IsDuct = true,
                    Shape = s0.shape,
                    Skey = "TERM",
                    Symbol = "TERMINAL",
                    End1 = p0,
                    End2 = p0 + away.Unit() * 85.0,
                    Bore1 = s0.dhMm,
                    Bore2 = s0.dhMm,
                    Width1 = s0.wMm,
                    Height1 = s0.hMm,
                    Width2 = s0.wMm,
                    Height2 = s0.hMm,
                    WallThicknessMm = SmacnaSheetThicknessMm(Math.Max(s0.wMm, s0.hMm)),
                    Description = $"AIR TERMINAL ({fam} {typ})".Trim(),
                    Material = "GALV",
                    ElementId = e.Id.Value
                };
            }

            // Duct Accessory (Volume Damper, Fire Damper, Smoke Damper, Sound Attenuator)
            if (bic == BuiltInCategory.OST_DuctAccessory)
            {
                if (cons.Count < 2) return null;
                var s0 = ReadConnectorSection(cons[0]);
                var s1 = ReadConnectorSection(cons[1]);
                return new CoreComp
                {
                    Type = CompType.Valve,
                    IsDuct = true,
                    Shape = s0.shape,
                    Skey = fullLower.Contains("fire") ? "FDMP" : "VDMP",
                    End1 = V(cons[0].Origin),
                    End2 = V(cons[1].Origin),
                    Bore1 = s0.dhMm,
                    Bore2 = s1.dhMm,
                    Width1 = s0.wMm,
                    Height1 = s0.hMm,
                    Width2 = s1.wMm,
                    Height2 = s1.hMm,
                    WallThicknessMm = SmacnaSheetThicknessMm(Math.Max(s0.wMm, s0.hMm)),
                    Description = $"DAMPER ({fam} {typ})".Trim(),
                    Material = "GALV",
                    ElementId = e.Id.Value
                };
            }

            // Duct Fitting (Elbow, Tee/Wye, Transition, Tap/Takeoff, End Cap)
            var part = (fi.MEPModel as MechanicalFitting)?.PartType ?? PartType.Undefined;
            bool isCap = part == PartType.Cap || TextMatch.Has(fullLower, @"\b(end\s*)?cap\b");
            if (isCap && cons.Count >= 1)
            {
                var s0 = ReadConnectorSection(cons[0]);
                Vec3 p0 = V(cons[0].Origin);
                Vec3 tip = cons.Count >= 2 && (V(cons[1].Origin) - p0).Length > 1.0
                    ? V(cons[1].Origin)
                    : p0 + (Dir(cons[0]) * -40.0);
                return new CoreComp
                {
                    Type = CompType.Flange,
                    IsDuct = true,
                    Shape = s0.shape,
                    Skey = "CABW",
                    Symbol = "CAP",
                    End1 = p0,
                    End2 = tip,
                    Bore1 = s0.dhMm,
                    Bore2 = s0.dhMm,
                    Width1 = s0.wMm,
                    Height1 = s0.hMm,
                    Width2 = s0.wMm,
                    Height2 = s0.hMm,
                    WallThicknessMm = SmacnaSheetThicknessMm(Math.Max(s0.wMm, s0.hMm)),
                    Description = $"DUCT END CAP",
                    Material = "GALV",
                    ElementId = e.Id.Value
                };
            }

            if (tapHosts.TryGetValue(fi.Id.Value, out Duct hostDuct) && cons.Count >= 1)
            {
                var hc = HvacEndConnectors(hostDuct);
                if (hc.Count >= 2)
                {
                    var hs = ReadConnectorSection(hc[0]);
                    var bs = ReadConnectorSection(cons[0]);
                    Vec3 h1 = V(hc[0].Origin), h2 = V(hc[1].Origin);
                    Vec3 bp = V(cons[0].Origin);
                    Vec3 centre = Geometry.ProjectOnLine(h1, h2, bp);
                    return new CoreComp
                    {
                        Type = CompType.Olet,
                        IsDuct = true,
                        Shape = bs.shape,
                        Skey = "DTAP",
                        End1 = centre,
                        End2 = bp,
                        Centre = centre,
                        Branch1 = bp,
                        Bore1 = hs.dhMm,
                        Bore2 = bs.dhMm,
                        BranchBore = bs.dhMm,
                        Width1 = bs.wMm,
                        Height1 = bs.hMm,
                        Width2 = bs.wMm,
                        Height2 = bs.hMm,
                        BranchWidth = bs.wMm,
                        BranchHeight = bs.hMm,
                        WallThicknessMm = SmacnaSheetThicknessMm(Math.Max(bs.wMm, bs.hMm)),
                        Description = $"DUCT TAKEOFF TAP",
                        Material = "GALV",
                        ElementId = e.Id.Value
                    };
                }
            }

            if (cons.Count >= 3)
            {
                int ra = 0, rb = 1;
                double best = double.MaxValue;
                for (int i = 0; i < 3; i++)
                    for (int j = i + 1; j < 3; j++)
                    {
                        double d = Dir(cons[i]).Dot(Dir(cons[j]));
                        if (d < best) { best = d; ra = i; rb = j; }
                    }
                int br = 3 - ra - rb;
                var sA = ReadConnectorSection(cons[ra]);
                var sB = ReadConnectorSection(cons[rb]);
                var sBr = ReadConnectorSection(cons[br]);
                Vec3 r1 = V(cons[ra].Origin), r2 = V(cons[rb].Origin), bPt = V(cons[br].Origin);
                return new CoreComp
                {
                    Type = CompType.Tee,
                    IsDuct = true,
                    Shape = sA.shape,
                    Skey = "DTEE",
                    End1 = r1,
                    End2 = r2,
                    Centre = Geometry.ProjectOnLine(r1, r2, bPt),
                    Branch1 = bPt,
                    Bore1 = sA.dhMm,
                    Bore2 = sB.dhMm,
                    BranchBore = sBr.dhMm,
                    Width1 = sA.wMm,
                    Height1 = sA.hMm,
                    Width2 = sB.wMm,
                    Height2 = sB.hMm,
                    BranchWidth = sBr.wMm,
                    BranchHeight = sBr.hMm,
                    WallThicknessMm = SmacnaSheetThicknessMm(Math.Max(sA.wMm, sA.hMm)),
                    Description = $"DUCT TEE / WYE ({fam})",
                    Material = "GALV",
                    ElementId = e.Id.Value
                };
            }

            if (cons.Count >= 2)
            {
                var s0 = ReadConnectorSection(cons[0]);
                var s1 = ReadConnectorSection(cons[1]);
                Vec3 p1 = V(cons[0].Origin), p2 = V(cons[1].Origin);
                Vec3 d1 = Dir(cons[0]), d2 = Dir(cons[1]);
                double dot = Math.Max(-1.0, Math.Min(1.0, d1.Dot(d2)));

                if (part == PartType.Elbow || dot > -0.985)
                {
                    double between = Math.Acos(dot) * 180.0 / Math.PI;
                    double bend = Math.Max(15.0, 180.0 - between);
                    var centre = Geometry.LineIntersect(p1, d1, p2, d2) ?? (p1 + p2) * 0.5;
                    bool mitered = fullLower.Contains("miter");
                    return new CoreComp
                    {
                        Type = CompType.Elbow,
                        IsDuct = true,
                        Shape = s0.shape,
                        Skey = mitered ? "ELMT" : "ELRD",
                        End1 = p1,
                        End2 = p2,
                        Centre = centre,
                        AngleHundredths = (int)Math.Round(bend * 100),
                        Bore1 = s0.dhMm,
                        Bore2 = s1.dhMm,
                        Width1 = s0.wMm,
                        Height1 = s0.hMm,
                        Width2 = s1.wMm,
                        Height2 = s1.hMm,
                        WallThicknessMm = SmacnaSheetThicknessMm(Math.Max(s0.wMm, s0.hMm)),
                        Description = $"DUCT ELBOW {Math.Round(bend):0}° ({(mitered ? "MITERED" : "RADIUS")})",
                        Material = "GALV",
                        ElementId = e.Id.Value
                    };
                }

                // Transition (Rectangular-to-Rectangular, Rectangular-to-Round, or Round Reducer)
                return new CoreComp
                {
                    Type = CompType.Reducer,
                    IsDuct = true,
                    Shape = s0.shape != ConduitSectionShape.Circular ? s0.shape : s1.shape,
                    Skey = "DTRN",
                    End1 = p1,
                    End2 = p2,
                    Bore1 = s0.dhMm,
                    Bore2 = s1.dhMm,
                    Width1 = s0.wMm,
                    Height1 = s0.hMm,
                    Width2 = s1.wMm,
                    Height2 = s1.hMm,
                    WallThicknessMm = SmacnaSheetThicknessMm(Math.Max(Math.Max(s0.wMm, s0.hMm), Math.Max(s1.wMm, s1.hMm))),
                    Description = $"DUCT TRANSITION ({fam})",
                    Material = "GALV",
                    ElementId = e.Id.Value
                };
            }

            return null;
        }
    }
}
