using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Revit
{
    /// <summary>
    /// Material palette assigned per support category and sub-component role in Revit.
    /// </summary>
    public class RevitMaterialPalette
    {
        public ElementId PrimaryMaterialId { get; set; }
        public ElementId ConcreteMaterialId { get; set; }
        public ElementId PtfeMaterialId { get; set; }
        public ElementId RubberMaterialId { get; set; }
        public ElementId BoltMaterialId { get; set; }

        public ElementId ResolveForElement(SupportElement3D elem)
        {
            if (elem == null) return PrimaryMaterialId ?? ElementId.InvalidElementId;
            string role = (elem.Role ?? "").ToUpperInvariant();

            if ((elem is Extrusion2D3D && ((Extrusion2D3D)elem).IsConcrete) ||
                role.StartsWith("FDN-") || role.Contains("SLEEPER-FDN"))
            {
                return ValidOrPrimary(ConcreteMaterialId);
            }
            if (role.Contains("PTFE-SHEET"))
                return ValidOrPrimary(PtfeMaterialId);
            if (role.Contains("RUBBER"))
                return ValidOrPrimary(RubberMaterialId);
            if (role.Contains("-BOLT") || role.Contains("-NUT") || role.Contains("-PIN") ||
                role.Contains("STRAIGHT-BOLT") || role.Contains("WASHER") || role.Contains("UBOLT-NUT") ||
                role.Contains("UNUT"))
            {
                return ValidOrPrimary(BoltMaterialId);
            }
            return PrimaryMaterialId ?? ElementId.InvalidElementId;
        }

        private ElementId ValidOrPrimary(ElementId candidate)
        {
            if (candidate != null && candidate != ElementId.InvalidElementId) return candidate;
            return PrimaryMaterialId ?? ElementId.InvalidElementId;
        }
    }

    public sealed class TaggedRevitSolid
    {
        public Solid Solid { get; set; }
        public ElementId MaterialId { get; set; }
        public string SubcategoryName { get; set; }
    }

    /// <summary>
    /// Converts VfrPipeSupport 3D engineering primitives (real L-Angle, U-Channel, H-Beam profiles,
    /// 2D extruded contours, plates/boxes, hollow pipe cylinders, and revolved U-bolts) into native Autodesk Revit Solids.
    /// </summary>
    public static class RevitSolidFactory
    {
        private const double MmToFeet = 1.0 / 304.8;
        private const double MinCurveFt = 0.0035; // ~1.06mm > Revit ShortCurveTolerance

        /// <summary>
        /// Transforms world-space support elements into local support coordinates centered at (0,0,0)
        /// (+X = worldFrame.AxisX, +Y = worldFrame.AxisY, +Z = worldFrame.AxisZ = World Up)
        /// and builds native Revit Solids tagged with material & subcategory for Loadable Family (FreeFormElement) creation.
        /// </summary>
        public static List<TaggedRevitSolid> BuildLocalSolidsForFamily(
            IList<SupportElement3D> worldElements,
            CoordinateFrame worldFrame,
            RevitMaterialPalette palette)
        {
            var list = new List<TaggedRevitSolid>();
            if (worldElements == null || worldFrame == null) return list;
            if (palette == null) palette = new RevitMaterialPalette();

            foreach (var elem in worldElements)
            {
                try
                {
                    SupportElement3D localElem = TransformToLocal(elem, worldFrame);
                    if (localElem == null) continue;

                    ElementId matId = palette.ResolveForElement(localElem);
                    var solidOpts = new SolidOptions(matId ?? ElementId.InvalidElementId, ElementId.InvalidElementId);

                    Solid s = null;
                    if (localElem is SectionMember3D)
                        s = BuildSectionSolid((SectionMember3D)localElem, solidOpts);
                    else if (localElem is BoxPrimitive3D)
                        s = BuildBoxSolid((BoxPrimitive3D)localElem, solidOpts);
                    else if (localElem is CylinderPrimitive3D)
                        s = BuildCylinderSolid((CylinderPrimitive3D)localElem, solidOpts);
                    else if (localElem is TorusPrimitive3D)
                        s = BuildTorusSolid((TorusPrimitive3D)localElem, solidOpts);
                    else if (localElem is Extrusion2D3D)
                        s = BuildExtrusion2DSolid((Extrusion2D3D)localElem, solidOpts);

                    if (s != null && s.Volume > 1e-9)
                    {
                        list.Add(new TaggedRevitSolid
                        {
                            Solid = s,
                            MaterialId = matId ?? ElementId.InvalidElementId,
                            SubcategoryName = ResolveSubcategoryName(localElem)
                        });
                    }
                }
                catch
                {
                }
            }
            return list;
        }

        private static string ResolveSubcategoryName(SupportElement3D elem)
        {
            string role = (elem != null && elem.Role != null) ? elem.Role.ToUpperInvariant() : "";
            if ((elem is Extrusion2D3D && ((Extrusion2D3D)elem).IsConcrete) || role.StartsWith("FDN-") || role.Contains("SLEEPER-FDN"))
                return "VFR_Concrete";
            if (role.Contains("PTFE-SHEET") || role.Contains("RUBBER"))
                return "VFR_Liners_PTFE";
            if (role.Contains("-BOLT") || role.Contains("-NUT") || role.Contains("-PIN") ||
                role.Contains("STRAIGHT-BOLT") || role.Contains("WASHER") || role.Contains("UBOLT") || role.Contains("UNUT"))
                return "VFR_Bolts_Hardware";
            if (role.Contains("SPRING"))
                return "VFR_Springs";
            if (elem is SectionMember3D)
                return "VFR_Structural_Profiles";
            return "VFR_Plates_Trunnions";
        }

        private static Vector3D ToLocalPt(Vector3D worldPt, CoordinateFrame f)
        {
            Vector3D d = worldPt - f.Origin;
            return new Vector3D(
                Vector3D.Dot(d, f.AxisX),
                Vector3D.Dot(d, f.AxisY),
                Vector3D.Dot(d, f.AxisZ));
        }

        private static Vector3D ToLocalDir(Vector3D worldDir, CoordinateFrame f)
        {
            return new Vector3D(
                Vector3D.Dot(worldDir, f.AxisX),
                Vector3D.Dot(worldDir, f.AxisY),
                Vector3D.Dot(worldDir, f.AxisZ)).Normalize();
        }

        private static SupportElement3D TransformToLocal(SupportElement3D e, CoordinateFrame f)
        {
            if (e is SectionMember3D)
            {
                var s = (SectionMember3D)e;
                Vector3D extrDir, u, v;
                s.ComputeProfileAxes(out extrDir, out u, out v);
                return new SectionMember3D
                {
                    Role = s.Role,
                    Description = s.Description,
                    MemberSymbol = s.MemberSymbol,
                    Justification = s.Justification,
                    StartPoint = ToLocalPt(s.StartPoint, f),
                    EndPoint = ToLocalPt(s.EndPoint, f),
                    ReferenceAxis = ToLocalDir(s.ReferenceAxis, f),
                    ProfileUOverride = ToLocalDir(u, f),
                    HasProfileUOverride = true,
                    BetaAngle = 0.0
                };
            }
            if (e is BoxPrimitive3D)
            {
                var b = (BoxPrimitive3D)e;
                return new BoxPrimitive3D
                {
                    Role = b.Role,
                    Description = b.Description,
                    Center = ToLocalPt(b.Center, f),
                    AxisY = ToLocalDir(b.AxisY, f),
                    AxisZ = ToLocalDir(b.AxisZ, f),
                    XLen = b.XLen,
                    YLen = b.YLen,
                    ZLen = b.ZLen
                };
            }
            if (e is CylinderPrimitive3D)
            {
                var c = (CylinderPrimitive3D)e;
                return new CylinderPrimitive3D
                {
                    Role = c.Role,
                    Description = c.Description,
                    Center = ToLocalPt(c.Center, f),
                    AxisY = ToLocalDir(c.AxisY, f),
                    AxisZ = ToLocalDir(c.AxisZ, f),
                    Diameter = c.Diameter,
                    Height = c.Height,
                    WallThicknessMm = c.WallThicknessMm,
                    MtoCutLengthMm = c.MtoCutLengthMm,
                    PipeNps = c.PipeNps
                };
            }
            if (e is TorusPrimitive3D)
            {
                var t = (TorusPrimitive3D)e;
                return new TorusPrimitive3D
                {
                    Role = t.Role,
                    Description = t.Description,
                    Center = ToLocalPt(t.Center, f),
                    AxisY = ToLocalDir(t.AxisY, f),
                    AxisZ = ToLocalDir(t.AxisZ, f),
                    InnerRadius = t.InnerRadius,
                    OuterRadius = t.OuterRadius,
                    AngleDeg = t.AngleDeg,
                    BandWidthMm = t.BandWidthMm,
                    IsRoundRod = t.IsRoundRod
                };
            }
            if (e is Extrusion2D3D)
            {
                var x = (Extrusion2D3D)e;
                return new Extrusion2D3D
                {
                    Role = x.Role,
                    Description = x.Description,
                    MtoItemCode = x.MtoItemCode,
                    Origin = ToLocalPt(x.Origin, f),
                    AxisU = ToLocalDir(x.AxisU, f),
                    AxisV = ToLocalDir(x.AxisV, f),
                    ExtrudeDir = ToLocalDir(x.ExtrudeDir, f),
                    HeightMm = x.HeightMm,
                    Vertices2D = x.Vertices2D,
                    IsConcrete = x.IsConcrete
                };
            }
            return null;
        }

        public static List<GeometryObject> BuildSolids(IList<SupportElement3D> elements, ElementId materialId)
        {
            return BuildSolids(elements, new RevitMaterialPalette { PrimaryMaterialId = materialId });
        }

        public static List<GeometryObject> BuildSolids(IList<SupportElement3D> elements, RevitMaterialPalette palette)
        {
            var list = new List<GeometryObject>();
            if (palette == null) palette = new RevitMaterialPalette();

            foreach (var elem in elements)
            {
                try
                {
                    ElementId matId = palette.ResolveForElement(elem);
                    var solidOpts = new SolidOptions(matId ?? ElementId.InvalidElementId, ElementId.InvalidElementId);

                    Solid s = null;
                    if (elem is SectionMember3D)
                        s = BuildSectionSolid((SectionMember3D)elem, solidOpts);
                    else if (elem is BoxPrimitive3D)
                        s = BuildBoxSolid((BoxPrimitive3D)elem, solidOpts);
                    else if (elem is CylinderPrimitive3D)
                        s = BuildCylinderSolid((CylinderPrimitive3D)elem, solidOpts);
                    else if (elem is TorusPrimitive3D)
                        s = BuildTorusSolid((TorusPrimitive3D)elem, solidOpts);
                    else if (elem is Extrusion2D3D)
                        s = BuildExtrusion2DSolid((Extrusion2D3D)elem, solidOpts);

                    if (s != null && s.Volume > 1e-9)
                        list.Add(s);
                }
                catch
                {
                    // Skip degenerate tiny detail rather than aborting entire support
                }
            }
            return list;
        }

        private static Solid BuildSectionSolid(SectionMember3D sec, SolidOptions opts)
        {
            XYZ p1 = ToXyz(sec.StartPoint);
            XYZ p2 = ToXyz(sec.EndPoint);
            XYZ delta = p2 - p1;
            double length = delta.GetLength();
            if (length < MinCurveFt) return null;

            XYZ dir = delta.Normalize();
            Vector3D eDir, eU, eV;
            sec.ComputeProfileAxes(out eDir, out eU, out eV);
            XYZ uAxis = new XYZ(eU.X, eU.Y, eU.Z).Normalize();
            XYZ vAxis = new XYZ(eV.X, eV.Y, eV.Z).Normalize();

            StructuralProfileSpec prof = StructuralProfileTable.Get(sec.MemberSymbol);
            List<double[]> ptsMm = StructuralProfileTable.GetProfile2DVerticesMm(prof);
            var pts2d = new List<double[]>(ptsMm.Count);
            foreach (var p in ptsMm)
                pts2d.Add(new[] { p[0] * MmToFeet, p[1] * MmToFeet });

            CurveLoop loop = BuildLoopOnPlane(p1, uAxis, vAxis, pts2d);
            if (loop == null) return null;

            return GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, dir, length, opts);
        }

        private static Solid BuildBoxSolid(BoxPrimitive3D box, SolidOptions opts)
        {
            double lx = Math.Max(box.XLen * MmToFeet, MinCurveFt * 1.5);
            double ly = Math.Max(box.YLen * MmToFeet, MinCurveFt * 1.5);
            double lz = Math.Max(box.ZLen * MmToFeet, MinCurveFt * 1.5);

            XYZ axisZ = ToVec(box.AxisZ).Normalize();
            XYZ axisY = ToVec(box.AxisY).Normalize();
            XYZ axisX = axisY.CrossProduct(axisZ);
            if (axisX.GetLength() < 1e-6)
                axisX = (Math.Abs(axisZ.Z) > 0.9 ? XYZ.BasisY : XYZ.BasisZ).CrossProduct(axisZ);
            axisX = axisX.Normalize();
            axisY = axisZ.CrossProduct(axisX).Normalize();

            XYZ baseCenter = ToXyz(box.Center) - axisZ * (lz * 0.5);
            double hx = lx * 0.5;
            double hy = ly * 0.5;

            var pts = new List<double[]>
            {
                new[] { -hx, -hy },
                new[] {  hx, -hy },
                new[] {  hx,  hy },
                new[] { -hx,  hy }
            };

            CurveLoop loop = BuildLoopOnPlane(baseCenter, axisX, axisY, pts);
            if (loop == null) return null;
            return GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, axisZ, lz, opts);
        }

        private static Solid BuildCylinderSolid(CylinderPrimitive3D cyl, SolidOptions opts)
        {
            double rad = Math.Max(cyl.Diameter * 0.5 * MmToFeet, MinCurveFt);
            double h = Math.Max(cyl.Height * MmToFeet, MinCurveFt * 1.5);

            XYZ axisZ = ToVec(cyl.AxisZ).Normalize();
            XYZ axisY = ToVec(cyl.AxisY).Normalize();
            XYZ axisX = axisY.CrossProduct(axisZ);
            if (axisX.GetLength() < 1e-6)
                axisX = (Math.Abs(axisZ.Z) > 0.9 ? XYZ.BasisY : XYZ.BasisZ).CrossProduct(axisZ);
            axisX = axisX.Normalize();
            axisY = axisZ.CrossProduct(axisX).Normalize();

            XYZ baseCenter = ToXyz(cyl.Center) - axisZ * (h * 0.5);
            var loops = new List<CurveLoop>();

            XYZ pA = baseCenter + axisX * rad;
            XYZ pB = baseCenter - axisX * rad;
            XYZ mid1 = baseCenter + axisY * rad;
            XYZ mid2 = baseCenter - axisY * rad;

            var outerLoop = new CurveLoop();
            outerLoop.Append(Arc.Create(pA, pB, mid1));
            outerLoop.Append(Arc.Create(pB, pA, mid2));
            loops.Add(outerLoop);

            // Real hollow pipe section when WallThicknessMm > 0 (trunnions / stanchions)
            if (cyl.WallThicknessMm > 1.0)
            {
                double innerRad = (cyl.Diameter * 0.5 - cyl.WallThicknessMm) * MmToFeet;
                if (innerRad > MinCurveFt * 2.0 && innerRad < rad - MinCurveFt)
                {
                    XYZ ipA = baseCenter + axisX * innerRad;
                    XYZ ipB = baseCenter - axisX * innerRad;
                    XYZ imid1 = baseCenter + axisY * innerRad;
                    XYZ imid2 = baseCenter - axisY * innerRad;
                    var innerLoop = new CurveLoop();
                    innerLoop.Append(Arc.Create(ipA, ipB, imid2));
                    innerLoop.Append(Arc.Create(ipB, ipA, imid1));
                    loops.Add(innerLoop);
                }
            }

            return GeometryCreationUtilities.CreateExtrusionGeometry(loops, axisZ, h, opts);
        }

        private static Solid BuildTorusSolid(TorusPrimitive3D tor, SolidOptions opts)
        {
            double rIn = Math.Max(tor.InnerRadius * MmToFeet, MinCurveFt * 2);
            double rOut = Math.Max(tor.OuterRadius * MmToFeet, rIn + MinCurveFt * 2);
            double bandH = tor.BandWidthMm > 2.0 ? (tor.BandWidthMm * MmToFeet) : Math.Max(rOut - rIn, 0.03);
            double angleRad = Math.Min(360.0, Math.Max(15.0, tor.AngleDeg)) * Math.PI / 180.0;

            XYZ center = ToXyz(tor.Center);
            XYZ axisZ = ToVec(tor.AxisZ).Normalize();
            XYZ axisY = ToVec(tor.AxisY).Normalize();
            XYZ axisX = axisY.CrossProduct(axisZ);
            if (axisX.GetLength() < 1e-6)
                axisX = (Math.Abs(axisZ.Z) > 0.9 ? XYZ.BasisY : XYZ.BasisZ).CrossProduct(axisZ);
            axisX = axisX.Normalize();
            axisY = axisZ.CrossProduct(axisX).Normalize();

            // Create revolve frame around axisZ with 0-deg center direction along +axisY
            // so [-angle/2 .. +angle/2] places the 180-deg arch apex at +axisY (100% matching PDMS NEW CTOR & 4-View Preview!)
            Frame frame = new Frame(center, axisY, -axisX, axisZ);
            var loop = new CurveLoop();

            if (tor.IsRoundRod && (rOut - rIn) >= MinCurveFt * 2.0)
            {
                // True circular cross-section rod for U-bolts
                double rodR = (rOut - rIn) * 0.5;
                double rMid = (rIn + rOut) * 0.5;
                XYZ cMid = center + axisY * rMid;
                XYZ pa = cMid + axisY * rodR;
                XYZ pb = cMid - axisY * rodR;
                XYZ m1 = cMid + axisZ * rodR;
                XYZ m2 = cMid - axisZ * rodR;
                loop.Append(Arc.Create(pa, pb, m1));
                loop.Append(Arc.Create(pb, pa, m2));
            }
            else
            {
                double hh = bandH * 0.5;
                XYZ p0 = center + axisY * rIn - axisZ * hh;
                XYZ p1 = center + axisY * rOut - axisZ * hh;
                XYZ p2 = center + axisY * rOut + axisZ * hh;
                XYZ p3 = center + axisY * rIn + axisZ * hh;
                loop.Append(Line.CreateBound(p0, p1));
                loop.Append(Line.CreateBound(p1, p2));
                loop.Append(Line.CreateBound(p2, p3));
                loop.Append(Line.CreateBound(p3, p0));
            }

            double startAngle = -angleRad * 0.5;
            double endAngle = angleRad * 0.5;
            if (tor.AngleDeg >= 359.0)
            {
                startAngle = 0;
                endAngle = 2.0 * Math.PI;
            }

            return GeometryCreationUtilities.CreateRevolvedGeometry(frame, new List<CurveLoop> { loop }, startAngle, endAngle, opts);
        }

        private static Solid BuildExtrusion2DSolid(Extrusion2D3D ex, SolidOptions opts)
        {
            if (ex == null || ex.Vertices2D == null || ex.Vertices2D.Count < 3) return null;
            double hFt = Math.Max(ex.HeightMm * MmToFeet, MinCurveFt * 1.5);
            XYZ origin = ToXyz(ex.Origin);
            XYZ uAxis = ToVec(ex.AxisU).Normalize();
            XYZ vAxis = ToVec(ex.AxisV).Normalize();
            XYZ dir = ToVec(ex.ExtrudeDir).Normalize();

            // Convert mm vertices to feet and filter near-coincident consecutive vertices (> MinCurveFt)
            var cleanPts = new List<double[]>(ex.Vertices2D.Count);
            foreach (var p in ex.Vertices2D)
            {
                double x = p[0] * MmToFeet;
                double y = p[1] * MmToFeet;
                if (cleanPts.Count > 0)
                {
                    double[] prev = cleanPts[cleanPts.Count - 1];
                    if (Math.Sqrt((x - prev[0]) * (x - prev[0]) + (y - prev[1]) * (y - prev[1])) < MinCurveFt * 1.1)
                        continue;
                }
                cleanPts.Add(new[] { x, y });
            }
            while (cleanPts.Count >= 3)
            {
                double[] first = cleanPts[0];
                double[] last = cleanPts[cleanPts.Count - 1];
                if (Math.Sqrt((first[0] - last[0]) * (first[0] - last[0]) + (first[1] - last[1]) * (first[1] - last[1])) < MinCurveFt * 1.1)
                    cleanPts.RemoveAt(cleanPts.Count - 1);
                else
                    break;
            }
            if (cleanPts.Count < 3) return null;

            CurveLoop loop = BuildLoopOnPlane(origin, uAxis, vAxis, cleanPts);
            if (loop == null) return null;
            return GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, dir, hFt, opts);
        }

        private static CurveLoop BuildLoopOnPlane(XYZ origin, XYZ uAxis, XYZ vAxis, List<double[]> pts2d)
        {
            if (pts2d == null || pts2d.Count < 3) return null;
            var loop = new CurveLoop();
            int n = pts2d.Count;
            for (int i = 0; i < n; i++)
            {
                double[] a = pts2d[i];
                double[] b = pts2d[(i + 1) % n];
                XYZ pa = origin + uAxis * a[0] + vAxis * a[1];
                XYZ pb = origin + uAxis * b[0] + vAxis * b[1];
                if (pa.DistanceTo(pb) < MinCurveFt) return null;
                loop.Append(Line.CreateBound(pa, pb));
            }
            return loop;
        }

        private static XYZ ToXyz(Vector3D v)
        {
            return new XYZ(v.X * MmToFeet, v.Y * MmToFeet, v.Z * MmToFeet);
        }

        private static XYZ ToVec(Vector3D v)
        {
            return new XYZ(v.X, v.Y, v.Z);
        }
    }
}
