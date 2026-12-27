using System;
using System.Text;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Engine
{
    /// <summary>
    /// Generates exact support tags following the SYMBOL & CODING tables on every sheet
    /// of P0206-000000-VFR-DRW-PD-001, plus PDMS-safe element names.
    /// </summary>
    public static class SupportCodingEngine
    {
        public static string GenerateTag(SupportBuildRequest req)
        {
            if (req == null || req.Standard == null) return "PS-001";

            SupportStandardDef def = req.Standard;
            string tpl = string.IsNullOrEmpty(def.CodingTemplate)
                ? def.Code + "-{Size}-{Area}-{Serial}"
                : def.CodingTemplate;

            string subType = def.UsesSubType
                ? (string.IsNullOrEmpty(req.SubType) ? def.DefaultSubType : req.SubType.Trim().ToUpperInvariant())
                : "";
            string method = string.IsNullOrEmpty(req.FieldMethod) ? "S" : req.FieldMethod.Trim().ToUpperInvariant();
            string size = PipeSizeTable.FormatSizeForCode(req.Pipe != null ? req.Pipe.NpsSize : "6\"");
            string mother = PipeSizeTable.FormatSizeForCode(req.MotherPipeSize);
            string area = string.IsNullOrEmpty(req.AreaNo) ? "100" : SanitizeToken(req.AreaNo);
            string serial = string.IsNullOrEmpty(req.SerialNo) ? "001" : SanitizeToken(req.SerialNo);
            string matl = string.IsNullOrEmpty(req.MaterialCode) ? "K" : req.MaterialCode.Trim().ToUpperInvariant();
            string hCode = string.IsNullOrEmpty(req.ShoeHeightCode) ? "b" : req.ShoeHeightCode.Trim().ToLowerInvariant();
            string longFlag = (def.UsesLongerShoeOption && req.LongerShoe) ? "L" : "";
            string padFlag = (def.UsesReinfPadOption && req.IncludeReinfPad) ? "P" : "";

            string tag = tpl
                .Replace("{SubType}", subType)
                .Replace("{Method}", method)
                .Replace("{Size}", size)
                .Replace("{Mother}", mother)
                .Replace("{Area}", area)
                .Replace("{Serial}", serial)
                .Replace("{Matl}", matl)
                .Replace("{HCode}", hCode)
                .Replace("{Long}", longFlag)
                .Replace("{Pad}", padFlag);

            // Clean up any double hyphens if optional token (like {Pad}) was empty
            while (tag.Contains("--"))
                tag = tag.Replace("--", "-");

            return tag.Trim('-');
        }

        /// <summary>
        /// Converts an engineering support tag to a strictly valid AVEVA PDMS / E3D element name (prefixed with '/').
        /// </summary>
        public static string ToPdmsName(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "/PS-001";
            var sb = new StringBuilder();
            sb.Append('/');
            foreach (char ch in tag.Trim())
            {
                if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == '.')
                    sb.Append(ch);
                else if (ch == ' ' || ch == '/')
                    sb.Append('-');
            }
            string result = sb.ToString();
            return result.Length > 1 ? result : "/PS-001";
        }

        private static string SanitizeToken(string token)
        {
            var sb = new StringBuilder();
            foreach (char c in token.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '.')
                    sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "001";
        }
    }
}
