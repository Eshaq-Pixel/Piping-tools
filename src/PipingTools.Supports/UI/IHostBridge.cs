using System;
using System.Collections.Generic;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Interactive selection actions that require closing a modal dialog (Autodesk Revit)
    /// so the host 3D viewport regains full Win32 focus before PickObject runs.
    /// </summary>
    public enum ExternalPickAction
    {
        None = 0,
        PickHostPipe = 1,
        PickLinkedPipe = 2
    }

    /// <summary>
    /// Optional interface implemented by modal host bridges (Autodesk Revit 2024/2025)
    /// to execute native viewport picking cleanly outside WinForms ShowDialog().
    /// </summary>
    public interface IExternalPickHost
    {
        ExternalPickAction PendingPickAction { get; set; }
        string SecondaryPickButtonText { get; }
        PipeContext ExecutePendingPick(ExternalPickAction action, out string statusMessage);
    }

    /// <summary>
    /// Optional interface implemented by live modeless CAD hosts (AVEVA PDMS 12.1 SP4 & AVEVA E3D)
    /// to select, pick in 3D, load into the 4-View UI, and update previously placed pipe supports in place.
    /// </summary>
    public interface ISupportEditHost
    {
        event Action<SupportBuildRequest, string> ExistingSupportLoadedForEdit;
        string LastCreatedSupportRef { get; }
        string LastCreatedAttaRef { get; }
        SupportBuildRequest TryReadSelectedSupportForEdit(VfrPipeSupport.Core.Data.StandardSupportRepository repo, out string statusMessage);
        void StartInteractiveSupportEditPick(VfrPipeSupport.Core.Data.StandardSupportRepository repo, out string statusMessage);
        void CancelSupportEditPick();
        bool DeleteSelectedSupportOrAtta(out string deletedTag, out string statusMessage);
        bool RepairNullSprefAttas(out string statusMessage);
        bool Set3DSupportTagsVisible(bool visible, string targetZone, out string statusMessage);
    }

    /// <summary>
    /// Represents a selectable PDMS / E3D hierarchy scope entry (All MDB, Active CE, SITE, or ZONE)
    /// for Line Class Coloring, RVM/NWD Export, and 3D BIM IFC Export.
    /// </summary>
    public sealed class PdmsScopeItem
    {
        public string Kind { get; set; }         // "ALL", "CE", "SITE", "ZONE"
        public string SiteName { get; set; }     // Owning SITE name (for ZONE items)
        public string PdmsExpr { get; set; }     // "" for ALL, "/SITE-NAME", "/ZONE-NAME", or "=dbref"
        public string DisplayText { get; set; }

        public override string ToString()
        {
            return DisplayText ?? PdmsExpr ?? "";
        }
    }

    /// <summary>
    /// Optional interface implemented by AVEVA PDMS 12.1 SP4 &amp; AVEVA E3D bridges to color pipes by Line Class (PSPEC),
    /// export colored RVM / NWD models for Navisworks, and export 3D BIM Piping .IFC models.
    /// </summary>
    public interface INwdLineClassHost
    {
        List<string> GetAvailablePipingSites();
        List<PdmsScopeItem> GetAvailableSitesAndZones();
        string GetActiveCeScopeExpression(out string displayLabel);
        List<VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem> ScanPipingLineClasses(string siteScope, out string statusMessage);
        bool ApplyLineClassColorsIn3DView(
            IList<VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem> pipes,
            IDictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb> classColors,
            out string statusMessage);
        bool ExportColoredRvmAndNwd(
            string siteScope,
            string targetRvmOrNwdPath,
            IList<VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem> pipes,
            IDictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb> classColors,
            out string statusMessage);
        bool ExportPipingIfc(
            string siteOrCeScope,
            string targetIfcPath,
            IList<VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem> pipes,
            IDictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb> classColors,
            VfrPipeSupport.Core.Engine.PdmsIfcExportOptions options,
            out VfrPipeSupport.Core.Engine.PdmsIfcExportStats stats,
            out string statusMessage);
        List<VfrPipeSupport.Core.Engine.ScannedAttaSupportItem> ScanPipeAttasForAutoSupport(
            string scopeExpr,
            string targetSupportZone,
            out string statusMessage);
        List<VfrPipeSupport.Core.Engine.ScannedStructureSurface> ScanStructureSurfacesForAutoHeight(
            double minXMm, double maxXMm, double minYMm, double maxYMm, double minZMm, double maxZMm,
            out string statusMessage);
    }

    /// <summary>
    /// Host bridge implemented by PDMS 12.1 SP4, AVEVA E3D 2.10/3.1, Autodesk Revit 2024/2025, and Standalone Preview runner.
    /// </summary>
    public interface IHostBridge
    {
        string HostName { get; }
        bool IsE3d { get; }
        bool IsConnected { get; }
        bool SupportsInteractive3DPick { get; }

        /// <summary>Fired automatically whenever the user clicks a pipe/component in PDMS/E3D or picks a 3D point.</summary>
        event Action<PipeContext, string> ActivePipeChanged;

        /// <summary>Enables or disables automatic live CE selection tracking in the host CAD session.</summary>
        void SetLiveTracking(bool enabled);

        /// <summary>Reads active Current Element (CE) pipe attributes from PDMS/E3D/Revit.</summary>
        PipeContext ReadCurrentPipe(out string statusMessage);

        /// <summary>Lists existing ZONEs in the current MDB for target selection.</summary>
        List<string> GetAvailableZones();

        /// <summary>Executes the generated support build inside the host CAD/BIM application (PDMS, E3D, or Revit).</summary>
        bool ExecuteBuild(SupportBuildRequest request, SupportBuildResult result, out string statusMessage);

        /// <summary>Optional hook invoked with the owner form before interactive picking (used by Revit PickObject).</summary>
        PipeContext PickPipeInteractive(System.Windows.Forms.Form ownerForm, out string statusMessage);

        /// <summary>Activates native 3D point-on-pipe picker (PDMS EDGPACKET) so user clicks exact support coordinate on any tube.</summary>
        void StartInteractive3DPointPick(out string statusMessage);

        /// <summary>Draws a temporary 3D crosshair & tag preview marker in PDMS/E3D at the pending support location.</summary>
        void ShowPlacementAid(Vector3D position, Vector3D pipeDirection, double dropHeightH, bool fromCenterline, double pipeOdMm, string label);

        /// <summary>Clears temporary 3D placement preview marker.</summary>
        void ClearPlacementAid();

        /// <summary>Moves the most recently created support (and its ATTA) by the given world delta in mm.</summary>
        bool MoveLastCreatedSupport(Vector3D deltaMm, out string statusMessage);

        /// <summary>Rotates the most recently created support around the vertical Z axis through its pipe placement point (CW degrees).</summary>
        bool RotateLastCreatedSupport(double deltaYawDeg, out string statusMessage);

        /// <summary>Toggles lightweight fast-orbit 3D graphics representation in the host CAD session (PDMS / E3D REPR acceleration).</summary>
        bool SetFastOrbitDisplayMode(bool fastMode, out string statusMessage);

        /// <summary>Scans existing pipe supports in the live CAD/BIM model (PDMS/E3D/Revit) to build per-line MTO.</summary>
        List<SupportMtoRecord> ScanModelSupportsForMto(string targetZone, out string statusMessage);
    }
}
