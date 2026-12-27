using PipingIso.Core;

// PipingIso.Cli <pcf file | folder> <outDir> [--north 0|90|180|270] [--sheet A4|A3|A2]
//               [--symbols symbols.json] [--project NAME] [--dwg] [--dump-symbols file.json]
if (args.Length >= 2 && args[0] == "--skey-chart")
{
    File.WriteAllBytes(args[1], PdfExporter.Write(SymbolChart.Build(SkeyCatalog.Default(), SymbolDb.Default())));
    Console.WriteLine("SKEY chart written: " + args[1]);
    return 0;
}
if (args.Length >= 2 && args[0] == "--dump-symbols") { File.WriteAllText(args[1], SymbolDefaults.Json); return 0; }
if (args.Length < 2)
{
    Console.WriteLine("usage: PipingIso.Cli <pcf|folder> <outDir> [--north N] [--sheet A3] [--symbols file] [--project P] [--dwg]");
    return 1;
}

string input = args[0], outDir = args[1];
string sheet = "A3", symFile = null, project = null; int north = 0; bool dwg = false; double minPerM = 20; string dim = "both"; int forceSheets = 0; double maxItems = 17; bool autoFlanges = true; string bomStyle = "spec"; string flangeRating = FlangeTool.Asme150;
for (int i = 2; i < args.Length; i++)
    switch (args[i])
    {
        case "--north": north = int.Parse(args[++i]); break;
        case "--sheet": sheet = args[++i]; break;
        case "--symbols": symFile = args[++i]; break;
        case "--project": project = args[++i]; break;
        case "--dwg": dwg = true; break;
        case "--dim": dim = args[++i]; break;
        case "--auto-flanges": autoFlanges = true; break;
        case "--no-auto-flanges": autoFlanges = false; break;
        case "--flange-rating": flangeRating = args[++i].ToUpperInvariant().Contains("PN") ? FlangeTool.Pn16 : FlangeTool.Asme150; break;
        case "--bom": bomStyle = args[++i]; break;
        case "--sheets": forceSheets = int.Parse(args[++i]); break;
        case "--max-items": maxItems = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
        case "--min-per-m": minPerM = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
    }

var opt = IsoOptions.ForSheet(sheet);
opt.NorthRotation = north;
opt.DimMode = dim;
opt.BomStyle = bomStyle;
var prep = new ProjectSettings { AutoFlanges = autoFlanges, FlangeRating = flangeRating };
opt.FlangeRating = prep.FlangeRating; opt.GasketDescription = prep.GasketDescEff(); opt.BoltDescription = prep.BoltDescEff();
opt.ForceSheets = forceSheets;
opt.MinScale = minPerM / 1000.0; opt.MaxComplexity = maxItems;
if (project != null) opt.Project = project;
if (symFile == null)
{
    string beside = Path.Combine(AppContext.BaseDirectory, "symbols.json");     // کنار exe
    if (File.Exists(beside)) symFile = beside;
}
if (symFile != null) { opt.Symbols = SymbolDb.Load(symFile); Console.WriteLine($"symbols: {symFile}"); }

var files = Directory.Exists(input) ? Directory.GetFiles(input, "*.pcf") : new[] { input };
Directory.CreateDirectory(outDir);
string oda = dwg ? DwgConverter.FindOda() : null;
if (dwg && oda == null) Console.WriteLine("  ! ODA File Converter پیدا نشد؛ فقط DXF ساخته می‌شود");

foreach (var f in files)
{
    var res = PcfParser.ParseFile(f);
    foreach (var w in res.Warnings) Console.WriteLine($"  ! {w}");
    foreach (var line in res.Lines)
    {
        var prepared = prep.Prepare(line);
        foreach (var n in prepared.Notes) Console.WriteLine($"  ! {n}");
        opt.Warnings.Clear();
        var sheets = IsoLayout.BuildSheets(prepared, opt);
        foreach (var w in opt.Warnings) Console.WriteLine($"  ! {w}");
        string b = Path.Combine(outDir, line.Reference);
        for (int i = 0; i < sheets.Count; i++)
        {
            string nm = b + (sheets.Count > 1 ? $"_S{i + 1}" : "");
            File.WriteAllText(nm + ".dxf", DxfWriter.Write(sheets[i]), TextEncodings.Dxf);
            if (oda != null && !DwgConverter.TryConvert(oda, nm + ".dxf", out var msg)) Console.WriteLine($"  ! {msg}");
        }
        File.WriteAllBytes(b + ".pdf", PdfExporter.Write(sheets));
        Console.WriteLine($"{line.Reference}: {line.Items.Count} items, {sheets.Count} sheet(s) -> {b}.pdf / .dxf");
    }
}
return 0;
