using System.Collections.Generic;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.UI
{
    public interface IPdmsPlanHostBridge
    {
        string HostName { get; }
        bool IsConnected { get; }
        bool IsDraftModule { get; }

        List<string> GetAvailableZones();
        PlantModelData ExtractModelFromPdms(IList<string> selectedZones, bool fromCurrentElementOnly, out string statusMessage);
        bool ReadCurrentElementBounds(out PlanBounds bounds, out string statusMessage);
        bool ExecuteDraftMacro(string macroScript, out string statusMessage);
    }
}
