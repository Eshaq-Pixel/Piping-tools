using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Aveva.Pdms.Utilities.CommandLine;
using PdmsPipingPlan.Core.Models;
using PdmsPipingPlan.UI;

namespace PdmsPipingPlan.Pdms
{
    /// <summary>
    /// Live AVEVA PDMS 12.1 SP4 bridge supporting BOTH DESIGN (3D database extraction)
    /// and DRAFT (native DRWG/SHEE/VIEW/LAYE/TEXP macro execution) via PMLNet Command API.
    /// </summary>
    public class PdmsPlanBridge : IPdmsPlanHostBridge
    {
        private bool _isDraft;

        public string HostName
        {
            get { return _isDraft ? "AVEVA PDMS 12.1 SP4 (DRAFT)" : "AVEVA PDMS 12.1 SP4 (DESIGN)"; }
        }

        public bool IsConnected { get { return true; } }
        public bool IsDraftModule { get { return _isDraft; } }

        public PdmsPlanBridge()
        {
            DetectModule();
        }

        private void DetectModule()
        {
            try
            {
                string outFile = Path.Combine(Path.GetTempPath(), "pdms_pp_mod.txt");
                string macFile = Path.Combine(Path.GetTempPath(), "pdms_pp_mod.mac");
                string outPath = outFile.Replace("\\", "/");
                string mac =
                    "ONERROR CONTINUE\r\n" +
                    "!mod = ''\r\n" +
                    "var !mod MODULE\r\n" +
                    "handle any\r\n" +
                    "  !mod = 'DESIGN'\r\n" +
                    "endhandle\r\n" +
                    "!f = object FILE('" + outPath + "')\r\n" +
                    "!f.open('WRITE')\r\n" +
                    "!f.writeRecord(!mod)\r\n" +
                    "!f.close()\r\n";
                if (File.Exists(outFile)) File.Delete(outFile);
                RunMacroFile(macFile, mac);
                if (File.Exists(outFile))
                {
                    string txt = File.ReadAllText(outFile).Trim().ToUpperInvariant();
                    _isDraft = txt.Contains("DRAFT");
                }
            }
            catch
            {
                _isDraft = false;
            }
        }

        public List<string> GetAvailableZones()
        {
            var zones = new List<string>();
            try
            {
                string outFile = Path.Combine(Path.GetTempPath(), "pdms_pp_zones.txt");
                string macFile = Path.Combine(Path.GetTempPath(), "pdms_pp_zones.mac");
                string outPath = outFile.Replace("\\", "/");
                string mac =
                    "ONERROR CONTINUE\r\n" +
                    "var !zs collect all ZONE\r\n" +
                    "handle any\r\n" +
                    "  !zs = object ARRAY()\r\n" +
                    "endhandle\r\n" +
                    "!f = object FILE('" + outPath + "')\r\n" +
                    "!f.open('WRITE')\r\n" +
                    "do !z values !zs\r\n" +
                    "  !nm = ''\r\n" +
                    "  !nm = !z.dbref().name\r\n" +
                    "  handle any\r\n" +
                    "    !nm = !z\r\n" +
                    "  endhandle\r\n" +
                    "  !f.writeRecord(!nm)\r\n" +
                    "enddo\r\n" +
                    "!f.close()\r\n";

                if (File.Exists(outFile)) File.Delete(outFile);
                RunMacroFile(macFile, mac);
                if (File.Exists(outFile))
                {
                    foreach (string line in File.ReadAllLines(outFile))
                    {
                        string s = (line ?? "").Trim();
                        if (!string.IsNullOrEmpty(s) && !zones.Contains(s))
                            zones.Add(s);
                    }
                }
            }
            catch
            {
            }
            return zones;
        }

