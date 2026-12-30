using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using PipingIso.Core.PipingPlan;

namespace PipingIso.Revit
{
    public sealed class RevitIfcScanSummary
    {
        public List<IfcPipeRunDescriptor> Runs { get; } = new List<IfcPipeRunDescriptor>();
        public int DistinctLineCount { get; set; }
        public int LinkedIfcElementCount { get; set; }
        public int LocalIfcOrPipeCount { get; set; }
        public int RevitLinkCount { get; set; }
        public double MinXMm { get; set; }
        public double MaxXMm { get; set; }
        public double MinYMm { get; set; }
        public double MaxYMm { get; set; }
        public double MinZMm { get; set; }
        public double MaxZMm { get; set; }
        public double DetectedPdmsDatumOffsetMm { get; set; }
        public double DominantRackAngleDeg { get; set; }
        // Host Revit Shared Coordinates (UTM at Revit Internal Origin)
        public double HostOriginUtmEMm { get; set; }
        public double HostOriginUtmNMm { get; set; }
        public double HostOriginUtmElMm { get; set; }
        public double HostTrueNorthDeg { get; set; }
        public bool HostHasUtmSharedCoords => Math.Abs(HostOriginUtmEMm) > 1000.0 || Math.Abs(HostOriginUtmNMm) > 1000.0;
    }

    public sealed class RevitIfcPipingPlanBuildReport
    {
        public List<string> CreatedPlanViewNames { get; } = new List<string>();
        public List<string> CreatedSectionViewNames { get; } = new List<string>();
        public int TotalPlanTagsPlaced { get; set; }
        public int TotalSectionTagsPlaced { get; set; }
        public View FirstCreatedPlanView { get; set; }
    }

    /// <summary>
    /// Full Revit 2024–2027 Execution Engine for IFC Piping Plans, Automatic Elevation Levels,
    /// Collision-Free Non-Overlapping Pipe Tagging, and Automatic Cross-Sections (ViewSection).
    /// Supports Open IFC, Import IFC (DirectShape / GenericModel), Link IFC (RevitLinkInstance), AND native Revit Pipes.
    /// </summary>
    public static class RevitIfcPipingPlanEngine
    {
        private const double MmPerFt = 304.8;
        private const string PlanTagNoteTypeName = "PipingTools IFC Plan Tag - Boxed";
        private const string PlanTagPlainTypeName = "PipingTools IFC Plan Tag - Clean";

