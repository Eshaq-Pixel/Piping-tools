using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Visual;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;
using VfrPipeSupport.UI;

namespace VfrPipeSupport.Revit
{
    /// <summary>
    /// Universal Revit piping selection filter accepting bare Pipes, Insulated Pipes (PipeInsulation),
    /// Pipe Placeholders, Flex Pipes, MEP Fabrication Pipework, and Pipe Fittings/Accessories.
    /// </summary>
    internal class UniversalPipeSelectionFilter : ISelectionFilter
    {
        public static bool IsSupportedPipeElement(Element elem)
        {
            if (elem == null) return false;
            // Never mistake an existing VFR Pipe Support FamilyInstance/DirectShape for a host pipe!
            if (RevitFamilyEngine.IsVfrSupportElement(elem)) return false;
            if (elem is Pipe || elem is PipeInsulation || elem is FlexPipe)
                return true;

            if (elem.Category != null)
            {
                BuiltInCategory bic = elem.Category.BuiltInCategory;
                if (bic == BuiltInCategory.OST_PipeCurves ||
                    bic == BuiltInCategory.OST_PipeInsulations ||
                    bic == BuiltInCategory.OST_PlaceHolderPipes ||
                    bic == BuiltInCategory.OST_FlexPipeCurves ||
                    bic == BuiltInCategory.OST_FabricationPipework ||
                    bic == BuiltInCategory.OST_PipeFitting ||
                    bic == BuiltInCategory.OST_PipeAccessory)
                {
                    return true;
                }
            }
            return false;
        }

