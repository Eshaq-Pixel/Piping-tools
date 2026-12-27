using System.Collections.Generic;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Data
{
    /// <summary>
    /// Pages 83-129 of P0206-000000-VFR-DRW-PD-001:
    /// Resting on Foundation (RF2, RF3, RF5, RF7, RF9, RF31..RF37),
    /// Resting on Structure (RS1..RS32, RS44, RS61..RS65, RS84, RS92A, RS92B, RS94, RS95, RS96).
    /// </summary>
    internal static class StandardCatalog_FoundationAndStructure
    {
        public static void Register(List<SupportStandardDef> list)
        {
            // Page 83: RF2 - Resting (For Multi-Pipes on F/D - Sleeper)
            list.Add(new SupportStandardDef
            {
                Code = "RF2",
                Description = "RESTING (FOR MULTI-PIPES ON F/D - SLEEPER)",
                SheetPage = 83,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.SleeperFoundation,
                PipeSizeRange = "ALL",
                MaterialSummary = "CS (C15 / A5 / 3\" Pipe)",
                CodingTemplate = "RF2{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesSpanA = true,
                UsesCantileverB = true,
                DefaultA = 1000,
                DefaultB = 300,
                MaxA = 3000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("ALL", 0.5, 48, "C15", "3\"", a:1000, b:300, h:150, secMember:"A5")
                }
            });

            // Page 84: RF3 - Resting (For Multi-Pipes on F/D - Wide Sleeper)
            list.Add(new SupportStandardDef
            {
                Code = "RF3",
                Description = "RESTING (FOR MULTI-PIPES ON F/D - WIDE SLEEPER)",
                SheetPage = 84,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.SleeperFoundation,
                PipeSizeRange = "ALL",
                MaterialSummary = "CS (C15 / H20)",
                CodingTemplate = "RF3{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesSpanA = true,
                UsesCantileverB = true,
                DefaultA = 1500,
                DefaultB = 500,
                MaxA = 4000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("ALL", 0.5, 48, "H20", "", a:1500, b:500, h:200, secMember:"C15")
                }
            });

            // Page 85: RF5 - Resting (For Multi-Pipes on F/D - Portal Frame)
            list.Add(new SupportStandardDef
            {
                Code = "RF5",
                Description = "RESTING (FOR MULTI-PIPES ON F/D - PORTAL FRAME)",
                SheetPage = 85,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.PortalFrameStanding,
                PipeSizeRange = "2\" ~ 48\"",
                MaterialSummary = "CS (A5..H25)",
                CodingTemplate = "RF5{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                HasBasePlate = true,
                DefaultH = 800,
                DefaultA = 1000,
                MaxH = 1500,
                MaxA = 3000,
                Dimensions = CatalogHelpers.MultiPipeFrameTable()
            });

            // Page 86: RF7 - Resting (T-Type on F/D)
            list.Add(new SupportStandardDef
            {
                Code = "RF7",
                Description = "RESTING (T-TYPE ON F/D)",
                SheetPage = 86,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.TPostFrame,
                PipeSizeRange = "3/4\" ~ 24\"",
                MaterialSummary = "CS (A5..H20)",
                CodingTemplate = "RF7{SubType}-{Size}-{Area}-{Serial}",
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

            // Page 87: RF9 - Resting (T-Type For Heavy Duty)
            list.Add(new SupportStandardDef
            {
                Code = "RF9",
                Description = "RESTING (T-TYPE FOR HEAVY DUTY)",
                SheetPage = 87,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.HeavyPipeTPost,
                PipeSizeRange = "2\" ~ 16\"",
                MaterialSummary = "CS (Pipe B + C10 + 4-Rib)",
                CodingTemplate = "RF9{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "F", "P" },
                DefaultSubType = "F",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                HasBasePlate = true,
                DefaultH = 1200,
                DefaultA = 1000,
                MaxH = 2500,
                MaxA = 2000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("2\"",  2,  2,  "C10", "2\"",  a:180, b:130, t:9,  s:150, d:80,  bolt:"5/8\"", w:200,  maxH:1000, maxA:1000),
                    CatalogHelpers.Row("3\"",  3,  3,  "C10", "2\"",  a:180, b:130, t:9,  s:150, d:80,  bolt:"5/8\"", w:160,  maxH:1500, maxA:1000),
                    CatalogHelpers.Row("4\"",  4,  4,  "C10", "3\"",  a:230, b:170, t:9,  s:240, d:135, bolt:"5/8\"", w:410,  maxH:2000, maxA:1000),
                    CatalogHelpers.Row("6\"",  6,  6,  "C10", "4\"",  a:230, b:170, t:16, s:240, d:135, bolt:"3/4\"", w:740,  maxH:2500, maxA:1000),
                    CatalogHelpers.Row("8\"",  8,  8,  "C10", "6\"",  a:330, b:270, t:16, s:350, d:240, bolt:"3/4\"", w:800,  maxH:2500, maxA:1500),
                    CatalogHelpers.Row("10\"", 10, 10, "C10", "6\"",  a:330, b:270, t:16, s:350, d:240, bolt:"3/4\"", w:800,  maxH:2500, maxA:1500),
                    CatalogHelpers.Row("12\"", 12, 12, "C10", "8\"",  a:330, b:270, t:20, s:350, d:240, bolt:"3/4\"", w:1500, maxH:2500, maxA:1500),
                    CatalogHelpers.Row("14\"", 14, 14, "C10", "10\"", a:430, b:350, t:20, s:450, d:340, bolt:"3/4\"", w:3400, maxH:2500, maxA:2000),
                    CatalogHelpers.Row("16\"", 16, 16, "C10", "10\"", a:430, b:350, t:20, s:450, d:340, bolt:"3/4\"", w:3400, maxH:2500, maxA:2000)
                }
            });

            // Pages 88-94: RF31 .. RF37 (Trunnion & Adjustable Trunnion on F/D)
            AddTrunnionFD(list, "RF31", "RESTING (TRUNNION TYPE ON F/D)", 88, "2\" ~ 42\"", new[] { "F", "P", "S", "T" }, true, false, false);
            AddTrunnionFD(list, "RF32", "RESTING (TRUNNION TYPE FOR HEAT TREATED PIPE ON F/D)", 89, "2\" ~ 42\"", new[] { "F", "S" }, true, true, false);
            AddTrunnionFD(list, "RF33", "RESTING (ADJUSTABLE; TRUNNION TYPE ON F/D)", 90, "1-1/2\" ~ 24\"", new[] { "F", "P", "S", "T" }, false, false, true);
            AddTrunnionFD(list, "RF34", "RESTING (ADJUSTABLE; 2-PIECE TRUNNION TYPE ON F/D)", 91, "1-1/2\" ~ 24\"", new[] { "F", "P", "S", "T" }, false, true, true);
            AddTrunnionFD(list, "RF35", "RESTING (ADJUSTABLE; TRUNNION WITH BASE PLATE ON F/D)", 92, "1-1/2\" ~ 24\"", new[] { "F", "P", "S", "T" }, false, false, true);
            AddTrunnionFD(list, "RF36", "RESTING (ADJUSTABLE; 2-PIECE TRUNNION WITH BASE PLATE ON F/D)", 93, "1-1/2\" ~ 24\"", new[] { "F", "P", "S", "T" }, false, true, true);
            AddTrunnionFD(list, "RF37", "RESTING (ADJUSTABLE STANCHION ADS; TRUNNION TYPE ON F/D)", 94, "1-1/2\" ~ 24\"", new[] { "F", "P", "S", "T" }, false, true, true);

            // Pages 95-98: RS1, RS3, RS5, RS7 (Column Cantilevers & Knee-Braced Brackets)
            list.Add(new SupportStandardDef
            {
                Code = "RS1",
                Description = "RESTING (FOR MULTI-PIPES ON STRUCTURE - COLUMN CANTILEVER)",
                SheetPage = 95,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.CantileverBracket,
                PipeSizeRange = "3/4\" ~ 8\"",
                MaterialSummary = "CS (A5..C20)",
                CodingTemplate = "RS1{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesSpanA = true,
                DefaultA = 500,
                MaxA = 1000,
                Dimensions = CatalogHelpers.CantileverSmallTable()
            });

            list.Add(new SupportStandardDef
            {
                Code = "RS3",
                Description = "RESTING (FOR MULTI-PIPES ON STRUCTURE - HANGING CANTILEVER)",
                SheetPage = 96,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.CantileverBracket,
                PipeSizeRange = "3/4\" ~ 8\"",
                MaterialSummary = "CS (A5..C20)",
                CodingTemplate = "RS3{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesSpanA = true,
                DefaultA = 500,
                MaxA = 1000,
                Dimensions = CatalogHelpers.CantileverSmallTable()
            });

            list.Add(new SupportStandardDef
            {
                Code = "RS5",
                Description = "RESTING (FOR MULTI-PIPES ON STRUCTURE - KNEE BRACED)",
                SheetPage = 97,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.KneeBracedBracket,
                PipeSizeRange = "3/4\" ~ 24\"",
                MaterialSummary = "CS (A6..H15)",
                CodingTemplate = "RS5{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesSpanA = true,
                DefaultA = 800,
                MaxA = 1500,
                Dimensions = CatalogHelpers.KneeBracedTable()
            });

            list.Add(new SupportStandardDef
            {
                Code = "RS7",
                Description = "RESTING (FOR MULTI-PIPES ON STRUCTURE - HANGING KNEE BRACED)",
                SheetPage = 98,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.KneeBracedBracket,
                PipeSizeRange = "3/4\" ~ 24\"",
                MaterialSummary = "CS (A6..H15)",
                CodingTemplate = "RS7{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesSpanA = true,
                DefaultA = 800,
                MaxA = 1500,
                Dimensions = CatalogHelpers.KneeBracedTable()
            });

            // Pages 99-108: RS9, RS11, RS12, RS13, RS14, RS17, RS18, RS19, RS22, RS23
            AddStructureFrame(list, "RS9",  "RESTING (MULTI-PIPES ON STRUCTURE - STANDING PORTAL ON BEAMS)", 99,  "2\" ~ 30\"", GeometryArchetype.PortalFrameStanding, new[] { "A", "B", "C", "D" });
            AddStructureFrame(list, "RS11", "RESTING (MULTI-PIPES ON STRUCTURE - STANDING PORTAL)",          100, "2\" ~ 24\"", GeometryArchetype.PortalFrameStanding, new string[0]);
            AddStructureFrame(list, "RS12", "RESTING (MULTI-PIPES ON STRUCTURE - COLUMN/BEAM FRAME)",        101, "1\" ~ 30\"", GeometryArchetype.PortalFrameStanding, new[] { "A", "B", "D", "E" });

            list.Add(new SupportStandardDef
            {
                Code = "RS13",
                Description = "RESTING (FOR MULTI-PIPES ON STRUCTURE - SPANNING BEAM)",
                SheetPage = 102,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.SpanningBeam,
                PipeSizeRange = "2\" ~ 24\"",
                MaterialSummary = "CS (A5..H12)",
                CodingTemplate = "RS13-{Size}-{Area}-{Serial}",
                UsesSpanA = true,
                UsesCantileverB = true,
                DefaultA = 800,
                DefaultB = 400,
                MaxA = 2000,
                Dimensions = CatalogHelpers.MultiPipeFrameTable()
            });

            AddStructureFrame(list, "RS14", "RESTING (MULTI-PIPES ON STRUCTURE - SIDE COLUMN FRAME)",        103, "1\" ~ 24\"", GeometryArchetype.PortalFrameStanding, new[] { "A", "B" });
            AddStructureFrame(list, "RS17", "RESTING (MULTI-PIPES ON STRUCTURE - HANGING PORTAL FRAME)",     104, "2\" ~ 24\"", GeometryArchetype.PortalFrameHanging,  new[] { "A", "B", "C", "D" });

            list.Add(new SupportStandardDef
            {
                Code = "RS18",
                Description = "RESTING (MULTI-PIPES ON STRUCTURE - EQUIP CLIP STANDING L)",
                SheetPage = 105,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.StandingLFrame,
                PipeSizeRange = "3/4\" ~ 4\"",
                MaterialSummary = "CS (A5..A7 + 2-Bolt Clip)",
                CodingTemplate = "RS18-{Size}-{Area}-{Serial}",
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 600,
                DefaultA = 400,
                MaxH = 1500,
                MaxA = 600,
                Dimensions = CatalogHelpers.SmallLBracketTable()
            });

            AddStructureFrame(list, "RS19", "RESTING (MULTI-PIPES ON STRUCTURE - HANGING SINGLE/DBL BEAM)",  106, "2\" ~ 24\"", GeometryArchetype.PortalFrameHanging,  new string[0]);
            AddStructureFrame(list, "RS22", "RESTING (MULTI-PIPES ON STRUCTURE - COLUMN/BEAM DROP FRAME)",   107, "1\" ~ 24\"", GeometryArchetype.PortalFrameHanging,  new[] { "A", "B", "C", "D" });
            AddStructureFrame(list, "RS23", "RESTING (MULTI-PIPES ON STRUCTURE - COLUMN/BEAM L-DROP FRAME)", 108, "1\" ~ 24\"", GeometryArchetype.PortalFrameHanging,  new[] { "A", "B", "C", "D" });

            // Pages 109-115: RS24 .. RS30 (Small L & T Supports on Beam / Equip Clip)
            AddSmallStructBracket(list, "RS24", "RESTING (MULTI-PIPES - EQUIP CLIP STANDING L-BRACKET)",  109, "3/4\" ~ 4\"",  GeometryArchetype.StandingLFrame,     500);
            AddSmallStructBracket(list, "RS25", "RESTING (MULTI-PIPES - STANDING L-FRAME ON BEAM)",       110, "3/4\" ~ 3\"",  GeometryArchetype.StandingLFrame,     1200);
            AddSmallStructBracket(list, "RS26", "RESTING (MULTI-PIPES - HANGING L-FRAME UNDER BEAM)",     111, "3/4\" ~ 3\"",  GeometryArchetype.PortalFrameHanging, 1200);
            AddSmallStructBracket(list, "RS27", "RESTING (MULTI-PIPES - STANDING T-FRAME ON BEAM)",       112, "3/4\" ~ 24\"", GeometryArchetype.TPostFrame,         1000);
            AddSmallStructBracket(list, "RS28", "RESTING (MULTI-PIPES - HANGING T-FRAME UNDER BEAM)",     113, "3/4\" ~ 12\"", GeometryArchetype.TPostFrame,         1000);
            AddSmallStructBracket(list, "RS29", "RESTING (MULTI-PIPES - EQUIP CLIP STANDING T-SUPPORT)",  114, "3/4\" ~ 3\"",  GeometryArchetype.TPostFrame,         500);
            AddSmallStructBracket(list, "RS30", "RESTING (MULTI-PIPES - EQUIP CLIP HANGING L-SUPPORT)",   115, "3/4\" ~ 4\"",  GeometryArchetype.PortalFrameHanging, 500);

            // Page 116: RS31 - Resting (Trunnion Type on Structure)
            list.Add(new SupportStandardDef
            {
                Code = "RS31",
                Description = "RESTING (TRUNNION TYPE ON STRUCTURE)",
                SheetPage = 116,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.TrunnionOnStructure,
                PipeSizeRange = "1-1/2\" ~ 36\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "RS31{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "E", "T" },
                DefaultSubType = "E",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                DefaultH = 500,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 117: RS32 - Resting (2-Piece Trunnion Type on Structure)
            list.Add(new SupportStandardDef
            {
                Code = "RS32",
                Description = "RESTING (2-PIECE TRUNNION TYPE ON STRUCTURE)",
                SheetPage = 117,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.TrunnionOnStructure,
                PipeSizeRange = "1-1/2\" ~ 36\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "RS32{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "E", "T" },
                DefaultSubType = "E",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                IsTwoPieceTrunnion = true,
                DefaultH = 500,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, true, false)
            });

            // Page 118: RS44 - Resting (For Bare Riser Pipe; U-Bolt Type)
            list.Add(new SupportStandardDef
            {
                Code = "RS44",
                Description = "RESTING (FOR BARE RISER PIPE; U-BOLT TYPE)",
                SheetPage = 118,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.UBoltRestraint,
                PipeSizeRange = "4\" ~ 10\"",
                MaterialSummary = "CS (A5 / A6 + UBT)",
                CodingTemplate = "RS44-{Size}-{Area}-{Serial}",
                UsesSpanA = true,
                DefaultA = 600,
                MaxA = 1000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("4\"~8\"", 4,  8,  "A5", "", dh:11, maxA:1000),
                    CatalogHelpers.Row("10\"",   10, 10,  "A6", "", dh:11, maxA:1000)
                }
            });

            // Pages 119-123: RS61 .. RS65 (Resting with Mother Pipe)
            AddMotherPipe(list, "RS61", "RESTING (W/ MOTHER PIPE - WELDED L-BRACKET)",          119, "4\" ~ 32\"", new[] { "A", "B" }, true);
            AddMotherPipe(list, "RS62", "RESTING (W/ MOTHER PIPE - WELDED + U-BOLT)",           120, "4\" ~ 24\"", new string[0],      true);
            AddMotherPipe(list, "RS63", "RESTING (W/ MOTHER PIPE 1/3 - U-BOLT / CLAMP)",        121, "4\" ~ 24\"", new[] { "A", "B" }, false);
            AddMotherPipe(list, "RS64", "RESTING (W/ MOTHER PIPE 2/3 - DOUBLE U-BOLT BEAM)",    122, "4\" ~ 24\"", new string[0],      false);
            AddMotherPipe(list, "RS65", "RESTING (W/ MOTHER PIPE 3/3 - UNDER-SLUNG WELDED)",    123, "4\" ~ 10\"", new[] { "A", "B" }, true);

            // Page 124: RS84 - Resting (U-Bolt Type on Structure <=2")
            list.Add(new SupportStandardDef
            {
                Code = "RS84",
                Description = "RESTING (U-BOLT TYPE ON STRUCTURE <=2\")",
                SheetPage = 124,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.UBoltRestraint,
                PipeSizeRange = "1/2\" ~ 2\"",
                MaterialSummary = "CS (A5 + UBT)",
                CodingTemplate = "RS84{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                DefaultH = 400,
                MaxH = 900,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"",   0.5,  0.5,  "A5", "", c:35, dh:7,  w:140, maxH:900),
                    CatalogHelpers.Row("3/4\"",   0.75, 0.75, "A5", "", c:40, dh:7,  w:140, maxH:900),
                    CatalogHelpers.Row("1\"",     1,    1,    "A5", "", c:45, dh:7,  w:140, maxH:900),
                    CatalogHelpers.Row("1-1/2\"", 1.5,  1.5,  "A5", "", c:60, dh:11, w:330, maxH:900),
                    CatalogHelpers.Row("2\"",     2,    2,    "A5", "", c:75, dh:11, w:330, maxH:900)
                }
            });

            // Page 125: RS92A - Resting (For Non-Metal Pipe: Valve Support)
            list.Add(new SupportStandardDef
            {
                Code = "RS92A",
                Description = "RESTING (FOR NON-METAL PIPE: VALVE SUPPORT)",
                SheetPage = 125,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.ValveSupport,
                PipeSizeRange = "1\" ~ 12\"",
                MaterialSummary = "CS (A36 Plate + C10)",
                CodingTemplate = "RS92A-{Size}-{Area}-{Serial}",
                UsesSpanA = true,
                DefaultA = 300,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1\"",     1,   1,   "C10", "", a:11, b:35, c:107, d:66, h:10, t:12),
                    CatalogHelpers.Row("1-1/2\"", 1.5, 1.5, "C10", "", a:14, b:45, c:132, d:66, h:10, t:12),
                    CatalogHelpers.Row("2\"",     2,   2,   "C10", "", a:16, b:45, c:137, d:66, h:10, t:12),
                    CatalogHelpers.Row("3\"",     3,   3,   "C10", "", a:19, b:45, c:147, d:66, h:10, t:12),
                    CatalogHelpers.Row("4\"",     4,   4,   "C10", "", a:24, b:45, c:177, d:66, h:15, t:12),
                    CatalogHelpers.Row("6\"",     6,   6,   "C10", "", a:25, b:45, c:197, d:66, h:15, t:12),
                    CatalogHelpers.Row("8\"",     8,   8,   "C10", "", a:29, b:45, c:232, d:86, h:15, t:12),
                    CatalogHelpers.Row("10\"",   10,  10,   "C10", "", a:30, b:45, c:252, d:86, h:15, t:12),
                    CatalogHelpers.Row("12\"",   12,  12,   "C10", "", a:32, b:45, c:287, d:86, h:15, t:12)
                }
            });

            // Page 126: RS92B - Resting (For Non-Metal Pipe: Valve Flange Angle Detail)
            list.Add(new SupportStandardDef
            {
                Code = "RS92B",
                Description = "RESTING (FOR NON-METAL PIPE: VALVE FLANGE SUPPORT)",
                SheetPage = 126,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.ValveSupport,
                PipeSizeRange = "1\" ~ 14\"",
                MaterialSummary = "CS (L 100x75x10)",
                CodingTemplate = "RS92B-{Size}-{Area}-{Serial}",
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1\"",     1,   1,   "A10", "", l:90,  c:15,  d:107.9, h:10, t:10),
                    CatalogHelpers.Row("1-1/2\"", 1.5, 1.5, "A10", "", l:110, c:20,  d:127.0, h:10, t:10),
                    CatalogHelpers.Row("2\"",     2,   2,   "A10", "", l:130, c:25,  d:152.4, h:10, t:10),
                    CatalogHelpers.Row("3\"",     3,   3,   "A10", "", l:150, c:55,  d:190.5, h:10, t:10),
                    CatalogHelpers.Row("4\"",     4,   4,   "A10", "", l:120, c:65,  d:228.6, h:10, t:10),
                    CatalogHelpers.Row("6\"",     6,   6,   "A10", "", l:140, c:85,  d:279.4, h:15, t:10),
                    CatalogHelpers.Row("8\"",     8,   8,   "A10", "", l:160, c:110, d:342.9, h:15, t:10),
                    CatalogHelpers.Row("10\"",   10,  10,   "A10", "", l:160, c:140, d:406.4, h:15, t:10),
                    CatalogHelpers.Row("12\"",   12,  12,   "A10", "", l:160, c:175, d:482.6, h:15, t:10),
                    CatalogHelpers.Row("14\"",   14,  14,   "A10", "", l:180, c:195, d:533.0, h:15, t:10)
                }
            });

            // Page 127: RS94 - End Welded T-Post
            list.Add(new SupportStandardDef
            {
                Code = "RS94",
                Description = "END WELDED - T POST",
                SheetPage = 127,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.TPostFrame,
                PipeSizeRange = "ALL",
                MaterialSummary = "CS (H10 / H15)",
                CodingTemplate = "RS94{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 1000,
                DefaultA = 800,
                MaxH = 2800,
                MaxA = 1500,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("ALL", 0.5, 48, "H15", "", maxH:2800, maxA:1500, remarks:"Type A: H10 (Hmax=1000), B: H15 (Hmax=1800), C: H15 (Hmax=2800)")
                }
            });

            // Page 128: RS95 - Continuous Support for Slurry Hose
            list.Add(new SupportStandardDef
            {
                Code = "RS95",
                Description = "CONTINUOUS SUPPORT FOR SLURRY HOSE",
                SheetPage = 128,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.ContinuousBeamSupport,
                PipeSizeRange = "2\" ~ 24\"",
                MaterialSummary = "CS (Support Beam + Clamps)",
                CodingTemplate = "RS95{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J" },
                DefaultSubType = "C",
                UsesSubType = true,
                UsesSpanA = true,
                DefaultA = 3000,
                MaxA = 10000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("2\"~4\"",   2,  4,  "C10", "", a:590,  b:150, c:290),
                    CatalogHelpers.Row("5\"~8\"",   5,  8,  "C15", "", a:1000, b:200, c:610),
                    CatalogHelpers.Row("10\"~14\"",10, 14,  "H15", "", a:1450, b:300, c:850),
                    CatalogHelpers.Row("16\"~24\"",16, 24,  "H25", "", a:2120, b:300, c:1520)
                }
            });

            // Page 129: RS96 - Continuous Support for P.E. Pipes
            list.Add(new SupportStandardDef
            {
                Code = "RS96",
                Description = "CONTINUOUS SUPPORT FOR P.E. PIPES",
                SheetPage = 129,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.ContinuousBeamSupport,
                PipeSizeRange = "2\" ~ 24\" (DN20~630)",
                MaterialSummary = "CS (Channel / I-Beam / Box + Clamps)",
                CodingTemplate = "RS96{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J" },
                DefaultSubType = "C",
                UsesSubType = true,
                UsesSpanA = true,
                DefaultA = 3000,
                MaxA = 10000,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~3\"", 0.5, 3,  "C10", "", a:470,  b:120, c:230),
                    CatalogHelpers.Row("4\"~8\"",   4,   8,  "C15", "", a:1000, b:200, c:610),
                    CatalogHelpers.Row("10\"~14\"",10,  14,  "H15", "", a:1450, b:300, c:850),
                    CatalogHelpers.Row("16\"~24\"",16,  24,  "H25", "", a:2120, b:300, c:1520)
                }
            });
        }

        private static void AddTrunnionFD(List<SupportStandardDef> list, string code, string desc, int page,
            string range, string[] subTypes, bool upTo42, bool twoPiece, bool adjustable)
        {
            list.Add(new SupportStandardDef
            {
                Code = code,
                Description = desc,
                SheetPage = page,
                Category = SupportCategory.RestingFoundation,
                Archetype = GeometryArchetype.TrunnionOnFoundation,
                PipeSizeRange = range,
                MaterialSummary = "CS & SS",
                CodingTemplate = code + "{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = subTypes,
                DefaultSubType = subTypes[0],
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                IsTwoPieceTrunnion = twoPiece,
                IsAdjustable = adjustable,
                DefaultH = 600,
                MaxH = 1200,
                Dimensions = CatalogHelpers.StandardTrunnionTable(upTo42, twoPiece, true)
            });
        }

        private static void AddStructureFrame(List<SupportStandardDef> list, string code, string desc, int page,
            string range, GeometryArchetype arch, string[] subTypes)
        {
            bool hasSub = subTypes != null && subTypes.Length > 0;
            list.Add(new SupportStandardDef
            {
                Code = code,
                Description = desc,
                SheetPage = page,
                Category = SupportCategory.RestingStructure,
                Archetype = arch,
                PipeSizeRange = range,
                MaterialSummary = "CS (A5..H15)",
                CodingTemplate = hasSub ? (code + "{SubType}-{Size}-{Area}-{Serial}") : (code + "-{Size}-{Area}-{Serial}"),
                SubTypes = subTypes ?? new string[0],
                DefaultSubType = hasSub ? subTypes[0] : "",
                UsesSubType = hasSub,
                UsesHeightH = true,
                UsesSpanA = true,
                UsesCantileverB = true,
                DefaultH = 800,
                DefaultA = 1000,
                DefaultB = 200,
                MaxH = 1500,
                MaxA = 2000,
                Dimensions = CatalogHelpers.MultiPipeFrameTable()
            });
        }

        private static void AddSmallStructBracket(List<SupportStandardDef> list, string code, string desc, int page,
            string range, GeometryArchetype arch, double maxA)
        {
            list.Add(new SupportStandardDef
            {
                Code = code,
                Description = desc,
                SheetPage = page,
                Category = SupportCategory.RestingStructure,
                Archetype = arch,
                PipeSizeRange = range,
                MaterialSummary = "CS (A5..H20)",
                CodingTemplate = code + "{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B" },
                DefaultSubType = "A",
                UsesSubType = true,
                UsesHeightH = true,
                UsesSpanA = true,
                DefaultH = 600,
                DefaultA = maxA > 600 ? 600 : 400,
                MaxH = 1500,
                MaxA = maxA,
                Dimensions = CatalogHelpers.SmallLBracketTable()
            });
        }

        private static void AddMotherPipe(List<SupportStandardDef> list, string code, string desc, int page,
            string range, string[] subTypes, bool usesMatl)
        {
            bool hasSub = subTypes != null && subTypes.Length > 0;
            list.Add(new SupportStandardDef
            {
                Code = code,
                Description = desc,
                SheetPage = page,
                Category = SupportCategory.RestingStructure,
                Archetype = GeometryArchetype.MotherPipeSupport,
                PipeSizeRange = range,
                MaterialSummary = usesMatl ? "CS & SS" : "CS (U-Bolt / Clamp)",
                CodingTemplate = hasSub
                    ? (code + "{SubType}-{Size}-{Mother}-{Area}-{Serial}")
                    : (code + "-{Size}-{Mother}-{Area}-{Serial}"),
                SubTypes = subTypes ?? new string[0],
                DefaultSubType = hasSub ? subTypes[0] : "",
                UsesSubType = hasSub,
                UsesMaterialCode = usesMatl,
                UsesMotherPipe = true,
                UsesSpanA = true,
                DefaultA = 500,
                MaxA = 1500,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"~1-1/2\"", 0.5, 1.5, "A6",  "", a:500,  maxA:1500),
                    CatalogHelpers.Row("2\"",           2,   2,   "A7",  "", a:1000, maxA:1500),
                    CatalogHelpers.Row("3\"~32\"",      3,  32,   "A10", "", a:1500, maxA:1500)
                }
            });
        }
    }
}
