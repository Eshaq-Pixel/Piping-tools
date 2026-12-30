using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PipingIso.Core.PipingPlan;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;
using VfrPipeSupport.Revit;

namespace PipingIso.Revit
{
    public sealed class RevitIfcAttaScanResult
    {
        public List<ParsedAttaSupportSpec> Specs { get; } = new List<ParsedAttaSupportSpec>();
        public int TotalAttasFound { get; set; }
        public int RecognizedCount { get; set; }
        public int AlreadyBuiltCount { get; set; }
        public string SourceLabel { get; set; } = "";
    }

    /// <summary>
    /// Scans Linked / Imported IFC models inside Autodesk Revit for PDMS ATTA Support Markers
    /// (exported by PipingTools or any tagged PDMS ATTA proxy), transforms their exact 3D position
    /// and pipe axis through the RevitLinkInstance transform (preserving UTM + Manual Drop Z + Rotation),
    /// and batch-generates real Parametric Revit Pipe Support Families (all 119 VFR standards).
    /// </summary>
    public static class RevitIfcAttaSupportEngine
    {
        private const double MmPerFt = 304.8;

        public static RevitIfcAttaScanResult ScanSelectedSourceForIfcAttas(
            Document hostDoc,
            long selectedLinkInstanceId,
            double defaultHeightHMm)
        {
            var outRes = new RevitIfcAttaScanResult();
            if (hostDoc == null) return outRes;

            var repo = new StandardSupportRepository();
            var existingTags = CollectExistingSupportTags(hostDoc);
            var existingPointsMm = CollectExistingSupportPointsMm(hostDoc);

            // Resolve which document(s) + transforms to scan
            var targets = new List<Tuple<Document, Transform, string>>();
            if (selectedLinkInstanceId == -1)
            {
                targets.Add(Tuple.Create(hostDoc, Transform.Identity, "مدل فعال Revit"));
                outRes.SourceLabel = "Active Model";
            }
            else if (selectedLinkInstanceId == -2)
            {
                targets.Add(Tuple.Create(hostDoc, Transform.Identity, "مدل فعال Revit"));
                foreach (RevitLinkInstance li in new FilteredElementCollector(hostDoc)
                    .OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                {
                    Document ldoc = null;
                    try { ldoc = li.GetLinkDocument(); } catch { }
                    if (ldoc != null)
                        targets.Add(Tuple.Create(ldoc, li.GetTotalTransform(), li.Name ?? "Link"));
                }
                outRes.SourceLabel = "All Loaded Links + Active Model";
            }
            else
            {
                RevitLinkInstance targetLi = new FilteredElementCollector(hostDoc)
                    .OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()
                    .FirstOrDefault(x => x.Id.Value == selectedLinkInstanceId);
                if (targetLi != null)
                {
                    Document ldoc = null;
                    try { ldoc = targetLi.GetLinkDocument(); } catch { }
                    if (ldoc != null)
                    {
                        targets.Add(Tuple.Create(ldoc, targetLi.GetTotalTransform(), targetLi.Name ?? "IFC Link"));
                        outRes.SourceLabel = targetLi.Name ?? "IFC Link";
                    }
                    else
                    {
                        outRes.SourceLabel = (targetLi.Name ?? "IFC Link") + " (Unloaded)";
                    }
                }
            }

            // Lazy-loaded pipe runs for fallback PipeDir/OD inference if an external IFC lacks PipeDir_X/Y/Z
            List<IfcPipeRunDescriptor> fallbackRuns = null;
            int serialCounter = 1;

            foreach (var tgt in targets)
            {
                Document scanDoc = tgt.Item1;
                Transform xform = tgt.Item2 ?? Transform.Identity;

                // Scan Generic Models, Pipe Accessories, Mechanical Equipment, Specialty Equipment, DirectShapes
                var cats = new List<BuiltInCategory>
                {
                    BuiltInCategory.OST_GenericModel,
                    BuiltInCategory.OST_PipeAccessory,
                    BuiltInCategory.OST_PipeFitting,
                    BuiltInCategory.OST_MechanicalEquipment,
                    BuiltInCategory.OST_SpecialityEquipment
                };
                var multiFilter = new ElementMulticategoryFilter(cats);
                var collector = new FilteredElementCollector(scanDoc)
                    .WhereElementIsNotElementType()
                    .WherePasses(multiFilter);

                foreach (Element el in collector)
                {
                    try
                    {
                        // Skip already-placed VFR Support Families in active model
                        if (scanDoc.Equals(hostDoc) && RevitFamilyEngine.IsVfrSupportElement(el))
                            continue;

                        string ifcName = ReadBestStringParam(el, "IfcName", "Name", "Tag", "Mark");
                        if (string.IsNullOrEmpty(ifcName)) ifcName = el.Name ?? "";

                        string ifcDesc = ReadBestStringParam(el, "IfcDescription", "Description", "Comments");
                        string ifcMark = ReadBestStringParam(el, "Mark", "IfcTag", "Tag");
                        string objType = ReadBestStringParam(el, "IfcObjectType", "ObjectType", "IfcExportAs", "IfcPredefinedType");

                        string psetTag = ReadBestStringParam(el, "ATTA_SupportTag", "Pset_PdmsSupportAtta.ATTA_SupportTag");
                        string psetLine = ReadBestStringParam(el, "PDMS_LineNumber", "Pset_PdmsSupportAtta.PDMS_LineNumber", "LineNumber");
                        string psetClass = ReadBestStringParam(el, "LineClass", "Pset_PdmsSupportAtta.LineClass", "PipeSpec");
                        string psetNps = ReadBestStringParam(el, "PipeSize_NPS", "Pset_PdmsSupportAtta.PipeSize_NPS");
                        double psetBore = ReadBestDoubleParam(el, "PipeBore_mm", "Pset_PdmsSupportAtta.PipeBore_mm");

                        bool hasDirX = TryReadDoubleParam(el, out double dx, "PipeDir_X", "Pset_PdmsSupportAtta.PipeDir_X");
                        bool hasDirY = TryReadDoubleParam(el, out double dy, "PipeDir_Y", "Pset_PdmsSupportAtta.PipeDir_Y");
                        bool hasDirZ = TryReadDoubleParam(el, out double dz, "PipeDir_Z", "Pset_PdmsSupportAtta.PipeDir_Z");

                        // Fast pre-check so non-ATTA geometry is skipped in microseconds
                        bool looksLikeAtta =
                            !string.IsNullOrEmpty(psetTag) ||
                            (!string.IsNullOrEmpty(objType) && objType.IndexOf("PDMS_ATTA_SUPPORT", StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (!string.IsNullOrEmpty(ifcDesc) && ifcDesc.IndexOf("ATTA_SUPPORT", StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (!string.IsNullOrEmpty(ifcName) && ifcName.Trim().StartsWith("ATTA", StringComparison.OrdinalIgnoreCase));

                        if (!looksLikeAtta) continue;

                        // Read 3D center in link coordinates and transform into Host Revit Internal coordinates
                        XYZ localCenter = GetElementCenterFt(el);
                        if (localCenter == null) continue;

                        XYZ hostCenterFt = xform.OfPoint(localCenter);
                        var hostPosMm = new Vector3D(
                            Math.Round(hostCenterFt.X * MmPerFt, 1),
                            Math.Round(hostCenterFt.Y * MmPerFt, 1),
                            Math.Round(hostCenterFt.Z * MmPerFt, 1));

                        Vector3D? dirLocalOrHost = null;
                        bool dirFound = false;
                        if (hasDirX || hasDirY || hasDirZ)
                        {
                            XYZ vLocal = new XYZ(dx, dy, dz);
                            if (vLocal.GetLength() > 1e-4)
                            {
                                XYZ vHost = xform.OfVector(vLocal).Normalize();
                                dirLocalOrHost = new Vector3D(vHost.X, vHost.Y, vHost.Z);
                                dirFound = true;
                            }
                        }

                        ScannedAttaSupportItem atta;
                        if (!AttaAutoSupportParser.TryParseIfcAttaMarker(
                            ifcName, ifcDesc, ifcMark,
                            psetTag, psetLine, psetClass, psetNps, psetBore,
                            hostPosMm, dirLocalOrHost, repo, out atta))
                        {
                            continue;
                        }

                        atta.AttaRef = "IFC:" + el.Id.Value.ToString(CultureInfo.InvariantCulture);

                        // If PipeDir came from Description (link-space), rotate it by link transform too!
                        if (!dirFound && atta.PipeDir.Length > 1e-4 && !xform.IsIdentity)
                        {
                            XYZ vDescHost = xform.OfVector(new XYZ(atta.PipeDir.X, atta.PipeDir.Y, atta.PipeDir.Z));
                            if (vDescHost.GetLength() > 1e-4)
                            {
                                vDescHost = vDescHost.Normalize();
                                atta.PipeDir = new Vector3D(vDescHost.X, vDescHost.Y, vDescHost.Z);
                            }
                        }

                        // If an external IFC ATTA lacked PipeDir or Bore, snap to the nearest pipe run within 450 mm
                        if ((!dirFound && (string.IsNullOrEmpty(ifcDesc) || ifcDesc.IndexOf("Dir:", StringComparison.OrdinalIgnoreCase) < 0)) ||
                            (atta.NominalBoreMm <= 1.0 && string.IsNullOrEmpty(atta.NpsSize)))
                        {
                            if (fallbackRuns == null)
                            {
                                var scan = RevitIfcPipingPlanEngine.ScanSelectedSourceFast(hostDoc, selectedLinkInstanceId);
                                fallbackRuns = scan.Runs;
                            }
                            TrySnapAttaToNearestPipeRun(atta, fallbackRuns, !dirFound);
                        }

                        // Parse against all 119 VFR standards
                        ParsedAttaSupportSpec spec = AttaAutoSupportParser.ParseAtta(repo, atta, defaultHeightHMm, serialCounter);

                        // Duplicate check against existing Revit VFR supports (by tag OR exact 3D position within 50mm)
                        bool dupByTag = !string.IsNullOrEmpty(spec.SupportTag) &&
                                        existingTags.Contains(spec.SupportTag.Trim().ToUpperInvariant());
                        bool dupByPos = HasExistingSupportNear(existingPointsMm, hostPosMm, 50.0);
                        if (dupByTag || dupByPos)
                        {
                            atta.AlreadyHasSupport = true;
                            spec.Selected = false;
                            if (spec.ParseNote.IndexOf("قبلاً", StringComparison.Ordinal) < 0)
                                spec.ParseNote += " (ساپورت قبلاً در Revit ساخته شده)";
                            outRes.AlreadyBuiltCount++;
                        }

                        outRes.Specs.Add(spec);
                        outRes.TotalAttasFound++;
                        if (spec.IsRecognized) outRes.RecognizedCount++;
                        serialCounter++;
                    }
                    catch
                    {
                        // Skip any corrupt IFC element safely
                    }
                }
            }

            return outRes;
        }

        /// <summary>
        /// Batch-places Parametric Revit Support Families for every selected ParsedAttaSupportSpec
        /// inside a single TransactionGroup so the entire batch undoes cleanly with ONE Ctrl+Z.
        /// </summary>
        public static bool BatchBuildRevitSupportsFromAttas(
            UIDocument uidoc,
            IList<ParsedAttaSupportSpec> specs,
            out int createdCount,
            out int failedCount,
            out string statusMessage)
        {
            createdCount = 0;
            failedCount = 0;
            statusMessage = "";

            if (uidoc == null || uidoc.Document == null || specs == null || specs.Count == 0)
            {
                statusMessage = "هیچ تگ ATTA ای برای ساخت انتخاب نشده است.";
                return false;
            }

            Document doc = uidoc.Document;
            var repo = new StandardSupportRepository();
            var builder = new SupportGeometryBuilder(repo);
            var cfg = new SupportConfig();
            var createdIds = new List<ElementId>();
            var firstErrors = new List<string>();

            using (var tg = new TransactionGroup(doc, "PipingTools: Auto-Build Pipe Supports from IFC ATTAs"))
            {
                tg.Start();

                for (int i = 0; i < specs.Count; i++)
                {
                    ParsedAttaSupportSpec spec = specs[i];
                    if (spec == null || !spec.Selected) continue;

                    try
                    {
                        SupportBuildRequest req = AttaAutoSupportParser.BuildSupportRequest(repo, spec, "Pipe Supports", false);
                        SupportBuildResult res = builder.Build(req, cfg, false);

                        int solidCount;
                        string rfaPath;
                        FamilyInstance fi = RevitFamilyEngine.PlaceOrUpdateSupportFamilyInstance(
                            doc, req, res, null, out solidCount, out rfaPath);

                        if (fi != null)
                        {
                            createdIds.Add(fi.Id);
                            createdCount++;
                            continue;
                        }

                        // Rare fallback: colored DirectShape if Family creation failed
                        ElementId dsId = CreateFallbackDirectShape(doc, req, res);
                        if (dsId != ElementId.InvalidElementId)
                        {
                            createdIds.Add(dsId);
                            createdCount++;
                        }
                        else
                        {
                            failedCount++;
                            if (firstErrors.Count < 4)
                                firstErrors.Add(spec.SupportTag + " (" + spec.StandardCode + "): No 3D solids generated");
                        }
                    }
                    catch (Exception ex)
                    {
                        failedCount++;
                        if (firstErrors.Count < 4)
                            firstErrors.Add(spec.SupportTag + ": " + ex.Message);
                    }
                }

                if (createdCount > 0)
                    tg.Assimilate();
                else
                    tg.RollBack();
            }

            if (createdIds.Count > 0)
            {
                try { uidoc.Selection.SetElementIds(createdIds); } catch { }
            }

            statusMessage = string.Format(CultureInfo.InvariantCulture,
                "ساخت خودکار ساپورت‌ها از تگ‌های ATTA داخل IFC به پایان رسید:\r\n" +
                "• تعداد فمیلی ساپورت پارامتریک ساخته‌شده در Revit: {0}\r\n" +
                "• موارد خطا: {1}\r\n" +
                "• تمام ساپورت‌ها دارای پارامترهای VFR_* قابل ویرایش در Properties بوده و با یک بار Ctrl+Z قابل بازگشت هستند.",
                createdCount, failedCount);

            if (firstErrors.Count > 0)
                statusMessage += "\r\n\r\nجزئیات خطاها:\r\n- " + string.Join("\r\n- ", firstErrors);

            return createdCount > 0;
        }

        private static ElementId CreateFallbackDirectShape(Document doc, SupportBuildRequest req, SupportBuildResult res)
        {
            using (var tx = new Transaction(doc, "VFR Pipe Support (Fallback): " + res.SupportTag))
            {
                tx.Start();
                var solids = RevitSolidFactory.BuildSolids(res.Elements, (RevitMaterialPalette)null);
                if (solids == null || solids.Count == 0)
                {
                    tx.RollBack();
                    return ElementId.InvalidElementId;
                }
                DirectShape ds = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_PipeAccessory));
                ds.ApplicationId = "VfrPipeSupport.Revit";
                ds.ApplicationDataId = res.SupportTag + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                ds.Name = res.SupportTag;
                ds.SetShape(solids);
                Parameter pMark = ds.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                if (pMark != null && !pMark.IsReadOnly) pMark.Set(res.SupportTag);
                tx.Commit();
                return ds.Id;
            }
        }

        private static void TrySnapAttaToNearestPipeRun(
            ScannedAttaSupportItem atta,
            List<IfcPipeRunDescriptor> runs,
            bool updateDirection)
        {
            if (atta == null || runs == null || runs.Count == 0) return;
            double bestDist = 450.0; // mm
            IfcPipeRunDescriptor bestRun = null;

            for (int i = 0; i < runs.Count; i++)
            {
                var r = runs[i];
                double d = PointToSegmentDistanceMm(
                    atta.PositionMm.X, atta.PositionMm.Y, atta.PositionMm.Z,
                    r.StartMm.X, r.StartMm.Y, r.StartMm.Z,
                    r.EndMm.X, r.EndMm.Y, r.EndMm.Z);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestRun = r;
                }
            }

            if (bestRun == null) return;

            if (updateDirection)
            {
                var dir = new Vector3D(
                    bestRun.EndMm.X - bestRun.StartMm.X,
                    bestRun.EndMm.Y - bestRun.StartMm.Y,
                    bestRun.EndMm.Z - bestRun.StartMm.Z);
                if (dir.Length > 1e-3)
                    atta.PipeDir = dir.Normalize();
            }
            if (atta.NominalBoreMm <= 1.0 && bestRun.OuterDiameterMm > 10.0)
                atta.PipeOdMm = bestRun.OuterDiameterMm;
            if (string.IsNullOrEmpty(atta.PipeName) && !string.IsNullOrEmpty(bestRun.LineName))
                atta.PipeName = bestRun.LineName;
            if (string.IsNullOrEmpty(atta.LineClass) && !string.IsNullOrEmpty(bestRun.LineClass))
                atta.LineClass = bestRun.LineClass;
        }

        private static double PointToSegmentDistanceMm(
            double px, double py, double pz,
            double ax, double ay, double az,
            double bx, double by, double bz)
        {
            double vx = bx - ax, vy = by - ay, vz = bz - az;
            double wx = px - ax, wy = py - ay, wz = pz - az;
            double c1 = vx * wx + vy * wy + vz * wz;
            if (c1 <= 0) return Math.Sqrt(wx * wx + wy * wy + wz * wz);
            double c2 = vx * vx + vy * vy + vz * vz;
            if (c2 <= c1)
            {
                double dx = px - bx, dy = py - by, dz = pz - bz;
                return Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            double t = c1 / c2;
            double cx = ax + t * vx, cy = ay + t * vy, cz = az + t * vz;
            double ex = px - cx, ey = py - cy, ez = pz - cz;
            return Math.Sqrt(ex * ex + ey * ey + ez * ez);
        }

        private static HashSet<string> CollectExistingSupportTags(Document doc)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Element el in new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PipeAccessory)
                .WhereElementIsNotElementType())
            {
                if (!RevitFamilyEngine.IsVfrSupportElement(el)) continue;
                string tag = ReadBestStringParam(el, RevitFamilyEngine.P_SupportTag, "Mark");
                if (!string.IsNullOrEmpty(tag)) set.Add(tag.Trim().ToUpperInvariant());
            }
            return set;
        }

