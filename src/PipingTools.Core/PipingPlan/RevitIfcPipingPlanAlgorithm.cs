using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PipingIso.Core.PipingPlan
{
    public enum IfcPlanTagFormat
    {
        LineAndBopElevation = 0,
        LineAndClElevation = 1,
        SizeLineClassAndBop = 2,
        LineNameOnly = 3
    }

    public enum IfcAutoSectionMode
    {
        PerpendicularToPipeRack = 0,
        OrthogonalXY = 1,
        None = 2
    }

    public sealed class IfcVec3Mm
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }

        public IfcVec3Mm() { }
        public IfcVec3Mm(double x, double y, double z) { X = x; Y = y; Z = z; }

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public double LengthXY => Math.Sqrt(X * X + Y * Y);

        public IfcVec3Mm Normalize()
        {
            double l = Length;
            return l > 1e-9 ? new IfcVec3Mm(X / l, Y / l, Z / l) : new IfcVec3Mm(1, 0, 0);
        }

        public static IfcVec3Mm operator +(IfcVec3Mm a, IfcVec3Mm b) => new IfcVec3Mm(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static IfcVec3Mm operator -(IfcVec3Mm a, IfcVec3Mm b) => new IfcVec3Mm(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static IfcVec3Mm operator *(IfcVec3Mm a, double s) => new IfcVec3Mm(a.X * s, a.Y * s, a.Z * s);
        public static double Dot(IfcVec3Mm a, IfcVec3Mm b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }

    public sealed class IfcPipeRunDescriptor
    {
        public long ElementIdValue { get; set; }
        public bool IsFromLink { get; set; }
        public string SourceName { get; set; } = "";
        public string LineName { get; set; } = "";
        public string LineClass { get; set; } = "";
        public string ComponentCategory { get; set; } = "TUBE"; // TUBE, ELBOW, VALVE, FLANGE, TEE, INSTRUMENT, EQUIPMENT, SUPPORT
        public string NominalSizeText { get; set; } = "";
        public double OuterDiameterMm { get; set; } = 114.3;
        public IfcVec3Mm StartMm { get; set; } = new IfcVec3Mm();
        public IfcVec3Mm EndMm { get; set; } = new IfcVec3Mm();
        public double? PdmsOriginShiftElMm { get; set; }
        public double? RevitTargetBaseElMm { get; set; }

        public IfcVec3Mm MidMm => new IfcVec3Mm(
            0.5 * (StartMm.X + EndMm.X),
            0.5 * (StartMm.Y + EndMm.Y),
            0.5 * (StartMm.Z + EndMm.Z));

        public double LengthMm => (EndMm - StartMm).Length;
        public double HorizontalLengthMm => (EndMm - StartMm).LengthXY;
        public double ClElevationMm => MidMm.Z;
        public double BopElevationMm => Math.Min(StartMm.Z, EndMm.Z) - 0.5 * Math.Max(10.0, OuterDiameterMm);

        public bool IsVertical => Math.Abs(EndMm.Z - StartMm.Z) > HorizontalLengthMm * 1.8 && LengthMm > 20.0;
        public bool IsHorizontal => HorizontalLengthMm >= Math.Abs(EndMm.Z - StartMm.Z) * 1.2 && HorizontalLengthMm > 30.0;
    }

    public sealed class IfcElevationLevelSpec
    {
        public string LevelName { get; set; } = "PP-EL+0.000";
        public double ElevationMm { get; set; } = 0.0;
        public double BottomOffsetMm { get; set; } = -500.0;
        public double CutOffsetMm { get; set; } = 1500.0;
        public double TopOffsetMm { get; set; } = 3200.0;
        public int PipeCountInSlice { get; set; }
    }

    public sealed class IfcPipingPlanOptions
    {
        public string ViewNamePrefix { get; set; } = "PP";
        public int ViewScale { get; set; } = 50;
        public IfcPlanTagFormat TagFormat { get; set; } = IfcPlanTagFormat.LineAndBopElevation;
        public double TagTextHeightMm { get; set; } = 2.2;
        public bool BoxedTags { get; set; } = true;
        public bool IncludeValvesAndEquipment { get; set; } = true;
        public bool ShowPlantDatumElevation { get; set; } = false;
        public double PlantDatumOffsetMm { get; set; } = 0.0;
        public double MaxSpanBeforeRepeatTagMm { get; set; } = 14000.0;
        public double PlanCropMarginMm { get; set; } = 2500.0;
        public IfcAutoSectionMode SectionMode { get; set; } = IfcAutoSectionMode.PerpendicularToPipeRack;
        public int AutoSectionCount { get; set; } = 2;
        public double SectionDepthMm { get; set; } = 3500.0;
        public double SectionMarginMm { get; set; } = 1800.0;
        public bool AutoTagInsideSections { get; set; } = true;
        public List<IfcElevationLevelSpec> ElevationPlans { get; set; } = new List<IfcElevationLevelSpec>();
    }

    public sealed class IfcTagPlacement2D
    {
        public IfcPipeRunDescriptor SourceRun { get; set; }
        public string TagText { get; set; } = "";
        /// <summary>Anchor point on pipe centerline in Plan (X,Y,Z mm) or Section local (U,V,0 mm).</summary>
        public double AnchorXMm { get; set; }
        public double AnchorYMm { get; set; }
        public double AnchorZMm { get; set; }
        /// <summary>Text note head position in Plan (X,Y,Z mm) or Section local (U,V,0 mm).</summary>
        public double HeadXMm { get; set; }
        public double HeadYMm { get; set; }
        public double HeadZMm { get; set; }
        public bool LeaderOnRightSide { get; set; }
    }

    public sealed class IfcSectionBoxSpec
    {
        public string SectionName { get; set; } = "PP-SEC-A-A";
        public string CutLabel { get; set; } = "A-A";
        public IfcVec3Mm OriginMm { get; set; } = new IfcVec3Mm();
        /// <summary>Unit vector pointing RIGHT along the section cut line (in XY plane).</summary>
        public IfcVec3Mm BasisX { get; set; } = new IfcVec3Mm(1, 0, 0);
        /// <summary>Unit vector pointing UP in the section view (World +Z = (0,0,1)).</summary>
        public IfcVec3Mm BasisY { get; set; } = new IfcVec3Mm(0, 0, 1);
        /// <summary>Right-handed ViewDirection = BasisX x BasisY (pointing OUT toward viewer; view looks along -BasisZ).</summary>
        public IfcVec3Mm BasisZ { get; set; } = new IfcVec3Mm(0, -1, 0);
        public double HalfWidthMm { get; set; } = 4000.0;
        public double MinRelZMm { get; set; } = -1500.0;
        public double MaxRelZMm { get; set; } = 6000.0;
        public double DepthMm { get; set; } = 3500.0;
        public int IntersectedPipeCount { get; set; }
    }

    /// <summary>
    /// Pure-math engineering algorithms for Autodesk Revit IFC Piping Plan Deliverables:
    /// 1. Metadata parsing for PDMS-exported &amp; generic IFC piping elements
    /// 2. Automatic pipe-rack elevation tier clustering
    /// 3. Collinear pipe run merging &amp; optimal tag anchor selection
    /// 4. 2D collision-free non-overlapping tag layout for Plan &amp; Section views
    /// 5. Principal-axis pipe-rack detection &amp; automatic cross-section definition
    /// </summary>
    public static class RevitIfcPipingPlanAlgorithm
    {
        private static readonly Regex RxLineDesc = new Regex(@"Line\s*:\s*([^|]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxClassDesc = new Regex(@"Class\s*:\s*([^|]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxOdDesc = new Regex(@"OD\s*:\s*([0-9]+(?:\.[0-9]+)?)\s*mm", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxNpsInch = new Regex(@"(?:^|[/\-_\s])(\d+(?:[./\-]\d+)?)\s*(?:""|IN\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxDnSize = new Regex(@"\bDN\s*[-_]?\s*(\d{2,4})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private struct Rect2D
        {
            public double MinX, MinY, MaxX, MaxY;
            public Rect2D(double x0, double y0, double x1, double y1)
            {
                MinX = Math.Min(x0, x1);
                MinY = Math.Min(y0, y1);
                MaxX = Math.Max(x0, x1);
                MaxY = Math.Max(y0, y1);
            }
            public bool Intersects(Rect2D o, double pad)
            {
                return !(MaxX + pad < o.MinX || MinX - pad > o.MaxX || MaxY + pad < o.MinY || MinY - pad > o.MaxY);
            }
        }

        /// <summary>
        /// Parses Line Name, Line Class, Component Category, and Nominal Size from raw IFC / Revit parameter strings.
        /// Works cleanly for both PipingTools PDMS-exported IFCs and third-party PDMS/E3D/Plant3D IFC files.
        /// </summary>
        public static void ParseIfcElementMetadata(
            string rawName,
            string rawDescription,
            string rawTagOrMark,
            string psetLineNumber,
            string psetLineClass,
            string psetComponentType,
            string categoryHint,
            double geomOuterDiaMm,
            out string lineName,
            out string lineClass,
            out string componentCategory,
            out string nominalSizeText,
            out double resolvedOdMm)
        {
            lineName = CleanLineToken(psetLineNumber);
            lineClass = CleanLineToken(psetLineClass);
            componentCategory = (psetComponentType ?? "").Trim().ToUpperInvariant();
            resolvedOdMm = geomOuterDiaMm;

            if (string.IsNullOrEmpty(lineName) && !string.IsNullOrEmpty(rawDescription))
            {
                var m = RxLineDesc.Match(rawDescription);
                if (m.Success) lineName = CleanLineToken(m.Groups[1].Value);
            }
            if (string.IsNullOrEmpty(lineClass) && !string.IsNullOrEmpty(rawDescription))
            {
                var m = RxClassDesc.Match(rawDescription);
                if (m.Success) lineClass = CleanLineToken(m.Groups[1].Value);
            }
            if (resolvedOdMm <= 5.0 && !string.IsNullOrEmpty(rawDescription))
            {
                var m = RxOdDesc.Match(rawDescription);
                if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double od))
                    resolvedOdMm = od;
            }

            if (string.IsNullOrEmpty(lineName))
                lineName = CleanLineToken(rawTagOrMark);

            if (string.IsNullOrEmpty(lineName) && !string.IsNullOrEmpty(rawName))
            {
                string rn = rawName.Trim();
                int ofIdx = rn.IndexOf(" of ", StringComparison.OrdinalIgnoreCase);
                if (ofIdx > 0)
                    rn = rn.Substring(ofIdx + 4).Trim();
                // Strip trailing branch suffix "-B1", "/B1" if present
                lineName = CleanLineToken(rn);
            }

            // Strip PDMS branch suffix "/B1" or "-B1" for cleaner line grouping
            if (!string.IsNullOrEmpty(lineName))
            {
                lineName = Regex.Replace(lineName, @"(/B\d+|-B\d+)$", "", RegexOptions.IgnoreCase).Trim();
            }

            if (string.IsNullOrEmpty(componentCategory))
            {
                string probe = ((rawName ?? "") + " " + (categoryHint ?? "")).ToUpperInvariant();
                if (probe.Contains("SUPP") || probe.Contains("HANG") || probe.Contains("ATTA")) componentCategory = "SUPPORT";
                else if (probe.Contains("EQUI") || probe.Contains("PUMP") || probe.Contains("VESS") || probe.Contains("TANK") || probe.Contains("EXCH")) componentCategory = "EQUIPMENT";
                else if (probe.Contains("VALV") || probe.Contains("CONTROLLER")) componentCategory = "VALVE";
                else if (probe.Contains("INST") || probe.Contains("FILT")) componentCategory = "INSTRUMENT";
                else if (probe.Contains("ELBO") || probe.Contains("BEND")) componentCategory = "ELBOW";
                else if (probe.Contains("FLAN")) componentCategory = "FLANGE";
                else if (probe.Contains("TEE") || probe.Contains("OLET")) componentCategory = "TEE";
                else if (probe.Contains("REDU")) componentCategory = "REDUCER";
                else componentCategory = "TUBE";
            }

            nominalSizeText = ExtractNominalSizeText(lineName, resolvedOdMm);
            if (resolvedOdMm <= 5.0 && !string.IsNullOrEmpty(nominalSizeText))
                resolvedOdMm = EstimateOdMmFromSizeText(nominalSizeText);
        }

        /// <summary>
        /// Automatically detects logical Piping Plan Elevation Levels from the Z-distribution of horizontal pipe runs
        /// (e.g. Grade Level EL+0.000, Pipe Rack Tier 1 EL+4.500, Tier 2 EL+7.500).
        /// </summary>
        public static List<IfcElevationLevelSpec> DetectElevationTiersMm(
            IList<IfcPipeRunDescriptor> runs,
            double clusterToleranceMm = 2200.0)
        {
            var result = new List<IfcElevationLevelSpec>();
            if (runs == null || runs.Count == 0)
            {
                result.Add(new IfcElevationLevelSpec
                {
                    LevelName = "PP-EL+0.000",
                    ElevationMm = 0.0,
                    BottomOffsetMm = -500.0,
                    CutOffsetMm = 1500.0,
                    TopOffsetMm = 3500.0,
                    PipeCountInSlice = 0
                });
                return result;
            }

            var pipeRuns = runs.Where(r => r != null && r.ComponentCategory != "SUPPORT").ToList();
            if (pipeRuns.Count == 0) pipeRuns = runs.Where(r => r != null).ToList();

            var zList = pipeRuns.Select(r => r.BopElevationMm).OrderBy(z => z).ToList();
            double tol = Math.Max(600.0, clusterToleranceMm);

            // Greedy 1D clustering of BOP elevations
            var clusters = new List<List<double>>();
            foreach (double z in zList)
            {
                if (clusters.Count == 0 || (z - clusters[clusters.Count - 1][0]) > tol)
                {
                    clusters.Add(new List<double> { z });
                }
                else
                {
                    clusters[clusters.Count - 1].Add(z);
                }
            }

            for (int i = 0; i < clusters.Count; i++)
            {
                var cl = clusters[i];
                double minZ = cl[0];
                double maxZ = cl[cl.Count - 1];
                // Snap level elevation slightly below cluster minimum to nearest 500mm (or 0mm if within 600mm of 0)
                double snappedEl = Math.Floor(minZ / 500.0) * 500.0;
                if (Math.Abs(snappedEl) <= 500.0 && minZ >= -300.0)
                    snappedEl = 0.0;

                double sliceHeight = Math.Max(2600.0, (maxZ - snappedEl) + 1200.0);
                if (i + 1 < clusters.Count)
                {
                    double nextMin = clusters[i + 1][0];
                    double midGap = 0.5 * (maxZ + nextMin);
                    sliceHeight = Math.Max(1800.0, Math.Min(sliceHeight, midGap - snappedEl));
                }

                result.Add(new IfcElevationLevelSpec
                {
                    LevelName = FormatElevationLevelName("PP", snappedEl),
                    ElevationMm = snappedEl,
                    BottomOffsetMm = -300.0,
                    CutOffsetMm = Math.Round(sliceHeight * 0.72, 0),
                    TopOffsetMm = Math.Round(sliceHeight, 0),
                    PipeCountInSlice = cl.Count
                });
            }

            return result;
        }

        public static string FormatElevationLevelName(string prefix, double elevationMm)
        {
            string p = string.IsNullOrWhiteSpace(prefix) ? "PP" : prefix.Trim();
            double m = elevationMm / 1000.0;
            string sign = m >= -0.0005 ? "+" : "-";
            return string.Format(CultureInfo.InvariantCulture, "{0}-EL{1}{2:0.000}", p, sign, Math.Abs(m));
        }

        /// <summary>
        /// Formats the EPC Piping Plan / Section callout label for a pipe, valve, or equipment element.
        /// </summary>
        public static string FormatElementTag(IfcPipeRunDescriptor run, IfcPipingPlanOptions opts)
        {
            if (run == null) return "";
            opts = opts ?? new IfcPipingPlanOptions();

            string name = string.IsNullOrWhiteSpace(run.LineName) ? run.SourceName : run.LineName.Trim().TrimStart('/');
            if (string.IsNullOrEmpty(name)) name = "PIPE";

            double datumShift = opts.ShowPlantDatumElevation ? opts.PlantDatumOffsetMm : 0.0;
            double bopM = (run.BopElevationMm + datumShift) / 1000.0;
            double clM = (run.ClElevationMm + datumShift) / 1000.0;
            string elTag = opts.ShowPlantDatumElevation ? "EL" : "";

            if (run.ComponentCategory == "EQUIPMENT")
                return string.Format(CultureInfo.InvariantCulture, "{0}\nCL {1}{2:+0.000;-0.000;+0.000}", name, elTag, clM);

            if (run.ComponentCategory == "VALVE" || run.ComponentCategory == "INSTRUMENT")
            {
                string sz = !string.IsNullOrEmpty(run.NominalSizeText) ? (" (" + run.NominalSizeText + ")") : "";
                return string.Format(CultureInfo.InvariantCulture, "{0}{1}\nCL {2}{3:+0.000;-0.000;+0.000}", name, sz, elTag, clM);
            }

            switch (opts.TagFormat)
            {
                case IfcPlanTagFormat.LineNameOnly:
                    return name;

                case IfcPlanTagFormat.LineAndClElevation:
                    return string.Format(CultureInfo.InvariantCulture, "{0}\nCL {1}{2:+0.000;-0.000;+0.000}", name, elTag, clM);

                case IfcPlanTagFormat.SizeLineClassAndBop:
                {
                    string head = name;
                    if (!string.IsNullOrEmpty(run.NominalSizeText) && !head.Contains(run.NominalSizeText))
                        head = run.NominalSizeText + "-" + head;
                    if (!string.IsNullOrEmpty(run.LineClass) && !head.ToUpperInvariant().Contains(run.LineClass.ToUpperInvariant()))
                        head = head + " [" + run.LineClass + "]";
                    return string.Format(CultureInfo.InvariantCulture, "{0}\nBOP {1}{2:+0.000;-0.000;+0.000}", head, elTag, bopM);
                }

                default: // LineAndBopElevation
                    return string.Format(CultureInfo.InvariantCulture, "{0}\nBOP {1}{2:+0.000;-0.000;+0.000}", name, elTag, bopM);
            }
        }

        /// <summary>
        /// Filters runs belonging to a plan elevation slice, deduplicates multiple segments on the same pipe line
        /// (keeping the longest clear straight run + spaced repeats on long headers), and solves a 2D collision-free
        /// non-overlapping leader layout in model-space millimeters.
        /// </summary>
        public static List<IfcTagPlacement2D> ComputePlanTagLayout(
            IList<IfcPipeRunDescriptor> allRuns,
            double sliceMinZMm,
            double sliceMaxZMm,
            IfcPipingPlanOptions opts)
        {
            opts = opts ?? new IfcPipingPlanOptions();
            var placements = new List<IfcTagPlacement2D>();
            if (allRuns == null || allRuns.Count == 0) return placements;

            // 1. Filter to slice Z range
            var inSlice = new List<IfcPipeRunDescriptor>();
            foreach (var r in allRuns)
            {
                if (r == null) continue;
                if (r.ComponentCategory == "SUPPORT") continue;
                if (!opts.IncludeValvesAndEquipment && (r.ComponentCategory == "VALVE" || r.ComponentCategory == "INSTRUMENT" || r.ComponentCategory == "EQUIPMENT"))
                    continue;

                double zLow = Math.Min(r.StartMm.Z, r.EndMm.Z);
                double zHigh = Math.Max(r.StartMm.Z, r.EndMm.Z);
                if (zHigh < sliceMinZMm || zLow > sliceMaxZMm)
                    continue;

                inSlice.Add(r);
            }

            if (inSlice.Count == 0) return placements;

            // 2. Select optimal anchor runs: 1 best straight run per pipe line (plus spaced repeats if > MaxSpanBeforeRepeatTagMm),
            //    plus valves/equipment separately.
            var selectedAnchors = new List<IfcPipeRunDescriptor>();
            var tubesByLine = new Dictionary<string, List<IfcPipeRunDescriptor>>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in inSlice)
            {
                if (r.ComponentCategory == "EQUIPMENT" || r.ComponentCategory == "VALVE" || r.ComponentCategory == "INSTRUMENT")
                {
                    if (opts.IncludeValvesAndEquipment)
                        selectedAnchors.Add(r);
                    continue;
                }

                string key = string.IsNullOrWhiteSpace(r.LineName) ? ("LINE_" + r.ElementIdValue) : r.LineName.Trim();
                if (!tubesByLine.TryGetValue(key, out var list))
                {
                    list = new List<IfcPipeRunDescriptor>();
                    tubesByLine[key] = list;
                }
                list.Add(r);
            }

            double repeatSpan = Math.Max(5000.0, opts.MaxSpanBeforeRepeatTagMm);
            foreach (var kv in tubesByLine)
            {
                var ordered = kv.Value
                    .OrderByDescending(r => r.ComponentCategory == "TUBE" ? 1 : 0)
                    .ThenByDescending(r => r.HorizontalLengthMm)
                    .ToList();

                var chosenForLine = new List<IfcPipeRunDescriptor>();
                foreach (var cand in ordered)
                {
                    if (chosenForLine.Count == 0)
                    {
                        chosenForLine.Add(cand);
                        continue;
                    }
                    // Add extra tag only if this straight segment is long and far from all already-chosen anchors on same line
                    if (cand.HorizontalLengthMm >= 2500.0)
                    {
                        bool farEnough = chosenForLine.All(c => (c.MidMm - cand.MidMm).LengthXY >= repeatSpan);
                        if (farEnough)
                            chosenForLine.Add(cand);
                    }
                }
                selectedAnchors.AddRange(chosenForLine);
            }

            // Sort spatially (left->right, bottom->top) so neighboring parallel pipes stagger neatly like an EPC drafting sheet
            selectedAnchors = selectedAnchors
                .OrderBy(r => Math.Round(r.MidMm.X / 1500.0))
                .ThenBy(r => r.MidMm.Y)
                .ToList();

            // 3. Collision-free 2D tag placement in paper-scaled model mm
            int scale = Math.Max(10, opts.ViewScale);
            double textHModelMm = Math.Max(1.5, opts.TagTextHeightMm) * scale;
            double baseLeaderMm = 14.0 * scale;
            double padMm = 2.0 * scale;

            double[] candidateAngles = { 45, 135, 30, 150, -45, -135, 65, 115, -30, -150, 15, 165, 85, -85, 0, 180 };
            double[] radiusMults = { 1.0, 1.55, 2.2, 2.9, 3.7 };

            var occupied = new List<Rect2D>();
            // Seed tiny anchor circles so tags don't sit directly on top of another pipe's anchor dot
            foreach (var r in selectedAnchors)
            {
                double halfR = Math.Max(120.0, 0.5 * r.OuterDiameterMm + 1.5 * scale);
                occupied.Add(new Rect2D(r.MidMm.X - halfR, r.MidMm.Y - halfR, r.MidMm.X + halfR, r.MidMm.Y + halfR));
            }

            for (int i = 0; i < selectedAnchors.Count; i++)
            {
                var run = selectedAnchors[i];
                string tagText = FormatElementTag(run, opts);
                EstimateTagBoxModelMm(tagText, textHModelMm, opts.BoxedTags, out double boxW, out double boxH);

                double ax = run.MidMm.X;
                double ay = run.MidMm.Y;
                double az = run.MidMm.Z;

                double bestDx = baseLeaderMm * 0.72;
                double bestDy = baseLeaderMm * 0.72;
                Rect2D bestRect = MakePlanTagRect(ax, ay, bestDx, bestDy, boxW, boxH);
                bool foundFree = false;

                for (int ri = 0; ri < radiusMults.Length && !foundFree; ri++)
                {
                    double rad = baseLeaderMm * radiusMults[ri];
                    for (int ai = 0; ai < candidateAngles.Length; ai++)
                    {
                        double deg = candidateAngles[(ai + (i % 4)) % candidateAngles.Length];
                        double rRad = deg * Math.PI / 180.0;
                        double dx = rad * Math.Cos(rRad);
                        double dy = rad * Math.Sin(rRad);

                        Rect2D cand = MakePlanTagRect(ax, ay, dx, dy, boxW, boxH);
                        bool hit = false;
                        for (int oi = 0; oi < occupied.Count; oi++)
                        {
                            if (oi == i) continue;
                            if (cand.Intersects(occupied[oi], padMm))
                            {
                                hit = true;
                                break;
                            }
                        }

                        if (!hit)
                        {
                            bestDx = dx;
                            bestDy = dy;
                            bestRect = cand;
                            foundFree = true;
                            break;
                        }
                    }
                }

                occupied.Add(bestRect);
                placements.Add(new IfcTagPlacement2D
                {
                    SourceRun = run,
                    TagText = tagText,
                    AnchorXMm = ax,
                    AnchorYMm = ay,
                    AnchorZMm = az,
                    HeadXMm = ax + bestDx,
                    HeadYMm = ay + bestDy,
                    HeadZMm = az,
                    LeaderOnRightSide = bestDx < 0
                });
            }

            return placements;
        }

        /// <summary>
        /// Automatically detects the dominant pipe-rack axis direction and computes crisp cross-section boxes
        /// (PerpendicularToPipeRack or OrthogonalXY) tightly framing all pipes with drafting margin.
        /// </summary>
        public static List<IfcSectionBoxSpec> ComputeAutoSectionSpecs(
            IList<IfcPipeRunDescriptor> runs,
            IfcPipingPlanOptions opts,
            out double dominantRackAngleDeg)
        {
            opts = opts ?? new IfcPipingPlanOptions();
            dominantRackAngleDeg = 0.0;
            var sections = new List<IfcSectionBoxSpec>();

            if (runs == null || runs.Count == 0 || opts.SectionMode == IfcAutoSectionMode.None)
                return sections;

            var pipeRuns = runs.Where(r => r != null && r.ComponentCategory != "SUPPORT").ToList();
            if (pipeRuns.Count == 0) return sections;

            // 1. Compute length-weighted dominant pipe-rack axis angle using double-angle vector summation
            double sumCos2 = 0.0, sumSin2 = 0.0;
            foreach (var r in pipeRuns)
            {
                if (!r.IsHorizontal) continue;
                double dx = r.EndMm.X - r.StartMm.X;
                double dy = r.EndMm.Y - r.StartMm.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 100.0) continue;
                double ang = Math.Atan2(dy, dx);
                sumCos2 += len * Math.Cos(2.0 * ang);
                sumSin2 += len * Math.Sin(2.0 * ang);
            }

            double rackRad = (Math.Abs(sumCos2) > 1e-6 || Math.Abs(sumSin2) > 1e-6)
                ? 0.5 * Math.Atan2(sumSin2, sumCos2)
                : 0.0;
            double rackDeg = rackRad * 180.0 / Math.PI;
            while (rackDeg < 0.0) rackDeg += 180.0;
            while (rackDeg >= 180.0) rackDeg -= 180.0;

            // Snap near-orthogonal pipe racks cleanly to 0° (E-W) or 90° (N-S)
            if (rackDeg <= 10.0 || rackDeg >= 170.0) rackDeg = 0.0;
            else if (Math.Abs(rackDeg - 90.0) <= 10.0) rackDeg = 90.0;
            dominantRackAngleDeg = Math.Round(rackDeg, 1);
            rackRad = dominantRackAngleDeg * Math.PI / 180.0;

            double minZ = pipeRuns.Min(r => Math.Min(r.StartMm.Z, r.EndMm.Z) - 0.5 * r.OuterDiameterMm);
            double maxZ = pipeRuns.Max(r => Math.Max(r.StartMm.Z, r.EndMm.Z) + 0.5 * r.OuterDiameterMm);
            double zMargin = Math.Max(1200.0, opts.SectionMarginMm);
            double widthMargin = Math.Max(1500.0, opts.SectionMarginMm);
            double depth = Math.Max(1200.0, opts.SectionDepthMm);
            string pfx = string.IsNullOrWhiteSpace(opts.ViewNamePrefix) ? "PP" : opts.ViewNamePrefix.Trim();

            if (opts.SectionMode == IfcAutoSectionMode.OrthogonalXY)
            {
                double midX = 0.5 * (pipeRuns.Min(r => Math.Min(r.StartMm.X, r.EndMm.X)) + pipeRuns.Max(r => Math.Max(r.StartMm.X, r.EndMm.X)));
                double midY = 0.5 * (pipeRuns.Min(r => Math.Min(r.StartMm.Y, r.EndMm.Y)) + pipeRuns.Max(r => Math.Max(r.StartMm.Y, r.EndMm.Y)));
                double halfSpanX = 0.5 * (pipeRuns.Max(r => Math.Max(r.StartMm.X, r.EndMm.X)) - pipeRuns.Min(r => Math.Min(r.StartMm.X, r.EndMm.X))) + widthMargin;
                double halfSpanY = 0.5 * (pipeRuns.Max(r => Math.Max(r.StartMm.Y, r.EndMm.Y)) - pipeRuns.Min(r => Math.Min(r.StartMm.Y, r.EndMm.Y))) + widthMargin;

                // Section A-A: Looking North (cut line along East +X)
                sections.Add(BuildSectionSpec(pfx, "A-A",
                    new IfcVec3Mm(midX, midY, minZ),
                    new IfcVec3Mm(1, 0, 0),
                    Math.Max(2000.0, halfSpanX),
                    -zMargin, (maxZ - minZ) + zMargin, depth, pipeRuns));

                // Section B-B: Looking West (cut line along North +Y)
                sections.Add(BuildSectionSpec(pfx, "B-B",
                    new IfcVec3Mm(midX, midY, minZ),
                    new IfcVec3Mm(0, 1, 0),
                    Math.Max(2000.0, halfSpanY),
                    -zMargin, (maxZ - minZ) + zMargin, depth, pipeRuns));
                return sections;
            }

            // PerpendicularToPipeRack:
            // rackDir runs ALONG the pipes; cutRightDir runs PERPENDICULAR across the rack!
            var rackDir = new IfcVec3Mm(Math.Cos(rackRad), Math.Sin(rackRad), 0.0).Normalize();
            // Right-hand section cut line across the rack so looking along +rackDir has BasisX = (-sin, cos, 0) or (sin, -cos, 0)
            var cutRight = new IfcVec3Mm(rackDir.Y, -rackDir.X, 0.0).Normalize();

            double minS = double.MaxValue, maxS = double.MinValue;
            double minT = double.MaxValue, maxT = double.MinValue;
            foreach (var r in pipeRuns)
            {
                foreach (var pt in new[] { r.StartMm, r.EndMm })
                {
                    double s = pt.X * rackDir.X + pt.Y * rackDir.Y;
                    double t = pt.X * cutRight.X + pt.Y * cutRight.Y;
                    if (s < minS) minS = s;
                    if (s > maxS) maxS = s;
                    if (t < minT) minT = t;
                    if (t > maxT) maxT = t;
                }
            }

            int count = Math.Max(1, Math.Min(6, opts.AutoSectionCount));
            double spanS = Math.Max(1000.0, maxS - minS);

            for (int i = 0; i < count; i++)
            {
                double frac = (i + 1.0) / (count + 1.0);
                double stationS = minS + spanS * frac;

                // Measure tight cross-width of pipes actually near this station (or fall back to full rack cross-width)
                double localMinT = double.MaxValue, localMaxT = double.MinValue;
                double localMinZ = double.MaxValue, localMaxZ = double.MinValue;
                int localHits = 0;
                foreach (var r in pipeRuns)
                {
                    double s0 = r.StartMm.X * rackDir.X + r.StartMm.Y * rackDir.Y;
                    double s1 = r.EndMm.X * rackDir.X + r.EndMm.Y * rackDir.Y;
                    if (Math.Max(s0, s1) >= stationS - depth * 0.6 && Math.Min(s0, s1) <= stationS + depth * 0.6)
                    {
                        foreach (var pt in new[] { r.StartMm, r.EndMm })
                        {
                            double t = pt.X * cutRight.X + pt.Y * cutRight.Y;
                            if (t < localMinT) localMinT = t;
                            if (t > localMaxT) localMaxT = t;
                        }
                        double rz0 = Math.Min(r.StartMm.Z, r.EndMm.Z) - 0.5 * r.OuterDiameterMm;
                        double rz1 = Math.Max(r.StartMm.Z, r.EndMm.Z) + 0.5 * r.OuterDiameterMm;
                        if (rz0 < localMinZ) localMinZ = rz0;
                        if (rz1 > localMaxZ) localMaxZ = rz1;
                        localHits++;
                    }
                }

                double useMinT = localHits > 0 ? localMinT : minT;
                double useMaxT = localHits > 0 ? localMaxT : maxT;
                double useMinZ = localHits > 0 ? localMinZ : minZ;
                double useMaxZ = localHits > 0 ? localMaxZ : maxZ;

                double midT = 0.5 * (useMinT + useMaxT);
                double halfW = Math.Max(2000.0, 0.5 * (useMaxT - useMinT) + widthMargin);

                var origin = new IfcVec3Mm(
                    stationS * rackDir.X + midT * cutRight.X,
                    stationS * rackDir.Y + midT * cutRight.Y,
                    useMinZ);

                char letter = (char)('A' + i);
                string cutLbl = letter + "-" + letter;
                sections.Add(BuildSectionSpec(pfx, cutLbl, origin, cutRight, halfW, -zMargin, (useMaxZ - useMinZ) + zMargin, depth, pipeRuns));
            }

            return sections;
        }

        /// <summary>
        /// Builds a section box from 2 user-picked plan points (startMm -> endMm) framing all pipes within depthMm.
        /// </summary>
        public static IfcSectionBoxSpec BuildCustomTwoPointSectionSpec(
            IfcVec3Mm p1Mm,
            IfcVec3Mm p2Mm,
            IList<IfcPipeRunDescriptor> allRuns,
            string prefix,
            string cutLabel,
            double depthMm,
            double zMarginMm)
        {
            var dx = p2Mm.X - p1Mm.X;
            var dy = p2Mm.Y - p1Mm.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            var basisX = len > 10.0 ? new IfcVec3Mm(dx / len, dy / len, 0.0) : new IfcVec3Mm(1, 0, 0);
            double halfW = Math.Max(1500.0, 0.5 * len);

            double minZ = 0.0, maxZ = 5000.0;
            if (allRuns != null && allRuns.Count > 0)
            {
                minZ = allRuns.Min(r => Math.Min(r.StartMm.Z, r.EndMm.Z) - 0.5 * r.OuterDiameterMm);
                maxZ = allRuns.Max(r => Math.Max(r.StartMm.Z, r.EndMm.Z) + 0.5 * r.OuterDiameterMm);
            }

            var origin = new IfcVec3Mm(0.5 * (p1Mm.X + p2Mm.X), 0.5 * (p1Mm.Y + p2Mm.Y), minZ);
            double zm = Math.Max(1200.0, zMarginMm);
            return BuildSectionSpec(prefix, cutLabel, origin, basisX, halfW, -zm, (maxZ - minZ) + zm, Math.Max(1200.0, depthMm), allRuns);
        }

        private static IfcSectionBoxSpec BuildSectionSpec(
            string prefix,
            string cutLabel,
            IfcVec3Mm originMm,
            IfcVec3Mm basisX,
            double halfWidthMm,
            double minRelZMm,
            double maxRelZMm,
            double depthMm,
            IList<IfcPipeRunDescriptor> runs)
        {
            var bx = new IfcVec3Mm(basisX.X, basisX.Y, 0.0).Normalize();
            var by = new IfcVec3Mm(0, 0, 1);
            // Strict right-handed cross product: BasisZ = BasisX x BasisY = (bx.Y, -bx.X, 0)
            var bz = new IfcVec3Mm(bx.Y, -bx.X, 0.0).Normalize();

            var spec = new IfcSectionBoxSpec
            {
                SectionName = string.Format("{0}-SEC-{1}", string.IsNullOrWhiteSpace(prefix) ? "PP" : prefix.Trim(), cutLabel),
                CutLabel = cutLabel,
                OriginMm = originMm,
                BasisX = bx,
                BasisY = by,
                BasisZ = bz,
                HalfWidthMm = halfWidthMm,
                MinRelZMm = minRelZMm,
                MaxRelZMm = maxRelZMm,
                DepthMm = depthMm
            };

            if (runs != null)
            {
                spec.IntersectedPipeCount = FindPipesInsideSection(runs, spec).Count;
            }
            return spec;
        }

        /// <summary>
        /// Projects all pipes intersecting a Section view into local section 2D (U along RightDirection, V along UpDirection)
        /// and computes a zero-overlap staggered leader callout layout for the Section View.
        /// </summary>
        public static List<IfcTagPlacement2D> ComputeSectionTagLayout(
            IList<IfcPipeRunDescriptor> allRuns,
            IfcSectionBoxSpec section,
            IfcPipingPlanOptions opts)
        {
            opts = opts ?? new IfcPipingPlanOptions();
            var placements = new List<IfcTagPlacement2D>();
            if (allRuns == null || section == null) return placements;

            var hits = FindPipesInsideSection(allRuns, section);
            if (hits.Count == 0) return placements;

            // Deduplicate by LineName + Elevation tier (~300mm) so one cut pipe in a section gets ONE crisp tag
            var uniqueHits = new List<(IfcPipeRunDescriptor Run, double U, double V)>();
            var seenKey = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var h in hits)
            {
                string key = (string.IsNullOrWhiteSpace(h.Run.LineName) ? ("ID" + h.Run.ElementIdValue) : h.Run.LineName)
                             + "|" + Math.Round(h.U / 250.0) + "|" + Math.Round(h.V / 250.0);
                if (seenKey.Add(key))
                    uniqueHits.Add(h);
            }

            uniqueHits = uniqueHits.OrderBy(x => x.U).ThenBy(x => x.V).ToList();

            int scale = Math.Max(10, opts.ViewScale);
            double textHModelMm = Math.Max(1.5, opts.TagTextHeightMm) * scale;
            double baseLeaderMm = 13.0 * scale;
            double padMm = 2.0 * scale;

            double[] candidateAngles = { 65, 115, 45, 135, -65, -115, -45, -135, 25, 155, -25, -155, 85, -85 };
            double[] radiusMults = { 1.0, 1.55, 2.2, 2.9, 3.7 };

            var occupied = new List<Rect2D>();
            foreach (var h in uniqueHits)
            {
                double rPad = Math.Max(100.0, 0.5 * h.Run.OuterDiameterMm + 1.2 * scale);
                occupied.Add(new Rect2D(h.U - rPad, h.V - rPad, h.U + rPad, h.V + rPad));
            }

            for (int i = 0; i < uniqueHits.Count; i++)
            {
                var h = uniqueHits[i];
                string tagText = FormatElementTag(h.Run, opts);
                EstimateTagBoxModelMm(tagText, textHModelMm, opts.BoxedTags, out double boxW, out double boxH);

                double bestDu = baseLeaderMm * 0.5;
                double bestDv = baseLeaderMm * 0.9;
                Rect2D bestRect = MakePlanTagRect(h.U, h.V, bestDu, bestDv, boxW, boxH);
                bool placed = false;

                for (int ri = 0; ri < radiusMults.Length && !placed; ri++)
                {
                    double rad = baseLeaderMm * radiusMults[ri];
                    for (int ai = 0; ai < candidateAngles.Length; ai++)
                    {
                        double deg = candidateAngles[(ai + (i % 4)) % candidateAngles.Length];
                        double rRad = deg * Math.PI / 180.0;
                        double du = rad * Math.Cos(rRad);
                        double dv = rad * Math.Sin(rRad);

                        Rect2D cand = MakePlanTagRect(h.U, h.V, du, dv, boxW, boxH);
                        bool hit = false;
                        for (int oi = 0; oi < occupied.Count; oi++)
                        {
                            if (oi == i) continue;
                            if (cand.Intersects(occupied[oi], padMm))
                            {
                                hit = true;
                                break;
                            }
                        }

                        if (!hit)
                        {
                            bestDu = du;
                            bestDv = dv;
                            bestRect = cand;
                            placed = true;
                            break;
                        }
                    }
                }

                occupied.Add(bestRect);
                // Convert section local (U, V) back to world 3D mm on the section plane (zLocal = 0)
                var anchorW = section.OriginMm + (section.BasisX * h.U) + (section.BasisY * h.V);
                var headW = section.OriginMm + (section.BasisX * (h.U + bestDu)) + (section.BasisY * (h.V + bestDv));

                placements.Add(new IfcTagPlacement2D
                {
                    SourceRun = h.Run,
                    TagText = tagText,
                    AnchorXMm = anchorW.X,
                    AnchorYMm = anchorW.Y,
                    AnchorZMm = anchorW.Z,
                    HeadXMm = headW.X,
                    HeadYMm = headW.Y,
                    HeadZMm = headW.Z,
                    LeaderOnRightSide = bestDu < 0
                });
            }

            return placements;
        }

        private static List<(IfcPipeRunDescriptor Run, double U, double V)> FindPipesInsideSection(
            IList<IfcPipeRunDescriptor> runs,
            IfcSectionBoxSpec sec)
        {
            var hits = new List<(IfcPipeRunDescriptor, double, double)>();
            double zMinLocal = -sec.DepthMm * 0.78;
            double zMaxLocal = sec.DepthMm * 0.28;

            foreach (var r in runs)
            {
                if (r == null || r.ComponentCategory == "SUPPORT") continue;

                var d0 = r.StartMm - sec.OriginMm;
                var d1 = r.EndMm - sec.OriginMm;

                double u0 = IfcVec3Mm.Dot(d0, sec.BasisX);
                double v0 = IfcVec3Mm.Dot(d0, sec.BasisY);
                double w0 = IfcVec3Mm.Dot(d0, sec.BasisZ);

                double u1 = IfcVec3Mm.Dot(d1, sec.BasisX);
                double v1 = IfcVec3Mm.Dot(d1, sec.BasisY);
                double w1 = IfcVec3Mm.Dot(d1, sec.BasisZ);

                if (Math.Max(w0, w1) < zMinLocal || Math.Min(w0, w1) > zMaxLocal) continue;
                if (Math.Max(u0, u1) < -sec.HalfWidthMm || Math.Min(u0, u1) > sec.HalfWidthMm) continue;
                if (Math.Max(v0, v1) < sec.MinRelZMm || Math.Min(v0, v1) > sec.MaxRelZMm) continue;

                // Intersect segment with cut plane (w = 0) if it crosses it, else use midpoint
                double uHit = 0.5 * (u0 + u1);
                double vHit = 0.5 * (v0 + v1);
                if ((w0 <= 0 && w1 >= 0) || (w1 <= 0 && w0 >= 0))
                {
                    double dw = w1 - w0;
                    if (Math.Abs(dw) > 1e-6)
                    {
                        double t = -w0 / dw;
                        uHit = u0 + t * (u1 - u0);
                        vHit = v0 + t * (v1 - v0);
                    }
                }

                if (Math.Abs(uHit) <= sec.HalfWidthMm && vHit >= sec.MinRelZMm && vHit <= sec.MaxRelZMm)
                    hits.Add((r, uHit, vHit));
            }

            return hits;
        }

        private static Rect2D MakePlanTagRect(double ax, double ay, double dx, double dy, double boxW, double boxH)
        {
            double cx = ax + dx + (dx >= 0 ? boxW * 0.5 : -boxW * 0.5);
            double cy = ay + dy;
            return new Rect2D(cx - boxW * 0.5, cy - boxH * 0.5, cx + boxW * 0.5, cy + boxH * 0.5);
        }

        private static void EstimateTagBoxModelMm(string text, double textHModelMm, bool boxed, out double w, out double h)
        {
            string[] lines = (text ?? "").Split('\n');
            int maxChars = 4;
            foreach (string l in lines)
                if (l.Length > maxChars) maxChars = l.Length;
            double pad = boxed ? textHModelMm * 0.65 : textHModelMm * 0.25;
            w = maxChars * textHModelMm * 0.72 + pad * 2.0;
            h = lines.Length * textHModelMm * 1.45 + pad * 1.4;
        }

        private static string CleanLineToken(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            string t = s.Trim();
            if (t.StartsWith("=")) return "";
            return t.TrimStart('/');
        }

        private static string ExtractNominalSizeText(string lineName, double odMm)
        {
            if (!string.IsNullOrEmpty(lineName))
            {
                var mi = RxNpsInch.Match(lineName);
                if (mi.Success) return mi.Groups[1].Value + "\"";
                var md = RxDnSize.Match(lineName);
                if (md.Success) return "DN" + md.Groups[1].Value;
            }
            if (odMm > 10.0)
            {
                double[] stdOds = { 21.3, 26.7, 33.4, 48.3, 60.3, 73.0, 88.9, 114.3, 141.3, 168.3, 219.1, 273.0, 323.9, 355.6, 406.4, 457.2, 508.0, 609.6 };
                string[] stdNps = { "1/2\"", "3/4\"", "1\"", "1-1/2\"", "2\"", "2-1/2\"", "3\"", "4\"", "5\"", "6\"", "8\"", "10\"", "12\"", "14\"", "16\"", "18\"", "20\"", "24\"" };
                int best = 0;
                double bestD = double.MaxValue;
                for (int i = 0; i < stdOds.Length; i++)
                {
                    double d = Math.Abs(odMm - stdOds[i]);
                    if (d < bestD) { bestD = d; best = i; }
                }
                if (bestD <= 18.0) return stdNps[best];
            }
            return "";
        }

        private static double EstimateOdMmFromSizeText(string sz)
        {
            string s = (sz ?? "").Trim().ToUpperInvariant();
            if (s.StartsWith("DN") && double.TryParse(s.Substring(2), out double dn))
                return dn * 1.12;
            s = s.TrimEnd('"');
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double inch))
                return inch * 25.4 + 14.0;
            return 114.3;
        }
    }
}
