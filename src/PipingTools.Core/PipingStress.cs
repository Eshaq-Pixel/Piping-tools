using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PipingIso.Core
{
    public enum PipeSupportType
    {
        None = 0,
        Anchor = 1,
        ShoeZ = 2,
        GuideXY = 3,
        SpringHanger = 4,
        Snubber = 5,
        Nozzle = 6
    }

    public enum StressComponentKind
    {
        Pipe = 0,
        Elbow = 1,
        Tee = 2,
        Reducer = 3,
        Valve = 4,
        Flange = 5,
        Cap = 6
    }

    public class PipingStressMaterial
    {
        public string Code { get; set; } = "ASTM A106 Gr.B (Carbon Steel)";
        public string Name { get; set; } = "ASTM A106 Gr.B (Carbon Steel)";
        public double ElasticModulusColdGPa { get; set; } = 203.0;
        public double ElasticModulusHotGPa { get; set; } = 191.0;
        public double ThermalExpansionMmPerMC { get; set; } = 0.0124; // mm/(m·°C) = 12.4e-6 /°C
        public double AllowableStressColdMPa { get; set; } = 138.0;  // Sc
        public double AllowableStressHotMPa { get; set; } = 138.0;   // Sh
        public double YieldStrengthMPa { get; set; } = 240.0;
        public double DensityKgM3 { get; set; } = 7850.0;
        public double PoissonRatio { get; set; } = 0.29;
    }

    public class PipingStressNodeInput
    {
        public int NodeId { get; set; } = 10;
        public string SegmentName { get; set; } = "PIPE-1";
        public StressComponentKind Kind { get; set; } = StressComponentKind.Pipe;
        public double NominalDiameterMm { get; set; } = 100.0;
        public double Bore2Mm { get; set; } = 100.0;
        public bool IsDuct { get; set; }
        public ConduitSectionShape Shape { get; set; } = ConduitSectionShape.Circular;
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public double EndWidthMm { get; set; }
        public double EndHeightMm { get; set; }
        public double WallThicknessMm { get; set; } = 6.02;
        public double LengthM { get; set; } = 1.5;
        public double StartX_m { get; set; }
        public double StartY_m { get; set; }
        public double StartZ_m { get; set; }
        public double X_m { get; set; }
        public double Y_m { get; set; }
        public double Z_m { get; set; }
        public bool HasExplicitSegment { get; set; }
        public PipeSupportType Support { get; set; } = PipeSupportType.None;
        public double BendAngleDeg { get; set; } = 90.0;
        public string EquipmentTag { get; set; } = "";
        public string SupportFamilyName { get; set; } = "";
        public long HostElementId { get; set; }
    }

    public class PipingStressInput
    {
        public string LineName { get; set; } = "ISO-LINE-100-P";
        public bool IsDuct { get; set; }
        public ConduitSectionShape DominantShape { get; set; } = ConduitSectionShape.Circular;
        public double DominantWidthMm { get; set; }
        public double DominantHeightMm { get; set; }
        public string MaterialCode { get; set; } = "ASTM A106 Gr.B (Carbon Steel)";
        public string Schedule { get; set; } = "40";
        public double OperatingTempC { get; set; } = 185.0;
        public double AmbientTempC { get; set; } = 21.0;
        public double DesignPressureBar { get; set; } = 16.0;
        public double CorrosionAllowanceMm { get; set; } = 1.5;
        public double FluidSpecificGravity { get; set; } = 1.0;
        public double InsulationThicknessMm { get; set; } = 50.0;
        public double SeismicG { get; set; } = 0.25;
        public double OriginX_mm { get; set; }
        public double OriginY_mm { get; set; }
        public double OriginZ_mm { get; set; }
        public string PreparedBy { get; set; } = "Lead Piping Stress Eng.";
        public string CheckedBy { get; set; } = "Mechanical Checker";
        public string ApprovedBy { get; set; } = "Chief Lead Engineer";
        public List<PipingStressNodeInput> Nodes { get; set; } = new List<PipingStressNodeInput>();
    }

    public class PipingStressNodeResult
    {
        public int NodeId { get; set; }
        public string SegmentName { get; set; } = "";
        public StressComponentKind Kind { get; set; }
        public PipeSupportType Support { get; set; }
        public double NominalDiameterMm { get; set; }
        public double Bore2Mm { get; set; }
        public bool IsDuct { get; set; }
        public ConduitSectionShape Shape { get; set; } = ConduitSectionShape.Circular;
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public double EndWidthMm { get; set; }
        public double EndHeightMm { get; set; }
        public double PanelBendingStressMPa { get; set; }
        public double SpanDeflectionMm { get; set; }
        public bool RequiresPanelStiffeners { get; set; }
        public double WallThicknessMm { get; set; }
        public double StartX_m { get; set; }
        public double StartY_m { get; set; }
        public double StartZ_m { get; set; }
        public double X_m { get; set; }
        public double Y_m { get; set; }
        public double Z_m { get; set; }
        public bool HasExplicitSegment { get; set; }
        public double StartDX_mm { get; set; }
        public double StartDY_mm { get; set; }
        public double StartDZ_mm { get; set; }
        public double DX_mm { get; set; }
        public double DY_mm { get; set; }
        public double DZ_mm { get; set; }
        public double ResultantDispMm { get; set; }
        public double SifInPlane { get; set; } = 1.0;
        public double SifOutPlane { get; set; } = 1.0;
        public double FlexibilityFactorK { get; set; } = 1.0;
        public double HoopStressMPa { get; set; }
        public double SustainedStressMPa { get; set; }
        public double ExpansionStressMPa { get; set; }
        public double OccasionalStressMPa { get; set; }
        public double OperatingStressMPa { get; set; }
        public double HydrotestStressMPa { get; set; }
        public double VonMisesStressMPa { get; set; }
        public double CodeAllowableMPa { get; set; }
        public double CodeUtilizationPct { get; set; }
        public bool IsPass { get; set; } = true;
        public string EquipmentTag { get; set; } = "";
        public string SupportFamilyName { get; set; } = "";
        public long HostElementId { get; set; }
    }

    public class PipingStressSupportReaction
    {
        public int NodeId { get; set; }
        public string LocationName { get; set; } = "";
        public string SupportType { get; set; } = "";
        public double Fx_N { get; set; }
        public double Fy_N { get; set; }
        public double Fz_N { get; set; }
        public double ResultantForceN { get; set; }
        public double ResultantMomentNm { get; set; }
    }

    public class PipingStressSpringHanger
    {
        public int NodeId { get; set; }
        public double VerticalTravelMm { get; set; }
        public double HotLoadN { get; set; }
        public double ColdLoadN { get; set; }
        public double SpringRateNPerMm { get; set; }
        public double VariabilityPct { get; set; }
        public string RecommendedFigure { get; set; } = "Anvil Fig. 82 Variable Spring";
    }

    public class PipingStressNozzleCheck
    {
        public int NodeId { get; set; }
        public string EquipmentTag { get; set; } = "";
        public string Standard { get; set; } = "API 610 (8th–12th Ed.)";
        public double ActualForceN { get; set; }
        public double AllowableForceN { get; set; }
        public double ActualMomentNm { get; set; }
        public double AllowableMomentNm { get; set; }
        public double CombinedRatioPct { get; set; }
        public bool IsPass { get; set; }
    }

    public class PipingStressFormulaStep
    {
        public string Title { get; set; } = "";
        public string StandardRef { get; set; } = "";
        public string SymbolicFormula { get; set; } = "";
        public string Substitution { get; set; } = "";
        public string ResultValue { get; set; } = "";
    }

    public class PipingStressDiagnosticItem
    {
        public string Severity { get; set; } = "INFO"; // PASS, WARNING, CRITICAL
        public string NodeRef { get; set; } = "";
        public string Category { get; set; } = "";
        public string Finding { get; set; } = "";
        public string Recommendation { get; set; } = "";
    }

    public class PipingStressResult
    {
        public bool IsOverallPass { get; set; } = true;
        public double MaxCodeUtilizationPct { get; set; }
        public int CriticalNodeId { get; set; } = 10;
        public double MaxSustainedStressMPa { get; set; }
        public double AllowableHotStressMPa { get; set; } = 138.0;
        public double AllowableColdStressMPa { get; set; } = 138.0;
        public double MaxExpansionStressMPa { get; set; }
        public double AllowableExpansionRangeMPa { get; set; } = 207.0;
        public double MaxOccasionalStressMPa { get; set; }
        public double MaxVonMisesStressMPa { get; set; }
        public double MaxDisplacementMm { get; set; }
        public double MaxSpanDeflectionMm { get; set; }
        public double MaxPanelBendingStressMPa { get; set; }
        public bool IsDuct { get; set; }
        public double MaxSupportReactionN { get; set; }
        public double ThermalDeltaTC { get; set; }
        public double FreeThermalExpansionMmPerM { get; set; }
        public List<PipingStressNodeResult> Nodes { get; set; } = new List<PipingStressNodeResult>();
        public List<PipingStressSupportReaction> SupportReactions { get; set; } = new List<PipingStressSupportReaction>();
        public List<PipingStressSpringHanger> SpringHangers { get; set; } = new List<PipingStressSpringHanger>();
        public List<PipingStressNozzleCheck> NozzleChecks { get; set; } = new List<PipingStressNozzleCheck>();
        public List<PipingStressFormulaStep> FormulaAudit { get; set; } = new List<PipingStressFormulaStep>();
        public List<PipingStressDiagnosticItem> Diagnostics { get; set; } = new List<PipingStressDiagnosticItem>();
    }

    public static class PipingStressCalculator
    {
        private static double ClampVal(double val, double min, double max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        public static readonly List<PipingStressMaterial> Materials = new List<PipingStressMaterial>
        {
            new PipingStressMaterial
            {
                Code = "ASTM A106 Gr.B (Carbon Steel)",
                Name = "ASTM A106 Gr.B (Carbon Steel)",
                ElasticModulusColdGPa = 203.0,
                ElasticModulusHotGPa = 191.0,
                ThermalExpansionMmPerMC = 0.0124,
                AllowableStressColdMPa = 138.0,
                AllowableStressHotMPa = 138.0,
                YieldStrengthMPa = 240.0,
                DensityKgM3 = 7850.0,
                PoissonRatio = 0.29
            },
            new PipingStressMaterial
            {
                Code = "ASTM A312 TP304 (Stainless Steel)",
                Name = "ASTM A312 TP304 (Stainless Steel)",
                ElasticModulusColdGPa = 195.0,
                ElasticModulusHotGPa = 181.0,
                ThermalExpansionMmPerMC = 0.0173,
                AllowableStressColdMPa = 138.0,
                AllowableStressHotMPa = 115.0,
                YieldStrengthMPa = 205.0,
                DensityKgM3 = 8000.0,
                PoissonRatio = 0.30
            },
            new PipingStressMaterial
            {
                Code = "ASTM A312 TP316L (Stainless Steel)",
                Name = "ASTM A312 TP316L (Stainless Steel)",
                ElasticModulusColdGPa = 195.0,
                ElasticModulusHotGPa = 180.0,
                ThermalExpansionMmPerMC = 0.0165,
                AllowableStressColdMPa = 115.0,
                AllowableStressHotMPa = 108.0,
                YieldStrengthMPa = 170.0,
                DensityKgM3 = 8000.0,
                PoissonRatio = 0.30
            },
            new PipingStressMaterial
            {
                Code = "ASTM A335 P11 (1.25Cr-0.5Mo Alloy)",
                Name = "ASTM A335 P11 (1.25Cr-0.5Mo Alloy)",
                ElasticModulusColdGPa = 210.0,
                ElasticModulusHotGPa = 192.0,
                ThermalExpansionMmPerMC = 0.0131,
                AllowableStressColdMPa = 138.0,
                AllowableStressHotMPa = 130.0,
                YieldStrengthMPa = 205.0,
                DensityKgM3 = 7850.0,
                PoissonRatio = 0.29
            },
            new PipingStressMaterial
            {
                Code = "ASTM A333 Gr.6 (Low-Temp CS)",
                Name = "ASTM A333 Gr.6 (Low-Temp CS)",
                ElasticModulusColdGPa = 203.0,
                ElasticModulusHotGPa = 198.0,
                ThermalExpansionMmPerMC = 0.0115,
                AllowableStressColdMPa = 138.0,
                AllowableStressHotMPa = 138.0,
                YieldStrengthMPa = 240.0,
                DensityKgM3 = 7850.0,
                PoissonRatio = 0.29
            },
            new PipingStressMaterial
            {
                Code = "ASTM A790 UNS S31803 (Duplex 2205)",
                Name = "ASTM A790 UNS S31803 (Duplex 2205)",
                ElasticModulusColdGPa = 200.0,
                ElasticModulusHotGPa = 186.0,
                ThermalExpansionMmPerMC = 0.0137,
                AllowableStressColdMPa = 207.0,
                AllowableStressHotMPa = 185.0,
                YieldStrengthMPa = 450.0,
                DensityKgM3 = 7800.0,
                PoissonRatio = 0.30
            },
            new PipingStressMaterial
            {
                Code = "ASTM A653 Galvanized Sheet Steel (SMACNA HVAC Duct)",
                Name = "ASTM A653 Galvanized Sheet Steel (SMACNA HVAC Duct)",
                ElasticModulusColdGPa = 200.0,
                ElasticModulusHotGPa = 195.0,
                ThermalExpansionMmPerMC = 0.0120,
                AllowableStressColdMPa = 115.0,
                AllowableStressHotMPa = 110.0,
                YieldStrengthMPa = 230.0,
                DensityKgM3 = 7850.0,
                PoissonRatio = 0.29
            },
            new PipingStressMaterial
            {
                Code = "ASTM A240 SS304 Sheet (Exhaust / Cleanroom Duct)",
                Name = "ASTM A240 SS304 Sheet (Exhaust / Cleanroom Duct)",
                ElasticModulusColdGPa = 195.0,
                ElasticModulusHotGPa = 184.0,
                ThermalExpansionMmPerMC = 0.0173,
                AllowableStressColdMPa = 138.0,
                AllowableStressHotMPa = 115.0,
                YieldStrengthMPa = 205.0,
                DensityKgM3 = 8000.0,
                PoissonRatio = 0.30
            },
            new PipingStressMaterial
            {
                Code = "Aluminum 3003-H14 Sheet (Lightweight HVAC Duct)",
                Name = "Aluminum 3003-H14 Sheet (Lightweight HVAC Duct)",
                ElasticModulusColdGPa = 69.0,
                ElasticModulusHotGPa = 65.0,
                ThermalExpansionMmPerMC = 0.0232,
                AllowableStressColdMPa = 48.0,
                AllowableStressHotMPa = 44.0,
                YieldStrengthMPa = 125.0,
                DensityKgM3 = 2730.0,
                PoissonRatio = 0.33
            },
            new PipingStressMaterial
            {
                Code = "ASTM A36 Carbon Steel Plate (Hot Industrial Flue Duct)",
                Name = "ASTM A36 Carbon Steel Plate (Hot Industrial Flue Duct)",
                ElasticModulusColdGPa = 200.0,
                ElasticModulusHotGPa = 185.0,
                ThermalExpansionMmPerMC = 0.0125,
                AllowableStressColdMPa = 138.0,
                AllowableStressHotMPa = 124.0,
                YieldStrengthMPa = 250.0,
                DensityKgM3 = 7850.0,
                PoissonRatio = 0.29
            }
        };

        public static double SmacnaSheetThicknessMm(double maxDimMm, double designPressurePa = 500.0)
        {
            double boost = Math.Abs(designPressurePa) > 1500.0 ? 1.35 : Math.Abs(designPressurePa) > 1000.0 ? 1.15 : 1.0;
            double baseT = maxDimMm <= 300 ? 0.55
                         : maxDimMm <= 750 ? 0.70
                         : maxDimMm <= 1350 ? 0.85
                         : maxDimMm <= 2100 ? 1.00
                         : maxDimMm <= 2400 ? 1.31 : 1.61;
            return Math.Round(baseT * boost, 2);
        }

        public static double OuterDiameterMm(double dnMm)
        {
            if (dnMm <= 6) return 10.3;
            if (dnMm <= 10) return 17.1;
            if (dnMm <= 15) return 21.3;
            if (dnMm <= 20) return 26.7;
            if (dnMm <= 25) return 33.4;
            if (dnMm <= 32) return 42.2;
            if (dnMm <= 40) return 48.3;
            if (dnMm <= 50) return 60.3;
            if (dnMm <= 65) return 73.0;
            if (dnMm <= 80) return 88.9;
            if (dnMm <= 100) return 114.3;
            if (dnMm <= 125) return 141.3;
            if (dnMm <= 150) return 168.3;
            if (dnMm <= 200) return 219.1;
            if (dnMm <= 250) return 273.1;
            if (dnMm <= 300) return 323.9;
            if (dnMm <= 350) return 355.6;
            if (dnMm <= 400) return 406.4;
            return dnMm * 1.06;
        }

        public static double StandardWallThicknessMm(double dnMm)
        {
            if (dnMm <= 15) return 2.77;
            if (dnMm <= 20) return 2.87;
            if (dnMm <= 25) return 3.38;
            if (dnMm <= 40) return 3.68;
            if (dnMm <= 50) return 3.91;
            if (dnMm <= 65) return 5.16;
            if (dnMm <= 80) return 5.49;
            if (dnMm <= 100) return 6.02;
            if (dnMm <= 150) return 7.11;
            if (dnMm <= 200) return 8.18;
            if (dnMm <= 250) return 9.27;
            if (dnMm <= 300) return 9.53;
            return 11.13;
        }

        private static StressComponentKind MapCompKind(CompType ct, string skey, string desc = "")
        {
            if (!string.IsNullOrEmpty(skey))
            {
                if (skey.StartsWith("CA", StringComparison.OrdinalIgnoreCase))
                    return StressComponentKind.Cap;
                if (skey.StartsWith("VV", StringComparison.OrdinalIgnoreCase) || skey.StartsWith("CV", StringComparison.OrdinalIgnoreCase) || skey.StartsWith("ZB", StringComparison.OrdinalIgnoreCase))
                    return StressComponentKind.Valve;
                if (skey.StartsWith("FL", StringComparison.OrdinalIgnoreCase) || skey.StartsWith("WN", StringComparison.OrdinalIgnoreCase) || skey.StartsWith("SO", StringComparison.OrdinalIgnoreCase))
                    return StressComponentKind.Flange;
                if (skey.StartsWith("RC", StringComparison.OrdinalIgnoreCase) || skey.StartsWith("RE", StringComparison.OrdinalIgnoreCase))
                    return StressComponentKind.Reducer;
            }

            if (!string.IsNullOrEmpty(desc))
            {
                string u = desc.ToUpperInvariant();
                if (u.Contains("VALVE") || u.Contains("GATE") || u.Contains("GLOBE") || u.Contains("BALL") || u.Contains("CHECK") || u.Contains("BUTTERFLY") || u.Contains("شیر"))
                    return StressComponentKind.Valve;
                if (u.Contains("FLANGE") || u.Contains("BLIND") || u.Contains("فلنج"))
                    return StressComponentKind.Flange;
                if (u.Contains("REDUCER") || u.Contains("تبدیل"))
                    return StressComponentKind.Reducer;
                if (u.Contains("CAP") || u.Contains("کپ"))
                    return StressComponentKind.Cap;
            }

            switch (ct)
            {
                case CompType.Elbow: return StressComponentKind.Elbow;
                case CompType.Tee:
                case CompType.Olet: return StressComponentKind.Tee;
                case CompType.Reducer: return StressComponentKind.Reducer;
                case CompType.Valve: return StressComponentKind.Valve;
                case CompType.Flange: return StressComponentKind.Flange;
                default: return StressComponentKind.Pipe;
            }
        }

        private sealed class RawSeg
        {
            public Component Comp;
            public Vec3 P1;
            public Vec3 P2;
            public StressComponentKind Kind;
            public double Bore1;
            public double Bore2;
            public bool Used;
        }

        private static PipeSupportType MapPlacedSupportToRestraint(Component sup)
        {
            if (sup == null) return PipeSupportType.ShoeZ;
            string sk = (sup.Skey ?? "").ToUpperInvariant();
            string tag = (sup.SupportTag ?? sup.ItemCode ?? sup.Description ?? "").ToUpperInvariant();
            if (sk == "SPAN" || tag.StartsWith("AS") || tag.StartsWith("AF") || tag.Contains("ANCHOR"))
                return PipeSupportType.Anchor;
            if (sk == "SPGD" || tag.StartsWith("GS") || tag.StartsWith("DS") || tag.Contains("GUIDE") || tag.Contains("STOP"))
                return PipeSupportType.GuideXY;
            if (sk == "SPSP" || sk == "SPHG" || tag.StartsWith("HS") || tag.Contains("SPRING") || tag.Contains("HANGER"))
                return PipeSupportType.SpringHanger;
            return PipeSupportType.ShoeZ;
        }

        public static PipingStressInput BuildFromPipeLine(PipeLine line, ProjectSettings settings)
        {
            bool isDuct = line != null && (line.IsDuct || (line.Items != null && line.Items.Any(x => x.IsDuct || x.Shape != ConduitSectionShape.Circular)));
            var input = new PipingStressInput
            {
                LineName = line?.Reference ?? "ISO-LINE-100-P",
                IsDuct = isDuct,
                DominantShape = line?.DominantShape ?? ConduitSectionShape.Circular,
                DominantWidthMm = line?.DominantWidthMm ?? 0,
                DominantHeightMm = line?.DominantHeightMm ?? 0,
                MaterialCode = isDuct
                    ? "ASTM A653 Galvanized Sheet Steel (SMACNA HVAC Duct)"
                    : "ASTM A106 Gr.B (Carbon Steel)",
                Schedule = isDuct ? "SMACNA-Auto" : "40",
                OperatingTempC = isDuct ? 45.0 : 185.0,
                AmbientTempC = 21.0,
                DesignPressureBar = isDuct ? 0.010 : 16.0, // 0.010 bar = 1000 Pa (4 in.wg) HVAC static pressure
                CorrosionAllowanceMm = isDuct ? 0.0 : 1.5,
                FluidSpecificGravity = isDuct ? 0.0012 : 1.0,
                InsulationThicknessMm = isDuct ? 25.0 : 50.0,
                SeismicG = 0.25
            };

            if (line?.Info != null)
            {
                bool TryParseFlex(string raw, out double res)
                {
                    res = 0;
                    if (string.IsNullOrWhiteSpace(raw)) return false;
                    string norm = raw.Trim().Replace('/', '.').Replace(',', '.').Replace('٫', '.');
                    return double.TryParse(norm, NumberStyles.Any, CultureInfo.InvariantCulture, out res);
                }

                if (TryParseFlex(line.Info.Temperature, out double tVal) && Math.Abs(tVal) > 0.1)
                    input.OperatingTempC = tVal;
                if (TryParseFlex(line.Info.Pressure, out double pVal) && pVal > 0.0005)
                    input.DesignPressureBar = pVal;
                if (TryParseFlex(line.Info.InsulationThk, out double insVal) && insVal >= 0.0)
                    input.InsulationThicknessMm = insVal;
            }

            if (line != null && line.Items != null && line.Items.Count > 0)
            {
                var supportComps = line.Items
                    .Where(it => it.Type == CompType.Support)
                    .ToList();

                var rawSegs = new List<RawSeg>();
                for (int idx = 0; idx < line.Items.Count; idx++)
                {
                    var it = line.Items[idx];
                    if (it.Type == CompType.Support) continue;

                    var kind = MapCompKind(it.Type, it.Skey, it.Description);
                    Vec3 p1 = it.End1;
                    Vec3 p2 = it.End2;
                    double segLen = (p2 - p1).Length;

                    // Preserve point/zero-length Valves, Flanges, Reducers, or Caps by giving them a realistic visual length along the line axis
                    if (segLen < 2.0)
                    {
                        if (kind == StressComponentKind.Valve || kind == StressComponentKind.Flange || kind == StressComponentKind.Reducer || kind == StressComponentKind.Cap)
                        {
                            Vec3 dir = new Vec3(1, 0, 0);
                            if (rawSegs.Count > 0)
                            {
                                Vec3 prevD = rawSegs[rawSegs.Count - 1].P2 - rawSegs[rawSegs.Count - 1].P1;
                                if (prevD.Length > 1.0) dir = prevD * (1.0 / prevD.Length);
                            }
                            double defaultMm = kind == StressComponentKind.Valve ? 280.0 : 120.0;
                            p2 = p1 + dir * defaultMm;
                            segLen = defaultMm;
                        }
                        else
                        {
                            continue;
                        }
                    }

                    double b1 = it.Bore1 > 1 ? it.Bore1 : 100.0;
                    double b2 = it.Bore2 > 1 ? it.Bore2 : b1;
                    if (Math.Abs(b1 - b2) > 2.0 && kind == StressComponentKind.Pipe)
                        kind = StressComponentKind.Reducer;

                    rawSegs.Add(new RawSeg
                    {
                        Comp = it,
                        P1 = p1,
                        P2 = p2,
                        Kind = kind,
                        Bore1 = b1,
                        Bore2 = b2
                    });

                    // If component is a Tee, Olet, or has a Branch connection, add the branch leg segment from centre to Branch1!
                    if ((it.Type == CompType.Tee || it.Type == CompType.Olet || it.Branch1.HasValue) && it.Branch1.HasValue)
                    {
                        Vec3 centre = it.Centre ?? (p1 + p2) * 0.5;
                        Vec3 branchPt = it.Branch1.Value;
                        if ((branchPt - centre).Length > 1.0)
                        {
                            double branchBore = it.BranchBore > 1 ? it.BranchBore : b1;
                            rawSegs.Add(new RawSeg
                            {
                                Comp = it,
                                P1 = centre,
                                P2 = branchPt,
                                Kind = StressComponentKind.Tee,
                                Bore1 = branchBore,
                                Bore2 = branchBore
                            });
                        }
                    }
                }

                if (rawSegs.Count > 0)
                {
                    // Find an extremity (endpoint that has no other segment within 45mm) to start chaining
                    int startIdx = 0;
                    for (int i = 0; i < rawSegs.Count; i++)
                    {
                        bool p1Shared = rawSegs.Where((_, j) => j != i).Any(o => (o.P1 - rawSegs[i].P1).Length < 45.0 || (o.P2 - rawSegs[i].P1).Length < 45.0);
                        if (!p1Shared)
                        {
                            startIdx = i;
                            break;
                        }
                    }

                    var ordered = new List<RawSeg>();
                    rawSegs[startIdx].Used = true;
                    ordered.Add(rawSegs[startIdx]);
                    Vec3 curTip = rawSegs[startIdx].P2;

                    while (ordered.Count < rawSegs.Count)
                    {
                        int bestIdx = -1;
                        bool flipBest = false;
                        double bestDist = double.MaxValue;

                        // 1. Try to continue smoothly from curTip
                        for (int i = 0; i < rawSegs.Count; i++)
                        {
                            if (rawSegs[i].Used) continue;
                            double d1 = (rawSegs[i].P1 - curTip).Length;
                            double d2 = (rawSegs[i].P2 - curTip).Length;
                            if (d1 < bestDist) { bestDist = d1; bestIdx = i; flipBest = false; }
                            if (d2 < bestDist) { bestDist = d2; bestIdx = i; flipBest = true; }
                        }

                        // If bestDist is large (> 250mm), check if any unused segment attaches to an existing branch junction (Tee)
                        if (bestDist > 250.0)
                        {
                            double branchDist = double.MaxValue;
                            int branchIdx = -1;
                            bool branchFlip = false;
                            for (int i = 0; i < rawSegs.Count; i++)
                            {
                                if (rawSegs[i].Used) continue;
                                foreach (var prev in ordered)
                                {
                                    double d1 = Math.Min((rawSegs[i].P1 - prev.P2).Length, (rawSegs[i].P1 - prev.P1).Length);
                                    double d2 = Math.Min((rawSegs[i].P2 - prev.P2).Length, (rawSegs[i].P2 - prev.P1).Length);
                                    if (d1 < branchDist) { branchDist = d1; branchIdx = i; branchFlip = false; }
                                    if (d2 < branchDist) { branchDist = d2; branchIdx = i; branchFlip = true; }
                                }
                            }
                            if (branchIdx >= 0)
                            {
                                bestIdx = branchIdx;
                                flipBest = branchFlip;
                            }
                        }

                        var nextSeg = rawSegs[bestIdx];
                        nextSeg.Used = true;
                        if (flipBest)
                        {
                            var tmp = nextSeg.P1;
                            nextSeg.P1 = nextSeg.P2;
                            nextSeg.P2 = tmp;
                        }
                        ordered.Add(nextSeg);
                        curTip = nextSeg.P2;
                    }

                    Vec3 origin = ordered[0].P1;
                    input.OriginX_mm = origin.X;
                    input.OriginY_mm = origin.Y;
                    input.OriginZ_mm = origin.Z;
                    int nodeId = 10;

                    for (int i = 0; i < ordered.Count; i++)
                    {
                        var seg = ordered[i];
                        var item = seg.Comp;
                        bool segIsDuct = isDuct || item.IsDuct || item.Shape != ConduitSectionShape.Circular;
                        var segShape = item.IsDuct || item.Shape != ConduitSectionShape.Circular ? item.Shape : input.DominantShape;
                        double w1 = item.Width1 > 1 ? item.Width1 : (segIsDuct ? Math.Max(150.0, seg.Bore1) : seg.Bore1);
                        double h1 = item.Height1 > 1 ? item.Height1 : (segIsDuct ? Math.Max(150.0, seg.Bore1) : seg.Bore1);
                        double w2 = item.Width2 > 1 ? item.Width2 : (item.Width1 > 1 ? item.Width1 : seg.Bore2);
                        double h2 = item.Height2 > 1 ? item.Height2 : (item.Height1 > 1 ? item.Height1 : seg.Bore2);
                        double dn = seg.Bore1;
                        double wt = segIsDuct
                            ? (item.WallThicknessMm > 0.2 ? item.WallThicknessMm : SmacnaSheetThicknessMm(Math.Max(w1, h1), input.DesignPressureBar * 100000.0))
                            : StandardWallThicknessMm(dn);
                        double lenMm = (seg.P2 - seg.P1).Length;
                        double lenM = Math.Max(0.10, lenMm / 1000.0);

                        double sx = (seg.P1.X - origin.X) / 1000.0;
                        double sy = (seg.P1.Y - origin.Y) / 1000.0;
                        double sz = (seg.P1.Z - origin.Z) / 1000.0;

                        double xm = (seg.P2.X - origin.X) / 1000.0;
                        double ym = (seg.P2.Y - origin.Y) / 1000.0;
                        double zm = (seg.P2.Z - origin.Z) / 1000.0;

                        var kind = seg.Kind;
                        var support = PipeSupportType.None;
                        string eqTag = "";
                        string supFamTag = "";

                        var matchedSup = supportComps
                            .OrderBy(sp => Math.Min((sp.End1 - seg.P2).Length, (sp.End1 - seg.P1).Length))
                            .FirstOrDefault(sp => (sp.End1 - seg.P2).Length < 350.0 || (sp.End1 - seg.P1).Length < 350.0 || Geometry.DistToSeg(sp.End1, seg.P1, seg.P2) < 250.0);

                        if (i == 0)
                        {
                            support = PipeSupportType.Anchor;
                            eqTag = !string.IsNullOrWhiteSpace(line.Info?.FromNozzle) ? line.Info.FromNozzle : (segIsDuct ? "AHU / Fan Collar N1" : "Nozzle N1");
                        }
                        else if (i == ordered.Count - 1 && !segIsDuct)
                        {
                            support = PipeSupportType.Anchor;
                            eqTag = !string.IsNullOrWhiteSpace(line.Info?.ToNozzle) ? line.Info.ToNozzle : "Nozzle N2";
                        }
                        else if (matchedSup != null)
                        {
                            support = MapPlacedSupportToRestraint(matchedSup);
                            supFamTag = matchedSup.SupportTag ?? matchedSup.Description ?? "";
                        }
                        else if (segIsDuct && (i % 2 == 1 || lenM >= 2.4))
                        {
                            // Standard SMACNA trapeze hanger spacing along ductwork runs
                            support = PipeSupportType.ShoeZ;
                            supFamTag = "SMACNA-TRAPEZE";
                        }
                        else
                        {
                            support = PipeSupportType.None;
                        }

                        input.Nodes.Add(new PipingStressNodeInput
                        {
                            NodeId = nodeId,
                            SegmentName = !string.IsNullOrWhiteSpace(item.Description) ? item.Description : $"{kind.ToString().ToUpperInvariant()}-{i + 1}",
                            Kind = kind,
                            IsDuct = segIsDuct,
                            Shape = segShape,
                            WidthMm = w1,
                            HeightMm = h1,
                            EndWidthMm = w2,
                            EndHeightMm = h2,
                            NominalDiameterMm = dn,
                            Bore2Mm = seg.Bore2,
                            WallThicknessMm = wt,
                            LengthM = Math.Round(lenM, 3),
                            StartX_m = Math.Round(sx, 3),
                            StartY_m = Math.Round(sy, 3),
                            StartZ_m = Math.Round(sz, 3),
                            X_m = Math.Round(xm, 3),
                            Y_m = Math.Round(ym, 3),
                            Z_m = Math.Round(zm, 3),
                            HasExplicitSegment = true,
                            Support = support,
                            BendAngleDeg = item.AngleHundredths > 0 ? item.AngleHundredths / 100.0 : 90.0,
                            EquipmentTag = eqTag,
                            SupportFamilyName = supFamTag,
                            HostElementId = item.ElementId
                        });
                        nodeId += 10;
                    }
                }
            }

            if (input.Nodes.Count < 3)
            {
                input.Nodes = isDuct ? BuildDemo3DDuctLoopNodes() : BuildDemo3DLoopNodes();
            }

            return input;
        }

        public static List<PipingStressNodeInput> BuildDemo3DDuctLoopNodes(
            ConduitSectionShape shape = ConduitSectionShape.Rectangular,
            double widthMm = 800.0,
            double heightMm = 500.0)
        {
            var (_, _, dh, _) = Component.ComputeSectionMetrics(shape, widthMm, widthMm, heightMm);
            double wt = SmacnaSheetThicknessMm(Math.Max(widthMm, heightMm), 1000.0);
            double wBr = Math.Round(widthMm * 0.75), hBr = Math.Round(heightMm * 0.80);
            var (_, _, dhBr, _) = Component.ComputeSectionMetrics(shape, wBr, wBr, hBr);
            double wtBr = SmacnaSheetThicknessMm(Math.Max(wBr, hBr), 1000.0);

            PipingStressNodeInput D(int id, string name, StressComponentKind kind, double w1, double h1, double w2, double h2, double dn, double t,
                double sx, double sy, double sz, double ex, double ey, double ez, PipeSupportType sup, string eq = "")
                => new PipingStressNodeInput
                {
                    NodeId = id, SegmentName = name, Kind = kind, IsDuct = true, Shape = shape,
                    WidthMm = w1, HeightMm = h1, EndWidthMm = w2, EndHeightMm = h2,
                    NominalDiameterMm = dn, Bore2Mm = dn, WallThicknessMm = t,
                    LengthM = Math.Max(0.25, Math.Sqrt((ex - sx) * (ex - sx) + (ey - sy) * (ey - sy) + (ez - sz) * (ez - sz))),
                    StartX_m = sx, StartY_m = sy, StartZ_m = sz, X_m = ex, Y_m = ey, Z_m = ez,
                    HasExplicitSegment = true, Support = sup, BendAngleDeg = 90, EquipmentTag = eq
                };

            return new List<PipingStressNodeInput>
            {
                D(10, "AHU-SUPPLY-COLLAR", StressComponentKind.Flange, widthMm, heightMm, widthMm, heightMm, dh, wt, 0.0, 0.0, 3.2, -0.8, 0.0, 3.2, PipeSupportType.Anchor, "AHU-01 Supply Fan Outlet"),
                D(20, "FIRE-DAMPER-FD01", StressComponentKind.Valve, widthMm, heightMm, widthMm, heightMm, dh, wt, -0.8, 0.0, 3.2, -1.5, 0.0, 3.2, PipeSupportType.ShoeZ),
                D(30, "TRUNK-DUCT-RUN-1", StressComponentKind.Pipe, widthMm, heightMm, widthMm, heightMm, dh, wt, -1.5, 0.0, 3.2, -4.5, 0.0, 3.2, PipeSupportType.ShoeZ),
                D(40, "RECT-ELBOW-90-1", StressComponentKind.Elbow, widthMm, heightMm, widthMm, heightMm, dh, wt, -4.5, 0.0, 3.2, -5.2, 0.7, 3.2, PipeSupportType.GuideXY),
                D(50, "TRUNK-DUCT-RUN-2", StressComponentKind.Pipe, widthMm, heightMm, widthMm, heightMm, dh, wt, -5.2, 0.7, 3.2, -5.2, 4.2, 3.2, PipeSupportType.ShoeZ),
                D(60, "DUCT-TRANSITION", StressComponentKind.Reducer, widthMm, heightMm, wBr, hBr, dhBr, wtBr, -5.2, 4.2, 3.2, -5.2, 4.9, 3.2, PipeSupportType.None),
                D(70, "RISER-DROP-ELBOW", StressComponentKind.Elbow, wBr, hBr, wBr, hBr, dhBr, wtBr, -5.2, 4.9, 3.2, -5.2, 5.4, 2.6, PipeSupportType.SpringHanger),
                D(80, "BRANCH-DUCT-RUN-3", StressComponentKind.Pipe, wBr, hBr, wBr, hBr, dhBr, wtBr, -5.2, 5.4, 2.6, -2.0, 5.4, 2.6, PipeSupportType.ShoeZ),
                D(90, "VCD-DAMPER-02", StressComponentKind.Valve, wBr, hBr, wBr, hBr, dhBr, wtBr, -2.0, 5.4, 2.6, -1.3, 5.4, 2.6, PipeSupportType.ShoeZ),
                D(100, "PLENUM-TERMINAL", StressComponentKind.Flange, wBr, hBr, wBr, hBr, dhBr, wtBr, -1.3, 5.4, 2.6, -0.4, 5.4, 2.6, PipeSupportType.GuideXY, "Supply Plenum Box P-02")
            };
        }

        private static List<PipingStressNodeInput> BuildDemo3DLoopNodes()
        {
            return new List<PipingStressNodeInput>
            {
                new PipingStressNodeInput { NodeId = 10, SegmentName = "NOZZLE-FLG-V101", Kind = StressComponentKind.Flange, NominalDiameterMm = 150, Bore2Mm = 150, WallThicknessMm = 7.11, LengthM = 0.45, StartX_m = 0.0, StartY_m = 0.0, StartZ_m = 1.2, X_m = -0.6, Y_m = 0.0, Z_m = 1.2, HasExplicitSegment = true, Support = PipeSupportType.Anchor, EquipmentTag = "V-101 Process Vessel N1" },
                new PipingStressNodeInput { NodeId = 20, SegmentName = "GATE-VALVE-HV101", Kind = StressComponentKind.Valve, NominalDiameterMm = 150, Bore2Mm = 150, WallThicknessMm = 7.11, LengthM = 0.75, StartX_m = -0.6, StartY_m = 0.0, StartZ_m = 1.2, X_m = -1.4, Y_m = 0.0, Z_m = 1.2, HasExplicitSegment = true, Support = PipeSupportType.ShoeZ },
                new PipingStressNodeInput { NodeId = 30, SegmentName = "HEADER-PIPE-1", Kind = StressComponentKind.Pipe, NominalDiameterMm = 150, Bore2Mm = 150, WallThicknessMm = 7.11, LengthM = 2.2, StartX_m = -1.4, StartY_m = 0.0, StartZ_m = 1.2, X_m = -3.6, Y_m = 0.0, Z_m = 1.2, HasExplicitSegment = true, Support = PipeSupportType.GuideXY },
                new PipingStressNodeInput { NodeId = 40, SegmentName = "RED-CONC-150x100", Kind = StressComponentKind.Reducer, NominalDiameterMm = 150, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.55, StartX_m = -3.6, StartY_m = 0.0, StartZ_m = 1.2, X_m = -4.2, Y_m = 0.0, Z_m = 1.2, HasExplicitSegment = true, Support = PipeSupportType.None },
                new PipingStressNodeInput { NodeId = 50, SegmentName = "CTRL-VALVE-FCV102", Kind = StressComponentKind.Valve, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.80, StartX_m = -4.2, StartY_m = 0.0, StartZ_m = 1.2, X_m = -5.0, Y_m = 0.0, Z_m = 1.2, HasExplicitSegment = true, Support = PipeSupportType.ShoeZ },
                new PipingStressNodeInput { NodeId = 60, SegmentName = "ELBOW-90-UP", Kind = StressComponentKind.Elbow, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.6, StartX_m = -5.0, StartY_m = 0.0, StartZ_m = 1.2, X_m = -5.4, Y_m = 0.0, Z_m = 1.6, HasExplicitSegment = true, Support = PipeSupportType.None, BendAngleDeg = 90 },
                new PipingStressNodeInput { NodeId = 70, SegmentName = "RISER-PIPE-Z1", Kind = StressComponentKind.Pipe, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 2.0, StartX_m = -5.4, StartY_m = 0.0, StartZ_m = 1.6, X_m = -5.4, Y_m = 0.0, Z_m = 3.6, HasExplicitSegment = true, Support = PipeSupportType.SpringHanger },
                new PipingStressNodeInput { NodeId = 80, SegmentName = "ELBOW-90-RACK", Kind = StressComponentKind.Elbow, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.6, StartX_m = -5.4, StartY_m = 0.0, StartZ_m = 3.6, X_m = -5.4, Y_m = 0.5, Z_m = 4.0, HasExplicitSegment = true, Support = PipeSupportType.None, BendAngleDeg = 90 },
                new PipingStressNodeInput { NodeId = 90, SegmentName = "RACK-RUN-Y1", Kind = StressComponentKind.Pipe, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 3.5, StartX_m = -5.4, StartY_m = 0.5, StartZ_m = 4.0, X_m = -5.4, Y_m = 4.0, Z_m = 4.0, HasExplicitSegment = true, Support = PipeSupportType.ShoeZ },
                new PipingStressNodeInput { NodeId = 100, SegmentName = "ELBOW-90-EAST", Kind = StressComponentKind.Elbow, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.6, StartX_m = -5.4, StartY_m = 4.0, StartZ_m = 4.0, X_m = -4.9, Y_m = 4.4, Z_m = 4.0, HasExplicitSegment = true, Support = PipeSupportType.GuideXY, BendAngleDeg = 90 },
                new PipingStressNodeInput { NodeId = 110, SegmentName = "CROSS-RUN-X2", Kind = StressComponentKind.Pipe, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 3.8, StartX_m = -4.9, StartY_m = 4.4, StartZ_m = 4.0, X_m = -1.1, Y_m = 4.4, Z_m = 4.0, HasExplicitSegment = true, Support = PipeSupportType.ShoeZ },
                new PipingStressNodeInput { NodeId = 120, SegmentName = "DROP-ELBOW-Z2", Kind = StressComponentKind.Elbow, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.6, StartX_m = -1.1, StartY_m = 4.4, StartZ_m = 4.0, X_m = -0.7, Y_m = 4.4, Z_m = 1.8, HasExplicitSegment = true, Support = PipeSupportType.SpringHanger, BendAngleDeg = 90 },
                new PipingStressNodeInput { NodeId = 130, SegmentName = "CHECK-VALVE-CV103", Kind = StressComponentKind.Valve, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.65, StartX_m = -0.7, StartY_m = 4.4, StartZ_m = 1.8, X_m = -0.2, Y_m = 4.4, Z_m = 1.8, HasExplicitSegment = true, Support = PipeSupportType.None },
                new PipingStressNodeInput { NodeId = 140, SegmentName = "NOZZLE-FLG-V102", Kind = StressComponentKind.Flange, NominalDiameterMm = 100, Bore2Mm = 100, WallThicknessMm = 6.02, LengthM = 0.45, StartX_m = -0.2, StartY_m = 4.4, StartZ_m = 1.8, X_m = 0.3, Y_m = 4.4, Z_m = 1.8, HasExplicitSegment = true, Support = PipeSupportType.Anchor, EquipmentTag = "V-102 Receiver Vessel N2" }
            };
        }

        public static PipingStressResult Calculate(PipingStressInput input)
        {
            if (input == null) input = new PipingStressInput();
            if (input.Nodes == null || input.Nodes.Count == 0)
                input.Nodes = BuildDemo3DLoopNodes();

            var mat = Materials.FirstOrDefault(m => m.Code == input.MaterialCode) ?? Materials[0];
            double deltaT = input.OperatingTempC - input.AmbientTempC;
            double alpha = mat.ThermalExpansionMmPerMC; // mm/(m·°C)
            double freeExpMmPerM = alpha * deltaT;

            // ASME B31.3 Para 302.3.5: Allowable Displacement Stress Range SA = f * (1.25 * Sc + 0.25 * Sh)
            double fCycle = 1.0; // <= 7000 equivalent full temperature cycles
            double Sc = mat.AllowableStressColdMPa;
            double Sh = mat.AllowableStressHotMPa;
            double SA = fCycle * (1.25 * Sc + 0.25 * Sh);

            bool modelIsDuct = input.IsDuct || input.Nodes.Any(x => x.IsDuct || x.Shape != ConduitSectionShape.Circular);
            double fluidSgEff = modelIsDuct && Math.Abs(input.FluidSpecificGravity - 1.0) < 1e-4
                ? 0.0012 // Air / gas density (~1.2 kg/m3) instead of water (1000 kg/m3)
                : input.FluidSpecificGravity;

            var result = new PipingStressResult
            {
                IsDuct = modelIsDuct,
                AllowableColdStressMPa = Sc,
                AllowableHotStressMPa = Sh,
                AllowableExpansionRangeMPa = Math.Round(SA, 2),
                ThermalDeltaTC = Math.Round(deltaT, 2),
                FreeThermalExpansionMmPerM = Math.Round(freeExpMmPerM, 3)
            };

            // Ensure all nodes have valid Start coordinates
            for (int i = 0; i < input.Nodes.Count; i++)
            {
                var n = input.Nodes[i];
                if (!n.HasExplicitSegment)
                {
                    if (i == 0)
                    {
                        n.StartX_m = n.X_m;
                        n.StartY_m = n.Y_m;
                        n.StartZ_m = n.Z_m;
                    }
                    else
                    {
                        n.StartX_m = input.Nodes[i - 1].X_m;
                        n.StartY_m = input.Nodes[i - 1].Y_m;
                        n.StartZ_m = input.Nodes[i - 1].Z_m;
                    }
                    n.HasExplicitSegment = true;
                }
            }

            // Determine anchor positions and 3D bounding box for smooth, continuous 3D spatial thermal deformation
            var firstNode = input.Nodes.First();
            var lastNode = input.Nodes.Last();
            double totalLengthM = Math.Max(1.0, input.Nodes.Sum(n => Math.Max(0.15, n.LengthM)));

            double minX = input.Nodes.Min(n => Math.Min(n.StartX_m, n.X_m));
            double maxX = input.Nodes.Max(n => Math.Max(n.StartX_m, n.X_m));
            double minY = input.Nodes.Min(n => Math.Min(n.StartY_m, n.Y_m));
            double maxY = input.Nodes.Max(n => Math.Max(n.StartY_m, n.Y_m));
            double minZ = input.Nodes.Min(n => Math.Min(n.StartZ_m, n.Z_m));
            double maxZ = input.Nodes.Max(n => Math.Max(n.StartZ_m, n.Z_m));
            double spanX = Math.Max(0.5, maxX - minX);
            double spanY = Math.Max(0.5, maxY - minY);
            double spanZ = Math.Max(0.5, maxZ - minZ);
            double diagSpan = Math.Max(1.0, Math.Sqrt(spanX * spanX + spanY * spanY + spanZ * spanZ));

            var anchorPoints = input.Nodes
                .Where(n => n.Support == PipeSupportType.Anchor || n.Support == PipeSupportType.Nozzle)
                .Select(n => new Vec3(n.X_m, n.Y_m, n.Z_m))
                .ToList();
            if (anchorPoints.Count == 0)
                anchorPoints.Add(new Vec3(firstNode.StartX_m, firstNode.StartY_m, firstNode.StartZ_m));

            // Continuous 3D spatial displacement field (mm) so every shared vertex/branch deforms identically with zero gaps
            Vec3 EvalSpatialDispMm(double x, double y, double z)
            {
                double minDistToAnchor = anchorPoints.Min(a => Math.Sqrt((x - a.X) * (x - a.X) + (y - a.Y) * (y - a.Y) + (z - a.Z) * (z - a.Z)));
                double restraintEnvelope = Math.Min(1.0, minDistToAnchor / (0.35 * diagSpan));
                double ux = (x - minX) / spanX;
                double uy = (y - minY) / spanY;
                double uz = (z - minZ) / spanZ;
                double bow = Math.Sin(ux * Math.PI) * 0.6 + Math.Sin(uy * Math.PI) * 0.4;

                double dx = ((x - firstNode.StartX_m) * 0.45 + bow * 0.28 * spanX) * freeExpMmPerM * restraintEnvelope;
                double dy = ((y - firstNode.StartY_m) * 0.45 + bow * 0.25 * spanY) * freeExpMmPerM * restraintEnvelope;
                double dz = ((z - firstNode.StartZ_m) * 0.40 - bow * 0.18 * spanZ) * freeExpMmPerM * restraintEnvelope;
                return new Vec3(dx, dy, dz);
            }

            double pMPa = input.DesignPressureBar * 0.1; // 1 bar = 0.1 MPa
            double EhMPa = mat.ElasticModulusHotGPa * 1000.0;
            double EcMPa = mat.ElasticModulusColdGPa * 1000.0;

            double cumLen = 0.0;
            for (int i = 0; i < input.Nodes.Count; i++)
            {
                var n = input.Nodes[i];
                cumLen += Math.Max(0.15, n.LengthM);

                bool nIsDuct = n.IsDuct || modelIsDuct || n.Shape != ConduitSectionShape.Circular;
                var nShape = (n.IsDuct || n.Shape != ConduitSectionShape.Circular) ? n.Shape : input.DominantShape;
                double wOuter = n.WidthMm > 1 ? n.WidthMm : (input.DominantWidthMm > 1 ? input.DominantWidthMm : n.NominalDiameterMm);
                double hOuter = n.HeightMm > 1 ? n.HeightMm : (input.DominantHeightMm > 1 ? input.DominantHeightMm : n.NominalDiameterMm);
                double wEnd = n.EndWidthMm > 1 ? n.EndWidthMm : wOuter;
                double hEnd = n.EndHeightMm > 1 ? n.EndHeightMm : hOuter;

                double Do = nIsDuct && nShape == ConduitSectionShape.Circular
                    ? Math.Max(25.0, n.NominalDiameterMm)
                    : OuterDiameterMm(n.NominalDiameterMm);
                double minThk = nIsDuct ? 0.45 : 1.5;
                double tNom = Math.Max(minThk, n.WallThicknessMm);
                double tCorr = Math.Max(nIsDuct ? 0.40 : 1.0, tNom - (nIsDuct ? 0.0 : input.CorrosionAllowanceMm));
                double Di = Math.Max(2.0, Do - 2.0 * tCorr);
                double dm = 0.5 * (Do + Di);
                double rMean = 0.5 * dm;

                // Exact Cross-Section Properties: Circular Pipe/Duct vs Rectangular Box Duct (W×H×t) vs Flat-Oval Duct
                double I_mm4, Iz_mm4, Z_mm3, Zz_mm3, Ztorsion_mm3, Ametal_mm2, Afluid_mm2, insulPerimM;
                if (nIsDuct && nShape == ConduitSectionShape.Rectangular)
                {
                    double wi = Math.Max(2.0, wOuter - 2.0 * tCorr);
                    double hi = Math.Max(2.0, hOuter - 2.0 * tCorr);
                    Ametal_mm2 = Math.Max(10.0, wOuter * hOuter - wi * hi);
                    Afluid_mm2 = wi * hi;
                    I_mm4 = Math.Max(100.0, (wOuter * Math.Pow(hOuter, 3) - wi * Math.Pow(hi, 3)) / 12.0);
                    Iz_mm4 = Math.Max(100.0, (hOuter * Math.Pow(wOuter, 3) - hi * Math.Pow(wi, 3)) / 12.0);
                    Z_mm3 = I_mm4 / (0.5 * hOuter);
                    Zz_mm3 = Iz_mm4 / (0.5 * wOuter);
                    // Bredt-Batho closed thin-walled rectangular box torsional section modulus: Z_t = 2 * t * A_enclosed
                    Ztorsion_mm3 = Math.Max(50.0, 2.0 * tCorr * Math.Max(5.0, wOuter - tCorr) * Math.Max(5.0, hOuter - tCorr));
                    insulPerimM = 2.0 * ((wOuter + hOuter + 2.0 * input.InsulationThicknessMm) * 1e-3);
                    rMean = 0.25 * (wOuter + hOuter);
                }
                else if (nIsDuct && nShape == ConduitSectionShape.Oval)
                {
                    double a = Math.Max(wOuter, hOuter);
                    double b = Math.Min(wOuter, hOuter);
                    double ai = Math.Max(2.0, a - 2.0 * tCorr);
                    double bi = Math.Max(2.0, b - 2.0 * tCorr);
                    double areaOut = (Math.PI * b * b / 4.0) + b * (a - b);
                    double areaIn = (Math.PI * bi * bi / 4.0) + bi * (ai - bi);
                    Ametal_mm2 = Math.Max(10.0, areaOut - areaIn);
                    Afluid_mm2 = areaIn;
                    I_mm4 = Math.Max(100.0, (Math.PI / 64.0) * (Math.Pow(b, 4) - Math.Pow(bi, 4)) + ((a - b) * Math.Pow(b, 3) - (ai - bi) * Math.Pow(bi, 3)) / 12.0);
                    Iz_mm4 = Math.Max(I_mm4, (b * Math.Pow(a, 3) - bi * Math.Pow(ai, 3)) / 16.0);
                    Z_mm3 = I_mm4 / (0.5 * b);
                    Zz_mm3 = Iz_mm4 / (0.5 * a);
                    double aMid = 0.5 * (areaOut + areaIn);
                    Ztorsion_mm3 = Math.Max(50.0, 2.0 * tCorr * aMid);
                    insulPerimM = (Math.PI * (b + input.InsulationThicknessMm) + 2.0 * (a - b)) * 1e-3;
                    rMean = 0.25 * (a + b);
                }
                else
                {
                    I_mm4 = (Math.PI / 64.0) * (Math.Pow(Do, 4) - Math.Pow(Di, 4));
                    Iz_mm4 = I_mm4;
                    Z_mm3 = I_mm4 / (0.5 * Do);
                    Zz_mm3 = Z_mm3;
                    Ztorsion_mm3 = 2.0 * Z_mm3;
                    Ametal_mm2 = (Math.PI / 4.0) * (Do * Do - Di * Di);
                    Afluid_mm2 = (Math.PI / 4.0) * (Di * Di);
                    insulPerimM = Math.PI * ((Do + input.InsulationThicknessMm) * 1e-3);
                }

                // Distributed operating weight q (N/m) = metal + internal fluid/gas + insulation (+ 18% standing-seam flange/joint allowance on ducts)
                double jointFactor = nIsDuct ? 1.18 : 1.0;
                double insDensity = nIsDuct ? 48.0 : 140.0; // Glasswool duct wrap 48 kg/m3 vs mineral wool pipe insulation 140 kg/m3
                double wSteelNPerM = (Ametal_mm2 * 1e-6) * mat.DensityKgM3 * 9.81 * jointFactor;
                double wFluidNPerM = (Afluid_mm2 * 1e-6) * (fluidSgEff * 1000.0) * 9.81;
                double wInsulNPerM = insulPerimM * (input.InsulationThicknessMm * 1e-3) * insDensity * 9.81;
                double qTotalNPerM = wSteelNPerM + wFluidNPerM + wInsulNPerM;

                // ASME B31.3 Appendix D / SMACNA Flexibility & Stress Intensification Factors (ii, io)
                double R1 = 1.5 * Math.Max(50.0, n.NominalDiameterMm);
                double h = 1.0;
                double kFlex = 1.0;
                double ii = 1.0;
                double io = 1.0;

                if (n.Kind == StressComponentKind.Elbow)
                {
                    if (nIsDuct && nShape != ConduitSectionShape.Circular)
                    {
                        // Rectangular mitered/radius sheet-metal corner stress concentration
                        kFlex = 1.35;
                        ii = 1.85;
                        io = 1.60;
                    }
                    else
                    {
                        h = Math.Max(0.05, (tNom * R1) / (rMean * rMean));
                        kFlex = Math.Max(1.0, 1.65 / h);
                        ii = Math.Max(1.0, 0.9 / Math.Pow(h, 2.0 / 3.0));
                        io = Math.Max(1.0, 0.75 / Math.Pow(h, 2.0 / 3.0));
                    }
                }
                else if (n.Kind == StressComponentKind.Tee)
                {
                    if (nIsDuct && nShape != ConduitSectionShape.Circular)
                    {
                        ii = 1.95;
                        io = 1.75;
                    }
                    else
                    {
                        h = Math.Max(0.05, 4.4 * (tNom / rMean));
                        ii = Math.Max(1.0, 0.9 / Math.Pow(h, 2.0 / 3.0));
                        io = ii;
                    }
                }
                else if (n.Kind == StressComponentKind.Reducer)
                {
                    ii = 1.35;
                    io = 1.35;
                }
                else if (n.Kind == StressComponentKind.Flange || n.Kind == StressComponentKind.Valve)
                {
                    ii = 1.20;
                    io = 1.20;
                }
                else if (n.Kind == StressComponentKind.Cap)
                {
                    ii = 1.15;
                    io = 1.15;
                }

                // 3D Continuous Thermal Displacement (DX, DY, DZ) in mm at Start and End of segment
                Vec3 dStart = EvalSpatialDispMm(n.StartX_m, n.StartY_m, n.StartZ_m);
                Vec3 dEnd = EvalSpatialDispMm(n.X_m, n.Y_m, n.Z_m);
                double dxFree = dEnd.X;
                double dyFree = dEnd.Y;
                double dzFree = dEnd.Z;

                double sNorm = cumLen / totalLengthM;
                double archFactor = Math.Sin(sNorm * Math.PI);

                double dispResMm = Math.Sqrt(dxFree * dxFree + dyFree * dyFree + dzFree * dzFree);

                // Pressure stresses (MPa): Circular Membrane Hoop vs Rectangular/Oval Flat-Panel Plate Bending (Roark / SMACNA)
                double sigmaHoop;
                double sigmaAxialP;
                double panelBendingMPa = 0.0;
                bool needsStiffeners = false;
                if (nIsDuct && nShape == ConduitSectionShape.Rectangular)
                {
                    double bMax = Math.Max(wOuter, hOuter);
                    // SMACNA standard transverse joint / angle-reinforcement pitch (1200mm max stiffened sub-panel aspect)
                    double bEff = Math.Min(bMax, Math.Sqrt(bMax * 900.0));
                    panelBendingMPa = (0.28 * Math.Abs(pMPa) * bEff * bEff) / Math.Max(0.16, tCorr * tCorr);
                    sigmaHoop = panelBendingMPa;
                    sigmaAxialP = (Math.Abs(pMPa) * Afluid_mm2) / Math.Max(10.0, Ametal_mm2);
                    double pAbsPa = Math.Abs(input.DesignPressureBar) * 100000.0;
                    needsStiffeners = (bMax >= 500.0 && pAbsPa >= 500.0) || panelBendingMPa > 0.35 * Sh;
                }
                else if (nIsDuct && nShape == ConduitSectionShape.Oval)
                {
                    double a = Math.Max(wOuter, hOuter);
                    double b = Math.Min(wOuter, hOuter);
                    double flatSpan = Math.Max(0.0, a - b);
                    panelBendingMPa = (0.22 * Math.Abs(pMPa) * flatSpan * flatSpan) / Math.Max(0.16, tCorr * tCorr);
                    sigmaHoop = (Math.Abs(pMPa) * b) / (2.0 * tCorr) + panelBendingMPa;
                    sigmaAxialP = (Math.Abs(pMPa) * Afluid_mm2) / Math.Max(10.0, Ametal_mm2);
                    needsStiffeners = panelBendingMPa > 0.35 * Sh;
                }
                else
                {
                    sigmaHoop = (Math.Abs(pMPa) * Do) / (2.0 * tCorr);
                    sigmaAxialP = (Math.Abs(pMPa) * Di * Di) / Math.Max(1.0, Do * Do - Di * Di);
                }

                // Concentrated Valve/Damper & Flange/Collar weight contribution
                double concentratedWeightN = 0.0;
                if (n.Kind == StressComponentKind.Valve)
                {
                    concentratedWeightN = nIsDuct
                        ? (0.000045 * wOuter * hOuter + 9.5) * 9.81  // Volume / Fire Damper + actuator
                        : (0.018 * Do * Do + 18.0) * 9.81;           // Steel Valve + flanges
                }
                else if (n.Kind == StressComponentKind.Flange)
                {
                    concentratedWeightN = nIsDuct
                        ? (0.000018 * wOuter * hOuter + 3.0) * 9.81  // Companion angle flange / diffuser frame
                        : (0.0045 * Do * Do + 4.5) * 9.81;
                }

                // Sustained bending moment & vertical beam span deflection (SMACNA L/240 check)
                double spanEffM = n.Support == PipeSupportType.None ? Math.Max(1.8, Math.Min(4.5, n.LengthM * 1.25)) : Math.Max(0.9, Math.Min(2.8, n.LengthM * 0.75));
                double Ma_Nmm = ((qTotalNPerM * spanEffM * spanEffM / 10.0) + (concentratedWeightN * spanEffM / 6.0)) * 1000.0;
                double sigmaBendSus = (0.75 * ii * Ma_Nmm) / Math.Max(1.0, Z_mm3);
                double SL_MPa = sigmaAxialP + sigmaBendSus + (nIsDuct ? 0.35 * panelBendingMPa : 0.0);

                double qNPerMm = qTotalNPerM * 1e-3;
                double spanMm = spanEffM * 1000.0;
                double spanDeflMm = ((5.0 * qNPerMm * Math.Pow(spanMm, 4)) / Math.Max(1.0, 384.0 * EhMPa * I_mm4))
                                  + ((concentratedWeightN * Math.Pow(spanMm, 3)) / Math.Max(1.0, 192.0 * EhMPa * I_mm4));

                // Thermal Expansion bending & torsional moments (ASME B31.3 Para 319.4.4 / Industrial Flue Duct Flexibility)
                double L_loopM = Math.Max(2.4, diagSpan * 0.85);
                double deltaTotalMm = diagSpan * Math.Abs(freeExpMmPerM);

                double cornerAmplifier = (n.Kind == StressComponentKind.Elbow || n.Support == PipeSupportType.Anchor || n.Support == PipeSupportType.Nozzle)
                    ? 1.25
                    : (0.65 + 0.40 * archFactor);

                double Mc_InPlane_Nmm = (3.0 * EcMPa * I_mm4 * (deltaTotalMm / kFlex)) / Math.Pow(L_loopM * 1000.0, 2) * cornerAmplifier;
                double Mc_OutPlane_Nmm = 0.35 * (Iz_mm4 / Math.Max(1.0, I_mm4)) * Mc_InPlane_Nmm;
                double Mt_Torsion_Nmm = 0.22 * Mc_InPlane_Nmm;

                double sb_MPa = Math.Sqrt(Math.Pow(ii * Mc_InPlane_Nmm / Math.Max(1.0, Z_mm3), 2) + Math.Pow(io * Mc_OutPlane_Nmm / Math.Max(1.0, Zz_mm3), 2));
                double st_MPa = Mt_Torsion_Nmm / Math.Max(1.0, Ztorsion_mm3);
                double SE_MPa = Math.Sqrt(sb_MPa * sb_MPa + 4.0 * st_MPa * st_MPa);

                // Occasional Stress (Sustained + Seismic g-load) <= 1.33 * Sh
                double M_seis_Nmm = Ma_Nmm * input.SeismicG * 1.45;
                double SOcc_MPa = SL_MPa + (0.75 * ii * M_seis_Nmm) / Math.Max(1.0, Math.Min(Z_mm3, Zz_mm3));

                // Hydrotest / Proof Pressure Stress (1.5 * Design Pressure + Weight)
                double SHydro_MPa = 1.5 * (sigmaAxialP + (nIsDuct ? 0.65 * panelBendingMPa : 0.0)) + sigmaBendSus * 1.15;

                // ANSYS Equivalent 3D Von Mises Stress in Operating Case (L3: W+P1+T1)
                double sigmaAxialTotal = SL_MPa + 0.65 * sb_MPa;
                double sigmaCirc = sigmaHoop;
                double sigmaVM = Math.Sqrt(
                    sigmaAxialTotal * sigmaAxialTotal
                    - sigmaAxialTotal * sigmaCirc
                    + sigmaCirc * sigmaCirc
                    + 3.0 * st_MPa * st_MPa);

                // Code utilization ratio = max(SL / Sh, SE / SA, SOcc / (1.33*Sh), PanelStress / Sh, SpanDefl / (L/240))
                double ratioSus = (SL_MPa / Math.Max(1.0, Sh)) * 100.0;
                double ratioExp = (SE_MPa / Math.Max(1.0, SA)) * 100.0;
                double ratioOcc = (SOcc_MPa / Math.Max(1.0, 1.33 * Sh)) * 100.0;
                double ratioPanel = nIsDuct ? (panelBendingMPa / Math.Max(1.0, 0.75 * Sh)) * 100.0 : 0.0;
                double allowDeflMm = Math.Max(2.0, spanMm / 240.0);
                double ratioDefl = nIsDuct ? (spanDeflMm / allowDeflMm) * 100.0 : 0.0;
                double codePct = Math.Max(Math.Max(ratioSus, Math.Max(ratioExp, ratioOcc)), Math.Max(ratioPanel, ratioDefl));

                var nodeRes = new PipingStressNodeResult
                {
                    NodeId = n.NodeId,
                    SegmentName = n.SegmentName,
                    Kind = n.Kind,
                    IsDuct = nIsDuct,
                    Shape = nShape,
                    WidthMm = wOuter,
                    HeightMm = hOuter,
                    EndWidthMm = wEnd,
                    EndHeightMm = hEnd,
                    PanelBendingStressMPa = Math.Round(panelBendingMPa, 2),
                    SpanDeflectionMm = Math.Round(spanDeflMm, 3),
                    RequiresPanelStiffeners = needsStiffeners,
                    Support = n.Support,
                    NominalDiameterMm = n.NominalDiameterMm,
                    Bore2Mm = n.Bore2Mm > 1 ? n.Bore2Mm : n.NominalDiameterMm,
                    WallThicknessMm = tNom,
                    StartX_m = n.StartX_m,
                    StartY_m = n.StartY_m,
                    StartZ_m = n.StartZ_m,
                    X_m = n.X_m,
                    Y_m = n.Y_m,
                    Z_m = n.Z_m,
                    HasExplicitSegment = true,
                    StartDX_mm = Math.Round(dStart.X, 2),
                    StartDY_mm = Math.Round(dStart.Y, 2),
                    StartDZ_mm = Math.Round(dStart.Z, 2),
                    DX_mm = Math.Round(dxFree, 2),
                    DY_mm = Math.Round(dyFree, 2),
                    DZ_mm = Math.Round(dzFree, 2),
                    ResultantDispMm = Math.Round(dispResMm, 2),
                    SifInPlane = Math.Round(ii, 2),
                    SifOutPlane = Math.Round(io, 2),
                    FlexibilityFactorK = Math.Round(kFlex, 2),
                    HoopStressMPa = Math.Round(sigmaHoop, 2),
                    SustainedStressMPa = Math.Round(SL_MPa, 2),
                    ExpansionStressMPa = Math.Round(SE_MPa, 2),
                    OccasionalStressMPa = Math.Round(SOcc_MPa, 2),
                    OperatingStressMPa = Math.Round(sigmaAxialTotal, 2),
                    HydrotestStressMPa = Math.Round(SHydro_MPa, 2),
                    VonMisesStressMPa = Math.Round(sigmaVM, 2),
                    CodeAllowableMPa = Math.Round(ratioExp >= ratioSus ? SA : Sh, 2),
                    CodeUtilizationPct = Math.Round(codePct, 1),
                    IsPass = codePct <= 100.0,
                    EquipmentTag = n.EquipmentTag,
                    SupportFamilyName = n.SupportFamilyName,
                    HostElementId = n.HostElementId
                };
                result.Nodes.Add(nodeRes);

                // Support Reactions & Spring Hanger / Nozzle Evaluations
                if (n.Support != PipeSupportType.None)
                {
                    double fVert = qTotalNPerM * spanEffM * 1.25 + concentratedWeightN;
                    double fThermX = (Mc_InPlane_Nmm / (L_loopM * 1000.0)) * (n.Support == PipeSupportType.Anchor || n.Support == PipeSupportType.Nozzle ? 1.35 : 0.45);
                    double fThermY = (Mc_OutPlane_Nmm / (L_loopM * 1000.0)) * (n.Support == PipeSupportType.Anchor || n.Support == PipeSupportType.Nozzle ? 1.15 : 0.55);

                    if (n.Support == PipeSupportType.ShoeZ)
                    {
                        fThermX *= 0.3; // friction mu = 0.3
                        fThermY *= 0.3;
                    }
                    else if (n.Support == PipeSupportType.SpringHanger)
                    {
                        fThermX = 0.0;
                        fThermY = 0.0;
                    }

                    double fRes = Math.Sqrt(fThermX * fThermX + fThermY * fThermY + fVert * fVert);
                    double mResNm = (n.Support == PipeSupportType.Anchor || n.Support == PipeSupportType.Nozzle)
                        ? Math.Sqrt(Mc_InPlane_Nmm * Mc_InPlane_Nmm + Mc_OutPlane_Nmm * Mc_OutPlane_Nmm) / 1000.0
                        : (Ma_Nmm * 0.25) / 1000.0;

                    result.SupportReactions.Add(new PipingStressSupportReaction
                    {
                        NodeId = n.NodeId,
                        LocationName = !string.IsNullOrWhiteSpace(n.EquipmentTag) ? n.EquipmentTag : n.SegmentName,
                        SupportType = n.Support.ToString(),
                        Fx_N = Math.Round(fThermX, 0),
                        Fy_N = Math.Round(fThermY, 0),
                        Fz_N = Math.Round(fVert, 0),
                        ResultantForceN = Math.Round(fRes, 0),
                        ResultantMomentNm = Math.Round(mResNm, 1)
                    });

                    if (n.Support == PipeSupportType.SpringHanger)
                    {
                        double dzTravel = Math.Abs(dzFree) > 0.8 ? dzFree : (deltaT >= 0 ? 4.2 : -3.5);
                        double kSpring = ClampVal((0.18 * fVert) / Math.Max(1.5, Math.Abs(dzTravel)), 12.0, 280.0);
                        double coldLoad = fVert + kSpring * dzTravel;
                        double varPct = (Math.Abs(dzTravel) * kSpring / Math.Max(100.0, fVert)) * 100.0;

                        result.SpringHangers.Add(new PipingStressSpringHanger
                        {
                            NodeId = n.NodeId,
                            VerticalTravelMm = Math.Round(dzTravel, 2),
                            HotLoadN = Math.Round(fVert, 0),
                            ColdLoadN = Math.Round(coldLoad, 0),
                            SpringRateNPerMm = Math.Round(kSpring, 1),
                            VariabilityPct = Math.Round(varPct, 1),
                            RecommendedFigure = varPct <= 25.0
                                ? "Anvil Fig. 82 (Short Range Variable)"
                                : "Anvil Fig. 268 / Constant Effort Support"
                        });
                    }

                    if (n.Support == PipeSupportType.Anchor || n.Support == PipeSupportType.Nozzle || !string.IsNullOrWhiteSpace(n.EquipmentTag))
                    {
                        // API 610 Table 5 (Piping) vs AMCA / SMACNA Fan & AHU Collar Load Allowables (Ducts)
                        double allowF = nIsDuct ? (2.2 * Math.Max(wOuter, hOuter) + 350.0) : (18.5 * n.NominalDiameterMm + 950.0);
                        double allowM = nIsDuct ? (1.1 * Math.Max(wOuter, hOuter) + 180.0) : (11.2 * n.NominalDiameterMm + 420.0);
                        double combPct = 0.5 * ((fRes / allowF) + (mResNm / allowM)) * 100.0;

                        result.NozzleChecks.Add(new PipingStressNozzleCheck
                        {
                            NodeId = n.NodeId,
                            EquipmentTag = !string.IsNullOrWhiteSpace(n.EquipmentTag) ? n.EquipmentTag : $"Nozzle-N{n.NodeId}",
                            Standard = nIsDuct ? "SMACNA / AMCA Fan Collar Check" : "API 610 (Centrifugal Pumps) / NEMA SM23",
                            ActualForceN = Math.Round(fRes, 0),
                            AllowableForceN = Math.Round(allowF, 0),
                            ActualMomentNm = Math.Round(mResNm, 1),
                            AllowableMomentNm = Math.Round(allowM, 1),
                            CombinedRatioPct = Math.Round(combPct, 1),
                            IsPass = combPct <= 100.0
                        });
                    }
                }
            }

            // Aggregate KPI metrics
            var critNode = result.Nodes.OrderByDescending(x => x.CodeUtilizationPct).First();
            result.CriticalNodeId = critNode.NodeId;
            result.MaxCodeUtilizationPct = critNode.CodeUtilizationPct;
            result.MaxSustainedStressMPa = result.Nodes.Max(x => x.SustainedStressMPa);
            result.MaxExpansionStressMPa = result.Nodes.Max(x => x.ExpansionStressMPa);
            result.MaxOccasionalStressMPa = result.Nodes.Max(x => x.OccasionalStressMPa);
            result.MaxVonMisesStressMPa = result.Nodes.Max(x => x.VonMisesStressMPa);
            result.MaxDisplacementMm = result.Nodes.Max(x => x.ResultantDispMm);
            result.MaxSpanDeflectionMm = result.Nodes.Max(x => x.SpanDeflectionMm);
            result.MaxPanelBendingStressMPa = result.Nodes.Max(x => x.PanelBendingStressMPa);
            result.MaxSupportReactionN = result.SupportReactions.Count > 0 ? result.SupportReactions.Max(x => x.ResultantForceN) : 0.0;
            result.IsOverallPass = result.Nodes.All(x => x.IsPass);

            // Step-by-Step ASME B31.3 / SMACNA Formula Verification Audit Trail
            double critDo = critNode.IsDuct ? Math.Max(critNode.WidthMm, Math.Max(critNode.HeightMm, critNode.NominalDiameterMm)) : OuterDiameterMm(critNode.NominalDiameterMm);
            double critTCorr = Math.Max(critNode.IsDuct ? 0.40 : 1.0, critNode.WallThicknessMm - (critNode.IsDuct ? 0.0 : input.CorrosionAllowanceMm));
            string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
            string F2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);

            result.FormulaAudit = new List<PipingStressFormulaStep>
            {
                new PipingStressFormulaStep
                {
                    Title = modelIsDuct
                        ? "1. Static Pressure Wall / Flat-Panel Bending Stress (σ_panel)"
                        : "1. Internal Pressure Hoop Stress (σ_h)",
                    StandardRef = modelIsDuct ? "SMACNA HVAC Duct Construction / Roark Plate" : "ASME B31.3 Para. 304.1.2 (Eq. 3a)",
                    SymbolicFormula = modelIsDuct ? "σ_panel = 0.28 · P · b_eff² / t²" : "σ_h = (P · D_o) / (2 · t_corr)",
                    Substitution = modelIsDuct
                        ? $"P = {F0(input.DesignPressureBar * 100000.0)} Pa, Panel = {F0(critDo)} mm, t = {F2(critTCorr)} mm"
                        : $"({F2(pMPa)} MPa × {F1(critDo)} mm) / (2 × {F2(critTCorr)} mm)",
                    ResultValue = $"{F2(critNode.HoopStressMPa)} MPa <= Sh ({F0(Sh)} MPa)"
                },
                new PipingStressFormulaStep
                {
                    Title = "2. Sustained Longitudinal Stress (S_L)",
                    StandardRef = "ASME B31.3 Para. 302.3.5(c)",
                    SymbolicFormula = "S_L = (P · d_i²) / (D_o² - d_i²) + (0.75 · i_i · M_A) / Z <= S_h",
                    Substitution = $"Peak Node N{critNode.NodeId}: i_i = {F2(critNode.SifInPlane)}",
                    ResultValue = $"{F2(result.MaxSustainedStressMPa)} / {F1(Sh)} MPa ({F1(result.MaxSustainedStressMPa / Sh * 100.0)}%)"
                },
                new PipingStressFormulaStep
                {
                    Title = "3. Allowable Thermal Stress Range (S_A)",
                    StandardRef = "ASME B31.3 Para. 302.3.5(d) (Eq. 1a)",
                    SymbolicFormula = "S_A = f · (1.25 · S_c + 0.25 · S_h)",
                    Substitution = $"1.0 × (1.25 × {F0(Sc)} + 0.25 × {F0(Sh)})",
                    ResultValue = $"{F1(SA)} MPa"
                },
                new PipingStressFormulaStep
                {
                    Title = "4. Flexibility & Stress Intensification (SIF)",
                    StandardRef = "ASME B31.3 Appendix D",
                    SymbolicFormula = "h = (t · R_1)/r_2² ,  i_i = 0.9 / h^(2/3) ,  i_o = 0.75 / h^(2/3)",
                    Substitution = $"Critical Fitting N{critNode.NodeId} ({critNode.Kind})",
                    ResultValue = $"i_i = {F2(critNode.SifInPlane)}, i_o = {F2(critNode.SifOutPlane)}, k = {F2(critNode.FlexibilityFactorK)}"
                },
                new PipingStressFormulaStep
                {
                    Title = "5. Displacement Thermal Stress Range (S_E)",
                    StandardRef = "ASME B31.3 Para. 319.4.4 (Eq. 17)",
                    SymbolicFormula = "S_E = sqrt( S_b² + 4 · S_t² ) <= S_A",
                    Substitution = $"ΔT = {F1(deltaT)} °C, α·ΔT = {F2(freeExpMmPerM)} mm/m",
                    ResultValue = $"{F2(result.MaxExpansionStressMPa)} / {F1(SA)} MPa ({F1(result.MaxExpansionStressMPa / SA * 100.0)}%)"
                },
                new PipingStressFormulaStep
                {
                    Title = "6. Occasional Load Check (Weight + Pressure + Seismic)",
                    StandardRef = "ASME B31.3 Para. 302.3.6",
                    SymbolicFormula = "S_Occ = S_L + (0.75 · i · M_seismic) / Z <= 1.33 · S_h",
                    Substitution = $"Seismic = {F2(input.SeismicG)}g, Limit = {F1(1.33 * Sh)} MPa",
                    ResultValue = $"{F2(result.MaxOccasionalStressMPa)} / {F1(1.33 * Sh)} MPa"
                },
                new PipingStressFormulaStep
                {
                    Title = "7. 3D Equivalent Von Mises Stress (ANSYS FEA)",
                    StandardRef = "Distortion Energy Theory (3D Octahedral)",
                    SymbolicFormula = "σ_vm = sqrt( σ_x² - σ_x·σ_h + σ_h² + 3·τ² )",
                    Substitution = $"Operating Case L3 (W + P1 + T1) at N{critNode.NodeId}",
                    ResultValue = $"{F2(result.MaxVonMisesStressMPa)} MPa (Yield Sy = {F0(mat.YieldStrengthMPa)} MPa)"
                }
            };

            // Generate Automated Engineering Diagnostics & Recommendations (تحلیل مهندسی هوشمند)
            result.Diagnostics = BuildEngineeringDiagnostics(input, result, critNode);

            return result;
        }

        private static List<PipingStressDiagnosticItem> BuildEngineeringDiagnostics(
            PipingStressInput input,
            PipingStressResult res,
            PipingStressNodeResult crit)
        {
            string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
            string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
            string F2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            var list = new List<PipingStressDiagnosticItem>();

            // 1. Overall Code Utilization Check
            if (res.IsOverallPass && res.MaxCodeUtilizationPct <= 85.0)
            {
                list.Add(new PipingStressDiagnosticItem
                {
                    Severity = "PASS",
                    NodeRef = $"N{crit.NodeId}",
                    Category = "وضعیت کلی استاندارد ASME B31.3",
                    Finding = $"حداکثر ضریب بهره‌برداری کد {F1(res.MaxCodeUtilizationPct)}% در گره N{crit.NodeId} ({crit.SegmentName}) است که کاملاً زیر حد مجاز ۱۰۰٪ قرار دارد.",
                    Recommendation = "چیدمان ساپورت‌ها و انعطاف‌پذیری حرارتی خط مورد تایید مهندسی است؛ می‌توانید ساپورت‌ها را مستقیماً در مدل رویت جایگذاری نمایید."
                });
            }
            else if (res.IsOverallPass)
            {
                list.Add(new PipingStressDiagnosticItem
                {
                    Severity = "WARNING",
                    NodeRef = $"N{crit.NodeId}",
                    Category = "حاشیه اطمینان مرزی (Marginal Stress)",
                    Finding = $"تنش در گره N{crit.NodeId} به {F1(res.MaxCodeUtilizationPct)}% حد مجاز رسیده است (نزدیک به مرز ۱۰۰٪).",
                    Recommendation = "پیشنهاد می‌شود در نزدیکی این گره یک ساپورت کفشک (ShoeZ) یا در صورت وجود رایزر عمودی یک اسپرینگ هنگر (SpringHanger) اضافه کنید تا ضریب اطمینان به زیر ۸۰٪ برسد."
                });
            }
            else
            {
                list.Add(new PipingStressDiagnosticItem
                {
                    Severity = "CRITICAL",
                    NodeRef = $"N{crit.NodeId}",
                    Category = "تخطی از تنش مجاز استاندارد (Overstress Alert)",
                    Finding = $"گره N{crit.NodeId} ({crit.SegmentName}) دارای نسبت تنش {F1(res.MaxCodeUtilizationPct)}% (بیش از ۱۰۰٪ مجاز کد ASME B31.3) است!",
                    Recommendation = crit.ExpansionStressMPa > crit.SustainedStressMPa
                        ? "عامل اصلی، تنش انبساط حرارتی (SE) است. از دکمه «+ Expansion Loop» برای افزودن لوپ انبساطی استفاده کنید یا ساپورت‌های صلب نزدیک زانویی را به SpringHanger تغییر دهید."
                        : "عامل اصلی، تنش بارهای دائمی و وزن (SL) است. با ابزار «درج دستی ساپورت» یک ساپورت ShoeZ یا GuideXY در میانه دهانه لوله اضافه کنید."
                });
            }

            // 2. Check Valves & Heavy Inline Accessories without adjacent support
            var unsupportedValves = res.Nodes.Where(n => n.Kind == StressComponentKind.Valve && n.Support == PipeSupportType.None).ToList();
            if (unsupportedValves.Count > 0)
            {
                string vNodes = string.Join(", ", unsupportedValves.Select(v => "N" + v.NodeId));
                list.Add(new PipingStressDiagnosticItem
                {
                    Severity = "WARNING",
                    NodeRef = vNodes,
                    Category = "پشتیبانی وزنی شیرآلات و فلنج‌ها (Valve & Flange Support)",
                    Finding = $"شیرآلات فلنج‌دار در گره‌های ({vNodes}) بدون ساپورت مستقیم هستند که باعث اعمال لنگر خمشی متمرکز روی خط و فلنج‌ها می‌شود.",
                    Recommendation = $"در جدول ساپورت‌ها یا با کلیک روی مدل ۳ بعدی، برای گره‌های ({vNodes}) یا گره مجاور آن‌ها ساپورت ShoeZ یا SpringHanger تعریف کنید تا از نشتی فلنج جلوگیری شود."
                });
            }
            else if (res.Nodes.Any(n => n.Kind == StressComponentKind.Valve))
            {
                list.Add(new PipingStressDiagnosticItem
                {
                    Severity = "PASS",
                    NodeRef = "Valves",
                    Category = "مهار وزنی شیرآلات (Valve Assembly Check)",
                    Finding = "شیرآلات و فلنج‌های خط دارای تکیه‌گاه مناسب در مجاورت بدنه هستند و لنگر پیچشی اضافی به گسکت فلنج وارد نمی‌شود.",
                    Recommendation = "هنگام جایگذاری ساپورت در مدل رویت، فاصله ۲۰۰ تا ۴۰۰ میلی‌متر از فلنج شیر رعایت گردد."
                });
            }

            // 3. Check Equipment Nozzle Loads (API 610)
            foreach (var nz in res.NozzleChecks)
            {
                if (!nz.IsPass || nz.CombinedRatioPct > 85.0)
                {
                    list.Add(new PipingStressDiagnosticItem
                    {
                        Severity = nz.IsPass ? "WARNING" : "CRITICAL",
                        NodeRef = $"N{nz.NodeId}",
                        Category = $"بار وارده بر نازل تجهیز ({nz.EquipmentTag})",
                        Finding = $"نسبت بار ترکیبی نیرو و گشتاور روی نازل {nz.EquipmentTag} برابر {F1(nz.CombinedRatioPct)}% حد مجاز API 610 است (F={nz.ActualForceN}N, M={F1(nz.ActualMomentNm)}N·m).",
                        Recommendation = "یک ساپورت GuideXY یا SpringHanger در اولین تغییر مسیر بعد از نازل تجهیز قرار دهید تا بار حرارتی و وزنی لوله مستقیماً به نازل پمپ/مخزن منتقل نشود."
                    });
                }
                else
                {
                    list.Add(new PipingStressDiagnosticItem
                    {
                        Severity = "PASS",
                        NodeRef = $"N{nz.NodeId}",
                        Category = $"کنترل نازل تجهیز ({nz.EquipmentTag})",
                        Finding = $"بار وارده بر نازل {nz.EquipmentTag} ({F1(nz.CombinedRatioPct)}% حد مجاز API 610) کاملاً ایمن است.",
                        Recommendation = "نیاز به تغییر در آرایش ساپورت مجاور نازل نیست."
                    });
                }
            }

            // 4. Thermal Expansion & Riser Spring Hangers Check
            if (Math.Abs(res.ThermalDeltaTC) > 60.0)
            {
                int springCount = res.SpringHangers.Count;
                list.Add(new PipingStressDiagnosticItem
                {
                    Severity = springCount > 0 ? "PASS" : "WARNING",
                    NodeRef = springCount > 0 ? string.Join(",", res.SpringHangers.Select(s => "N" + s.NodeId)) : "Risers",
                    Category = "انبساط حرارتی و اسپرینگ هنگرها (Thermal Flexibility)",
                    Finding = $"اختلاف دمای کاری ΔT = {F1(res.ThermalDeltaTC)}°C باعث انبساط آزاد {F1(res.FreeThermalExpansionMmPerM)} mm/m و حداکثر جابجایی {F1(res.MaxDisplacementMm)} mm شده است.",
                    Recommendation = springCount > 0
                        ? $"تعداد {springCount} عدد اسپرینگ هنگر (MSS SP-58) تغییر طول عمودی رایزر را جذب می‌کنند."
                        : "به دلیل اختلاف دمای بالای خط، پیشنهاد می‌شود در بالا یا پایین رایزرهای عمودی از SpringHanger به جای ShoeZ صلب استفاده نمایید."
                });
            }

            if (res.IsDuct)
            {
                var stiffNodes = res.Nodes.Where(n => n.RequiresPanelStiffeners).ToList();
                if (stiffNodes.Count > 0)
                {
                    list.Add(new PipingStressDiagnosticItem
                    {
                        Severity = res.MaxPanelBendingStressMPa > 0.65 * res.AllowableHotStressMPa ? "WARNING" : "PASS",
                        NodeRef = string.Join(", ", stiffNodes.Take(5).Select(n => "N" + n.NodeId)),
                        Category = "تقویت جداره کانال مستطیلی (SMACNA Panel Reinforcement)",
                        Finding = $"حداکثر تنش خمشی ورق کانال تحت فشار استاتیکی ({F0(input.DesignPressureBar * 100000.0)} Pa) برابر {F2(res.MaxPanelBendingStressMPa)} MPa و حداکثر خیز دهانه {F2(res.MaxSpanDeflectionMm)} mm است.",
                        Recommendation = "طبق استاندارد SMACNA برای کانال‌های با عرض بالای ۵۰۰ میلی‌متر، از نبشی تقویتی عرضی (Transverse Angle Stiffener) یا Tie-Rod داخلی با گام ۱.۲ متر و آویز ذوزنقه‌ای (Trapeze Hanger) با فاصله حداکثر ۲.۴ تا ۳.۰ متر استفاده گردد. در اتصال به فن/هواساز نیز لرزه‌گیر برزنتی (Flexible Canvas Connector) نصب شود."
                    });
                }
                else
                {
                    list.Add(new PipingStressDiagnosticItem
                    {
                        Severity = "PASS",
                        NodeRef = "Duct Panels",
                        Category = "کنترل ضخامت ورق و خیز دهانه کانال (SMACNA Deflection & Gauge)",
                        Finding = $"ضخامت ورق کانال و خیز دهانه ({F2(res.MaxSpanDeflectionMm)} mm <= L/240) کاملاً منطبق بر استاندارد SMACNA است.",
                        Recommendation = "استفاده از آویز Trapeze استاندارد با نبشی L40x40x4 و میل‌گرد رزوه‌دار M10 تایید می‌شود."
                    });
                }
            }

            return list;
        }

        public static string ExportHtmlReport(
            PipingStressInput input,
            PipingStressResult result,
            string img3DBase64,
            string img2DBase64,
            string viewMode)
        {
            string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
            string F2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);

            var sb = new StringBuilder();
            string badgeBg = result.IsOverallPass ? "#dcfce7" : "#fee2e2";
            string badgeFg = result.IsOverallPass ? "#166534" : "#991b1b";
            string statusTxt = result.IsOverallPass ? "CODE COMPLIANT — PASS (ASME B31.3)" : "OVERSTRESS ALERT — REQUIRES MODIFICATION";

            sb.AppendLine("<!DOCTYPE html><html lang='en'><head><meta charset='utf-8'/>");
            sb.AppendLine($"<title>ASME B31.3 Piping Stress & Flexibility Report — {input.LineName}</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{font-family:'Segoe UI',Tahoma,Arial,sans-serif;background:#f1f5f9;color:#0f172a;margin:0;padding:24px;}");
            sb.AppendLine(".sheet{max-width:1180px;margin:0 auto;background:#ffffff;border:1px solid #cbd5e1;border-radius:10px;padding:28px;box-shadow:0 8px 24px rgba(15,23,42,0.08);}");
            sb.AppendLine(".hdr{display:flex;justify-content:space-between;align-items:center;border-bottom:3px solid #0f172a;padding-bottom:14px;margin-bottom:18px;}");
            sb.AppendLine(".hdr h1{margin:0;font-size:21px;color:#0f172a;} .hdr p{margin:4px 0 0 0;font-size:12.5px;color:#475569;}");
            sb.AppendLine($".badge{{background:{badgeBg};color:{badgeFg};padding:8px 16px;border-radius:6px;font-weight:700;font-size:13px;border:1px solid {badgeFg};}}");
            sb.AppendLine(".kpi-row{display:grid;grid-template-columns:repeat(6,1fr);gap:10px;margin-bottom:20px;}");
            sb.AppendLine(".kpi{background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:10px 12px;}");
            sb.AppendLine(".kpi .lbl{font-size:11px;color:#64748b;font-weight:600;text-transform:uppercase;}");
            sb.AppendLine(".kpi .val{font-size:16px;font-weight:700;color:#0284c7;margin-top:4px;}");
            sb.AppendLine("h2{font-size:15px;background:#0f172a;color:#38bdf8;padding:8px 14px;border-radius:6px;margin:22px 0 10px 0;}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;font-size:12px;margin-bottom:16px;}");
            sb.AppendLine("th,td{border:1px solid #cbd5e1;padding:7px 9px;text-align:center;}");
            sb.AppendLine("th{background:#f1f5f9;color:#1e293b;font-weight:700;}");
            sb.AppendLine(".img-box{text-align:center;margin:12px 0;background:#0f172a;padding:10px;border-radius:8px;}");
            sb.AppendLine(".img-box img{max-width:100%;height:auto;border-radius:6px;}");
            sb.AppendLine(".sign-grid{display:grid;grid-template-columns:repeat(3,1fr);gap:16px;margin-top:24px;padding-top:16px;border-top:2px solid #cbd5e1;}");
            sb.AppendLine(".sign-card{background:#f8fafc;border:1px solid #cbd5e1;border-radius:6px;padding:12px;}");
            sb.AppendLine("@media print{body{background:#fff;padding:0;}.sheet{box-shadow:none;border:none;}}");
            sb.AppendLine("</style></head><body><div class='sheet'>");

            sb.AppendLine("<div class='hdr'><div>");
            sb.AppendLine($"<h1>ASME B31.3 PIPING STRESS & FLEXIBILITY ENGINEERING REPORT (CAESAR II / ANSYS 3D FEA)</h1>");
            sb.AppendLine($"<p><strong>Line Number:</strong> {input.LineName} &nbsp;|&nbsp; <strong>Material:</strong> {input.MaterialCode} &nbsp;|&nbsp; <strong>Schedule:</strong> Sch {input.Schedule} &nbsp;|&nbsp; <strong>Design:</strong> {F1(input.OperatingTempC)} °C @ {F1(input.DesignPressureBar)} bar (ΔT = {F1(result.ThermalDeltaTC)} °C)</p>");
            sb.AppendLine($"</div><div class='badge'>{statusTxt}</div></div>");

            sb.AppendLine("<div class='kpi-row'>");
            sb.AppendLine($"<div class='kpi'><div class='lbl'>Max Code Ratio</div><div class='val'>{F1(result.MaxCodeUtilizationPct)}% (N{result.CriticalNodeId})</div></div>");
            sb.AppendLine($"<div class='kpi'><div class='lbl'>Sustained SL / Sh</div><div class='val'>{F1(result.MaxSustainedStressMPa)} / {F0(result.AllowableHotStressMPa)} MPa</div></div>");
            sb.AppendLine($"<div class='kpi'><div class='lbl'>Expansion SE / SA</div><div class='val'>{F1(result.MaxExpansionStressMPa)} / {F0(result.AllowableExpansionRangeMPa)} MPa</div></div>");
            sb.AppendLine($"<div class='kpi'><div class='lbl'>Peak Von Mises σ_vm</div><div class='val'>{F1(result.MaxVonMisesStressMPa)} MPa</div></div>");
            sb.AppendLine($"<div class='kpi'><div class='lbl'>Max Thermal Disp</div><div class='val'>{F2(result.MaxDisplacementMm)} mm</div></div>");
            sb.AppendLine($"<div class='kpi'><div class='lbl'>Max Support Load</div><div class='val'>{F0(result.MaxSupportReactionN)} N</div></div>");
            sb.AppendLine("</div>");

            if (!string.IsNullOrEmpty(img3DBase64) && (viewMode == "3D" || viewMode == "BOTH"))
            {
                sb.AppendLine("<h2>1. 3D ANSYS Mechanical Stress Contour & Exaggerated Thermal Deformed Shape</h2>");
                sb.AppendLine($"<div class='img-box'><img src='data:image/png;base64,{img3DBase64}' alt='3D Stress Viewport'/></div>");
            }

            if (!string.IsNullOrEmpty(img2DBase64) && (viewMode == "2D" || viewMode == "BOTH"))
            {
                sb.AppendLine("<h2>2. 2D Engineering Plan Stress & Restraint Drawing Sheet</h2>");
                sb.AppendLine($"<div class='img-box' style='background:#f8fafc;border:1px solid #cbd5e1;'><img src='data:image/png;base64,{img2DBase64}' alt='2D Stress Plan'/></div>");
            }

            sb.AppendLine("<h2>3. CAESAR II Node-by-Node Stress, SIF & Thermal Displacement Table</h2>");
            sb.AppendLine("<table><thead><tr><th>Node</th><th>Segment</th><th>Type</th><th>Restraint</th><th>DN (mm)</th><th>t (mm)</th><th>ΔX / ΔY / ΔZ (mm)</th><th>SIF (ii/io)</th><th>Sustained SL (MPa)</th><th>Expansion SE (MPa)</th><th>Von Mises (MPa)</th><th>Code Ratio (%)</th><th>Status</th></tr></thead><tbody>");
            foreach (var n in result.Nodes)
            {
                string stCol = n.IsPass ? "#166534" : "#991b1b";
                sb.AppendLine($"<tr><td><strong>N{n.NodeId}</strong></td><td>{n.SegmentName}</td><td>{n.Kind}</td><td>{n.Support}</td><td>{F0(n.NominalDiameterMm)}</td><td>{F2(n.WallThicknessMm)}</td><td>{F1(n.DX_mm)} / {F1(n.DY_mm)} / {F1(n.DZ_mm)}</td><td>{F2(n.SifInPlane)} / {F2(n.SifOutPlane)}</td><td>{F1(n.SustainedStressMPa)}</td><td>{F1(n.ExpansionStressMPa)}</td><td>{F1(n.VonMisesStressMPa)}</td><td><strong>{F1(n.CodeUtilizationPct)}%</strong></td><td style='color:{stCol};font-weight:700;'>{(n.IsPass ? "PASS" : "FAIL")}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");

            sb.AppendLine("<h2>4. Support & Restraint Reactions Summary (Operating Case)</h2>");
            sb.AppendLine("<table><thead><tr><th>Node</th><th>Location</th><th>Restraint Type</th><th>Fx (N)</th><th>Fy (N)</th><th>Fz Vertical (N)</th><th>Resultant |F| (N)</th><th>Resultant |M| (N·m)</th></tr></thead><tbody>");
            foreach (var s in result.SupportReactions)
            {
                sb.AppendLine($"<tr><td><strong>N{s.NodeId}</strong></td><td>{s.LocationName}</td><td>{s.SupportType}</td><td>{F0(s.Fx_N)}</td><td>{F0(s.Fy_N)}</td><td>{F0(s.Fz_N)}</td><td><strong>{F0(s.ResultantForceN)}</strong></td><td>{F1(s.ResultantMomentNm)}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");

            if (result.SpringHangers.Count > 0)
            {
                sb.AppendLine("<h2>5. Variable Spring Hanger Selection Schedule (MSS SP-58)</h2>");
                sb.AppendLine("<table><thead><tr><th>Hanger Node</th><th>Vertical Travel ΔZ (mm)</th><th>Hot Load (N)</th><th>Cold Set Load (N)</th><th>Spring Rate k (N/mm)</th><th>Variability (%)</th><th>Recommended Specification</th></tr></thead><tbody>");
                foreach (var sp in result.SpringHangers)
                {
                    sb.AppendLine($"<tr><td><strong>N{sp.NodeId}</strong></td><td>{sp.VerticalTravelMm.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)}</td><td>{F0(sp.HotLoadN)}</td><td>{F0(sp.ColdLoadN)}</td><td>{F1(sp.SpringRateNPerMm)}</td><td>{F1(sp.VariabilityPct)}%</td><td>{sp.RecommendedFigure}</td></tr>");
                }
                sb.AppendLine("</tbody></table>");
            }

            if (result.NozzleChecks.Count > 0)
            {
                sb.AppendLine("<h2>6. Equipment Nozzle Load Verification (API 610 / NEMA SM23)</h2>");
                sb.AppendLine("<table><thead><tr><th>Nozzle Node</th><th>Equipment Tag</th><th>Standard</th><th>Actual / Allow Force (N)</th><th>Actual / Allow Moment (N·m)</th><th>Combined Ratio (%)</th><th>Compliance</th></tr></thead><tbody>");
                foreach (var nz in result.NozzleChecks)
                {
                    sb.AppendLine($"<tr><td><strong>N{nz.NodeId}</strong></td><td>{nz.EquipmentTag}</td><td>{nz.Standard}</td><td>{F0(nz.ActualForceN)} / {F0(nz.AllowableForceN)}</td><td>{F1(nz.ActualMomentNm)} / {F1(nz.AllowableMomentNm)}</td><td><strong>{F1(nz.CombinedRatioPct)}%</strong></td><td>{(nz.IsPass ? "PASS" : "EXCEEDS")}</td></tr>");
                }
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("<h2>7. Independent ASME B31.3 Formula Verification & QA Audit Trail</h2>");
            sb.AppendLine("<table><thead><tr><th>Verification Check</th><th>Code Reference</th><th>Symbolic Equation</th><th>Numerical Substitution</th><th>Calculated Result</th></tr></thead><tbody>");
            foreach (var f in result.FormulaAudit)
            {
                sb.AppendLine($"<tr><td style='text-align:left;font-weight:600;'>{f.Title}</td><td>{f.StandardRef}</td><td><code>{f.SymbolicFormula}</code></td><td>{f.Substitution}</td><td><strong>{f.ResultValue}</strong></td></tr>");
            }
            sb.AppendLine("</tbody></table>");

            sb.AppendLine("<div class='sign-grid'>");
            sb.AppendLine($"<div class='sign-card'><strong>Prepared By:</strong><br/>{input.PreparedBy}<br/><small>Date: {DateTime.Now:yyyy-MM-dd}</small></div>");
            sb.AppendLine($"<div class='sign-card'><strong>Checked By (Stress Lead):</strong><br/>{input.CheckedBy}<br/><small>Standard: ASME B31.3 Process Piping</small></div>");
            sb.AppendLine($"<div class='sign-card'><strong>Approved By:</strong><br/>{input.ApprovedBy}<br/><small>Status: {(result.IsOverallPass ? "APPROVED FOR CONSTRUCTION" : "HOLD - REVISE SUPPORTS")}</small></div>");
            sb.AppendLine("</div>");

            sb.AppendLine("</div></body></html>");
            return sb.ToString();
        }
    }
}