        public PlantModelData ExtractModelFromPdms(IList<string> selectedZones, bool fromCurrentElementOnly, out string statusMessage)
        {
            var data = new PlantModelData { SourceDescription = "Live AVEVA PDMS 12.1 SP4 Extraction" };
            string outFile = Path.Combine(Path.GetTempPath(), "pdms_pp_extract.tsv");
            string macFile = Path.Combine(Path.GetTempPath(), "pdms_pp_extract.mac");
            string outPath = outFile.Replace("\\", "/");

            try
            {
                var mac = new StringBuilder(8192);
                mac.AppendLine("ONERROR CONTINUE");
                mac.AppendLine("!origCe = !!CE");
                mac.AppendFormat("!f = object FILE('{0}')\r\n", outPath);
                mac.AppendLine("!f.open('WRITE')");

                var scopes = new List<string>();
                if (fromCurrentElementOnly || selectedZones == null || selectedZones.Count == 0)
                {
                    scopes.Add("CE");
                    data.IncludedZones.Add("CE");
                }
                else
                {
                    foreach (string z in selectedZones)
                    {
                        string zn = z.StartsWith("/") ? z : ("/" + z);
                        scopes.Add(zn);
                        data.IncludedZones.Add(zn);
                    }
                }

                foreach (string scope in scopes)
                {
                    string forClause = (scope == "CE") ? "for CE" : ("for " + scope);

                    // 1. Extract Branches & Piping Components (Pipes, Elbows, Tees, Reducers, Flanges, Valves, Inst, ATTA)
                    mac.AppendFormat("var !brans collect all BRAN {0}\r\n", forClause);
                    mac.AppendLine("handle any\r\n  !brans = object ARRAY()\r\nendhandle");
                    mac.AppendLine("do !bRef values !brans");
                    mac.AppendLine("  $!bRef");
                    mac.AppendLine("  handle any\r\n    skip\r\n  endhandle");
                    mac.AppendLine("  !bName = !!CE.NAME");
                    mac.AppendLine("  !pName = ''\r\n  !pName = !!CE.OWNER.NAME\r\n  handle any\r\n    !pName = !bName\r\n  endhandle");
                    mac.AppendLine("  !spec = ''\r\n  !spec = !!CE.PSPE.NAME\r\n  handle any\r\n    !spec = ''\r\n  endhandle");
                    mac.AppendLine("  !hbor = ''\r\n  !hbor = !!CE.HBOR.STRING()\r\n  handle any\r\n    !hbor = '100'\r\n  endhandle");
                    mac.AppendLine("  !hpos = ''\r\n  !hpos = !!CE.HPOS.WRT(WORLD).STRING()\r\n  handle any\r\n    !hpos = ''\r\n  endhandle");
                    mac.AppendLine("  !tpos = ''\r\n  !tpos = !!CE.TPOS.WRT(WORLD).STRING()\r\n  handle any\r\n    !tpos = ''\r\n  endhandle");
                    mac.AppendLine("  !insu = ''\r\n  !insu = !!CE.ISPE.NAME\r\n  handle any\r\n    !insu = ''\r\n  endhandle");
                    mac.AppendLine("  !f.writeRecord('BRAN|' & !pName & '|' & !bName & '|' & !spec & '|' & !hbor & '|' & !hpos & '|' & !tpos & '|' & !insu)");
                    mac.AppendLine("  var !mems collect all (ELBO BEND TEE OLET REDU FLAN VALV INST ATTA CAP PCOM) for CE");
                    mac.AppendLine("  handle any\r\n    !mems = object ARRAY()\r\n  endhandle");
                    mac.AppendLine("  do !mRef values !mems");
                    mac.AppendLine("    $!mRef");
                    mac.AppendLine("    handle any\r\n      skip\r\n    endhandle");
                    mac.AppendLine("    !mt = !!CE.TYPE");
                    mac.AppendLine("    !mn = !!CE.NAME");
                    mac.AppendLine("    !mp = ''\r\n    !mp = !!CE.POS.WRT(WORLD).STRING()\r\n    handle any\r\n      !mp = ''\r\n    endhandle");
                    mac.AppendLine("    !mb = ''\r\n    !mb = !!CE.ABORE.STRING()\r\n    handle any\r\n      !mb = !hbor\r\n    endhandle");
                    mac.AppendLine("    !mst = ''\r\n    !mst = !!CE.STEX\r\n    handle any\r\n      !mst = ''\r\n    endhandle");
                    mac.AppendLine("    !md = ''\r\n    !md = !!CE.SPREF.NAME\r\n    handle any\r\n      !md = ''\r\n    endhandle");
                    mac.AppendLine("    !f.writeRecord('COMP|' & !pName & '|' & !mt & '|' & !mn & '|' & !mp & '|' & !mb & '|' & !mst & '|' & !md)");
                    mac.AppendLine("  enddo");
                    mac.AppendLine("enddo");

                    // 2. Extract Equipment & Nozzles
                    mac.AppendFormat("var !eqs collect all EQUI {0}\r\n", forClause);
                    mac.AppendLine("handle any\r\n  !eqs = object ARRAY()\r\nendhandle");
                    mac.AppendLine("do !eRef values !eqs");
                    mac.AppendLine("  $!eRef");
                    mac.AppendLine("  handle any\r\n    skip\r\n  endhandle");
                    mac.AppendLine("  !en = !!CE.NAME");
                    mac.AppendLine("  !ed = ''\r\n  !ed = !!CE.DESC\r\n  handle any\r\n    !ed = ''\r\n  endhandle");
                    mac.AppendLine("  !ep = ''\r\n  !ep = !!CE.POS.WRT(WORLD).STRING()\r\n  handle any\r\n    !ep = ''\r\n  endhandle");
                    mac.AppendLine("  !wv = ''\r\n  !wv = !!CE.WVOL.STRING()\r\n  handle any\r\n    !wv = ''\r\n  endhandle");
                    mac.AppendLine("  !f.writeRecord('EQUI|' & !en & '|' & !ed & '|' & !ep & '|' & !wv)");
                    mac.AppendLine("  var !nzs collect all NOZZ for CE");
                    mac.AppendLine("  handle any\r\n    !nzs = object ARRAY()\r\n  endhandle");
                    mac.AppendLine("  do !nRef values !nzs");
                    mac.AppendLine("    $!nRef");
                    mac.AppendLine("    handle any\r\n      skip\r\n    endhandle");
                    mac.AppendLine("    !nn = !!CE.NAME");
                    mac.AppendLine("    !np = ''\r\n    !np = !!CE.POS.WRT(WORLD).STRING()\r\n    handle any\r\n      !np = ''\r\n    endhandle");
                    mac.AppendLine("    !nb = ''\r\n    !nb = !!CE.P1.BORE.STRING()\r\n    handle any\r\n      !nb = '100'\r\n    endhandle");
                    mac.AppendLine("    !f.writeRecord('NOZZ|' & !en & '|' & !nn & '|' & !np & '|' & !nb)");
                    mac.AppendLine("  enddo");
                    mac.AppendLine("enddo");

                    // 3. Extract Structural Steel Sections (SCTN / GENSEC) & Support STRUs
                    mac.AppendFormat("var !secs collect all SCTN {0}\r\n", forClause);
                    mac.AppendLine("handle any\r\n  !secs = object ARRAY()\r\nendhandle");
                    mac.AppendLine("do !sRef values !secs");
                    mac.AppendLine("  $!sRef");
                    mac.AppendLine("  handle any\r\n    skip\r\n  endhandle");
                    mac.AppendLine("  !sn = !!CE.NAME");
                    mac.AppendLine("  !ps = ''\r\n  !ps = !!CE.POSS.WRT(WORLD).STRING()\r\n  handle any\r\n    !ps = ''\r\n  endhandle");
                    mac.AppendLine("  !pe = ''\r\n  !pe = !!CE.POSE.WRT(WORLD).STRING()\r\n  handle any\r\n    !pe = ''\r\n  endhandle");
                    mac.AppendLine("  !sp = ''\r\n  !sp = !!CE.SPREF.NAME\r\n  handle any\r\n    !sp = 'STEEL'\r\n  endhandle");
                    mac.AppendLine("  !f.writeRecord('SCTN|' & !sn & '|' & !ps & '|' & !pe & '|' & !sp)");
                    mac.AppendLine("enddo");
                }

                mac.AppendLine("!f.close()");
                mac.AppendLine("$!origCe");
                mac.AppendLine("handle any\r\nendhandle");

                if (File.Exists(outFile)) File.Delete(outFile);
                RunMacroFile(macFile, mac.ToString());

                if (!File.Exists(outFile))
                {
                    statusMessage = "PDMS extraction did not produce an output file. Check PDMS Command Window.";
                    return data;
                }

                ParseExtractedFile(outFile, data);
                statusMessage = string.Format(CultureInfo.InvariantCulture,
                    "Extracted from PDMS: {0} pipe segments, {1} components, {2} equipment, {3} steel members, {4} supports.",
                    data.PipeSegments.Count, data.Components.Count, data.Equipment.Count, data.Structures.Count, data.Supports.Count);
                return data;
            }
            catch (Exception ex)
            {
                statusMessage = "PDMS extraction error: " + ex.Message;
                return data;
            }
        }

