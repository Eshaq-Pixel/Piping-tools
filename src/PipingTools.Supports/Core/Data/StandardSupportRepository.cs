using System;
using System.Collections.Generic;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Core.Data
{
    /// <summary>
    /// Unified repository of ALL 119 pipe support standards from P0206-000000-VFR-DRW-PD-001 (Pages 23-143).
    /// </summary>
    public class StandardSupportRepository
    {
        private readonly List<SupportStandardDef> _all = new List<SupportStandardDef>();
        private readonly Dictionary<string, SupportStandardDef> _byCode =
            new Dictionary<string, SupportStandardDef>(StringComparer.OrdinalIgnoreCase);

        public StandardSupportRepository()
        {
            StandardCatalog_AnchorsAndStops.Register(_all);
            StandardCatalog_GuidesClampsConcrete.Register(_all);
            StandardCatalog_FoundationAndStructure.Register(_all);
            StandardCatalog_ShoesSpringsHardware.Register(_all);

            foreach (var def in _all)
                _byCode[def.Code] = def;
        }

        public IList<SupportStandardDef> GetAll()
        {
            return _all;
        }

        public SupportStandardDef GetByCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            SupportStandardDef def;
            if (_byCode.TryGetValue(code.Trim(), out def))
                return def;
            return null;
        }

        public List<SupportStandardDef> Filter(SupportCategory? category, string searchText)
        {
            var result = new List<SupportStandardDef>();
            string q = string.IsNullOrEmpty(searchText) ? "" : searchText.Trim().ToUpperInvariant();

            foreach (var def in _all)
            {
                if (category.HasValue && def.Category != category.Value)
                    continue;

                if (!string.IsNullOrEmpty(q))
                {
                    bool match =
                        def.Code.ToUpperInvariant().Contains(q) ||
                        def.Description.ToUpperInvariant().Contains(q) ||
                        def.CategoryDisplay.ToUpperInvariant().Contains(q) ||
                        def.PipeSizeRange.ToUpperInvariant().Contains(q);
                    if (!match) continue;
                }

                result.Add(def);
            }
            return result;
        }

        /// <summary>
        /// Resolves the best matching dimensional row for a given standard and pipe NPS size.
        /// </summary>
        public SupportDimensionRow ResolveDimension(SupportStandardDef def, string pipeNps)
        {
            if (def == null || def.Dimensions == null || def.Dimensions.Count == 0)
                return new SupportDimensionRow { PipeSize = pipeNps, MemberSize = "A5", TrunnionSize = "2\"" };

            double targetInch = PipeSizeTable.ParseInches(pipeNps);
            SupportDimensionRow best = def.Dimensions[0];
            double bestDist = double.MaxValue;

            foreach (var row in def.Dimensions)
            {
                if (targetInch >= row.MinSizeInch - 1e-6 && targetInch <= row.MaxSizeInch + 1e-6)
                    return CloneRow(row);

                double mid = (row.MinSizeInch + row.MaxSizeInch) * 0.5;
                double dist = Math.Abs(targetInch - mid);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = row;
                }
            }
            return CloneRow(best);
        }

        private static SupportDimensionRow CloneRow(SupportDimensionRow r)
        {
            return new SupportDimensionRow
            {
                PipeSize = r.PipeSize,
                MinSizeInch = r.MinSizeInch,
                MaxSizeInch = r.MaxSizeInch,
                MemberSize = r.MemberSize,
                SecondaryMember = r.SecondaryMember,
                TrunnionSize = r.TrunnionSize,
                ColumnSize = r.ColumnSize,
                BoltSize = r.BoltSize,
                A = r.A, B = r.B, C = r.C, D = r.D, E = r.E, F = r.F,
                H = r.H, L = r.L, R = r.R, S = r.S, T = r.T, T1 = r.T1, T2 = r.T2,
                HoleDia = r.HoleDia,
                MaxHeightMm = r.MaxHeightMm,
                MaxSpanMm = r.MaxSpanMm,
                AllowLoadW = r.AllowLoadW,
                AllowLoadP = r.AllowLoadP,
                AllowLoadF = r.AllowLoadF,
                WeightKg = r.WeightKg,
                Remarks = r.Remarks
            };
        }
    }
}
