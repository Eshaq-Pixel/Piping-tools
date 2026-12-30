using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;
using VfrPipeSupport.UI;

namespace VfrPipeSupport.Revit
{
    /// <summary>
    /// Selection filter accepting placed VFR Parametric Pipe Support FamilyInstances.
    /// </summary>
    internal sealed class VfrSupportFamilySelectionFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return elem is FamilyInstance && RevitFamilyEngine.IsVfrSupportElement(elem);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// Revit External Application registering the "VFR Supports" Ribbon Tab,
    /// Generator / Edit Family / Export .RFA buttons, and Live Properties Parameter Regeneration across all 119 standards.
    /// </summary>
    public class VfrRevitApplication : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                RevitFamilyEngine.RegisterLiveParameterSync(application);

                const string tabName = "VFR Supports";
                try { application.CreateRibbonTab(tabName); } catch { }

                RibbonPanel panel = application.CreateRibbonPanel(tabName, "Parametric Pipe Supports (119 Types)");
                string asmPath = Assembly.GetExecutingAssembly().Location;

                var btnCreate = new PushButtonData(
                    "VfrPipeSupportBtn",
                    "Pipe Support\nGenerator",
                    asmPath,
                    typeof(OpenSupportGeneratorCommand).FullName)
                {
                    ToolTip = "Create Parametric Pipe Support Families (all 119 standards from P0206-000000-VFR-DRW-PD-001) on any Revit Pipe.",
                    LongDescription = "Pick any Revit Pipe (bare, insulated, fitting, fabrication, or linked RVT) to place a real Loadable Pipe Accessory FamilyInstance " +
                                      "whose geometry parameters (H, A, B, SubType, Member, Orientation, Roll, Clearance, Pad, Longer Shoe) can be controlled directly in Revit's Properties palette!",
                    LargeImage = CreateButtonIcon(32, System.Drawing.Color.FromArgb(215, 90, 35)),
                    Image = CreateButtonIcon(16, System.Drawing.Color.FromArgb(215, 90, 35))
                };

                var btnEdit = new PushButtonData(
                    "VfrEditSupportFamilyBtn",
                    "Edit Support\nFamily",
                    asmPath,
                    typeof(EditSelectedSupportCommand).FullName)
                {
                    ToolTip = "Re-open any placed VFR Pipe Support Family in the 4-View Engineering Preview to modify its standard type or dimensions.",
                    LargeImage = CreateButtonIcon(32, System.Drawing.Color.FromArgb(25, 135, 84)),
                    Image = CreateButtonIcon(16, System.Drawing.Color.FromArgb(25, 135, 84))
                };

                var btnExportRfa = new PushButtonData(
                    "VfrExportSupportRfaBtn",
                    "Export .RFA\nFamily",
                    asmPath,
                    typeof(ExportSupportRfaCommand).FullName)
                {
                    ToolTip = "Export any placed VFR Pipe Support Family directly to a standalone .rfa Revit Family file.",
                    LargeImage = CreateButtonIcon(32, System.Drawing.Color.FromArgb(115, 70, 175)),
                    Image = CreateButtonIcon(16, System.Drawing.Color.FromArgb(115, 70, 175))
                };

                var btnAutoAtta = new PushButtonData(
                    "VfrAutoAttaSupportsLegacyBtn",
                    "Auto-Build\nfrom IFC ATTA",
                    asmPath,
                    typeof(PipingIso.Revit.RevitIfcAttaSupportCommand).FullName)
                {
                    ToolTip = "Scan PDMS ATTA support tags embedded inside linked/imported IFC files and auto-place Parametric VFR Pipe Support Families.",
                    LargeImage = CreateButtonIcon(32, System.Drawing.Color.FromArgb(13, 148, 136)),
                    Image = CreateButtonIcon(16, System.Drawing.Color.FromArgb(13, 148, 136))
                };

                panel.AddItem(btnCreate);
                panel.AddItem(btnAutoAtta);
                panel.AddItem(btnEdit);
                panel.AddItem(btnExportRfa);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("VFR Pipe Support Startup Error", ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            RevitSupportQuickBarController.Shutdown(application);
            RevitFamilyEngine.UnregisterLiveParameterSync(application);
            return Result.Succeeded;
        }

