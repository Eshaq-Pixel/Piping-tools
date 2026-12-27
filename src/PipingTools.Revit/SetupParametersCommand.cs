using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PipingIso.Core;

namespace PipingIso.Revit
{
    /// ساخت Shared Parameterها و تنظیم نام آن‌ها در تنظیمات پروژه
    [Transaction(TransactionMode.Manual)]
    public class SetupParametersCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var bridge = new RevitBridge(data.Application.ActiveUIDocument);
            string msg = bridge.SetupParameters();
            var st = bridge.LoadSettings();
            IsoParams.ApplyNames(st);
            bridge.SaveSettings(st);
            TaskDialog.Show("Piping ISO", msg + "\n\nThe parameter names were saved in the project settings.\nNext: open Manager > Lines > 'Write line data to elements'.");
            return Result.Succeeded;
        }
    }
}