        public bool ReadCurrentElementBounds(out PlanBounds bounds, out string statusMessage)
        {
            bounds = null;
            try
            {
                string outFile = Path.Combine(Path.GetTempPath(), "pdms_pp_cebox.txt");
                string macFile = Path.Combine(Path.GetTempPath(), "pdms_pp_cebox.mac");
                string outPath = outFile.Replace("\\", "/");
                string mac =
                    "ONERROR CONTINUE\r\n" +
                    "!nm = !!CE.NAME\r\n" +
                    "!wv = ''\r\n" +
                    "!wv = !!CE.WVOL.STRING()\r\n" +
                    "handle any\r\n" +
                    "  !wv = ''\r\n" +
                    "endhandle\r\n" +
                    "!f = object FILE('" + outPath + "')\r\n" +
                    "!f.open('WRITE')\r\n" +
                    "!f.writeRecord(!nm & '|' & !wv)\r\n" +
                    "!f.close()\r\n";

                if (File.Exists(outFile)) File.Delete(outFile);
                RunMacroFile(macFile, mac);
                if (File.Exists(outFile))
                {
                    string[] parts = File.ReadAllText(outFile).Trim().Split('|');
                    Point3D pMin, pMax;
                    if (parts.Length >= 2 && TryParsePdmsWvol(parts[1], out pMin, out pMax))
                    {
                        double pad = 500.0;
                        bounds = new PlanBounds
                        {
                            EMin = Math.Floor((pMin.E - pad) / 100.0) * 100.0,
                            EMax = Math.Ceiling((pMax.E + pad) / 100.0) * 100.0,
                            NMin = Math.Floor((pMin.N - pad) / 100.0) * 100.0,
                            NMax = Math.Ceiling((pMax.N + pad) / 100.0) * 100.0,
                            ElMin = Math.Floor((pMin.U - pad) / 100.0) * 100.0,
                            ElMax = Math.Ceiling((pMax.U + pad) / 100.0) * 100.0
                        };
                        statusMessage = string.Format(CultureInfo.InvariantCulture,
                            "Cropped to PDMS CE [{0}] box: E {1:0}..{2:0}, N {3:0}..{4:0}, EL {5:0}..{6:0} mm.",
                            parts[0], bounds.EMin, bounds.EMax, bounds.NMin, bounds.NMax, bounds.ElMin, bounds.ElMax);
                        return true;
                    }
                }
                statusMessage = "Current PDMS element has no valid 3D WVOL bounding box. Select a ZONE, EQUI, STRU, or PIPE.";
                return false;
            }
            catch (Exception ex)
            {
                statusMessage = "Error reading CE box: " + ex.Message;
                return false;
            }
        }

