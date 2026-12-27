using System;
using System.Collections.Generic;

namespace VfrPipeSupport.Core.Data
{
    public enum ProfileShape
    {
        Angle,
        Channel,
        HBeam
    }

    public class StructuralProfileSpec
    {
        public string Symbol { get; set; }
        public ProfileShape Shape { get; set; }
        public string Designation { get; set; }
        public double DepthMm { get; set; }       // H / leg A
        public double WidthMm { get; set; }       // B / leg B
        public double WebThkMm { get; set; }      // t1
        public double FlangeThkMm { get; set; }   // t2
        public double UnitWeightKgPerM { get; set; }

        public StructuralProfileSpec(string symbol, ProfileShape shape, string designation, double depth, double width, double webThk, double flangeThk, double unitWeightKgPerM)
        {
            Symbol = symbol;
            Shape = shape;
            Designation = designation;
            DepthMm = depth;
            WidthMm = width;
            WebThkMm = webThk;
            FlangeThkMm = flangeThk;
            UnitWeightKgPerM = unitWeightKgPerM;
        }
    }

    /// <summary>
    /// Exact Structural Member Size Table from Page 3 (General Note #6) of P0206-000000-VFR-DRW-PD-001,
    /// with JIS/DIN unit weights (kg/m) and real 2D cross-section polygon generator for 3D extrusion.
    /// </summary>
    public static class StructuralProfileTable
    {
        private static readonly Dictionary<string, StructuralProfileSpec> _profiles =
            new Dictionary<string, StructuralProfileSpec>(StringComparer.OrdinalIgnoreCase);

        static StructuralProfileTable()
        {
            // ANGLE (Equal Angles - JIS G 3192 / DIN 1028)
            Add("A3",  ProfileShape.Angle,   "L 30 x 30 x 3",        30,  30, 3.0,  3.0,  1.36);
            Add("A5",  ProfileShape.Angle,   "L 50 x 50 x 6",        50,  50, 6.0,  6.0,  4.43);
            Add("A6",  ProfileShape.Angle,   "L 65 x 65 x 6",        65,  65, 6.0,  6.0,  5.91);
            Add("A7",  ProfileShape.Angle,   "L 75 x 75 x 9",        75,  75, 9.0,  9.0,  9.96);
            Add("A9",  ProfileShape.Angle,   "L 90 x 90 x 10",       90,  90, 10.0, 10.0, 13.30);
            Add("A10", ProfileShape.Angle,   "L 100 x 100 x 10",    100, 100, 10.0, 10.0, 14.90);
            Add("A13", ProfileShape.Angle,   "L 130 x 130 x 12",    130, 130, 12.0, 12.0, 23.40);
            Add("A15", ProfileShape.Angle,   "L 150 x 150 x 15",    150, 150, 15.0, 15.0, 33.60);
            Add("A17", ProfileShape.Angle,   "L 175 x 175 x 15",    175, 175, 15.0, 15.0, 39.40);
            Add("A20", ProfileShape.Angle,   "L 200 x 200 x 20",    200, 200, 20.0, 20.0, 59.70);
            Add("A25", ProfileShape.Angle,   "L 250 x 250 x 25",    250, 250, 25.0, 25.0, 93.70);

            // CHANNEL (JIS G 3192)
            Add("C10", ProfileShape.Channel, "C 100 x 50 x 5 x 7.5",  100, 50, 5.0,  7.5,  9.36);
            Add("C12", ProfileShape.Channel, "C 125 x 65 x 6 x 8",    125, 65, 6.0,  8.0, 13.40);
            Add("C15", ProfileShape.Channel, "C 150 x 75 x 6.5 x 10", 150, 75, 6.5, 10.0, 18.60);
            Add("C20", ProfileShape.Channel, "C 200 x 90 x 8 x 13.5", 200, 90, 8.0, 13.5, 30.30);
            Add("C25", ProfileShape.Channel, "C 250 x 90 x 9 x 13",   250, 90, 9.0, 13.0, 34.60);
            Add("C30", ProfileShape.Channel, "C 300 x 90 x 9 x 13",   300, 90, 9.0, 13.0, 38.10);

            // H-BEAM (JIS G 3192 Wide Flange)
            Add("H10", ProfileShape.HBeam,   "H 100 x 100 x 6 x 8",   100, 100, 6.0,  8.0, 17.20);
            Add("H12", ProfileShape.HBeam,   "H 125 x 125 x 6.5 x 9", 125, 125, 6.5,  9.0, 23.80);
            Add("H15", ProfileShape.HBeam,   "H 150 x 150 x 7 x 10",  150, 150, 7.0, 10.0, 31.50);
            Add("H17", ProfileShape.HBeam,   "H 175 x 175 x 7.5 x 11",175, 175, 7.5, 11.0, 40.20);
            Add("H20", ProfileShape.HBeam,   "H 200 x 200 x 8 x 12",  200, 200, 8.0, 12.0, 49.90);
            Add("H25", ProfileShape.HBeam,   "H 250 x 250 x 9 x 14",  250, 250, 9.0, 14.0, 72.40);
            Add("H30", ProfileShape.HBeam,   "H 300 x 200 x 9 x 14",  300, 200, 9.0, 14.0, 65.40);
        }