        private static List<Vector3D> CollectExistingSupportPointsMm(Document doc)
        {
            var pts = new List<Vector3D>();
            foreach (Element el in new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PipeAccessory)
                .WhereElementIsNotElementType())
            {
                if (!RevitFamilyEngine.IsVfrSupportElement(el)) continue;
                XYZ c = GetElementCenterFt(el);
                if (c != null)
                    pts.Add(new Vector3D(c.X * MmPerFt, c.Y * MmPerFt, c.Z * MmPerFt));
            }
            return pts;
        }

        private static bool HasExistingSupportNear(List<Vector3D> pts, Vector3D target, double tolMm)
        {
            double tol2 = tolMm * tolMm;
            for (int i = 0; i < pts.Count; i++)
            {
                double dx = pts[i].X - target.X;
                double dy = pts[i].Y - target.Y;
                double dz = pts[i].Z - target.Z;
                if (dx * dx + dy * dy + dz * dz <= tol2) return true;
            }
            return false;
        }

        private static XYZ GetElementCenterFt(Element el)
        {
            if (el == null) return null;
            if (el.Location is LocationPoint lp && lp.Point != null)
                return lp.Point;
            try
            {
                BoundingBoxXYZ bb = el.get_BoundingBox(null);
                if (bb != null)
                    return (bb.Min + bb.Max) * 0.5;
            }
            catch { }
            return null;
        }