        public bool ExecuteDraftMacro(string macroScript, out string statusMessage)
        {
            try
            {
                string macFile = Path.Combine(Path.GetTempPath(), "pdms_pp_draft_build.mac");
                RunMacroFile(macFile, macroScript);
                statusMessage = "Executed PDMS DRAFT Piping Plan macro successfully.";
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "PDMS DRAFT execution error: " + ex.Message;
                return false;
            }
        }

        private static void RunMacroFile(string macPath, string content)
        {
            File.WriteAllText(macPath, content, Encoding.ASCII);
            string cmdStr = "$M \"" + macPath.Replace("\\", "/") + "\"";
            Command cmd = Command.CreateCommand(cmdStr);
            cmd.RunInPdms();
        }

        private static void ParseExtractedFile(string path, PlantModelData data)
        {
            var equipMap = new Dictionary<string, EquipmentItem>(StringComparer.OrdinalIgnoreCase);
            string curLine = "";
            string curBranch = "";
            string curSpec = "";
            double curBore = 100;
            double curInsu = 0;
            Point3D? prevPt = null;
            Point3D? curTail = null;

            Action flushTail = () =>
            {
                if (prevPt.HasValue && curTail.HasValue && prevPt.Value.Distance3DTo(curTail.Value) > 5.0)
                {
                    data.PipeSegments.Add(MakeSegment(curLine, curBranch, curSpec, curBore, curInsu, prevPt.Value, curTail.Value));
                }
                prevPt = null;
                curTail = null;
            };

            foreach (string raw in File.ReadAllLines(path))
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string[] f = raw.Split('|');
                if (f.Length < 4) continue;
                string kind = f[0].Trim().ToUpperInvariant();

                if (kind == "BRAN" && f.Length >= 8)
                {
                    flushTail();
                    curLine = CleanName(f[1]);
                    curBranch = CleanName(f[2]);
                    curSpec = CleanName(f[3]);
                    curBore = ParseBoreMm(f[4]);
                    curInsu = ParseInsulationFromText(f[7]);
                    Point3D hp, tp;
                    if (TryParsePdmsPos(f[5], out hp)) prevPt = hp;
                    if (TryParsePdmsPos(f[6], out tp)) curTail = tp;
                }
                else if (kind == "COMP" && f.Length >= 8)
                {
                    string compType = f[2].Trim().ToUpperInvariant();
                    string compName = CleanName(f[3]);
                    Point3D pt;
                    if (!TryParsePdmsPos(f[4], out pt)) continue;
                    double bMm = ParseBoreMm(f[5]);
                    if (bMm <= 0) bMm = curBore;
                    string stex = f[6].Trim();
                    string spref = f[7].Trim();

                    if (prevPt.HasValue && prevPt.Value.Distance3DTo(pt) > 5.0)
                    {
                        data.PipeSegments.Add(MakeSegment(curLine, curBranch, curSpec, curBore, curInsu, prevPt.Value, pt));
                    }
                    prevPt = pt;
                    curBore = bMm;

                    if (compType == "ATTA")
                    {
                        string tag = !string.IsNullOrEmpty(stex) ? stex : compName;
                        if (!string.IsNullOrEmpty(tag))
                        {
                            data.Supports.Add(new SupportTagItem
                            {
                                Tag = tag,
                                SupportType = GuessSupportPrefix(tag),
                                LineName = curLine,
                                Position = pt
                            });
                        }
                    }
                    else
                    {
                        data.Components.Add(new PipingComponentItem
                        {
                            CompType = compType,
                            SubType = GuessSubType(compType, spref),
                            LineName = curLine,
                            Tag = !string.IsNullOrEmpty(stex) ? stex : compName,
                            Stex = stex,
                            Spec = spref,
                            Position = pt,
                            DirE = 1,
                            BoreMm = bMm,
                            OdMm = EstimateOdMm(bMm)
                        });
                    }
                }
                else if (kind == "EQUI" && f.Length >= 5)
                {
                    flushTail();
                    string eName = CleanName(f[1]);
                    Point3D pos;
                    if (!TryParsePdmsPos(f[3], out pos)) pos = new Point3D(0, 0, 0);
                    Point3D bMin, bMax;
                    if (!TryParsePdmsWvol(f[4], out bMin, out bMax))
                    {
                        bMin = new Point3D(pos.E - 800, pos.N - 800, pos.U - 800);
                        bMax = new Point3D(pos.E + 800, pos.N + 800, pos.U + 800);
                    }
                    double dx = bMax.E - bMin.E, dy = bMax.N - bMin.N, dz = bMax.U - bMin.U;
                    bool isVertCyl = Math.Abs(dx - dy) < Math.Max(150.0, dx * 0.15) && dz > dx * 1.2;
                    var eq = new EquipmentItem
                    {
                        Name = eName,
                        Tag = eName,
                        Description = f[2].Trim(),
                        Position = new Point3D(0.5 * (bMin.E + bMax.E), 0.5 * (bMin.N + bMax.N), pos.U),
                        BoxMin = bMin,
                        BoxMax = bMax,
                        IsVerticalCylinder = isVertCyl,
                        DiameterMm = isVertCyl ? 0.5 * (dx + dy) : Math.Min(dx, dy),
                        LengthMm = Math.Max(dx, dy),
                        TangentElevMm = bMin.U
                    };
                    data.Equipment.Add(eq);
                    equipMap[f[1].Trim()] = eq;
                }
                else if (kind == "NOZZ" && f.Length >= 5)
                {
                    Point3D np;
                    if (!TryParsePdmsPos(f[3], out np)) continue;
                    double nb = ParseBoreMm(f[4]);
                    var nz = new NozzleItem
                    {
                        Name = CleanName(f[2]),
                        Tag = CleanName(f[2]),
                        Position = np,
                        BoreMm = nb,
                        NpsSize = BoreToNps(nb),
                        DirE = 1
                    };
                    EquipmentItem parent;
                    if (equipMap.TryGetValue(f[1].Trim(), out parent))
                        parent.Nozzles.Add(nz);
                }
                else if (kind == "SCTN" && f.Length >= 5)
                {
                    Point3D ps, pe;
                    if (!TryParsePdmsPos(f[2], out ps) || !TryParsePdmsPos(f[3], out pe)) continue;
                    double dE = Math.Abs(pe.E - ps.E), dN = Math.Abs(pe.N - ps.N), dU = Math.Abs(pe.U - ps.U);
                    bool isCol = dU > (dE + dN) * 1.5;
                    data.Structures.Add(new StructuralItem
                    {
                        Name = CleanName(f[1]),
                        Kind = isCol ? "COLUMN" : "BEAM",
                        Profile = CleanName(f[4]),
                        Start = ps,
                        End = pe,
                        BoxMin = new Point3D(Math.Min(ps.E, pe.E) - 100, Math.Min(ps.N, pe.N) - 100, Math.Min(ps.U, pe.U)),
                        BoxMax = new Point3D(Math.Max(ps.E, pe.E) + 100, Math.Max(ps.N, pe.N) + 100, Math.Max(ps.U, pe.U)),
                        TosElevMm = Math.Max(ps.U, pe.U)
                    });
                }
            }
            flushTail();
        }

