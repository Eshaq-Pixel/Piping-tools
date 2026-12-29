using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;
using VfrPipeSupport.UI;

#if AVEVA_E3D
using Aveva.Core.PMLNet;
#else
using Aveva.PDMS.PMLNet;
#endif

[assembly: PMLNetCallable()]

namespace VfrPipeSupport.Aveva
{
    /// <summary>
    /// PMLNet entry point callable directly from AVEVA PDMS 12.1 SP4 and AVEVA E3D 2.10/3.1.
    /// Usage in PML Command Window:
    ///   import 'VfrPipeSupport.Pdms'      (or 'VfrPipeSupport.E3d' in E3D)
    ///   using namespace 'VfrPipeSupport.Aveva'
    ///   !app = object SupportAppLauncher()
    ///   !app.ShowForm()
    /// </summary>
    [PMLNetCallable()]
    public class SupportAppLauncher
    {
        private static MainSupportForm _activeForm;
        private static PdmsIfcExportForm _activeIfcForm;
        private static AvevaHostBridge _activeBridge;

        [PMLNetCallable()]
        public SupportAppLauncher()
        {
        }

        [PMLNetCallable()]
        public void Assign(SupportAppLauncher that)
        {
        }

        /// <summary>
        /// Opens the modeless 3D Piping BIM IFC Exporter window directly inside PDMS / E3D (callable via !!vfrifc()).
        /// </summary>
        [PMLNetCallable()]
        public void ShowIfcExporter()
        {
            try
            {
                if (_activeIfcForm != null && !_activeIfcForm.IsDisposed)
                {
                    _activeIfcForm.BringToFront();
                    _activeIfcForm.Focus();
                    return;
                }

                var bridge = _activeBridge ?? new AvevaHostBridge();
                _activeIfcForm = new PdmsIfcExportForm(bridge);
                _activeIfcForm.FormClosed += (s, e) => { _activeIfcForm = null; };
                _activeIfcForm.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to open PDMS Piping IFC Exporter:\r\n" + ex.Message,
                    "PDMS IFC Exporter Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Opens the modeless VFR Pipe Support Generator window inside PDMS / E3D.
        /// </summary>
        [PMLNetCallable()]
        public void ShowForm()
        {
            try
            {
                if (_activeForm != null && !_activeForm.IsDisposed)
                {
                    _activeForm.BringToFront();
                    _activeForm.Focus();
                    _activeForm.TryLoadSelectedSupportFromHost(false);
                    return;
                }

                string cfgPath = ResolveConfigPath();
                _activeBridge = new AvevaHostBridge();
                _activeForm = new MainSupportForm(_activeBridge, cfgPath);
                _activeForm.FormClosed += (s, e) =>
                {
                    if (_activeBridge != null)
                    {
                        _activeBridge.SetLiveTracking(false);
                        _activeBridge.ClearPlacementAid();
                    }
                    _activeForm = null;
                    _activeBridge = null;
                };
                _activeForm.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to open VFR Pipe Support Generator:\r\n" + ex.Message,
                    "VFR Pipe Support Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Called directly by PML function !!vfrsupportpickcb when user clicks an exact 3D point on a pipe in PDMS/E3D.
        /// </summary>
        [PMLNetCallable()]
        public void OnPointPicked(string dataFilePath)
        {
            try
            {
                if (_activeBridge != null)
                {
                    _activeBridge.HandlePickedPointFile(dataFilePath);
                }
                if (_activeForm != null && !_activeForm.IsDisposed)
                {
                    _activeForm.BringToFront();
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// Headless PML-callable helper to immediately create a standard support on the current CE pipe.
        /// Example: !app.CreateOnCe('AS1', '', '100', '001')
        /// </summary>
        [PMLNetCallable()]
        public string CreateOnCe(string stdCode, string subType, string areaNo, string serialNo)
        {
            string status;
            var bridge = new AvevaHostBridge();
            PipeContext pipe = bridge.ReadCurrentPipe(out status);
            if (pipe == null) return "ERROR: " + status;

            var repo = new StandardSupportRepository();
            var def = repo.GetByCode(stdCode);
            if (def == null) return "ERROR: Unknown support standard code: " + stdCode;

            var cfg = SupportConfig.LoadOrDefault(ResolveConfigPath());
            var req = new SupportBuildRequest
            {
                Standard = def,
                Pipe = pipe,
                TargetZone = cfg.DefaultZoneName,
                AreaNo = string.IsNullOrEmpty(areaNo) ? "100" : areaNo,
                SerialNo = string.IsNullOrEmpty(serialNo) ? "001" : serialNo,
                SubType = string.IsNullOrEmpty(subType) ? def.DefaultSubType : subType,
                MaterialCode = pipe.MaterialCode,
                ShoeHeightCode = PipeSizeTable.GetShoeHeightCode(pipe.InsulationThicknessMm),
                HeightH = def.DefaultH,
                SpanA = def.DefaultA,
                OffsetB = def.DefaultB,
                CreateAttaForIsodraft = true
            };

            var builder = new SupportGeometryBuilder(repo);
            var res = builder.Build(req, cfg, bridge.IsE3d);

            string execMsg;
            bool ok = bridge.ExecuteScript(res.GeneratedScript, out execMsg);
            return (ok ? "OK: " : "WARN: ") + res.SupportTag + " | " + execMsg;
        }

        private static string ResolveConfigPath()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";
            string localCfg = Path.Combine(asmDir, "SupportConfig.json");
            if (File.Exists(localCfg)) return localCfg;
            string parentCfg = Path.Combine(Path.Combine(asmDir, "Config"), "SupportConfig.json");
            if (File.Exists(parentCfg)) return parentCfg;
            return localCfg;
        }
    }
}
