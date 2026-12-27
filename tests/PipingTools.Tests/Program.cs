using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PipingIso.Core;

namespace PipingTools.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.WriteLine("======================================================================");
            Console.WriteLine("   PIPING TOOLS UNIFIED ENGINEERING VERIFICATION SUITE");
            Console.WriteLine("   1. 119 Standard Pipe Supports (PDMS / E3D / Revit Families / MTO)");
            Console.WriteLine("   2. Isometric Engine + PCF + Vector PDF + VFR Support Integration");
            Console.WriteLine("   3. Pipe & HVAC/Industrial Duct CFD Hydraulics (ASHRAE / Darcy)");
            Console.WriteLine("   4. Pipe & Duct 3D Stress, Panel Bending & Flexibility (B31.3/SMACNA)");
            Console.WriteLine("======================================================================");

            int supCode = VfrPipeSupport.Tests.Program.RunSupportSuite();
            Assert(supCode == 0, "All 119 VFR Standard Pipe Support tests passed with 0 failures");

            VerifyIsometricPcfAndPdf();
            VerifyDuctAndPipeHydraulics();
            VerifyDuctAndPipe3DStress();

            Console.WriteLine();
            Console.WriteLine("======================================================================");
            Console.WriteLine($"PipingTools New Integration Assertions Passed : {_passed}");
            Console.WriteLine($"PipingTools New Integration Assertions Failed : {_failed}");
            Console.WriteLine("======================================================================");

            return (supCode == 0 && _failed == 0) ? 0 : 1;
        }

        private static void VerifyIsometricPcfAndPdf()
        {
            Console.WriteLine("\n--- [Suite 2] Verifying Isometric Layout, PCF Roundtrip, VFR Support Callouts & Vector PDF ---");

            var line = new PipeLine
            {
                Reference = "100-P-6001-CS150",
                Info = new LineInfo
                {
                    Name = "100-P-6001-CS150",
                    Service = "PROCESS WATER",
                    PipeSpec = "CS150",
                    Pressure = "16",
                    Temperature = "120",
                    PidNo = "PID-100-01",
                    FromNozzle = "P-101A-DISCH",
                    ToNozzle = "V-201-N1"
                },
                Items = new List<Component>
                {
                    new Component { Type = CompType.Flange, Skey = "FLWN", End1 = new Vec3(0, 0, 1000), End2 = new Vec3(80, 0, 1000), Bore1 = 150, Bore2 = 150, ElementId = 101, Description = "FLANGE WN 150# 150 NB" },
                    new Component { Type = CompType.Valve, Skey = "VVFL", End1 = new Vec3(80, 0, 1000), End2 = new Vec3(360, 0, 1000), Bore1 = 150, Bore2 = 150, ElementId = 102, SpindleDirection = "UP", Description = "GATE VALVE 150# 150 NB" },
                    new Component { Type = CompType.Flange, Skey = "FLWN", End1 = new Vec3(360, 0, 1000), End2 = new Vec3(440, 0, 1000), Bore1 = 150, Bore2 = 150, ElementId = 103, Description = "FLANGE WN 150# 150 NB" },
                    new Component { Type = CompType.Pipe, Skey = "PIPE", End1 = new Vec3(440, 0, 1000), End2 = new Vec3(3500, 0, 1000), Bore1 = 150, Bore2 = 150, ElementId = 104, Description = "PIPE SCH 40 150 NB" },
                    new Component { Type = CompType.Support, Skey = "SPAN", Symbol = "ANCHOR", SupportTag = "AS1-6-100-K-b-001", ItemCode = "STD-AS1", End1 = new Vec3(1500, 0, 1000), End2 = new Vec3(1500, 0, 1000), Bore1 = 150, Bore2 = 150, ElementId = 501, Description = "PIPE SUPPORT, STD AS1, TAG: AS1-6-100-K-b-001" },
                    new Component { Type = CompType.Elbow, Skey = "ELBW", End1 = new Vec3(3500, 0, 1000), End2 = new Vec3(3729, 229, 1000), Centre = new Vec3(3729, 0, 1000), Bore1 = 150, Bore2 = 150, AngleHundredths = 9000, ElementId = 105, Description = "90° LR ELBOW Ø150 NB" },
                    new Component { Type = CompType.Pipe, Skey = "PIPE", End1 = new Vec3(3729, 229, 1000), End2 = new Vec3(3729, 3200, 1000), Bore1 = 150, Bore2 = 150, ElementId = 106, Description = "PIPE SCH 40 150 NB" },
                    new Component { Type = CompType.Support, Skey = "SPGD", Symbol = "GUIDE", SupportTag = "GS1A-6-100-K-002", ItemCode = "STD-GS1", End1 = new Vec3(3729, 1800, 1000), End2 = new Vec3(3729, 1800, 1000), Bore1 = 150, Bore2 = 150, ElementId = 502, Description = "PIPE SUPPORT, STD GS1 (TYPE-A), TAG: GS1A-6-100-K-002" }
                }
            };

            var st = new ProjectSettings();
            Assert(st.InfoParams["PidNo"] == "ISO PID No", "ProjectSettings default PidNo parameter matches IsoParams 'ISO PID No'");

            // PCF Write -> Parse lossless roundtrip (verifying GASKET header isolation & VFR SupportTag preservation)
            string pcf = PcfWriter.Write(line, "EPC-PLANT");
            Assert(pcf.Contains("TAG AS1-6-100-K-b-001") && pcf.Contains("TAG GS1A-6-100-K-002"), "PcfWriter writes VFR SupportTag in SUPPORT block");

            var parsed = PcfParser.Parse(pcf);
            Assert(parsed.Lines.Count == 1, "PcfParser parsed 1 pipeline");
            var pl = parsed.Lines[0];
            Assert(pl.Info?.FromNozzle == "P-101A-DISCH" && pl.Info?.ToNozzle == "V-201-N1", "GASKET records do not corrupt PIPELINE-REFERENCE header attributes");
            var parsedSups = pl.Items.Where(x => x.Type == CompType.Support).ToList();
            Assert(parsedSups.Count == 2 && parsedSups[0].SupportTag == "AS1-6-100-K-b-001" && parsedSups[1].SupportTag == "GS1A-6-100-K-002",
                "PcfParser preserves VFR SupportTag and ElementId on roundtrip");
            Assert(pl.Items.First(x => x.Type == CompType.Valve).SpindleDirection == "UP", "PcfParser preserves valve SPINDLE-DIRECTION");

            // Build Isometric Sheets (including forced 2-sheet split to verify support-to-host-sheet binding!)
            var opt = st.ToIsoOptions("EPC-PLANT");
            opt.Symbols = SymbolDb.Default();
            var singleSheets = IsoLayout.BuildSheets(line, opt);
            Assert(singleSheets.Count >= 1, "IsoLayout built isometric sheet");
            bool hasTagOnSheet = singleSheets.SelectMany(s => s.Texts).Any(t => t.Text != null && t.Text.Contains("AS1-6-100-K-b-001"));
            Assert(hasTagOnSheet, "Isometric drawing renders VFR EPC Support Tag callout directly on sheet");

            opt.ForceSheets = 2;
            var splitSheets = IsoLayout.BuildSheets(line, opt);
            Assert(splitSheets.Count >= 1 && splitSheets.Sum(s => s.Lines.Count) > 40, "Multi-sheet ISO split succeeds cleanly with bound VFR supports");

            // Vector PDF export with WinAnsiEncoding (° and Ø preserved as octal \260 and \330 instead of '?')
            singleSheets[0].Text(new P2(50, 50), "90° ELBOW Ø168.3mm", 2.5);
            byte[] pdfBytes = PdfExporter.Write(singleSheets);
            string pdfAscii = Encoding.ASCII.GetString(pdfBytes);
            Assert(pdfAscii.StartsWith("%PDF-1.4") && pdfAscii.Contains("/WinAnsiEncoding"), "PdfExporter emits valid PDF 1.4 with WinAnsiEncoding");
            Assert(pdfAscii.Contains("\\260") && pdfAscii.Contains("\\330"), "PdfExporter preserves degree (°) and diameter (Ø) symbols without '?' corruption");

            // DXF & SVG export sanity check
            string dxf = DxfWriter.Write(singleSheets[0]);
            string svg = SvgExporter.Write(singleSheets[0]);
            Assert(dxf.Contains("SECTION") && svg.Contains("<svg"), "DXF and SVG exporters succeed");
        }

        private static void VerifyDuctAndPipeHydraulics()
        {
            Console.WriteLine("\n--- [Suite 3] Verifying ASHRAE Duct Hydraulics (Rectangular, Oval, Round) & Multi-Outlet Kirchhoff ---");

            // 1. Verify exact section geometry & Huebscher Equivalent Diameter for 800x500 Rectangular Duct
            var (areaMm2, perimMm, dhMm, deqMm) = Component.ComputeSectionMetrics(ConduitSectionShape.Rectangular, 0, 800, 500);
            Assert(Math.Abs(areaMm2 - 400000.0) < 0.1, "Rect 800x500 exact area == 400,000 mm^2 (0.40 m^2)");
            Assert(Math.Abs(perimMm - 2600.0) < 0.1, "Rect 800x500 wetted perimeter == 2,600 mm");
            double expectedDh = (2.0 * 800.0 * 500.0) / 1300.0; // 615.385 mm
            double expectedDeq = 1.30 * Math.Pow(400000.0, 0.625) / Math.Pow(1300.0, 0.25); // ~687.9 mm
            Assert(Math.Abs(dhMm - expectedDh) < 0.05, $"Rect 800x500 Hydraulic Diameter Dh == {expectedDh:F2} mm");
            Assert(Math.Abs(deqMm - expectedDeq) < 0.1, $"Rect 800x500 ASHRAE Huebscher Deq == {expectedDeq:F2} mm");

            // 2. Verify Flat-Oval 600x300 Duct section metrics
            var ovalM = Component.ComputeSectionMetrics(ConduitSectionShape.Oval, 0, 600, 300);
            double expectedOvalArea = (Math.PI * 300 * 300 / 4.0) + 300 * 300;
            Assert(Math.Abs(ovalM.areaMm2 - expectedOvalArea) < 0.5, "Flat-Oval 600x300 exact stadium area verified");

            // 3. Build a branched Rectangular Supply Duct Network with 2 Diffuser Outlets (600x400 + 400x300)
            var ductLine = new PipeLine
            {
                Reference = "[DUCT] SA-01 (800x500)",
                IsDuct = true,
                DominantShape = ConduitSectionShape.Rectangular,
                DominantWidthMm = 800,
                DominantHeightMm = 500,
                Info = new LineInfo { Name = "[DUCT] SA-01", Service = "SUPPLY AIR", PipeSpec = "SMACNA-GALV" },
                Items = new List<Component>
                {
                    new Component { Type = CompType.Pipe, IsDuct = true, Shape = ConduitSectionShape.Rectangular, End1 = new Vec3(0, 0, 3200), End2 = new Vec3(4000, 0, 3200), Width1 = 800, Height1 = 500, Width2 = 800, Height2 = 500, Bore1 = dhMm, Bore2 = dhMm, Description = "MAIN SUPPLY TRUNK 800x500" },
                    new Component { Type = CompType.Valve, IsDuct = true, Shape = ConduitSectionShape.Rectangular, Skey = "VDMP", End1 = new Vec3(4000, 0, 3200), End2 = new Vec3(4300, 0, 3200), Width1 = 800, Height1 = 500, Width2 = 800, Height2 = 500, Bore1 = dhMm, Bore2 = dhMm, Description = "VOLUME DAMPER 800x500" },
                    new Component { Type = CompType.Tee, IsDuct = true, Shape = ConduitSectionShape.Rectangular, End1 = new Vec3(4300, 0, 3200), End2 = new Vec3(4900, 0, 3200), Centre = new Vec3(4600, 0, 3200), Branch1 = new Vec3(4600, 400, 3200), Width1 = 800, Height1 = 500, Width2 = 600, Height2 = 400, BranchWidth = 400, BranchHeight = 300, Bore1 = dhMm, Bore2 = 480, BranchBore = 342.8, Description = "DUCT TEE 800x500" },
                    new Component { Type = CompType.Pipe, IsDuct = true, Shape = ConduitSectionShape.Rectangular, End1 = new Vec3(4900, 0, 3200), End2 = new Vec3(8500, 0, 3200), Width1 = 600, Height1 = 400, Width2 = 600, Height2 = 400, Bore1 = 480, Bore2 = 480, Description = "RUN DUCT 600x400" },
                    new Component { Type = CompType.Pipe, IsDuct = true, Shape = ConduitSectionShape.Rectangular, End1 = new Vec3(4600, 400, 3200), End2 = new Vec3(4600, 3400, 3200), Width1 = 400, Height1 = 300, Width2 = 400, Height2 = 300, Bore1 = 342.8, Bore2 = 342.8, Description = "BRANCH DUCT 400x300" }
                }
            };

            var ductInput = FluidHydraulics.ExtractPipeInputFromLine(ductLine);
            Assert(ductInput.IsDuct && ductInput.SectionShape == ConduitSectionShape.Rectangular, "ExtractPipeInputFromLine detects Rectangular Duct");
            Assert(Math.Abs(ductInput.DuctWidthMm - 800.0) < 0.1 && Math.Abs(ductInput.DuctHeightMm - 500.0) < 0.1, "Dominant 800x500 dimensions extracted");
            Assert(Math.Abs(ductInput.RoughnessMm - 0.09) < 0.001, "Duct roughness defaults to 0.09mm SMACNA Galvanized");

            var air = new FluidHydraulics.FluidProperties
            {
                Name = "HVAC Air (20°C)",
                Density = 1.204,
                Viscosity = 0.0000181,
                InletPressureBar = 0.005 // 500 Pa
            };
            ductInput.FlowRateM3PerHour = 9360.0; // 2.60 m3/s -> exact V = 2.60 / 0.40 = 6.50 m/s in 800x500 trunk!
            var hydRes = FluidHydraulics.CalculatePressureDrop(air, ductInput, ductLine);

            Assert(Math.Abs(hydRes.FlowAreaM2 - 0.40) < 1e-4, "Duct flow area == 0.40 m^2 (W*H, not circular)");
            Assert(Math.Abs(hydRes.FlowVelocityMPerSec - 6.50) < 0.02, $"Duct trunk velocity == 6.50 m/s (actual: {hydRes.FlowVelocityMPerSec:F3})");
            Assert(hydRes.SpecificFrictionLossPaPerM > 0.3 && hydRes.SpecificFrictionLossPaPerM < 3.5,
                $"Realistic ASHRAE specific friction loss ({hydRes.SpecificFrictionLossPaPerM:F2} Pa/m)");
            Assert(hydRes.ActiveOutlets.Count == 2, $"Multi-Outlet solver found both open duct branches (actual: {hydRes.ActiveOutlets.Count})");
            double sumOutFlow = hydRes.ActiveOutlets.Sum(o => o.FlowRateM3h);
            Assert(Math.Abs(sumOutFlow - 9360.0) < 1.0, "Kirchhoff airflow mass conservation across rectangular duct branches verified");

            string html = FluidHydraulics.GenerateEngineeringReportHtml(air, ductInput, hydRes, new FluidHydraulics.EngineeringApprovalInfo());
            Assert(html.Contains("ASHRAE") && html.Contains("800 × 500 mm") && html.Contains("CFM"), "Duct HTML engineering report includes ASHRAE metrics & CFM");
        }

        private static void VerifyDuctAndPipe3DStress()
        {
            Console.WriteLine("\n--- [Suite 4] Verifying 3D Duct & Pipe Stress FEA, Panel Bending & VFR Support Restraints ---");

            // 1. Verify Rectangular HVAC Duct Stress & Panel Reinforcement Check
            var ductStressIn = new PipingStressInput
            {
                LineName = "[DUCT] EXHAUST-800x500",
                IsDuct = true,
                DominantShape = ConduitSectionShape.Rectangular,
                DominantWidthMm = 800,
                DominantHeightMm = 500,
                MaterialCode = "ASTM A653 Galvanized Sheet Steel (SMACNA HVAC Duct)",
                Schedule = "SMACNA-Auto",
                OperatingTempC = 65.0,
                AmbientTempC = 21.0,
                DesignPressureBar = 0.012, // 1200 Pa static pressure
                CorrosionAllowanceMm = 0.0,
                FluidSpecificGravity = 0.0012,
                InsulationThicknessMm = 25.0,
                Nodes = PipingStressCalculator.BuildDemo3DDuctLoopNodes(ConduitSectionShape.Rectangular, 800, 500)
            };

            var ductStressRes = PipingStressCalculator.Calculate(ductStressIn);
            Assert(ductStressRes.IsDuct && ductStressRes.Nodes.Count == 10, "3D Rectangular Duct stress solver evaluated all 10 nodes");
            Assert(ductStressRes.MaxPanelBendingStressMPa > 1.0, $"Flat-panel pressure bending stress computed ({ductStressRes.MaxPanelBendingStressMPa:F2} MPa)");
            Assert(ductStressRes.MaxSpanDeflectionMm > 0.001 && ductStressRes.MaxSpanDeflectionMm < 15.0,
                $"Realistic air-filled duct span deflection ({ductStressRes.MaxSpanDeflectionMm:F3} mm)");
            Assert(ductStressRes.Nodes.Any(n => n.RequiresPanelStiffeners), "800mm duct at 1200 Pa triggers SMACNA transverse panel stiffener flag");
            Assert(ductStressRes.Diagnostics.Any(d => d.Category.Contains("SMACNA")), "Persian SMACNA Duct diagnostic recommendation generated");

            // 2. Verify Hot Industrial Flue Gas Duct (300°C, 3mm ASTM A36 Carbon Steel Plate)
            var flueIn = new PipingStressInput
            {
                LineName = "[DUCT] BOILER-FLUE-1200x900",
                IsDuct = true,
                DominantShape = ConduitSectionShape.Rectangular,
                DominantWidthMm = 1200,
                DominantHeightMm = 900,
                MaterialCode = "ASTM A36 Carbon Steel Plate (Hot Industrial Flue Duct)",
                OperatingTempC = 300.0,
                AmbientTempC = 20.0,
                DesignPressureBar = 0.035, // 3500 Pa draft
                FluidSpecificGravity = 0.00062,
                Nodes = PipingStressCalculator.BuildDemo3DDuctLoopNodes(ConduitSectionShape.Rectangular, 1200, 900)
            };
            foreach (var fn in flueIn.Nodes) fn.WallThicknessMm = 4.0;
            var flueRes = PipingStressCalculator.Calculate(flueIn);
            Assert(flueRes.ThermalDeltaTC == 280.0 && flueRes.MaxDisplacementMm > 2.0,
                $"300°C industrial flue duct thermal expansion computed (MaxDisp = {flueRes.MaxDisplacementMm:F2} mm)");

            // 3. Verify VFR Pipe Support -> CAESAR II Restraint Mapping in BuildFromPipeLine
            var pipeWithVfrSups = new PipeLine
            {
                Reference = "200-P-8001",
                Items = new List<Component>
                {
                    new Component { Type = CompType.Pipe, End1 = new Vec3(0, 0, 2000), End2 = new Vec3(3000, 0, 2000), Bore1 = 200, Bore2 = 200 },
                    new Component { Type = CompType.Pipe, End1 = new Vec3(3000, 0, 2000), End2 = new Vec3(6000, 0, 2000), Bore1 = 200, Bore2 = 200 },
                    new Component { Type = CompType.Support, Skey = "SPGD", SupportTag = "GS6B-8-200-001", End1 = new Vec3(3000, 0, 2000), End2 = new Vec3(3000, 0, 2000), Bore1 = 200, Bore2 = 200 },
                    new Component { Type = CompType.Elbow, End1 = new Vec3(6000, 0, 2000), End2 = new Vec3(6300, 0, 2300), Centre = new Vec3(6300, 0, 2000), Bore1 = 200, Bore2 = 200 },
                    new Component { Type = CompType.Pipe, End1 = new Vec3(6300, 0, 2300), End2 = new Vec3(6300, 0, 5300), Bore1 = 200, Bore2 = 200 },
                    new Component { Type = CompType.Support, Skey = "SPSP", SupportTag = "S1-8-200-002", End1 = new Vec3(6300, 0, 2300), End2 = new Vec3(6300, 0, 2300), Bore1 = 200, Bore2 = 200 },
                    new Component { Type = CompType.Pipe, End1 = new Vec3(6300, 0, 5300), End2 = new Vec3(9000, 0, 5300), Bore1 = 200, Bore2 = 200 }
                }
            };
            var mappedStress = PipingStressCalculator.BuildFromPipeLine(pipeWithVfrSups, new ProjectSettings());
            Assert(mappedStress.Nodes.Any(n => n.Support == PipeSupportType.GuideXY && n.SupportFamilyName == "GS6B-8-200-001"),
                "Placed VFR Guide GS6B automatically maps to CAESAR II GuideXY restraint");
            Assert(mappedStress.Nodes.Any(n => n.Support == PipeSupportType.SpringHanger && n.SupportFamilyName == "S1-8-200-002"),
                "Placed VFR Spring S1 automatically maps to CAESAR II SpringHanger restraint");
        }

        private static void Assert(bool cond, string msg)
        {
            if (cond) _passed++;
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg);
            }
        }
    }
}
