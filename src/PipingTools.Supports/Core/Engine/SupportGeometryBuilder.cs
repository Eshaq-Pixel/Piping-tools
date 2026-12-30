using System;
using System.Collections.Generic;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Engine
{
    /// <summary>
    /// 3D parametric geometry generator for all 119 pipe support standards in P0206-000000-VFR-DRW-PD-001 (Pages 1-143).
    /// Produces exact PDF-faithful world-space structural sections (SCTN/GENSEC/EXTR), arbitrary 2D extruded contours
    /// (Ω-shaped U-Bands, 2-piece bolted flat-strap clamps, 120-deg curved pads/cradles, contoured shoe diaphragms,
    /// triangular stiffener gussets, J-hook beam clamps, chamfered lugs), hollow pipe cylinders, and round-rod U-bolts.
    /// </summary>
    public class SupportGeometryBuilder
    {
        private readonly StandardSupportRepository _repo;

        public SupportGeometryBuilder(StandardSupportRepository repo)
        {
            _repo = repo;
        }

        public SupportBuildResult Build(SupportBuildRequest req, SupportConfig config, bool isE3d)
        {
            var result = new SupportBuildResult();
            if (req == null || req.Standard == null)
                throw new ArgumentNullException("req");

            PipeContext pipe = req.Pipe ?? new PipeContext();
            SupportStandardDef def = req.Standard;
            SupportDimensionRow dim = _repo.ResolveDimension(def, pipe.NpsSize);

            // Apply manual overrides if specified (0 or empty = Auto from P0206 PDF tables)
            if (!string.IsNullOrEmpty(req.OverrideMemberSize))
                dim.MemberSize = req.OverrideMemberSize.Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(req.OverrideTrunnionSize))
                dim.TrunnionSize = req.OverrideTrunnionSize.Trim();
            if (req.OverrideHeightH > 0)
                dim.H = req.OverrideHeightH;
            if (req.OverrideLengthL > 0)
                dim.L = req.OverrideLengthL;
            if (req.OverrideWidthB > 0)
                dim.B = req.OverrideWidthB;
            if (req.OverrideThicknessT > 0)
            {
                dim.T = req.OverrideThicknessT;
                dim.T1 = req.OverrideThicknessT;
            }

            result.ResolvedDimension = dim;
            result.SupportTag = SupportCodingEngine.GenerateTag(req);

            // Check engineering limits and collect warnings
            ValidateEngineeringLimits(req, def, dim, pipe, result.Warnings);

            // Build orthonormal coordinate frame at pipe centerline
            // frame = plumb vertical frame aligned to pipe plan azimuth (columns, trunnions, portal frames)
            // pipeFrame = true 3D sloped pipe frame (shoes, clamps, U-bolts, U-bands, pads, continuous beams)
            CoordinateFrame frame = CoordinateFrame.FromPipe(pipe, req.RotationDeg);
            CoordinateFrame pipeFrame = frame.PipeAlignedFrame;
            double pipeR = pipe.PipeOdMm * 0.5;
            if (pipeR <= 0) pipeR = PipeSizeTable.FromNps(pipe.NpsSize).OdMm * 0.5;

            var elems = result.Elements;

            switch (def.Archetype)
            {
                case GeometryArchetype.ShoeSlide:
                case GeometryArchetype.ShoeAnchor:
                case GeometryArchetype.ShoeGuide:
                case GeometryArchetype.ShoeDirectionalStop:
                    BuildShoeFamily(elems, pipeFrame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.TrunnionOnFoundation:
                case GeometryArchetype.TrunnionOnStructure:
                    BuildTrunnionFamily(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.AdjustStanchionOneBolt:
                    BuildAdjustStanchionOneBolt(elems, frame, req, dim, pipeR);
                    break;

                case GeometryArchetype.AdjustStanchionFourBolt:
                    BuildAdjustStanchionFourBolt(elems, frame, req, dim, pipeR);
                    break;

                case GeometryArchetype.BarePipeLugAnchor:
                    BuildBarePipeLugAnchor(elems, pipeFrame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.BarePipeStopper:
                    BuildBarePipeStopper(elems, pipeFrame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.UBoltRestraint:
                    BuildUBoltRestraint(elems, pipeFrame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.UBandRestraint:
                    BuildUBandRestraint(elems, pipeFrame, req, dim, pipeR);
                    break;

                case GeometryArchetype.NonMetalClampShoe:
                    BuildNonMetalClampShoe(elems, pipeFrame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.FieldSupportFrame:
                    BuildFieldSupportFrame(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.CantileverBracket:
                    BuildCantileverBracket(elems, frame, req, def, dim, pipeR, false);
                    break;

                case GeometryArchetype.KneeBracedBracket:
                    BuildCantileverBracket(elems, frame, req, def, dim, pipeR, true);
                    break;

                case GeometryArchetype.PortalFrameStanding:
                    BuildPortalFrame(elems, frame, req, def, dim, pipeR, false);
                    break;

                case GeometryArchetype.PortalFrameHanging:
                    BuildPortalFrame(elems, frame, req, def, dim, pipeR, true);
                    break;

                case GeometryArchetype.StandingLFrame:
                    BuildStandingLFrame(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.TPostFrame:
                    BuildTPostFrame(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.HeavyPipeTPost:
                    BuildHeavyPipeTPost(elems, frame, req, dim, pipeR);
                    break;

                case GeometryArchetype.SpanningBeam:
                    BuildSpanningBeam(elems, frame, req, dim, pipeR);
                    break;

                case GeometryArchetype.SleeperFoundation:
                    BuildSleeperFoundation(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.MotherPipeSupport:
                    BuildMotherPipeSupport(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.ValveSupport:
                    BuildValveSupport(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.ContinuousBeamSupport:
                    BuildContinuousBeamSupport(elems, pipeFrame, req, dim, pipeR);
                    break;

                case GeometryArchetype.SpringSupport:
                    BuildSpringSupport(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.RiserTrunnion:
                    BuildRiserTrunnion(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.PipeClampHardware:
                    BuildPipeClamp(elems, pipeFrame, def, dim, pipeR);
                    break;

                case GeometryArchetype.UBoltHardware:
                    BuildUBoltOnly(elems, pipeFrame, dim, pipeR, 0, true);
                    break;

                case GeometryArchetype.UBandHardware:
                    BuildUBandOnly(elems, pipeFrame, dim, pipeR, PipeSizeTable.ParseInches(pipe.NpsSize), false, req.OverrideWidthB);
                    break;

                case GeometryArchetype.BeamClampHardware:
                    BuildBeamClamp(elems, frame, dim, pipeR);
                    break;

                case GeometryArchetype.LugPlateHardware:
                    BuildLugPlate(elems, pipeFrame, dim, pipeR);
                    break;

                case GeometryArchetype.GussetBranchSupport:
                    BuildGussetBranchSupport(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.PipePadHardware:
                    BuildPipePad(elems, pipeFrame, def, dim, pipeR);
                    break;

                case GeometryArchetype.BasePlateDetail:
                    BuildBasePlateAssembly(elems, frame, dim, 0, -pipeR, true, true);
                    break;

                case GeometryArchetype.FoundationPedestal:
                    BuildFoundationPedestal(elems, frame, req, def, dim, pipeR);
                    break;

                case GeometryArchetype.WasherHardware:
                    BuildWasherHardware(elems, frame, def, dim, pipeR);
                    break;

                case GeometryArchetype.StraightBoltHardware:
                    BuildStraightBoltHardware(elems, frame, req, dim, pipeR);
                    break;
            }

            // Apply optional 3D Roll rotation around the true pipe centerline (e.g. +/-45, +/-90, 180 deg)
            if (Math.Abs(req.RollDeg) > 1e-6)
            {
                Vector3D rollAxis = (pipe.Direction.Length > 1e-6) ? pipe.Direction.Normalize() : frame.AxisX;
                SupportTransform.RotateAll(elems, frame.Origin, rollAxis, req.RollDeg);
            }

            result.GeneratedScript = PdmsCommandGenerator.Generate(req, result, config, isE3d);
            return result;
        }

        /// <summary>
        /// True when Height H is measured from Pipe Centerline (ELEV "E" = CL) to Base (ELEV "F") per PDF sheets;
        /// false when H is measured from Bottom of Pipe (BOP) to Base.
        /// </summary>
        public static bool IsHeightFromPipeCenterline(GeometryArchetype arch)
        {
            return arch == GeometryArchetype.TrunnionOnFoundation ||
                   arch == GeometryArchetype.TrunnionOnStructure ||
                   arch == GeometryArchetype.AdjustStanchionOneBolt ||
                   arch == GeometryArchetype.AdjustStanchionFourBolt ||
                   arch == GeometryArchetype.SpringSupport;
        }

        public static bool IsHeightFromPipeCenterline(SupportStandardDef def)
        {
            if (def == null) return false;
            return IsHeightFromPipeCenterline(def.Archetype) ||
                   string.Equals(def.Code, "RS84", StringComparison.OrdinalIgnoreCase);
        }

        private static void ValidateEngineeringLimits(SupportBuildRequest req, SupportStandardDef def,
            SupportDimensionRow dim, PipeContext pipe, List<string> warnings)
        {
            double maxH = dim.MaxHeightMm > 0 ? dim.MaxHeightMm : def.MaxH;
            if (def.Code == "RS94")
            {
                string sub = (req.SubType ?? "A").ToUpperInvariant();
                maxH = sub == "A" ? 1000 : (sub == "B" ? 1800 : 2800);
            }
            if (def.UsesHeightH && maxH > 0 && req.HeightH > maxH)
                warnings.Add(string.Format("Height H={0:0}mm exceeds standard max H={1:0}mm ({2}).", req.HeightH, maxH, def.Code));

            double pipeR = pipe.PipeOdMm > 0 ? pipe.PipeOdMm * 0.5 : PipeSizeTable.FromNps(pipe.NpsSize).OdMm * 0.5;
            if (def.UsesHeightH && IsHeightFromPipeCenterline(def))
            {
                double minClH = Math.Ceiling(pipeR + 60.0);
                if (req.HeightH < minClH)
                    warnings.Add(string.Format("Height H={0:0}mm (from Pipe CL) is less than minimum {1:0}mm (Pipe Radius {2:0}mm + clearance).",
                        req.HeightH, minClH, pipeR));
            }

            double maxA = dim.MaxSpanMm > 0 ? dim.MaxSpanMm : def.MaxA;
            if (def.UsesSpanA && maxA > 0 && req.SpanA > maxA)
                warnings.Add(string.Format("Span A={0:0}mm exceeds standard max A={1:0}mm ({2}).", req.SpanA, maxA, def.Code));

            if (def.UsesShoeHeightCode && pipe.InsulationThicknessMm > 0)
            {
                double shoeH = PipeSizeTable.GetShoeHeightFromCode(req.ShoeHeightCode);
                if (shoeH <= pipe.InsulationThicknessMm)
                    warnings.Add(string.Format("Shoe height H={0:0}mm is <= insulation thickness ({1:0}mm).", shoeH, pipe.InsulationThicknessMm));
            }
        }

        #region 1. Shoe Family (S1, S6, S10, AS1, AS3, GS1, GS3, DS1, DS3, DS7, DS8)

        private static void BuildShoeFamily(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            double H = req.OverrideHeightH > 0 ? req.OverrideHeightH :
                       (def.UsesShoeHeightCode ? PipeSizeTable.GetShoeHeightFromCode(req.ShoeHeightCode) : (dim.H > 0 ? dim.H : 100));
            double L = req.OverrideLengthL > 0 ? req.OverrideLengthL
                     : (dim.L > 0 ? dim.L : (def.HasAxialStoppers ? (sizeIn >= 26 ? 750 : 600) : (sizeIn >= 26 ? 400 : 300)));
            if (req.OverrideLengthL <= 0 && def.UsesLongerShoeOption && req.LongerShoe)
                L = (L <= 300) ? 450 : (L + 350);

            double B = dim.B > 0 ? dim.B : (sizeIn <= 2.5 ? 100 : (sizeIn <= 10 ? 150 : (sizeIn <= 18 ? 200 : 300)));
            double t = dim.T > 0 ? dim.T : (sizeIn >= 18 ? 12 : 9);
            double zBottom = -pipeR - H;

            // Real 120-deg curved reinforcing pad (Extrusion2D3D) for >=10" SS, AS1/AS3 >=5" (Pg.28-29 "5\" TO 8\""), or user checked
            bool needPad = req.IncludeReinfPad ||
                           (sizeIn >= 10 && def.UsesReinfPadOption && (req.MaterialCode == "X" || req.MaterialCode == "Z")) ||
                           (def.Archetype == GeometryArchetype.ShoeAnchor && sizeIn >= 5.0);
            double padThk = needPad ? Math.Max(6.0, Math.Min(10.0, t * 0.75)) : 0.0;
            if (needPad)
            {
                var padPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + padThk, 120.0, -90.0);
                AddExtrusion2D(elems, f, "REINF-PAD", "120-deg Curved Reinforcing Pad", "REINF-PAD",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, L + 50.0, padPts, false);
            }

            double rContact = pipeR + padThk;

            // Bottom Shoe Flange Plate
            AddBox(elems, f, "SHOE-BASE", "Shoe Bottom Flange Plate", 0, 0, zBottom + t * 0.5, L, B, t);

            // Vertical Web Plate(s) contoured cleanly to pipe/pad OD
            if (sizeIn <= 8.0)
            {
                double webH = Math.Max(15.0, H - t - padThk + 4.0);
                AddBox(elems, f, "SHOE-WEB", "Shoe Vertical Web Plate", 0, 0, zBottom + t + webH * 0.5, L, t, webH);

                // Transverse end stiffener diaphragms on Anchor Shoes (AS1/AS3) & Directional Stops (DS1/DS3/DS7/DS8)
                if (def.Archetype == GeometryArchetype.ShoeAnchor || def.HasAxialStoppers)
                {
                    double halfW = Math.Min(B * 0.45, rContact * 0.88);
                    var stiffPts = Contour2DBuilder.MakePipeSaddlePlate(rContact, halfW, zBottom + t);
                    AddExtrusion2D(elems, f, "SHOE-STIFF-1", "Contoured End Stiffener Plate", "PL-" + Math.Round(t),
                        -L * 0.5 + 25, 0, 0, 0, 1, 0, 0, 0, 1, t, stiffPts, false);
                    AddExtrusion2D(elems, f, "SHOE-STIFF-2", "Contoured End Stiffener Plate", "PL-" + Math.Round(t),
                        L * 0.5 - 25, 0, 0, 0, 1, 0, 0, 0, 1, t, stiffPts, false);
                }
            }
            else
            {
                double webOffset = (sizeIn >= 26 && dim.A > 0) ? dim.A * 0.5 : Math.Min(B * 0.36, rContact * 0.55);
                double pipeDrop = rContact - Math.Sqrt(Math.Max(0.0, rContact * rContact - webOffset * webOffset));
                double webH = Math.Max(20.0, H - t - padThk + pipeDrop + 3.0);
                AddBox(elems, f, "SHOE-WEB-L", "Shoe Left Web Plate", 0, -webOffset, zBottom + t + webH * 0.5, L, t, webH);
                AddBox(elems, f, "SHOE-WEB-R", "Shoe Right Web Plate", 0, webOffset, zBottom + t + webH * 0.5, L, t, webH);

                // Contoured pipe-saddle end stiffener diaphragms (Extrusion2D3D) matching pipe curvature
                double halfW = Math.Min(webOffset - t * 0.5, rContact * 0.92);
                var stiffPts = Contour2DBuilder.MakePipeSaddlePlate(rContact, halfW, zBottom + t);
                AddExtrusion2D(elems, f, "SHOE-STIFF-1", "Contoured End Stiffener Diaphragm", "PL-" + Math.Round(t),
                    -L * 0.5 + 25, 0, 0, 0, 1, 0, 0, 0, 1, t, stiffPts, false);
                AddExtrusion2D(elems, f, "SHOE-STIFF-2", "Contoured End Stiffener Diaphragm", "PL-" + Math.Round(t),
                    L * 0.5 - 25, 0, 0, 0, 1, 0, 0, 0, 1, t, stiffPts, false);

                // Internal C10 cross channel for >= 26" (AS1/AS3/S6/GS1/GS3)
                if (sizeIn >= 26.0)
                {
                    AddSection(elems, f, "SHOE-CROSS", "C10", 0, -B * 0.45, zBottom + t + 50, 0, B * 0.45, zBottom + t + 50, 0);
                }
            }

            // PTFE Sliding Plate Assembly (S10 Pg.132): 1 strip (8"~22"), 2 strips (24"~30"), 3 strips (>=32")
            if (def.HasSlidingPlate)
            {
                int strips = sizeIn >= 32.0 ? 3 : (sizeIn >= 24.0 ? 2 : 1);
                double totalW = dim.A > 0 ? dim.A : (B + 30.0);
                double stripW = strips == 1 ? totalW : Math.Max(70.0, (totalW - (strips - 1) * 40.0) / strips);
                double padL = req.LongerShoe
                    ? (sizeIn <= 10.0 ? 558.0 : 708.0)
                    : (dim.D > 0 ? dim.D : (L + 58.0));
                for (int s = 0; s < strips; s++)
                {
                    double yPos = strips == 1 ? 0.0 : (-totalW * 0.5 + stripW * 0.5 + s * ((totalW - stripW) / (strips - 1)));
                    AddBox(elems, f, "PTFE-UPPER-" + (s + 1), "Upper Backing Plate (6mm)", 0, yPos, zBottom - 3.0, L, Math.Min(B, stripW), 6.0);
                    AddBox(elems, f, "PTFE-SHEET-" + (s + 1), "PTFE 2.5mm Sliding Sheet", 0, yPos, zBottom - 7.5, padL, stripW + 20.0, 3.0);
                    AddBox(elems, f, "PTFE-LOWER-" + (s + 1), "Lower Sliding Plate (6mm)", 0, yPos, zBottom - 12.0, padL, stripW + 20.0, 6.0);
                }
            }

            // Anchor Shoe Side Gusset Ribs (AS1/AS3 Pg.28-29) — welded directly to existing steel/insert plate
            if (def.Archetype == GeometryArchetype.ShoeAnchor)
            {
                double ribH = Math.Min(H * 0.65, 75.0);
                double ribW = Math.Max(25.0, Math.Min(45.0, B * 0.25));
                var ribL = Contour2DBuilder.MakeTriangleGusset(-B * 0.5, zBottom + t, ribW, ribH, 0.15);
                var ribR = Contour2DBuilder.MakeTriangleGusset(B * 0.5, zBottom + t, -ribW, ribH, 0.15);
                AddExtrusion2D(elems, f, "ANCHOR-RIB-L", "Anchor Welded Gusset Rib L", "PL-9",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, t, ribL, false);
                AddExtrusion2D(elems, f, "ANCHOR-RIB-R", "Anchor Welded Gusset Rib R", "PL-9",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, t, ribR, false);
            }

            // Guide Angles (GS1, GS3: 3mm clearance per Pg.57-58; DS7, DS8: 0mm clearance 3-Way Stop per Pg.48-49) — 60mm length
            if (def.HasGuideAngles)
            {
                string guideSym = !string.IsNullOrEmpty(req.OverrideMemberSize) ? req.OverrideMemberSize :
                                  (!string.IsNullOrEmpty(dim.SecondaryMember) ? dim.SecondaryMember :
                                  (!string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : (sizeIn <= 3 ? "A5" : (sizeIn <= 8 ? "A6" : "A7"))));
                StructuralProfileSpec gProf = StructuralProfileTable.Get(guideSym);
                double guideLen = 60.0;
                double defaultClr = (def.Code == "DS7" || def.Code == "DS8") ? 0.0 : 3.0;
                double clr = req.OverrideClearanceMm >= 0 ? req.OverrideClearanceMm : defaultClr;
                double yOff = B * 0.5 + clr + gProf.WidthMm * 0.5;
                double zAng = zBottom + gProf.DepthMm * 0.5;
                AddSection(elems, f, "GUIDE-L", guideSym, guideLen * 0.5, -yOff, zAng, -guideLen * 0.5, -yOff, zAng, 0);
                AddSection(elems, f, "GUIDE-R", guideSym, -guideLen * 0.5, yOff, zAng, guideLen * 0.5, yOff, zAng, 0);
            }

            // Axial Stopper Plates / Channel / H-Beam straddling existing beam under shoe (DS1, DS3, DS7, DS8 Pg.45-49)
            if (def.HasAxialStoppers)
            {
                double halfBeamGap = Math.Min(L * 0.34, 155.0);
                if (!string.IsNullOrEmpty(dim.MemberSize))
                {
                    StructuralProfileSpec mProf = StructuralProfileTable.Get(dim.MemberSize);
                    double zMem = zBottom - mProf.DepthMm * 0.5;
                    AddSection(elems, f, "AXIAL-STOP-1", dim.MemberSize, -halfBeamGap - mProf.WidthMm * 0.5, -B * 0.5, zMem,
                        -halfBeamGap - mProf.WidthMm * 0.5, B * 0.5, zMem, 0);
                    AddSection(elems, f, "AXIAL-STOP-2", dim.MemberSize, halfBeamGap + mProf.WidthMm * 0.5, -B * 0.5, zMem,
                        halfBeamGap + mProf.WidthMm * 0.5, B * 0.5, zMem, 0);
                }
                else
                {
                    double stopH = 150.0;
                    AddBox(elems, f, "AXIAL-STOP-1", "Axial Stopper Plate (150x9)", -halfBeamGap - 6, 0, zBottom - stopH * 0.5, 12, B, stopH);
                    AddBox(elems, f, "AXIAL-STOP-2", "Axial Stopper Plate (150x9)", halfBeamGap + 6, 0, zBottom - stopH * 0.5, 12, B, stopH);
                }
            }
        }

        #endregion

        #region 2. Trunnion & Adjustable Stanchion Families (AF31, AS31, DF31..35, DS31..32, GF31..33, GS35..36, RF31..37, RS31..32, ADS)

        private static void BuildTrunnionFamily(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // H = ELEV "E" (Pipe CL, z = 0) to ELEV "F" (Bottom of Base Plate / TOS, z = -H)
            double H = req.OverrideHeightH > 0 ? req.OverrideHeightH : (req.HeightH > 50 ? req.HeightH : (def.DefaultH > 0 ? def.DefaultH : 600));
            string trunNps = !string.IsNullOrEmpty(dim.TrunnionSize)
                ? dim.TrunnionSize
                : PipeSizeTable.FromNps(req.Pipe.NpsSize).DefaultTrunnionNps;
            PipeSizeInfo trunInfo = PipeSizeTable.FromNps(trunNps);
            double trunOd = trunInfo.OdMm;
            double bpThk = dim.T > 0 ? dim.T : 9;
            if (req.OverrideWidthB > 0) dim.A = req.OverrideWidthB;
            double effH = Math.Max(H, pipeR + bpThk + 40.0);
            double zBase = -effH;

            string sub = (req.SubType ?? "").ToUpperInvariant();
            bool isPaving = (sub == "P" || sub == "T") && def.Archetype == GeometryArchetype.TrunnionOnFoundation;

            // Visual pipe extends slightly into run pipe for clean weld saddle, while MtoCutLengthMm = exact fabrication cut length from pipe OD!
            double trunTopZ = -pipeR * 0.35;
            double trunBotZ = zBase + (def.HasBasePlate ? bpThk : 0.0);
            double fabCutLen = Math.Max(30.0, effH - pipeR - (def.HasBasePlate ? bpThk : 0.0));

            if (def.IsAdjustable)
            {
                double flgA = dim.A > 0 ? dim.A : trunOd + 80;
                double flgB = dim.B > 0 ? dim.B : (flgA - 45);
                double adjGap = 65.0;
                double boltD = dim.HoleDia > 0 ? Math.Max(12, dim.HoleDia - 2) : 16;

                if (def.IsTwoPieceTrunnion)
                {
                    // RF34, RF36, RF37: Upper 200mm shop trunnion Q1 + 4-bolt adjustable flanged joint + Lower field column Q2
                    double clearBelowBop = Math.Max(80.0, Math.Abs(trunBotZ) - pipeR);
                    double splitZ = -pipeR - Math.Min(200.0, clearBelowBop * 0.42);
                    AddPipeCyl(elems, f, "TRUNNION-Q1", "Shop Trunnion Pipe " + trunNps, 0, 0, (trunTopZ + splitZ + adjGap * 0.5) * 0.5,
                        trunInfo, Math.Max(40.0, trunTopZ - (splitZ + adjGap * 0.5)), 0, 1, 0, 0, 0, 1);
                    AddFourBoltFlangeJoint(elems, f, "ADJ", 0, 0, splitZ - adjGap * 0.5, flgA, flgB, bpThk, adjGap, boltD);
                    double colTop = splitZ - adjGap * 0.5;
                    if (colTop - trunBotZ > 25.0)
                    {
                        AddPipeCyl(elems, f, "COLUMN-Q2", "Field Column Pipe " + trunNps, 0, 0, (colTop + trunBotZ) * 0.5,
                            trunInfo, colTop - trunBotZ, 0, 1, 0, 0, 0, 1);
                    }
                }
                else
                {
                    // RF33, RF35, GF33: Upper trunnion + 4-bolt adjustable flanged joint directly at base
                    double colBot = zBase + bpThk + adjGap;
                    AddPipeCyl(elems, f, "TRUNNION", "Trunnion Pipe " + trunNps, 0, 0, (trunTopZ + colBot) * 0.5,
                        trunInfo, Math.Max(40.0, trunTopZ - colBot), 0, 1, 0, 0, 0, 1);
                    AddFourBoltFlangeJoint(elems, f, "ADJ", 0, 0, zBase + bpThk, flgA, flgB, bpThk, adjGap, boltD);
                }
            }
            else if (def.IsTwoPieceTrunnion)
            {
                // RF32, RS32: 2-piece welded trunnion with collar sleeve
                double clearBelowBop = Math.Max(60.0, Math.Abs(trunBotZ) - pipeR);
                double splitZ = -pipeR - Math.Min(200.0, clearBelowBop * 0.45);
                AddPipeCyl(elems, f, "TRUNNION-Q1", "Shop Trunnion Pipe " + trunNps, 0, 0, (trunTopZ + splitZ) * 0.5,
                    trunInfo, Math.Abs(trunTopZ - splitZ), 0, 1, 0, 0, 0, 1);
                AddPipeCyl(elems, f, "COLUMN-Q2", "Field Column Pipe " + trunNps, 0, 0, (splitZ + trunBotZ) * 0.5,
                    trunInfo, Math.Abs(splitZ - trunBotZ), 0, 1, 0, 0, 0, 1);
            }
            else
            {
                AddPipeCyl(elems, f, "TRUNNION", "Trunnion Pipe " + trunNps, 0, 0, (trunTopZ + trunBotZ) * 0.5,
                    trunInfo, Math.Max(30.0, trunTopZ - trunBotZ), 0, 1, 0, 0, 0, 1, fabCutLen);
            }

            // Base Plate + Expansion Anchor Bolts & 30mm Grout Pad (on Paving TYPE-P / TYPE-T)
            if (def.HasBasePlate)
            {
                BuildBasePlateAssembly(elems, f, dim, 0, zBase, isPaving, isPaving);
            }

            // Sliding Plate (DF31, DF33, GF31)
            if (def.HasSlidingPlate)
            {
                double bpA = dim.A > 0 ? dim.A : 160;
                AddBox(elems, f, "SLIDING-PLATE", "Base Sliding Plate (t=9mm)", 0, 0, zBase - 4.5, bpA + 40, bpA + 40, 9);
            }

            // Axial Stoppers & Guide Angles (A5, L=100mm) at base
            double plateW = dim.A > 0 ? dim.A : 160;
            StructuralProfileSpec a5 = StructuralProfileTable.Get("A5");
            double zA5 = zBase + a5.DepthMm * 0.5;
            bool isGs36Transverse = (def.Code == "GS36");
            if (def.HasAxialStoppers || isGs36Transverse)
            {
                // DF31/DF33: 0mm clearance axial stops along X; DS31/DS32/GS36: 3mm clearance along X per Pg.51-52/63
                double xClr = (def.Code == "DF31" || def.Code == "DF33") ? 0.0 : 3.0;
                double offStop = plateW * 0.5 + xClr + a5.WidthMm * 0.5;
                AddSection(elems, f, "STOPPER-X1", "A5", -offStop, -50, zA5, -offStop, 50, zA5, 0);
                AddSection(elems, f, "STOPPER-X2", "A5", offStop, 50, zA5, offStop, -50, zA5, 0);
            }
            if (def.HasGuideAngles && !isGs36Transverse)
            {
                // DF33: 0mm clearance (3-Way Stop Pg.43); GF31/GF33/DF35/GS35: 3mm clearance guide angles along Y
                double yClr = (def.Code == "DF33") ? 0.0 : 3.0;
                double offGuide = plateW * 0.5 + yClr + a5.WidthMm * 0.5;
                AddSection(elems, f, "GUIDE-Y1", "A5", 50, -offGuide, zA5, -50, -offGuide, zA5, 0);
                AddSection(elems, f, "GUIDE-Y2", "A5", -50, offGuide, zA5, 50, offGuide, zA5, 0);
            }
        }

        private static void AddFourBoltFlangeJoint(List<SupportElement3D> elems, CoordinateFrame f, string prefix,
            double lx, double ly, double zLowerTop, double plateA, double boltPitchB, double plateT, double gap, double boltD)
        {
            double zUpperBot = zLowerTop + gap;
            AddBox(elems, f, prefix + "-PLATE-UP", "Adjustable Upper Plate", lx, ly, zUpperBot + plateT * 0.5, plateA, plateA, plateT);
            AddBox(elems, f, prefix + "-PLATE-LO", "Adjustable Lower Plate", lx, ly, zLowerTop - plateT * 0.5, plateA, plateA, plateT);

            double off = boltPitchB * 0.5;
            double[] sx = { lx - off, lx + off, lx - off, lx + off };
            double[] sy = { ly - off, ly - off, ly + off, ly + off };
            double studLen = gap + plateT * 2 + 36;
            double nutD = boltD * 1.65;
            double nutH = Math.Max(10.0, boltD * 0.75);
            for (int i = 0; i < 4; i++)
            {
                AddCyl(elems, f, prefix + "-BOLT-" + (i + 1), "Adjusting Stud M" + Math.Round(boltD),
                    sx[i], sy[i], zLowerTop + gap * 0.5, boltD, studLen, 0, 1, 0, 0, 0, 1);
                // Upper + Lower double hex nuts per ADS Pg.26 / RF33..37
                AddCyl(elems, f, prefix + "-NUT-T" + (i + 1), "Upper Hex Nut", sx[i], sy[i], zUpperBot + plateT + nutH * 0.5,
                    nutD, nutH, 0, 1, 0, 0, 0, 1);
                AddCyl(elems, f, prefix + "-NUT-B" + (i + 1), "Lower Lock Nut", sx[i], sy[i], zUpperBot - nutH * 0.5,
                    nutD, nutH, 0, 1, 0, 0, 0, 1);
            }
        }

        private static void BuildAdjustStanchionOneBolt(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportDimensionRow dim, double pipeR)
        {
            // ADS One-Bolt Type (Pg.25): Hollow Column Pipe -> End Cap Plate -> Threaded Coupling -> Threaded Pipe Stem -> Base Plate
            double H = req.HeightH > 150 ? req.HeightH : 600;
            PipeSizeInfo colInfo = PipeSizeTable.FromNps(!string.IsNullOrEmpty(dim.TrunnionSize) ? dim.TrunnionSize : "3\"");
            double colOd = colInfo.OdMm;
            double bpF = dim.F > 0 ? dim.F : (dim.A > 0 ? dim.A : 140);
            double bpT = dim.T > 0 ? dim.T : 12;
            double stemLen = dim.L > 0 ? dim.L : 180;
            double effH = Math.Max(H, pipeR + stemLen + bpT + 80.0);
            double zBase = -effH;

            double colTop = -pipeR;
            double capZ = zBase + bpT + stemLen;
            double colLen = Math.Max(60.0, colTop - capZ);

            // Upper hollow column pipe
            AddPipeCyl(elems, f, "ADS-COLUMN", "Support Column Pipe " + colInfo.Nps, 0, 0, (colTop + capZ) * 0.5,
                colInfo, colLen, 0, 1, 0, 0, 0, 1);
            // Bottom welded reducer/cap plate on column
            AddCyl(elems, f, "ADS-CAP", "Column Reducer Cap Plate", 0, 0, capZ, colOd + 6, 12, 0, 1, 0, 0, 0, 1);
            // Threaded adjusting coupling (hex/cyl collar)
            double cplDia = Math.Max(42.0, colOd * 0.62);
            AddCyl(elems, f, "ADS-COUPLING", "Threaded Adjusting Coupling", 0, 0, capZ - 26, cplDia, 52, 0, 1, 0, 0, 0, 1);
            // Threaded vertical stem (Sch.160 heavy pipe)
            double stemDia = Math.Max(30.0, colOd * 0.44);
            AddCyl(elems, f, "ADS-STEM", "Threaded Adjusting Stem (Sch.160)", 0, 0, zBase + bpT + stemLen * 0.5,
                stemDia, stemLen, 0, 1, 0, 0, 0, 1, Math.Min(6.0, stemDia * 0.22));
            // Base plate bottom flush at zBase = -H
            AddBox(elems, f, "ADS-BASEPLATE", "Base Plate " + bpF + "x" + bpF + "x" + bpT, 0, 0, zBase + bpT * 0.5, bpF, bpF, bpT);
        }

        private static void BuildAdjustStanchionFourBolt(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportDimensionRow dim, double pipeR)
        {
            // ADS Four-Bolt Type (Pg.26): Hollow Trunnion + Upper Plate + 4 Threaded Studs w/ Double Nuts + Lower Base Plate
            double H = req.HeightH > 150 ? req.HeightH : 600;
            PipeSizeInfo trunInfo = PipeSizeTable.FromNps(!string.IsNullOrEmpty(dim.TrunnionSize) ? dim.TrunnionSize : "2\"");
            double bpA = dim.A > 0 ? dim.A : 160;
            double bpB = dim.B > 0 ? dim.B : 120;
            double bpT = dim.T > 0 ? dim.T : 9;
            double gap = dim.S > 0 ? dim.S : 65;
            double boltD = dim.HoleDia > 0 ? Math.Max(12, dim.HoleDia - 2) : 16;
            double effH = Math.Max(H, pipeR + gap + bpT * 2 + 60.0);
            double zBase = -effH;

            double colTop = 0.0;
            double colBot = zBase + bpT + gap + bpT;
            AddPipeCyl(elems, f, "ADS4-TRUNNION", "Upper Trunnion Pipe " + trunInfo.Nps, 0, 0, (colTop + colBot) * 0.5,
                trunInfo, Math.Max(60.0, colTop - colBot), 0, 1, 0, 0, 0, 1);
            AddFourBoltFlangeJoint(elems, f, "ADS4", 0, 0, zBase + bpT, bpA, bpB, bpT, gap, boltD);
        }

        #endregion

        #region 3. Bare Pipe Anchors, Stoppers, U-Bolts, U-Bands, Non-Metal Shoes

        private static void BuildBarePipeLugAnchor(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // AS6 (Pg.30 CS Bare Pipe) & AS7 (Pg.31 SS Bare Pipe):
            // - 4" & SMALLER: Pair of upright vertical flat bars (FB 75x9 for <=2", FB 100x9 for 2-1/2"~4") welded directly on pipe +/-Y sides
            //                 height = H (from BOP to Pipe CL); TYPE-B drops 50mm below BOP (cut height = H + 50mm)!
            // - 5" & LARGER : Two pairs (4 total) upright back-to-back T-shape vertical 2*A7 L-angles welded directly to pipe/pad (0mm clearance),
            //                 height = H; TYPE-B drops 70mm below BOP (cut height = H + 70mm)!
            // - AS7 (>=5")  : Curved 180-deg SS reinforcing pad (t1=6mm, L=200mm) between SS pipe and 2*A7 angles!
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            double h = req.OverrideHeightH > 0 ? req.OverrideHeightH : (dim.H > 0 ? dim.H : Math.Ceiling(pipeR));
            double t = dim.T > 0 ? dim.T : 9.0;
            string sub = (req.SubType ?? "A").ToUpperInvariant();
            bool isTypeB = (sub == "B");

            double padThk = 0.0;
            if (def.Code == "AS7" && sizeIn >= 5.0)
            {
                double padL = req.OverrideLengthL > 0 ? req.OverrideLengthL : (dim.L > 0 ? dim.L : 200.0);
                padThk = dim.T1 > 0 ? dim.T1 : 6.0;
                var padPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + padThk, 180.0, -90.0);
                AddExtrusion2D(elems, f, "SS-REPAD", "180-deg SS Reinforcing Pad (t=" + Math.Round(padThk) + ")", "REINF-PAD",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, padL, padPts, false);
            }

            if (sizeIn <= 4.0)
            {
                // Upright flat bars welded on left (-Y) and right (+Y) of bare pipe per Pg.30 / Pg.31
                double barRunLen = req.OverrideLengthL > 0 ? req.OverrideLengthL : (sizeIn <= 2.0 ? 75.0 : 100.0);
                double z0 = isTypeB ? (-pipeR - 50.0) : (-pipeR);
                double z1 = -pipeR + h;
                double barH = Math.Max(15.0, z1 - z0);
                double yOff = pipeR + t * 0.5;
                AddBox(elems, f, "ANCHOR-FB-R", string.Format("Vertical Anchor Flat Bar FB {0:0}x{1:0}", barRunLen, t),
                    0,  yOff, (z0 + z1) * 0.5, barRunLen, t, barH);
                AddBox(elems, f, "ANCHOR-FB-L", string.Format("Vertical Anchor Flat Bar FB {0:0}x{1:0}", barRunLen, t),
                    0, -yOff, (z0 + z1) * 0.5, barRunLen, t, barH);
            }
            else
            {
                // >=5": Back-to-back T-pairs of upright vertical 2*A7 L-angles directly at pipe/pad OD (0mm clearance)
                string sym = !string.IsNullOrEmpty(req.OverrideMemberSize) ? req.OverrideMemberSize : "A7";
                StructuralProfileSpec sp = StructuralProfileTable.Get(sym);
                double z0 = isTypeB ? (-pipeR - 70.0) : (-pipeR);
                double z1 = -pipeR + h;
                double hb = sp.WidthMm * 0.5;
                double hh = sp.DepthMm * 0.5;
                double yOff = pipeR + padThk + hh;

                AddSection(elems, f, "ANCHOR-R1", sp.Symbol,  hb,  yOff, z0,  hb,  yOff, z1, 0);
                AddSection(elems, f, "ANCHOR-R2", sp.Symbol, -hb,  yOff, z0, -hb,  yOff, z1, 90);
                AddSection(elems, f, "ANCHOR-L1", sp.Symbol, -hb, -yOff, z0, -hb, -yOff, z1, 180);
                AddSection(elems, f, "ANCHOR-L2", sp.Symbol,  hb, -yOff, z0,  hb, -yOff, z1, 270);
            }
        }

        private static void BuildBarePipeStopper(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            double h = dim.H > 0 ? dim.H : 150;

            if (def.Code == "DS9")
            {
                // DS9 (Pg.50): Two transverse hollow alloy stopper pipes welded under pipe on either side of beam
                string stopNps = !string.IsNullOrEmpty(dim.TrunnionSize) ? dim.TrunnionSize : "2\"";
                PipeSizeInfo stopInfo = PipeSizeTable.FromNps(stopNps);
                AddPipeCyl(elems, f, "STOP-PIPE-1", "Alloy Stopper Pipe " + stopNps, -120, 0, -pipeR - stopInfo.OdMm * 0.5,
                    stopInfo, 150, 0, 0, 1, 0, 1, 0);
                AddPipeCyl(elems, f, "STOP-PIPE-2", "Alloy Stopper Pipe " + stopNps, 120, 0, -pipeR - stopInfo.OdMm * 0.5,
                    stopInfo, 150, 0, 0, 1, 0, 1, 0);
                return;
            }

            if (def.HasGuideAngles)
            {
                // GS6 (Page 59 of P0206-000000-VFR-DRW-PD-001) — ALL 4 SUB-TYPES ARE UPRIGHT VERTICAL MEMBERS!
                // TYPE-A (<=4"):  2 single vertical L-angles (1 left, 1 right), length = H (50 or 75mm), flat leg hugging pipe at 3mm clearance
                // TYPE-B (5"-24"): 2 pairs (4 total) back-to-back T-shape vertical L-angles (2*A5/A7/A10), length = H (130/260/350mm), on top of beam
                // TYPE-C (5"-24"): Same 2 pairs back-to-back T-shape vertical L-angles extending 70mm BELOW BOP (cut length = H + 70mm!)
                // TYPE-D (26"-32"): 2 vertical C15 U-Channels (1 left, 1 right), flat back of web facing pipe at 3mm clearance, length = H (380..450mm)
                StructuralProfileSpec sp = StructuralProfileTable.Get(!string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "A5");
                string sym = sp.Symbol;
                string sub = (req.SubType ?? "").ToUpperInvariant();
                double clr = req.OverrideClearanceMm >= 0 ? req.OverrideClearanceMm : 3.0;
                double guideH = req.OverrideHeightH > 0 ? req.OverrideHeightH : (dim.H > 0 ? dim.H : 75.0);

                bool isChannelTypeD = (sp.Shape == ProfileShape.Channel) || (sub == "D") || (sizeIn >= 26.0 && string.IsNullOrEmpty(req.OverrideMemberSize));
                bool isPairedAngle = !isChannelTypeD && (sub == "B" || sub == "C" || sizeIn >= 5.0 ||
                    (!string.IsNullOrEmpty(dim.MemberSize) && dim.MemberSize.StartsWith("2*")));

                if (isChannelTypeD)
                {
                    // TYPE-D (26"~32"): 2 upright C15 channels (flat web back facing pipe at 3mm clearance, flanges pointing outward)
                    double hb = sp.WidthMm * 0.5;
                    double yOff = pipeR + clr + hb;
                    double z0 = -pipeR;
                    double z1 = -pipeR + guideH;
                    AddSection(elems, f, "GUIDE-CH-R", sym, 0,  yOff, z0, 0,  yOff, z1, 90);
                    AddSection(elems, f, "GUIDE-CH-L", sym, 0, -yOff, z0, 0, -yOff, z1, 270);
                }
                else if (isPairedAngle)
                {
                    // TYPE-B (on beam: z = -pipeR .. -pipeR+H) or TYPE-C (side-welded: z = -pipeR-70 .. -pipeR+H, cut length = H+70!)
                    bool isTypeC = (sub == "C");
                    double z0 = isTypeC ? (-pipeR - 70.0) : (-pipeR);
                    double z1 = -pipeR + guideH;
                    double hb = sp.WidthMm * 0.5;
                    double hh = sp.DepthMm * 0.5;
                    double yOff = pipeR + clr + hh;

                    // Right side (+Y): Back-to-back T-pair meeting flush at X=0, flat face at Y = +(pipeR + clr)
                    AddSection(elems, f, "GUIDE-R1", sym,  hb,  yOff, z0,  hb,  yOff, z1, 0);
                    AddSection(elems, f, "GUIDE-R2", sym, -hb,  yOff, z0, -hb,  yOff, z1, 90);
                    // Left side (-Y): Symmetric back-to-back T-pair meeting flush at X=0, flat face at Y = -(pipeR + clr)
                    AddSection(elems, f, "GUIDE-L1", sym, -hb, -yOff, z0, -hb, -yOff, z1, 180);
                    AddSection(elems, f, "GUIDE-L2", sym,  hb, -yOff, z0,  hb, -yOff, z1, 270);
                }
                else
                {
                    // TYPE-A (4" & smaller): 2 upright single L-angles 100% MIRROR-SYMMETRIC directly opposite each other!
                    // GUIDE-R (Beta=0)   -> flat leg at Y = +(pipeR+clr) spanning X in [-hb,+hb], outward leg at X = -hb pointing +Y.
                    // GUIDE-L (Beta=270) -> flat leg at Y = -(pipeR+clr) spanning X in [-hb,+hb], outward leg at X = -hb pointing -Y.
                    double hh = sp.DepthMm * 0.5;
                    double yOff = pipeR + clr + hh;
                    double z0 = -pipeR;
                    double z1 = -pipeR + guideH;
                    AddSection(elems, f, "GUIDE-R", sym, 0,  yOff, z0, 0,  yOff, z1, 0);
                    AddSection(elems, f, "GUIDE-L", sym, 0, -yOff, z0, 0, -yOff, z1, 270);
                }
            }
            else
            {
                // DS6 (Pg.47): Directional Stop for bare pipe
                double t1 = dim.T1 > 0 ? dim.T1 : 9;
                double lugL = dim.L > 0 ? dim.L : 100;
                if (sizeIn >= 10.0)
                {
                    var padPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + t1, 120.0, -90.0);
                    AddExtrusion2D(elems, f, "DS6-REPAD", "120-deg Curved Reinforcing Pad", "REINF-PAD",
                        0, 0, 0, 0, 1, 0, 0, 0, 1, 600.0, padPts, false);
                }
                double halfW = Math.Min(pipeR * 0.85, 160.0);
                var lugPts = Contour2DBuilder.MakePipeSaddlePlate(pipeR, halfW, -pipeR - h * 0.7);
                AddExtrusion2D(elems, f, "STOP-LUG-1", "Contoured Directional Stop Lug 1", "PL-" + Math.Round(t1),
                    -lugL * 0.5 - 65, 0, 0, 0, 1, 0, 0, 0, 1, t1, lugPts, false);
                AddExtrusion2D(elems, f, "STOP-LUG-2", "Contoured Directional Stop Lug 2", "PL-" + Math.Round(t1),
                    lugL * 0.5 + 65, 0, 0, 0, 1, 0, 0, 0, 1, t1, lugPts, false);

                if (!string.IsNullOrEmpty(dim.MemberSize))
                {
                    StructuralProfileSpec mProf = StructuralProfileTable.Get(dim.MemberSize);
                    double zMem = -pipeR - mProf.DepthMm * 0.5;
                    AddSection(elems, f, "STOP-MEM-1", dim.MemberSize, -lugL * 0.5 - 110, -pipeR * 0.9, zMem,
                        -lugL * 0.5 - 110, pipeR * 0.9, zMem, 0);
                    AddSection(elems, f, "STOP-MEM-2", dim.MemberSize, lugL * 0.5 + 110, -pipeR * 0.9, zMem,
                        lugL * 0.5 + 110, pipeR * 0.9, zMem, 0);
                }
            }
        }

        private static void BuildUBoltRestraint(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "A5";
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double bLen = dim.B > 0 ? dim.B : (pipeR * 2 + 120);
            string sub = (req.SubType ?? def.DefaultSubType ?? "A").ToUpperInvariant();

            if (def.Code == "RS44")
            {
                // RS44 (Pg.118): Horizontal structural member spanning behind vertical riser + horizontal U-Bolt (3mm clearance)
                double spanA = req.SpanA > 100 ? req.SpanA : 600;
                double xMem = -pipeR - prof.WidthMm * 0.5;
                AddSection(elems, f, "RISER-BEAM", sym, xMem, -spanA * 0.5 - 100, 0, xMem, spanA * 0.5 + 100, 0, 0);
                // Horizontal U-bolt wrapping vertical riser (arch along +X, legs going -X through RISER-BEAM)
                double rodD = sizeIn <= 4 ? 12.7 : (sizeIn <= 8 ? 15.88 : 19.05);
                double rIn = pipeR + 3.0;
                double rOut = rIn + rodD;
                double legY = rIn + rodD * 0.5;
                double legL = pipeR + prof.WidthMm + 45.0;
                AddTorus(elems, f, "UBOLT-ARCH", "Riser U-Bolt Arch", 0, 0, 0, rIn, rOut, 180, 1, 0, 0, 0, 0, 1, rodD, true);
                AddCyl(elems, f, "UBOLT-LEG-L", "Riser U-Bolt Leg L", -legL * 0.5, -legY, 0, rodD, legL, 0, 0, 1, 1, 0, 0);
                AddCyl(elems, f, "UBOLT-LEG-R", "Riser U-Bolt Leg R", -legL * 0.5, legY, 0, rodD, legL, 0, 0, 1, 1, 0, 0);
                AddCyl(elems, f, "UBOLT-NUT-L1", "Hex Nut", -legL + 22, -legY, 0, rodD * 1.65, 10, 0, 0, 1, 1, 0, 0);
                AddCyl(elems, f, "UBOLT-NUT-L2", "Hex Lock Nut", -legL + 10, -legY, 0, rodD * 1.65, 10, 0, 0, 1, 1, 0, 0);
                AddCyl(elems, f, "UBOLT-NUT-R1", "Hex Nut", -legL + 22, legY, 0, rodD * 1.65, 10, 0, 0, 1, 1, 0, 0);
                AddCyl(elems, f, "UBOLT-NUT-R2", "Hex Lock Nut", -legL + 10, legY, 0, rodD * 1.65, 10, 0, 0, 1, 1, 0, 0);
                return;
            }

            if (def.Code == "RS84")
            {
                // RS84 (Pg.124): RESTING (U-BOLT TYPE ON STRUCTURE <= 2")
                // Single upright vertical A5 (L50x50x6) post standing beside horizontal pipe (ZERO horizontal cantilever arm!).
                // Horizontal U-Bolt (3mm clearance) wraps around -Y side of pipe and bolts horizontally (+Y) through the vertical A5 post
                // at z = +/- C/2, with post top extending 40mm above upper U-Bolt hole (+C/2 + 40mm).
                // H (MAX 900) measured from ELEV "E" (Pipe CL, z=0) to ELEV "F" (Top of Existing Steel, z=-effH):
                //   TYPE-A : Vertical post drops 100mm BELOW ELEV "F" (-effH - 100) welded to side of existing steel beam.
                //   TYPE-B : Vertical post terminates FLUSH at ELEV "F" (-effH) welded on top of existing steel beam.
                double H = req.OverrideHeightH > 0 ? req.OverrideHeightH : (req.HeightH > 80 ? req.HeightH : 400.0);
                double effH = Math.Max(H, pipeR + 60.0);
                double boltC = dim.C > 0 ? dim.C : (pipeR * 2.0 + 12.0);
                double clr84 = req.OverrideClearanceMm >= 0 ? req.OverrideClearanceMm : 3.0;

                double zPostTop = boltC * 0.5 + 40.0;
                double zPostBot = (sub == "B") ? (-effH) : (-effH - 100.0);
                double yPostCenter = pipeR + prof.DepthMm * 0.5;
                // Extruded upward (+Z) with Beta=0 -> Leg 1 flat back face lies at Y = +pipeR (tangent to pipe OD, spanning X in [-25,+25]),
                // Leg 2 extends outward along +Y at X = -25 (zero clash with U-bolt at X=0).
                AddSection(elems, f, "RS84-POST", sym, 0, yPostCenter, zPostBot, 0, yPostCenter, zPostTop, 0);

                // Horizontal U-Bolt wrapping -Y side of pipe (apex at -Y, legs going +Y through RS84-POST Leg 1)
                double rodD = dim.D > 0 ? dim.D : (dim.HoleDia > 0 ? Math.Max(6.35, dim.HoleDia - 2.0) : 9.53);
                double rIn = pipeR + clr84;
                double rOut = rIn + rodD;
                double legZ = boltC > 0 ? (boltC * 0.5) : (rIn + rodD * 0.5);
                double flgThk = Math.Max(5.0, prof.FlangeThkMm);
                double legLen = pipeR + flgThk + 32.0;
                double nutD = rodD * 1.7;
                double nutH = Math.Max(7.0, rodD * 0.8);
                double yFlangeBack = pipeR + flgThk;

                AddTorus(elems, f, "UBOLT-ARCH", "RS84 Horizontal U-Bolt Arch", 0, 0, 0,
                    rIn, rOut, 180, 0, -1, 0, 1, 0, 0, rodD, true);
                AddCyl(elems, f, "UBOLT-LEG-TOP", "U-Bolt Threaded Leg Top", 0, legLen * 0.5, legZ, rodD, legLen, 0, 0, 1, 0, 1, 0);
                AddCyl(elems, f, "UBOLT-LEG-BOT", "U-Bolt Threaded Leg Bot", 0, legLen * 0.5, -legZ, rodD, legLen, 0, 0, 1, 0, 1, 0);
                AddCyl(elems, f, "UBOLT-NUT-T1", "U-Bolt Hex Nut Top 1", 0, yFlangeBack + nutH * 0.5 + 1.0, legZ, nutD, nutH, 0, 0, 1, 0, 1, 0);
                AddCyl(elems, f, "UBOLT-NUT-T2", "U-Bolt Lock Nut Top 2", 0, yFlangeBack + nutH * 1.5 + 2.5, legZ, nutD, nutH, 0, 0, 1, 0, 1, 0);
                AddCyl(elems, f, "UBOLT-NUT-B1", "U-Bolt Hex Nut Bot 1", 0, yFlangeBack + nutH * 0.5 + 1.0, -legZ, nutD, nutH, 0, 0, 1, 0, 1, 0);
                AddCyl(elems, f, "UBOLT-NUT-B2", "U-Bolt Lock Nut Bot 2", 0, yFlangeBack + nutH * 1.5 + 2.5, -legZ, nutD, nutH, 0, 0, 1, 0, 1, 0);
                return;
            }

            // Standard U-Bolt (AS8: 0mm clearance, GS8: 3mm clearance per Pg.32 & Pg.60)
            double clearance = req.OverrideClearanceMm >= 0 ? req.OverrideClearanceMm : (def.Code == "GS8" ? 3.0 : 0.0);
            BuildUBoltOnly(elems, f, dim, pipeR, clearance);

            if (sub == "B")
            {
                // AS8/GS8 TYPE-B (Pg.32/60): Backing "L" SIZE angle with flat horizontal leg on TOP flush at BOP (-pipeR)
                double zAng = -pipeR - prof.DepthMm * 0.5;
                AddSection(elems, f, "BACKING-ANGLE", sym, 0, -bLen * 0.5, zAng, 0, bLen * 0.5, zAng, 180);
            }
            else if (sub == "C")
            {
                // AS8/GS8 TYPE-C (Pg.32/60): Backing Flat Bar FB A x T x L centered under pipe at BOP
                double fbA = dim.A > 0 ? dim.A : 50.0;
                double fbT = dim.T > 0 ? dim.T : 6.0;
                double fbL = dim.L > 0 ? dim.L : bLen;
                AddBox(elems, f, "BACKING-FLATBAR", "Backing Flat Bar FB " + fbA + "x" + fbT,
                    0, 0, -pipeR - fbT * 0.5, fbA, fbL, fbT);
            }
            // Note: AS8/GS8 TYPE-A bolts directly to existing steel beam — NO backing angle or flat bar!
        }

        private static void BuildUBandRestraint(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportDimensionRow dim, double pipeR)
        {
            // AS9 (Pg.33) — Anchor for Bare Pipe; U-Band Type (TYPE-A/B <=5", TYPE-C/D >=6")
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            string sub = (req.SubType ?? "A").ToUpperInvariant();
            bool forceHeavy = (sub == "C" || sub == "D" || sizeIn >= 6.0);

            BuildUBandOnly(elems, f, dim, pipeR, sizeIn, forceHeavy, req.OverrideWidthB);

            // Per AS9 Pg.33: ONLY TYPE-B (<=5") and TYPE-D (>=6") have the "L" SIZE backing angle welded under feet!
            // TYPE-A and TYPE-C bolt directly to existing beam (holes drilled on existing beam).
            if (sub == "B" || sub == "D")
            {
                string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : (sizeIn <= 2 ? "A6" : (sizeIn <= 12 ? "A7" : "A10"));
                StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
                double bLen = req.OverrideLengthL > 0 ? req.OverrideLengthL : (dim.B > 0 ? dim.B : (pipeR * 2 + 160));
                // BetaAngle = 180 puts flat horizontal leg on TOP flush at BOP (-pipeR), vertical leg pointing DOWN!
                double zAng = -pipeR - prof.DepthMm * 0.5;
                AddSection(elems, f, "UBAND-BACKING-L", sym, 0, -bLen * 0.5, zAng, 0, bLen * 0.5, zAng, 180);
            }
        }

        private static void BuildNonMetalClampShoe(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // AS21 (Pg.34), GS9 (Pg.61), S21 (Pg.133 <=8"), S22 (Pg.134 >=10")
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            double H = dim.H > 0 ? dim.H : 100;
            double L = dim.L > 0 ? dim.L : 300;
            double B = dim.B > 0 ? dim.B : 150;
            double t = dim.T1 > 0 ? dim.T1 : 9;
            double zBot = -pipeR - H;

            // 1. 3mm Rubber Wrap Liner around non-metal pipe
            double rubOut = pipeR + 3.0;
            var rubPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, rubOut, 352.0, 90.0);
            AddExtrusion2D(elems, f, "RUBBER-LINER", "3mm Rubber Protection Liner", "RUBBER-3MM",
                0, 0, 0, 0, 1, 0, 0, 0, 1, L, rubPts, false);

            // 2. Two real 2-piece bolted horizontal split clamps at x = +/- L*0.35
            double clampT = sizeIn <= 8 ? 6.0 : 9.0;
            double clampW = sizeIn <= 8 ? 40.0 : 50.0;
            double halfEar = rubOut + clampT + 34.0;
            double boltY = rubOut + clampT + 18.0;
            double boltD = sizeIn <= 8 ? 12.0 : 16.0;
            var upHalf = Contour2DBuilder.MakeSplitClampHalf(rubOut, clampT, halfEar, 3.0, true);
            var loHalf = Contour2DBuilder.MakeSplitClampHalf(rubOut, clampT, halfEar, 3.0, false);

            double[] cxPos = { -L * 0.35, L * 0.35 };
            for (int i = 0; i < 2; i++)
            {
                double cx = cxPos[i];
                AddExtrusion2D(elems, f, "CLAMP-UP-" + (i + 1), "Upper Split Pipe Clamp " + (i + 1), "CLAMP-STRAP",
                    cx, 0, 0, 0, 1, 0, 0, 0, 1, clampW, upHalf, false);
                AddExtrusion2D(elems, f, "CLAMP-LO-" + (i + 1), "Lower Split Pipe Clamp " + (i + 1), "CLAMP-STRAP",
                    cx, 0, 0, 0, 1, 0, 0, 0, 1, clampW, loHalf, false);

                // Side flange clamping bolts & hex nuts on +/-Y ears
                foreach (double sy in new[] { -boltY, boltY })
                {
                    AddCyl(elems, f, "CLAMP-BOLT", "Clamp Flange Bolt M" + Math.Round(boltD),
                        cx, sy, 0, boltD, clampT * 2 + 28, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "CLAMP-NUT", "Clamp Hex Nut",
                        cx, sy, clampT + 9, boltD * 1.65, 10, 0, 1, 0, 0, 0, 1);
                }
            }

            // 3. Shoe structure beneath clamps: T-shoe (<=8") or double-web contoured shoe (>=10")
            AddBox(elems, f, "SHOE-BASE", "Shoe Bottom Flange", 0, 0, zBot + t * 0.5, L, B, t);
            double rClampOut = rubOut + clampT;
            if (sizeIn <= 8.0)
            {
                double webH = Math.Max(15.0, H - t - 3.0 - clampT + 3.0);
                AddBox(elems, f, "SHOE-WEB", "Shoe Vertical Web", 0, 0, zBot + t + webH * 0.5, L, t, webH);
            }
            else
            {
                double webOff = Math.Min(B * 0.36, rClampOut * 0.55);
                double drop = rClampOut - Math.Sqrt(Math.Max(0.0, rClampOut * rClampOut - webOff * webOff));
                double webH = Math.Max(20.0, H - t - 3.0 - clampT + drop + 3.0);
                AddBox(elems, f, "SHOE-WEB-L", "Shoe Left Web", 0, -webOff, zBot + t + webH * 0.5, L, t, webH);
                AddBox(elems, f, "SHOE-WEB-R", "Shoe Right Web", 0, webOff, zBot + t + webH * 0.5, L, t, webH);
                var diagPts = Contour2DBuilder.MakePipeSaddlePlate(rClampOut, webOff - t * 0.5, zBot + t);
                AddExtrusion2D(elems, f, "SHOE-STIFF-1", "Contoured End Diaphragm", "PL-" + Math.Round(t),
                    -L * 0.5 + 25, 0, 0, 0, 1, 0, 0, 0, 1, t, diagPts, false);
                AddExtrusion2D(elems, f, "SHOE-STIFF-2", "Contoured End Diaphragm", "PL-" + Math.Round(t),
                    L * 0.5 - 25, 0, 0, 0, 1, 0, 0, 0, 1, t, diagPts, false);
            }

            // GS9: Guide Angles L-75x75x6 (A7) at 3mm clearance
            if (def.HasGuideAngles)
            {
                StructuralProfileSpec a7 = StructuralProfileTable.Get("A7");
                double yOff = B * 0.5 + 3.0 + a7.WidthMm * 0.5;
                double zAng = zBot + a7.DepthMm * 0.5;
                AddSection(elems, f, "GUIDE-L", "A7", 50, -yOff, zAng, -50, -yOff, zAng, 0);
                AddSection(elems, f, "GUIDE-R", "A7", -50, yOff, zAng, 50, yOff, zAng, 0);
            }

            // AS21: Two axial curved pipe saddle stoppers flanking the clamps
            if (def.HasAxialStoppers)
            {
                var sadPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + 10.0, 120.0, -90.0);
                AddExtrusion2D(elems, f, "SADDLE-STOP-1", "Axial Pipe Saddle Stopper 1", "SADDLE-STOP",
                    -L * 0.5 - 24, 0, 0, 0, 1, 0, 0, 0, 1, 40.0, sadPts, false);
                AddExtrusion2D(elems, f, "SADDLE-STOP-2", "Axial Pipe Saddle Stopper 2", "SADDLE-STOP",
                    L * 0.5 + 24, 0, 0, 0, 1, 0, 0, 0, 1, 40.0, sadPts, false);
            }
        }

        #endregion

        #region 4. Structural Steel Frames (RC*, RF*, RS*, FS*)

        private static double HorizontalSupportBeta(StructuralProfileSpec prof)
        {
            // For L-Angles extruded horizontally, BetaAngle=180 puts flat horizontal leg on TOP flush at BOP (-pipeR)
            return (prof != null && prof.Shape == ProfileShape.Angle) ? 180.0 : 0.0;
        }

        private static void BuildFieldSupportFrame(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // FS1 (Pg.53: I/L/M) & FS2 (Pg.54: T/V/K)
            double H = req.HeightH > 100 ? req.HeightH : 400;
            double A = req.SpanA > 100 ? req.SpanA : 400;
            string sub = (req.SubType ?? def.DefaultSubType).ToUpperInvariant();
            string sym = (sub == "K") ? "A5" : (!string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "A7");
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double hBeta = HorizontalSupportBeta(prof);
            bool hasConcPlate = string.Equals(req.FieldMethod, "C", StringComparison.OrdinalIgnoreCase);
            double plateThk = hasConcPlate ? 16.0 : 0.0;
            double zCross = -pipeR - prof.DepthMm * 0.5;
            double zBase = -pipeR - H;
            double zLegTop = -pipeR - prof.DepthMm;
            double zLegBot = Math.Min(zLegTop - 30.0, zBase + plateThk);

            if (sub == "I")
            {
                AddSection(elems, f, "FS-BEAM", sym, 0, -A * 0.5, zCross, 0, A * 0.5, zCross, hBeta);
            }
            else if (sub == "L" || sub == "K")
            {
                AddSection(elems, f, "FS-HORIZ", sym, 0, -A + 100, zCross, 0, 100, zCross, hBeta);
                AddSection(elems, f, "FS-VERT", sym, 0, -A + 100, zLegTop, 0, -A + 100, zLegBot, 0);
                if (sub == "K")
                {
                    // FS2 TYPE-K (Pg.54): Sliding plates 100x100x6 (upper) on 140x140x6 (lower)
                    AddBox(elems, f, "FS-K-SLIDE-UP", "Sliding Upper Plate 100x100x6", 0, 0, -pipeR + 3, 100, 100, 6);
                    AddBox(elems, f, "FS-K-SLIDE-LO", "Sliding Lower Plate 140x140x6", 0, 0, -pipeR - 3, 140, 140, 6);
                }
                if (hasConcPlate)
                    AddConcreteFieldBasePlate(elems, f, "FS-CONC-PLATE", -A + 100, zBase);
            }
            else if (sub == "M")
            {
                AddSection(elems, f, "FS-HORIZ", sym, 0, -A * 0.5, zCross, 0, A * 0.5, zCross, hBeta);
                double legLBeta = VerticalFrameLegBeta(prof, false, true);
                double legRBeta = VerticalFrameLegBeta(prof, false, false);
                AddSection(elems, f, "FS-LEG-L", sym, 0, -A * 0.5, zLegTop, 0, -A * 0.5, zLegBot, legLBeta);
                AddSection(elems, f, "FS-LEG-R", sym, 0, A * 0.5, zLegTop, 0, A * 0.5, zLegBot, legRBeta);
                if (hasConcPlate)
                {
                    AddConcreteFieldBasePlate(elems, f, "FS-CONC-PLATE-L", -A * 0.5, zBase);
                    AddConcreteFieldBasePlate(elems, f, "FS-CONC-PLATE-R", A * 0.5, zBase);
                }
            }
            else if (sub == "T")
            {
                AddSection(elems, f, "FS-HORIZ", sym, 0, -A * 0.5, zCross, 0, A * 0.5, zCross, hBeta);
                AddSection(elems, f, "FS-POST", sym, 0, 0, zLegTop, 0, 0, zLegBot, 0);
                if (hasConcPlate)
                    AddConcreteFieldBasePlate(elems, f, "FS-CONC-PLATE", 0, zBase);
            }
            else if (sub == "V")
            {
                // FS2 TYPE-V (Pg.54): Horizontal cantilever + 30-deg diagonal knee brace
                AddSection(elems, f, "FS-HORIZ", sym, 0, -A + 100, zCross, 0, 100, zCross, hBeta);
                double braceDrop = Math.Max(200.0, (A - 100.0) * 0.65);
                AddSection(elems, f, "FS-BRACE", sym, 0, -A + 100, zCross - braceDrop, 0, 0, zCross, 0);
                if (hasConcPlate)
                    AddConcreteFieldBasePlate(elems, f, "FS-CONC-PLATE", -A + 100, zCross - braceDrop - 16);
            }

            BuildUBoltOnly(elems, f, dim, pipeR, 0);
        }

        private static void AddConcreteFieldBasePlate(List<SupportElement3D> elems, CoordinateFrame f, string role, double ly, double zBase)
        {
            AddBox(elems, f, role, "Concrete Base Plate 160x160x16", 0, ly, zBase + 8, 160, 160, 16);
            double[] sx = { -55, 55, -55, 55 };
            double[] sy = { ly - 55, ly - 55, ly + 55, ly + 55 };
            for (int i = 0; i < 4; i++)
            {
                AddCyl(elems, f, "ANCHOR-BOLT-" + (i + 1), "Expansion Anchor Bolt 1/2\"", sx[i], sy[i], zBase - 35, 12.7, 110, 0, 1, 0, 0, 0, 1);
                AddCyl(elems, f, "ANCHOR-NUT-" + (i + 1), "Anchor Hex Nut", sx[i], sy[i], zBase + 22, 22, 12, 0, 1, 0, 0, 0, 1);
            }
        }

        private static void BuildCantileverBracket(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR, bool kneeBraced)
        {
            // RC1/RC3 (Pg.74-75) & RS1/RS3/RS5/RS7 (Pg.95-98)
            double A = req.SpanA > 100 ? req.SpanA : (def.DefaultA > 0 ? def.DefaultA : 600);
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "A7";
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double hBeta = HorizontalSupportBeta(prof);
            double zBeam = -pipeR - prof.DepthMm * 0.5;
            bool hanging = (def.Code == "RS3" || def.Code == "RS7");

            double yWall = -(A - 100);
            AddSection(elems, f, "CANT-BEAM", sym, 0, yWall, zBeam, 0, 100, zBeam, hBeta);

            // End cap plate (PL 6) at free tip & wall/column mounting plate
            AddBox(elems, f, "END-CAP", "End Cap Plate PL 6", 0, 103, zBeam, prof.WidthMm, 6, prof.DepthMm);
            AddBox(elems, f, "MOUNT-PLATE", "Wall/Column Mounting Plate", 0, yWall - 6, zBeam, prof.WidthMm + 60, 12, prof.DepthMm + 60);

            if (kneeBraced)
            {
                // True 45-deg diagonal knee brace + triangular gusset plates at joints
                double braceSpan = Math.Max(200.0, A - 100.0);
                double zEnd = hanging ? (zBeam + braceSpan) : (zBeam - braceSpan);
                AddSection(elems, f, "KNEE-BRACE", sym, 0, yWall, zEnd, 0, 0, zBeam, 0);
                AddBox(elems, f, "BRACE-PLATE", "Knee Brace End Plate", 0, yWall - 6, zEnd, prof.WidthMm + 60, 12, prof.DepthMm + 60);

                double gDir = hanging ? 1.0 : -1.0;
                var gusPts = Contour2DBuilder.MakeTriangleGusset(yWall, zBeam + gDir * prof.DepthMm * 0.5, 90.0, gDir * 90.0, 0.1);
                AddExtrusion2D(elems, f, "CANT-GUSSET", "Corner Gusset Plate PL 6", "PL-6",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusPts, false);
            }
            else
            {
                // Triangular corner gusset plate at wall joint
                var gusPts = Contour2DBuilder.MakeTriangleGusset(yWall, zBeam - prof.DepthMm * 0.5, 80.0, -80.0, 0.1);
                AddExtrusion2D(elems, f, "CANT-GUSSET", "Corner Gusset Plate PL 6", "PL-6",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusPts, false);
            }
        }

        private static double VerticalFrameLegBeta(StructuralProfileSpec prof, bool hanging, bool isLeftLeg)
        {
            if (prof == null) return 0.0;
            if (prof.Shape == ProfileShape.Angle)
            {
                // Mirror left & right vertical legs cleanly across the frame centerline (both flanges facing inward, same X)
                if (!hanging) return isLeftLeg ? 0.0 : 270.0;
                return isLeftLeg ? 270.0 : 0.0;
            }
            if (prof.Shape == ProfileShape.Channel)
            {
                // Web back flush on outer face of portal frame, flanges facing inward toward each other
                if (!hanging) return isLeftLeg ? 270.0 : 90.0;
                return isLeftLeg ? 90.0 : 270.0;
            }
            return 0.0;
        }

        private static void BuildPortalFrame(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR, bool hanging)
        {
            // RC5..RC14 (Pg.76-82), RF5 (Pg.85), RS9..RS23, RS26, RS30 (Pg.99-115)
            string sub = (req.SubType ?? def.DefaultSubType ?? "").ToUpperInvariant();
            // RC5 TYPE-B (Pg.76) & RC8 TYPE-B (Pg.78) are HANGING frames to upper slab/insert plate!
            if ((def.Code == "RC5" || def.Code == "RC8") && sub == "B")
                hanging = true;

            double A = req.SpanA > 150 ? req.SpanA : (def.DefaultA > 0 ? def.DefaultA : 1000);
            double H = req.HeightH > 150 ? req.HeightH : (def.DefaultH > 0 ? def.DefaultH : 800);
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "C10";
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double hBeta = HorizontalSupportBeta(prof);
            double bpThk = (def.HasBasePlate && dim.T > 0) ? dim.T : (def.HasBasePlate ? 9.0 : 0.0);

            double zCross = -pipeR - prof.DepthMm * 0.5;
            double zEnd = hanging ? (-pipeR + H) : (-pipeR - H);
            // RS26 TYPE-B (Pg.111) extends 100mm ABOVE ELEV "F" along side of upper beam
            double sidelap = (def.Code == "RS26" && sub == "B") ? 100.0 : 0.0;
            double zLegStart = hanging ? (-pipeR) : (-pipeR - prof.DepthMm);
            double zLegEnd = hanging ? Math.Max(zLegStart + 30.0, zEnd - bpThk + sidelap) : Math.Min(zLegStart - 30.0, zEnd + bpThk);

            // Cross beam supporting pipe(s) + 6mm end cap plates (exact cut length = A + 2*B overhang!)
            double overhangB = (def.UsesCantileverB && req.OffsetB > 0) ? req.OffsetB : 100.0;
            double halfBeam = A * 0.5 + overhangB;
            AddSection(elems, f, "FRAME-BEAM", sym, 0, -halfBeam, zCross, 0, halfBeam, zCross, hBeta);
            AddBox(elems, f, "END-CAP-L", "End Cap Plate PL 6", 0, -halfBeam - 3, zCross, prof.WidthMm, 6, prof.DepthMm);
            AddBox(elems, f, "END-CAP-R", "End Cap Plate PL 6", 0, halfBeam + 3, zCross, prof.WidthMm, 6, prof.DepthMm);

            // Single-leg L-frames per PDF: RC5 (Pg.76), RC11 (Pg.80), RS12 (Pg.101), RS14 (Pg.103), RS22 (Pg.107), RS23 (Pg.108), RS26 (Pg.111), RS30 (Pg.115)
            bool singleLeg = (def.Code == "RC5" || def.Code == "RC11" || def.Code == "RS12" || def.Code == "RS14" ||
                              def.Code == "RS22" || def.Code == "RS23" || def.Code == "RS26" || def.Code == "RS30");
            bool wallOrColOpposite = (def.Code == "RC5" || def.Code == "RS12" || def.Code == "RS14" || def.Code == "RS22" || def.Code == "RS23");
            bool isEquipClip = (def.Code == "RS30");
            double gDir = hanging ? 1.0 : -1.0;

            if (singleLeg)
            {
                AddSection(elems, f, "FRAME-POST", sym, 0, -A * 0.5, zLegStart, 0, -A * 0.5, zLegEnd, VerticalFrameLegBeta(prof, hanging, true));
                var gusPts = Contour2DBuilder.MakeTriangleGusset(-A * 0.5 + prof.WidthMm * 0.5, zLegStart, 75.0, gDir * 75.0, 0.1);
                AddExtrusion2D(elems, f, "CORNER-GUSSET", "Corner Gusset PL 6", "PL-6",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusPts, false);

                if (wallOrColOpposite)
                {
                    // Opposite end welded to existing wall insert plate (RC5) or existing steel column (RS12/14/22/23)
                    AddBox(elems, f, "WALL-COL-PLATE", "Wall/Column Connection Plate", 0, halfBeam + 6, zCross, prof.WidthMm + 50, 12, prof.DepthMm + 50);
                }

                if (isEquipClip)
                    AddEquipmentBoltedClip(elems, f, -A * 0.5, zEnd);
                else if (def.HasBasePlate)
                    BuildBasePlateAssembly(elems, f, dim, -A * 0.5, hanging ? (zEnd - bpThk) : zEnd, false, false);
            }
            else
            {
                AddSection(elems, f, "FRAME-LEG-L", sym, 0, -A * 0.5, zLegStart, 0, -A * 0.5, zLegEnd, VerticalFrameLegBeta(prof, hanging, true));
                AddSection(elems, f, "FRAME-LEG-R", sym, 0, A * 0.5, zLegStart, 0, A * 0.5, zLegEnd, VerticalFrameLegBeta(prof, hanging, false));
                var gusL = Contour2DBuilder.MakeTriangleGusset(-A * 0.5 + prof.WidthMm * 0.5, zLegStart, 75.0, gDir * 75.0, 0.1);
                var gusR = Contour2DBuilder.MakeTriangleGusset(A * 0.5 - prof.WidthMm * 0.5, zLegStart, -75.0, gDir * 75.0, 0.1);
                AddExtrusion2D(elems, f, "CORNER-GUSSET-L", "Corner Gusset PL 6", "PL-6",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusL, false);
                AddExtrusion2D(elems, f, "CORNER-GUSSET-R", "Corner Gusset PL 6", "PL-6",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusR, false);

                if (def.HasBasePlate)
                {
                    double zPlateBot = hanging ? (zEnd - bpThk) : zEnd;
                    BuildBasePlateAssembly(elems, f, dim, -A * 0.5, zPlateBot, !hanging, false);
                    BuildBasePlateAssembly(elems, f, dim, A * 0.5, zPlateBot, !hanging, false);
                }
            }
        }

        private static void BuildStandingLFrame(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // RC14 (Pg.82), RS18 (Pg.105), RS24 (Pg.109), RS25 (Pg.110)
            double A = req.SpanA > 100 ? req.SpanA : 400;
            double H = req.HeightH > 100 ? req.HeightH : 600;
            string sub = (req.SubType ?? def.DefaultSubType ?? "A").ToUpperInvariant();
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "A6";
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double hBeta = HorizontalSupportBeta(prof);
            bool isEquipClip = (def.Code == "RS18" || def.Code == "RS24");
            // RC14 TYPE-B drops 50mm along concrete curb side (Pg.82); RS25 TYPE-B drops 100mm along beam side (Pg.110)
            double sideDrop = (def.Code == "RC14" && sub == "B") ? 50.0 : ((def.Code == "RS25" && sub == "B") ? 100.0 : 0.0);
            double zCross = -pipeR - prof.DepthMm * 0.5;
            double zBase = -pipeR - H;
            double zLegTop = -pipeR - prof.DepthMm;
            double zLegBot = Math.Min(zLegTop - 30.0, zBase - sideDrop);

            AddSection(elems, f, "LFRAME-ARM", sym, 0, -A + 100, zCross, 0, 100, zCross, hBeta);
            AddSection(elems, f, "LFRAME-POST", sym, 0, -A + 100, zLegTop, 0, -A + 100, zLegBot, 0);
            var gusPts = Contour2DBuilder.MakeTriangleGusset(-A + 100 + prof.WidthMm * 0.5, zLegTop, 70.0, -70.0, 0.1);
            AddExtrusion2D(elems, f, "LFRAME-GUSSET", "Corner Gusset PL 6", "PL-6",
                0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusPts, false);

            if (isEquipClip)
                AddEquipmentBoltedClip(elems, f, -A + 100, zBase + 60.0);
        }

        private static void AddEquipmentBoltedClip(List<SupportElement3D> elems, CoordinateFrame f, double ly, double zClip)
        {
            // RS18/RS24/RS29/RS30: Equipment clip plate + 2 bolts & hex nuts (3/4" x 45L)
            AddBox(elems, f, "EQUIP-CLIP", "Equipment Bolted Clip Plate", 0, ly - 40, zClip, 100, 12, 130);
            AddCyl(elems, f, "CLIP-BOLT-1", "Equipment Clip Bolt 3/4\"", 0, ly - 30, zClip + 30, 19.05, 55, 0, 0, 1, 0, 1, 0);
            AddCyl(elems, f, "CLIP-NUT-1", "Clip Hex Nut 1", 0, ly - 50, zClip + 30, 31, 14, 0, 0, 1, 0, 1, 0);
            AddCyl(elems, f, "CLIP-BOLT-2", "Equipment Clip Bolt 3/4\"", 0, ly - 30, zClip - 30, 19.05, 55, 0, 0, 1, 0, 1, 0);
            AddCyl(elems, f, "CLIP-NUT-2", "Clip Hex Nut 2", 0, ly - 50, zClip - 30, 31, 14, 0, 0, 1, 0, 1, 0);
        }

        private static void BuildTPostFrame(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // RF7 (Pg.86), RS27 (Pg.112), RS28 (Pg.113), RS29 (Pg.114), RS94 (Pg.127)
            double A = req.SpanA > 150 ? req.SpanA : 800;
            double H = req.HeightH > 150 ? req.HeightH : 600;
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "C10";
            if (def.Code == "RS94")
                sym = (req.SubType == "A") ? "H10" : "H15";

            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double hBeta = HorizontalSupportBeta(prof);
            double bpThk = (def.HasBasePlate && dim.T > 0) ? dim.T : (def.HasBasePlate ? 9.0 : 0.0);
            double zCross = -pipeR - prof.DepthMm * 0.5;
            bool hanging = (def.Code == "RS28");
            string subT = (req.SubType ?? def.DefaultSubType ?? "A").ToUpperInvariant();
            // RS27 TYPE-B (Pg.112) & RS28 TYPE-B (Pg.113) extend 100mm past ELEV "F" along side of existing beam
            double beamSideLap = ((def.Code == "RS27" || def.Code == "RS28") && subT == "B") ? 100.0 : 0.0;
            double zEnd = hanging ? (-pipeR + H) : (-pipeR - H);
            double zColStart = hanging ? (-pipeR) : (-pipeR - prof.DepthMm);
            double zColEnd = hanging
                ? Math.Max(zColStart + 30.0, zEnd - bpThk + beamSideLap)
                : Math.Min(zColStart - 30.0, zEnd + bpThk - beamSideLap);

            AddSection(elems, f, "TPOST-CROSS", sym, 0, -A * 0.5, zCross, 0, A * 0.5, zCross, hBeta);
            AddSection(elems, f, "TPOST-COL", sym, 0, 0, zColStart, 0, 0, zColEnd, 0);

            // End cap plates & dual triangular gussets at T-junction
            AddBox(elems, f, "END-CAP-L", "End Cap PL 6", 0, -A * 0.5 - 3, zCross, prof.WidthMm, 6, prof.DepthMm);
            AddBox(elems, f, "END-CAP-R", "End Cap PL 6", 0, A * 0.5 + 3, zCross, prof.WidthMm, 6, prof.DepthMm);
            double gDir = hanging ? 1.0 : -1.0;
            var gusL = Contour2DBuilder.MakeTriangleGusset(-prof.WidthMm * 0.5, zColStart, -75.0, gDir * 75.0, 0.1);
            var gusR = Contour2DBuilder.MakeTriangleGusset(prof.WidthMm * 0.5, zColStart, 75.0, gDir * 75.0, 0.1);
            AddExtrusion2D(elems, f, "TPOST-GUS-L", "T-Junction Gusset L", "PL-6", 0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusL, false);
            AddExtrusion2D(elems, f, "TPOST-GUS-R", "T-Junction Gusset R", "PL-6", 0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, gusR, false);

            if (def.Code == "RS29")
            {
                AddEquipmentBoltedClip(elems, f, 0, zEnd + 60.0);
            }
            else if (def.HasBasePlate)
            {
                bool isPaving = (req.SubType ?? "").ToUpperInvariant() == "P";
                BuildBasePlateAssembly(elems, f, dim, 0, hanging ? (zEnd - bpThk) : zEnd, isPaving, isPaving);
            }
        }

        private static void BuildHeavyPipeTPost(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportDimensionRow dim, double pipeR)
        {
            // RF9 (Pg.87): Top C10 cross channel + 2x 16mm end stoppers + Hollow Pipe Column B + Base Plate + 4 beveled triangular ribs (FB 50x6)
            double A = req.SpanA > 150 ? req.SpanA : 1000;
            double H = req.HeightH > 150 ? req.HeightH : 1200;
            PipeSizeInfo colInfo = PipeSizeTable.FromNps(!string.IsNullOrEmpty(dim.TrunnionSize) ? dim.TrunnionSize : "4\"");
            double colOd = colInfo.OdMm;
            double bpThk = dim.T > 0 ? dim.T : 9.0;
            double zCross = -pipeR - 50.0; // C10 depth=100 -> top flush at BOP (-pipeR)
            double zBase = -pipeR - H;
            double colTop = -pipeR - 100.0;
            double colBot = Math.Min(colTop - 40.0, zBase + bpThk);

            // Top C10 cross channel + 2 end stopper plates (16mm)
            AddSection(elems, f, "RF9-CROSS", "C10", 0, -A * 0.5, zCross, 0, A * 0.5, zCross, 0);
            AddBox(elems, f, "RF9-STOP-L", "End Stopper Plate (16mm)", 0, -A * 0.5 - 8, zCross + 10, 54, 16, 120);
            AddBox(elems, f, "RF9-STOP-R", "End Stopper Plate (16mm)", 0, A * 0.5 + 8, zCross + 10, 54, 16, 120);

            // Vertical hollow pipe column
            AddPipeCyl(elems, f, "RF9-PIPE-COL", "Heavy T-Post Pipe Column " + colInfo.Nps, 0, 0, (colTop + colBot) * 0.5,
                colInfo, Math.Abs(colTop - colBot), 0, 1, 0, 0, 0, 1);

            // Base plate + optional anchor bolts & grout pad on TYPE-P
            bool isPaving = (req.SubType ?? "").ToUpperInvariant() == "P";
            BuildBasePlateAssembly(elems, f, dim, 0, zBase, isPaving, isPaving);

            // 4 beveled triangular stiffener ribs (FB 50x6, 100mm tall, beveled 30-deg per RF9 Pg.87)
            double rCol = colOd * 0.5;
            var ribXp = Contour2DBuilder.MakeTriangleGusset(rCol, zBase + bpThk, 50.0, 100.0, 0.25);
            var ribXm = Contour2DBuilder.MakeTriangleGusset(-rCol, zBase + bpThk, -50.0, 100.0, 0.25);
            AddExtrusion2D(elems, f, "RF9-RIB-1", "Beveled Base Stiffener Rib 1", "PL-6", 0, 0, 0, 1, 0, 0, 0, 0, 1, 6.0, ribXp, false);
            AddExtrusion2D(elems, f, "RF9-RIB-2", "Beveled Base Stiffener Rib 2", "PL-6", 0, 0, 0, 1, 0, 0, 0, 0, 1, 6.0, ribXm, false);
            AddExtrusion2D(elems, f, "RF9-RIB-3", "Beveled Base Stiffener Rib 3", "PL-6", 0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, ribXp, false);
            AddExtrusion2D(elems, f, "RF9-RIB-4", "Beveled Base Stiffener Rib 4", "PL-6", 0, 0, 0, 0, 1, 0, 0, 0, 1, 6.0, ribXm, false);
        }

        private static void BuildSpanningBeam(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportDimensionRow dim, double pipeR)
        {
            double span = (req.SpanA > 100 ? req.SpanA : 800) + (req.OffsetB > 0 ? req.OffsetB : 400);
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "C12";
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double zBeam = -pipeR - prof.DepthMm * 0.5;

            AddSection(elems, f, "SPAN-BEAM", sym, 0, -span * 0.5, zBeam, 0, span * 0.5, zBeam, HorizontalSupportBeta(prof));
            AddBox(elems, f, "END-PLATE-L", "End Bearing Plate L", 0, -span * 0.5, zBeam, prof.WidthMm + 40, 12, prof.DepthMm + 40);
            AddBox(elems, f, "END-PLATE-R", "End Bearing Plate R", 0, span * 0.5, zBeam, prof.WidthMm + 40, 12, prof.DepthMm + 40);
        }

        private static void BuildSleeperFoundation(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // RF2 (Pg.83: TYPE-A 3" STD pipe roller bar on A5 angles, TYPE-B embedded C15) & RF3 (Pg.84: TYPE-A/B C15, TYPE-C H20)
            double A = (req.SpanA > 300 ? req.SpanA : 1200) + 2.0 * (req.OffsetB > 0 ? req.OffsetB : 0.0);
            string sub = (req.SubType ?? "A").ToUpperInvariant();
            double zTop = -pipeR;

            if (def.Code == "RF2" && sub == "A")
            {
                // RF2 TYPE-A: 3" STD horizontal round pipe bar welded on top of embedded A5 angles + concrete sleeper
                PipeSizeInfo bar3 = PipeSizeTable.FromNps("3\"");
                AddPipeCyl(elems, f, "SLEEPER-PIPE-3IN", "3\" STD Sleeper Pipe Bar", 0, 0, zTop - bar3.OdMm * 0.5,
                    bar3, A, 0, 0, 1, 0, 1, 0);
                AddSection(elems, f, "SLEEPER-ANG-1", "A5", -60, -A * 0.5, zTop - bar3.OdMm - 25, -60, A * 0.5, zTop - bar3.OdMm - 25, 180);
                AddSection(elems, f, "SLEEPER-ANG-2", "A5", 60, -A * 0.5, zTop - bar3.OdMm - 25, 60, A * 0.5, zTop - bar3.OdMm - 25, 180);
                AddBox(elems, f, "SLEEPER-FDN", "Concrete Sleeper Pedestal", 0, 0, zTop - bar3.OdMm - 180, 300, A + 200, 300);
            }
            else
            {
                string sym = (def.Code == "RF3" && sub == "C") ? "H20" : "C15";
                StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
                AddSection(elems, f, "SLEEPER-STEEL", sym, 0, -A * 0.5, zTop - prof.DepthMm * 0.5, 0, A * 0.5, zTop - prof.DepthMm * 0.5, 0);
                // Vertical stiffener rib plates (PL 6) along sleeper beam
                int ribs = Math.Max(2, (int)Math.Ceiling(A / 600.0) + 1);
                for (int i = 0; i < ribs; i++)
                {
                    double yRib = -A * 0.45 + i * (A * 0.9 / Math.Max(1, ribs - 1));
                    AddBox(elems, f, "SLEEPER-RIB-" + (i + 1), "Sleeper Stiffener Rib PL 6", 0, yRib, zTop - prof.DepthMm * 0.5,
                        prof.WidthMm - 6, 6, prof.DepthMm - 16);
                }
                AddBox(elems, f, "SLEEPER-FDN", "Concrete Sleeper Pedestal", 0, 0, zTop - prof.DepthMm - 150, 320, A + 200, 300);
            }
        }

        #endregion

        #region 5. Mother Pipe, Valve, Continuous, Spring, Riser Trunnion, Hardware, Pads & Foundations

        private static void BuildMotherPipeSupport(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // RS61..RS65 (Pg.119-123)
            double A = req.SpanA > 150 ? req.SpanA : 500;
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "A7";
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double hBeta = HorizontalSupportBeta(prof);
            double motherR = PipeSizeTable.FromNps(req.MotherPipeSize).OdMm * 0.5;
            double zBeam = -pipeR - prof.DepthMm * 0.5;
            string sub = (req.SubType ?? "A").ToUpperInvariant();
            double yMother = -A * 0.45;

            if (def.Code == "RS61")
            {
                // RS61 (Pg.119): Vertical PL 9 saddle plate welded to Mother Pipe + horizontal member M (TYPE-B = 2-sided)
                double yEnd = sub == "B" ? A * 0.5 : 100.0;
                AddSection(elems, f, "MOTHER-BEAM", sym, 0, yMother, zBeam, 0, yEnd, zBeam, hBeta);
                AddBox(elems, f, "MOTHER-SADDLE", "Mother Pipe Welded Plate PL 9", 0, yMother, zBeam - motherR * 0.5, 100, 9, motherR + prof.DepthMm);
            }
            else if (def.Code == "RS62")
            {
                // RS62 (Pg.120): Welded PL 9 saddle to Mother Pipe + horizontal beam + U-Bolt on child pipe
                AddSection(elems, f, "MOTHER-BEAM", sym, 0, yMother, zBeam, 0, 120, zBeam, hBeta);
                AddBox(elems, f, "MOTHER-SADDLE", "Mother Pipe Welded Plate PL 9", 0, yMother, zBeam - motherR * 0.5, 100, 9, motherR + prof.DepthMm);
                BuildUBoltOnly(elems, f, dim, pipeR, 0);
            }
            else if (def.Code == "RS63" || def.Code == "RS64")
            {
                // RS63/RS64 (Pg.121-122): Beam clamped to Mother Pipe via U-Bolt (TYPE-A) or 2-Piece Clamp (TYPE-B) + U-Bolt on child pipe
                AddSection(elems, f, "MOTHER-BEAM", sym, 0, yMother - motherR - 40, zBeam, 0, A * 0.5, zBeam, hBeta);
                double zMotherCl = zBeam - prof.DepthMm * 0.5 - motherR;
                if (def.Code == "RS63" && sub == "B")
                {
                    var upC = Contour2DBuilder.MakeSplitClampHalf(motherR, 9.0, motherR + 40, 3.0, true);
                    var loC = Contour2DBuilder.MakeSplitClampHalf(motherR, 9.0, motherR + 40, 3.0, false);
                    AddExtrusion2D(elems, f, "MOTHER-CLAMP-U", "Mother Pipe Clamp Upper", "CLAMP-STRAP", 0, yMother, zMotherCl, 0, 1, 0, 0, 0, 1, 50, upC, false);
                    AddExtrusion2D(elems, f, "MOTHER-CLAMP-L", "Mother Pipe Clamp Lower", "CLAMP-STRAP", 0, yMother, zMotherCl, 0, 1, 0, 0, 0, 1, 50, loC, false);
                }
                else
                {
                    // Inverted U-Bolt under Mother Pipe
                    double rodD = 15.88;
                    double legL = motherR + prof.DepthMm + 50;
                    AddTorus(elems, f, "MOTHER-UBOLT", "Mother Pipe U-Bolt", 0, yMother, zMotherCl, motherR, motherR + rodD, 180, 0, 0, -1, 1, 0, 0, rodD, true);
                    AddCyl(elems, f, "MOTHER-LEG-L", "Mother U-Bolt Leg L", 0, yMother - motherR - rodD * 0.5, zMotherCl + legL * 0.5, rodD, legL, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "MOTHER-LEG-R", "Mother U-Bolt Leg R", 0, yMother + motherR + rodD * 0.5, zMotherCl + legL * 0.5, rodD, legL, 0, 1, 0, 0, 0, 1);
                }
                BuildUBoltOnly(elems, f, dim, pipeR, 0);
            }
            else
            {
                // RS65 (Pg.123): Under-slung vertical drop leg(s) welded to Mother Pipe carrying horizontal beam
                double yEnd = sub == "B" ? A * 0.5 : 100.0;
                AddSection(elems, f, "MOTHER-BEAM", sym, 0, yMother, zBeam, 0, yEnd, zBeam, hBeta);
                AddSection(elems, f, "MOTHER-DROP-1", sym, 0, yMother, zBeam + prof.DepthMm * 0.5, 0, yMother, zBeam + 250, 0);
                if (sub == "B")
                    AddSection(elems, f, "MOTHER-DROP-2", sym, 0, yEnd - 50, zBeam + prof.DepthMm * 0.5, 0, yEnd - 50, zBeam + 250, 0);
            }
        }

        private static void BuildValveSupport(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // RS92A (Pg.125) & RS92B (Pg.126): Paired unequal L-100x75x10 brackets bolted to valve flanges + gussets + base plate + (RS92A) C10
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            double L = req.SpanA > 100 ? req.SpanA : 300;
            double zBot = -pipeR - 120;
            double brkW = dim.L > 0 ? dim.L : 140;
            double brkH = Math.Max(95.0, pipeR * 0.75 + 65.0);

            // Bottom horizontal base plate
            AddBox(elems, f, "VALVE-BASE", "Valve Support Base Plate 160x12", 0, 0, zBot + 6, L, 160, 12);

            // Real L-100x75x10 unequal-angle flange brackets via Extrusion2D3D (left & right valve flanges)
            var lBrk1 = new List<double[]>
            {
                new[] { 0.0, 0.0 },
                new[] { 75.0, 0.0 },
                new[] { 75.0, 10.0 },
                new[] { 10.0, 10.0 },
                new[] { 10.0, brkH },
                new[] { 0.0, brkH }
            };
            var lBrk2 = new List<double[]>
            {
                new[] { 0.0, 0.0 },
                new[] { -75.0, 0.0 },
                new[] { -75.0, 10.0 },
                new[] { -10.0, 10.0 },
                new[] { -10.0, brkH },
                new[] { 0.0, brkH }
            };
            AddExtrusion2D(elems, f, "VALVE-L-BRK-1", "Valve Flange L-100x75x10 Bracket 1", "L100x75x10",
                -L * 0.36, 0, zBot + 12, 1, 0, 0, 0, 0, 1, brkW, lBrk1, false);
            AddExtrusion2D(elems, f, "VALVE-L-BRK-2", "Valve Flange L-100x75x10 Bracket 2", "L100x75x10",
                L * 0.36, 0, zBot + 12, 1, 0, 0, 0, 0, 1, brkW, lBrk2, false);

            // 4 Valve flange connection bolts + hex nuts
            double boltZ = zBot + 12 + brkH - 30;
            double boltOffY = Math.Min(brkW * 0.32, 48.0);
            foreach (double bx in new[] { -L * 0.36, L * 0.36 })
            {
                foreach (double by in new[] { -boltOffY, boltOffY })
                {
                    AddCyl(elems, f, "VALVE-BOLT", "Valve Flange Bolt M16", bx, by, boltZ, 16, 48, 0, 0, 1, 1, 0, 0);
                    AddCyl(elems, f, "VALVE-NUT", "Valve Bolt Hex Nut", bx + (bx < 0 ? 18 : -18), by, boltZ, 26, 12, 0, 0, 1, 1, 0, 0);
                }
            }

            // Triangular stiffener gussets for >= 10"
            if (sizeIn >= 10.0)
            {
                var gus1 = Contour2DBuilder.MakeTriangleGusset(10.0, 10.0, 60.0, brkH * 0.65, 0.1);
                var gus2 = Contour2DBuilder.MakeTriangleGusset(-10.0, 10.0, -60.0, brkH * 0.65, 0.1);
                AddExtrusion2D(elems, f, "VALVE-GUS-1", "Valve Bracket Gusset 1", "PL-10", -L * 0.36, 0, zBot + 12, 1, 0, 0, 0, 0, 1, 10, gus1, false);
                AddExtrusion2D(elems, f, "VALVE-GUS-2", "Valve Bracket Gusset 2", "PL-10", L * 0.36, 0, zBot + 12, 1, 0, 0, 0, 0, 1, 10, gus2, false);
            }

            if (def.Code == "RS92A")
                AddSection(elems, f, "VALVE-C10", "C10", -L * 0.5, 0, zBot - 50, L * 0.5, 0, zBot - 50, 0);
        }

        private static void BuildContinuousBeamSupport(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportDimensionRow dim, double pipeR)
        {
            // RS95 (Pg.128 Slurry Hose) & RS96 (Pg.129 PE Pipe): Continuous longitudinal beam + real 2-piece flat-strap pipe clamps every 1000mm
            double L = req.SpanA > 500 ? req.SpanA : 3000;
            string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "C15";
            StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
            double zBeam = -pipeR - prof.DepthMm * 0.5;

            AddSection(elems, f, "CONT-BEAM", sym, -L * 0.5, 0, zBeam, L * 0.5, 0, zBeam, HorizontalSupportBeta(prof));

            int numClamps = Math.Max(2, (int)Math.Floor(L / 1000.0) + 1);
            double clampT = 6.0;
            double clampW = 40.0;
            double halfEar = pipeR + clampT + 30.0;
            double boltY = pipeR + clampT + 16.0;
            var upHalf = Contour2DBuilder.MakeSplitClampHalf(pipeR, clampT, halfEar, 3.0, true);
            var loHalf = Contour2DBuilder.MakeSplitClampHalf(pipeR, clampT, halfEar, 3.0, false);

            for (int i = 0; i < numClamps; i++)
            {
                double x = -L * 0.5 + 200 + i * ((L - 400) / Math.Max(1, numClamps - 1));
                AddExtrusion2D(elems, f, "CONT-CLAMP-U" + (i + 1), "Continuous Support Upper Clamp", "CLAMP-STRAP",
                    x, 0, 0, 0, 1, 0, 0, 0, 1, clampW, upHalf, false);
                AddExtrusion2D(elems, f, "CONT-CLAMP-L" + (i + 1), "Continuous Support Lower Clamp", "CLAMP-STRAP",
                    x, 0, 0, 0, 1, 0, 0, 0, 1, clampW, loHalf, false);
                AddCyl(elems, f, "CONT-BOLT-L" + (i + 1), "Clamp Bolt M12", x, -boltY, 0, 12, 34, 0, 1, 0, 0, 0, 1);
                AddCyl(elems, f, "CONT-BOLT-R" + (i + 1), "Clamp Bolt M12", x, boltY, 0, 12, 34, 0, 1, 0, 0, 0, 1);
            }
        }

        private static void BuildSpringSupport(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // SF61/SF62 (Pg.135-136) & SS61/SS62 (Pg.137-138) — SubTypes A/B/C/D/E
            double H = req.HeightH > 200 ? req.HeightH : 500;
            double effH = Math.Max(H, pipeR + 280.0);
            double zBase = -effH;
            double clearBelowBop = Math.Max(200.0, effH - pipeR);
            double canH = Math.Min(250.0, clearBelowBop * 0.50);
            double canDia = Math.Max(150.0, Math.Min(320.0, pipeR * 0.95 + 60.0));
            double bpThk = 12.0;
            string sub = (req.SubType ?? "C").ToUpperInvariant();

            // 1. Upper Pipe Interface per PDF SubType A / B / C / D / E
            double topInterfaceBot = -pipeR - 80.0;
            if (sub == "A")
            {
                // TYPE-A: Direct Trunnion Q down to Spring Can
                topInterfaceBot = -pipeR - Math.Min(100.0, clearBelowBop * 0.25);
                PipeSizeInfo trunInfo = PipeSizeTable.FromNps(!string.IsNullOrEmpty(dim.TrunnionSize) ? dim.TrunnionSize : "4\"");
                AddPipeCyl(elems, f, "SPRING-TRUN", "Spring Upper Trunnion " + trunInfo.Nps, 0, 0, topInterfaceBot * 0.5,
                    trunInfo, Math.Abs(topInterfaceBot), 0, 1, 0, 0, 0, 1);
            }
            else if (sub == "B")
            {
                // TYPE-B: 120-deg Curved Pipe Cradle + Top Load Plate
                double padT = 10.0;
                topInterfaceBot = -pipeR - padT - 12.0;
                var cradlePts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + padT, 120.0, -90.0);
                AddExtrusion2D(elems, f, "SPRING-CRADLE", "120-deg Spring Pipe Cradle", "REINF-PAD",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 250.0, cradlePts, false);
                AddBox(elems, f, "SPRING-LOAD-PL", "Cradle Load Plate", 0, 0, topInterfaceBot + 6.0, 220, Math.Max(130, pipeR), 12);
            }
            else if (sub == "D" || sub == "E")
            {
                // TYPE-D/E: Double-web contoured shoe (plus 120-deg pad on TYPE-E)
                double shoeH = 100.0;
                double shoeL = 300.0;
                double shoeB = Math.Max(180.0, pipeR * 1.15);
                topInterfaceBot = -pipeR - shoeH;
                if (sub == "E")
                {
                    var padPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + 9.0, 120.0, -90.0);
                    AddExtrusion2D(elems, f, "SPRING-PAD", "120-deg Cradle Pad", "REINF-PAD", 0, 0, 0, 0, 1, 0, 0, 0, 1, shoeL + 40, padPts, false);
                }
                AddBox(elems, f, "SPRING-SHOE-BASE", "Spring Shoe Bottom Flange", 0, 0, topInterfaceBot + 6, shoeL, shoeB, 12);
                double webOff = Math.Min(shoeB * 0.35, pipeR * 0.55);
                AddBox(elems, f, "SPRING-WEB-L", "Spring Shoe Web L", 0, -webOff, topInterfaceBot + 12 + (shoeH - 12) * 0.5, shoeL, 9, shoeH - 12);
                AddBox(elems, f, "SPRING-WEB-R", "Spring Shoe Web R", 0, webOff, topInterfaceBot + 12 + (shoeH - 12) * 0.5, shoeL, 9, shoeH - 12);
            }
            else
            {
                // TYPE-C (Default): Single-web T-Shoe
                double shoeH = 100.0;
                topInterfaceBot = -pipeR - shoeH;
                AddBox(elems, f, "SPRING-SHOE-BASE", "Spring T-Shoe Flange", 0, 0, topInterfaceBot + 5, 280, Math.Max(150, pipeR * 0.9), 10);
                AddBox(elems, f, "SPRING-SHOE-WEB", "Spring T-Shoe Web", 0, 0, topInterfaceBot + 10 + (shoeH - 10) * 0.5, 280, 9, shoeH - 10);
            }

            // 2. Variable Spring Can Assembly: Top Load Flange + Housing Cylinder + Load Column + Base Flange + 4 Ribs
            double zCanBot = zBase + bpThk;
            double zCanTop = zCanBot + canH;
            AddCyl(elems, f, "SPRING-CAN", "Variable Spring Can Housing", 0, 0, zCanBot + canH * 0.5, canDia, canH, 0, 1, 0, 0, 0, 1);
            AddBox(elems, f, "SPRING-TOP-FLG", "Spring Top Load Flange", 0, 0, zCanTop + 6, canDia + 30, canDia + 30, 12);

            double colBot = zCanTop + 12;
            double colH = topInterfaceBot - colBot;
            if (colH > 15.0)
            {
                PipeSizeInfo colInfo = PipeSizeTable.FromNps(!string.IsNullOrEmpty(dim.TrunnionSize) ? dim.TrunnionSize : "4\"");
                AddPipeCyl(elems, f, "SPRING-COL", "Spring Load Column " + colInfo.Nps, 0, 0, (topInterfaceBot + colBot) * 0.5,
                    colInfo, colH, 0, 1, 0, 0, 0, 1);
            }

            // Base plate bottom flush at exact zBase = -H + 4 corner gusset ribs
            double bpW = canDia + 90.0;
            AddBox(elems, f, "SPRING-BASE", "Spring Base Plate", 0, 0, zBase + bpThk * 0.5, bpW, bpW, bpThk);
            double rCan = canDia * 0.5;
            var ribP = Contour2DBuilder.MakeTriangleGusset(rCan, zCanBot, 35.0, 50.0, 0.15);
            var ribM = Contour2DBuilder.MakeTriangleGusset(-rCan, zCanBot, -35.0, 50.0, 0.15);
            AddExtrusion2D(elems, f, "SPRING-RIB-1", "Base Flange Rib 1", "PL-8", 0, 0, 0, 1, 0, 0, 0, 0, 1, 8, ribP, false);
            AddExtrusion2D(elems, f, "SPRING-RIB-2", "Base Flange Rib 2", "PL-8", 0, 0, 0, 1, 0, 0, 0, 0, 1, 8, ribM, false);
            AddExtrusion2D(elems, f, "SPRING-RIB-3", "Base Flange Rib 3", "PL-8", 0, 0, 0, 0, 1, 0, 0, 0, 1, 8, ribP, false);
            AddExtrusion2D(elems, f, "SPRING-RIB-4", "Base Flange Rib 4", "PL-8", 0, 0, 0, 0, 1, 0, 0, 0, 1, 8, ribM, false);
        }

        private static void BuildRiserTrunnion(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // TR1 (Pg.140 Single) & TR2 (Pg.141 Double): Hollow horizontal trunnion(s) + optional pad + triangular 50x9 stiffener + 5mm shim + TYPE-G/A U-Bolt w/ nuts
            double sizeIn = PipeSizeTable.ParseInches(req.Pipe.NpsSize);
            double A = req.SpanA > 150 ? req.SpanA : 350;
            string trunNps = !string.IsNullOrEmpty(dim.TrunnionSize)
                ? dim.TrunnionSize
                : PipeSizeTable.FromNps(req.Pipe.NpsSize).DefaultTrunnionNps;
            PipeSizeInfo trunInfo = PipeSizeTable.FromNps(trunNps);
            double trunOd = trunInfo.OdMm;
            double trunR = trunOd * 0.5;
            string sub = (req.SubType ?? "R").ToUpperInvariant();
            int sides = (def.Code == "TR2") ? 2 : 1;

            for (int side = 0; side < sides; side++)
            {
                double sx = (side == 0) ? 1.0 : -1.0;
                string tagSuf = (side == 0) ? "1" : "2";

                // Optional curved reinforcing pad on riser pipe
                if (req.IncludeReinfPad)
                {
                    var padPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + 6.0, 90.0, side == 0 ? 0.0 : 180.0);
                    AddExtrusion2D(elems, f, "TRUN-PAD-" + tagSuf, "Riser Trunnion Reinforcing Pad", "REINF-PAD",
                        0, 0, 0, 1, 0, 0, 0, 1, 0, trunOd + 80.0, padPts, false);
                }

                // Horizontal hollow trunnion pipe
                double trunLen = Math.Max(80.0, A - pipeR + 40.0);
                AddPipeCyl(elems, f, "RISER-TRUN-" + tagSuf, "Riser Trunnion Pipe " + trunNps,
                    sx * (pipeR + A) * 0.5, 0, 0, trunInfo, trunLen, 0, 0, 1, 1, 0, 0);

                // Triangular 50x9 stiffener gusset plate underneath for >= 6"
                if (sizeIn >= 6.0)
                {
                    var gusPts = Contour2DBuilder.MakeTriangleGusset(sx * pipeR, -trunR, sx * 65.0, -65.0, 0.12);
                    AddExtrusion2D(elems, f, "TRUN-STIFF-" + tagSuf, "Triangular Stiffener Gusset 50x9", "PL-9",
                        0, 0, 0, 1, 0, 0, 0, 0, 1, 9.0, gusPts, false);
                }

                // 5mm welded shim bearing plate under trunnion on supporting beam
                AddBox(elems, f, "TRUN-SHIM-" + tagSuf, "5mm Bearing Shim Plate", sx * (A - 35), 0, -trunR - 2.5, 90, trunOd + 20, 5.0);

                // TYPE-G (Guide, 3mm clearance) or TYPE-A (Anchor, 0mm) U-Bolt with legs & 4 hex nuts
                if (sub == "G" || sub == "A")
                {
                    double clr = (sub == "G") ? 3.0 : 0.0;
                    double rodD = trunOd <= 65 ? 9.53 : (trunOd <= 120 ? 12.7 : 15.88);
                    double rIn = trunR + clr;
                    double rOut = rIn + rodD;
                    double legY = rIn + rodD * 0.5;
                    double legL = trunR + 55.0;
                    double ux = sx * (A - 35);
                    AddTorus(elems, f, "TRUN-UBOLT-" + tagSuf, "Trunnion U-Bolt (" + sub + ")", ux, 0, 0,
                        rIn, rOut, 180, 0, 0, 1, 1, 0, 0, rodD, true);
                    AddCyl(elems, f, "TRUN-ULEG-L" + tagSuf, "U-Bolt Leg", ux, -legY, -legL * 0.5, rodD, legL, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "TRUN-ULEG-R" + tagSuf, "U-Bolt Leg", ux, legY, -legL * 0.5, rodD, legL, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "TRUN-UNUT-L" + tagSuf, "U-Bolt Hex Nut", ux, -legY, -legL + 14, rodD * 1.65, 10, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "TRUN-UNUT-R" + tagSuf, "U-Bolt Hex Nut", ux, legY, -legL + 14, rodD * 1.65, 10, 0, 1, 0, 0, 0, 1);
                }
            }
        }

        private static void BuildPipeClamp(List<SupportElement3D> elems, CoordinateFrame f,
            SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // PC (Pg.65), PCH (Pg.66 w/ long insulated ear + spacer), RC (Pg.72), RCH (Pg.73 w/ triangular load ribs)
            double bandT = dim.T > 0 ? dim.T : 9;
            double bandW = dim.B > 0 ? dim.B : 50;
            double halfEar = dim.E > 0 ? dim.E * 0.5 : (pipeR + 95);
            double boltD = bandT <= 6 ? 12.7 : (bandT <= 12 ? 15.88 : (bandT <= 19 ? 19.05 : 25.4));
            double halfGap = Math.Max(4.0, (dim.H > 0 ? dim.H : 10.0) * 0.5);

            if (def.Code == "RC" || def.Code == "RCH")
            {
                // Vertical riser clamp: Front (+Y) & Back (-Y) flat-strap halves extruded along +Z, ears extending along +/-X
                var frontPts = Contour2DBuilder.MakeSplitClampHalf(pipeR, bandT, halfEar, halfGap, true);
                var backPts = Contour2DBuilder.MakeSplitClampHalf(pipeR, bandT, halfEar, halfGap, false);
                AddExtrusion2D(elems, f, "RISER-CLAMP-F", def.Code + " Riser Clamp Front Half", "RISER-CLAMP",
                    0, 0, 0, 1, 0, 0, 0, 1, 0, bandW, frontPts, false);
                AddExtrusion2D(elems, f, "RISER-CLAMP-B", def.Code + " Riser Clamp Back Half", "RISER-CLAMP",
                    0, 0, 0, 1, 0, 0, 0, 1, 0, bandW, backPts, false);

                // Two clamping bolts + pipe spacers + hex nuts at x = +/- C
                double boltX = dim.C > 0 ? dim.C : (pipeR + 35);
                double boltLen = (halfGap + bandT) * 2 + 40;
                foreach (double sx in new[] { -boltX, boltX })
                {
                    AddCyl(elems, f, "RC-BOLT", "Riser Clamp Bolt M" + Math.Round(boltD), sx, 0, 0, boltD, boltLen, 0, 0, 1, 0, 1, 0);
                    AddCyl(elems, f, "RC-NUT-1", "Clamp Hex Nut", sx, halfGap + bandT + 8, 0, boltD * 1.65, 12, 0, 0, 1, 0, 1, 0);
                    AddCyl(elems, f, "RC-NUT-2", "Clamp Hex Nut", sx, -(halfGap + bandT + 8), 0, boltD * 1.65, 12, 0, 0, 1, 0, 1, 0);
                }

                // RCH (Pg.73 Heavy Weight): 4 triangular stiffener ribs along horizontal load ears
                if (def.Code == "RCH")
                {
                    double ribStart = pipeR + bandT + 25;
                    double ribLen = Math.Max(40.0, halfEar - ribStart - 10);
                    var ribP = Contour2DBuilder.MakeTriangleGusset(ribStart, bandW * 0.5, ribLen, bandW * 0.7, 0.15);
                    var ribM = Contour2DBuilder.MakeTriangleGusset(-ribStart, bandW * 0.5, -ribLen, bandW * 0.7, 0.15);
                    AddExtrusion2D(elems, f, "RCH-RIB-1", "RCH Heavy Stiffener Rib 1", "PL-" + Math.Round(bandT),
                        0, halfGap + bandT * 0.5, 0, 1, 0, 0, 0, 0, 1, bandT, ribP, false);
                    AddExtrusion2D(elems, f, "RCH-RIB-2", "RCH Heavy Stiffener Rib 2", "PL-" + Math.Round(bandT),
                        0, halfGap + bandT * 0.5, 0, 1, 0, 0, 0, 0, 1, bandT, ribM, false);
                    AddExtrusion2D(elems, f, "RCH-RIB-3", "RCH Heavy Stiffener Rib 3", "PL-" + Math.Round(bandT),
                        0, -(halfGap + bandT * 0.5), 0, 1, 0, 0, 0, 0, 1, bandT, ribP, false);
                    AddExtrusion2D(elems, f, "RCH-RIB-4", "RCH Heavy Stiffener Rib 4", "PL-" + Math.Round(bandT),
                        0, -(halfGap + bandT * 0.5), 0, 1, 0, 0, 0, 0, 1, bandT, ribM, false);
                }
            }
            else
            {
                // Horizontal Pipe Clamp PC / PCH (Pg.65-66): Left (-Y) & Right (+Y) flat straps, ears extending UP (+Z) & DOWN (-Z)
                // AxisU = +Z, AxisV = +Y -> ExtrudeDir = Z x Y = -X
                var rightPts = Contour2DBuilder.MakeSplitClampHalf(pipeR, bandT, halfEar, halfGap, true);
                var leftPts = Contour2DBuilder.MakeSplitClampHalf(pipeR, bandT, halfEar, halfGap, false);
                AddExtrusion2D(elems, f, "PIPE-CLAMP-R", def.Code + " Pipe Clamp Right Half", "PIPE-CLAMP",
                    0, 0, 0, 0, 0, 1, 0, 1, 0, bandW, rightPts, false);
                AddExtrusion2D(elems, f, "PIPE-CLAMP-L", def.Code + " Pipe Clamp Left Half", "PIPE-CLAMP",
                    0, 0, 0, 0, 0, 1, 0, 1, 0, bandW, leftPts, false);

                // Top load bolt (+Z) & Bottom clamping bolt (-Z), plus pipe spacer on PCH
                double zTopBolt = Math.Max(pipeR + bandT + 20, halfEar - 22);
                double zBotBolt = -(pipeR + bandT + 20);
                double boltLen = (halfGap + bandT) * 2 + 40;
                foreach (double bz in new[] { zTopBolt, zBotBolt })
                {
                    AddCyl(elems, f, "PC-BOLT", "Pipe Clamp Bolt M" + Math.Round(boltD), 0, 0, bz, boltD, boltLen, 0, 0, 1, 0, 1, 0);
                    AddCyl(elems, f, "PC-NUT-1", "Clamp Hex Nut", 0, halfGap + bandT + 8, bz, boltD * 1.65, 12, 0, 0, 1, 0, 1, 0);
                    AddCyl(elems, f, "PC-NUT-2", "Clamp Hex Nut", 0, -(halfGap + bandT + 8), bz, boltD * 1.65, 12, 0, 0, 1, 0, 1, 0);
                }
                if (def.Code == "PCH")
                {
                    // PCH (Pg.66): Pipe spacer sleeve on upper load bolt
                    AddCyl(elems, f, "PCH-SPACER", "PCH Pipe Spacer Sleeve", 0, 0, zTopBolt, boltD + 14, halfGap * 2.0,
                        0, 0, 1, 0, 1, 0, 4.0);
                }
            }
        }

        private static void BuildUBoltOnly(List<SupportElement3D> elems, CoordinateFrame f,
            SupportDimensionRow dim, double pipeR, double clearance, bool useDimLegLength = false)
        {
            // UBT (Pg.143): 180-deg round-rod arch + 2 vertical threaded legs + 4 hex nuts (2 per leg per Note 2)
            double rodD = dim.D > 0 ? dim.D : (dim.HoleDia > 0 ? Math.Max(6.35, dim.HoleDia - 2.0) : 12.7);
            // Note: Only UBT's own table stores U-Bolt leg length in dim.L; AS8/GS8 store backing flat-bar length in dim.L!
            double legL = (useDimLegLength && dim.L > 0)
                ? Math.Max(pipeR + 40.0, dim.L)
                : (pipeR + Math.Max(45.0, rodD * 3.5));
            double rIn = pipeR + clearance;
            double rOut = rIn + rodD;
            double legY = rIn + rodD * 0.5;
            double nutD = rodD * 1.7;
            double nutH = Math.Max(8.0, rodD * 0.75);

            AddTorus(elems, f, "UBOLT-ARCH", "U-Bolt Arch (D=" + Math.Round(rodD, 1) + "mm)", 0, 0, 0,
                rIn, rOut, 180, 0, 0, 1, 1, 0, 0, rodD, true);
            AddCyl(elems, f, "UBOLT-LEG-L", "U-Bolt Threaded Leg L", 0, -legY, -legL * 0.5, rodD, legL, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "UBOLT-LEG-R", "U-Bolt Threaded Leg R", 0, legY, -legL * 0.5, rodD, legL, 0, 1, 0, 0, 0, 1);

            // 4 Hex Nuts (upper seating nut + lower lock nut on each leg)
            AddCyl(elems, f, "UBOLT-NUT-L1", "U-Bolt Upper Nut L", 0, -legY, -pipeR - 14, nutD, nutH, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "UBOLT-NUT-L2", "U-Bolt Lock Nut L", 0, -legY, -pipeR - 14 - nutH - 2, nutD, nutH, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "UBOLT-NUT-R1", "U-Bolt Upper Nut R", 0, legY, -pipeR - 14, nutD, nutH, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "UBOLT-NUT-R2", "U-Bolt Lock Nut R", 0, legY, -pipeR - 14 - nutH - 2, nutD, nutH, 0, 1, 0, 0, 0, 1);
        }

        private static void BuildUBandOnly(List<SupportElement3D> elems, CoordinateFrame f,
            SupportDimensionRow dim, double pipeR, double sizeIn, bool forceHeavy4Bolt, double overrideStrapWidth)
        {
            // UBD (Pg.142) & AS9 (Pg.33):
            // Exact strap width b & thickness t from UBD Pg.142 table (NOT AS9 dim.B which is backing angle length!)
            bool isHeavy = forceHeavy4Bolt || sizeIn >= 6.0;
            double bW = overrideStrapWidth > 0 ? overrideStrapWidth : (isHeavy ? (sizeIn <= 8.0 ? 125.0 : 150.0) : (sizeIn <= 2.0 ? 50.0 : 75.0));
            double t = dim.T > 0 ? dim.T : ((sizeIn <= 2.0 && !isHeavy) ? 6.0 : 9.0);
            double boltD = (sizeIn <= 2.0 && !isHeavy) ? 15.88 : (sizeIn <= 12.0 ? 19.05 : 25.4);
            double c = dim.C > 0 ? dim.C : (pipeR * 2.0 + 75.0);
            double footSpanP = c + boltD * 3.0; // full outer edge-to-edge width of horizontal feet

            // 1. Continuous real Ω-shaped flat steel U-Band strap (Extrusion2D3D in YZ plane, extruded along +X by bW)
            var ubandPts = Contour2DBuilder.MakeUBandContour(pipeR, t, footSpanP);
            AddExtrusion2D(elems, f, "UBAND-STRAP", string.Format("U-Band Flat Strap ({0:0}x{1:0})", bW, t), "UBAND-STRAP",
                0, 0, 0, 0, 1, 0, 0, 0, 1, bW, ubandPts, false);

            // 2. Anchor Bolts + Double Top Hex Nuts + Bottom Hex Nut + Washers (2 bolts <=5", 4 bolts >=6")
            double boltLen = t + 65.0;
            double zBoltMid = -pipeR + t - boltLen * 0.5 + 34.0;
            double nutD = boltD * 1.68;
            double nutH = Math.Max(10.0, boltD * 0.72);
            double[] xOffsets = isHeavy
                ? new[] { -(dim.A > 0 ? dim.A : (sizeIn <= 12.0 ? 80.0 : 90.0)) * 0.5, (dim.A > 0 ? dim.A : (sizeIn <= 12.0 ? 80.0 : 90.0)) * 0.5 }
                : new[] { 0.0 };

            int bIdx = 0;
            foreach (double bx in xOffsets)
            {
                foreach (double by in new[] { -c * 0.5, c * 0.5 })
                {
                    bIdx++;
                    AddCyl(elems, f, "UBAND-BOLT-" + bIdx, "U-Band Bolt M" + Math.Round(boltD),
                        bx, by, zBoltMid, boltD, boltLen, 0, 1, 0, 0, 0, 1);
                    // 2 Hex Nuts on top of foot + 1 Hex Nut underneath beam flange (per AS9 Pg.33 & UBD Pg.142)
                    AddCyl(elems, f, "UBAND-NUT-T1-" + bIdx, "U-Band Top Hex Nut 1",
                        bx, by, -pipeR + t + nutH * 0.5 + 2.0, nutD, nutH, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "UBAND-NUT-T2-" + bIdx, "U-Band Top Lock Nut 2",
                        bx, by, -pipeR + t + nutH * 1.5 + 3.0, nutD, nutH, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "UBAND-NUT-B-" + bIdx, "U-Band Bottom Hex Nut",
                        bx, by, -pipeR - 22.0, nutD, nutH, 0, 1, 0, 0, 0, 1);
                }
            }

            // 3. Heavy 6"~16" U-Band (TYPE-C / TYPE-D): 2 triangular 9mm stiffener gussets welded between horizontal foot & vertical leg
            if (isHeavy)
            {
                double gusW = Math.Max(22.0, footSpanP * 0.5 - (pipeR + t) - 6.0);
                double gusH = Math.Min(pipeR * 0.72, 95.0);
                var gusL = Contour2DBuilder.MakeTriangleGusset(-(pipeR + t), -pipeR + t, -gusW, gusH, 0.12);
                var gusR = Contour2DBuilder.MakeTriangleGusset(pipeR + t, -pipeR + t, gusW, gusH, 0.12);
                AddExtrusion2D(elems, f, "UBAND-GUSSET-L", "U-Band Side Stiffener Gusset L (9mm)", "PL-9",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 9.0, gusL, false);
                AddExtrusion2D(elems, f, "UBAND-GUSSET-R", "U-Band Side Stiffener Gusset R (9mm)", "PL-9",
                    0, 0, 0, 0, 1, 0, 0, 0, 1, 9.0, gusR, false);
            }
        }

        private static void BuildBeamClamp(List<SupportElement3D> elems, CoordinateFrame f,
            SupportDimensionRow dim, double pipeR)
        {
            // BC (Pg.36): Two forged J-hook beam clamp jaws + pipe spacer d1 + load bolt & hex nuts
            double a = dim.A > 0 ? dim.A : 200;
            double b = dim.B > 0 ? dim.B : 70;
            double e = dim.E > 0 ? dim.E : 120;
            double t = dim.T > 0 ? dim.T : 12;
            double hookLip = Math.Max(24.0, a * 0.18);
            double zStart = pipeR + 20.0;

            var jawR = Contour2DBuilder.MakeBeamClampJaw(a * 0.5, e, Math.Max(14, t), hookLip, true);
            var jawL = Contour2DBuilder.MakeBeamClampJaw(a * 0.5, e, Math.Max(14, t), hookLip, false);
            AddExtrusion2D(elems, f, "BC-JAW-R", "Beam Clamp J-Hook Jaw R", "BEAM-CLAMP",
                0, 0, zStart, 1, 0, 0, 0, 0, 1, b, jawR, false);
            AddExtrusion2D(elems, f, "BC-JAW-L", "Beam Clamp J-Hook Jaw L", "BEAM-CLAMP",
                0, 0, zStart, 1, 0, 0, 0, 0, 1, b, jawL, false);

            // Horizontal load bolt + hollow pipe spacer sleeve + 2 hex nuts
            double pinZ = zStart + 26.0;
            double boltD = dim.H > 0 ? Math.Max(16, dim.H - 3) : 20;
            AddCyl(elems, f, "BC-BOLT", "Beam Clamp Load Bolt", 0, 0, pinZ, boltD, a + 45, 0, 0, 1, 1, 0, 0);
            AddCyl(elems, f, "BC-SPACER", "Beam Clamp Pipe Spacer Sleeve", 0, 0, pinZ, boltD + 16, Math.Max(30, a - 2 * Math.Max(14, t) - 6),
                0, 0, 1, 1, 0, 0, 4.0);
            AddCyl(elems, f, "BC-NUT-L", "Beam Clamp Hex Nut L", -a * 0.5 - 12, 0, pinZ, boltD * 1.65, 16, 0, 0, 1, 1, 0, 0);
            AddCyl(elems, f, "BC-NUT-R", "Beam Clamp Hex Nut R", a * 0.5 + 12, 0, pinZ, boltD * 1.65, 16, 0, 0, 1, 1, 0, 0);
        }

        private static void BuildLugPlate(List<SupportElement3D> elems, CoordinateFrame f,
            SupportDimensionRow dim, double pipeR)
        {
            // LPT (Pg.64): Chamfered welded lug plate + clevis pin collar
            double b = dim.B > 0 ? dim.B : 75;
            double h = dim.H > 0 ? dim.H : 120;
            double t = dim.T > 0 ? dim.T : 12;
            double pinD = dim.HoleDia > 0 ? Math.Max(14, dim.HoleDia - 2) : 24;

            var lugPts = Contour2DBuilder.MakeChamferedLug(b, h, b * 0.25);
            AddExtrusion2D(elems, f, "LUG-PLATE", "Chamfered Welded Lug Plate", "PL-" + Math.Round(t),
                0, 0, pipeR, 1, 0, 0, 0, 0, 1, t, lugPts, false);
            AddCyl(elems, f, "LUG-PIN", "Lug Clevis Pin", 0, 0, pipeR + h - (dim.F > 0 ? dim.F : h * 0.3),
                pinD, t + 36, 0, 0, 1, 0, 1, 0);
        }

        private static void BuildGussetBranchSupport(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // PS2 (Pg.67 Welded 45-deg Gusset Bar) & PS3 (Pg.68 Angle Strut + U-Bolt on branch + Pipe Clamp on header)
            double A = req.SpanA > 100 ? req.SpanA : 300;
            double t = dim.T > 0 ? dim.T : 6;
            double motherR = PipeSizeTable.FromNps(req.MotherPipeSize).OdMm * 0.5;

            if (def.Code == "PS2")
            {
                double barW = dim.B > 0 ? dim.B : 50;
                var bracePts = new List<double[]>
                {
                    new[] { 0.0, -pipeR },
                    new[] { barW, -pipeR },
                    new[] { A, -A },
                    new[] { A - barW, -A }
                };
                AddExtrusion2D(elems, f, "GUSSET-BRACE", "45-deg Branch Welded Gusset Bar", "FB-" + Math.Round(barW) + "x" + Math.Round(t),
                    0, 0, 0, 1, 0, 0, 0, 0, 1, t, bracePts, false);
            }
            else
            {
                string sym = !string.IsNullOrEmpty(dim.MemberSize) ? dim.MemberSize : "A5";
                AddSection(elems, f, "GUSSET-ANGLE", sym, 0, 0, -pipeR, A, 0, -A, 0);
                BuildUBoltOnly(elems, f, dim, pipeR, 0);
                // 2-Piece Pipe Clamp on Header / Mother Pipe at (A, 0, -A)
                var hc1 = Contour2DBuilder.MakeSplitClampHalf(motherR, 6.0, motherR + 30, 3.0, true);
                var hc2 = Contour2DBuilder.MakeSplitClampHalf(motherR, 6.0, motherR + 30, 3.0, false);
                AddExtrusion2D(elems, f, "HEADER-CLAMP-1", "Header Pipe Clamp Half 1", "PIPE-CLAMP",
                    A, 0, -A, 1, 0, 0, 0, 0, 1, 40, hc1, false);
                AddExtrusion2D(elems, f, "HEADER-CLAMP-2", "Header Pipe Clamp Half 2", "PIPE-CLAMP",
                    A, 0, -A, 1, 0, 0, 0, 0, 1, 40, hc2, false);
            }
        }

        private static void BuildPipePad(List<SupportElement3D> elems, CoordinateFrame f,
            SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // PS23 (Pg.69 Point Contact: 120-deg curved pad + round steel bar) & PS24 (Pg.70 Line Contact: 120-deg curved pad)
            double l = dim.L > 0 ? dim.L : 400;
            double t = dim.T > 0 ? dim.T : 9;
            var padPts = Contour2DBuilder.MakeCurvedArcShell(pipeR, pipeR + t, 120.0, -90.0);
            AddExtrusion2D(elems, f, "PIPE-PAD", string.Format("120-deg Curved Pipe Pad (L={0:0}x{1:0})", l, t), "REINF-PAD",
                0, 0, 0, 0, 1, 0, 0, 0, 1, l, padPts, false);

            if (def.Code == "PS23")
            {
                AddCyl(elems, f, "POINT-BAR", "Point Contact Round Bar (D24)", 0, 0, -pipeR - t - 12, 24, l, 0, 0, 1, 1, 0, 0);
            }
        }

        private static void BuildBasePlateAssembly(List<SupportElement3D> elems, CoordinateFrame f,
            SupportDimensionRow dim, double ly, double zBottom, bool withAnchorBolts, bool withGroutPad)
        {
            double a = dim.A > 0 ? dim.A : 160;
            double b = dim.B > 0 ? dim.B : (a - 50);
            double t = dim.T > 0 ? dim.T : 9;
            AddBox(elems, f, "BASE-PLATE", "Steel Base Plate " + a + "x" + a + "x" + t, 0, ly, zBottom + t * 0.5, a, a, t);

            if (withGroutPad)
            {
                AddBox(elems, f, "FDN-GROUT", "30mm Non-Shrink Grout Pad", 0, ly, zBottom - 15.0, a + 40, a + 40, 30.0);
            }

            if (withAnchorBolts)
            {
                double off = b * 0.5;
                double d = dim.HoleDia > 0 ? Math.Max(10, dim.HoleDia - 2) : 16;
                double[] sx = { -off, off, -off, off };
                double[] sy = { ly - off, ly - off, ly + off, ly + off };
                for (int i = 0; i < 4; i++)
                {
                    AddCyl(elems, f, "ANCHOR-BOLT-" + (i + 1), "Expansion Anchor Bolt M" + Math.Round(d), sx[i], sy[i], zBottom - 45,
                        d, 150, 0, 1, 0, 0, 0, 1);
                    AddCyl(elems, f, "ANCHOR-NUT-" + (i + 1), "Anchor Hex Nut", sx[i], sy[i], zBottom + t + 7,
                        d * 1.65, 14, 0, 1, 0, 0, 0, 1);
                }
            }
        }

        private static void BuildFoundationPedestal(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // F01 (Pg.23 Paving) & F02 (Pg.24 Non-Paving): Insert plate + 4 embedded J-anchor bars + pedestal + footing + 50mm blinding
            double h = req.HeightH > 100 ? req.HeightH : (def.DefaultH > 0 ? def.DefaultH : 400);
            double a = req.SpanA > 150 ? req.SpanA : 350;
            double zTop = -pipeR;
            double insW = Math.Max(150.0, a - 100.0);

            AddBox(elems, f, "INSERT-PLATE", "Embedded Steel Insert Plate", 0, 0, zTop - 6, insW, insW, 12);
            double aOff = insW * 0.35;
            double[] sx = { -aOff, aOff, -aOff, aOff };
            double[] sy = { -aOff, -aOff, aOff, aOff };
            for (int i = 0; i < 4; i++)
                AddCyl(elems, f, "INSERT-ANCHOR-" + (i + 1), "Embedded Anchor Bar D16", sx[i], sy[i], zTop - 106, 16, 200, 0, 1, 0, 0, 0, 1);

            AddBox(elems, f, "FDN-PEDESTAL", "Concrete Pedestal (" + def.Code + req.SubType + ")", 0, 0, zTop - h * 0.5, a, a, h);
            AddBox(elems, f, "FDN-FOOTING", "Concrete Footing Base", 0, 0, zTop - h - 100, a + 200, a + 200, 200);
            AddBox(elems, f, "FDN-BLINDING", "50mm Lean Concrete Blinding", 0, 0, zTop - h - 225, a + 300, a + 300, 50);
        }

        private static void BuildWasherHardware(List<SupportElement3D> elems, CoordinateFrame f,
            SupportStandardDef def, SupportDimensionRow dim, double pipeR)
        {
            // PW (Pg.71): Real hollow ring washer with center bolt hole cut via WallThicknessMm!
            double od = dim.A > 0 ? dim.A : 37.0;
            double id = dim.D > 0 ? Math.Min(od - 6.0, dim.D) : (od * 0.55);
            double thk = dim.T > 0 ? dim.T : 3.2;
            double wall = Math.Max(2.5, (od - id) * 0.5);
            AddCyl(elems, f, "WASHER", "Plain Washer " + def.Code + " (OD " + od + "/ID " + id + ")",
                0, 0, -pipeR, od, thk, 0, 1, 0, 0, 0, 1, wall);
        }

        private static void BuildStraightBoltHardware(List<SupportElement3D> elems, CoordinateFrame f,
            SupportBuildRequest req, SupportDimensionRow dim, double pipeR)
        {
            // STB (Pg.139): Threaded rod + 4 hex nuts (2 nuts at each end per Note 3)
            double boltLen = req.HeightH > 50 ? req.HeightH : (dim.L > 0 ? dim.L : 500);
            double d = dim.D > 0 ? dim.D : 19.0;
            double nutD = d * 1.65;
            double nutH = Math.Max(10.0, d * 0.75);
            double zTop = -pipeR;
            double zBot = -pipeR - boltLen;

            AddCyl(elems, f, "STRAIGHT-BOLT", "Straight Bolt Rod D" + Math.Round(d, 1), 0, 0, (zTop + zBot) * 0.5, d, boltLen, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "STB-NUT-T1", "Top Hex Nut 1", 0, 0, zTop - nutH * 0.8, nutD, nutH, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "STB-NUT-T2", "Top Lock Nut 2", 0, 0, zTop - nutH * 2.0, nutD, nutH, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "STB-NUT-B1", "Bottom Hex Nut 1", 0, 0, zBot + nutH * 0.8, nutD, nutH, 0, 1, 0, 0, 0, 1);
            AddCyl(elems, f, "STB-NUT-B2", "Bottom Lock Nut 2", 0, 0, zBot + nutH * 2.0, nutD, nutH, 0, 1, 0, 0, 0, 1);
        }

        #endregion

        #region Primitive Helpers

        private static void AddSection(List<SupportElement3D> elems, CoordinateFrame f, string role, string symbol,
            double x1, double y1, double z1, double x2, double y2, double z2, double bang)
        {
            elems.Add(new SectionMember3D
            {
                Role = role,
                MemberSymbol = StructuralProfileTable.Get(symbol).Symbol,
                StartPoint = f.ToWorldPoint(x1, y1, z1),
                EndPoint = f.ToWorldPoint(x2, y2, z2),
                ReferenceAxis = f.AxisX,
                BetaAngle = bang,
                Justification = "NA",
                Description = role + " (" + symbol + ")"
            });
        }

        private static void AddBox(List<SupportElement3D> elems, CoordinateFrame f, string role, string desc,
            double lx, double ly, double lz, double xLen, double yLen, double zLen)
        {
            elems.Add(new BoxPrimitive3D
            {
                Role = role,
                Description = desc,
                Center = f.ToWorldPoint(lx, ly, lz),
                AxisY = f.AxisY,
                AxisZ = f.AxisZ,
                XLen = Math.Max(2, xLen),
                YLen = Math.Max(2, yLen),
                ZLen = Math.Max(2, zLen)
            });
        }

        private static void AddExtrusion2D(List<SupportElement3D> elems, CoordinateFrame f, string role, string desc, string mtoCode,
            double cx, double cy, double cz,
            double ux, double uy, double uz,
            double vx, double vy, double vz,
            double extrudeHeightMm, List<double[]> vertices2D, bool isConcrete)
        {
            if (vertices2D == null || vertices2D.Count < 3) return;
            double h = Math.Max(2.0, extrudeHeightMm);
            Vector3D uAxis = f.ToWorldVector(ux, uy, uz);
            Vector3D vRaw = f.ToWorldVector(vx, vy, vz);
            Vector3D extrDir = Vector3D.Cross(uAxis, vRaw).Normalize();
            Vector3D vAxis = Vector3D.Cross(extrDir, uAxis).Normalize();
            Vector3D origin = f.ToWorldPoint(cx, cy, cz) - (extrDir * (h * 0.5));

            elems.Add(new Extrusion2D3D
            {
                Role = role,
                Description = desc,
                MtoItemCode = mtoCode,
                Origin = origin,
                AxisU = uAxis,
                AxisV = vAxis,
                ExtrudeDir = extrDir,
                HeightMm = h,
                Vertices2D = vertices2D,
                IsConcrete = isConcrete
            });
        }

        private static void AddCyl(List<SupportElement3D> elems, CoordinateFrame f, string role, string desc,
            double lx, double ly, double lz, double dia, double height,
            double yx, double yy, double yz, double zx, double zy, double zz)
        {
            AddCyl(elems, f, role, desc, lx, ly, lz, dia, height, yx, yy, yz, zx, zy, zz, 0.0);
        }

        private static void AddCyl(List<SupportElement3D> elems, CoordinateFrame f, string role, string desc,
            double lx, double ly, double lz, double dia, double height,
            double yx, double yy, double yz, double zx, double zy, double zz, double wallThicknessMm)
        {
            elems.Add(new CylinderPrimitive3D
            {
                Role = role,
                Description = desc,
                Center = f.ToWorldPoint(lx, ly, lz),
                AxisY = f.ToWorldVector(yx, yy, yz),
                AxisZ = f.ToWorldVector(zx, zy, zz),
                Diameter = Math.Max(4, dia),
                Height = Math.Max(2, height),
                WallThicknessMm = wallThicknessMm
            });
        }

        private static void AddPipeCyl(List<SupportElement3D> elems, CoordinateFrame f, string role, string desc,
            double lx, double ly, double lz, PipeSizeInfo pipeInfo, double height,
            double yx, double yy, double yz, double zx, double zy, double zz)
        {
            AddPipeCyl(elems, f, role, desc, lx, ly, lz, pipeInfo, height, yx, yy, yz, zx, zy, zz, 0.0);
        }

        private static void AddPipeCyl(List<SupportElement3D> elems, CoordinateFrame f, string role, string desc,
            double lx, double ly, double lz, PipeSizeInfo pipeInfo, double height,
            double yx, double yy, double yz, double zx, double zy, double zz, double mtoCutLenMm)
        {
            elems.Add(new CylinderPrimitive3D
            {
                Role = role,
                Description = desc,
                Center = f.ToWorldPoint(lx, ly, lz),
                AxisY = f.ToWorldVector(yx, yy, yz),
                AxisZ = f.ToWorldVector(zx, zy, zz),
                Diameter = Math.Max(10, pipeInfo.OdMm),
                Height = Math.Max(10, height),
                WallThicknessMm = pipeInfo.StdWallThkMm,
                MtoCutLengthMm = mtoCutLenMm,
                PipeNps = pipeInfo.Nps
            });
        }

        private static void AddTorus(List<SupportElement3D> elems, CoordinateFrame f, string role, string desc,
            double lx, double ly, double lz, double rIn, double rOut, double angleDeg,
            double yx, double yy, double yz, double zx, double zy, double zz,
            double bandWidthMm, bool isRoundRod)
        {
            elems.Add(new TorusPrimitive3D
            {
                Role = role,
                Description = desc,
                Center = f.ToWorldPoint(lx, ly, lz),
                AxisY = f.ToWorldVector(yx, yy, yz),
                AxisZ = f.ToWorldVector(zx, zy, zz),
                InnerRadius = Math.Max(2, rIn),
                OuterRadius = Math.Max(rIn + 2, rOut),
                AngleDeg = angleDeg,
                BandWidthMm = bandWidthMm,
                IsRoundRod = isRoundRod
            });
        }

        #endregion
    }
}