        private static BitmapImage CreateButtonIcon(int size, System.Drawing.Color accent)
        {
            using (var bmp = new Bitmap(size, size))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                int pad = Math.Max(2, size / 8);
                int r = (int)(size * 0.28);
                int cx = size / 2;
                int cy = (int)(size * 0.36);

                using (var pBr = new SolidBrush(System.Drawing.Color.FromArgb(40, 115, 195)))
                using (var pPen = new Pen(System.Drawing.Color.FromArgb(15, 55, 110), Math.Max(1.5f, size / 14f)))
                {
                    g.FillEllipse(pBr, cx - r, cy - r, r * 2, r * 2);
                    g.DrawEllipse(pPen, cx - r, cy - r, r * 2, r * 2);
                    int ir = Math.Max(2, r / 2);
                    g.FillEllipse(Brushes.White, cx - ir, cy - ir, ir * 2, ir * 2);
                }

                using (var sBr = new SolidBrush(accent))
                {
                    int wStem = Math.Max(2, size / 8);
                    int hStem = Math.Max(4, size / 4);
                    int yTop = cy + r;
                    g.FillRectangle(sBr, cx - wStem / 2, yTop, wStem, hStem);
                    g.FillRectangle(sBr, pad, yTop + hStem, size - pad * 2, Math.Max(2, size / 9));
                }

                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    ms.Position = 0;
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = ms;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }
            }
        }
    }

    internal sealed class RevitWindowOwner : IWin32Window
    {
        public IntPtr Handle { get; private set; }
        public RevitWindowOwner(IntPtr hwnd) { Handle = hwnd; }
    }

    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class OpenSupportGeneratorCommand : IExternalCommand
    {
        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null)
            {
                TaskDialog.Show("VFR Pipe Support", "Please open a Revit project document first.");
                return Result.Cancelled;
            }

            RevitSupportQuickBarController.ShowOrFocus(commandData.Application);
            return Result.Succeeded;
        }

        internal static Result RunGeneratorDialog(
            ExternalCommandData commandData,
            ElementId editingInstanceId,
            SupportBuildRequest initialEditReq,
            ref string message)
        {
            try
            {
                return RunFullStudioModal(commandData.Application, editingInstanceId, initialEditReq);
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("VFR Pipe Support Error", ex.ToString());
                return Result.Failed;
            }
        }

        internal static Result RunFullStudioModal(
            UIApplication uiApp,
            ElementId editingInstanceId,
            SupportBuildRequest initialEditReq)
        {
            UIDocument uidoc = uiApp != null ? uiApp.ActiveUIDocument : null;
            if (uidoc == null || uidoc.Document == null)
            {
                TaskDialog.Show("VFR Pipe Support", "Please open a Revit project document first.");
                return Result.Cancelled;
            }

            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";
            string cfgPath = Path.Combine(asmDir, "SupportConfig.json");

            IntPtr revitHwnd = uiApp.MainWindowHandle;
            var owner = new RevitWindowOwner(revitHwnd);
            var bridge = new RevitHostBridge(uidoc) { EditingInstanceId = editingInstanceId };

            using (var form = new MainSupportForm(bridge, cfgPath))
            {
                if (initialEditReq != null)
                    form.LoadRequestForEdit(initialEditReq);

                while (true)
                {
                    DialogResult dr = (revitHwnd != IntPtr.Zero) ? form.ShowDialog(owner) : form.ShowDialog();
                    if (dr == DialogResult.Retry && bridge.PendingPickAction != ExternalPickAction.None)
                    {
                        ExternalPickAction pickAction = bridge.PendingPickAction;
                        bridge.PendingPickAction = ExternalPickAction.None;
                        form.StartPosition = FormStartPosition.Manual;

                        if (revitHwnd != IntPtr.Zero)
                            SetForegroundWindow(revitHwnd);

                        string pickMsg;
                        PipeContext picked = bridge.ExecutePendingPick(pickAction, out pickMsg);
                        form.ApplyExternalPickResult(picked, pickMsg);
                        continue;
                    }
                    break;
                }
            }

            return Result.Succeeded;
        }
    }

    /// <summary>
    /// Opens the full 4-View Engineering Window (for dual-monitor workstations or detailed script/override inspection).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class OpenFullSupportStudioCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            RevitSupportQuickBarController.Shutdown();
            return OpenSupportGeneratorCommand.RunGeneratorDialog(commandData, ElementId.InvalidElementId, null, ref message);
        }
    }

    /// <summary>
    /// Selects an existing placed VFR Pipe Support FamilyInstance and loads its parameters onto the top Single-Monitor Modify Bar.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class EditSelectedSupportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null) return Result.Cancelled;

            FamilyInstance target = FindOrPickVfrSupport(uidoc);
            if (target == null) return Result.Cancelled;

            RevitSupportQuickBarController.ShowOrFocus(commandData.Application, target.Id, false);
            return Result.Succeeded;
        }

        internal static FamilyInstance FindOrPickVfrSupport(UIDocument uidoc)
        {
            Document doc = uidoc.Document;
            foreach (ElementId id in uidoc.Selection.GetElementIds())
            {
                var fi = doc.GetElement(id) as FamilyInstance;
                if (fi != null && RevitFamilyEngine.IsVfrSupportElement(fi))
                    return fi;
            }

            try
            {
                Reference r = uidoc.Selection.PickObject(
                    ObjectType.Element,
                    new VfrSupportFamilySelectionFilter(),
                    "Click any placed VFR Pipe Support Family to edit or export (ESC to cancel)");
                return r != null ? doc.GetElement(r.ElementId) as FamilyInstance : null;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Exports any placed VFR Pipe Support FamilyInstance to a standalone .rfa Revit Family file.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class ExportSupportRfaCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null) return Result.Cancelled;

            FamilyInstance target = EditSelectedSupportCommand.FindOrPickVfrSupport(uidoc);
            if (target == null) return Result.Cancelled;

            var repo = new StandardSupportRepository();
            var builder = new SupportGeometryBuilder(repo);
            SupportBuildRequest req = RevitFamilyEngine.ReadRequestFromInstance(target, repo);
            SupportBuildResult res = builder.Build(req, new SupportConfig(), false);

            using (var sfd = new SaveFileDialog())
            {
                sfd.Title = "Export VFR Parametric Pipe Support Revit Family (.rfa)";
                sfd.Filter = "Revit Family (*.rfa)|*.rfa";
                sfd.FileName = RevitFamilyEngine.MakeSafeRevitName("VFR_" + res.SupportTag) + ".rfa";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    string err;
                    if (RevitFamilyEngine.ExportStandaloneRfa(uidoc.Document.Application, sfd.FileName, req, res, out err))
                    {
                        TaskDialog.Show("VFR Family Exported", "Saved Revit Pipe Accessory Family (.rfa) to:\r\n" + sfd.FileName);
                        return Result.Succeeded;
                    }
                    TaskDialog.Show("VFR Export Error", err);
                    return Result.Failed;
                }
            }
            return Result.Cancelled;
        }
    }
}