        public bool AllowElement(Element elem)
        {
            return IsSupportedPipeElement(elem);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Selection filter for picking piping elements inside Linked Revit (.rvt) models via ObjectType.LinkedElement.
    /// </summary>
    internal class LinkedPipeSelectionFilter : ISelectionFilter
    {
        private readonly Document _hostDoc;

        public LinkedPipeSelectionFilter(Document hostDoc)
        {
            _hostDoc = hostDoc;
        }

        public bool AllowElement(Element elem)
        {
            return elem is RevitLinkInstance;
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            if (reference == null || _hostDoc == null) return false;
            RevitLinkInstance link = _hostDoc.GetElement(reference.ElementId) as RevitLinkInstance;
            if (link == null) return false;
            Document linkDoc = link.GetLinkDocument();
            if (linkDoc == null) return false;
            Element linkedElem = linkDoc.GetElement(reference.LinkedElementId);
            return UniversalPipeSelectionFilter.IsSupportedPipeElement(linkedElem);
        }
    }

    /// <summary>
    /// Host bridge connecting VfrPipeSupport UI directly to Autodesk Revit (2024 & 2025).
    /// Supports modal-safe interactive pipe picking (bare pipes, insulated pipes, placeholders,
    /// fabrication pipework, pipe fittings, and linked RVT models) with exact click-point projection,
    /// native color-coded 3D solid creation, live repositioning, and per-line MTO extraction.
    /// </summary>
    public class RevitHostBridge : IHostBridge, IExternalPickHost
    {
        private const double FeetToMm = 304.8;
        private const double MmToFeet = 1.0 / 304.8;
        private readonly UIDocument _uidoc;
        private readonly Document _doc;
        private ElementId _lastCreatedId = ElementId.InvalidElementId;

        /// <summary>When set, ExecuteBuild updates this existing VFR FamilyInstance in place instead of creating a duplicate.</summary>
        public ElementId EditingInstanceId { get; set; } = ElementId.InvalidElementId;

        public RevitHostBridge(UIDocument uidoc)
        {
            _uidoc = uidoc;
            _doc = uidoc.Document;
        }

        public string HostName
        {
            get { return "Autodesk Revit " + _doc.Application.VersionNumber; }
        }

        public bool IsE3d { get { return false; } }
        public bool IsConnected { get { return _doc != null; } }
        public bool SupportsInteractive3DPick { get { return false; } }

        // IExternalPickHost — runs native PickObject completely outside WinForms ShowDialog()
        public ExternalPickAction PendingPickAction { get; set; }
        public string SecondaryPickButtonText { get { return "Pick Linked Pipe (RVT)"; } }

#pragma warning disable 67
        public event Action<PipeContext, string> ActivePipeChanged;
#pragma warning restore 67

        public void SetLiveTracking(bool enabled) { }
        public void StartInteractive3DPointPick(out string statusMessage) { statusMessage = "Use 'Pick Pipe in Revit' or 'Pick Linked Pipe (RVT)' buttons."; }
        public void ShowPlacementAid(Vector3D position, Vector3D pipeDirection, double dropHeightH, bool fromCenterline, double pipeOdMm, string label) { }
        public void ClearPlacementAid() { }

        public bool MoveLastCreatedSupport(Vector3D deltaMm, out string statusMessage)
        {
            if (_lastCreatedId == null || _lastCreatedId == ElementId.InvalidElementId || _doc.GetElement(_lastCreatedId) == null)
            {
                statusMessage = "No recently created support found in active Revit document.";
                return false;
            }
            try
            {
                XYZ moveVec = new XYZ(deltaMm.X * MmToFeet, deltaMm.Y * MmToFeet, deltaMm.Z * MmToFeet);
                using (var tx = new Transaction(_doc, "VFR Pipe Support: Reposition"))
                {
                    tx.Start();
                    ElementTransformUtils.MoveElement(_doc, _lastCreatedId, moveVec);
                    tx.Commit();
                }
                statusMessage = string.Format(CultureInfo.InvariantCulture,
                    "Moved last created support by ({0:+0.#;-0.#;0}, {1:+0.#;-0.#;0}, {2:+0.#;-0.#;0}) mm in Revit.",
                    deltaMm.X, deltaMm.Y, deltaMm.Z);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "Revit move error: " + ex.Message;
                return false;
            }
        }

        public bool RotateLastCreatedSupport(double deltaYawDeg, out string statusMessage)
        {
            Element target = (_lastCreatedId != null && _lastCreatedId != ElementId.InvalidElementId)
                ? _doc.GetElement(_lastCreatedId) : null;
            if (target == null)
            {
                statusMessage = "No recently created support found in active Revit document.";
                return false;
            }
            try
            {
                XYZ pivot = XYZ.Zero;
                LocationPoint lp = target.Location as LocationPoint;
                if (lp != null) pivot = lp.Point;
                else
                {
                    BoundingBoxXYZ bb = target.get_BoundingBox(null);
                    if (bb != null) pivot = (bb.Min + bb.Max) * 0.5;
                }

                double radCcw = -deltaYawDeg * Math.PI / 180.0;
                using (var tx = new Transaction(_doc, "VFR Pipe Support: Rotate"))
                {
                    tx.Start();
                    Line zAxis = Line.CreateBound(pivot, pivot + XYZ.BasisZ);
                    ElementTransformUtils.RotateElement(_doc, target.Id, zAxis, radCcw);
                    Parameter pOri = target.LookupParameter(RevitFamilyEngine.P_OrientDeg);
                    if (pOri != null && !pOri.IsReadOnly)
                        pOri.Set(pOri.AsDouble() + deltaYawDeg * Math.PI / 180.0);
                    tx.Commit();
                }

                statusMessage = string.Format(CultureInfo.InvariantCulture,
                    "Rotated last created support by {0:+0.#;-0.#;0}° in Revit.", deltaYawDeg);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "Revit rotate error: " + ex.Message;
                return false;
            }
        }

        public bool SetFastOrbitDisplayMode(bool fastMode, out string statusMessage)
        {
            statusMessage = "Revit uses hardware DirectX graphics natively.";
            return true;
        }

        public PipeContext ReadCurrentPipe(out string statusMessage)
        {
            statusMessage = "Click 'Pick Pipe in Revit' (or 'Pick Linked Pipe') to select any pipe, insulated pipe, or fitting.";
            try
            {
                ICollection<ElementId> selIds = _uidoc.Selection.GetElementIds();
                foreach (ElementId id in selIds)
                {
                    Element el = _doc.GetElement(id);
                    if (UniversalPipeSelectionFilter.IsSupportedPipeElement(el))
                    {
                        PipeContext ctx = ExtractElementPipeContext(_doc, el, null, Transform.Identity, "", out statusMessage);
                        if (ctx != null) return ctx;
                    }
                }
            }
            catch (Exception ex)
            {
                statusMessage = "Error reading selected pipe: " + ex.Message;
            }
            return null;
        }

        public PipeContext PickPipeInteractive(System.Windows.Forms.Form ownerForm, out string statusMessage)
        {
            // Fallback path if called directly without external request-loop
            return ExecutePendingPick(ExternalPickAction.PickHostPipe, out statusMessage);
        }

        public PipeContext ExecutePendingPick(ExternalPickAction action, out string statusMessage)
        {
            statusMessage = "";
            if (_uidoc.ActiveView is ViewSchedule || _uidoc.ActiveView is ViewSheet)
            {
                statusMessage = "Active Revit view is a Sheet/Schedule. Please switch to a 3D, Floor Plan, or Section view to pick a pipe.";
                return null;
            }

            try
            {
                if (action == ExternalPickAction.PickLinkedPipe)
                {
                    Reference pickedLink = _uidoc.Selection.PickObject(
                        ObjectType.LinkedElement,
                        new LinkedPipeSelectionFilter(_doc),
                        "Click any Pipe / Insulated Pipe / Fitting inside a Linked Revit Model (ESC to cancel)");

                    if (pickedLink == null)
                    {
                        statusMessage = "Linked pipe selection cancelled.";
                        return null;
                    }

                    RevitLinkInstance linkInst = _doc.GetElement(pickedLink.ElementId) as RevitLinkInstance;
                    Document linkDoc = linkInst != null ? linkInst.GetLinkDocument() : null;
                    if (linkInst == null || linkDoc == null)
                    {
                        statusMessage = "Could not access linked Revit document.";
                        return null;
                    }

                    Element linkedElem = linkDoc.GetElement(pickedLink.LinkedElementId);
                    if (linkedElem == null)
                    {
                        statusMessage = "Could not resolve selected linked piping element.";
                        return null;
                    }

                    Transform linkXf = linkInst.GetTotalTransform();
                    XYZ ptInLink = pickedLink.GlobalPoint != null ? linkXf.Inverse.OfPoint(pickedLink.GlobalPoint) : null;
                    return ExtractElementPipeContext(linkDoc, linkedElem, ptInLink, linkXf, "[LINK] ", out statusMessage);
                }
                else
                {
                    // In Coarse/Medium views, Revit draws pipes as 1D centerlines where ObjectType.PointOnElement
                    // cannot highlight faces. Automatically use ObjectType.Element so pipes are ALWAYS selectable
                    // in Coarse, Medium, AND Fine views!
                    bool isFineView = _uidoc.ActiveView != null && _uidoc.ActiveView.DetailLevel == ViewDetailLevel.Fine;
                    ObjectType pickType = isFineView ? ObjectType.PointOnElement : ObjectType.Element;
                    string prompt = isFineView
                        ? "Click any Pipe, Insulated Pipe, Fabrication Pipe, or Fitting at exact support location (ESC to cancel)"
                        : "Click any Pipe, Insulated Pipe, Fabrication Pipe, or Fitting (Coarse/Medium view - ESC to cancel)";

                    Reference picked = _uidoc.Selection.PickObject(
                        pickType,
                        new UniversalPipeSelectionFilter(),
                        prompt);

                    if (picked == null)
                    {
                        statusMessage = "Pipe selection cancelled.";
                        return null;
                    }

                    Element el = _doc.GetElement(picked.ElementId);
                    if (el == null)
                    {
                        statusMessage = "Could not resolve selected element.";
                        return null;
                    }

                    XYZ clickPt = (isFineView && picked.GlobalPoint != null) ? picked.GlobalPoint : null;
                    string viewNote = isFineView ? "" : "[Coarse/Med Midpoint] ";
                    return ExtractElementPipeContext(_doc, el, clickPt, Transform.Identity, viewNote, out statusMessage);
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                statusMessage = "Pipe pick cancelled by user (ESC).";
                return null;
            }
            catch (Exception ex)
            {
                statusMessage = "Pick error: " + ex.Message;
                return null;
            }
        }

        private PipeContext ExtractElementPipeContext(Document sourceDoc, Element el, XYZ pickedPointInSource,
            Transform worldTransform, string prefix, out string statusMessage)
        {
            statusMessage = "";
            double insulOverrideMm = 0.0;

            // 1. If user clicked Pipe Insulation (very common in MEP 3D views!), automatically unwrap to host Pipe!
            PipeInsulation pipeIns = el as PipeInsulation;
            if (pipeIns != null)
            {
                insulOverrideMm = Math.Max(0.0, pipeIns.Thickness * FeetToMm);
                Element hostEl = sourceDoc.GetElement(pipeIns.HostElementId);
                if (hostEl != null)
                    el = hostEl;
            }

            // 2. Native Revit Pipe (includes PlaceHolderPipes)
            Pipe pipe = el as Pipe;
            if (pipe != null)
                return ExtractPipeContext(pipe, pickedPointInSource, worldTransform, insulOverrideMm, prefix, out statusMessage);

            // 3. FlexPipe / general MEPCurve
            MEPCurve mepCurve = el as MEPCurve;
            if (mepCurve != null)
                return ExtractMepCurveContext(mepCurve, pickedPointInSource, worldTransform, insulOverrideMm, prefix, out statusMessage);

            // 4. MEP Fabrication Pipework (FabricationPart) or Pipe Fitting / Accessory (FamilyInstance)
            return ExtractConnectorBasedContext(sourceDoc, el, pickedPointInSource, worldTransform, insulOverrideMm, prefix, out statusMessage);
        }

        private PipeContext ExtractPipeContext(Pipe pipe, XYZ pickedPtSource, Transform worldXf,
            double insulOverrideMm, string prefix, out string statusMessage)
        {
            LocationCurve locCurve = pipe.Location as LocationCurve;
            Curve curve = locCurve != null ? locCurve.Curve : null;

            XYZ centerPt = XYZ.Zero;
            XYZ dirVec = XYZ.BasisX;

            if (curve != null)
            {
                XYZ p0 = curve.GetEndPoint(0);
                XYZ p1 = curve.GetEndPoint(1);
                XYZ d = p1 - p0;
                if (d.GetLength() > 1e-6) dirVec = d.Normalize();

                if (pickedPtSource != null)
                {
                    IntersectionResult proj = curve.Project(pickedPtSource);
                    centerPt = proj != null ? proj.XYZPoint : curve.Evaluate(0.5, true);
                }
                else
                {
                    centerPt = curve.Evaluate(0.5, true);
                }
            }

            centerPt = worldXf.OfPoint(centerPt);
            dirVec = worldXf.OfVector(dirVec);
            if (dirVec.GetLength() > 1e-6) dirVec = dirVec.Normalize();
            else dirVec = XYZ.BasisX;

            double nomDiaFt = GetDoubleParam(pipe, BuiltInParameter.RBS_PIPE_DIAMETER_PARAM, 0.5);
            double odFt = GetDoubleParam(pipe, BuiltInParameter.RBS_PIPE_OUTER_DIAMETER, nomDiaFt);
            double insuFt = GetDoubleParam(pipe, BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS, 0.0);

            double boreMm = nomDiaFt * FeetToMm;
            PipeSizeInfo sizeInfo = PipeSizeTable.FromBoreMm(boreMm);
            double odMm = odFt > 1e-4 ? odFt * FeetToMm : sizeInfo.OdMm;
            double insuMm = Math.Max(insulOverrideMm, Math.Max(0, insuFt * FeetToMm));

            string sysName = GetStringParam(pipe, BuiltInParameter.RBS_SYSTEM_NAME_PARAM);
            string typeName = pipe.PipeType != null ? pipe.PipeType.Name : "Pipe";
            string mark = GetStringParam(pipe, BuiltInParameter.ALL_MODEL_MARK);
            string lineLabel = !string.IsNullOrEmpty(mark) ? mark :
                               (!string.IsNullOrEmpty(sysName) ? sysName : typeName);

            var ctx = new PipeContext
            {
                RefNo = pipe.Id.ToString(),
                ElementType = "PIPE",
                ElementName = pipe.Name,
                PipeName = lineLabel,
                BranchName = sysName,
                PipeSpec = typeName,
                NominalBoreMm = boreMm,
                NpsSize = sizeInfo.Nps,
                PipeOdMm = Math.Round(odMm, 1),
                InsulationThicknessMm = Math.Round(insuMm, 1),
                Position = new Vector3D(centerPt.X * FeetToMm, centerPt.Y * FeetToMm, centerPt.Z * FeetToMm),
                Direction = new Vector3D(dirVec.X, dirVec.Y, dirVec.Z).Normalize(),
                MaterialCode = MaterialTable.GuessFromPipeSpec(typeName + " " + sysName)
            };

            statusMessage = string.Format(CultureInfo.InvariantCulture,
                "{0}Picked Revit Pipe [{1}] | NPS {2} (OD {3:0.#}mm) | Insu {4:0}mm | Pos ({5:0}, {6:0}, {7:0})mm",
                prefix, ctx.PipeName, ctx.NpsSize, ctx.PipeOdMm, ctx.InsulationThicknessMm,
                ctx.Position.X, ctx.Position.Y, ctx.Position.Z);
            return ctx;
        }

        private PipeContext ExtractMepCurveContext(MEPCurve mep, XYZ pickedPtSource, Transform worldXf,
            double insulOverrideMm, string prefix, out string statusMessage)
        {
            LocationCurve locCurve = mep.Location as LocationCurve;
            Curve curve = locCurve != null ? locCurve.Curve : null;
            XYZ centerPt = XYZ.Zero;
            XYZ dirVec = XYZ.BasisX;

            if (curve != null)
            {
                if (pickedPtSource != null)
                {
                    IntersectionResult proj = curve.Project(pickedPtSource);
                    centerPt = proj != null ? proj.XYZPoint : curve.Evaluate(0.5, true);
                    double u = proj != null ? proj.Parameter : 0.5;
                    try
                    {
                        Transform deriv = curve.ComputeDerivatives(u, false);
                        if (deriv != null && deriv.BasisX.GetLength() > 1e-6)
                            dirVec = deriv.BasisX.Normalize();
                    }
                    catch
                    {
                        XYZ d = curve.GetEndPoint(1) - curve.GetEndPoint(0);
                        if (d.GetLength() > 1e-6) dirVec = d.Normalize();
                    }
                }
                else
                {
                    centerPt = curve.Evaluate(0.5, true);
                    XYZ d = curve.GetEndPoint(1) - curve.GetEndPoint(0);
                    if (d.GetLength() > 1e-6) dirVec = d.Normalize();
                }
            }

            centerPt = worldXf.OfPoint(centerPt);
            dirVec = worldXf.OfVector(dirVec);
            if (dirVec.GetLength() > 1e-6) dirVec = dirVec.Normalize();
            else dirVec = XYZ.BasisX;

            double nomDiaFt = GetDoubleParam(mep, BuiltInParameter.RBS_PIPE_DIAMETER_PARAM, 0.5);
            double insuFt = GetDoubleParam(mep, BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS, 0.0);
            double boreMm = nomDiaFt * FeetToMm;
            PipeSizeInfo sizeInfo = PipeSizeTable.FromBoreMm(boreMm);
            double insuMm = Math.Max(insulOverrideMm, Math.Max(0, insuFt * FeetToMm));
            string sysName = GetStringParam(mep, BuiltInParameter.RBS_SYSTEM_NAME_PARAM);
            string mark = GetStringParam(mep, BuiltInParameter.ALL_MODEL_MARK);
            string lineLabel = !string.IsNullOrEmpty(mark) ? mark : (!string.IsNullOrEmpty(sysName) ? sysName : mep.Name);

            var ctx = new PipeContext
            {
                RefNo = mep.Id.ToString(),
                ElementType = "PIPE",
                ElementName = mep.Name,
                PipeName = lineLabel,
                BranchName = sysName,
                PipeSpec = mep.Name,
                NominalBoreMm = boreMm,
                NpsSize = sizeInfo.Nps,
                PipeOdMm = Math.Round(sizeInfo.OdMm, 1),
                InsulationThicknessMm = Math.Round(insuMm, 1),
                Position = new Vector3D(centerPt.X * FeetToMm, centerPt.Y * FeetToMm, centerPt.Z * FeetToMm),
                Direction = new Vector3D(dirVec.X, dirVec.Y, dirVec.Z).Normalize(),
                MaterialCode = MaterialTable.GuessFromPipeSpec(mep.Name + " " + sysName)
            };

            statusMessage = string.Format(CultureInfo.InvariantCulture,
                "{0}Picked Pipe Curve [{1}] | NPS {2} (OD {3:0.#}mm) | Pos ({4:0}, {5:0}, {6:0})mm",
                prefix, ctx.PipeName, ctx.NpsSize, ctx.PipeOdMm, ctx.Position.X, ctx.Position.Y, ctx.Position.Z);
            return ctx;
        }

        private PipeContext ExtractConnectorBasedContext(Document sourceDoc, Element el, XYZ pickedPtSource, Transform worldXf,
            double insulOverrideMm, string prefix, out string statusMessage)
        {
            ConnectorManager cm = null;
            if (el is FabricationPart)
                cm = ((FabricationPart)el).ConnectorManager;
            else if (el is FamilyInstance && ((FamilyInstance)el).MEPModel != null)
                cm = ((FamilyInstance)el).MEPModel.ConnectorManager;

            var connectors = new List<Connector>();
            if (cm != null && cm.Connectors != null)
            {
                foreach (Connector c in cm.Connectors)
                {
                    if (c != null && c.Shape == ConnectorProfileType.Round)
                        connectors.Add(c);
                }
            }

            if (connectors.Count == 0)
            {
                statusMessage = "Selected element '" + el.Name + "' has no circular piping connectors.";
                return null;
            }

            XYZ centerPt = connectors[0].Origin;
            XYZ dirVec = connectors[0].CoordinateSystem.BasisZ;
            double diaFt = connectors[0].Radius * 2.0;

            if (connectors.Count >= 2)
            {
                // Straight Fabrication Pipe / Valve / Tee run: project click point onto line between connectors 0 & 1
                XYZ p0 = connectors[0].Origin;
                XYZ p1 = connectors[1].Origin;
                XYZ span = p1 - p0;
                if (span.GetLength() > 1e-4)
                {
                    dirVec = span.Normalize();
                    if (pickedPtSource != null)
                    {
                        double t = (pickedPtSource - p0).DotProduct(dirVec);
                        t = Math.Max(0.0, Math.Min(span.GetLength(), t));
                        centerPt = p0 + dirVec * t;
                    }
                    else
                    {
                        centerPt = (p0 + p1) * 0.5;
                    }
                }
            }
            else if (pickedPtSource != null)
            {
                // Pick connector closest to user click
                Connector best = connectors[0];
                double bestD = best.Origin.DistanceTo(pickedPtSource);
                for (int i = 1; i < connectors.Count; i++)
                {
                    double d = connectors[i].Origin.DistanceTo(pickedPtSource);
                    if (d < bestD) { bestD = d; best = connectors[i]; }
                }
                centerPt = best.Origin;
                dirVec = best.CoordinateSystem.BasisZ;
                diaFt = best.Radius * 2.0;
            }

            centerPt = worldXf.OfPoint(centerPt);
            dirVec = worldXf.OfVector(dirVec);
            if (dirVec.GetLength() > 1e-6) dirVec = dirVec.Normalize();
            else dirVec = XYZ.BasisX;

            double boreMm = diaFt * FeetToMm;
            PipeSizeInfo sizeInfo = PipeSizeTable.FromBoreMm(boreMm);
            double insuFt = GetDoubleParam(el, BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS, 0.0);
            double insuMm = Math.Max(insulOverrideMm, Math.Max(0, insuFt * FeetToMm));
            string sysName = GetStringParam(el, BuiltInParameter.RBS_SYSTEM_NAME_PARAM);
            string mark = GetStringParam(el, BuiltInParameter.ALL_MODEL_MARK);
            string lineLabel = !string.IsNullOrEmpty(mark) ? mark : (!string.IsNullOrEmpty(sysName) ? sysName : el.Name);
            string elemTag = (el is FabricationPart) ? "FAB-PIPE" : "FITTING";

            var ctx = new PipeContext
            {
                RefNo = el.Id.ToString(),
                ElementType = elemTag,
                ElementName = el.Name,
                PipeName = lineLabel,
                BranchName = sysName,
                PipeSpec = el.Name,
                NominalBoreMm = boreMm,
                NpsSize = sizeInfo.Nps,
                PipeOdMm = Math.Round(sizeInfo.OdMm, 1),
                InsulationThicknessMm = Math.Round(insuMm, 1),
                Position = new Vector3D(centerPt.X * FeetToMm, centerPt.Y * FeetToMm, centerPt.Z * FeetToMm),
                Direction = new Vector3D(dirVec.X, dirVec.Y, dirVec.Z).Normalize(),
                MaterialCode = MaterialTable.GuessFromPipeSpec(el.Name + " " + sysName)
            };

            statusMessage = string.Format(CultureInfo.InvariantCulture,
                "{0}Picked {1} [{2}] | NPS {3} (OD {4:0.#}mm) | Insu {5:0}mm | Pos ({6:0}, {7:0}, {8:0})mm",
                prefix, elemTag, ctx.PipeName, ctx.NpsSize, ctx.PipeOdMm, ctx.InsulationThicknessMm,
                ctx.Position.X, ctx.Position.Y, ctx.Position.Z);
            return ctx;
        }

        public List<string> GetAvailableZones()
        {
            var list = new List<string>();
            try
            {
                var levels = new FilteredElementCollector(_doc).OfClass(typeof(Level)).ToElements();
                foreach (Element el in levels)
                {
                    if (!string.IsNullOrEmpty(el.Name))
                        list.Add("LEVEL: " + el.Name);
                }
            }
            catch
            {
            }
            if (list.Count == 0) list.Add("Pipe Supports");
            return list;
        }

        public bool ExecuteBuild(SupportBuildRequest request, SupportBuildResult result, out string statusMessage)
        {
            try
            {
                int famSolidCount;
                string rfaPath;
                FamilyInstance famInst = RevitFamilyEngine.PlaceOrUpdateSupportFamilyInstance(
                    _doc, request, result, EditingInstanceId, out famSolidCount, out rfaPath);

                if (famInst != null)
                {
                    bool wasEdit = (EditingInstanceId != null && EditingInstanceId != ElementId.InvalidElementId);
                    _lastCreatedId = famInst.Id;
                    _uidoc.Selection.SetElementIds(new List<ElementId> { famInst.Id });

                    statusMessage = string.Format(
                        "{0} Parametric Revit Family [{1}] ({2} solids, ElementId: {3}) — all VFR_* parameters are editable in Properties!",
                        wasEdit ? "Updated" : "Created",
                        result.SupportTag, famSolidCount, famInst.Id);
                    return true;
                }

                // Fallback to DirectShape only if Family creation is unavailable
                ElementId createdId = ElementId.InvalidElementId;
                int solidCount = 0;

                using (var tx = new Transaction(_doc, "VFR Pipe Support: " + result.SupportTag))
                {
                    tx.Start();

                    RevitMaterialPalette palette = ResolveMaterialPalette(_doc, request.Standard);
                    List<GeometryObject> solids = RevitSolidFactory.BuildSolids(result.Elements, palette);
                    if (solids.Count == 0)
                    {
                        tx.RollBack();
                        statusMessage = "No valid 3D solids were generated for " + result.SupportTag;
                        return false;
                    }
                    solidCount = solids.Count;

                    DirectShape ds = DirectShape.CreateElement(_doc, new ElementId(BuiltInCategory.OST_PipeAccessory));
                    ds.ApplicationId = "VfrPipeSupport.Revit";
                    ds.ApplicationDataId = result.SupportTag + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    ds.Name = result.SupportTag;
                    ds.SetShape(solids);

                    Parameter pMark = ds.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                    if (pMark != null && !pMark.IsReadOnly)
                        pMark.Set(result.SupportTag);

                    Parameter pComments = ds.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                    if (pComments != null && !pComments.IsReadOnly)
                    {
                        SupportMtoRecord mtoRec = SupportMtoEngine.ExtractFromBuild(request, result, "Model Scan");
                        string comment = string.Format(CultureInfo.InvariantCulture,
                            "{0} (Pg.{1}) | {2} | Pipe: {3} | NPS {4} | Matl: {5} | Member: {6} || {7}",
                            request.Standard.Code, request.Standard.SheetPage, request.Standard.Description,
                            request.Pipe.PipeName, request.Pipe.NpsSize, request.MaterialCode,
                            result.ResolvedDimension != null ? result.ResolvedDimension.MemberSize : "",
                            SupportMtoEngine.SerializeCompactMtoTag(mtoRec));
                        pComments.Set(comment);
                    }

                    createdId = ds.Id;
                    tx.Commit();
                }

                _lastCreatedId = createdId;
                if (createdId != ElementId.InvalidElementId)
                    _uidoc.Selection.SetElementIds(new List<ElementId> { createdId });

                statusMessage = string.Format("Created Revit Pipe Accessory [{0}] with {1} 3D solid(s) (ElementId: {2}).",
                    result.SupportTag, solidCount, createdId);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "Revit build error: " + ex.Message;
                return false;
            }
        }

        public List<SupportMtoRecord> ScanModelSupportsForMto(string targetZone, out string statusMessage)
        {
            var list = new List<SupportMtoRecord>();
            try
            {
                var repo = new StandardSupportRepository();
                var builder = new SupportGeometryBuilder(repo);
                var cfg = new SupportConfig();

                // 1. Scan Parametric Loadable FamilyInstances (all 119 standards)
                var famInstances = new FilteredElementCollector(_doc).OfClass(typeof(FamilyInstance));
                foreach (Element el in famInstances)
                {
                    var fi = el as FamilyInstance;
                    if (fi == null || !RevitFamilyEngine.IsVfrSupportElement(fi)) continue;

                    string comments = GetStringParam(fi, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                    SupportMtoRecord rec = SupportMtoEngine.DeserializeCompactMtoTag(comments);
                    if (rec == null)
                    {
                        SupportBuildRequest req = RevitFamilyEngine.ReadRequestFromInstance(fi, repo);
                        if (req != null && req.Standard != null)
                        {
                            SupportBuildResult res = builder.Build(req, cfg, false);
                            rec = SupportMtoEngine.ExtractFromBuild(req, res, "Live Family Scan");
                        }
                    }
                    if (rec != null) list.Add(rec);
                }

                // 2. Also scan legacy DirectShape supports for backward compatibility
                var collector = new FilteredElementCollector(_doc).OfClass(typeof(DirectShape));
                foreach (Element el in collector)
                {
                    DirectShape ds = el as DirectShape;
                    if (ds == null) continue;
                    if (!string.Equals(ds.ApplicationId, "VfrPipeSupport.Revit", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string comments = GetStringParam(ds, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                    SupportMtoRecord rec = SupportMtoEngine.DeserializeCompactMtoTag(comments);
                    if (rec != null)
                    {
                        list.Add(rec);
                    }
                    else
                    {
                        list.Add(new SupportMtoRecord
                        {
                            SupportTag = ds.Name,
                            LineNumber = "(REVIT-LEGACY)",
                            Source = "Model Scan"
                        });
                    }
                }
                statusMessage = string.Format("Live Scan: {0} active VFR pipe support(s) found in Revit document '{1}'.", list.Count, _doc.Title);
            }
            catch (Exception ex)
            {
                statusMessage = "Revit MTO scan error: " + ex.Message;
            }
            return list;
        }

        internal static RevitMaterialPalette ResolveMaterialPalette(Document doc, SupportStandardDef std)
        {
            string primaryName;
            Color primaryColor;
            GetCategoryMaterialSpec(std != null ? std.Category : SupportCategory.Shoe, out primaryName, out primaryColor);

            return new RevitMaterialPalette
            {
                PrimaryMaterialId = GetOrCreateColoredMaterial(doc, primaryName, primaryColor, 0.45),
                ConcreteMaterialId = GetOrCreateColoredMaterial(doc, "VFR_Support_Concrete", new Color(178, 182, 186), 0.15),
                PtfeMaterialId = GetOrCreateColoredMaterial(doc, "VFR_Support_PTFE", new Color(230, 244, 248), 0.65),
                RubberMaterialId = GetOrCreateColoredMaterial(doc, "VFR_Support_Rubber", new Color(82, 86, 92), 0.20),
                BoltMaterialId = GetOrCreateColoredMaterial(doc, "VFR_Support_Bolts_Galv", new Color(196, 204, 214), 0.60)
            };
        }

        private static void GetCategoryMaterialSpec(SupportCategory category, out string matName, out Color color)
        {
            switch (category)
            {
                case SupportCategory.Anchor:
                    matName = "VFR_Support_Anchor_Red";
                    color = new Color(215, 48, 39);
                    break;
                case SupportCategory.DirectionalStop:
                    matName = "VFR_Support_DirStop_Orange";
                    color = new Color(235, 118, 25);
                    break;
                case SupportCategory.Guide:
                    matName = "VFR_Support_Guide_Yellow";
                    color = new Color(235, 188, 24);
                    break;
                case SupportCategory.Shoe:
                    matName = "VFR_Support_Shoe_Blue";
                    color = new Color(55, 130, 195);
                    break;
                case SupportCategory.RestingStructure:
                    matName = "VFR_Support_RestStruct_Green";
                    color = new Color(46, 165, 92);
                    break;
                case SupportCategory.RestingFoundation:
                    matName = "VFR_Support_RestFdn_Teal";
                    color = new Color(28, 168, 170);
                    break;
                case SupportCategory.RestingConcrete:
                    matName = "VFR_Support_RestConc_Indigo";
                    color = new Color(88, 105, 215);
                    break;
                case SupportCategory.Spring:
                    matName = "VFR_Support_Spring_Purple";
                    color = new Color(156, 78, 175);
                    break;
                case SupportCategory.RiserTrunnion:
                    matName = "VFR_Support_RiserTrun_Magenta";
                    color = new Color(220, 65, 140);
                    break;
                case SupportCategory.FieldSupport:
                    matName = "VFR_Support_Field_Lime";
                    color = new Color(132, 188, 46);
                    break;
                case SupportCategory.ClampAndHardware:
                    matName = "VFR_Support_Hardware_Copper";
                    color = new Color(208, 130, 52);
                    break;
                case SupportCategory.PadBaseAndFoundation:
                default:
                    matName = "VFR_Support_PadBase_Slate";
                    color = new Color(115, 145, 175);
                    break;
            }
        }

        /// <summary>
        /// Gets or creates a dedicated Revit Material with matching Shaded/Consistent Color AND Realistic AppearanceAsset
        /// so supports never render black in any Revit visual style (Shaded, Consistent Colors, or Realistic).
        /// </summary>
        private static ElementId GetOrCreateColoredMaterial(Document doc, string matName, Color rgb, double glossiness)
        {
            try
            {
                Material mat = null;
                var mats = new FilteredElementCollector(doc).OfClass(typeof(Material)).ToElements();
                foreach (Element el in mats)
                {
                    if (string.Equals(el.Name, matName, StringComparison.OrdinalIgnoreCase))
                    {
                        mat = el as Material;
                        break;
                    }
                }

                if (mat == null)
                {
                    ElementId newId = Material.Create(doc, matName);
                    mat = doc.GetElement(newId) as Material;
                }

                if (mat == null) return ElementId.InvalidElementId;

                // Graphics tab (Shaded & Consistent Colors views)
                mat.UseRenderAppearanceForShading = false;
                mat.Color = rgb;
                mat.Transparency = 0;
                mat.Shininess = 64;
                mat.Smoothness = 55;
                mat.SurfaceForegroundPatternColor = rgb;
                mat.CutForegroundPatternColor = rgb;

                // Appearance tab (Realistic view — prevents pitch-black rendering!)
                if (mat.AppearanceAssetId == null || mat.AppearanceAssetId == ElementId.InvalidElementId)
                {
                    ElementId assetId = GetOrCreateColoredAppearanceAsset(doc, "VFR_Asset_" + matName, rgb, glossiness);
                    if (assetId != null && assetId != ElementId.InvalidElementId)
                        mat.AppearanceAssetId = assetId;
                }

                return mat.Id;
            }
            catch
            {
                return ElementId.InvalidElementId;
            }
        }

        private static ElementId GetOrCreateColoredAppearanceAsset(Document doc, string assetName, Color rgb, double glossiness)
        {
            try
            {
                // Reuse if already created
                var existingAssets = new FilteredElementCollector(doc).OfClass(typeof(AppearanceAssetElement)).ToElements();
                AppearanceAssetElement found = null;
                AppearanceAssetElement templateElem = null;

                foreach (Element el in existingAssets)
                {
                    var aae = el as AppearanceAssetElement;
                    if (aae == null) continue;
                    if (string.Equals(aae.Name, assetName, StringComparison.OrdinalIgnoreCase))
                    {
                        found = aae;
                        break;
                    }
                    if (templateElem == null)
                    {
                        Asset ra = aae.GetRenderingAsset();
                        if (ra != null && ra.FindByName("generic_diffuse") != null)
                            templateElem = aae;
                    }
                }

                AppearanceAssetElement target = found;
                if (target == null)
                {
                    if (templateElem != null)
                    {
                        target = templateElem.Duplicate(assetName);
                    }
                    else
                    {
                        // Create from Revit's built-in Generic appearance asset library
                        IList<Asset> libAssets = doc.Application.GetAssets(AssetType.Appearance);
                        Asset genericBase = null;
                        if (libAssets != null)
                        {
                            foreach (Asset a in libAssets)
                            {
                                if (a != null && a.FindByName("generic_diffuse") != null)
                                {
                                    genericBase = a;
                                    break;
                                }
                            }
                        }
                        if (genericBase != null)
                            target = AppearanceAssetElement.Create(doc, assetName, genericBase);
                    }
                }

                if (target == null) return ElementId.InvalidElementId;

                using (var scope = new AppearanceAssetEditScope(doc))
                {
                    Asset editable = scope.Start(target.Id);
                    if (editable != null)
                    {
                        // Clear any texture bitmap so pure diffuse color displays cleanly
                        AssetProperty diffuseProp = editable.FindByName("generic_diffuse");
                        if (diffuseProp != null)
                        {
                            if (diffuseProp.NumberOfConnectedProperties > 0)
                                diffuseProp.RemoveConnectedAsset();

                            var colorProp = diffuseProp as AssetPropertyDoubleArray4d;
                            if (colorProp != null)
                                colorProp.SetValueAsColor(rgb);
                        }

                        var glossProp = editable.FindByName("generic_glossiness") as AssetPropertyDouble;
                        if (glossProp != null)
                            glossProp.Value = glossiness;

                        var reflProp = editable.FindByName("generic_reflectivity_at_0deg") as AssetPropertyDouble;
                        if (reflProp != null)
                            reflProp.Value = 0.2;
                    }
                    scope.Commit(true);
                }

                return target.Id;
            }
            catch
            {
                return ElementId.InvalidElementId;
            }
        }

        private static double GetDoubleParam(Element el, BuiltInParameter bip, double fallback)
        {
            Parameter p = el.get_Parameter(bip);
            if (p != null && p.HasValue && p.StorageType == StorageType.Double)
                return p.AsDouble();
            return fallback;
        }

        private static string GetStringParam(Element el, BuiltInParameter bip)
        {
            Parameter p = el.get_Parameter(bip);
            if (p != null && p.HasValue)
                return p.AsString() ?? p.AsValueString() ?? "";
            return "";
        }
    }
}
