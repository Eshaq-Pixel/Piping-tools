using System;
using System.Collections.Generic;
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

            if (req.TagNamingMode == SupportTagNamingMode.CustomManual && !string.IsNullOrEmpty(req.CustomTagOverride))
            {
                string manual = req.CustomTagOverride.Trim().TrimStart('/');
                if (manual.Length > 0) return manual;
            }

            SupportStandardDef def = req.Standard;
            string subType = def.UsesSubType
                ? (string.IsNullOrEmpty(req.SubType) ? def.DefaultSubType : req.SubType.Trim().ToUpperInvariant())
                : "";
            string area = string.IsNullOrEmpty(req.AreaNo) ? "100" : SanitizeToken(req.AreaNo);
            string serial = string.IsNullOrEmpty(req.SerialNo) ? "001" : SanitizeToken(req.SerialNo);

            if (req.TagNamingMode == SupportTagNamingMode.CompactAreaSerial)
            {
                return string.Format("PS-{0}-{1}", area, serial);
            }
            if (req.TagNamingMode == SupportTagNamingMode.StdAreaSerial)
            {
                return string.Format("{0}{1}-{2}-{3}", def.Code, subType, area, serial);
            }

            string tpl = string.IsNullOrEmpty(def.CodingTemplate)
                ? def.Code + "-{Size}-{Area}-{Serial}"
                : def.CodingTemplate;

            string method = string.IsNullOrEmpty(req.FieldMethod) ? "S" : req.FieldMethod.Trim().ToUpperInvariant();
            string size = PipeSizeTable.FormatSizeForCode(req.Pipe != null ? req.Pipe.NpsSize : "6\"");
            string mother = PipeSizeTable.FormatSizeForCode(req.MotherPipeSize);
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

        /// <summary>
        /// Automatically extracts the Plant Area / Unit number from a pipe line name
        /// (e.g. "/100-P-6001-A1A" -> "100", "/6\"-P-2045-CS150" -> "200", "U35-CW-101" -> "35").
        /// </summary>
        public static string ExtractAreaFromPipeName(string pipeName, string fallbackArea)
        {
            string fb = string.IsNullOrEmpty(fallbackArea) ? "100" : fallbackArea.Trim();
            if (string.IsNullOrEmpty(pipeName)) return fb;

            string clean = pipeName.Trim().TrimStart('/');
            string[] parts = clean.Split(new[] { '-', '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return fb;

            string p0 = parts[0].Trim();
            // If first token is NOT a pipe size (like 4", 6", 1/2", DN100), check if it's an Area/Unit token (e.g. "100", "204", "U10", "A20")
            bool p0IsInchSize = p0.IndexOf('"') >= 0 || p0.IndexOf('/') >= 0 ||
                                p0.StartsWith("DN", StringComparison.OrdinalIgnoreCase) ||
                                p0.EndsWith("IN", StringComparison.OrdinalIgnoreCase);

            if (!p0IsInchSize)
            {
                string trimmedPrefix = p0;
                if ((trimmedPrefix.StartsWith("U", StringComparison.OrdinalIgnoreCase) ||
                     trimmedPrefix.StartsWith("A", StringComparison.OrdinalIgnoreCase)) &&
                    trimmedPrefix.Length > 1 && char.IsDigit(trimmedPrefix[1]))
                {
                    trimmedPrefix = trimmedPrefix.Substring(1);
                }

                int num0;
                if (int.TryParse(trimmedPrefix, out num0) && num0 > 0)
                {
                    // Distinguish Unit/Area code (e.g. 100-P-6001, 200-CW-01) from metric DN (e.g. 150-P-150CS-BW-001)
                    // If token 2 is a 4-digit line number starting with unit digits (e.g. 6001), or num0 is not a standard metric DN, use p0
                    if (parts.Length >= 3)
                    {
                        int seqCand;
                        if (int.TryParse(parts[2], out seqCand) && seqCand >= 1000)
                            return trimmedPrefix;
                    }
                    if (num0 >= 100 && num0 != 150 && num0 != 200 && num0 != 250 && num0 != 300 && num0 != 400 && num0 != 500 && num0 != 600)
                        return trimmedPrefix;
                }
            }

            // Standard EPC format: <Size>-<Service>-<Unit+Seq>-<Spec> (e.g. 6"-P-1005-A1A -> Area 100; 4"-CW-2041-B1B -> Area 200 or 20)
            for (int i = 1; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                int seq;
                if (tok.Length >= 4 && int.TryParse(tok, out seq))
                {
                    // 4-digit line number (e.g. 1005 -> Area 100, 2041 -> Area 200 if 3rd digit 0 else first 2 digits + "0")
                    return tok.Substring(0, 2) + "0";
                }
            }

            return fb;
        }

        /// <summary>
        /// Scans existing support tags in the project/zone/ledger and returns the next unused serial number (e.g. "004")
        /// so support tags never collide across sessions.
        /// </summary>
        public static string FindNextAvailableSerial(IEnumerable<string> existingTags, string areaNo, int minDigits)
        {
            int width = Math.Max(3, minDigits);
            if (existingTags == null) return "1".PadLeft(width, '0');

            string cleanArea = string.IsNullOrEmpty(areaNo) ? "" : SanitizeToken(areaNo);
            int maxSerial = 0;

            foreach (string rawTag in existingTags)
            {
                if (string.IsNullOrEmpty(rawTag)) continue;
                string tag = rawTag.Trim().TrimStart('/');
                string[] parts = tag.Split('-');
                if (parts.Length < 2) continue;

                // Filter by matching area token if present in tag
                if (!string.IsNullOrEmpty(cleanArea) && parts.Length >= 3)
                {
                    bool areaFound = false;
                    for (int i = 1; i < parts.Length - 1; i++)
                    {
                        if (string.Equals(parts[i], cleanArea, StringComparison.OrdinalIgnoreCase))
                        {
                            areaFound = true;
                            break;
                        }
                    }
                    if (!areaFound) continue;
                }

                // Locate numeric serial token (either last token "003" / "003K" or second-to-last before "-bLP")
                for (int idx = parts.Length - 1; idx >= Math.Max(1, parts.Length - 2); idx--)
                {
                    string cand = parts[idx].Trim();
                    if (cand.Length == 0) continue;

                    // Skip shoe height suffix tokens like "b", "cL", "dLP"
                    char c0 = char.ToLowerInvariant(cand[0]);
                    if ((c0 == 'b' || c0 == 'c' || c0 == 'd' || c0 == 'e') && (cand.Length == 1 || !char.IsDigit(cand[1])))
                        continue;

                    // Strip trailing material / pad letters (e.g. "014K" -> "014", "005KP" -> "005")
                    int endDigits = 0;
                    while (endDigits < cand.Length && char.IsDigit(cand[endDigits]))
                        endDigits++;

                    if (endDigits >= 2)
                    {
                        int parsed;
                        if (int.TryParse(cand.Substring(0, endDigits), out parsed) && parsed > maxSerial && parsed < 99999)
                        {
                            maxSerial = parsed;
                        }
                        break;
                    }
                }
            }

            return (maxSerial + 1).ToString().PadLeft(width, '0');
        }
    }
}
