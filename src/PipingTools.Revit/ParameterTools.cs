using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PipingIso.Core;

namespace PipingIso.Revit
{
    /// ساخت و اتصال Shared Parameterها، و نوشتن/خواندن اطلاعات روی Familyها و المان‌های پایپینگ
    public static class ParameterTools
    {
        static readonly BuiltInCategory[] Cats =
        {
            BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_PipeFitting,
            BuiltInCategory.OST_PipeAccessory, BuiltInCategory.OST_FlexPipeCurves
        };

        public static string SharedFile =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PipingIso", "PipingIso-SharedParameters.txt");

        // ------------------------------------------------------------------
        //  ساخت Shared Parameter و اتصال به دسته‌های پایپینگ
        // ------------------------------------------------------------------
        public static string Setup(Document doc)
        {
            var app = doc.Application;
            string old = app.SharedParametersFilename;
            int created = 0, bound = 0;
            var problems = new List<string>();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SharedFile));
                if (!File.Exists(SharedFile)) File.WriteAllText(SharedFile, "");
                app.SharedParametersFilename = SharedFile;
                DefinitionFile df = app.OpenSharedParameterFile();
                if (df == null) return "Could not open the shared parameter file:\n" + SharedFile;

                DefinitionGroup grp = df.Groups.get_Item(IsoParams.Group);
                if (grp == null) grp = df.Groups.Create(IsoParams.Group);

                CategorySet cats = app.Create.NewCategorySet();
                foreach (var bic in Cats)
                {
                    Category c = doc.Settings.Categories.get_Item(bic);
                    if (c != null && c.AllowsBoundParameters) cats.Insert(c);
                }

