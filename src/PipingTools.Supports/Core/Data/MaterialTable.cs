using System;
using System.Collections.Generic;

namespace VfrPipeSupport.Core.Data
{
    public class MaterialCodeInfo
    {
        public string Code { get; set; }
        public string PipeMaterial { get; set; }
        public string SupportPadMaterial { get; set; }
        public string TempRange { get; set; }

        public MaterialCodeInfo(string code, string pipeMat, string padMat, string tempRange)
        {
            Code = code;
            PipeMaterial = pipeMat;
            SupportPadMaterial = padMat;
            TempRange = tempRange;
        }

        public override string ToString()
        {
            return Code + " - " + PipeMaterial + " (" + TempRange + ")";
        }
    }

    /// <summary>
    /// Exact Material Table from Page 4 & individual sheets of P0206-000000-VFR-DRW-PD-001.
    /// </summary>
    public static class MaterialTable
    {
        private static readonly List<MaterialCodeInfo> _materials = new List<MaterialCodeInfo>
        {
            new MaterialCodeInfo("K", "API 5L GR.B, A106 GR.B (Carbon Steel)", "A283 GR.C OR EQ.", "-29C ~ 350C"),
            new MaterialCodeInfo("Y", "A335 P11 (Alloy Steel)",                "A387 GR.11 OR EQ.", "-29C ~ 555C"),
            new MaterialCodeInfo("W", "A335 P22 (Alloy Steel)",                "A387 GR.22 OR EQ.", "-29C ~ 595C"),
            new MaterialCodeInfo("X", "A312 TP304 / TP316 (Stainless Steel)",  "A240-304 OR EQ.",   "-198C ~ 530C"),
            new MaterialCodeInfo("Z", "A312 TP321 (Stainless Steel)",          "A240-321 OR EQ.",   "-254C ~ 530C"),
            new MaterialCodeInfo("L", "A333 GR.6 (Low Temp CS)",               "A516 GR.60 OR EQ.", "-45C ~ 350C"),
            new MaterialCodeInfo("N", "A333 GR.3 (Low Temp CS)",               "A203 GR.D OR EQ.",  "-100C ~ 350C"),
            new MaterialCodeInfo("O", "ASTM B444 GR.1 (Alloy)",                "ASTM B444 GR.1",    "Special Alloy")
        };

        public static IList<MaterialCodeInfo> All
        {
            get { return _materials; }
        }

        public static MaterialCodeInfo Get(string code)
        {
            if (string.IsNullOrEmpty(code)) return _materials[0];
            foreach (var m in _materials)
            {
                if (string.Equals(m.Code, code.Trim(), StringComparison.OrdinalIgnoreCase))
                    return m;
            }
            return _materials[0];
        }

        /// <summary>
        /// Auto-detects material code from PDMS/E3D PSPEC or pipe name string.
        /// </summary>
        public static string GuessFromPipeSpec(string pipeSpec)
        {
            if (string.IsNullOrEmpty(pipeSpec)) return "K";
            string s = pipeSpec.ToUpperInvariant();
            if (s.Contains("321")) return "Z";
            if (s.Contains("304") || s.Contains("316") || s.Contains("SS") || s.Contains("STAIN")) return "X";
            if (s.Contains("P22") || s.Contains("A335P22")) return "W";
            if (s.Contains("P11") || s.Contains("A335P11")) return "Y";
            if (s.Contains("GR6") || s.Contains("A333-6") || s.Contains("LTCS") || s.Contains("LOWTEMP")) return "L";
            if (s.Contains("GR3") || s.Contains("A333-3")) return "N";
            if (s.Contains("B444") || s.Contains("INCONEL")) return "O";
            return "K";
        }
    }
}
