using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PipingIso.Core;

namespace PipingIso.Revit
{
    /// تنها نقطهٔ تماس فرم با Revit API (فرم هیچ نوع Revit را مستقیم نمی‌بیند)
    public class RevitBridge
    {
        readonly UIDocument _ui;
        public RevitBridge(UIDocument ui) { _ui = ui; }
        public UIDocument UiDoc => _ui;
        public Document Doc => _ui.Document;

        public string DocTitle => string.IsNullOrWhiteSpace(Doc.Title) ? "PROJECT" : Doc.Title.Replace(' ', '_');
        public ProjectSettings LoadSettings() => SettingsStore.Load(Doc);
        public List<string> FlangeFamilyKeys() => AutoFlangeEngine.FlangeSymbols(Doc).Select(AutoFlangeEngine.SymbolKey).ToList();
        public void SaveSettings(ProjectSettings st) => SettingsStore.Save(Doc, st);
        public List<FamilyRow> ReadFamilies(ProjectSettings st) => ModelReader.ReadFamilies(Doc, st);
        public ExtractResult Extract(ProjectSettings st, bool overwriteInfo) => RevitExtractor.Extract(Doc, st, overwriteInfo);

        public string SetupParameters() => ParameterTools.Setup(Doc);
        public int WriteFamilyTypes(IEnumerable<FamilyRow> rows) => ParameterTools.WriteFamilyTypes(Doc, rows);
        public int ReadFamilyTypes(IEnumerable<FamilyRow> rows) => ParameterTools.ReadFamilyTypes(Doc, rows);
        public int WriteLineData(ExtractResult res, ProjectSettings st) => ParameterTools.WriteLineData(Doc, res, st);
        public int SelectionCount => ParameterTools.SelectionCount(_ui);
        public int AssignLine(ProjectSettings st, string line, bool connected) => ParameterTools.AssignLine(_ui, st, line, connected);

        /// برای هر شیت ایزو یک Drafting View + Sheet داخل پروژه می‌سازد
        public string CreateSheets(IEnumerable<IsoDrawing> drawings)
        {
            var warn = new List<string>();
            int n = RevitSheetBuilder.BuildAll(Doc, drawings, warn);
            return $"{n} sheet(s) created in the model" + (warn.Count > 0 ? "\n\n" + string.Join("\n", warn.Take(6)) : "");
        }

        /// انتخاب المان‌ها در Revit (بعد از بستن Manager در نما دیده می‌شود)
        public void Select(IEnumerable<long> ids)
        {
            var list = ids.Distinct().Select(i => new ElementId(i)).ToList();
            if (list.Count == 0) return;
            _ui.Selection.SetElementIds(list);
            try { _ui.ShowElements(list); } catch { }
        }
    }
}
