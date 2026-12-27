using System.IO;
using System.Linq;
using System.Text;

namespace PipingIso.Core;

public class RunSummary
{
    public int Pcf, Sheets, Dwg;
    public System.Collections.Generic.List<string> Files = new();
    public System.Collections.Generic.List<string> Warnings = new();
}

public static class IsoRunner
{
    public static string SafeFileName(string name)
    {
        string s = string.IsNullOrWhiteSpace(name) ? "LINE" : name.Trim();
        foreach (char ch in Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_');
        return s.Replace('"', '_').Replace(' ', '_');
    }

    public static RunSummary Run(System.Collections.Generic.IEnumerable<PipeLine> lines, ProjectSettings st, string dir, string fallbackProject,
                                 bool writePcf, bool writeIso)
    {
        var sum = new RunSummary();
        Directory.CreateDirectory(dir);
        var opts = st.ToIsoOptions(fallbackProject);
        string oda = writeIso ? DwgConverter.FindOda() : null;

        foreach (var raw in lines.Where(l => l.Info == null || l.Info.Include))
        {
            var line = st.Prepare(raw);
            sum.Warnings.AddRange(line.Notes);
            if (HasNonAscii(line) && (writePcf || writeIso))
                sum.Warnings.Add($"{line.Reference}: PCF/PDF show non-ASCII text as '?' (DXF keeps it, Windows-1256)");

            string fileBase = SafeFileName(line.Reference);
            if (writePcf)
            {
                string path = Path.Combine(dir, fileBase + ".pcf");
                File.WriteAllText(path, PcfWriter.Write(line, opts.Project), Encoding.ASCII);
                sum.Pcf++; sum.Files.Add(path);
            }
            if (!writeIso) continue;

            opts.Warnings.Clear();
            var sheets = IsoLayout.BuildSheets(line, opts);
            sum.Warnings.AddRange(opts.Warnings);
            string b = Path.Combine(dir, fileBase);
            for (int i = 0; i < sheets.Count; i++)
            {
                string nm = b + (sheets.Count > 1 ? $"_S{i + 1}" : "");
                File.WriteAllText(nm + ".dxf", DxfWriter.Write(sheets[i]), TextEncodings.Dxf);
                sum.Files.Add(nm + ".dxf");
                if (oda != null)
                {
                    if (DwgConverter.TryConvert(oda, nm + ".dxf", out var msg)) sum.Dwg++;
                    else sum.Warnings.Add(msg);
                }
            }
            File.WriteAllBytes(b + ".pdf", PdfExporter.Write(sheets));
            sum.Files.Add(b + ".pdf");
            sum.Sheets += sheets.Count;
        }
        return sum;
    }

    static bool HasNonAscii(PipeLine l) =>
        l.Reference.Any(c => c > 127)
        || l.Items.Any(c => (c.Description ?? "").Any(ch => ch > 127))
        || (l.Info != null && LineInfo.Fields.Any(f => (l.Info.Get(f) ?? "").Any(ch => ch > 127)));
}