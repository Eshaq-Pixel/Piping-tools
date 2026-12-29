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

        /// <summary>
        /// Extracts SubType, AreaNo, SerialNo, MaterialCode, ShoeHeightCode, LongerShoe, IncludeReinfPad, and FieldMethod
        /// from an existing support tag (e.g. "GS6A-4-100-003", "S1-6-100-001K-bLP", "FS1A-S-100-002") for legacy PDMS supports.
        /// </summary>
        public static void TryExtractTokensFromTag(SupportStandardDef def, string supportTag, SupportBuildRequest target)
        {
            if (def == null || target == null || string.IsNullOrEmpty(supportTag)) return;

            string clean = supportTag.Trim().TrimStart('/');
            string[] parts = clean.Split('-');
            if (parts.Length == 0) return;

            string tpl = string.IsNullOrEmpty(def.CodingTemplate)
                ? def.Code + "-{Size}-{Area}-{Serial}"
                : def.CodingTemplate;

            // 1. SubType directly appended to Standard.Code in first segment (e.g. "GS6A", "AS8A", "RF7B", "FS1A")
            if (def.UsesSubType && parts[0].StartsWith(def.Code, StringComparison.OrdinalIgnoreCase) && parts[0].Length > def.Code.Length)
            {
                string candSub = parts[0].Substring(def.Code.Length).Trim().ToUpperInvariant();
                if (def.SubTypes != null)
                {
                    foreach (string st in def.SubTypes)
                    {
                        if (string.Equals(st, candSub, StringComparison.OrdinalIgnoreCase))
                        {
                            target.SubType = st;
                            break;
                        }
                    }
                }
            }

            // 2. Field Method token (FS1/FS2: "FS1A-S-100-001")
            if (tpl.IndexOf("{Method}", StringComparison.OrdinalIgnoreCase) >= 0 && parts.Length >= 4)
            {
                string mTok = parts[1].Trim().ToUpperInvariant();
                if (mTok == "S" || mTok == "C")
                    target.FieldMethod = mTok;
            }

            // 3. Trailing ShoeHeightCode + LongerShoe (L) + ReinfPad (P) token (e.g. "...-001K-bLP" or "...-001K-c")
            int serialIdx = parts.Length - 1;
            if (tpl.IndexOf("-{HCode}", StringComparison.OrdinalIgnoreCase) >= 0 && parts.Length >= 3)
            {
                string tail = parts[parts.Length - 1].Trim();
                if (tail.Length >= 1)
                {
                    char hc = char.ToLowerInvariant(tail[0]);
                    if (hc == 'b' || hc == 'c' || hc == 'd' || hc == 'e')
                    {
                        target.ShoeHeightCode = hc.ToString();
                        string flags = tail.Substring(1).ToUpperInvariant();
                        if (def.UsesLongerShoeOption) target.LongerShoe = flags.IndexOf('L') >= 0;
                        if (def.UsesReinfPadOption) target.IncludeReinfPad = flags.IndexOf('P') >= 0;
                        serialIdx = parts.Length - 2;
                    }
                }
            }
            else if (tpl.EndsWith("-{Pad}", StringComparison.OrdinalIgnoreCase) && parts.Length >= 3 &&
                     string.Equals(parts[parts.Length - 1], "P", StringComparison.OrdinalIgnoreCase))
            {
                if (def.UsesReinfPadOption) target.IncludeReinfPad = true;
                serialIdx = parts.Length - 2;
            }

            // 4. SerialNo (+ optional MaterialCode/Pad suffix, e.g. "001K", "003", "002KP") and AreaNo
            if (serialIdx >= 1 && serialIdx < parts.Length)
            {
                string serTok = parts[serialIdx].Trim();
                if (def.UsesReinfPadOption && serTok.Length > 1 &&
                    (serTok.EndsWith("P", StringComparison.OrdinalIgnoreCase)) &&
                    tpl.IndexOf("{Serial}{Matl}{Pad}", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    target.IncludeReinfPad = true;
                    serTok = serTok.Substring(0, serTok.Length - 1);
                }

                if (def.UsesMaterialCode && serTok.Length > 1 && char.IsLetter(serTok[serTok.Length - 1]))
                {
                    char mc = char.ToUpperInvariant(serTok[serTok.Length - 1]);
                    if ("KYWXZLNO".IndexOf(mc) >= 0)
                    {
                        target.MaterialCode = mc.ToString();
                        serTok = serTok.Substring(0, serTok.Length - 1);
                    }
                }

                if (serTok.Length > 0)
                    target.SerialNo = serTok;

                int areaIdx = serialIdx - 1;
                if (areaIdx >= 1)
                    target.AreaNo = parts[areaIdx].Trim();
            }
        }
    }
}
