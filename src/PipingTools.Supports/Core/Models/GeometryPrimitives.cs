using System;
using System.Collections.Generic;
using System.Globalization;

namespace VfrPipeSupport.Core.Models
{
    public struct Vector3D
    {
        public double X; // East (mm)
        public double Y; // North (mm)
        public double Z; // Up (mm)

        public Vector3D(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double Length
        {
            get { return Math.Sqrt(X * X + Y * Y + Z * Z); }
        }

        public Vector3D Normalize()
        {
            double len = Length;
            if (len < 1e-9) return new Vector3D(1, 0, 0);
            return new Vector3D(X / len, Y / len, Z / len);
        }

        public static Vector3D operator +(Vector3D a, Vector3D b)
        {
            return new Vector3D(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        }

        public static Vector3D operator -(Vector3D a, Vector3D b)
        {
            return new Vector3D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        public static Vector3D operator *(Vector3D a, double s)
        {
            return new Vector3D(a.X * s, a.Y * s, a.Z * s);
        }

        public static double Dot(Vector3D a, Vector3D b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        public static Vector3D Cross(Vector3D a, Vector3D b)
        {
            return new Vector3D(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        public string ToPdmsPosition()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "E {0:0.##}mm N {1:0.##}mm U {2:0.##}mm", X, Y, Z);
        }

        /// <summary>
        /// Formats this 3D unit vector using exact native AVEVA PDMS / E3D bearing-elevation direction syntax
        /// (e.g. "U", "D", "E", "N", "E 76.461 N", "E 13.539 S", "E 45 N 30 U").
        /// AVEVA PDMS interprets numbers between cardinal letters strictly as DEGREES (0..90), never unit vector components!
        /// </summary>
        public string ToPdmsDirection()
        {
            Vector3D n = Normalize();
            const double eps = 1e-4;
            double horiz = Math.Sqrt(n.X * n.X + n.Y * n.Y);

            if (horiz < eps)
                return n.Z >= 0.0 ? "U" : "D";

            string horizStr;
            double absX = Math.Abs(n.X);
            double absY = Math.Abs(n.Y);
            string ew = n.X >= 0.0 ? "E" : "W";
            string ns = n.Y >= 0.0 ? "N" : "S";

            if (absY < eps)
            {
                horizStr = ew;
            }
            else if (absX < eps)
            {
                horizStr = ns;
            }
            else
            {
                double azDeg = Math.Atan2(absY, absX) * 180.0 / Math.PI;
                if (azDeg < 0.005) horizStr = ew;
                else if (azDeg > 89.995) horizStr = ns;
                else horizStr = string.Format(CultureInfo.InvariantCulture, "{0} {1:0.###} {2}", ew, azDeg, ns);
            }

            if (Math.Abs(n.Z) < eps)
                return horizStr;

            double elDeg = Math.Atan2(Math.Abs(n.Z), horiz) * 180.0 / Math.PI;
            string ud = n.Z >= 0.0 ? "U" : "D";
            if (elDeg < 0.005) return horizStr;
            if (elDeg > 89.995) return ud;

            return string.Format(CultureInfo.InvariantCulture, "{0} {1:0.###} {2}", horizStr, elDeg, ud);
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:0.#}, {1:0.#}, {2:0.#})", X, Y, Z);
        }
    }

    /// <summary>
    /// Local right-handed orthonormal frame anchored at the support reference point.
    /// Plumb frame: X = horizontal pipe plan axis (rotated by user Orientation), Z = World Up, Y = Z x X.
    /// PipeAlignedFrame: follows exact 3D pipe centerline including slope angle for pipe-hugging hardware.
    /// </summary>
    public class CoordinateFrame
    {
        public Vector3D Origin { get; private set; }
        public Vector3D AxisX { get; private set; }
        public Vector3D AxisY { get; private set; }
        public Vector3D AxisZ { get; private set; }

        /// <summary>
        /// Frame aligned to the true 3D pipe centerline (preserves pipe slope AND plan azimuth).
        /// For horizontal/vertical pipes this equals the plumb frame.
        /// </summary>
        public CoordinateFrame PipeAlignedFrame { get; private set; }

        public CoordinateFrame(Vector3D origin, Vector3D axisX, Vector3D axisY, Vector3D axisZ)
        {
            Origin = origin;
            AxisX = axisX.Normalize();
            AxisY = axisY.Normalize();
            AxisZ = axisZ.Normalize();
            PipeAlignedFrame = this;
        }

        public static CoordinateFrame FromPipe(PipeContext pipe, double rotationDeg)
        {
            Vector3D worldUp = new Vector3D(0, 0, 1);
            Vector3D axisX;
            Vector3D axisZ = worldUp;
            Vector3D pipeDir = (pipe != null && pipe.Direction.Length > 1e-6)
                ? pipe.Direction.Normalize()
                : new Vector3D(1, 0, 0);

            if (pipe != null && pipe.IsVertical)
            {
                // Orientation measured clockwise from Plant North (0=N, 90=E, 180=S, 270=W) per TR1/TR2 sheets
                double rad = rotationDeg * Math.PI / 180.0;
                axisX = new Vector3D(Math.Sin(rad), Math.Cos(rad), 0).Normalize();
                Vector3D axisYv = Vector3D.Cross(axisZ, axisX).Normalize();
                return new CoordinateFrame(pipe.Position, axisX, axisYv, axisZ);
            }

            // Horizontal projection of pipe direction (exact plan azimuth)
            Vector3D horiz = new Vector3D(pipeDir.X, pipeDir.Y, 0);
            if (horiz.Length < 1e-6) horiz = new Vector3D(1, 0, 0);
            horiz = horiz.Normalize();

            double rotRad = rotationDeg * Math.PI / 180.0;
            double cosR = Math.Cos(rotRad);
            double sinR = Math.Sin(rotRad);

            if (Math.Abs(rotationDeg) > 1e-6)
            {
                // Clockwise rotation around World Up (matching Plant North -> East convention)
                axisX = new Vector3D(horiz.X * cosR + horiz.Y * sinR, -horiz.X * sinR + horiz.Y * cosR, 0).Normalize();
            }
            else
            {
                axisX = horiz;
            }

            Vector3D axisY = Vector3D.Cross(axisZ, axisX).Normalize();
            Vector3D origin = pipe != null ? pipe.Position : new Vector3D(0, 0, 3000);
            var plumbFrame = new CoordinateFrame(origin, axisX, axisY, axisZ);

            // Build true 3D sloped pipe frame when pipe has non-zero slope
            if (Math.Abs(pipeDir.Z) > 0.0087)
            {
                Vector3D slopedX = Math.Abs(rotationDeg) > 1e-6
                    ? new Vector3D(pipeDir.X * cosR + pipeDir.Y * sinR, -pipeDir.X * sinR + pipeDir.Y * cosR, pipeDir.Z).Normalize()
                    : pipeDir;
                Vector3D slopedY = Vector3D.Cross(worldUp, slopedX).Normalize();
                if (slopedY.Length < 1e-6) slopedY = axisY;
                Vector3D slopedZ = Vector3D.Cross(slopedX, slopedY).Normalize();
                plumbFrame.PipeAlignedFrame = new CoordinateFrame(origin, slopedX, slopedY, slopedZ);
            }

            return plumbFrame;
        }

        public Vector3D ToWorldPoint(double lx, double ly, double lz)
        {
            return Origin + (AxisX * lx) + (AxisY * ly) + (AxisZ * lz);
        }

        public Vector3D ToWorldVector(double lx, double ly, double lz)
        {
            return ((AxisX * lx) + (AxisY * ly) + (AxisZ * lz)).Normalize();
        }
    }

    public abstract class SupportElement3D
    {
        public string Role { get; set; }
        public string Description { get; set; }
    }

    /// <summary>
    /// Structural section member (PDMS SCTN / real 3D EXTR / E3D GENSEC or SCTN).
    /// </summary>
    public class SectionMember3D : SupportElement3D
    {
        public string MemberSymbol { get; set; } // A5, A7, C10, C15, H12, H20, etc.
        public Vector3D StartPoint { get; set; }
        public Vector3D EndPoint { get; set; }
        public Vector3D ReferenceAxis { get; set; } // Pipe horizontal AxisX so vertical members rotate with pipe azimuth!
        public double BetaAngle { get; set; }
        public string Justification { get; set; } // NA, TOS, BOS, etc.

        /// <summary>Explicit cross-section U axis (set after a free 3D rotation such as Roll about pipe axis).</summary>
        public bool HasProfileUOverride { get; set; }
        public Vector3D ProfileUOverride { get; set; }

        public double LengthMm
        {
            get { return (EndPoint - StartPoint).Length; }
        }

        /// <summary>
        /// Single shared rule for the profile cross-section axes (used by PDMS/E3D, Revit and the 4-View preview).
        /// </summary>
        public void ComputeProfileAxes(out Vector3D extrDir, out Vector3D uAxis, out Vector3D vAxis)
        {
            Vector3D delta = EndPoint - StartPoint;
            extrDir = delta.Normalize();
            if (HasProfileUOverride)
            {
                Vector3D u0 = ProfileUOverride - extrDir * Vector3D.Dot(ProfileUOverride, extrDir);
                if (u0.Length > 1e-6)
                {
                    uAxis = u0.Normalize();
                    vAxis = Vector3D.Cross(extrDir, uAxis).Normalize();
                    return;
                }
            }
            if (Math.Abs(extrDir.Z) > 0.9)
            {
                Vector3D horizRef = new Vector3D(ReferenceAxis.X, ReferenceAxis.Y, 0);
                if (horizRef.Length < 1e-6) horizRef = new Vector3D(1, 0, 0);
                uAxis = horizRef.Normalize();
                vAxis = Vector3D.Cross(extrDir, uAxis).Normalize();
            }
            else
            {
                uAxis = Vector3D.Cross(new Vector3D(0, 0, 1), extrDir).Normalize();
                vAxis = Vector3D.Cross(extrDir, uAxis).Normalize();
            }
            if (Math.Abs(BetaAngle) > 1e-6)
            {
                double rad = BetaAngle * Math.PI / 180.0;
                double c = Math.Cos(rad);
                double s = Math.Sin(rad);
                Vector3D uRot = ((uAxis * c) + (vAxis * s)).Normalize();
                Vector3D vRot = ((vAxis * c) - (uAxis * s)).Normalize();
                uAxis = uRot;
                vAxis = vRot;
            }
        }

        public SectionMember3D()
        {
            MemberSymbol = "A5";
            Justification = "NA";
        }
    }

    /// <summary>
    /// Rigid rotation of a complete support assembly about an arbitrary 3D axis (Rodrigues formula).
    /// </summary>
    public static class SupportTransform
    {
        public static Vector3D RotateVector(Vector3D v, Vector3D k, double c, double s)
        {
            return (v * c) + (Vector3D.Cross(k, v) * s) + (k * (Vector3D.Dot(k, v) * (1.0 - c)));
        }

        public static Vector3D RotatePoint(Vector3D p, Vector3D pivot, Vector3D k, double c, double s)
        {
            return pivot + RotateVector(p - pivot, k, c, s);
        }

        public static void RotateAll(List<SupportElement3D> elems, Vector3D pivot, Vector3D axis, double angleDeg)
        {
            if (elems == null || Math.Abs(angleDeg) < 1e-6 || axis.Length < 1e-9) return;
            Vector3D k = axis.Normalize();
            double rad = angleDeg * Math.PI / 180.0;
            double c = Math.Cos(rad), s = Math.Sin(rad);

            foreach (var e in elems)
            {
                if (e is SectionMember3D)
                {
                    var sec = (SectionMember3D)e;
                    Vector3D dir, u, v;
                    sec.ComputeProfileAxes(out dir, out u, out v);
                    sec.StartPoint = RotatePoint(sec.StartPoint, pivot, k, c, s);
                    sec.EndPoint = RotatePoint(sec.EndPoint, pivot, k, c, s);
                    sec.ReferenceAxis = RotateVector(sec.ReferenceAxis, k, c, s);
                    sec.ProfileUOverride = RotateVector(u, k, c, s).Normalize();
                    sec.HasProfileUOverride = true;
                    sec.BetaAngle = 0;
                }
                else if (e is BoxPrimitive3D)
                {
                    var b = (BoxPrimitive3D)e;
                    b.Center = RotatePoint(b.Center, pivot, k, c, s);
                    b.AxisY = RotateVector(b.AxisY, k, c, s).Normalize();
                    b.AxisZ = RotateVector(b.AxisZ, k, c, s).Normalize();
                }
                else if (e is CylinderPrimitive3D)
                {
                    var cy = (CylinderPrimitive3D)e;
                    cy.Center = RotatePoint(cy.Center, pivot, k, c, s);
                    cy.AxisY = RotateVector(cy.AxisY, k, c, s).Normalize();
                    cy.AxisZ = RotateVector(cy.AxisZ, k, c, s).Normalize();
                }
                else if (e is TorusPrimitive3D)
                {
                    var t = (TorusPrimitive3D)e;
                    t.Center = RotatePoint(t.Center, pivot, k, c, s);
                    t.AxisY = RotateVector(t.AxisY, k, c, s).Normalize();
                    t.AxisZ = RotateVector(t.AxisZ, k, c, s).Normalize();
                }
                else if (e is Extrusion2D3D)
                {
                    var x = (Extrusion2D3D)e;
                    x.Origin = RotatePoint(x.Origin, pivot, k, c, s);
                    x.AxisU = RotateVector(x.AxisU, k, c, s).Normalize();
                    x.AxisV = RotateVector(x.AxisV, k, c, s).Normalize();
                    x.ExtrudeDir = RotateVector(x.ExtrudeDir, k, c, s).Normalize();
                }
            }
        }
    }

    /// <summary>
    /// Rectangular box primitive (plates, webs, flanges, base plates, pads, concrete blocks).
    /// Placed under SUBS in PDMS/E3D for universal database validity.
    /// </summary>
    public class BoxPrimitive3D : SupportElement3D
    {
        public Vector3D Center { get; set; }
        public Vector3D AxisY { get; set; }
        public Vector3D AxisZ { get; set; }
        public double XLen { get; set; }
        public double YLen { get; set; }
        public double ZLen { get; set; }
    }

    /// <summary>
    /// Cylindrical primitive (trunnion pipes, stanchions, bolts, rods, spring cans, round bars).
    /// Set WallThicknessMm > 0 to model hollow steel pipe (cuts real pipe bore in PDMS/E3D & Revit).
    /// </summary>
    public class CylinderPrimitive3D : SupportElement3D
    {
        public Vector3D Center { get; set; }
        public Vector3D AxisY { get; set; }
        public Vector3D AxisZ { get; set; }
        public double Diameter { get; set; }
        public double Height { get; set; }
        public double WallThicknessMm { get; set; }
        public double MtoCutLengthMm { get; set; } // Exact fabrication cut length when > 0 (excludes embed inside run pipe)
        public string PipeNps { get; set; }
    }

    /// <summary>
    /// Circular torus primitive (round-rod U-bolt arches).
    /// </summary>
    public class TorusPrimitive3D : SupportElement3D
    {
        public Vector3D Center { get; set; }
        public Vector3D AxisY { get; set; }
        public Vector3D AxisZ { get; set; }
        public double InnerRadius { get; set; }
        public double OuterRadius { get; set; }
        public double AngleDeg { get; set; }
        public double BandWidthMm { get; set; }
        public bool IsRoundRod { get; set; }
    }

    /// <summary>
    /// Arbitrary closed 2D polygon extruded along ExtrudeDir (= AxisU x AxisV, right-handed).
    /// Used for true engineering shapes: Ω-shaped U-Bands, 2-piece bolted flat-strap pipe clamps,
    /// 120-deg curved reinforcing pads/cradles, contoured shoe webs, triangular stiffener gussets,
    /// J-hook beam clamps, and chamfered lug plates.
    /// Renders natively via PDMS/E3D NEW EXTR / NEW LOOP / NEW VERT and Revit CreateExtrusionGeometry.
    /// </summary>
    public class Extrusion2D3D : SupportElement3D
    {
        public Vector3D Origin { get; set; }
        public Vector3D AxisU { get; set; }
        public Vector3D AxisV { get; set; }
        public Vector3D ExtrudeDir { get; set; }
        public double HeightMm { get; set; }
        public List<double[]> Vertices2D { get; set; }
        public bool IsConcrete { get; set; }
        public string MtoItemCode { get; set; }

        public Extrusion2D3D()
        {
            Vertices2D = new List<double[]>();
        }

        /// <summary>
        /// Exact cross-section polygon area in mm^2 using the shoelace formula.
        /// </summary>
        public double CrossSectionAreaMm2
        {
            get
            {
                if (Vertices2D == null || Vertices2D.Count < 3) return 0.0;
                double sum = 0.0;
                int n = Vertices2D.Count;
                for (int i = 0; i < n; i++)
                {
                    double[] a = Vertices2D[i];
                    double[] b = Vertices2D[(i + 1) % n];
                    sum += a[0] * b[1] - b[0] * a[1];
                }
                return Math.Abs(sum) * 0.5;
            }
        }
    }

    /// <summary>
    /// Reusable 2D engineering cross-section polygon generators (mm) for Extrusion2D3D.
    /// All polygons are simple, closed, non-self-intersecting, and guaranteed edge length >= 2mm.
    /// </summary>
    public static class Contour2DBuilder
    {
        private static int ArcSegments(double radiusMm, double sweepDeg, int minSeg, int maxSeg)
        {
            double arcLen = Math.Max(1.0, radiusMm * Math.Abs(sweepDeg) * Math.PI / 180.0);
            int seg = (int)Math.Floor(arcLen / 4.5);
            return Math.Max(minSeg, Math.Min(maxSeg, seg));
        }

        /// <summary>
        /// True Ω-shaped flat steel U-Band contour (UBD Pg.142 & AS9 Pg.33) in the (Y, Z) pipe cross-section plane:
        /// Left horizontal foot -> 90° bend up -> left vertical tangent leg -> 180° arch over pipe ->
        /// right vertical tangent leg -> 90° bend out -> right horizontal foot.
        /// Bottom of feet sits flush at v = -pipeR (BOP / Top of Beam).
        /// </summary>
        public static List<double[]> MakeUBandContour(double pipeR, double strapThk, double footTotalSpanP)
        {
            double rIn = Math.Max(8.0, pipeR);
            double t = Math.Max(4.0, strapThk);
            double rOut = rIn + t;
            double halfFoot = Math.Max(rOut + 22.0, footTotalSpanP * 0.5);
            double zBase = -rIn; // bottom of U-band feet = BOP = top of existing beam
            int seg = ArcSegments(rIn, 180.0, 8, 16);

            var pts = new List<double[]>();
            // Outer boundary: start at bottom-left of left foot, go clockwise/CCW around outer top arch to bottom-right
            pts.Add(new[] { -halfFoot, zBase });
            pts.Add(new[] { -halfFoot, zBase + t });
            pts.Add(new[] { -rOut, zBase + t });
            // Outer 180-deg arch from left (180 deg) over top (90 deg) to right (0 deg)
            for (int i = 0; i <= seg; i++)
            {
                double ang = Math.PI - (Math.PI * i / seg);
                pts.Add(new[] { rOut * Math.Cos(ang), rOut * Math.Sin(ang) });
            }
            pts.Add(new[] { rOut, zBase + t });
            pts.Add(new[] { halfFoot, zBase + t });
            pts.Add(new[] { halfFoot, zBase });

            // Inner boundary back from right foot bottom -> right inner leg -> inner 180-deg arch -> left inner leg -> left foot bottom
            pts.Add(new[] { rIn, zBase });
            for (int i = 0; i <= seg; i++)
            {
                double ang = (Math.PI * i / seg);
                pts.Add(new[] { rIn * Math.Cos(ang), rIn * Math.Sin(ang) });
            }
            pts.Add(new[] { -rIn, zBase });

            return pts;
        }

        /// <summary>
        /// Half of a 2-piece bolted flat-strap pipe clamp (PC Pg.65, PCH Pg.66, RC Pg.72, RCH Pg.73,
        /// AS21 Pg.34, GS9 Pg.61, S21 Pg.133, S22 Pg.134).
        /// Arch wraps 180° around center (0,0); outward bolted ears extend along +u and -u to +/- halfEarSpan.
        /// Set upperHalf = true for +v half (above center) and false for -v half (below center).
        /// </summary>
        public static List<double[]> MakeSplitClampHalf(double rIn, double strapThk, double halfEarSpan, double halfBoltGap, bool upperHalf)
        {
            double r1 = Math.Max(8.0, rIn);
            double t = Math.Max(4.0, strapThk);
            double r2 = r1 + t;
            double earOuter = Math.Max(r2 + 24.0, halfEarSpan);
            double gap = Math.Max(2.0, halfBoltGap);
            double sign = upperHalf ? 1.0 : -1.0;
            int seg = ArcSegments(r1, 180.0, 8, 16);

            // Start angle slightly above gap so ear blends cleanly into ring
            double sinStart = Math.Min(0.45, gap / r1);
            double startRad = Math.Asin(sinStart);
            double sinOuter = Math.Min(0.45, (gap + t) / r2);
            double startOuterRad = Math.Asin(sinOuter);

            var pts = new List<double[]>();
            // Left ear outer corner -> outer arch -> right ear outer corner
            pts.Add(new[] { -earOuter, sign * gap });
            pts.Add(new[] { -earOuter, sign * (gap + t) });
            for (int i = 0; i <= seg; i++)
            {
                double ang = (Math.PI - startOuterRad) - ((Math.PI - 2.0 * startOuterRad) * i / seg);
                pts.Add(new[] { r2 * Math.Cos(ang), sign * r2 * Math.Sin(ang) });
            }
            pts.Add(new[] { earOuter, sign * (gap + t) });
            pts.Add(new[] { earOuter, sign * gap });
            // Inner arch back from right to left
            for (int i = 0; i <= seg; i++)
            {
                double ang = startRad + ((Math.PI - 2.0 * startRad) * i / seg);
                pts.Add(new[] { r1 * Math.Cos(ang), sign * r1 * Math.Sin(ang) });
            }
            return pts;
        }

        /// <summary>
        /// True curved steel arc shell (120-deg reinforcing pad, PS23/PS24 pad, rubber wrap, spring cradle).
        /// centerAngleDeg: -90 = bottom of pipe, +90 = top of pipe, 0 = +u side.
        /// </summary>
        public static List<double[]> MakeCurvedArcShell(double rIn, double rOut, double sweepDeg, double centerAngleDeg)
        {
            double r1 = Math.Max(6.0, rIn);
            double r2 = Math.Max(r1 + 3.0, rOut);
            double sweep = Math.Min(355.0, Math.Max(15.0, sweepDeg));
            int seg = ArcSegments(r1, sweep, 6, 16);
            double a0 = (centerAngleDeg - sweep * 0.5) * Math.PI / 180.0;
            double a1 = (centerAngleDeg + sweep * 0.5) * Math.PI / 180.0;

            var pts = new List<double[]>();
            for (int i = 0; i <= seg; i++)
            {
                double a = a0 + (a1 - a0) * i / seg;
                pts.Add(new[] { r2 * Math.Cos(a), r2 * Math.Sin(a) });
            }
            for (int i = seg; i >= 0; i--)
            {
                double a = a0 + (a1 - a0) * i / seg;
                pts.Add(new[] { r1 * Math.Cos(a), r1 * Math.Sin(a) });
            }
            return pts;
        }

        /// <summary>
        /// Right-triangle stiffener gusset plate with optional beveled tip (like UBD/AS9 side gussets,
        /// RF9 beveled 30-deg ribs, TR1/TR2 stiffeners, RCH load ribs, RC/RS frame corner gussets).
        /// Corner at (u0, v0), horizontal leg along u by du, vertical leg along v by dv.
        /// </summary>
        public static List<double[]> MakeTriangleGusset(double u0, double v0, double du, double dv, double tipFlatFrac)
        {
            var pts = new List<double[]>();
            pts.Add(new[] { u0, v0 });
            pts.Add(new[] { u0 + du, v0 });
            if (tipFlatFrac > 0.05 && tipFlatFrac < 0.6)
            {
                pts.Add(new[] { u0 + du, v0 + dv * tipFlatFrac });
                pts.Add(new[] { u0 + du * tipFlatFrac, v0 + dv });
            }
            pts.Add(new[] { u0, v0 + dv });
            return pts;
        }

        /// <summary>
        /// Contoured transverse stiffener or shoe diaphragm with a circular pipe-matching top saddle cutout
        /// centered at (0, 0) with radius pipeR, extending down to vBottom and width [-halfW, +halfW].
        /// </summary>
        public static List<double[]> MakePipeSaddlePlate(double pipeR, double halfW, double vBottom)
        {
            double hw = Math.Min(Math.Max(15.0, halfW), pipeR * 0.96);
            double vBot = Math.Min(vBottom, -pipeR - 12.0);
            int seg = Math.Max(6, Math.Min(12, (int)Math.Ceiling(hw / 18.0)));

            var pts = new List<double[]>();
            pts.Add(new[] { -hw, vBot });
            pts.Add(new[] { hw, vBot });
            // Top edge follows pipe bottom circle from u = +hw to u = -hw
            for (int i = 0; i <= seg; i++)
            {
                double u = hw - (2.0 * hw * i / seg);
                double v = -Math.Sqrt(Math.Max(0.0, pipeR * pipeR - u * u));
                pts.Add(new[] { u, v });
            }
            return pts;
        }

        /// <summary>
        /// Forged J-hook beam clamp jaw contour (BC Pg.36).
        /// </summary>
        public static List<double[]> MakeBeamClampJaw(double halfSpanA, double heightE, double jawThk, double hookLip, bool rightSide)
        {
            double s = rightSide ? 1.0 : -1.0;
            double xOut = halfSpanA;
            double xIn = Math.Max(10.0, halfSpanA - jawThk);
            double xHook = Math.Max(6.0, xIn - hookLip);
            double yTop = heightE;
            double yHookBot = yTop - jawThk * 2.2;
            double yBot = 0.0;

            var pts = new List<double[]>
            {
                new[] { s * xIn,   yBot },
                new[] { s * xOut,  yBot },
                new[] { s * xOut,  yTop },
                new[] { s * xHook, yTop },
                new[] { s * xHook, yTop - jawThk },
                new[] { s * xIn,   yHookBot }
            };
            if (!rightSide) pts.Reverse();
            return pts;
        }

        /// <summary>
        /// Chamfered welded lug plate (LPT Pg.64) with 45-deg clipped outer corners.
        /// </summary>
        public static List<double[]> MakeChamferedLug(double widthB, double heightH, double chamfer)
        {
            double hb = widthB * 0.5;
            double ch = Math.Min(Math.Max(6.0, chamfer), Math.Min(hb * 0.5, heightH * 0.35));
            return new List<double[]>
            {
                new[] { -hb,      0.0 },
                new[] {  hb,      0.0 },
                new[] {  hb,      heightH - ch },
                new[] {  hb - ch, heightH },
                new[] { -hb + ch, heightH },
                new[] { -hb,      heightH - ch }
            };
        }
    }
}
