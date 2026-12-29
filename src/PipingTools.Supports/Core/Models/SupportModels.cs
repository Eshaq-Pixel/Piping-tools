using System;
using System.Collections.Generic;

namespace VfrPipeSupport.Core.Models
{
    public enum SupportTagNamingMode
    {
        StandardP0206 = 0,      // Full P0206 sheet coding: e.g. GS6A-6-100-001, S1-6-100-001K-b
        CompactAreaSerial = 1,  // Project compact tag: PS-100-001
        StdAreaSerial = 2,      // Standard + Area + Serial: GS6A-100-001
        CustomManual = 3        // Direct user-typed tag override
    }

    public enum SupportCategory
    {
        Anchor,
        DirectionalStop,
        Guide,
        Shoe,
        RestingConcrete,
        RestingFoundation,
        RestingStructure,
        Spring,
        RiserTrunnion,
        FieldSupport,
        ClampAndHardware,
        PadBaseAndFoundation
    }

    public enum GeometryArchetype
    {
        FoundationPedestal,       // F01, F02
        BasePlateDetail,          // BPLA, BPLR, BPLS
        AdjustStanchionOneBolt,   // ADS-1B
        AdjustStanchionFourBolt,  // ADS-4B
        TrunnionOnFoundation,     // AF31, DF31, DF33, DF35, GF31, GF33, RF31..RF37
        TrunnionOnStructure,      // AS31, DS31, DS32, GS35, GS36, RS31, RS32
        ShoeSlide,                // S1, S6, S10
        ShoeAnchor,               // AS1, AS3
        ShoeGuide,                // GS1, GS3
        ShoeDirectionalStop,      // DS1, DS3, DS7, DS8
        BarePipeLugAnchor,        // AS6, AS7
        BarePipeStopper,          // DS6, DS9, GS6
        UBoltRestraint,           // AS8, GS8, RS44, RS84
        UBandRestraint,           // AS9
        NonMetalClampShoe,        // AS21, GS9, S21, S22
        FieldSupportFrame,        // FS1, FS2
        CantileverBracket,        // RC1, RS1, RS3, RS18, RS24, RS25, RS26, RS29, RS30
        KneeBracedBracket,        // RC3, RS5, RS7
        PortalFrameStanding,      // RC5, RC8, RF5, RS9, RS11, RS12, RS14, RS22, RS23
        PortalFrameHanging,       // RC10, RC11, RS17, RS19
        TPostFrame,               // RC7, RF7, RS27, RS28, RS94
        HeavyPipeTPost,           // RF9
        SpanningBeam,             // RC13, RS13
        StandingLFrame,           // RC14
        SleeperFoundation,        // RF2, RF3
        MotherPipeSupport,        // RS61, RS62, RS63, RS64, RS65
        ValveSupport,             // RS92A, RS92B
        ContinuousBeamSupport,    // RS95, RS96
        SpringSupport,            // SF61, SF62, SS61, SS62
        RiserTrunnion,            // TR1, TR2
        PipeClampHardware,        // PC, PCH, RC, RCH
        UBoltHardware,            // UBT
        UBandHardware,            // UBD
        BeamClampHardware,        // BC
        LugPlateHardware,         // LPT
        GussetBranchSupport,      // PS2, PS3
        PipePadHardware,          // PS23, PS24
        WasherHardware,           // PW
        StraightBoltHardware      // STB
    }

    /// <summary>
    /// Dimensional row extracted from P0206-000000-VFR-DRW-PD-001 tables.
    /// </summary>
    public class SupportDimensionRow
    {
        public string PipeSize { get; set; }        // Key NPS (e.g. "6\"", "1-1/2\"") or rod/beam size
        public double MinSizeInch { get; set; }     // For range-based rows (e.g. 2"~8")
        public double MaxSizeInch { get; set; }

        public string MemberSize { get; set; }      // Primary steel member symbol: A5, C15, H20, etc.
        public string SecondaryMember { get; set; } // Secondary member M1 / guide angle
        public string TrunnionSize { get; set; }    // Trunnion pipe NPS Q / Q1 / d
        public string ColumnSize { get; set; }      // Column pipe NPS Q2
        public string BoltSize { get; set; }        // Bolt/Rod UNC size (e.g. "5/8\"")

