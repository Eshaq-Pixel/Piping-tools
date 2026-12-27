using System.Diagnostics;

namespace PipingIso.Core;

/// DXF -> DWG با ODA File Converter (رایگان از opendesign.com). اگر نصب نباشد DXF کافی است.
public static class DwgConverter
{
    public static string FindOda()
    {
        var env = Environment.GetEnvironmentVariable("ODA_CONVERTER");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramFiles"),
                                     Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
        {
            if (string.IsNullOrEmpty(root)) continue;
            var oda = Path.Combine(root, "ODA");
            if (!Directory.Exists(oda)) continue;
            foreach (var dir in Directory.GetDirectories(oda))
            {
                var exe = Path.Combine(dir, "ODAFileConverter.exe");
                if (File.Exists(exe)) return exe;
            }
        }
        return null;
    }

    public static bool TryConvert(string odaExe, string dxfPath, out string message)
    {
        try
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(dxfPath));
            string name = Path.GetFileName(dxfPath);
            var psi = new ProcessStartInfo(odaExe,
                $"\"{dir}\" \"{dir}\" ACAD2018 DWG 0 1 \"{name}\"")
            { CreateNoWindow = true, UseShellExecute = false };
            using var p = Process.Start(psi);
            if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } message = "ODA timeout"; return false; }
            bool ok = File.Exists(Path.ChangeExtension(dxfPath, ".dwg"));
            message = ok ? "" : $"{name}: تبدیل DWG انجام نشد";
            return ok;
        }
        catch (Exception ex) { message = ex.Message; return false; }
    }
}
