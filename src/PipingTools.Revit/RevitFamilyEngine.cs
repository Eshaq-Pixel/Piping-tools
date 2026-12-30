using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Revit
{
    /// <summary>
    /// Reloads updated 3D solids & subcategories of a VFR Support Family without overwriting user-edited instance parameters.
    /// </summary>
    internal sealed class VfrFamilyLoadOptions : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
        {
            overwriteParameterValues = false;
            return true;
        }

        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            overwriteParameterValues = false;
            return true;
        }
    }

    /// <summary>
    /// Automatically dismisses non-fatal Revit warnings (such as "Elements have duplicate Mark values")
    /// during single and batch VFR Pipe Support placement so Revit never blocks with OK/Cancel popups.
    /// </summary>
    internal sealed class VfrSilentWarningPreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
        {
            try
            {
                IList<FailureMessageAccessor> failures = failuresAccessor.GetFailureMessages();
                for (int i = 0; i < failures.Count; i++)
                {
                    if (failures[i].GetSeverity() == FailureSeverity.Warning)
                        failuresAccessor.DeleteWarning(failures[i]);
                }
            }
            catch { }
            return FailureProcessingResult.Continue;
        }
    }

    /// <summary>
    /// Descriptor for a deterministic Shared Parameter bound on every VFR Parametric Pipe Support Family (all 119 standards).
    /// </summary>
    internal sealed class VfrParamSpec
    {
        public string Name;
        public Guid Guid;
        public ForgeTypeId DataType;
        public ForgeTypeId GroupType;
        public bool Visible;
        public string Description;

        public VfrParamSpec(string name, string guidHexSuffix, ForgeTypeId dataType, ForgeTypeId groupType, string desc, bool visible = true)
        {
            Name = name;
            Guid = new Guid("A2060119-2026-4F00-8900-" + guidHexSuffix.PadLeft(12, '0'));
            DataType = dataType;
            GroupType = groupType;
            Visible = visible;
            Description = desc;
        }
    }

    /// <summary>
    /// Parametric Loadable Revit Family (.rfa / FamilyInstance) Engine for all 119 standards of P0206-000000-VFR-DRW-PD-001.
    /// - Creates real OST_PipeAccessory Loadable Families with color-coded FreeFormElement solids & Subcategories
    /// - Attaches 28 Shared Parameters editable directly in Revit's Properties palette (and schedulable/taggable across all 119 types)
    /// - Automatically regenerates 3D Family geometry live whenever the user modifies any VFR_* parameter in Revit Properties!
    /// </summary>
    public static class RevitFamilyEngine
    {
        private const double FeetToMm = 304.8;
        private const double MmToFeet = 1.0 / 304.8;
        private const double DegToRad = Math.PI / 180.0;
        private const double RadToDeg = 180.0 / Math.PI;

        // Parameter names (editable in Revit Properties palette + Schedulable + Taggable)
        public const string P_StandardCode   = "VFR_StandardCode";
        public const string P_SubType        = "VFR_SubType";
        public const string P_HeightH        = "VFR_Height_H";
        public const string P_SpanA          = "VFR_Span_A";
        public const string P_OffsetB        = "VFR_Offset_B";
        public const string P_ShoeHeightCode = "VFR_ShoeHeightCode";
        public const string P_OrientDeg      = "VFR_Orient_Deg";
        public const string P_RollDeg        = "VFR_Roll_Deg";
        public const string P_MemberSize     = "VFR_MemberSize";
        public const string P_TrunnionSize   = "VFR_TrunnionSize";
        public const string P_LongerShoe     = "VFR_LongerShoe";
        public const string P_IncludePad     = "VFR_IncludeReinfPad";
        public const string P_OvrLengthL     = "VFR_Ovr_Length_L";
        public const string P_OvrWidthW      = "VFR_Ovr_Width_W";
        public const string P_OvrThicknessT  = "VFR_Ovr_Thickness_T";
        public const string P_ClearanceGap   = "VFR_Clearance_Gap";

        public const string P_SupportTag     = "VFR_SupportTag";
        public const string P_PipeLine       = "VFR_PipeLine";
        public const string P_PipeNps        = "VFR_PipeNPS";
        public const string P_PipeOd         = "VFR_PipeOD";
        public const string P_InsulationThk  = "VFR_InsulationThk";
        public const string P_MaterialCode   = "VFR_MaterialCode";
        public const string P_FieldMethod    = "VFR_FieldMethod";
        public const string P_MotherPipeNps  = "VFR_MotherPipeNPS";
        public const string P_AreaNo         = "VFR_AreaNo";
        public const string P_SerialNo       = "VFR_SerialNo";
        public const string P_SheetPage      = "VFR_SheetPage";
        public const string P_SteelWeightKg  = "VFR_SteelWeight_Kg";
        public const string P_StateMeta      = "VFR_StateMeta";

        private const string AutoSyncTxName = "Auto-Sync VFR Support Geometry";

        private static List<VfrParamSpec> _specs;
        private static readonly object _syncLock = new object();
        private static readonly Queue<ElementId> _pendingRegenIds = new Queue<ElementId>();
        private static readonly List<ElementId> _pendingRedoFallbackIds = new List<ElementId>();
        private static readonly HashSet<string> _queuedKeys = new HashSet<string>(StringComparer.Ordinal);
        private static bool _pendingChainUndo;
        private static bool _pendingChainRedo;
        private static bool _isInternalRegenerating;
        private static bool _idlingSubscribed;
        private static UIControlledApplication _uiCtrlApp;

        internal static IList<VfrParamSpec> AllParameterSpecs
        {
            get
            {
                if (_specs == null)
                {
                    _specs = new List<VfrParamSpec>
                    {
                        // Geometry & Parametric Control Group (directly editable in Revit Properties palette)
                        new VfrParamSpec(P_HeightH,        "0001", SpecTypeId.Length,         GroupTypeId.Geometry, "Support Height H (from Pipe CL or BOP per P0206 sheet)"),
                        new VfrParamSpec(P_SpanA,          "0002", SpecTypeId.Length,         GroupTypeId.Geometry, "Frame Span / Cantilever Length A"),
                        new VfrParamSpec(P_OffsetB,        "0003", SpecTypeId.Length,         GroupTypeId.Geometry, "Overhang / Backing Width / Offset B"),
                        new VfrParamSpec(P_OrientDeg,      "0004", SpecTypeId.Angle,          GroupTypeId.Geometry, "Support Plan Rotation around Vertical Z Axis"),
                        new VfrParamSpec(P_RollDeg,        "0005", SpecTypeId.Angle,          GroupTypeId.Geometry, "Support 3D Roll Angle around Pipe Centerline"),
                        new VfrParamSpec(P_SubType,        "0006", SpecTypeId.String.Text,    GroupTypeId.Geometry, "Standard Sub-Type (A, B, C, D, E, F, P, S, T, R, G)"),
                        new VfrParamSpec(P_ShoeHeightCode, "0007", SpecTypeId.String.Text,    GroupTypeId.Geometry, "Shoe Height Code: b (100mm), c (150mm), d (200mm), e (250mm)"),
                        new VfrParamSpec(P_MemberSize,     "0008", SpecTypeId.String.Text,    GroupTypeId.Geometry, "Structural Member Profile Symbol (A3..A25, C10..C30, H10..H30; blank = PDF Auto)"),
                        new VfrParamSpec(P_TrunnionSize,   "0009", SpecTypeId.String.Text,    GroupTypeId.Geometry, "Trunnion / Column Pipe NPS (blank = PDF Auto)"),
                        new VfrParamSpec(P_LongerShoe,     "000A", SpecTypeId.Boolean.YesNo,  GroupTypeId.Geometry, "Use Longer Shoe (L = 450mm / +350mm)"),
                        new VfrParamSpec(P_IncludePad,     "000B", SpecTypeId.Boolean.YesNo,  GroupTypeId.Geometry, "Include 120-deg Curved Reinforcing Pad (P)"),
                        new VfrParamSpec(P_OvrLengthL,     "000C", SpecTypeId.Length,         GroupTypeId.Geometry, "Manual Length L Override (0 = PDF Standard Table Auto)"),
                        new VfrParamSpec(P_OvrWidthW,      "000D", SpecTypeId.Length,         GroupTypeId.Geometry, "Manual Width W/B Override (0 = PDF Standard Table Auto)"),
                        new VfrParamSpec(P_OvrThicknessT,  "000E", SpecTypeId.Length,         GroupTypeId.Geometry, "Manual Plate Thickness T Override (0 = PDF Standard Table Auto)"),
                        new VfrParamSpec(P_ClearanceGap,   "000F", SpecTypeId.Length,         GroupTypeId.Geometry, "Guide / U-Bolt Radial Clearance Gap"),

                        // Identity, Coding & MTO Schedule Group
                        new VfrParamSpec(P_StandardCode,   "0010", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "VFR Pipe Support Standard Code (any of 119 types: S1, GS1, GS6, AS1, RF7, RS84, SF61...)"),
                        new VfrParamSpec(P_SupportTag,     "0011", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Computed P0206 Standard Support Tag"),
                        new VfrParamSpec(P_PipeLine,       "0012", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Host Pipe Line / System Name"),
                        new VfrParamSpec(P_PipeNps,        "0013", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Host Pipe Nominal Size (NPS)"),
                        new VfrParamSpec(P_PipeOd,         "0014", SpecTypeId.Length,         GroupTypeId.IdentityData, "Host Pipe Outside Diameter"),
                        new VfrParamSpec(P_InsulationThk,  "0015", SpecTypeId.Length,         GroupTypeId.IdentityData, "Host Pipe Insulation Thickness"),
                        new VfrParamSpec(P_MaterialCode,   "0016", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Material Code (K=CS, Y=P11, W=P22, X=SS304/316, Z=SS321, L/N=LTCS, O=Alloy825)"),
                        new VfrParamSpec(P_FieldMethod,    "0017", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Field Support Mounting Method: S (Steel) or C (Concrete) for FS1/FS2"),
                        new VfrParamSpec(P_MotherPipeNps,  "0018", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Mother / Header Pipe NPS (for RS61..65, PS2, PS3)"),
                        new VfrParamSpec(P_AreaNo,         "0019", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Plant Area Number"),
                        new VfrParamSpec(P_SerialNo,       "001A", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Support Serial Number"),
                        new VfrParamSpec(P_SheetPage,      "001B", SpecTypeId.Int.Integer,    GroupTypeId.IdentityData, "P0206-000000-VFR-DRW-PD-001 Drawing Sheet Page"),
                        new VfrParamSpec(P_SteelWeightKg,  "001C", SpecTypeId.Number,         GroupTypeId.IdentityData, "Calculated Structural & Hardware Steel Weight (kg)"),
                        new VfrParamSpec(P_StateMeta,      "001D", SpecTypeId.String.Text,    GroupTypeId.IdentityData, "Internal pipe vector & sync state", false)
                    };
                }
                return _specs;
            }
        }

        /// <summary>
        /// Registers live DocumentChanged + Idling hooks so editing ANY VFR_* parameter in Revit's Properties palette
        /// automatically regenerates the 3D Loadable Family geometry, Tag, Weight, and MTO for all 119 standards.
        /// </summary>
        public static void RegisterLiveParameterSync(UIControlledApplication app)
        {
            _uiCtrlApp = app;
            app.ControlledApplication.DocumentChanged += OnDocumentChanged;
        }

        public static void UnregisterLiveParameterSync(UIControlledApplication app)
        {
            try
            {
                app.ControlledApplication.DocumentChanged -= OnDocumentChanged;
                if (_idlingSubscribed)
                {
                    app.Idling -= OnRevitIdling;
                    _idlingSubscribed = false;
                }
            }
            catch
            {
            }
        }

        public static bool IsVfrSupportElement(Element el)
        {
            if (el == null) return false;
            var fi = el as FamilyInstance;
            if (fi != null)
            {
                if (fi.LookupParameter(P_StandardCode) != null) return true;
                if (fi.Symbol != null && fi.Symbol.Family != null &&
                    fi.Symbol.Family.Name != null &&
                    fi.Symbol.Family.Name.StartsWith("VFR_", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            var ds = el as DirectShape;
            if (ds != null && string.Equals(ds.ApplicationId, "VfrPipeSupport.Revit", StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }

        /// <summary>
        /// Creates a new parametric Loadable Family (.rfa) and places a FamilyInstance in projectDoc
        /// (or updates existingInstanceId in place if editing an existing support).
        /// </summary>
        public static FamilyInstance PlaceOrUpdateSupportFamilyInstance(
            Document projectDoc,
            SupportBuildRequest request,
            SupportBuildResult result,
            ElementId existingInstanceId,
            out int solidCount,
            out string savedRfaPath,
            bool isAutoParamSync = false)
        {
            solidCount = 0;
            savedRfaPath = "";
            if (projectDoc == null || request == null || result == null) return null;

            Application app = projectDoc.Application;
            CoordinateFrame worldFrame = CoordinateFrame.FromPipe(request.Pipe, request.RotationDeg);
            double targetYawRad = Math.Atan2(worldFrame.AxisX.Y, worldFrame.AxisX.X);

            FamilyInstance existingInst = (existingInstanceId != null && existingInstanceId != ElementId.InvalidElementId)
                ? projectDoc.GetElement(existingInstanceId) as FamilyInstance
                : null;

            // Use an immutable geometry-hashed Family name so previous Family states are NEVER destructively overwritten.
            // This guarantees 100% instant, rock-solid Revit Ctrl+Z (Undo) & Ctrl+Y (Redo) of 3D geometry AND reuses identical families!
            string familyName = ComputeGeometryFamilyName(request, result, worldFrame);
            Family preloadedFamily = FindFamilyByName(projectDoc, familyName);

            // 1. Build standalone .rfa file outside any projectDoc transaction (only if this exact geometry hash is not loaded yet)
            if (preloadedFamily == null)
            {
                savedRfaPath = BuildSupportFamilyRfa(app, familyName, request, result, worldFrame, out solidCount);
                if (string.IsNullOrEmpty(savedRfaPath) || solidCount == 0)
                    return null;
            }
            else
            {
                solidCount = result.Elements != null ? Math.Max(1, result.Elements.Count) : 1;
            }

            // 2. Load Family (if needed) into projectDoc & place/update FamilyInstance in one atomic Transaction
            _isInternalRegenerating = true;
            try
            {
                FamilyInstance targetInst = null;
                string txTitle = isAutoParamSync
                    ? AutoSyncTxName
                    : ((existingInst != null ? "Update VFR Pipe Support Family: " : "Create VFR Pipe Support Family: ") + result.SupportTag);

                using (var tx = new Transaction(projectDoc, txTitle))
                {
                    tx.Start();
                    FailureHandlingOptions fho = tx.GetFailureHandlingOptions();
                    fho.SetFailuresPreprocessor(new VfrSilentWarningPreprocessor());
                    fho.SetClearAfterRollback(true);
                    tx.SetFailureHandlingOptions(fho);

                    Family loadedFamily = FindFamilyByName(projectDoc, familyName);
                    if (loadedFamily == null)
                    {
                        bool loaded = projectDoc.LoadFamily(savedRfaPath, new VfrFamilyLoadOptions(), out loadedFamily);
                        if (!loaded || loadedFamily == null)
                        {
                            loadedFamily = FindFamilyByName(projectDoc, familyName);
                        }
                    }
                    if (loadedFamily == null)
                    {
                        tx.RollBack();
                        return null;
                    }

                    FamilySymbol symbol = GetFirstSymbol(projectDoc, loadedFamily);
                    if (symbol == null)
                    {
                        tx.RollBack();
                        return null;
                    }
                    if (!symbol.IsActive)
                        symbol.Activate();

                    XYZ targetOrigin = new XYZ(
                        worldFrame.Origin.X * MmToFeet,
                        worldFrame.Origin.Y * MmToFeet,
                        worldFrame.Origin.Z * MmToFeet);

                    if (existingInst != null)
                    {
                        targetInst = existingInst;
                        if (targetInst.GetTypeId() != symbol.Id)
                            targetInst.ChangeTypeId(symbol.Id);

                        // Sync 3D position if changed via Edit dialog
                        LocationPoint lp = targetInst.Location as LocationPoint;
                        if (lp != null)
                        {
                            XYZ moveDelta = targetOrigin - lp.Point;
                            if (moveDelta.GetLength() > 1e-5)
                                ElementTransformUtils.MoveElement(projectDoc, targetInst.Id, moveDelta);
                        }

                        // Sync plan yaw rotation around World Z
                        XYZ hand = targetInst.HandOrientation;
                        double curYawRad = Math.Atan2(hand.Y, hand.X);
                        double deltaYaw = NormalizeRad(targetYawRad - curYawRad);
                        if (Math.Abs(deltaYaw) > 1e-4)
                        {
                            XYZ pivot = targetOrigin;
                            Line zAxis = Line.CreateBound(pivot, pivot + XYZ.BasisZ);
                            ElementTransformUtils.RotateElement(projectDoc, targetInst.Id, zAxis, deltaYaw);
                        }
                    }
                    else
                    {
                        targetInst = projectDoc.Create.NewFamilyInstance(targetOrigin, symbol, StructuralType.NonStructural);
                        projectDoc.Regenerate();

                        // Enforce exact 3D placement coordinate (sub-0.01mm Z accuracy regardless of view/workplane)
                        LocationPoint lp = targetInst.Location as LocationPoint;
                        if (lp != null)
                        {
                            XYZ delta = targetOrigin - lp.Point;
                            if (delta.GetLength() > 1e-5)
                                ElementTransformUtils.MoveElement(projectDoc, targetInst.Id, delta);
                        }

                        if (Math.Abs(targetYawRad) > 1e-5)
                        {
                            Line zAxis = Line.CreateBound(targetOrigin, targetOrigin + XYZ.BasisZ);
                            ElementTransformUtils.RotateElement(projectDoc, targetInst.Id, zAxis, targetYawRad);
                        }
                    }

                    // Write all 28 editable & schedulable parameters + MTO tag onto the FamilyInstance
                    WriteParametersToInstance(targetInst, request, result);

                    tx.Commit();
                }
                return targetInst;
            }
            finally
            {
                _isInternalRegenerating = false;
            }
        }

        /// <summary>
        /// Exports a standalone .rfa Revit Family file for any SupportBuildRequest / SupportBuildResult to the chosen file path.
        /// </summary>
        public static bool ExportStandaloneRfa(Application app, string targetFilePath, SupportBuildRequest req, SupportBuildResult res, out string error)
        {
            error = "";
            try
            {
                CoordinateFrame frame = CoordinateFrame.FromPipe(req.Pipe, req.RotationDeg);
                string famName = Path.GetFileNameWithoutExtension(targetFilePath);
                int sc;
                string builtPath = BuildSupportFamilyRfa(app, famName, req, res, frame, out sc);
                if (string.IsNullOrEmpty(builtPath) || sc == 0)
                {
                    error = "No 3D solids generated for family export.";
                    return false;
                }
                File.Copy(builtPath, targetFilePath, true);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Reconstructs the full SupportBuildRequest from a placed VFR FamilyInstance's live Revit parameters & 3D position.
        /// </summary>
        public static SupportBuildRequest ReadRequestFromInstance(FamilyInstance inst, StandardSupportRepository repo)
        {
            if (inst == null) return null;
            if (repo == null) repo = new StandardSupportRepository();

            string stdCode = ReadStr(inst, P_StandardCode, "GS1").Trim().ToUpperInvariant();
            SupportStandardDef def = repo.GetByCode(stdCode) ?? repo.GetByCode("GS1");

            // Read live 3D world position from FamilyInstance LocationPoint
            Vector3D worldPos = new Vector3D(0, 0, 3000);
            LocationPoint lp = inst.Location as LocationPoint;
            if (lp != null)
            {
                worldPos = new Vector3D(
                    Math.Round(lp.Point.X * FeetToMm, 2),
                    Math.Round(lp.Point.Y * FeetToMm, 2),
                    Math.Round(lp.Point.Z * FeetToMm, 2));
            }

            // Recover stored 3D pipe direction vector from VFR_StateMeta (fallback to FamilyInstance HandOrientation)
            Vector3D pipeDir = new Vector3D(inst.HandOrientation.X, inst.HandOrientation.Y, inst.HandOrientation.Z).Normalize();
            string meta = ReadStr(inst, P_StateMeta, "");
            string origAutoMember = "";
            string origAutoTrunnion = "";
            string origHCode = "";
            double origAutoH = 0.0;
            double origDefaultClr = 0.0;
            if (!string.IsNullOrEmpty(meta))
            {
                // Format: DIR=dx,dy,dz;AMEM=A5;ATRUN=2";ACLR=3;AHC=b;AH=130;HASH=...
                foreach (string token in meta.Split(';'))
                {
                    int eq = token.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = token.Substring(0, eq).Trim();
                    string v = token.Substring(eq + 1).Trim();
                    if (k == "DIR")
                    {
                        string[] xyz = v.Split(',');
                        if (xyz.Length == 3)
                        {
                            double dx = ParseD(xyz[0], 1), dy = ParseD(xyz[1], 0), dz = ParseD(xyz[2], 0);
                            Vector3D cand = new Vector3D(dx, dy, dz);
                            if (cand.Length > 1e-6) pipeDir = cand.Normalize();
                        }
                    }
                    else if (k == "AMEM") origAutoMember = v;
                    else if (k == "ATRUN") origAutoTrunnion = v;
                    else if (k == "ACLR") origDefaultClr = ParseD(v, 0);
                    else if (k == "AHC") origHCode = v;
                    else if (k == "AH") origAutoH = ParseD(v, 0);
                }
            }

            string nps = ReadStr(inst, P_PipeNps, "6\"").Trim();
            PipeSizeInfo pInfo = PipeSizeTable.FromNps(nps);
            double odMm = ReadLenMm(inst, P_PipeOd, pInfo.OdMm);
            if (odMm <= 5.0) odMm = pInfo.OdMm;
            double insuMm = Math.Max(0.0, ReadLenMm(inst, P_InsulationThk, 0.0));

            string memberVal = ReadStr(inst, P_MemberSize, "").Trim().ToUpperInvariant();
            // Only treat MemberSize as a manual override if the user changed it away from the table's auto-resolved symbol
            string memberOvr = (!string.IsNullOrEmpty(memberVal) && !string.Equals(memberVal, origAutoMember, StringComparison.OrdinalIgnoreCase))
                ? memberVal : "";

            string trunVal = ReadStr(inst, P_TrunnionSize, "").Trim();
            string trunOvr = (!string.IsNullOrEmpty(trunVal) && !string.Equals(trunVal, origAutoTrunnion, StringComparison.OrdinalIgnoreCase))
                ? trunVal : "";

            double clrMm = ReadLenMm(inst, P_ClearanceGap, -1.0);
            double clrOvr = (clrMm >= 0.0 && Math.Abs(clrMm - origDefaultClr) > 0.05) ? clrMm : -1.0;

            string hCode = ReadStr(inst, P_ShoeHeightCode, "b").Trim();
            if (string.IsNullOrEmpty(hCode)) hCode = "b";
            else hCode = hCode.Substring(0, 1).ToLowerInvariant();

            double heightH = ReadLenMm(inst, P_HeightH, def.DefaultH > 0 ? def.DefaultH : 500.0);
            double ovrH = 0.0;
            if (def.UsesShoeHeightCode)
            {
                bool userChangedShoeCode = !string.IsNullOrEmpty(origHCode) &&
                    !string.Equals(hCode, origHCode, StringComparison.OrdinalIgnoreCase);
                double codeH = PipeSizeTable.GetShoeHeightFromCode(hCode);
                if (userChangedShoeCode)
                {
                    heightH = codeH;
                }
                else if (Math.Abs(heightH - codeH) > 1.0 && heightH > 30.0)
                {
                    if (Math.Abs(heightH - 100.0) < 1.0) { hCode = "b"; heightH = 100.0; }
                    else if (Math.Abs(heightH - 150.0) < 1.0) { hCode = "c"; heightH = 150.0; }
                    else if (Math.Abs(heightH - 200.0) < 1.0) { hCode = "d"; heightH = 200.0; }
                    else if (Math.Abs(heightH - 250.0) < 1.0) { hCode = "e"; heightH = 250.0; }
                    else ovrH = heightH;
                }
            }
            else if (!def.UsesHeightH && origAutoH > 0 && Math.Abs(heightH - origAutoH) > 1.0 && heightH > 20.0)
            {
                ovrH = heightH;
            }

            var req = new SupportBuildRequest
            {
                Standard = def,
                Pipe = new PipeContext
                {
                    PipeName = ReadStr(inst, P_PipeLine, "PIPE-LINE"),
                    NpsSize = pInfo.Nps,
                    NominalBoreMm = pInfo.DnMm,
                    PipeOdMm = odMm,
                    InsulationThicknessMm = insuMm,
                    Position = worldPos,
                    Direction = pipeDir,
                    MaterialCode = ReadStr(inst, P_MaterialCode, "K")
                },
                AreaNo = ReadStr(inst, P_AreaNo, "100"),
                SerialNo = ReadStr(inst, P_SerialNo, "001"),
                SubType = ReadStr(inst, P_SubType, def.DefaultSubType ?? ""),
                FieldMethod = ReadStr(inst, P_FieldMethod, "S"),
                MaterialCode = ReadStr(inst, P_MaterialCode, "K"),
                ShoeHeightCode = hCode,
                LongerShoe = ReadBool(inst, P_LongerShoe, false),
                IncludeReinfPad = ReadBool(inst, P_IncludePad, false),
                HeightH = Math.Max(30.0, heightH),
                SpanA = Math.Max(50.0, ReadLenMm(inst, P_SpanA, def.DefaultA > 0 ? def.DefaultA : 600.0)),
                OffsetB = Math.Max(0.0, ReadLenMm(inst, P_OffsetB, def.DefaultB > 0 ? def.DefaultB : 200.0)),
                RotationDeg = ReadAngleDeg(inst, P_OrientDeg, 0.0),
                RollDeg = ReadAngleDeg(inst, P_RollDeg, 0.0),
                MotherPipeSize = ReadStr(inst, P_MotherPipeNps, "8\""),
                OverrideMemberSize = memberOvr,
                OverrideTrunnionSize = trunOvr,
                OverrideHeightH = ovrH,
                OverrideLengthL = Math.Max(0.0, ReadLenMm(inst, P_OvrLengthL, 0.0)),
                OverrideWidthB = Math.Max(0.0, ReadLenMm(inst, P_OvrWidthW, 0.0)),
                OverrideThicknessT = Math.Max(0.0, ReadLenMm(inst, P_OvrThicknessT, 0.0)),
                OverrideClearanceMm = clrOvr
            };
            return req;
        }

        #region Internal Family Document Builder & Template Cache

        private static string BuildSupportFamilyRfa(
            Application app,
            string familyName,
            SupportBuildRequest request,
            SupportBuildResult result,
            CoordinateFrame worldFrame,
            out int solidCount)
        {
            solidCount = 0;
            string baseRfa = EnsureBasePipeAccessoryFamily(app);
            if (string.IsNullOrEmpty(baseRfa) || !File.Exists(baseRfa))
                return "";

            string workDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VfrPipeSupport", "GeneratedFamilies");
            if (!Directory.Exists(workDir)) Directory.CreateDirectory(workDir);

            string safeName = MakeSafeRevitName(familyName);
            string targetRfa = Path.Combine(workDir, safeName + ".rfa");
            File.Copy(baseRfa, targetRfa, true);

            Document famDoc = app.OpenDocumentFile(targetRfa);
            try
            {
                using (var tx = new Transaction(famDoc, "Build VFR 3D Support Solids"))
                {
                    tx.Start();

                    // Remove any previous FreeFormElements if present
                    var oldFfes = new FilteredElementCollector(famDoc).OfClass(typeof(FreeFormElement)).ToElementIds();
                    if (oldFfes.Count > 0) famDoc.Delete(oldFfes);

                    // Create color-coded materials & Pipe Accessory subcategories inside Family Document
                    RevitMaterialPalette palette = RevitHostBridge.ResolveMaterialPalette(famDoc, request.Standard);
                    List<TaggedRevitSolid> taggedSolids = RevitSolidFactory.BuildLocalSolidsForFamily(result.Elements, worldFrame, palette);

                    Category parentCat = famDoc.Settings.Categories.get_Item(BuiltInCategory.OST_PipeAccessory);
                    var subCatCache = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);

                    foreach (var ts in taggedSolids)
                    {
                        FreeFormElement ffe = FreeFormElement.Create(famDoc, ts.Solid);
                        if (ffe == null) continue;
                        solidCount++;

                        if (ts.MaterialId != null && ts.MaterialId != ElementId.InvalidElementId)
                        {
                            Parameter pMat = ffe.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                            if (pMat != null && !pMat.IsReadOnly)
                                pMat.Set(ts.MaterialId);
                        }

                        if (parentCat != null && !string.IsNullOrEmpty(ts.SubcategoryName))
                        {
                            Category subCat;
                            if (!subCatCache.TryGetValue(ts.SubcategoryName, out subCat))
                            {
                                if (parentCat.SubCategories.Contains(ts.SubcategoryName))
                                    subCat = parentCat.SubCategories.get_Item(ts.SubcategoryName);
                                else
                                    subCat = famDoc.Settings.Categories.NewSubcategory(parentCat, ts.SubcategoryName);

                                if (subCat != null && ts.MaterialId != null && ts.MaterialId != ElementId.InvalidElementId)
                                {
                                    Material m = famDoc.GetElement(ts.MaterialId) as Material;
                                    if (m != null) subCat.Material = m;
                                }
                                subCatCache[ts.SubcategoryName] = subCat;
                            }
                            if (subCat != null)
                                ffe.Subcategory = subCat;
                        }
                    }

                    // Ensure clean family type named after standard code or tag
                    FamilyManager fm = famDoc.FamilyManager;
                    if (fm.CurrentType == null)
                        fm.NewType("Standard");

                    tx.Commit();
                }

                famDoc.SaveAs(targetRfa, new SaveAsOptions { OverwriteExistingFile = true, Compact = true });
            }
            finally
            {
                famDoc.Close(false);
            }

            // Cleanup Revit backup files (*.0001.rfa)
            CleanupBackupRfas(workDir, safeName);
            return targetRfa;
        }

        /// <summary>
        /// Builds & caches a pre-upgraded Revit base Pipe Accessory .rfa containing all 29 VFR Shared Parameters
        /// so every subsequent support creation takes <40ms and works offline even when Revit's Family Content pack is absent.
        /// </summary>
        private static string EnsureBasePipeAccessoryFamily(Application app)
        {
            string tplDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VfrPipeSupport", "Templates");
            if (!Directory.Exists(tplDir)) Directory.CreateDirectory(tplDir);

            string baseRfa = Path.Combine(tplDir, "VfrPipeAccessoryBase_" + app.VersionNumber + "_v2.rfa");
            if (File.Exists(baseRfa))
                return baseRfa;

            string rftPath = ResolveOrExtractMetricRftTemplate(app, tplDir);
            if (string.IsNullOrEmpty(rftPath) || !File.Exists(rftPath))
                return "";

            string prevSharedFile = app.SharedParametersFilename;
            string vfrSharedFile = EnsureSharedParametersFile(tplDir);
            app.SharedParametersFilename = vfrSharedFile;

            Document famDoc = null;
            try
            {
                DefinitionFile defFile = app.OpenSharedParameterFile();
                DefinitionGroup defGroup = defFile.Groups.get_Item("VFR_PipeSupports") ?? defFile.Groups.Create("VFR_PipeSupports");

                var extDefs = new Dictionary<string, ExternalDefinition>(StringComparer.OrdinalIgnoreCase);
                foreach (var spec in AllParameterSpecs)
                {
                    Definition existing = defGroup.Definitions.get_Item(spec.Name);
                    if (existing == null)
                    {
                        var opt = new ExternalDefinitionCreationOptions(spec.Name, spec.DataType)
                        {
                            GUID = spec.Guid,
                            Visible = spec.Visible,
                            UserModifiable = true,
                            Description = spec.Description
                        };
                        existing = defGroup.Definitions.Create(opt);
                    }
                    if (existing is ExternalDefinition)
                        extDefs[spec.Name] = (ExternalDefinition)existing;
                }

                famDoc = app.NewFamilyDocument(rftPath);
                using (var tx = new Transaction(famDoc, "Initialize VFR Base Pipe Accessory Family"))
                {
                    tx.Start();

                    Category pipeAccCat = famDoc.Settings.Categories.get_Item(BuiltInCategory.OST_PipeAccessory);
                    if (pipeAccCat != null)
                        famDoc.OwnerFamily.FamilyCategory = pipeAccCat;

                    FamilyManager fm = famDoc.FamilyManager;
                    if (fm.CurrentType == null)
                        fm.NewType("Standard");

                    foreach (var spec in AllParameterSpecs)
                    {
                        ExternalDefinition ed;
                        if (extDefs.TryGetValue(spec.Name, out ed) && fm.get_Parameter(spec.Name) == null)
                        {
                            fm.AddParameter(ed, spec.GroupType, true);
                        }
                    }

                    tx.Commit();
                }

                famDoc.SaveAs(baseRfa, new SaveAsOptions { OverwriteExistingFile = true, Compact = true });
                CleanupBackupRfas(tplDir, Path.GetFileNameWithoutExtension(baseRfa));
                return baseRfa;
            }
            finally
            {
                if (famDoc != null) famDoc.Close(false);
                try { if (!string.IsNullOrEmpty(prevSharedFile)) app.SharedParametersFilename = prevSharedFile; } catch { }
            }
        }

        private static string EnsureSharedParametersFile(string dir)
        {
            string path = Path.Combine(dir, "VfrPipeSupport_SharedParameters_v2.txt");
            if (!File.Exists(path))
            {
                File.WriteAllText(path,
                    "# This is a Revit shared parameter file.\r\n" +
                    "# Do not edit manually.\r\n" +
                    "*META\tVERSION\tMINVERSION\r\n" +
                    "META\t2\t1\r\n" +
                    "*GROUP\tID\tNAME\r\n" +
                    "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\tHIDEWHENNOVALUE\r\n",
                    Encoding.UTF8);
            }
            return path;
        }

        private static string ResolveOrExtractMetricRftTemplate(Application app, string cacheDir)
        {
            // 1. Check Revit's configured FamilyTemplatePath first if installed
            try
            {
                string ftDir = app.FamilyTemplatePath;
                if (!string.IsNullOrEmpty(ftDir) && Directory.Exists(ftDir))
                {
                    string[] preferred =
                    {
                        "Metric Generic Model.rft",
                        "Generic Model.rft",
                        "Metric_Generic_Model-ENU.rft"
                    };
                    foreach (string name in preferred)
                    {
                        string[] hits = Directory.GetFiles(ftDir, name, SearchOption.AllDirectories);
                        if (hits.Length > 0) return hits[0];
                    }
                }
            }
            catch
            {
            }

            // 2. Extract self-contained embedded Metric_Generic_Model-ENU.rft resource
            string extracted = Path.Combine(cacheDir, "VfrMetricGenericModel.rft");
            if (File.Exists(extracted) && new FileInfo(extracted).Length > 50000)
                return extracted;

            Assembly asm = typeof(RevitFamilyEngine).Assembly;
            foreach (string resName in asm.GetManifestResourceNames())
            {
                if (resName.EndsWith("VfrMetricGenericModel.rft.gz", StringComparison.OrdinalIgnoreCase))
                {
                    using (Stream gzIn = asm.GetManifestResourceStream(resName))
                    using (var gz = new GZipStream(gzIn, CompressionMode.Decompress))
                    using (FileStream fs = File.Create(extracted))
                    {
                        gz.CopyTo(fs);
                    }
                    return extracted;
                }
            }
            return "";
        }

        #endregion

        #region Parameter Read / Write & Live Properties Regeneration

        private static void WriteParametersToInstance(FamilyInstance inst, SupportBuildRequest req, SupportBuildResult res)
        {
            if (inst == null || req == null || res == null) return;

            SupportDimensionRow dim = res.ResolvedDimension ?? new SupportDimensionRow();
            SupportMtoRecord mtoRec = SupportMtoEngine.ExtractFromBuild(req, res, "Model Scan");

            double tableOrReqH = req.Standard.UsesShoeHeightCode
                ? PipeSizeTable.GetShoeHeightFromCode(req.ShoeHeightCode)
                : (req.Standard.UsesHeightH ? req.HeightH : (dim.H > 0 ? dim.H : req.HeightH));
            double effH = req.OverrideHeightH > 0 ? req.OverrideHeightH : tableOrReqH;
            double defaultClr = (req.Standard.Code == "GS1" || req.Standard.Code == "GS3" || req.Standard.Code == "GS6" ||
                                 req.Standard.Code == "GS8" || req.Standard.Code == "GS9" || req.Standard.Code == "GS35" ||
                                 req.Standard.Code == "GS36" || req.Standard.Code == "GF31" || req.Standard.Code == "GF33" ||
                                 req.Standard.Code == "DF35" || req.Standard.Code == "DS31" || req.Standard.Code == "DS32" ||
                                 req.Standard.Code == "RS84" || req.Standard.Code == "RS44") ? 3.0 : 0.0;
            double effClr = req.OverrideClearanceMm >= 0 ? req.OverrideClearanceMm : defaultClr;

            SetLenMm(inst, P_HeightH, effH);
            SetLenMm(inst, P_SpanA, req.SpanA);
            SetLenMm(inst, P_OffsetB, req.OffsetB);
            SetAngleDeg(inst, P_OrientDeg, req.RotationDeg);
            SetAngleDeg(inst, P_RollDeg, req.RollDeg);
            SetStr(inst, P_SubType, req.SubType ?? "");
            SetStr(inst, P_ShoeHeightCode, req.ShoeHeightCode ?? "b");
            SetStr(inst, P_MemberSize, dim.MemberSize ?? "");
            SetStr(inst, P_TrunnionSize, dim.TrunnionSize ?? "");
            SetBool(inst, P_LongerShoe, req.LongerShoe);
            SetBool(inst, P_IncludePad, req.IncludeReinfPad);
            SetLenMm(inst, P_OvrLengthL, req.OverrideLengthL);
            SetLenMm(inst, P_OvrWidthW, req.OverrideWidthB);
            SetLenMm(inst, P_OvrThicknessT, req.OverrideThicknessT);
            SetLenMm(inst, P_ClearanceGap, effClr);

            SetStr(inst, P_StandardCode, req.Standard.Code);
            SetStr(inst, P_SupportTag, res.SupportTag);
            SetStr(inst, P_PipeLine, req.Pipe.PipeName ?? "");
            SetStr(inst, P_PipeNps, req.Pipe.NpsSize ?? "");
            SetLenMm(inst, P_PipeOd, req.Pipe.PipeOdMm);
            SetLenMm(inst, P_InsulationThk, req.Pipe.InsulationThicknessMm);
            SetStr(inst, P_MaterialCode, req.MaterialCode ?? "K");
            SetStr(inst, P_FieldMethod, req.FieldMethod ?? "S");
            SetStr(inst, P_MotherPipeNps, req.MotherPipeSize ?? "");
            SetStr(inst, P_AreaNo, req.AreaNo ?? "100");
            SetStr(inst, P_SerialNo, req.SerialNo ?? "001");
            SetInt(inst, P_SheetPage, req.Standard.SheetPage);
            SetNum(inst, P_SteelWeightKg, mtoRec.TotalSteelWeightKg);

            // Standard Revit Mark & Comments (MTO Scanner compatibility)
            Parameter pMark = inst.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            if (pMark != null && !pMark.IsReadOnly)
                pMark.Set(res.SupportTag);

            Parameter pComments = inst.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            if (pComments != null && !pComments.IsReadOnly)
            {
                string comment = string.Format(CultureInfo.InvariantCulture,
                    "{0} (Pg.{1}) | {2} | Pipe: {3} | NPS {4} | Matl: {5} | Member: {6} || {7}",
                    req.Standard.Code, req.Standard.SheetPage, req.Standard.Description,
                    req.Pipe.PipeName, req.Pipe.NpsSize, req.MaterialCode,
                    dim.MemberSize ?? "",
                    SupportMtoEngine.SerializeCompactMtoTag(mtoRec));
                pComments.Set(comment);
            }

            // Store pipe direction + auto baseline + live parameter fingerprint so DocumentChanged detects user edits cleanly
            Vector3D d = req.Pipe.Direction.Normalize();
            string autoMem = string.IsNullOrEmpty(req.OverrideMemberSize) ? (dim.MemberSize ?? "") : "";
            string autoTrun = string.IsNullOrEmpty(req.OverrideTrunnionSize) ? (dim.TrunnionSize ?? "") : "";
            double autoBaseH = req.OverrideHeightH > 0 ? 0.0 : tableOrReqH;
            string hash = ComputeUserEditableFingerprint(inst);
            string meta = string.Format(CultureInfo.InvariantCulture,
                "DIR={0:0.#####},{1:0.#####},{2:0.#####};AMEM={3};ATRUN={4};ACLR={5:0.##};AHC={6};AH={7:0.##};HASH={8}",
                d.X, d.Y, d.Z, autoMem, autoTrun, defaultClr, req.ShoeHeightCode ?? "b", autoBaseH, hash);
            SetStr(inst, P_StateMeta, meta);
        }

        private static string ComputeUserEditableFingerprint(FamilyInstance inst)
        {
            var sb = new StringBuilder();
            sb.Append(ReadStr(inst, P_StandardCode, "")).Append('|');
            sb.Append(ReadStr(inst, P_SubType, "")).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_HeightH, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_SpanA, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_OffsetB, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadAngleDeg(inst, P_OrientDeg, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadAngleDeg(inst, P_RollDeg, 0), 1)).Append('|');
            sb.Append(ReadStr(inst, P_ShoeHeightCode, "")).Append('|');
            sb.Append(ReadStr(inst, P_MemberSize, "")).Append('|');
            sb.Append(ReadStr(inst, P_TrunnionSize, "")).Append('|');
            sb.Append(ReadBool(inst, P_LongerShoe, false) ? '1' : '0').Append('|');
            sb.Append(ReadBool(inst, P_IncludePad, false) ? '1' : '0').Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_OvrLengthL, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_OvrWidthW, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_OvrThicknessT, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_ClearanceGap, 0), 1)).Append('|');
            sb.Append(ReadStr(inst, P_PipeNps, "")).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_PipeOd, 0), 1)).Append('|');
            sb.Append(Math.Round(ReadLenMm(inst, P_InsulationThk, 0), 1)).Append('|');
            sb.Append(ReadStr(inst, P_MaterialCode, "")).Append('|');
            sb.Append(ReadStr(inst, P_FieldMethod, "")).Append('|');
            sb.Append(ReadStr(inst, P_MotherPipeNps, "")).Append('|');
            sb.Append(ReadStr(inst, P_AreaNo, "")).Append('|');
            sb.Append(ReadStr(inst, P_SerialNo, ""));
            return sb.ToString();
        }

        internal static string ExtractStoredHash(FamilyInstance inst)
        {
            string meta = ReadStr(inst, P_StateMeta, "");
            int idx = meta.IndexOf("HASH=", StringComparison.Ordinal);
            return idx >= 0 ? meta.Substring(idx + 5) : "";
        }

        private static void OnDocumentChanged(object sender, Autodesk.Revit.DB.Events.DocumentChangedEventArgs e)
        {
            if (_isInternalRegenerating || e == null) return;
            try
            {
                Document doc = e.GetDocument();
                if (doc == null || doc.IsFamilyDocument) return;

                Autodesk.Revit.DB.Events.UndoOperation op = e.Operation;

                // 1. NEVER re-trigger family regeneration during Ctrl+Z (Undo)!
                // If Revit just single-stepped undo on AutoSyncTxName (the automatic geometry sync transaction after a
                // Properties-palette edit), chain one automatic Undo so the preceding parameter change is undone together!
                if (op == Autodesk.Revit.DB.Events.UndoOperation.TransactionUndone)
                {
                    IList<string> undoneNames = e.GetTransactionNames();
                    bool singleAutoSyncUndone = undoneNames != null &&
                        undoneNames.Count == 1 &&
                        string.Equals(undoneNames[0], AutoSyncTxName, StringComparison.Ordinal);

                    lock (_syncLock)
                    {
                        _pendingRegenIds.Clear();
                        _queuedKeys.Clear();
                        _pendingRedoFallbackIds.Clear();
                        _pendingChainRedo = false;
                        if (singleAutoSyncUndone)
                        {
                            _pendingChainUndo = true;
                            EnsureIdlingSubscribedLocked();
                        }
                    }
                    return;
                }

                // 2. Handle Ctrl+Y (Redo): if the user redid a Properties-palette parameter edit without AutoSyncTxName,
                // chain Redo (or fallback to regenerating) so 3D geometry & parameters stay 100% synchronized.
                if (op == Autodesk.Revit.DB.Events.UndoOperation.TransactionRedone)
                {
                    IList<string> redoneNames = e.GetTransactionNames();
                    bool alreadyContainsAutoSync = false;
                    if (redoneNames != null)
                    {
                        foreach (string tn in redoneNames)
                        {
                            if (string.Equals(tn, AutoSyncTxName, StringComparison.Ordinal))
                            {
                                alreadyContainsAutoSync = true;
                                break;
                            }
                        }
                    }
                    if (alreadyContainsAutoSync) return;

                    ICollection<ElementId> redoModIds = e.GetModifiedElementIds();
                    if (redoModIds == null || redoModIds.Count == 0) return;

                    var mismatchedIds = new List<ElementId>();
                    foreach (ElementId id in redoModIds)
                    {
                        FamilyInstance fi = doc.GetElement(id) as FamilyInstance;
                        if (fi == null || fi.LookupParameter(P_StandardCode) == null) continue;
                        if (!string.Equals(ComputeUserEditableFingerprint(fi), ExtractStoredHash(fi), StringComparison.Ordinal))
                            mismatchedIds.Add(id);
                    }

                    if (mismatchedIds.Count > 0)
                    {
                        lock (_syncLock)
                        {
                            _pendingChainRedo = true;
                            foreach (ElementId mid in mismatchedIds)
                                _pendingRedoFallbackIds.Add(mid);
                            EnsureIdlingSubscribedLocked();
                        }
                    }
                    return;
                }

                if (op != Autodesk.Revit.DB.Events.UndoOperation.TransactionCommitted)
                    return;

                // 3. Normal committed edit (e.g., user modified VFR_* parameter in Revit's Properties palette)
                ICollection<ElementId> modIds = e.GetModifiedElementIds();
                if (modIds == null || modIds.Count == 0) return;

                bool addedAny = false;
                foreach (ElementId id in modIds)
                {
                    FamilyInstance fi = doc.GetElement(id) as FamilyInstance;
                    if (fi == null || fi.LookupParameter(P_StandardCode) == null) continue;

                    string curHash = ComputeUserEditableFingerprint(fi);
                    string oldHash = ExtractStoredHash(fi);
                    if (!string.Equals(curHash, oldHash, StringComparison.Ordinal))
                    {
                        lock (_syncLock)
                        {
                            string key = id.ToString();
                            if (!_queuedKeys.Contains(key))
                            {
                                _queuedKeys.Add(key);
                                _pendingRegenIds.Enqueue(id);
                                addedAny = true;
                            }
                        }
                    }
                }

                if (addedAny)
                {
                    lock (_syncLock)
                    {
                        EnsureIdlingSubscribedLocked();
                    }
                }
            }
            catch
            {
            }
        }

        private static void EnsureIdlingSubscribedLocked()
        {
            if (_uiCtrlApp != null && !_idlingSubscribed)
            {
                _uiCtrlApp.Idling += OnRevitIdling;
                _idlingSubscribed = true;
            }
        }

        private static void OnRevitIdling(object sender, IdlingEventArgs e)
        {
            UIApplication uiApp = sender as UIApplication;
            if (uiApp == null || uiApp.ActiveUIDocument == null || uiApp.ActiveUIDocument.Document == null)
                return;

            Document doc = uiApp.ActiveUIDocument.Document;
            if (doc.IsModifiable) return;

            bool doChainUndo;
            bool doChainRedo;
            List<ElementId> redoFallbacks = new List<ElementId>();
            List<ElementId> batch = new List<ElementId>();
            lock (_syncLock)
            {
                doChainUndo = _pendingChainUndo;
                doChainRedo = _pendingChainRedo;
                _pendingChainUndo = false;
                _pendingChainRedo = false;

                if (_pendingRedoFallbackIds.Count > 0)
                {
                    redoFallbacks.AddRange(_pendingRedoFallbackIds);
                    _pendingRedoFallbackIds.Clear();
                }

                while (_pendingRegenIds.Count > 0)
                    batch.Add(_pendingRegenIds.Dequeue());
                _queuedKeys.Clear();

                if (_uiCtrlApp != null && _idlingSubscribed)
                {
                    _uiCtrlApp.Idling -= OnRevitIdling;
                    _idlingSubscribed = false;
                }
            }

            if (doChainUndo)
            {
                try
                {
                    RevitCommandId undoCmd = RevitCommandId.LookupPostableCommandId(PostableCommand.Undo);
                    if (undoCmd != null && uiApp.CanPostCommand(undoCmd))
                    {
                        uiApp.PostCommand(undoCmd);
                        return;
                    }
                }
                catch
                {
                }
            }

            if (doChainRedo)
            {
                try
                {
                    RevitCommandId redoCmd = RevitCommandId.LookupPostableCommandId(PostableCommand.Redo);
                    if (redoCmd != null && uiApp.CanPostCommand(redoCmd))
                    {
                        uiApp.PostCommand(redoCmd);
                        return;
                    }
                }
                catch
                {
                }
                foreach (ElementId rid in redoFallbacks)
                    batch.Add(rid);
            }

            if (batch.Count == 0) return;

            var repo = new StandardSupportRepository();
            var builder = new SupportGeometryBuilder(repo);
            var cfg = new SupportConfig();

            foreach (ElementId id in batch)
            {
                try
                {
                    FamilyInstance fi = doc.GetElement(id) as FamilyInstance;
                    if (fi == null || fi.LookupParameter(P_StandardCode) == null) continue;

                    string curHash = ComputeUserEditableFingerprint(fi);
                    if (string.Equals(curHash, ExtractStoredHash(fi), StringComparison.Ordinal))
                        continue;

                    SupportBuildRequest updatedReq = ReadRequestFromInstance(fi, repo);
                    if (updatedReq == null || updatedReq.Standard == null) continue;

                    SupportBuildResult updatedRes = builder.Build(updatedReq, cfg, false);
                    int sc;
                    string rfa;
                    PlaceOrUpdateSupportFamilyInstance(doc, updatedReq, updatedRes, fi.Id, out sc, out rfa, true);
                }
                catch
                {
                }
            }
        }

        #endregion

        #region Helpers

        private static string ComputeGeometryFamilyName(SupportBuildRequest req, SupportBuildResult res, CoordinateFrame worldFrame)
        {
            string tag = (res != null && !string.IsNullOrEmpty(res.SupportTag)) ? res.SupportTag : "SUPPORT";
            Vector3D pDir = (req != null && req.Pipe != null) ? req.Pipe.Direction.Normalize() : new Vector3D(1, 0, 0);
            var keySb = new StringBuilder(192);
            if (req != null)
            {
                keySb.Append(req.Standard != null ? req.Standard.Code : "").Append('|');
                keySb.Append(req.SubType ?? "").Append('|');
                keySb.Append(Math.Round(req.HeightH, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.SpanA, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.OffsetB, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.RotationDeg, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.RollDeg, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(req.ShoeHeightCode ?? "").Append('|');
                keySb.Append(req.MaterialCode ?? "").Append('|');
                keySb.Append(req.FieldMethod ?? "").Append('|');
                keySb.Append(req.LongerShoe ? '1' : '0').Append(req.IncludeReinfPad ? '1' : '0').Append('|');
                keySb.Append(req.MotherPipeSize ?? "").Append('|');
                keySb.Append(req.OverrideMemberSize ?? "").Append('|');
                keySb.Append(req.OverrideTrunnionSize ?? "").Append('|');
                keySb.Append(Math.Round(req.OverrideHeightH, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.OverrideLengthL, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.OverrideWidthB, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.OverrideThicknessT, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                keySb.Append(Math.Round(req.OverrideClearanceMm, 2).ToString(CultureInfo.InvariantCulture)).Append('|');
                if (req.Pipe != null)
                {
                    keySb.Append(req.Pipe.NpsSize ?? "").Append('|');
                    keySb.Append(Math.Round(req.Pipe.PipeOdMm, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                    keySb.Append(Math.Round(req.Pipe.InsulationThicknessMm, 1).ToString(CultureInfo.InvariantCulture)).Append('|');
                    keySb.Append(req.Pipe.IsVertical ? 'V' : 'H').Append('|');
                }
                keySb.Append(Math.Round(pDir.Z, 4).ToString(CultureInfo.InvariantCulture));
            }

            // 32-bit FNV-1a deterministic geometry hash
            uint hash = 2166136261u;
            string s = keySb.ToString();
            for (int i = 0; i < s.Length; i++)
            {
                hash ^= s[i];
                hash *= 16777619u;
            }
            string hashHex = hash.ToString("X8", CultureInfo.InvariantCulture);
            return MakeSafeRevitName("VFR_" + tag + "_" + hashHex);
        }

        private static string AllocateUniqueFamilyName(Document doc, string tag)
        {
            string baseName = MakeSafeRevitName("VFR_" + (string.IsNullOrEmpty(tag) ? "SUPPORT" : tag));
            if (FindFamilyByName(doc, baseName) == null)
                return baseName;
            for (int i = 2; i <= 999; i++)
            {
                string cand = baseName + "_" + i;
                if (FindFamilyByName(doc, cand) == null) return cand;
            }
            return baseName + "_" + Guid.NewGuid().ToString("N").Substring(0, 5);
        }

        private static Family FindFamilyByName(Document doc, string name)
        {
            var col = new FilteredElementCollector(doc).OfClass(typeof(Family));
            foreach (Element e in col)
            {
                var f = e as Family;
                if (f != null && string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
                    return f;
            }
            return null;
        }

        private static FamilySymbol GetFirstSymbol(Document doc, Family fam)
        {
            foreach (ElementId sid in fam.GetFamilySymbolIds())
            {
                var sym = doc.GetElement(sid) as FamilySymbol;
                if (sym != null) return sym;
            }
            return null;
        }

        internal static string MakeSafeRevitName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "VFR_SUPPORT";
            char[] forbidden = { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~', '"', '/', '*', '\r', '\n', '\t' };
            string s = raw.Trim();
            foreach (char c in forbidden) s = s.Replace(c.ToString(), "-");
            while (s.Contains("--")) s = s.Replace("--", "-");
            return s.Trim('-');
        }

        private static void CleanupBackupRfas(string dir, string baseName)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, baseName + ".0*.rfa"))
                    File.Delete(f);
            }
            catch
            {
            }
        }

        private static double NormalizeRad(double a)
        {
            while (a > Math.PI) a -= 2.0 * Math.PI;
            while (a < -Math.PI) a += 2.0 * Math.PI;
            return a;
        }

        private static void SetStr(Element e, string name, string val)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String)
                p.Set(val ?? "");
        }

        private static void SetLenMm(Element e, string name, double mm)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Double)
                p.Set(mm * MmToFeet);
        }

        private static void SetAngleDeg(Element e, string name, double deg)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Double)
                p.Set(deg * DegToRad);
        }

        private static void SetNum(Element e, string name, double num)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Double)
                p.Set(num);
        }

        private static void SetInt(Element e, string name, int val)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Integer)
                p.Set(val);
        }

        private static void SetBool(Element e, string name, bool val)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Integer)
                p.Set(val ? 1 : 0);
        }

        private static string ReadStr(Element e, string name, string fallback)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && p.StorageType == StorageType.String)
            {
                string s = p.AsString();
                if (s != null) return s;
            }
            return fallback;
        }

        private static double ReadLenMm(Element e, string name, double fallbackMm)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && p.StorageType == StorageType.Double)
                return p.AsDouble() * FeetToMm;
            return fallbackMm;
        }

        private static double ReadAngleDeg(Element e, string name, double fallbackDeg)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && p.StorageType == StorageType.Double)
                return p.AsDouble() * RadToDeg;
            return fallbackDeg;
        }

        private static bool ReadBool(Element e, string name, bool fallback)
        {
            Parameter p = e.LookupParameter(name);
            if (p != null && p.StorageType == StorageType.Integer)
                return p.AsInteger() != 0;
            return fallback;
        }

        private static double ParseD(string s, double fallback)
        {
            double v;
            return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        #endregion
    }
}
