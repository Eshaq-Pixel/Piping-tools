using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;
using PipingIso.Core;

namespace PipingIso.Revit
{
    [Transaction(TransactionMode.ReadOnly)]
    public class HydraulicsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var uiDoc = data.Application.ActiveUIDocument;
                List<PipeLine> lines = new List<PipeLine>();
                ProjectSettings settings = new ProjectSettings();
                string initialLine = null;

                if (uiDoc?.Document != null)
                {
                    try
                    {
                        var bridge = new RevitBridge(uiDoc);
                        settings = bridge.LoadSettings();
                        bridge.ReadFamilies(settings);
                        var res = bridge.Extract(settings, false);
                        if (res?.Lines != null)
                            lines.AddRange(res.Lines);
                    }
                    catch { }

                    try
                    {
                        var ductLines = DuctExtractor.ExtractDuctLines(uiDoc.Document, settings);
                        if (ductLines != null && ductLines.Count > 0)
                            lines.AddRange(ductLines);
                    }
                    catch { }

                    // Auto-select the Pipe or Duct line containing the user's currently selected Revit element!
                    try
                    {
                        var selIds = uiDoc.Selection.GetElementIds();
                        if (selIds != null && selIds.Count > 0)
                        {
                            var selLongs = new HashSet<long>(selIds.Select(x => x.Value));
                            var matched = lines.FirstOrDefault(l => l.Items != null && l.Items.Any(it => selLongs.Contains(it.ElementId)));
                            if (matched != null)
                                initialLine = matched.Reference;
                        }
                    }
                    catch { }
                }

                using (var form = new HydraulicsForm(uiDoc, lines, settings, initialLine))
                {
                    form.ShowDialog();
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
