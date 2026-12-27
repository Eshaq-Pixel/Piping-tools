using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using PipingIso.Core;
using ComboBox = System.Windows.Forms.ComboBox;
using TextBox = System.Windows.Forms.TextBox;
using Form = System.Windows.Forms.Form;
using Panel = System.Windows.Forms.Panel;
using Control = System.Windows.Forms.Control;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    public enum ValveFlangeAction
    {
        None = 0,
        PickInModel = 1,
        ApplyToSelection = 2,
        ApplyToAllInProject = 3
    }

    public enum ValveFlangeSideMode
    {
        BothSides = 0,
        FirstSideOnly = 1,
        SecondSideOnly = 2
    }

    public sealed class FlangeCandidateItem
    {
        public FamilySymbol Symbol { get; set; }
        public string Key { get; set; }
        public string FamilyName { get; set; }
        public string TypeName { get; set; }
        public string CategoryName { get; set; }
        public string SubKind { get; set; } // WN, SO, SW, TH, LJ, FL
        public bool IsStrictFlange { get; set; }

        public override string ToString() => $"[{SubKind}]  {FamilyName}  :  {TypeName}";
    }

    /// <summary>
    /// نسل جدید ابزار هوشمند جایگذاری فلنج دو طرف شیر (Auto-Flange for Valves)
    /// با قابلیت انتخاب نوع فلنج و کلیک مستقیم روی شیر در مدل سه‌بعدی یا دوبعدی
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ValveFlangeCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument uidoc = data.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null) return Result.Cancelled;
            Document doc = uidoc.Document;

            try
            {
                var st = SettingsStore.Load(doc);
                var preselectedValves = uidoc.Selection.GetElementIds()
                    .Select(id => doc.GetElement(id) as FamilyInstance)
                    .Where(fi => fi != null && ValveFlangeService.IsCandidateValve(fi))
                    .ToList();

                using (var dlg = new ValveFlangeDialog(doc, st, preselectedValves.Count))
                {
                    if (dlg.ShowDialog() != DialogResult.OK || dlg.SelectedAction == ValveFlangeAction.None)
                        return Result.Cancelled;

                    FamilySymbol chosenSymbol = dlg.SelectedFlangeSymbol;
                    if (chosenSymbol == null)
                    {
                        TaskDialog.Show("Auto Flange (Valve)",
                            "هیچ فمیلی فلنجی انتخاب نشده است.\nلطفاً ابتدا یک فمیلی فلنج (Pipe Fitting) در پروژه لود کنید.");
                        return Result.Cancelled;
                    }

                    // ذخیره انتخاب کاربر برای دفعات بعدی
                    st.FlangeFamilyKey = ValveFlangeService.GetSymbolKey(chosenSymbol);
                    st.FlangeRating = dlg.SelectedRating;
                    st.FlangeSwapEnds = dlg.FlipOrientation;
                    try { SettingsStore.Save(doc, st); } catch { }

                    if (dlg.SelectedAction == ValveFlangeAction.PickInModel)
                    {
                        return RunInteractivePickLoop(uidoc, chosenSymbol, dlg.SelectedRating, dlg.FlipOrientation, dlg.SideMode, dlg.ContinuousPick);
                    }
                    else if (dlg.SelectedAction == ValveFlangeAction.ApplyToSelection)
                    {
                        if (preselectedValves.Count == 0)
                        {
                            // اگر قبلاً شیری انتخاب نشده بود، وارد حالت انتخاب با کلیک می‌شود
                            return RunInteractivePickLoop(uidoc, chosenSymbol, dlg.SelectedRating, dlg.FlipOrientation, dlg.SideMode, false);
                        }
                        return RunBatchValves(uidoc, preselectedValves, chosenSymbol, dlg.SelectedRating, dlg.FlipOrientation, dlg.SideMode);
                    }
                    else if (dlg.SelectedAction == ValveFlangeAction.ApplyToAllInProject)
                    {
                        var allValves = ValveFlangeService.FindAllValvesInModel(doc);
                        if (allValves.Count == 0)
                        {
                            TaskDialog.Show("Auto Flange (Valve)", "هیچ شیری (Valve) که به لوله متصل باشد در پروژه پیدا نشد.");
                            return Result.Succeeded;
                        }
                        return RunBatchValves(uidoc, allValves, chosenSymbol, dlg.SelectedRating, dlg.FlipOrientation, dlg.SideMode);
                    }
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                ValveFlangeService.Log("ValveFlangeCommand Execute Error: " + ex);
                message = ex.Message;
                return Result.Failed;
            }
        }

        private static Result RunInteractivePickLoop(
            UIDocument uidoc,
            FamilySymbol flangeSymbol,
            string rating,
            bool flipOrientation,
            ValveFlangeSideMode sideMode,
            bool continuousLoop)
        {
            Document doc = uidoc.Document;
            int totalValvesProcessed = 0;
            int totalFlangesPlaced = 0;
            var allPlacedIds = new List<ElementId>();
            string lastDiagnostic = "";

            // آماده‌سازی فمیلی فلنج (فعال‌سازی نمایش سه‌بعدی در تمام حالت‌های Coarse/Medium/Fine و باز کردن قفل پارامترهای سایز)
            flangeSymbol = ValveFlangeService.EnsureFamilyPreparedAndVisible(doc, flangeSymbol);

            while (true)
            {
                Reference pickedRef = null;
                try
                {
                    string prompt = continuousLoop
                        ? $"روی شیر (Valve) کلیک کنید تا فلنج [{flangeSymbol.Family?.Name} : {flangeSymbol.Name}] دو طرف آن قرار بگیرد (برای اتمام ESC بزنید)"
                        : $"روی شیر (Valve) مورد نظر کلیک کنید تا فلنج دو طرف آن قرار بگیرد (ESC = لغو)";

                    pickedRef = uidoc.Selection.PickObject(
                        ObjectType.Element,
                        new SmartValveSelectionFilter(),
                        prompt);
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    break;
                }

                if (pickedRef == null) break;
                var valve = doc.GetElement(pickedRef.ElementId) as FamilyInstance;
                if (valve == null) continue;

                var res = ValveFlangeService.PlaceFlangesOnValve(doc, valve, flangeSymbol, rating, flipOrientation, sideMode);
                totalValvesProcessed++;
                totalFlangesPlaced += res.PlacedCount;
                allPlacedIds.AddRange(res.PlacedFlangeIds);
                lastDiagnostic = res.SummaryMessage;

                if (res.PlacedFlangeIds.Count > 0)
                {
                    try
                    {
                        uidoc.Selection.SetElementIds(res.PlacedFlangeIds);
                        uidoc.RefreshActiveView();
                    }
                    catch { }
                }

                if (!continuousLoop)
                {
                    if (res.PlacedCount > 0)
                    {
                        string idsText = string.Join(", ", res.PlacedFlangeIds.Select(x => x.Value.ToString()));
                        TaskDialog.Show("Auto Flange (Valve)",
                            $"✅ تعداد {res.PlacedCount} عدد فلنج سه‌بعدی با موفقیت در طرفین شیر ({valve.Id.Value}) نصب و در مدل انتخاب شد.\n\n" +
                            $"• نوع فلنج: {ValveFlangeService.GetSymbolKey(flangeSymbol)}\n" +
                            $"• شناسه فلنج‌های ایجادشده (Element ID): {idsText}");
                    }
                    else
                    {
                        TaskDialog.Show("Auto Flange (Valve)",
                            $"⚠️ فلنجی روی شیر ({valve.Id.Value}) اضافه نشد:\n{res.SummaryMessage}");
                    }
                    break;
                }
            }

            if (continuousLoop && totalValvesProcessed > 0)
            {
                if (allPlacedIds.Count > 0)
                {
                    try
                    {
                        uidoc.Selection.SetElementIds(allPlacedIds);
                        uidoc.RefreshActiveView();
                    }
                    catch { }
                }
                TaskDialog.Show("Auto Flange (Valve)",
                    $"عملیات جایگذاری فلنج به پایان رسید:\n\n" +
                    $"• تعداد شیرهای انتخاب‌شده: {totalValvesProcessed}\n" +
                    $"• مجموع فلنج‌های نصب‌شده در مدل: {totalFlangesPlaced}\n" +
                    (totalFlangesPlaced == 0 && !string.IsNullOrEmpty(lastDiagnostic) ? $"\nعلت عدم نصب: {lastDiagnostic}" : ""));
            }

            return Result.Succeeded;
        }

        private static Result RunBatchValves(
            UIDocument uidoc,
            List<FamilyInstance> valves,
            FamilySymbol flangeSymbol,
            string rating,
            bool flipOrientation,
            ValveFlangeSideMode sideMode)
        {
            Document doc = uidoc.Document;
            int totalFlangesPlaced = 0;
            int alreadyFlangedCount = 0;
            var allPlacedIds = new List<ElementId>();
            var notes = new List<string>();

            // آماده‌سازی فمیلی فلنج قبل از شروع حلقه
            flangeSymbol = ValveFlangeService.EnsureFamilyPreparedAndVisible(doc, flangeSymbol);

            foreach (var valve in valves)
            {
                var res = ValveFlangeService.PlaceFlangesOnValve(doc, valve, flangeSymbol, rating, flipOrientation, sideMode);
                totalFlangesPlaced += res.PlacedCount;
                if (res.AlreadyFlangedSides > 0 && res.PlacedCount == 0) alreadyFlangedCount++;
                allPlacedIds.AddRange(res.PlacedFlangeIds);
                if (res.PlacedCount == 0 && res.AlreadyFlangedSides == 0 && !string.IsNullOrEmpty(res.SummaryMessage))
                    notes.Add($"Valve {valve.Id.Value}: {res.SummaryMessage}");
            }

            if (allPlacedIds.Count > 0)
            {
                try
                {
                    uidoc.Selection.SetElementIds(allPlacedIds);
                    uidoc.RefreshActiveView();
                }
                catch { }
            }

            string msg =
                $"• تعداد شیرهای بررسی‌شده: {valves.Count}\n" +
                $"• تعداد فلنج‌های سه‌بعدی نصب‌شده: {totalFlangesPlaced}\n" +
                (alreadyFlangedCount > 0 ? $"• شیرهایی که از قبل فلنج داشتند: {alreadyFlangedCount}\n" : "") +
                $"• فمیلی فلنج: {ValveFlangeService.GetSymbolKey(flangeSymbol)}";

            if (notes.Count > 0)
                msg += "\n\nجزئیات:\n" + string.Join("\n", notes.Take(5));

            TaskDialog.Show("Auto Flange (Valve)", msg);
            return Result.Succeeded;
        }
    }

    /// <summary>
    /// فیلتر انتخاب هوشمند شیر در محیط Revit:
    /// اجازه می‌دهد کاربر روی هر نوع شیر در Pipe Accessories یا Pipe Fittings که حداقل ۱ کانکتور لوله‌کشی دارد کلیک کند
    /// </summary>
    public class SmartValveSelectionFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return elem is FamilyInstance fi && ValveFlangeService.IsCandidateValve(fi);
        }

        public bool AllowReference(Reference reference, XYZ position) => false;
    }

    public class ValveFlangeResult
    {
        public int PlacedCount { get; set; }
        public int AlreadyFlangedSides { get; set; }
        public List<ElementId> PlacedFlangeIds { get; } = new List<ElementId>();
        public string SummaryMessage { get; set; } = "";
    }

    /// <summary>
    /// موتور محاسبات هندسی و جایگذاری سه‌بعدی فلنج در دو طرف شیر
    /// </summary>
    public static class ValveFlangeService
    {
        private static readonly HashSet<long> _preparedFamilies = new HashSet<long>();
        private static readonly Dictionary<long, HashSet<string>> _familyConnectorParams = new Dictionary<long, HashSet<string>>();

        private static readonly double[] StandardMetricDnMm =
        {
            10, 15, 20, 25, 32, 40, 50, 65, 80, 90, 100, 125, 150, 200, 250, 300, 350, 400, 450, 500, 600
        };

        private static readonly double[] StandardImperialNpsInches =
        {
            0.375, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 2.5, 3.0, 3.5, 4.0, 5.0, 6.0, 8.0, 10.0, 12.0, 14.0, 16.0, 18.0, 20.0, 24.0
        };

        private class SilentFamilyLoadOptions : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
            {
                overwriteParameterValues = true;
                return true;
            }

            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family;
                overwriteParameterValues = true;
                return true;
            }
        }

        public static void Log(string msg)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PipingIso");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "autoflange-log.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  [ValveFlangeV2] " + msg + Environment.NewLine);
            }
            catch { }
        }

        public static string GetSymbolKey(FamilySymbol s) =>
            s == null ? "" : $"{s.Family?.Name ?? ""} : {s.Name}";

        /// <summary>
        /// آماده‌سازی فمیلی فلنج در حافظه (قبل از شروع Transaction پروژه):
        /// ۱. فعال‌سازی نمایش هندسه سه‌بعدی (GenericForm) در تمام سطوح جزئیات Coarse / Medium / Fine
        /// ۲. شناسایی پارامترهای متصل به شعاع/قطر کانکتور و قابل ویرایش کردن آن‌ها برای تغییر سایز دقیق به سایز شیر
        /// </summary>
        public static FamilySymbol EnsureFamilyPreparedAndVisible(Document doc, FamilySymbol symbol)
        {
            if (doc == null || symbol?.Family == null) return symbol;
            long famId = symbol.Family.Id.Value;
            string desiredTypeName = symbol.Name;

            if (_preparedFamilies.Contains(famId)) return symbol;

            try
            {
                if (!symbol.Family.IsEditable)
                {
                    _preparedFamilies.Add(famId);
                    return symbol;
                }

                Document famDoc = doc.EditFamily(symbol.Family);
                if (famDoc == null || !famDoc.IsFamilyDocument)
                {
                    _preparedFamilies.Add(famId);
                    return symbol;
                }

                FamilyManager fm = famDoc.FamilyManager;
                var discoveredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "Nominal Diameter", "Nominal Radius", "NominalDiameter", "NominalRadius",
                    "Pipe Diameter", "Pipe Radius", "Nominal Diameter 1", "Nominal Diameter 2",
                    "Nominal Radius 1", "Nominal Radius 2", "Size", "DN", "ND"
                };

                bool modified = false;

                using (var ftx = new Transaction(famDoc, "Prepare Flange Family Visibility & Sizing"))
                {
                    ftx.Start();

                    // الف) فعال کردن نمایش تمام احجام سه‌بعدی (Extrusion / Revolve / Sweep / Blend) در Coarse و Medium و Fine
                    foreach (GenericForm gf in new FilteredElementCollector(famDoc).OfClass(typeof(GenericForm)))
                    {
                        try
                        {
                            FamilyElementVisibility vis = gf.GetVisibility();
                            if (vis != null && (!vis.IsShownInCoarse || !vis.IsShownInMedium || !vis.IsShownInFine))
                            {
                                vis.IsShownInCoarse = true;
                                vis.IsShownInMedium = true;
                                vis.IsShownInFine = true;
                                gf.SetVisibility(vis);
                                modified = true;
                            }
                        }
                        catch { }
                    }

                    // ب) بررسی کانکتورهای لوله‌کشی داخل فمیلی و یافتن پارامتر متصل به شعاع/قطر آن‌ها
                    var connectorLinkedParams = new List<FamilyParameter>();
                    foreach (ConnectorElement ce in new FilteredElementCollector(famDoc).OfClass(typeof(ConnectorElement)))
                    {
                        if (ce.Domain != Domain.DomainPiping) continue;
                        foreach (Parameter cp in ce.Parameters)
                        {
                            if (cp?.Definition == null) continue;
                            FamilyParameter assoc = fm.GetAssociatedFamilyParameter(cp);
                            if (assoc?.Definition != null)
                            {
                                discoveredNames.Add(assoc.Definition.Name);
                                if (!connectorLinkedParams.Any(x => x.Id == assoc.Id))
                                    connectorLinkedParams.Add(assoc);
                            }
                        }
                    }

                    // اگر پارامتر کانکتور دارای فرمولی مثل "Nominal Diameter / 2" است، پارامتر مرجع داخل فرمول را هم پیدا کن
                    foreach (FamilyParameter fp in fm.Parameters)
                    {
                        string pName = (fp.Definition?.Name ?? "").Trim();
                        if (string.IsNullOrEmpty(pName)) continue;

                        foreach (var clp in connectorLinkedParams)
                        {
                            if (!string.IsNullOrEmpty(clp.Formula) &&
                                clp.Formula.IndexOf(pName, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                discoveredNames.Add(pName);
                            }
                        }
                    }

                    // تبدیل پارامتر اصلی قطر/شعاع اسمی به Instance در صورتی که فرمول قفل‌کننده نداشته باشد
                    foreach (FamilyParameter fp in fm.Parameters)
                    {
                        string n = (fp.Definition?.Name ?? "").Trim();
                        if (!discoveredNames.Contains(n)) continue;

                        // اگر پارامتر مستقیم کانکتور فرمول ثابت دارد (نه وابسته به Nominal Diameter)، فرمول قفل را پاک کن
                        if (!string.IsNullOrEmpty(fp.Formula))
                        {
                            bool referencesAnotherParam = false;
                            foreach (FamilyParameter other in fm.Parameters)
                            {
                                if (other.Id == fp.Id) continue;
                                string on = (other.Definition?.Name ?? "").Trim();
                                if (!string.IsNullOrEmpty(on) && fp.Formula.IndexOf(on, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    referencesAnotherParam = true;
                                    break;
                                }
                            }

                            if (!referencesAnotherParam)
                            {
                                try
                                {
                                    fm.SetFormula(fp, null);
                                    modified = true;
                                }
                                catch { }
                            }
                        }

                        if (string.IsNullOrEmpty(fp.Formula) && !fp.IsInstance)
                        {
                            try
                            {
                                fm.MakeInstance(fp);
                                modified = true;
                            }
                            catch { }
                        }
                    }

                    if (modified) ftx.Commit();
                    else ftx.RollBack();
                }

                _preparedFamilies.Add(famId);
                _familyConnectorParams[famId] = discoveredNames;

                if (modified)
                {
                    Family reloaded = famDoc.LoadFamily(doc, new SilentFamilyLoadOptions());
                    famDoc.Close(false);
                    if (reloaded != null)
                    {
                        long newFamId = reloaded.Id.Value;
                        _preparedFamilies.Add(newFamId);
                        _familyConnectorParams[newFamId] = discoveredNames;

                        FamilySymbol matchedSym = null;
                        foreach (ElementId sid in reloaded.GetFamilySymbolIds())
                        {
                            if (doc.GetElement(sid) is FamilySymbol fs)
                            {
                                if ( matchedSym == null ) matchedSym = fs;
                                if (fs.Name.Equals(desiredTypeName, StringComparison.OrdinalIgnoreCase))
                                {
                                    matchedSym = fs;
                                    break;
                                }
                            }
                        }
                        if (matchedSym != null) return matchedSym;
                    }
                }
                else
                {
                    famDoc.Close(false);
                }
            }
            catch (Exception ex)
            {
                Log($"EnsureFamilyPreparedAndVisible note for '{symbol.Family?.Name}': {ex.Message}");
            }

            return symbol;
        }

        public static List<Connector> GetPipingConnectors(Element e)
        {
            var list = new List<Connector>();
            if (e == null) return list;

            ConnectorManager cm = null;
            if (e is MEPCurve mc) cm = mc.ConnectorManager;
            else if (e is FamilyInstance fi) cm = fi.MEPModel?.ConnectorManager;

            if (cm?.Connectors == null) return list;
            foreach (Connector c in cm.Connectors)
            {
                if (c != null && c.Domain == Domain.DomainPiping &&
                    (c.ConnectorType == ConnectorType.End || c.ConnectorType == ConnectorType.Curve))
                {
                    list.Add(c);
                }
            }
            return list;
        }

        public static bool IsCandidateValve(FamilyInstance fi)
        {
            if (fi?.Category == null) return false;
            BuiltInCategory bic = fi.Category.BuiltInCategory;
            if (bic != BuiltInCategory.OST_PipeAccessory &&
                bic != BuiltInCategory.OST_PipeFitting &&
                bic != BuiltInCategory.OST_MechanicalEquipment &&
                bic != BuiltInCategory.OST_PlumbingFixtures)
            {
                return false;
            }

            var cons = GetPipingConnectors(fi);
            if (cons.Count < 2) return false;

            string fullName = ((fi.Symbol?.Family?.Name ?? "") + " " + (fi.Symbol?.Name ?? "")).ToLowerInvariant();
            string[] supportWords = { "hanger", "support", "clevis", "shoe", "saddle", "anchor", "guide", "bracket", "spring", "clamp", "ساپورت", "آویز", "بست" };
            if (supportWords.Any(w => fullName.Contains(w))) return false;

            // اگر در دسته Pipe Fitting است، مطمئن شویم که خودش فلنج یا زانو یا سه‌راهی نیست
            if (bic == BuiltInCategory.OST_PipeFitting)
            {
                if (IsFlangeElement(fi)) return false;
                string[] fittingWords = { "elbow", "bend", "tee", "cross", "reducer", "transition", "cap", "blind", "union", "coupling", "olet", "weldolet", "زانو", "سه راه", "تبدیل", "کپ" };
                if (fittingWords.Any(w => fullName.Contains(w))) return false;
            }

            return true;
        }

        public static bool IsFlangeElement(FamilyInstance fi)
        {
            if (fi == null) return false;
            string n = ((fi.Symbol?.Family?.Name ?? "") + " " + (fi.Symbol?.Name ?? "")).ToLowerInvariant();
            if (n.Contains("valve") || n.Contains("شیر") || n.Contains("strainer") || n.Contains("صافی")) return false;
            return n.Contains("flange") || n.Contains("فلنج") ||
                   Regex.IsMatch(n, @"\b(wnrf|sorf|swrf|weld[\s-]*neck|slip[\s-]*on|flwn|flso)\b");
        }

        public static List<FamilyInstance> FindAllValvesInModel(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PipeAccessory)
                .WhereElementIsNotElementType()
                .OfType<FamilyInstance>()
                .Where(IsCandidateValve)
                .ToList();
        }

        /// <summary>
        /// جمع‌آوری تمام فمیلی‌ها و تیپ‌های فلنج موجود در پروژه (با امکان نمایش کل اتصالات ۲ سر)
        /// </summary>
        public static List<FlangeCandidateItem> CollectFlangeCandidates(Document doc, bool includeAllTwoPortFittings)
        {
            var result = new List<FlangeCandidateItem>();
            var cats = new[] { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory };

            foreach (var bic in cats)
            {
                var symbols = new FilteredElementCollector(doc)
                    .OfCategory(bic)
                    .WhereElementIsElementType()
                    .OfType<FamilySymbol>()
                    .ToList();

                foreach (var sym in symbols)
                {
                    string famName = sym.Family?.Name ?? "";
                    string typeName = sym.Name ?? "";
                    string full = (famName + " " + typeName).ToLowerInvariant();

                    // حذف اتصالات غیرمرتبط مثل زانو، سه‌راهی، تبدیل، کپ، شیر و ساپورت
                    if (Regex.IsMatch(full, @"\b(elbow|bend|tee|cross|reducer|transition|cap|blind|olet|weldolet|sockolet|threadolet|wye|valve|strainer|hanger|support|clevis)\b") ||
                        full.Contains("زانو") || full.Contains("سه راه") || full.Contains("تبدیل") || full.Contains("شیر") || full.Contains("ساپورت"))
                    {
                        continue;
                    }

                    bool isStrictFlange =
                        full.Contains("flange") ||
                        full.Contains("فلنج") ||
                        Regex.IsMatch(full, @"\b(wn|wnrf|weld[\s-]*neck|slip[\s-]*on|sorf|so|swrf|flwn|flso|lj|lap[\s-]*joint)\b");

                    if (!isStrictFlange && !includeAllTwoPortFittings)
                        continue;

                    if (!isStrictFlange && bic == BuiltInCategory.OST_PipeAccessory)
                        continue;

                    string subKind = ClassifyFlangeSubKind(full);

                    result.Add(new FlangeCandidateItem
                    {
                        Symbol = sym,
                        Key = GetSymbolKey(sym),
                        FamilyName = famName,
                        TypeName = typeName,
                        CategoryName = bic == BuiltInCategory.OST_PipeFitting ? "Pipe Fitting" : "Pipe Accessory",
                        SubKind = subKind,
                        IsStrictFlange = isStrictFlange
                    });
                }
            }

            return result
                .OrderByDescending(x => x.IsStrictFlange)
                .ThenBy(x => x.SubKind == "WN" ? 0 : x.SubKind == "SO" ? 1 : x.SubKind == "SW" ? 2 : 3)
                .ThenBy(x => x.FamilyName)
                .ThenBy(x => x.TypeName)
                .ToList();
        }

        public static string ClassifyFlangeSubKind(string fullLower)
        {
            if (Regex.IsMatch(fullLower, @"\b(wn|wnrf|weld[\s-]*neck|flwn)\b") || fullLower.Contains("گلودار"))
                return "WN";
            if (Regex.IsMatch(fullLower, @"\b(so|sorf|slip[\s-]*on|flso)\b") || fullLower.Contains("اسلیپ"))
                return "SO";
            if (Regex.IsMatch(fullLower, @"\b(sw|swrf|socket)\b") || fullLower.Contains("ساکت"))
                return "SW";
            if (Regex.IsMatch(fullLower, @"\b(th|threaded|screwed|npt)\b") || fullLower.Contains("دنده"))
                return "TH";
            if (Regex.IsMatch(fullLower, @"\b(lj|lap[\s-]*joint|lapped)\b"))
                return "LJ";
            return "FL";
        }

        /// <summary>
        /// جایگذاری فلنج در دو طرف یک شیر با منطق هندسی مقاوم در برابر خطا و تضمین نمایش در مدل سه‌بعدی
        /// </summary>
        public static ValveFlangeResult PlaceFlangesOnValve(
            Document doc,
            FamilyInstance valve,
            FamilySymbol baseFlangeSymbol,
            string rating = "ASME150",
            bool flipOrientation = false,
            ValveFlangeSideMode sideMode = ValveFlangeSideMode.BothSides)
        {
            var res = new ValveFlangeResult();
            if (doc == null || valve == null || baseFlangeSymbol == null)
            {
                res.SummaryMessage = "پارامترهای ورودی نامعتبر است.";
                return res;
            }

            // آماده‌سازی فمیلی فلنج خارج از تراکنش اصلی
            baseFlangeSymbol = EnsureFamilyPreparedAndVisible(doc, baseFlangeSymbol);

            var valveConnectors = GetPipingConnectors(valve)
                .OrderBy(c => c.Id)
                .ToList();

            if (valveConnectors.Count == 0)
            {
                res.SummaryMessage = "این المان هیچ کانکتور لوله‌کشی (Piping Connector) ندارد.";
                return res;
            }

            // اگر شیر روی یک لوله یکپارچه (برش‌نخورده) قرار گرفته باشد، ابتدا لوله را در محل شیر به دو تکه تقسیم می‌کنیم
            TrySplitUnbrokenPipeUnderValve(doc, valve, valveConnectors);

            // بازخوانی کانکتورهای شیر پس از احتمال برش لوله
            valveConnectors = GetPipingConnectors(valve).OrderBy(c => c.Id).ToList();

            var targetConnectors = new List<Connector>();
            for (int i = 0; i < valveConnectors.Count; i++)
            {
                if (sideMode == ValveFlangeSideMode.FirstSideOnly && i != 0) continue;
                if (sideMode == ValveFlangeSideMode.SecondSideOnly && i != 1) continue;
                targetConnectors.Add(valveConnectors[i]);
            }

            var diagnostics = new List<string>();
            var candidateIds = new List<ElementId>();

            using (var tx = new Transaction(doc, $"Piping ISO: Auto Flange Valve {valve.Id.Value}"))
            {
                FlangeFailurePreprocessor.Attach(tx);
                tx.Start();

                try
                {
                    EnsureActiveViewShowsFlanges(doc);

                    if (!baseFlangeSymbol.IsActive)
                    {
                        baseFlangeSymbol.Activate();
                        doc.Regenerate();
                    }

                    foreach (Connector vc in targetConnectors)
                    {
                        var sideOutcome = PlaceSingleFlangeAtValvePort(doc, valve, vc, baseFlangeSymbol, rating, flipOrientation);
                        if (sideOutcome.PlacedFlange != null && sideOutcome.PlacedFlange.IsValidObject)
                        {
                            candidateIds.Add(sideOutcome.PlacedFlange.Id);
                        }
                        else if (sideOutcome.AlreadyHasFlange)
                        {
                            res.AlreadyFlangedSides++;
                            diagnostics.Add("یک سمت از قبل فلنج دارد");
                        }
                        else if (!string.IsNullOrEmpty(sideOutcome.Reason))
                        {
                            diagnostics.Add(sideOutcome.Reason);
                        }
                    }

                    if (candidateIds.Count > 0)
                    {
                        TransactionStatus status = tx.Commit();
                        if (status == TransactionStatus.Committed)
                        {
                            // بررسی نهایی پس از Commit برای اطمینان ۱۰۰٪ از اینکه المان‌ها در دیتابیس مدل باقی مانده‌اند
                            foreach (ElementId id in candidateIds)
                            {
                                if (doc.GetElement(id) is FamilyInstance validFi && validFi.IsValidObject)
                                {
                                    res.PlacedFlangeIds.Add(id);
                                }
                            }
                            res.PlacedCount = res.PlacedFlangeIds.Count;
                        }

                        if (res.PlacedCount == 0)
                        {
                            res.SummaryMessage = "تراکنش Revit به دلیل محدودیت هندسی فمیلی بازگشت داده شد (RolledBack).";
                        }
                        else
                        {
                            res.SummaryMessage = $"{res.PlacedCount} عدد فلنج با موفقیت نصب شد.";
                        }
                    }
                    else
                    {
                        tx.RollBack();
                        if (res.AlreadyFlangedSides > 0 && diagnostics.All(d => d.Contains("از قبل فلنج")))
                            res.SummaryMessage = "هر دو سمت این شیر از قبل دارای فلنج هستند.";
                        else
                            res.SummaryMessage = diagnostics.Count > 0 ? string.Join(" | ", diagnostics.Distinct()) : "لوله‌ای متصل به کانکتورهای شیر یافت نشد.";
                    }
                }
                catch (Exception ex)
                {
                    Log($"PlaceFlangesOnValve exception on valve {valve.Id.Value}: {ex}");
                    if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                    res.PlacedCount = 0;
                    res.PlacedFlangeIds.Clear();
                    res.SummaryMessage = "خطا در حین جایگذاری: " + ex.Message;
                }
            }

            return res;
        }

        private static void EnsureActiveViewShowsFlanges(Document doc)
        {
            try
            {
                Autodesk.Revit.DB.View av = doc?.ActiveView;
                if (av == null || av.IsTemplate) return;

                // در نماهای Coarse و Medium رویت معمولاً اتصالات لوله‌کشی را به‌صورت تک‌خطی (بدون حجم فلنج) نشان می‌دهد
                if (av.DetailLevel == ViewDetailLevel.Coarse || av.DetailLevel == ViewDetailLevel.Medium)
                {
                    try { av.DetailLevel = ViewDetailLevel.Fine; } catch { }
                }

                foreach (var bic in new[] { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory })
                {
                    try
                    {
                        Category cat = Category.GetCategory(doc, bic);
                        if (cat != null && av.GetCategoryHidden(cat.Id))
                            av.SetCategoryHidden(cat.Id, false);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private class SinglePortOutcome
        {
            public FamilyInstance PlacedFlange { get; set; }
            public bool AlreadyHasFlange { get; set; }
            public string Reason { get; set; }
        }

        private static SinglePortOutcome PlaceSingleFlangeAtValvePort(
            Document doc,
            FamilyInstance valve,
            Connector vc,
            FamilySymbol baseFlangeSymbol,
            string rating,
            bool flipOrientation)
        {
            var outcome = new SinglePortOutcome();
            XYZ valvePortPt = vc.Origin;
            double targetRadiusFt = vc.Radius;

            // ۱. بررسی اینکه آیا در این سمت شیر از قبل فلنج وجود دارد یا خیر
            Pipe connectedPipe = null;
            Connector pipeConAtValve = null;

            foreach (Connector refCon in vc.AllRefs)
            {
                if (refCon?.Owner == null || refCon.Owner.Id == valve.Id) continue;
                if (refCon.ConnectorType != ConnectorType.End && refCon.ConnectorType != ConnectorType.Curve) continue;

                if (refCon.Owner is FamilyInstance adjFi && IsFlangeElement(adjFi))
                {
                    outcome.AlreadyHasFlange = true;
                    return outcome;
                }

                if (refCon.Owner is Pipe p)
                {
                    connectedPipe = p;
                    pipeConAtValve = refCon;
                }
            }

            if (HasExistingFlangeAtPoint(doc, valvePortPt, valve.Id))
            {
                outcome.AlreadyHasFlange = true;
                return outcome;
            }

            // ۲. اگر لوله مستقیماً در AllRefs نبود، جستجوی هندسی نزدیک‌ترین سر لوله به کانکتور شیر
            if (connectedPipe == null)
            {
                double bestDist = 0.25; // حداکثر حدود 75 میلی‌متر فاصله
                foreach (Pipe p in new FilteredElementCollector(doc).OfClass(typeof(Pipe)))
                {
                    foreach (Connector pc in GetPipingConnectors(p))
                    {
                        double d = pc.Origin.DistanceTo(valvePortPt);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            connectedPipe = p;
                            pipeConAtValve = pc;
                        }
                    }
                }
            }

            if (connectedPipe == null || !(connectedPipe.Location is LocationCurve lc) || !(lc.Curve is Line pipeLine))
            {
                outcome.Reason = "لوله مستقیمی در مجاورت کانکتور شیر یافت نشد";
                return outcome;
            }

            double pipeRadiusFt = connectedPipe.Diameter * 0.5;
            if (targetRadiusFt <= 1e-4)
                targetRadiusFt = pipeRadiusFt;

            XYZ p0 = pipeLine.GetEndPoint(0);
            XYZ p1 = pipeLine.GetEndPoint(1);
            bool valveIsAtPipeStart = p0.DistanceTo(valvePortPt) <= p1.DistanceTo(valvePortPt);
            XYZ pipeFarPt = valveIsAtPipeStart ? p1 : p0;
            XYZ pipeNearPt = valveIsAtPipeStart ? p0 : p1;

            double pipeLengthFt = pipeNearPt.DistanceTo(pipeFarPt);
            if (pipeLengthFt < 15.0 / 304.8)
            {
                outcome.Reason = "طول لوله متصل کمتر از ۱۵ میلی‌متر است و فضای کافی برای فلنج ندارد";
                return outcome;
            }

            // بردار یکه خط لوله دقیقاً در راستای هندسی لوله اصلی (از سر نزدیک شیر به سمت انتهای دور لوله)
            // این بردار ۱۰۰٪ هم‌راستا با محور اصلی لوله است و هرگز باعث زاویه‌دار شدن لوله یا شکستن زانوهای متصل نمی‌شود
            XYZ pipeAxis = (pipeFarPt - pipeNearPt).Normalize();

            // ۳. انتخاب یا ساخت FamilySymbol هم‌سایز با قطر شیر/لوله
            FamilySymbol symbolToUse = ResolveOrPrepareSymbolForSize(doc, baseFlangeSymbol, targetRadiusFt, connectedPipe, rating);
            if (!symbolToUse.IsActive)
            {
                symbolToUse.Activate();
                doc.Regenerate();
            }

            // ۴. قطع اتصال موقت شیر و لوله قبل از درج فلنج
            if (pipeConAtValve != null && vc.IsConnectedTo(pipeConAtValve))
            {
                try { vc.DisconnectFrom(pipeConAtValve); } catch { }
            }

            // ۵. ساخت نمونه فلنج با Level مرجع شیر/لوله تا در پلان‌های دوبعدی و نمای سه‌بعدی در تراز صحیح دیده شود
            Level refLevel = doc.GetElement(valve.LevelId) as Level
                             ?? doc.GetElement(connectedPipe.ReferenceLevel?.Id ?? ElementId.InvalidElementId) as Level;

            FamilyInstance flange = refLevel != null
                ? doc.Create.NewFamilyInstance(pipeNearPt, symbolToUse, refLevel, Autodesk.Revit.DB.Structure.StructuralType.NonStructural)
                : doc.Create.NewFamilyInstance(pipeNearPt, symbolToUse, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);

            doc.Regenerate();

            var fCons = GetPipingConnectors(flange);
            if (fCons.Count < 2)
            {
                doc.Delete(flange.Id);
                try { if (pipeConAtValve != null) vc.ConnectTo(pipeConAtValve); } catch { }
                outcome.Reason = $"فمیلی انتخاب‌شده ({symbolToUse.Name}) دارای ۲ کانکتور لوله‌کشی نیست ({fCons.Count} کانکتور دارد)";
                return outcome;
            }

            // ۶. تطبیق هوشمند سایز فلنج با قطر لوله و شیر (پشتیبانی از جداول متریک DN، اینچی NPS، پارامترهای Instance و Type)
            EnsureFlangeSizedAndVisible(doc, flange, targetRadiusFt, pipeRadiusFt, connectedPipe, rating);
            doc.Regenerate();

            // ۷. تشخیص دقیق و هوشمند کانکتور سمت شیر (Flange Face) و کانکتور سمت لوله (Pipe Hub) بر اساس هندسه سه‌بعدی و مشخصات
            var (initValveCon, initPipeCon) = IdentifyFlangeConnectors(flange, flipOrientation);
            int valveSideConId = initValveCon.Id;
            int pipeSideConId = initPipeCon.Id;

            // ۸. چرخش سه‌بعدی فلنج تا وجه فلنج به سمت شیر (-pipeAxis) و گردن فلنج به سمت لوله (+pipeAxis) تنظیم شود
            var orientedTuple = OrientFlangeAlongPipe(doc, flange, valveSideConId, pipeSideConId, vc, pipeAxis);
            valveSideConId = orientedTuple.valveSideConId;
            pipeSideConId = orientedTuple.pipeSideConId;
            doc.Regenerate();

            // ۹. نشاندن دقیق کانکتور وجه فلنج روی سر شیر (pipeNearPt)
            SnapFlangeConnectorToPoint(doc, flange, valveSideConId, pipeNearPt);

            // بازخوانی موقعیت کانکتورهای فلنج پس از جابجایی
            fCons = GetPipingConnectors(flange);
            Connector fcValve = fCons.FirstOrDefault(c => c.Id == valveSideConId) ?? fCons[0];
            Connector fcPipe = fCons.FirstOrDefault(c => c.Id == pipeSideConId) ?? fCons[1];

            // اندازه‌گیری ضخامت/طول واقعی فلنج در راستای محور لوله
            double actualFlangeSpanFt = (fcPipe.Origin - fcValve.Origin).DotProduct(pipeAxis);
            if (actualFlangeSpanFt < 1e-4) actualFlangeSpanFt = fcValve.Origin.DistanceTo(fcPipe.Origin);

            double fallbackSpanFt = FlangeTool.Thickness(targetRadiusFt * 2.0 * 304.8, rating) / 304.8;
            double effectiveSpanFt = actualFlangeSpanFt >= (1.5 / 304.8) ? actualFlangeSpanFt : fallbackSpanFt;
            effectiveSpanFt = Math.Max(effectiveSpanFt, 12.0 / 304.8); // حداقل 12 میلی‌متر

            double minReqPipeFt = effectiveSpanFt + (5.0 / 304.8);
            if (pipeLengthFt <= minReqPipeFt)
            {
                doc.Delete(flange.Id);
                try { if (pipeConAtValve != null) vc.ConnectTo(pipeConAtValve); } catch { }
                outcome.Reason = "طول لوله کوتاه‌تر از ضخامت فلنج است";
                return outcome;
            }

            // ۱۰. کوتاه کردن لوله دقیقاً در امتداد محور خط لوله (Collinear)
            // این نقطه ۱۰۰٪ روی خط لوله قرار می‌گیرد؛ زاویه لوله مطلقاً تغییر نمی‌کند و اتصال زانوی انتهای لوله سالم می‌ماند
            XYZ newPipeStartPt = pipeNearPt + pipeAxis * effectiveSpanFt;

            lc.Curve = valveIsAtPipeStart
                ? Line.CreateBound(newPipeStartPt, pipeFarPt)
                : Line.CreateBound(pipeFarPt, newPipeStartPt);

            doc.Regenerate();

            // تنظیم نهایی انطباق کانکتور هاب با سر لوله بدون کوچک‌ترین درز (Zero Gap)
            fCons = GetPipingConnectors(flange);
            fcPipe = fCons.FirstOrDefault(c => c.Id == pipeSideConId) ?? fCons[1];
            double hubProjDist = (fcPipe.Origin - pipeNearPt).DotProduct(pipeAxis);
            if (hubProjDist > (2.0 / 304.8) && hubProjDist < (pipeLengthFt - (5.0 / 304.8)))
            {
                XYZ seamlessEndPt = pipeNearPt + pipeAxis * hubProjDist;
                lc.Curve = valveIsAtPipeStart
                    ? Line.CreateBound(seamlessEndPt, pipeFarPt)
                    : Line.CreateBound(pipeFarPt, seamlessEndPt);
                doc.Regenerate();
            }

            // ۱۱. کپی کردن پارامترهای خط (Line Number / Service) از شیر یا لوله روی فلنج جدید
            CopyPipingParameters(valve, connectedPipe, flange);

            // ۱۲. برقراری اتصال منطقی کانکتورها (Logical MEP ConnectTo)
            fCons = GetPipingConnectors(flange);
            fcValve = fCons.FirstOrDefault(c => c.Id == valveSideConId) ?? fCons[0];
            fcPipe = fCons.FirstOrDefault(c => c.Id == pipeSideConId) ?? fCons[1];

            try { fcValve.Radius = vc.Radius; } catch { }
            try { fcPipe.Radius = pipeRadiusFt; } catch { }

            // الف) اتصال وجه فلنج به پورت شیر
            try
            {
                if (!fcValve.IsConnectedTo(vc))
                {
                    fcValve.ConnectTo(vc);
                }
            }
            catch (Exception ex)
            {
                Log($"Note: fcValve.ConnectTo(vc) on valve {valve.Id.Value}: {ex.Message}");
            }

            // ب) اتصال گردن فلنج به سر لوله
            try
            {
                Connector nearestPipeCon = GetPipingConnectors(connectedPipe)
                    .OrderBy(c => c.Origin.DistanceTo(fcPipe.Origin))
                    .FirstOrDefault();

                if (nearestPipeCon != null && !fcPipe.IsConnectedTo(nearestPipeCon))
                {
                    try { fcPipe.Radius = nearestPipeCon.Radius; } catch { }
                    if (nearestPipeCon.Origin.DistanceTo(fcPipe.Origin) < 0.05)
                    {
                        fcPipe.ConnectTo(nearestPipeCon);
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"Note: fcPipe.ConnectTo(pipe) on valve {valve.Id.Value}: {ex.Message}");
            }

            doc.Regenerate();

            if (!flange.IsValidObject)
            {
                outcome.Reason = "فمیلی فلنج پس از اتصال توسط Revit پذیرفته نشد";
                return outcome;
            }

            outcome.PlacedFlange = flange;
            Log($"Successfully placed flange {flange.Id.Value} on valve {valve.Id.Value} at ({pipeNearPt.X * 304.8:0},{pipeNearPt.Y * 304.8:0},{pipeNearPt.Z * 304.8:0}) mm");
            return outcome;
        }

        private static void SnapFlangeConnectorToPoint(Document doc, FamilyInstance flange, int valveSideConId, XYZ targetPt)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var fCons = GetPipingConnectors(flange);
                Connector fcValve = fCons.FirstOrDefault(c => c.Id == valveSideConId) ?? fCons.FirstOrDefault();
                if (fcValve == null) break;

                XYZ delta = targetPt - fcValve.Origin;
                if (delta.GetLength() <= 1e-5) break;

                ElementTransformUtils.MoveElement(doc, flange.Id, delta);
                doc.Regenerate();
            }
        }

        /// <summary>
        /// تشخیص هوشمند وجه فلنج (رو به شیر) و گردن فلنج (رو به لوله) با ترکیبی از بررسی قطر هندسی، توضیحات و مشخصات
        /// </summary>
        private static (Connector valveCon, Connector pipeCon) IdentifyFlangeConnectors(
            FamilyInstance flange,
            bool userFlipped)
        {
            var cons = GetPipingConnectors(flange);
            if (cons.Count < 2)
            {
                return (cons.FirstOrDefault(), cons.LastOrDefault());
            }

            Connector c0 = cons[0];
            Connector c1 = cons[1];

            // ۱. بررسی توضیحات متنی (Description)
            string d0 = (c0.Description ?? "").ToLowerInvariant();
            string d1 = (c1.Description ?? "").ToLowerInvariant();

            bool c0IsFaceDesc = d0.Contains("face") || d0.Contains("flange") || d0.Contains("rf") || d0.Contains("ff") || d0.Contains("mating");
            bool c1IsFaceDesc = d1.Contains("face") || d1.Contains("flange") || d1.Contains("rf") || d1.Contains("ff") || d1.Contains("mating");
            bool c0IsHubDesc = d0.Contains("hub") || d0.Contains("pipe") || d0.Contains("weld") || d0.Contains("neck") || d0.Contains("bw") || d0.Contains("sw");
            bool c1IsHubDesc = d1.Contains("hub") || d1.Contains("pipe") || d1.Contains("weld") || d1.Contains("neck") || d1.Contains("bw") || d1.Contains("sw");

            if (c0IsFaceDesc || c1IsHubDesc)
                return userFlipped ? (c1, c0) : (c0, c1);
            if (c1IsFaceDesc || c0IsHubDesc)
                return userFlipped ? (c0, c1) : (c1, c0);

            // ۲. بررسی قطر خارجی حجم سه‌بعدی سالید در حوالی هر کانکتور (وجه فلنج دیسک بزرگ دارد، گردن قطر کوچکتری دارد)
            double r0 = MeasureSolidRadiusNearConnector(flange, c0);
            double r1 = MeasureSolidRadiusNearConnector(flange, c1);
            if (Math.Abs(r0 - r1) > 0.008) // تفاوت بیش از ۲.۵ میلی‌متر در شعاع
            {
                if (r0 > r1)
                    return userFlipped ? (c1, c0) : (c0, c1);
                else
                    return userFlipped ? (c0, c1) : (c1, c0);
            }

            // ۳. بررسی وضعیت IsPrimary در رویت
            bool c0Primary = false;
            try { c0Primary = c0.GetMEPConnectorInfo()?.IsPrimary == true; } catch { }
            if (c0Primary)
                return userFlipped ? (c1, c0) : (c0, c1);

            return userFlipped ? (c1, c0) : (c0, c1);
        }

        private static double MeasureSolidRadiusNearConnector(FamilyInstance fi, Connector c)
        {
            try
            {
                Options opt = new Options { DetailLevel = ViewDetailLevel.Fine };
                GeometryElement geom = fi.get_Geometry(opt);
                if (geom == null) return 0;

                XYZ cPt = c.Origin;
                XYZ cNorm = c.CoordinateSystem.BasisZ.Normalize();
                double maxRad = 0;

                void ProcessSolid(Solid s)
                {
                    if (s == null || s.Volume <= 1e-6) return;
                    foreach (Edge e in s.Edges)
                    {
                        Curve crv = e.AsCurve();
                        if (crv == null) continue;
                        foreach (XYZ pt in new[] { crv.GetEndPoint(0), crv.GetEndPoint(1) })
                        {
                            double along = Math.Abs(cNorm.DotProduct(pt - cPt));
                            if (along < 0.05) // حوالی صفحه کانکتور
                            {
                                double rad = (pt - cPt).CrossProduct(cNorm).GetLength();
                                if (rad > maxRad) maxRad = rad;
                            }
                        }
                    }
                }

                foreach (GeometryObject go in geom)
                {
                    if (go is Solid sol) ProcessSolid(sol);
                    else if (go is GeometryInstance gi)
                    {
                        GeometryElement instGeom = gi.GetInstanceGeometry();
                        if (instGeom != null)
                        {
                            foreach (GeometryObject igo in instGeom)
                                if (igo is Solid isol) ProcessSolid(isol);
                        }
                    }
                }
                return maxRad;
            }
            catch { return 0; }
        }

        private static (int valveSideConId, int pipeSideConId) OrientFlangeAlongPipe(
            Document doc,
            FamilyInstance flange,
            int initialValveSideConId,
            int initialPipeSideConId,
            Connector valveCon,
            XYZ pipeAxis)
        {
            int vId = initialValveSideConId;
            int pId = initialPipeSideConId;

            var cons = GetPipingConnectors(flange);
            Connector fcValve = cons.FirstOrDefault(c => c.Id == vId) ?? cons[0];
            Connector fcPipe = cons.FirstOrDefault(c => c.Id == pId) ?? cons[1];

            // در استاندارد رویت، بردار نرمال کانکتور وجه فلنج باید به سمت شیر باشد (-pipeAxis)
            XYZ targetValveNormal = -pipeAxis;
            XYZ curValveNormal = fcValve.CoordinateSystem.BasisZ.Normalize();

            double dot = Math.Max(-1.0, Math.Min(1.0, curValveNormal.DotProduct(targetValveNormal)));
            double angle = Math.Acos(dot);

            if (angle > 1e-5)
            {
                XYZ rotAxis = curValveNormal.CrossProduct(targetValveNormal);
                if (rotAxis.GetLength() < 1e-5)
                {
                    rotAxis = Math.Abs(curValveNormal.Z) < 0.9
                        ? curValveNormal.CrossProduct(XYZ.BasisZ)
                        : curValveNormal.CrossProduct(XYZ.BasisX);
                }

                Line axisLine = Line.CreateUnbound(fcValve.Origin, rotAxis.Normalize());
                ElementTransformUtils.RotateElement(doc, flange.Id, axisLine, angle);
                doc.Regenerate();
            }

            // بررسی راستای کانکتور سمت لوله (fcPipe):
            // اگر کانکتور سمت لوله به جای جهت +pipeAxis در خلاف جهت قرار گرفته، دو شناسه را جابجا و مجدداً هم‌راستا می‌کنیم
            cons = GetPipingConnectors(flange);
            fcValve = cons.FirstOrDefault(c => c.Id == vId) ?? cons[0];
            fcPipe = cons.FirstOrDefault(c => c.Id == pId) ?? cons[1];

            XYZ spanVec = fcPipe.Origin - fcValve.Origin;
            if (spanVec.GetLength() > 1e-3 && spanVec.Normalize().DotProduct(pipeAxis) < -0.3)
            {
                // معکوس کردن انتخاب دو کانکتور به جای چرخش‌های متفرقه
                int tmp = vId;
                vId = pId;
                pId = tmp;

                cons = GetPipingConnectors(flange);
                fcValve = cons.FirstOrDefault(c => c.Id == vId) ?? cons[0];
                fcPipe = cons.FirstOrDefault(c => c.Id == pId) ?? cons[1];

                curValveNormal = fcValve.CoordinateSystem.BasisZ.Normalize();
                dot = Math.Max(-1.0, Math.Min(1.0, curValveNormal.DotProduct(targetValveNormal)));
                angle = Math.Acos(dot);
                if (angle > 1e-5)
                {
                    XYZ rotAxis = curValveNormal.CrossProduct(targetValveNormal);
                    if (rotAxis.GetLength() < 1e-5)
                    {
                        rotAxis = Math.Abs(curValveNormal.Z) < 0.9
                            ? curValveNormal.CrossProduct(XYZ.BasisZ)
                            : curValveNormal.CrossProduct(XYZ.BasisX);
                    }
                    ElementTransformUtils.RotateElement(doc, flange.Id, Line.CreateUnbound(fcValve.Origin, rotAxis.Normalize()), angle);
                    doc.Regenerate();
                }
            }

            // هم‌تراز کردن زاویه Roll حول محور لوله
            cons = GetPipingConnectors(flange);
            fcValve = cons.FirstOrDefault(c => c.Id == vId) ?? cons[0];
            try
            {
                XYZ u1 = fcValve.CoordinateSystem.BasisY - pipeAxis * fcValve.CoordinateSystem.BasisY.DotProduct(pipeAxis);
                XYZ u2 = valveCon.CoordinateSystem.BasisY - pipeAxis * valveCon.CoordinateSystem.BasisY.DotProduct(pipeAxis);
                if (u1.GetLength() > 1e-4 && u2.GetLength() > 1e-4)
                {
                    u1 = u1.Normalize();
                    u2 = u2.Normalize();
                    double rollDot = Math.Max(-1.0, Math.Min(1.0, u1.DotProduct(u2)));
                    double rollAngle = Math.Acos(rollDot);
                    if (rollAngle > 1e-4)
                    {
                        if (u1.CrossProduct(u2).DotProduct(pipeAxis) < 0)
                            rollAngle = -rollAngle;
                        ElementTransformUtils.RotateElement(doc, flange.Id, Line.CreateUnbound(fcValve.Origin, pipeAxis), rollAngle);
                    }
                }
            }
            catch { }

            return (vId, pId);
        }

        private static bool HasExistingFlangeAtPoint(Document doc, XYZ pt, ElementId ignoreValveId)
        {
            var cats = new[] { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory };
            foreach (var bic in cats)
            {
                foreach (FamilyInstance fi in new FilteredElementCollector(doc)
                    .OfCategory(bic)
                    .WhereElementIsNotElementType()
                    .OfType<FamilyInstance>())
                {
                    if (fi.Id == ignoreValveId || !IsFlangeElement(fi)) continue;
                    foreach (var c in GetPipingConnectors(fi))
                    {
                        if (c.Origin.DistanceTo(pt) < 0.04) // ~12 mm
                            return true;
                    }
                }
            }
            return false;
        }

        private static List<double> BuildCandidateRadiiFt(double targetRadiusFt, double pipeRadiusFt)
        {
            var list = new List<double>();
            void AddUnique(double r)
            {
                if (r > 1e-4 && !list.Any(x => Math.Abs(x - r) < 1e-5))
                    list.Add(r);
            }

            AddUnique(pipeRadiusFt);
            AddUnique(targetRadiusFt);

            double refDiaMm = (pipeRadiusFt > 1e-4 ? pipeRadiusFt : targetRadiusFt) * 2.0 * 304.8;

            // نزدیک‌ترین سایز استاندارد متریک (DN)
            double nearestMetricMm = StandardMetricDnMm.OrderBy(dn => Math.Abs(dn - refDiaMm)).First();
            AddUnique((nearestMetricMm * 0.5) / 304.8);

            // نزدیک‌ترین سایز استاندارد اینچی (NPS) برای فمیلی‌های دارای Lookup Table امپریال
            double refInches = refDiaMm / 25.4;
            double nearestNpsIn = StandardImperialNpsInches.OrderBy(nps => Math.Abs(nps - refInches)).First();
            AddUnique((nearestNpsIn * 0.5) / 12.0);

            return list;
        }

        private static bool ConnectorsMatchRadius(FamilyInstance flange, double expectedRadiusFt)
        {
            var cs = GetPipingConnectors(flange);
            return cs.Count > 0 && cs.All(c => Math.Abs(c.Radius - expectedRadiusFt) <= 2.5 / 304.8);
        }

        /// <summary>
        /// تضمین تطبیق سایز کانکتور و هندسه سه‌بعدی فلنج با قطر لوله و شیر
        /// </summary>
        private static void EnsureFlangeSizedAndVisible(
            Document doc,
            FamilyInstance flange,
            double targetRadiusFt,
            double pipeRadiusFt,
            Pipe connectedPipe,
            string rating)
        {
            var candidateRadii = BuildCandidateRadiiFt(targetRadiusFt, pipeRadiusFt);
            long famId = flange.Symbol?.Family?.Id.Value ?? -1;
            _familyConnectorParams.TryGetValue(famId, out HashSet<string> extraNames);

            // ۱. تلاش برای تنظیم پارامترهای Instance با مقادیر کاندید (لوله، شیر، متریک DN، اینچی NPS)
            foreach (double rFt in candidateRadii)
            {
                ApplySafeBoreSizeToFlange(flange, rFt, connectedPipe, extraNames);
                doc.Regenerate();
                if (ConnectorsMatchRadius(flange, targetRadiusFt))
                    break;
            }

            // ۲. اگر هنوز سایز کانکتور فلنج تغییر نکرده است، پارامترهای Double روی Instance که هم‌اندازهٔ شعاع/قطر فعلی کانکتور هستند را تنظیم کن
            if (!ConnectorsMatchRadius(flange, targetRadiusFt))
            {
                try
                {
                    var cons = GetPipingConnectors(flange);
                    if (cons.Count > 0)
                    {
                        double curR = cons[0].Radius;
                        double curD = curR * 2.0;
                        foreach (double rFt in candidateRadii)
                        {
                            foreach (Parameter p in flange.Parameters)
                            {
                                if (p == null || p.IsReadOnly || p.StorageType != StorageType.Double) continue;
                                double v = p.AsDouble();
                                try
                                {
                                    if (Math.Abs(v - curR) < 1e-4) p.Set(rFt);
                                    else if (Math.Abs(v - curD) < 1e-4) p.Set(rFt * 2.0);
                                }
                                catch { }
                            }
                            doc.Regenerate();
                            if (ConnectorsMatchRadius(flange, targetRadiusFt))
                                break;
                        }
                    }
                }
                catch { }
            }

            // ۳. اگر فمیلی از نوع Type-Driven است، تیپ DN مناسب را بساز یا انتخاب کن و به فلنج نسبت بده
            if (!ConnectorsMatchRadius(flange, targetRadiusFt) && flange.Symbol != null)
            {
                FamilySymbol sizedSym = ResolveOrPrepareSymbolForSize(doc, flange.Symbol, targetRadiusFt, connectedPipe, rating);
                if (sizedSym != null && sizedSym.Id != flange.GetTypeId())
                {
                    try
                    {
                        if (!sizedSym.IsActive) { sizedSym.Activate(); doc.Regenerate(); }
                        flange.ChangeTypeId(sizedSym.Id);
                        doc.Regenerate();
                    }
                    catch { }
                }

                foreach (double rFt in candidateRadii)
                {
                    ApplySafeBoreSizeToFlange(flange, rFt, connectedPipe, extraNames);
                    doc.Regenerate();
                    if (ConnectorsMatchRadius(flange, targetRadiusFt))
                        break;
                }
            }

            // ۴. بررسی ابعاد هندسی حجم سه‌بعدی فلنج:
            // اگر فمیلی فاقد Lookup Table باشد و قطر خارجی دیسک فلنج (Outside/Flange Diameter) کوچکتر از لوله مانده باشد (که باعث پنهان شدن فلنج داخل لوله می‌شود)،
            // ابعاد خارجی استاندارد ASME B16.5 را روی پارامترهای قطر خارجی و ضخامت اعمال می‌کنیم.
            EnsureOuterFlangeDimensionsVisible(doc, flange, targetRadiusFt, rating);
        }

        private static double GetElementSolidCrossSizeFt(Element elem)
        {
            try
            {
                BoundingBoxXYZ bb = elem?.get_BoundingBox(null);
                if (bb == null) return 0;
                double dx = Math.Abs(bb.Max.X - bb.Min.X);
                double dy = Math.Abs(bb.Max.Y - bb.Min.Y);
                double dz = Math.Abs(bb.Max.Z - bb.Min.Z);
                return Math.Max(dx, Math.Max(dy, dz));
            }
            catch { return 0; }
        }

        private static double StandardFlangeOuterDiameterMm(double nbMm, string rating)
        {
            // قطر خارجی استاندارد دیسک فلنج طبق ASME B16.5 / EN 1092-1
            (double dn, double od)[] table150 =
            {
                (15, 90), (20, 100), (25, 110), (32, 115), (40, 125), (50, 150), (65, 180),
                (80, 190), (100, 230), (125, 255), (150, 280), (200, 345), (250, 405),
                (300, 485), (350, 535), (400, 595), (450, 635), (500, 700), (600, 815)
            };
            var nearest = table150.OrderBy(x => Math.Abs(x.dn - nbMm)).First();
            double factor = (rating ?? "").Contains("300") ? 1.08 : (rating ?? "").Contains("600") ? 1.15 : 1.0;
            return Math.Max(nbMm * 1.45, nearest.od * factor);
        }

        private static void EnsureOuterFlangeDimensionsVisible(Document doc, FamilyInstance flange, double targetRadiusFt, string rating)
        {
            try
            {
                double targetDiaFt = targetRadiusFt * 2.0;
                double currentMaxSpanFt = GetElementSolidCrossSizeFt(flange);

                // اگر قطر خارجی حجم سه‌بعدی فلنج از ۱.۱۸ برابر قطر لوله بزرگ‌تر است، یعنی Lookup Table فمیلی به‌درستی کار کرده و نیازی به دستکاری نیست
                if (currentMaxSpanFt >= targetDiaFt * 1.18)
                    return;

                double nbMm = targetDiaFt * 304.8;
                double odFt = StandardFlangeOuterDiameterMm(nbMm, rating) / 304.8;
                double thkFt = FlangeTool.Thickness(nbMm, rating) / 304.8;
                double bcdFt = (targetDiaFt + odFt) * 0.5;

                string[] odParamNames = { "Flange Diameter", "Outside Diameter", "Outer Diameter", "Flange Outside Diameter", "D", "OD", "d2" };
                string[] thkParamNames = { "Flange Thickness", "Thickness", "Length", "Flange Length", "b", "t", "T", "C" };
                string[] bcdParamNames = { "Bolt Circle Diameter", "Bolt Circle", "Pitch Circle Diameter", "BCD", "k" };

                foreach (Element targetElem in new Element[] { flange, flange.Symbol })
                {
                    if (targetElem == null) continue;
                    foreach (Parameter p in targetElem.Parameters)
                    {
                        if (p == null || p.IsReadOnly || p.StorageType != StorageType.Double) continue;
                        string pn = (p.Definition?.Name ?? "").Trim();
                        if (odParamNames.Any(n => pn.Equals(n, StringComparison.OrdinalIgnoreCase)) && p.AsDouble() < targetDiaFt * 1.15)
                        {
                            try { p.Set(odFt); } catch { }
                        }
                        else if (bcdParamNames.Any(n => pn.Equals(n, StringComparison.OrdinalIgnoreCase)) && p.AsDouble() < targetDiaFt * 1.08)
                        {
                            try { p.Set(bcdFt); } catch { }
                        }
                        else if (thkParamNames.Any(n => pn.Equals(n, StringComparison.OrdinalIgnoreCase)) && p.AsDouble() < 5.0 / 304.8)
                        {
                            try { p.Set(thkFt); } catch { }
                        }
                    }
                }
                doc.Regenerate();
            }
            catch { }
        }

        /// <summary>
        /// اگر فمیلی فلنج از نوع Type-Driven باشد (هر سایز یک Type جدا)، تیپ مناسب را پیدا یا Duplicate می‌کند
        /// </summary>
        private static FamilySymbol ResolveOrPrepareSymbolForSize(
            Document doc,
            FamilySymbol baseSymbol,
            double targetRadiusFt,
            Pipe connectedPipe,
            string rating)
        {
            if (baseSymbol?.Family == null) return baseSymbol;
            double targetDiaFt = targetRadiusFt * 2.0;
            int targetDnMm = (int)Math.Round(targetDiaFt * 304.8);
            long famId = baseSymbol.Family.Id.Value;
            _familyConnectorParams.TryGetValue(famId, out HashSet<string> extraNames);

            // ۱. اگر در همین فمیلی، تیپی وجود دارد که پارامتر قطر اسمی یا نام آن دقیقاً برابر سایز شیر است، همان را برگردان
            foreach (ElementId id in baseSymbol.Family.GetFamilySymbolIds())
            {
                if (doc.GetElement(id) is FamilySymbol s)
                {
                    double symDia = ReadSymbolBoreDiameterFt(s, extraNames);
                    if (symDia > 0 && Math.Abs(symDia - targetDiaFt) < 2.0 / 304.8)
                        return s;
                }
            }

            foreach (ElementId id in baseSymbol.Family.GetFamilySymbolIds())
            {
                if (doc.GetElement(id) is FamilySymbol s &&
                    Regex.IsMatch(s.Name ?? "", @"(^|\D)" + targetDnMm + @"(\D|$)"))
                {
                    return s;
                }
            }

            // ۲. اگر پارامتر سایز روی خود FamilySymbol (به‌صورت Type Parameter قابل ویرایش) تعریف شده باشد، یک تیپ اختصاصی برای این سایز بساز
            if (HasEditableBoreSizeParameter(baseSymbol, extraNames))
            {
                string dnTypeName = $"{baseSymbol.Name} - DN{targetDnMm}";
                FamilySymbol existingDn = null;
                foreach (ElementId id in baseSymbol.Family.GetFamilySymbolIds())
                {
                    if (doc.GetElement(id) is FamilySymbol s &&
                        s.Name.Equals(dnTypeName, StringComparison.OrdinalIgnoreCase))
                    {
                        existingDn = s;
                        break;
                    }
                }

                if (existingDn == null)
                {
                    try { existingDn = baseSymbol.Duplicate(dnTypeName) as FamilySymbol; } catch { }
                }

                if (existingDn != null)
                {
                    double pipeRadiusFt = connectedPipe != null ? connectedPipe.Diameter * 0.5 : targetRadiusFt;
                    foreach (double rFt in BuildCandidateRadiiFt(targetRadiusFt, pipeRadiusFt))
                    {
                        ApplySafeBoreSizeToElement(existingDn, rFt, connectedPipe, extraNames);
                    }
                    return existingDn;
                }
            }

            return baseSymbol;
        }

        private static double ReadSymbolBoreDiameterFt(Element elem, HashSet<string> extraNames = null)
        {
            if (elem == null) return 0;
            foreach (Parameter p in elem.Parameters)
            {
                if (p == null || !p.HasValue || p.StorageType != StorageType.Double) continue;
                string n = (p.Definition?.Name ?? "").Trim();
                if (IsBoreDiameterParamName(n) || (extraNames != null && extraNames.Contains(n) && n.IndexOf("Radius", StringComparison.OrdinalIgnoreCase) < 0))
                    return p.AsDouble();
                if (IsBoreRadiusParamName(n) || (extraNames != null && extraNames.Contains(n) && n.IndexOf("Radius", StringComparison.OrdinalIgnoreCase) >= 0))
                    return p.AsDouble() * 2.0;
            }
            return 0;
        }

        private static bool HasEditableBoreSizeParameter(Element elem, HashSet<string> extraNames = null)
        {
            if (elem == null) return false;
            foreach (Parameter p in elem.Parameters)
            {
                if (p == null || p.IsReadOnly || p.StorageType != StorageType.Double) continue;
                string n = (p.Definition?.Name ?? "").Trim();
                if (IsBoreDiameterParamName(n) || IsBoreRadiusParamName(n) || (extraNames != null && extraNames.Contains(n)))
                    return true;
            }
            return false;
        }

        private static bool IsBoreDiameterParamName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (name.IndexOf("Outside", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Outer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Bolt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Face", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.Equals("Flange Diameter", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string[] allowed =
            {
                "Nominal Diameter", "NominalDiameter",
                "Nominal Diameter 1", "Nominal Diameter 2",
                "Flange Nominal Diameter", "Pipe Diameter", "Pipe Nominal Diameter",
                "Connector Diameter", "Conn Diameter",
                "Bore", "Bore Diameter", "Inside Diameter", "Inner Diameter",
                "Size", "Nominal Size", "Pipe Size",
                "DN", "ND", "D1", "D2", "d", "d1"
            };
            return allowed.Any(a => name.Equals(a, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsBoreRadiusParamName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (name.IndexOf("Outside", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Outer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Bolt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Fillet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Corner", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Bend", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            string[] allowed =
            {
                "Nominal Radius", "NominalRadius",
                "Nominal Radius 1", "Nominal Radius 2",
                "Flange Nominal Radius", "Pipe Radius", "Pipe Nominal Radius",
                "Connector Radius", "Conn Radius",
                "Bore Radius", "Inside Radius", "r", "R", "NR", "r1", "r2"
            };
            return allowed.Any(a => name.Equals(a, StringComparison.OrdinalIgnoreCase));
        }

        private static void ApplySafeBoreSizeToElement(Element elem, double targetRadiusFt, Pipe connectedPipe, HashSet<string> extraNames = null)
        {
            if (elem == null) return;
            double targetDiaFt = targetRadiusFt * 2.0;
            int targetDnMm = (int)Math.Round(targetDiaFt * 304.8);
            double pipeOdFt = targetDiaFt;

            try
            {
                Parameter pOd = connectedPipe?.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER);
                if (pOd != null && pOd.HasValue && pOd.AsDouble() > targetDiaFt)
                    pipeOdFt = pOd.AsDouble();
            }
            catch { }

            try
            {
                Parameter bipDia = elem.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (bipDia != null && !bipDia.IsReadOnly && bipDia.StorageType == StorageType.Double)
                    bipDia.Set(targetDiaFt);
            }
            catch { }

            string[] pipeOdNames = { "Pipe Outer Diameter", "Pipe Outside Diameter", "Pipe OD", "OD Pipe" };

            foreach (Parameter p in elem.Parameters)
            {
                if (p == null || p.IsReadOnly) continue;
                string pn = (p.Definition?.Name ?? "").Trim();
                if (string.IsNullOrEmpty(pn)) continue;

                try
                {
                    if (p.StorageType == StorageType.Double)
                    {
                        if (pipeOdNames.Any(n => pn.Equals(n, StringComparison.OrdinalIgnoreCase)))
                        {
                            p.Set(pipeOdFt);
                        }
                        else if (IsBoreRadiusParamName(pn) || (extraNames != null && extraNames.Contains(pn) && pn.IndexOf("Radius", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            p.Set(targetRadiusFt);
                        }
                        else if (IsBoreDiameterParamName(pn) || (extraNames != null && extraNames.Contains(pn)))
                        {
                            p.Set(targetDiaFt);
                        }
                    }
                    else if (p.StorageType == StorageType.Integer)
                    {
                        if (pn.Equals("DN", StringComparison.OrdinalIgnoreCase) || pn.Equals("ND", StringComparison.OrdinalIgnoreCase))
                        {
                            p.Set(targetDnMm);
                        }
                    }
                }
                catch { }
            }
        }

        private static void ApplySafeBoreSizeToFlange(FamilyInstance flange, double targetRadiusFt, Pipe connectedPipe, HashSet<string> extraNames = null)
        {
            ApplySafeBoreSizeToElement(flange, targetRadiusFt, connectedPipe, extraNames);

            foreach (Connector c in GetPipingConnectors(flange))
            {
                try
                {
                    if (Math.Abs(c.Radius - targetRadiusFt) > 1e-5)
                        c.Radius = targetRadiusFt;
                }
                catch { }
            }
        }

        private static void CopyPipingParameters(FamilyInstance valve, Pipe pipe, FamilyInstance flange)
        {
            string[] sharedNames = { "ISO Line Number", "ISO Service", "ISO Pipe Spec", "Comments" };
            foreach (string name in sharedNames)
            {
                try
                {
                    Parameter dst = flange.LookupParameter(name);
                    if (dst == null || dst.IsReadOnly || dst.StorageType != StorageType.String) continue;

                    Parameter src = valve?.LookupParameter(name);
                    if (src == null || string.IsNullOrWhiteSpace(src.AsString()))
                        src = pipe?.LookupParameter(name);

                    if (src != null && !string.IsNullOrWhiteSpace(src.AsString()))
                        dst.Set(src.AsString());
                }
                catch { }
            }
        }

        /// <summary>
        /// اگر شیر روی یک لوله ممتد قرار گرفته باشد که هنوز در محل شیر دو تکه نشده است، لوله را در دو سر شیر تقسیم می‌کند
        /// </summary>
        private static void TrySplitUnbrokenPipeUnderValve(Document doc, FamilyInstance valve, List<Connector> valveCons)
        {
            if (valveCons.Count < 2) return;
            foreach (var vc in valveCons)
            {
                foreach (Connector r in vc.AllRefs)
                    if (r.Owner is Pipe) return;
            }

            XYZ c0 = valveCons[0].Origin;
            XYZ c1 = valveCons[1].Origin;
            XYZ valveMid = (c0 + c1) * 0.5;

            Pipe hostPipe = null;
            foreach (Pipe p in new FilteredElementCollector(doc).OfClass(typeof(Pipe)))
            {
                if (!(p.Location is LocationCurve lc) || !(lc.Curve is Line line)) continue;
                var proj = line.Project(valveMid);
                if (proj != null && proj.Distance < 0.05)
                {
                    double d0 = line.GetEndPoint(0).DistanceTo(valveMid);
                    double d1 = line.GetEndPoint(1).DistanceTo(valveMid);
                    if (d0 > 0.25 && d1 > 0.25)
                    {
                        hostPipe = p;
                        break;
                    }
                }
            }

            if (hostPipe == null) return;

            using (var tx = new Transaction(doc, "Piping ISO: Split Pipe at Valve"))
            {
                FlangeFailurePreprocessor.Attach(tx);
                tx.Start();
                try
                {
                    ElementId newPipeId = PlumbingUtils.BreakCurve(doc, hostPipe.Id, valveMid);
                    if (newPipeId != ElementId.InvalidElementId)
                    {
                        Pipe pipeA = hostPipe;
                        Pipe pipeB = doc.GetElement(newPipeId) as Pipe;
                        TrimPipeEndToNearestValveConnector(pipeA, c0, c1, valveCons[0], valveCons[1]);
                        if (pipeB != null)
                            TrimPipeEndToNearestValveConnector(pipeB, c0, c1, valveCons[0], valveCons[1]);
                    }
                    tx.Commit();
                }
                catch
                {
                    if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                }
            }
        }

        private static void TrimPipeEndToNearestValveConnector(Pipe pipe, XYZ c0, XYZ c1, Connector vc0, Connector vc1)
        {
            if (!(pipe.Location is LocationCurve lc) || !(lc.Curve is Line line)) return;
            XYZ p0 = line.GetEndPoint(0);
            XYZ p1 = line.GetEndPoint(1);
            XYZ mid = (c0 + c1) * 0.5;

            bool modifyStart = p0.DistanceTo(mid) < p1.DistanceTo(mid);
            XYZ farEnd = modifyStart ? p1 : p0;

            bool closerToC0 = farEnd.DistanceTo(c0) < farEnd.DistanceTo(c1);
            XYZ targetPt = closerToC0 ? c0 : c1;
            Connector targetVc = closerToC0 ? vc0 : vc1;

            // تصویر نقطه کانکتور روی خط اصلی لوله تا زاویه لوله منحرف نشود
            IntersectionResult proj = line.Project(targetPt);
            XYZ safeTargetPt = proj != null ? proj.XYZPoint : targetPt;

            if (farEnd.DistanceTo(safeTargetPt) > 0.1)
            {
                lc.Curve = modifyStart ? Line.CreateBound(safeTargetPt, farEnd) : Line.CreateBound(farEnd, safeTargetPt);
                var pipeCon = GetPipingConnectors(pipe).OrderBy(c => c.Origin.DistanceTo(safeTargetPt)).FirstOrDefault();
                if (pipeCon != null)
                {
                    try { pipeCon.ConnectTo(targetVc); } catch { }
                }
            }
        }
    }

    public class FlangeFailurePreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor fa)
        {
            IList<FailureMessageAccessor> msgs = fa.GetFailureMessages();
            if (msgs == null || msgs.Count == 0) return FailureProcessingResult.Continue;

            bool resolvedAny = false;

            foreach (FailureMessageAccessor m in msgs)
            {
                FailureSeverity sev = m.GetSeverity();
                if (sev == FailureSeverity.Warning)
                {
                    fa.DeleteWarning(m);
                }
                else if (sev == FailureSeverity.Error)
                {
                    try
                    {
                        ValveFlangeService.Log($"PreprocessFailures Error: [{m.GetFailureDefinitionId().Guid}] {m.GetDescriptionText()}");
                    }
                    catch { }

                    if (m.HasResolutions())
                    {
                        if (m.HasResolutionOfType(FailureResolutionType.DetachElements))
                        {
                            m.SetCurrentResolutionType(FailureResolutionType.DetachElements);
                            fa.ResolveFailure(m);
                            resolvedAny = true;
                        }
                        else if (m.HasResolutionOfType(FailureResolutionType.FixElements))
                        {
                            m.SetCurrentResolutionType(FailureResolutionType.FixElements);
                            fa.ResolveFailure(m);
                            resolvedAny = true;
                        }
                        else if (m.HasResolutionOfType(FailureResolutionType.UnlockConstraints))
                        {
                            m.SetCurrentResolutionType(FailureResolutionType.UnlockConstraints);
                            fa.ResolveFailure(m);
                            resolvedAny = true;
                        }
                        else if (!m.HasResolutionOfType(FailureResolutionType.DeleteElements))
                        {
                            fa.ResolveFailure(m);
                            resolvedAny = true;
                        }
                        else
                        {
                            try
                            {
                                fa.ResolveFailure(m);
                                resolvedAny = true;
                            }
                            catch { }
                        }
                    }
                }
            }

            return resolvedAny ? FailureProcessingResult.ProceedWithCommit : FailureProcessingResult.Continue;
        }

        public static void Attach(Transaction tx)
        {
            FailureHandlingOptions opts = tx.GetFailureHandlingOptions();
            opts.SetFailuresPreprocessor(new FlangeFailurePreprocessor());
            opts.SetForcedModalHandling(false);
            opts.SetClearAfterRollback(true);
            tx.SetFailureHandlingOptions(opts);
        }
    }

    /// <summary>
    /// پنجرهٔ انتخاب نوع فلنج، کلاس فشاری، جهت فلنج و نحوهٔ کلیک روی شیر
    /// </summary>
    public class ValveFlangeDialog : System.Windows.Forms.Form
    {
        private readonly Document _doc;
        private readonly ProjectSettings _st;
        private readonly int _preselectedCount;

        private List<FlangeCandidateItem> _allCandidates = new List<FlangeCandidateItem>();
        private string _activeSubFilter = "ALL";

        private System.Windows.Forms.TextBox _txtSearch;
        private CheckBox _chkShowAllFittings;
        private ListBox _lstFlanges;
        private System.Windows.Forms.ComboBox _cmbRating;
        private System.Windows.Forms.ComboBox _cmbSideMode;
        private CheckBox _chkFlipOrientation;
        private CheckBox _chkContinuousPick;
        private Label _lblCountInfo;
        private System.Windows.Forms.Panel _previewBox;

        public FamilySymbol SelectedFlangeSymbol => (_lstFlanges.SelectedItem as FlangeCandidateItem)?.Symbol;
        public string SelectedRating => FlangeTool.Ratings[Math.Max(0, _cmbRating.SelectedIndex)].Code;
        public bool FlipOrientation => _chkFlipOrientation.Checked;
        public bool ContinuousPick => _chkContinuousPick.Checked;
        public ValveFlangeSideMode SideMode => (ValveFlangeSideMode)Math.Max(0, _cmbSideMode.SelectedIndex);
        public ValveFlangeAction SelectedAction { get; private set; } = ValveFlangeAction.None;

        public ValveFlangeDialog(Document doc, ProjectSettings st, int preselectedCount)
        {
            _doc = doc;
            _st = st ?? new ProjectSettings();
            _preselectedCount = preselectedCount;

            Text = "Auto Flange Studio — جایگذاری هوشمند فلنج دو طرف شیر (Valve Companion Flanges)";
            Width = 760;
            Height = 620;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Segoe UI", 9F);
            BackColor = System.Drawing.Color.FromArgb(248, 250, 252);

            BuildUi();
            ReloadCandidates();
        }

        private void BuildUi()
        {
            // هدر بالایی
            var header = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = System.Drawing.Color.FromArgb(15, 23, 42),
                Padding = new Padding(16, 10, 16, 10)
            };
            var lblTitle = new Label
            {
                Text = "جایگذاری اتوماتیک فلنج در دو طرف شیر (Interactive Valve Auto-Flange)",
                ForeColor = System.Drawing.Color.White,
                Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold),
                AutoSize = true,
                Location = new System.Drawing.Point(16, 10)
            };
            var lblSub = new Label
            {
                Text = "نوع فلنج را از لیست زیر انتخاب کنید و سپس با کلیک روی هر شیر، فلنج‌ها را در دو طرف آن قرار دهید.",
                ForeColor = System.Drawing.Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 8.5F),
                AutoSize = true,
                Location = new System.Drawing.Point(16, 35)
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);

            // بخش ۱: انتخاب نوع و فمیلی فلنج
            var grpFlange = new GroupBox
            {
                Text = "۱. انتخاب نوع و فمیلی فلنج (Select Flange Family & Type)",
                Left = 14,
                Top = 72,
                Width = 716,
                Height = 250,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
            };

            // دکمه‌های فیلتر سریع نوع فلنج
            int bx = 12;
            AddFilterButton(grpFlange, "همه فلنج‌ها (All)", "ALL", ref bx);
            AddFilterButton(grpFlange, "گلودار جوشی (Weld Neck)", "WN", ref bx);
            AddFilterButton(grpFlange, "اسلیپ‌آن (Slip-On)", "SO", ref bx);
            AddFilterButton(grpFlange, "ساکت / دنده‌ای (SW/TH)", "SW", ref bx);

            var lblSearch = new Label
            {
                Text = "جستجو:",
                Left = 485,
                Top = 27,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            _txtSearch = new System.Windows.Forms.TextBox
            {
                Left = 535,
                Top = 24,
                Width = 166,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            _txtSearch.TextChanged += (s, e) => ApplyFilterToList();

            _lstFlanges = new ListBox
            {
                Left = 12,
                Top = 56,
                Width = 690,
                Height = 152,
                Font = new Font("Consolas", 9.5F, FontStyle.Regular),
                IntegralHeight = false
            };
            _lstFlanges.SelectedIndexChanged += (s, e) => _previewBox?.Invalidate();

            _chkShowAllFittings = new CheckBox
            {
                Text = "نمایش تمام فیتینگ‌های لوله‌کشی پروژه (در صورتی که نام فمیلی فلنج شما سفارشی است)",
                Left = 12,
                Top = 216,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            _chkShowAllFittings.CheckedChanged += (s, e) => ReloadCandidates();

            _lblCountInfo = new Label
            {
                Text = "0 flange types",
                Left = 540,
                Top = 218,
                Width = 160,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = System.Drawing.Color.FromArgb(100, 116, 139),
                Font = new Font("Segoe UI", 8F, FontStyle.Regular)
            };

            grpFlange.Controls.Add(lblSearch);
            grpFlange.Controls.Add(_txtSearch);
            grpFlange.Controls.Add(_lstFlanges);
            grpFlange.Controls.Add(_chkShowAllFittings);
            grpFlange.Controls.Add(_lblCountInfo);

            // بخش ۲: تنظیمات جایگذاری و پیش‌نمایش شماتیک
            var grpOpts = new GroupBox
            {
                Text = "۲. تنظیمات اتصال و جهت فلنج‌ها (Placement & Orientation Options)",
                Left = 14,
                Top = 330,
                Width = 435,
                Height = 175,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
            };

            var lblRating = new Label
            {
                Text = "کلاس فشاری (Rating):",
                Left = 12,
                Top = 30,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            _cmbRating = new System.Windows.Forms.ComboBox
            {
                Left = 155,
                Top = 26,
                Width = 265,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            foreach (var rt in FlangeTool.Ratings) _cmbRating.Items.Add(rt.Display);
            string normRating = FlangeTool.Normalize(_st.FlangeRating);
            int rIdx = Array.FindIndex(FlangeTool.Ratings, r => r.Code == normRating);
            _cmbRating.SelectedIndex = rIdx >= 0 ? rIdx : 0;

            var lblSides = new Label
            {
                Text = "محل قرارگیری فلنج:",
                Left = 12,
                Top = 64,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            _cmbSideMode = new System.Windows.Forms.ComboBox
            {
                Left = 155,
                Top = 60,
                Width = 265,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            _cmbSideMode.Items.AddRange(new object[]
            {
                "دو طرف شیر — ورودی و خروجی (Both Sides)",
                "فقط سمت اول شیر (Side 1 Only)",
                "فقط سمت دوم شیر (Side 2 Only)"
            });
            _cmbSideMode.SelectedIndex = 0;
            _cmbSideMode.SelectedIndexChanged += (s, e) => _previewBox?.Invalidate();

            _chkFlipOrientation = new CheckBox
            {
                Text = "برعکس کردن جهت سر و ته فلنج (Flip Flange Face / Neck)",
                Left = 14,
                Top = 98,
                AutoSize = true,
                Checked = _st.FlangeSwapEnds,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };
            _chkFlipOrientation.CheckedChanged += (s, e) => _previewBox?.Invalidate();

            _chkContinuousPick = new CheckBox
            {
                Text = "حالت کلیک متوالی روی چند شیر تا زدن کلید ESC (Continuous Pick)",
                Left = 14,
                Top = 128,
                AutoSize = true,
                Checked = false,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular)
            };

            grpOpts.Controls.Add(lblRating);
            grpOpts.Controls.Add(_cmbRating);
            grpOpts.Controls.Add(lblSides);
            grpOpts.Controls.Add(_cmbSideMode);
            grpOpts.Controls.Add(_chkFlipOrientation);
            grpOpts.Controls.Add(_chkContinuousPick);

            // پنل پیش‌نمایش شماتیک
            var grpPrev = new GroupBox
            {
                Text = "پیش‌نمایش شماتیک اتصال (Live Diagram)",
                Left = 458,
                Top = 330,
                Width = 272,
                Height = 175,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
            };
            _previewBox = new System.Windows.Forms.Panel
            {
                Left = 10,
                Top = 24,
                Width = 252,
                Height = 140,
                BackColor = System.Drawing.Color.FromArgb(15, 23, 42)
            };
            _previewBox.Paint += PaintSchematicPreview;
            grpPrev.Controls.Add(_previewBox);

            // نوار دکمه‌های پایین
            var btnPick = new Button
            {
                Text = "🎯 انتخاب شیر با کلیک در مدل (Pick Valve)",
                Left = 14,
                Top = 518,
                Width = 265,
                Height = 44,
                BackColor = System.Drawing.Color.FromArgb(5, 150, 105),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnPick.FlatAppearance.BorderSize = 0;
            btnPick.Click += (s, e) =>
            {
                SelectedAction = ValveFlangeAction.PickInModel;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnSelected = new Button
            {
                Text = _preselectedCount > 0
                    ? $"⚡ اعمال روی {_preselectedCount} شیر انتخاب‌شده"
                    : "⚡ اعمال روی کل شیرهای پروژه (All Valves)",
                Left = 288,
                Top = 518,
                Width = 245,
                Height = 44,
                BackColor = System.Drawing.Color.FromArgb(37, 99, 235),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSelected.FlatAppearance.BorderSize = 0;
            btnSelected.Click += (s, e) =>
            {
                SelectedAction = _preselectedCount > 0
                    ? ValveFlangeAction.ApplyToSelection
                    : ValveFlangeAction.ApplyToAllInProject;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnCancel = new Button
            {
                Text = "انصراف (Cancel)",
                Left = 542,
                Top = 518,
                Width = 188,
                Height = 44,
                BackColor = System.Drawing.Color.FromArgb(226, 232, 240),
                ForeColor = System.Drawing.Color.FromArgb(30, 41, 59),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F),
                DialogResult = DialogResult.Cancel
            };
            btnCancel.FlatAppearance.BorderSize = 0;

            Controls.Add(header);
            Controls.Add(grpFlange);
            Controls.Add(grpOpts);
            Controls.Add(grpPrev);
            Controls.Add(btnPick);
            Controls.Add(btnSelected);
            Controls.Add(btnCancel);

            AcceptButton = btnPick;
            CancelButton = btnCancel;
        }

        private void AddFilterButton(System.Windows.Forms.Control parent, string text, string code, ref int x)
        {
            var btn = new Button
            {
                Text = text,
                Tag = code,
                Left = x,
                Top = 22,
                Height = 27,
                AutoSize = true,
                FlatStyle = FlatStyle.Standard,
                Font = new Font("Segoe UI", 8F, FontStyle.Regular)
            };
            btn.Click += (s, e) =>
            {
                _activeSubFilter = code;
                ApplyFilterToList();
            };
            parent.Controls.Add(btn);
            x += btn.PreferredSize.Width + 6;
        }

        private void ReloadCandidates()
        {
            _allCandidates = ValveFlangeService.CollectFlangeCandidates(_doc, _chkShowAllFittings.Checked);
            if (_allCandidates.Count == 0 && !_chkShowAllFittings.Checked)
            {
                _chkShowAllFittings.Checked = true;
                return;
            }
            ApplyFilterToList();
        }

        private void ApplyFilterToList()
        {
            string q = (_txtSearch?.Text ?? "").Trim().ToLowerInvariant();
            var filtered = _allCandidates.Where(c =>
            {
                if (_activeSubFilter == "WN" && c.SubKind != "WN") return false;
                if (_activeSubFilter == "SO" && c.SubKind != "SO") return false;
                if (_activeSubFilter == "SW" && c.SubKind != "SW" && c.SubKind != "TH") return false;
                if (!string.IsNullOrEmpty(q) && !c.Key.ToLowerInvariant().Contains(q)) return false;
                return true;
            }).ToList();

            _lstFlanges.BeginUpdate();
            _lstFlanges.Items.Clear();
            int selectIdx = 0;
            for (int i = 0; i < filtered.Count; i++)
            {
                _lstFlanges.Items.Add(filtered[i]);
                if (!string.IsNullOrEmpty(_st.FlangeFamilyKey) &&
                    filtered[i].Key.Equals(_st.FlangeFamilyKey, StringComparison.OrdinalIgnoreCase))
                {
                    selectIdx = i;
                }
            }
            if (_lstFlanges.Items.Count > 0)
                _lstFlanges.SelectedIndex = selectIdx;
            _lstFlanges.EndUpdate();

            _lblCountInfo.Text = $"{filtered.Count} تیپ فلنج یافت شد";
            _previewBox?.Invalidate();
        }

        private void PaintSchematicPreview(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _previewBox.Width;
            int h = _previewBox.Height;
            int cy = h / 2 + 6;

            using (var penPipe = new Pen(System.Drawing.Color.FromArgb(56, 189, 248), 5f))
            using (var penValve = new Pen(System.Drawing.Color.FromArgb(250, 204, 21), 2.2f))
            using (var penFlange = new Pen(System.Drawing.Color.FromArgb(52, 211, 153), 3f))
            using (var brFlange = new SolidBrush(System.Drawing.Color.FromArgb(16, 185, 129)))
            using (var fnt = new Font("Segoe UI", 7.5F, FontStyle.Bold))
            using (var brText = new SolidBrush(System.Drawing.Color.FromArgb(226, 232, 240)))
            {
                // لوله‌های چپ و راست
                g.DrawLine(penPipe, 14, cy, 78, cy);
                g.DrawLine(penPipe, w - 78, cy, w - 14, cy);

                // شیر در مرکز (پاپیونی + دسته شیر)
                PointF[] vPoly =
                {
                    new PointF(96, cy - 16),
                    new PointF(96, cy + 16),
                    new PointF(w - 96, cy - 16),
                    new PointF(w - 96, cy + 16)
                };
                g.DrawPolygon(penValve, vPoly);
                g.DrawLine(penValve, w / 2, cy, w / 2, cy - 26);
                g.DrawLine(penValve, w / 2 - 12, cy - 26, w / 2 + 12, cy - 26);

                var sel = _lstFlanges.SelectedItem as FlangeCandidateItem;
                string subKind = sel?.SubKind ?? "WN";
                bool flip = _chkFlipOrientation.Checked;
                var side = SideMode;

                // فلنج سمت چپ
                if (side == ValveFlangeSideMode.BothSides || side == ValveFlangeSideMode.FirstSideOnly)
                {
                    DrawFlangeSymbol(g, penFlange, brFlange, 88, cy, isLeft: true, subKind, flip);
                }

                // فلنج سمت راست
                if (side == ValveFlangeSideMode.BothSides || side == ValveFlangeSideMode.SecondSideOnly)
                {
                    DrawFlangeSymbol(g, penFlange, brFlange, w - 88, cy, isLeft: false, subKind, flip);
                }

                string label = sel != null ? $"{sel.SubKind} Flange ({(flip ? "Flipped" : "Standard")})" : "No Flange Selected";
                g.DrawString(label, fnt, brText, 10, 8);
                g.DrawString("PIPE", fnt, Brushes.SkyBlue, 18, cy + 12);
                g.DrawString("VALVE", fnt, Brushes.Gold, w / 2 - 18, cy + 20);
                g.DrawString("PIPE", fnt, Brushes.SkyBlue, w - 46, cy + 12);
            }
        }

        private static void DrawFlangeSymbol(Graphics g, Pen pen, Brush br, int xFace, int cy, bool isLeft, string subKind, bool flip)
        {
            int dir = isLeft ? -1 : 1; // جهت به سمت لوله
            if (flip) dir = -dir;

            // صفحه دیسک فلنج
            g.DrawLine(pen, xFace, cy - 20, xFace, cy + 20);

            if (subKind == "WN")
            {
                // گلودار مخروطی
                PointF[] neck =
                {
                    new PointF(xFace, cy - 11),
                    new PointF(xFace + dir * 12, cy - 4),
                    new PointF(xFace + dir * 12, cy + 4),
                    new PointF(xFace, cy + 11)
                };
                g.FillPolygon(br, neck);
            }
            else
            {
                // اسلیپ‌آن / ساکت
                int rx = dir > 0 ? xFace : xFace - 8;
                g.FillRectangle(br, rx, cy - 9, 8, 18);
            }
        }
    }
}
