using System;
using System.Globalization;
using PipingIso.Core;

namespace PipingIso.Revit
{
    public static class ComponentNaming
    {
        public static void Apply(Component c, FamilyEntry en, string defaultDesc, string defaultSkey, ProjectSettings st)
        {
            if (c == null) return;

            string skey = FirstNonEmpty(en?.Skey, defaultSkey, c.Skey);
            c.Skey = skey;

            var asmeFallback = AsmeAssistant.SuggestFromFamily(
                en?.Kind ?? c.Type.ToString(),
                en?.Family ?? "",
                en?.Type ?? "",
                skey);

            string rawDesc = FirstNonEmpty(en?.Description, c.Description, asmeFallback.DescriptionTemplate, defaultDesc) ?? "";
            c.Description = ProjectSettings.ResolveTokens(rawDesc, c);

            string rawCode = FirstNonEmpty(en?.ItemCode, skey, c.ItemCode) ?? "";
            rawCode = ProjectSettings.ResolveTokens(rawCode, c);
            if (!string.IsNullOrEmpty(rawCode) && !rawCode.Contains("-"))
            {
                string nd = Math.Round(c.Bore1).ToString("0", CultureInfo.InvariantCulture);
                rawCode = $"{rawCode}-{nd}";
            }
            c.ItemCode = rawCode;

            c.Material = FirstNonEmpty(en?.Material, c.Material, asmeFallback.MaterialGrade, "ASTM A234 GR.WPB");
            c.SchClass = FirstNonEmpty(en?.SchClass, c.SchClass, asmeFallback.SchOrClass);
            c.Symbol = FirstNonEmpty(en?.Symbol, c.Symbol);
        }

        static string FirstNonEmpty(params string[] values)
        {
            foreach (var v in values)
                if (!string.IsNullOrWhiteSpace(v)) return v;
            return null;
        }
    }
}