        private static string ReadBestStringParam(Element el, params string[] names)
        {
            if (el == null) return "";
            for (int i = 0; i < names.Length; i++)
            {
                string nm = names[i];
                try
                {
                    Parameter p = el.LookupParameter(nm);
                    if (p == null)
                    {
                        if (nm == "Comments") p = el.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                        else if (nm == "Mark") p = el.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                        else if (nm == "Description") p = el.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION);
                    }
                    if (p != null)
                    {
                        string v = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString();
                        if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                    }
                }
                catch { }
            }
            return "";
        }

        private static double ReadBestDoubleParam(Element el, params string[] names)
        {
            return TryReadDoubleParam(el, out double v, names) ? v : 0.0;
        }

        private static bool TryReadDoubleParam(Element el, out double val, params string[] names)
        {
            val = 0.0;
            if (el == null) return false;
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Parameter p = el.LookupParameter(names[i]);
                    if (p == null) continue;
                    if (p.StorageType == StorageType.Double)
                    {
                        val = p.AsDouble();
                        return true;
                    }
                    if (p.StorageType == StorageType.Integer)
                    {
                        val = p.AsInteger();
                        return true;
                    }
                    string s = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString();
                    if (!string.IsNullOrWhiteSpace(s) &&
                        double.TryParse(s.Trim().Replace("mm", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    {
                        val = d;
                        return true;
                    }
                }
                catch { }
            }
            return false;
        }
    }
}
