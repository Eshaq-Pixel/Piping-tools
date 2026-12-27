using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Engine
{
    /// <summary>
    /// Generates native AVEVA PDMS 12.1 SP4 and AVEVA E3D 2.10/3.1 Design commands
    /// (STRU / FRMW / SCTN or GENSEC / SUBS / BOX / CYLI / CTOR + ATTA on Branch for Isodraft).
    /// </summary>
    public static class PdmsCommandGenerator
    {
        public static string Generate(SupportBuildRequest req, SupportBuildResult res, SupportConfig config, bool isE3d)
        {
            if (config == null) config = new SupportConfig();
            var sb = new StringBuilder();
            string tag = res.SupportTag;
            string pdmsStruName = SupportCodingEngine.ToPdmsName(tag);
            string zoneName = string.IsNullOrEmpty(req.TargetZone) ? config.DefaultZoneName : req.TargetZone.Trim();
            if (!zoneName.StartsWith("/")) zoneName = "/" + zoneName;
            string siteName = string.IsNullOrEmpty(config.DefaultSiteName) ? "/SITE-PIPE-SUPPORTS" : config.DefaultSiteName.Trim();
            if (!siteName.StartsWith("/")) siteName = "/" + siteName;

            sb.AppendLine("$* =======================================================================");
            sb.AppendFormat("$* VFR Standard Pipe Support Generator ({0})\r\n", isE3d ? "AVEVA E3D" : "AVEVA PDMS 12.1 SP4");
            sb.AppendFormat("$* Document : P0206-000000-VFR-DRW-PD-001 (Page {0})\r\n", req.Standard.SheetPage);
            sb.AppendFormat("$* Standard : {0} - {1}\r\n", req.Standard.Code, req.Standard.Description);
            sb.AppendFormat("$* Tag      : {0}\r\n", tag);
            sb.AppendFormat("$* Pipe     : {0} | NPS {1} (OD {2:0.#}mm) | Matl {3}\r\n",
                req.Pipe.PipeName, req.Pipe.NpsSize, req.Pipe.PipeOdMm, req.MaterialCode);
            sb.AppendLine("$* =======================================================================");
            sb.AppendLine("ONERROR CONTINUE");

            // Remember original pipe element if available
            if (!string.IsNullOrEmpty(req.Pipe.RefNo))
                sb.AppendFormat("!origPipeRef = {0}\r\n", req.Pipe.RefNo);
            else
                sb.AppendLine("!origPipeRef = !!CE");

            // Ensure target ZONE exists
            sb.AppendFormat("{0}\r\n", zoneName);
            sb.AppendLine("HANDLE ANY");
            sb.AppendFormat("  {0}\r\n", siteName);
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("    WORLD");
            sb.AppendFormat("    NEW SITE {0}\r\n", siteName);
            sb.AppendLine("    PURP 'SUPP'");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendFormat("  NEW ZONE {0}\r\n", zoneName);
            sb.AppendLine("  PURP 'SUPP'");
            sb.AppendLine("ENDHANDLE");

            // Compute exact 3D geometric center of the support and pipe-aligned orientation frame
            // so STRU, FRMW, SUBS origins (Model Editor gizmo / P0) and dedicated center PNODE sit dead-center!
            CoordinateFrame supFrame = CoordinateFrame.FromPipe(req.Pipe, req.RotationDeg);
            Vector3D geomCenter = ComputeGeometricCenter(res.Elements, req.Pipe.Position);
            string centerPosPdms = geomCenter.ToPdmsPosition();
            string centerOriPdms = string.Format("ORI Y IS {0} WRT WORLD AND Z IS {1} WRT WORLD",
                supFrame.AxisY.ToPdmsDirection(), supFrame.AxisZ.ToPdmsDirection());

            // Create STRU (avoid name collision cleanly) with origin (P0) & orientation centered on support geometry
            sb.AppendFormat("NEW STRU {0}\r\n", pdmsStruName);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  NEW STRU");
            sb.AppendLine("ENDHANDLE");
            sb.AppendFormat("DESC '{0} | {1} | NPS {2} | {3}'\r\n",
                EscapePdms(tag), EscapePdms(req.Standard.Code), EscapePdms(req.Pipe.NpsSize), EscapePdms(req.Pipe.PipeName));
            sb.AppendLine("PURP 'SUPP'");
            sb.AppendFormat("POS {0} WRT WORLD\r\n", centerPosPdms);
            sb.AppendLine(centerOriPdms);
            sb.AppendLine("!newStruRef = !!CE");

            // Partition elements into Structural Sections (FRMW) and Detail Primitives (SUBS)
            var sections = new List<SectionMember3D>();
            var details = new List<SupportElement3D>();
            foreach (var e in res.Elements)
            {
                if (e is SectionMember3D) sections.Add((SectionMember3D)e);
                else details.Add(e);
            }

            // Always prepare SUBS reference for detail primitives and real 3D extruded profiles
            bool needSubs = details.Count > 0 || (sections.Count > 0 && (config.FallbackBoxWhenSprefMissing || config.AlwaysUseExtrudedProfiles));
            if (needSubs)
            {
                sb.AppendLine("$!newStruRef");
                sb.AppendFormat("NEW SUBS {0}-DET\r\n", pdmsStruName);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  NEW SUBS");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("PURP 'SUPP'");
                sb.AppendFormat("POS {0} WRT WORLD\r\n", centerPosPdms);
                sb.AppendLine(centerOriPdms);
                sb.AppendLine("!subsRef = !!CE");
            }

            // Always create centered FRMW with snappable center P-Point (PNODE) for effortless Move/Rotate/Model Editor
            sb.AppendLine("$!newStruRef");
            sb.AppendFormat("NEW FRMW {0}-FRM\r\n", pdmsStruName);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  NEW FRMW");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("PURP 'SUPP'");
            sb.AppendFormat("POS {0} WRT WORLD\r\n", centerPosPdms);
            sb.AppendLine(centerOriPdms);
            sb.AppendLine("!frmRef = !!CE");

            // Dedicated snappable P-Point (Primary Node P0) at exact geometric center of support
            sb.AppendLine("$* --- Centered Geometric P-Point (P0) for Model Editor / Move / Rotate ---");
            sb.AppendFormat("NEW PNODE {0}-P0 AT {1} WRT WORLD\r\n", pdmsStruName, centerPosPdms);
            sb.AppendLine("HANDLE ANY");
            sb.AppendFormat("  NEW PNODE AT {0} WRT WORLD\r\n", centerPosPdms);
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine(centerOriPdms);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");

            // 1. Structural Sections under FRMW (or direct real 3D EXTR under SUBS when catalog SPREF is missing or bypassed)
            if (sections.Count > 0)
            {
                foreach (var sec in sections)
                {
                    string spref = config.ResolveProfileSpref(sec.MemberSymbol);
                    StructuralProfileSpec prof = StructuralProfileTable.Get(sec.MemberSymbol);

                    if (config.AlwaysUseExtrudedProfiles || sec.HasProfileUOverride)
                    {
                        EmitRealProfileExtrusion(sb, sec, prof, "");
                        continue;
                    }

                    sb.AppendLine("$!frmRef");

                    if (isE3d && config.UseGensecForE3d)
                    {
                        sb.AppendLine("NEW GENSEC");
                        sb.AppendFormat("DESC '{0} | {1}'\r\n", EscapePdms(sec.MemberSymbol), EscapePdms(sec.Description));
                        sb.AppendFormat("JUSL '{0}'\r\n", sec.Justification);
                        sb.AppendFormat(CultureInfo.InvariantCulture, "BANG {0:0.##}\r\n", ComputeEffectiveBang(sec));
                        sb.AppendLine("NEW SPINE");
                        sb.AppendLine("NEW POINSP");
                        sb.AppendFormat("POS {0} WRT WORLD\r\n", sec.StartPoint.ToPdmsPosition());
                        sb.AppendLine("NEW POINSP");
                        sb.AppendFormat("POS {0} WRT WORLD\r\n", sec.EndPoint.ToPdmsPosition());
                        sb.AppendLine("OWNER");
                        sb.AppendLine("OWNER");
                        sb.AppendFormat("SPREF {0}\r\n", spref);
                        sb.AppendLine("HANDLE ANY");
                        if (config.FallbackBoxWhenSprefMissing)
                        {
                            sb.AppendFormat("  $* Catalog profile {0} not found; building REAL 3D extruded {1} profile\r\n", spref, prof.Shape);
                            sb.AppendLine("  DELETE GENSEC");
                            EmitRealProfileExtrusion(sb, sec, prof, "  ");
                        }
                        sb.AppendLine("ENDHANDLE");
                    }
                    else
                    {
                        sb.AppendLine("NEW SCTN");
                        sb.AppendFormat("DESC '{0} | {1}'\r\n", EscapePdms(sec.MemberSymbol), EscapePdms(sec.Description));
                        sb.AppendFormat("POSS {0} WRT WORLD\r\n", sec.StartPoint.ToPdmsPosition());
                        sb.AppendFormat("POSE {0} WRT WORLD\r\n", sec.EndPoint.ToPdmsPosition());
                        sb.AppendFormat("JUSL '{0}'\r\n", sec.Justification);
                        sb.AppendFormat(CultureInfo.InvariantCulture, "BANG {0:0.##}\r\n", ComputeEffectiveBang(sec));
                        sb.AppendFormat("SPREF {0}\r\n", spref);
                        sb.AppendLine("HANDLE ANY");
                        if (config.FallbackBoxWhenSprefMissing)
                        {
                            // Real 3D L-Angle (6-vert), U-Channel (8-vert), or H-Beam (12-vert) extrusion — NEVER a square box!
                            sb.AppendFormat("  $* Catalog profile {0} not found; building REAL 3D extruded {1} ({2})\r\n", spref, prof.Shape, prof.Designation);
                            sb.AppendLine("  DELETE SCTN");
                            EmitRealProfileExtrusion(sb, sec, prof, "  ");
                        }
                        sb.AppendLine("ENDHANDLE");
                    }
                }
            }

            // 2. Detail Primitives (Plates, Hollow Trunnions, Clamps, U-Bolts, Pads, Foundations) under SUBS
            if (details.Count > 0)
            {
                foreach (var item in details)
                {
                    if (req.LightweightModel && IsCosmeticDetail(item)) continue;
                    sb.AppendLine("$!subsRef");
                    if (item is BoxPrimitive3D)
                    {
                        var b = (BoxPrimitive3D)item;
                        sb.AppendLine("NEW BOX");
                        sb.AppendFormat("DESC '{0}'\r\n", EscapePdms(b.Description));
                        sb.AppendFormat(CultureInfo.InvariantCulture, "XLEN {0:0.##}mm YLEN {1:0.##}mm ZLEN {2:0.##}mm\r\n",
                            b.XLen, b.YLen, b.ZLen);
                        sb.AppendFormat("ORI Y IS {0} WRT WORLD AND Z IS {1} WRT WORLD\r\n",
                            b.AxisY.ToPdmsDirection(), b.AxisZ.ToPdmsDirection());
                        sb.AppendFormat("POS {0} WRT WORLD\r\n", b.Center.ToPdmsPosition());
                    }
                    else if (item is CylinderPrimitive3D)
                    {
                        var c = (CylinderPrimitive3D)item;
                        sb.AppendLine("NEW CYLI");
                        sb.AppendFormat("DESC '{0}'\r\n", EscapePdms(c.Description));
                        sb.AppendFormat(CultureInfo.InvariantCulture, "DIAM {0:0.##}mm HEIG {1:0.##}mm\r\n",
                            c.Diameter, c.Height);
                        sb.AppendFormat("ORI Y IS {0} WRT WORLD AND Z IS {1} WRT WORLD\r\n",
                            c.AxisY.ToPdmsDirection(), c.AxisZ.ToPdmsDirection());
                        sb.AppendFormat("POS {0} WRT WORLD\r\n", c.Center.ToPdmsPosition());

                        // Cut true hollow pipe bore via negative cylinder (NCYL) for pipe trunnions/stanchions
                        if (!req.LightweightModel && c.WallThicknessMm > 1.0 && (c.Diameter - 2.0 * c.WallThicknessMm) > 6.0)
                        {
                            double innerDia = c.Diameter - 2.0 * c.WallThicknessMm;
                            sb.AppendLine("NEW NCYL");
                            sb.AppendLine("HANDLE ANY");
                            sb.AppendLine("ELSEHANDLE NONE");
                            sb.AppendFormat(CultureInfo.InvariantCulture, "  DIAM {0:0.##}mm HEIG {1:0.##}mm\r\n",
                                innerDia, c.Height + 4.0);
                            sb.AppendLine("  POS E 0mm N 0mm U 0mm");
                            sb.AppendLine("ENDHANDLE");
                        }
                    }
                    else if (item is TorusPrimitive3D)
                    {
                        var t = (TorusPrimitive3D)item;
                        sb.AppendLine("NEW CTOR");
                        sb.AppendFormat("DESC '{0}'\r\n", EscapePdms(t.Description));
                        sb.AppendFormat(CultureInfo.InvariantCulture, "RINS {0:0.##}mm ROUT {1:0.##}mm ANGL {2:0.##}\r\n",
                            t.InnerRadius, t.OuterRadius, t.AngleDeg);
                        sb.AppendFormat("ORI Y IS {0} WRT WORLD AND Z IS {1} WRT WORLD\r\n",
                            t.AxisY.ToPdmsDirection(), t.AxisZ.ToPdmsDirection());
                        sb.AppendFormat("POS {0} WRT WORLD\r\n", t.Center.ToPdmsPosition());
                    }
                    else if (item is Extrusion2D3D)
                    {
                        var ex = (Extrusion2D3D)item;
                        if (ex.Vertices2D != null && ex.Vertices2D.Count >= 3)
                        {
                            sb.AppendLine("NEW EXTR");
                            sb.AppendFormat("DESC '{0}'\r\n", EscapePdms(ex.Description));
                            sb.AppendFormat(CultureInfo.InvariantCulture, "HEIG {0:0.##}mm\r\n", Math.Max(2.0, ex.HeightMm));
                            sb.AppendFormat("ORI Y IS {0} WRT WORLD AND Z IS {1} WRT WORLD\r\n",
                                ex.AxisV.ToPdmsDirection(), ex.ExtrudeDir.ToPdmsDirection());
                            sb.AppendFormat("POS {0} WRT WORLD\r\n", ex.Origin.ToPdmsPosition());
                            sb.AppendLine("NEW LOOP");
                            foreach (var pt in ex.Vertices2D)
                            {
                                sb.AppendLine("NEW VERT");
                                sb.AppendFormat(CultureInfo.InvariantCulture, "AT X {0:0.##}mm Y {1:0.##}mm\r\n", pt[0], pt[1]);
                            }
                        }
                    }
                }
            }

            // 3. Create ATTA on Pipe Branch for Isodraft Tagging
            if (req.CreateAttaForIsodraft)
            {
                sb.AppendLine("$* --- Create Isodraft Attachment Point (ATTA) on Pipe ---");
                sb.AppendLine("$!origPipeRef");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  $* No active pipe element for ATTA creation");
                sb.AppendLine("ELSEHANDLE NONE");
                sb.AppendLine("  !ceType = !!CE.TYPE");
                sb.AppendLine("  IF (!ceType EQ 'BRAN' OR !ceType EQ 'TUBI' OR !ceType EQ 'ELBO' OR !ceType EQ 'BEND' OR !ceType EQ 'FLAN' OR !ceType EQ 'VALV' OR !ceType EQ 'TEE' OR !ceType EQ 'REDU' OR !ceType EQ 'ATTA') THEN");
                sb.AppendLine("    NEW ATTA");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      $* Could not insert ATTA directly under CE");
                sb.AppendLine("    ELSEHANDLE NONE");
                if (!string.IsNullOrEmpty(config.AttaSpref))
                {
                    sb.AppendFormat("      SPREF {0}\r\n", config.AttaSpref);
                    sb.AppendLine("      HANDLE ANY");
                    sb.AppendFormat("        $* ATTA SPREF {0} not found - configure in SupportConfig.json\r\n", config.AttaSpref);
                    sb.AppendLine("      ENDHANDLE");
                }
                sb.AppendFormat("      ATTY {0}\r\n", string.IsNullOrEmpty(config.AttaType) ? "CCCC" : config.AttaType);
                sb.AppendFormat("      STEX '{0}'\r\n", EscapePdms(tag));
                sb.AppendFormat("      POS {0} WRT WORLD\r\n", req.Pipe.Position.ToPdmsPosition());
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ENDHANDLE");
            }

            // Highlight newly built support in 3D view
            sb.AppendLine("$!newStruRef");
            sb.AppendLine("ADD CE");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");

            return sb.ToString();
        }

        /// <summary>
        /// Emits a true 3D structural profile extrusion (NEW EXTR / NEW LOOP / NEW VERT) in PDMS 12.1 SP4 & E3D:
        /// - Angle   : 6-vertex real L-Angle cross section
        /// - Channel : 8-vertex real U-Channel cross section
        /// - H-Beam  : 12-vertex real Wide-Flange H-Beam cross section
        /// Extrudes from sec.StartPoint to sec.EndPoint along local +Z with exact BetaAngle rotation.
        /// </summary>
        private static void EmitRealProfileExtrusion(StringBuilder sb, SectionMember3D sec, StructuralProfileSpec prof, string indent)
        {
            Vector3D delta = sec.EndPoint - sec.StartPoint;
            double len = Math.Max(10.0, delta.Length);
            Vector3D extrDir, uAxis, vAxis;
            sec.ComputeProfileAxes(out extrDir, out uAxis, out vAxis);

            List<double[]> verts = StructuralProfileTable.GetProfile2DVerticesMm(prof);

            sb.AppendFormat("{0}$!subsRef\r\n", indent);
            sb.AppendFormat("{0}NEW EXTR\r\n", indent);
            sb.AppendFormat("{0}DESC '{1} | {2} ({3})'\r\n",
                indent, EscapePdms(sec.MemberSymbol), EscapePdms(prof.Designation), EscapePdms(sec.Role));
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0}HEIG {1:0.##}mm\r\n", indent, len);
            sb.AppendFormat("{0}ORI Y IS {1} WRT WORLD AND Z IS {2} WRT WORLD\r\n",
                indent, vAxis.ToPdmsDirection(), extrDir.ToPdmsDirection());
            sb.AppendFormat("{0}POS {1} WRT WORLD\r\n", indent, sec.StartPoint.ToPdmsPosition());
            sb.AppendFormat("{0}NEW LOOP\r\n", indent);
            foreach (var pt in verts)
            {
                sb.AppendFormat("{0}NEW VERT\r\n", indent);
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0}AT X {1:0.##}mm Y {2:0.##}mm\r\n", indent, pt[0], pt[1]);
            }
        }

        private static bool IsCosmeticDetail(SupportElement3D item)
        {
            if (item == null) return false;
            string r = (item.Role ?? "").ToUpperInvariant();
            // In Lightweight / Fast-Orbit mode, skip small hex nuts and thin washers in 3D OpenGL
            // (all structural profiles, plates, clamps, U-bolt arches/legs, trunnions, and MTO remain 100% intact!)
            if (item is CylinderPrimitive3D)
            {
                if (r.Contains("-NUT") || r.EndsWith("NUT") || r.Contains("UNUT") || r == "WASHER")
                    return true;
            }
            return false;
        }

        private static double ComputeEffectiveBang(SectionMember3D sec)
        {
            Vector3D delta = sec.EndPoint - sec.StartPoint;
            if (delta.Length > 1e-6 && Math.Abs(delta.Normalize().Z) > 0.9)
            {
                // For vertical PDMS SCTN (Z=+U), BANG=0 has X=East & Y=North; positive BANG rotates CW around +Z.
                Vector3D h = new Vector3D(sec.ReferenceAxis.X, sec.ReferenceAxis.Y, 0);
                if (h.Length > 1e-6)
                {
                    double azCwFromEast = Math.Atan2(-h.Y, h.X) * 180.0 / Math.PI;
                    double bang = (azCwFromEast - sec.BetaAngle) % 360.0;
                    if (bang < 0) bang += 360.0;
                    return bang;
                }
            }
            return sec.BetaAngle;
        }

        /// <summary>
        /// Computes the exact 3D geometric bounding-box centroid across all generated support elements
        /// so STRU / FRMW / SUBS origin (P0) and the snappable PNODE sit right at the center of the support.
        /// </summary>
        public static Vector3D ComputeGeometricCenter(IList<SupportElement3D> elements, Vector3D fallback)
        {
            if (elements == null || elements.Count == 0)
                return fallback;

            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            double minZ = double.MaxValue, maxZ = double.MinValue;
            bool any = false;

            Action<Vector3D> includePt = pt =>
            {
                any = true;
                if (pt.X < minX) minX = pt.X; if (pt.X > maxX) maxX = pt.X;
                if (pt.Y < minY) minY = pt.Y; if (pt.Y > maxY) maxY = pt.Y;
                if (pt.Z < minZ) minZ = pt.Z; if (pt.Z > maxZ) maxZ = pt.Z;
            };

            foreach (var elem in elements)
            {
                if (elem is SectionMember3D)
                {
                    var s = (SectionMember3D)elem;
                    includePt(s.StartPoint);
                    includePt(s.EndPoint);
                }
                else if (elem is BoxPrimitive3D)
                {
                    var b = (BoxPrimitive3D)elem;
                    Vector3D az = b.AxisZ.Normalize();
                    Vector3D ay = b.AxisY.Normalize();
                    Vector3D ax = Vector3D.Cross(ay, az);
                    if (ax.Length < 1e-6) ax = new Vector3D(1, 0, 0);
                    else ax = ax.Normalize();
                    Vector3D hx = ax * (b.XLen * 0.5);
                    Vector3D hy = ay * (b.YLen * 0.5);
                    Vector3D hz = az * (b.ZLen * 0.5);
                    includePt(b.Center - hx - hy - hz);
                    includePt(b.Center + hx + hy + hz);
                    includePt(b.Center - hx + hy - hz);
                    includePt(b.Center + hx - hy + hz);
                }
                else if (elem is CylinderPrimitive3D)
                {
                    var c = (CylinderPrimitive3D)elem;
                    Vector3D az = c.AxisZ.Normalize();
                    Vector3D hh = az * (c.Height * 0.5);
                    double r = c.Diameter * 0.5;
                    Vector3D pTop = c.Center + hh;
                    Vector3D pBot = c.Center - hh;
                    includePt(new Vector3D(pTop.X - r, pTop.Y - r, pTop.Z));
                    includePt(new Vector3D(pTop.X + r, pTop.Y + r, pTop.Z));
                    includePt(new Vector3D(pBot.X - r, pBot.Y - r, pBot.Z));
                    includePt(new Vector3D(pBot.X + r, pBot.Y + r, pBot.Z));
                }
                else if (elem is TorusPrimitive3D)
                {
                    var t = (TorusPrimitive3D)elem;
                    double r = t.OuterRadius;
                    includePt(new Vector3D(t.Center.X - r, t.Center.Y - r, t.Center.Z - r));
                    includePt(new Vector3D(t.Center.X + r, t.Center.Y + r, t.Center.Z + r));
                }
                else if (elem is Extrusion2D3D)
                {
                    var ex = (Extrusion2D3D)elem;
                    if (ex.Vertices2D != null && ex.Vertices2D.Count > 0)
                    {
                        Vector3D u = ex.AxisU.Normalize();
                        Vector3D v = ex.AxisV.Normalize();
                        Vector3D d = ex.ExtrudeDir.Normalize() * ex.HeightMm;
                        foreach (var pt in ex.Vertices2D)
                        {
                            Vector3D w0 = ex.Origin + (u * pt[0]) + (v * pt[1]);
                            includePt(w0);
                            includePt(w0 + d);
                        }
                    }
                    else
                    {
                        includePt(ex.Origin);
                    }
                }
            }

            if (!any) return fallback;
            return new Vector3D(0.5 * (minX + maxX), 0.5 * (minY + maxY), 0.5 * (minZ + maxZ));
        }

        private static string EscapePdms(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("'", "''");
        }
    }
}
