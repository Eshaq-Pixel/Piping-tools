using System;
using System.Windows.Forms;
using Aveva.PDMS.PMLNet;
using PdmsPipingPlan.UI;

[assembly: PMLNetCallable()]

namespace PdmsPipingPlan.Pdms
{
    /// <summary>
    /// PMLNet entry point callable from BOTH AVEVA PDMS 12.1 SP4 DESIGN and DRAFT:
    ///   import 'PdmsPipingPlan.Pdms'
    ///   using namespace 'PdmsPipingPlan.Pdms'
    ///   !pp = object PipingPlanLauncher()
    ///   !pp.ShowForm()
    /// </summary>
    [PMLNetCallable()]
    public class PipingPlanLauncher
    {
        private static MainPipingPlanForm _activeForm;

        [PMLNetCallable()]
        public PipingPlanLauncher()
        {
        }

        [PMLNetCallable()]
        public void Assign(PipingPlanLauncher that)
        {
        }

        [PMLNetCallable()]
        public void ShowForm()
        {
            try
            {
                if (_activeForm != null && !_activeForm.IsDisposed)
                {
                    if (_activeForm.WindowState == FormWindowState.Minimized)
                        _activeForm.WindowState = FormWindowState.Normal;
                    _activeForm.Show();
                    _activeForm.BringToFront();
                    _activeForm.Activate();
                    return;
                }

                var bridge = new PdmsPlanBridge();
                _activeForm = new MainPipingPlanForm(bridge);
                _activeForm.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show("PDMS Piping Plan Launcher Error:\n" + ex.ToString(),
                    "PDMS Piping Plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
