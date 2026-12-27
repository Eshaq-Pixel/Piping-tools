using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PipingIso.Core;

namespace PipingIso.Revit
{
    /// اکسپورت سریع PCF با همان نگاشت‌های ذخیره‌شدهٔ Manager
    [Transaction(TransactionMode.ReadOnly)]
    public class ExportPcfCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var bridge = new RevitBridge(data.Application.ActiveUIDocument);
            var st = bridge.LoadSettings();

            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "PCF output folder" })
            {
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return Result.Cancelled;

                bridge.ReadFamilies(st);                       // ردیف‌های جدید با حدس اولیه ساخته می‌شوند
                var res = bridge.Extract(st, false);
                var sum = IsoRunner.Run(res.Lines, st, dlg.SelectedPath, bridge.DocTitle, true, false);

                var sb = new StringBuilder();
                sb.AppendLine($"{sum.Pcf} PCF file(s) written.");
                if (res.Warnings.Count > 0)
                {
                    File.WriteAllLines(Path.Combine(dlg.SelectedPath, "_warnings.txt"), res.Warnings);
                    sb.AppendLine($"\n{res.Warnings.Count} warning(s):");
                    foreach (var w in res.Warnings.Take(10)) sb.AppendLine(" - " + w);
                }
                TaskDialog.Show("Export PCF", sb.ToString());
            }
            return Result.Succeeded;
        }
    }
}
