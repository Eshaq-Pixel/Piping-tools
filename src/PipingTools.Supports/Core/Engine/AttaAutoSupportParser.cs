using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Engine
{
    /// <summary>
    /// Represents a Pipe Support Attachment (ATTA) scanned from AVEVA PDMS / E3D
    /// or extracted from an IFC model imported/linked into Autodesk Revit.
    /// </summary>
    public sealed class ScannedAttaSupportItem
    {
        public string AttaRef { get; set; }
        public string AttaName { get; set; }
        public string Stex { get; set; }
        public string Description { get; set; }
        public string PipeName { get; set; }
        public string BranchName { get; set; }
        public string LineClass { get; set; }
        public string NpsSize { get; set; }
        public double NominalBoreMm { get; set; }
        public double PipeOdMm { get; set; }
        public double InsulationMm { get; set; }
        public Vector3D PositionMm { get; set; }
        public Vector3D PipeDir { get; set; }
        public bool AlreadyHasSupport { get; set; }

        public ScannedAttaSupportItem()
        {
            AttaRef = "";
            AttaName = "";
            Stex = "";
            Description = "";
            PipeName = "";
            BranchName = "";
            LineClass = "";
            NpsSize = "";
            PositionMm = new Vector3D(0, 0, 0);
            PipeDir = new Vector3D(1, 0, 0);
        }
    }

    /// <summary>
    /// Parsed 119-Standard Pipe Support specification derived from an ATTA tag (STEX / Name / Description).
    /// Ready to auto-build real 3D supports in BOTH AVEVA PDMS / E3D AND Autodesk Revit (Parametric Families).
    /// </summary>
    public sealed class ParsedAttaSupportSpec
    {
        public bool Selected { get; set; }
        public ScannedAttaSupportItem SourceAtta { get; set; }
        public string SupportTag { get; set; }
        public string StandardCode { get; set; }
        public string SubType { get; set; }
        public string MaterialCode { get; set; }
        public string ShoeHeightCode { get; set; }
        public string AreaNo { get; set; }
        public string SerialNo { get; set; }
        public string NpsSize { get; set; }
        public double PipeOdMm { get; set; }
        public double HeightHMm { get; set; }
        public double SpanAMm { get; set; }
        public double RotationDeg { get; set; }
        public bool IsRecognized { get; set; }
        public int GroupedPipeCount { get; set; }
        public string EquivalentSizeNote { get; set; }
        public string StructureHitNote { get; set; }
        public bool HasRangeViolation { get; set; }
        public string RangeViolationNote { get; set; }
        public string ParseNote { get; set; }

        public ParsedAttaSupportSpec()
        {
            Selected = true;
            SupportTag = "";
            StandardCode = "";
            SubType = "A";
            MaterialCode = "";
            ShoeHeightCode = "";
            AreaNo = "100";
            SerialNo = "001";
            NpsSize = "4\"";
            PipeOdMm = 114.3;
            HeightHMm = 500.0;
            SpanAMm = 0.0;
            RotationDeg = 0.0;
            GroupedPipeCount = 1;
            EquivalentSizeNote = "";
            StructureHitNote = "";
            HasRangeViolation = false;
            RangeViolationNote = "";
            ParseNote = "";
        }
    }

    /// <summary>
    /// Shared (.NET 3.5–8.0) intelligent parser converting PDMS ATTA tags (e.g. GS6A-4-100-003, S1-6-204-001K-b, AS8A, RF7)
    /// into full VFR 119-Standard SupportBuildRequests for BOTH PDMS/E3D 3D Modeling AND Revit Parametric Family Auto-Placement.
    /// </summary>
    public static class AttaAutoSupportParser
    {
        private static readonly Regex RxHeightH = new Regex(@"\bH\s*=?\s*(\d{2,4}(?:\.\d+)?)\s*(?:mm)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // Handles ALL real-world VFR P0206 PDMS ATTA tags:
        //   GS6A-4-100-003
        //   RF7F-12"-53-00
        //   GS6B-12"-53-00
        //   RS27A-6"-53-00
        //   DS6-4"-53-K-00
        //   S1-6-204-001K-b
        private static readonly Regex RxVfrFullTag = new Regex(
            @"^([A-Z]{1,3}\d{1,2})([A-Z])?-(\d+(?:[./]\d+)?|\d+-\d+/\d+)""?-(\d{1,4})(?:-([A-Z]))?-(\d{1,4})([A-Z])?(?:-([a-e]))?(?:-(L))?(?:-(P))?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxPipeNps = new Regex(@"(?:^|[/\-_\s])(\d+(?:[./]\d+)?)\s*(?:""|IN\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxIfcAttaDesc = new Regex(
            @"ATTA_SUPPORT\s*\|", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Parses a scanned ATTA into a ready-to-build VFR Pipe Support specification using all 119 catalog standards.
        /// </summary>
        public static ParsedAttaSupportSpec ParseAtta(
            StandardSupportRepository repo,
            ScannedAttaSupportItem atta,
            double defaultHeightHMm,
            int fallbackSerial)
        {
            if (repo == null) repo = new StandardSupportRepository();
            if (atta == null) atta = new ScannedAttaSupportItem();

            var spec = new ParsedAttaSupportSpec
            {
                SourceAtta = atta,
                HeightHMm = defaultHeightHMm > 50.0 ? defaultHeightHMm : 500.0,
                AreaNo = SupportCodingEngine.ExtractAreaFromPipeName(atta.PipeName, "100"),
                SerialNo = fallbackSerial.ToString("000", CultureInfo.InvariantCulture)
            };

            // Determine best tag text from STEX -> AttaName -> Description
            string rawTag = CleanTagText(atta.Stex);
            if (string.IsNullOrEmpty(rawTag))
                rawTag = CleanTagText(atta.AttaName);
            if (string.IsNullOrEmpty(rawTag))
                rawTag = CleanTagText(atta.Description);

            spec.SupportTag = rawTag;

            // Optional explicit H=... override inside STEX / Description
            string allText = (atta.Stex ?? "") + " " + (atta.Description ?? "") + " " + (atta.AttaName ?? "");
            Match mh = RxHeightH.Match(allText);
            if (mh.Success)
            {
                double hVal;
                if (double.TryParse(mh.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out hVal) && hVal >= 50.0 && hVal <= 8000.0)
                    spec.HeightHMm = hVal;
            }

            // Build sorted list of all 119 standard codes (longest first so GS10 matches before GS1!)
            var allCodes = new List<string>();
            foreach (var s in repo.GetAll())
                allCodes.Add(s.Code);
            allCodes.Sort((a, b) =>
            {
                int cmp = b.Length.CompareTo(a.Length);
                return cmp != 0 ? cmp : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });

            // 1. Try strict full VFR tag match (e.g. GS6A-4-100-003, RF7F-12"-53-00, DS6-4"-53-K-00, S1-6-204-001K-b)
            string firstToken = ExtractPrimaryToken(rawTag);
            Match mFull = RxVfrFullTag.Match(firstToken);
            if (mFull.Success)
            {
                string candCode = mFull.Groups[1].Value.ToUpperInvariant();
                SupportStandardDef def = repo.GetByCode(candCode);
                if (def != null)
                {
                    spec.StandardCode = def.Code;
                    spec.SubType = !string.IsNullOrEmpty(mFull.Groups[2].Value)
                        ? mFull.Groups[2].Value.ToUpperInvariant()
                        : DefaultSubType(def);
                    string npsFromTag = NormalizeNpsToken(mFull.Groups[3].Value);
                    if (!string.IsNullOrEmpty(npsFromTag))
                        spec.NpsSize = npsFromTag;
                    spec.AreaNo = mFull.Groups[4].Value;
                    string matBefore = mFull.Groups[5].Value;
                    spec.SerialNo = mFull.Groups[6].Value;
                    string matAfter = mFull.Groups[7].Value;
                    if (!string.IsNullOrEmpty(matBefore))
                        spec.MaterialCode = matBefore.ToUpperInvariant();
                    else if (!string.IsNullOrEmpty(matAfter))
                        spec.MaterialCode = matAfter.ToUpperInvariant();
                    if (!string.IsNullOrEmpty(mFull.Groups[8].Value))
                        spec.ShoeHeightCode = mFull.Groups[8].Value.ToLowerInvariant();
                    spec.IsRecognized = true;
                    spec.ParseNote = "تشخیص کامل از کد استاندارد VFR";
                }
            }

            // 2. Flexible token / prefix search across STEX, AttaName & Description (handles GS6A, RF7F, RS27A, AS8, S1-004, SUPP-RF7B, etc.)
            if (!spec.IsRecognized)
            {
                string upperAll = allText.ToUpperInvariant();
                string[] tokens = upperAll.Split(new[] { ' ', '-', '_', '/', '|', ':', ',', ';', '(', ')', '[', ']' }, StringSplitOptions.RemoveEmptyEntries);

                for (int ti = 0; ti < tokens.Length && !spec.IsRecognized; ti++)
                {
                    string tk = tokens[ti];
                    for (int ci = 0; ci < allCodes.Count; ci++)
                    {
                        string code = allCodes[ci];
                        if (tk.Equals(code, StringComparison.OrdinalIgnoreCase))
                        {
                            SupportStandardDef def = repo.GetByCode(code);
                            spec.StandardCode = def.Code;
                            spec.SubType = DefaultSubType(def);
                            spec.IsRecognized = true;
                            spec.ParseNote = "تشخیص از کد تیپ ساپورت (" + code + ")";
                            break;
                        }
                        if (tk.Length == code.Length + 1 && tk.StartsWith(code, StringComparison.OrdinalIgnoreCase))
                        {
                            char sub = tk[code.Length];
                            if (IsValidSubTypeLetter(sub))
                            {
                                SupportStandardDef def = repo.GetByCode(code);
                                spec.StandardCode = def.Code;
                                spec.SubType = sub.ToString();
                                spec.IsRecognized = true;
                                spec.ParseNote = "تشخیص از کد تیپ + زیرتیپ (" + code + sub + ")";
                                break;
                            }
                        }
                    }
                }
            }

            // 3. Resolve Pipe Size (priority: live ATTA bore > PipeOdMm > Tag NPS > PipeName NPS > 4")
            PipeSizeInfo szInfo = null;
            if (atta.NominalBoreMm > 8.0)
                szInfo = PipeSizeTable.FromBoreMm(atta.NominalBoreMm);
            else if (atta.PipeOdMm > 10.0)
                szInfo = PipeSizeTable.FromOdMm(atta.PipeOdMm);
            else if (!string.IsNullOrEmpty(atta.NpsSize))
                szInfo = PipeSizeTable.FromNps(atta.NpsSize);
            else if (!string.IsNullOrEmpty(spec.NpsSize))
                szInfo = PipeSizeTable.FromNps(spec.NpsSize);
            else if (!string.IsNullOrEmpty(atta.PipeName))
            {
                Match mn = RxPipeNps.Match(atta.PipeName);
                if (mn.Success)
                    szInfo = PipeSizeTable.FromNps(mn.Groups[1].Value + "\"");
            }

            if (szInfo == null)
                szInfo = PipeSizeTable.FromNps("4\"");

            spec.NpsSize = szInfo.Nps;
            spec.PipeOdMm = Math.Round(szInfo.OdMm, 1);

            if (!spec.IsRecognized)
            {
                // Default fallback so user can still toggle or pick a Standard Code from the grid dropdown
                spec.StandardCode = "S1";
                spec.SubType = "A";
                spec.Selected = false;
                spec.ParseNote = "تیپ استاندارد در تگ ATTA شناسایی نشد — می‌توانید دستی تیپ انتخاب کنید";
            }
            else if (atta.AlreadyHasSupport)
            {
                spec.Selected = false;
                spec.ParseNote += " (ساپورت با این تگ قبلاً ساخته شده)";
            }

            if (string.IsNullOrEmpty(spec.SupportTag))
            {
                spec.SupportTag = string.Format(CultureInfo.InvariantCulture, "{0}{1}-{2}-{3}-{4}",
                    spec.StandardCode,
                    spec.SubType == "A" ? "" : spec.SubType,
                    spec.NpsSize.TrimEnd('"'),
                    spec.AreaNo,
                    spec.SerialNo);
            }

            return spec;
        }

        /// <summary>
        /// Converts a ParsedAttaSupportSpec into a complete SupportBuildRequest for PDMS/E3D or Revit Family generation.
        /// </summary>
        public static SupportBuildRequest BuildSupportRequest(
            StandardSupportRepository repo,
            ParsedAttaSupportSpec spec,
            string targetZone,
            bool createAttaForIsodraft)
        {
            if (repo == null) repo = new StandardSupportRepository();
            SupportStandardDef std = repo.GetByCode(spec.StandardCode) ?? repo.GetByCode("S1");
            PipeSizeInfo sz = PipeSizeTable.FromNps(spec.NpsSize);
            ScannedAttaSupportItem src = spec.SourceAtta ?? new ScannedAttaSupportItem();

            Vector3D dir = src.PipeDir;
            if (dir.Length < 1e-4) dir = new Vector3D(1, 0, 0);
            else dir = dir.Normalize();

            var pipeCtx = new PipeContext
            {
                RefNo = src.AttaRef ?? "",
                ElementType = "ATTA",
                ElementName = src.AttaName ?? spec.SupportTag,
                PipeName = string.IsNullOrEmpty(src.PipeName) ? "/AUTO-PIPE" : src.PipeName,
                BranchName = string.IsNullOrEmpty(src.BranchName) ? src.PipeName : src.BranchName,
                PipeSpec = string.IsNullOrEmpty(src.LineClass) ? "" : ("/" + src.LineClass.TrimStart('/')),
                NominalBoreMm = sz.DnMm,
                NpsSize = sz.Nps,
                PipeOdMm = spec.PipeOdMm > 10.0 ? spec.PipeOdMm : sz.OdMm,
                InsulationThicknessMm = Math.Max(0.0, src.InsulationMm),
                Position = src.PositionMm,
                Direction = dir,
                MaterialCode = string.IsNullOrEmpty(spec.MaterialCode)
                    ? MaterialTable.GuessFromPipeSpec(src.LineClass + " " + src.PipeName)
                    : spec.MaterialCode
            };

            var req = new SupportBuildRequest
            {
                Standard = std,
                Pipe = pipeCtx,
                SubType = string.IsNullOrEmpty(spec.SubType) ? DefaultSubType(std) : spec.SubType,
                MaterialCode = pipeCtx.MaterialCode,
                ShoeHeightCode = string.IsNullOrEmpty(spec.ShoeHeightCode) ? "a" : spec.ShoeHeightCode,
                HeightH = spec.HeightHMm > 50.0 ? spec.HeightHMm : 500.0,
                SpanA = spec.SpanAMm > 100.0 ? spec.SpanAMm : 0.0,
                RotationDeg = spec.RotationDeg,
                AreaNo = string.IsNullOrEmpty(spec.AreaNo) ? "100" : spec.AreaNo,
                SerialNo = string.IsNullOrEmpty(spec.SerialNo) ? "001" : spec.SerialNo,
                TargetZone = string.IsNullOrEmpty(targetZone) ? "/ZONE-PIPE-SUPPORTS" : targetZone,
                CreateAttaForIsodraft = createAttaForIsodraft,
                TagNamingMode = SupportTagNamingMode.CustomManual,
                CustomTagOverride = spec.SupportTag
            };

            return req;
        }

        /// <summary>
        /// Formats a structured IFC Description string embedded on each exported PDMS ATTA marker proxy
        /// so Autodesk Revit reads Tag, Standard, Pipe Line, Bore, and exact 3D Pipe Axis Direction losslessly!
        /// </summary>
        public static string FormatIfcAttaDescription(ScannedAttaSupportItem atta, ParsedAttaSupportSpec parsed)
        {
            Vector3D d = atta.PipeDir.Length > 1e-4 ? atta.PipeDir.Normalize() : new Vector3D(1, 0, 0);
            return string.Format(CultureInfo.InvariantCulture,
                "ATTA_SUPPORT | Tag: {0} | Std: {1} | Sub: {2} | Line: {3} | Class: {4} | NPS: {5} | Bore: {6:0.#} | Dir: ({7:0.####},{8:0.####},{9:0.####})",
                parsed != null && !string.IsNullOrEmpty(parsed.SupportTag) ? parsed.SupportTag : (atta.Stex ?? atta.AttaName),
                parsed != null ? parsed.StandardCode : "",
                parsed != null ? parsed.SubType : "A",
                atta.PipeName ?? "",
                atta.LineClass ?? "",
                parsed != null ? parsed.NpsSize : atta.NpsSize,
                atta.NominalBoreMm,
                d.X, d.Y, d.Z);
        }

        /// <summary>
        /// Parses an IFC Description / Comments / Pset back into a ScannedAttaSupportItem inside Autodesk Revit.
        /// Returns true if the IFC element is an ATTA support marker (either exported by PipingTools or a tagged PDMS ATTA).
        /// </summary>
        public static bool TryParseIfcAttaMarker(
            string ifcName,
            string ifcDesc,
            string ifcTagOrMark,
            string psetAttaTag,
            string psetLine,
            string psetClass,
            string psetNps,
            double psetBoreMm,
            Vector3D worldPosMm,
            Vector3D? psetDirWorld,
            StandardSupportRepository repo,
            out ScannedAttaSupportItem result)
        {
            result = null;
            bool isExplicitAtta =
                !string.IsNullOrEmpty(psetAttaTag) ||
                (!string.IsNullOrEmpty(ifcDesc) && RxIfcAttaDesc.IsMatch(ifcDesc)) ||
                (!string.IsNullOrEmpty(ifcName) && ifcName.Trim().StartsWith("ATTA", StringComparison.OrdinalIgnoreCase));

            if (!isExplicitAtta)
                return false;

            string tag = !string.IsNullOrEmpty(psetAttaTag) ? psetAttaTag.Trim() : "";
            string line = psetLine ?? "";
            string cls = psetClass ?? "";
            string nps = psetNps ?? "";
            double bore = psetBoreMm;
            Vector3D dir = psetDirWorld.HasValue && psetDirWorld.Value.Length > 1e-4
                ? psetDirWorld.Value.Normalize()
                : new Vector3D(1, 0, 0);

            if (!string.IsNullOrEmpty(ifcDesc))
            {
                string[] parts = ifcDesc.Split('|');
                foreach (string rawPart in parts)
                {
                    string pt = rawPart.Trim();
                    int colon = pt.IndexOf(':');
                    if (colon <= 0) continue;
                    string k = pt.Substring(0, colon).Trim().ToUpperInvariant();
                    string v = pt.Substring(colon + 1).Trim();
                    if (k == "TAG" && string.IsNullOrEmpty(tag)) tag = v;
                    else if (k == "LINE" && string.IsNullOrEmpty(line)) line = v;
                    else if (k == "CLASS" && string.IsNullOrEmpty(cls)) cls = v;
                    else if (k == "NPS" && string.IsNullOrEmpty(nps)) nps = v;
                    else if (k == "BORE" && bore <= 0.1)
                    {
                        double b;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out b)) bore = b;
                    }
                    else if (k == "DIR" && !psetDirWorld.HasValue)
                    {
                        string inner = v.Trim('(', ')', ' ');
                        string[] c = inner.Split(',');
                        double dx, dy, dz;
                        if (c.Length == 3 &&
                            double.TryParse(c[0], NumberStyles.Float, CultureInfo.InvariantCulture, out dx) &&
                            double.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out dy) &&
                            double.TryParse(c[2], NumberStyles.Float, CultureInfo.InvariantCulture, out dz))
                        {
                            var dv = new Vector3D(dx, dy, dz);
                            if (dv.Length > 1e-4) dir = dv.Normalize();
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(tag)) tag = CleanTagText(ifcTagOrMark);
            if (string.IsNullOrEmpty(tag) && !string.IsNullOrEmpty(ifcName))
            {
                string nm = ifcName.Trim();
                if (nm.StartsWith("ATTA:", StringComparison.OrdinalIgnoreCase))
                    nm = nm.Substring(5).Trim();
                tag = CleanTagText(nm);
            }

            result = new ScannedAttaSupportItem
            {
                AttaName = ifcName ?? "",
                Stex = tag,
                Description = ifcDesc ?? "",
                PipeName = line,
                LineClass = cls,
                NpsSize = nps,
                NominalBoreMm = bore,
                PositionMm = worldPosMm,
                PipeDir = dir
            };
            return true;
        }

        private static bool IsValidSubTypeLetter(char sub)
        {
            char u = char.ToUpperInvariant(sub);
            return u == 'A' || u == 'B' || u == 'C' || u == 'D' || u == 'E' ||
                   u == 'F' || u == 'G' || u == 'P' || u == 'R' || u == 'S' || u == 'T';
        }

        private static string DefaultSubType(SupportStandardDef def)
        {
            if (def != null && def.SubTypes != null && def.SubTypes.Length > 0)
                return def.SubTypes[0];
            return "A";
        }

        private static string CleanTagText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = s.Trim();
            if (t.StartsWith("/")) t = t.Substring(1).Trim();
            if (t.StartsWith("=") || t.Equals("UNSET", StringComparison.OrdinalIgnoreCase) || t.Equals("NULREF", StringComparison.OrdinalIgnoreCase))
                return "";
            return t;
        }

        private static string ExtractPrimaryToken(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int sp = s.IndexOf(' ');
            return sp > 0 ? s.Substring(0, sp).Trim() : s.Trim();
        }

        private static string NormalizeNpsToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return "";
            string t = token.Trim().TrimEnd('"');
            if (t.Length == 0) return "";
            return t + "\"";
        }
    }
}
