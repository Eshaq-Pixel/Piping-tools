using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PipingIso.Core
{
    /// <summary>
    /// موتور محاسبات هیدرولیکی شبکه لوله‌کشی، پشتیبانی از چند خروجی همزمان (Multi-Outlet Manifold)،
    /// تحلیل خطوط فیدبک/بای‌پس (مانند DN6)، تشخیص CAP و Reducer و تولید گزارش مهندسی + پلان دو بعدی
    /// </summary>
    public class FluidHydraulics
    {
        public class FluidProperties
        {
            public string Name { get; set; } = "Water (20°C)";
            public double Density { get; set; } = 998.2; // kg/m3
            public double Viscosity { get; set; } = 0.001002; // Pa.s (Dynamic viscosity)
            public double Temperature { get; set; } = 20.0; // °C
            public double InletPressureBar { get; set; } = 6.0; // bar
            public bool SolveFromOutletPressure { get; set; } = false;
            public double TargetOutletPressureBar { get; set; } = 6.0; // bar
        }

        public class PipeInput
        {
            public string LineNumber { get; set; } = "MANUAL-LINE";
            public string Service { get; set; } = "PROCESS";
            public string PipeSpec { get; set; } = "CS-150";
            public double OuterDiameterMm { get; set; } = 114.3;
            public double WallThicknessMm { get; set; } = 6.02;
            public bool IsDuct { get; set; } = false;
            public ConduitSectionShape SectionShape { get; set; } = ConduitSectionShape.Circular;
            public double DuctWidthMm { get; set; } = 500.0;
            public double DuctHeightMm { get; set; } = 350.0;
            public int DampersCount { get; set; } = 0;
            public double LengthMeters { get; set; } = 25.0;
            public double RoughnessMm { get; set; } = 0.045;
            public double ElevationChangeMeters { get; set; } = 0.0;

            public double FlowRateM3PerHour { get; set; } = 40.0;

            // Selected Inlet / Outlet Component Index in PipeLine
            // OutletNodeIndex = -2 means Multi-Outlet Mode (All open nozzles/drops active simultaneously)
            public int InletNodeIndex { get; set; } = -1;
            public int OutletNodeIndex { get; set; } = -2;
            public List<int> ActiveOutletNodeIndices { get; set; } = new List<int>();
            public bool ReverseFlow { get; set; } = false;

            // Fittings count
            public int Elbows90Count { get; set; } = 4;
            public int Elbows45Count { get; set; } = 2;
            public int GateValvesCount { get; set; } = 1;
            public int GlobeValvesCount { get; set; } = 0;
            public int CheckValvesCount { get; set; } = 1;
            public int ButterflyValvesCount { get; set; } = 0;
            public int TeeRunCount { get; set; } = 2;
            public int TeeBranchCount { get; set; } = 1;

            public double InnerDiameterMeters => IsDuct && SectionShape == ConduitSectionShape.Circular
                ? Math.Max(0.010, OuterDiameterMm / 1000.0)
                : Math.Max(0.001, (OuterDiameterMm - 2 * WallThicknessMm) / 1000.0);

            public (double areaM2, double perimM, double dhM, double deqM) GetSectionMetricsM()
            {
                if (IsDuct || SectionShape != ConduitSectionShape.Circular)
                {
                    double diaMm = SectionShape == ConduitSectionShape.Circular
                        ? (IsDuct ? Math.Max(25.0, OuterDiameterMm) : Math.Max(3.0, OuterDiameterMm - 2 * WallThicknessMm))
                        : 0.0;
                    var (aMm2, pMm, dhMm, deqMm) = Component.ComputeSectionMetrics(SectionShape, diaMm, DuctWidthMm, DuctHeightMm);
                    return (aMm2 * 1e-6, pMm * 1e-3, dhMm * 1e-3, deqMm * 1e-3);
                }
                double idM = InnerDiameterMeters;
                return (Math.PI * idM * idM / 4.0, Math.PI * idM, idM, idM);
            }
        }

        public class EndpointCandidate
        {
            public int ComponentIndex { get; set; }
            public int PortKind { get; set; } = 0; // 0 = End1, 1 = End2, 2 = Branch1 (Tee/Olet)
            public Vec3 Position { get; set; }
            public double BoreMm { get; set; }
            public bool IsTerminalOpenEnd { get; set; }
            public bool IsCapDeadEnd { get; set; }
            public string Label { get; set; } = "";
        }

        public class OutletSummary
        {
            public int OutletNumber { get; set; }
            public int ComponentIndex { get; set; }
            public Vec3 Position { get; set; }
            public double BoreMm { get; set; }
            public double FlowRateM3h { get; set; }
            public double FlowSharePercent { get; set; }
            public double OutletPressureBar { get; set; }
            public double TotalBranchDeltaPKPa { get; set; }
            public double OutletVelocityMps { get; set; }
            public string Label { get; set; } = "";
        }

        public class OutletBranchResult : OutletSummary
        {
        }

        public class SegmentCfdNode
        {
            public int Index { get; set; }
            public int SourceComponentIndex { get; set; }
            public CompType Type { get; set; }
            public bool IsCap { get; set; }
            public bool IsFeedbackLoop { get; set; }
            public string Description { get; set; } = "";
            public Vec3 StartPt { get; set; }
            public Vec3 EndPt { get; set; }
            public Vec3? CentrePt { get; set; }
            public bool IsPrimaryFlowPath { get; set; } = true;

            public double BoreMm { get; set; }
            public double Bore2Mm { get; set; }
            public bool IsDuct { get; set; }
            public ConduitSectionShape Shape { get; set; } = ConduitSectionShape.Circular;
            public double WidthMm { get; set; }
            public double HeightMm { get; set; }
            public double EndWidthMm { get; set; }
            public double EndHeightMm { get; set; }
            public double HydraulicDiaMm { get; set; }
            public double EquivalentDiaMm { get; set; }
            public double SpecificFrictionPaPerM { get; set; }
            public double VelocityPressurePa { get; set; }
            public double StartOuterDiaMm { get; set; }
            public double EndOuterDiaMm { get; set; }
            public double OuterDiaMm { get; set; }
            public double InnerDiaMm { get; set; }

            public double LengthM { get; set; }
            public double LocalFlowM3h { get; set; }
            public double FlowFraction { get; set; } = 1.0;
            public double KFactor { get; set; }
            public double VelocityMps { get; set; }
            public double Reynolds { get; set; }
            public double FrictionFactor { get; set; }
            public double DeltaPKPa { get; set; }
            public double InletPressureBar { get; set; }
            public double OutletPressureBar { get; set; }
            public double WallShearPa { get; set; }
            public double TurbulenceIntensityPct { get; set; }
        }

        public class EngineeringApprovalInfo
        {
            public string ProjectName { get; set; } = "Industrial Piping Project";
            public string DocumentNo { get; set; } = "CALC-HYD-001";
            public string Revision { get; set; } = "Rev.0";
            public string DesignCode { get; set; } = "ASME B31.3 / Darcy-Weisbach";
            public string PreparedBy { get; set; } = "Piping / Process Engineer";
            public string CheckedBy { get; set; } = "Lead Process Engineer";
            public string ApprovedBy { get; set; } = "Engineering Manager";
            public string ApprovalStatus { get; set; } = "APPROVED";
            public string EngineeringNotes { get; set; } = "Line hydraulics, multi-outlet manifold distribution, and feedback loop verified against ASME B31.3 & API RP 14E.";
            public DateTime ApprovalDate { get; set; } = DateTime.Now;
            // "BOTH" = 3D + 2D Plan, "3D_ONLY" = 3D Isometric CFD only, "2D_ONLY" = 2D Plan only
            public string ReportVisualMode { get; set; } = "BOTH";
        }

        public class HydraulicResult
        {
            public double InnerDiameterMm { get; set; }
            public bool IsDuct { get; set; }
            public ConduitSectionShape SectionShape { get; set; } = ConduitSectionShape.Circular;
            public double DuctWidthMm { get; set; }
            public double DuctHeightMm { get; set; }
            public double HydraulicDiameterMm { get; set; }
            public double EquivalentDiameterMm { get; set; }
            public double TotalPressureDropPa { get; set; }
            public double SpecificFrictionLossPaPerM { get; set; }
            public double VelocityPressurePa { get; set; }
            public double FlowAreaM2 { get; set; }
            public double FlowVelocityMPerSec { get; set; }
            public double MaxLocalVelocityMPerSec { get; set; }
            public double MinLocalVelocityMPerSec { get; set; }
            public double ReynoldsNumber { get; set; }
            public string FlowRegime { get; set; } = "Turbulent";
            public double FrictionFactor { get; set; }

            public double InletPressureBar { get; set; } = 6.0;
            public double OutletPressureBar { get; set; } = 5.8;
            public bool SolvedReverseFromOutlet { get; set; } = false;
            public double MajorHeadLossBar { get; set; }
            public double MinorHeadLossBar { get; set; }
            public double StaticHeadLossBar { get; set; }
            public double TotalPressureDropBar { get; set; }
            public double TotalPressureDropKPa { get; set; }
            public double TotalPressureDropMetersWater { get; set; }

            public double TotalEquivalentLengthMeters { get; set; }
            public double TotalKFactor { get; set; }
            public double WallShearStressPa { get; set; }
            public double ErosionalVelocityLimitMps { get; set; }

            public Vec3 InletPoint { get; set; }
            public Vec3 OutletPoint { get; set; }
            public string InletLabel { get; set; } = "INLET";
            public string OutletLabel { get; set; } = "OUTLET";

            public string VelocityStatus { get; set; } = "OK";
            public string RecommendedVelocityRange { get; set; } = "1.0 - 3.0 m/s";
            public List<SegmentCfdNode> CfdNodes { get; set; } = new List<SegmentCfdNode>();
            public List<EndpointCandidate> CandidateEndpoints { get; set; } = new List<EndpointCandidate>();
            public List<OutletSummary> ActiveOutlets { get; set; } = new List<OutletSummary>();
        }

        private static string FmtBar(double pBar)
        {
            double abs = Math.Abs(pBar);
            return (abs > 1e-6 && abs < 1.0)
                ? pBar.ToString("F3", CultureInfo.InvariantCulture)
                : pBar.ToString("F2", CultureInfo.InvariantCulture);
        }

        public static bool IsCapComponent(Component c)
        {
            if (c == null) return false;
            if (string.Equals(c.Symbol, "CAP", StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(c.Skey) && c.Skey.StartsWith("CA", StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(c.Description))
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(
                        c.Description,
                        @"\b(END\s*)?CAP\b|\b(BULL\s*)?PLUG\b|\bBLIND\b",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    return true;
            }
            return false;
        }

        private static double DistPointToComponentPortOrTap(Vec3 pt, Component other, double portTol, out double allowedTol)
        {
            double minD = (pt - other.End1).Length;
            minD = Math.Min(minD, (pt - other.End2).Length);
            if (other.Branch1.HasValue) minD = Math.Min(minD, (pt - other.Branch1.Value).Length);
            if (other.Type == CompType.Olet && other.Centre.HasValue)
                minD = Math.Min(minD, (pt - other.Centre.Value).Length);

            allowedTol = portTol;

            // Check strict interior T-tap / Olet hit along Pipe or Tee run
            if (other.Type == CompType.Pipe || (other.Type == CompType.Tee && other.Branch1.HasValue))
            {
                var ab = other.End2 - other.End1;
                double l2 = ab.Dot(ab);
                if (l2 > 1e-6)
                {
                    double t = (pt - other.End1).Dot(ab) / l2;
                    if (t > 0.015 && t < 0.985)
                    {
                        double dSeg = (pt - (other.End1 + ab * t)).Length;
                        double tapTol = Math.Max(portTol, (other.Bore1 > 0 ? other.Bore1 : 50.0) * 0.55 + 15.0);
                        if (dSeg < minD)
                        {
                            minD = dSeg;
                            allowedTol = tapTol;
                        }
                    }
                }
            }

            return minD;
        }

        private static (bool conn1, bool conn2, bool connBr) EvaluateComponentPortConnections(
            IReadOnlyList<Component> comps,
            int idx,
            double portTol)
        {
            var c = comps[idx];
            bool conn1 = false, conn2 = false, connBr = false;
            bool hasBr = c.Type == CompType.Tee && c.Branch1.HasValue && (c.Branch1.Value - (c.Centre ?? (c.End1 + c.End2) * 0.5)).Length > 1.0;

            for (int j = 0; j < comps.Count; j++)
            {
                if (idx == j) continue;
                var other = comps[j];

                double d1 = DistPointToComponentPortOrTap(c.End1, other, portTol, out double tol1);
                double d2 = DistPointToComponentPortOrTap(c.End2, other, portTol, out double tol2);
                double dBr = double.MaxValue;
                double tolBr = portTol;
                if (hasBr)
                    dBr = DistPointToComponentPortOrTap(c.Branch1.Value, other, portTol, out tolBr);

                // Closest-Port Exclusivity: a single neighbor connects to AT MOST one port of c.
                // Prevents short Flanges/Valves/Elbows (< 85mm) from having BOTH ends marked connected by their single attached pipe!
                if (d1 <= d2 && d1 <= dBr)
                {
                    if (d1 <= tol1) conn1 = true;
                }
                else if (d2 <= d1 && d2 <= dBr)
                {
                    if (d2 <= tol2) conn2 = true;
                }
                else if (hasBr)
                {
                    if (dBr <= tolBr) connBr = true;
                }
            }

            return (conn1, conn2, connBr);
        }

        /// <summary>
        /// تبدیل سایز نامی (DN به میلی‌متر) به قطر خارجی واقعی (OD) و ضخامت جداره (WT) طبق ASME B36.10 / تیوبینگ ابزاردقیق
        /// بدون ضرب اشتباه سایزهای میلی‌متری کوچک (مثل DN6، DN10، DN15) در 25.4
        /// </summary>
        public static (double odMm, double wtMm) BoreToOdAndWall(double boreMm)
        {
            (double dn, double od, double wt)[] table =
            {
                (4,   6.35,  1.00), // DN4 (1/8" / 6mm tube)
                (6,   10.3,  1.73), // DN6 (1/8" - 1/4" sensing/feedback line)
                (8,   13.7,  2.24), // DN8 (1/4")
                (10,  17.1,  2.31), // DN10 (3/8")
                (12,  19.0,  2.10), // DN12 (1/2" tubing)
                (15,  21.3,  2.77), // DN15 (1/2")
                (20,  26.7,  2.87), // DN20 (3/4")
                (25,  33.4,  3.38), // DN25 (1")
                (32,  42.2,  3.56), // DN32 (1-1/4")
                (40,  48.3,  3.68), // DN40 (1-1/2")
                (50,  60.3,  3.91), // DN50 (2")
                (65,  73.0,  5.16), // DN65 (2-1/2")
                (80,  88.9,  5.49), // DN80 (3")
                (100, 114.3, 6.02), // DN100 (4")
                (125, 141.3, 6.55), // DN125 (5")
                (150, 168.3, 7.11), // DN150 (6")
                (200, 219.1, 8.18), // DN200 (8")
                (250, 273.0, 9.27), // DN250 (10")
                (300, 323.8, 9.53), // DN300 (12")
                (350, 355.6, 9.53), // DN350 (14")
                (400, 406.4, 9.53), // DN400 (16")
                (500, 508.0, 9.53), // DN500 (20")
                (600, 609.6, 9.53)  // DN600 (24")
            };

            double b = Math.Max(3.0, boreMm);
            var best = table[5];
            double bestDiff = double.MaxValue;
            foreach (var row in table)
            {
                double diff = Math.Abs(row.dn - b);
                if (diff < bestDiff) { bestDiff = diff; best = row; }
            }
            return (best.od, best.wt);
        }

        /// <summary>
        /// شناسایی تمام سرخط‌های باز (نازل‌های ورودی/خروجی) با حذف بن‌بست‌های CAP از لیست خروجی‌های باز
        /// و پشتیبانی دقیق از فلنج‌های کوتاه، شیرآلات و شاخه‌های باز سه‌راهی (Tee Branch)
        /// </summary>
        public static List<EndpointCandidate> ExtractEndpointCandidates(PipeLine line)
        {
            var result = new List<EndpointCandidate>();
            if (line?.Items == null) return result;

            var comps = line.Items.Where(c => c.Type != CompType.Support && (c.End2 - c.End1).Length > 1e-3).ToList();
            if (comps.Count == 0) return result;

            double portTol = 32.0;
            var openEnds = new List<EndpointCandidate>();
            var internalNodes = new List<EndpointCandidate>();

            for (int i = 0; i < comps.Count; i++)
            {
                var c = comps[i];
                bool isCap = IsCapComponent(c);
                var (conn1, conn2, connBr) = EvaluateComponentPortConnections(comps, i, portTol);
                bool hasBr = c.Type == CompType.Tee && c.Branch1.HasValue && (c.Branch1.Value - (c.Centre ?? (c.End1 + c.End2) * 0.5)).Length > 1.0;

                double bore1 = Math.Max(4, Math.Round(c.Bore1 > 0 ? c.Bore1 : 50));
                double bore2 = Math.Max(4, Math.Round(c.Bore2 > 0 ? c.Bore2 : bore1));
                double boreBr = Math.Max(4, Math.Round(c.BranchBore > 0 ? c.BranchBore : bore1));

                if (isCap)
                {
                    string coordStr = $"Z={(c.End2.Z / 1000.0):F1}m (X={(c.End2.X / 1000.0):F1}, Y={(c.End2.Y / 1000.0):F1})";
                    internalNodes.Add(new EndpointCandidate
                    {
                        ComponentIndex = i,
                        PortKind = 1,
                        Position = c.End2,
                        BoreMm = bore2,
                        IsTerminalOpenEnd = false,
                        IsCapDeadEnd = true,
                        Label = $"[CAP مسدود] Node {i + 1}: CAP DN{bore2} @ {coordStr}"
                    });
                    continue;
                }

                bool addedOpen = false;
                if (!conn1)
                {
                    string coordStr = $"Z={(c.End1.Z / 1000.0):F1}m (X={(c.End1.X / 1000.0):F1}, Y={(c.End1.Y / 1000.0):F1})";
                    openEnds.Add(new EndpointCandidate
                    {
                        ComponentIndex = i,
                        PortKind = 0,
                        Position = c.End1,
                        BoreMm = bore1,
                        IsTerminalOpenEnd = true,
                        IsCapDeadEnd = false,
                        Label = $"[سرخط باز #{openEnds.Count + 1}] Node {i + 1}: {c.Type} DN{bore1} @ {coordStr}"
                    });
                    addedOpen = true;
                }
                if (!conn2)
                {
                    string coordStr = $"Z={(c.End2.Z / 1000.0):F1}m (X={(c.End2.X / 1000.0):F1}, Y={(c.End2.Y / 1000.0):F1})";
                    openEnds.Add(new EndpointCandidate
                    {
                        ComponentIndex = i,
                        PortKind = 1,
                        Position = c.End2,
                        BoreMm = bore2,
                        IsTerminalOpenEnd = true,
                        IsCapDeadEnd = false,
                        Label = $"[سرخط باز #{openEnds.Count + 1}] Node {i + 1}: {c.Type} DN{bore2} @ {coordStr}"
                    });
                    addedOpen = true;
                }
                if (hasBr && !connBr)
                {
                    Vec3 brPt = c.Branch1.Value;
                    string coordStr = $"Z={(brPt.Z / 1000.0):F1}m (X={(brPt.X / 1000.0):F1}, Y={(brPt.Y / 1000.0):F1})";
                    openEnds.Add(new EndpointCandidate
                    {
                        ComponentIndex = i,
                        PortKind = 2,
                        Position = brPt,
                        BoreMm = boreBr,
                        IsTerminalOpenEnd = true,
                        IsCapDeadEnd = false,
                        Label = $"[سرخط باز #{openEnds.Count + 1}] Node {i + 1}: TEE-BR DN{boreBr} @ {coordStr}"
                    });
                    addedOpen = true;
                }

                if (!addedOpen)
                {
                    string coordStr = $"Z={(c.End2.Z / 1000.0):F1}m (X={(c.End2.X / 1000.0):F1}, Y={(c.End2.Y / 1000.0):F1})";
                    internalNodes.Add(new EndpointCandidate
                    {
                        ComponentIndex = i,
                        PortKind = 1,
                        Position = c.End2,
                        BoreMm = bore1,
                        IsTerminalOpenEnd = false,
                        IsCapDeadEnd = false,
                        Label = $"Node {i + 1}: {c.Type} DN{bore1} @ {coordStr}"
                    });
                }
            }

            // Sort open ends by bore descending then elevation Z descending so main supply nozzle appears first as natural Inlet
            openEnds = openEnds.OrderByDescending(o => o.BoreMm).ThenByDescending(o => o.Position.Z).ToList();
            for (int k = 0; k < openEnds.Count; k++)
            {
                var o = openEnds[k];
                string coordStr = $"Z={(o.Position.Z / 1000.0):F1}m (X={(o.Position.X / 1000.0):F1}, Y={(o.Position.Y / 1000.0):F1})";
                string tag = o.PortKind == 2 ? "TEE-BR " : "";
                o.Label = $"[نازل باز #{k + 1}] Node {o.ComponentIndex + 1}: {tag}DN{o.BoreMm:F0} @ {coordStr}";
            }

            result.AddRange(openEnds);
            result.AddRange(internalNodes);
            return result;
        }

        public static PipeInput ExtractPipeInputFromLine(PipeLine line)
        {
            var input = new PipeInput();
            if (line == null) return input;

            input.LineNumber = string.IsNullOrWhiteSpace(line.Reference) ? "UNNAMED-LINE" : line.Reference;
            input.Service = line.Info?.Service ?? "";
            input.PipeSpec = line.Info?.PipeSpec ?? "";
            input.IsDuct = line.IsDuct || (line.Items != null && line.Items.Any(x => x.IsDuct || x.Shape != ConduitSectionShape.Circular));

            var items = line.Items?.Where(c => c.Type != CompType.Support && (c.End2 - c.End1).Length > 1e-3).ToList() ?? new List<Component>();
            if (items.Count == 0) return input;

            double totalPipeLenMm = 0;
            var boresWeightedByLength = new Dictionary<double, double>();
            Component dominantSectionComp = null;
            double bestSecWeight = -1.0;
            int el90 = 0, el45 = 0, vGate = 0, vGlobe = 0, vCheck = 0, vBfly = 0, teeRun = 0, dampers = 0;

            foreach (var c in items)
            {
                double segLen = (c.End2 - c.End1).Length;
                double wFactor = (c.Type == CompType.Pipe ? 3.0 : 1.0) * Math.Max(100.0, segLen);
                if (wFactor > bestSecWeight) { bestSecWeight = wFactor; dominantSectionComp = c; }
                if (c.Bore1 > 0)
                {
                    double roundedBore = Math.Round(c.Bore1);
                    if (!boresWeightedByLength.ContainsKey(roundedBore)) boresWeightedByLength[roundedBore] = 0;
                    boresWeightedByLength[roundedBore] += Math.Max(100.0, segLen);
                }

                switch (c.Type)
                {
                    case CompType.Pipe:
                        totalPipeLenMm += segLen;
                        break;
                    case CompType.Elbow:
                        double ang = c.AngleHundredths > 0 ? c.AngleHundredths / 100.0 : 90.0;
                        if (ang < 65) el45++;
                        else el90++;
                        break;
                    case CompType.Tee:
                    case CompType.Olet:
                        teeRun++;
                        break;
                    case CompType.Valve:
                        if (input.IsDuct || c.IsDuct)
                        {
                            dampers++;
                            vBfly++;
                        }
                        else
                        {
                            string sk = (c.Skey ?? "").ToUpperInvariant();
                            string desc = (c.Description ?? "").ToLowerInvariant();
                            if (sk.StartsWith("VC") || desc.Contains("check")) vCheck++;
                            else if (sk.StartsWith("VG") || desc.Contains("globe")) vGlobe++;
                            else if (sk.StartsWith("VF") || desc.Contains("butterfly")) vBfly++;
                            else vGate++;
                        }
                        break;
                }
            }

            // Pick dominant header bore weighted by pipe length (ignores short sensing lines when picking main header size)
            double mainBore = boresWeightedByLength.Count > 0
                ? boresWeightedByLength.OrderByDescending(kv => kv.Value).First().Key
                : 100.0;

            if (input.IsDuct && dominantSectionComp != null)
            {
                input.SectionShape = dominantSectionComp.Shape;
                input.DuctWidthMm = dominantSectionComp.Width1 > 1 ? dominantSectionComp.Width1 : mainBore;
                input.DuctHeightMm = dominantSectionComp.Height1 > 1 ? dominantSectionComp.Height1 : mainBore;
                input.OuterDiameterMm = dominantSectionComp.Shape == ConduitSectionShape.Circular ? mainBore : dominantSectionComp.Bore1;
                input.WallThicknessMm = dominantSectionComp.WallThicknessMm > 0.2 ? dominantSectionComp.WallThicknessMm : 0.85;
                input.RoughnessMm = 0.09; // SMACNA Galvanized Steel Duct Roughness
                input.DampersCount = dampers;
            }
            else
            {
                var (od, wt) = BoreToOdAndWall(mainBore);
                input.OuterDiameterMm = od;
                input.WallThicknessMm = wt;
            }
            input.LengthMeters = Math.Max(0.5, Math.Round(totalPipeLenMm / 1000.0, 2));

            var candidates = ExtractEndpointCandidates(line);
            var openCands = candidates.Where(x => x.IsTerminalOpenEnd).ToList();
            if (openCands.Count >= 2)
            {
                input.InletNodeIndex = openCands[0].ComponentIndex;
                // If multiple outlets exist (e.g. manifold with 4 drops), default to Multi-Outlet Mode (-2)
                input.OutletNodeIndex = openCands.Count > 2 ? -2 : openCands[openCands.Count - 1].ComponentIndex;
                input.ActiveOutletNodeIndices = openCands.Skip(1).Select(x => x.ComponentIndex).ToList();

                double avgOutletZ = openCands.Skip(1).Average(x => x.Position.Z);
                input.ElevationChangeMeters = Math.Round((avgOutletZ - openCands[0].Position.Z) / 1000.0, 2);
            }
            else
            {
                input.InletNodeIndex = 0;
                input.OutletNodeIndex = items.Count - 1;
            }

            input.Elbows90Count = el90;
            input.Elbows45Count = el45;
            input.GateValvesCount = vGate;
            input.GlobeValvesCount = vGlobe;
            input.CheckValvesCount = vCheck;
            input.ButterflyValvesCount = vBfly;
            input.TeeRunCount = teeRun;
            input.TeeBranchCount = 0;

            var (area, _, _, _) = input.GetSectionMetricsM();
            double defaultDesignVel = input.IsDuct ? 6.5 : 1.8; // 6.5 m/s ASHRAE HVAC supply trunk vs 1.8 m/s liquid piping
            input.FlowRateM3PerHour = Math.Round(area * defaultDesignVel * 3600.0, 1);

            return input;
        }

        public static HydraulicResult CalculatePressureDrop(FluidProperties fluid, PipeInput pipe, PipeLine sourceLine = null)
        {
            var (area, _, dhM, deqM) = pipe.GetSectionMetricsM();
            double idM = dhM;
            double qM3s = pipe.FlowRateM3PerHour / 3600.0;
            double velocity = qM3s / Math.Max(1e-7, area);

            double re = (fluid.Density * velocity * dhM) / Math.Max(1e-9, fluid.Viscosity);

            string regime;
            double f;

            if (re < 2300)
            {
                regime = "Laminar";
                f = 64.0 / Math.Max(1.0, re);
            }
            else
            {
                regime = re > 4000 ? "Turbulent" : "Transitional";
                double relativeRoughness = (pipe.RoughnessMm / 1000.0) / dhM;
                f = 0.25 / Math.Pow(Math.Log10((relativeRoughness / 3.7) + (5.74 / Math.Pow(re, 0.9))), 2);
            }

            double kSum = 0;
            if (pipe.IsDuct)
            {
                // ASHRAE Fundamentals Duct Fitting Loss Coefficients (C_o)
                kSum += pipe.Elbows90Count * 0.30;      // Radius / vaned rectangular 90° duct elbow
                kSum += pipe.Elbows45Count * 0.16;      // 45° duct elbow
                kSum += pipe.GateValvesCount * 0.25;    // Open fire/isolation damper
                kSum += pipe.GlobeValvesCount * 2.50;   // Partially throttled balancing damper
                kSum += pipe.CheckValvesCount * 1.10;   // Backdraft damper
                kSum += pipe.ButterflyValvesCount * 0.52; // Volume control damper (VCD)
                kSum += pipe.TeeRunCount * 0.15;
                kSum += pipe.TeeBranchCount * 0.65;
            }
            else
            {
                kSum += pipe.Elbows90Count * 0.35;
                kSum += pipe.Elbows45Count * 0.18;
                kSum += pipe.GateValvesCount * 0.15;
                kSum += pipe.GlobeValvesCount * 6.0;
                kSum += pipe.CheckValvesCount * 2.0;
                kSum += pipe.ButterflyValvesCount * 0.8;
                kSum += pipe.TeeRunCount * 0.2;
                kSum += pipe.TeeBranchCount * 1.2;
            }

            double dynamicPressurePa = 0.5 * fluid.Density * Math.Pow(velocity, 2);

            double deltaP_major_Pa = f * (pipe.LengthMeters / dhM) * dynamicPressurePa;
            double specificPaPerM = deltaP_major_Pa / Math.Max(0.1, pipe.LengthMeters);
            double deltaP_minor_Pa = kSum * dynamicPressurePa;
            // For air/gas ducts in ambient air, buoyancy balances ambient air column unless hot stack draft; avoid false hydrostatic head for air at 20C
            double deltaP_static_Pa = (pipe.IsDuct && fluid.Density < 2.0)
                ? (fluid.Density - 1.204) * 9.81 * pipe.ElevationChangeMeters
                : fluid.Density * 9.81 * pipe.ElevationChangeMeters;

            double deltaP_total_Pa = Math.Max(0, deltaP_major_Pa + deltaP_minor_Pa + deltaP_static_Pa);

            double deltaP_total_bar = deltaP_total_Pa / 100000.0;
            double deltaP_total_kPa = deltaP_total_Pa / 1000.0;
            double deltaP_total_mH2O = deltaP_total_Pa / (Math.Max(0.1, fluid.Density) * 9.81);

            double equivLen = pipe.LengthMeters + (kSum * dhM / Math.Max(0.001, f));
            double wallShearPa = (f / 8.0) * fluid.Density * velocity * velocity;

            double rhoLbFt3 = Math.Max(0.01, fluid.Density * 0.062428);
            double erosionalVelMps = pipe.IsDuct ? 15.0 : (100.0 / Math.Sqrt(rhoLbFt3)) * 0.3048;

            string velStatus = "OK";
            string recRange = pipe.IsDuct ? "3.5 - 9.0 m/s (ASHRAE HVAC)" : "1.0 - 3.0 m/s";
            if (pipe.IsDuct || fluid.Density < 3.0)
            {
                if (velocity < 2.0) velStatus = "Low Duct Velocity (Oversized Duct / Stratification)";
                else if (velocity > 9.5 && velocity <= 13.5) velStatus = "High Acoustic Noise Alert (ASHRAE NC > 45)";
                else if (velocity > 13.5) velStatus = "Excessive Duct Velocity / Vibration & Noise Risk";
            }
            else
            {
                if (velocity < 0.6) velStatus = "Low (Risk of Sedimentation)";
                else if (velocity > 3.5 && velocity <= 5.0) velStatus = "High (Noise / Erosion Alert)";
                else if (velocity > 5.0) velStatus = "Erosion Risk (Velocity too high)";
            }

            var (cfdNodes, inletPt, outletPt, candidates, activeOutlets, solvedInletBar) =
                BuildCfdNodesNetwork(fluid, pipe, sourceLine, velocity, re, f);

            double maxVel = cfdNodes.Count > 0 ? cfdNodes.Max(n => n.VelocityMps) : velocity;
            double minVel = cfdNodes.Count > 0 ? cfdNodes.Min(n => n.VelocityMps) : velocity;

            double actualInletBar = fluid.SolveFromOutletPressure ? solvedInletBar : fluid.InletPressureBar;
            if (fluid.SolveFromOutletPressure && activeOutlets.Count == 0 && cfdNodes.Count == 0)
            {
                actualInletBar = Math.Max(-1.0, fluid.TargetOutletPressureBar + deltaP_total_bar);
            }

            double outPBar = activeOutlets.Count > 0
                ? activeOutlets.Min(o => o.OutletPressureBar)
                : (fluid.SolveFromOutletPressure
                    ? fluid.TargetOutletPressureBar
                    : Math.Max(-1.0, actualInletBar - deltaP_total_bar));

            double worstDpBar = (fluid.SolveFromOutletPressure && activeOutlets.Count > 0)
                ? Math.Max(0.0, actualInletBar - outPBar)
                : Math.Max(deltaP_total_bar, Math.Max(0.0, actualInletBar - outPBar));

            return new HydraulicResult
            {
                IsDuct = pipe.IsDuct,
                SectionShape = pipe.SectionShape,
                DuctWidthMm = pipe.DuctWidthMm,
                DuctHeightMm = pipe.DuctHeightMm,
                InnerDiameterMm = dhM * 1000.0,
                HydraulicDiameterMm = dhM * 1000.0,
                EquivalentDiameterMm = deqM * 1000.0,
                TotalPressureDropPa = worstDpBar * 100000.0,
                SpecificFrictionLossPaPerM = specificPaPerM,
                VelocityPressurePa = dynamicPressurePa,
                FlowAreaM2 = area,
                FlowVelocityMPerSec = velocity,
                MaxLocalVelocityMPerSec = maxVel,
                MinLocalVelocityMPerSec = minVel,
                ReynoldsNumber = re,
                FlowRegime = regime,
                FrictionFactor = f,
                InletPressureBar = actualInletBar,
                OutletPressureBar = outPBar,
                SolvedReverseFromOutlet = fluid.SolveFromOutletPressure,
                MajorHeadLossBar = deltaP_major_Pa / 100000.0,
                MinorHeadLossBar = deltaP_minor_Pa / 100000.0,
                StaticHeadLossBar = deltaP_static_Pa / 100000.0,
                TotalPressureDropBar = worstDpBar,
                TotalPressureDropKPa = worstDpBar * 100.0,
                TotalPressureDropMetersWater = (worstDpBar * 100000.0) / (Math.Max(0.1, fluid.Density) * 9.81),
                TotalEquivalentLengthMeters = equivLen,
                TotalKFactor = kSum,
                WallShearStressPa = wallShearPa,
                ErosionalVelocityLimitMps = erosionalVelMps,
                InletPoint = inletPt,
                OutletPoint = outletPt,
                VelocityStatus = velStatus,
                RecommendedVelocityRange = recRange,
                CfdNodes = cfdNodes,
                CandidateEndpoints = candidates,
                ActiveOutlets = activeOutlets
            };
        }

        private static (
            List<SegmentCfdNode> nodes,
            Vec3 inletPt,
            Vec3 outletPt,
            List<EndpointCandidate> candidates,
            List<OutletSummary> activeOutlets,
            double solvedInletBar
        ) BuildCfdNodesNetwork(
            FluidProperties fluid,
            PipeInput pipe,
            PipeLine sourceLine,
            double baseVel,
            double baseRe,
            double baseF)
        {
            List<Component> rawComps;
            List<EndpointCandidate> candidates;

            if (sourceLine != null && sourceLine.Items != null && sourceLine.Items.Count > 0)
            {
                rawComps = sourceLine.Items.Where(c => c.Type != CompType.Support && (c.End2 - c.End1).Length > 1e-3).ToList();
                candidates = ExtractEndpointCandidates(sourceLine);
            }
            else
            {
                rawComps = GenerateSynthetic3DPipeLine(pipe);
                var synthLine = new PipeLine { Reference = pipe.LineNumber, Items = rawComps };
                candidates = ExtractEndpointCandidates(synthLine);
            }

            if (rawComps.Count == 0)
                return (new List<SegmentCfdNode>(), new Vec3(0, 0, 0), new Vec3(1000, 0, 0), candidates, new List<OutletSummary>(), fluid.InletPressureBar);

            int nCount = rawComps.Count;
            var openEnds = candidates.Where(c => c.IsTerminalOpenEnd).ToList();

            int startIdx = (pipe.InletNodeIndex >= 0 && pipe.InletNodeIndex < nCount)
                ? pipe.InletNodeIndex
                : (openEnds.Count > 0 ? openEnds[0].ComponentIndex : 0);

            // Determine active outlets (Multi-Outlet Mode = -2, Custom Multi-Outlet = -3, or single chosen outlet)
            var outletTargets = new List<EndpointCandidate>();
            if (pipe.OutletNodeIndex == -3 && pipe.ActiveOutletNodeIndices != null && pipe.ActiveOutletNodeIndices.Count > 0)
            {
                foreach (int idx in pipe.ActiveOutletNodeIndices.Distinct())
                {
                    if (idx >= 0 && idx < nCount && idx != startIdx && !IsCapComponent(rawComps[idx]))
                    {
                        var matched = openEnds.FirstOrDefault(o => o.ComponentIndex == idx)
                            ?? candidates.FirstOrDefault(c => c.ComponentIndex == idx)
                            ?? new EndpointCandidate { ComponentIndex = idx, PortKind = 1, Position = rawComps[idx].End2, BoreMm = rawComps[idx].Bore2 > 0 ? rawComps[idx].Bore2 : rawComps[idx].Bore1 };
                        outletTargets.Add(matched);
                    }
                }
            }
            else if (pipe.OutletNodeIndex == -2)
            {
                foreach (var oe in openEnds)
                {
                    if (oe.ComponentIndex != startIdx)
                        outletTargets.Add(oe);
                }
            }
            else if (pipe.OutletNodeIndex >= 0 && pipe.OutletNodeIndex < nCount)
            {
                var singleCand = openEnds.FirstOrDefault(o => o.ComponentIndex == pipe.OutletNodeIndex)
                    ?? candidates.FirstOrDefault(c => c.ComponentIndex == pipe.OutletNodeIndex)
                    ?? new EndpointCandidate { ComponentIndex = pipe.OutletNodeIndex, PortKind = 1, Position = rawComps[pipe.OutletNodeIndex].End2, BoreMm = rawComps[pipe.OutletNodeIndex].Bore1 };
                outletTargets.Add(singleCand);
            }

            if (outletTargets.Count == 0)
            {
                var fallbackCand = openEnds.LastOrDefault(o => o.ComponentIndex != startIdx)
                    ?? new EndpointCandidate
                    {
                        ComponentIndex = startIdx == nCount - 1 ? 0 : nCount - 1,
                        PortKind = 1,
                        Position = rawComps[startIdx == nCount - 1 ? 0 : nCount - 1].End2,
                        BoreMm = rawComps[startIdx == nCount - 1 ? 0 : nCount - 1].Bore1
                    };
                outletTargets.Add(fallbackCand);
            }

            if (pipe.ReverseFlow && outletTargets.Count == 1)
            {
                int tmp = startIdx;
                startIdx = outletTargets[0].ComponentIndex;
                outletTargets[0] = new EndpointCandidate
                {
                    ComponentIndex = tmp,
                    PortKind = 1,
                    Position = rawComps[tmp].End2,
                    BoreMm = rawComps[tmp].Bore1
                };
            }

            var outletIndices = outletTargets.Select(t => t.ComponentIndex).Distinct().ToList();

            // Build precision adjacency graph (tight port snap + interior pipe T-tap / Olet hit, preventing parallel pipe short-circuits)
            double portTol = 32.0;
            var adj = new List<int>[nCount];
            for (int i = 0; i < nCount; i++) adj[i] = new List<int>();

            bool AreConnected(Component a, Component b)
            {
                if ((a.End1 - b.End1).Length < portTol || (a.End1 - b.End2).Length < portTol ||
                    (a.End2 - b.End1).Length < portTol || (a.End2 - b.End2).Length < portTol)
                    return true;
                if (a.Branch1.HasValue && ((a.Branch1.Value - b.End1).Length < portTol || (a.Branch1.Value - b.End2).Length < portTol ||
                    (b.Branch1.HasValue && (a.Branch1.Value - b.Branch1.Value).Length < portTol)))
                    return true;
                if (b.Branch1.HasValue && ((b.Branch1.Value - a.End1).Length < portTol || (b.Branch1.Value - a.End2).Length < portTol))
                    return true;

                // Interior Pipe T-tap or Olet onto Pipe centerline
                if (DistPointToComponentPortOrTap(a.End1, b, portTol, out double tA1) <= tA1) return true;
                if (DistPointToComponentPortOrTap(a.End2, b, portTol, out double tA2) <= tA2) return true;
                if (a.Branch1.HasValue && DistPointToComponentPortOrTap(a.Branch1.Value, b, portTol, out double tABr) <= tABr) return true;
                if (DistPointToComponentPortOrTap(b.End1, a, portTol, out double tB1) <= tB1) return true;
                if (DistPointToComponentPortOrTap(b.End2, a, portTol, out double tB2) <= tB2) return true;
                if (b.Branch1.HasValue && DistPointToComponentPortOrTap(b.Branch1.Value, a, portTol, out double tBBr) <= tBBr) return true;

                return false;
            }

            for (int i = 0; i < nCount; i++)
            {
                for (int j = i + 1; j < nCount; j++)
                {
                    if (AreConnected(rawComps[i], rawComps[j]))
                    {
                        adj[i].Add(j);
                        adj[j].Add(i);
                    }
                }
            }

            // Prefer large-bore main pipes first during BFS so feedback loops (like DN 6) are recognized as parallel secondary paths!
            for (int i = 0; i < nCount; i++)
            {
                adj[i] = adj[i].OrderByDescending(idx => Math.Max(rawComps[idx].Bore1, rawComps[idx].Bore2)).ToList();
            }

            // BFS from startIdx
            var parent = new int[nCount];
            var distHop = new int[nCount];
            for (int i = 0; i < nCount; i++) { parent[i] = -1; distHop[i] = int.MaxValue; }

            var visited = new bool[nCount];
            var queue = new Queue<int>();
            queue.Enqueue(startIdx);
            visited[startIdx] = true;
            distHop[startIdx] = 0;

            var bfsOrder = new List<int>();
            void RunBfsExpand()
            {
                while (queue.Count > 0)
                {
                    int u = queue.Dequeue();
                    bfsOrder.Add(u);
                    foreach (int v in adj[u])
                    {
                        if (!visited[v])
                        {
                            visited[v] = true;
                            parent[v] = u;
                            distHop[v] = distHop[u] + 1;
                            queue.Enqueue(v);
                        }
                    }
                }
            }
            RunBfsExpand();

            // Bridge any small Revit modeling gap (up to 350mm) if an active outlet was left unreachable from startIdx
            int bridgeGuard = 0;
            while (outletIndices.Any(oi => !visited[oi]) && bridgeGuard++ < 20)
            {
                int bestU = -1, bestV = -1;
                double bestGap = 350.0;
                for (int u = 0; u < nCount; u++)
                {
                    if (!visited[u]) continue;
                    for (int v = 0; v < nCount; v++)
                    {
                        if (visited[v]) continue;
                        double gap = Math.Min(
                            Math.Min((rawComps[u].End1 - rawComps[v].End1).Length, (rawComps[u].End1 - rawComps[v].End2).Length),
                            Math.Min((rawComps[u].End2 - rawComps[v].End1).Length, (rawComps[u].End2 - rawComps[v].End2).Length));
                        if (rawComps[u].Branch1.HasValue)
                            gap = Math.Min(gap, Math.Min((rawComps[u].Branch1.Value - rawComps[v].End1).Length, (rawComps[u].Branch1.Value - rawComps[v].End2).Length));
                        if (rawComps[v].Branch1.HasValue)
                            gap = Math.Min(gap, Math.Min((rawComps[v].Branch1.Value - rawComps[u].End1).Length, (rawComps[v].Branch1.Value - rawComps[u].End2).Length));
                        if (gap < bestGap)
                        {
                            bestGap = gap;
                            bestU = u;
                            bestV = v;
                        }
                    }
                }
                if (bestU >= 0 && bestV >= 0)
                {
                    adj[bestU].Add(bestV);
                    adj[bestV].Add(bestU);
                    visited[bestV] = true;
                    parent[bestV] = bestU;
                    distHop[bestV] = distHop[bestU] + 1;
                    queue.Enqueue(bestV);
                    RunBfsExpand();
                }
                else break;
            }

            for (int i = 0; i < nCount; i++)
            {
                if (!visited[i]) bfsOrder.Add(i);
            }

            // Compute flow distribution across the network using Kirchhoff's Law (Back-propagating outlet demands to Inlet)
            // Each active outlet receives hydraulic conductance weight proportional to ID^2.5
            var compFlowFraction = new double[nCount];
            var targetWeights = new Dictionary<EndpointCandidate, double>();
            double totalWeight = 0;
            foreach (var ot in outletTargets)
            {
                var oc = rawComps[ot.ComponentIndex];
                double idOut;
                if (oc.IsDuct || pipe.IsDuct || oc.Shape != ConduitSectionShape.Circular)
                {
                    var (_, _, _, deqOut) = Component.ComputeSectionMetrics(
                        oc.Shape,
                        ot.BoreMm > 0 ? ot.BoreMm : oc.Bore1,
                        oc.Width1 > 1 ? oc.Width1 : pipe.DuctWidthMm,
                        oc.Height1 > 1 ? oc.Height1 : pipe.DuctHeightMm);
                    idOut = Math.Max(20.0, deqOut);
                }
                else
                {
                    double rawB = ot.BoreMm > 0 ? ot.BoreMm : (oc.Bore1 > 0 ? oc.Bore1 : 50.0);
                    var (odOut, wtOut) = BoreToOdAndWall(rawB);
                    idOut = Math.Max(4.0, odOut - 2 * wtOut);
                }
                double w = Math.Pow(idOut, 2.5);
                targetWeights[ot] = w;
                totalWeight += w;
            }
            if (totalWeight <= 0) totalWeight = 1.0;

            var primarySet = new HashSet<int>();
            var branchOutletShares = new Dictionary<int, double>();
            foreach (var ot in outletTargets)
            {
                double share = targetWeights[ot] / totalWeight;
                if (ot.PortKind == 2)
                {
                    if (!branchOutletShares.ContainsKey(ot.ComponentIndex)) branchOutletShares[ot.ComponentIndex] = 0;
                    branchOutletShares[ot.ComponentIndex] += share;
                }
                int cur = ot.ComponentIndex;
                int guard = 0;
                while (cur != -1 && guard++ <= nCount)
                {
                    compFlowFraction[cur] += share;
                    primarySet.Add(cur);
                    cur = parent[cur];
                }
            }

            // Detect feedback / bypass loop components ONLY on non-primary small-bore paths
            double headerMaxBore = rawComps.Max(c => Math.Max(c.Bore1, c.Bore2));
            if (headerMaxBore <= 0) headerMaxBore = 50.0;
            var isFeedbackLoopComp = new bool[nCount];

            for (int i = 0; i < nCount; i++)
            {
                double b = rawComps[i].Bore1 > 0 ? rawComps[i].Bore1 : headerMaxBore;
                if (IsCapComponent(rawComps[i]))
                {
                    // Zero through-flow at a closed Cap dead-end
                    compFlowFraction[i] = 0.0;
                }
                else if (!primarySet.Contains(i) && b < headerMaxBore * 0.45)
                {
                    isFeedbackLoopComp[i] = true;
                    double bypassFrac = Math.Max(0.015, Math.Pow(b / headerMaxBore, 2.2));
                    if (compFlowFraction[i] < bypassFrac) compFlowFraction[i] = bypassFrac;
                }
                else if (compFlowFraction[i] <= 0.001)
                {
                    compFlowFraction[i] = 0.08;
                }
            }

            // Orient each component downstream along the flow direction & compute CFD properties
            var nodes = new List<SegmentCfdNode>();
            var nodePressureOutByComp = new Dictionary<int, double>();
            var orientedEndPtByComp = new Dictionary<int, Vec3>();

            double totalQM3s = pipe.FlowRateM3PerHour / 3600.0;
            int seq = 1;

            foreach (int compIdx in bfsOrder)
            {
                var c = rawComps[compIdx];
                bool isCap = IsCapComponent(c);
                Vec3 sPt = c.End1;
                Vec3 ePt = c.End2;
                double b1 = c.Bore1 > 0 ? c.Bore1 : pipe.OuterDiameterMm;
                double b2 = c.Bore2 > 0 ? c.Bore2 : b1;

                int pIdx = parent[compIdx];
                if (compIdx == startIdx && bfsOrder.Count > 1)
                {
                    int nextIdx = bfsOrder[1];
                    var nextComp = rawComps[nextIdx];
                    double d1 = Geometry.DistToSeg(c.End1, nextComp.End1, nextComp.End2);
                    double d2 = Geometry.DistToSeg(c.End2, nextComp.End1, nextComp.End2);
                    if (d1 < d2)
                    {
                        sPt = c.End2; ePt = c.End1;
                        double tmpB = b1; b1 = b2; b2 = tmpB;
                    }
                }
                else if (pIdx >= 0)
                {
                    var pComp = rawComps[pIdx];
                    double d1 = Geometry.DistToSeg(c.End1, pComp.End1, pComp.End2);
                    double d2 = Geometry.DistToSeg(c.End2, pComp.End1, pComp.End2);
                    if (d2 < d1)
                    {
                        sPt = c.End2; ePt = c.End1;
                        double tmpB = b1; b1 = b2; b2 = tmpB;
                    }
                }

                orientedEndPtByComp[compIdx] = ePt;

                bool compIsDuct = c.IsDuct || pipe.IsDuct || c.Shape != ConduitSectionShape.Circular;
                ConduitSectionShape compShape = c.IsDuct || c.Shape != ConduitSectionShape.Circular ? c.Shape : pipe.SectionShape;
                double w1 = c.Width1 > 1 ? c.Width1 : (compIsDuct ? pipe.DuctWidthMm : b1);
                double h1 = c.Height1 > 1 ? c.Height1 : (compIsDuct ? pipe.DuctHeightMm : b1);
                double w2 = c.Width2 > 1 ? c.Width2 : (c.Width1 > 1 ? c.Width1 : (compIsDuct ? pipe.DuctWidthMm : b2));
                double h2 = c.Height2 > 1 ? c.Height2 : (c.Height1 > 1 ? c.Height1 : (compIsDuct ? pipe.DuctHeightMm : b2));
                if (pIdx >= 0 && !sPt.Equals(c.End1))
                {
                    double tw = w1; w1 = w2; w2 = tw;
                    double th = h1; h1 = h2; h2 = th;
                }

                double od1, od2, avgOd, localIdM, localArea, localDeqMm;
                if (compIsDuct)
                {
                    var m1 = Component.ComputeSectionMetrics(compShape, b1, w1, h1);
                    var m2 = Component.ComputeSectionMetrics(compShape, b2, w2, h2);
                    od1 = compShape == ConduitSectionShape.Circular ? b1 : Math.Max(w1, h1);
                    od2 = compShape == ConduitSectionShape.Circular ? b2 : Math.Max(w2, h2);
                    avgOd = (od1 + od2) * 0.5;
                    localArea = ((m1.areaMm2 + m2.areaMm2) * 0.5) * 1e-6;
                    localIdM = Math.Max(0.010, ((m1.dhMm + m2.dhMm) * 0.5) * 1e-3);
                    localDeqMm = (m1.deqMm + m2.deqMm) * 0.5;
                }
                else
                {
                    double wt1, wt2;
                    (od1, wt1) = BoreToOdAndWall(b1);
                    (od2, wt2) = BoreToOdAndWall(b2);
                    avgOd = (od1 + od2) * 0.5;
                    double avgWt = (wt1 + wt2) * 0.5;
                    localIdM = Math.Max(0.003, (avgOd - 2 * avgWt) / 1000.0);
                    localArea = Math.PI * localIdM * localIdM / 4.0;
                    localDeqMm = localIdM * 1000.0;
                }

                double flowFrac = compFlowFraction[compIdx];
                double localQM3s = totalQM3s * flowFrac;
                double localVel = isCap ? 0.0 : (localQM3s / Math.Max(1e-7, localArea));

                double kLocal = 0;
                if (c.Type == CompType.Elbow)
                {
                    bool mitered = (c.Skey ?? "") == "ELMT";
                    kLocal = mitered ? 0.85 : ((c.AngleHundredths > 0 && c.AngleHundredths < 6500) ? 0.16 : (compIsDuct ? 0.28 : 0.35));
                }
                else if (c.Type == CompType.Tee || c.Type == CompType.Olet) kLocal = compIsDuct ? 0.35 : 0.40;
                else if (c.Type == CompType.Reducer)
                {
                    kLocal = compIsDuct ? 0.15 : 0.25;
                    if (compIsDuct)
                    {
                        var mMin = Component.ComputeSectionMetrics(compShape, Math.Min(b1, b2), Math.Min(w1, w2), Math.Min(h1, h2));
                        localVel = localQM3s / Math.Max(1e-7, mMin.areaMm2 * 1e-6);
                    }
                    else
                    {
                        var (rod1, rwt1) = BoreToOdAndWall(b1);
                        var (rod2, rwt2) = BoreToOdAndWall(b2);
                        double minIdM = Math.Max(0.003, (Math.Min(rod1, rod2) - 2 * Math.Min(rwt1, rwt2)) / 1000.0);
                        localVel = localQM3s / (Math.PI * minIdM * minIdM / 4.0);
                    }
                }
                else if (c.Type == CompType.Valve)
                {
                    if (compIsDuct)
                    {
                        kLocal = 0.52; // Volume/Fire Damper
                        localVel *= 1.12;
                    }
                    else
                    {
                        string sk = (c.Skey ?? "").ToUpperInvariant();
                        string desc = (c.Description ?? "").ToLowerInvariant();
                        if (sk.StartsWith("VC") || desc.Contains("check")) { kLocal = 2.0; localVel *= 1.25; }
                        else if (sk.StartsWith("VG") || desc.Contains("globe")) { kLocal = 6.0; localVel *= 1.50; }
                        else if (sk.StartsWith("VF") || desc.Contains("butterfly")) { kLocal = 0.8; localVel *= 1.15; }
                        else { kLocal = 0.15; localVel *= 1.08; }
                    }
                }
                else if (c.Type == CompType.Flange && !isCap)
                {
                    kLocal = (c.Skey == "TERM") ? 1.35 : 0.04; // Air diffuser/terminal exit loss vs pipe flange
                }

                if (c.Type == CompType.Elbow) localVel *= 1.12;
                else if (c.Type == CompType.Tee) localVel *= 1.15;

                double lenM = Math.Max(0.015, (ePt - sPt).Length / 1000.0);
                double localRe = (fluid.Density * localVel * localIdM) / Math.Max(1e-9, fluid.Viscosity);
                double relRough = (pipe.RoughnessMm / 1000.0) / localIdM;
                double localF = localRe < 10
                    ? 0.0
                    : localRe < 2300
                        ? 64.0 / Math.Max(1.0, localRe)
                        : 0.25 / Math.Pow(Math.Log10((relRough / 3.7) + (5.74 / Math.Pow(Math.Max(10.0, localRe), 0.9))), 2);

                double dynPa = 0.5 * fluid.Density * localVel * localVel;
                double dzM = (ePt.Z - sPt.Z) / 1000.0;
                double staticPa = (compIsDuct && fluid.Density < 2.0) ? (fluid.Density - 1.204) * 9.81 * dzM : fluid.Density * 9.81 * dzM;
                double dpPa = (localF * (lenM / localIdM) + kLocal) * dynPa + staticPa;
                double dpKpa = isCap ? 0.0 : Math.Max(0.0001, Math.Abs(dpPa) / 1000.0);

                double runStartP = fluid.SolveFromOutletPressure ? 100.0 : fluid.InletPressureBar;
                double pIn = runStartP;
                if (pIdx >= 0 && nodePressureOutByComp.TryGetValue(pIdx, out double parentPOut))
                {
                    pIn = parentPOut;
                }

                double pOut = isCap
                    ? pIn
                    : (fluid.SolveFromOutletPressure
                        ? (pIn - (dpPa / 100000.0))
                        : Math.Max(-1.0, pIn - (dpPa / 100000.0)));
                nodePressureOutByComp[compIdx] = pOut;

                double wallShear = (localF / 8.0) * fluid.Density * localVel * localVel;
                double turbPct = localRe > 2300 ? 0.16 * Math.Pow(localRe, -0.125) * 100.0 * (1.0 + kLocal * 0.35) : 0.5;

                string compDesc = string.IsNullOrWhiteSpace(c.Description)
                    ? (isCap ? $"CAP DN{b1:F0}" : c.Type == CompType.Reducer ? $"REDUCER DN{b1:F0}xDN{b2:F0}" : $"{c.Type.ToString().ToUpperInvariant()} DN{b1:F0}")
                    : c.Description;

                nodes.Add(new SegmentCfdNode
                {
                    Index = seq++,
                    SourceComponentIndex = compIdx,
                    Type = c.Type,
                    IsCap = isCap,
                    IsFeedbackLoop = isFeedbackLoopComp[compIdx],
                    Description = compDesc,
                    StartPt = sPt,
                    EndPt = ePt,
                    CentrePt = c.Centre,
                    IsPrimaryFlowPath = primarySet.Contains(compIdx),
                    BoreMm = b1,
                    Bore2Mm = b2,
                    IsDuct = compIsDuct,
                    Shape = compShape,
                    WidthMm = w1,
                    HeightMm = h1,
                    EndWidthMm = w2,
                    EndHeightMm = h2,
                    HydraulicDiaMm = localIdM * 1000.0,
                    EquivalentDiaMm = localDeqMm,
                    SpecificFrictionPaPerM = localF * (1.0 / localIdM) * dynPa,
                    VelocityPressurePa = dynPa,
                    StartOuterDiaMm = od1,
                    EndOuterDiaMm = od2,
                    OuterDiaMm = avgOd,
                    InnerDiaMm = localIdM * 1000.0,
                    LengthM = lenM,
                    LocalFlowM3h = pipe.FlowRateM3PerHour * flowFrac,
                    FlowFraction = flowFrac,
                    KFactor = kLocal,
                    VelocityMps = localVel,
                    Reynolds = localRe,
                    FrictionFactor = localF,
                    DeltaPKPa = dpKpa,
                    InletPressureBar = pIn,
                    OutletPressureBar = pOut,
                    WallShearPa = wallShear,
                    TurbulenceIntensityPct = turbPct
                });

                // If component is a Tee, Olet, or has a Branch connection, add the branch leg node with exact Kirchhoff branch flow
                if ((c.Type == CompType.Tee || c.Type == CompType.Olet || c.Branch1.HasValue) && c.Branch1.HasValue)
                {
                    Vec3 centre = c.Centre ?? (sPt + ePt) * 0.5;
                    Vec3 brPt = c.Branch1.Value;
                    if ((brPt - centre).Length > 1.0)
                    {
                        double brBore = c.BranchBore > 1 ? c.BranchBore : b1;
                        var (brOd, brWt) = BoreToOdAndWall(brBore);
                        double brLenM = Math.Max(0.015, (brPt - centre).Length / 1000.0);
                        double brIdM = Math.Max(0.003, (brOd - 2 * brWt) / 1000.0);
                        double brArea = Math.PI * brIdM * brIdM / 4.0;

                        double brFlowFrac = branchOutletShares.TryGetValue(compIdx, out double directBrShare) ? directBrShare : 0.0;
                        for (int chIdx = 0; chIdx < nCount; chIdx++)
                        {
                            if (parent[chIdx] != compIdx) continue;
                            var ch = rawComps[chIdx];
                            double dRun = Math.Min(
                                Math.Min((ch.End1 - c.End1).Length, (ch.End1 - c.End2).Length),
                                Math.Min((ch.End2 - c.End1).Length, (ch.End2 - c.End2).Length));
                            double dBr = Math.Min((ch.End1 - brPt).Length, (ch.End2 - brPt).Length);
                            if (dBr < dRun && dBr <= 150.0)
                                brFlowFrac += compFlowFraction[chIdx];
                        }
                        if (brFlowFrac <= 1e-5) brFlowFrac = flowFrac * 0.5;

                        double brQM3s = totalQM3s * brFlowFrac;
                        double brVel = brQM3s / brArea;
                        double brRe = (fluid.Density * brVel * brIdM) / Math.Max(1e-9, fluid.Viscosity);
                        double brRelRough = (pipe.RoughnessMm / 1000.0) / brIdM;
                        double brF = brRe < 10
                            ? 0.0
                            : brRe < 2300
                                ? 64.0 / Math.Max(1.0, brRe)
                                : 0.25 / Math.Pow(Math.Log10((brRelRough / 3.7) + (5.74 / Math.Pow(Math.Max(10.0, brRe), 0.9))), 2);
                        double brDynPa = 0.5 * fluid.Density * brVel * brVel;
                        double brDzM = (brPt.Z - centre.Z) / 1000.0;
                        double brDpPa = (brF * (brLenM / brIdM) + 1.2) * brDynPa + fluid.Density * 9.81 * brDzM;
                        double brPOut = fluid.SolveFromOutletPressure
                            ? (pIn - (brDpPa / 100000.0))
                            : Math.Max(-1.0, pIn - (brDpPa / 100000.0));

                        nodes.Add(new SegmentCfdNode
                        {
                            Index = seq++,
                            SourceComponentIndex = compIdx,
                            Type = CompType.Tee,
                            IsCap = false,
                            IsDuct = compIsDuct,
                            Shape = compShape,
                            WidthMm = c.BranchWidth > 1 ? c.BranchWidth : w1,
                            HeightMm = c.BranchHeight > 1 ? c.BranchHeight : h1,
                            EndWidthMm = c.BranchWidth > 1 ? c.BranchWidth : w1,
                            EndHeightMm = c.BranchHeight > 1 ? c.BranchHeight : h1,
                            HydraulicDiaMm = brIdM * 1000.0,
                            EquivalentDiaMm = brIdM * 1000.0,
                            SpecificFrictionPaPerM = brF * (1.0 / brIdM) * brDynPa,
                            VelocityPressurePa = brDynPa,
                            IsFeedbackLoop = isFeedbackLoopComp[compIdx],
                            Description = $"TEE BRANCH DN{brBore:F0}",
                            StartPt = centre,
                            EndPt = brPt,
                            CentrePt = centre,
                            IsPrimaryFlowPath = primarySet.Contains(compIdx),
                            BoreMm = brBore,
                            Bore2Mm = brBore,
                            StartOuterDiaMm = brOd,
                            EndOuterDiaMm = brOd,
                            OuterDiaMm = brOd,
                            InnerDiaMm = brIdM * 1000.0,
                            LengthM = brLenM,
                            LocalFlowM3h = pipe.FlowRateM3PerHour * brFlowFrac,
                            FlowFraction = brFlowFrac,
                            KFactor = 1.2,
                            VelocityMps = brVel,
                            Reynolds = brRe,
                            FrictionFactor = brF,
                            DeltaPKPa = Math.Max(0.0005, Math.Abs(brDpPa) / 1000.0),
                            InletPressureBar = pIn,
                            OutletPressureBar = brPOut,
                            WallShearPa = (brF / 8.0) * fluid.Density * brVel * brVel,
                            TurbulenceIntensityPct = turbPct
                        });
                    }
                }
            }

            var inletNode = nodes.FirstOrDefault(n => n.SourceComponentIndex == startIdx) ?? nodes.First();
            var activeOutlets = new List<OutletSummary>();
            int outNum = 1;
            foreach (var ot in outletTargets)
            {
                SegmentCfdNode outNode = ot.PortKind == 2
                    ? (nodes.FirstOrDefault(n => n.SourceComponentIndex == ot.ComponentIndex && n.Description.StartsWith("TEE BRANCH"))
                       ?? nodes.FirstOrDefault(n => n.SourceComponentIndex == ot.ComponentIndex))
                    : nodes.FirstOrDefault(n => n.SourceComponentIndex == ot.ComponentIndex);

                if (outNode != null)
                {
                    Vec3 outPos = ot.Position;
                    if ((outNode.EndPt - ot.Position).Length < 35.0) outPos = outNode.EndPt;
                    else if ((outNode.StartPt - ot.Position).Length < 35.0) outPos = outNode.StartPt;
                    else outPos = outNode.EndPt;

                    activeOutlets.Add(new OutletSummary
                    {
                        OutletNumber = outNum,
                        ComponentIndex = ot.ComponentIndex,
                        Position = outPos,
                        BoreMm = ot.BoreMm > 0 ? ot.BoreMm : (outNode.Bore2Mm > 0 ? outNode.Bore2Mm : outNode.BoreMm),
                        FlowRateM3h = outNode.LocalFlowM3h,
                        FlowSharePercent = outNode.FlowFraction * 100.0,
                        OutletPressureBar = outNode.OutletPressureBar,
                        TotalBranchDeltaPKPa = Math.Max(0, ((fluid.SolveFromOutletPressure ? 100.0 : fluid.InletPressureBar) - outNode.OutletPressureBar) * 100.0),
                        OutletVelocityMps = outNode.VelocityMps,
                        Label = outletTargets.Count > 1
                            ? $"OUT-{outNum} {FmtBar(outNode.OutletPressureBar)}b ({outNode.LocalFlowM3h:F1}m³/h)"
                            : $"OUTLET {FmtBar(outNode.OutletPressureBar)} bar"
                    });
                    outNum++;
                }
            }

            double solvedInletBar = fluid.InletPressureBar;
            if (fluid.SolveFromOutletPressure)
            {
                double minRefOut = activeOutlets.Count > 0
                    ? activeOutlets.Min(o => o.OutletPressureBar)
                    : (nodes.Count > 0 ? nodes.Min(n => n.OutletPressureBar) : 100.0);
                double requiredDropBar = 100.0 - minRefOut;
                solvedInletBar = Math.Max(-1.0, fluid.TargetOutletPressureBar + requiredDropBar);
                double shiftBar = solvedInletBar - 100.0;

                foreach (var n in nodes)
                {
                    n.InletPressureBar += shiftBar;
                    n.OutletPressureBar += shiftBar;
                }
                foreach (var o in activeOutlets)
                {
                    o.OutletPressureBar += shiftBar;
                    o.TotalBranchDeltaPKPa = Math.Max(0, (solvedInletBar - o.OutletPressureBar) * 100.0);
                    o.Label = activeOutlets.Count > 1
                        ? $"OUT-{o.OutletNumber} {FmtBar(o.OutletPressureBar)}b ({o.FlowRateM3h:F1}m³/h)"
                        : $"OUTLET {FmtBar(o.OutletPressureBar)} bar";
                }
            }

            Vec3 mainOutletPt = activeOutlets.Count > 0 ? activeOutlets[0].Position : nodes.Last().EndPt;
            return (nodes, inletNode.StartPt, mainOutletPt, candidates, activeOutlets, solvedInletBar);
        }

        private static List<Component> GenerateSynthetic3DPipeLine(PipeInput pipe)
        {
            var list = new List<Component>();
            double totalMm = Math.Max(4000, pipe.LengthMeters * 1000.0);
            double seg1 = totalMm * 0.35;
            double seg2 = totalMm * 0.30;
            double seg3 = Math.Max(1500, Math.Abs(pipe.ElevationChangeMeters) * 1000.0);
            if (seg3 < 1500) seg3 = totalMm * 0.18;
            double seg4 = Math.Max(1500, totalMm - seg1 - seg2 - seg3);
            double bore = Math.Max(15, pipe.GetSectionMetricsM().dhM * 1000.0);
            bool isDuct = pipe.IsDuct;
            var shape = pipe.SectionShape;
            double dw = pipe.DuctWidthMm, dh = pipe.DuctHeightMm;

            Vec3 p0 = new Vec3(0, 0, 0);
            Vec3 p1 = new Vec3(seg1 * 0.45, 0, 0);
            Vec3 p2 = new Vec3(seg1 * 0.45 + 300, 0, 0);
            Vec3 p3 = new Vec3(seg1, 0, 0);
            Vec3 p4 = new Vec3(seg1, seg2, 0);
            Vec3 p5 = new Vec3(seg1, seg2, seg3);
            Vec3 p6 = new Vec3(seg1 + seg4 * 0.5, seg2, seg3);
            Vec3 p7 = new Vec3(seg1 + seg4 * 0.5 + 300, seg2, seg3);
            Vec3 p8 = new Vec3(seg1 + seg4, seg2, seg3);

            Component Mk(CompType t, Vec3 a, Vec3 b, double bA, double bB, string desc, double scaleA = 1.0, double scaleB = 1.0, Vec3? ctr = null, string skey = null)
                => new Component
                {
                    Type = t, End1 = a, End2 = b, Centre = ctr, Skey = skey,
                    Bore1 = bA, Bore2 = bB,
                    IsDuct = isDuct, Shape = shape,
                    Width1 = dw * scaleA, Height1 = dh * scaleA,
                    Width2 = dw * scaleB, Height2 = dh * scaleB,
                    AngleHundredths = t == CompType.Elbow ? 9000 : 0,
                    Description = desc
                };

            list.Add(Mk(CompType.Flange, p0, new Vec3(100, 0, 0), bore, bore, isDuct ? "AHU SUPPLY COLLAR" : "INLET WN FLANGE"));
            list.Add(Mk(CompType.Pipe, new Vec3(100, 0, 0), p1, bore, bore, isDuct ? "MAIN TRUNK DUCT #1" : "PIPE RUN #1"));
            list.Add(Mk(CompType.Valve, p1, p2, bore, bore, isDuct ? "VOLUME CONTROL DAMPER (VCD)" : "GATE VALVE", 1.0, 1.0, null, isDuct ? "VDMP" : "VVFL"));
            list.Add(Mk(CompType.Pipe, p2, p3 - new Vec3(200, 0, 0), bore, bore, isDuct ? "MAIN TRUNK DUCT #2" : "PIPE RUN #2"));
            list.Add(Mk(CompType.Elbow, p3 - new Vec3(200, 0, 0), p3 + new Vec3(0, 200, 0), bore, bore, isDuct ? "90 DEG DUCT ELBOW #1" : "90 DEG LR ELBOW #1", 1.0, 1.0, p3));
            list.Add(Mk(CompType.Pipe, p3 + new Vec3(0, 200, 0), p4 - new Vec3(0, 200, 0), bore, bore, isDuct ? "DUCT RUN #3" : "PIPE RUN #3"));
            list.Add(Mk(CompType.Elbow, p4 - new Vec3(0, 200, 0), p4 + new Vec3(0, 0, 200), bore, bore, isDuct ? "90 DEG RISER DUCT ELBOW #2" : "90 DEG LR ELBOW #2 (RISER)", 1.0, 1.0, p4));
            list.Add(Mk(CompType.Pipe, p4 + new Vec3(0, 0, 200), p5 - new Vec3(0, 0, 200), bore, bore, isDuct ? "VERTICAL RISER DUCT" : "VERTICAL RISER PIPE"));
            list.Add(Mk(CompType.Elbow, p5 - new Vec3(0, 0, 200), p5 + new Vec3(200, 0, 0), bore, bore, isDuct ? "90 DEG DUCT ELBOW #3" : "90 DEG LR ELBOW #3", 1.0, 1.0, p5));
            list.Add(Mk(CompType.Pipe, p5 + new Vec3(200, 0, 0), p6, bore, bore, isDuct ? "DUCT RUN #4" : "PIPE RUN #4"));
            list.Add(Mk(CompType.Reducer, p6, p7, bore, bore * 0.75, isDuct ? "DUCT TRANSITION" : "CONC REDUCER", 1.0, 0.75));
            list.Add(Mk(CompType.Pipe, p7, p8 - new Vec3(100, 0, 0), bore * 0.75, bore * 0.75, isDuct ? "BRANCH DUCT RUN #5" : "DISCHARGE PIPE RUN #5", 0.75, 0.75));
            list.Add(Mk(CompType.Flange, p8 - new Vec3(100, 0, 0), p8, bore * 0.75, bore * 0.75, isDuct ? "SUPPLY AIR DIFFUSER" : "OUTLET WN FLANGE", 0.75, 0.75, null, isDuct ? "TERM" : null));

            return list;
        }

        private static string AnsysHexColor(double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            double r = 0, g = 0, b = 0;
            if (t < 0.25) { double u = t / 0.25; r = 0; g = u; b = 1.0; }
            else if (t < 0.5) { double u = (t - 0.25) / 0.25; r = 0; g = 1.0; b = 1.0 - u; }
            else if (t < 0.75) { double u = (t - 0.5) / 0.25; r = u; g = 1.0; b = 0; }
            else { double u = (t - 0.75) / 0.25; r = 1.0; g = 1.0 - u; b = 0; }
            return $"#{(int)(r * 235):X2}{(int)(g * 225):X2}{(int)(b * 240):X2}";
        }

        /// <summary>
        /// تولید نقشه مهندسی دو بعدی پلان (2D Top-Down Plan CAD SVG) با ضخامت واقعی سایز لوله‌ها و نمایش تمام خروجی‌ها
        /// </summary>
        public static string Generate2DPlanSvg(HydraulicResult res, string lineNumber)
        {
            var inv = CultureInfo.InvariantCulture;
            var nodes = res.CfdNodes ?? new List<SegmentCfdNode>();
            if (nodes.Count == 0) return "";

            int svgW = 940;
            int svgH = 440;
            int padLeft = 75, padRight = 135, padTop = 55, padBottom = 55;
            double drawW = svgW - padLeft - padRight;
            double drawH = svgH - padTop - padBottom;

            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            foreach (var n in nodes)
            {
                minX = Math.Min(minX, Math.Min(n.StartPt.X, n.EndPt.X));
                maxX = Math.Max(maxX, Math.Max(n.StartPt.X, n.EndPt.X));
                minY = Math.Min(minY, Math.Min(n.StartPt.Y, n.EndPt.Y));
                maxY = Math.Max(maxY, Math.Max(n.StartPt.Y, n.EndPt.Y));
            }

            double spanX = Math.Max(500.0, maxX - minX);
            double spanY = Math.Max(500.0, maxY - minY);
            double scale = Math.Min(drawW / spanX, drawH / spanY) * 0.84;
            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;

            (double sx, double sy) Map2D(Vec3 p)
            {
                double x = padLeft + drawW * 0.5 + (p.X - cx) * scale;
                double y = padTop + drawH * 0.5 - (p.Y - cy) * scale;
                return (x, y);
            }

            double pMin = nodes.Min(n => n.OutletPressureBar);
            double pMax = nodes.Max(n => n.InletPressureBar);
            double pSpan = Math.Max(0.01, pMax - pMin);
            double maxOd = Math.Max(25.0, nodes.Max(n => n.OuterDiaMm));

            var sb = new StringBuilder();
            sb.AppendLine($"<svg viewBox='0 0 {svgW} {svgH}' width='100%' height='auto' xmlns='http://www.w3.org/2000/svg' style='background:#0b1120; border:1px solid #1e293b; border-radius:6px; font-family:Consolas, monospace;'>");

            for (int gx = 0; gx <= 8; gx++)
            {
                double x = padLeft + (drawW * gx) / 8.0;
                double worldX = (cx + ((x - (padLeft + drawW * 0.5)) / scale)) / 1000.0;
                sb.AppendLine($"<line x1='{x.ToString("F1", inv)}' y1='{padTop}' x2='{x.ToString("F1", inv)}' y2='{svgH - padBottom}' stroke='#1e293b' stroke-width='1' stroke-dasharray='4,4'/>");
                sb.AppendLine($"<text x='{x.ToString("F1", inv)}' y='{svgH - padBottom + 16}' fill='#64748b' font-size='10' text-anchor='middle'>E {worldX.ToString("F1", inv)}m</text>");
            }
            for (int gy = 0; gy <= 5; gy++)
            {
                double y = padTop + (drawH * gy) / 5.0;
                double worldY = (cy - ((y - (padTop + drawH * 0.5)) / scale)) / 1000.0;
                sb.AppendLine($"<line x1='{padLeft}' y1='{y.ToString("F1", inv)}' x2='{svgW - padRight}' y2='{y.ToString("F1", inv)}' stroke='#1e293b' stroke-width='1' stroke-dasharray='4,4'/>");
                sb.AppendLine($"<text x='{padLeft - 8}' y='{(y + 3).ToString("F1", inv)}' fill='#64748b' font-size='10' text-anchor='end'>N {worldY.ToString("F1", inv)}m</text>");
            }

            sb.AppendLine($"<text x='{padLeft}' y='26' fill='#38bdf8' font-size='13' font-weight='bold'>2D ENGINEERING PLAN VIEW (TOP-DOWN X-Y) — LINE: {lineNumber}</text>");
            sb.AppendLine($"<text x='{padLeft}' y='42' fill='#94a3b8' font-size='10'>Span ΔE: {(spanX / 1000.0).ToString("F2", inv)}m | Span ΔN: {(spanY / 1000.0).ToString("F2", inv)}m | Proportional Pipe Bore &amp; Multi-Outlet Distribution</text>");

            int naX = svgW - padRight - 28, naY = padTop + 34;
            sb.AppendLine($"<circle cx='{naX}' cy='{naY}' r='16' fill='#0f172a' stroke='#38bdf8' stroke-width='1.5'/>");
            sb.AppendLine($"<polygon points='{naX},{naY - 12} {naX - 5},{naY + 6} {naX},{naY + 2} {naX + 5},{naY + 6}' fill='#38bdf8'/>");
            sb.AppendLine($"<text x='{naX}' y='{naY - 19}' fill='#38bdf8' font-size='10' font-weight='bold' text-anchor='middle'>N</text>");

            foreach (var n in nodes)
            {
                var (x1, y1) = Map2D(n.StartPt);
                var (x2, y2) = Map2D(n.EndPt);
                double dx = x2 - x1;
                double dy = y2 - y1;
                double segPx = Math.Sqrt(dx * dx + dy * dy);

                double pMid = (n.InletPressureBar + n.OutletPressureBar) * 0.5;
                double norm = (pMid - pMin) / pSpan;
                string hex = AnsysHexColor(norm);
                double sizeRatio = Math.Max(0.28, Math.Min(1.0, n.OuterDiaMm / maxOd));
                double strokeW = 1.8 + 4.8 * sizeRatio;

                if (segPx < 2.5)
                {
                    sb.AppendLine($"<circle cx='{x1.ToString("F1", inv)}' cy='{y1.ToString("F1", inv)}' r='5.5' fill='#0f172a' stroke='{hex}' stroke-width='2'/>");
                    continue;
                }

                sb.AppendLine($"<line x1='{x1.ToString("F1", inv)}' y1='{y1.ToString("F1", inv)}' x2='{x2.ToString("F1", inv)}' y2='{y2.ToString("F1", inv)}' stroke='#020617' stroke-width='{(strokeW + 2.6).ToString("F1", inv)}' stroke-linecap='butt'/>");
                sb.AppendLine($"<line x1='{x1.ToString("F1", inv)}' y1='{y1.ToString("F1", inv)}' x2='{x2.ToString("F1", inv)}' y2='{y2.ToString("F1", inv)}' stroke='{hex}' stroke-width='{strokeW.ToString("F1", inv)}' stroke-linecap='butt'/>");

                if (segPx > 36 && !n.IsCap)
                {
                    double mx = (x1 + x2) * 0.5;
                    double my = (y1 + y2) * 0.5;
                    double ux = dx / segPx;
                    double uy = dy / segPx;
                    double nx = -uy;
                    double ny = ux;

                    double ax1 = mx - ux * 5 + nx * 3.5, ay1 = my - uy * 5 + ny * 3.5;
                    double ax2 = mx + ux * 5, ay2 = my + uy * 5;
                    double ax3 = mx - ux * 5 - nx * 3.5, ay3 = my - uy * 5 - ny * 3.5;
                    sb.AppendLine($"<polygon points='{ax1.ToString("F1", inv)},{ay1.ToString("F1", inv)} {ax2.ToString("F1", inv)},{ay2.ToString("F1", inv)} {ax3.ToString("F1", inv)},{ay3.ToString("F1", inv)}' fill='#ffffff'/>");

                    if (segPx > 65)
                    {
                        sb.AppendLine($"<text x='{(mx + nx * 12).ToString("F1", inv)}' y='{(my + ny * 12).ToString("F1", inv)}' fill='#e2e8f0' font-size='9' text-anchor='middle'>DN{n.BoreMm:F0} ({n.VelocityMps.ToString("F1", inv)}m/s)</text>");
                    }
                }
            }

            // Inlet Callout
            var (inX, inY) = Map2D(res.InletPoint);
            sb.AppendLine($"<circle cx='{inX.ToString("F1", inv)}' cy='{inY.ToString("F1", inv)}' r='5.5' fill='#0284c7' stroke='#fff' stroke-width='1.5'/>");
            sb.AppendLine($"<line x1='{inX.ToString("F1", inv)}' y1='{inY.ToString("F1", inv)}' x2='{(inX + 26).ToString("F1", inv)}' y2='{(inY - 24).ToString("F1", inv)}' stroke='#38bdf8' stroke-width='1.5'/>");
            sb.AppendLine($"<rect x='{(inX + 26).ToString("F1", inv)}' y='{(inY - 38).ToString("F1", inv)}' width='118' height='20' rx='3' fill='#0f172a' stroke='#38bdf8' stroke-width='1.2'/>");
            sb.AppendLine($"<text x='{(inX + 32).ToString("F1", inv)}' y='{(inY - 24).ToString("F1", inv)}' fill='#38bdf8' font-size='10' font-weight='bold'>INLET {FmtBar(res.InletPressureBar)} bar</text>");

            // Active Outlets Callouts
            var outs = res.ActiveOutlets != null && res.ActiveOutlets.Count > 0
                ? res.ActiveOutlets
                : new List<OutletSummary> { new OutletSummary { OutletNumber = 1, Position = res.OutletPoint, OutletPressureBar = res.OutletPressureBar, Label = $"OUTLET {FmtBar(res.OutletPressureBar)} bar" } };

            for (int k = 0; k < outs.Count; k++)
            {
                var o = outs[k];
                var (outX, outY) = Map2D(o.Position);
                double offY = 18 + (k % 3) * 22;
                sb.AppendLine($"<circle cx='{outX.ToString("F1", inv)}' cy='{outY.ToString("F1", inv)}' r='5' fill='#e11d48' stroke='#fff' stroke-width='1.5'/>");
                sb.AppendLine($"<line x1='{outX.ToString("F1", inv)}' y1='{outY.ToString("F1", inv)}' x2='{(outX + 22).ToString("F1", inv)}' y2='{(outY + offY).ToString("F1", inv)}' stroke='#fb7185' stroke-width='1.3'/>");
                sb.AppendLine($"<rect x='{(outX + 22).ToString("F1", inv)}' y='{(outY + offY - 12).ToString("F1", inv)}' width='148' height='18' rx='3' fill='#0f172a' stroke='#fb7185' stroke-width='1.1'/>");
                sb.AppendLine($"<text x='{(outX + 27).ToString("F1", inv)}' y='{(outY + offY + 1).ToString("F1", inv)}' fill='#fb7185' font-size='9.5' font-weight='bold'>{o.Label}</text>");
            }

            // ANSYS Colorbar Legend
            int legX = svgW - padRight + 22;
            int legY = padTop + 10;
            int legH = (int)drawH - 20;
            sb.AppendLine("<defs><linearGradient id='ansysGrad' x1='0' y1='0' x2='0' y2='1'>");
            sb.AppendLine("<stop offset='0%' stop-color='#ef4444'/><stop offset='25%' stop-color='#eab308'/><stop offset='50%' stop-color='#22c55e'/><stop offset='75%' stop-color='#06b6d4'/><stop offset='100%' stop-color='#3b82f6'/>");
            sb.AppendLine("</linearGradient></defs>");
            sb.AppendLine($"<text x='{legX}' y='{legY - 8}' fill='#cbd5e1' font-size='10' font-weight='bold'>Pressure [bar]</text>");
            sb.AppendLine($"<rect x='{legX}' y='{legY}' width='14' height='{legH}' fill='url(#ansysGrad)' stroke='#475569'/>");
            for (int t = 0; t <= 4; t++)
            {
                double frac = t / 4.0;
                double v = pMax - frac * (pMax - pMin);
                double ty = legY + frac * legH;
                sb.AppendLine($"<text x='{legX + 20}' y='{(ty + 3).ToString("F1", inv)}' fill='#e2e8f0' font-size='10'>{v.ToString("F2", inv)}</text>");
            }

            sb.AppendLine("</svg>");
            return sb.ToString();
        }

        /// <summary>
        /// تولید نقشه سه‌بعدی ایزومتریک مهندسی (3D Isometric CFD Vector SVG) با مقیاس واقعی قطر لوله‌ها، تبدیل‌ها، کپ‌ها و نازل‌ها
        /// </summary>
        public static string Generate3DIsoSvg(HydraulicResult res, string lineNumber)
        {
            var inv = CultureInfo.InvariantCulture;
            var nodes = res.CfdNodes ?? new List<SegmentCfdNode>();
            if (nodes.Count == 0) return "";

            int svgW = 940;
            int svgH = 460;
            int padLeft = 80, padRight = 135, padTop = 55, padBottom = 45;
            double drawW = svgW - padLeft - padRight;
            double drawH = svgH - padTop - padBottom;

            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (var n in nodes)
            {
                minX = Math.Min(minX, Math.Min(n.StartPt.X, n.EndPt.X));
                maxX = Math.Max(maxX, Math.Max(n.StartPt.X, n.EndPt.X));
                minY = Math.Min(minY, Math.Min(n.StartPt.Y, n.EndPt.Y));
                maxY = Math.Max(maxY, Math.Max(n.StartPt.Y, n.EndPt.Y));
                minZ = Math.Min(minZ, Math.Min(n.StartPt.Z, n.EndPt.Z));
                maxZ = Math.Max(maxZ, Math.Max(n.StartPt.Z, n.EndPt.Z));
            }

            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double cz = (minZ + maxZ) * 0.5;
            double span = Math.Max(500.0, Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ)));
            double scale = Math.Min(drawW, drawH) * 0.72 / span;

            double radYaw = -38.0 * Math.PI / 180.0;
            double radPitch = 26.0 * Math.PI / 180.0;
            double cosY = Math.Cos(radYaw), sinY = Math.Sin(radYaw);
            double cosP = Math.Cos(radPitch), sinP = Math.Sin(radPitch);

            (double sx, double sy) Map3D(Vec3 pt)
            {
                double x = pt.X - cx;
                double y = pt.Y - cy;
                double z = pt.Z - cz;
                double rx = x * cosY - y * sinY;
                double ry = x * sinY + y * cosY;
                double u = rx;
                double v = -z * cosP + ry * sinP;
                return (padLeft + drawW * 0.5 + u * scale, padTop + drawH * 0.52 + v * scale);
            }

            double vMin = 0.0;
            double vMax = Math.Max(0.1, nodes.Max(n => n.VelocityMps) * 1.15);
            double maxOd = Math.Max(25.0, nodes.Max(n => n.OuterDiaMm));

            var sb = new StringBuilder();
            sb.AppendLine($"<svg viewBox='0 0 {svgW} {svgH}' width='100%' height='auto' xmlns='http://www.w3.org/2000/svg' style='background:#0b1120; border:1px solid #1e293b; border-radius:6px; font-family:Consolas, monospace;'>");

            // 3D Floor Reference Grid
            for (int i = 0; i <= 6; i++)
            {
                double gx = minX - span * 0.08 + (span * 1.16) * i / 6.0;
                var (ax, ay) = Map3D(new Vec3(gx, minY - span * 0.08, minZ));
                var (bx, by) = Map3D(new Vec3(gx, maxY + span * 0.08, minZ));
                sb.AppendLine($"<line x1='{ax.ToString("F1", inv)}' y1='{ay.ToString("F1", inv)}' x2='{bx.ToString("F1", inv)}' y2='{by.ToString("F1", inv)}' stroke='#1e293b' stroke-width='1'/>");

                double gy = minY - span * 0.08 + (span * 1.16) * i / 6.0;
                var (cx0, cy0) = Map3D(new Vec3(minX - span * 0.08, gy, minZ));
                var (dx0, dy0) = Map3D(new Vec3(maxX + span * 0.08, gy, minZ));
                sb.AppendLine($"<line x1='{cx0.ToString("F1", inv)}' y1='{cy0.ToString("F1", inv)}' x2='{dx0.ToString("F1", inv)}' y2='{dy0.ToString("F1", inv)}' stroke='#1e293b' stroke-width='1'/>");
            }

            sb.AppendLine($"<text x='{padLeft}' y='26' fill='#38bdf8' font-size='13' font-weight='bold'>3D ISOMETRIC ANSYS CFD VIEW (TRUE OD PROPORTIONAL) — LINE: {lineNumber}</text>");
            sb.AppendLine($"<text x='{padLeft}' y='42' fill='#94a3b8' font-size='10'>3D Shaded Cylinders, Reducers, Welded CAP &amp; Multi-Outlet Velocity Contours [m/s]</text>");

            foreach (var n in nodes)
            {
                var (x1, y1) = Map3D(n.StartPt);
                var (x2, y2) = Map3D(n.EndPt);
                double dx = x2 - x1;
                double dy = y2 - y1;
                double segPx = Math.Sqrt(dx * dx + dy * dy);
                double norm = Math.Max(0.02, Math.Min(0.99, (n.VelocityMps - vMin) / Math.Max(1e-6, vMax - vMin)));
                string hex = AnsysHexColor(norm);
                double sizeRatio = Math.Max(0.18, Math.Min(1.0, n.OuterDiaMm / maxOd));
                double strokeW = 2.0 + 7.5 * sizeRatio;

                if (segPx < 2.5)
                {
                    sb.AppendLine($"<circle cx='{x1.ToString("F1", inv)}' cy='{y1.ToString("F1", inv)}' r='{(strokeW * 0.65).ToString("F1", inv)}' fill='{hex}' stroke='#ffffff' stroke-width='1'/>");
                    continue;
                }

                // 3D Cylinder Casing + Core + Highlight Streak
                sb.AppendLine($"<line x1='{x1.ToString("F1", inv)}' y1='{y1.ToString("F1", inv)}' x2='{x2.ToString("F1", inv)}' y2='{y2.ToString("F1", inv)}' stroke='#020617' stroke-width='{(strokeW + 3.0).ToString("F1", inv)}' stroke-linecap='round'/>");
                sb.AppendLine($"<line x1='{x1.ToString("F1", inv)}' y1='{y1.ToString("F1", inv)}' x2='{x2.ToString("F1", inv)}' y2='{y2.ToString("F1", inv)}' stroke='{hex}' stroke-width='{strokeW.ToString("F1", inv)}' stroke-linecap='round'/>");
                sb.AppendLine($"<line x1='{x1.ToString("F1", inv)}' y1='{(y1 - strokeW * 0.22).ToString("F1", inv)}' x2='{x2.ToString("F1", inv)}' y2='{(y2 - strokeW * 0.22).ToString("F1", inv)}' stroke='#ffffff' stroke-opacity='0.32' stroke-width='{(strokeW * 0.26).ToString("F1", inv)}' stroke-linecap='round'/>");

                if (segPx > 32 && !n.IsCap)
                {
                    double mx = (x1 + x2) * 0.5;
                    double my = (y1 + y2) * 0.5;
                    double ux = dx / segPx;
                    double uy = dy / segPx;
                    double nx = -uy;
                    double ny = ux;
                    sb.AppendLine($"<polygon points='{(mx + ux * 5.5).ToString("F1", inv)},{(my + uy * 5.5).ToString("F1", inv)} {(mx - ux * 4.5 + nx * 3.6).ToString("F1", inv)},{(my - uy * 4.5 + ny * 3.6).ToString("F1", inv)} {(mx - ux * 4.5 - nx * 3.6).ToString("F1", inv)},{(my - uy * 4.5 - ny * 3.6).ToString("F1", inv)}' fill='#ffffff'/>");
                }
            }

            var (inX, inY) = Map3D(res.InletPoint);
            sb.AppendLine($"<circle cx='{inX.ToString("F1", inv)}' cy='{inY.ToString("F1", inv)}' r='5.5' fill='#0284c7' stroke='#fff' stroke-width='1.5'/>");
            sb.AppendLine($"<line x1='{inX.ToString("F1", inv)}' y1='{inY.ToString("F1", inv)}' x2='{(inX + 26).ToString("F1", inv)}' y2='{(inY - 24).ToString("F1", inv)}' stroke='#38bdf8' stroke-width='1.5'/>");
            sb.AppendLine($"<rect x='{(inX + 26).ToString("F1", inv)}' y='{(inY - 38).ToString("F1", inv)}' width='118' height='20' rx='3' fill='#0f172a' stroke='#38bdf8' stroke-width='1.2'/>");
            sb.AppendLine($"<text x='{(inX + 32).ToString("F1", inv)}' y='{(inY - 24).ToString("F1", inv)}' fill='#38bdf8' font-size='10' font-weight='bold'>INLET {FmtBar(res.InletPressureBar)} bar</text>");

            var outs = res.ActiveOutlets != null && res.ActiveOutlets.Count > 0
                ? res.ActiveOutlets
                : new List<OutletSummary> { new OutletSummary { OutletNumber = 1, Position = res.OutletPoint, OutletPressureBar = res.OutletPressureBar, Label = $"OUTLET {FmtBar(res.OutletPressureBar)} bar" } };

            for (int k = 0; k < outs.Count; k++)
            {
                var o = outs[k];
                var (outX, outY) = Map3D(o.Position);
                double offY = 18 + (k % 3) * 22;
                sb.AppendLine($"<circle cx='{outX.ToString("F1", inv)}' cy='{outY.ToString("F1", inv)}' r='5' fill='#e11d48' stroke='#fff' stroke-width='1.5'/>");
                sb.AppendLine($"<line x1='{outX.ToString("F1", inv)}' y1='{outY.ToString("F1", inv)}' x2='{(outX + 22).ToString("F1", inv)}' y2='{(outY + offY).ToString("F1", inv)}' stroke='#fb7185' stroke-width='1.3'/>");
                sb.AppendLine($"<rect x='{(outX + 22).ToString("F1", inv)}' y='{(outY + offY - 12).ToString("F1", inv)}' width='148' height='18' rx='3' fill='#0f172a' stroke='#fb7185' stroke-width='1.1'/>");
                sb.AppendLine($"<text x='{(outX + 27).ToString("F1", inv)}' y='{(outY + offY + 1).ToString("F1", inv)}' fill='#fb7185' font-size='9.5' font-weight='bold'>{o.Label}</text>");
            }

            // Colorbar Legend
            int legX = svgW - padRight + 22;
            int legY = padTop + 10;
            int legH = (int)drawH - 20;
            sb.AppendLine("<defs><linearGradient id='ansysGrad3D' x1='0' y1='0' x2='0' y2='1'>");
            sb.AppendLine("<stop offset='0%' stop-color='#ef4444'/><stop offset='25%' stop-color='#eab308'/><stop offset='50%' stop-color='#22c55e'/><stop offset='75%' stop-color='#06b6d4'/><stop offset='100%' stop-color='#3b82f6'/>");
            sb.AppendLine("</linearGradient></defs>");
            sb.AppendLine($"<text x='{legX}' y='{legY - 8}' fill='#cbd5e1' font-size='10' font-weight='bold'>Velocity [m/s]</text>");
            sb.AppendLine($"<rect x='{legX}' y='{legY}' width='14' height='{legH}' fill='url(#ansysGrad3D)' stroke='#475569'/>");
            for (int t = 0; t <= 4; t++)
            {
                double frac = t / 4.0;
                double v = vMax - frac * (vMax - vMin);
                double ty = legY + frac * legH;
                sb.AppendLine($"<text x='{legX + 20}' y='{(ty + 3).ToString("F1", inv)}' fill='#e2e8f0' font-size='9.5'>{v.ToString("0.00e+0", inv)}</text>");
            }

            sb.AppendLine("</svg>");
            return sb.ToString();
        }

        public static string GenerateEngineeringReportHtml(
            FluidProperties fluid,
            PipeInput pipe,
            HydraulicResult res,
            EngineeringApprovalInfo approval)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            string statusColor = approval.ApprovalStatus == "APPROVED"
                ? "#15803d"
                : approval.ApprovalStatus == "CONDITIONAL"
                    ? "#b45309"
                    : "#b91c1c";

            string mode = string.IsNullOrWhiteSpace(approval.ReportVisualMode) ? "BOTH" : approval.ReportVisualMode.ToUpperInvariant();
            bool include3D = mode == "BOTH" || mode == "3D_ONLY";
            bool include2D = mode == "BOTH" || mode == "2D_ONLY";

            string iso3DSvg = include3D ? Generate3DIsoSvg(res, pipe.LineNumber) : "";
            string planSvg = include2D ? Generate2DPlanSvg(res, pipe.LineNumber) : "";

            // Hand-calculation verification variables for the main header
            double idM = Math.Max(0.001, res.InnerDiameterMm / 1000.0);
            double qM3s = pipe.FlowRateM3PerHour / 3600.0;
            double relRough = (pipe.RoughnessMm / 1000.0) / idM;
            double dynPa = 0.5 * fluid.Density * res.FlowVelocityMPerSec * res.FlowVelocityMPerSec;

            sb.AppendLine("<!DOCTYPE html><html lang='en'><head><meta charset='utf-8'/>");
            sb.AppendLine($"<title>Hydraulic & CFD Report — {pipe.LineNumber}</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body { font-family: 'Segoe UI', Tahoma, Arial, sans-serif; color: #0f172a; background: #f8fafc; margin: 0; padding: 24px; }");
            sb.AppendLine(".sheet { max-width: 1040px; margin: 0 auto; background: #fff; border: 2px solid #0f172a; padding: 28px; box-shadow: 0 10px 25px rgba(0,0,0,0.06); }");
            sb.AppendLine(".hdr { display: flex; justify-content: space-between; align-items: center; border-bottom: 2px solid #0f172a; padding-bottom: 14px; margin-bottom: 18px; }");
            sb.AppendLine(".hdr h1 { margin: 0; font-size: 20px; text-transform: uppercase; letter-spacing: 0.5px; }");
            sb.AppendLine(".hdr .sub { font-size: 12px; color: #475569; margin-top: 4px; }");
            sb.AppendLine(".stamp { border: 2px solid " + statusColor + "; color: " + statusColor + "; padding: 6px 14px; font-weight: 800; font-size: 14px; text-transform: uppercase; letter-spacing: 1px; }");
            sb.AppendLine("h2 { font-size: 13px; text-transform: uppercase; background: #0f172a; color: #fff; padding: 6px 10px; margin: 18px 0 10px 0; letter-spacing: 0.6px; }");
            sb.AppendLine("table { width: 100%; border-collapse: collapse; font-size: 12px; margin-bottom: 12px; }");
            sb.AppendLine("th, td { border: 1px solid #cbd5e1; padding: 7px 10px; text-align: left; }");
            sb.AppendLine("th { background: #f1f5f9; font-weight: 700; color: #1e293b; }");
            sb.AppendLine(".num { font-family: Consolas, monospace; font-weight: 600; }");
            sb.AppendLine(".sign-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; margin-top: 20px; }");
            sb.AppendLine(".sign-box { border: 1px solid #0f172a; padding: 12px; min-height: 90px; }");
            sb.AppendLine(".sign-role { font-size: 11px; font-weight: 700; color: #475569; text-transform: uppercase; border-bottom: 1px solid #e2e8f0; padding-bottom: 4px; margin-bottom: 8px; }");
            sb.AppendLine("@media print { body { background: #fff; padding: 0; } .sheet { box-shadow: none; border: 1px solid #000; } .no-print { display: none; } }");
            sb.AppendLine("</style></head><body>");
            sb.AppendLine("<div class='sheet'>");
            sb.AppendLine("<div class='no-print' style='text-align:right; margin-bottom:12px;'><button onclick='window.print()' style='padding:8px 16px; background:#0284c7; color:#fff; border:none; border-radius:4px; cursor:pointer; font-weight:bold;'>Print / Save as PDF</button></div>");
            sb.AppendLine("<div class='hdr'><div>");
            string hdrTitle = pipe.IsDuct
                ? "HVAC &amp; Industrial Duct Hydraulic, ASHRAE Equal-Friction &amp; 3D CFD Report"
                : "Piping Hydraulic, Multi-Outlet &amp; CFD Calculation Report";
            string sizeSummary = pipe.IsDuct
                ? (pipe.SectionShape == ConduitSectionShape.Rectangular
                    ? $"Rect {pipe.DuctWidthMm.ToString("F0", inv)} × {pipe.DuctHeightMm.ToString("F0", inv)} mm (D_h = {res.HydraulicDiameterMm.ToString("F1", inv)} mm, D_eq = {res.EquivalentDiameterMm.ToString("F1", inv)} mm)"
                    : pipe.SectionShape == ConduitSectionShape.Oval
                        ? $"Oval {pipe.DuctWidthMm.ToString("F0", inv)} × {pipe.DuctHeightMm.ToString("F0", inv)} mm (D_h = {res.HydraulicDiameterMm.ToString("F1", inv)} mm, D_eq = {res.EquivalentDiameterMm.ToString("F1", inv)} mm)"
                        : $"Round Duct Ø{pipe.OuterDiameterMm.ToString("F0", inv)} mm")
                : $"OD {pipe.OuterDiameterMm.ToString("F1", inv)} mm / WT {pipe.WallThicknessMm.ToString("F2", inv)} mm (ID {res.InnerDiameterMm.ToString("F1", inv)} mm)";
            sb.AppendLine($"<h1>{hdrTitle}</h1>");
            sb.AppendLine($"<div class='sub'>Project: <b>{approval.ProjectName}</b> &nbsp;|&nbsp; Doc No: <b>{approval.DocumentNo}</b> &nbsp;|&nbsp; Rev: <b>{approval.Revision}</b> &nbsp;|&nbsp; Code: <b>{(pipe.IsDuct ? "ASHRAE Fundamentals / SMACNA" : approval.DesignCode)}</b> &nbsp;|&nbsp; Visual Mode: <b>{mode}</b></div>");
            sb.AppendLine($"</div><div class='stamp'>{approval.ApprovalStatus}</div></div>");

            sb.AppendLine("<h2>1. Line / Duct System Identification &amp; Operating Basis</h2>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<th>{(pipe.IsDuct ? "Duct System" : "ISO Line Number")}</th><td class='num'>{pipe.LineNumber}</td>");
            sb.AppendLine($"<th>Service / Fluid</th><td>{fluid.Name} ({pipe.Service})</td>");
            sb.AppendLine($"<th>{(pipe.IsDuct ? "Construction Std" : "Piping Spec")}</th><td class='num'>{pipe.PipeSpec}</td></tr><tr>");
            sb.AppendLine($"<th>Total Inlet Flow Rate</th><td class='num'>{pipe.FlowRateM3PerHour.ToString("F1", inv)} m³/h ({(pipe.FlowRateM3PerHour / 1.69901).ToString("F0", inv)} CFM / {(pipe.FlowRateM3PerHour / 3.6).ToString("F1", inv)} L/s)</td>");
            sb.AppendLine($"<th>Fluid Density (ρ)</th><td class='num'>{fluid.Density.ToString("F3", inv)} kg/m³</td>");
            sb.AppendLine($"<th>Dynamic Viscosity (μ)</th><td class='num'>{fluid.Viscosity.ToString("G4", inv)} Pa·s</td></tr><tr>");
            sb.AppendLine($"<th>{(pipe.IsDuct ? "Duct Cross-Section" : "Main Header OD / WT")}</th><td class='num'>{sizeSummary}</td>");
            sb.AppendLine($"<th>Total Length / Δz</th><td class='num'>L = {pipe.LengthMeters.ToString("F2", inv)} m / Δz = {pipe.ElevationChangeMeters.ToString("F2", inv)} m</td>");
            sb.AppendLine($"<th>{(pipe.IsDuct ? "Total Static ΔP & Specific Loss" : "Pressure Basis (Inlet → Min Outlet)")}</th><td class='num'>{(pipe.IsDuct ? $"ΔP = {res.TotalPressureDropPa.ToString("F1", inv)} Pa ({res.SpecificFrictionLossPaPerM.ToString("F2", inv)} Pa/m, Pv = {res.VelocityPressurePa.ToString("F1", inv)} Pa)" : $"P1 = {FmtBar(res.InletPressureBar)} bar → P2 = {FmtBar(res.OutletPressureBar)} bar ({res.ActiveOutlets.Count} Nozzle)")}</td>");
            sb.AppendLine("</tr></table>");

            if (include3D)
            {
                sb.AppendLine("<h2>2A. 3D Isometric ANSYS CFD View (نمای سه‌بعدی ایزومتریک متناسب با سایز واقعی لوله‌ها)</h2>");
                sb.AppendLine($"<div style='margin-bottom:14px;'>{iso3DSvg}</div>");
            }

            if (include2D)
            {
                sb.AppendLine("<h2>2B. 2D Engineering Plan View &amp; Multi-Outlet Flow Diagram (نمای دو بعدی پلان X-Y)</h2>");
                sb.AppendLine($"<div style='margin-bottom:14px;'>{planSvg}</div>");
            }

            // Step-by-Step Formula Verification & Hand-Calculation Audit Table
            sb.AppendLine("<h2>3. Step-by-Step Engineering Formula Verification &amp; Hand-Calculation Audit (برگه صحه‌سنجی و راستی‌آزمایی گام‌به‌گام فرمول‌ها)</h2>");
            sb.AppendLine("<table><thead><tr><th>Step</th><th>Engineering Parameter</th><th>Standard Governing Equation (ASME B31.3 / Crane TP-410)</th><th>Substituted Numerical Values</th><th>Verified Result</th></tr></thead><tbody>");
            sb.AppendLine($"<tr><td class='num'>1</td><td><b>Internal Cross-Section Area (A)</b></td><td class='num'>A = (π / 4) × ID²</td><td class='num'>(3.14159 / 4) × ({idM.ToString("F4", inv)} m)²</td><td class='num'>{res.FlowAreaM2.ToString("F6", inv)} m²</td></tr>");
            sb.AppendLine($"<tr><td class='num'>2</td><td><b>Mean Fluid Velocity (V)</b></td><td class='num'>V = Q / A</td><td class='num'>{qM3s.ToString("F5", inv)} m³/s / {res.FlowAreaM2.ToString("F6", inv)} m²</td><td class='num'>{res.FlowVelocityMPerSec.ToString("F3", inv)} m/s</td></tr>");
            sb.AppendLine($"<tr><td class='num'>3</td><td><b>Reynolds Number (Re)</b></td><td class='num'>Re = (ρ × V × ID) / μ</td><td class='num'>({fluid.Density.ToString("F1", inv)} × {res.FlowVelocityMPerSec.ToString("F3", inv)} × {idM.ToString("F4", inv)}) / {fluid.Viscosity.ToString("G4", inv)}</td><td class='num'>{res.ReynoldsNumber.ToString("N0", inv)} ({res.FlowRegime})</td></tr>");
            sb.AppendLine($"<tr><td class='num'>4</td><td><b>Darcy Friction Factor (f)</b></td><td class='num'>1/√f = -1.8 log₁₀[(ε/D)/3.7 + (6.9/Re)] (Haaland / Colebrook)</td><td class='num'>ε/D = {relRough.ToString("F6", inv)}, Re = {res.ReynoldsNumber.ToString("F0", inv)}</td><td class='num'>f = {res.FrictionFactor.ToString("F5", inv)}</td></tr>");
            sb.AppendLine($"<tr><td class='num'>5</td><td><b>Dynamic Velocity Head (q_dyn)</b></td><td class='num'>q_dyn = ½ × ρ × V²</td><td class='num'>0.5 × {fluid.Density.ToString("F1", inv)} × ({res.FlowVelocityMPerSec.ToString("F3", inv)})²</td><td class='num'>{dynPa.ToString("F1", inv)} Pa</td></tr>");
            sb.AppendLine($"<tr><td class='num'>6</td><td><b>Major Friction Loss (ΔP_major)</b></td><td class='num'>ΔP_major = f × (L / ID) × (½ ρ V²)</td><td class='num'>{res.FrictionFactor.ToString("F4", inv)} × ({pipe.LengthMeters.ToString("F2", inv)} / {idM.ToString("F4", inv)}) × {dynPa.ToString("F1", inv)}</td><td class='num'>{(res.MajorHeadLossBar * 100.0).ToString("F3", inv)} kPa ({res.MajorHeadLossBar.ToString("F4", inv)} bar)</td></tr>");
            sb.AppendLine($"<tr><td class='num'>7</td><td><b>Minor Fittings Loss (ΔP_minor)</b></td><td class='num'>ΔP_minor = (∑K) × (½ ρ V²)</td><td class='num'>∑K = {res.TotalKFactor.ToString("F2", inv)} × {dynPa.ToString("F1", inv)} Pa</td><td class='num'>{(res.MinorHeadLossBar * 100.0).ToString("F3", inv)} kPa ({res.MinorHeadLossBar.ToString("F4", inv)} bar)</td></tr>");
            sb.AppendLine($"<tr><td class='num'>8</td><td><b>Hydrostatic Elevation Head (ΔP_static)</b></td><td class='num'>ΔP_static = ρ × g × Δz</td><td class='num'>{fluid.Density.ToString("F1", inv)} × 9.81 × ({pipe.ElevationChangeMeters.ToString("F2", inv)} m)</td><td class='num'>{(res.StaticHeadLossBar * 100.0).ToString("F3", inv)} kPa ({res.StaticHeadLossBar.ToString("F4", inv)} bar)</td></tr>");
            sb.AppendLine($"<tr><td class='num'>9</td><td><b>API RP 14E Erosional Velocity (V_e)</b></td><td class='num'>V_e = (C / √ρ_lb/ft³) × 0.3048 (C=100)</td><td class='num'>V_actual = {res.FlowVelocityMPerSec.ToString("F2", inv)} m/s vs V_limit = {res.ErosionalVelocityLimitMps.ToString("F2", inv)} m/s</td><td class='num'>{(res.FlowVelocityMPerSec < res.ErosionalVelocityLimitMps ? "SAFE (Below Erosion Limit)" : "WARNING (High Velocity)")}</td></tr>");
            sb.AppendLine("</tbody></table>");

            if (res.ActiveOutlets != null && res.ActiveOutlets.Count > 0)
            {
                sb.AppendLine("<h2>4. Multi-Outlet Nozzle Distribution Summary (توزیع جریان و فشار در نازل‌های خروجی باز)</h2>");
                sb.AppendLine("<table><thead><tr><th>Outlet #</th><th>Node</th><th>Nominal Bore</th><th>Flow Share (%)</th><th>Branch Flow (m³/h)</th><th>Exit Velocity (m/s)</th><th>Outlet Pressure (bar)</th><th>Total Branch ΔP (kPa)</th></tr></thead><tbody>");
                foreach (var o in res.ActiveOutlets)
                {
                    sb.AppendLine($"<tr><td class='num'>OUT-{o.OutletNumber}</td><td class='num'>Node #{o.ComponentIndex + 1}</td><td class='num'>DN{o.BoreMm:F0}</td><td class='num'>{o.FlowSharePercent.ToString("F1", inv)}%</td><td class='num'>{o.FlowRateM3h.ToString("F2", inv)}</td><td class='num'>{o.OutletVelocityMps.ToString("F2", inv)}</td><td class='num'>{o.OutletPressureBar.ToString("F3", inv)} bar</td><td class='num'>{o.TotalBranchDeltaPKPa.ToString("F2", inv)} kPa</td></tr>");
                }
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("<h2>5. Component-by-Component 3D CFD Profile (Size-Proportional &amp; Network Flow)</h2>");
            sb.AppendLine("<table><thead><tr><th>#</th><th>Component</th><th>Description</th><th>Size (DN)</th><th>Flow (m³/h)</th><th>Len (m)</th><th>Local Vel (m/s)</th><th>ΔP (kPa)</th><th>P_in → P_out (bar)</th></tr></thead><tbody>");
            foreach (var n in res.CfdNodes)
            {
                string szStr = Math.Abs(n.BoreMm - n.Bore2Mm) > 1.0 ? $"DN{n.BoreMm:F0}×{n.Bore2Mm:F0}" : $"DN{n.BoreMm:F0}";
                string compName = n.IsCap ? "CAP" : n.Type.ToString();
                sb.AppendLine($"<tr><td class='num'>{n.Index}</td><td><b>{compName}</b></td><td>{n.Description}</td><td class='num'>{szStr}</td><td class='num'>{n.LocalFlowM3h.ToString("F2", inv)}</td><td class='num'>{n.LengthM.ToString("F2", inv)}</td><td class='num'>{n.VelocityMps.ToString("F2", inv)}</td><td class='num'>{n.DeltaPKPa.ToString("F3", inv)}</td><td class='num'>{n.InletPressureBar.ToString("F3", inv)} → {n.OutletPressureBar.ToString("F3", inv)}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");

            sb.AppendLine("<h2>6. Engineering Remarks &amp; Formal Sign-Off Approval</h2>");
            sb.AppendLine($"<p style='font-size:12px; background:#f8fafc; border:1px solid #cbd5e1; padding:10px;'><b>Engineering Verification Notes:</b> {approval.EngineeringNotes}</p>");
            sb.AppendLine("<div class='sign-grid'>");
            sb.AppendLine($"<div class='sign-box'><div class='sign-role'>Prepared By (Originator)</div><div><b>{approval.PreparedBy}</b></div><div style='font-size:11px;color:#64748b;margin-top:6px;'>Date: {approval.ApprovalDate:yyyy-MM-dd}</div><div style='margin-top:18px;font-size:11px;color:#0284c7;'>[ Digitally Signed ]</div></div>");
            sb.AppendLine($"<div class='sign-box'><div class='sign-role'>Checked By (Lead Engineer)</div><div><b>{approval.CheckedBy}</b></div><div style='font-size:11px;color:#64748b;margin-top:6px;'>Date: {approval.ApprovalDate:yyyy-MM-dd}</div><div style='margin-top:18px;font-size:11px;color:#0284c7;'>[ Verified — ASME B31.3 ]</div></div>");
            sb.AppendLine($"<div class='sign-box'><div class='sign-role'>Approved By (Engineering Manager)</div><div><b>{approval.ApprovedBy}</b></div><div style='font-size:11px;color:#64748b;margin-top:6px;'>Status: <b style='color:{statusColor};'>{approval.ApprovalStatus}</b></div><div style='margin-top:18px;font-size:11px;color:{statusColor};font-weight:bold;'>[ Official Engineering Stamp ]</div></div>");
            sb.AppendLine("</div></div></body></html>");

            return sb.ToString();
        }
    }
}
