using System.Collections.Generic;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Data
{
    /// <summary>
    /// Pages 55-82 of P0206-000000-VFR-DRW-PD-001:
    /// Guides (GF31, GF33, GS1, GS3, GS6, GS8, GS9, GS35, GS36),
    /// Clamps/Lug/Gussets/Pads/Washer (LPT, PC, PCH, PS2, PS3, PS23, PS24, PW, RC, RCH),
    /// Resting on Concrete Wall (RC1, RC3, RC5, RC7, RC8, RC10, RC11, RC13, RC14).
    /// </summary>
    internal static class StandardCatalog_GuidesClampsConcrete
    {
        public static void Register(List<SupportStandardDef> list)
        {
            // Page 55: GF31 - Guide (Trunnion Type on F/D)
            list.Add(new SupportStandardDef
            {
                Code = "GF31",
                Description = "GUIDE (TRUNNION TYPE ON F/D)",
                SheetPage = 55,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.TrunnionOnFoundation,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "GF31{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P", "S", "T" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasSlidingPlate = true,
                HasGuideAngles = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, false, true)
            });

            // Page 56: GF33 - Guide (Adjustable; Trunnion Type on F/D)
            list.Add(new SupportStandardDef
            {
                Code = "GF33",
                Description = "GUIDE (ADJUSTABLE; TRUNNION TYPE ON F/D)",
                SheetPage = 56,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.TrunnionOnFoundation,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "GF33{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P", "S", "T" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasGuideAngles = true,
                IsAdjustable = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, false, true)
            });

            // Page 57: GS1 - Guide (For Hot Insulated Pipe; Shoe Type)
            list.Add(new SupportStandardDef
            {
                Code = "GS1",
                Description = "GUIDE (FOR HOT INSULATED PIPE; SHOE TYPE)",
                SheetPage = 57,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.ShoeGuide,
                PipeSizeRange = "2\" ~ 40\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "GS1{Long}-{Size}-{Matl}-{HCode}-{Area}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                UsesLongerShoeOption = true,
                UsesReinfPadOption = true,
                HasGuideAngles = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("2\"~2-1/2\"", 2,  2.5, "A5", "", b:100, h:100, l:300, t:9,  w:325,  p:100),
                    CatalogHelpers.Row("3\"",         3,  3,   "A5", "", b:150, h:100, l:300, t:9,  w:500,  p:150),
                    CatalogHelpers.Row("4\"~8\"",     4,  8,   "A6", "", b:150, h:100, l:300, t:9,  w:900,  p:200),
                    CatalogHelpers.Row("10\"~24\"",  10, 24,   "A7", "", b:250, h:100, l:300, t:12, w:2700, p:1700),
                    CatalogHelpers.Row("26\"~40\"",  26, 40,   "A7", "", b:500, h:150, l:400, t:12, w:8650, p:1700)
                }
            });

            // Page 58: GS3 - Guide (For Bare & Slope Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "GS3",
                Description = "GUIDE (FOR BARE & SLOPE PIPE)",
                SheetPage = 58,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.ShoeGuide,
                PipeSizeRange = "2\" ~ 40\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "GS3{Long}-{Size}-{Matl}-{HCode}-{Area}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                UsesLongerShoeOption = true,
                UsesReinfPadOption = true,
                HasGuideAngles = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("2\"~2-1/2\"", 2,  2.5, "A5", "", b:100, h:100, l:300, t:9,  w:325,  p:100),
                    CatalogHelpers.Row("3\"",         3,  3,   "A5", "", b:150, h:100, l:300, t:9,  w:500,  p:150),
                    CatalogHelpers.Row("4\"~8\"",     4,  8,   "A6", "", b:150, h:100, l:300, t:9,  w:900,  p:200),
                    CatalogHelpers.Row("10\"~24\"",  10, 24,   "A7", "", b:250, h:100, l:300, t:12, w:2700, p:1700),
                    CatalogHelpers.Row("26\"~40\"",  26, 40,   "A7", "", b:500, h:150, l:400, t:12, w:8650, p:1700)
                }
            });

            // Page 59: GS6 - Guide (For Bare Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "GS6",
                Description = "GUIDE (FOR BARE PIPE)",
                SheetPage = 59,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.BarePipeStopper,
                PipeSizeRange = "1/2\" ~ 32\"",
                MaterialSummary = "CS (A36)",
                CodingTemplate = "GS6{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C", "D" },
                DefaultSubType = "A",
                UsesSubType = true,
                HasGuideAngles = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    // Exact table transcribed row-by-row from Page 59 (GS6) of P0206-000000-VFR-DRW-PD-001
                    CatalogHelpers.Row("1/2\"",   0.5,  0.5,  "A3",    "", h:50,  p:310),
                    CatalogHelpers.Row("3/4\"",   0.75, 0.75, "A3",    "", h:50,  p:310),
                    CatalogHelpers.Row("1\"",     1,    1,    "A3",    "", h:50,  p:310),
                    CatalogHelpers.Row("1-1/2\"", 1.5,  1.5,  "A3",    "", h:50,  p:310),
                    CatalogHelpers.Row("2\"",     2,    2,    "A5",    "", h:50,  p:1050),
                    CatalogHelpers.Row("2-1/2\"", 2.5,  2.5,  "A5",    "", h:75,  p:1050),
                    CatalogHelpers.Row("3\"",     3,    3,    "A5",    "", h:75,  p:1050),
                    CatalogHelpers.Row("4\"",     4,    4,    "A5",    "", h:75,  p:1000),
                    CatalogHelpers.Row("5\"",     5,    5,    "2*A5",  "", h:130, p:1000),
                    CatalogHelpers.Row("6\"",     6,    6,    "2*A5",  "", h:130, p:800),
                    CatalogHelpers.Row("8\"",     8,    8,    "2*A5",  "", h:130, p:650),
                    CatalogHelpers.Row("10\"",   10,   10,    "2*A7",  "", h:260, p:1150),
                    CatalogHelpers.Row("12\"",   12,   12,    "2*A7",  "", h:260, p:950),
                    CatalogHelpers.Row("14\"",   14,   14,    "2*A7",  "", h:260, p:900),
                    CatalogHelpers.Row("16\"",   16,   16,    "2*A7",  "", h:260, p:750),
                    CatalogHelpers.Row("18\"",   18,   18,    "2*A7",  "", h:260, p:700),
                    CatalogHelpers.Row("20\"",   20,   20,    "2*A10", "", h:350, p:1100),
                    CatalogHelpers.Row("24\"",   24,   24,    "2*A10", "", h:350, p:900),
                    CatalogHelpers.Row("26\"",   26,   26,    "2*C15", "", h:380, p:1200),
                    CatalogHelpers.Row("28\"",   28,   28,    "2*C15", "", h:400, p:1200),
                    CatalogHelpers.Row("30\"",   30,   30,    "2*C15", "", h:430, p:1200),
                    CatalogHelpers.Row("32\"",   32,   32,    "2*C15", "", h:450, p:1200)
                }
            });

            // Page 60: GS8 - Guide (For 4" & Smaller / up to 10" Bare Pipe; U-Bolt Type)
            list.Add(new SupportStandardDef
            {
                Code = "GS8",
                Description = "GUIDE (FOR BARE PIPE; U-BOLT TYPE)",
                SheetPage = 60,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.UBoltRestraint,
                PipeSizeRange = "1/2\" ~ 10\"",
                MaterialSummary = "CS (A36 + UBT)",
                CodingTemplate = "GS8{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"",   0.5,  0.5,  "A5", "", a:50, b:90,  c:36,  l:90,  t:6, dh:11, w:240,  p:140),
                    CatalogHelpers.Row("3/4\"",   0.75, 0.75, "A5", "", a:50, b:90,  c:40,  l:90,  t:6, dh:11, w:240,  p:140),
                    CatalogHelpers.Row("1\"",     1,    1,    "A5", "", a:50, b:90,  c:45,  l:90,  t:6, dh:11, w:240,  p:140),
                    CatalogHelpers.Row("1-1/2\"", 1.5,  1.5,  "A5", "", a:50, b:120, c:60,  l:120, t:6, dh:11, w:550,  p:330),
                    CatalogHelpers.Row("2\"",     2,    2,    "A5", "", a:50, b:120, c:75,  l:120, t:6, dh:11, w:550,  p:330),
                    CatalogHelpers.Row("2-1/2\"", 2.5,  2.5,  "A5", "", a:50, b:150, c:90,  l:150, t:6, dh:14, w:1030, p:580),
                    CatalogHelpers.Row("3\"",     3,    3,    "A5", "", a:50, b:180, c:105, l:180, t:6, dh:14, w:1030, p:580),
                    CatalogHelpers.Row("4\"",     4,    4,    "A5", "", a:65, b:200, c:135, l:200, t:9, dh:18, w:1640, p:900),
                    CatalogHelpers.Row("6\"",     6,    6,    "A5", "", a:65, b:230, c:190, l:230, t:9, dh:18, w:1640, p:900),
                    CatalogHelpers.Row("8\"",     8,    8,    "A7", "", a:75, b:280, c:245, l:280, t:9, dh:21, w:1870, p:1100),
                    CatalogHelpers.Row("10\"",   10,   10,    "A7", "", a:75, b:350, c:300, l:350, t:9, dh:21, w:1870, p:1100)
                }
            });

            // Page 61: GS9 - Guide (For Non-Metal Pipe; Guide Type)
            list.Add(new SupportStandardDef
            {
                Code = "GS9",
                Description = "GUIDE (FOR NON-METAL PIPE; GUIDE TYPE)",
                SheetPage = 61,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.NonMetalClampShoe,
                PipeSizeRange = "1\" ~ 24\"",
                MaterialSummary = "PE / A283 GR.C + A36",
                CodingTemplate = "GS9-{Size}-{Area}-{Serial}",
                HasGuideAngles = true,
                DefaultH = 100,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1\"~2-1/2\"", 1,  2.5, "A7", "", a:100, b:100, h:100, l:300, t1:9,  w:325,  p:100),
                    CatalogHelpers.Row("3\"",         3,  3,   "A7", "", a:100, b:150, h:100, l:300, t1:9,  w:500,  p:150),
                    CatalogHelpers.Row("4\"~8\"",     4,  8,   "A7", "", a:100, b:150, h:100, l:300, t1:9,  w:900,  p:200),
                    CatalogHelpers.Row("10\"",       10, 10,   "A7", "", a:170, b:150, h:100, l:300, t1:9,  w:900,  p:200),
                    CatalogHelpers.Row("12\"~16\"",  12, 16,   "A7", "", a:220, b:200, h:100, l:300, t1:9,  w:2700, p:1700),
                    CatalogHelpers.Row("18\"~24\"",  18, 24,   "A7", "", a:320, b:300, h:150, l:300, t1:12, w:2700, p:1700)
                }
            });

            // Page 62: GS35 - Guide (Trunnion Type on Structure - Axial)
            list.Add(new SupportStandardDef
            {
                Code = "GS35",
                Description = "GUIDE (TRUNNION TYPE ON STRUCTURE - AXIAL)",
                SheetPage = 62,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.TrunnionOnStructure,
                PipeSizeRange = "1-1/2\" ~ 36\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "GS35{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "E", "T" },
                DefaultSubType = "E",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasGuideAngles = true,
                DefaultH = 500,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 63: GS36 - Guide (Trunnion Type on Structure - Transverse)
            list.Add(new SupportStandardDef
            {
                Code = "GS36",
                Description = "GUIDE (TRUNNION TYPE ON STRUCTURE - TRANSVERSE)",
                SheetPage = 63,
                Category = SupportCategory.Guide,
                Archetype = GeometryArchetype.TrunnionOnStructure,
                PipeSizeRange = "1-1/2\" ~ 36\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "GS36{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "E", "T" },
                DefaultSubType = "E",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasGuideAngles = true,
                DefaultH = 500,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 64: LPT - Lug Plate
            list.Add(new SupportStandardDef
            {
                Code = "LPT",
                Description = "LUG PLATE",
                SheetPage = 64,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.LugPlateHardware,
                PipeSizeRange = "1/2\" ~ 2-1/2\" Rod",
                MaterialSummary = "CS & SS",
                CodingTemplate = "LPT-{Size}-{Area}-{Serial}",
                UsesMaterialCode = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"",   0.5, 2,  "", "", b:50,  e:50,  f:25, h:75,  t:9,  dh:18, bolt:"5/8\"",   w:515),
                    CatalogHelpers.Row("3/4\"",   2.5, 6,  "", "", b:65,  e:50,  f:30, h:80,  t:12, dh:26, bolt:"1\"",     w:1230),
                    CatalogHelpers.Row("1\"",     8,   12, "", "", b:75,  e:75,  f:45, h:120, t:16, dh:33, bolt:"1-1/4\"", w:2250),
                    CatalogHelpers.Row("1-1/2\"", 14,  20, "", "", b:100, e:90,  f:55, h:145, t:19, dh:46, bolt:"1-3/4\"", w:5280),
                    CatalogHelpers.Row("2\"",     22,  42, "", "", b:125, e:110, f:60, h:170, t:22, dh:62, bolt:"2-1/4\"", w:9390)
                }
            });

            // Page 65: PC - Pipe Clamp (For Bare Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "PC",
                Description = "PIPE CLAMP (FOR BARE PIPE)",
                SheetPage = 65,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.PipeClampHardware,
                PipeSizeRange = "1/2\" ~ 42\"",
                MaterialSummary = "CS (A283 GR.C / A307 GR.B)",
                CodingTemplate = "PC{Matl}-{Size}-{Area}-{Serial}",
                UsesMaterialCode = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~1\"",   0.5, 1,  "", "", c:35,  e:100, h:5,  t:6,  b:32,  w:460,  wt:0.5),
                    CatalogHelpers.Row("1-1/2\"~2\"", 1.5, 2,  "", "", c:55,  e:140, h:5,  t:6,  b:32,  w:740,  wt:0.6),
                    CatalogHelpers.Row("3\"~4\"",     3,   4,  "", "", c:95,  e:240, h:10, t:9,  b:50,  w:1220, wt:2.5),
                    CatalogHelpers.Row("6\"~8\"",     6,   8,  "", "", c:165, e:400, h:10, t:12, b:75,  w:1300, wt:7.8),
                    CatalogHelpers.Row("10\"~12\"",  10,  12,  "", "", c:230, e:540, h:10, t:16, b:90,  w:1600, wt:16.9),
                    CatalogHelpers.Row("14\"~18\"",  14,  18,  "", "", c:310, e:750, h:15, t:19, b:125, w:2950, wt:39.0),
                    CatalogHelpers.Row("20\"~24\"",  20,  24,  "", "", c:400, e:900, h:15, t:22, b:125, w:2950, wt:53.6),
                    CatalogHelpers.Row("26\"~42\"",  26,  42,  "", "", c:540, e:1200,h:20, t:28, b:150, w:4400, wt:103.2)
                }
            });

            // Page 66: PCH - Pipe Clamp (For Hot Insulated Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "PCH",
                Description = "PIPE CLAMP (FOR HOT INSULATED PIPE)",
                SheetPage = 66,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.PipeClampHardware,
                PipeSizeRange = "1/2\" ~ 42\"",
                MaterialSummary = "CS / AS (With Pipe Spacer)",
                CodingTemplate = "PCH{Matl}-{Size}-{Area}-{Serial}",
                UsesMaterialCode = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~2\"",  0.5, 2,  "", "", c:145, e:230, h:5,  t:6,  b:32,  w:740,  wt:0.9),
                    CatalogHelpers.Row("3\"~4\"",    3,   4,  "", "", c:215, e:340, h:10, t:9,  b:50,  w:1220, wt:3.3),
                    CatalogHelpers.Row("6\"~8\"",    6,   8,  "", "", c:300, e:535, h:10, t:12, b:75,  w:1610, wt:9.6),
                    CatalogHelpers.Row("10\"~14\"", 10,  14,  "", "", c:385, e:760, h:15, t:16, b:90,  w:2490, wt:24.0),
                    CatalogHelpers.Row("16\"~24\"", 16,  24,  "", "", c:550, e:1025,h:15, t:22, b:125, w:4500, wt:57.1),
                    CatalogHelpers.Row("26\"~42\"", 26,  42,  "", "", c:740, e:1400,h:20, t:28, b:150, w:6400, wt:129.1)
                }
            });

            // Page 67: PS2 - Gusset Support (For Branch Pipe; Welding Type)
            list.Add(new SupportStandardDef
            {
                Code = "PS2",
                Description = "GUSSET SUPPORT (FOR BRANCH PIPE; WELDING TYPE)",
                SheetPage = 67,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.GussetBranchSupport,
                PipeSizeRange = "2\" & SMALLER",
                MaterialSummary = "CS & SS (FB 25x6 / 50x6)",
                CodingTemplate = "PS2{SubType}-{Size}-{Mother}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesMotherPipe = true,
                UsesSpanA = true,
                DefaultA = 300,
                MaxA = 450,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~1-1/2\"", 0.5, 1.5, "FB25x6", "", a:300, b:25, t:6),
                    CatalogHelpers.Row("2\"",           2,   2,   "FB50x6", "", a:300, b:50, t:6)
                }
            });

            // Page 68: PS3 - Gusset Support (For Branch Pipe; U-Bolt Type)
            list.Add(new SupportStandardDef
            {
                Code = "PS3",
                Description = "GUSSET SUPPORT (FOR BRANCH PIPE; U-BOLT TYPE)",
                SheetPage = 68,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.GussetBranchSupport,
                PipeSizeRange = "1/2\" ~ 2\"",
                MaterialSummary = "CS (A3 / A5 + UBT + PC)",
                CodingTemplate = "PS3{SubType}-{Size}-{Mother}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesMotherPipe = true,
                UsesSpanA = true,
                DefaultA = 300,
                MaxA = 450,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~1-1/2\"", 0.5, 1.5, "A3", "", a:120, b:65),
                    CatalogHelpers.Row("2\"",           2,   2,   "A5", "", a:140, b:75)
                }
            });

            // Page 69: PS23 - Pipe Pad (For Point Contact)
            list.Add(new SupportStandardDef
            {
                Code = "PS23",
                Description = "PIPE PAD (FOR POINT CONTACT)",
                SheetPage = 69,
                Category = SupportCategory.PadBaseAndFoundation,
                Archetype = GeometryArchetype.PipePadHardware,
                PipeSizeRange = "8\" ~ 68\"",
                MaterialSummary = "CS & SS (120-deg Pad + Round Bar)",
                CodingTemplate = "PS23-{Size}-{Area}-{Serial}",
                UsesMaterialCode = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("8\"~14\"",  8,  14, "", "", l:400, t:9,  w:900),
                    CatalogHelpers.Row("16\"~24\"", 16, 24, "", "", l:400, t:9,  w:1400),
                    CatalogHelpers.Row("26\"~36\"", 26, 36, "", "", l:450, t:10, w:1700),
                    CatalogHelpers.Row("42\"~68\"", 42, 68, "", "", l:500, t:12, w:3000)
                }
            });

            // Page 70: PS24 - Pipe Pad (For Line Contact)
            list.Add(new SupportStandardDef
            {
                Code = "PS24",
                Description = "PIPE PAD (FOR LINE CONTACT)",
                SheetPage = 70,
                Category = SupportCategory.PadBaseAndFoundation,
                Archetype = GeometryArchetype.PipePadHardware,
                PipeSizeRange = "8\" ~ 68\"",
                MaterialSummary = "CS & SS (120-deg Curved Pad)",
                CodingTemplate = "PS24-{Size}-{Area}-{Matl}-{Serial}",
                UsesMaterialCode = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("8\"~14\"",  8,  14, "", "", l:400, t:9,  w:7200),
                    CatalogHelpers.Row("16\"~24\"", 16, 24, "", "", l:400, t:9,  w:6400),
                    CatalogHelpers.Row("26\"~36\"", 26, 36, "", "", l:450, t:10, w:5500),
                    CatalogHelpers.Row("42\"~68\"", 42, 68, "", "", l:500, t:12, w:6100)
                }
            });

            // Page 71: PW - Plain Washer
            list.Add(new SupportStandardDef
            {
                Code = "PW",
                Description = "PLAIN WASHER",
                SheetPage = 71,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.WasherHardware,
                PipeSizeRange = "3/8\" ~ 2-1/2\" Rod",
                MaterialSummary = "CS (A36-GALV)",
                CodingTemplate = "PW-{Size}-{Area}-{Serial}",
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~2\"",  0.5, 2,  "", "", d:14, a:24,  t:2.3, wt:0.006),
                    CatalogHelpers.Row("3\"~6\"",    3,   6,  "", "", d:22, a:37,  t:3.2, wt:0.018),
                    CatalogHelpers.Row("8\"~16\"",   8,  16,  "", "", d:33, a:56,  t:4.5, wt:0.057),
                    CatalogHelpers.Row("18\"~42\"", 18,  42,  "", "", d:52, a:92,  t:8.0, wt:0.234)
                }
            });

            // Page 72: RC - Riser Pipe Clamp (For Light Weight)
            list.Add(new SupportStandardDef
            {
                Code = "RC",
                Description = "RISER PIPE CLAMP (FOR LIGHT WEIGHT)",
                SheetPage = 72,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.PipeClampHardware,
                PipeSizeRange = "3\" ~ 30\"",
                MaterialSummary = "CS (A283 GR.C / A307 GR.B)",
                CodingTemplate = "RC{Matl}-{Size}-{Area}-{Serial}",
                UsesMaterialCode = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3\"",     3,  3,  "", "", c:85,  e:540,  b:75,  t:9,  w:350,  wt:5.1),
                    CatalogHelpers.Row("4\"",     4,  4,  "", "", c:105, e:600,  b:75,  t:12, w:600,  wt:10.9),
                    CatalogHelpers.Row("6\"",     6,  6,  "", "", c:155, e:700,  b:90,  t:16, w:1100, wt:20.5),
                    CatalogHelpers.Row("8\"",     8,  8,  "", "", c:180, e:830,  b:90,  t:16, w:1290, wt:24.1),
                    CatalogHelpers.Row("10\"",   10, 10,  "", "", c:210, e:920,  b:100, t:19, w:1590, wt:36.4),
                    CatalogHelpers.Row("12\"",   12, 12,  "", "", c:245, e:970,  b:100, t:19, w:2010, wt:38.7),
                    CatalogHelpers.Row("14\"~18\"",14,18, "", "", c:335, e:1140, b:150, t:25, w:2500, wt:60.0),
                    CatalogHelpers.Row("20\"~30\"",20,30, "", "", c:460, e:1340, b:150, t:32, w:3610, wt:140.5)
                }
            });

            // Page 73: RCH - Riser Pipe Clamp (For Heavy Weight)
            list.Add(new SupportStandardDef
            {
                Code = "RCH",
                Description = "RISER PIPE CLAMP (FOR HEAVY WEIGHT)",
                SheetPage = 73,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.PipeClampHardware,
                PipeSizeRange = "3\" ~ 30\"",
                MaterialSummary = "CS / AS (With Gusset Ribs)",
                CodingTemplate = "RCH{Matl}-{Size}-{Area}-{Serial}",
                UsesMaterialCode = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3\"~4\"",   3,  4,  "", "", c:105, e:660,  b:100, t:12, w:600,  wt:20.2),
                    CatalogHelpers.Row("6\"~8\"",   6,  8,  "", "", c:180, e:890,  b:125, t:16, w:2400, wt:48.3),
                    CatalogHelpers.Row("10\"~12\"",10, 12,  "", "", c:245, e:1030, b:150, t:19, w:3200, wt:84.9),
                    CatalogHelpers.Row("14\"~18\"",14, 18,  "", "", c:335, e:1140, b:200, t:28, w:4120, wt:200.2),
                    CatalogHelpers.Row("20\"~30\"",20, 30,  "", "", c:460, e:1360, b:250, t:32, w:7390, wt:344.8)
                }
            });

            // Page 74: RC1 - Resting (For Multi-Pipes on Concrete Wall - Cantilever)
            list.Add(new SupportStandardDef
            {
                Code = "RC1",
                Description = "RESTING (FOR MULTI-PIPES ON CONCRETE WALL - CANTILEVER)",
                SheetPage = 74,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.CantileverBracket,
                PipeSizeRange = "3/4\" ~ 8\"",
                MaterialSummary = "CS (A5..C20)",
                CodingTemplate = "RC1{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesSpanA = true,
                DefaultA = 500,
                MaxA = 1000,
                Dimensions = CatalogHelpers.CantileverSmallTable()
            });

            // Page 75: RC3 - Resting (For Multi-Pipes on Concrete Wall - Knee Braced)
            list.Add(new SupportStandardDef
            {
                Code = "RC3",
                Description = "RESTING (FOR MULTI-PIPES ON CONCRETE WALL - KNEE BRACED)",
                SheetPage = 75,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.KneeBracedBracket,
                PipeSizeRange = "3/4\" ~ 24\"",
                MaterialSummary = "CS (A6..H15)",
                CodingTemplate = "RC3-{Size}-{Area}-{Serial}",
                UsesSpanA = true,
                DefaultA = 800,
                MaxA = 1500,
                Dimensions = CatalogHelpers.KneeBracedTable()
            });

            // Page 76: RC5 - Resting (For Multi-Pipes on Concrete Wall - L-Frame)
            list.Add(new SupportStandardDef
            {
                Code = "RC5",
                Description = "RESTING (FOR MULTI-PIPES ON CONCRETE WALL - L-FRAME)",
                SheetPage = 76,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.PortalFrameStanding,
                PipeSizeRange = "1\" ~ 24\"",
                MaterialSummary = "CS (A5..H15)",
                CodingTemplate = "RC5{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 800,
                DefaultA = 800,
                MaxH = 1500,
                MaxA = 2000,
                Dimensions = CatalogHelpers.MultiPipeFrameTable()
            });

            // Page 77: RC7 - Resting (T-Type on Concrete)
            list.Add(new SupportStandardDef
            {
                Code = "RC7",
                Description = "RESTING (T-TYPE ON CONCRETE)",
                SheetPage = 77,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.TPostFrame,
                PipeSizeRange = "3/4\" ~ 24\"",
                MaterialSummary = "CS (A5..H20)",
                CodingTemplate = "RC7{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                HasBasePlate = true,
                DefaultH = 600,
                DefaultA = 800,
                MaxH = 1000,
                MaxA = 1000,
                Dimensions = CatalogHelpers.SmallLBracketTable()
            });

            // Page 78: RC8 - Resting (For Multi-Pipes on Concrete Wall - Portal Frame)
            list.Add(new SupportStandardDef
            {
                Code = "RC8",
                Description = "RESTING (FOR MULTI-PIPES ON CONCRETE WALL - PORTAL)",
                SheetPage = 78,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.PortalFrameStanding,
                PipeSizeRange = "2\" ~ 24\"",
                MaterialSummary = "CS (A5..H15)",
                CodingTemplate = "RC8{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 800,
                DefaultA = 1000,
                MaxH = 1500,
                MaxA = 2000,
                Dimensions = CatalogHelpers.MultiPipeFrameTable()
            });

            // Page 79: RC10 - Resting (For Multi-Pipes on Concrete Wall - Hanging U-Frame)
            list.Add(new SupportStandardDef
            {
                Code = "RC10",
                Description = "RESTING (FOR MULTI-PIPES ON CONCRETE SLAB - HANGING U-FRAME)",
                SheetPage = 79,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.PortalFrameHanging,
                PipeSizeRange = "2\" ~ 14\"",
                MaterialSummary = "CS (A5..C15)",
                CodingTemplate = "RC10-{Size}-{Area}-{Serial}",
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 800,
                DefaultA = 1000,
                MaxH = 1500,
                MaxA = 2000,
                Dimensions = CatalogHelpers.MultiPipeFrameTable()
            });

            // Page 80: RC11 - Resting (For Multi-Pipes on Concrete Slab - Hanging L-Frame)
            list.Add(new SupportStandardDef
            {
                Code = "RC11",
                Description = "RESTING (FOR MULTI-PIPES ON CONCRETE SLAB - HANGING L-FRAME)",
                SheetPage = 80,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.PortalFrameHanging,
                PipeSizeRange = "3/4\" ~ 2\"",
                MaterialSummary = "CS (A5..A7)",
                CodingTemplate = "RC11{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 600,
                DefaultA = 400,
                MaxH = 1500,
                MaxA = 500,
                Dimensions = CatalogHelpers.SmallLBracketTable()
            });

            // Page 81: RC13 - Resting (For Multi-Pipes on Concrete Wall - Spanning Beam)
            list.Add(new SupportStandardDef
            {
                Code = "RC13",
                Description = "RESTING (FOR MULTI-PIPES BETWEEN CONCRETE WALLS)",
                SheetPage = 81,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.SpanningBeam,
                PipeSizeRange = "2\" ~ 24\"",
                MaterialSummary = "CS (A5..H12)",
                CodingTemplate = "RC13-{Size}-{Area}-{Serial}",
                UsesSpanA = true,
                UsesCantileverB = true,
                DefaultA = 800,
                DefaultB = 400,
                MaxA = 2000,
                Dimensions = CatalogHelpers.MultiPipeFrameTable()
            });

            // Page 82: RC14 - Resting (For Multi-Pipes on Concrete Wall - Standing L-Frame)
            list.Add(new SupportStandardDef
            {
                Code = "RC14",
                Description = "RESTING (FOR MULTI-PIPES ON CONCRETE - STANDING L-FRAME)",
                SheetPage = 82,
                Category = SupportCategory.RestingConcrete,
                Archetype = GeometryArchetype.StandingLFrame,
                PipeSizeRange = "3/4\" ~ 8\"",
                MaterialSummary = "CS (A5..C10)",
                CodingTemplate = "RC14{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 600,
                DefaultA = 400,
                MaxH = 1500,
                MaxA = 500,
                Dimensions = CatalogHelpers.SmallLBracketTable()
            });
        }
    }
}
