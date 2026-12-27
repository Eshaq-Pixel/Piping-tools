using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using PipingIso.Core;

namespace PipingIso.Revit
{
    public static class ModelReader
    {
        public static List<FamilyRow> ReadFamilies(Document doc, ProjectSettings st)
        {
            var rows = new Dictionary<string, FamilyRow>();

            FamilyRow Get(string cat, string fam, string typ, string part)
            {
                string key = RevitExtractor.FamKey(cat, fam, typ);
                if (!rows.TryGetValue(key, out var r))
                {
                    var en = st.FindFamily(key);
                    if (en == null)
                    {
                        en = new FamilyEntry { Key = key, Category = cat, Family = fam, Type = typ };
                        st.Families.Add(en);
                    }
                    en.Category = cat; en.Family = fam; en.Type = typ;
                    string fullLower = $"{fam} {typ}".ToLowerInvariant();
                    if (string.IsNullOrEmpty(part) || part == "Undefined" || part == "MultiPort" || part.Contains("Flange"))
                    {
                        if (part.Contains("Flange") || (!SkeyCatalog.IsInlineItemName(fullLower) &&
                            (fullLower.Contains("flange") || fullLower.Contains("wnrf") || fullLower.Contains("sorf") || fullLower.Contains("slip"))))
                            part = "Flange";
                    }
                    // Kind chosen by hand in Manager > Families wins over the name
                    if (!string.IsNullOrWhiteSpace(en.Kind))
                    {
                        if (en.Kind == "Flange") part = "Flange";
                        else if (part.Contains("Flange")) part = "";
                    }
                    FamilyGuess.Fill(en, part);
                    if (part == "Flange")
                    {
                        en.EndType = "FL";
                        bool isSlipOn = TextMatch.Has(fullLower, @"\bslip|\bsorf\b|\bso\b");
                        bool isSocket = TextMatch.Has(fullLower, @"\bsocket|\bswrf\b|\bsw\b");
                        string targetSkey = isSlipOn ? "FLSO" : isSocket ? "FLSW" : "FLWN";

                        // بروزرسانی خودکار SKEY و Description بر اساس نوع واقعی فمیلی فلنج در مدل
                        if (string.IsNullOrWhiteSpace(en.Skey) || en.Skey == "FLWN" || en.Skey == "FLSO" || en.Skey == "FLSW")
                            en.Skey = targetSkey;

                        if (!string.IsNullOrWhiteSpace(en.ItemCode))
                        {
                            if (isSlipOn && en.ItemCode.StartsWith("FLWN", StringComparison.OrdinalIgnoreCase))
                                en.ItemCode = "FLSO" + en.ItemCode.Substring(4);
                            else if (!isSlipOn && en.ItemCode.StartsWith("FLSO", StringComparison.OrdinalIgnoreCase))
                                en.ItemCode = "FLWN" + en.ItemCode.Substring(4);
                        }

                        if (isSlipOn && !string.IsNullOrWhiteSpace(en.Description) && en.Description.Contains("WN"))
                            en.Description = en.Description.Replace("FLANGE, WN", "FLANGE, SO");
                        else if (!isSlipOn && !string.IsNullOrWhiteSpace(en.Description) && en.Description.Contains("FLANGE, SO"))
                            en.Description = en.Description.Replace("FLANGE, SO", "FLANGE, WN");

                        if (string.IsNullOrWhiteSpace(en.SchClass))
                            en.SchClass = "150";
                    }
                    if (string.IsNullOrWhiteSpace(en.Material))
                        en.Material = "CS";
                    if (part == "Pipe" && string.IsNullOrWhiteSpace(en.SchClass))
                        en.SchClass = "40";

                    r = new FamilyRow { Entry = en, PartType = part };
                    rows[key] = r;
                }
                return r;
            }

            foreach (Element e in new FilteredElementCollector(doc).OfClass(typeof(Pipe)))
            {
                var p = e as Pipe;
                if (p == null) continue;
                var r = Get("Pipe", "", p.PipeType?.Name ?? "?", "Pipe");
                r.Count++; r.Ids.Add(e.Id.Value);
            }

            foreach (var bic in new[] { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory })
            {
                string cat = bic == BuiltInCategory.OST_PipeFitting ? "PipeFitting" : "PipeAccessory";
                foreach (Element e in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType())
                {
                    var fi = e as FamilyInstance;
                    if (fi == null) continue;
                    string part = (fi.MEPModel as MechanicalFitting)?.PartType.ToString() ?? "";
                    var r = Get(cat, fi.Symbol?.Family?.Name ?? "", fi.Symbol?.Name ?? "", part);
                    r.Count++; r.Ids.Add(e.Id.Value);
                }
            }
            return rows.Values.ToList();
        }
    }
}