using System.Collections.Generic;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Data
{
    internal static class CatalogHelpers
    {
        public static SupportDimensionRow Row(string size, double minIn, double maxIn, string member = "", string trunnion = "",
            double a = 0, double b = 0, double c = 0, double d = 0, double e = 0, double f = 0,
            double h = 0, double l = 0, double r = 0, double s = 0, double t = 0, double t1 = 0, double t2 = 0,
            double dh = 0, string bolt = "", double w = 0, double p = 0, double fm = 0, double wt = 0,
            string secMember = "", string colSize = "", double maxH = 0, double maxA = 0, string remarks = "")
        {
            return new SupportDimensionRow
            {
                PipeSize = size,
                MinSizeInch = minIn,
                MaxSizeInch = maxIn,
                MemberSize = member,
                SecondaryMember = secMember,
                TrunnionSize = trunnion,
                ColumnSize = colSize,
                BoltSize = bolt,
                A = a, B = b, C = c, D = d, E = e, F = f,
                H = h, L = l, R = r, S = s, T = t, T1 = t1, T2 = t2,
                HoleDia = dh,
                AllowLoadW = w, AllowLoadP = p, AllowLoadF = fm,
                WeightKg = wt,
                MaxHeightMm = maxH, MaxSpanMm = maxA,
                Remarks = remarks
            };
        }

        /// <summary>Standard trunnion base plate & pipe table shared across AF31, AS31, DF31, DF33, DF35, GF31, GF33, GS35, GS36, RF31..RF37, RS31, RS32.</summary>
        public static List<SupportDimensionRow> StandardTrunnionTable(bool includeUpTo42, bool twoPiece, bool restingBolts)
        {
            var rows = new List<SupportDimensionRow>
            {
                Row("1-1/2\"", 1.5, 1.5, "", "1\"",     a:140, b:90,  t:6,  t1:6,  t2:6,  dh: restingBolts ? 13.5 : 20, bolt: restingBolts ? "3/8\"" : "1/2\"", colSize: twoPiece ? "1\"" : "",     maxH:1200),
                Row("2\"",     2,   2,   "", "1-1/2\"", a:140, b:90,  t:6,  t1:6,  t2:6,  dh: restingBolts ? 13.5 : 20, bolt: restingBolts ? "3/8\"" : "1/2\"", colSize: twoPiece ? "1-1/2\"" : "", maxH:1200),
                Row("3\"",     3,   3,   "", "2\"",     a:140, b:90,  t:6,  t1:6,  t2:6,  dh: restingBolts ? 13.5 : 20, bolt: restingBolts ? "3/8\"" : "1/2\"", colSize: twoPiece ? "2\"" : "",     maxH:1200),
                Row("4\"",     4,   4,   "", "2\"",     a:140, b:90,  t:6,  t1:6,  t2:6,  dh: restingBolts ? 13.5 : 20, bolt: restingBolts ? "3/8\"" : "1/2\"", colSize: twoPiece ? "2\"" : "",     maxH:1200),
                Row("6\"",     6,   6,   "", "4\"",     a:160, b:120, t:9,  t1:9,  t2:9,  dh: restingBolts ? 13.5 : 26, bolt: restingBolts ? "3/8\"" : "5/8\"", colSize: twoPiece ? "4\"" : "",     maxH:1200),
                Row("8\"",     8,   8,   "", "4\"",     a:160, b:120, t:9,  t1:9,  t2:9,  dh: restingBolts ? 13.5 : 26, bolt: restingBolts ? "3/8\"" : "5/8\"", colSize: twoPiece ? "4\"" : "",     maxH:1200),
                Row("10\"",   10,  10,   "", "6\"",     a:210, b:160, t:12, t1:12, t2:12, dh: restingBolts ? 17.5 : 31, bolt: restingBolts ? "1/2\"" : "3/4\"", colSize: twoPiece ? "6\"" : "",     maxH:1200),
                Row("12\"",   12,  12,   "", "8\"",     a:260, b:200, t:12, t1:12, t2:12, dh: restingBolts ? 17.5 : 31, bolt: restingBolts ? "1/2\"" : "3/4\"", colSize: twoPiece ? "8\"" : "",     maxH:1200),
                Row("14\"",   14,  14,   "", "8\"",     a:260, b:200, t:12, t1:12, t2:12, dh: restingBolts ? 17.5 : 31, bolt: restingBolts ? "1/2\"" : "3/4\"", colSize: twoPiece ? "8\"" : "",     maxH:1200),
                Row("16\"",   16,  16,   "", "10\"",    a:320, b:250, t:16, t1:16, t2:16, dh: restingBolts ? 17.5 : 31, bolt: restingBolts ? "5/8\"" : "3/4\"", colSize: twoPiece ? "10\"" : "",    maxH:1200),
                Row("18\"",   18,  18,   "", "10\"",    a:320, b:250, t:16, t1:16, t2:16, dh: restingBolts ? 17.5 : 31, bolt: restingBolts ? "5/8\"" : "3/4\"", colSize: twoPiece ? "10\"" : "",    maxH:1200),
                Row("20\"",   20,  20,   "", "12\"",    a:350, b:280, t:16, t1:16, t2:16, dh: restingBolts ? 17.5 : 31, bolt: restingBolts ? "5/8\"" : "3/4\"", colSize: twoPiece ? "12\"" : "",    maxH:1200),
                Row("24\"",   24,  24,   "", "12\"",    a:350, b:280, t:16, t1:16, t2:16, dh: restingBolts ? 17.5 : 31, bolt: restingBolts ? "5/8\"" : "3/4\"", colSize: twoPiece ? "12\"" : "",    maxH:1200)
            };
            if (includeUpTo42)
            {
                rows.Add(Row("26\"", 26, 26, "", "14\"", a:400, b:320, t:16, t1:16, t2:16, colSize: twoPiece ? "14\"" : "", maxH:1200));
                rows.Add(Row("28\"", 28, 28, "", "14\"", a:400, b:320, t:16, t1:16, t2:16, colSize: twoPiece ? "14\"" : "", maxH:1200));
                rows.Add(Row("30\"", 30, 30, "", "16\"", a:450, b:360, t:16, t1:16, t2:16, colSize: twoPiece ? "16\"" : "", maxH:1200));
                rows.Add(Row("32\"", 32, 32, "", "16\"", a:450, b:360, t:16, t1:16, t2:16, colSize: twoPiece ? "16\"" : "", maxH:1200));
                rows.Add(Row("34\"", 34, 34, "", "18\"", a:500, b:400, t:22, t1:22, t2:22, colSize: twoPiece ? "18\"" : "", maxH:1200));
                rows.Add(Row("36\"", 36, 36, "", "18\"", a:500, b:400, t:22, t1:22, t2:22, colSize: twoPiece ? "18\"" : "", maxH:1200));
                rows.Add(Row("40\"", 40, 40, "", "20\"", a:550, b:440, t:22, t1:22, t2:22, colSize: twoPiece ? "20\"" : "", maxH:1200));
                rows.Add(Row("42\"", 42, 42, "", "20\"", a:550, b:440, t:22, t1:22, t2:22, colSize: twoPiece ? "20\"" : "", maxH:1200));
            }
            return rows;
        }

        /// <summary>Anchor/Resting Shoe table (AS1, AS3) exact values from Pages 28 & 29.</summary>
        public static List<SupportDimensionRow> AnchorShoeTable()
        {
            return new List<SupportDimensionRow>
            {
                Row("1\"~2\"",  1,  2,  "", "", a:0,   b:100, e:0,   r:31,  h:100, l:300, t:9),
                Row("2-1/2\"", 2.5,2.5,"", "", a:0,   b:100, e:0,   r:37,  h:100, l:300, t:9),
                Row("3\"",     3,  3,  "", "", a:0,   b:150, e:0,   r:45,  h:100, l:300, t:9),
                Row("4\"",     4,  4,  "", "", a:0,   b:150, e:0,   r:58,  h:100, l:300, t:9),
                Row("5\"",     5,  5,  "", "", a:0,   b:150, e:0,   r:71,  h:100, l:300, t:9),
                Row("6\"",     6,  6,  "", "", a:0,   b:150, e:0,   r:85,  h:100, l:300, t:9),
                Row("8\"",     8,  8,  "", "", a:0,   b:150, e:0,   r:110, h:100, l:300, t:9),
                Row("10\"",   10, 10,  "", "", a:0,   b:150, e:0,   r:137, h:100, l:300, t:9),
                Row("12\"",   12, 12,  "", "", a:0,   b:200, e:0,   r:162, h:100, l:300, t:9),
                Row("14\"",   14, 14,  "", "", a:0,   b:200, e:0,   r:178, h:100, l:300, t:9),
                Row("16\"",   16, 16,  "", "", a:0,   b:200, e:0,   r:204, h:100, l:300, t:9),
                Row("18\"",   18, 18,  "", "", a:0,   b:300, e:0,   r:229, h:100, l:300, t:12),
                Row("20\"",   20, 20,  "", "", a:0,   b:300, e:0,   r:254, h:100, l:300, t:12),
                Row("22\"",   22, 22,  "", "", a:0,   b:300, e:0,   r:280, h:100, l:300, t:12),
                Row("24\"",   24, 24,  "", "", a:0,   b:400, e:0,   r:305, h:100, l:300, t:12),
                Row("26\"",   26, 26,  "C10","", a:200, b:500, e:450, r:330, h:150, l:400, t:12),
                Row("28\"",   28, 28,  "C10","", a:215, b:530, e:450, r:356, h:150, l:400, t:12),
                Row("30\"",   30, 30,  "C10","", a:240, b:580, e:450, r:381, h:150, l:400, t:12),
                Row("32\"",   32, 32,  "C10","", a:255, b:610, e:450, r:407, h:150, l:400, t:12),
                Row("34\"",   34, 34,  "C10","", a:280, b:660, e:450, r:432, h:150, l:400, t:12),
                Row("36\"",   36, 36,  "C10","", a:295, b:690, e:450, r:458, h:150, l:400, t:12),
                Row("40\"",   40, 40,  "C10","", a:330, b:760, e:500, r:508, h:150, l:400, t:12),
                Row("42\"",   42, 42,  "C10","", a:355, b:810, e:500, r:534, h:150, l:400, t:12)
            };
        }

        /// <summary>Standard multi-pipe steel frame member table (RC5/RC8/RF5/RS9/RS11/RS12/RS14/RS17/RS19/RS22/RS23).</summary>
        public static List<SupportDimensionRow> MultiPipeFrameTable()
        {
            return new List<SupportDimensionRow>
            {
                Row("1\"~2\"",  1,  2,  "A5",  "", maxH:1500, maxA:1000, w:340),
                Row("3\"",      3,  3,  "A6",  "", maxH:1500, maxA:1500, w:400),
                Row("4\"",      4,  4,  "A7",  "", maxH:1500, maxA:2000, w:630),
                Row("6\"",      6,  6,  "C10", "", maxH:1500, maxA:2000, w:1100),
                Row("8\"",      8,  8,  "C12", "", maxH:1500, maxA:2000, w:1300),
                Row("10\"",    10, 10,  "C15", "", maxH:1500, maxA:2000, w:2100),
                Row("12\"",    12, 12,  "C15", "", maxH:1500, maxA:2000, w:2200),
                Row("14\"",    14, 14,  "H12", "", maxH:1500, maxA:2000, w:3700),
                Row("16\"",    16, 16,  "H12", "", maxH:1500, maxA:2000, w:4600),
                Row("18\"",    18, 18,  "H12", "", maxH:1500, maxA:2000, w:4600),
                Row("20\"",    20, 20,  "H15", "", maxH:1500, maxA:2000, w:5800),
                Row("24\"",    24, 24,  "H15", "", maxH:1500, maxA:3000, w:7500),
                Row("26\"~30\"",26,30,  "H15", "", maxH:1500, maxA:3000, w:5500),
                Row("32\"~48\"",32,48,  "H20", "", maxH:1500, maxA:3000, w:6500)
            };
        }

        /// <summary>Cantilever bracket table (RC1, RS1, RS3).</summary>
        public static List<SupportDimensionRow> CantileverSmallTable()
        {
            return new List<SupportDimensionRow>
            {
                Row("3/4\"",   0.75, 0.75, "A5",  "", maxA:1000, w:80),
                Row("1\"",     1,    1,    "A5",  "", maxA:1000, w:80),
                Row("1-1/2\"", 1.5,  1.5,  "A5",  "", maxA:1000, w:80),
                Row("2\"",     2,    2,    "A6",  "", maxA:1000, w:150),
                Row("3\"",     3,    3,    "A7",  "", maxA:1000, w:280),
                Row("4\"",     4,    4,    "A10", "", maxA:1000, w:560),
                Row("6\"",     6,    6,    "C10", "", maxA:1000, w:880),
                Row("8\"",     8,    8,    "C12", "", maxA:1000, w:1600)
            };
        }

        /// <summary>Knee-braced cantilever table (RC3, RS5, RS7).</summary>
        public static List<SupportDimensionRow> KneeBracedTable()
        {
            return new List<SupportDimensionRow>
            {
                Row("3/4\"~1-1/2\"", 0.75, 1.5, "A6",  "", maxA:1500, w:200),
                Row("2\"~3\"",       2,    3,   "A7",  "", maxA:1500, w:400),
                Row("4\"",           4,    4,   "C10", "", maxA:1500, w:500),
                Row("6\"~8\"",       6,    8,   "C12", "", maxA:1500, w:950),
                Row("10\"~12\"",    10,   12,   "C15", "", maxA:1500, w:1700),
                Row("14\"~18\"",    14,   18,   "H12", "", maxA:1500, w:2800),
                Row("20\"~24\"",    20,   24,   "H15", "", maxA:1500, w:5700)
            };
        }

        /// <summary>Small vertical L/T bracket table (RC11, RC14, RS18, RS24..RS30).</summary>
        public static List<SupportDimensionRow> SmallLBracketTable()
        {
            return new List<SupportDimensionRow>
            {
                Row("3/4\"~1\"",   0.75, 1,   "A5",  "", maxH:1500, maxA:600,  w:100),
                Row("1-1/2\"~2\"", 1.5,  2,   "A6",  "", maxH:1500, maxA:600,  w:200),
                Row("3\"~4\"",     3,    4,   "A7",  "", maxH:1500, maxA:600,  w:230),
                Row("6\"~8\"",     6,    8,   "C10", "", maxH:1500, maxA:1000, w:300),
                Row("10\"~12\"",  10,   12,   "C15", "", maxH:1500, maxA:1000, w:750),
                Row("14\"~16\"",  14,   16,   "H12", "", maxH:1500, maxA:1000, w:1500),
                Row("18\"~20\"",  18,   20,   "H15", "", maxH:1500, maxA:1000, w:1500),
                Row("24\"",       24,   24,   "H20", "", maxH:1500, maxA:1000, w:1800)
            };
        }
    }
}
