using System.Collections.Generic;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Data
{
    /// <summary>
    /// Pages 130-143 of P0206-000000-VFR-DRW-PD-001:
    /// Shoes (S1, S6, S10, S21, S22),
    /// Springs (SF61, SF62, SS61, SS62),
    /// Straight Bolt (STB), Riser Trunnions (TR1, TR2), U-Band (UBD), U-Bolt (UBT).
    /// </summary>
    internal static class StandardCatalog_ShoesSpringsHardware
    {
        public static void Register(List<SupportStandardDef> list)
        {
            // Page 130: S1 - Shoe (For Hot Insulated Pipe; Slide Type)
            list.Add(new SupportStandardDef
            {
                Code = "S1",
                Description = "SHOE (FOR HOT INSULATED PIPE; SLIDE TYPE)",
                SheetPage = 130,
                Category = SupportCategory.Shoe,
                Archetype = GeometryArchetype.ShoeSlide,
                PipeSizeRange = "3/4\" ~ 24\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "S1{Long}-{Size}-{Area}-{Matl}-{Pad}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                UsesLongerShoeOption = true,
                UsesReinfPadOption = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3/4\"~2-1/2\"", 0.75, 2.5, "", "", b:100, h:100, l:300, t:9,  t1:9,  w:650),
                    CatalogHelpers.Row("3\"~6\"",       3,    6,   "", "", b:150, h:100, l:300, t:9,  t1:9,  w:1370),
                    CatalogHelpers.Row("8\"",           8,    8,   "", "", b:150, h:100, l:300, t:9,  t1:9,  w:1370),
                    CatalogHelpers.Row("10\"",         10,   10,   "", "", b:150, h:100, l:300, t:9,  t1:9,  w:7200),
                    CatalogHelpers.Row("12\"",         12,   12,   "", "", b:150, h:100, l:300, t:9,  t1:9,  w:6500),
                    CatalogHelpers.Row("14\"",         14,   14,   "", "", b:200, h:100, l:300, t:9,  t1:9,  w:6000),
                    CatalogHelpers.Row("16\"",         16,   16,   "", "", b:200, h:100, l:300, t:9,  t1:9,  w:5500),
                    CatalogHelpers.Row("18\"",         18,   18,   "", "", b:200, h:100, l:300, t:9,  t1:9,  w:4000),
                    CatalogHelpers.Row("20\"",         20,   20,   "", "", b:300, h:100, l:300, t:12, t1:12, w:4000),
                    CatalogHelpers.Row("22\"",         22,   22,   "", "", b:300, h:100, l:300, t:12, t1:12, w:3500),
                    CatalogHelpers.Row("24\"",         24,   24,   "", "", b:300, h:100, l:300, t:12, t1:12, w:3000)
                }
            });

            // Page 131: S6 - Shoe (For Bare and Slope Line)
            list.Add(new SupportStandardDef
            {
                Code = "S6",
                Description = "SHOE (FOR BARE AND SLOPE LINE)",
                SheetPage = 131,
                Category = SupportCategory.Shoe,
                Archetype = GeometryArchetype.ShoeSlide,
                PipeSizeRange = "2\" ~ 80\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "S6{Long}-{Size}-{Area}-{Matl}-{Pad}-{Serial}",
                UsesMaterialCode = true,
                UsesShoeHeightCode = true,
                UsesLongerShoeOption = true,
                UsesReinfPadOption = true,
                DefaultH = 100,
                MaxH = 250,
                Dimensions = CatalogHelpers.AnchorShoeTable()
            });

            // Page 132: S10 - Sliding Plate Shoe (For Low Friction PTFE)
            list.Add(new SupportStandardDef
            {
                Code = "S10",
                Description = "SLIDING PLATE SHOE (FOR LOW FRICTION - PTFE)",
                SheetPage = 132,
                Category = SupportCategory.Shoe,
                Archetype = GeometryArchetype.ShoeSlide,
                PipeSizeRange = "8\" ~ 42\"",
                MaterialSummary = "CS (A36 + PTFE 2.5mm)",
                CodingTemplate = "S10{SubType}-{Size}-{Area}-{Serial}",
                SubTypes = new[] { "L", "H" },
                DefaultSubType = "L",
                UsesSubType = true,
                UsesLongerShoeOption = true,
                HasSlidingPlate = true,
                DefaultH = 100,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("8\"~10\"",  8,  10, "", "", a:100, b:70,  c:80,  d:358, l:358, t:15),
                    CatalogHelpers.Row("12\"~14\"", 12, 14, "", "", a:150, b:70,  c:130, d:358, l:358, t:15),
                    CatalogHelpers.Row("16\"~22\"", 16, 22, "", "", a:250, b:70,  c:230, d:358, l:358, t:15),
                    CatalogHelpers.Row("24\"~26\"", 24, 26, "", "", a:450, b:70,  c:185, d:358, l:358, t:15),
                    CatalogHelpers.Row("28\"~32\"", 28, 32, "", "", a:530, b:100, c:225, d:358, l:358, t:15),
                    CatalogHelpers.Row("34\"~42\"", 34, 42, "", "", a:640, b:100, c:265, d:358, l:358, t:15)
                }
            });

            // Page 133: S21 - Shoe (For Non-Metal Pipe; Sliding Type 1"~8")
            list.Add(new SupportStandardDef
            {
                Code = "S21",
                Description = "SHOE (FOR NON-METAL PIPE; SLIDING TYPE 1\"~8\")",
                SheetPage = 133,
                Category = SupportCategory.Shoe,
                Archetype = GeometryArchetype.NonMetalClampShoe,
                PipeSizeRange = "1\" ~ 8\"",
                MaterialSummary = "PE / A283 GR.C + A36",
                CodingTemplate = "S21-{Size}-{Area}-{Serial}",
                DefaultH = 100,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1\"~2-1/2\"", 1, 2.5, "", "", a:175, b:100, h:100, l:300, t1:9, w:650,  wt:4.9),
                    CatalogHelpers.Row("3\"~6\"",     3, 6,   "", "", a:295, b:150, h:100, l:300, t1:9, w:1370, wt:11.8),
                    CatalogHelpers.Row("8\"",         8, 8,   "", "", a:390, b:150, h:100, l:300, t1:9, w:1370, wt:13.1)
                }
            });

            // Page 134: S22 - Shoe (For Non-Metal Pipe; Sliding Type 10"~24")
            list.Add(new SupportStandardDef
            {
                Code = "S22",
                Description = "SHOE (FOR NON-METAL PIPE; SLIDING TYPE 10\"~24\")",
                SheetPage = 134,
                Category = SupportCategory.Shoe,
                Archetype = GeometryArchetype.NonMetalClampShoe,
                PipeSizeRange = "10\" ~ 24\"",
                MaterialSummary = "PE / A283 GR.C + A36",
                CodingTemplate = "S22-{Size}-{Area}-{Serial}",
                DefaultH = 100,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("10\"", 10, 10, "", "", a:170, b:100, h:100, l:300, t1:9,  w:7200, wt:37.8),
                    CatalogHelpers.Row("12\"", 12, 12, "", "", a:220, b:100, h:100, l:300, t1:9,  w:6500, wt:42.7),
                    CatalogHelpers.Row("14\"", 14, 14, "", "", a:220, b:200, h:100, l:300, t1:9,  w:6000, wt:60.3),
                    CatalogHelpers.Row("16\"", 16, 16, "", "", a:220, b:200, h:100, l:300, t1:9,  w:5500, wt:64.9),
                    CatalogHelpers.Row("18\"", 18, 18, "", "", a:220, b:300, h:100, l:300, t1:9,  w:4500, wt:74.7),
                    CatalogHelpers.Row("20\"", 20, 20, "", "", a:320, b:300, h:100, l:300, t1:12, w:4000, wt:108.1),
                    CatalogHelpers.Row("22\"", 22, 22, "", "", a:320, b:300, h:100, l:300, t1:12, w:3500, wt:114.7),
                    CatalogHelpers.Row("24\"", 24, 24, "", "", a:320, b:300, h:100, l:300, t1:12, w:3000, wt:121.9)
                }
            });

            // Pages 135-138: SF61, SF62, SS61, SS62 (Spring Supports T-Type)
            AddSpringSupport(list, "SF61", "SPRING (T-TYPE ON F/D)",               135, "1-1/2\" ~ 24\"", false);
            AddSpringSupport(list, "SF62", "SPRING (T-TYPE WITH COLUMN ON F/D)",   136, "1-1/2\" ~ 24\"", true);
            AddSpringSupport(list, "SS61", "SPRING (T-TYPE ON STRUCTURE)",         137, "1-1/2\" ~ 32\"", false);
            AddSpringSupport(list, "SS62", "SPRING (T-TYPE WITH COLUMN ON STRUC)", 138, "1-1/2\" ~ 24\"", true);

            // Page 139: STB - Straight Bolt
            list.Add(new SupportStandardDef
            {
                Code = "STB",
                Description = "STRAIGHT BOLT",
                SheetPage = 139,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.StraightBoltHardware,
                PipeSizeRange = "3/8\" ~ 2-1/2\" Rod",
                MaterialSummary = "CS (A36-GALV / A307 GR.B)",
                CodingTemplate = "STB-{Size}-{Area}-{Serial}",
                UsesHeightH = true,
                DefaultH = 500,
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("3/8\"~1/2\"", 0.5, 2,  "", "", d:12.7, l:500, s:170, w:515),
                    CatalogHelpers.Row("5/8\"~3/4\"", 2.5, 6,  "", "", d:19.1, l:500, s:220, w:1230),
                    CatalogHelpers.Row("1\"~1-1/4\"", 8,   12, "", "", d:25.4, l:600, s:270, w:2250),
                    CatalogHelpers.Row("1-1/2\"~2\"", 14,  24, "", "", d:38.1, l:800, s:300, w:5280),
                    CatalogHelpers.Row("2-1/2\"",     26,  42, "", "", d:63.5, l:1000,s:360, w:15200)
                }
            });

            // Page 140: TR1 - Resting (For Riser Pipe; Single Trunnion Type)
            list.Add(new SupportStandardDef
            {
                Code = "TR1",
                Description = "RESTING (FOR RISER PIPE; SINGLE TRUNNION TYPE)",
                SheetPage = 140,
                Category = SupportCategory.RiserTrunnion,
                Archetype = GeometryArchetype.RiserTrunnion,
                PipeSizeRange = "1-1/2\" ~ 32\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "TR1{SubType}-{Size}-{Matl}-{Area}-{Serial}",
                SubTypes = new[] { "R", "G", "A" },
                DefaultSubType = "R",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesSpanA = true,
                UsesOrientation = true,
                UsesReinfPadOption = true,
                DefaultA = 350,
                MaxA = 800,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 141: TR2 - Resting (For Riser Pipe; Double Trunnion Type)
            list.Add(new SupportStandardDef
            {
                Code = "TR2",
                Description = "RESTING (FOR RISER PIPE; DOUBLE TRUNNION TYPE)",
                SheetPage = 141,
                Category = SupportCategory.RiserTrunnion,
                Archetype = GeometryArchetype.RiserTrunnion,
                PipeSizeRange = "1-1/2\" ~ 32\"",
                MaterialSummary = "CS & SS",
                CodingTemplate = "TR2{SubType}-{Size}-{Matl}-{Area}-{Serial}",
                SubTypes = new[] { "R", "G", "A" },
                DefaultSubType = "R",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesSpanA = true,
                UsesOrientation = true,
                UsesReinfPadOption = true,
                DefaultA = 350,
                MaxA = 800,
                Dimensions = CatalogHelpers.StandardTrunnionTable(true, false, false)
            });

            // Page 142: UBD - U-Band
            list.Add(new SupportStandardDef
            {
                Code = "UBD",
                Description = "U-BAND",
                SheetPage = 142,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.UBandHardware,
                PipeSizeRange = "1\" ~ 16\"",
                MaterialSummary = "CS (A36-GALV / A307 GR.B)",
                CodingTemplate = "UBD-{Size}-{Area}-{Serial}",
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1\"",     1,   1,   "", "", c:95,  h:12,   r:18,    b:50,  t:6, bolt:"5/8\"", wt:0.8),
                    CatalogHelpers.Row("1-1/2\"", 1.5, 1.5, "", "", c:110, h:19.5, r:25.5,  b:50,  t:6, bolt:"5/8\"", wt:0.9),
                    CatalogHelpers.Row("2\"",     2,   2,   "", "", c:120, h:25.5, r:31.5,  b:50,  t:6, bolt:"5/8\"", wt:1.0),
                    CatalogHelpers.Row("2-1/2\"", 2.5, 2.5, "", "", c:155, h:31.5, r:38,    b:75,  t:9, bolt:"3/4\"", wt:2.3),
                    CatalogHelpers.Row("3\"",     3,   3,   "", "", c:170, h:39.5, r:46,    b:75,  t:9, bolt:"3/4\"", wt:2.5),
                    CatalogHelpers.Row("4\"",     4,   4,   "", "", c:195, h:52,   r:58.5,  b:75,  t:9, bolt:"3/4\"", wt:2.8),
                    CatalogHelpers.Row("5\"",     5,   5,   "", "", c:220, h:66,   r:72,    b:75,  t:9, bolt:"3/4\"", wt:3.2),
                    CatalogHelpers.Row("6\"",     6,   6,   "", "", c:250, h:74,   r:86,    b:125, t:9, bolt:"3/4\"", wt:6.2),
                    CatalogHelpers.Row("8\"",     8,   8,   "", "", c:300, h:100,  r:112,   b:125, t:9, bolt:"3/4\"", wt:7.3),
                    CatalogHelpers.Row("10\"",   10,  10,   "", "", c:355, h:126,  r:140,   b:150, t:9, bolt:"3/4\"", wt:10.4),
                    CatalogHelpers.Row("12\"",   12,  12,   "", "", c:405, h:152,  r:165,   b:150, t:9, bolt:"3/4\"", wt:11.8),
                    CatalogHelpers.Row("14\"",   14,  14,   "", "", c:445, h:168,  r:180,   b:150, t:9, bolt:"1\"",   wt:13.4),
                    CatalogHelpers.Row("16\"",   16,  16,   "", "", c:495, h:193,  r:205.5, b:150, t:9, bolt:"1\"",   wt:14.9)
                }
            });

            // Page 143: UBT - U-Bolt
            list.Add(new SupportStandardDef
            {
                Code = "UBT",
                Description = "U-BOLT",
                SheetPage = 143,
                Category = SupportCategory.ClampAndHardware,
                Archetype = GeometryArchetype.UBoltHardware,
                PipeSizeRange = "1/2\" ~ 24\"",
                MaterialSummary = "CS (A36-GALV / A307 GR.B)",
                CodingTemplate = "UBT-{Size}-{Area}-{Serial}",
                Dimensions = new List<SupportDimensionRow>
                {
                    CatalogHelpers.Row("1/2\"",   0.5,  0.5,  "", "", r:14.0,  c:36,  l:45,  s:45,  d:6.35,  bolt:"1/4\"",   wt:0.1),
                    CatalogHelpers.Row("3/4\"",   0.75, 0.75, "", "", r:16.0,  c:40,  l:50,  s:50,  d:6.35,  bolt:"1/4\"",   wt:0.1),
                    CatalogHelpers.Row("1\"",     1,    1,    "", "", r:18.5,  c:45,  l:55,  s:50,  d:6.35,  bolt:"1/4\"",   wt:0.1),
                    CatalogHelpers.Row("1-1/2\"", 1.5,  1.5,  "", "", r:25.0,  c:60,  l:60,  s:50,  d:9.53,  bolt:"3/8\"",   wt:0.2),
                    CatalogHelpers.Row("2\"",     2,    2,    "", "", r:32.5,  c:75,  l:65,  s:50,  d:9.53,  bolt:"3/8\"",   wt:0.2),
                    CatalogHelpers.Row("2-1/2\"", 2.5,  2.5,  "", "", r:39.0,  c:90,  l:75,  s:55,  d:12.7,  bolt:"1/2\"",   wt:0.4),
                    CatalogHelpers.Row("3\"",     3,    3,    "", "", r:46.5,  c:105, l:85,  s:55,  d:12.7,  bolt:"1/2\"",   wt:0.4),
                    CatalogHelpers.Row("4\"",     4,    4,    "", "", r:59.5,  c:135, l:100, s:60,  d:15.88, bolt:"5/8\"",   wt:0.5),
                    CatalogHelpers.Row("5\"",     5,    5,    "", "", r:72.0,  c:160, l:120, s:70,  d:15.88, bolt:"5/8\"",   wt:0.95),
                    CatalogHelpers.Row("6\"",     6,    6,    "", "", r:87.0,  c:190, l:130, s:70,  d:15.88, bolt:"5/8\"",   wt:1.0),
                    CatalogHelpers.Row("8\"",     8,    8,    "", "", r:112.5, c:245, l:165, s:80,  d:19.05, bolt:"3/4\"",   wt:2.1),
                    CatalogHelpers.Row("10\"",   10,   10,    "", "", r:140.0, c:300, l:195, s:90,  d:19.05, bolt:"3/4\"",   wt:2.4),
                    CatalogHelpers.Row("12\"",   12,   12,    "", "", r:165.5, c:355, l:240, s:120, d:25.4,  bolt:"1\"",     wt:4.3),
                    CatalogHelpers.Row("14\"",   14,   14,    "", "", r:183.0, c:390, l:260, s:120, d:25.4,  bolt:"1\"",     wt:4.7),
                    CatalogHelpers.Row("16\"",   16,   16,    "", "", r:208.0, c:440, l:280, s:120, d:25.4,  bolt:"1\"",     wt:5.1),
                    CatalogHelpers.Row("18\"",   18,   18,    "", "", r:235.5, c:495, l:310, s:120, d:25.4,  bolt:"1\"",     wt:5.6),
                    CatalogHelpers.Row("20\"",   20,   20,    "", "", r:257.5, c:545, l:330, s:140, d:31.75, bolt:"1-1/4\"", wt:9.6),
                    CatalogHelpers.Row("24\"",   24,   24,    "", "", r:310.0, c:650, l:390, s:140, d:31.75, bolt:"1-1/4\"", wt:11.1)
                }
            });
        }

        private static void AddSpringSupport(List<SupportStandardDef> list, string code, string desc, int page, string range, bool withColumn)
        {
            list.Add(new SupportStandardDef
            {
                Code = code,
                Description = desc,
                SheetPage = page,
                Category = SupportCategory.Spring,
                Archetype = GeometryArchetype.SpringSupport,
                PipeSizeRange = range,
                MaterialSummary = "CS & SS (Spring Can + Cradle/Shoe/Trunnion)",
                CodingTemplate = code + "{SubType}-{Size}-{Matl}-{Area}-{Serial}",
                SubTypes = new[] { "A", "B", "C", "D", "E" },
                DefaultSubType = "C",
                UsesSubType = true,
                UsesMaterialCode = true,
                UsesHeightH = true,
                HasBasePlate = true,
                IsTwoPieceTrunnion = withColumn,
                DefaultH = 500,
                MaxH = 1500,
                Dimensions = CatalogHelpers.StandardTrunnionTable(false, withColumn, true)
            });
        }
    }
}
