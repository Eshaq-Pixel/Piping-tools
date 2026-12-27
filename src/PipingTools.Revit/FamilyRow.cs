using System;
using System.Collections.Generic;
using PipingIso.Core;

namespace PipingIso.Revit
{
    /// One row of the Manager "Families" grid: a Family/Type with the element ids that use it.
    public class FamilyRow
    {
        public FamilyEntry Entry { get; set; }
        public string PartType { get; set; } = "";
        public int Count { get; set; }
        public List<long> Ids { get; } = new List<long>();
    }

    /// Fills empty SKEY / kind / ASME specification fields of a family entry from its Revit part type and name.
    public static class FamilyGuess
    {
        public static void Fill(FamilyEntry en, string part, bool overwriteAsme = false)
        {
            if (en == null) return;
            part = part ?? "";

            if (string.IsNullOrWhiteSpace(en.Kind))
            {
                string kind = KindFor(part);
                if (kind == "" && en.Category == "PipeAccessory")
                    kind = SkeyCatalog.KindForPrefix(SkeyCatalog.ValvePrefixFromName(en.Family + " " + en.Type));
                en.Kind = kind;
            }

            if (part == "Flange" && string.IsNullOrWhiteSpace(en.Skey))
                en.Skey = "FLWN";

            var sug = AsmeAssistant.SuggestFromFamily(en.Kind, en.Family, en.Type, en.Skey);

            if (string.IsNullOrWhiteSpace(en.Kind))
                en.Kind = sug.Kind;

            if (overwriteAsme || string.IsNullOrWhiteSpace(en.Skey))
                en.Skey = sug.Skey;

            if (overwriteAsme || string.IsNullOrWhiteSpace(en.EndType))
                en.EndType = sug.EndConnection;

            if (overwriteAsme || string.IsNullOrWhiteSpace(en.Description))
                en.Description = sug.DescriptionTemplate;

            if (overwriteAsme || string.IsNullOrWhiteSpace(en.Material) || en.Material == "CS")
                en.Material = sug.MaterialGrade;

            if (overwriteAsme || string.IsNullOrWhiteSpace(en.SchClass))
                en.SchClass = sug.SchOrClass;

            if (overwriteAsme || string.IsNullOrWhiteSpace(en.ItemCode))
                en.ItemCode = sug.ItemCodePrefix;
        }

        static string KindFor(string part)
        {
            switch (part)
            {
                case "Pipe": return "Pipe";
                case "Elbow": return "Elbow";
                case "Tee": return "Tee";
                case "Cross": return "Cross";
                case "Transition": return "Transition";
                case "Union": return "Union";
                case "Cap": return "Cap";
                case "Flange": return "Flange";
                case "Tap":
                case "Spud": return "Olet";
                default: return "";
            }
        }
    }
}
