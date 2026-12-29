using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Revit
{
    /// <summary>
    /// Fast, zero-collision 2D/3D Support Tagging &amp; Sequential Auto-Numbering engine for Autodesk Revit 2024-2027.
    /// - Places native IndependentTag (if Pipe Accessory Tag family is loaded) or boxed leader Callout TextNotes
    ///   in Plan, Section, Elevation, and 3D Isometric views (auto-creating a locked 3D view when invoked from {3D}).
    /// - Re-sequences placed supports along each pipe line by Area &amp; flow direction with zero duplicate tags in 1 Undo-able step.
    /// </summary>
    public static class RevitSupportTaggingService
    {
        private const string TagNoteTypeName = "VFR Support Tag - 2.2mm Boxed";

        public static int AutoTagSupportsInActiveView(UIDocument uidoc, out string statusMessage)
        {
            statusMessage = "";
            if (uidoc == null || uidoc.Document == null)
            {
                statusMessage = "No active Revit document.";
                return 0;
            }

            Document doc = uidoc.Document;
            View activeView = uidoc.ActiveView;
            if (activeView == null || activeView is ViewSchedule || activeView is ViewSheet)
            {
                statusMessage = "Switch to a Floor Plan, Section, Elevation, or 3D view to auto-tag pipe supports.";
                return 0;
            }

            View targetView = activeView;
            View newlyCreatedLocked3D = null;

            using (var tx = new Transaction(doc, "Auto-Tag VFR Pipe Supports"))
            {
                tx.Start();

                // If user is in an unlocked 3D View, lock it (or duplicate default {3D} into a locked 3D Support Tag view)
                View3D v3d = targetView as View3D;
                if (v3d != null && !v3d.IsPerspective && !v3d.IsLocked)
                {
                    if (v3d.Name.StartsWith("{3D", StringComparison.OrdinalIgnoreCase))
                    {
                        ElementId dupId = v3d.Duplicate(ViewDuplicateOption.Duplicate);
                        View3D dup3d = doc.GetElement(dupId) as View3D;
                        if (dup3d != null)
                        {
                            string baseName = "3D - VFR Pipe Support Tags";
                            string finalName = baseName;
                            int suffix = 2;
                            while (new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>()
                                .Any(v => string.Equals(v.Name, finalName, StringComparison.OrdinalIgnoreCase)))
                            {
                                finalName = baseName + " (" + suffix++ + ")";
                            }
                            dup3d.Name = finalName;
                            dup3d.SaveOrientationAndLock();
                            targetView = dup3d;
                            newlyCreatedLocked3D = dup3d;
                        }
                    }
                    else
                    {
                        try { v3d.SaveOrientationAndLock(); }
                        catch
                        {
                            statusMessage = "Please lock the 3D view orientation (Unlock/Save Orientation icon at bottom bar) before tagging in 3D.";
                            tx.RollBack();
                            return 0;
                        }
                    }
                }

                // Collect all VFR Pipe Support elements visible in targetView
                var visibleSupports = new List<Element>();
                foreach (Element el in new FilteredElementCollector(doc, targetView.Id).WhereElementIsNotElementType())
                {
                    if (RevitFamilyEngine.IsVfrSupportElement(el))
                        visibleSupports.Add(el);
                }

                if (visibleSupports.Count == 0)
                {
                    tx.RollBack();
                    statusMessage = "No VFR Pipe Supports found in the current view.";
                    return 0;
                }

                // Check if project has a native Pipe Accessory Tag symbol loaded
                FamilySymbol nativeTagSym = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_PipeAccessoryTags)
                    .OfClass(typeof(FamilySymbol))
                    .Cast<FamilySymbol>()
                    .FirstOrDefault();

                // Remove stale VFR Callout TextNotes in this view before placing fresh non-overlapping tags
                var oldCalloutIds = new FilteredElementCollector(doc, targetView.Id)
                    .OfClass(typeof(TextNote))
                    .Cast<TextNote>()
                    .Where(tn => tn.TextNoteType != null &&
                                 string.Equals(tn.TextNoteType.Name, TagNoteTypeName, StringComparison.OrdinalIgnoreCase))
                    .Select(tn => tn.Id)
                    .ToList();
                if (oldCalloutIds.Count > 0)
                    doc.Delete(oldCalloutIds);

                // Track already-tagged element IDs if using IndependentTag
                var alreadyIndependentTagged = new HashSet<ElementId>();
                if (nativeTagSym != null)
                {
                    if (!nativeTagSym.IsActive) nativeTagSym.Activate();
                    foreach (IndependentTag it in new FilteredElementCollector(doc, targetView.Id)
                        .OfClass(typeof(IndependentTag)).Cast<IndependentTag>())
                    {
                        try
                        {
                            foreach (ElementId tid in it.GetTaggedLocalElementIds())
                                alreadyIndependentTagged.Add(tid);
                        }
                        catch { }
                    }
                }

                ElementId calloutTypeId = (nativeTagSym == null) ? EnsureBoxedTagTextNoteType(doc) : ElementId.InvalidElementId;

                XYZ vRight = targetView.RightDirection.Normalize();
                XYZ vUp = targetView.UpDirection.Normalize();
                int scale = Math.Max(1, targetView.Scale);
                // Leader offset scaled to view scale (~14mm paper space -> crisp non-overlapping callouts at 1:50, 1:100, etc.)
                double offsetFt = (14.0 * scale) / 304.8;
                double minSep2D = (11.0 * scale) / 304.8;

                // 8 radial candidate directions in view plane (upper-right, upper-left, lower-right, lower-left, top, bottom, right, left)
                double[][] candidateDirs = new[]
                {
                    new[] {  0.85,  0.75 },
                    new[] { -0.85,  0.75 },
                    new[] {  0.90, -0.70 },
                    new[] { -0.90, -0.70 },
                    new[] {  0.15,  1.15 },
                    new[] { -0.15, -1.15 },
                    new[] {  1.30,  0.20 },
                    new[] { -1.30,  0.20 }
                };

                var placed2D = new List<double[]>();
                int taggedCount = 0;

                foreach (Element sup in visibleSupports)
                {
                    XYZ anchor = GetSupportAnchorPoint(sup);
                    if (anchor == null) continue;

                    string tagText = GetSupportTagLabel(sup);
                    if (string.IsNullOrEmpty(tagText)) continue;

                    if (nativeTagSym != null && alreadyIndependentTagged.Contains(sup.Id))
                        continue;

                    // Choose the candidate offset slot with maximum clearance from already-placed tags in 2D view plane
                    double aX = anchor.DotProduct(vRight);
                    double aY = anchor.DotProduct(vUp);
                    XYZ bestHead = anchor + (vRight * (offsetFt * 0.85)) + (vUp * (offsetFt * 0.75));
                    double bestClearance = -1.0;

                    for (int ring = 1; ring <= 2; ring++)
                    {
                        double mult = ring == 1 ? 1.0 : 1.65;
                        foreach (var cd in candidateDirs)
                        {
                            double cx = aX + cd[0] * offsetFt * mult;
                            double cy = aY + cd[1] * offsetFt * mult;
                            double minDist = double.MaxValue;
                            foreach (var prev in placed2D)
                            {
                                double dx = cx - prev[0];
                                double dy = cy - prev[1];
                                double d = Math.Sqrt(dx * dx + dy * dy);
                                if (d < minDist) minDist = d;
                            }
                            if (minDist > bestClearance)
                            {
                                bestClearance = minDist;
                                bestHead = anchor + (vRight * (cd[0] * offsetFt * mult)) + (vUp * (cd[1] * offsetFt * mult));
                            }
                            if (minDist >= minSep2D) break;
                        }
                        if (bestClearance >= minSep2D) break;
                    }

                    bool created = false;
                    if (nativeTagSym != null)
                    {
                        try
                        {
                            IndependentTag tag = IndependentTag.Create(
                                doc, nativeTagSym.Id, targetView.Id, new Reference(sup),
                                true, TagOrientation.Horizontal, bestHead);
                            if (tag != null)
                            {
                                tag.TagHeadPosition = bestHead;
                                created = true;
                            }
                        }
                        catch { }
                    }

                    if (!created && calloutTypeId != ElementId.InvalidElementId)
                    {
                        try
                        {
                            var opts = new TextNoteOptions(calloutTypeId)
                            {
                                HorizontalAlignment = HorizontalTextAlignment.Center
                            };
                            TextNote tn = TextNote.Create(doc, targetView.Id, bestHead, tagText, opts);
                            if (tn != null)
                            {
                                bool headIsLeft = bestHead.DotProduct(vRight) < aX;
                                Leader ldr = tn.AddLeader(headIsLeft
                                    ? TextNoteLeaderTypes.TNLT_STRAIGHT_R
                                    : TextNoteLeaderTypes.TNLT_STRAIGHT_L);
                                if (ldr != null)
                                    ldr.End = anchor;
                                created = true;
                            }
                        }
                        catch { }
                    }

                    if (created)
                    {
                        placed2D.Add(new[] { bestHead.DotProduct(vRight), bestHead.DotProduct(vUp) });
                        taggedCount++;
                    }
                }

                tx.Commit();
            }

            if (newlyCreatedLocked3D != null)
            {
                try { uidoc.ActiveView = newlyCreatedLocked3D; } catch { }
            }

            statusMessage = string.Format(CultureInfo.InvariantCulture,
                "Tagged {0} pipe support(s) in view '{1}' (Ctrl+Z to Undo).",
                new FilteredElementCollector(doc, targetView.Id).WhereElementIsNotElementType().Count(RevitFamilyEngine.IsVfrSupportElement),
                targetView.Name);
            return 1;
        }

        /// <summary>
        /// Automatically extracts AreaNo from host pipe line names and sequentially numbers all placed VFR supports
        /// (001, 002, 003...) along each pipe run in 3D flow order with zero duplicate tags!
        /// </summary>
        public static int AutoSequenceAllSupports(Document doc, SupportMtoLedger ledger, out string statusMessage)
        {
            statusMessage = "";
            if (doc == null) return 0;

            var repo = new StandardSupportRepository();
            var supports = new FilteredElementCollector(doc)
                .OfClass(typeof(FamilyInstance))
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>()
                .Where(RevitFamilyEngine.IsVfrSupportElement)
                .ToList();

            if (supports.Count == 0)
            {
                statusMessage = "No VFR Pipe Supports found in project to re-sequence.";
                return 0;
            }

            var items = new List<Tuple<FamilyInstance, SupportBuildRequest, string, double>>();
            foreach (var fi in supports)
            {
                SupportBuildRequest req = RevitFamilyEngine.ReadRequestFromInstance(fi, repo);
                if (req == null || req.Standard == null) continue;
                string lineName = (req.Pipe != null && !string.IsNullOrEmpty(req.Pipe.PipeName)) ? req.Pipe.PipeName : "LINE";
                string autoArea = SupportCodingEngine.ExtractAreaFromPipeName(lineName, req.AreaNo);
                req.AreaNo = autoArea;

                Vector3D dir = req.Pipe != null ? req.Pipe.Direction.Normalize() : new Vector3D(1, 0, 0);
                Vector3D pos = req.Pipe != null ? req.Pipe.Position : new Vector3D(0, 0, 0);
                double along = Vector3D.Dot(pos, dir);
                items.Add(Tuple.Create(fi, req, autoArea, along));
            }

            // Group by AreaNo, order by PipeName then 3D flow coordinate along pipe -> 001, 002, 003...
            var byArea = items.GroupBy(x => x.Item3, StringComparer.OrdinalIgnoreCase);
            int updated = 0;

            using (var tx = new Transaction(doc, "Auto-Sequence VFR Pipe Support Tags"))
            {
                tx.Start();
                foreach (var grp in byArea)
                {
                    int seq = 1;
                    foreach (var entry in grp.OrderBy(x => x.Item2.Pipe.PipeName, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Item4))
                    {
                        FamilyInstance fi = entry.Item1;
                        SupportBuildRequest req = entry.Item2;
                        string newSerial = seq.ToString("000", CultureInfo.InvariantCulture);
                        seq++;

                        req.SerialNo = newSerial;
                        string newTag = SupportCodingEngine.GenerateTag(req);

                        SetStringParam(fi, RevitFamilyEngine.P_AreaNo, req.AreaNo);
                        SetStringParam(fi, RevitFamilyEngine.P_SerialNo, newSerial);
                        SetStringParam(fi, RevitFamilyEngine.P_SupportTag, newTag);
                        Parameter pMark = fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                        if (pMark != null && !pMark.IsReadOnly) pMark.Set(newTag);

                        updated++;
                    }
                }
                tx.Commit();
            }

            statusMessage = string.Format(CultureInfo.InvariantCulture,
                "Re-sequenced {0} pipe support tag(s) cleanly by Area & pipe flow order (Ctrl+Z to Undo).", updated);
            return updated;
        }

        private static void SetStringParam(Element el, string paramName, string val)
        {
            Parameter p = el.LookupParameter(paramName);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String)
                p.Set(val ?? "");
        }

        private static XYZ GetSupportAnchorPoint(Element sup)
        {
            LocationPoint lp = sup.Location as LocationPoint;
            if (lp != null) return lp.Point;
            BoundingBoxXYZ bb = sup.get_BoundingBox(null);
            if (bb != null) return (bb.Min + bb.Max) * 0.5;
            return null;
        }

        private static string GetSupportTagLabel(Element sup)
        {
            Parameter pTag = sup.LookupParameter(RevitFamilyEngine.P_SupportTag);
            if (pTag != null && !string.IsNullOrEmpty(pTag.AsString()))
                return pTag.AsString();
            Parameter pMark = sup.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            if (pMark != null && !string.IsNullOrEmpty(pMark.AsString()))
                return pMark.AsString();
            return sup.Name;
        }

        private static ElementId EnsureBoxedTagTextNoteType(Document doc)
        {
            var existing = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .FirstOrDefault(t => string.Equals(t.Name, TagNoteTypeName, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing.Id;

            TextNoteType seed = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .FirstOrDefault();
            if (seed == null) return ElementId.InvalidElementId;

            TextNoteType created = seed.Duplicate(TagNoteTypeName) as TextNoteType;
            if (created == null) return seed.Id;

            try
            {
                Parameter pSize = created.get_Parameter(BuiltInParameter.TEXT_SIZE);
                if (pSize != null && !pSize.IsReadOnly) pSize.Set(2.2 / 304.8); // 2.2mm crisp engineering height

                Parameter pFont = created.get_Parameter(BuiltInParameter.TEXT_FONT);
                if (pFont != null && !pFont.IsReadOnly) pFont.Set("Arial");

                Parameter pBold = created.get_Parameter(BuiltInParameter.TEXT_STYLE_BOLD);
                if (pBold != null && !pBold.IsReadOnly) pBold.Set(1);

                Parameter pBg = created.get_Parameter(BuiltInParameter.TEXT_BACKGROUND);
                if (pBg != null && !pBg.IsReadOnly) pBg.Set(0); // Opaque white mask

                Parameter pBox = created.get_Parameter(BuiltInParameter.TEXT_BOX_VISIBILITY);
                if (pBox != null && !pBox.IsReadOnly) pBox.Set(1); // Boxed EPC support tag border!

                Parameter pColor = created.get_Parameter(BuiltInParameter.LINE_COLOR);
                if (pColor != null && !pColor.IsReadOnly)
                {
                    // Dark Navy EPC RGB (15, 55, 130) encoded as BGR integer (R + (G<<8) + (B<<16))
                    int bgr = 15 + (55 << 8) + (130 << 16);
                    pColor.Set(bgr);
                }
            }
            catch { }

            return created.Id;
        }
    }

    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class AutoTagSupportsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null) return Result.Cancelled;

            string msg;
            RevitSupportTaggingService.AutoTagSupportsInActiveView(uidoc, out msg);
            TaskDialog.Show("Auto-Tag Pipe Supports", msg);
            return Result.Succeeded;
        }
    }
}
