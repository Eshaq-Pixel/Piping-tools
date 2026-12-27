using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PipingIso.Core;

public static class PcfWriter
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string N(double v) => v.ToString("F2", Inv);
    static string P(Vec3 p) => $"{N(p.X)} {N(p.Y)} {N(p.Z)}";
    static string Clean(string s) => (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
    static bool Near(Vec3 a, Vec3 b, double tol = 3.5) => (a - b).Length <= tol;

    public static string Write(PipeLine line, string project = "PROJECT")
    {
        var sb = new StringBuilder();
        string spec = !string.IsNullOrWhiteSpace(line.Info?.PipeSpec) ? Clean(line.Info.PipeSpec) : "CS150";

        sb.AppendLine("ISOGEN-FILES ISOGEN.FLS");
        sb.AppendLine("UNITS-BORE MM");
        sb.AppendLine("UNITS-CO-ORDS MM");
        sb.AppendLine("UNITS-WEIGHT KGS");
        sb.AppendLine("UNITS-BOLT-DIA INCH");
        sb.AppendLine("UNITS-BOLT-LENGTH MM");
        sb.AppendLine($"PIPELINE-REFERENCE {Clean(line.Reference)}");
        sb.AppendLine($"    DATE-DMY {DateTime.Now.ToString("dd/MM/yy", Inv)}");
        sb.AppendLine($"    PROJECT-IDENTIFIER {Clean(project)}");
        sb.AppendLine($"    PIPING-SPEC {spec}");
        if (!string.IsNullOrWhiteSpace(line.Info?.FromNozzle))
            sb.AppendLine($"    ATTRIBUTE-FROM-NOZZLE {Clean(line.Info.FromNozzle)}");
        if (!string.IsNullOrWhiteSpace(line.Info?.ToNozzle))
            sb.AppendLine($"    ATTRIBUTE-TO-NOZZLE {Clean(line.Info.ToNozzle)}");

        var items = OrderAndOrientItems(line.Items);
        var gasketDone = new List<Vec3>();
        var waferBoltValveDone = new HashSet<Component>();

        int n = 0;
        foreach (var c in items)
        {
            n++;
            string mat = string.IsNullOrWhiteSpace(c.Material) ? "CS" : Clean(c.Material);
            string sch = !string.IsNullOrWhiteSpace(c.SchClass) ? Clean(c.SchClass) : (c.Type == CompType.Pipe ? "40" : "150");
            bool isCap = c.Type == CompType.Flange && ((c.Skey ?? "").StartsWith("CA", StringComparison.OrdinalIgnoreCase) || c.Symbol == "CAP");

            switch (c.Type)
            {
                case CompType.Pipe:
                    sb.AppendLine("PIPE");
                    Ends(sb, c);
                    break;

                case CompType.Elbow:
                    sb.AppendLine("ELBOW");
                    Ends(sb, c);
                    if (c.Centre is Vec3 ec) sb.AppendLine($"    CENTRE-POINT {P(ec)}");
                    sb.AppendLine($"    ANGLE {(c.AngleHundredths > 0 ? c.AngleHundredths : 9000)}");
                    break;

                case CompType.Tee:
                    sb.AppendLine("TEE");
                    Ends(sb, c);
                    if (c.Centre is Vec3 tc) sb.AppendLine($"    CENTRE-POINT {P(tc)}");
                    if (c.Branch1 is Vec3 bp) sb.AppendLine($"    BRANCH1-POINT {P(bp)} {N(c.BranchBore)}");
                    break;

                case CompType.Reducer:
                    sb.AppendLine("REDUCER-CONCENTRIC");
                    Ends(sb, c);
                    break;

                case CompType.Valve:
                {
                    string sk = (c.Skey ?? "").ToUpperInvariant();
                    string et = sk.EndsWith("SC") ? "SC" : sk.EndsWith("SW") ? "SW"
                              : (sk.EndsWith("FL") || items.Any(f => f.Type == CompType.Flange && (Near(f.End1, c.End1) || Near(f.End2, c.End1) || Near(f.End1, c.End2) || Near(f.End2, c.End2)))) ? "FL" : "BW";
                    sb.AppendLine("VALVE");
                    sb.AppendLine($"    END-POINT {P(c.End1)} {N(c.Bore1)} {et}");
                    sb.AppendLine($"    END-POINT {P(c.End2)} {N(c.Bore2)} {et}");
                    break;
                }

                case CompType.Flange:
                {
                    if (isCap)
                    {
                        sb.AppendLine("CAP");
                        Ends(sb, c);
                        break;
                    }
                    bool end1TouchValveOrFlange = items.Any(o => !ReferenceEquals(o, c) && (o.Type == CompType.Valve || o.Type == CompType.Flange)
                                                              && (Near(o.End1, c.End1) || Near(o.End2, c.End1)));
                    bool end2TouchValveOrFlange = items.Any(o => !ReferenceEquals(o, c) && (o.Type == CompType.Valve || o.Type == CompType.Flange)
                                                              && (Near(o.End1, c.End2) || Near(o.End2, c.End2)));

                    Vec3 flPt = c.End1, bwPt = c.End2;
                    double flBore = c.Bore1, bwBore = c.Bore2;
                    if (end2TouchValveOrFlange && !end1TouchValveOrFlange)
                    {
                        flPt = c.End2; bwPt = c.End1;
                        flBore = c.Bore2; bwBore = c.Bore1;
                    }

                    sb.AppendLine("FLANGE");
                    sb.AppendLine($"    END-POINT {P(flPt)} {N(flBore)} FL");
                    sb.AppendLine($"    END-POINT {P(bwPt)} {N(bwBore)} BW");
                    break;
                }

                case CompType.Support:
                    sb.AppendLine("SUPPORT");
                    sb.AppendLine($"    CO-ORDS {P(c.End1)} {N(c.Bore1)}");
                    break;

                case CompType.Olet:
                    sb.AppendLine("OLET");
                    if (c.Centre is Vec3 oc) sb.AppendLine($"    CENTRE-POINT {P(oc)}");
                    if (c.Branch1 is Vec3 ob) sb.AppendLine($"    BRANCH1-POINT {P(ob)} {N(c.BranchBore)}");
                    break;
            }

            string skey = c.Skey;
            if (c.Type == CompType.Flange && string.IsNullOrEmpty(skey)) skey = isCap ? "CABW" : "FLWN";

            if (!string.IsNullOrEmpty(skey)) sb.AppendLine($"    SKEY {skey}");
            if (!string.IsNullOrEmpty(c.ItemCode)) sb.AppendLine($"    ITEM-CODE {Clean(c.ItemCode)}");
            if (!string.IsNullOrEmpty(c.Description)) sb.AppendLine($"    ITEM-DESCRIPTION {Clean(c.Description)}");
            if (c.Type == CompType.Support && !string.IsNullOrWhiteSpace(c.SupportTag))
            {
                sb.AppendLine($"    TAG {Clean(c.SupportTag)}");
                sb.AppendLine($"    COMPONENT-ATTRIBUTE3 {Clean(c.SupportTag)}");
            }

            sb.AppendLine(c.Type == CompType.Support ? "    ERECTION-ITEM" : "    FABRICATION-ITEM");
            sb.AppendLine($"    PIPING-SPEC {spec}");
            sb.AppendLine($"    COMPONENT-ATTRIBUTE1 BOMCOLUMN_Material_{mat}");
            sb.AppendLine($"    COMPONENT-ATTRIBUTE2 BOMCOLUMN_SCHClass_{sch}");
            sb.AppendLine($"    MATERIAL-IDENTIFIER {mat}");

            if (c.Type == CompType.Valve)
            {
                string sp = string.IsNullOrWhiteSpace(c.SpindleDirection) ? "EAST" : c.SpindleDirection;
                sb.AppendLine($"    SPINDLE-DIRECTION {sp}");
                sb.AppendLine($"    DIRECTION {sp}");
            }

            sb.AppendLine($"    COMPONENT-IDENTIFIER {n}");
            sb.AppendLine($"    UNIQUE-COMPONENT-IDENTIFIER {c.ElementId}-{n}");

            if (c.Type == CompType.Flange && !isCap)
            {
                bool end2IsFl = items.Any(o => !ReferenceEquals(o, c) && (o.Type == CompType.Valve || o.Type == CompType.Flange)
                                            && (Near(o.End1, c.End2) || Near(o.End2, c.End2)));
                Vec3 facePt = end2IsFl ? c.End2 : c.End1;
                Vec3 weldPt = end2IsFl ? c.End1 : c.End2;

                if (!gasketDone.Any(gp => Near(gp, facePt, 5.0)))
                {
                    gasketDone.Add(facePt);
                    Vec3 dir = (facePt - weldPt).Unit();
                    Vec3 gPt2 = facePt + dir * 1.5;
                    int bolts = FlangeTool.Bolts(c.Bore1, "ASME150");
                    string ndStr = Math.Round(c.Bore1).ToString("0", Inv);

                    sb.AppendLine("GASKET");
                    sb.AppendLine($"    END-POINT {P(facePt)} {N(c.Bore1)}");
                    sb.AppendLine($"    END-POINT {P(gPt2)} {N(c.Bore1)}");
                    sb.AppendLine($"    ITEM-CODE {spec}-GASK-{ndStr}");
                    sb.AppendLine($"    ITEM-DESCRIPTION GASKET, RF, 150 LB, {ndStr} NB");
                    sb.AppendLine("    ERECTION-ITEM");
                    sb.AppendLine($"    PIPING-SPEC {spec}");
                    sb.AppendLine($"    COMPONENT-ATTRIBUTE1 BOMCOLUMN_Material_{mat}");
                    sb.AppendLine($"    COMPONENT-ATTRIBUTE2 BOMCOLUMN_SCHClass_150");

                    // اگر فلنج به شیر پروانه‌ای ویفری متصل باشد، فقط ۱ ست پیچ سراسری برای کل شیر ثبت می‌شود
                    var adjWaferValve = items.FirstOrDefault(v => v.Type == CompType.Valve && FlangeJoints.IsWaferValve(v)
                                                               && (Near(v.End1, facePt, 5.0) || Near(v.End2, facePt, 5.0)));
                    bool writeBolts = adjWaferValve == null || waferBoltValveDone.Add(adjWaferValve);
                    if (writeBolts)
                    {
                        sb.AppendLine("BOLT");
                        sb.AppendLine($"    CO-ORDS {P(facePt)} {N(c.Bore1)}");
                        sb.AppendLine("    BOLT-DIA 3/4");
                        sb.AppendLine($"    BOLT-ITEM-CODE {spec}-BOLT-{ndStr}");
                        sb.AppendLine($"    ITEM-DESCRIPTION BOLT SET, RF, 150 LB, STUD BOLT {ndStr} NB");
                        sb.AppendLine("    ERECTION-ITEM");
                        sb.AppendLine($"    BOLT-QUANTITY {bolts}");
                        sb.AppendLine(adjWaferValve != null ? "    BOLT-LENGTH 240.0" : "    BOLT-LENGTH 165.0");
                        sb.AppendLine($"    COMPONENT-ATTRIBUTE1 BOMCOLUMN_Material_{mat}");
                        sb.AppendLine($"    COMPONENT-ATTRIBUTE2 BOMCOLUMN_SCHClass_150");
                    }
                }
            }
        }
        return sb.ToString();
    }

    static List<Component> OrderAndOrientItems(List<Component> raw)
    {
        if (raw == null || raw.Count <= 1) return raw ?? new List<Component>();
        var list = raw.Select(x => x.Clone()).ToList();
        int n = list.Count;
        var used = new bool[n];
        var result = new List<Component>(n);

        int startIdx = 0;
        for (int i = 0; i < n; i++)
        {
            if (list[i].Type == CompType.Support) continue;
            bool e1Conn = list.Where((x, idx) => idx != i && x.Type != CompType.Support).Any(x => Near(x.End1, list[i].End1) || Near(x.End2, list[i].End1));
            bool e2Conn = list.Where((x, idx) => idx != i && x.Type != CompType.Support).Any(x => Near(x.End1, list[i].End2) || Near(x.End2, list[i].End2));
            if (!e1Conn || !e2Conn)
            {
                startIdx = i;
                if (e1Conn && !e2Conn && list[i].Type == CompType.Pipe)
                {
                    var tmp = list[i].End1; list[i].End1 = list[i].End2; list[i].End2 = tmp;
                }
                break;
            }
        }

        var queue = new Queue<int>();
        queue.Enqueue(startIdx);
        used[startIdx] = true;

        while (queue.Count > 0)
        {
            int currIdx = queue.Dequeue();
            var curr = list[currIdx];
            result.Add(curr);

            for (int j = 0; j < n; j++)
            {
                if (used[j] || list[j].Type == CompType.Support) continue;
                var next = list[j];
                if (Near(curr.End2, next.End1) || Near(curr.End1, next.End1))
                {
                    used[j] = true;
                    queue.Enqueue(j);
                }
                else if (Near(curr.End2, next.End2) || Near(curr.End1, next.End2))
                {
                    if (next.Type is CompType.Pipe or CompType.Elbow or CompType.Valve)
                    {
                        var tmpP = next.End1; next.End1 = next.End2; next.End2 = tmpP;
                        var tmpB = next.Bore1; next.Bore1 = next.Bore2; next.Bore2 = tmpB;
                    }
                    used[j] = true;
                    queue.Enqueue(j);
                }
            }
        }

        for (int i = 0; i < n; i++)
            if (!used[i]) result.Add(list[i]);

        return result;
    }

    static void Ends(StringBuilder sb, Component c)
    {
        sb.AppendLine($"    END-POINT {P(c.End1)} {N(c.Bore1)}");
        sb.AppendLine($"    END-POINT {P(c.End2)} {N(c.Bore2)}");
    }
}