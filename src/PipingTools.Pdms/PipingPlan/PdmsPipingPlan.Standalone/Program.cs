using System;
using System.Collections.Generic;
using System.Windows.Forms;
using PdmsPipingPlan.Core.Models;
using PdmsPipingPlan.UI;

namespace PdmsPipingPlan.Standalone
{
    internal class StandaloneHostBridge : IPdmsPlanHostBridge
    {
        public string HostName { get { return "Standalone Preview Mode"; } }
        public bool IsConnected { get { return false; } }
        public bool IsDraftModule { get { return false; } }

        public List<string> GetAvailableZones() { return new List<string>(); }

        public PlantModelData ExtractModelFromPdms(IList<string> selectedZones, bool fromCurrentElementOnly, out string statusMessage)
        {
            statusMessage = "Standalone mode: use Demo Plant or launch inside AVEVA PDMS 12.1 SP4.";
            return null;
        }

        public bool ReadCurrentElementBounds(out PlanBounds bounds, out string statusMessage)
        {
            bounds = null;
            statusMessage = "Standalone mode: use 'Draw Area Box' on the 2D canvas to select any rectangle.";
            return false;
        }

        public bool ExecuteDraftMacro(string macroScript, out string statusMessage)
        {
            statusMessage = "Save macro to file and execute inside PDMS DRAFT.";
            return false;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainPipingPlanForm(new StandaloneHostBridge()));
        }
    }
}