        private static PipeSegmentItem MakeSegment(string line, string bran, string spec, double boreMm, double insuMm, Point3D s, Point3D e)
        {
            return new PipeSegmentItem
            {
                LineName = line,
                BranchName = bran,
                PipeSpec = spec,
                BoreMm = boreMm,
                NpsSize = BoreToNps(boreMm),
                OdMm = EstimateOdMm(boreMm),
                InsulationThkMm = insuMm,
                Start = s,
                End = e
            };
        }

        private static bool TryParsePdmsPos(string raw, out Point3D pt)
        {
            pt = new Point3D();
            if (string.IsNullOrEmpty(raw)) return false;
            string s = Regex.Replace(raw.ToUpperInvariant(), @"EX([+-]?\d+)", "E$1");
            double e = 0, n = 0, u = 0;
            bool any = false;
            foreach (Match m in Regex.Matches(s, @"([EWNSUD])\s*([-+]?\d+(?:\.\d+)?(?:E[-+]?\d+)?)\s*(MM|M)?"))
            {
                double v;
                if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (m.Groups[3].Value == "M") v *= 1000.0;
                char axis = m.Groups[1].Value[0];
                if (axis == 'E') e = v;
                else if (axis == 'W') e = -v;
                else if (axis == 'N') n = v;
                else if (axis == 'S') n = -v;
                else if (axis == 'U') u = v;
                else if (axis == 'D') u = -v;
                any = true;
            }
            pt = new Point3D(e, n, u);
            return any;
        }

