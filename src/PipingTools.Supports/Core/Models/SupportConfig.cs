using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VfrPipeSupport.Core.Models
{
    /// <summary>
    /// Configurable PDMS / E3D catalog mapping (loaded from SupportConfig.json with zero external dependencies).
    /// Allows adapting Page 3 profiles (A3..A25, C10..C30, H10..H30) and ATTA SPREF to any project catalog.
    /// </summary>
    public class SupportConfig
    {
        public string DefaultSiteName { get; set; }
        public string DefaultZoneName { get; set; }
        public string AttaSpref { get; set; }
        public string AttaType { get; set; } // CCCC, CCTA, CCNN
        public string SteelMaterialRef { get; set; }
        public bool UseGensecForE3d { get; set; }
        public bool FallbackBoxWhenSprefMissing { get; set; }
        public bool AlwaysUseExtrudedProfiles { get; set; }
        public Dictionary<string, string> ProfileSprefMap { get; set; }

        public SupportConfig()
        {
            DefaultSiteName = "/SITE-PIPE-SUPPORTS";
            DefaultZoneName = "/ZONE-PIPE-SUPPORTS";
            AttaSpref = "/A150/ATTA-SUPP";
            AttaType = "CCCC";
            SteelMaterialRef = "/A36";
            UseGensecForE3d = false;
            FallbackBoxWhenSprefMissing = true;
            AlwaysUseExtrudedProfiles = false;
            ProfileSprefMap = CreateDefaultProfileMap();
        }

        public static Dictionary<string, string> CreateDefaultProfileMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Angles (Page 3 - JIS / DIN equivalent defaults; editable in SupportConfig.json)
            map["A3"] = "/DIN-SPEC/L30X30X3";
            map["A5"] = "/DIN-SPEC/L50X50X6";
            map["A6"] = "/DIN-SPEC/L65X65X6";
            map["A7"] = "/DIN-SPEC/L75X75X9";
            map["A9"] = "/DIN-SPEC/L90X90X10";
            map["A10"] = "/DIN-SPEC/L100X100X10";
            map["A13"] = "/DIN-SPEC/L130X130X12";
            map["A15"] = "/DIN-SPEC/L150X150X15";
            map["A17"] = "/DIN-SPEC/L175X175X15";
            map["A20"] = "/DIN-SPEC/L200X200X20";
            map["A25"] = "/DIN-SPEC/L250X250X25";

            // Channels (Page 3)
            map["C10"] = "/DIN-SPEC/UNP100";
            map["C12"] = "/DIN-SPEC/UNP120";
            map["C15"] = "/DIN-SPEC/UNP160";
            map["C20"] = "/DIN-SPEC/UNP200";
            map["C25"] = "/DIN-SPEC/UNP250";
            map["C30"] = "/DIN-SPEC/UNP300";

            // H-Beams (Page 3)
            map["H10"] = "/DIN-SPEC/HEA100";
            map["H12"] = "/DIN-SPEC/HEA120";
            map["H15"] = "/DIN-SPEC/HEA160";
            map["H17"] = "/DIN-SPEC/HEA180";
            map["H20"] = "/DIN-SPEC/HEA200";
            map["H25"] = "/DIN-SPEC/HEA240";
            map["H30"] = "/DIN-SPEC/HEA300";
            return map;
        }

        public string ResolveProfileSpref(string symbol)
        {
            if (string.IsNullOrEmpty(symbol)) return ProfileSprefMap["A5"];
            string clean = symbol.Trim().ToUpperInvariant();
            if (ProfileSprefMap.ContainsKey(clean))
                return ProfileSprefMap[clean];
            return "/DIN-SPEC/" + clean;
        }

        public static SupportConfig LoadOrDefault(string filePath)
        {
            var cfg = new SupportConfig();
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return cfg;

            try
            {
                string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                bool inProfiles = false;
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("//") || line.StartsWith("#")) continue;
                    if (line.Contains("\"ProfileSprefMap\"")) { inProfiles = true; continue; }
                    if (inProfiles && line.StartsWith("}")) { inProfiles = false; continue; }

                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;

                    string key = Unquote(line.Substring(0, colon));
                    string val = Unquote(line.Substring(colon + 1).TrimEnd(','));

                    if (inProfiles)
                    {
                        if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(val))
                            cfg.ProfileSprefMap[key] = val;
                    }
                    else
                    {
                        switch (key)
                        {
                            case "DefaultSiteName": cfg.DefaultSiteName = val; break;
                            case "DefaultZoneName": cfg.DefaultZoneName = val; break;
                            case "AttaSpref": cfg.AttaSpref = val; break;
                            case "AttaType": cfg.AttaType = val; break;
                            case "SteelMaterialRef": cfg.SteelMaterialRef = val; break;
                            case "UseGensecForE3d": cfg.UseGensecForE3d = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase); break;
                            case "FallbackBoxWhenSprefMissing": cfg.FallbackBoxWhenSprefMissing = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase); break;
                            case "AlwaysUseExtrudedProfiles": cfg.AlwaysUseExtrudedProfiles = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase); break;
                        }
                    }
                }
            }
            catch
            {
                // Keep defaults on malformed config
            }
            return cfg;
        }

        public void Save(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendFormat("  \"DefaultSiteName\": \"{0}\",\r\n", Escape(DefaultSiteName));
            sb.AppendFormat("  \"DefaultZoneName\": \"{0}\",\r\n", Escape(DefaultZoneName));
            sb.AppendFormat("  \"AttaSpref\": \"{0}\",\r\n", Escape(AttaSpref));
            sb.AppendFormat("  \"AttaType\": \"{0}\",\r\n", Escape(AttaType));
            sb.AppendFormat("  \"SteelMaterialRef\": \"{0}\",\r\n", Escape(SteelMaterialRef));
            sb.AppendFormat("  \"UseGensecForE3d\": {0},\r\n", UseGensecForE3d ? "true" : "false");
            sb.AppendFormat("  \"FallbackBoxWhenSprefMissing\": {0},\r\n", FallbackBoxWhenSprefMissing ? "true" : "false");
            sb.AppendFormat("  \"AlwaysUseExtrudedProfiles\": {0},\r\n", AlwaysUseExtrudedProfiles ? "true" : "false");
            sb.AppendLine("  \"ProfileSprefMap\": {");

            int i = 0;
            int total = ProfileSprefMap.Count;
            foreach (var kv in ProfileSprefMap)
            {
                i++;
                string comma = (i < total) ? "," : "";
                sb.AppendFormat("    \"{0}\": \"{1}\"{2}\r\n", Escape(kv.Key), Escape(kv.Value), comma);
            }
            sb.AppendLine("  }");
            sb.AppendLine("}");

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        private static string Unquote(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
                return s.Substring(1, s.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            return s;
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
