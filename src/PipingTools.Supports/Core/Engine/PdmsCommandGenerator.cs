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

            // Remember original pipe element if available (NEVER store '=0/0' NULREF from implied TUBI!)
            if (IsValidPdmsRef(req.Pipe.RefNo))
                sb.AppendFormat("!origPipeRef = {0}\r\n", req.Pipe.RefNo.Trim());
            else if (IsValidPdmsRef(req.Pipe.BranchName))
                sb.AppendFormat("!origPipeRef = {0}\r\n", req.Pipe.BranchName.Trim());
            else if (IsValidPdmsRef(req.Pipe.PipeName))
                sb.AppendFormat("!origPipeRef = {0}\r\n", req.Pipe.PipeName.Trim());
            else
                sb.AppendLine("!origPipeRef = !!CE");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  !origPipeRef = !!CE");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("!newAttaRefStr = ''");

            // If updating an existing placed support (Edit Mode), cleanly remove its old ATTA and old STRU first.
            // IMPORTANT PDMS 12.1 SP4 FIX: Always save & restore owning BRAN after DELETE ATTA so !!CE NEVER stays =0/0!
            bool isReplacingExisting = !string.IsNullOrEmpty(req.ReplaceExistingStruRef) ||
                                       !string.IsNullOrEmpty(req.ReplaceExistingAttaRef) ||
                                       !string.IsNullOrEmpty(req.ReplaceExistingTag);
            if (isReplacingExisting)
            {
                sb.AppendLine("$* --- Replace Existing Support STRU & Isodraft ATTA (Edit Mode) ---");
                if (IsValidPdmsRef(req.ReplaceExistingAttaRef))
                {
                    sb.AppendFormat("{0}\r\n", req.ReplaceExistingAttaRef.Trim());
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  IF (!!CE.TYPE EQ 'ATTA') THEN");
                    sb.AppendLine("    !attaBranOwn = !!CE.OWNER");
                    sb.AppendLine("    IF (!origPipeRef EQ !!CE) THEN");
                    sb.AppendLine("      !origPipeRef = !attaBranOwn");
                    sb.AppendLine("    ENDIF");
                    sb.AppendLine("    REM CE");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    DELETE ATTA");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    $!attaBranOwn");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("  ENDIF");
                    sb.AppendLine("ENDHANDLE");
                }

                string oldAttaTag = !string.IsNullOrEmpty(req.ReplaceExistingTag)
                    ? req.ReplaceExistingTag.Trim().TrimStart('/')
                    : tag;
                if (!string.IsNullOrEmpty(oldAttaTag))
                {
                    sb.AppendLine("$!origPipeRef");
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  !attaScope = !!CE");
                    sb.AppendLine("  IF (!attaScope.TYPE NEQ 'PIPE' AND !attaScope.TYPE NEQ 'BRAN') THEN");
                    sb.AppendLine("    !attaScope = !attaScope.OWNER");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("  ENDIF");
                    sb.AppendLine("  $!attaScope");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("  ELSEHANDLE NONE");
                    sb.AppendLine("    VAR !oldAttas COLLECT ALL ATTA FOR CE");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      !oldAttas = object ARRAY()");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    DO !oa VALUES !oldAttas");
                    sb.AppendLine("      !oad = !oa.dbref()");
                    sb.AppendLine("      HANDLE ANY");
                    sb.AppendLine("        SKIP");
                    sb.AppendLine("      ENDHANDLE");
                    sb.AppendLine("      !oaStex = ''");
                    sb.AppendLine("      !oaStex = !oad.stex");
                    sb.AppendLine("      HANDLE ANY");
                    sb.AppendLine("      ENDHANDLE");
                    sb.AppendFormat("      IF (!oaStex EQ '{0}') THEN\r\n", EscapePdms(oldAttaTag));
                    sb.AppendLine("        !oaBranOwn = !oad.OWNER");
                    sb.AppendLine("        IF (!origPipeRef EQ !oad) THEN");
                    sb.AppendLine("          !origPipeRef = !oaBranOwn");
                    sb.AppendLine("        ENDIF");
                    sb.AppendLine("        $!oad");
                    sb.AppendLine("        REM CE");
                    sb.AppendLine("        HANDLE ANY");
                    sb.AppendLine("        ENDHANDLE");
                    sb.AppendLine("        DELETE ATTA");
                    sb.AppendLine("        HANDLE ANY");
                    sb.AppendLine("        ENDHANDLE");
                    sb.AppendLine("        $!oaBranOwn");
                    sb.AppendLine("        HANDLE ANY");
                    sb.AppendLine("        ENDHANDLE");
                    sb.AppendLine("      ENDIF");
                    sb.AppendLine("    ENDDO");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("ENDHANDLE");
                }

                if (IsValidPdmsRef(req.ReplaceExistingStruRef))
                {
                    sb.AppendFormat("{0}\r\n", req.ReplaceExistingStruRef.Trim());
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  IF (!!CE.TYPE EQ 'STRU') THEN");
                    sb.AppendLine("    !struZoneOwn = !!CE.OWNER");
                    sb.AppendLine("    REM CE");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    DELETE STRU");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    $!struZoneOwn");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("  ENDIF");
                    sb.AppendLine("ENDHANDLE");
                }
            }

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

            // Always create SUBS (holds detail primitives, real 3D extruded profiles, and lossless VFR2 pipe/offset edit metadata)
            string vfr1Meta = FormatVfr1Metadata(req);
            string vfr2Meta = FormatVfr2Metadata(req, geomCenter);

            sb.AppendLine("$!newStruRef");
            sb.AppendFormat("NEW SUBS {0}-DET\r\n", pdmsStruName);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  NEW SUBS");
            sb.AppendLine("ENDHANDLE");
            sb.AppendFormat("DESC '{0}'\r\n", EscapePdms(vfr2Meta));
            sb.AppendLine("PURP 'SUPP'");
            sb.AppendFormat("POS {0} WRT WORLD\r\n", centerPosPdms);
            sb.AppendLine(centerOriPdms);
            sb.AppendLine("!subsRef = !!CE");

            // Always create centered FRMW with snappable center P-Point (PNODE) and lossless VFR1 parameter edit metadata
            sb.AppendLine("$!newStruRef");
            sb.AppendFormat("NEW FRMW {0}-FRM\r\n", pdmsStruName);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  NEW FRMW");
            sb.AppendLine("ENDHANDLE");
            sb.AppendFormat("DESC '{0}'\r\n", EscapePdms(vfr1Meta));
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

            // 3. Create ATTA on Pipe Branch for Isodraft Tagging using Branch Line Class (PSPEC) & Pipe Bore from Catalog!
            if (req.CreateAttaForIsodraft)
            {
                int fallbackDnMm = 100;
                if (req.Pipe != null)
                {
                    if (!string.IsNullOrEmpty(req.Pipe.NpsSize))
                        fallbackDnMm = PipeSizeTable.FromNps(req.Pipe.NpsSize).DnMm;
                    else if (req.Pipe.PipeOdMm > 5.0)
                        fallbackDnMm = PipeSizeTable.FromOdMm(req.Pipe.PipeOdMm).DnMm;
                }
                AppendCatalogAttaCreationScript(sb, req, config, tag, fallbackDnMm);
            }

            // Highlight newly built support in 3D view
            sb.AppendLine("$!newStruRef");
            sb.AppendLine("ADD CE");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");

            return sb.ToString();
        }

        /// <summary>
        /// Creates an Isodraft ATTA at the exact topological branch segment and selects its SPREF &amp; LSTU
        /// directly from the Pipe/Branch Line Class (PSPEC, e.g. /A1O/SGPCATA:125) and Nominal Bore in the PDMS Catalog
        /// so SPREF is NEVER Nulref and standard PDMS Piping Delete / Modify / Isodraft work 100% natively.
        /// </summary>
        private static void AppendCatalogAttaCreationScript(
            StringBuilder sb,
            SupportBuildRequest req,
            SupportConfig config,
            string tag,
            int fallbackDnMm)
        {
            string attaPosPdms = req.Pipe.Position.ToPdmsPosition();
            string attaType = string.IsNullOrEmpty(config.AttaType) ? "CCCC" : config.AttaType;

            sb.AppendLine("$* --- Create Catalog-Linked Isodraft Attachment (ATTA) from Line Class PSPEC & Bore ---");
            sb.AppendLine("$!origPipeRef");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  $* No active pipe element for ATTA creation");
            sb.AppendLine("ELSEHANDLE NONE");
            sb.AppendLine("  !targetBran = object DBREF()");
            sb.AppendLine("  IF (!!CE.TYPE EQ 'PIPE') THEN");
            sb.AppendLine("    !targetBran = !!CE.MEMBERS[1]");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      !targetBran = object DBREF()");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("  ELSEIF (!!CE.TYPE EQ 'BRAN') THEN");
            sb.AppendLine("    !targetBran = !!CE");
            sb.AppendLine("  ELSEIF (!!CE.TYPE EQ 'TUBI') THEN");
            sb.AppendLine("    !tOwn = !!CE.OWNER");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      !tOwn = object DBREF()");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("    IF (!tOwn NEQ NULREF AND !tOwn.TYPE EQ 'BRAN') THEN");
            sb.AppendLine("      !targetBran = !tOwn");
            sb.AppendLine("    ELSEIF (!tOwn NEQ NULREF) THEN");
            sb.AppendLine("      !targetBran = !tOwn.OWNER");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("        !targetBran = object DBREF()");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("    ENDIF");
            sb.AppendLine("  ELSE");
            sb.AppendLine("    !cOwn = !!CE.OWNER");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      !cOwn = object DBREF()");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("    IF (!cOwn NEQ NULREF AND !cOwn.TYPE EQ 'BRAN') THEN");
            sb.AppendLine("      !targetBran = !cOwn");
            sb.AppendLine("    ENDIF");
            sb.AppendLine("  ENDIF");

            sb.AppendLine("  IF (!targetBran NEQ NULREF AND !targetBran.TYPE EQ 'BRAN') THEN");
            sb.AppendLine("    $!targetBran");
            sb.AppendLine("    FORWARDS");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("    ENDHANDLE");

            // Resolve Line Class Specification (PSPE) from BRAN or owning PIPE
            sb.AppendLine("    !branSpec = !targetBran.PSPE");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      !branSpec = object DBREF()");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("    IF (!branSpec EQ NULREF) THEN");
            sb.AppendLine("      !branSpec = !targetBran.OWNER.PSPE");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("        !branSpec = object DBREF()");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("    ENDIF");

            // Resolve Branch nominal bore & topological upstream insertion member along the branch centerline
            sb.AppendFormat(CultureInfo.InvariantCulture, "    !segBore = {0}\r\n", fallbackDnMm);
            sb.AppendLine("    !segBore = !targetBran.HBORE.REAL()");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendFormat(CultureInfo.InvariantCulture, "      !segBore = {0}\r\n", fallbackDnMm);
            sb.AppendLine("    ENDHANDLE");
            sb.AppendFormat("    !attaTargetPos = {0}\r\n", attaPosPdms);
            sb.AppendLine("    !insAfter = !targetBran");
            sb.AppendLine("    !bestSegDist = 9999999");
            sb.AppendLine("    !prevPt = !targetBran.HPOS.WRT(WORLD)");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      !prevPt = !attaTargetPos");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("    !prevComp = !targetBran");
            sb.AppendLine("    !bMems = !targetBran.MEMBERS");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      !bMems = object ARRAY()");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("    DO !bm VALUES !bMems");
            sb.AppendLine("      !curPt = !bm.POSITION.WRT(WORLD)");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("        SKIP");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("      !segLen = !prevPt.DISTANCE(!curPt)");
            sb.AppendLine("      IF (!segLen GT 1) THEN");
            sb.AppendLine("        !dSum = !prevPt.DISTANCE(!attaTargetPos) + !attaTargetPos.DISTANCE(!curPt) - !segLen");
            sb.AppendLine("        IF (!dSum LT !bestSegDist) THEN");
            sb.AppendLine("          !bestSegDist = !dSum");
            sb.AppendLine("          !insAfter = !prevComp");
            sb.AppendLine("        ENDIF");
            sb.AppendLine("      ENDIF");
            sb.AppendLine("      !prevPt = !curPt");
            sb.AppendLine("      !prevComp = !bm");
            sb.AppendLine("    ENDDO");
            sb.AppendLine("    !tailPt = !targetBran.TPOS.WRT(WORLD)");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      !tailPt = !prevPt");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("    !tailLen = !prevPt.DISTANCE(!tailPt)");
            sb.AppendLine("    IF (!tailLen GT 1) THEN");
            sb.AppendLine("      !dTail = !prevPt.DISTANCE(!attaTargetPos) + !attaTargetPos.DISTANCE(!tailPt) - !tailLen");
            sb.AppendLine("      IF (!dTail LT !bestSegDist) THEN");
            sb.AppendLine("        !insAfter = !prevComp");
            sb.AppendLine("      ENDIF");
            sb.AppendLine("    ENDIF");

            // Navigate to exact upstream member (or BRAN head) and update !segBore from upstream leave bore
            sb.AppendLine("    $!insAfter");
            sb.AppendLine("    IF (!insAfter.TYPE NEQ 'BRAN') THEN");
            sb.AppendLine("      !upBore = !insAfter.LBORE.REAL()");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("        !upBore = !segBore");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("      IF (!upBore GT 0) THEN");
            sb.AppendLine("        !segBore = !upBore");
            sb.AppendLine("      ENDIF");
            sb.AppendLine("    ENDIF");

            sb.AppendLine("    NEW ATTA");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      $* Could not insert ATTA under branch");
            sb.AppendLine("    ELSEHANDLE NONE");
            sb.Append(BuildAttaCatalogSelectBlock("      ", "!branSpec", "!segBore", config.AttaSpref));
            sb.AppendLine("      ARRIVE 1 LEAVE 2");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("      ORI");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendFormat("      POS {0} WRT WORLD\r\n", attaPosPdms);
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("      IF (!branSpec NEQ NULREF) THEN");
            sb.AppendLine("        SEL LSTU WITH SPEC $!branSpec");
            sb.AppendLine("        HANDLE ANY");
            sb.AppendLine("          SEL LSTU");
            sb.AppendLine("          HANDLE ANY");
            sb.AppendLine("          ENDHANDLE");
            sb.AppendLine("        ENDHANDLE");
            sb.AppendLine("      ELSE");
            sb.AppendLine("        SEL LSTU");
            sb.AppendLine("        HANDLE ANY");
            sb.AppendLine("        ENDHANDLE");
            sb.AppendLine("      ENDIF");
            sb.AppendFormat("      ATTY {0}\r\n", attaType);
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendFormat("      STEX '{0}'\r\n", EscapePdms(tag));
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("      !newAttaRefStr = !!CE.REF.STRING()");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("  ENDIF");
            sb.AppendLine("ENDHANDLE");
        }

        /// <summary>
        /// Builds reusable PML2 catalog SPREF selection logic for an ATTA element (when !!CE is ATTA),
        /// resolving SPREF from the Branch's Line Class PSPEC (e.g. /A1O/SGPCATA:125) and pipe bore.
        /// </summary>
        public static string BuildAttaCatalogSelectBlock(string indent, string specVar, string boreVar, string explicitAttaSpref)
        {
            var b = new StringBuilder();

            if (!string.IsNullOrEmpty(explicitAttaSpref))
            {
                b.AppendFormat("{0}SPREF {1}\r\n", indent, explicitAttaSpref.Trim());
                b.AppendFormat("{0}HANDLE ANY\r\n", indent);
                b.AppendFormat("{0}ENDHANDLE\r\n", indent);
            }

            // Tier 1: Native PDMS SELECT WITH SPEC $<LineClassSpec> (and common ATTA STYPs)
            b.AppendFormat("{0}IF (!!CE.SPREF EQ NULREF AND {1} NEQ NULREF) THEN\r\n", indent, specVar);
            b.AppendFormat("{0}  SELECT WITH SPEC ${1}\r\n", indent, specVar);
            b.AppendFormat("{0}  HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}  ENDHANDLE\r\n", indent);
            foreach (string styp in new[] { "ATTA", "CCCC", "XXXX", "SUPP", "HANG", "COMM" })
            {
                b.AppendFormat("{0}  IF (!!CE.SPREF EQ NULREF) THEN\r\n", indent);
                b.AppendFormat("{0}    SELECT WITH SPEC ${1} STYP '{2}'\r\n", indent, specVar, styp);
                b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
                b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
                b.AppendFormat("{0}  ENDIF\r\n", indent);
            }
            b.AppendFormat("{0}ENDIF\r\n", indent);

            // Tier 2: Direct SPCO lookup inside Line Class Spec $<specVar> matching GTYPE 'ATTA' & bore (e.g. /A1O/SGPCATA:125)
            b.AppendFormat("{0}IF (!!CE.SPREF EQ NULREF AND {1} NEQ NULREF) THEN\r\n", indent, specVar);
            b.AppendFormat("{0}  VAR !vfrSpcos COLLECT ALL SPCO WITH (GTYPE OF CATREF EQ 'ATTA') FOR ${1}\r\n", indent, specVar);
            b.AppendFormat("{0}  HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}    VAR !vfrSpcos COLLECT ALL SPCO FOR ${1}\r\n", indent, specVar);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}      !vfrSpcos = object ARRAY()\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}  ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}  !bestSpco = object DBREF()\r\n", indent);
            b.AppendFormat("{0}  !bestDiff = 999999\r\n", indent);
            b.AppendFormat("{0}  !boreSuffix = ':' + {1}.NINT().STRING()\r\n", indent, boreVar);
            b.AppendFormat("{0}  DO !sc VALUES !vfrSpcos\r\n", indent);
            b.AppendFormat("{0}    !scd = !sc.DBREF()\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}      SKIP\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    !gt = ''\r\n", indent);
            b.AppendFormat("{0}    !gt = !scd.CATREF.GTYPE.UPCASE()\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}      !gt = ''\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    !scNm = ''\r\n", indent);
            b.AppendFormat("{0}    !scNm = !scd.NAME.UPCASE()\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    IF (!gt NEQ 'ATTA' AND !scNm.MATCH('SGPCATA') EQ 0 AND !scNm.MATCH('ATTA') EQ 0) THEN\r\n", indent);
            b.AppendFormat("{0}      SKIP\r\n", indent);
            b.AppendFormat("{0}    ENDIF\r\n", indent);
            b.AppendFormat("{0}    !sb = -1\r\n", indent);
            b.AppendFormat("{0}    !sb = !scd.PBOR[1].REAL()\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}      !sb = !scd.CATREF.PPBOR[1].REAL()\r\n", indent);
            b.AppendFormat("{0}      HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}        !sb = -1\r\n", indent);
            b.AppendFormat("{0}      ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    IF (!sb LE 0 AND !scNm.MATCH(':') GT 0) THEN\r\n", indent);
            b.AppendFormat("{0}      !sb = !scNm.AFTER(':').REAL()\r\n", indent);
            b.AppendFormat("{0}      HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}        !sb = -1\r\n", indent);
            b.AppendFormat("{0}      ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    ENDIF\r\n", indent);
            b.AppendFormat("{0}    IF (!sb GT 0) THEN\r\n", indent);
            b.AppendFormat("{0}      !df = (!sb - {1}).ABS()\r\n", indent, boreVar);
            b.AppendFormat("{0}      IF (!df LT !bestDiff) THEN\r\n", indent);
            b.AppendFormat("{0}        !bestDiff = !df\r\n", indent);
            b.AppendFormat("{0}        !bestSpco = !scd\r\n", indent);
            b.AppendFormat("{0}      ENDIF\r\n", indent);
            b.AppendFormat("{0}    ELSEIF (!scNm.MATCH(!boreSuffix) GT 0) THEN\r\n", indent);
            b.AppendFormat("{0}      !bestDiff = 0\r\n", indent);
            b.AppendFormat("{0}      !bestSpco = !scd\r\n", indent);
            b.AppendFormat("{0}    ELSEIF (!bestSpco EQ NULREF) THEN\r\n", indent);
            b.AppendFormat("{0}      !bestSpco = !scd\r\n", indent);
            b.AppendFormat("{0}    ENDIF\r\n", indent);
            b.AppendFormat("{0}  ENDDO\r\n", indent);
            b.AppendFormat("{0}  IF (!bestSpco NEQ NULREF) THEN\r\n", indent);
            b.AppendFormat("{0}    SPREF $!bestSpco\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}  ENDIF\r\n", indent);
            b.AppendFormat("{0}ENDIF\r\n", indent);

            // Tier 3: Direct standard catalog naming convention /<LineClass>/SGPCATA:<BoreMm>
            b.AppendFormat("{0}IF (!!CE.SPREF EQ NULREF AND {1} NEQ NULREF) THEN\r\n", indent, specVar);
            b.AppendFormat("{0}  !directSpco = {1}.NAME + '/SGPCATA:' + {2}.NINT().STRING()\r\n", indent, specVar, boreVar);
            b.AppendFormat("{0}  SPREF $!directSpco\r\n", indent);
            b.AppendFormat("{0}  HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}  ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}ENDIF\r\n", indent);

            // Tier 4: Cross-spec catalog fallback if this specific Line Class spec lacked an ATTA table
            b.AppendFormat("{0}IF (!!CE.SPREF EQ NULREF) THEN\r\n", indent);
            b.AppendFormat("{0}  VAR !anyAttaSpcos COLLECT ALL SPCO WITH (GTYPE OF CATREF EQ 'ATTA')\r\n", indent);
            b.AppendFormat("{0}  HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}    !anyAttaSpcos = object ARRAY()\r\n", indent);
            b.AppendFormat("{0}  ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}  !bestAny = object DBREF()\r\n", indent);
            b.AppendFormat("{0}  !bestAnyDiff = 999999\r\n", indent);
            b.AppendFormat("{0}  DO !asc VALUES !anyAttaSpcos\r\n", indent);
            b.AppendFormat("{0}    !ascd = !asc.DBREF()\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}      SKIP\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    !asb = -1\r\n", indent);
            b.AppendFormat("{0}    !asb = !ascd.PBOR[1].REAL()\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}      !asb = -1\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}    IF (!asb GT 0) THEN\r\n", indent);
            b.AppendFormat("{0}      !adf = (!asb - {1}).ABS()\r\n", indent, boreVar);
            b.AppendFormat("{0}      IF (!adf LT !bestAnyDiff) THEN\r\n", indent);
            b.AppendFormat("{0}        !bestAnyDiff = !adf\r\n", indent);
            b.AppendFormat("{0}        !bestAny = !ascd\r\n", indent);
            b.AppendFormat("{0}      ENDIF\r\n", indent);
            b.AppendFormat("{0}    ELSEIF (!bestAny EQ NULREF) THEN\r\n", indent);
            b.AppendFormat("{0}      !bestAny = !ascd\r\n", indent);
            b.AppendFormat("{0}    ENDIF\r\n", indent);
            b.AppendFormat("{0}  ENDDO\r\n", indent);
            b.AppendFormat("{0}  IF (!bestAny NEQ NULREF) THEN\r\n", indent);
            b.AppendFormat("{0}    SPREF $!bestAny\r\n", indent);
            b.AppendFormat("{0}    HANDLE ANY\r\n", indent);
            b.AppendFormat("{0}    ENDHANDLE\r\n", indent);
            b.AppendFormat("{0}  ENDIF\r\n", indent);
            b.AppendFormat("{0}ENDIF\r\n", indent);

            return b.ToString();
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

        private static bool IsValidPdmsRef(string r)
        {
            if (string.IsNullOrEmpty(r)) return false;
            string t = r.Trim();
            if (t.Length == 0) return false;
            if (t == "=0/0" || t.StartsWith("=0/", StringComparison.Ordinal) ||
                string.Equals(t, "NULREF", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "UNSET", StringComparison.OrdinalIgnoreCase))
                return false;
            return t.StartsWith("=") || t.StartsWith("/");
        }

        private static string EscapePdms(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("'", "''");
        }

        private static string CleanMetaToken(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("|", "").Replace("~", "").Replace("'", "").Trim();
        }

        /// <summary>
        /// Serializes all support standard & override parameters into a compact PDMS 12.1 DESC string (&lt;= 115 chars) stored on FRMW.
        /// Format: VFR1|Std|Sub|H|A|B|Rot|Rol|HC|Mat|FM|Flags(LPA)|Area|Ser|MP|OM|OT|OH,OL,OW,OTK,OC
        /// </summary>
        public static string FormatVfr1Metadata(SupportBuildRequest req)
        {
            if (req == null || req.Standard == null) return "VFR1|GS1";
            string flags = string.Concat(
                req.LongerShoe ? "1" : "0",
                req.IncludeReinfPad ? "1" : "0",
                req.CreateAttaForIsodraft ? "1" : "0");

            string meta = string.Format(CultureInfo.InvariantCulture,
                "VFR1|{0}|{1}|{2:0.#}|{3:0.#}|{4:0.#}|{5:0.#}|{6:0.#}|{7}|{8}|{9}|{10}|{11}|{12}|{13}|{14}|{15}|{16:0.#},{17:0.#},{18:0.#},{19:0.#},{20:0.#}",
                CleanMetaToken(req.Standard.Code),
                CleanMetaToken(req.SubType),
                req.HeightH,
                req.SpanA,
                req.OffsetB,
                req.RotationDeg,
                req.RollDeg,
                CleanMetaToken(req.ShoeHeightCode),
                CleanMetaToken(req.MaterialCode),
                CleanMetaToken(req.FieldMethod),
                flags,
                CleanMetaToken(req.AreaNo),
                CleanMetaToken(req.SerialNo),
                CleanMetaToken(req.MotherPipeSize),
                CleanMetaToken(req.OverrideMemberSize),
                CleanMetaToken(req.OverrideTrunnionSize),
                req.OverrideHeightH,
                req.OverrideLengthL,
                req.OverrideWidthB,
                req.OverrideThicknessT,
                req.OverrideClearanceMm);

            return meta.Length <= 118 ? meta : meta.Substring(0, 118);
        }

        /// <summary>
        /// Serializes exact 3D pipe centerline position, direction, OD, insulation, centroid offset, and pipe refno (&lt;= 115 chars) on SUBS.
        /// Format: VFR2|Nps|Od|Insu|PosE,PosN,PosU|DirE,DirN,DirU|dGcE,dGcN,dGcU|PipeRef
        /// </summary>
        public static string FormatVfr2Metadata(SupportBuildRequest req, Vector3D geomCenter)
        {
            PipeContext p = (req != null && req.Pipe != null) ? req.Pipe : new PipeContext();
            Vector3D dir = p.Direction.Normalize();
            Vector3D dGc = geomCenter - p.Position;
            string meta = string.Format(CultureInfo.InvariantCulture,
                "VFR2|{0}|{1:0.#}|{2:0.#}|{3:0.#},{4:0.#},{5:0.#}|{6:0.####},{7:0.####},{8:0.####}|{9:0.#},{10:0.#},{11:0.#}|{12}",
                CleanMetaToken(p.NpsSize),
                p.PipeOdMm,
                p.InsulationThicknessMm,
                p.Position.X, p.Position.Y, p.Position.Z,
                dir.X, dir.Y, dir.Z,
                dGc.X, dGc.Y, dGc.Z,
                CleanMetaToken(p.RefNo));

            return meta.Length <= 118 ? meta : meta.Substring(0, 118);
        }

        /// <summary>
        /// Reconstructs a full SupportBuildRequest from PDMS/E3D STRU attributes (supporting BOTH lossless VFR1/VFR2 metadata
        /// AND already-placed legacy VFR supports via STRU.DESC + live 3D coordinates + host pipe/ATTA geometry).
        /// </summary>
        public static SupportBuildRequest ReconstructRequestFromPdmsData(
            StandardSupportRepository repo,
            string struRef,
            string struName,
            string zoneName,
            string struDesc,
            string frmDesc,
            string subDesc,
            Vector3D liveStruPos,
            Vector3D liveStruAxisX,
            bool hasLiveStruTransform,
            string attaRef,
            Vector3D? legacyPipePos,
            Vector3D? legacyPipeDir,
            string legacyPipeRefNo,
            double? legacyPipeInsuMm,
            double? legacyMinPrimU,
            double? legacyMaxPrimU)
        {
            if (repo == null) repo = new StandardSupportRepository();

            string cleanName = (struName ?? "").Trim().TrimStart('/');
            string tagFromDesc = cleanName;
            string stdFromDesc = "";
            string npsFromDesc = "6\"";
            string pipeNameFromDesc = "";

            // Parse STRU.DESC: "TAG | STDCODE | NPS 6" | /LINE-NAME"
            if (!string.IsNullOrEmpty(struDesc) && struDesc.IndexOf('|') >= 0)
            {
                string[] dp = struDesc.Split('|');
                if (dp.Length >= 1 && !string.IsNullOrEmpty(dp[0].Trim())) tagFromDesc = dp[0].Trim();
                if (dp.Length >= 2) stdFromDesc = dp[1].Trim();
                if (dp.Length >= 3) npsFromDesc = dp[2].Replace("NPS", "").Trim();
                if (dp.Length >= 4) pipeNameFromDesc = dp[3].Trim();
            }

            if (string.IsNullOrEmpty(stdFromDesc) && !string.IsNullOrEmpty(cleanName))
            {
                // Match longest standard code prefix from STRU name (e.g. "GS6A-4-100-003" -> "GS6")
                SupportStandardDef bestMatch = null;
                foreach (var cand in repo.GetAll())
                {
                    if (cleanName.StartsWith(cand.Code, StringComparison.OrdinalIgnoreCase))
                    {
                        if (bestMatch == null || cand.Code.Length > bestMatch.Code.Length)
                            bestMatch = cand;
                    }
                }
                if (bestMatch != null) stdFromDesc = bestMatch.Code;
            }

            bool hasVfr1 = !string.IsNullOrEmpty(frmDesc) && frmDesc.StartsWith("VFR1|", StringComparison.OrdinalIgnoreCase);
            bool hasVfr2 = !string.IsNullOrEmpty(subDesc) && subDesc.StartsWith("VFR2|", StringComparison.OrdinalIgnoreCase);

            string[] f1 = hasVfr1 ? frmDesc.Split('|') : null;
            if (f1 != null && f1.Length >= 2 && !string.IsNullOrEmpty(f1[1]))
                stdFromDesc = f1[1].Trim();

            SupportStandardDef def = repo.GetByCode(stdFromDesc);
            if (def == null) return null;

            var req = new SupportBuildRequest
            {
                Standard = def,
                TargetZone = !string.IsNullOrEmpty(zoneName) ? zoneName : "/ZONE-PIPE-SUPPORTS",
                SubType = def.UsesSubType ? (def.DefaultSubType ?? "") : "",
                HeightH = def.DefaultH > 0 ? def.DefaultH : 500.0,
                SpanA = def.DefaultA > 0 ? def.DefaultA : 600.0,
                OffsetB = def.DefaultB >= 0 ? def.DefaultB : 200.0,
                ReplaceExistingStruRef = !string.IsNullOrEmpty(struRef) ? struRef : (!string.IsNullOrEmpty(struName) ? struName : ""),
                ReplaceExistingAttaRef = attaRef ?? "",
                ReplaceExistingTag = !string.IsNullOrEmpty(tagFromDesc) ? tagFromDesc : cleanName
            };

            // 1. Reconstruct PipeContext
            PipeSizeInfo szInfo = PipeSizeTable.FromNps(string.IsNullOrEmpty(npsFromDesc) ? "6\"" : npsFromDesc);
            var pipe = new PipeContext
            {
                RefNo = legacyPipeRefNo ?? "",
                ElementType = "PIPE",
                PipeName = !string.IsNullOrEmpty(pipeNameFromDesc) ? pipeNameFromDesc : "PIPE-LINE",
                NpsSize = szInfo.Nps,
                NominalBoreMm = szInfo.DnMm,
                PipeOdMm = szInfo.OdMm,
                InsulationThicknessMm = legacyPipeInsuMm.HasValue ? Math.Max(0.0, legacyPipeInsuMm.Value) : 0.0,
                Position = legacyPipePos.HasValue ? legacyPipePos.Value : liveStruPos,
                Direction = (legacyPipeDir.HasValue && legacyPipeDir.Value.Length > 1e-6)
                    ? legacyPipeDir.Value.Normalize()
                    : (liveStruAxisX.Length > 1e-6 ? liveStruAxisX.Normalize() : new Vector3D(1, 0, 0))
            };

            if (hasVfr2)
            {
                string[] f2 = subDesc.Split('|');
                if (f2.Length >= 2 && !string.IsNullOrEmpty(f2[1]))
                {
                    PipeSizeInfo p2 = PipeSizeTable.FromNps(f2[1]);
                    pipe.NpsSize = p2.Nps;
                    pipe.NominalBoreMm = p2.DnMm;
                    pipe.PipeOdMm = p2.OdMm;
                }
                if (f2.Length >= 3) pipe.PipeOdMm = ParseMetaD(f2[2], pipe.PipeOdMm);
                if (f2.Length >= 4) pipe.InsulationThicknessMm = Math.Max(0.0, ParseMetaD(f2[3], pipe.InsulationThicknessMm));
                Vector3D storedPos = pipe.Position;
                if (f2.Length >= 5) storedPos = ParseVec3(f2[4], storedPos);
                if (f2.Length >= 6)
                {
                    Vector3D dVec = ParseVec3(f2[5], pipe.Direction);
                    if (dVec.Length > 1e-6) pipe.Direction = dVec.Normalize();
                }
                if (f2.Length >= 7 && hasLiveStruTransform)
                {
                    // If designer nudged/moved the support STRU in PDMS Model Editor, apply that exact world delta!
                    Vector3D dGc = ParseVec3(f2[6], new Vector3D(0, 0, 0));
                    Vector3D expectedCenter = storedPos + dGc;
                    Vector3D moveDelta = liveStruPos - expectedCenter;
                    if (moveDelta.Length > 1.0 && moveDelta.Length < 500000.0)
                        storedPos = storedPos + moveDelta;
                }
                pipe.Position = storedPos;
                if (f2.Length >= 8 && !string.IsNullOrEmpty(f2[7]))
                    pipe.RefNo = f2[7].Trim();
            }

            req.Pipe = pipe;

            // 2. Reconstruct Support Parameters (Lossless VFR1 or Legacy Tag + Geometry Fallback)
            if (hasVfr1 && f1.Length >= 15)
            {
                req.SubType = f1[2];
                req.HeightH = ParseMetaD(f1[3], req.HeightH);
                req.SpanA = ParseMetaD(f1[4], req.SpanA);
                req.OffsetB = ParseMetaD(f1[5], req.OffsetB);
                req.RotationDeg = ParseMetaD(f1[6], 0.0);
                req.RollDeg = ParseMetaD(f1[7], 0.0);
                if (!string.IsNullOrEmpty(f1[8])) req.ShoeHeightCode = f1[8];
                if (!string.IsNullOrEmpty(f1[9])) req.MaterialCode = f1[9];
                if (!string.IsNullOrEmpty(f1[10])) req.FieldMethod = f1[10];
                string flags = f1[11] ?? "";
                if (flags.Length >= 1) req.LongerShoe = flags[0] == '1';
                if (flags.Length >= 2) req.IncludeReinfPad = flags[1] == '1';
                if (flags.Length >= 3) req.CreateAttaForIsodraft = flags[2] == '1';
                if (!string.IsNullOrEmpty(f1[12])) req.AreaNo = f1[12];
                if (!string.IsNullOrEmpty(f1[13])) req.SerialNo = f1[13];
                if (!string.IsNullOrEmpty(f1[14])) req.MotherPipeSize = f1[14];
                if (f1.Length >= 16) req.OverrideMemberSize = f1[15] ?? "";
                if (f1.Length >= 17) req.OverrideTrunnionSize = f1[16] ?? "";
                if (f1.Length >= 18 && !string.IsNullOrEmpty(f1[17]))
                {
                    string[] ov = f1[17].Split(',');
                    if (ov.Length >= 1) req.OverrideHeightH = ParseMetaD(ov[0], 0.0);
                    if (ov.Length >= 2) req.OverrideLengthL = ParseMetaD(ov[1], 0.0);
                    if (ov.Length >= 3) req.OverrideWidthB = ParseMetaD(ov[2], 0.0);
                    if (ov.Length >= 4) req.OverrideThicknessT = ParseMetaD(ov[3], 0.0);
                    if (ov.Length >= 5) req.OverrideClearanceMm = ParseMetaD(ov[4], -1.0);
                }

                // If designer rotated the STRU in PDMS around U ("Rot Last +90" / Model Editor), reflect live RotationDeg!
                if (hasLiveStruTransform && liveStruAxisX.Length > 0.2)
                {
                    double liveRot = ComputePlanRotationFromPipe(pipe, liveStruAxisX);
                    if (Math.Abs(NormalizeDeg180(liveRot - req.RotationDeg)) > 1.0)
                        req.RotationDeg = Math.Round(liveRot, 1);
                }
            }
            else
            {
                // Legacy placed support without VFR1: parse tokens from tag + estimate orientation & height H from 3D model
                req.MaterialCode = MaterialTable.GuessFromPipeSpec(pipe.PipeName);
                req.ShoeHeightCode = PipeSizeTable.GetShoeHeightCode(pipe.InsulationThicknessMm);
                SupportCodingEngine.TryExtractTokensFromTag(def, req.ReplaceExistingTag, req);
                pipe.MaterialCode = req.MaterialCode;

                if (def.UsesShoeHeightCode)
                    req.HeightH = PipeSizeTable.GetShoeHeightFromCode(req.ShoeHeightCode);

                if (hasLiveStruTransform && liveStruAxisX.Length > 0.2 && legacyPipeDir.HasValue)
                    req.RotationDeg = Math.Round(ComputePlanRotationFromPipe(pipe, liveStruAxisX), 1);

                if (def.UsesHeightH && !def.UsesShoeHeightCode && legacyPipePos.HasValue)
                {
                    bool fromCl = SupportGeometryBuilder.IsHeightFromPipeCenterline(def);
                    double elevE = fromCl ? pipe.Position.Z : (pipe.Position.Z - pipe.PipeOdMm * 0.5);
                    if ((def.Archetype == GeometryArchetype.PortalFrameHanging || def.Code == "RS28") && legacyMaxPrimU.HasValue)
                    {
                        double estH = Math.Round(legacyMaxPrimU.Value - elevE);
                        if (estH >= 50.0 && estH <= 5000.0) req.HeightH = estH;
                    }
                    else if (legacyMinPrimU.HasValue)
                    {
                        double estH = Math.Round(elevE - legacyMinPrimU.Value);
                        if (estH >= 50.0 && estH <= 5000.0) req.HeightH = estH;
                    }
                }
            }

            req.Pipe.MaterialCode = req.MaterialCode;
            return req;
        }

        private static double ComputePlanRotationFromPipe(PipeContext pipe, Vector3D struAxisX)
        {
            Vector3D ax = new Vector3D(struAxisX.X, struAxisX.Y, 0);
            if (ax.Length < 1e-5) return 0.0;
            ax = ax.Normalize();

            if (pipe != null && pipe.IsVertical)
            {
                return NormalizeDeg180(Math.Atan2(ax.X, ax.Y) * 180.0 / Math.PI);
            }

            Vector3D pDir = (pipe != null && pipe.Direction.Length > 1e-6) ? pipe.Direction : new Vector3D(1, 0, 0);
            Vector3D horiz = new Vector3D(pDir.X, pDir.Y, 0);
            if (horiz.Length < 1e-5) horiz = new Vector3D(1, 0, 0);
            horiz = horiz.Normalize();

            double cosR = horiz.X * ax.X + horiz.Y * ax.Y;
            double sinR = horiz.Y * ax.X - horiz.X * ax.Y;
            return NormalizeDeg180(Math.Atan2(sinR, cosR) * 180.0 / Math.PI);
        }

        private static double NormalizeDeg180(double deg)
        {
            while (deg > 180.0) deg -= 360.0;
            while (deg <= -180.0) deg += 360.0;
            return deg;
        }

        private static double ParseMetaD(string s, double fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            double v;
            if (double.TryParse(s.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        private static Vector3D ParseVec3(string csv, Vector3D fallback)
        {
            if (string.IsNullOrEmpty(csv)) return fallback;
            string[] p = csv.Split(',');
            if (p.Length < 3) return fallback;
            return new Vector3D(
                ParseMetaD(p[0], fallback.X),
                ParseMetaD(p[1], fallback.Y),
                ParseMetaD(p[2], fallback.Z));
        }
    }
}
