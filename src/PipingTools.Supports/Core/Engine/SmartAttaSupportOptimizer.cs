using System;
using System.Collections.Generic;
using System.Globalization;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Engine
{
    /// <summary>
    /// Lightweight world-space Axis-Aligned Bounding Box (mm) of a structural steel beam,
    /// column, slab, floor, or concrete sleeper scanned from AVEVA PDMS / E3D or Autodesk Revit.
    /// Used for intelligent automatic support leg height (H) calculation to the nearest structure below/above.
    /// </summary>
    public sealed class ScannedStructureSurface
    {
        public string Name { get; set; }
        public string ElementType { get; set; }
        public double MinXMm { get; set; }
        public double MaxXMm { get; set; }
        public double MinYMm { get; set; }
        public double MaxYMm { get; set; }
        public double MinZMm { get; set; }
        public double MaxZMm { get; set; }

        public ScannedStructureSurface()
        {
            Name = "";
            ElementType = "";
        }

        public double TopZMm { get { return MaxZMm; } }
        public double BottomZMm { get { return MinZMm; } }
    }

    /// <summary>
    /// Engineering options for smart multi-pipe frame consolidation (equivalent size)
    /// and automatic leg height (H) computation to the nearest structural surface or floor.
    /// </summary>
    public sealed class SmartAttaOptimizationOptions
    {
        public bool GroupAdjacentParallelPipes { get; set; }
        public double MaxAxialOffsetMm { get; set; }
        /// <summary>Maximum clear edge-to-edge gap between outer walls of adjacent parallel pipes (default 200 mm = 20 cm).</summary>
        public double MaxClearPipeGapMm { get; set; }
        public double MaxBopElevationDiffMm { get; set; }
        /// <summary>Side overhang on each side of a single pipe's crossbeam (default 100 mm = 10 cm each side).</summary>
        public double SinglePipeSideOverhangMm { get; set; }
        public double CrossBeamOverhangMm { get; set; }
        public double MaxGroupedSpanMm { get; set; }
        public bool OptimizeSinglePipeCrossBeam { get; set; }
        public bool AutoUpgradeWideTPostToPortal { get; set; }
        public double AutoPortalThresholdSpanMm { get; set; }

        public bool AutoCalculateHeightToStructure { get; set; }
        public double StructureSearchRadiusMm { get; set; }
        public double MinLegHeightMm { get; set; }
        public double MaxLegHeightMm { get; set; }
        public bool UseFallbackFloorElevation { get; set; }
        public double FallbackFloorElevationMm { get; set; }

        public SmartAttaOptimizationOptions()
        {
            GroupAdjacentParallelPipes = true;
            MaxAxialOffsetMm = 200.0;
            MaxClearPipeGapMm = 200.0; // <= 20 cm clear lateral gap between adjacent pipe bodies
            MaxBopElevationDiffMm = 100.0;
            SinglePipeSideOverhangMm = 100.0; // 10 cm on each side of a single pipe
            CrossBeamOverhangMm = 100.0;      // 10 cm on each side beyond outermost pipes of a group
            MaxGroupedSpanMm = 2400.0;
            OptimizeSinglePipeCrossBeam = true;
            AutoUpgradeWideTPostToPortal = true;
            AutoPortalThresholdSpanMm = 1400.0;

            AutoCalculateHeightToStructure = true;
            StructureSearchRadiusMm = 150.0;
            MinLegHeightMm = 150.0;
            MaxLegHeightMm = 8000.0;
            UseFallbackFloorElevation = false;
            FallbackFloorElevationMm = 0.0;
        }
    }

    public sealed class StandardRangeViolation
    {
        public string SupportTag { get; set; }
        public string StandardCode { get; set; }
        public int SheetPage { get; set; }
        public string PipeLines { get; set; }
        public int GroupedPipeCount { get; set; }
        public string ActualNps { get; set; }
        public string AllowedNpsRange { get; set; }
        public double ActualSpanAMm { get; set; }
        public double MaxAllowedSpanAMm { get; set; }
        public double ActualHeightHMm { get; set; }
        public double MaxAllowedHeightHMm { get; set; }
        public string ViolationDetails { get; set; }
        public string Recommendation { get; set; }

        public StandardRangeViolation()
        {
            SupportTag = "";
            StandardCode = "";
            PipeLines = "";
            ActualNps = "";
            AllowedNpsRange = "";
            ViolationDetails = "";
            Recommendation = "";
        }
    }

    public sealed class SmartOptimizationSummary
    {
        public int InputAttaCount { get; set; }
        public int OutputSupportCount { get; set; }
        public int MultiPipeGroupsCreated { get; set; }
        public int IndividualFramesConsolidated { get; set; }
        public int AutoHeightMatchedToStructureCount { get; set; }
        public int AutoHeightFallbackFloorCount { get; set; }
        public List<StandardRangeViolation> RangeViolations { get; private set; }

        public SmartOptimizationSummary()
        {
            RangeViolations = new List<StandardRangeViolation>();
        }
    }

    /// <summary>
    /// Shared (.NET 3.5–8.0) Piping Engineering Intelligence Engine for BOTH AVEVA PDMS / E3D and Autodesk Revit:
    /// 1. Detects adjacent parallel pipes at the same support station and consolidates redundant individual
    ///    frame supports (RF7, RF9, RS27, RF5, etc.) into ONE shared multi-pipe support sized by
    ///    Equivalent Combined Pipe Size (sum of bores) with exact common BOP contact and calculated crossbeam Span A.
    /// 2. Computes intelligent vertical leg height (H) for every support by raycasting to the nearest
    ///    structural beam / floor / slab directly below (or above for hanging frames), with optional fallback floor EL.
    /// </summary>
    public static class SmartAttaSupportOptimizer
    {
        public static List<ParsedAttaSupportSpec> Optimize(
            StandardSupportRepository repo,
            IList<ParsedAttaSupportSpec> rawSpecs,
            IList<ScannedStructureSurface> structureSurfaces,
            SmartAttaOptimizationOptions options,
            out SmartOptimizationSummary summary)
        {
            if (repo == null) repo = new StandardSupportRepository();
            if (options == null) options = new SmartAttaOptimizationOptions();
            summary = new SmartOptimizationSummary
            {
                InputAttaCount = rawSpecs != null ? rawSpecs.Count : 0
            };

            var working = new List<ParsedAttaSupportSpec>();
            if (rawSpecs == null || rawSpecs.Count == 0)
                return working;

            // Step 1: Multi-pipe grouping for adjacent parallel horizontal frame/post supports
            if (options.GroupAdjacentParallelPipes)
            {
                working = ConsolidateAdjacentParallelPipeFrames(repo, rawSpecs, options, summary);
            }
            else
            {
                for (int i = 0; i < rawSpecs.Count; i++)
                    working.Add(rawSpecs[i]);
            }

            // Step 1b: Optimize single-pipe crossbeam length = Pipe OD + Insulation + 2 * 100mm (10cm overhang each side)
            if (options.OptimizeSinglePipeCrossBeam)
            {
                OptimizeSinglePipeSpans(repo, working, options);
            }

            // Step 2: Intelligent leg height (H) calculation to nearest structure or floor
            if (options.AutoCalculateHeightToStructure)
            {
                ApplyAutoHeightToNearestStructure(repo, working, structureSurfaces, options, summary);
            }

            // Step 3: Strict P0206 Standard Range Compliance Audit (Pipe Size Range, Max Span A, Max Height H)
            EvaluateStandardRangeCompliance(repo, working, summary);

            summary.OutputSupportCount = working.Count;
            return working;
        }

        public static bool IsFrameEligibleForMultiPipeGrouping(SupportStandardDef def)
        {
            if (def == null) return false;
            switch (def.Archetype)
            {
                case GeometryArchetype.TPostFrame:
                case GeometryArchetype.HeavyPipeTPost:
                case GeometryArchetype.PortalFrameStanding:
                case GeometryArchetype.PortalFrameHanging:
                case GeometryArchetype.StandingLFrame:
                case GeometryArchetype.SpanningBeam:
                case GeometryArchetype.SleeperFoundation:
                case GeometryArchetype.FieldSupportFrame:
                case GeometryArchetype.CantileverBracket:
                case GeometryArchetype.KneeBracedBracket:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsHangingSupport(SupportStandardDef def, string subType)
        {
            if (def == null) return false;
            string sub = (subType ?? "").Trim().ToUpperInvariant();
            if (def.Archetype == GeometryArchetype.PortalFrameHanging) return true;
            if (string.Equals(def.Code, "RS28", StringComparison.OrdinalIgnoreCase)) return true;
            if ((string.Equals(def.Code, "RC5", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(def.Code, "RC8", StringComparison.OrdinalIgnoreCase)) && sub == "B")
                return true;
            return false;
        }

        private static List<ParsedAttaSupportSpec> ConsolidateAdjacentParallelPipeFrames(
            StandardSupportRepository repo,
            IList<ParsedAttaSupportSpec> rawSpecs,
            SmartAttaOptimizationOptions opts,
            SmartOptimizationSummary summary)
        {
            int n = rawSpecs.Count;
            var eligibleIdx = new List<int>();
            var isEligible = new bool[n];
            var defs = new SupportStandardDef[n];
            var bops = new double[n];
            var dirsXy = new Vector3D[n];

            for (int i = 0; i < n; i++)
            {
                ParsedAttaSupportSpec sp = rawSpecs[i];
                if (sp == null || !sp.IsRecognized || sp.SourceAtta == null) continue;
                SupportStandardDef def = repo.GetByCode(sp.StandardCode);
                if (!IsFrameEligibleForMultiPipeGrouping(def)) continue;

                Vector3D d = sp.SourceAtta.PipeDir;
                if (d.Length < 1e-4) d = new Vector3D(1, 0, 0);
                else d = d.Normalize();

                // Only horizontal pipes (skip vertical risers)
                if (Math.Abs(d.Z) > 0.25) continue;

                Vector3D dxy = new Vector3D(d.X, d.Y, 0.0);
                if (dxy.Length < 1e-4) continue;
                dxy = dxy.Normalize();

                double od = sp.PipeOdMm > 10.0 ? sp.PipeOdMm : PipeSizeTable.FromNps(sp.NpsSize).OdMm;
                double bop = sp.SourceAtta.PositionMm.Z - od * 0.5 - Math.Max(0.0, sp.SourceAtta.InsulationMm);

                isEligible[i] = true;
                defs[i] = def;
                bops[i] = bop;
                dirsXy[i] = dxy;
                eligibleIdx.Add(i);
            }

            // Connected components (single-linkage clustering) so 3, 4, 5 parallel pipes chain together!
            var visited = new bool[n];
            var consumed = new bool[n];
            var result = new List<ParsedAttaSupportSpec>();
            int groupCounter = 0;

            for (int eIdx = 0; eIdx < eligibleIdx.Count; eIdx++)
            {
                int seed = eligibleIdx[eIdx];
                if (visited[seed]) continue;

                var cluster = new List<int>();
                var queue = new Queue<int>();
                visited[seed] = true;
                queue.Enqueue(seed);

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    cluster.Add(cur);
                    ParsedAttaSupportSpec spA = rawSpecs[cur];
                    bool hangA = IsHangingSupport(defs[cur], spA.SubType);
                    Vector3D pA = spA.SourceAtta.PositionMm;
                    Vector3D axA = dirsXy[cur];
                    Vector3D latA = new Vector3D(-axA.Y, axA.X, 0.0);

                    for (int jIdx = 0; jIdx < eligibleIdx.Count; jIdx++)
                    {
                        int cand = eligibleIdx[jIdx];
                        if (visited[cand]) continue;

                        ParsedAttaSupportSpec spB = rawSpecs[cand];
                        bool hangB = IsHangingSupport(defs[cand], spB.SubType);
                        if (hangA != hangB) continue;

                        // Parallel pipe axes check
                        double dotAxis = Math.Abs(axA.X * dirsXy[cand].X + axA.Y * dirsXy[cand].Y);
                        if (dotAxis < 0.90) continue;

                        // Common BOP elevation check
                        if (Math.Abs(bops[cur] - bops[cand]) > opts.MaxBopElevationDiffMm) continue;

                        // Axial & clear edge-to-edge pipe body gap check (default <= 150 mm = 15 cm!)
                        Vector3D dp = spB.SourceAtta.PositionMm - pA;
                        double axialDist = Math.Abs(dp.X * axA.X + dp.Y * axA.Y);
                        double lateralCenterDist = Math.Abs(dp.X * latA.X + dp.Y * latA.Y);

                        double odA = spA.PipeOdMm > 10.0 ? spA.PipeOdMm : PipeSizeTable.FromNps(spA.NpsSize).OdMm;
                        double odB = spB.PipeOdMm > 10.0 ? spB.PipeOdMm : PipeSizeTable.FromNps(spB.NpsSize).OdMm;
                        double insuA = Math.Max(0.0, spA.SourceAtta.InsulationMm);
                        double insuB = Math.Max(0.0, spB.SourceAtta.InsulationMm);
                        double clearGapMm = lateralCenterDist - 0.5 * (odA + odB) - insuA - insuB;

                        // Also keep total cluster lateral span within realistic MaxGroupedSpanMm
                        if (axialDist <= opts.MaxAxialOffsetMm &&
                            lateralCenterDist >= 25.0 &&
                            clearGapMm <= opts.MaxClearPipeGapMm)
                        {
                            // Check total span from seed so long chains across distant equipment never form
                            Vector3D dpSeed = spB.SourceAtta.PositionMm - rawSpecs[seed].SourceAtta.PositionMm;
                            double latFromSeed = Math.Abs(dpSeed.X * latA.X + dpSeed.Y * latA.Y);
                            if (latFromSeed <= opts.MaxGroupedSpanMm)
                            {
                                visited[cand] = true;
                                queue.Enqueue(cand);
                            }
                        }
                    }
                }

                if (cluster.Count >= 2)
                {
                    groupCounter++;
                    for (int k = 0; k < cluster.Count; k++)
                        consumed[cluster[k]] = true;

                    ParsedAttaSupportSpec combined = BuildCombinedMultiPipeSupport(
                        repo, rawSpecs, cluster, defs, bops, dirsXy, opts, groupCounter);
                    result.Add(combined);
                    summary.MultiPipeGroupsCreated++;
                    summary.IndividualFramesConsolidated += cluster.Count;
                }
            }

            // Append all non-consolidated specs (single frame supports + all guides/U-bolts/anchors/unrecognized)
            for (int i = 0; i < n; i++)
            {
                if (!consumed[i])
                    result.Add(rawSpecs[i]);
            }

            return result;
        }

        private static ParsedAttaSupportSpec BuildCombinedMultiPipeSupport(
            StandardSupportRepository repo,
            IList<ParsedAttaSupportSpec> rawSpecs,
            List<int> cluster,
            SupportStandardDef[] defs,
            double[] bops,
            Vector3D[] dirsXy,
            SmartAttaOptimizationOptions opts,
            int groupIndex)
        {
            // Reference horizontal axis (aligned with first member's pipe direction)
            Vector3D refDir = dirsXy[cluster[0]];
            Vector3D latAxis = new Vector3D(-refDir.Y, refDir.X, 0.0);

            double sumBoreMm = 0.0;
            double sumAxial = 0.0;
            double minLatEdge = double.MaxValue;
            double maxLatEdge = double.MinValue;
            double commonBopZ = double.MaxValue;
            double maxH = 0.0;
            bool anyUnbuilt = false;

            var npsList = new List<string>();
            var pipeNames = new List<string>();
            var codeVotes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            ParsedAttaSupportSpec primary = rawSpecs[cluster[0]];

            for (int k = 0; k < cluster.Count; k++)
            {
                int idx = cluster[k];
                ParsedAttaSupportSpec sp = rawSpecs[idx];
                ScannedAttaSupportItem src = sp.SourceAtta;
                PipeSizeInfo sz = PipeSizeTable.FromNps(sp.NpsSize);
                double od = sp.PipeOdMm > 10.0 ? sp.PipeOdMm : sz.OdMm;

                sumBoreMm += sz.DnMm;
                npsList.Add(sz.Nps);
                if (!string.IsNullOrEmpty(src.PipeName) && !pipeNames.Contains(src.PipeName))
                    pipeNames.Add(src.PipeName);

                double ax = src.PositionMm.X * refDir.X + src.PositionMm.Y * refDir.Y;
                double lat = src.PositionMm.X * latAxis.X + src.PositionMm.Y * latAxis.Y;
                sumAxial += ax;
                if (lat - od * 0.5 < minLatEdge) minLatEdge = lat - od * 0.5;
                if (lat + od * 0.5 > maxLatEdge) maxLatEdge = lat + od * 0.5;
                if (bops[idx] < commonBopZ) commonBopZ = bops[idx];
                if (sp.HeightHMm > maxH) maxH = sp.HeightHMm;
                if (!src.AlreadyHasSupport) anyUnbuilt = true;

                int vc;
                codeVotes.TryGetValue(sp.StandardCode, out vc);
                codeVotes[sp.StandardCode] = vc + 1;
            }

            // Pick dominant standard code in cluster
            string bestCode = primary.StandardCode;
            int bestVotes = -1;
            foreach (var kv in codeVotes)
            {
                if (kv.Value > bestVotes)
                {
                    bestVotes = kv.Value;
                    bestCode = kv.Key;
                }
            }

            // Equivalent combined pipe size from sum of nominal bores (clamped to catalog table)
            double clampedBore = Math.Max(25.0, Math.Min(900.0, sumBoreMm));
            PipeSizeInfo eqSize = PipeSizeTable.FromBoreMm(clampedBore);

            // Exact horizontal crossbeam span A covering outermost pipe edges + overhang on both ends (rounded up to 10mm)
            double rawSpan = (maxLatEdge - minLatEdge) + 2.0 * opts.CrossBeamOverhangMm;
            double spanAMm = Math.Max(300.0, Math.Ceiling(rawSpan / 10.0) * 10.0);

            // Enforce standard range: if single-post T-Frame exceeds its standard MaxA (or AutoPortalThresholdSpanMm),
            // automatically upgrade to a 2-column Portal Frame (RF5 / RS15) so it stays within P0206 standard limits!
            SupportStandardDef chosenDef = repo.GetByCode(bestCode) ?? defs[cluster[0]];
            SupportDimensionRow chosenDim = repo.ResolveDimension(chosenDef, eqSize.Nps);
            double chosenMaxA = chosenDim.MaxSpanMm > 0 ? chosenDim.MaxSpanMm : chosenDef.MaxA;
            string chosenSub = primary.SubType;
            bool upgradedToPortal = false;
            bool exceedsTPostSpan = (chosenMaxA > 0 && spanAMm > chosenMaxA) || spanAMm > opts.AutoPortalThresholdSpanMm;
            if (opts.AutoUpgradeWideTPostToPortal &&
                exceedsTPostSpan &&
                (chosenDef.Archetype == GeometryArchetype.TPostFrame || chosenDef.Archetype == GeometryArchetype.HeavyPipeTPost))
            {
                bool isSteel = bestCode.StartsWith("RS", StringComparison.OrdinalIgnoreCase);
                SupportStandardDef portalDef = repo.GetByCode(isSteel ? "RS15" : "RF5");
                if (portalDef != null)
                {
                    chosenDef = portalDef;
                    bestCode = portalDef.Code;
                    chosenSub = !string.IsNullOrEmpty(portalDef.DefaultSubType) ? portalDef.DefaultSubType : "A";
                    upgradedToPortal = true;
                }
            }

            // Exact centered 3D coordinate:
            // Center XY = (avgAxial * refDir + midLat * latAxis)
            // Virtual center Z = commonBopZ + eqSize.OdMm/2 so top of crossbeam touches EXACT commonBopZ (0.00mm gap!)
            double avgAxial = sumAxial / cluster.Count;
            double midLat = 0.5 * (minLatEdge + maxLatEdge);
            double centerX = avgAxial * refDir.X + midLat * latAxis.X;
            double centerY = avgAxial * refDir.Y + midLat * latAxis.Y;
            double virtualCenterZ = commonBopZ + eqSize.OdMm * 0.5;

            string joinedNps = string.Join("+", npsList.ToArray());
            string eqLabel = string.Format(CultureInfo.InvariantCulture,
                "{0} لوله ({1}) → معادل {2} | دهانه A={3:0}mm",
                cluster.Count, joinedNps, eqSize.Nps, spanAMm);
            if (upgradedToPortal)
                eqLabel += " (ارتقا به فریم دوپایه " + bestCode + ")";

            string combTag = string.Format(CultureInfo.InvariantCulture,
                "{0}{1}-{2}-{3}-G{4:00}",
                bestCode,
                string.IsNullOrEmpty(chosenSub) ? "" : chosenSub,
                eqSize.Nps.TrimEnd('"'),
                string.IsNullOrEmpty(primary.AreaNo) ? "100" : primary.AreaNo,
                groupIndex);

            var combAtta = new ScannedAttaSupportItem
            {
                AttaRef = primary.SourceAtta.AttaRef,
                AttaName = combTag,
                Stex = combTag,
                Description = "COMBINED_MULTI_PIPE: " + eqLabel,
                PipeName = string.Join(", ", pipeNames.ToArray()),
                BranchName = primary.SourceAtta.BranchName,
                LineClass = primary.SourceAtta.LineClass,
                NominalBoreMm = eqSize.DnMm,
                NpsSize = eqSize.Nps,
                PipeOdMm = eqSize.OdMm,
                InsulationMm = 0.0, // Already accounted for inside commonBopZ!
                PositionMm = new Vector3D(Math.Round(centerX, 1), Math.Round(centerY, 1), Math.Round(virtualCenterZ, 1)),
                PipeDir = refDir,
                AlreadyHasSupport = !anyUnbuilt
            };

            return new ParsedAttaSupportSpec
            {
                Selected = anyUnbuilt,
                SourceAtta = combAtta,
                SupportTag = combTag,
                StandardCode = bestCode,
                SubType = chosenSub,
                MaterialCode = primary.MaterialCode,
                ShoeHeightCode = primary.ShoeHeightCode,
                AreaNo = primary.AreaNo,
                SerialNo = "G" + groupIndex.ToString("00", CultureInfo.InvariantCulture),
                NpsSize = eqSize.Nps,
                PipeOdMm = eqSize.OdMm,
                HeightHMm = maxH > 100.0 ? maxH : 500.0,
                SpanAMm = spanAMm,
                RotationDeg = primary.RotationDeg,
                IsRecognized = true,
                GroupedPipeCount = cluster.Count,
                EquivalentSizeNote = eqLabel,
                ParseNote = "تجمیع هوشمند: " + eqLabel
            };
        }

        private static void ApplyAutoHeightToNearestStructure(
            StandardSupportRepository repo,
            List<ParsedAttaSupportSpec> specs,
            IList<ScannedStructureSurface> surfaces,
            SmartAttaOptimizationOptions opts,
            SmartOptimizationSummary summary)
        {
            bool hasSurfaces = surfaces != null && surfaces.Count > 0;
            if (!hasSurfaces && !opts.UseFallbackFloorElevation)
                return;

            for (int i = 0; i < specs.Count; i++)
            {
                ParsedAttaSupportSpec sp = specs[i];
                if (sp == null || !sp.IsRecognized || sp.SourceAtta == null) continue;

                SupportStandardDef def = repo.GetByCode(sp.StandardCode);
                if (def == null || !def.UsesHeightH) continue;

                Vector3D pos = sp.SourceAtta.PositionMm;
                double od = sp.PipeOdMm > 10.0 ? sp.PipeOdMm : PipeSizeTable.FromNps(sp.NpsSize).OdMm;
                double insu = Math.Max(0.0, sp.SourceAtta.InsulationMm);
                double bopZ = pos.Z - od * 0.5 - insu;
                double topZ = pos.Z + od * 0.5 + insu;

                bool fromCl = SupportGeometryBuilder.IsHeightFromPipeCenterline(def);
                bool isHanging = IsHangingSupport(def, sp.SubType);
                double refZ = fromCl ? pos.Z : bopZ;

                // Build horizontal foot probe points (center + both portal legs when 2-column portal)
                var probes = new List<Vector3D>();
                probes.Add(pos);
                if (def.Archetype == GeometryArchetype.PortalFrameStanding || def.Archetype == GeometryArchetype.PortalFrameHanging)
                {
                    double span = sp.SpanAMm > 150.0 ? sp.SpanAMm : (def.DefaultA > 0 ? def.DefaultA : 1000.0);
                    Vector3D d = sp.SourceAtta.PipeDir;
                    Vector3D dxy = new Vector3D(d.X, d.Y, 0.0);
                    if (dxy.Length > 1e-4)
                    {
                        dxy = dxy.Normalize();
                        Vector3D lat = new Vector3D(-dxy.Y, dxy.X, 0.0);
                        probes.Add(pos - lat * (span * 0.5));
                        probes.Add(pos + lat * (span * 0.5));
                    }
                }

                ScannedStructureSurface bestSurf = null;
                double bestTargetZ = double.NaN;

                if (hasSurfaces)
                {
                    // Pass 1: tight search directly under support column(s)
                    bestSurf = FindNearestStructureSurface(probes, bopZ, topZ, refZ, isHanging, surfaces, opts.StructureSearchRadiusMm, opts.MaxLegHeightMm, out bestTargetZ);
                    // Pass 2: moderate beam/slab search (up to 350mm) if leg sits slightly beside beam flange
                    if (bestSurf == null)
                        bestSurf = FindNearestStructureSurface(probes, bopZ, topZ, refZ, isHanging, surfaces, Math.Max(opts.StructureSearchRadiusMm, 350.0), opts.MaxLegHeightMm, out bestTargetZ);
                }

                if (bestSurf != null && !double.IsNaN(bestTargetZ))
                {
                    double rawH = isHanging ? (bestTargetZ - refZ) : (refZ - bestTargetZ);
                    double clampedH = Math.Round(Math.Max(opts.MinLegHeightMm, Math.Min(opts.MaxLegHeightMm, rawH)), 0);
                    sp.HeightHMm = clampedH;
                    string sLabel = string.IsNullOrEmpty(bestSurf.Name) ? bestSurf.ElementType : bestSurf.Name;
                    sp.StructureHitNote = string.Format(CultureInfo.InvariantCulture,
                        "H={0:0}mm → تا {1} (EL={2:0.00}m)", clampedH, sLabel, bestTargetZ / 1000.0);
                    sp.ParseNote = AppendNote(sp.ParseNote, sp.StructureHitNote);
                    summary.AutoHeightMatchedToStructureCount++;
                }
                else if (!isHanging && opts.UseFallbackFloorElevation && opts.FallbackFloorElevationMm < bopZ - 30.0)
                {
                    double rawH = refZ - opts.FallbackFloorElevationMm;
                    if (rawH >= opts.MinLegHeightMm && rawH <= opts.MaxLegHeightMm)
                    {
                        double clampedH = Math.Round(rawH, 0);
                        sp.HeightHMm = clampedH;
                        sp.StructureHitNote = string.Format(CultureInfo.InvariantCulture,
                            "H={0:0}mm → تا تراز کف ({1:0.00}m)", clampedH, opts.FallbackFloorElevationMm / 1000.0);
                        sp.ParseNote = AppendNote(sp.ParseNote, sp.StructureHitNote);
                        summary.AutoHeightFallbackFloorCount++;
                    }
                }
            }
        }

        private static ScannedStructureSurface FindNearestStructureSurface(
            List<Vector3D> probes,
            double bopZ,
            double topZ,
            double refZ,
            bool isHanging,
            IList<ScannedStructureSurface> surfaces,
            double xyTolMm,
            double maxLegHeightMm,
            out double targetZ)
        {
            targetZ = double.NaN;
            ScannedStructureSurface best = null;
            double bestDist = double.MaxValue;

            for (int si = 0; si < surfaces.Count; si++)
            {
                ScannedStructureSurface sf = surfaces[si];
                if (sf == null) continue;

                // Ignore tiny vertical rods/bolts/fittings that are not real structural beams or floor slabs
                double dx = sf.MaxXMm - sf.MinXMm;
                double dy = sf.MaxYMm - sf.MinYMm;
                double dz = sf.MaxZMm - sf.MinZMm;
                if (dx < 60.0 && dy < 60.0) continue;
                if (dx < 120.0 && dy < 120.0 && dz > 400.0 &&
                    !string.Equals(sf.ElementType, "SCTN", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(sf.ElementType, "GENSEC", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Vertical eligibility check first (super fast!)
                double candZ;
                double dist;
                if (!isHanging)
                {
                    candZ = sf.MaxZMm; // Top of Steel / Top of Floor directly below pipe BOP
                    if (candZ >= bopZ - 25.0) continue;
                    dist = refZ - candZ;
                }
                else
                {
                    candZ = sf.MinZMm; // Bottom soffit of overhead beam/slab above pipe
                    if (candZ <= topZ + 25.0) continue;
                    dist = candZ - refZ;
                }

                if (dist < 40.0 || dist > maxLegHeightMm || dist >= bestDist)
                    continue;

                // XY footprint hit check against any column foot probe
                bool xyHit = false;
                for (int pi = 0; pi < probes.Count; pi++)
                {
                    Vector3D pt = probes[pi];
                    if (pt.X >= sf.MinXMm - xyTolMm && pt.X <= sf.MaxXMm + xyTolMm &&
                        pt.Y >= sf.MinYMm - xyTolMm && pt.Y <= sf.MaxYMm + xyTolMm)
                    {
                        xyHit = true;
                        break;
                    }
                }

                if (xyHit)
                {
                    bestDist = dist;
                    best = sf;
                    targetZ = candZ;
                }
            }

            return best;
        }

        private static void OptimizeSinglePipeSpans(
            StandardSupportRepository repo,
            List<ParsedAttaSupportSpec> specs,
            SmartAttaOptimizationOptions opts)
        {
            double sideOverhang = opts.SinglePipeSideOverhangMm > 20.0 ? opts.SinglePipeSideOverhangMm : 100.0;
            for (int i = 0; i < specs.Count; i++)
            {
                ParsedAttaSupportSpec sp = specs[i];
                if (sp == null || !sp.IsRecognized || sp.GroupedPipeCount > 1 || sp.SpanAMm > 0.0) continue;

                SupportStandardDef def = repo.GetByCode(sp.StandardCode);
                if (def == null || !def.UsesSpanA) continue;

                // Apply compact 10cm-per-side beam optimization on T-Post / Resting Frame / Beam supports
                bool isBeamSupport =
                    def.Archetype == GeometryArchetype.TPostFrame ||
                    def.Archetype == GeometryArchetype.HeavyPipeTPost ||
                    def.Archetype == GeometryArchetype.PortalFrameStanding ||
                    def.Archetype == GeometryArchetype.PortalFrameHanging ||
                    def.Archetype == GeometryArchetype.StandingLFrame ||
                    def.Archetype == GeometryArchetype.SpanningBeam ||
                    def.Archetype == GeometryArchetype.FieldSupportFrame;
                if (!isBeamSupport) continue;

                double od = sp.PipeOdMm > 10.0 ? sp.PipeOdMm : PipeSizeTable.FromNps(sp.NpsSize).OdMm;
                double insu = (sp.SourceAtta != null && sp.SourceAtta.InsulationMm > 0) ? sp.SourceAtta.InsulationMm : 0.0;
                double optSpan = Math.Ceiling((od + 2.0 * insu + 2.0 * sideOverhang) / 10.0) * 10.0;
                if (optSpan < 200.0) optSpan = 200.0;
                sp.SpanAMm = optSpan;
            }
        }

        private static void EvaluateStandardRangeCompliance(
            StandardSupportRepository repo,
            List<ParsedAttaSupportSpec> specs,
            SmartOptimizationSummary summary)
        {
            for (int i = 0; i < specs.Count; i++)
            {
                ParsedAttaSupportSpec sp = specs[i];
                if (sp == null || !sp.IsRecognized) continue;

                SupportStandardDef def = repo.GetByCode(sp.StandardCode);
                if (def == null) continue;

                SupportDimensionRow dim = repo.ResolveDimension(def, sp.NpsSize);
                double actualInch = PipeSizeTable.FromNps(sp.NpsSize).Inches;
                double minInch, maxInch;
                TryGetAllowedPipeSizeRangeInch(def, out minInch, out maxInch);

                double maxA = dim.MaxSpanMm > 0 ? dim.MaxSpanMm : def.MaxA;
                double maxH = dim.MaxHeightMm > 0 ? dim.MaxHeightMm : def.MaxH;
                if (string.Equals(def.Code, "RS94", StringComparison.OrdinalIgnoreCase))
                {
                    string sub = (sp.SubType ?? "A").ToUpperInvariant();
                    maxH = sub == "A" ? 1000.0 : (sub == "B" ? 1800.0 : 2800.0);
                }

                double effSpanA = sp.SpanAMm > 0 ? sp.SpanAMm : (def.DefaultA > 0 ? def.DefaultA : 0.0);
                var reasons = new List<string>();
                var recs = new List<string>();

                // 1. Check Pipe Size Range (especially critical when equivalent combined size exceeds catalog max!)
                if (maxInch > 0.0 && (actualInch < minInch - 0.05 || actualInch > maxInch + 0.05))
                {
                    reasons.Add(string.Format(CultureInfo.InvariantCulture,
                        "سایز معادل {0} خارج از رنج مجاز استاندارد ({1})", sp.NpsSize, def.PipeSizeRange));
                    recs.Add(sp.GroupedPipeCount >= 2
                        ? "لوله‌های این گروه را به ۲ ساپورت مجزا تقسیم کنید یا تیپ سنگین‌تر (مانند RF5/RF9/RS15) انتخاب نمایید"
                        : "تیپ استاندارد مناسب سایز لوله انتخاب شود");
                }

                // 2. Check Maximum Allowed Span A
                if (def.UsesSpanA && maxA > 0.0 && effSpanA > maxA + 0.5)
                {
                    reasons.Add(string.Format(CultureInfo.InvariantCulture,
                        "دهانه A={0:0}mm بیشتر از حد مجاز استاندارد ({1:0}mm)", effSpanA, maxA));
                    recs.Add("ارتقا به فریم دوپایه با دهانه بزرگ‌تر یا تفکیک گروه لوله‌ها");
                }

                // 3. Check Maximum Allowed Leg Height H
                if (def.UsesHeightH && maxH > 0.0 && sp.HeightHMm > maxH + 0.5)
                {
                    reasons.Add(string.Format(CultureInfo.InvariantCulture,
                        "ارتفاع پایه H={0:0}mm بیشتر از حد مجاز استاندارد ({1:0}mm)", sp.HeightHMm, maxH));
                    recs.Add("استفاده از تیپ پایه سنگین‌تر (مانند RF9/RF5) یا افزودن تیر فرعی سازه‌ای زیر لوله");
                }

                if (reasons.Count > 0)
                {
                    string det = string.Join(" ؛ ", reasons.ToArray());
                    string rec = string.Join(" | ", recs.ToArray());
                    sp.HasRangeViolation = true;
                    sp.RangeViolationNote = "⚠ خارج از رنج استاندارد: " + det;
                    sp.ParseNote = AppendNote(sp.ParseNote, sp.RangeViolationNote);

                    summary.RangeViolations.Add(new StandardRangeViolation
                    {
                        SupportTag = sp.SupportTag,
                        StandardCode = def.Code,
                        SheetPage = def.SheetPage,
                        PipeLines = sp.SourceAtta != null ? sp.SourceAtta.PipeName : "",
                        GroupedPipeCount = sp.GroupedPipeCount,
                        ActualNps = sp.NpsSize,
                        AllowedNpsRange = string.IsNullOrEmpty(def.PipeSizeRange)
                            ? string.Format(CultureInfo.InvariantCulture, "{0:0.##}\"~{1:0.##}\"", minInch, maxInch)
                            : def.PipeSizeRange,
                        ActualSpanAMm = effSpanA,
                        MaxAllowedSpanAMm = maxA,
                        ActualHeightHMm = sp.HeightHMm,
                        MaxAllowedHeightHMm = maxH,
                        ViolationDetails = det,
                        Recommendation = rec
                    });
                }
            }
        }

        private static bool TryGetAllowedPipeSizeRangeInch(SupportStandardDef def, out double minInch, out double maxInch)
        {
            minInch = double.MaxValue;
            maxInch = 0.0;
            if (def == null) return false;

            // Parse from PipeSizeRange text (e.g. "2\" ~ 16\"", "1/2\" to 8\"", "3/4\" - 12\"")
            if (!string.IsNullOrEmpty(def.PipeSizeRange))
            {
                string[] parts = def.PipeSizeRange.Split(new[] { '~', '–', '—', 't', 'o' }, StringSplitOptions.RemoveEmptyEntries);
                var vals = new List<double>();
                for (int i = 0; i < parts.Length; i++)
                {
                    string tok = parts[i].Trim().Trim('"', ' ');
                    if (tok.Length == 0) continue;
                    // Handle "-" separator ONLY if not a fractional pipe size like "1-1/2"
                    if (tok.Contains("-") && !tok.Contains("/"))
                    {
                        string[] sub = tok.Split('-');
                        for (int j = 0; j < sub.Length; j++)
                        {
                            double v = ParseInchToken(sub[j]);
                            if (v > 0) vals.Add(v);
                        }
                    }
                    else
                    {
                        double v = ParseInchToken(tok);
                        if (v > 0) vals.Add(v);
                    }
                }
                if (vals.Count >= 2)
                {
                    minInch = vals[0];
                    maxInch = vals[vals.Count - 1];
                    if (maxInch < minInch) { double tmp = minInch; minInch = maxInch; maxInch = tmp; }
                    return true;
                }
            }

            // Fallback: inspect catalog dimension rows
            if (def.Dimensions != null && def.Dimensions.Count > 0)
            {
                for (int i = 0; i < def.Dimensions.Count; i++)
                {
                    var d = def.Dimensions[i];
                    if (d.MinSizeInch > 0 && d.MinSizeInch < minInch) minInch = d.MinSizeInch;
                    if (d.MaxSizeInch > maxInch) maxInch = d.MaxSizeInch;
                    if (!string.IsNullOrEmpty(d.PipeSize))
                    {
                        double v = PipeSizeTable.FromNps(d.PipeSize).Inches;
                        if (v > 0)
                        {
                            if (v < minInch) minInch = v;
                            if (v > maxInch) maxInch = v;
                        }
                    }
                }
                if (maxInch > 0 && minInch < double.MaxValue) return true;
            }

            minInch = 0.0;
            maxInch = 0.0;
            return false;
        }

        private static double ParseInchToken(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0.0;
            string t = raw.Trim().TrimEnd('"').Trim();
            if (t.Length == 0) return 0.0;
            if (t == "1/2") return 0.5;
            if (t == "3/4") return 0.75;
            if (t == "1-1/2" || t == "1.5") return 1.5;
            if (t == "2-1/2" || t == "2.5") return 2.5;
            double v;
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return 0.0;
        }

        public static string FormatRangeComplianceReportText(IList<StandardRangeViolation> violations)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("====================================================================================");
            sb.AppendLine("   PIPING TOOLS — گزارش کنترل رنج استاندارد پایپ ساپورت (P0206-000000-VFR-DRW-PD-001)");
            sb.AppendLine("====================================================================================");
            sb.AppendFormat("تاریخ گزارش: {0:yyyy-MM-dd HH:mm:ss}\r\n", DateTime.Now);
            sb.AppendFormat("تعداد موارد خارج از رنج استاندارد: {0}\r\n\r\n", violations != null ? violations.Count : 0);

            if (violations == null || violations.Count == 0)
            {
                sb.AppendLine("✓ تمام ساپورت‌های بررسی‌شده کاملاً در رنج مجاز استاندارد (سایز، دهانه A و ارتفاع H) قرار دارند.");
                return sb.ToString();
            }

            for (int i = 0; i < violations.Count; i++)
            {
                var v = violations[i];
                sb.AppendFormat("{0}. [{1}] تیپ: {2} (صفحه {3} کاتالوگ) | تعداد لوله: {4}\r\n",
                    i + 1, v.SupportTag, v.StandardCode, v.SheetPage, v.GroupedPipeCount);
                sb.AppendFormat("   خطوط لوله : {0}\r\n", v.PipeLines);
                sb.AppendFormat("   سایز معادل: {0} (رنج مجاز: {1}) | دهانه A: {2:0}mm (حداکثر: {3:0}mm) | ارتفاع H: {4:0}mm (حداکثر: {5:0}mm)\r\n",
                    v.ActualNps, v.AllowedNpsRange, v.ActualSpanAMm, v.MaxAllowedSpanAMm, v.ActualHeightHMm, v.MaxAllowedHeightHMm);
                sb.AppendFormat("   عدول از استاندارد: {0}\r\n", v.ViolationDetails);
                sb.AppendFormat("   پیشنهاد مهندسی   : {0}\r\n\r\n", v.Recommendation);
            }
            return sb.ToString();
        }

        public static string FormatRangeComplianceReportCsv(IList<StandardRangeViolation> violations)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("No,SupportTag,StandardCode,CatalogPage,GroupedPipes,PipeLines,ActualNPS,AllowedNPSRange,ActualSpanA_mm,MaxSpanA_mm,ActualHeightH_mm,MaxHeightH_mm,ViolationDetails,EngineeringRecommendation");
            if (violations != null)
            {
                for (int i = 0; i < violations.Count; i++)
                {
                    var v = violations[i];
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "{0},{1},{2},{3},{4},{5},{6},{7},{8:0},{9:0},{10:0},{11:0},{12},{13}\r\n",
                        i + 1,
                        CsvEsc(v.SupportTag),
                        CsvEsc(v.StandardCode),
                        v.SheetPage,
                        v.GroupedPipeCount,
                        CsvEsc(v.PipeLines),
                        CsvEsc(v.ActualNps),
                        CsvEsc(v.AllowedNpsRange),
                        v.ActualSpanAMm,
                        v.MaxAllowedSpanAMm,
                        v.ActualHeightHMm,
                        v.MaxAllowedHeightHMm,
                        CsvEsc(v.ViolationDetails),
                        CsvEsc(v.Recommendation));
                }
            }
            return sb.ToString();
        }

        private static string CsvEsc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\"\"";
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        private static string AppendNote(string existing, string addition)
        {
            if (string.IsNullOrEmpty(existing)) return addition;
            if (string.IsNullOrEmpty(addition)) return existing;
            return existing + " | " + addition;
        }
    }
}