        public static RevitIfcScanSummary ScanDocumentForIfcAndNativePipes(Document doc)
        {
            var summary = new RevitIfcScanSummary();
            if (doc == null) return summary;

            var geomOpts = new Options
            {
                ComputeReferences = false,
                DetailLevel = ViewDetailLevel.Medium,
                IncludeNonVisibleObjects = false
            };

            // 0. Read Host Revit Project Shared Coordinates (UTM / Survey Point at Internal Origin)
            try
            {
                ProjectLocation loc = doc.ActiveProjectLocation;
                if (loc != null)
                {
                    ProjectPosition p0 = loc.GetProjectPosition(XYZ.Zero);
                    summary.HostOriginUtmEMm = p0.EastWest * MmPerFt;
                    summary.HostOriginUtmNMm = p0.NorthSouth * MmPerFt;
                    summary.HostOriginUtmElMm = p0.Elevation * MmPerFt;
                    summary.HostTrueNorthDeg = p0.Angle * 180.0 / Math.PI;
                }
            }
            catch { }

            // 1. Scan Active Document elements (Open IFC, Import IFC DirectShapes, and native Revit Pipes/Valves/Equipment)
            ScanSingleDocument(doc, Transform.Identity, false, "(Active Model)", geomOpts, summary);

            // 2. Scan all loaded RevitLinkInstances (e.g., Link IFC!)
            foreach (RevitLinkInstance linkInst in new FilteredElementCollector(doc)
                .OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
            {
                summary.RevitLinkCount++;
                Document linkDoc = null;
                try { linkDoc = linkInst.GetLinkDocument(); } catch { }
                if (linkDoc == null) continue;

                Transform linkXf = Transform.Identity;
                try { linkXf = linkInst.GetTotalTransform(); } catch { }
                ScanSingleDocument(linkDoc, linkXf, true, linkInst.Name ?? "Linked IFC", geomOpts, summary);
            }

            if (summary.Runs.Count > 0)
            {
                summary.DistinctLineCount = summary.Runs
                    .Where(r => r.ComponentCategory != "SUPPORT" && !string.IsNullOrWhiteSpace(r.LineName))
                    .Select(r => r.LineName.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

                summary.MinXMm = summary.Runs.Min(r => Math.Min(r.StartMm.X, r.EndMm.X));
                summary.MaxXMm = summary.Runs.Max(r => Math.Max(r.StartMm.X, r.EndMm.X));
                summary.MinYMm = summary.Runs.Min(r => Math.Min(r.StartMm.Y, r.EndMm.Y));
                summary.MaxYMm = summary.Runs.Max(r => Math.Max(r.StartMm.Y, r.EndMm.Y));
                summary.MinZMm = summary.Runs.Min(r => Math.Min(r.StartMm.Z, r.EndMm.Z) - 0.5 * r.OuterDiameterMm);
                summary.MaxZMm = summary.Runs.Max(r => Math.Max(r.StartMm.Z, r.EndMm.Z) + 0.5 * r.OuterDiameterMm);

                var datumSample = summary.Runs.FirstOrDefault(r => r.PdmsOriginShiftElMm.HasValue);
                if (datumSample != null)
                {
                    double revitBase = datumSample.RevitTargetBaseElMm ?? 0.0;
                    summary.DetectedPdmsDatumOffsetMm = datumSample.PdmsOriginShiftElMm.Value - revitBase;
                }

                RevitIfcPipingPlanAlgorithm.ComputeAutoSectionSpecs(
                    summary.Runs,
                    new IfcPipingPlanOptions { SectionMode = IfcAutoSectionMode.PerpendicularToPipeRack, AutoSectionCount = 1 },
                    out double rackAng);
                summary.DominantRackAngleDeg = rackAng;
            }

            return summary;
        }

        private static void ScanSingleDocument(
            Document srcDoc,
            Transform toHostTransform,
            bool isFromLink,
            string sourceLabel,
            Options geomOpts,
            RevitIfcScanSummary summary)
        {
            var catIds = new List<BuiltInCategory>
            {
                BuiltInCategory.OST_PipeCurves,
                BuiltInCategory.OST_PipeFitting,
                BuiltInCategory.OST_PipeAccessory,
                BuiltInCategory.OST_MechanicalEquipment,
                BuiltInCategory.OST_GenericModel,
                BuiltInCategory.OST_PlumbingFixtures,
                BuiltInCategory.OST_SpecialityEquipment
            };

            var multiCat = new ElementMulticategoryFilter(catIds);
            var elems = new FilteredElementCollector(srcDoc)
                .WherePasses(multiCat)
                .WhereElementIsNotElementType()
                .ToElements();

            foreach (Element el in elems)
            {
                if (el == null) continue;
                try
                {
                    var desc = TryBuildDescriptorFromRevitElement(el, toHostTransform, isFromLink, sourceLabel, geomOpts);
                    if (desc == null) continue;

                    summary.Runs.Add(desc);
                    if (isFromLink) summary.LinkedIfcElementCount++;
                    else summary.LocalIfcOrPipeCount++;
                }
                catch
                {
                    // Skip any malformed IFC geometry element cleanly without interrupting scan
                }
            }
        }

        private static IfcPipeRunDescriptor TryBuildDescriptorFromRevitElement(
            Element el,
            Transform xf,
            bool isFromLink,
            string sourceLabel,
            Options geomOpts)
        {
            // Skip our own Revit VFR Pipe Support families unless explicitly needed
            string famOrName = el.Name ?? "";
            string catName = el.Category != null ? (el.Category.Name ?? "") : "";

            // Read rich IFC / PDMS / Native parameters
            string psetLine = ReadParamString(el, "PDMS_LineNumber", "Line Number", "LineNumber", "IfcSystem", "System Name");
            string psetClass = ReadParamString(el, "LineClass", "PipeSpec_PSPEC", "Piping_Spec", "Pipe Spec", "Line Class");
            string psetComp = ReadParamString(el, "ComponentType", "IfcExportAs", "IFC Type");
            string ifcDesc = ReadParamString(el, "IfcDescription", "Description", "Comments", "ALL_MODEL_INSTANCE_COMMENTS");
            string ifcTag = ReadParamString(el, "IfcTag", "Tag", "Mark", "ALL_MODEL_MARK");
            string ifcName = ReadParamString(el, "IfcName", "Name");
            if (string.IsNullOrEmpty(ifcName)) ifcName = famOrName;

            // For GenericModel elements, ensure it actually looks like an IFC pipe / piping element (has IFC/PDMS tag or cylindrical geometry)
            bool isNativePipe = (el is Pipe);
            bool isDirectShape = (el is DirectShape);
            bool isGeneric = el.Category != null && el.Category.Id.Value == (long)BuiltInCategory.OST_GenericModel;

            double? pdmsShiftEl = ReadParamDouble(el, "PDMS_OriginShift_EL_mm");
            double? revitBaseEl = ReadParamDouble(el, "Revit_TargetBase_EL_mm");

            XYZ p0World = null, p1World = null;
            double odMm = 0.0;
            bool hasCylinder = false;

            if (isNativePipe)
            {
                Pipe pipe = (Pipe)el;
                if (pipe.Location is LocationCurve lc && lc.Curve != null)
                {
                    p0World = xf.OfPoint(lc.Curve.GetEndPoint(0));
                    p1World = xf.OfPoint(lc.Curve.GetEndPoint(1));
                }
                Parameter odParam = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER);
                if (odParam != null && odParam.HasValue)
                    odMm = odParam.AsDouble() * MmPerFt;
                if (string.IsNullOrEmpty(psetLine))
                {
                    Parameter sysParam = pipe.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM);
                    if (sysParam != null && sysParam.HasValue)
                        psetLine = sysParam.AsString();
                }
                hasCylinder = true;
            }
            else
            {
                // Extract true axis & diameter from cylindrical faces inside IFC DirectShape / FamilyInstance Solid geometry
                if (TryExtractMainCylinderFromGeometry(el, geomOpts, xf, out XYZ c0, out XYZ c1, out double cylDiaMm))
                {
                    p0World = c0;
                    p1World = c1;
                    odMm = cylDiaMm;
                    hasCylinder = true;
                }
                else
                {
                    BoundingBoxXYZ bb = null;
                    try { bb = el.get_BoundingBox(null); } catch { }
                    if (bb == null) return null;

                    XYZ bMin = xf.OfPoint(bb.Min);
                    XYZ bMax = xf.OfPoint(bb.Max);
                    XYZ lo = new XYZ(Math.Min(bMin.X, bMax.X), Math.Min(bMin.Y, bMax.Y), Math.Min(bMin.Z, bMax.Z));
                    XYZ hi = new XYZ(Math.Max(bMin.X, bMax.X), Math.Max(bMin.Y, bMax.Y), Math.Max(bMin.Z, bMax.Z));
                    XYZ d = hi - lo;

                    // Ignore giant site/building/level containers or zero-size artifacts
                    if (d.GetLength() < 0.05 || (d.X > 600 && d.Y > 600)) return null;

                    // For GenericModel without IFC/PDMS metadata and without a cylinder, skip unrelated architectural boxes
                    bool hasPipingMeta = !string.IsNullOrEmpty(psetLine) || !string.IsNullOrEmpty(psetClass) ||
                                         !string.IsNullOrEmpty(psetComp) ||
                                         ifcDesc.IndexOf("Line:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         ifcName.IndexOf("TUBE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         ifcName.IndexOf("PIPE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         ifcName.IndexOf("VALV", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         ifcName.IndexOf("ELBO", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isGeneric && !isDirectShape && !hasPipingMeta)
                        return null;
                    if (isGeneric && isDirectShape && !hasPipingMeta && !hasCylinder)
                        return null;

                    XYZ mid = 0.5 * (lo + hi);
                    if (d.X >= d.Y && d.X >= d.Z)
                    {
                        p0World = new XYZ(lo.X, mid.Y, mid.Z);
                        p1World = new XYZ(hi.X, mid.Y, mid.Z);
                        odMm = Math.Min(d.Y, d.Z) * MmPerFt;
                    }
                    else if (d.Y >= d.X && d.Y >= d.Z)
                    {
                        p0World = new XYZ(mid.X, lo.Y, mid.Z);
                        p1World = new XYZ(mid.X, hi.Y, mid.Z);
                        odMm = Math.Min(d.X, d.Z) * MmPerFt;
                    }
                    else
                    {
                        p0World = new XYZ(mid.X, mid.Y, lo.Z);
                        p1World = new XYZ(mid.X, mid.Y, hi.Z);
                        odMm = Math.Min(d.X, d.Y) * MmPerFt;
                    }
                }
            }

            if (p0World == null || p1World == null) return null;

            RevitIfcPipingPlanAlgorithm.ParseIfcElementMetadata(
                ifcName, ifcDesc, ifcTag, psetLine, psetClass, psetComp, catName, odMm,
                out string lineName, out string lineClass, out string compCat, out string npsText, out double resolvedOd);

            if (string.IsNullOrEmpty(lineName) && isNativePipe)
                lineName = "PIPE-" + el.Id.Value;

            if (string.IsNullOrEmpty(lineName) && !hasCylinder && compCat == "TUBE")
                return null;

            return new IfcPipeRunDescriptor
            {
                ElementIdValue = el.Id.Value,
                IsFromLink = isFromLink,
                SourceName = sourceLabel,
                LineName = string.IsNullOrEmpty(lineName) ? (ifcName ?? ("EL-" + el.Id.Value)) : lineName,
                LineClass = lineClass,
                ComponentCategory = compCat,
                NominalSizeText = npsText,
                OuterDiameterMm = resolvedOd > 5.0 ? resolvedOd : 114.3,
                StartMm = new IfcVec3Mm(p0World.X * MmPerFt, p0World.Y * MmPerFt, p0World.Z * MmPerFt),
                EndMm = new IfcVec3Mm(p1World.X * MmPerFt, p1World.Y * MmPerFt, p1World.Z * MmPerFt),
                PdmsOriginShiftElMm = pdmsShiftEl,
                RevitTargetBaseElMm = revitBaseEl
            };
        }

        private static bool TryExtractMainCylinderFromGeometry(
            Element el,
            Options geomOpts,
            Transform hostXf,
            out XYZ startPt,
            out XYZ endPt,
            out double outerDiaMm)
        {
            startPt = null;
            endPt = null;
            outerDiaMm = 0.0;

            GeometryElement ge = null;
            try { ge = el.get_Geometry(geomOpts); } catch { }
            if (ge == null) return false;

            double bestScore = -1.0;
            ScanGeometryForCylinders(ge, hostXf, ref bestScore, ref startPt, ref endPt, ref outerDiaMm);
            return startPt != null && endPt != null && outerDiaMm > 10.0;
        }

        private static void ScanGeometryForCylinders(
            GeometryElement ge,
            Transform xf,
            ref double bestScore,
            ref XYZ bestP0,
            ref XYZ bestP1,
            ref double bestDiaMm)
        {
            foreach (GeometryObject obj in ge)
            {
                if (obj is GeometryInstance gi)
                {
                    GeometryElement sym = null;
                    try { sym = gi.GetInstanceGeometry(); } catch { }
                    if (sym != null)
                        ScanGeometryForCylinders(sym, xf, ref bestScore, ref bestP0, ref bestP1, ref bestDiaMm);
                }
                else if (obj is Solid solid)
                {
                    FaceArray faces = null;
                    try { faces = solid.Faces; } catch { }
                    if (faces == null || faces.IsEmpty) continue;

                    foreach (Face f in faces)
                    {
                        if (f is CylindricalFace cf)
                        {
                            try
                            {
                                double radFt = cf.get_Radius(0).GetLength();
                                if (radFt < 0.02 || radFt > 4.0) continue; // 12mm .. 2400mm OD

                                XYZ axis = xf.OfVector(cf.Axis).Normalize();
                                XYZ origin = xf.OfPoint(cf.Origin);

                                // Project all edge tessellation points of this cylindrical face onto its axis
                                double minT = double.MaxValue, maxT = double.MinValue;
                                foreach (EdgeArray loop in cf.EdgeLoops)
                                {
                                    foreach (Edge edge in loop)
                                    {
                                        IList<XYZ> pts = null;
                                        try { pts = edge.Tessellate(); } catch { }
                                        if (pts == null) continue;
                                        foreach (XYZ pt in pts)
                                        {
                                            XYZ wp = xf.OfPoint(pt);
                                            double t = (wp - origin).DotProduct(axis);
                                            if (t < minT) minT = t;
                                            if (t > maxT) maxT = t;
                                        }
                                    }
                                }

                                if (maxT > minT + 0.05)
                                {
                                    double lenFt = maxT - minT;
                                    double score = lenFt * radFt;
                                    if (score > bestScore)
                                    {
                                        bestScore = score;
                                        bestP0 = origin + axis * minT;
                                        bestP1 = origin + axis * maxT;
                                        bestDiaMm = 2.0 * radFt * MmPerFt;
                                    }
                                }
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Full 1-Click Piping Plan Deliverable Generator in Revit:
        /// 1. Creates/reuses Levels &amp; FloorPlan Piping Plans for each user-defined Elevation
        /// 2. Places non-overlapping collision-free pipe/valve/equipment tags on every Piping Plan
        /// 3. Automatically computes &amp; creates Cross-Section Views (ViewSection) across the pipe rack
        /// 4. Auto-tags all pipes cut inside every generated Section View
        /// All wrapped inside ONE clean Revit Transaction (full Ctrl+Z Undo support!).
        /// </summary>
        public static RevitIfcPipingPlanBuildReport BuildPipingPlansTagsAndSections(
            UIDocument uidoc,
            IList<IfcPipeRunDescriptor> runs,
            IfcPipingPlanOptions opts,
            out string statusMessage)
        {
            var report = new RevitIfcPipingPlanBuildReport();
            statusMessage = "";
            if (uidoc == null || uidoc.Document == null)
            {
                statusMessage = "هیچ سند فعالی در Revit باز نیست.";
                return report;
            }
            if (runs == null || runs.Count == 0)
            {
                statusMessage = "هیچ لوله یا المان IFC در مدل یافت نشد. ابتدا فایل IFC را در Revit باز یا لینک کنید.";
                return report;
            }

            Document doc = uidoc.Document;
            opts = opts ?? new IfcPipingPlanOptions();
            if (opts.ElevationPlans == null || opts.ElevationPlans.Count == 0)
                opts.ElevationPlans = RevitIfcPipingPlanAlgorithm.DetectElevationTiersMm(runs);

            ViewFamilyType floorPlanType = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(v => v.ViewFamily == ViewFamily.FloorPlan);

            ViewFamilyType sectionType = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(v => v.ViewFamily == ViewFamily.Section);

            if (floorPlanType == null)
            {
                statusMessage = "نوع نمای FloorPlan در این پروژه Revit یافت نشد.";
                return report;
            }

            double minX = runs.Min(r => Math.Min(r.StartMm.X, r.EndMm.X)) - opts.PlanCropMarginMm;
            double maxX = runs.Max(r => Math.Max(r.StartMm.X, r.EndMm.X)) + opts.PlanCropMarginMm;
            double minY = runs.Min(r => Math.Min(r.StartMm.Y, r.EndMm.Y)) - opts.PlanCropMarginMm;
            double maxY = runs.Max(r => Math.Max(r.StartMm.Y, r.EndMm.Y)) + opts.PlanCropMarginMm;

            using (var tx = new Transaction(doc, "PipingTools: IFC Piping Plan, Auto-Tags & Sections"))
            {
                tx.Start();

                ElementId noteTypeId = EnsurePlanTagTextNoteType(doc, opts.TagTextHeightMm, opts.BoxedTags);

                // 1. Create Elevation Levels + Piping Plan Views + Collision-Free Auto-Tags
                foreach (var elSpec in opts.ElevationPlans)
                {
                    Level lvl = FindOrCreateLevel(doc, elSpec.ElevationMm, elSpec.LevelName);
                    ViewPlan plan = ViewPlan.Create(doc, floorPlanType.Id, lvl.Id);
                    if (plan == null) continue;

                    plan.Name = MakeUniqueViewName(doc, elSpec.LevelName);
                    plan.Scale = Math.Max(10, opts.ViewScale);
                    try { plan.DetailLevel = ViewDetailLevel.Fine; } catch { }
                    try { plan.DisplayStyle = DisplayStyle.HLR; } catch { }

                    // Configure Plan View Range cleanly to cover this elevation slice
                    try
                    {
                        PlanViewRange vr = plan.GetViewRange();
                        vr.SetLevelId(PlanViewPlane.TopClipPlane, lvl.Id);
                        vr.SetOffset(PlanViewPlane.TopClipPlane, elSpec.TopOffsetMm / MmPerFt);
                        vr.SetLevelId(PlanViewPlane.CutPlane, lvl.Id);
                        vr.SetOffset(PlanViewPlane.CutPlane, Math.Min(elSpec.TopOffsetMm - 50.0, elSpec.CutOffsetMm) / MmPerFt);
                        vr.SetLevelId(PlanViewPlane.BottomClipPlane, lvl.Id);
                        vr.SetOffset(PlanViewPlane.BottomClipPlane, elSpec.BottomOffsetMm / MmPerFt);
                        vr.SetLevelId(PlanViewPlane.ViewDepthPlane, lvl.Id);
                        vr.SetOffset(PlanViewPlane.ViewDepthPlane, (elSpec.BottomOffsetMm - 300.0) / MmPerFt);
                        plan.SetViewRange(vr);
                    }
                    catch { }

                    // Frame CropBox tightly around piping model
                    try
                    {
                        plan.CropBoxActive = true;
                        plan.CropBoxVisible = true;
                        BoundingBoxXYZ cb = plan.CropBox;
                        cb.Min = new XYZ(minX / MmPerFt, minY / MmPerFt, cb.Min.Z);
                        cb.Max = new XYZ(maxX / MmPerFt, maxY / MmPerFt, cb.Max.Z);
                        plan.CropBox = cb;
                    }
                    catch { }

                    // Compute & place collision-free tags for all pipes in this elevation slice
                    double sliceMinZ = elSpec.ElevationMm + elSpec.BottomOffsetMm;
                    double sliceMaxZ = elSpec.ElevationMm + elSpec.TopOffsetMm;
                    var tags = RevitIfcPipingPlanAlgorithm.ComputePlanTagLayout(runs, sliceMinZ, sliceMaxZ, opts);

                    int placedInPlan = PlaceTextNoteTagsInView(doc, plan, tags, noteTypeId, true);
                    report.TotalPlanTagsPlaced += placedInPlan;
                    report.CreatedPlanViewNames.Add(plan.Name);
                    if (report.FirstCreatedPlanView == null)
                        report.FirstCreatedPlanView = plan;
                }

                // 2. Automatically generate Pipe-Rack Cross-Sections (ViewSection) + Auto-Tag inside each Section
                if (sectionType != null && opts.SectionMode != IfcAutoSectionMode.None)
                {
                    var secSpecs = RevitIfcPipingPlanAlgorithm.ComputeAutoSectionSpecs(runs, opts, out _);
                    foreach (var spec in secSpecs)
                    {
                        ViewSection secView = CreateRevitSectionView(doc, sectionType.Id, spec, opts.ViewScale);
                        if (secView == null) continue;

                        report.CreatedSectionViewNames.Add(secView.Name);

                        if (opts.AutoTagInsideSections)
                        {
                            var secTags = RevitIfcPipingPlanAlgorithm.ComputeSectionTagLayout(runs, spec, opts);
                            report.TotalSectionTagsPlaced += PlaceTextNoteTagsInView(doc, secView, secTags, noteTypeId, false);
                        }
                    }
                }

                tx.Commit();
            }

            if (report.FirstCreatedPlanView != null)
            {
                try { uidoc.ActiveView = report.FirstCreatedPlanView; } catch { }
            }

            statusMessage = string.Format(
                "مدارک Piping Plan در Revit با موفقیت تولید شد (قابل بازگشت با Ctrl+Z):\r\n" +
                "• تعداد پلان‌های الویشن ساخته‌شده: {0} ({1})\r\n" +
                "• تعداد تگ‌های بدون تداخل در پلان‌ها: {2} تگ\r\n" +
                "• تعداد سکشن‌های خودکار ساخته‌شده: {3} ({4})\r\n" +
                "• تعداد تگ‌های داخل سکشن‌ها: {5} تگ",
                report.CreatedPlanViewNames.Count,
                report.CreatedPlanViewNames.Count > 0 ? string.Join(", ", report.CreatedPlanViewNames) : "-",
                report.TotalPlanTagsPlaced,
                report.CreatedSectionViewNames.Count,
                report.CreatedSectionViewNames.Count > 0 ? string.Join(", ", report.CreatedSectionViewNames) : "-",
                report.TotalSectionTagsPlaced);

            return report;
        }

        /// <summary>
        /// Auto-tags all IFC and native pipes visible in the user's currently active Plan or Section View.
        /// </summary>
        public static int AutoTagActiveView(
            UIDocument uidoc,
            IList<IfcPipeRunDescriptor> runs,
            IfcPipingPlanOptions opts,
            out string statusMessage)
        {
            statusMessage = "";
            if (uidoc == null || uidoc.Document == null || uidoc.ActiveView == null)
            {
                statusMessage = "لطفاً یک نمای Plan یا Section را فعال کنید.";
                return 0;
            }

            Document doc = uidoc.Document;
            View activeView = uidoc.ActiveView;
            opts = opts ?? new IfcPipingPlanOptions();
            opts.ViewScale = Math.Max(10, activeView.Scale);

            int placed = 0;
            using (var tx = new Transaction(doc, "PipingTools: Auto-Tag IFC Pipes in Active View"))
            {
                tx.Start();
                ElementId noteTypeId = EnsurePlanTagTextNoteType(doc, opts.TagTextHeightMm, opts.BoxedTags);

                // Remove previous PipingTools IFC tags in this view so re-running stays spotless
                var staleIds = new FilteredElementCollector(doc, activeView.Id)
                    .OfClass(typeof(TextNote))
                    .Cast<TextNote>()
                    .Where(t => t.TextNoteType != null &&
                                (string.Equals(t.TextNoteType.Name, PlanTagNoteTypeName, StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(t.TextNoteType.Name, PlanTagPlainTypeName, StringComparison.OrdinalIgnoreCase)))
                    .Select(t => t.Id)
                    .ToList();
                if (staleIds.Count > 0) doc.Delete(staleIds);

                if (activeView is ViewPlan vp)
                {
                    double minZ = -1e9, maxZ = 1e9;
                    try
                    {
                        Level genLvl = vp.GenLevel;
                        if (genLvl != null)
                        {
                            PlanViewRange vr = vp.GetViewRange();
                            minZ = (genLvl.Elevation + vr.GetOffset(PlanViewPlane.BottomClipPlane)) * MmPerFt - 500.0;
                            maxZ = (genLvl.Elevation + vr.GetOffset(PlanViewPlane.TopClipPlane)) * MmPerFt + 500.0;
                        }
                    }
                    catch { }

                    var tags = RevitIfcPipingPlanAlgorithm.ComputePlanTagLayout(runs, minZ, maxZ, opts);
                    placed = PlaceTextNoteTagsInView(doc, vp, tags, noteTypeId, true);
                }
                else if (activeView is ViewSection vs)
                {
                    BoundingBoxXYZ cb = vs.CropBox;
                    double halfW = cb != null ? 0.5 * (cb.Max.X - cb.Min.X) * MmPerFt : 8000.0;
                    double minRelZ = cb != null ? cb.Min.Y * MmPerFt : -4000.0;
                    double maxRelZ = cb != null ? cb.Max.Y * MmPerFt : 10000.0;
                    double depthMm = cb != null ? Math.Max(1500.0, (cb.Max.Z - cb.Min.Z) * MmPerFt) : opts.SectionDepthMm;
                    XYZ orig = vs.Origin;
                    XYZ rDir = vs.RightDirection.Normalize();
                    XYZ uDir = vs.UpDirection.Normalize();
                    XYZ vDir = vs.ViewDirection.Normalize();

                    var secSpec = new IfcSectionBoxSpec
                    {
                        SectionName = vs.Name,
                        OriginMm = new IfcVec3Mm(orig.X * MmPerFt, orig.Y * MmPerFt, orig.Z * MmPerFt),
                        BasisX = new IfcVec3Mm(rDir.X, rDir.Y, rDir.Z),
                        BasisY = new IfcVec3Mm(uDir.X, uDir.Y, uDir.Z),
                        BasisZ = new IfcVec3Mm(vDir.X, vDir.Y, vDir.Z),
                        HalfWidthMm = halfW,
                        MinRelZMm = minRelZ,
                        MaxRelZMm = maxRelZ,
                        DepthMm = depthMm
                    };

                    var tags = RevitIfcPipingPlanAlgorithm.ComputeSectionTagLayout(runs, secSpec, opts);
                    placed = PlaceTextNoteTagsInView(doc, vs, tags, noteTypeId, false);
                }
                else
                {
                    tx.RollBack();
                    statusMessage = "تگ‌گذاری خودکار IFC روی نماهای Plan و Section پشتیبانی می‌شود. لطفاً یک Piping Plan یا Section را باز کنید.";
                    return 0;
                }

                tx.Commit();
            }

            statusMessage = string.Format("تعداد {0} تگ بدون تداخل روی نمای '{1}' درج شد (قابل بازگشت با Ctrl+Z).", placed, activeView.Name);
            return placed;
        }

        /// <summary>
        /// Interactive 2-Point Custom Section Creator: user picks start &amp; end of cut line in Plan view,
        /// and Revit instantly builds a clean ViewSection + auto-tags all cut pipes inside it!
        /// </summary>
        public static ViewSection CreateCustomTwoPointSection(
            UIDocument uidoc,
            IList<IfcPipeRunDescriptor> runs,
            IfcPipingPlanOptions opts,
            out string statusMessage)
        {
            statusMessage = "";
            if (uidoc == null || uidoc.Document == null || !(uidoc.ActiveView is ViewPlan))
            {
                statusMessage = "برای ترسیم سکشن دستی با ۲ کلیک، ابتدا یک نمای Floor Plan / Piping Plan را فعال کنید.";
                return null;
            }

            XYZ p1, p2;
            try
            {
                p1 = uidoc.Selection.PickPoint(ObjectSnapTypes.None, "نقطه شروع خط سکشن (Start of Section Cut Line) را در پلان کلیک کنید...");
                p2 = uidoc.Selection.PickPoint(ObjectSnapTypes.None, "نقطه پایان خط سکشن (End of Section Cut Line) را در پلان کلیک کنید...");
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                statusMessage = "انتخاب خط سکشن توسط کاربر لغو شد.";
                return null;
            }

            Document doc = uidoc.Document;
            opts = opts ?? new IfcPipingPlanOptions();

            ViewFamilyType sectionType = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(v => v.ViewFamily == ViewFamily.Section);
            if (sectionType == null)
            {
                statusMessage = "نوع نمای Section در پروژه Revit یافت نشد.";
                return null;
            }

            var spec = RevitIfcPipingPlanAlgorithm.BuildCustomTwoPointSectionSpec(
                new IfcVec3Mm(p1.X * MmPerFt, p1.Y * MmPerFt, p1.Z * MmPerFt),
                new IfcVec3Mm(p2.X * MmPerFt, p2.Y * MmPerFt, p2.Z * MmPerFt),
                runs,
                opts.ViewNamePrefix,
                "USER",
                opts.SectionDepthMm,
                opts.SectionMarginMm);

            ViewSection created = null;
            int tagsPlaced = 0;

            using (var tx = new Transaction(doc, "PipingTools: Create Custom IFC Pipe Section"))
            {
                tx.Start();
                created = CreateRevitSectionView(doc, sectionType.Id, spec, opts.ViewScale);
                if (created != null && opts.AutoTagInsideSections)
                {
                    ElementId noteTypeId = EnsurePlanTagTextNoteType(doc, opts.TagTextHeightMm, opts.BoxedTags);
                    var secTags = RevitIfcPipingPlanAlgorithm.ComputeSectionTagLayout(runs, spec, opts);
                    tagsPlaced = PlaceTextNoteTagsInView(doc, created, secTags, noteTypeId, false);
                }
                tx.Commit();
            }

            if (created != null)
            {
                try { uidoc.ActiveView = created; } catch { }
                statusMessage = string.Format("سکشن '{0}' با {1} تگ خودکار روی لوله‌های برش‌خورده ساخته شد.", created.Name, tagsPlaced);
            }
            return created;
        }

        /// <summary>
        /// Aligns linked IFC models (RevitLinkInstance) directly onto the host Revit document's UTM / Shared Coordinates!
        /// Reads UTM_Easting_mm / UTM_Northing_mm / UTM_Elevation_mm (from Pset_PdmsPipingCommon or the link's own IfcSite ProjectPosition)
        /// and transforms each IFC link with sub-millimeter precision onto the host Revit Shared Coordinate system (including True North rotation).
        /// </summary>
        public static int AlignLinkedIfcsToHostUtm(UIDocument uidoc, out string statusMessage)
        {
            statusMessage = "";
            if (uidoc == null || uidoc.Document == null)
            {
                statusMessage = "هیچ پروژه فعالی در Revit باز نیست.";
                return 0;
            }

            Document doc = uidoc.Document;
            ProjectLocation hostLoc = doc.ActiveProjectLocation;
            if (hostLoc == null)
            {
                statusMessage = "پروژه فعلی فاقد Shared Coordinates (ActiveProjectLocation) است.";
                return 0;
            }

            // Compute exact 2D orthonormal mapping between Revit Internal (X, Y) and Shared UTM (E, N)
            ProjectPosition p0 = hostLoc.GetProjectPosition(XYZ.Zero);
            ProjectPosition px = hostLoc.GetProjectPosition(new XYZ(1.0, 0.0, 0.0));
            ProjectPosition py = hostLoc.GetProjectPosition(new XYZ(0.0, 1.0, 0.0));

            double hostE0Mm = p0.EastWest * MmPerFt;
            double hostN0Mm = p0.NorthSouth * MmPerFt;
            double hostZ0Mm = p0.Elevation * MmPerFt;

            double uE = px.EastWest - p0.EastWest;
            double uN = px.NorthSouth - p0.NorthSouth;
            double vE = py.EastWest - p0.EastWest;
            double vN = py.NorthSouth - p0.NorthSouth;
            double targetRotRad = Math.Atan2(vE, uE);

            var links = new FilteredElementCollector(doc)
                .OfClass(typeof(RevitLinkInstance))
                .Cast<RevitLinkInstance>()
                .ToList();

            if (links.Count == 0)
            {
                statusMessage = "هیچ لینک IFC (RevitLinkInstance) در پروژه یافت نشد.\r\n" +
                                "راهنما: در Revit از منوی Insert -> Link IFC فایل IFC خروجی PDMS را لینک کنید، سپس این دکمه را بزنید تا دقیق روی UTM رویت سوار شود.";
                return 0;
            }

            int alignedCount = 0;
            var details = new List<string>();

            using (var tx = new Transaction(doc, "PipingTools: Align Linked IFC to Revit UTM Shared Coordinates"))
            {
                tx.Start();

                foreach (var linkInst in links)
                {
                    Document linkDoc = null;
                    try { linkDoc = linkInst.GetLinkDocument(); } catch { }
                    if (linkDoc == null) continue;

                    // 1. Read embedded UTM anchor from Pset_PdmsPipingCommon (UTM_Easting_mm / PDMS_OriginShift_E_mm)
                    double? ifcUtmE = null, ifcUtmN = null, ifcUtmZ = null;
                    string coordSys = "";
                    foreach (Element el in new FilteredElementCollector(linkDoc).WhereElementIsNotElementType())
                    {
                        double? ue = ReadParamDouble(el, "UTM_Easting_mm") ?? ReadParamDouble(el, "PDMS_OriginShift_E_mm");
                        double? un = ReadParamDouble(el, "UTM_Northing_mm") ?? ReadParamDouble(el, "PDMS_OriginShift_N_mm");
                        double? uz = ReadParamDouble(el, "UTM_Elevation_mm") ?? ReadParamDouble(el, "PDMS_OriginShift_EL_mm");
                        if (ue.HasValue && un.HasValue && (Math.Abs(ue.Value) > 1.0 || Math.Abs(un.Value) > 1.0))
                        {
                            ifcUtmE = ue.Value;
                            ifcUtmN = un.Value;
                            ifcUtmZ = uz ?? 0.0;
                            coordSys = ReadParamString(el, "CoordinateSystem");
                            break;
                        }
                    }

                    // 2. Fallback: read link's own ProjectPosition (populated by Revit from IfcSite / IfcMapConversion!)
                    if (!ifcUtmE.HasValue || !ifcUtmN.HasValue)
                    {
                        try
                        {
                            ProjectLocation lLoc = linkDoc.ActiveProjectLocation;
                            if (lLoc != null)
                            {
                                ProjectPosition lp0 = lLoc.GetProjectPosition(XYZ.Zero);
                                if (Math.Abs(lp0.EastWest) > 0.01 || Math.Abs(lp0.NorthSouth) > 0.01)
                                {
                                    ifcUtmE = lp0.EastWest * MmPerFt;
                                    ifcUtmN = lp0.NorthSouth * MmPerFt;
                                    ifcUtmZ = lp0.Elevation * MmPerFt;
                                    coordSys = "IFCSITE_SHARED";
                                }
                            }
                        }
                        catch { }
                    }

                    if (!ifcUtmE.HasValue || !ifcUtmN.HasValue)
                    {
                        details.Add("• " + linkInst.Name + ": متادیتای UTM یافت نشد (رد شد).");
                        continue;
                    }

                    // Convert IFC UTM anchor (mm) -> Host Revit Internal Coordinates (ft)
                    double dEMm = ifcUtmE.Value - hostE0Mm;
                    double dNMm = ifcUtmN.Value - hostN0Mm;
                    double dZMm = (ifcUtmZ ?? 0.0) - hostZ0Mm;

                    double targetXFt = (dEMm * uE + dNMm * uN) / MmPerFt;
                    double targetYFt = (dEMm * vE + dNMm * vN) / MmPerFt;
                    double targetZFt = dZMm / MmPerFt;
                    XYZ targetOrigin = new XYZ(targetXFt, targetYFt, targetZFt);

                    Transform curXf = linkInst.GetTotalTransform();
                    XYZ curOrigin = curXf.Origin;
                    double curRotRad = Math.Atan2(curXf.BasisX.Y, curXf.BasisX.X);
                    double rotDelta = targetRotRad - curRotRad;

                    bool wasPinned = linkInst.Pinned;
                    if (wasPinned) linkInst.Pinned = false;

                    // Rotate around current origin first (if True North angle differs), then translate to exact target UTM point
                    if (Math.Abs(rotDelta) > 1e-5)
                    {
                        Line axisZ = Line.CreateBound(curOrigin, curOrigin + XYZ.BasisZ);
                        ElementTransformUtils.RotateElement(doc, linkInst.Id, axisZ, rotDelta);
                        curXf = linkInst.GetTotalTransform();
                        curOrigin = curXf.Origin;
                    }

                    XYZ moveVec = targetOrigin - curOrigin;
                    if (moveVec.GetLength() > 1e-4)
                    {
                        ElementTransformUtils.MoveElement(doc, linkInst.Id, moveVec);
                    }

                    if (wasPinned) linkInst.Pinned = true;
                    alignedCount++;
                    details.Add(string.Format(CultureInfo.InvariantCulture,
                        "• {0} ({1}): جابه‌جایی dX={2:0.0}m, dY={3:0.0}m, dZ={4:0.0}m روی UTM (E={5:0.0}m, N={6:0.0}m)",
                        linkInst.Name, string.IsNullOrEmpty(coordSys) ? "UTM" : coordSys,
                        moveVec.X * 0.3048, moveVec.Y * 0.3048, moveVec.Z * 0.3048,
                        ifcUtmE.Value / 1000.0, ifcUtmN.Value / 1000.0));
                }

                tx.Commit();
            }

            statusMessage = alignedCount > 0
                ? string.Format("تراز UTM روی {0} لینک IFC با موفقیت انجام شد (قابل بازگشت با Ctrl+Z):\r\n{1}", alignedCount, string.Join("\r\n", details))
                : "لینکی برای تراز UTM یافت نشد:\r\n" + string.Join("\r\n", details);
            return alignedCount;
        }

        private static ViewSection CreateRevitSectionView(Document doc, ElementId sectionTypeId, IfcSectionBoxSpec spec, int scale)
        {
            Transform t = Transform.Identity;
            t.Origin = new XYZ(spec.OriginMm.X / MmPerFt, spec.OriginMm.Y / MmPerFt, spec.OriginMm.Z / MmPerFt);
            t.BasisX = new XYZ(spec.BasisX.X, spec.BasisX.Y, spec.BasisX.Z).Normalize();
            t.BasisY = XYZ.BasisZ;
            t.BasisZ = t.BasisX.CrossProduct(t.BasisY).Normalize(); // Strict right-handed det = +1

            double halfW = Math.Max(3.0, spec.HalfWidthMm / MmPerFt);
            double minY = spec.MinRelZMm / MmPerFt;
            double maxY = Math.Max(minY + 6.0, spec.MaxRelZMm / MmPerFt);
            double depth = Math.Max(3.0, spec.DepthMm / MmPerFt);

            var box = new BoundingBoxXYZ
            {
                Transform = t,
                Min = new XYZ(-halfW, minY, -depth * 0.75),
                Max = new XYZ(halfW, maxY, depth * 0.25)
            };

            ViewSection sec = ViewSection.CreateSection(doc, sectionTypeId, box);
            if (sec == null) return null;

            sec.Name = MakeUniqueViewName(doc, spec.SectionName);
            sec.Scale = Math.Max(10, scale);
            try { sec.DetailLevel = ViewDetailLevel.Fine; } catch { }
            try { sec.DisplayStyle = DisplayStyle.HLR; } catch { }
            return sec;
        }

        private static int PlaceTextNoteTagsInView(
            Document doc,
            View targetView,
            IList<IfcTagPlacement2D> tags,
            ElementId noteTypeId,
            bool isPlanView)
        {
            if (tags == null || tags.Count == 0 || noteTypeId == ElementId.InvalidElementId)
                return 0;

            int count = 0;
            double planZ = 0.0;
            if (isPlanView && targetView is ViewPlan vp && vp.GenLevel != null)
                planZ = vp.GenLevel.Elevation;

            foreach (var tp in tags)
            {
                try
                {
                    XYZ anchor = isPlanView
                        ? new XYZ(tp.AnchorXMm / MmPerFt, tp.AnchorYMm / MmPerFt, planZ)
                        : new XYZ(tp.AnchorXMm / MmPerFt, tp.AnchorYMm / MmPerFt, tp.AnchorZMm / MmPerFt);
                    XYZ head = isPlanView
                        ? new XYZ(tp.HeadXMm / MmPerFt, tp.HeadYMm / MmPerFt, planZ)
                        : new XYZ(tp.HeadXMm / MmPerFt, tp.HeadYMm / MmPerFt, tp.HeadZMm / MmPerFt);

                    var noteOpts = new TextNoteOptions(noteTypeId)
                    {
                        HorizontalAlignment = tp.LeaderOnRightSide
                            ? HorizontalTextAlignment.Right
                            : HorizontalTextAlignment.Left
                    };
                    TextNote tn = TextNote.Create(doc, targetView.Id, head, tp.TagText, noteOpts);
                    if (tn != null)
                    {
                        Leader ldr = tn.AddLeader(tp.LeaderOnRightSide
                            ? TextNoteLeaderTypes.TNLT_STRAIGHT_R
                            : TextNoteLeaderTypes.TNLT_STRAIGHT_L);
                        if (ldr != null)
                        {
                            ldr.End = anchor;
                            // Crisp elbow halfway vertically for neat EPC drafting appearance
                            XYZ elbow = isPlanView
                                ? new XYZ(head.X + (tp.LeaderOnRightSide ? 0.25 : -0.25), head.Y, planZ)
                                : head;
                            try { ldr.Elbow = elbow; } catch { }
                        }
                        count++;
                    }
                }
                catch { }
            }
            return count;
        }

        private static Level FindOrCreateLevel(Document doc, double elevationMm, string preferredName)
        {
            double elFt = elevationMm / MmPerFt;
            Level existing = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .FirstOrDefault(l => Math.Abs(l.Elevation - elFt) < 0.05); // within ~15mm

            if (existing != null) return existing;

            Level created = Level.Create(doc, elFt);
            try
            {
                string uniqueName = preferredName;
                int suffix = 2;
                var usedNames = new HashSet<string>(
                    new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().Select(l => l.Name),
                    StringComparer.OrdinalIgnoreCase);
                while (usedNames.Contains(uniqueName))
                    uniqueName = preferredName + " (" + suffix++ + ")";
                created.Name = uniqueName;
            }
            catch { }
            return created;
        }

        private static string MakeUniqueViewName(Document doc, string baseName)
        {
            string clean = (baseName ?? "PP-View").Replace(":", "-").Replace("/", "-").Replace("\\", "-").Replace("{", "").Replace("}", "");
            var existing = new HashSet<string>(
                new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name),
                StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(clean)) return clean;
            int idx = 2;
            while (existing.Contains(clean + " (" + idx + ")")) idx++;
            return clean + " (" + idx + ")";
        }

        private static ElementId EnsurePlanTagTextNoteType(Document doc, double textHeightMm, bool boxed)
        {
            string typeName = boxed ? PlanTagNoteTypeName : PlanTagPlainTypeName;
            TextNoteType existing = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .FirstOrDefault(t => string.Equals(t.Name, typeName, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                try { existing.get_Parameter(BuiltInParameter.TEXT_SIZE)?.Set(Math.Max(1.5, textHeightMm) / MmPerFt); } catch { }
                return existing.Id;
            }

            TextNoteType baseType = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .FirstOrDefault();
            if (baseType == null) return ElementId.InvalidElementId;

            TextNoteType dup = baseType.Duplicate(typeName) as TextNoteType;
            if (dup == null) return baseType.Id;

            try { dup.get_Parameter(BuiltInParameter.TEXT_SIZE)?.Set(Math.Max(1.5, textHeightMm) / MmPerFt); } catch { }
            try { dup.get_Parameter(BuiltInParameter.TEXT_BOX_VISIBILITY)?.Set(boxed ? 1 : 0); } catch { }
            try { dup.get_Parameter(BuiltInParameter.TEXT_BACKGROUND)?.Set(0); } catch { } // Opaque mask for clean readability over pipes
            try { dup.get_Parameter(BuiltInParameter.TEXT_STYLE_BOLD)?.Set(1); } catch { }
            try { dup.get_Parameter(BuiltInParameter.LEADER_OFFSET_SHEET)?.Set(1.2 / MmPerFt); } catch { }
            return dup.Id;
        }

        private static string ReadParamString(Element el, params string[] names)
        {
            if (el == null || names == null) return "";
            foreach (string n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                try
                {
                    Parameter p = el.LookupParameter(n);
                    if (p != null && p.HasValue)
                    {
                        string v = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString();
                        if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                    }
                }
                catch { }
            }
            // Also check common BuiltInParameters for Comments / Mark
            try
            {
                if (names.Contains("ALL_MODEL_INSTANCE_COMMENTS"))
                {
                    Parameter p = el.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                    if (p != null && p.HasValue && !string.IsNullOrWhiteSpace(p.AsString())) return p.AsString().Trim();
                }
                if (names.Contains("ALL_MODEL_MARK"))
                {
                    Parameter p = el.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                    if (p != null && p.HasValue && !string.IsNullOrWhiteSpace(p.AsString())) return p.AsString().Trim();
                }
            }
            catch { }
            return "";
        }

        private static double? ReadParamDouble(Element el, string paramName)
        {
            if (el == null || string.IsNullOrEmpty(paramName)) return null;
            try
            {
                Parameter p = el.LookupParameter(paramName);
                if (p == null || !p.HasValue) return null;
                if (p.StorageType == StorageType.Double) return p.AsDouble();
                if (p.StorageType == StorageType.Integer) return p.AsInteger();
                if (double.TryParse(p.AsString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    return d;
            }
            catch { }
            return null;
        }
    }
}