        private static bool TryParsePdmsWvol(string raw, out Point3D minP, out Point3D maxP)
        {
            minP = new Point3D(); maxP = new Point3D();
            if (string.IsNullOrEmpty(raw)) return false;
            int idx = raw.IndexOf("TO", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return false;
            return TryParsePdmsPos(raw.Substring(0, idx), out minP) && TryParsePdmsPos(raw.Substring(idx + 2), out maxP);
        }

        private static double ParseBoreMm(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 100.0;
            string s = raw.Trim().ToLowerInvariant();
            Match m = Regex.Match(s, @"(\d+(?:\.\d+)?)");
            if (!m.Success) return 100.0;
            double v;
            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return 100.0;
            if (s.Contains("in") || s.Contains("\"")) return v * 25.0;
            return v;
        }

        private static double ParseInsulationFromText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0.0;
            Match m = Regex.Match(raw, @"(\d{2,3})");
            double v;
            if (m.Success && double.TryParse(m.Groups[1].Value, out v) && v >= 20 && v <= 200) return v;
            return 0.0;
        }

        private static double EstimateOdMm(double boreMm)
        {
            if (boreMm <= 15) return 21.3;
            if (boreMm <= 20) return 26.7;
            if (boreMm <= 25) return 33.4;
            if (boreMm <= 40) return 48.3;
            if (boreMm <= 50) return 60.3;
            if (boreMm <= 65) return 73.0;
            if (boreMm <= 80) return 88.9;
            if (boreMm <= 100) return 114.3;
            if (boreMm <= 150) return 168.3;
            if (boreMm <= 200) return 219.1;
            if (boreMm <= 250) return 273.1;
            if (boreMm <= 300) return 323.9;
            if (boreMm <= 350) return 355.6;
            if (boreMm <= 400) return 406.4;
            if (boreMm <= 450) return 457.2;
            if (boreMm <= 500) return 508.0;
            return boreMm + 12.0;
        }

