using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.Win32;

namespace VfrEngineeringSuite.Setup
{
    public class InstallOptions
    {
        public bool InstallPdmsSupport { get; set; }
        public bool InstallPdmsPipingPlan { get; set; }
        public string PdmsDir { get; set; }

        public bool InstallE3dSupport { get; set; }
        public string E3dDir { get; set; }

        public bool InstallRevit2024 { get; set; }
        public bool InstallRevit2025 { get; set; }
        public bool InstallRevit2026 { get; set; }
        public bool InstallRevit2027 { get; set; }
        public bool RevitAllUsers { get; set; }
    }

    public class DetectedEnvironment
    {
        public string PdmsDir { get; set; }
        public string E3dDir { get; set; }
        public bool HasRevit2024 { get; set; }
        public bool HasRevit2025 { get; set; }
        public bool HasRevit2026 { get; set; }
        public bool HasRevit2027 { get; set; }
    }

    /// <summary>
    /// Self-contained single-file installation & uninstallation engine for Piping Tools Suite:
    /// - Autodesk Revit 2024 (.NET 4.8 x64) & Revit 2025–2027 (.NET 8.0 x64) Unified "Piping Tools" Ribbon Tab
    /// - AVEVA PDMS 12.1 SP4 (119 Standard Pipe Supports + Piping Plan Generator)
    /// - AVEVA E3D 2.10 / 3.1 (119 Standard Pipe Supports)
    /// </summary>
    public static class InstallerEngine
    {
        public static DetectedEnvironment Detect()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return new DetectedEnvironment
            {
                PdmsDir = DetectAvevaDir(new[] { "PDMS12.1.SP4", "PDMS12.1", "PDMS12.0" }, "PMLNet.dll"),
                E3dDir = DetectAvevaDir(new[] { "E3D3.1", "E3D2.10", "E3D2.1", "Everything3D2.10", "Everything3D3.1" }, "PMLNet.dll"),
                HasRevit2024 = Directory.Exists(@"C:\Program Files\Autodesk\Revit 2024") || Directory.Exists(Path.Combine(appData, @"Autodesk\Revit\Addins\2024")),
                HasRevit2025 = Directory.Exists(@"C:\Program Files\Autodesk\Revit 2025") || Directory.Exists(Path.Combine(appData, @"Autodesk\Revit\Addins\2025")),
                HasRevit2026 = Directory.Exists(@"C:\Program Files\Autodesk\Revit 2026") || Directory.Exists(Path.Combine(appData, @"Autodesk\Revit\Addins\2026")),
                HasRevit2027 = Directory.Exists(@"C:\Program Files\Autodesk\Revit 2027") || Directory.Exists(Path.Combine(appData, @"Autodesk\Revit\Addins\2027"))
            };
        }