        // Principal dimensions in mm (as named on sheets)
        public double A { get; set; }
        public double B { get; set; }
        public double C { get; set; }
        public double D { get; set; }
        public double E { get; set; }
        public double F { get; set; }
        public double H { get; set; }
        public double L { get; set; }
        public double R { get; set; }
        public double S { get; set; }
        public double T { get; set; }
        public double T1 { get; set; }
        public double T2 { get; set; }
        public double HoleDia { get; set; }

        // Engineering limits
        public double MaxHeightMm { get; set; }
        public double MaxSpanMm { get; set; }
        public double AllowLoadW { get; set; }      // Vertical Wmax (kg)
        public double AllowLoadP { get; set; }      // Transverse Pmax (kg)
        public double AllowLoadF { get; set; }      // Axial Fmax (kg)
        public double WeightKg { get; set; }
        public string Remarks { get; set; }

        public SupportDimensionRow()
        {
            PipeSize = "";
            MemberSize = "";
            SecondaryMember = "";
            TrunnionSize = "";
            ColumnSize = "";
            BoltSize = "";
            Remarks = "";
        }
    }

    /// <summary>
    /// Full definition of a standard pipe support sheet from P0206-000000-VFR-DRW-PD-001.
    /// </summary>
    public class SupportStandardDef
    {
        public string Code { get; set; }
        public string Description { get; set; }
        public int SheetPage { get; set; }
        public SupportCategory Category { get; set; }
        public GeometryArchetype Archetype { get; set; }

        public string PipeSizeRange { get; set; }
        public string MaterialSummary { get; set; }
        public string CodingTemplate { get; set; }

        public string[] SubTypes { get; set; }
        public string DefaultSubType { get; set; }

        // Feature flags driving UI inputs & coding engine
        public bool UsesSubType { get; set; }
        public bool UsesMaterialCode { get; set; }
        public bool UsesShoeHeightCode { get; set; }
        public bool UsesLongerShoeOption { get; set; }
        public bool UsesReinfPadOption { get; set; }
        public bool UsesHeightH { get; set; }
        public bool UsesSpanA { get; set; }
        public bool UsesCantileverB { get; set; }
        public bool UsesMotherPipe { get; set; }
        public bool UsesOrientation { get; set; }
        public bool HasGuideAngles { get; set; }
        public bool HasAxialStoppers { get; set; }
        public bool HasSlidingPlate { get; set; }
        public bool HasBasePlate { get; set; }
        public bool IsAdjustable { get; set; }
        public bool IsTwoPieceTrunnion { get; set; }

        public double DefaultH { get; set; }
        public double DefaultA { get; set; }
        public double DefaultB { get; set; }
        public double MaxH { get; set; }
        public double MaxA { get; set; }

        public List<SupportDimensionRow> Dimensions { get; set; }

        public SupportStandardDef()
        {
            SubTypes = new string[0];
            DefaultSubType = "";
            Dimensions = new List<SupportDimensionRow>();
            DefaultH = 500;
            DefaultA = 500;
            DefaultB = 200;
            MaxH = 1200;
            MaxA = 2000;
        }

        public string CategoryDisplay
        {
            get
            {
                switch (Category)
                {
                    case SupportCategory.Anchor: return "Anchor (AF / AS)";
                    case SupportCategory.DirectionalStop: return "Directional & 3-Way Stop (DF / DS)";
                    case SupportCategory.Guide: return "Guide (GF / GS)";
                    case SupportCategory.Shoe: return "Shoe (S1..S22)";
                    case SupportCategory.RestingConcrete: return "Resting on Concrete (RC1..RC14)";
                    case SupportCategory.RestingFoundation: return "Resting on Foundation (RF2..RF37)";
                    case SupportCategory.RestingStructure: return "Resting on Structure (RS1..RS96)";
                    case SupportCategory.Spring: return "Spring Support (SF / SS)";
                    case SupportCategory.RiserTrunnion: return "Riser Trunnion (TR1 / TR2)";
                    case SupportCategory.FieldSupport: return "Field Support (FS1 / FS2)";
                    case SupportCategory.ClampAndHardware: return "Clamps, U-Bolts & Hardware";
                    case SupportCategory.PadBaseAndFoundation: return "Pads, Base Plates & Foundations";
                    default: return Category.ToString();
                }
            }
        }
    }