        private static void Add(string sym, ProfileShape shape, string des, double h, double b, double tw, double tf, double kgPerM)
        {
            _profiles[sym] = new StructuralProfileSpec(sym, shape, des, h, b, tw, tf, kgPerM);
        }

        /// <summary>
        /// Generates exact 2D cross-section polygon vertices (X=width u, Y=depth v) in millimeters,
        /// centered around (0, 0) in counter-clockwise order:
        /// - Angle   : 6 vertices (L-shape: bottom horizontal leg + left vertical leg)
        /// - Channel : 8 vertices (U-shape: left vertical web + top & bottom horizontal flanges)
        /// - H-Beam  : 12 vertices (Wide-flange I/H-shape)
        /// Shared by PDMS/E3D (NEW EXTR/LOOP/VERT) and Revit (GeometryCreationUtilities.CreateExtrusionGeometry).
        /// </summary>
        public static List<double[]> GetProfile2DVerticesMm(StructuralProfileSpec prof)
        {
            if (prof == null) prof = _profiles["A5"];
            double hh = prof.DepthMm * 0.5;
            double hb = prof.WidthMm * 0.5;
            double tw = Math.Max(2.0, Math.Min(prof.WebThkMm, prof.WidthMm * 0.45));
            double tf = Math.Max(2.0, Math.Min(prof.FlangeThkMm, prof.DepthMm * 0.45));

            var pts = new List<double[]>();
            if (prof.Shape == ProfileShape.Angle)
            {
                // Real 6-vertex L-Angle
                pts.Add(new[] { -hb,      -hh });
                pts.Add(new[] {  hb,      -hh });
                pts.Add(new[] {  hb,      -hh + tf });
                pts.Add(new[] { -hb + tw, -hh + tf });
                pts.Add(new[] { -hb + tw,  hh });
                pts.Add(new[] { -hb,       hh });
            }
            else if (prof.Shape == ProfileShape.Channel)
            {
                // Real 8-vertex U-Channel
                pts.Add(new[] { -hb,      -hh });
                pts.Add(new[] {  hb,      -hh });
                pts.Add(new[] {  hb,      -hh + tf });
                pts.Add(new[] { -hb + tw, -hh + tf });
                pts.Add(new[] { -hb + tw,  hh - tf });
                pts.Add(new[] {  hb,       hh - tf });
                pts.Add(new[] {  hb,       hh });
                pts.Add(new[] { -hb,       hh });
            }
            else
            {
                // Real 12-vertex H-Beam / Wide Flange
                double htw = tw * 0.5;
                pts.Add(new[] { -hb,  -hh });
                pts.Add(new[] {  hb,  -hh });
                pts.Add(new[] {  hb,  -hh + tf });
                pts.Add(new[] {  htw, -hh + tf });
                pts.Add(new[] {  htw,  hh - tf });
                pts.Add(new[] {  hb,   hh - tf });
                pts.Add(new[] {  hb,   hh });
                pts.Add(new[] { -hb,   hh });
                pts.Add(new[] { -hb,   hh - tf });
                pts.Add(new[] { -htw,  hh - tf });
                pts.Add(new[] { -htw, -hh + tf });
                pts.Add(new[] { -hb,  -hh + tf });
            }
            return pts;
        }

        public static StructuralProfileSpec Get(string symbol)
        {
            if (string.IsNullOrEmpty(symbol)) return _profiles["A5"];
            string clean = symbol.Trim().ToUpperInvariant();
            if (clean.StartsWith("2*")) clean = clean.Substring(2).Trim();
            if (_profiles.ContainsKey(clean)) return _profiles[clean];
            return _profiles["A5"];
        }

        public static ICollection<StructuralProfileSpec> All
        {
            get { return _profiles.Values; }
        }
    }
}
