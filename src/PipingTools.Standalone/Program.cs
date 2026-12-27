using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using VfrPipeSupport.Core.Models;
using VfrPipeSupport.UI;

namespace VfrPipeSupport.Standalone
{
    internal class StandaloneHostBridge : IHostBridge
    {
        public string HostName { get { return "Standalone Preview & Macro Exporter"; } }
        public bool IsE3d { get { return false; } }
        public bool IsConnected { get { return false; } }
        public bool SupportsInteractive3DPick { get { return false; } }

#pragma warning disable 67
        public event Action<PipeContext, string> ActivePipeChanged;
#pragma warning restore 67

        public void SetLiveTracking(bool enabled) { }
        public void StartInteractive3DPointPick(out string statusMessage) { statusMessage = "3D Pick is available inside AVEVA PDMS / E3D."; }
        public void ShowPlacementAid(Vector3D position, Vector3D pipeDirection, double dropHeightH, bool fromCenterline, double pipeOdMm, string label) { }
        public void ClearPlacementAid() { }
        public bool MoveLastCreatedSupport(Vector3D deltaMm, out string statusMessage) { statusMessage = "Move support is available inside AVEVA PDMS / E3D / Revit."; return false; }
        public bool RotateLastCreatedSupport(double deltaYawDeg, out string statusMessage) { statusMessage = "Rotate support is available inside AVEVA PDMS / E3D / Revit."; return false; }
        public bool SetFastOrbitDisplayMode(bool fastMode, out string statusMessage) { statusMessage = "Fast 3D Orbit mode applies inside AVEVA PDMS / E3D."; return false; }

        public PipeContext ReadCurrentPipe(out string statusMessage)
        {
            statusMessage = "Standalone mode: loaded sample 6\" Horizontal Carbon Steel pipe (E=5000, N=12000, U=3500, Insu=50mm).";
            return new PipeContext
            {
                RefNo = "",
                ElementType = "TUBI",
                PipeName = "/100-P-6001-A150",
                BranchName = "/100-P-6001-A150/B1",
                PipeSpec = "/A150",
                InsulationSpec = "/H50",
                NominalBoreMm = 150,
                NpsSize = "6\"",
                PipeOdMm = 168.3,
                InsulationThicknessMm = 50,
                Position = new Vector3D(5000, 12000, 3500),
                Direction = new Vector3D(1, 0, 0),
                MaterialCode = "K"
            };
        }

        public List<string> GetAvailableZones()
        {
            return new List<string> { "/ZONE-PIPE-SUPPORTS", "/ZONE-PS-AREA100", "/ZONE-PS-AREA200" };
        }

        public PipeContext PickPipeInteractive(Form ownerForm, out string statusMessage)
        {
            return ReadCurrentPipe(out statusMessage);
        }

        public bool ExecuteBuild(SupportBuildRequest request, SupportBuildResult result, out string statusMessage)
        {
            statusMessage = "Standalone mode: copy or export .mac file to run inside PDMS / E3D.";
            return true;
        }

        public List<SupportMtoRecord> ScanModelSupportsForMto(string targetZone, out string statusMessage)
        {
            statusMessage = "Standalone mode: use '+ Add Current Preview' or build supports in PDMS/E3D/Revit to populate MTO.";
            return new List<SupportMtoRecord>();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SupportConfig.json");
            Application.Run(new MainSupportForm(new StandaloneHostBridge(), cfg));
        }
    }
}