        private static string DetectAvevaDir(string[] folderHints, string markerFile)
        {
            foreach (string envVar in new[] { "PDMSEXE", "AVEVA_DESIGN_EXE", "PMLLIB" })
            {
                string val = Environment.GetEnvironmentVariable(envVar);
                if (string.IsNullOrEmpty(val)) continue;
                string dir = val.Trim().TrimEnd('\\');
                if (dir.EndsWith("\\PMLLIB", StringComparison.OrdinalIgnoreCase))
                    dir = Path.GetDirectoryName(dir);
                if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, markerFile)))
                    return dir;
            }

            foreach (string drive in new[] { @"D:\", @"C:\", @"E:\" })
            {
                if (!Directory.Exists(drive)) continue;
                foreach (string sub in new[] { @"AVEVA\Plant", @"AVEVA", @"Program Files (x86)\AVEVA\Plant", @"Program Files\AVEVA\Plant" })
                {
                    string baseDir = Path.Combine(drive, sub);
                    if (!Directory.Exists(baseDir)) continue;
                    foreach (string hint in folderHints)
                    {
                        string cand = Path.Combine(baseDir, hint);
                        if (File.Exists(Path.Combine(cand, markerFile)))
                            return cand;
                    }
                    try
                    {
                        foreach (string d in Directory.GetDirectories(baseDir))
                        {
                            string name = Path.GetFileName(d).ToUpperInvariant();
                            bool match = (folderHints[0].StartsWith("PDMS") && name.Contains("PDMS")) ||
                                         (folderHints[0].StartsWith("E3D") && (name.Contains("E3D") || name.Contains("EVERYTHING3D")));
                            if (match && File.Exists(Path.Combine(d, markerFile)))
                                return d;
                        }
                    }
                    catch { }
                }
            }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\AVEVA"))
                {
                    if (key != null)
                    {
                        foreach (string sub in key.GetSubKeyNames())
                        {
                            using (var sk = key.OpenSubKey(sub))
                            {
                                string p = sk != null ? (sk.GetValue("InstallDir") as string) : null;
                                if (!string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, markerFile)))
                                    return p;
                            }
                        }
                    }
                }
            }
            catch { }

            return "";
        }

        public static List<string> FindRunningHostProcesses(InstallOptions opt)
        {
            var running = new List<string>();
            if (opt.InstallPdmsSupport || opt.InstallPdmsPipingPlan || opt.InstallE3dSupport)
            {
                foreach (string proc in new[] { "des", "dra", "mon", "Design", "Draw" })
                {
                    if (Process.GetProcessesByName(proc).Length > 0 && !running.Contains("AVEVA PDMS/E3D (" + proc + ".exe)"))
                        running.Add("AVEVA PDMS/E3D (" + proc + ".exe)");
                }
            }
            if (opt.InstallRevit2024 || opt.InstallRevit2025 || opt.InstallRevit2026 || opt.InstallRevit2027)
            {
                if (Process.GetProcessesByName("Revit").Length > 0)
                    running.Add("Autodesk Revit (Revit.exe)");
            }
            return running;
        }

        public static bool Install(InstallOptions opt, Action<string> log)
        {
            bool allOk = true;

            // 1. AVEVA PDMS 12.1 SP4
            if (opt.InstallPdmsSupport || opt.InstallPdmsPipingPlan)
            {
                if (string.IsNullOrEmpty(opt.PdmsDir) || !Directory.Exists(opt.PdmsDir))
                {
                    log("ERROR: PDMS installation folder does not exist: " + opt.PdmsDir);
                    return false;
                }

                string pmlLib = Path.Combine(opt.PdmsDir, "PMLLIB");
                string desFuncDir = Path.Combine(pmlLib, @"design\functions");
                string comFuncDir = Path.Combine(pmlLib, @"common\functions");
                string iconDir = Path.Combine(pmlLib, @"icons\actions");
                EnsureDir(desFuncDir);
                EnsureDir(comFuncDir);
                EnsureDir(iconDir);

                if (opt.InstallPdmsSupport)
                {
                    log("--- Installing Standard Pipe Support Generator (119 Types) for AVEVA PDMS ---");
                    ExtractResource("VfrPipeSupport.Pdms.dll", Path.Combine(opt.PdmsDir, "VfrPipeSupport.Pdms.dll"), log);
                    ExtractResource("SupportConfig.json", Path.Combine(opt.PdmsDir, "SupportConfig.json"), log);
                    ExtractResource("vfrsupport.pmlfnc", Path.Combine(desFuncDir, "vfrsupport.pmlfnc"), log);
                    ExtractResource("vfrsupport_pdms.pmlfnc", Path.Combine(desFuncDir, "vfrsupport_pdms.pmlfnc"), log);
                    ExtractResource("vfrsupportpickcb.pmlfnc", Path.Combine(desFuncDir, "vfrsupportpickcb.pmlfnc"), log);
                    ExtractResource("vfrsupport16.png", Path.Combine(iconDir, "vfrsupport16.png"), log);

                    string vfrIfcPml =
                        "-- AVEVA PDMS 12.1 SP4 3D Piping BIM IFC Exporter Launcher\r\n" +
                        "define function !!vfrifc()\r\n" +
                        "  import 'VfrPipeSupport.Pdms'\r\n" +
                        "  handle (1000,0)\r\n" +
                        "  endhandle\r\n" +
                        "  using namespace 'VfrPipeSupport.Aveva'\r\n" +
                        "  !app = object SupportAppLauncher()\r\n" +
                        "  !app.ShowIfcExporter()\r\n" +
                        "endfunction\r\n";
                    File.WriteAllText(Path.Combine(desFuncDir, "vfrifc.pmlfnc"), vfrIfcPml, Encoding.ASCII);
                    log("Installed PDMS Piping IFC Exporter PML function: " + Path.Combine(desFuncDir, "vfrifc.pmlfnc"));

                    string vfrTagPdmsPml =
                        "-- AVEVA PDMS 12.1 SP4 DRAFT Smart Auto-Tagger (Pipes, Equipment & Valves)\r\n" +
                        "define function !!vfrtag()\r\n" +
                        "  import 'VfrPipeSupport.Pdms'\r\n" +
                        "  handle (1000,0)\r\n" +
                        "  endhandle\r\n" +
                        "  using namespace 'VfrPipeSupport.Aveva'\r\n" +
                        "  !app = object DraftTagAppLauncher()\r\n" +
                        "  !app.ShowForm()\r\n" +
                        "endfunction\r\n";
                    File.WriteAllText(Path.Combine(comFuncDir, "vfrtag.pmlfnc"), vfrTagPdmsPml, Encoding.ASCII);
                    log("Installed PDMS DRAFT Smart Auto-Tagger PML function: " + Path.Combine(comFuncDir, "vfrtag.pmlfnc"));

                    RegisterInPmlIndex(pmlLib, new Dictionary<string, string>
                    {
                        { "vfrsupport.pmlfnc", "/design/functions/" },
                        { "vfrsupport_pdms.pmlfnc", "/design/functions/" },
                        { "vfrsupportpickcb.pmlfnc", "/design/functions/" },
                        { "vfrifc.pmlfnc", "/design/functions/" },
                        { "vfrtag.pmlfnc", "/common/functions/" },
                        { "vfrsupport16.png", "/icons/actions/" }
                    }, log);

                    PatchPdmsDesignFormForSupport(opt.PdmsDir, Path.Combine(iconDir, "vfrsupport16.png"), log);
                    PatchDraftFormForAutoTagger(opt.PdmsDir, Path.Combine(iconDir, "vfrsupport16.png"), log);
                }

                if (opt.InstallPdmsPipingPlan)
                {
                    log("--- Installing Piping Plan Deliverable Generator for AVEVA PDMS ---");
                    ExtractResource("PdmsPipingPlan.Pdms.dll", Path.Combine(opt.PdmsDir, "PdmsPipingPlan.Pdms.dll"), log);
                    ExtractResource("pipingplan.pmlfnc", Path.Combine(comFuncDir, "pipingplan.pmlfnc"), log);
                    ExtractResource("pipingplan16.png", Path.Combine(iconDir, "pipingplan16.png"), log);

                    RegisterInPmlIndex(pmlLib, new Dictionary<string, string>
                    {
                        { "pipingplan.pmlfnc", "/common/functions/" },
                        { "pipingplan16.png", "/icons/actions/" }
                    }, log);

                    string ppIconPath = Path.Combine(iconDir, "pipingplan16.png");
                    PatchPdmsDesignFormForPipingPlan(opt.PdmsDir, ppIconPath, log);
                    PatchPdmsDraftFormForPipingPlan(opt.PdmsDir, ppIconPath, log);
                }
            }

            // 2. AVEVA E3D
            if (opt.InstallE3dSupport)
            {
                if (string.IsNullOrEmpty(opt.E3dDir) || !Directory.Exists(opt.E3dDir))
                {
                    log("WARNING: E3D folder not found — skipping E3D: " + opt.E3dDir);
                }
                else
                {
                    log("--- Installing Standard Pipe Support Studio & E3D DRAW Auto-Tagger for AVEVA E3D ---");
                    ExtractResource("VfrPipeSupport.E3d.dll", Path.Combine(opt.E3dDir, "VfrPipeSupport.E3d.dll"), log);
                    ExtractResource("SupportConfig.json", Path.Combine(opt.E3dDir, "SupportConfig.json"), log);
                    string e3dPmlLib = Path.Combine(opt.E3dDir, "PMLLIB");
                    string e3dDesPml = Path.Combine(e3dPmlLib, @"design\functions");
                    string e3dComPml = Path.Combine(e3dPmlLib, @"common\functions");
                    string e3dIconDir = Path.Combine(e3dPmlLib, @"icons\actions");
                    EnsureDir(e3dDesPml);
                    EnsureDir(e3dComPml);
                    EnsureDir(e3dIconDir);

                    ExtractResource("vfrsupporte3d.pmlfnc", Path.Combine(e3dDesPml, "vfrsupporte3d.pmlfnc"), log);
                    ExtractResource("vfrsupport16.png", Path.Combine(e3dIconDir, "vfrsupport16.png"), log);

                    string vfrTagE3dPml =
                        "-- AVEVA E3D DRAW Smart Auto-Tagger (Pipes, Equipment & Valves)\r\n" +
                        "define function !!vfrtag()\r\n" +
                        "  import 'VfrPipeSupport.E3d'\r\n" +
                        "  handle (1000,0)\r\n" +
                        "  endhandle\r\n" +
                        "  using namespace 'VfrPipeSupport.Aveva'\r\n" +
                        "  !app = object DraftTagAppLauncher()\r\n" +
                        "  !app.ShowForm()\r\n" +
                        "endfunction\r\n";
                    File.WriteAllText(Path.Combine(e3dComPml, "vfrtag.pmlfnc"), vfrTagE3dPml, Encoding.ASCII);
                    log("Installed E3D DRAW Smart Auto-Tagger PML function (call !!vfrtag()): " + Path.Combine(e3dComPml, "vfrtag.pmlfnc"));

                    RegisterInPmlIndex(e3dPmlLib, new Dictionary<string, string>
                    {
                        { "vfrsupporte3d.pmlfnc", "/design/functions/" },
                        { "vfrtag.pmlfnc", "/common/functions/" },
                        { "vfrsupport16.png", "/icons/actions/" }
                    }, log);

                    PatchDraftFormForAutoTagger(opt.E3dDir, Path.Combine(e3dIconDir, "vfrsupport16.png"), log);
                }
            }

            // 3. Autodesk Revit 2024–2027 (Unified "Piping Tools" Ribbon Tab)
            string revitBaseDir = opt.RevitAllUsers
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PipingToolsSuite")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingToolsSuite");

            string revitAddinRoot = opt.RevitAllUsers
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Autodesk\Revit\Addins")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Autodesk\Revit\Addins");

            if (opt.InstallRevit2024)
            {
                log("--- Installing Unified Piping Tools Suite for Autodesk Revit 2024 (.NET 4.8) ---");
                InstallRevitYear("2024", false, "9B4F6C21-2024-4A8E-9C11-55A8E0143099", revitBaseDir, revitAddinRoot, log);
            }
            if (opt.InstallRevit2025)
            {
                log("--- Installing Unified Piping Tools Suite for Autodesk Revit 2025 (.NET 8.0) ---");
                InstallRevitYear("2025", true, "9B4F6C21-2025-4A8E-9C11-55A8E0143099", revitBaseDir, revitAddinRoot, log);
            }
            if (opt.InstallRevit2026)
            {
                log("--- Installing Unified Piping Tools Suite for Autodesk Revit 2026 (.NET 8.0) ---");
                InstallRevitYear("2026", true, "9B4F6C21-2026-4A8E-9C11-55A8E0143099", revitBaseDir, revitAddinRoot, log);
            }
            if (opt.InstallRevit2027)
            {
                log("--- Installing Unified Piping Tools Suite for Autodesk Revit 2027 (.NET 8.0) ---");
                InstallRevitYear("2027", true, "9B4F6C21-2027-4A8E-9C11-55A8E0143099", revitBaseDir, revitAddinRoot, log);
            }

            log("=== PIPING TOOLS SUITE INSTALLATION COMPLETED SUCCESSFULLY! ===");
            return allOk;
        }

        public static void Uninstall(InstallOptions opt, Action<string> log)
        {
            log("=== Starting Clean Uninstallation ===");

            if (!string.IsNullOrEmpty(opt.PdmsDir) && Directory.Exists(opt.PdmsDir))
            {
                string pmlLib = Path.Combine(opt.PdmsDir, "PMLLIB");
                RestoreBackup(Path.Combine(pmlLib, @"design\forms\appdesmain.pmlfrm"), log);
                RestoreBackup(Path.Combine(pmlLib, @"draft\forms\appdramain.pmlfrm"), log);

                DeleteFileSafe(Path.Combine(opt.PdmsDir, "VfrPipeSupport.Pdms.dll"), log);
                DeleteFileSafe(Path.Combine(opt.PdmsDir, "PdmsPipingPlan.Pdms.dll"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"design\functions\vfrsupport.pmlfnc"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"design\functions\vfrsupport_pdms.pmlfnc"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"design\functions\vfrsupportpickcb.pmlfnc"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"design\functions\vfrifc.pmlfnc"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"common\functions\vfrtag.pmlfnc"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"common\functions\pipingplan.pmlfnc"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"icons\actions\vfrsupport16.png"), log);
                DeleteFileSafe(Path.Combine(pmlLib, @"icons\actions\pipingplan16.png"), log);
            }

            foreach (string addinRoot in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Autodesk\Revit\Addins"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Autodesk\Revit\Addins")
            })
            {
                foreach (string yr in new[] { "2024", "2025", "2026", "2027" })
                {
                    DeleteFileSafe(Path.Combine(addinRoot, yr + @"\PipingTools.addin"), log);
                    DeleteFileSafe(Path.Combine(addinRoot, yr + @"\VfrPipeSupport.addin"), log);
                    DeleteFileSafe(Path.Combine(addinRoot, yr + @"\PipingIso.addin"), log);
                }
            }

            foreach (string suiteDir in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PipingToolsSuite"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingToolsSuite")
            })
            {
                try
                {
                    if (Directory.Exists(suiteDir))
                    {
                        Directory.Delete(suiteDir, true);
                        log("Removed folder: " + suiteDir);
                    }
                }
                catch (Exception ex) { log("Warning removing " + suiteDir + ": " + ex.Message); }
            }

            log("=== UNINSTALLATION COMPLETED! ===");
        }

        private static void InstallRevitYear(string year, bool isNet8, string addinGuid,
            string revitBaseDir, string revitAddinRoot, Action<string> log)
        {
            string targetDir = Path.Combine(revitBaseDir, "Revit" + year);
            EnsureDir(targetDir);

            string pfx = isNet8 ? "Net8_" : "Net48_";
            string revitDllDst = Path.Combine(targetDir, "PipingTools.Revit.dll");
            ExtractResource(pfx + "PipingTools.Revit.dll", revitDllDst, log);
            ExtractResource(pfx + "PipingTools.Core.dll", Path.Combine(targetDir, "PipingTools.Core.dll"), log);
            if (isNet8)
            {
                ExtractResource("Net8_PipingTools.Revit.deps.json", Path.Combine(targetDir, "PipingTools.Revit.deps.json"), log);
            }
            ExtractResource("SupportConfig.json", Path.Combine(targetDir, "SupportConfig.json"), log);
            ExtractResource("symbols.json", Path.Combine(targetDir, "symbols.json"), log);

            // Clean up any legacy separate VfrPipeSupport.addin or PipingIso.addin in both User & ProgramData folders so no duplicate tabs load
            foreach (string root in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Autodesk\Revit\Addins"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Autodesk\Revit\Addins")
            })
            {
                DeleteFileSafe(Path.Combine(root, year + @"\VfrPipeSupport.addin"), log);
                DeleteFileSafe(Path.Combine(root, year + @"\PipingIso.addin"), log);
                if (!string.Equals(root, revitAddinRoot, StringComparison.OrdinalIgnoreCase))
                    DeleteFileSafe(Path.Combine(root, year + @"\PipingTools.addin"), log);
            }

            string addinDir = Path.Combine(revitAddinRoot, year);
            EnsureDir(addinDir);
            string addinPath = Path.Combine(addinDir, "PipingTools.addin");

            string xml =
                "<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"no\"?>\r\n" +
                "<RevitAddIns>\r\n" +
                "  <AddIn Type=\"Application\">\r\n" +
                "    <Name>Piping Tools Suite (ISO, Pipe &amp; Duct Hydraulics/Stress, 119 Standard Supports)</Name>\r\n" +
                "    <Assembly>" + revitDllDst + "</Assembly>\r\n" +
                "    <AddInId>" + addinGuid + "</AddInId>\r\n" +
                "    <FullClassName>PipingIso.Revit.App</FullClassName>\r\n" +
                "    <VendorId>VFR</VendorId>\r\n" +
                "    <VendorDescription>Piping Tools Engineering Suite — Isometric, Pipe/Duct Hydraulics &amp; 3D Stress, 119 Standard Supports</VendorDescription>\r\n" +
                "  </AddIn>\r\n" +
                "</RevitAddIns>\r\n";

            File.WriteAllText(addinPath, xml, Encoding.UTF8);
            log("Created Revit " + year + " unified manifest: " + addinPath);
        }

        private static void RegisterInPmlIndex(string pmlLib, Dictionary<string, string> fileToSection, Action<string> log)
        {
            string idxPath = Path.Combine(pmlLib, "pml.index");
            if (!File.Exists(idxPath))
            {
                log("Note: pml.index not found at " + idxPath + " (run 'pml rehash all' inside PDMS once).");
                return;
            }
            var lines = new List<string>();
            foreach (string raw in File.ReadAllLines(idxPath))
            {
                if ((raw.StartsWith("pipingplan", StringComparison.OrdinalIgnoreCase) ||
                     raw.StartsWith("vfrsupport", StringComparison.OrdinalIgnoreCase)) && raw.Contains("\\"))
                    continue;
                lines.Add(raw);
            }

            bool changed = false;
            foreach (var kv in fileToSection)
            {
                string fileName = kv.Key;
                string section = kv.Value;
                int secIdx = -1;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (string.Equals(lines[i].Trim(), section, StringComparison.OrdinalIgnoreCase))
                    {
                        secIdx = i;
                        break;
                    }
                }
                if (secIdx < 0)
                {
                    lines.Add(section);
                    lines.Add(fileName);
                    changed = true;
                }
                else
                {
                    bool exists = false;
                    for (int j = secIdx + 1; j < lines.Count; j++)
                    {
                        if (lines[j].StartsWith("/")) break;
                        if (string.Equals(lines[j].Trim(), fileName, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        lines.Insert(secIdx + 1, fileName);
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                File.WriteAllLines(idxPath, lines.ToArray(), Encoding.ASCII);
                log("Updated PMLLIB\\pml.index cleanly under exact /section/ headers.");
            }
        }

        private static void PatchPdmsDesignFormForSupport(string pdmsDir, string iconPath, Action<string> log)
        {
            string formPath = Path.Combine(pdmsDir, @"PMLLIB\design\forms\appdesmain.pmlfrm");
            if (!File.Exists(formPath)) { log("Note: appdesmain.pmlfrm not found — skip toolbar patch."); return; }
            EnsureBackup(formPath, log);

            string txt = File.ReadAllText(formPath);
            bool changed = false;

            if (!txt.Contains("mtbVfrSupport"))
            {
                string anchor = "button .sysCla toggle 'Auto Clash'";
                int idx = txt.IndexOf(anchor, StringComparison.Ordinal);
                if (idx > 0)
                {
                    int eol = txt.IndexOf('\n', idx);
                    string ins =
                        "\r\n    -- VFR Standard Pipe Support Generator\r\n" +
                        "    !vfrPix = !!pml.getPathName('vfrsupport' & !iconSize & '.png')\r\n" +
                        "    handle any\r\n" +
                        "      !vfrPix = '" + iconPath + "'\r\n" +
                        "    endhandle\r\n" +
                        "    button .mtbVfrSupport 'VFR Pipe Support' tooltip 'Standard Pipe Support Generator (119 Types, P0206)' pixmap \"$!<vfrPix>\" width $!iconSize height $!iconSize callback |call !!vfrsupport()|\r\n";
                    txt = txt.Insert(eol + 1, ins);
                    changed = true;
                }
            }

            if (!txt.Contains("vfrPipeSupportDes"))
            {
                string target = "  !menu.add('MENU', 'Modules', 'modules', 'modules')";
                if (txt.Contains(target))
                {
                    txt = txt.Replace(target,
                        "  !menu.add('CALLBACK', 'Pipe Support Generator (119 Types)...', 'call !!vfrsupport()', 'vfrPipeSupportDes')\r\n" +
                        "  !menu.add('CALLBACK', 'Piping 3D IFC & NWD Exporter...', 'call !!vfrifc()', 'vfrPipingIfcDes')\r\n" +
                        "  !menu.add('SEPARATOR')\r\n" + target);
                    changed = true;
                }
            }

            if (!txt.Contains("vfrPipeSupportUtil"))
            {
                string target = "  !menu.add('CALLBACK', |Standard Model Library...|, |SHOW !!stdlibrarymgr| ,'stdlibrarymgr')";
                if (txt.Contains(target))
                {
                    txt = txt.Replace(target,
                        target + "\r\n  !menu.add('SEPARATOR')\r\n  !menu.add('CALLBACK', 'Pipe Support Generator (119 Types)...', 'call !!vfrsupport()', 'vfrPipeSupportUtil')\r\n  !menu.add('CALLBACK', 'Piping 3D IFC & NWD Exporter...', 'call !!vfrifc()', 'vfrPipingIfcUtil')");
                    changed = true;
                }
            }

            if (changed)
            {
                File.WriteAllText(formPath, txt, Encoding.ASCII);
                log("Patched PDMS DESIGN toolbar & menus for Pipe Support Generator.");
            }
        }

        private static void PatchPdmsDesignFormForPipingPlan(string pdmsDir, string iconPath, Action<string> log)
        {
            string formPath = Path.Combine(pdmsDir, @"PMLLIB\design\forms\appdesmain.pmlfrm");
            if (!File.Exists(formPath)) return;
            EnsureBackup(formPath, log);

            string txt = File.ReadAllText(formPath);
            bool changed = false;

            if (!txt.Contains("mtbPipingPlan"))
            {
                string anchor = txt.Contains("button .mtbVfrSupport") ? "button .mtbVfrSupport" : "button .sysCla toggle 'Auto Clash'";
                int idx = txt.IndexOf(anchor, StringComparison.Ordinal);
                if (idx > 0)
                {
                    int eol = txt.IndexOf('\n', idx);
                    string ins =
                        "\r\n    -- Piping Plan Deliverable Generator\r\n" +
                        "    !ppPix = !!pml.getPathName('pipingplan' & !iconSize & '.png')\r\n" +
                        "    handle any\r\n" +
                        "      !ppPix = '" + iconPath + "'\r\n" +
                        "    endhandle\r\n" +
                        "    button .mtbPipingPlan 'Piping Plan' tooltip 'PDMS Piping Plan Deliverable Generator (DXF / PDF / DRAFT)' pixmap \"$!<ppPix>\" width $!iconSize height $!iconSize callback |call !!pipingplan()|\r\n";
                    txt = txt.Insert(eol + 1, ins);
                    changed = true;
                }
            }

            if (!txt.Contains("pipingPlanDes"))
            {
                string target = "  !menu.add('MENU', 'Modules', 'modules', 'modules')";
                if (txt.Contains(target))
                {
                    txt = txt.Replace(target,
                        "  !menu.add('CALLBACK', 'Piping Plan Generator (DXF/PDF/DRAFT)...', 'call !!pipingplan()', 'pipingPlanDes')\r\n  !menu.add('SEPARATOR')\r\n" + target);
                    changed = true;
                }
            }

            if (!txt.Contains("pipingPlanUtil"))
            {
                string target = "  !menu.add('CALLBACK', |Standard Model Library...|, |SHOW !!stdlibrarymgr| ,'stdlibrarymgr')";
                if (txt.Contains(target))
                {
                    txt = txt.Replace(target,
                        target + "\r\n  !menu.add('SEPARATOR')\r\n  !menu.add('CALLBACK', 'Piping Plan Generator (DXF/PDF/DRAFT)...', 'call !!pipingplan()', 'pipingPlanUtil')");
                    changed = true;
                }
            }

            if (changed)
            {
                File.WriteAllText(formPath, txt, Encoding.ASCII);
                log("Patched PDMS DESIGN toolbar & menus for Piping Plan Generator.");
            }
        }

        private static void PatchPdmsDraftFormForPipingPlan(string pdmsDir, string iconPath, Action<string> log)
        {
            string formPath = Path.Combine(pdmsDir, @"PMLLIB\draft\forms\appdramain.pmlfrm");
            if (!File.Exists(formPath)) return;
            EnsureBackup(formPath, log);

            string txt = File.ReadAllText(formPath);
            bool changed = false;

            if (!txt.Contains("mtbPipingPlan"))
            {
                int idx = txt.IndexOf("button .mtbPrintCe", StringComparison.Ordinal);
                if (idx > 0)
                {
                    int eol = txt.IndexOf('\n', idx);
                    string ins =
                        "\r\n  -- Piping Plan Deliverable Generator\r\n" +
                        "  !ppPix = !!pml.getPathName('pipingplan' & !iconSize & '.png')\r\n" +
                        "  handle any\r\n" +
                        "    !ppPix = '" + iconPath + "'\r\n" +
                        "  endhandle\r\n" +
                        "  button .mtbPipingPlan 'Piping Plan' tooltip 'PDMS Piping Plan Deliverable Generator (DXF / PDF / DRAFT)' pixmap \"$!<ppPix>\" width $!iconSize height $!iconSize callback |call !!pipingplan()|\r\n";
                    txt = txt.Insert(eol + 1, ins);
                    changed = true;
                }
            }

            if (!txt.Contains("pipingPlanDra"))
            {
                string target = "  !menu.add('MENU', 'Modules', 'modules', 'modules')";
                if (txt.Contains(target))
                {
                    txt = txt.Replace(target,
                        "  !menu.add('CALLBACK', 'Piping Plan Generator (DXF/PDF/DRAFT)...', 'call !!pipingplan()', 'pipingPlanDra')\r\n  !menu.add('SEPARATOR')\r\n" + target);
                    changed = true;
                }
            }

            if (changed)
            {
                File.WriteAllText(formPath, txt, Encoding.ASCII);
                log("Patched PDMS DRAFT toolbar & Draft menu for Piping Plan Generator.");
            }
        }

        private static void PatchDraftFormForAutoTagger(string avevaDir, string iconPath, Action<string> log)
        {
            string formPath = Path.Combine(avevaDir, @"PMLLIB\draft\forms\appdramain.pmlfrm");
            if (!File.Exists(formPath)) return;
            EnsureBackup(formPath, log);

            string txt = File.ReadAllText(formPath);
            bool changed = false;

            if (!txt.Contains("mtbVfrDraftTag"))
            {
                string anchor = txt.Contains("button .mtbPipingPlan") ? "button .mtbPipingPlan" : "button .mtbPrintCe";
                int idx = txt.IndexOf(anchor, StringComparison.Ordinal);
                if (idx > 0)
                {
                    int eol = txt.IndexOf('\n', idx);
                    string ins =
                        "\r\n  -- Smart Auto-Tagger (Pipes, Equipment & Valves)\r\n" +
                        "  !vtPix = !!pml.getPathName('vfrsupport' & !iconSize & '.png')\r\n" +
                        "  handle any\r\n" +
                        "    !vtPix = '" + iconPath + "'\r\n" +
                        "  endhandle\r\n" +
                        "  button .mtbVfrDraftTag 'Auto Tag' tooltip 'Smart Auto-Tagger for Pipes, Equipment & Valves (Draft / E3D Draw)' pixmap \"$!<vtPix>\" width $!iconSize height $!iconSize callback |call !!vfrtag()|\r\n";
                    txt = txt.Insert(eol + 1, ins);
                    changed = true;
                }
            }

            if (!txt.Contains("vfrDraftTagDra"))
            {
                string target = "  !menu.add('MENU', 'Modules', 'modules', 'modules')";
                if (txt.Contains(target))
                {
                    txt = txt.Replace(target,
                        "  !menu.add('CALLBACK', 'Smart Auto-Tagger (Pipes, Equipment & Valves)...', 'call !!vfrtag()', 'vfrDraftTagDra')\r\n  !menu.add('SEPARATOR')\r\n" + target);
                    changed = true;
                }
            }

            if (changed)
            {
                File.WriteAllText(formPath, txt, Encoding.ASCII);
                log("Patched DRAFT / E3D DRAW toolbar & menu for Smart Auto-Tagger (call !!vfrtag()).");
            }
        }

        private static void ExtractResource(string logicalName, string dstPath, Action<string> log)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(logicalName))
            {
                if (s == null) throw new InvalidOperationException("Embedded resource missing: " + logicalName);
                EnsureDir(Path.GetDirectoryName(dstPath));
                using (FileStream fs = File.Create(dstPath))
                {
                    byte[] buf = new byte[16384];
                    int read;
                    while ((read = s.Read(buf, 0, buf.Length)) > 0)
                        fs.Write(buf, 0, read);
                }
            }
            log("Installed: " + dstPath);
        }

        private static void EnsureDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
        }

        private static void EnsureBackup(string file, Action<string> log)
        {
            string bak = file + ".orig_bak";
            if (!File.Exists(bak) && File.Exists(file))
            {
                File.Copy(file, bak, false);
                log("Backup created: " + bak);
            }
        }

        private static void RestoreBackup(string file, Action<string> log)
        {
            string bak = file + ".orig_bak";
            if (File.Exists(bak))
            {
                File.Copy(bak, file, true);
                log("Restored original file: " + file);
            }
        }

        private static void DeleteFileSafe(string path, Action<string> log)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    log("Removed: " + path);
                }
            }
            catch (Exception ex) { log("Warning removing " + path + ": " + ex.Message); }
        }
    }
}
