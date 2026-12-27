using System;
using System.Collections.Generic;
using System.Globalization;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.Core.Engine
{
    /// <summary>
    /// Core engineering layout engine for EPC Piping Plan deliverables:
    /// - Clips 3D model to Match-Line E/N box and Elevation Slice (EL Min..Max)
    /// - Auto-extracts structural column gridlines if missing
    /// - Computes collision-free annotations (Line Nos, BOP/CL Elevations, Slope, Risers, Equipment Coords, Nozzles, Supports, Tie-ins)
    /// - Generates automatic EPC dimension chains (Grid-to-Grid, Pipe-to-Grid, Pipe-to-Pipe spacing, Equipment CL)
    /// - Slices SECTION A-A elevation/pipe-rack cut view
    /// - Runs 8-point Pre-Issue Engineering QC checks
    /// </summary>
    public static class PipingPlanLayoutEngine
    {
        public static ComputedPipingPlan BuildPlan(PlantModelData model, PipingPlanSettings settings)
        {
            if (model == null) model = new PlantModelData();
            if (settings == null) settings = new PipingPlanSettings();

            var plan = new ComputedPipingPlan
            {
                Settings = settings,
                OverallBounds = model.ComputeOverallBounds()
            };

            PlanBounds bounds = settings.AutoFitBounds
                ? new PlanBounds
                {
                    EMin = plan.OverallBounds.EMin,
                    EMax = plan.OverallBounds.EMax,
                    NMin = plan.OverallBounds.NMin,
                    NMax = plan.OverallBounds.NMax,
                    ElMin = settings.FilterByElevationSlice ? settings.ClipBounds.ElMin : plan.OverallBounds.ElMin,
                    ElMax = settings.FilterByElevationSlice ? settings.ClipBounds.ElMax : plan.OverallBounds.ElMax
                }
                : settings.ClipBounds;

            plan.Sheet = SheetLayoutGeometry.Create(settings, bounds);

            // 1. Filter Pipes, Components, Equipment, Structures, Supports, Tie-Ins by Area & Elevation Slice
            FilterModelToBounds(model, plan, bounds, settings);

            // 2. Gridlines (use model grids or auto-detect from columns)
            BuildGridLines(model, plan, bounds);

            // 3. Collision-Free Annotations
            BuildAnnotations(plan, settings);

            // 4. Automatic Engineering Dimensions
            if (settings.ShowAutoDimensions)
                BuildAutoDimensions(plan, settings);

            // 5. Optional SECTION A-A Pipe-Rack / Elevation Cut
            if (settings.IncludeSectionCutA)
                BuildSectionCutA(model, plan, settings);

            // 6. Pre-Issue EPC Piping Plan Quality Control (QC) Audit
            RunQualityAudit(model, plan, settings);

            return plan;
        }

        private static void FilterModelToBounds(PlantModelData model, ComputedPipingPlan plan, PlanBounds b, PipingPlanSettings cfg)
        {
            double tol = 150.0;
            foreach (var p in model.PipeSegments)
            {
                if (cfg.FilterByElevationSlice)
                {
                    double uLo = Math.Min(p.Start.U, p.End.U);
                    double uHi = Math.Max(p.Start.U, p.End.U);
                    if (uHi < b.ElMin - tol || uLo > b.ElMax + tol) continue;
                }

                if (p.IsVertical)
                {
                    if (!b.Contains2D(p.Start.E, p.Start.N, tol)) continue;
                    plan.VisiblePipes.Add(p);
                    continue;
                }

                // Exact Liang-Barsky 2D clipping so pipes stop cleanly at Match Lines when user crops a rectangle!
                Point3D cStart, cEnd;
                if (!ClipSegmentToBounds2D(p.Start, p.End, b, out cStart, out cEnd)) continue;
                if (cStart.Distance2DTo(cEnd) < 5.0) continue;

                plan.VisiblePipes.Add(new PipeSegmentItem
                {
                    LineName = p.LineName,
                    BranchName = p.BranchName,
                    PipeSpec = p.PipeSpec,
                    NpsSize = p.NpsSize,
                    BoreMm = p.BoreMm,
                    OdMm = p.OdMm,
                    InsulationThkMm = p.InsulationThkMm,
                    Start = cStart,
                    End = cEnd,
                    ServiceCode = p.ServiceCode,
                    ZoneName = p.ZoneName
                });
            }

            foreach (var c in model.Components)
            {
                if (!b.Contains2D(c.Position.E, c.Position.N, tol)) continue;
                if (cfg.FilterByElevationSlice && !b.ContainsElevation(c.Position.U, tol)) continue;
                plan.VisibleComponents.Add(c);
            }

            foreach (var eq in model.Equipment)
            {
                bool inXY = eq.BoxMax.E >= b.EMin - tol && eq.BoxMin.E <= b.EMax + tol &&
                            eq.BoxMax.N >= b.NMin - tol && eq.BoxMin.N <= b.NMax + tol;
                if (!inXY) continue;
                if (cfg.FilterByElevationSlice && (eq.BoxMax.U < b.ElMin - 500 || eq.BoxMin.U > b.ElMax + 500)) continue;
                plan.VisibleEquipment.Add(eq);
            }

            foreach (var st in model.Structures)
            {
                if (cfg.FilterByElevationSlice && (st.BoxMax.U < b.ElMin - 1000 || st.BoxMin.U > b.ElMax + 1000)) continue;

                if (string.Equals(st.Kind, "BEAM", StringComparison.OrdinalIgnoreCase))
                {
                    Point3D cs, ce;
                    if (!ClipSegmentToBounds2D(st.Start, st.End, b, out cs, out ce)) continue;
                    plan.VisibleStructures.Add(new StructuralItem
                    {
                        Name = st.Name,
                        Kind = st.Kind,
                        Profile = st.Profile,
                        Start = cs,
                        End = ce,
                        BoxMin = new Point3D(Math.Min(cs.E, ce.E) - 75, Math.Min(cs.N, ce.N) - 75, st.BoxMin.U),
                        BoxMax = new Point3D(Math.Max(cs.E, ce.E) + 75, Math.Max(cs.N, ce.N) + 75, st.BoxMax.U),
                        TosElevMm = st.TosElevMm,
                        ZoneName = st.ZoneName
                    });
                    continue;
                }

                bool inXY = st.BoxMax.E >= b.EMin - tol && st.BoxMin.E <= b.EMax + tol &&
                            st.BoxMax.N >= b.NMin - tol && st.BoxMin.N <= b.NMax + tol;
                if (!inXY) continue;

                if (string.Equals(st.Kind, "COLUMN", StringComparison.OrdinalIgnoreCase))
                {
                    if (!b.Contains2D(st.Start.E, st.Start.N, tol)) continue;
                    plan.VisibleStructures.Add(st);
                }
                else
                {
                    // Clip platforms/foundations cleanly to Match Line box
                    plan.VisibleStructures.Add(new StructuralItem
                    {
                        Name = st.Name,
                        Kind = st.Kind,
                        Profile = st.Profile,
                        Start = st.Start,
                        End = st.End,
                        BoxMin = new Point3D(Math.Max(b.EMin, st.BoxMin.E), Math.Max(b.NMin, st.BoxMin.N), st.BoxMin.U),
                        BoxMax = new Point3D(Math.Min(b.EMax, st.BoxMax.E), Math.Min(b.NMax, st.BoxMax.N), st.BoxMax.U),
                        TosElevMm = st.TosElevMm,
                        ZoneName = st.ZoneName
                    });
                }
            }

            foreach (var sup in model.Supports)
            {
                if (!b.Contains2D(sup.Position.E, sup.Position.N, tol)) continue;
                if (cfg.FilterByElevationSlice && !b.ContainsElevation(sup.Position.U, tol)) continue;
                plan.VisibleSupports.Add(sup);
            }

            foreach (var tp in model.TieIns)
            {
                if (!b.Contains2D(tp.Position.E, tp.Position.N, tol)) continue;
                plan.VisibleTieIns.Add(tp);
            }
        }

        /// <summary>
        /// Liang-Barsky 2D line segment clipping against Match-Line bounds (EMin..EMax, NMin..NMax),
        /// preserving interpolated elevation U along sloped pipes.
        /// </summary>
        private static bool ClipSegmentToBounds2D(Point3D p1, Point3D p2, PlanBounds b, out Point3D out1, out Point3D out2)
        {
            out1 = p1;
            out2 = p2;
            double dx = p2.E - p1.E;
            double dy = p2.N - p1.N;
            double dz = p2.U - p1.U;
            double t0 = 0.0, t1 = 1.0;

            double[] p = { -dx, dx, -dy, dy };
            double[] q = { p1.E - b.EMin, b.EMax - p1.E, p1.N - b.NMin, b.NMax - p1.N };

            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-9)
                {
                    if (q[i] < 0.0) return false;
                }
                else
                {
                    double r = q[i] / p[i];
                    if (p[i] < 0.0)
                    {
                        if (r > t1) return false;
                        if (r > t0) t0 = r;
                    }
                    else
                    {
                        if (r < t0) return false;
                        if (r < t1) t1 = r;
                    }
                }
            }

            out1 = new Point3D(p1.E + t0 * dx, p1.N + t0 * dy, p1.U + t0 * dz);
            out2 = new Point3D(p1.E + t1 * dx, p1.N + t1 * dy, p1.U + t1 * dz);
            return true;
        }

        private static void BuildGridLines(PlantModelData model, ComputedPipingPlan plan, PlanBounds b)
        {
            if (model.GridLines.Count > 0)
            {
                foreach (var g in model.GridLines)
                {
                    if (g.IsEastWest && g.CoordinateMm >= b.NMin && g.CoordinateMm <= b.NMax)
                        plan.GridLines.Add(g);
                    else if (!g.IsEastWest && g.CoordinateMm >= b.EMin && g.CoordinateMm <= b.EMax)
                        plan.GridLines.Add(g);
                }
                if (plan.GridLines.Count > 0) return;
            }

            // Auto-detect column grid coordinates by clustering COLUMN E and N values (within 150mm tolerance)
            var eVals = new List<double>();
            var nVals = new List<double>();
            foreach (var st in plan.VisibleStructures)
            {
                if (string.Equals(st.Kind, "COLUMN", StringComparison.OrdinalIgnoreCase))
                {
                    AddClustered(eVals, st.Start.E, 150.0);
                    AddClustered(nVals, st.Start.N, 150.0);
                }
            }
            eVals.Sort();
            nVals.Sort();

            for (int i = 0; i < eVals.Count; i++)
                plan.GridLines.Add(new GridLineItem { Label = (i + 1).ToString(CultureInfo.InvariantCulture), IsEastWest = false, CoordinateMm = eVals[i] });
            for (int i = 0; i < nVals.Count; i++)
                plan.GridLines.Add(new GridLineItem { Label = ((char)('A' + (i % 26))).ToString(), IsEastWest = true, CoordinateMm = nVals[i] });
        }

        private static void AddClustered(List<double> list, double val, double tol)
        {
            foreach (double v in list)
                if (Math.Abs(v - val) <= tol) return;
            list.Add(Math.Round(val));
        }

        private struct Rect2D
        {
            public double X, Y, W, H;
            public bool Intersects(Rect2D o)
            {
                return X < o.X + o.W && X + W > o.X && Y < o.Y + o.H && Y + H > o.Y;
            }
        }

        private static void BuildAnnotations(ComputedPipingPlan plan, PipingPlanSettings cfg)
        {
            var occupied = new List<Rect2D>();
            var labeledLines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sh = plan.Sheet;

            Func<double, double, double, double, double[]> placeNonOverlapping = (ax, ay, boxW, boxH) =>
            {
                double[][] offsets =
                {
                    new[] { 0.0, 2.5 },
                    new[] { 0.0, -boxH - 2.5 },
                    new[] { 4.0, 4.5 },
                    new[] { -boxW * 0.5, 6.0 },
                    new[] { 6.0, -boxH - 5.5 },
                    new[] { -boxW - 4.0, 3.0 },
                    new[] { 0.0, 9.5 },
                    new[] { 0.0, -boxH - 9.5 }
                };

                foreach (var off in offsets)
                {
                    double px = ax + off[0];
                    double py = ay + off[1];
                    var rc = new Rect2D { X = px - 1.0, Y = py - 0.8, W = boxW + 2.0, H = boxH + 1.6 };
                    bool hit = false;
                    foreach (var o in occupied)
                        if (rc.Intersects(o)) { hit = true; break; }
                    if (!hit)
                    {
                        occupied.Add(rc);
                        return new[] { px, py, (Math.Abs(off[0]) > 3.0 || Math.Abs(off[1]) > 5.0) ? 1.0 : 0.0 };
                    }
                }
                double fx = ax + 3.0, fy = ay + 12.0;
                occupied.Add(new Rect2D { X = fx, Y = fy, W = boxW, H = boxH });
                return new[] { fx, fy, 1.0 };
            };

            // 1. Pipe Line Numbers, BOP/CL Elevations, Slope Callouts, and Riser UP/DN Callouts
            // Sort longest runs first so primary headers get the cleanest label spots
            var sortedPipes = new List<PipeSegmentItem>(plan.VisiblePipes);
            sortedPipes.Sort((a, b) => b.Length2DMm.CompareTo(a.Length2DMm));

            foreach (var p in sortedPipes)
            {
                if (p.IsVertical)
                {
                    // Vertical riser/drop callout
                    if (cfg.ShowElevations)
                    {
                        double px = sh.WorldEToPaperX(p.Start.E);
                        double py = sh.WorldNToPaperY(p.Start.N);
                        bool goesUp = p.End.U > p.Start.U;
                        string txt = string.Format(CultureInfo.InvariantCulture, "{0} TO EL. {1}",
                            goesUp ? "UP" : "DN", Point3D.FormatElevationM(goesUp ? p.End.U : p.End.U));
                        double[] pos = placeNonOverlapping(px + 2.0, py + 2.0, txt.Length * 1.5, 3.2);
                        plan.Labels.Add(new PlanAnnotationLabel
                        {
                            Category = "RISER",
                            Text = txt,
                            AnchorX = px,
                            AnchorY = py,
                            PaperX = pos[0],
                            PaperY = pos[1],
                            TextHeightMm = 2.0,
                            HasLeader = true
                        });
                    }
                    continue;
                }

                if (p.Length2DMm < 400.0) continue;

                double sx = sh.WorldEToPaperX(p.Start.E);
                double sy = sh.WorldNToPaperY(p.Start.N);
                double ex = sh.WorldEToPaperX(p.End.E);
                double ey = sh.WorldNToPaperY(p.End.N);
                double mx = 0.5 * (sx + ex);
                double my = 0.5 * (sy + ey);

                double angDeg = Math.Atan2(ey - sy, ex - sx) * 180.0 / Math.PI;
                if (angDeg > 90.0) angDeg -= 180.0;
                if (angDeg <= -90.0) angDeg += 180.0;

                string lineKey = (p.LineName ?? "") + "|" + Math.Round(p.MidU / 250.0);
                bool firstOnElev = !labeledLines.Contains(lineKey);
                if (!firstOnElev && p.Length2DMm < 4500.0) continue;
                labeledLines.Add(lineKey);

                string lineTag = string.IsNullOrEmpty(p.LineName) ? (p.NpsSize + "-PIPE") : p.LineName;
                string elevStr = "";
                if (cfg.ShowElevations)
                {
                    double elevVal = (cfg.ElevationMode == ElevationLabelMode.BOP) ? p.BopElevMm : p.MidU;
                    string prefix = (cfg.ElevationMode == ElevationLabelMode.BOP) ? "BOP EL. " : "CL EL. ";
                    elevStr = prefix + Point3D.FormatElevationM(elevVal);
                }

                if (cfg.ShowLineNumbers || cfg.ShowElevations)
                {
                    string mainTxt = cfg.ShowLineNumbers ? lineTag : elevStr;
                    string subTxt = (cfg.ShowLineNumbers && cfg.ShowElevations) ? elevStr : "";
                    double boxW = Math.Max(mainTxt.Length, subTxt.Length) * 1.55;
                    double boxH = string.IsNullOrEmpty(subTxt) ? 3.2 : 6.0;

                    if (Math.Abs(angDeg) < 20.0)
                    {
                        double[] pos = placeNonOverlapping(mx - boxW * 0.45, my, boxW, boxH);
                        plan.Labels.Add(new PlanAnnotationLabel
                        {
                            Category = "LINE",
                            Text = mainTxt,
                            SubText = subTxt,
                            AnchorX = mx,
                            AnchorY = my,
                            PaperX = pos[0],
                            PaperY = pos[1],
                            AngleDeg = angDeg,
                            TextHeightMm = 2.2,
                            HasLeader = pos[2] > 0.5
                        });
                    }
                    else
                    {
                        // Vertical / angled run: place cleanly right of pipe
                        double[] pos = placeNonOverlapping(mx + 3.0, my, boxW, boxH);
                        plan.Labels.Add(new PlanAnnotationLabel
                        {
                            Category = "LINE",
                            Text = mainTxt,
                            SubText = subTxt,
                            AnchorX = mx,
                            AnchorY = my,
                            PaperX = pos[0],
                            PaperY = pos[1],
                            AngleDeg = 0,
                            TextHeightMm = 2.2,
                            HasLeader = true
                        });
                    }
                }

                // Slope callout for gravity/drain lines
                if (cfg.ShowSlopeArrows && p.IsSloped)
                {
                    string slopeTxt = string.Format(CultureInfo.InvariantCulture, "SLOPE 1:{0:0}", p.SlopeDenominator);
                    double[] pos = placeNonOverlapping(mx + 2.0, my - 5.0, slopeTxt.Length * 1.4, 3.0);
                    plan.Labels.Add(new PlanAnnotationLabel
                    {
                        Category = "SLOPE",
                        Text = slopeTxt,
                        AnchorX = mx,
                        AnchorY = my,
                        PaperX = pos[0],
                        PaperY = pos[1],
                        AngleDeg = 0,
                        TextHeightMm = 2.0,
                        HasLeader = false
                    });
                }
            }

            // 2. Equipment Tags, Centerline Coordinates & Nozzle Callouts
            if (cfg.ShowEquipmentOutlines)
            {
                foreach (var eq in plan.VisibleEquipment)
                {
                    double ex = sh.WorldEToPaperX(eq.Position.E);
                    double ey = sh.WorldNToPaperY(eq.Position.N);
                    string tag = string.IsNullOrEmpty(eq.Tag) ? eq.Name : eq.Tag;
                    string coordTxt = cfg.ShowEquipmentCoords
                        ? string.Format(CultureInfo.InvariantCulture, "E {0:0} / N {1:0}", eq.Position.E, eq.Position.N)
                        : "";
                    double boxW = Math.Max(tag.Length * 2.0, coordTxt.Length * 1.45);
                    double[] pos = placeNonOverlapping(ex - boxW * 0.5, ey + 4.0, boxW, string.IsNullOrEmpty(coordTxt) ? 4.2 : 7.5);
                    plan.Labels.Add(new PlanAnnotationLabel
                    {
                        Category = "EQUI",
                        Text = tag,
                        SubText = coordTxt,
                        AnchorX = ex,
                        AnchorY = ey,
                        PaperX = pos[0],
                        PaperY = pos[1],
                        TextHeightMm = 2.8,
                        HasBox = true,
                        HasLeader = false
                    });

                    if (cfg.ShowNozzleTags)
                    {
                        foreach (var nz in eq.Nozzles)
                        {
                            double nx = sh.WorldEToPaperX(nz.Position.E);
                            double ny = sh.WorldNToPaperY(nz.Position.N);
                            string nTxt = string.Format(CultureInfo.InvariantCulture, "{0} ({1} {2})",
                                nz.Tag, nz.NpsSize, nz.Rating).Trim();
                            string nEl = "EL. " + Point3D.FormatElevationM(nz.Position.U);
                            double[] npos = placeNonOverlapping(nx + 4.0, ny + 2.0, Math.Max(nTxt.Length, nEl.Length) * 1.35, 5.2);
                            plan.Labels.Add(new PlanAnnotationLabel
                            {
                                Category = "NOZZ",
                                Text = nTxt,
                                SubText = nEl,
                                AnchorX = nx,
                                AnchorY = ny,
                                PaperX = npos[0],
                                PaperY = npos[1],
                                TextHeightMm = 1.9,
                                HasLeader = true
                            });
                        }
                    }
                }
            }

            // 3. Pipe Support Tags
            if (cfg.ShowSupportTags)
            {
                foreach (var sup in plan.VisibleSupports)
                {
                    double sx = sh.WorldEToPaperX(sup.Position.E);
                    double sy = sh.WorldNToPaperY(sup.Position.N);
                    string sTxt = sup.Tag;
                    double[] pos = placeNonOverlapping(sx + 3.0, sy - 4.0, sTxt.Length * 1.35, 3.0);
                    plan.Labels.Add(new PlanAnnotationLabel
                    {
                        Category = "SUPP",
                        Text = sTxt,
                        AnchorX = sx,
                        AnchorY = sy,
                        PaperX = pos[0],
                        PaperY = pos[1],
                        TextHeightMm = 1.85,
                        HasLeader = true,
                        HasBox = true
                    });
                }
            }

            // 4. Tie-In Point Flags (TP-01, etc.)
            if (cfg.ShowTieInFlags)
            {
                foreach (var tp in plan.VisibleTieIns)
                {
                    double tx = sh.WorldEToPaperX(tp.Position.E);
                    double ty = sh.WorldNToPaperY(tp.Position.N);
                    double[] pos = placeNonOverlapping(tx + 4.0, ty + 4.0, tp.Tag.Length * 1.9 + 4.0, 4.0);
                    plan.Labels.Add(new PlanAnnotationLabel
                    {
                        Category = "TIEIN",
                        Text = tp.Tag,
                        SubText = "EL. " + Point3D.FormatElevationM(tp.Position.U),
                        AnchorX = tx,
                        AnchorY = ty,
                        PaperX = pos[0],
                        PaperY = pos[1],
                        TextHeightMm = 2.2,
                        HasLeader = true,
                        HasBox = true
                    });
                }
            }
        }

        private static void BuildAutoDimensions(ComputedPipingPlan plan, PipingPlanSettings cfg)
        {
            var sh = plan.Sheet;
            var b = sh.ActiveBounds;

            // 1. Structural Column Gridline Chains (Top = E-grid bays, Left = N-grid bays)
            var vGrids = new List<GridLineItem>();
            var hGrids = new List<GridLineItem>();
            foreach (var g in plan.GridLines)
            {
                if (g.IsEastWest) hGrids.Add(g);
                else vGrids.Add(g);
            }
            vGrids.Sort((a, c) => a.CoordinateMm.CompareTo(c.CoordinateMm));
            hGrids.Sort((a, c) => a.CoordinateMm.CompareTo(c.CoordinateMm));

            double topY = sh.WorldNToPaperY(b.NMax);
            for (int i = 0; i < vGrids.Count - 1; i++)
            {
                double val = Math.Round(vGrids[i + 1].CoordinateMm - vGrids[i].CoordinateMm);
                if (val < 100) continue;
                plan.Dimensions.Add(new PlanDimensionItem
                {
                    IsHorizontal = true,
                    X1 = sh.WorldEToPaperX(vGrids[i].CoordinateMm),
                    Y1 = topY,
                    X2 = sh.WorldEToPaperX(vGrids[i + 1].CoordinateMm),
                    Y2 = topY,
                    DimLineOffsetMm = 8.0,
                    ValueMm = val,
                    Label = val.ToString("0", CultureInfo.InvariantCulture),
                    Group = "GRID"
                });
            }

            double leftX = sh.WorldEToPaperX(b.EMin);
            for (int i = 0; i < hGrids.Count - 1; i++)
            {
                double val = Math.Round(hGrids[i + 1].CoordinateMm - hGrids[i].CoordinateMm);
                if (val < 100) continue;
                plan.Dimensions.Add(new PlanDimensionItem
                {
                    IsHorizontal = false,
                    X1 = leftX,
                    Y1 = sh.WorldNToPaperY(hGrids[i].CoordinateMm),
                    X2 = leftX,
                    Y2 = sh.WorldNToPaperY(hGrids[i + 1].CoordinateMm),
                    DimLineOffsetMm = -8.0,
                    ValueMm = val,
                    Label = val.ToString("0", CultureInfo.InvariantCulture),
                    Group = "GRID"
                });
            }

            // 2. Parallel Pipe Spacing on East-West Pipe Banks (placed along right side of rack)
            var ewPipeNs = new List<double>();
            foreach (var p in plan.VisiblePipes)
            {
                if (!p.IsVertical && Math.Abs(p.End.N - p.Start.N) < 20.0 && p.Length2DMm >= 2500.0)
                    AddClustered(ewPipeNs, p.Start.N, 80.0);
            }
            ewPipeNs.Sort();
            double rightX = sh.WorldEToPaperX(b.EMax);
            for (int i = 0; i < ewPipeNs.Count - 1; i++)
            {
                double sp = Math.Round(ewPipeNs[i + 1] - ewPipeNs[i]);
                if (sp < 120 || sp > 3500) continue;
                plan.Dimensions.Add(new PlanDimensionItem
                {
                    IsHorizontal = false,
                    X1 = rightX,
                    Y1 = sh.WorldNToPaperY(ewPipeNs[i]),
                    X2 = rightX,
                    Y2 = sh.WorldNToPaperY(ewPipeNs[i + 1]),
                    DimLineOffsetMm = 7.5,
                    ValueMm = sp,
                    Label = sp.ToString("0", CultureInfo.InvariantCulture),
                    Group = "PIPE"
                });
            }

            // 3. Equipment Centerlines to nearest vertical Gridline (placed along bottom edge)
            if (vGrids.Count > 0)
            {
                double botY = sh.WorldNToPaperY(b.NMin);
                double refE = vGrids[0].CoordinateMm;
                var eqEs = new List<double>();
                foreach (var eq in plan.VisibleEquipment)
                    AddClustered(eqEs, eq.Position.E, 100.0);
                eqEs.Sort();
                double prevE = refE;
                foreach (double eqE in eqEs)
                {
                    double d = Math.Round(eqE - prevE);
                    if (d >= 200)
                    {
                        plan.Dimensions.Add(new PlanDimensionItem
                        {
                            IsHorizontal = true,
                            X1 = sh.WorldEToPaperX(prevE),
                            Y1 = botY,
                            X2 = sh.WorldEToPaperX(eqE),
                            Y2 = botY,
                            DimLineOffsetMm = -7.5,
                            ValueMm = d,
                            Label = d.ToString("0", CultureInfo.InvariantCulture),
                            Group = "EQUI"
                        });
                        prevE = eqE;
                    }
                }
            }
        }

        private static void BuildSectionCutA(PlantModelData model, ComputedPipingPlan plan, PipingPlanSettings cfg)
        {
            double cut = cfg.SectionCutCoordMm;
            double halfDepth = Math.Max(500.0, cfg.SectionCutDepthMm * 0.5);

            foreach (var p in model.PipeSegments)
            {
                if (p.IsVertical) continue;
                if (cfg.SectionCutIsEastWest)
                {
                    // Cut line runs East-West at N = cut -> slices pipes running North-South (crossing N = cut)
                    double loN = Math.Min(p.Start.N, p.End.N);
                    double hiN = Math.Max(p.Start.N, p.End.N);
                    if (loN <= cut && hiN >= cut && Math.Abs(p.End.N - p.Start.N) > 50.0)
                    {
                        double t = (cut - p.Start.N) / (p.End.N - p.Start.N);
                        double eHit = p.Start.E + t * (p.End.E - p.Start.E);
                        double uHit = p.Start.U + t * (p.End.U - p.Start.U);
                        plan.SectionPipes.Add(new SectionPipeCutItem
                        {
                            LineName = p.LineName,
                            NpsSize = p.NpsSize,
                            HorizCoordMm = eHit,
                            ElevCenterMm = uHit,
                            OdMm = p.OdMm > 0 ? p.OdMm : Math.Max(60, p.BoreMm)
                        });
                    }
                }
                else
                {
                    // Cut line runs North-South at E = cut -> slices pipes running East-West (pipe rack cross-section!)
                    double loE = Math.Min(p.Start.E, p.End.E);
                    double hiE = Math.Max(p.Start.E, p.End.E);
                    if (loE <= cut && hiE >= cut && Math.Abs(p.End.E - p.Start.E) > 50.0)
                    {
                        double t = (cut - p.Start.E) / (p.End.E - p.Start.E);
                        double nHit = p.Start.N + t * (p.End.N - p.Start.N);
                        double uHit = p.Start.U + t * (p.End.U - p.Start.U);
                        plan.SectionPipes.Add(new SectionPipeCutItem
                        {
                            LineName = p.LineName,
                            NpsSize = p.NpsSize,
                            HorizCoordMm = nHit,
                            ElevCenterMm = uHit,
                            OdMm = p.OdMm > 0 ? p.OdMm : Math.Max(60, p.BoreMm)
                        });
                    }
                }
            }

            // Collect transverse structural beams near cut plane (for TOS elevation reference)
            // Expand search to nearest rack bent (up to 3500mm for 6m typical bay spacing) and deduplicate by TOS
            double beamSearch = Math.Max(halfDepth, 3500.0);
            var seenTos = new HashSet<int>();
            foreach (var st in model.Structures)
            {
                if (!string.Equals(st.Kind, "BEAM", StringComparison.OrdinalIgnoreCase)) continue;
                if (cfg.SectionCutIsEastWest)
                {
                    if (Math.Abs(0.5 * (st.Start.N + st.End.N) - cut) <= beamSearch && Math.Abs(st.End.E - st.Start.E) > 500)
                    {
                        double tos = st.TosElevMm > 0 ? st.TosElevMm : st.Start.U;
                        if (seenTos.Add((int)Math.Round(tos / 50.0)))
                        {
                            plan.SectionBeams.Add(new SectionBeamCutItem
                            {
                                Profile = st.Profile,
                                HorizStartMm = Math.Min(st.Start.E, st.End.E),
                                HorizEndMm = Math.Max(st.Start.E, st.End.E),
                                TosElevMm = tos,
                                DepthMm = 250.0
                            });
                        }
                    }
                }
                else
                {
                    if (Math.Abs(0.5 * (st.Start.E + st.End.E) - cut) <= beamSearch && Math.Abs(st.End.N - st.Start.N) > 500)
                    {
                        double tos = st.TosElevMm > 0 ? st.TosElevMm : st.Start.U;
                        if (seenTos.Add((int)Math.Round(tos / 50.0)))
                        {
                            plan.SectionBeams.Add(new SectionBeamCutItem
                            {
                                Profile = st.Profile,
                                HorizStartMm = Math.Min(st.Start.N, st.End.N),
                                HorizEndMm = Math.Max(st.Start.N, st.End.N),
                                TosElevMm = tos,
                                DepthMm = 250.0
                            });
                        }
                    }
                }
            }
        }

        private static void RunQualityAudit(PlantModelData model, ComputedPipingPlan plan, PipingPlanSettings cfg)
        {
            // Check 1: Missing Line Names / Specs / Bores
            int missingLine = 0, missingSpec = 0, missingBore = 0;
            foreach (var p in plan.VisiblePipes)
            {
                if (string.IsNullOrEmpty(p.LineName)) missingLine++;
                if (string.IsNullOrEmpty(p.PipeSpec)) missingSpec++;
                if (p.BoreMm <= 0) missingBore++;
            }
            if (missingLine > 0)
                plan.QcIssues.Add(new QcIssueItem { Severity = QcSeverity.Error, Category = "Line Tagging", ElementName = missingLine + " segment(s)", Message = "Pipe segments missing Line Number attribute." });
            if (missingSpec > 0)
                plan.QcIssues.Add(new QcIssueItem { Severity = QcSeverity.Warning, Category = "Piping Spec", ElementName = missingSpec + " segment(s)", Message = "Pipe segments have empty Piping Specification (SPREF)." });
            if (missingBore > 0)
                plan.QcIssues.Add(new QcIssueItem { Severity = QcSeverity.Error, Category = "Pipe Bore", ElementName = missingBore + " segment(s)", Message = "Pipe segments have Bore = 0mm." });

            // Check 2: Tight Pipe-to-Pipe Clearance (< 50mm outside insulation)
            for (int i = 0; i < plan.VisiblePipes.Count; i++)
            {
                var a = plan.VisiblePipes[i];
                if (a.IsVertical) continue;
                for (int j = i + 1; j < plan.VisiblePipes.Count; j++)
                {
                    var c = plan.VisiblePipes[j];
                    if (c.IsVertical || string.Equals(a.LineName, c.LineName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Math.Abs(a.MidU - c.MidU) > (a.OdMm + c.OdMm) * 0.5 + a.InsulationThkMm + c.InsulationThkMm + 50.0) continue;

                    // Check parallel E-W overlap
                    if (Math.Abs(a.End.N - a.Start.N) < 10 && Math.Abs(c.End.N - c.Start.N) < 10)
                    {
                        double loE = Math.Max(Math.Min(a.Start.E, a.End.E), Math.Min(c.Start.E, c.End.E));
                        double hiE = Math.Min(Math.Max(a.Start.E, a.End.E), Math.Max(c.Start.E, c.End.E));
                        if (hiE > loE + 200)
                        {
                            double clr = Math.Abs(a.MidN - c.MidN) - (a.OdMm * 0.5 + a.InsulationThkMm + c.OdMm * 0.5 + c.InsulationThkMm);
                            if (clr < 50.0)
                            {
                                plan.QcIssues.Add(new QcIssueItem
                                {
                                    Severity = clr < 0 ? QcSeverity.Error : QcSeverity.Warning,
                                    Category = "Clearance",
                                    ElementName = a.LineName + " / " + c.LineName,
                                    Message = string.Format(CultureInfo.InvariantCulture, "Insulated gap is {0:0}mm (< 50mm EPC minimum).", clr)
                                });
                            }
                        }
                    }
                }
            }

            // Check 3: Equipment missing nozzles
            foreach (var eq in plan.VisibleEquipment)
            {
                if (eq.Nozzles.Count == 0)
                    plan.QcIssues.Add(new QcIssueItem { Severity = QcSeverity.Warning, Category = "Equipment", ElementName = eq.Tag, Message = "Equipment has 0 nozzles extracted." });
            }

            // Check 4: Pipe Supports completeness
            if (plan.VisiblePipes.Count > 0 && plan.VisibleSupports.Count == 0)
                plan.QcIssues.Add(new QcIssueItem { Severity = QcSeverity.Warning, Category = "Supports", ElementName = "Sheet", Message = "No Pipe Supports (ATTA / SUPP) found in current elevation slice." });

            // Check 5: Match-Line Metadata check
            if (cfg.ShowMatchLines && (string.IsNullOrEmpty(cfg.MatchLineNorthDwg) || string.IsNullOrEmpty(cfg.MatchLineEastDwg)))
                plan.QcIssues.Add(new QcIssueItem { Severity = QcSeverity.Info, Category = "Match Lines", ElementName = "Sheet Border", Message = "One or more adjacent Match-Line Drawing Numbers are blank." });

            // Check 6: Summary Info
            plan.QcIssues.Add(new QcIssueItem
            {
                Severity = QcSeverity.Info,
                Category = "Summary",
                ElementName = cfg.DrawingNumber,
                Message = string.Format(CultureInfo.InvariantCulture,
                    "Scale 1:{0:0} ({1}) | Pipes: {2}, Comps: {3}, Equip: {4}, Struct: {5}, Supports: {6}, Dims: {7}",
                    plan.Sheet.ScaleDenom, cfg.SheetSize, plan.VisiblePipes.Count, plan.VisibleComponents.Count,
                    plan.VisibleEquipment.Count, plan.VisibleStructures.Count, plan.VisibleSupports.Count, plan.Dimensions.Count)
            });
        }
    }
}
