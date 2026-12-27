using System.Collections.Generic;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Data
{
    /// <summary>
    /// Pages 23-54 of P0206-000000-VFR-DRW-PD-001:
    /// Foundations (F01, F02), Adjustable Stanchions (ADS-1B, ADS-4B),
    /// Anchors (AF31, AS1, AS3, AS6, AS7, AS8, AS9, AS21, AS31),
    /// Beam Clamp & Base Plates (BC, BPLA, BPLR, BPLS),
    /// Directional & 3-Way Stops (DF31, DF33, DF35, DS1, DS3, DS6, DS7, DS8, DS9, DS31, DS32),
    /// Field Supports (FS1, FS2).
    /// </summary>
    internal static class StandardCatalog_AnchorsAndStops
    {
        public static void Register(List<SupportStandardDef> list)
        {
            // Page 23: F01 - Local Support Foundation (Paving Area)
            list.Add(new SupportStandardDef
            {
                Code = "F01",
                Description = "LOCAL SUPPORT FOUNDATION (PAVING AREA)",
                SheetPage = 23,
                Category = SupportCategory.PadBaseAndFoundation,
                Archetype = GeometryArchetype.FoundationPedestal,
                PipeSizeRange = "ALL",
                MaterialSummary = "Concrete + A36 Insert Plate",
                CodingTemplate = "F01{SubType}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 300,
                DefaultA = 300,
                MaxH = 1000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("ALL", 0.5, 80, "", "", a:300, b:300, h:300, t:12, w:1000, remarks:"Type A: 0-1000kg, B: 1000-2000kg, C: >2000kg")
                }
            });

            // Page 24: F02 - Local Support Foundation (Non-Paving Area)
            list.Add(new SupportStandardDef
            {
                Code = "F02",
                Description = "LOCAL SUPPORT FOUNDATION (NON-PAVING AREA)",
                SheetPage = 24,
                Category = SupportCategory.PadBaseAndFoundation,
                Archetype = GeometryArchetype.FoundationPedestal,
                PipeSizeRange = "ALL",
                MaterialSummary = "Concrete + A36 Insert Plate",
                CodingTemplate = "F02{SubType}-{Area}-{Serial}",
                SubTypes = new[] { "D", "E", "F" },
                DefaultSubType = "D",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 600,
                DefaultA = 350,
                MaxH = 1200,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("ALL", 0.5, 80, "", "", a:350, b:350, h:600, t:12, w:1000, remarks:"Type D: 0-1000kg, E: 1000-2000kg, F: >2000kg")
                }
            });

            // Page 25: ADS (One Bolt Type)
            list.Add(new SupportStandardDef
            {
                Code = "ADS-1B",
                Description = "ADJUST STANCHION (ONE BOLT TYPE)",
                SheetPage = 25,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.AdjustStanchionOneBolt,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS (API 5L GR.B / A283 GR.C)",
                CodingTemplate = "ADS1-{Size}-{Area}-{Serial}",
                UsesHeightH = true,
                IsAdjustable = true,
                HasBasePlate = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1-1/2\"", 1.5, 1.5, "", "3\"",  a:140, b:35,  c:100, d:90,  f:100, h:25, l:140, t:12, dh:16, bolt:"1-1/4\"", w:500),
                    CatalogHelpers.Row("2\"",     2,   2,   "", "3\"",  a:140, b:35,  c:100, d:90,  f:100, h:25, l:140, t:12, dh:16, bolt:"1-1/4\"", w:500),
                    CatalogHelpers.Row("3\"",     3,   3,   "", "3\"",  a:140, b:35,  c:100, d:90,  f:100, h:25, l:140, t:12, dh:16, bolt:"1-1/4\"", w:500),
                    CatalogHelpers.Row("4\"",     4,   4,   "", "3\"",  a:140, b:60,  c:140, d:120, f:140, h:30, l:180, t:14, dh:16, bolt:"2-1/4\"", w:1000),
                    CatalogHelpers.Row("6\"",     6,   6,   "", "4\"",  a:160, b:60,  c:140, d:120, f:140, h:30, l:180, t:14, dh:16, bolt:"2-1/4\"", w:1800),
                    CatalogHelpers.Row("8\"",     8,   8,   "", "4\"",  a:160, b:60,  c:140, d:120, f:140, h:30, l:180, t:14, dh:16, bolt:"2-1/4\"", w:1800),
                    CatalogHelpers.Row("10\"",   10,  10,   "", "6\"",  a:210, b:90,  c:180, d:150, f:180, h:40, l:220, t:16, dh:16, bolt:"3-3/8\"", w:4000),
                    CatalogHelpers.Row("12\"",   12,  12,   "", "8\"",  a:260, b:90,  c:180, d:150, f:180, h:40, l:220, t:16, dh:16, bolt:"3-3/8\"", w:4500),
                    CatalogHelpers.Row("14\"",   14,  14,   "", "8\"",  a:260, b:90,  c:180, d:150, f:180, h:40, l:220, t:16, dh:16, bolt:"3-3/8\"", w:4500),
                    CatalogHelpers.Row("16\"",   16,  16,   "", "10\"", a:320, b:115, c:215, d:180, f:200, h:40, l:250, t:20, dh:16, bolt:"4-3/8\"", w:5000),
                    CatalogHelpers.Row("18\"",   18,  18,   "", "10\"", a:320, b:115, c:215, d:180, f:200, h:40, l:250, t:20, dh:16, bolt:"4-3/8\"", w:5000),
                    CatalogHelpers.Row("20\"",   20,  20,   "", "12\"", a:350, b:115, c:215, d:180, f:200, h:40, l:250, t:20, dh:16, bolt:"4-3/8\"", w:5000),
                    CatalogHelpers.Row("24\"",   24,  24,   "", "12\"", a:350, b:115, c:215, d:180, f:200, h:40, l:250, t:20, dh:16, bolt:"4-3/8\"", w:5000)
                }
            });

            // Page 26: ADS (Four Bolt Type)
            list.Add(new SupportStandardDef
            {
                Code = "ADS-4B",
                Description = "ADJUST STANCHION (FOUR BOLT TYPE)",
                SheetPage = 26,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.AdjustStanchionFourBolt,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS (API 5L GR.B / A36)",
                CodingTemplate = "ADS4-{Size}-{Area}-{Serial}",
                UsesHeightH = true,
                IsAdjustable = true,
                HasBasePlate = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1-1/2\"", 1.5, 1.5, "", "1-1/2\"", a:140, b:90,  t:6,  l:75, s:65, dh:18, bolt:"5/8\"", w:2000, wt:5.5),
                    CatalogHelpers.Row("2\"",     2,   2,   "", "1-1/2\"", a:140, b:90,  t:6,  l:75, s:65, dh:18, bolt:"5/8\"", w:2000, wt:5.9),
                    CatalogHelpers.Row("2-1/2\"", 2.5, 2.5, "", "2\"",     a:140, b:90,  t:6,  l:75, s:65, dh:18, bolt:"5/8\"", w:2000, wt:6.2),
                    CatalogHelpers.Row("3\"",     3,   3,   "", "2\"",     a:140, b:90,  t:6,  l:75, s:65, dh:18, bolt:"5/8\"", w:2000, wt:6.24),
                    CatalogHelpers.Row("4\"",     4,   4,   "", "2\"",     a:140, b:90,  t:9,  l:75, s:65, dh:18, bolt:"5/8\"", w:2000, wt:8.63),
                    CatalogHelpers.Row("6\"",     6,   6,   "", "4\"",     a:160, b:120, t:9,  l:75, s:65, dh:18, bolt:"5/8\"", w:2000, wt:13.4),
                    CatalogHelpers.Row("8\"",     8,   8,   "", "6\"",     a:210, b:160, t:12, l:75, s:65, dh:18, bolt:"5/8\"", w:2000, wt:23.99),
                    CatalogHelpers.Row("10\"",   10,  10,   "", "6\"",     a:210, b:160, t:12, l:75, s:65, dh:18, bolt:"3/4\"", w:2000, wt:41.3),
                    CatalogHelpers.Row("12\"",   12,  12,   "", "8\"",     a:260, b:200, t:12, l:85, s:75, dh:22, bolt:"3/4\"", w:3000, wt:71.0),
                    CatalogHelpers.Row("14\"",   14,  14,   "", "8\"",     a:260, b:200, t:12, l:85, s:75, dh:22, bolt:"3/4\"", w:3000, wt:72.7),
                    CatalogHelpers.Row("16\"",   16,  16,   "", "10\"",    a:320, b:250, t:14, l:85, s:75, dh:22, bolt:"3/4\"", w:3000, wt:86.4),
                    CatalogHelpers.Row("18\"",   18,  18,   "", "10\"",    a:320, b:250, t:14, l:85, s:75, dh:22, bolt:"3/4\"", w:3000, wt:117.4),
                    CatalogHelpers.Row("20\"",   20,  20,   "", "12\"",    a:350, b:280, t:16, l:85, s:75, dh:22, bolt:"3/4\"", w:3000, wt:118.7),
                    CatalogHelpers.Row("24\"",   24,  24,   "", "12\"",    a:350, b:280, t:16, l:85, s:75, dh:22, bolt:"3/4\"", w:3000, wt:122.3)
                }
            });

            // Page 27: AF31 - Anchor (Trunnion Type on F/D)
            list.Add(new SupportStandardDef
            {
                Code = "AF31",
                Description = "ANCHOR (TRUNNION TYPE ON F/D)",
                SheetPage = 27,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.TrunnionOnFoundation,
                PipeSizeRange = "1-1/2\" ~ 42\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "AF31{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P", "S", "T" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 28: AS1 - Anchor (For Hot Insulated Pipe; Shoe Type)
            list.Add(new SupportStandardDef
            {
                Code = "AS1",
                Description = "ANCHOR (FOR HOT INSULATED PIPE; SHOE TYPE)",
                SheetPage = 28,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.ShoeAnchor,
                PipeSizeRange = "1\" ~ 42\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "AS1-{Size}-{Area}-{Matl}-{HCode}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                UsesReinfPadOption = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = CatalogHelpers.AnchorShoeTable()
            });

            // Page 29: AS3 - Anchor (For Bare & Slope Line)
            list.Add(new SupportStandardDef
            {
                Code = "AS3",
                Description = "ANCHOR (FOR BARE & SLOPE LINE)",
                SheetPage = 29,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.ShoeAnchor,
                PipeSizeRange = "2\" ~ 42\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "AS3-{Size}-{Area}-{Matl}-{HCode}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                UsesReinfPadOption = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = CatalogHelpers.AnchorShoeTable()
            });

            // Page 30: AS6 - Anchor (For C.S. Bare Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "AS6",
                Description = "ANCHOR (FOR C.S. BARE PIPE)",
                SheetPage = 30,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.BarePipeLugAnchor,
                PipeSizeRange = "1/2\" ~ 12\"",
                MaterialSummary = "CS (A36)",
                CodingTemplate = "AS6{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"",   0.5,  0.5,  "FB75x9",  "", h:11,  l:35, t:9, p:2250, fm:2250, wt:0.1),
                    CatalogHelpers.Row("3/4\"",   0.75, 0.75, "FB75x9",  "", h:14,  l:35, t:9, p:2250, fm:2200, wt:0.1),
                    CatalogHelpers.Row("1\"",     1,    1,    "FB75x9",  "", h:17,  l:35, t:9, p:2250, fm:1900, wt:0.3),
                    CatalogHelpers.Row("1-1/2\"", 1.5,  1.5,  "FB75x9",  "", h:25,  l:35, t:9, p:2250, fm:1450, wt:0.3),
                    CatalogHelpers.Row("2\"",     2,    2,    "FB75x9",  "", h:31,  l:35, t:9, p:2250, fm:1200, wt:0.5),
                    CatalogHelpers.Row("2-1/2\"", 2.5,  2.5,  "FB100x9", "", h:37,  l:50, t:9, p:2250, fm:1200, wt:0.6),
                    CatalogHelpers.Row("3\"",     3,    3,    "FB100x9", "", h:45,  l:50, t:9, p:3000, fm:1500, wt:0.8),
                    CatalogHelpers.Row("4\"",     4,    4,    "FB100x9", "", h:58,  l:50, t:9, p:3000, fm:1200, wt:0.8),
                    CatalogHelpers.Row("5\"",     5,    5,    "2*A7",    "", h:70,  l:150,t:9, p:3150, fm:2000, wt:2.3),
                    CatalogHelpers.Row("6\"",     6,    6,    "2*A7",    "", h:83,  l:150,t:9, p:3150, fm:1670, wt:3.3),
                    CatalogHelpers.Row("8\"",     8,    8,    "2*A7",    "", h:109, l:150,t:9, p:3150, fm:1300, wt:4.3),
                    CatalogHelpers.Row("10\"",   10,   10,    "2*A7",    "", h:134, l:150,t:9, p:3150, fm:1020, wt:5.3),
                    CatalogHelpers.Row("12\"",   12,   12,    "2*A7",    "", h:160, l:150,t:9, p:3150, fm:870,  wt:6.4)
                }
            });

            // Page 31: AS7 - Anchor (For S.S. Bare Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "AS7",
                Description = "ANCHOR (FOR S.S. BARE PIPE)",
                SheetPage = 31,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.BarePipeLugAnchor,
                PipeSizeRange = "1/2\" ~ 10\"",
                MaterialSummary = "SS (A240-304)",
                CodingTemplate = "AS7{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesReinfPadOption = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"",   0.5,  0.5,  "FB75x9",  "", h:11,  l:35, t:9, t1:6, p:2250, fm:2250),
                    CatalogHelpers.Row("3/4\"",   0.75, 0.75, "FB75x9",  "", h:14,  l:35, t:9, t1:6, p:2250, fm:2200),
                    CatalogHelpers.Row("1\"",     1,    1,    "FB75x9",  "", h:17,  l:35, t:9, t1:6, p:2250, fm:1900),
                    CatalogHelpers.Row("1-1/2\"", 1.5,  1.5,  "FB75x9",  "", h:25,  l:35, t:9, t1:6, p:2250, fm:1450),
                    CatalogHelpers.Row("2\"",     2,    2,    "FB75x9",  "", h:31,  l:35, t:9, t1:6, p:2250, fm:1200),
                    CatalogHelpers.Row("2-1/2\"", 2.5,  2.5,  "FB100x9", "", h:39,  l:50, t:9, t1:6, p:2250, fm:1200),
                    CatalogHelpers.Row("3\"",     3,    3,    "FB100x9", "", h:45,  l:50, t:9, t1:6, p:3000, fm:1500),
                    CatalogHelpers.Row("4\"",     4,    4,    "FB100x9", "", h:58,  l:50, t:9, t1:6, p:3000, fm:1200),
                    CatalogHelpers.Row("5\"",     5,    5,    "2*A7",    "", a:100, h:70,  l:200, t:9, t1:6, p:3150, fm:2000),
                    CatalogHelpers.Row("6\"",     6,    6,    "2*A7",    "", a:100, h:83,  l:200, t:9, t1:6, p:3150, fm:1670),
                    CatalogHelpers.Row("8\"",     8,    8,    "2*A7",    "", a:100, h:109, l:200, t:9, t1:6, p:3150, fm:1300),
                    CatalogHelpers.Row("10\"",   10,   10,    "2*A7",    "", a:100, h:134, l:200, t:9, t1:6, p:3150, fm:1020)
                }
            });

            // Page 32: AS8 - Anchor (For 4" & Smaller Bare Pipe; U-Bolt Type)
            list.Add(new SupportStandardDef
            {
                Code = "AS8",
                Description = "ANCHOR (FOR 4\" & SMALLER BARE PIPE; U-BOLT TYPE)",
                SheetPage = 32,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.UBoltRestraint,
                PipeSizeRange = "1/2\" ~ 4\"",
                MaterialSummary = "CS (A36 + UBT)",
                CodingTemplate = "AS8{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"",   0.5,  0.5,  "A5", "", a:50, b:90,  c:36,  l:90,  t:6, dh:7,  w:240,  p:140),
                    CatalogHelpers.Row("3/4\"",   0.75, 0.75, "A5", "", a:50, b:90,  c:40,  l:90,  t:6, dh:7,  w:240,  p:140),
                    CatalogHelpers.Row("1\"",     1,    1,    "A5", "", a:50, b:90,  c:45,  l:90,  t:6, dh:7,  w:240,  p:140),
                    CatalogHelpers.Row("1-1/2\"", 1.5,  1.5,  "A5", "", a:50, b:120, c:60,  l:120, t:6, dh:11, w:550,  p:330),
                    CatalogHelpers.Row("2\"",     2,    2,    "A5", "", a:50, b:120, c:75,  l:120, t:6, dh:11, w:550,  p:330),
                    CatalogHelpers.Row("2-1/2\"", 2.5,  2.5,  "A5", "", a:50, b:150, c:90,  l:150, t:6, dh:14, w:1030, p:580),
                    CatalogHelpers.Row("3\"",     3,    3,    "A5", "", a:50, b:180, c:105, l:180, t:6, dh:14, w:1030, p:580),
                    CatalogHelpers.Row("4\"",     4,    4,    "A5", "", a:65, b:200, c:135, l:200, t:9, dh:18, w:1640, p:900)
                }
            });

            // Page 33: AS9 - Anchor (For Bare Pipe; U-Band Type)
            list.Add(new SupportStandardDef
            {
                Code = "AS9",
                Description = "ANCHOR (FOR BARE PIPE; U-BAND TYPE)",
                SheetPage = 33,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.UBandRestraint,
                PipeSizeRange = "1\" ~ 16\"",
                MaterialSummary = "CS (A36 + UBD)",
                CodingTemplate = "AS9{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C", "D" },
                DefaultSubType = "A",
                UsesSubType = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1\"",     1,   1,   "A6",  "", a:0,  b:160, c:95,  dh:18, w:1375, p:320,  fm:320),
                    CatalogHelpers.Row("1-1/2\"", 1.5, 1.5, "A6",  "", a:0,  b:175, c:110, dh:18, w:1375, p:320,  fm:320),
                    CatalogHelpers.Row("2\"",     2,   2,   "A6",  "", a:0,  b:185, c:120, dh:18, w:1375, p:320,  fm:320),
                    CatalogHelpers.Row("2-1/2\"", 2.5, 2.5, "A7",  "", a:0,  b:230, c:155, dh:21, w:1950, p:440,  fm:440),
                    CatalogHelpers.Row("3\"",     3,   3,   "A7",  "", a:0,  b:240, c:170, dh:21, w:1950, p:440,  fm:440),
                    CatalogHelpers.Row("4\"",     4,   4,   "A7",  "", a:0,  b:265, c:195, dh:21, w:1950, p:440,  fm:440),
                    CatalogHelpers.Row("5\"",     5,   5,   "A7",  "", a:0,  b:290, c:220, dh:21, w:1950, p:440,  fm:440),
                    CatalogHelpers.Row("6\"",     6,   6,   "A7",  "", a:80, b:320, c:250, dh:21, w:3750, p:660,  fm:660),
                    CatalogHelpers.Row("8\"",     8,   8,   "A7",  "", a:80, b:370, c:300, dh:21, w:3750, p:660,  fm:660),
                    CatalogHelpers.Row("10\"",   10,  10,   "A7",  "", a:80, b:420, c:355, dh:21, w:3750, p:660,  fm:660),
                    CatalogHelpers.Row("12\"",   12,  12,   "A7",  "", a:80, b:470, c:405, dh:21, w:3750, p:660,  fm:660),
                    CatalogHelpers.Row("14\"",   14,  14,   "A10", "", a:90, b:510, c:445, dh:28, w:7000, p:1580, fm:1580),
                    CatalogHelpers.Row("16\"",   16,  16,   "A10", "", a:90, b:560, c:495, dh:28, w:7000, p:1580, fm:1580)
                }
            });

            // Page 34: AS21 - Anchor (For Non-Metal Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "AS21",
                Description = "ANCHOR (FOR NON-METAL PIPE; ANCHOR TYPE)",
                SheetPage = 34,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.NonMetalClampShoe,
                PipeSizeRange = "1\" ~ 24\"",
                MaterialSummary = "PE / A283 GR.C + A36",
                CodingTemplate = "AS21{Matl}-{Size}-{Area}-{Serial}",
                UsesMaterialCode = true,
                HasAxialStoppers = true,
                DefaultH = 100,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1\"~2-1/2\"", 1,  2.5, "", "", a:100, b:100, h:100, l:300, t1:9,  w:325,  p:320,  fm:320),
                    CatalogHelpers.Row("3\"",         3,  3,   "", "", a:100, b:150, h:100, l:300, t1:9,  w:500,  p:440,  fm:440),
                    CatalogHelpers.Row("4\"~8\"",     4,  8,   "", "", a:100, b:150, h:100, l:300, t1:9,  w:900,  p:650,  fm:650),
                    CatalogHelpers.Row("10\"",       10, 10,   "", "", a:170, b:150, h:100, l:300, t1:9,  w:900,  p:660,  fm:660),
                    CatalogHelpers.Row("12\"~16\"",  12, 16,   "", "", a:220, b:200, h:100, l:300, t1:9,  w:2700, p:1580, fm:1580),
                    CatalogHelpers.Row("18\"~24\"",  18, 24,   "", "", a:320, b:300, h:150, l:300, t1:12, w:2700, p:1580, fm:1580)
                }
            });

            // Page 35: AS31 - Anchor (Trunnion Type on Structure)
            list.Add(new SupportStandardDef
            {
                Code = "AS31",
                Description = "ANCHOR (TRUNNION TYPE ON STRUCTURE)",
                SheetPage = 35,
                Category = SupportCategory.Anchor,
                Archetype = GeometryArchetype.TrunnionOnStructure,
                PipeSizeRange = "1-1/2\" ~ 42\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "AS31{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "E", "T" },
                DefaultSubType = "E",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                DefaultH = 500,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 36: BC - Beam Clamp
            list.Add(new SupportStandardDef
            {
                Code = "BC",
                Description = "BEAM CLAMP",
                SheetPage = 36,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.BeamClampHardware,
                PipeSizeRange = "3/4\" ~ 2\" Rod",
                MaterialSummary = "CS (A36 / A307 GR.B)",
                CodingTemplate = "BC-{Size}-{Area}-{Serial}",
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3/4\"",   0.5, 2,  "", "3/4\"",  a:125, b:50,  c:70,  d:25, e:100, f:35, h:21, t:6,  w:820),
                    CatalogHelpers.Row("1\"",     2.5, 4,  "", "1\"",    a:200, b:70,  c:90,  d:35, e:120, f:55, h:21, t:9,  w:1230),
                    CatalogHelpers.Row("1-1/2\"", 5,   12, "", "1-1/2\"",a:285, b:100, c:130, d:50, e:150, f:95, h:41, t:12, w:3630),
                    CatalogHelpers.Row("2\"",     14,  42, "", "2\"",    a:435, b:110, c:160, d:55, e:200, f:155,h:54, t:12, w:7120)
                }
            });

            // Page 37: BPLA - Base Plate & Expansion Anchor Bolt (Anchor Type)
            list.Add(new SupportStandardDef
            {
                Code = "BPLA",
                Description = "BASE PLATE AND EXPANSION ANCHOR BOLT (ANCHOR TYPE)",
                SheetPage = 37,
                Category = SupportCategory.PadBaseAndFoundation,
                Archetype = GeometryArchetype.BasePlateDetail,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS (A36 / A325-GALV)",
                CodingTemplate = "BPLA-{Size}-{Area}-{Serial}",
                HasBasePlate = true,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, false, false)
            });

            // Pages 38-39: BPLR - Base Plate & Expansion Anchor Bolt (Resting Type)
            list.Add(new SupportStandardDef
            {
                Code = "BPLR",
                Description = "BASE PLATE AND EXPANSION ANCHOR BOLT (RESTING TYPE)",
                SheetPage = 39,
                Category = SupportCategory.PadBaseAndFoundation,
                Archetype = GeometryArchetype.BasePlateDetail,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS (A36 / A307-B GALV)",
                CodingTemplate = "BPLR-{Size}-{Area}-{Serial}",
                HasBasePlate = true,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, false, true)
            });

            // Pages 40-41: BPLS - Base Plate & Expansion Anchor Bolt (For Adjust Type)
            list.Add(new SupportStandardDef
            {
                Code = "BPLS",
                Description = "BASE PLATE AND EXPANSION ANCHOR BOLT (FOR ADJUST TYPE)",
                SheetPage = 40,
                Category = SupportCategory.PadBaseAndFoundation,
                Archetype = GeometryArchetype.BasePlateDetail,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS (A36 / A307-B GALV)",
                CodingTemplate = "BPLS-{Size}-{Area}-{Serial}",
                HasBasePlate = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1-1/2\"~4\"", 1.5, 4,  "", "2\"",  a:260, b:210, t:6,  dh:11,   bolt:"3/8\""),
                    CatalogHelpers.Row("6\"~8\"",     6,   8,  "", "4\"",  a:280, b:230, t:9,  dh:11,   bolt:"3/8\""),
                    CatalogHelpers.Row("10\"",       10,  10,  "", "6\"",  a:330, b:280, t:12, dh:13.5, bolt:"1/2\""),
                    CatalogHelpers.Row("12\"~14\"",  12,  14,  "", "8\"",  a:380, b:320, t:12, dh:13.5, bolt:"1/2\""),
                    CatalogHelpers.Row("16\"~18\"",  16,  18,  "", "10\"", a:440, b:370, t:16, dh:17.5, bolt:"5/8\""),
                    CatalogHelpers.Row("20\"~24\"",  20,  24,  "", "12\"", a:470, b:400, t:16, dh:17.5, bolt:"5/8\"")
                }
            });

            // Page 42: DF31 - Directional Stop (Trunnion Type on F/D)
            list.Add(new SupportStandardDef
            {
                Code = "DF31",
                Description = "DIRECTIONAL STOP (TRUNNION TYPE ON F/D)",
                SheetPage = 42,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.TrunnionOnFoundation,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DF31{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P", "S", "T" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasSlidingPlate = true,
                HasAxialStoppers = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, false, true)
            });

            // Page 43: DF33 - 3-Way Stop (Trunnion Type on F/D)
            list.Add(new SupportStandardDef
            {
                Code = "DF33",
                Description = "3-WAY STOP (TRUNNION TYPE ON F/D)",
                SheetPage = 43,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.TrunnionOnFoundation,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DF33{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P", "S", "T" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasSlidingPlate = true,
                HasAxialStoppers = true,
                HasGuideAngles = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, false, true)
            });

            // Page 44: DF35 - Guide (Trunnion Type on F/D)
            list.Add(new SupportStandardDef
            {
                Code = "DF35",
                Description = "GUIDE (TRUNNION TYPE ON F/D)",
                SheetPage = 44,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.TrunnionOnFoundation,
                PipeSizeRange = "1-1/2\" ~ 24\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DF35{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P", "S", "T" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasGuideAngles = true,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, false, true)
            });

            // Page 45: DS1 - Directional Stop (For Hot Insulated Pipe; Shoe Type)
            list.Add(new SupportStandardDef
            {
                Code = "DS1",
                Description = "DIRECTIONAL STOP (FOR HOT INSULATED PIPE; SHOE TYPE)",
                SheetPage = 45,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.ShoeDirectionalStop,
                PipeSizeRange = "3\" ~ 40\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DS1-{Size}-{Area}-{Matl}-{HCode}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                HasAxialStoppers = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3\"",      3,  3,  "",    "", b:150, h:100, l:600, t:9,  w:900,   fm:1200),
                    CatalogHelpers.Row("4\"",      4,  4,  "",    "", b:150, h:100, l:600, t:9,  w:1400,  fm:1200),
                    CatalogHelpers.Row("6\"",      6,  6,  "",    "", b:150, h:100, l:600, t:9,  w:2100,  fm:1250),
                    CatalogHelpers.Row("8\"",      8,  8,  "",    "", b:150, h:100, l:600, t:9,  w:3900,  fm:1200),
                    CatalogHelpers.Row("10\"~12\"",10, 12, "C15", "", b:200, h:100, l:600, t:12, w:17000, fm:5400),
                    CatalogHelpers.Row("14\"~18\"",14, 18, "C20", "", b:250, h:100, l:600, t:12, w:17000, fm:8300),
                    CatalogHelpers.Row("20\"~40\"",20, 40, "H20", "", b:350, h:150, l:750, t:12, w:18000, fm:7900)
                }
            });

            // Page 46: DS3 - Directional Stop (For Bare & Slope Line)
            list.Add(new SupportStandardDef
            {
                Code = "DS3",
                Description = "DIRECTIONAL STOP (FOR BARE & SLOPE LINE)",
                SheetPage = 46,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.ShoeDirectionalStop,
                PipeSizeRange = "3\" ~ 40\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DS3-{Size}-{Area}-{Matl}-{HCode}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                HasAxialStoppers = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3\"~8\"",  3,  8,  "",    "", b:150, h:100, l:600, t:9),
                    CatalogHelpers.Row("10\"~12\"",10, 12, "C15", "", b:200, h:100, l:600, t:12),
                    CatalogHelpers.Row("14\"~18\"",14, 18, "C20", "", b:250, h:100, l:600, t:12),
                    CatalogHelpers.Row("20\"~40\"",20, 40, "H20", "", b:350, h:150, l:750, t:12)
                }
            });

            // Page 47: DS6 - Directional Stop (For Bare Pipe)
            list.Add(new SupportStandardDef
            {
                Code = "DS6",
                Description = "DIRECTIONAL STOP (FOR BARE PIPE)",
                SheetPage = 47,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.BarePipeStopper,
                PipeSizeRange = "2\" ~ 32\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DS6-{Size}-{Area}-{Matl}-{Serial}",
                UsesMaterialCode = true,
                HasAxialStoppers = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("2\"",  2,  2,  "",    "", h:150, l:100, t1:6, fm:1000),
                    CatalogHelpers.Row("3\"",  3,  3,  "",    "", h:150, l:100, t1:9, fm:1100),
                    CatalogHelpers.Row("4\"",  4,  4,  "",    "", h:150, l:100, t1:9, fm:1500),
                    CatalogHelpers.Row("6\"",  6,  6,  "",    "", h:150, l:100, t1:9, fm:1450),
                    CatalogHelpers.Row("8\"",  8,  8,  "",    "", h:150, l:100, t1:9, fm:1550),
                    CatalogHelpers.Row("10\"", 10, 10, "C15", "", h:170, l:100, t1:9, fm:6300),
                    CatalogHelpers.Row("12\"", 12, 12, "C15", "", h:166, l:100, t1:9, fm:6300),
                    CatalogHelpers.Row("14\"", 14, 14, "C20", "", h:181, l:115, t1:9, fm:8500),
                    CatalogHelpers.Row("16\"", 16, 16, "C20", "", h:176, l:115, t1:9, fm:8500),
                    CatalogHelpers.Row("18\"", 18, 18, "H20", "", h:223, l:220, t1:12, fm:8000),
                    CatalogHelpers.Row("20\"", 20, 20, "H20", "", h:221, l:220, t1:12, fm:7000),
                    CatalogHelpers.Row("24\"", 24, 24, "H20", "", h:217, l:220, t1:12, fm:5600),
                    CatalogHelpers.Row("26\"~32\"", 26, 32, "H20", "", h:214, l:220, t1:12, fm:5600)
                }
            });

            // Page 48: DS7 - 3-Way Stop (For Hot Insulated Pipe; Shoe Type)
            list.Add(new SupportStandardDef
            {
                Code = "DS7",
                Description = "3-WAY STOP (FOR HOT INSULATED PIPE; SHOE TYPE)",
                SheetPage = 48,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.ShoeDirectionalStop,
                PipeSizeRange = "3\" ~ 40\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DS7-{Size}-{Area}-{Matl}-{HCode}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                HasAxialStoppers = true,
                HasGuideAngles = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3\"",      3,  3,  "",    "", b:150, f:100, h:100, l:600, t:9,  secMember:"A6", w:900,   fm:1200, p:200),
                    CatalogHelpers.Row("4\"",      4,  4,  "",    "", b:150, f:100, h:100, l:600, t:9,  secMember:"A6", w:1400,  fm:1200, p:380),
                    CatalogHelpers.Row("6\"",      6,  6,  "",    "", b:150, f:100, h:100, l:600, t:9,  secMember:"A6", w:2100,  fm:1250, p:530),
                    CatalogHelpers.Row("8\"",      8,  8,  "",    "", b:150, f:100, h:100, l:600, t:9,  secMember:"A6", w:3900,  fm:1200, p:1000),
                    CatalogHelpers.Row("10\"~12\"",10, 12, "C15", "", b:200, f:100, h:100, l:600, t:12, secMember:"A7", w:17000, fm:5400, p:1700),
                    CatalogHelpers.Row("14\"~18\"",14, 18, "C20", "", b:250, f:100, h:100, l:600, t:12, secMember:"A7", w:17000, fm:8300, p:1700),
                    CatalogHelpers.Row("20\"~40\"",20, 40, "H20", "", b:350, f:100, h:150, l:750, t:12, secMember:"A7", w:18000, fm:7900, p:1700)
                }
            });

            // Page 49: DS8 - 3-Way Stop (For Bare & Slope Line)
            list.Add(new SupportStandardDef
            {
                Code = "DS8",
                Description = "3-WAY STOP (FOR BARE & SLOPE LINE)",
                SheetPage = 49,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.ShoeDirectionalStop,
                PipeSizeRange = "3\" ~ 40\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DS8-{Size}-{Area}-{Matl}-{HCode}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                HasAxialStoppers = true,
                HasGuideAngles = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3\"~8\"",  3,  8,  "",    "", b:150, f:100, h:100, l:600, t:9,  secMember:"A6"),
                    CatalogHelpers.Row("10\"~12\"",10, 12, "C15", "", b:200, f:100, h:100, l:600, t:12, secMember:"A7"),
                    CatalogHelpers.Row("14\"~18\"",14, 18, "C20", "", b:250, f:100, h:100, l:600, t:12, secMember:"A7"),
                    CatalogHelpers.Row("20\"~40\"",20, 40, "H20", "", b:350, f:100, h:150, l:750, t:12, secMember:"A7")
                }
            });

            // Page 50: DS9 - Directional Stop (For Bare Pipe - Alloy Steel)
            list.Add(new SupportStandardDef
            {
                Code = "DS9",
                Description = "DIRECTIONAL STOP (FOR BARE PIPE - ALLOY STEEL)",
                SheetPage = 50,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.BarePipeStopper,
                PipeSizeRange = "2\" ~ 8\"",
                MaterialSummary = "Alloy Steel (ASTM B444 GR.1)",
                CodingTemplate = "DS9-{Size}-{Area}-{Serial}",
                HasAxialStoppers = true,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("2\"", 2, 2, "", "1-1/2\"", h:150),
                    CatalogHelpers.Row("3\"", 3, 3, "", "2\"",     h:150),
                    CatalogHelpers.Row("4\"", 4, 4, "", "2\"",     h:150),
                    CatalogHelpers.Row("6\"", 6, 6, "", "4\"",     h:150),
                    CatalogHelpers.Row("8\"", 8, 8, "", "4\"",     h:150)
                }
            });

            // Page 51: DS31 - Directional Stop (Trunnion Type on Structure)
            list.Add(new SupportStandardDef
            {
                Code = "DS31",
                Description = "DIRECTIONAL STOP (TRUNNION TYPE ON STRUCTURE)",
                SheetPage = 51,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.TrunnionOnStructure,
                PipeSizeRange = "1-1/2\" ~ 36\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DS31{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "E", "T" },
                DefaultSubType = "E",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasAxialStoppers = true,
                DefaultH = 500,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 52: DS32 - Directional Stop / 3-Way (Trunnion Type on Structure)
            list.Add(new SupportStandardDef
            {
                Code = "DS32",
                Description = "DIRECTIONAL STOP 3-WAY (TRUNNION TYPE ON STRUCTURE)",
                SheetPage = 52,
                Category = SupportCategory.DirectionalStop,
                Archetype = GeometryArchetype.TrunnionOnStructure,
                PipeSizeRange = "1-1/2\" ~ 36\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "DS32{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "E", "T" },
                DefaultSubType = "E",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                HasAxialStoppers = true,
                HasGuideAngles = true,
                DefaultH = 500,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 53: FS1 - Field Support (Types I, L, M x Steel S / Concrete C)
            list.Add(new SupportStandardDef
            {
                Code = "FS1",
                Description = "FIELD SUPPORT (I / L / M TYPE)",
                SheetPage = 53,
                Category = SupportCategory.FieldSupport,
                Archetype = GeometryArchetype.FieldSupportFrame,
                PipeSizeRange = "1/2\" ~ 2\"",
                MaterialSummary = "CS (A7 + UBT)",
                CodingTemplate = "FS1{SubType}{Method}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "I", "L", "M" },
                DefaultSubType = "L",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 400,
                DefaultA = 400,
                MaxH = 1000,
                MaxA = 1000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~2\"", 0.5, 2, "A7", "", a:400, b:160, h:400, t:16, dh:14, bolt:"1/2\"")
                }
            });

            // Page 54: FS2 - Field Support (Types T, V, K x Steel S / Concrete C)
            list.Add(new SupportStandardDef
            {
                Code = "FS2",
                Description = "FIELD SUPPORT (T / V / K TYPE)",
                SheetPage = 54,
                Category = SupportCategory.FieldSupport,
                Archetype = GeometryArchetype.FieldSupportFrame,
                PipeSizeRange = "1/2\" ~ 2\"",
                MaterialSummary = "CS (A7 / A5 + UBT)",
                CodingTemplate = "FS2{SubType}{Method}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "T", "V", "K" },
                DefaultSubType = "T",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 400,
                DefaultA = 400,
                MaxH = 1000,
                MaxA = 1000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~2\"", 0.5, 2, "A7", "", a:400, b:160, h:400, t:16, dh:14, bolt:"1/2\"", secMember:"A5")
                }
            });
        }
    }
}
