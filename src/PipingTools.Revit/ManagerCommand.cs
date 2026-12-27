using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace PipingIso.Revit
{
    class WinHandle : System.Windows.Forms.IWin32Window
    {
        public WinHandle(IntPtr h) { Handle = h; }
        public IntPtr Handle { get; }
    }

    [Transaction(TransactionMode.Manual)]
    public class ManagerCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIApplication app = data.Application;
            var bridge = new RevitBridge(app.ActiveUIDocument);
            using (var form = new ManagerForm(bridge))
                form.ShowDialog(new WinHandle(app.MainWindowHandle));
            return Result.Succeeded;
        }
    }
}