                using (var t = new Transaction(doc, "PipingIso: shared parameters"))
                {
                    t.Start();
                    foreach (var spec in IsoParams.All)
                    {
                        Definition def = grp.Definitions.get_Item(spec.Name);
                        if (def == null)
                        {
                            var opt = new ExternalDefinitionCreationOptions(spec.Name, SpecTypeId.String.Text)
                            {
                                GUID = spec.Guid, Visible = true, UserModifiable = true, Description = spec.Description
                            };
                            def = grp.Definitions.Create(opt);
                            created++;
                        }
                        Binding b = spec.IsType ? (Binding)app.Create.NewTypeBinding(cats) : app.Create.NewInstanceBinding(cats);
                        bool ok = doc.ParameterBindings.Contains(def)
                            ? doc.ParameterBindings.ReInsert(def, b, GroupTypeId.Data)
                            : doc.ParameterBindings.Insert(def, b, GroupTypeId.Data);
                        if (ok) bound++; else problems.Add(spec.Name + " (a parameter with this name may already exist in the project)");
                    }
                    t.Commit();
                }
            }
            catch (Exception ex) { problems.Add(ex.Message); }
            finally { try { app.SharedParametersFilename = old; } catch { } }

            string msg = $"Shared parameters: {created} created in\n{SharedFile}\n{bound} of {IsoParams.All.Count()} bound to Pipes, Pipe Fittings, Pipe Accessories and Flex Pipes.";
            if (problems.Count > 0) msg += "\n\nProblems:\n - " + string.Join("\n - ", problems.Take(8));
            return msg;
        }

        // ------------------------------------------------------------------
        //  کمکی‌ها
        // ------------------------------------------------------------------
        static bool SetText(Element e, string name, string value)
        {
            if (e == null || string.IsNullOrWhiteSpace(name)) return false;
            Parameter p = e.LookupParameter(name);
            if (p == null || p.IsReadOnly || p.StorageType != StorageType.String) return false;
            p.Set(value ?? "");
            return true;
        }

        static Element TypeElement(Document doc, long id)
        {
            var el = doc.GetElement(new ElementId(id));
            return el == null ? null : doc.GetElement(el.GetTypeId());
        }

        // ------------------------------------------------------------------
        //  اطلاعات Family/Type  <->  پارامترهای Type
        // ------------------------------------------------------------------
        public static int WriteFamilyTypes(Document doc, IEnumerable<FamilyRow> rows)
        {
            int n = 0;
            using (var t = new Transaction(doc, "PipingIso: write family type parameters"))
            {
                t.Start();
                foreach (var r in rows)
                {
                    if (r.Ids.Count == 0) continue;
                    var type = TypeElement(doc, r.Ids[0]);
                    if (type == null) continue;
                    bool any = false;
                    foreach (var spec in IsoParams.Component)
                        if (SetText(type, spec.Name, IsoParams.GetValue(r.Entry, spec.Key))) any = true;
                    if (any) n++;
                }
                t.Commit();
            }
            return n;
        }

        public static int ReadFamilyTypes(Document doc, IEnumerable<FamilyRow> rows)
        {
            int n = 0;
            foreach (var r in rows)
            {
                if (r.Ids.Count == 0) continue;
                var type = TypeElement(doc, r.Ids[0]);
                if (type == null) continue;
                bool any = false;
                foreach (var spec in IsoParams.Component)
                {
                    string v = RevitExtractor.ParamText(doc, type, spec.Name);
                    if (v != null) { IsoParams.SetValue(r.Entry, spec.Key, v); any = true; }
                }
                if (any) n++;
            }
            return n;
        }

        // ------------------------------------------------------------------
        //  اطلاعات خط  ->  پارامترهای Instance روی همهٔ المان‌های آن خط
        // ------------------------------------------------------------------
        public static int WriteLineData(Document doc, ExtractResult res, ProjectSettings st)
        {
            int n = 0;
            using (var t = new Transaction(doc, "PipingIso: write line data"))
            {
                t.Start();
                foreach (var line in res.Lines)
                {
                    List<long> ids;
                    if (!res.Members.TryGetValue(line.Reference, out ids)) continue;
                    var info = line.Info;
                    foreach (long id in ids)
                    {
                        var el = doc.GetElement(new ElementId(id));
                        if (el == null) continue;
                        bool any = SetText(el, st.LineNumberParam, line.Reference);
                        if (info != null)
                            foreach (var f in LineInfo.Fields)
                            {
                                string v = info.Get(f), pn;
                                if (!string.IsNullOrWhiteSpace(v) && st.InfoParams.TryGetValue(f, out pn) && SetText(el, pn, v)) any = true;
                            }
                        if (any) n++;
                    }
                }
                t.Commit();
            }
            return n;
        }

        // ------------------------------------------------------------------
        //  شمارهٔ خط  ->  المان‌هایی که قبل از باز کردن Manager انتخاب شده‌اند
        // ------------------------------------------------------------------
        public static int SelectionCount(UIDocument ui) => ui.Selection.GetElementIds().Count;

        static IEnumerable<Connector> AllConnectors(Element e)
        {
            ConnectorManager cm = null;
            if (e is MEPCurve mc) cm = mc.ConnectorManager;
            else if (e is FamilyInstance fi) cm = fi.MEPModel?.ConnectorManager;
            if (cm == null) yield break;
            foreach (Connector c in cm.Connectors) yield return c;
        }

        static bool IsPiping(Element e)
        {
            if (e == null || e.Category == null) return false;
            var bic = e.Category.BuiltInCategory;
            return Cats.Contains(bic);
        }

        /// شمارهٔ خط فعلی یک المان (از پارامتر ISO Line Number)؛ خالی = بدون شماره
        static string CurrentLine(Element e, ProjectSettings st)
        {
            if (string.IsNullOrWhiteSpace(st.LineNumberParam)) return null;
            Parameter p = e.LookupParameter(st.LineNumberParam);
            return p != null && p.HasValue && p.StorageType == StorageType.String ? p.AsString()?.Trim() : null;
        }

        public static int AssignLine(UIDocument ui, ProjectSettings st, string line, bool connected)
        {
            Document doc = ui.Document;
            var ids = new HashSet<long>(ui.Selection.GetElementIds().Select(i => i.Value));
            if (connected)
            {
                // فقط المان‌های بی‌شماره یا با همین شماره را می‌گیریم؛ از خط دیگری عبور نمی‌کنیم
                var queue = new Queue<long>(ids);
                while (queue.Count > 0)
                {
                    var el = doc.GetElement(new ElementId(queue.Dequeue()));
                    if (el == null) continue;
                    foreach (var c in AllConnectors(el))
                        foreach (Connector r in c.AllRefs)
                        {
                            if (r.ConnectorType != ConnectorType.End) continue;
                            var owner = r.Owner;
                            if (owner == null || !IsPiping(owner) || ids.Contains(owner.Id.Value)) continue;
                            string cur = CurrentLine(owner, st);
                            if (!string.IsNullOrWhiteSpace(cur) && cur != line) continue;
                            ids.Add(owner.Id.Value);
                            queue.Enqueue(owner.Id.Value);
                        }
                }
            }
            int n = 0;
            using (var t = new Transaction(doc, "PipingIso: assign line number"))
            {
                t.Start();
                foreach (long id in ids)
                    if (SetText(doc.GetElement(new ElementId(id)), st.LineNumberParam, line)) n++;
                t.Commit();
            }
            return n;
        }
    }
}