    /// <summary>
    /// User parameters submitted to build a support in PDMS / E3D.
    /// </summary>
    public class SupportBuildRequest
    {
        public SupportStandardDef Standard { get; set; }
        public PipeContext Pipe { get; set; }

        public string TargetZone { get; set; }
        public string AreaNo { get; set; }
        public string SerialNo { get; set; }
        public string SubType { get; set; }
        public string FieldMethod { get; set; }     // S (Steel) or C (Concrete) for FS1/FS2
        public string MaterialCode { get; set; }    // K, Y, W, X, Z, L, N, O
        public string ShoeHeightCode { get; set; }  // b (100), c (150), d (200), e (250)

        public bool LongerShoe { get; set; }        // Adds 'L' suffix (450mm instead of 300mm)
        public bool IncludeReinfPad { get; set; }   // Adds 'P' flag and 120-deg repad
        public bool CreateAttaForIsodraft { get; set; }

        public double HeightH { get; set; }         // H in mm (stanchion / frame height / shoe height)
        public double SpanA { get; set; }           // A in mm (frame span / cantilever length)
        public double OffsetB { get; set; }         // B in mm (overhang / width / secondary leg)
        public double RotationDeg { get; set; }     // Rotation around vertical axis / orientation CW from N
        public double RollDeg { get; set; }         // Rigid rotation of whole support about the pipe centerline (deg)
        public bool LightweightModel { get; set; }  // Skip nuts / washers / hollow bores in PDMS/E3D for fast 3D navigation (MTO unchanged)
        public string MotherPipeSize { get; set; }  // For PS2, PS3, RS61..RS65
        public string OverrideMemberSize { get; set; } // Optional manual override for member symbol (A5..H30)

        // Full Manual Overrides (0 or empty = Auto from P0206 PDF standard table)
        public double OverrideHeightH { get; set; }
        public double OverrideLengthL { get; set; }
        public double OverrideWidthB { get; set; }
        public double OverrideThicknessT { get; set; }
        public string OverrideTrunnionSize { get; set; }
        public double OverrideClearanceMm { get; set; } // < 0 = Auto (3mm for guides, 0mm for anchors)

        // In-place Edit / Replacement targets in AVEVA PDMS 12.1 SP4 & E3D
        public string ReplaceExistingStruRef { get; set; }
        public string ReplaceExistingAttaRef { get; set; }
        public string ReplaceExistingTag { get; set; }

        // Smart Tagging Options
        public SupportTagNamingMode TagNamingMode { get; set; }
        public string CustomTagOverride { get; set; }

        public SupportBuildRequest()
        {
            TargetZone = "/ZONE-PIPE-SUPPORTS";
            AreaNo = "100";
            SerialNo = "001";
            SubType = "";
            FieldMethod = "S";
            MaterialCode = "K";
            ShoeHeightCode = "b";
            CreateAttaForIsodraft = true;
            HeightH = 500;
            SpanA = 500;
            OffsetB = 200;
            RotationDeg = 0;
            MotherPipeSize = "8\"";
            OverrideMemberSize = "";
            OverrideTrunnionSize = "";
            OverrideClearanceMm = -1.0;
            ReplaceExistingStruRef = "";
            ReplaceExistingAttaRef = "";
            ReplaceExistingTag = "";
            TagNamingMode = SupportTagNamingMode.StandardP0206;
            CustomTagOverride = "";
        }
    }

    public class SupportBuildResult
    {
        public string SupportTag { get; set; }
        public SupportDimensionRow ResolvedDimension { get; set; }
        public List<SupportElement3D> Elements { get; set; }
        public string GeneratedScript { get; set; }
        public List<string> Warnings { get; set; }

        public SupportBuildResult()
        {
            Elements = new List<SupportElement3D>();
            Warnings = new List<string>();
        }
    }
}
