using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace VfrPipeSupport.Core.Engine
{
    public enum IfcCoordinateMode
    {
        /// <summary>Preserves true UTM / Plant Shared Coordinates (writes exact UTM into IfcSite LocalPlacement, IFC4 IfcProjectedCRS/IfcMapConversion &amp; Pset_PdmsPipingCommon so Revit aligns directly onto UTM Shared Coordinates without 20-mile distortion).</summary>
        UtmSharedCoordinates = 0,
        /// <summary>Automatically shifts the plan bounding-box center (E, N) to Revit (0, 0) and elevation to TargetRevitBaseElMm.</summary>
        RevitAutoCenterZero = 1,
        /// <summary>Automatically shifts the plan South-West minimum corner (minE, minN) to Revit (0, 0) and elevation to TargetRevitBaseElMm.</summary>
        RevitAutoMinCornerZero = 2,
        /// <summary>Uses explicit user PDMS/Revit Reference Point (RefOriginEMm, RefOriginNMm, PlantBaseDatumElMm) mapped to Revit (0, 0, TargetRevitBaseElMm).</summary>
        RevitCustomOrigin = 3,
        /// <summary>Preserves raw PDMS World coordinates directly on every vertex without any translation or rotation.</summary>
        PdmsWorldOriginal = 4
    }

    public sealed class PdmsIfcExportOptions
    {
        public bool UseIfc4 { get; set; }
        public bool IncludeInsulation { get; set; }
        public bool IncludeSupports { get; set; }
        public bool IncludeAttaSupportMarkers { get; set; }
        public List<ScannedAttaSupportItem> SupportAttas { get; set; }
        public bool SeparateFilePerLine { get; set; }
        /// <summary>0 = Fast (8 sides), 1 = Standard (12 sides), 2 = High (20 sides)</summary>
        public int MeshQuality { get; set; }
        public string ProjectName { get; set; }
        public string AuthorEmail { get; set; }
        public string OrganizationName { get; set; }
        /// <summary>Optional filter set of PDMS pipe names (if null or empty, exports all pipes in the RVM).</summary>
        public HashSet<string> SelectedPipeNames { get; set; }

        // --- UTM Shared Coordinates & Revit (0,0) Elevation Alignment ---
        public IfcCoordinateMode CoordinateMode { get; set; }
        /// <summary>UTM Zone identifier for IFC4 IfcProjectedCRS &amp; Pset metadata (e.g. "39N", "38N", "40N", "41N").</summary>
        public string UtmZone { get; set; }
        /// <summary>When true in UtmSharedCoordinates mode, places geometry locally near (0,0) and stores exact UTM on IfcSite LocalPlacement + IfcMapConversion (prevents Revit 20-mile distortion while keeping 100% exact UTM Shared Coordinates).</summary>
        public bool UseSiteLocalPlacementForUtm { get; set; }
        /// <summary>Manual PDMS reference Easting (mm) mapped to Revit X=0 when CoordinateMode == RevitCustomOrigin, OR additive UTM Easting shift in UtmSharedCoordinates mode (default 0).</summary>
        public double RefOriginEMm { get; set; }
        /// <summary>Manual PDMS reference Northing (mm) mapped to Revit Y=0 when CoordinateMode == RevitCustomOrigin, OR additive UTM Northing shift in UtmSharedCoordinates mode (default 0).</summary>
        public double RefOriginNMm { get; set; }
        /// <summary>When true, PlantBaseDatumElMm (e.g. 100000mm for EL+100.000m) maps to TargetRevitBaseElMm. When false, lowest pipe BOP maps to TargetRevitBaseElMm.</summary>
        public bool UseCustomPlantDatumEl { get; set; }
        /// <summary>PDMS Plant Base Datum Elevation in mm (e.g. 100000 mm = EL+100.000m).</summary>
        public double PlantBaseDatumElMm { get; set; }
        /// <summary>Target Revit Base Elevation in mm (default 0 mm = Revit Level 0.000).</summary>
        public double TargetRevitBaseElMm { get; set; }
        /// <summary>Optional plan rotation around Z axis in degrees (CCW positive) for Project North / True North alignment.</summary>
        public double PlanRotationDeg { get; set; }

        public PdmsIfcExportOptions()
        {
            UseIfc4 = false;
            IncludeInsulation = false;
            IncludeSupports = true;
            IncludeAttaSupportMarkers = true;
            SupportAttas = null;
            SeparateFilePerLine = false;
            MeshQuality = 1;
            ProjectName = "PDMS Piping BIM Model";
            AuthorEmail = LineClassColorManager.DeveloperEmail;
            OrganizationName = "Vista Faraz Bam Co.";
            CoordinateMode = IfcCoordinateMode.UtmSharedCoordinates;
            UtmZone = "39N";
            UseSiteLocalPlacementForUtm = true;
            RefOriginEMm = 0.0;
            RefOriginNMm = 0.0;
            UseCustomPlantDatumEl = false;
            PlantBaseDatumElMm = 100000.0;
            TargetRevitBaseElMm = 0.0;
            PlanRotationDeg = 0.0;
        }
    }

    public sealed class PdmsRvmColorStats
    {
        public int TotalContainers { get; set; }
        public int ColoredContainers { get; set; }
        public int MatchedPipes { get; set; }
        public int DistinctClassesColored { get; set; }
    }

    public sealed class PdmsIfcExportStats
    {
        public int ExportedPipes { get; set; }
        public int ExportedElements { get; set; }
        public int ExportedSolids { get; set; }
        public int AnalyticalSolids { get; set; }
        public int BrepSolids { get; set; }
        public int ExportedAttaMarkers { get; set; }
        public double AppliedOriginEMm { get; set; }
        public double AppliedOriginNMm { get; set; }
        public double AppliedOriginZMm { get; set; }
        public double UtmSitePlacementEMm { get; set; }
        public double UtmSitePlacementNMm { get; set; }
        public double UtmSitePlacementZMm { get; set; }
        public double TargetRevitBaseElMm { get; set; }
        public double PlanRotationDeg { get; set; }
        public double TransformedMinXMm { get; set; }
        public double TransformedMinYMm { get; set; }
        public double TransformedMinZMm { get; set; }
        public double TransformedMaxXMm { get; set; }
        public double TransformedMaxYMm { get; set; }
        public double TransformedMaxZMm { get; set; }
        public List<string> OutputFiles { get; private set; }

        public PdmsIfcExportStats()
        {
            OutputFiles = new List<string>();
        }
    }

    /// <summary>
    /// High-speed pure-C# binary AVEVA Review (.RVM) Colorizer &amp; ISO-10303-21 3D Piping BIM (.IFC) Converter.
    /// Compatible with .NET 3.5 (PDMS 12.1 SP4 x86), .NET 4.0 (AVEVA E3D), .NET 4.8, and .NET 8.0.
    /// </summary>
    public static class PdmsRvmIfcEngine
    {
        private const string IfcBase64Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_$";

        #region 1. Binary RVM True-RGB & Standard Review Colour Stamper

        /// <summary>
        /// Directly stamps Line Class colour indices onto every PIPE, BRAN, and child piping component CNTB
        /// inside an AVEVA binary .RVM file AND writes matching 24-bit RGB COLR chunks before END:.
        /// Guarantees 100% accurate colors in Autodesk Navisworks (.rvm / .nwd) and AVEVA Review.
        /// </summary>
        public static PdmsRvmColorStats ApplyLineClassColorsToRvmFile(
            string rvmFilePath,
            IList<ScannedPipeLineClassItem> scannedPipes,
            IDictionary<string, LineClassRgb> classColors)
        {
            var stats = new PdmsRvmColorStats();
            if (string.IsNullOrEmpty(rvmFilePath) || !File.Exists(rvmFilePath))
                return stats;

            byte[] bytes = File.ReadAllBytes(rvmFilePath);
            if (bytes.Length < 64) return stats;

            // 1. Build fast pipe name -> LineClass lookup (both "/NAME" and "NAME")
            var pipeToClass = BuildPipeToClassLookup(scannedPipes);

            // 2. Assign each distinct LineClass a unique standard AVEVA Review colour index (2..50, skipping 1=default grey and 15=black)
            var classToColIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var colIdxToRgb = new Dictionary<int, LineClassRgb>();
            var usedIndices = new HashSet<int> { 1 };

            var allKnownClasses = new List<string>();
            if (scannedPipes != null)
            {
                foreach (var sp in scannedPipes)
                {
                    string c = NormalizeClass(sp != null ? sp.LineClass : null);
                    if (!allKnownClasses.Contains(c)) allKnownClasses.Add(c);
                }
            }
            if (classColors != null)
            {
                foreach (string k in classColors.Keys)
                {
                    string c = NormalizeClass(k);
                    if (!allKnownClasses.Contains(c)) allKnownClasses.Add(c);
                }
            }

            foreach (string cls in allKnownClasses)
            {
                RegisterClassColourIndex(cls, classColors, classToColIdx, colIdxToRgb, usedIndices);
            }

            // 3. Walk binary RVM chunk stream, stamping CNTB colour words across full PIPE -> BRAN -> Component subtrees
            var activeClassStack = new List<string>();
            var matchedPipeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var activeClassesUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int pos = 0;
            int tailCutOffset = -1;

            while (pos + 20 <= bytes.Length)
            {
                string tag = ReadChunkTag(bytes, pos);
                int nextPos = (int)ReadU32BE(bytes, pos + 16);
                if (nextPos <= pos || nextPos > bytes.Length)
                    break;

                if (tag == "COLR" || tag == "END:")
                {
                    tailCutOffset = pos;
                    break;
                }

                if (tag == "CNTB" && pos + 36 <= nextPos)
                {
                    stats.TotalContainers++;
                    string cntbName = ReadCntbName(bytes, pos, nextPos);
                    string inheritedClass = activeClassStack.Count > 0 ? activeClassStack[activeClassStack.Count - 1] : "";
                    string resolvedClass = ResolveContainerLineClass(cntbName, activeClassStack.Count, inheritedClass, pipeToClass, classColors);

                    if (!string.IsNullOrEmpty(resolvedClass))
                    {
                        if (string.IsNullOrEmpty(inheritedClass))
                            matchedPipeSet.Add(cntbName);

                        int colIdx = RegisterClassColourIndex(resolvedClass, classColors, classToColIdx, colIdxToRgb, usedIndices);
                        WriteU32BE(bytes, nextPos - 4, (uint)colIdx);
                        stats.ColoredContainers++;
                        activeClassesUsed.Add(resolvedClass);
                    }

                    activeClassStack.Add(resolvedClass);
                }
                else if (tag == "CNTE")
                {
                    if (activeClassStack.Count > 0)
                        activeClassStack.RemoveAt(activeClassStack.Count - 1);
                }

                pos = nextPos;
            }

            stats.MatchedPipes = matchedPipeSet.Count;
            stats.DistinctClassesColored = activeClassesUsed.Count;

            if (tailCutOffset < 0)
                tailCutOffset = pos;

            // 4. Write updated RVM file with full COLR table (index 1 + every Line Class index with exact 24-bit RGB) + END: + 2048B block padding
            using (var ms = new MemoryStream(tailCutOffset + 4096))
            {
                ms.Write(bytes, 0, tailCutOffset);

                // Always emit default index 1 = Grey (130, 130, 130)
                WriteColrChunk(ms, 1, new LineClassRgb(130, 130, 130));

                var sortedIndices = new List<int>(colIdxToRgb.Keys);
                sortedIndices.Sort();
                foreach (int idx in sortedIndices)
                {
                    if (idx == 1) continue;
                    WriteColrChunk(ms, idx, colIdxToRgb[idx]);
                }

                WriteEndChunk(ms);

                // Pad to 2048-byte block boundary (matches AVEVA PDMS 12.1 SP4 expdri.so output)
                int rem = (int)(ms.Length % 2048);
                if (rem != 0)
                {
                    byte[] pad = new byte[2048 - rem];
                    ms.Write(pad, 0, pad.Length);
                }

                File.WriteAllBytes(rvmFilePath, ms.ToArray());
            }

            return stats;
        }

        private static int RegisterClassColourIndex(
            string cls,
            IDictionary<string, LineClassRgb> classColors,
            Dictionary<string, int> classToColIdx,
            Dictionary<int, LineClassRgb> colIdxToRgb,
            HashSet<int> usedIndices)
        {
            int existing;
            if (classToColIdx.TryGetValue(cls, out existing))
                return existing;

            LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, classColors);
            PdmsStandardColour nearest = LineClassColorManager.MapRgbToPdmsReviewColour(rgb);
            int chosen = nearest.Number;

            if (usedIndices.Contains(chosen))
            {
                // Pick next closest unused AVEVA Review colour index (2..50) so every Line Class gets its own distinct slot
                double bestDist = double.MaxValue;
                int bestAlt = -1;
                foreach (var cand in LineClassColorManager.PdmsReviewColours)
                {
                    if (cand.Number == 1 || cand.Number == 15 || usedIndices.Contains(cand.Number))
                        continue;
                    double dr = rgb.R - cand.Rgb.R;
                    double dg = rgb.G - cand.Rgb.G;
                    double db = rgb.B - cand.Rgb.B;
                    double d = 2.0 * dr * dr + 4.0 * dg * dg + 3.0 * db * db;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestAlt = cand.Number;
                    }
                }

                if (bestAlt > 0)
                {
                    chosen = bestAlt;
                }
                else
                {
                    for (int idx = 51; idx <= 254; idx++)
                    {
                        if (!usedIndices.Contains(idx)) { chosen = idx; break; }
                    }
                }
            }

            usedIndices.Add(chosen);
            classToColIdx[cls] = chosen;
            colIdxToRgb[chosen] = rgb;
            return chosen;
        }

        private static void WriteColrChunk(MemoryStream ms, int colIdx, LineClassRgb rgb)
        {
            int startPos = (int)ms.Position;
            int nextPos = startPos + 36;
            WriteTag4(ms, 'C', 'O', 'L', 'R');
            WriteStreamU32BE(ms, (uint)nextPos);
            WriteStreamU32BE(ms, 1u);
            WriteStreamU32BE(ms, 1u);
            WriteStreamU32BE(ms, (uint)colIdx);
            uint rgba = ((uint)rgb.R << 24) | ((uint)rgb.G << 16) | ((uint)rgb.B << 8);
            WriteStreamU32BE(ms, rgba);
        }

        private static void WriteEndChunk(MemoryStream ms)
        {
            int startPos = (int)ms.Position;
            int nextPos = startPos + 28;
            WriteTag4(ms, 'E', 'N', 'D', ':');
            WriteStreamU32BE(ms, (uint)nextPos);
            WriteStreamU32BE(ms, 1u);
            WriteStreamU32BE(ms, 1u);
        }

        #endregion

        #region 2. AVEVA Binary RVM -> ISO-10303-21 3D Piping BIM (.IFC) Converter

        private sealed class RvmPrimData
        {
            public int Kind;
            public float[] Mat = new float[12]; // column-major 3x4 (m00,m10,m20, m01,m11,m21, m02,m12,m22, tx,ty,tz)
            public float[] Params;
            public List<List<Vec3D>> FacetPolygons; // populated for Kind 11
        }

        private sealed class ExtractedPipingElement
        {
            public string SiteName;
            public string ZoneName;
            public string PipeName;
            public string BranchName;
            public string ElementName;
            public string ComponentCategory; // TUBE, ELBOW, TEE, REDUCER, FLANGE, VALVE, PIPE_SUPPORT
            public string LineClass;
            public string RawPspec;
            public List<RvmPrimData> Primitives = new List<RvmPrimData>();
        }

        private struct Vec3D
        {
            public double X, Y, Z;
            public Vec3D(double x, double y, double z) { X = x; Y = y; Z = z; }

            public double Length
            {
                get { return Math.Sqrt(X * X + Y * Y + Z * Z); }
            }

            public Vec3D Normalize()
            {
                double len = Length;
                if (len < 1e-12) return new Vec3D(0, 0, 1);
                return new Vec3D(X / len, Y / len, Z / len);
            }

            public static Vec3D Cross(Vec3D a, Vec3D b)
            {
                return new Vec3D(
                    a.Y * b.Z - a.Z * b.Y,
                    a.Z * b.X - a.X * b.Z,
                    a.X * b.Y - a.Y * b.X);
            }
        }

        private struct IfcCoordTransform
        {
            public double OriginEMm;
            public double OriginNMm;
            public double OriginZMm;
            public double TargetBaseElMm;
            public double RotationDeg;
            public double CosA;
            public double SinA;
            public bool IsIdentity;
            public bool IsUtmSharedMode;
            public double SitePlacementEMm;
            public double SitePlacementNMm;
            public double SitePlacementZMm;
            public double UtmAnchorEMm;
            public double UtmAnchorNMm;
            public double UtmAnchorZMm;
            public string UtmZone;

            public static IfcCoordTransform Identity()
            {
                return new IfcCoordTransform { CosA = 1.0, SinA = 0.0, IsIdentity = true, UtmZone = "39N" };
            }

            public Vec3D ApplyPoint(Vec3D p)
            {
                if (IsIdentity) return p;
                double dx = p.X - OriginEMm;
                double dy = p.Y - OriginNMm;
                double rx = dx * CosA - dy * SinA;
                double ry = dx * SinA + dy * CosA;
                double rz = (p.Z - OriginZMm) + TargetBaseElMm;
                return new Vec3D(rx, ry, rz);
            }

            public Vec3D ApplyDirection(Vec3D d)
            {
                if (IsIdentity) return d;
                return new Vec3D(d.X * CosA - d.Y * SinA, d.X * SinA + d.Y * CosA, d.Z).Normalize();
            }
        }

        private static IfcCoordTransform ComputeIfcCoordinateTransform(
            List<ExtractedPipingElement> allElements,
            PdmsIfcExportOptions options,
            PdmsIfcExportStats stats)
        {
            string utmZone = (options != null && !string.IsNullOrEmpty(options.UtmZone)) ? options.UtmZone.Trim().ToUpperInvariant() : "39N";

            if (options == null || options.CoordinateMode == IfcCoordinateMode.PdmsWorldOriginal)
            {
                stats.AppliedOriginEMm = 0.0;
                stats.AppliedOriginNMm = 0.0;
                stats.AppliedOriginZMm = 0.0;
                stats.UtmSitePlacementEMm = 0.0;
                stats.UtmSitePlacementNMm = 0.0;
                stats.UtmSitePlacementZMm = 0.0;
                stats.TargetRevitBaseElMm = 0.0;
                stats.PlanRotationDeg = 0.0;
                return IfcCoordTransform.Identity();
            }

            double minE = double.MaxValue, minN = double.MaxValue, minU = double.MaxValue;
            double maxE = double.MinValue, maxN = double.MinValue, maxU = double.MinValue;
            bool hasAny = false;

            foreach (var el in allElements)
            {
                if (el == null || el.Primitives == null) continue;
                foreach (var prim in el.Primitives)
                {
                    Vec3D pMin, pMax;
                    if (TryEstimatePrimitiveWorldBoundsMm(prim, out pMin, out pMax))
                    {
                        if (pMin.X < minE) minE = pMin.X;
                        if (pMin.Y < minN) minN = pMin.Y;
                        if (pMin.Z < minU) minU = pMin.Z;
                        if (pMax.X > maxE) maxE = pMax.X;
                        if (pMax.Y > maxN) maxN = pMax.Y;
                        if (pMax.Z > maxU) maxU = pMax.Z;
                        hasAny = true;
                    }
                }
            }

            double origE = 0.0;
            double origN = 0.0;
            double origZ = 0.0;
            double targetBaseEl = options.TargetRevitBaseElMm;
            bool isUtmMode = (options.CoordinateMode == IfcCoordinateMode.UtmSharedCoordinates);
            double siteE = 0.0, siteN = 0.0, siteZ = 0.0;
            double utmAnchorE = 0.0, utmAnchorN = 0.0, utmAnchorZ = 0.0;

            if (isUtmMode)
            {
                double addE = options.RefOriginEMm;
                double addN = options.RefOriginNMm;
                double datumDeltaZ = options.UseCustomPlantDatumEl ? (-options.PlantBaseDatumElMm + options.TargetRevitBaseElMm) : 0.0;

                if (options.UseSiteLocalPlacementForUtm && hasAny)
                {
                    // Keep mesh vertices clean near local (0,0,0) and store EXACT UTM on IfcSite LocalPlacement + IFC4 IfcMapConversion!
                    // World UTM = SitePlacement + LocalVertex = Exact PDMS UTM (+ optional additive shift).
                    origE = Math.Round(0.5 * (minE + maxE), 1);
                    origN = Math.Round(0.5 * (minN + maxN), 1);
                    origZ = options.UseCustomPlantDatumEl ? options.PlantBaseDatumElMm : Math.Round(minU, 1);
                    targetBaseEl = 0.0;

                    siteE = origE + addE;
                    siteN = origN + addN;
                    siteZ = options.UseCustomPlantDatumEl ? options.TargetRevitBaseElMm : origZ;

                    utmAnchorE = siteE;
                    utmAnchorN = siteN;
                    utmAnchorZ = siteZ;
                }
                else
                {
                    // Direct raw UTM vertices (no local shift, optional additive UTM offset)
                    origE = -addE;
                    origN = -addN;
                    origZ = -datumDeltaZ;
                    targetBaseEl = 0.0;

                    siteE = 0.0;
                    siteN = 0.0;
                    siteZ = 0.0;

                    utmAnchorE = hasAny ? (0.5 * (minE + maxE) + addE) : addE;
                    utmAnchorN = hasAny ? (0.5 * (minN + maxN) + addN) : addN;
                    utmAnchorZ = hasAny ? (minU + datumDeltaZ) : datumDeltaZ;
                }
            }
            else if (options.CoordinateMode == IfcCoordinateMode.RevitCustomOrigin)
            {
                origE = options.RefOriginEMm;
                origN = options.RefOriginNMm;
                origZ = options.UseCustomPlantDatumEl ? options.PlantBaseDatumElMm : (hasAny ? Math.Round(minU, 1) : 0.0);
                utmAnchorE = origE;
                utmAnchorN = origN;
                utmAnchorZ = origZ;
            }
            else if (options.CoordinateMode == IfcCoordinateMode.RevitAutoMinCornerZero && hasAny)
            {
                origE = Math.Round(minE, 1);
                origN = Math.Round(minN, 1);
                origZ = options.UseCustomPlantDatumEl ? options.PlantBaseDatumElMm : Math.Round(minU, 1);
                utmAnchorE = origE;
                utmAnchorN = origN;
                utmAnchorZ = origZ;
            }
            else if (hasAny)
            {
                // RevitAutoCenterZero: center plan (E, N) cleanly onto Revit Internal Origin (0, 0)
                origE = Math.Round(0.5 * (minE + maxE), 1);
                origN = Math.Round(0.5 * (minN + maxN), 1);
                origZ = options.UseCustomPlantDatumEl ? options.PlantBaseDatumElMm : Math.Round(minU, 1);
                utmAnchorE = origE;
                utmAnchorN = origN;
                utmAnchorZ = origZ;
            }

            double rad = options.PlanRotationDeg * Math.PI / 180.0;
            var xf = new IfcCoordTransform
            {
                OriginEMm = origE,
                OriginNMm = origN,
                OriginZMm = origZ,
                TargetBaseElMm = targetBaseEl,
                RotationDeg = options.PlanRotationDeg,
                CosA = Math.Cos(rad),
                SinA = Math.Sin(rad),
                IsIdentity = false,
                IsUtmSharedMode = isUtmMode,
                SitePlacementEMm = siteE,
                SitePlacementNMm = siteN,
                SitePlacementZMm = siteZ,
                UtmAnchorEMm = utmAnchorE,
                UtmAnchorNMm = utmAnchorN,
                UtmAnchorZMm = utmAnchorZ,
                UtmZone = utmZone
            };

            stats.AppliedOriginEMm = origE;
            stats.AppliedOriginNMm = origN;
            stats.AppliedOriginZMm = origZ;
            stats.UtmSitePlacementEMm = siteE;
            stats.UtmSitePlacementNMm = siteN;
            stats.UtmSitePlacementZMm = siteZ;
            stats.TargetRevitBaseElMm = targetBaseEl;
            stats.PlanRotationDeg = options.PlanRotationDeg;

            if (hasAny)
            {
                var corners = new[]
                {
                    xf.ApplyPoint(new Vec3D(minE, minN, minU)),
                    xf.ApplyPoint(new Vec3D(maxE, minN, minU)),
                    xf.ApplyPoint(new Vec3D(minE, maxN, minU)),
                    xf.ApplyPoint(new Vec3D(maxE, maxN, maxU))
                };
                double txMin = double.MaxValue, tyMin = double.MaxValue, tzMin = double.MaxValue;
                double txMax = double.MinValue, tyMax = double.MinValue, tzMax = double.MinValue;
                foreach (var c in corners)
                {
                    if (c.X < txMin) txMin = c.X;
                    if (c.Y < tyMin) tyMin = c.Y;
                    if (c.Z < tzMin) tzMin = c.Z;
                    if (c.X > txMax) txMax = c.X;
                    if (c.Y > tyMax) tyMax = c.Y;
                    if (c.Z > tzMax) tzMax = c.Z;
                }
                stats.TransformedMinXMm = Math.Round(txMin, 1);
                stats.TransformedMinYMm = Math.Round(tyMin, 1);
                stats.TransformedMinZMm = Math.Round(tzMin, 1);
                stats.TransformedMaxXMm = Math.Round(txMax, 1);
                stats.TransformedMaxYMm = Math.Round(tyMax, 1);
                stats.TransformedMaxZMm = Math.Round(tzMax, 1);
            }

            return xf;
        }

        private static bool TryEstimatePrimitiveWorldBoundsMm(RvmPrimData p, out Vec3D bMin, out Vec3D bMax)
        {
            bMin = new Vec3D(double.MaxValue, double.MaxValue, double.MaxValue);
            bMax = new Vec3D(double.MinValue, double.MinValue, double.MinValue);
            if (p == null) return false;

            if (p.Kind == 11 && p.FacetPolygons != null && p.FacetPolygons.Count > 0)
            {
                bool found = false;
                foreach (var poly in p.FacetPolygons)
                {
                    if (poly == null) continue;
                    foreach (var v in poly)
                    {
                        ExpandBounds(ref bMin, ref bMax, v);
                        found = true;
                    }
                }
                return found;
            }

            Vec3D ctr = TransformToWorldMm(p.Mat, 0.0, 0.0, 0.0);
            Vec3D axX, axZ;
            double scale;
            ExtractWorldAxes(p.Mat, out axX, out axZ, out scale);

            if (p.Kind == 8 && p.Params != null && p.Params.Length >= 2)
            {
                double r = Math.Abs(p.Params[0]) * scale;
                double halfH = 0.5 * Math.Abs(p.Params[1]);
                Vec3D p0 = TransformToWorldMm(p.Mat, 0.0, 0.0, -halfH);
                Vec3D p1 = TransformToWorldMm(p.Mat, 0.0, 0.0, halfH);
                ExpandBoundsWithRadius(ref bMin, ref bMax, p0, r);
                ExpandBoundsWithRadius(ref bMin, ref bMax, p1, r);
                return true;
            }
            if (p.Kind == 2 && p.Params != null && p.Params.Length >= 3)
            {
                double hx = 0.5 * Math.Abs(p.Params[0]);
                double hy = 0.5 * Math.Abs(p.Params[1]);
                double hz = 0.5 * Math.Abs(p.Params[2]);
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                            ExpandBounds(ref bMin, ref bMax, TransformToWorldMm(p.Mat, sx * hx, sy * hy, sz * hz));
                return true;
            }

            double pad = 50.0;
            if (p.Params != null && p.Params.Length >= 1)
                pad = Math.Max(10.0, Math.Min(5000.0, Math.Abs(p.Params[0]) * scale));
            ExpandBoundsWithRadius(ref bMin, ref bMax, ctr, pad);
            return true;
        }

        private static void ExpandBounds(ref Vec3D bMin, ref Vec3D bMax, Vec3D pt)
        {
            if (pt.X < bMin.X) bMin.X = pt.X;
            if (pt.Y < bMin.Y) bMin.Y = pt.Y;
            if (pt.Z < bMin.Z) bMin.Z = pt.Z;
            if (pt.X > bMax.X) bMax.X = pt.X;
            if (pt.Y > bMax.Y) bMax.Y = pt.Y;
            if (pt.Z > bMax.Z) bMax.Z = pt.Z;
        }

        private static void ExpandBoundsWithRadius(ref Vec3D bMin, ref Vec3D bMax, Vec3D c, double r)
        {
            ExpandBounds(ref bMin, ref bMax, new Vec3D(c.X - r, c.Y - r, c.Z - r));
            ExpandBounds(ref bMin, ref bMax, new Vec3D(c.X + r, c.Y + r, c.Z + r));
        }

        /// <summary>
        /// Converts an AVEVA PDMS 12.1 SP4 / E3D binary .RVM model + scanned PSPEC metadata into one or more
        /// rich 3D BIM .IFC files (IFC2x3 Coordination View 2.0 or IFC4) with Revit (0,0) coordinate alignment,
        /// analytical pipe cylinders, curved elbow solids, reducers, valves, full spatial hierarchy, Pset_PdmsPipingCommon, and RGB Line Class colors.
        /// </summary>
        public static PdmsIfcExportStats ConvertRvmToIfcFile(
            string rvmFilePath,
            string targetIfcPath,
            IList<ScannedPipeLineClassItem> scannedPipes,
            IDictionary<string, LineClassRgb> classColors,
            PdmsIfcExportOptions options)
        {
            if (options == null) options = new PdmsIfcExportOptions();
            var stats = new PdmsIfcExportStats();
            if (string.IsNullOrEmpty(rvmFilePath) || !File.Exists(rvmFilePath))
                return stats;

            byte[] bytes = File.ReadAllBytes(rvmFilePath);
            if (bytes.Length < 64) return stats;

            var pipeToClass = BuildPipeToClassLookup(scannedPipes);
            var pipeToRawPspec = BuildPipeToRawPspecLookup(scannedPipes);

            List<ExtractedPipingElement> allElements = ParseRvmPipingElements(
                bytes, pipeToClass, pipeToRawPspec, classColors, options);

            if (allElements.Count == 0)
                return stats;

            // Compute ONE unified Revit (0,0) & Datum Elevation transform across ALL elements so multi-file exports stay aligned
            IfcCoordTransform xform = ComputeIfcCoordinateTransform(allElements, options, stats);

            if (options.SeparateFilePerLine)
            {
                string outDir = Path.GetDirectoryName(targetIfcPath) ?? ".";
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

                var byPipe = new Dictionary<string, List<ExtractedPipingElement>>(StringComparer.OrdinalIgnoreCase);
                foreach (var el in allElements)
                {
                    string key = string.IsNullOrEmpty(el.PipeName) ? "UNASSIGNED_PIPE" : el.PipeName;
                    List<ExtractedPipingElement> bucket;
                    if (!byPipe.TryGetValue(key, out bucket))
                    {
                        bucket = new List<ExtractedPipingElement>();
                        byPipe[key] = bucket;
                    }
                    bucket.Add(el);
                }

                foreach (var kv in byPipe)
                {
                    string safeFile = SanitizeFileName(kv.Key.TrimStart('/')) + ".ifc";
                    string filePath = Path.Combine(outDir, safeFile);
                    WriteSingleIfcFile(filePath, kv.Value, classColors, options, xform, stats);
                    stats.OutputFiles.Add(filePath);
                }
            }
            else
            {
                string outDir = Path.GetDirectoryName(targetIfcPath);
                if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                    Directory.CreateDirectory(outDir);

                WriteSingleIfcFile(targetIfcPath, allElements, classColors, options, xform, stats);
                stats.OutputFiles.Add(targetIfcPath);
            }

            return stats;
        }

        private sealed class RvmNodeFrame
        {
            public string Name;
            public string SiteName;
            public string ZoneName;
            public string PipeName;
            public string BranchName;
            public string LineClass;
            public string RawPspec;
            public bool IsSupportTree;
            public bool IsExcluded;
            public ExtractedPipingElement DirectElement;
        }

        private static List<ExtractedPipingElement> ParseRvmPipingElements(
            byte[] bytes,
            Dictionary<string, string> pipeToClass,
            Dictionary<string, string> pipeToRawPspec,
            IDictionary<string, LineClassRgb> classColors,
            PdmsIfcExportOptions options)
        {
            var results = new List<ExtractedPipingElement>();
            var stack = new List<RvmNodeFrame>();

            bool hasPipeFilter = options.SelectedPipeNames != null && options.SelectedPipeNames.Count > 0;
            HashSet<string> normFilter = null;
            if (hasPipeFilter)
            {
                normFilter = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string s in options.SelectedPipeNames)
                {
                    if (string.IsNullOrEmpty(s)) continue;
                    normFilter.Add(s.Trim());
                    normFilter.Add(s.Trim().TrimStart('/'));
                    normFilter.Add("/" + s.Trim().TrimStart('/'));
                }
            }

            int pos = 0;
            while (pos + 20 <= bytes.Length)
            {
                string tag = ReadChunkTag(bytes, pos);
                int nextPos = (int)ReadU32BE(bytes, pos + 16);
                if (nextPos <= pos || nextPos > bytes.Length) break;
                if (tag == "COLR" || tag == "END:") break;

                if (tag == "CNTB" && pos + 36 <= nextPos)
                {
                    string name = ReadCntbName(bytes, pos, nextPos);
                    int depth = stack.Count;
                    RvmNodeFrame parent = depth > 0 ? stack[depth - 1] : null;

                    var frame = new RvmNodeFrame
                    {
                        Name = name,
                        SiteName = parent != null ? parent.SiteName : "",
                        ZoneName = parent != null ? parent.ZoneName : "",
                        PipeName = parent != null ? parent.PipeName : "",
                        BranchName = parent != null ? parent.BranchName : "",
                        LineClass = parent != null ? parent.LineClass : "",
                        RawPspec = parent != null ? parent.RawPspec : "",
                        IsSupportTree = parent != null && parent.IsSupportTree,
                        IsExcluded = parent != null && parent.IsExcluded
                    };

                    string clsMatch = "";
                    bool isKnownPipe = string.IsNullOrEmpty(frame.PipeName) && TryLookupPipe(pipeToClass, name, out clsMatch);

                    if (isKnownPipe)
                    {
                        frame.PipeName = name;
                        frame.LineClass = clsMatch;
                        string rp;
                        if (TryLookupPipe(pipeToRawPspec, name, out rp))
                            frame.RawPspec = rp;
                        if (string.IsNullOrEmpty(frame.SiteName)) frame.SiteName = "/PIPING";
                        if (string.IsNullOrEmpty(frame.ZoneName)) frame.ZoneName = "/PIPING-ZONE";

                        if (hasPipeFilter && !normFilter.Contains(name))
                            frame.IsExcluded = true;
                    }
                    else if (parent != null && !string.IsNullOrEmpty(parent.PipeName) && string.IsNullOrEmpty(parent.BranchName) && !frame.IsSupportTree)
                    {
                        frame.BranchName = name;
                    }
                    else if (depth == 0)
                    {
                        frame.SiteName = string.IsNullOrEmpty(name) ? "/SITE" : name;
                    }
                    else if (depth == 1 && string.IsNullOrEmpty(frame.PipeName))
                    {
                        // Support single-ZONE RVM export when pipeToClass was not pre-scanned (pipe name has explicit inch quote e.g. /6"-P-1001)
                        bool looksLikePipeAtDepth1 = (pipeToClass == null || pipeToClass.Count == 0) &&
                            !string.IsNullOrEmpty(name) && name.Contains("\"");
                        if (looksLikePipeAtDepth1)
                        {
                            frame.ZoneName = string.IsNullOrEmpty(frame.SiteName) ? "/PIPING-ZONE" : frame.SiteName;
                            frame.PipeName = name;
                            frame.LineClass = LineClassColorManager.ExtractLineClass("", name, "");
                            if (hasPipeFilter && !normFilter.Contains(name))
                                frame.IsExcluded = true;
                        }
                        else
                        {
                            frame.ZoneName = string.IsNullOrEmpty(name) ? "/ZONE" : name;
                            string zu = frame.ZoneName.ToUpperInvariant();
                            if (zu.Contains("SUPP") || zu.Contains("STRU"))
                                frame.IsSupportTree = true;
                        }
                    }
                    else if (depth >= 2 && string.IsNullOrEmpty(frame.PipeName))
                    {
                        string guessed = LineClassColorManager.ExtractLineClass("", name, "");
                        if (!frame.IsSupportTree && (!string.Equals(guessed, "UNCLASSIFIED", StringComparison.OrdinalIgnoreCase) || name.Contains("\"") || name.Contains("-")))
                        {
                            frame.PipeName = name;
                            frame.LineClass = guessed;
                        }
                        else
                        {
                            frame.IsSupportTree = true;
                            frame.PipeName = name;
                            frame.LineClass = "SUPPORT";
                        }

                        if (frame.IsSupportTree && !options.IncludeSupports)
                            frame.IsExcluded = true;

                        // Suppress raw PDMS symbolic ATTA cubes in RVM so pipes stay 100% clean (clean hidden metadata pins are emitted below)
                        if (options.IncludeAttaSupportMarkers && !string.IsNullOrEmpty(name) &&
                            (name.StartsWith("ATTA ", StringComparison.OrdinalIgnoreCase) || name.IndexOf("/ATTA", StringComparison.OrdinalIgnoreCase) >= 0))
                            frame.IsExcluded = true;

                        if (hasPipeFilter && !frame.IsSupportTree && !normFilter.Contains(name))
                            frame.IsExcluded = true;
                    }

                    stack.Add(frame);
                }
                else if (tag == "PRIM" && stack.Count > 0 && pos + 104 <= nextPos)
                {
                    RvmNodeFrame top = stack[stack.Count - 1];
                    if (!top.IsExcluded)
                    {
                        RvmPrimData prim = ParsePrimChunk(bytes, pos, nextPos);
                        if (prim != null)
                        {
                            if (top.DirectElement == null)
                            {
                                string compCat = ClassifyComponentCategory(top.Name, top.BranchName, top.IsSupportTree);
                                string elemName = top.Name;
                                if (!string.IsNullOrEmpty(top.BranchName) && string.Equals(top.Name, top.BranchName, StringComparison.OrdinalIgnoreCase))
                                {
                                    compCat = "TUBE";
                                    elemName = "TUBE of " + top.BranchName;
                                }

                                top.DirectElement = new ExtractedPipingElement
                                {
                                    SiteName = string.IsNullOrEmpty(top.SiteName) ? "/PIPING" : top.SiteName,
                                    ZoneName = string.IsNullOrEmpty(top.ZoneName) ? "/PIPING-ZONE" : top.ZoneName,
                                    PipeName = string.IsNullOrEmpty(top.PipeName) ? top.Name : top.PipeName,
                                    BranchName = string.IsNullOrEmpty(top.BranchName) ? top.PipeName : top.BranchName,
                                    ElementName = elemName,
                                    ComponentCategory = compCat,
                                    LineClass = string.IsNullOrEmpty(top.LineClass) ? "UNCLASSIFIED" : top.LineClass,
                                    RawPspec = top.RawPspec ?? ""
                                };
                                results.Add(top.DirectElement);
                            }
                            top.DirectElement.Primitives.Add(prim);
                        }
                    }
                }
                else if (tag == "CNTE")
                {
                    if (stack.Count > 0)
                        stack.RemoveAt(stack.Count - 1);
                }

                pos = nextPos;
            }

            return results;
        }

        private static string ClassifyComponentCategory(string cntbName, string branchName, bool isSupport)
        {
            if (isSupport) return "PIPE_SUPPORT";
            string u = (cntbName ?? "").Trim().ToUpperInvariant();
            if (u.StartsWith("ELBO") || u.StartsWith("BEND")) return "ELBOW";
            if (u.StartsWith("TEE") || u.StartsWith("OLET") || u.StartsWith("CROS")) return "TEE";
            if (u.StartsWith("REDU")) return "REDUCER";
            if (u.StartsWith("FLAN") || u.StartsWith("FBLI") || u.StartsWith("LJSE")) return "FLANGE";
            if (u.StartsWith("GASK")) return "GASKET";
            if (u.StartsWith("VALV") || u.StartsWith("VTWA") || u.StartsWith("VFWA")) return "VALVE";
            if (u.StartsWith("INST") || u.StartsWith("FILT") || u.StartsWith("TRAP") || u.StartsWith("VENT")) return "INSTRUMENT";
            if (u.StartsWith("CAP") || u.StartsWith("CLOS")) return "CAP";
            if (u.StartsWith("ATTA") || u.StartsWith("SUPP")) return "PIPE_SUPPORT";
            if (u.StartsWith("TUBI") || (!string.IsNullOrEmpty(branchName) && string.Equals(cntbName, branchName, StringComparison.OrdinalIgnoreCase)))
                return "TUBE";
            return "FITTING";
        }

        private static RvmPrimData ParsePrimChunk(byte[] bytes, int pos, int nextPos)
        {
            int kind = (int)ReadU32BE(bytes, pos + 28);
            if (kind < 1 || kind > 11 || kind == 10)
                return null;

            var p = new RvmPrimData { Kind = kind };
            for (int i = 0; i < 12; i++)
                p.Mat[i] = ReadF32BE(bytes, pos + 32 + i * 4);

            int paramOff = pos + 104;
            int remBytes = nextPos - paramOff;
            if (remBytes < 4) return null;

            if (kind == 11)
            {
                // Faceted polygon mesh group
                var polys = new List<List<Vec3D>>();
                int cur = paramOff;
                if (cur + 4 > nextPos) return null;
                uint numPolys = ReadU32BE(bytes, cur);
                cur += 4;

                for (uint pi = 0; pi < numPolys && cur + 4 <= nextPos; pi++)
                {
                    uint numContours = ReadU32BE(bytes, cur);
                    cur += 4;
                    for (uint ci = 0; ci < numContours && cur + 4 <= nextPos; ci++)
                    {
                        uint numVerts = ReadU32BE(bytes, cur);
                        cur += 4;
                        int needed = (int)numVerts * 24;
                        if (numVerts > 10000 || cur + needed > nextPos)
                        {
                            cur = nextPos;
                            break;
                        }

                        if (ci == 0 && numVerts >= 3)
                        {
                            var ring = new List<Vec3D>((int)numVerts);
                            for (uint vi = 0; vi < numVerts; vi++)
                            {
                                int vOff = cur + (int)vi * 24;
                                double lx = ReadF32BE(bytes, vOff);
                                double ly = ReadF32BE(bytes, vOff + 4);
                                double lz = ReadF32BE(bytes, vOff + 8);
                                ring.Add(TransformToWorldMm(p.Mat, lx, ly, lz));
                            }
                            polys.Add(ring);
                        }
                        cur += needed;
                    }
                }
                if (polys.Count == 0) return null;
                p.FacetPolygons = polys;
                return p;
            }

            int floatCount = remBytes / 4;
            p.Params = new float[floatCount];
            for (int i = 0; i < floatCount; i++)
                p.Params[i] = ReadF32BE(bytes, paramOff + i * 4);

            return p;
        }

        private static Vec3D TransformToWorldMm(float[] m, double lx, double ly, double lz)
        {
            // Verified column-major 3x4 RVM matrix: 3x3 columns are scaled by 0.001 (mm->m) and translation (m[9..11]) is in meters.
            // Multiplying by 1000.0 yields exact millimeter world coordinates (East, North, Up).
            double wx = 1000.0 * (m[0] * lx + m[3] * ly + m[6] * lz + m[9]);
            double wy = 1000.0 * (m[1] * lx + m[4] * ly + m[7] * lz + m[10]);
            double wz = 1000.0 * (m[2] * lx + m[5] * ly + m[8] * lz + m[11]);
            return new Vec3D(wx, wy, wz);
        }

        private static void ExtractWorldAxes(float[] m, out Vec3D axisX, out Vec3D axisZ, out double scaleFactor)
        {
            Vec3D c0 = new Vec3D(m[0] * 1000.0, m[1] * 1000.0, m[2] * 1000.0);
            Vec3D c2 = new Vec3D(m[6] * 1000.0, m[7] * 1000.0, m[8] * 1000.0);
            double s = c2.Length;
            scaleFactor = s > 1e-6 ? s : 1.0;
            axisX = c0.Normalize();
            axisZ = c2.Normalize();
            // Ensure strict orthogonality for IFC Axis2Placement3D
            Vec3D y = Vec3D.Cross(axisZ, axisX);
            if (y.Length < 1e-6)
            {
                Vec3D fallback = Math.Abs(axisZ.Z) < 0.9 ? new Vec3D(0, 0, 1) : new Vec3D(1, 0, 0);
                y = Vec3D.Cross(axisZ, fallback);
            }
            y = y.Normalize();
            axisX = Vec3D.Cross(y, axisZ).Normalize();
        }

        private sealed class IfcStepBuilder
        {
            private readonly StreamWriter _sw;
            private int _nextId = 1;

            public IfcStepBuilder(StreamWriter sw)
            {
                _sw = sw;
            }

            public int Add(string entityDef)
            {
                int id = _nextId++;
                _sw.Write('#');
                _sw.Write(id);
                _sw.Write('=');
                _sw.Write(entityDef);
                _sw.WriteLine(';');
                return id;
            }

            public static string F(double v)
            {
                if (Math.Abs(v) < 1e-7) return "0.";
                string s = v.ToString("0.###", CultureInfo.InvariantCulture);
                if (s.IndexOf('.') < 0) s += ".";
                return s;
            }

            public static string FN(double v)
            {
                if (Math.Abs(v) < 1e-9) return "0.";
                string s = v.ToString("0.######", CultureInfo.InvariantCulture);
                if (s.IndexOf('.') < 0) s += ".";
                return s;
            }
        }

        private static void WriteSingleIfcFile(
            string filePath,
            List<ExtractedPipingElement> elements,
            IDictionary<string, LineClassRgb> classColors,
            PdmsIfcExportOptions options,
            IfcCoordTransform xform,
            PdmsIfcExportStats stats)
        {
            int radialSides = options.MeshQuality <= 0 ? 8 : (options.MeshQuality >= 2 ? 18 : 12);
            string schema = options.UseIfc4 ? "IFC4" : "IFC2X3";

            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
            using (var sw = new StreamWriter(fs, Encoding.ASCII))
            {
                string stamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                string escFile = EscapeStepString(Path.GetFileName(filePath));
                string escProj = EscapeStepString(options.ProjectName ?? "PDMS Piping BIM Model");
                string escOrg = EscapeStepString(options.OrganizationName ?? "Vista Faraz Bam Co.");
                string escAuthor = EscapeStepString(options.AuthorEmail ?? LineClassColorManager.DeveloperEmail);

                sw.WriteLine("ISO-10303-21;");
                sw.WriteLine("HEADER;");
                sw.WriteLine("FILE_DESCRIPTION(('ViewDefinition [CoordinationView_V2.0]','AVEVA PDMS 3D Piping IFC Export - Supported by Vista Faraz Bam Co.'),'2;1');");
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "FILE_NAME('{0}','{1}',('{2}'),('{3}'),'PipingTools PDMS IFC Exporter','AVEVA PDMS 12.1 SP4 / PipingTools','');",
                    escFile, stamp, escAuthor, escOrg));
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "FILE_SCHEMA(('{0}'));", schema));
                sw.WriteLine("ENDSEC;");
                sw.WriteLine("DATA;");

                var b = new IfcStepBuilder(sw);

                // Core OwnerHistory, Units (Millimetre, Radian), World Coordinate System & Representation Contexts
                int idPerson = b.Add(string.Format("IFCPERSON($,'Sadeghi','Eshaq',$,$,$,$,('{0}'))", escAuthor));
                int idOrg = b.Add(string.Format("IFCORGANIZATION($,'{0}','Supported by Vista Faraz Bam Co.',$,$)", escOrg));
                int idPAndO = b.Add(string.Format("IFCPERSONANDORGANIZATION(#{0},#{1},$)", idPerson, idOrg));
                int idApp = b.Add(string.Format("IFCAPPLICATION(#{0},'1.1','PipingTools PDMS IFC Exporter','PipingTools_PDMS_IFC')", idOrg));
                int unixTs = (int)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                int idOwnHist = b.Add(string.Format(CultureInfo.InvariantCulture,
                    "IFCOWNERHISTORY(#{0},#{1},$,.ADDED.,$,#{0},#{1},{2})", idPAndO, idApp, unixTs));

                int idOrigin = b.Add("IFCCARTESIANPOINT((0.,0.,0.))");
                int idDirZ = b.Add("IFCDIRECTION((0.,0.,1.))");
                int idDirX = b.Add("IFCDIRECTION((1.,0.,0.))");
                int idOrigin2D = b.Add("IFCCARTESIANPOINT((0.,0.))");
                int idDirX2D = b.Add("IFCDIRECTION((1.,0.))");
                int idAxis2D = b.Add(string.Format("IFCAXIS2PLACEMENT2D(#{0},#{1})", idOrigin2D, idDirX2D));
                int idWorldAxis = b.Add(string.Format("IFCAXIS2PLACEMENT3D(#{0},#{1},#{2})", idOrigin, idDirZ, idDirX));
                int idWorldPlacement = b.Add(string.Format("IFCLOCALPLACEMENT($,#{0})", idWorldAxis));

                // True North direction on Geometric Context (accounts for optional PlanRotationDeg)
                double tnX = -xform.SinA;
                double tnY = xform.CosA;
                int idTrueNorth = b.Add(string.Format("IFCDIRECTION(({0},{1}))", IfcStepBuilder.FN(tnX), IfcStepBuilder.FN(tnY)));
                int idGeomCtx = b.Add(string.Format("IFCGEOMETRICREPRESENTATIONCONTEXT($,'Model',3,1.E-05,#{0},#{1})", idWorldAxis, idTrueNorth));
                int idBodyCtx = b.Add(string.Format("IFCGEOMETRICREPRESENTATIONSUBCONTEXT('Body','Model',*,*,*,*,#{0},$,.MODEL_VIEW.,$)", idGeomCtx));

                int idUnitLen = b.Add("IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.)");
                int idUnitArea = b.Add("IFCSIUNIT(*,.AREAUNIT.,$,.SQUARE_METRE.)");
                int idUnitVol = b.Add("IFCSIUNIT(*,.VOLUMEUNIT.,$,.CUBIC_METRE.)");
                int idUnitAng = b.Add("IFCSIUNIT(*,.PLANEANGLEUNIT.,$,.RADIAN.)");
                int idUnits = b.Add(string.Format("IFCUNITASSIGNMENT((#{0},#{1},#{2},#{3}))", idUnitLen, idUnitArea, idUnitVol, idUnitAng));

                // Official IFC4 Georeferencing (IfcProjectedCRS + IfcMapConversion) for UTM Shared Coordinates!
                if (options.UseIfc4 && xform.IsUtmSharedMode)
                {
                    string epsg = ResolveUtmEpsgCode(xform.UtmZone);
                    string crsDesc = "WGS 84 / UTM zone " + (string.IsNullOrEmpty(xform.UtmZone) ? "39N" : xform.UtmZone);
                    int idCrs = b.Add(string.Format("IFCPROJECTEDCRS('{0}','{1}','WGS84','WGS84','UTM','{2}',#{3})",
                        EscapeStepString(epsg), EscapeStepString(crsDesc), EscapeStepString(xform.UtmZone ?? "39N"), idUnitLen));
                    b.Add(string.Format("IFCMAPCONVERSION(#{0},#{1},{2},{3},{4},{5},{6},1.)",
                        idGeomCtx, idCrs,
                        IfcStepBuilder.F(xform.SitePlacementEMm),
                        IfcStepBuilder.F(xform.SitePlacementNMm),
                        IfcStepBuilder.F(xform.SitePlacementZMm),
                        IfcStepBuilder.FN(xform.CosA),
                        IfcStepBuilder.FN(xform.SinA)));
                }

                // Site Placement: in UTM Shared Coordinates with Site Local Placement, put exact UTM on IFCSITE ObjectPlacement
                // and make Building, Storeys & Piping Elements relative to IFCSITE so Revit reads UTM Shared Coordinates cleanly!
                int idSitePlacement = idWorldPlacement;
                int idElementPlacement = idWorldPlacement;
                if (xform.IsUtmSharedMode && (Math.Abs(xform.SitePlacementEMm) > 0.1 || Math.Abs(xform.SitePlacementNMm) > 0.1 || Math.Abs(xform.SitePlacementZMm) > 0.1))
                {
                    int idSitePt = b.Add(string.Format("IFCCARTESIANPOINT(({0},{1},{2}))",
                        IfcStepBuilder.F(xform.SitePlacementEMm),
                        IfcStepBuilder.F(xform.SitePlacementNMm),
                        IfcStepBuilder.F(xform.SitePlacementZMm)));
                    int idSiteAxis = b.Add(string.Format("IFCAXIS2PLACEMENT3D(#{0},#{1},#{2})", idSitePt, idDirZ, idDirX));
                    idSitePlacement = b.Add(string.Format("IFCLOCALPLACEMENT($,#{0})", idSiteAxis));
                    idElementPlacement = b.Add(string.Format("IFCLOCALPLACEMENT(#{0},#{1})", idSitePlacement, idWorldAxis));
                }

                int idProject = b.Add(string.Format("IFCPROJECT('{0}',#{1},'{2}','PDMS 3D Piping BIM Export',$,$,$,(#{3}),#{4})",
                    MakeIfcGuid("PROJ:" + escProj), idOwnHist, escProj, idGeomCtx, idUnits));

                int idSite = b.Add(string.Format("IFCSITE('{0}',#{1},'Plant Site',$,$,#{2},$,$,.ELEMENT.,$,$,$,$,$)",
                    MakeIfcGuid("SITE:MAIN"), idOwnHist, idSitePlacement));
                int idBuilding = b.Add(string.Format("IFCBUILDING('{0}',#{1},'Piping Plant',$,$,#{2},$,$,.ELEMENT.,$,$,$)",
                    MakeIfcGuid("BLDG:MAIN"), idOwnHist, idElementPlacement));

                b.Add(string.Format("IFCRELAGGREGATES('{0}',#{1},$,$,#{2},(#{3}))",
                    MakeIfcGuid("REL:PROJ_SITE"), idOwnHist, idProject, idSite));
                b.Add(string.Format("IFCRELAGGREGATES('{0}',#{1},$,$,#{2},(#{3}))",
                    MakeIfcGuid("REL:SITE_BLDG"), idOwnHist, idSite, idBuilding));

                // Cache Surface Styles by Line Class (1 shared style per Line Class)
                var classStyleRef = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                // Cache CircleProfileDef by rounded radius (avoids repeating #IFCCIRCLEPROFILEDEF 12,000 times!)
                var circleProfileCache = new Dictionary<int, int>();
                // Cache Zone -> IfcBuildingStorey & list of element IDs
                var zoneStoreyIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var zoneElements = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                // Group elements by Pipe Line -> IfcSystem & shared Pset per (Branch, ComponentCategory)
                var pipeSystemElements = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                var psetGroupElements = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                var psetGroupMeta = new Dictionary<string, ExtractedPipingElement>(StringComparer.OrdinalIgnoreCase);

                int elemCounter = 0;

                foreach (var el in elements)
                {
                    if (el.Primitives == null || el.Primitives.Count == 0) continue;

                    string cls = NormalizeClass(el.LineClass);
                    if (string.Equals(cls, "SUPPORT", StringComparison.OrdinalIgnoreCase))
                    {
                        // Steel Grey-Blue for Pipe Supports unless overridden
                        if (classColors == null || !classColors.ContainsKey("SUPPORT"))
                        {
                            if (!classStyleRef.ContainsKey("SUPPORT"))
                                classStyleRef["SUPPORT"] = CreateIfcSurfaceStyle(b, "SUPPORT", new LineClassRgb(245, 158, 11), options.UseIfc4);
                        }
                    }

                    int styleAssignOrSurfId;
                    if (!classStyleRef.TryGetValue(cls, out styleAssignOrSurfId))
                    {
                        LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, classColors);
                        styleAssignOrSurfId = CreateIfcSurfaceStyle(b, cls, rgb, options.UseIfc4);
                        classStyleRef[cls] = styleAssignOrSurfId;
                    }

                    var sweptSolidIds = new List<int>();
                    var brepSolidIds = new List<int>();
                    double elMaxOdMm = 0.0;
                    double elMinRevitZ = double.MaxValue;
                    double elMaxRevitZ = double.MinValue;

                    foreach (var prim in el.Primitives)
                    {
                        if (prim.Kind == 8 && prim.Params != null && prim.Params.Length >= 2)
                        {
                            // Analytical Cylinder!
                            double rad = prim.Params[0];
                            double h = prim.Params[1];
                            if (rad > 0.2 && h > 0.2)
                            {
                                Vec3D axX, axZ;
                                double scale;
                                ExtractWorldAxes(prim.Mat, out axX, out axZ, out scale);
                                axX = xform.ApplyDirection(axX);
                                axZ = xform.ApplyDirection(axZ);
                                rad *= scale;
                                h *= scale;

                                if (rad * 2.0 > elMaxOdMm) elMaxOdMm = rad * 2.0;

                                int radKey = (int)Math.Round(rad * 100.0);
                                int profId;
                                if (!circleProfileCache.TryGetValue(radKey, out profId))
                                {
                                    profId = b.Add(string.Format("IFCCIRCLEPROFILEDEF(.AREA.,$,#{0},{1})",
                                        idAxis2D, IfcStepBuilder.F(rad)));
                                    circleProfileCache[radKey] = profId;
                                }

                                Vec3D startPt = xform.ApplyPoint(TransformToWorldMm(prim.Mat, 0.0, 0.0, -0.5 * prim.Params[1]));
                                Vec3D endPt = xform.ApplyPoint(TransformToWorldMm(prim.Mat, 0.0, 0.0, 0.5 * prim.Params[1]));
                                double zLow = Math.Min(startPt.Z, endPt.Z) - rad;
                                double zHigh = Math.Max(startPt.Z, endPt.Z) + rad;
                                if (zLow < elMinRevitZ) elMinRevitZ = zLow;
                                if (zHigh > elMaxRevitZ) elMaxRevitZ = zHigh;

                                int ptId = b.Add(string.Format("IFCCARTESIANPOINT(({0},{1},{2}))",
                                    IfcStepBuilder.F(startPt.X), IfcStepBuilder.F(startPt.Y), IfcStepBuilder.F(startPt.Z)));
                                int dzId = b.Add(string.Format("IFCDIRECTION(({0},{1},{2}))",
                                    IfcStepBuilder.FN(axZ.X), IfcStepBuilder.FN(axZ.Y), IfcStepBuilder.FN(axZ.Z)));
                                int dxId = b.Add(string.Format("IFCDIRECTION(({0},{1},{2}))",
                                    IfcStepBuilder.FN(axX.X), IfcStepBuilder.FN(axX.Y), IfcStepBuilder.FN(axX.Z)));
                                int placeId = b.Add(string.Format("IFCAXIS2PLACEMENT3D(#{0},#{1},#{2})", ptId, dzId, dxId));
                                int solidId = b.Add(string.Format("IFCEXTRUDEDAREASOLID(#{0},#{1},#{2},{3})",
                                    profId, placeId, idDirZ, IfcStepBuilder.F(h)));
                                b.Add(string.Format("IFCSTYLEDITEM(#{0},(#{1}),$)", solidId, styleAssignOrSurfId));

                                sweptSolidIds.Add(solidId);
                                stats.AnalyticalSolids++;
                                stats.ExportedSolids++;
                            }
                        }
                        else if (prim.Kind == 2 && prim.Params != null && prim.Params.Length >= 3)
                        {
                            // Analytical Box!
                            double xl = prim.Params[0];
                            double yl = prim.Params[1];
                            double zl = prim.Params[2];
                            if (xl > 0.2 && yl > 0.2 && zl > 0.2)
                            {
                                Vec3D axX, axZ;
                                double scale;
                                ExtractWorldAxes(prim.Mat, out axX, out axZ, out scale);
                                axX = xform.ApplyDirection(axX);
                                axZ = xform.ApplyDirection(axZ);
                                xl *= scale;
                                yl *= scale;
                                zl *= scale;

                                int profId = b.Add(string.Format("IFCRECTANGLEPROFILEDEF(.AREA.,$,#{0},{1},{2})",
                                    idAxis2D, IfcStepBuilder.F(xl), IfcStepBuilder.F(yl)));
                                Vec3D startPt = xform.ApplyPoint(TransformToWorldMm(prim.Mat, 0.0, 0.0, -0.5 * prim.Params[2]));
                                Vec3D endPt = xform.ApplyPoint(TransformToWorldMm(prim.Mat, 0.0, 0.0, 0.5 * prim.Params[2]));
                                double zLow = Math.Min(startPt.Z, endPt.Z);
                                double zHigh = Math.Max(startPt.Z, endPt.Z);
                                if (zLow < elMinRevitZ) elMinRevitZ = zLow;
                                if (zHigh > elMaxRevitZ) elMaxRevitZ = zHigh;

                                int ptId = b.Add(string.Format("IFCCARTESIANPOINT(({0},{1},{2}))",
                                    IfcStepBuilder.F(startPt.X), IfcStepBuilder.F(startPt.Y), IfcStepBuilder.F(startPt.Z)));
                                int dzId = b.Add(string.Format("IFCDIRECTION(({0},{1},{2}))",
                                    IfcStepBuilder.FN(axZ.X), IfcStepBuilder.FN(axZ.Y), IfcStepBuilder.FN(axZ.Z)));
                                int dxId = b.Add(string.Format("IFCDIRECTION(({0},{1},{2}))",
                                    IfcStepBuilder.FN(axX.X), IfcStepBuilder.FN(axX.Y), IfcStepBuilder.FN(axX.Z)));
                                int placeId = b.Add(string.Format("IFCAXIS2PLACEMENT3D(#{0},#{1},#{2})", ptId, dzId, dxId));
                                int solidId = b.Add(string.Format("IFCEXTRUDEDAREASOLID(#{0},#{1},#{2},{3})",
                                    profId, placeId, idDirZ, IfcStepBuilder.F(zl)));
                                b.Add(string.Format("IFCSTYLEDITEM(#{0},(#{1}),$)", solidId, styleAssignOrSurfId));

                                sweptSolidIds.Add(solidId);
                                stats.AnalyticalSolids++;
                                stats.ExportedSolids++;
                            }
                        }
                        else
                        {
                            List<List<Vec3D>> faces = TessellatePrimitiveToWorldPolygons(prim, radialSides);
                            if (faces != null && faces.Count >= 3)
                            {
                                var xFaces = new List<List<Vec3D>>(faces.Count);
                                foreach (var ring in faces)
                                {
                                    var xRing = new List<Vec3D>(ring.Count);
                                    foreach (var pt in ring)
                                    {
                                        Vec3D tp = xform.ApplyPoint(pt);
                                        if (tp.Z < elMinRevitZ) elMinRevitZ = tp.Z;
                                        if (tp.Z > elMaxRevitZ) elMaxRevitZ = tp.Z;
                                        xRing.Add(tp);
                                    }
                                    xFaces.Add(xRing);
                                }
                                int brepId = WriteFacetedBrep(b, xFaces);
                                if (brepId > 0)
                                {
                                    b.Add(string.Format("IFCSTYLEDITEM(#{0},(#{1}),$)", brepId, styleAssignOrSurfId));
                                    brepSolidIds.Add(brepId);
                                    stats.BrepSolids++;
                                    stats.ExportedSolids++;
                                }
                            }
                        }
                    }

                    if (sweptSolidIds.Count == 0 && brepSolidIds.Count == 0)
                        continue;

                    var repIds = new List<int>(2);
                    if (sweptSolidIds.Count > 0)
                    {
                        repIds.Add(b.Add(string.Format("IFCSHAPEREPRESENTATION(#{0},'Body','SweptSolid',({1}))",
                            idBodyCtx, JoinRefs(sweptSolidIds))));
                    }
                    if (brepSolidIds.Count > 0)
                    {
                        repIds.Add(b.Add(string.Format("IFCSHAPEREPRESENTATION(#{0},'Body','Brep',({1}))",
                            idBodyCtx, JoinRefs(brepSolidIds))));
                    }

                    int prodShapeId = b.Add(string.Format("IFCPRODUCTDEFINITIONSHAPE($,$,({0}))", JoinRefs(repIds)));
                    elemCounter++;
                    string guid = MakeIfcGuid("EL:" + elemCounter + ":" + el.PipeName + ":" + el.ElementName);
                    string escName = EscapeStepString(el.ElementName);

                    double bopRevitMm = elMinRevitZ < 1e15 ? elMinRevitZ : 0.0;
                    double clRevitMm = (elMinRevitZ < 1e15 && elMaxRevitZ > -1e15) ? 0.5 * (elMinRevitZ + elMaxRevitZ) : 0.0;
                    double bopPdmsMm = xform.IsIdentity ? bopRevitMm : (bopRevitMm - xform.TargetBaseElMm + xform.OriginZMm);
                    string descRaw = string.Format(CultureInfo.InvariantCulture,
                        "Line: {0} | Class: {1} | OD: {2:0.#}mm | BOP: {3:+0.000;-0.000;0.000}m | PDMS_EL: {4:+0.000;-0.000;0.000}m",
                        el.PipeName, cls, elMaxOdMm, bopRevitMm / 1000.0, bopPdmsMm / 1000.0);
                    string escDesc = EscapeStepString(descRaw);
                    string escType = EscapeStepString(el.ComponentCategory);
                    string escTag = EscapeStepString(el.PipeName);

                    string ifcEntity = ResolveIfcProductEntityName(el.ComponentCategory, options.UseIfc4);
                    int elemId;
                    if (ifcEntity == "IFCBUILDINGELEMENTPROXY")
                    {
                        elemId = b.Add(string.Format("IFCBUILDINGELEMENTPROXY('{0}',#{1},'{2}','{3}','{4}',#{5},#{6},'{7}',.ELEMENT.)",
                            guid, idOwnHist, escName, escDesc, escType, idElementPlacement, prodShapeId, escTag));
                    }
                    else
                    {
                        elemId = b.Add(string.Format(options.UseIfc4
                            ? "{0}('{1}',#{2},'{3}','{4}','{5}',#{6},#{7},'{8}',$)"
                            : "{0}('{1}',#{2},'{3}','{4}','{5}',#{6},#{7},'{8}')",
                            ifcEntity, guid, idOwnHist, escName, escDesc, escType, idElementPlacement, prodShapeId, escTag));
                    }

                    stats.ExportedElements++;

                    // Spatial Storey (PDMS ZONE) placed relative to Site Placement at TargetRevitBaseElMm
                    string zKey = string.IsNullOrEmpty(el.ZoneName) ? "/PIPING-ZONE" : el.ZoneName;
                    int storeyId;
                    if (!zoneStoreyIds.TryGetValue(zKey, out storeyId))
                    {
                        storeyId = b.Add(string.Format("IFCBUILDINGSTOREY('{0}',#{1},'{2}','PDMS Zone',$,#{3},$,$,.ELEMENT.,{4})",
                            MakeIfcGuid("ZONE:" + zKey), idOwnHist, EscapeStepString(zKey), idElementPlacement,
                            IfcStepBuilder.F(xform.IsIdentity ? 0.0 : xform.TargetBaseElMm)));
                        zoneStoreyIds[zKey] = storeyId;
                        zoneElements[zKey] = new List<int>();
                    }
                    zoneElements[zKey].Add(elemId);

                    // Pipe System (PDMS PIPE)
                    string pKey = string.IsNullOrEmpty(el.PipeName) ? "/UNASSIGNED-PIPE" : el.PipeName;
                    List<int> sysList;
                    if (!pipeSystemElements.TryGetValue(pKey, out sysList))
                    {
                        sysList = new List<int>();
                        pipeSystemElements[pKey] = sysList;
                    }
                    sysList.Add(elemId);

                    // Shared Pset bucket per (Pipe, Branch, ComponentCategory, LineClass)
                    string psetKey = pKey + "|" + el.BranchName + "|" + el.ComponentCategory + "|" + cls;
                    List<int> psetElems;
                    if (!psetGroupElements.TryGetValue(psetKey, out psetElems))
                    {
                        psetElems = new List<int>();
                        psetGroupElements[psetKey] = psetElems;
                        psetGroupMeta[psetKey] = el;
                    }
                    psetElems.Add(elemId);
                }

                // Emit PDMS Pipe Support ATTA Markers (tiny 6mm invisible pin strictly INSIDE pipe centerline so ZERO ugly cubes show up,
                // while Autodesk Revit reads exact 3D position, PipeDir & Pset_PdmsSupportAtta with 0.000mm accuracy!)
                if (options.IncludeAttaSupportMarkers && options.SupportAttas != null && options.SupportAttas.Count > 0)
                {
                    var attaRepo = new VfrPipeSupport.Core.Data.StandardSupportRepository();
                    int attaStyleId = CreateIfcSurfaceStyle(b, "PDMS_ATTA_SUPPORT", new LineClassRgb(249, 115, 22), options.UseIfc4);
                    int attaRectProf = b.Add(string.Format("IFCRECTANGLEPROFILEDEF(.AREA.,$,#{0},6.,6.)", idAxis2D));

                    HashSet<string> pipeFilterSet = null;
                    if (options.SelectedPipeNames != null && options.SelectedPipeNames.Count > 0)
                    {
                        pipeFilterSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string s in options.SelectedPipeNames)
                        {
                            if (string.IsNullOrEmpty(s)) continue;
                            pipeFilterSet.Add(s.Trim());
                            pipeFilterSet.Add(s.Trim().TrimStart('/'));
                            pipeFilterSet.Add("/" + s.Trim().TrimStart('/'));
                        }
                    }

                    string attaZoneKey = "/PDMS-SUPPORT-ATTAS";
                    int attaSerial = 1;
                    foreach (var atta in options.SupportAttas)
                    {
                        if (atta == null) continue;
                        if (pipeFilterSet != null && !string.IsNullOrEmpty(atta.PipeName) && !pipeFilterSet.Contains(atta.PipeName))
                            continue;

                        ParsedAttaSupportSpec parsed = AttaAutoSupportParser.ParseAtta(attaRepo, atta, 500.0, attaSerial++);
                        Vec3D posL = xform.ApplyPoint(new Vec3D(atta.PositionMm.X, atta.PositionMm.Y, atta.PositionMm.Z));
                        Vec3D dirL = xform.ApplyDirection(new Vec3D(atta.PipeDir.X, atta.PipeDir.Y, atta.PipeDir.Z));

                        // Build a transformed clone so Description carries the exact post-transform pipe direction
                        var xAtta = new ScannedAttaSupportItem
                        {
                            AttaRef = atta.AttaRef,
                            AttaName = atta.AttaName,
                            Stex = atta.Stex,
                            PipeName = atta.PipeName,
                            BranchName = atta.BranchName,
                            LineClass = atta.LineClass,
                            NpsSize = parsed.NpsSize,
                            NominalBoreMm = atta.NominalBoreMm,
                            PositionMm = new VfrPipeSupport.Core.Models.Vector3D(posL.X, posL.Y, posL.Z),
                            PipeDir = new VfrPipeSupport.Core.Models.Vector3D(dirL.X, dirL.Y, dirL.Z)
                        };

                        int ptId = b.Add(string.Format("IFCCARTESIANPOINT(({0},{1},{2}))",
                            IfcStepBuilder.F(posL.X), IfcStepBuilder.F(posL.Y), IfcStepBuilder.F(posL.Z - 3.0)));
                        int placeId = b.Add(string.Format("IFCAXIS2PLACEMENT3D(#{0},#{1},#{2})", ptId, idDirZ, idDirX));
                        int solidId = b.Add(string.Format("IFCEXTRUDEDAREASOLID(#{0},#{1},#{2},6.)", attaRectProf, placeId, idDirZ));
                        b.Add(string.Format("IFCSTYLEDITEM(#{0},(#{1}),$)", solidId, attaStyleId));
                        int repId = b.Add(string.Format("IFCSHAPEREPRESENTATION(#{0},'Body','SweptSolid',(#{1}))", idBodyCtx, solidId));
                        int shapeId = b.Add(string.Format("IFCPRODUCTDEFINITIONSHAPE($,$,(#{0}))", repId));

                        elemCounter++;
                        string tagStr = string.IsNullOrEmpty(parsed.SupportTag) ? ("ATTA-" + elemCounter) : parsed.SupportTag;
                        string descStr = AttaAutoSupportParser.FormatIfcAttaDescription(xAtta, parsed);
                        int attaElemId = b.Add(string.Format("IFCBUILDINGELEMENTPROXY('{0}',#{1},'{2}','{3}','PDMS_ATTA_SUPPORT',#{4},#{5},'{6}',.ELEMENT.)",
                            MakeIfcGuid("ATTA:" + elemCounter + ":" + tagStr), idOwnHist,
                            EscapeStepString("ATTA: " + tagStr), EscapeStepString(descStr),
                            idElementPlacement, shapeId, EscapeStepString(tagStr)));

                        int storeyId;
                        if (!zoneStoreyIds.TryGetValue(attaZoneKey, out storeyId))
                        {
                            storeyId = b.Add(string.Format("IFCBUILDINGSTOREY('{0}',#{1},'{2}','PDMS Support ATTA Markers',$,#{3},$,$,.ELEMENT.,{4})",
                                MakeIfcGuid("ZONE:" + attaZoneKey), idOwnHist, EscapeStepString(attaZoneKey), idElementPlacement,
                                IfcStepBuilder.F(xform.IsIdentity ? 0.0 : xform.TargetBaseElMm)));
                            zoneStoreyIds[attaZoneKey] = storeyId;
                            zoneElements[attaZoneKey] = new List<int>();
                        }
                        zoneElements[attaZoneKey].Add(attaElemId);

                        // Emit Pset_PdmsSupportAtta for direct Revit parameter reading
                        int ap1 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('ATTA_SupportTag',$,IFCLABEL('{0}'),$)", EscapeStepString(tagStr)));
                        int ap2 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('SupportTypeCode',$,IFCLABEL('{0}'),$)", EscapeStepString(parsed.StandardCode)));
                        int ap3 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('SupportSubType',$,IFCLABEL('{0}'),$)", EscapeStepString(parsed.SubType)));
                        int ap4 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_LineNumber',$,IFCLABEL('{0}'),$)", EscapeStepString(atta.PipeName ?? "")));
                        int ap5 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('LineClass',$,IFCLABEL('{0}'),$)", EscapeStepString(atta.LineClass ?? "")));
                        int ap6 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PipeSize_NPS',$,IFCLABEL('{0}'),$)", EscapeStepString(parsed.NpsSize ?? "")));
                        int ap7 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PipeBore_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(atta.NominalBoreMm)));
                        int ap8 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PipeDir_X',$,IFCREAL({0}),$)", IfcStepBuilder.FN(dirL.X)));
                        int ap9 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PipeDir_Y',$,IFCREAL({0}),$)", IfcStepBuilder.FN(dirL.Y)));
                        int ap10 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PipeDir_Z',$,IFCREAL({0}),$)", IfcStepBuilder.FN(dirL.Z)));

                        int apsetId = b.Add(string.Format("IFCPROPERTYSET('{0}',#{1},'Pset_PdmsSupportAtta',$,(#{2},#{3},#{4},#{5},#{6},#{7},#{8},#{9},#{10},#{11}))",
                            MakeIfcGuid("APSET:" + elemCounter + ":" + tagStr), idOwnHist, ap1, ap2, ap3, ap4, ap5, ap6, ap7, ap8, ap9, ap10));
                        b.Add(string.Format("IFCRELDEFINESBYPROPERTIES('{0}',#{1},$,$,(#{2}),#{3})",
                            MakeIfcGuid("RELAPSET:" + elemCounter + ":" + tagStr), idOwnHist, attaElemId, apsetId));

                        stats.ExportedAttaMarkers++;
                        stats.ExportedElements++;
                    }
                }

                // Link Storeys (Zones) to Building & Elements to Storeys
                if (zoneStoreyIds.Count > 0)
                {
                    var allStoreys = new List<int>(zoneStoreyIds.Values);
                    b.Add(string.Format("IFCRELAGGREGATES('{0}',#{1},$,$,#{2},({3}))",
                        MakeIfcGuid("REL:BLDG_STOREYS"), idOwnHist, idBuilding, JoinRefs(allStoreys)));

                    foreach (var kv in zoneElements)
                    {
                        if (kv.Value.Count == 0) continue;
                        int stId = zoneStoreyIds[kv.Key];
                        b.Add(string.Format("IFCRELCONTAINEDINSPATIALSTRUCTURE('{0}',#{1},$,$,({2}),#{3})",
                            MakeIfcGuid("REL:SPATIAL:" + kv.Key), idOwnHist, JoinRefs(kv.Value), stId));
                    }
                }

                // Emit IfcSystem for each PDMS PIPE line
                stats.ExportedPipes += pipeSystemElements.Count;
                foreach (var kv in pipeSystemElements)
                {
                    if (kv.Value.Count == 0) continue;
                    int sysId = b.Add(string.Format("IFCSYSTEM('{0}',#{1},'{2}','PDMS Pipe Line',$)",
                        MakeIfcGuid("SYS:" + kv.Key), idOwnHist, EscapeStepString(kv.Key)));
                    b.Add(string.Format("IFCRELASSIGNSTOGROUP('{0}',#{1},$,$,({2}),.PRODUCT.,#{3})",
                        MakeIfcGuid("RELGRP:" + kv.Key), idOwnHist, JoinRefs(kv.Value), sysId));
                }

                // Emit Pset_PdmsPipingCommon engineering properties + UTM Shared Coordinates & Revit Datum Metadata
                string coordSysTag = xform.IsUtmSharedMode ? "UTM_SHARED" : (xform.IsIdentity ? "PDMS_WORLD" : "REVIT_ZERO");
                int pCoordSys = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('CoordinateSystem',$,IFCLABEL('{0}'),$)", coordSysTag));
                int pUtmZone = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('UTM_Zone',$,IFCLABEL('{0}'),$)", EscapeStepString(xform.UtmZone ?? "39N")));
                int pUtmE = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('UTM_Easting_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(xform.UtmAnchorEMm)));
                int pUtmN = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('UTM_Northing_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(xform.UtmAnchorNMm)));
                int pUtmEl = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('UTM_Elevation_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(xform.UtmAnchorZMm)));
                int pCoordE = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_OriginShift_E_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(xform.IsIdentity ? 0.0 : xform.OriginEMm)));
                int pCoordN = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_OriginShift_N_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(xform.IsIdentity ? 0.0 : xform.OriginNMm)));
                int pCoordZ = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_OriginShift_EL_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(xform.IsIdentity ? 0.0 : xform.OriginZMm)));
                int pRevitBase = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('Revit_TargetBase_EL_mm',$,IFCREAL({0}),$)", IfcStepBuilder.F(xform.IsIdentity ? 0.0 : xform.TargetBaseElMm)));

                int psetIdx = 0;
                foreach (var kv in psetGroupElements)
                {
                    if (kv.Value.Count == 0) continue;
                    psetIdx++;
                    ExtractedPipingElement meta = psetGroupMeta[kv.Key];
                    int p1 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_LineNumber',$,IFCLABEL('{0}'),$)", EscapeStepString(meta.PipeName)));
                    int p2 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_Branch',$,IFCLABEL('{0}'),$)", EscapeStepString(meta.BranchName)));
                    int p3 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('LineClass',$,IFCLABEL('{0}'),$)", EscapeStepString(meta.LineClass)));
                    int p4 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PipeSpec_PSPEC',$,IFCLABEL('{0}'),$)", EscapeStepString(string.IsNullOrEmpty(meta.RawPspec) ? ("/" + meta.LineClass) : meta.RawPspec)));
                    int p5 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('ComponentType',$,IFCLABEL('{0}'),$)", EscapeStepString(meta.ComponentCategory)));
                    int p6 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_Zone',$,IFCLABEL('{0}'),$)", EscapeStepString(meta.ZoneName)));
                    int p7 = b.Add(string.Format("IFCPROPERTYSINGLEVALUE('PDMS_Site',$,IFCLABEL('{0}'),$)", EscapeStepString(meta.SiteName)));

                    int psetId = b.Add(string.Format("IFCPROPERTYSET('{0}',#{1},'Pset_PdmsPipingCommon',$,(#{2},#{3},#{4},#{5},#{6},#{7},#{8},#{9},#{10},#{11},#{12},#{13},#{14},#{15},#{16},#{17}))",
                        MakeIfcGuid("PSET:" + psetIdx + ":" + kv.Key), idOwnHist, p1, p2, p3, p4, p5, p6, p7, pCoordSys, pUtmZone, pUtmE, pUtmN, pUtmEl, pCoordE, pCoordN, pCoordZ, pRevitBase));
                    b.Add(string.Format(options.UseIfc4
                        ? "IFCRELDEFINESBYPROPERTIES('{0}',#{1},$,$,({2}),#{3})"
                        : "IFCRELDEFINESBYPROPERTIES('{0}',#{1},$,$,({2}),#{3})",
                        MakeIfcGuid("RELPSET:" + psetIdx + ":" + kv.Key), idOwnHist, JoinRefs(kv.Value), psetId));
                }

                sw.WriteLine("ENDSEC;");
                sw.WriteLine("END-ISO-10303-21;");
            }
        }

        private static string ResolveUtmEpsgCode(string utmZone)
        {
            string z = (utmZone ?? "39N").Trim().ToUpperInvariant();
            bool south = z.EndsWith("S");
            string digits = z.TrimEnd('N', 'S');
            int zoneNum;
            if (!int.TryParse(digits, out zoneNum) || zoneNum < 1 || zoneNum > 60)
                zoneNum = 39;
            return "EPSG:" + ((south ? 32700 : 32600) + zoneNum).ToString(CultureInfo.InvariantCulture);
        }

        private static string ResolveIfcProductEntityName(string category, bool useIfc4)
        {
            if (category == "PIPE_SUPPORT")
                return "IFCBUILDINGELEMENTPROXY";
            if (category == "TUBE")
                return useIfc4 ? "IFCPIPESEGMENT" : "IFCFLOWSEGMENT";
            if (category == "VALVE" || category == "INSTRUMENT")
                return useIfc4 ? "IFCVALVE" : "IFCFLOWCONTROLLER";
            return useIfc4 ? "IFCPIPEFITTING" : "IFCFLOWFITTING";
        }

        private static int CreateIfcSurfaceStyle(IfcStepBuilder b, string className, LineClassRgb rgb, bool useIfc4)
        {
            string r = IfcStepBuilder.FN(rgb.R / 255.0);
            string g = IfcStepBuilder.FN(rgb.G / 255.0);
            string bl = IfcStepBuilder.FN(rgb.B / 255.0);
            string safeName = EscapeStepString("LineClass_" + className);

            int colId = b.Add(string.Format("IFCCOLOURRGB('{0}',{1},{2},{3})", safeName, r, g, bl));
            int shadeId = b.Add(useIfc4
                ? string.Format("IFCSURFACESTYLESHADING(#{0},0.)", colId)
                : string.Format("IFCSURFACESTYLESHADING(#{0})", colId));
            int surfId = b.Add(string.Format("IFCSURFACESTYLE('{0}',.BOTH.,(#{1}))", safeName, shadeId));
            if (useIfc4)
                return surfId;
            return b.Add(string.Format("IFCPRESENTATIONSTYLEASSIGNMENT((#{0}))", surfId));
        }

        private static int WriteFacetedBrep(IfcStepBuilder b, List<List<Vec3D>> faces)
        {
            // Deduplicate vertices within 0.05 mm so closed shells share topological IFCCARTESIANPOINT instances cleanly
            var vertCache = new Dictionary<string, int>(faces.Count * 2);
            var faceIds = new List<int>(faces.Count);

            foreach (var ring in faces)
            {
                if (ring == null || ring.Count < 3) continue;
                var ptIds = new List<int>(ring.Count);
                for (int i = 0; i < ring.Count; i++)
                {
                    Vec3D v = ring[i];
                    long kx = (long)Math.Round(v.X * 20.0);
                    long ky = (long)Math.Round(v.Y * 20.0);
                    long kz = (long)Math.Round(v.Z * 20.0);
                    string key = kx + "," + ky + "," + kz;
                    int pid;
                    if (!vertCache.TryGetValue(key, out pid))
                    {
                        pid = b.Add(string.Format("IFCCARTESIANPOINT(({0},{1},{2}))",
                            IfcStepBuilder.F(v.X), IfcStepBuilder.F(v.Y), IfcStepBuilder.F(v.Z)));
                        vertCache[key] = pid;
                    }
                    if (ptIds.Count == 0 || ptIds[ptIds.Count - 1] != pid)
                        ptIds.Add(pid);
                }
                if (ptIds.Count > 1 && ptIds[0] == ptIds[ptIds.Count - 1])
                    ptIds.RemoveAt(ptIds.Count - 1);
                if (ptIds.Count < 3) continue;

                int loopId = b.Add(string.Format("IFCPOLYLOOP(({0}))", JoinRefs(ptIds)));
                int boundId = b.Add(string.Format("IFCFACEOUTERBOUND(#{0},.T.)", loopId));
                int faceId = b.Add(string.Format("IFCFACE((#{0}))", boundId));
                faceIds.Add(faceId);
            }

            if (faceIds.Count < 3) return 0;
            int shellId = b.Add(string.Format("IFCCLOSEDSHELL(({0}))", JoinRefs(faceIds)));
            return b.Add(string.Format("IFCFACETEDBREP(#{0})", shellId));
        }

        private static List<List<Vec3D>> TessellatePrimitiveToWorldPolygons(RvmPrimData p, int radialSides)
        {
            if (p.Kind == 11)
                return p.FacetPolygons;
            if (p.Params == null)
                return null;

            float[] m = p.Mat;
            var faces = new List<List<Vec3D>>();

            if (p.Kind == 4 && p.Params.Length >= 3)
            {
                // Circular Torus (Curved Pipe Elbow): R_major, r_tube, sweepAngleRad
                double rMaj = p.Params[0];
                double rTub = p.Params[1];
                double ang = p.Params[2];
                if (rTub <= 0.1 || Math.Abs(ang) < 1e-4) return null;

                int arcSegs = Math.Max(4, (int)Math.Ceiling(Math.Abs(ang) / (Math.PI / 12.0)));
                int tubeSegs = radialSides;

                var rings = new Vec3D[arcSegs + 1][];
                for (int i = 0; i <= arcSegs; i++)
                {
                    double th = ang * i / arcSegs;
                    double ct = Math.Cos(th);
                    double st = Math.Sin(th);
                    rings[i] = new Vec3D[tubeSegs];
                    for (int j = 0; j < tubeSegs; j++)
                    {
                        double ph = 2.0 * Math.PI * j / tubeSegs;
                        double rr = rMaj + rTub * Math.Cos(ph);
                        double lx = rr * ct;
                        double ly = rr * st;
                        double lz = rTub * Math.Sin(ph);
                        rings[i][j] = TransformToWorldMm(m, lx, ly, lz);
                    }
                }

                for (int i = 0; i < arcSegs; i++)
                {
                    for (int j = 0; j < tubeSegs; j++)
                    {
                        int jn = (j + 1) % tubeSegs;
                        faces.Add(new List<Vec3D> { rings[i][j], rings[i + 1][j], rings[i + 1][jn], rings[i][jn] });
                    }
                }

                // Start & End circular caps
                var startCap = new List<Vec3D>(tubeSegs);
                for (int j = tubeSegs - 1; j >= 0; j--) startCap.Add(rings[0][j]);
                faces.Add(startCap);

                var endCap = new List<Vec3D>(tubeSegs);
                for (int j = 0; j < tubeSegs; j++) endCap.Add(rings[arcSegs][j]);
                faces.Add(endCap);
                return faces;
            }

            if (p.Kind == 7 && p.Params.Length >= 5)
            {
                // Snout / Concentric & Eccentric Reducer Cone: rBot, rTop, height, xoff, yoff
                double rBot = Math.Max(0.5, p.Params[0]);
                double rTop = Math.Max(0.5, p.Params[1]);
                double h = p.Params[2];
                double xoff = p.Params[3];
                double yoff = p.Params[4];
                if (h <= 0.1) return null;

                var botRing = new Vec3D[radialSides];
                var topRing = new Vec3D[radialSides];
                for (int j = 0; j < radialSides; j++)
                {
                    double ph = 2.0 * Math.PI * j / radialSides;
                    double cp = Math.Cos(ph);
                    double sp = Math.Sin(ph);
                    botRing[j] = TransformToWorldMm(m, -0.5 * xoff + rBot * cp, -0.5 * yoff + rBot * sp, -0.5 * h);
                    topRing[j] = TransformToWorldMm(m, 0.5 * xoff + rTop * cp, 0.5 * yoff + rTop * sp, 0.5 * h);
                }

                for (int j = 0; j < radialSides; j++)
                {
                    int jn = (j + 1) % radialSides;
                    faces.Add(new List<Vec3D> { botRing[j], botRing[jn], topRing[jn], topRing[j] });
                }

                var bCap = new List<Vec3D>(radialSides);
                for (int j = radialSides - 1; j >= 0; j--) bCap.Add(botRing[j]);
                faces.Add(bCap);

                var tCap = new List<Vec3D>(radialSides);
                for (int j = 0; j < radialSides; j++) tCap.Add(topRing[j]);
                faces.Add(tCap);
                return faces;
            }

            if (p.Kind == 1 && p.Params.Length >= 7)
            {
                // Pyramid / Frustum: bx, by, tx, ty, xoff, yoff, height
                double bx = 0.5 * Math.Max(0.5, p.Params[0]);
                double by = 0.5 * Math.Max(0.5, p.Params[1]);
                double tx = 0.5 * Math.Max(0.5, p.Params[2]);
                double ty = 0.5 * Math.Max(0.5, p.Params[3]);
                double xo = 0.5 * p.Params[4];
                double yo = 0.5 * p.Params[5];
                double hz = 0.5 * p.Params[6];

                Vec3D b0 = TransformToWorldMm(m, -xo - bx, -yo - by, -hz);
                Vec3D b1 = TransformToWorldMm(m, -xo + bx, -yo - by, -hz);
                Vec3D b2 = TransformToWorldMm(m, -xo + bx, -yo + by, -hz);
                Vec3D b3 = TransformToWorldMm(m, -xo - bx, -yo + by, -hz);
                Vec3D t0 = TransformToWorldMm(m, xo - tx, yo - ty, hz);
                Vec3D t1 = TransformToWorldMm(m, xo + tx, yo - ty, hz);
                Vec3D t2 = TransformToWorldMm(m, xo + tx, yo + ty, hz);
                Vec3D t3 = TransformToWorldMm(m, xo - tx, yo + ty, hz);

                faces.Add(new List<Vec3D> { b3, b2, b1, b0 });
                faces.Add(new List<Vec3D> { t0, t1, t2, t3 });
                faces.Add(new List<Vec3D> { b0, b1, t1, t0 });
                faces.Add(new List<Vec3D> { b1, b2, t2, t1 });
                faces.Add(new List<Vec3D> { b2, b3, t3, t2 });
                faces.Add(new List<Vec3D> { b3, b0, t0, t3 });
                return faces;
            }

            if (p.Kind == 3 && p.Params.Length >= 4)
            {
                // Rectangular Torus: rInner, rOuter, heightZ, sweepAngleRad
                double rIn = p.Params[0];
                double rOut = p.Params[1];
                double hz = 0.5 * p.Params[2];
                double ang = p.Params[3];
                int segs = Math.Max(4, (int)Math.Ceiling(Math.Abs(ang) / (Math.PI / 10.0)));

                var rings = new Vec3D[segs + 1][];
                for (int i = 0; i <= segs; i++)
                {
                    double th = ang * i / segs;
                    double ct = Math.Cos(th);
                    double st = Math.Sin(th);
                    rings[i] = new[]
                    {
                        TransformToWorldMm(m, rIn * ct, rIn * st, -hz),
                        TransformToWorldMm(m, rOut * ct, rOut * st, -hz),
                        TransformToWorldMm(m, rOut * ct, rOut * st, hz),
                        TransformToWorldMm(m, rIn * ct, rIn * st, hz)
                    };
                }
                for (int i = 0; i < segs; i++)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        int jn = (j + 1) % 4;
                        faces.Add(new List<Vec3D> { rings[i][j], rings[i + 1][j], rings[i + 1][jn], rings[i][jn] });
                    }
                }
                faces.Add(new List<Vec3D> { rings[0][3], rings[0][2], rings[0][1], rings[0][0] });
                faces.Add(new List<Vec3D> { rings[segs][0], rings[segs][1], rings[segs][2], rings[segs][3] });
                return faces;
            }

            if ((p.Kind == 5 || p.Kind == 6) && p.Params.Length >= 2)
            {
                // Dish / Cap: rBase, height (z from 0 to +height)
                double rBase = p.Params[0];
                double h = p.Params[1];
                if (rBase <= 0.2 || h <= 0.1) return null;

                int lat = 4;
                var rings = new Vec3D[lat][];
                for (int i = 0; i < lat; i++)
                {
                    double v = (Math.PI * 0.5) * i / lat;
                    double rr = rBase * Math.Cos(v);
                    double zz = h * Math.Sin(v);
                    rings[i] = new Vec3D[radialSides];
                    for (int j = 0; j < radialSides; j++)
                    {
                        double ph = 2.0 * Math.PI * j / radialSides;
                        rings[i][j] = TransformToWorldMm(m, rr * Math.Cos(ph), rr * Math.Sin(ph), zz);
                    }
                }
                Vec3D apex = TransformToWorldMm(m, 0, 0, h);

                for (int i = 0; i < lat - 1; i++)
                {
                    for (int j = 0; j < radialSides; j++)
                    {
                        int jn = (j + 1) % radialSides;
                        faces.Add(new List<Vec3D> { rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j] });
                    }
                }
                for (int j = 0; j < radialSides; j++)
                {
                    int jn = (j + 1) % radialSides;
                    faces.Add(new List<Vec3D> { rings[lat - 1][j], rings[lat - 1][jn], apex });
                }
                var baseCap = new List<Vec3D>(radialSides);
                for (int j = radialSides - 1; j >= 0; j--) baseCap.Add(rings[0][j]);
                faces.Add(baseCap);
                return faces;
            }

            if (p.Kind == 9 && p.Params.Length >= 1)
            {
                // Sphere: radius
                double rad = p.Params[0];
                if (rad <= 0.2) return null;
                int lat = 6;
                Vec3D south = TransformToWorldMm(m, 0, 0, -rad);
                Vec3D north = TransformToWorldMm(m, 0, 0, rad);
                var rings = new Vec3D[lat - 1][];
                for (int i = 1; i < lat; i++)
                {
                    double v = -0.5 * Math.PI + Math.PI * i / lat;
                    double rr = rad * Math.Cos(v);
                    double zz = rad * Math.Sin(v);
                    rings[i - 1] = new Vec3D[radialSides];
                    for (int j = 0; j < radialSides; j++)
                    {
                        double ph = 2.0 * Math.PI * j / radialSides;
                        rings[i - 1][j] = TransformToWorldMm(m, rr * Math.Cos(ph), rr * Math.Sin(ph), zz);
                    }
                }
                for (int j = 0; j < radialSides; j++)
                {
                    int jn = (j + 1) % radialSides;
                    faces.Add(new List<Vec3D> { south, rings[0][jn], rings[0][j] });
                    faces.Add(new List<Vec3D> { rings[lat - 2][j], rings[lat - 2][jn], north });
                }
                for (int i = 0; i < lat - 2; i++)
                {
                    for (int j = 0; j < radialSides; j++)
                    {
                        int jn = (j + 1) % radialSides;
                        faces.Add(new List<Vec3D> { rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j] });
                    }
                }
                return faces;
            }

            return null;
        }

        #endregion

        #region 3. Low-Level Binary & IFC Helpers

        private static Dictionary<string, string> BuildPipeToClassLookup(IList<ScannedPipeLineClassItem> scannedPipes)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (scannedPipes == null) return map;
            foreach (var p in scannedPipes)
            {
                if (p == null || string.IsNullOrEmpty(p.PipeName)) continue;
                string cls = NormalizeClass(p.LineClass);
                string n = p.PipeName.Trim();
                map[n] = cls;
                map[n.TrimStart('/')] = cls;
                map["/" + n.TrimStart('/')] = cls;
            }
            return map;
        }

        private static Dictionary<string, string> BuildPipeToRawPspecLookup(IList<ScannedPipeLineClassItem> scannedPipes)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (scannedPipes == null) return map;
            foreach (var p in scannedPipes)
            {
                if (p == null || string.IsNullOrEmpty(p.PipeName) || string.IsNullOrEmpty(p.RawPspec)) continue;
                string n = p.PipeName.Trim();
                map[n] = p.RawPspec;
                map[n.TrimStart('/')] = p.RawPspec;
                map["/" + n.TrimStart('/')] = p.RawPspec;
            }
            return map;
        }

        private static bool TryLookupPipe(Dictionary<string, string> map, string cntbName, out string val)
        {
            val = "";
            if (map == null || string.IsNullOrEmpty(cntbName)) return false;
            if (map.TryGetValue(cntbName, out val)) return true;
            string trimmed = cntbName.Trim().TrimStart('/');
            return map.TryGetValue(trimmed, out val);
        }

        private static string ResolveContainerLineClass(
            string cntbName,
            int depth,
            string inheritedClass,
            Dictionary<string, string> pipeToClass,
            IDictionary<string, LineClassRgb> classColors)
        {
            string matched;
            if (TryLookupPipe(pipeToClass, cntbName, out matched))
                return matched;

            if (!string.IsNullOrEmpty(inheritedClass))
                return inheritedClass;

            // Fallback when CNTB is a pipe/branch not in scanned list
            if ((depth >= 2 || (!string.IsNullOrEmpty(cntbName) && cntbName.Contains("\""))) &&
                !string.IsNullOrEmpty(cntbName) && (cntbName.StartsWith("/") || cntbName.Contains("-")))
            {
                string guessed = LineClassColorManager.ExtractLineClass("", cntbName, "");
                if (!string.Equals(guessed, "UNCLASSIFIED", StringComparison.OrdinalIgnoreCase))
                    return guessed;
                if (classColors != null && classColors.ContainsKey(cntbName.TrimStart('/')))
                    return cntbName.TrimStart('/').ToUpperInvariant();
            }

            return "";
        }

        private static string NormalizeClass(string cls)
        {
            string c = (cls ?? "").Trim().TrimStart('/').ToUpperInvariant();
            return string.IsNullOrEmpty(c) ? "UNCLASSIFIED" : c;
        }

        private static string ReadChunkTag(byte[] b, int pos)
        {
            char c0 = (char)(b[pos + 3] & 0x7F);
            char c1 = (char)(b[pos + 7] & 0x7F);
            char c2 = (char)(b[pos + 11] & 0x7F);
            char c3 = (char)(b[pos + 15] & 0x7F);
            return new string(new[] { c0, c1, c2, c3 });
        }

        private static string ReadCntbName(byte[] b, int pos, int nextPos)
        {
            // CNTB layout: 16B tag + 4B nextPos + 4B ver(1) + 4B subver(2) + 4B nameLenWords + UTF-8 padded string + 12B translation + 4B colIdx
            uint nameWords = ReadU32BE(b, pos + 28);
            int nameBytes = (int)(nameWords * 4);
            if (nameBytes <= 0 || pos + 32 + nameBytes > nextPos)
                return "";
            string s = Encoding.UTF8.GetString(b, pos + 32, nameBytes);
            int nul = s.IndexOf('\0');
            return (nul >= 0 ? s.Substring(0, nul) : s).Trim();
        }

        private static uint ReadU32BE(byte[] b, int o)
        {
            return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
        }

        private static void WriteU32BE(byte[] b, int o, uint v)
        {
            b[o] = (byte)((v >> 24) & 0xFF);
            b[o + 1] = (byte)((v >> 16) & 0xFF);
            b[o + 2] = (byte)((v >> 8) & 0xFF);
            b[o + 3] = (byte)(v & 0xFF);
        }

        private static float ReadF32BE(byte[] b, int o)
        {
            byte[] tmp = new byte[4];
            if (BitConverter.IsLittleEndian)
            {
                tmp[0] = b[o + 3];
                tmp[1] = b[o + 2];
                tmp[2] = b[o + 1];
                tmp[3] = b[o];
            }
            else
            {
                Buffer.BlockCopy(b, o, tmp, 0, 4);
            }
            return BitConverter.ToSingle(tmp, 0);
        }

        private static void WriteTag4(MemoryStream ms, char c0, char c1, char c2, char c3)
        {
            WriteStreamU32BE(ms, c0);
            WriteStreamU32BE(ms, c1);
            WriteStreamU32BE(ms, c2);
            WriteStreamU32BE(ms, c3);
        }

        private static void WriteStreamU32BE(MemoryStream ms, uint v)
        {
            ms.WriteByte((byte)((v >> 24) & 0xFF));
            ms.WriteByte((byte)((v >> 16) & 0xFF));
            ms.WriteByte((byte)((v >> 8) & 0xFF));
            ms.WriteByte((byte)(v & 0xFF));
        }

        private static string JoinRefs(List<int> ids)
        {
            var sb = new StringBuilder(ids.Count * 7);
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('#').Append(ids[i]);
            }
            return sb.ToString();
        }

        private static string EscapeStepString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 4);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\'') sb.Append("''");
                else if (c == '\\') sb.Append("\\\\");
                else if (c >= 32 && c <= 126) sb.Append(c);
                else sb.Append('_');
            }
            return sb.ToString();
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "PDMS_PipeLine";
            var sb = new StringBuilder(name.Length);
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '"' || c == '/' || c == '\\' || Array.IndexOf(invalid, c) >= 0)
                    sb.Append('_');
                else
                    sb.Append(c);
            }
            string res = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(res) ? "PDMS_PipeLine" : res;
        }

        /// <summary>
        /// Generates a deterministic 22-character Base64 IFC GloballyUniqueId from a semantic seed string.
        /// </summary>
        public static string MakeIfcGuid(string seed)
        {
            byte[] hash;
            using (var md5 = MD5.Create())
            {
                hash = md5.ComputeHash(Encoding.UTF8.GetBytes(seed ?? Guid.NewGuid().ToString()));
            }

            char[] res = new char[22];
            int pos = 0;

            // First 2 bits -> 1 char (0..3), remaining 15 * 8 + 6 = 126 bits -> 21 chars * 6 bits
            uint first = (uint)(hash[0] >> 6) & 0x03u;
            res[pos++] = IfcBase64Chars[(int)first];

            int bitOffset = 2;
            for (int i = 0; i < 21; i++)
            {
                int byteIdx = bitOffset / 8;
                int bitInByte = bitOffset % 8;
                uint val = (uint)hash[byteIdx] << 8;
                if (byteIdx + 1 < 16) val |= hash[byteIdx + 1];
                int shift = 16 - bitInByte - 6;
                int idx6 = (int)((val >> shift) & 0x3Fu);
                res[pos++] = IfcBase64Chars[idx6];
                bitOffset += 6;
            }
            return new string(res);
        }

        #endregion
    }
}