        private static string BoreToNps(double boreMm)
        {
            if (boreMm <= 16) return "1/2\"";
            if (boreMm <= 22) return "3/4\"";
            if (boreMm <= 28) return "1\"";
            if (boreMm <= 42) return "1-1/2\"";
            if (boreMm <= 55) return "2\"";
            if (boreMm <= 70) return "2-1/2\"";
            if (boreMm <= 85) return "3\"";
            if (boreMm <= 110) return "4\"";
            if (boreMm <= 135) return "5\"";
            if (boreMm <= 160) return "6\"";
            if (boreMm <= 210) return "8\"";
            if (boreMm <= 265) return "10\"";
            if (boreMm <= 315) return "12\"";
            if (boreMm <= 365) return "14\"";
            if (boreMm <= 415) return "16\"";
            if (boreMm <= 465) return "18\"";
            if (boreMm <= 520) return "20\"";
            return Math.Round(boreMm / 25.0).ToString(CultureInfo.InvariantCulture) + "\"";
        }

        private static string GuessSubType(string compType, string spref)
        {
            string up = (spref ?? "").ToUpperInvariant();
            if (compType == "VALV")
            {
                if (up.Contains("CHK") || up.Contains("CHECK")) return "CHECK";
                if (up.Contains("BALL")) return "BALL";
                if (up.Contains("CTRL") || up.Contains("CONT") || up.Contains("FCV") || up.Contains("PCV")) return "CONTROL";
                if (up.Contains("GLOB")) return "GLOBE";
                if (up.Contains("PSV") || up.Contains("SAFE")) return "PSV";
                return "GATE";
            }
            if (compType == "REDU")
                return up.Contains("ECC") ? "ECC-FOB" : "CONC";
            return "";
        }

        private static string GuessSupportPrefix(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "S1";
            Match m = Regex.Match(tag.ToUpperInvariant(), @"^([A-Z]{1,3}\d{1,2})");
            return m.Success ? m.Groups[1].Value : "S1";
        }

        private static string CleanName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            if (s.StartsWith("/")) s = s.Substring(1);
            return s;
        }
    }
}
