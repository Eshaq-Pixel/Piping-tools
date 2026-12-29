using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Engine
{
    /// <summary>
    /// Computes accurate Material Take-Off (MTO) per Pipe Line for all structural profiles,
    /// steel plates, hollow trunnion pipes, U-bolts/clamps/bolts, and concrete foundations.
    /// Supports Excel-ready UTF-8 BOM CSV export and compact serialization for model tags.
    /// </summary>
    public static class SupportMtoEngine
    {
        public const double SteelDensityKgPerM3 = 7850.0;
        public const double ConcreteDensityKgPerM3 = 2400.0;

        /// <summary>
        /// Extracts detailed MTO items from a built support result.
        /// </summary>
        public static SupportMtoRecord ExtractFromBuild(SupportBuildRequest req, SupportBuildResult res, string source)
        {
            var rec = new SupportMtoRecord
            {
                LineNumber = NormalizeLineName(req != null && req.Pipe != null ? req.Pipe.PipeName : ""),
                PipeNps = req != null && req.Pipe != null ? req.Pipe.NpsSize : "",
                SupportTag = res != null ? res.SupportTag : "",
                StandardCode = req != null && req.Standard != null ? req.Standard.Code : "",
                MaterialCode = req != null ? (req.MaterialCode ?? "K") : "K",
                ZoneName = req != null ? (req.TargetZone ?? "") : "",
                Source = string.IsNullOrEmpty(source) ? "Created" : source,
                Timestamp = DateTime.Now
            };

            if (res == null || res.Elements == null) return rec;

            foreach (var elem in res.Elements)
            {
                SupportMtoItem item = ConvertElementToMtoItem(elem, rec);
                if (item != null) rec.Items.Add(item);
            }

            return rec;
        }

        private static SupportMtoItem ConvertElementToMtoItem(SupportElement3D elem, SupportMtoRecord rec)
        {
            if (elem is SectionMember3D)
            {
                var sec = (SectionMember3D)elem;
                StructuralProfileSpec prof = StructuralProfileTable.Get(sec.MemberSymbol);
                double lenMm = Math.Round(Math.Max(10.0, sec.LengthMm), 1);
                double wtKg = Math.Round((lenMm / 1000.0) * prof.UnitWeightKgPerM, 2);

                return new SupportMtoItem
                {
                    LineNumber = rec.LineNumber,
                    PipeNps = rec.PipeNps,
                    SupportTag = rec.SupportTag,
                    StandardCode = rec.StandardCode,
                    MaterialCode = rec.MaterialCode,
                    Category = MtoItemCategory.StructuralProfile,
                    ItemCode = prof.Symbol,
                    Specification = prof.Designation,
                    Role = sec.Role ?? "",
                    Quantity = 1,
                    LengthMm = lenMm,
                    UnitWeightKg = prof.UnitWeightKgPerM,
                    TotalWeightKg = wtKg
                };
            }

            if (elem is BoxPrimitive3D)
            {
                var b = (BoxPrimitive3D)elem;
                double[] dims = new[] { b.XLen, b.YLen, b.ZLen };
                Array.Sort(dims); // dims[0] = thickness, dims[1] = width, dims[2] = length
                double volM3 = (b.XLen * b.YLen * b.ZLen) * 1e-9;

                string roleUp = (b.Role ?? "").ToUpperInvariant();
                bool isConcrete = roleUp.StartsWith("FDN-") || roleUp.Contains("SLEEPER-FDN");
                double wtKg = Math.Round(volM3 * (isConcrete ? ConcreteDensityKgPerM3 : SteelDensityKgPerM3), 2);

                return new SupportMtoItem
                {
                    LineNumber = rec.LineNumber,
                    PipeNps = rec.PipeNps,
                    SupportTag = rec.SupportTag,
                    StandardCode = rec.StandardCode,
                    MaterialCode = isConcrete ? "CONC" : rec.MaterialCode,
                    Category = isConcrete ? MtoItemCategory.Concrete : MtoItemCategory.SteelPlate,
                    ItemCode = isConcrete ? "CONCRETE" : string.Format(CultureInfo.InvariantCulture, "PL-{0:0.#}", dims[0]),
                    Specification = isConcrete
                        ? string.Format(CultureInfo.InvariantCulture, "Concrete {0:0}x{1:0}x{2:0}mm", dims[2], dims[1], dims[0])
                        : string.Format(CultureInfo.InvariantCulture, "PL {0:0}x{1:0}x{2:0.#}mm", dims[2], dims[1], dims[0]),
                    Role = b.Role ?? "",
                    Quantity = 1,
                    LengthMm = Math.Round(dims[2], 1),
                    UnitWeightKg = wtKg,
                    TotalWeightKg = wtKg
                };
            }

            if (elem is CylinderPrimitive3D)
            {
                var c = (CylinderPrimitive3D)elem;
                double lenMm = Math.Round(c.MtoCutLengthMm > 0 ? c.MtoCutLengthMm : c.Height, 1);
                if (c.WallThicknessMm > 0.5)
                {
                    // Hollow Trunnion / Stanchion Pipe
                    double od = c.Diameter;
                    double id = Math.Max(0, od - 2.0 * c.WallThicknessMm);
                    double areaMm2 = Math.PI * 0.25 * (od * od - id * id);
                    double kgPerM = Math.Round(areaMm2 * 1e-6 * SteelDensityKgPerM3, 2);
                    double wtKg = Math.Round((lenMm / 1000.0) * kgPerM, 2);
                    string nps = !string.IsNullOrEmpty(c.PipeNps) ? c.PipeNps : PipeSizeTable.FromOdMm(od).Nps;

                    return new SupportMtoItem
                    {
                        LineNumber = rec.LineNumber,
                        PipeNps = rec.PipeNps,
                        SupportTag = rec.SupportTag,
                        StandardCode = rec.StandardCode,
                        MaterialCode = rec.MaterialCode,
                        Category = MtoItemCategory.PipeTrunnion,
                        ItemCode = "PIPE-" + nps,
                        Specification = string.Format(CultureInfo.InvariantCulture, "Pipe {0} STD (OD {1:0.#} x {2:0.##}mm)", nps, od, c.WallThicknessMm),
                        Role = c.Role ?? "",
                        Quantity = 1,
                        LengthMm = lenMm,
                        UnitWeightKg = kgPerM,
                        TotalWeightKg = wtKg
                    };
                }
                else
                {
                    // Solid Rod, Bolt, Nut, Washer, Spring Can
                    double areaMm2 = Math.PI * 0.25 * c.Diameter * c.Diameter;
                    double wtKg = Math.Round(areaMm2 * c.Height * 1e-9 * SteelDensityKgPerM3, 2);
                    string roleUp = (c.Role ?? "").ToUpperInvariant();
                    string code = roleUp.Contains("ANCHOR-BOLT") ? string.Format(CultureInfo.InvariantCulture, "ANCHOR-M{0:0}", Math.Round(c.Diameter))
                                : roleUp.Contains("NUT") ? string.Format(CultureInfo.InvariantCulture, "HEX-NUT-M{0:0}", Math.Round(c.Diameter / 1.65))
                                : roleUp.Contains("SPRING-CAN") ? "SPRING-CAN"
                                : roleUp.Contains("WASHER") ? "WASHER"
                                : string.Format(CultureInfo.InvariantCulture, "ROD-D{0:0}", Math.Round(c.Diameter));

                    return new SupportMtoItem
                    {
                        LineNumber = rec.LineNumber,
                        PipeNps = rec.PipeNps,
                        SupportTag = rec.SupportTag,
                        StandardCode = rec.StandardCode,
                        MaterialCode = rec.MaterialCode,
                        Category = MtoItemCategory.Hardware,
                        ItemCode = code,
                        Specification = string.Format(CultureInfo.InvariantCulture, "{0} (D={1:0.#} x L={2:0}mm)",
                            string.IsNullOrEmpty(c.Description) ? code : c.Description, c.Diameter, c.Height),
                        Role = c.Role ?? "",
                        Quantity = 1,
                        LengthMm = lenMm,
                        UnitWeightKg = wtKg,
                        TotalWeightKg = wtKg
                    };
                }
            }

            if (elem is TorusPrimitive3D)
            {
                var t = (TorusPrimitive3D)elem;
                double rMid = 0.5 * (t.InnerRadius + t.OuterRadius);
                double arcLenMm = rMid * (t.AngleDeg * Math.PI / 180.0);
                double thk = Math.Max(2.0, t.OuterRadius - t.InnerRadius);
                double crossAreaMm2 = t.IsRoundRod
                    ? (Math.PI * 0.25 * thk * thk)
                    : (thk * (t.BandWidthMm > 2.0 ? t.BandWidthMm : Math.Max(25.0, thk * 2.5)));
                double wtKg = Math.Round(arcLenMm * crossAreaMm2 * 1e-9 * SteelDensityKgPerM3, 2);

                string roleUp = (t.Role ?? "").ToUpperInvariant();
                string code = roleUp.Contains("UBOLT") ? "UBOLT-" + rec.PipeNps
                            : roleUp.Contains("UBAND") ? "UBAND-" + rec.PipeNps
                            : roleUp.Contains("PAD") ? "REINF-PAD-" + rec.PipeNps
                            : "CLAMP-" + rec.PipeNps;

                return new SupportMtoItem
                {
                    LineNumber = rec.LineNumber,
                    PipeNps = rec.PipeNps,
                    SupportTag = rec.SupportTag,
                    StandardCode = rec.StandardCode,
                    MaterialCode = rec.MaterialCode,
                    Category = roleUp.Contains("PAD") ? MtoItemCategory.SteelPlate : MtoItemCategory.Hardware,
                    ItemCode = code,
                    Specification = string.Format(CultureInfo.InvariantCulture, "{0} (R={1:0.#}/{2:0.#}, {3:0} deg)",
                        string.IsNullOrEmpty(t.Description) ? code : t.Description, t.InnerRadius, t.OuterRadius, t.AngleDeg),
                    Role = t.Role ?? "",
                    Quantity = 1,
                    LengthMm = Math.Round(arcLenMm, 1),
                    UnitWeightKg = wtKg,
                    TotalWeightKg = wtKg
                };
            }

            if (elem is Extrusion2D3D)
            {
                var ex = (Extrusion2D3D)elem;
                double areaMm2 = ex.CrossSectionAreaMm2;
                double hMm = Math.Max(2.0, ex.HeightMm);
                double volM3 = (areaMm2 * hMm) * 1e-9;
                double density = ex.IsConcrete ? ConcreteDensityKgPerM3 : SteelDensityKgPerM3;
                double wtKg = Math.Round(volM3 * density, 2);

                string roleUp = (ex.Role ?? "").ToUpperInvariant();
                string code = !string.IsNullOrEmpty(ex.MtoItemCode) ? ex.MtoItemCode
                            : (roleUp.Contains("UBAND") ? "UBAND-" + rec.PipeNps
                            : roleUp.Contains("CLAMP") ? "CLAMP-" + rec.PipeNps
                            : roleUp.Contains("PAD") ? "REINF-PAD-" + rec.PipeNps
                            : "PLATE-2D");
                bool isHardware = roleUp.Contains("UBAND") || roleUp.Contains("CLAMP") || roleUp.Contains("BC-JAW") || roleUp.Contains("RUBBER");
                MtoItemCategory cat = ex.IsConcrete ? MtoItemCategory.Concrete
                                    : (isHardware ? MtoItemCategory.Hardware : MtoItemCategory.SteelPlate);

                return new SupportMtoItem
                {
                    LineNumber = rec.LineNumber,
                    PipeNps = rec.PipeNps,
                    SupportTag = rec.SupportTag,
                    StandardCode = rec.StandardCode,
                    MaterialCode = ex.IsConcrete ? "CONC" : rec.MaterialCode,
                    Category = cat,
                    ItemCode = code,
                    Specification = string.Format(CultureInfo.InvariantCulture, "{0} (L={1:0}mm)",
                        string.IsNullOrEmpty(ex.Description) ? code : ex.Description, hMm),
                    Role = ex.Role ?? "",
                    Quantity = 1,
                    LengthMm = Math.Round(hMm, 1),
                    UnitWeightKg = wtKg,
                    TotalWeightKg = wtKg
                };
            }

            return null;
        }

        /// <summary>
        /// Helper to create an MTO item directly from scanned PDMS/E3D primitive measurements.
        /// </summary>
        public static SupportMtoItem FromScannedPrimitive(SupportMtoRecord rec, string pType, string desc, double v1, double v2, double v3)
        {
            string t = (pType ?? "").ToUpperInvariant();
            string d = desc ?? "";
            if (t == "SCTN" || t == "GENSEC" || t == "EXTR")
            {
                bool isCustomContour = (t == "EXTR") && (
                    d.IndexOf("U-Band", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.IndexOf("Clamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.IndexOf("Pad", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.IndexOf("Gusset", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.IndexOf("Stiffener", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.IndexOf("Lug", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.IndexOf("Rib", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    d.IndexOf("Liner", StringComparison.OrdinalIgnoreCase) >= 0);

                if (isCustomContour)
                {
                    double lenMm2 = Math.Round(Math.Max(6.0, v1), 1);
                    bool isHw = d.IndexOf("U-Band", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                d.IndexOf("Clamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                d.IndexOf("Liner", StringComparison.OrdinalIgnoreCase) >= 0;
                    return new SupportMtoItem
                    {
                        LineNumber = rec.LineNumber,
                        PipeNps = rec.PipeNps,
                        SupportTag = rec.SupportTag,
                        StandardCode = rec.StandardCode,
                        MaterialCode = rec.MaterialCode,
                        Category = isHw ? MtoItemCategory.Hardware : MtoItemCategory.SteelPlate,
                        ItemCode = isHw ? "CLAMP/UBAND" : "PLATE-2D",
                        Specification = d,
                        Role = t,
                        Quantity = 1,
                        LengthMm = lenMm2,
                        UnitWeightKg = 0.0,
                        TotalWeightKg = 0.0
                    };
                }

                string sym = GuessProfileSymbolFromText(d);
                StructuralProfileSpec prof = StructuralProfileTable.Get(sym);
                double lenMm = Math.Round(Math.Max(10.0, v1), 1);
                double wtKg = Math.Round((lenMm / 1000.0) * prof.UnitWeightKgPerM, 2);
                return new SupportMtoItem
                {
                    LineNumber = rec.LineNumber,
                    PipeNps = rec.PipeNps,
                    SupportTag = rec.SupportTag,
                    StandardCode = rec.StandardCode,
                    MaterialCode = rec.MaterialCode,
                    Category = MtoItemCategory.StructuralProfile,
                    ItemCode = prof.Symbol,
                    Specification = prof.Designation,
                    Role = t,
                    Quantity = 1,
                    LengthMm = lenMm,
                    UnitWeightKg = prof.UnitWeightKgPerM,
                    TotalWeightKg = wtKg
                };
            }
            if (t == "BOX")
            {
                var box = new BoxPrimitive3D { Role = d, Description = d, XLen = v1, YLen = v2, ZLen = v3 };
                return ConvertElementToMtoItem(box, rec);
            }
            if (t == "CYLI")
            {
                bool isPipe = d.IndexOf("Trunnion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              d.IndexOf("Column", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              d.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0;
                PipeSizeInfo pi = isPipe ? PipeSizeTable.FromOdMm(v1) : null;
                var cyl = new CylinderPrimitive3D
                {
                    Role = d,
                    Description = d,
                    Diameter = v1,
                    Height = v2,
                    WallThicknessMm = pi != null ? pi.StdWallThkMm : 0,
                    PipeNps = pi != null ? pi.Nps : ""
                };
                return ConvertElementToMtoItem(cyl, rec);
            }
            if (t == "CTOR")
            {
                var tor = new TorusPrimitive3D
                {
                    Role = d,
                    Description = d,
                    InnerRadius = v1,
                    OuterRadius = v2,
                    AngleDeg = v3 > 0 ? v3 : 180,
                    IsRoundRod = d.IndexOf("U-Bolt", StringComparison.OrdinalIgnoreCase) >= 0
                };
                return ConvertElementToMtoItem(tor, rec);
            }
            return null;
        }

        public static string GuessProfileSymbolFromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "A5";
            string up = text.ToUpperInvariant();
            // Check exact symbol tokens first (longest first so A10 matches before A1, C15 before C1)
            string[] ordered =
            {
                "A25", "A20", "A17", "A15", "A13", "A10", "A9", "A7", "A6", "A5", "A3",
                "C30", "C25", "C20", "C15", "C12", "C10",
                "H30", "H25", "H20", "H17", "H15", "H12", "H10"
            };
            foreach (string sym in ordered)
            {
                int idx = up.IndexOf(sym, StringComparison.Ordinal);
                while (idx >= 0)
                {
                    bool leftOk = (idx == 0) || !char.IsLetterOrDigit(up[idx - 1]);
                    int after = idx + sym.Length;
                    bool rightOk = (after >= up.Length) || !char.IsLetterOrDigit(up[after]);
                    if (leftOk && rightOk) return sym;
                    idx = up.IndexOf(sym, idx + 1, StringComparison.Ordinal);
                }
            }
            if (up.Contains("UNP100")) return "C10";
            if (up.Contains("UNP120")) return "C12";
            if (up.Contains("UNP160") || up.Contains("UNP150")) return "C15";
            if (up.Contains("UNP200")) return "C20";
            if (up.Contains("HEA100")) return "H10";
            if (up.Contains("HEA150") || up.Contains("HEA160")) return "H15";
            if (up.Contains("HEA200")) return "H20";
            if (up.Contains("L75")) return "A7";
            if (up.Contains("L65")) return "A6";
            if (up.Contains("L100")) return "A10";
            return "A5";
        }

        /// <summary>
        /// Aggregates MTO items by (LineNumber, Category, ItemCode, Specification, MaterialCode).
        /// </summary>
        public static List<LineMtoSummaryRow> SummarizeByLineAndItem(IEnumerable<SupportMtoRecord> records, string filterLine)
        {
            var map = new Dictionary<string, LineMtoSummaryRow>(StringComparer.OrdinalIgnoreCase);
            bool hasFilter = !string.IsNullOrEmpty(filterLine) && !string.Equals(filterLine, "(All Lines)", StringComparison.OrdinalIgnoreCase);

            foreach (var rec in records)
            {
                if (hasFilter && !string.Equals(rec.LineNumber, filterLine, StringComparison.OrdinalIgnoreCase))
                    continue;

                foreach (var it in rec.Items)
                {
                    string key = string.Format("{0}|{1}|{2}|{3}|{4}",
                        rec.LineNumber, (int)it.Category, it.ItemCode, it.Specification, it.MaterialCode);
                    LineMtoSummaryRow row;
                    if (!map.TryGetValue(key, out row))
                    {
                        row = new LineMtoSummaryRow
                        {
                            LineNumber = rec.LineNumber,
                            Category = it.Category,
                            ItemCode = it.ItemCode,
                            Specification = it.Specification,
                            MaterialCode = it.MaterialCode
                        };
                        map[key] = row;
                    }
                    row.TotalPieces += it.Quantity;
                    row.TotalLengthM += it.TotalLengthM;
                    row.TotalWeightKg += it.TotalWeightKg;
                }
            }

            var list = new List<LineMtoSummaryRow>(map.Values);
            list.Sort((a, b) =>
            {
                int c = string.Compare(a.LineNumber, b.LineNumber, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                c = a.Category.CompareTo(b.Category);
                if (c != 0) return c;
                return string.Compare(a.ItemCode, b.ItemCode, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        /// <summary>
        /// Computes one executive total row per Pipe Line Number (optionally filtered to a single Pipe Line).
        /// </summary>
        public static List<LineTotalSummaryRow> SummarizeLineTotals(IEnumerable<SupportMtoRecord> records)
        {
            return SummarizeLineTotals(records, null);
        }

        public static List<LineTotalSummaryRow> SummarizeLineTotals(IEnumerable<SupportMtoRecord> records, string filterLine)
        {
            bool hasFilter = !string.IsNullOrEmpty(filterLine) && !string.Equals(filterLine, "(All Lines)", StringComparison.OrdinalIgnoreCase);
            var map = new Dictionary<string, LineTotalSummaryRow>(StringComparer.OrdinalIgnoreCase);
            foreach (var rec in records)
            {
                if (hasFilter && !string.Equals(rec.LineNumber, filterLine, StringComparison.OrdinalIgnoreCase))
                    continue;
                LineTotalSummaryRow row;
                if (!map.TryGetValue(rec.LineNumber, out row))
                {
                    row = new LineTotalSummaryRow { LineNumber = rec.LineNumber };
                    map[rec.LineNumber] = row;
                }
                row.SupportCount++;
                row.StructuralProfileM += rec.TotalProfileLengthM;
                row.TrunnionPipeM += rec.TotalPipeLengthM;
                row.SteelWeightKg += rec.TotalSteelWeightKg;
                row.ConcreteWeightKg += rec.TotalConcreteWeightKg;
                foreach (var it in rec.Items)
                {
                    if (it.Category == MtoItemCategory.SteelPlate) row.PlatePieces += it.Quantity;
                    else if (it.Category == MtoItemCategory.Hardware) row.HardwarePieces += it.Quantity;
                }
            }
            var list = new List<LineTotalSummaryRow>(map.Values);
            list.Sort((a, b) => string.Compare(a.LineNumber, b.LineNumber, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        public static void ExportSummaryCsv(string filePath, IEnumerable<SupportMtoRecord> records, string filterLine)
        {
            var rows = SummarizeByLineAndItem(records, filterLine);
            var sb = new StringBuilder();
            sb.AppendLine("Line Number,Category,Item Code,Specification,Material,Total Qty,Total Length (m),Total Weight (kg)");
            double grandLen = 0, grandWt = 0;
            int grandQty = 0;

            foreach (var r in rows)
            {
                grandQty += r.TotalPieces;
                grandLen += r.TotalLengthM;
                grandWt += r.TotalWeightKg;
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6:0.000},{7:0.00}\r\n",
                    CsvEsc(r.LineNumber), CsvEsc(r.Category.ToString()), CsvEsc(r.ItemCode),
                    CsvEsc(r.Specification), CsvEsc(r.MaterialCode), r.TotalPieces, r.TotalLengthM, r.TotalWeightKg);
            }
            sb.AppendFormat(CultureInfo.InvariantCulture, "GRAND TOTAL,,,,,{0},{1:0.000},{2:0.00}\r\n", grandQty, grandLen, grandWt);

            // UTF-8 with BOM so Microsoft Excel renders all characters properly
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        public static void ExportDetailedCsv(string filePath, IEnumerable<SupportMtoRecord> records, string filterLine)
        {
            bool hasFilter = !string.IsNullOrEmpty(filterLine) && !string.Equals(filterLine, "(All Lines)", StringComparison.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            sb.AppendLine("Line Number,Pipe NPS,Support Tag,Standard,Material,Category,Item Code,Specification,Role,Qty,Cut Length (mm),Total Length (m),Unit Weight,Total Weight (kg)");
            double grandWt = 0;

            foreach (var rec in records)
            {
                if (hasFilter && !string.Equals(rec.LineNumber, filterLine, StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (var it in rec.Items)
                {
                    grandWt += it.TotalWeightKg;
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10:0.#},{11:0.000},{12:0.00},{13:0.00}\r\n",
                        CsvEsc(rec.LineNumber), CsvEsc(rec.PipeNps), CsvEsc(rec.SupportTag), CsvEsc(rec.StandardCode),
                        CsvEsc(it.MaterialCode), CsvEsc(it.Category.ToString()), CsvEsc(it.ItemCode), CsvEsc(it.Specification),
                        CsvEsc(it.Role), it.Quantity, it.LengthMm, it.TotalLengthM, it.UnitWeightKg, it.TotalWeightKg);
                }
            }
            sb.AppendFormat(CultureInfo.InvariantCulture, "GRAND TOTAL,,,,,,,,,,,,,{0:0.00}\r\n", grandWt);
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        public static string SerializeCompactMtoTag(SupportMtoRecord rec)
        {
            // Compact pipe-delimited string stored in Revit Comments for lossless Model Scan
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "VFR_MTO|L={0}|N={1}|T={2}|S={3}|M={4}",
                CleanField(rec.LineNumber), CleanField(rec.PipeNps), CleanField(rec.SupportTag),
                CleanField(rec.StandardCode), CleanField(rec.MaterialCode));
            foreach (var it in rec.Items)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, ";{0}~{1}~{2}~{3:0.#}~{4:0.00}",
                    (int)it.Category, CleanField(it.ItemCode), CleanField(it.Specification), it.LengthMm, it.TotalWeightKg);
            }
            return sb.ToString();
        }

        public static SupportMtoRecord DeserializeCompactMtoTag(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int idx = text.IndexOf("VFR_MTO|", StringComparison.Ordinal);
            if (idx < 0) return null;
            string payload = text.Substring(idx);
            string[] blocks = payload.Split(';');
            if (blocks.Length == 0) return null;

            var rec = new SupportMtoRecord { Source = "Model Scan" };
            string[] hdr = blocks[0].Split('|');
            foreach (string part in hdr)
            {
                if (part.StartsWith("L=")) rec.LineNumber = part.Substring(2);
                else if (part.StartsWith("N=")) rec.PipeNps = part.Substring(2);
                else if (part.StartsWith("T=")) rec.SupportTag = part.Substring(2);
                else if (part.StartsWith("S=")) rec.StandardCode = part.Substring(2);
                else if (part.StartsWith("M=")) rec.MaterialCode = part.Substring(2);
            }

            for (int i = 1; i < blocks.Length; i++)
            {
                string[] f = blocks[i].Split('~');
                if (f.Length >= 5)
                {
                    int catInt = 0;
                    double lenMm = 0, wtKg = 0;
                    int.TryParse(f[0], out catInt);
                    double.TryParse(f[3], NumberStyles.Any, CultureInfo.InvariantCulture, out lenMm);
                    double.TryParse(f[4], NumberStyles.Any, CultureInfo.InvariantCulture, out wtKg);
                    rec.Items.Add(new SupportMtoItem
                    {
                        LineNumber = rec.LineNumber,
                        PipeNps = rec.PipeNps,
                        SupportTag = rec.SupportTag,
                        StandardCode = rec.StandardCode,
                        MaterialCode = rec.MaterialCode,
                        Category = (MtoItemCategory)catInt,
                        ItemCode = f[1],
                        Specification = f[2],
                        Quantity = 1,
                        LengthMm = lenMm,
                        TotalWeightKg = wtKg
                    });
                }
            }
            return rec;
        }

        private static string NormalizeLineName(string name)
        {
            string s = (name ?? "").Trim();
            return string.IsNullOrEmpty(s) ? "(UNASSIGNED-LINE)" : s;
        }

        private static string CleanField(string s)
        {
            return (s ?? "").Replace("|", "/").Replace(";", ",").Replace("~", "-").Replace("\r", "").Replace("\n", "");
        }

        private static string CsvEsc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Contains(",") || s.Contains("\"") || s.Contains("\n"))
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }
    }

    /// <summary>
    /// Session & disk-persisted MTO ledger storing every created/scanned pipe support.
    /// </summary>
    public class SupportMtoLedger
    {
        private readonly List<SupportMtoRecord> _records = new List<SupportMtoRecord>();
        private readonly string _storagePath;

        public IList<SupportMtoRecord> Records
        {
            get { return _records; }
        }

        public SupportMtoLedger(string storagePath)
        {
            _storagePath = storagePath;
            Load();
        }

        public void AddOrReplace(SupportMtoRecord rec)
        {
            if (rec == null) return;
            if (!string.IsNullOrEmpty(rec.SupportTag))
            {
                for (int i = 0; i < _records.Count; i++)
                {
                    if (string.Equals(_records[i].SupportTag, rec.SupportTag, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(_records[i].LineNumber, rec.LineNumber, StringComparison.OrdinalIgnoreCase))
                    {
                        _records[i] = rec;
                        Save();
                        return;
                    }
                }
            }
            _records.Add(rec);
            Save();
        }

        public bool RemoveByTag(string supportTag)
        {
            if (string.IsNullOrEmpty(supportTag)) return false;
            string clean = supportTag.Trim().TrimStart('/');
            bool removed = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_records[i].SupportTag, clean, StringComparison.OrdinalIgnoreCase))
                {
                    _records.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed) Save();
            return removed;
        }

        public int MergeRange(IEnumerable<SupportMtoRecord> incoming)
        {
            if (incoming == null) return 0;
            int added = 0;
            foreach (var r in incoming)
            {
                if (r != null)
                {
                    AddOrReplace(r);
                    added++;
                }
            }
            return added;
        }

        /// <summary>
        /// Replaces the entire ledger with the live-scanned supports from the active model,
        /// removing any deleted supports and stale entries from previous sessions/projects.
        /// </summary>
        public int ReplaceAll(IEnumerable<SupportMtoRecord> incoming)
        {
            _records.Clear();
            int count = 0;
            if (incoming != null)
            {
                foreach (var r in incoming)
                {
                    if (r != null)
                    {
                        _records.Add(r);
                        count++;
                    }
                }
            }
            Save();
            return count;
        }

        public void Clear()
        {
            _records.Clear();
            Save();
        }

        private void Load()
        {
            if (string.IsNullOrEmpty(_storagePath) || !File.Exists(_storagePath)) return;
            try
            {
                foreach (string line in File.ReadAllLines(_storagePath, Encoding.UTF8))
                {
                    var rec = SupportMtoEngine.DeserializeCompactMtoTag(line);
                    if (rec != null)
                    {
                        rec.Source = "Saved";
                        _records.Add(rec);
                    }
                }
            }
            catch
            {
            }
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(_storagePath)) return;
            try
            {
                string dir = Path.GetDirectoryName(_storagePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                var lines = new List<string>(_records.Count);
                foreach (var r in _records)
                    lines.Add(SupportMtoEngine.SerializeCompactMtoTag(r));
                File.WriteAllLines(_storagePath, lines.ToArray(), Encoding.UTF8);
            }
            catch
            {
            }
        }
    }
}
