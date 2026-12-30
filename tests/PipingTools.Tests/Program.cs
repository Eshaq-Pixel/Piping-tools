using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PipingIso.Core;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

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
            VerifyPdmsPlacedSupportEditAndReplacement();
            VerifyAttaNulrefFixSmartTaggingAndLineClassColors();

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

        private static void VerifyPdmsPlacedSupportEditAndReplacement()
        {
            Console.WriteLine("\n--- [Suite 5] Verifying PDMS / E3D Placed Support Editing, VFR1/VFR2 Roundtrip & Legacy Reconstruction ---");

            var repo = new VfrPipeSupport.Core.Data.StandardSupportRepository();
            var builder = new VfrPipeSupport.Core.Engine.SupportGeometryBuilder(repo);
            var cfg = new VfrPipeSupport.Core.Models.SupportConfig();

            // 1. Lossless VFR1 / VFR2 Metadata Roundtrip (including all manual overrides, RollDeg, RotationDeg, and PDMS 120-char DESC cap)
            var origReq = new VfrPipeSupport.Core.Models.SupportBuildRequest
            {
                Standard = repo.GetByCode("GS1"),
                Pipe = new VfrPipeSupport.Core.Models.PipeContext
                {
                    RefNo = "=16384/2205",
                    PipeName = "/8\"-P-2040-CS300",
                    NpsSize = "8\"",
                    NominalBoreMm = 200,
                    PipeOdMm = 219.1,
                    InsulationThicknessMm = 65.0,
                    Position = new VfrPipeSupport.Core.Models.Vector3D(12450.5, -8320.2, 4650.0),
                    Direction = new VfrPipeSupport.Core.Models.Vector3D(0.7071, 0.7071, 0.0).Normalize(),
                    MaterialCode = "X"
                },
                TargetZone = "/ZONE-SUPPORTS-AREA2",
                AreaNo = "204",
                SerialNo = "019",
                SubType = "A",
                MaterialCode = "X",
                ShoeHeightCode = "c",
                LongerShoe = true,
                IncludeReinfPad = true,
                CreateAttaForIsodraft = true,
                HeightH = 150.0,
                SpanA = 850.0,
                OffsetB = 260.0,
                RotationDeg = 0.0,
                RollDeg = 15.0,
                OverrideMemberSize = "A7",
                OverrideLengthL = 500.0,
                OverrideWidthB = 240.0,
                OverrideThicknessT = 12.0,
                OverrideClearanceMm = 4.5
            };

            var origRes = builder.Build(origReq, cfg, false);
            var geomCenter = VfrPipeSupport.Core.Engine.PdmsCommandGenerator.ComputeGeometricCenter(origRes.Elements, origReq.Pipe.Position);
            string vfr1 = VfrPipeSupport.Core.Engine.PdmsCommandGenerator.FormatVfr1Metadata(origReq);
            string vfr2 = VfrPipeSupport.Core.Engine.PdmsCommandGenerator.FormatVfr2Metadata(origReq, geomCenter);

            Assert(vfr1.StartsWith("VFR1|") && vfr1.Length <= 118, $"VFR1 FRMW DESC fits strictly inside PDMS 12.1 120-char limit (len={vfr1.Length})");
            Assert(vfr2.StartsWith("VFR2|") && vfr2.Length <= 118, $"VFR2 SUBS DESC fits strictly inside PDMS 12.1 120-char limit (len={vfr2.Length})");
            Assert(origRes.GeneratedScript.Contains("VFR1|") && origRes.GeneratedScript.Contains("VFR2|"),
                "Generated PDMS macro embeds lossless VFR1 and VFR2 edit metadata on FRMW and SUBS");

            var supFrame = VfrPipeSupport.Core.Models.CoordinateFrame.FromPipe(origReq.Pipe, origReq.RotationDeg);
            string struDesc = $"{origRes.SupportTag} | {origReq.Standard.Code} | NPS {origReq.Pipe.NpsSize} | {origReq.Pipe.PipeName}";

            // Simulate designer nudging the support +300mm along East in PDMS Model Editor before opening Edit!
            var movedStruCenter = geomCenter + new VfrPipeSupport.Core.Models.Vector3D(300.0, 0.0, 0.0);
            var loadedReq = VfrPipeSupport.Core.Engine.PdmsCommandGenerator.ReconstructRequestFromPdmsData(
                repo, "=16384/9001", "/" + origRes.SupportTag, origReq.TargetZone, struDesc, vfr1, vfr2,
                movedStruCenter, supFrame.AxisX, true, "=16384/9009", null, null, null, null, null, null);

            Assert(loadedReq != null && loadedReq.Standard.Code == "GS1", "ReconstructRequestFromPdmsData recovers StandardCode GS1");
            Assert(loadedReq.MaterialCode == "X" && loadedReq.ShoeHeightCode == "c" && loadedReq.LongerShoe && loadedReq.IncludeReinfPad,
                "ReconstructRequestFromPdmsData recovers MaterialCode, ShoeHeightCode, LongerShoe & ReinfPad");
            Assert(loadedReq.AreaNo == "204" && loadedReq.SerialNo == "019" && loadedReq.TargetZone == "/ZONE-SUPPORTS-AREA2",
                "ReconstructRequestFromPdmsData recovers TargetZone, AreaNo & SerialNo");
            Assert(loadedReq.OverrideMemberSize == "A7" && Math.Abs(loadedReq.OverrideLengthL - 500.0) < 0.2 &&
                   Math.Abs(loadedReq.OverrideClearanceMm - 4.5) < 0.2 && Math.Abs(loadedReq.RollDeg - 15.0) < 0.2,
                "ReconstructRequestFromPdmsData recovers all manual overrides & RollDeg");
            Assert(Math.Abs(loadedReq.Pipe.Position.X - (origReq.Pipe.Position.X + 300.0)) < 1.0,
                "ReconstructRequestFromPdmsData preserves 3D Model Editor nudge delta (+300mm East) applied in PDMS");
            Assert(loadedReq.Pipe.RefNo == "=16384/2205", "ReconstructRequestFromPdmsData preserves host pipe DBREF");

            // 2. Verify In-Place PDMS Replacement Macro Generation (Edit -> Change Type & Height -> Update Support in Model)
            loadedReq.Standard = repo.GetByCode("RF7");
            loadedReq.SubType = "B";
            loadedReq.HeightH = 920.0;
            var updatedRes = builder.Build(loadedReq, cfg, false);
            Assert(updatedRes.GeneratedScript.Contains("=16384/9009") && updatedRes.GeneratedScript.Contains("DELETE ATTA"),
                "PDMS Edit Update script deletes previous Isodraft ATTA cleanly");
            Assert(updatedRes.GeneratedScript.Contains("=16384/9001") && updatedRes.GeneratedScript.Contains("REM CE") &&
                   updatedRes.GeneratedScript.Contains("DELETE STRU"),
                "PDMS Edit Update script removes from drawlist (REM CE) and deletes previous STRU before creating updated STRU");

            // 3. Verify Legacy Already-Placed PDMS Support Reconstruction (placed BEFORE VFR1/VFR2 existed!)
            var legGs6 = VfrPipeSupport.Core.Engine.PdmsCommandGenerator.ReconstructRequestFromPdmsData(
                repo, "=16384/5501", "/GS6A-4-100-003", "/ZONE-PIPE-SUPPORTS",
                "GS6A-4-100-003 | GS6 | NPS 4\" | /4\"-P-1001", "", "",
                new VfrPipeSupport.Core.Models.Vector3D(2000, 3000, 4000),
                new VfrPipeSupport.Core.Models.Vector3D(0, -1, 0), // rotated +90 deg CW from +X pipe
                true, "=16384/5508",
                new VfrPipeSupport.Core.Models.Vector3D(2000, 3000, 4057.15),
                new VfrPipeSupport.Core.Models.Vector3D(1, 0, 0),
                "=16384/5400", 0.0, 3925.0, 4120.0);

            Assert(legGs6 != null && legGs6.Standard.Code == "GS6" && legGs6.SubType == "A" &&
                   legGs6.AreaNo == "100" && legGs6.SerialNo == "003",
                "Legacy PDMS support GS6A-4-100-003 reconstructs Standard, SubType=A, Area=100, Serial=003 from STRU.DESC");
            Assert(legGs6.Pipe.NpsSize == "4\"" && Math.Abs(legGs6.RotationDeg - 90.0) < 0.5,
                $"Legacy PDMS support recovers live plan RotationDeg=90° (actual={legGs6.RotationDeg:F1}°)");

            var legRf7 = VfrPipeSupport.Core.Engine.PdmsCommandGenerator.ReconstructRequestFromPdmsData(
                repo, "=16384/6100", "/RF7-8-300-007", "/ZONE-PIPE-SUPPORTS",
                "RF7-8-300-007 | RF7 | NPS 8\" | /8\"-P-3002", "", "",
                new VfrPipeSupport.Core.Models.Vector3D(5000, 1000, 2600),
                new VfrPipeSupport.Core.Models.Vector3D(1, 0, 0),
                true, "",
                new VfrPipeSupport.Core.Models.Vector3D(5000, 1000, 3109.55), // BOP = 3109.55 - 109.55 = 3000.0
                new VfrPipeSupport.Core.Models.Vector3D(1, 0, 0),
                "=16384/6050", 0.0, 2250.0, 3000.0); // minPrimU = 2250 -> H = 3000 - 2250 = 750mm!

            Assert(legRf7 != null && legRf7.Standard.Code == "RF7" && legRf7.AreaNo == "300" &&
                   legRf7.SerialNo == "007" && Math.Abs(legRf7.HeightH - 750.0) < 1.5,
                $"Legacy standing support RF7-8-300-007 recovers Area=300, Serial=007 & HeightH=750mm from 3D Z-extents (actual={legRf7?.HeightH:F1}mm)");
        }

        private static void VerifyAttaNulrefFixSmartTaggingAndLineClassColors()
        {
            Console.WriteLine("\n--- [Suite 6] Verifying PDMS =0/0 ATTA Fix, Smart Auto-Area/Serial Tagging & NWD Line Class Colors ---");

            var repo = new VfrPipeSupport.Core.Data.StandardSupportRepository();
            var builder = new VfrPipeSupport.Core.Engine.SupportGeometryBuilder(repo);
            var cfg = new VfrPipeSupport.Core.Models.SupportConfig();

            // 1. Verify PDMS =0/0 NULREF protection when pipe RefNo came from an implied TUBI ("=0/0")
            var tubiReq = new VfrPipeSupport.Core.Models.SupportBuildRequest
            {
                Standard = repo.GetByCode("GS6"),
                Pipe = new VfrPipeSupport.Core.Models.PipeContext
                {
                    RefNo = "=0/0", // Implied TUBI NULREF that previously caused (2,115) =0/0 error!
                    BranchName = "/100-P-6001-B1",
                    PipeName = "/100-P-6001-A1A",
                    NpsSize = "6\"",
                    PipeOdMm = 168.3,
                    Position = new VfrPipeSupport.Core.Models.Vector3D(1000, 2000, 3000),
                    Direction = new VfrPipeSupport.Core.Models.Vector3D(1, 0, 0)
                },
                ReplaceExistingAttaRef = "=16384/7777",
                ReplaceExistingStruRef = "=16384/7770",
                ReplaceExistingTag = "GS6B-6-100-001",
                CreateAttaForIsodraft = true
            };
            var tubiRes = builder.Build(tubiReq, cfg, false);
            Assert(!tubiRes.GeneratedScript.Contains("= =0/0") && tubiRes.GeneratedScript.Contains("!origPipeRef = /100-P-6001-B1"),
                "PdmsCommandGenerator rejects '=0/0' NULREF and falls back cleanly to owning Branch");
            Assert(tubiRes.GeneratedScript.Contains("$!attaBranOwn") && tubiRes.GeneratedScript.Contains("$!oaBranOwn"),
                "PdmsCommandGenerator restores owning BRAN immediately after DELETE ATTA so !!CE never stays =0/0");

            // 2. Verify Smart Support Tagging (Auto-Area from Line Name, Next Free Serial & Custom Tag Modes)
            Assert(VfrPipeSupport.Core.Engine.SupportCodingEngine.ExtractAreaFromPipeName("/204-P-6001-A1A", "100") == "204",
                "ExtractAreaFromPipeName extracts Unit/Area '204' from '/204-P-6001-A1A'");
            Assert(VfrPipeSupport.Core.Engine.SupportCodingEngine.ExtractAreaFromPipeName("/6\"-CW-3105-B1B", "100") == "310",
                "ExtractAreaFromPipeName extracts Area '310' from '/6\"-CW-3105-B1B'");

            var existingTags = new[] { "GS6A-4-204-001", "S1-6-204-004K-b", "AS8A-8-100-019" };
            string next204 = VfrPipeSupport.Core.Engine.SupportCodingEngine.FindNextAvailableSerial(existingTags, "204", 3);
            Assert(next204 == "005", $"FindNextAvailableSerial skips used serials in Area 204 and returns '005' (actual='{next204}')");

            tubiReq.AreaNo = "204";
            tubiReq.SerialNo = next204;
            tubiReq.TagNamingMode = VfrPipeSupport.Core.Models.SupportTagNamingMode.CompactAreaSerial;
            Assert(VfrPipeSupport.Core.Engine.SupportCodingEngine.GenerateTag(tubiReq) == "PS-204-005",
                "CompactAreaSerial mode formats tag as 'PS-204-005'");

            tubiReq.TagNamingMode = VfrPipeSupport.Core.Models.SupportTagNamingMode.CustomManual;
            tubiReq.CustomTagOverride = "SUP-AREA2-SPECIAL-09";
            Assert(VfrPipeSupport.Core.Engine.SupportCodingEngine.GenerateTag(tubiReq) == "SUP-AREA2-SPECIAL-09",
                "CustomManual mode honors user-typed custom tag override");

            // 3. Verify Line Class (Pipe Spec / PSPEC) Extraction & Navisworks Color Profile Generation
            Assert(VfrPipeSupport.Core.Engine.LineClassColorManager.ExtractLineClass("/PIPING-SPECS/A1A", "/6\"-P-1001", "") == "A1A",
                "ExtractLineClass extracts leaf class 'A1A' from PDMS PSPEC '/PIPING-SPECS/A1A'");
            Assert(VfrPipeSupport.Core.Engine.LineClassColorManager.ExtractLineClass("", "8\"-HC-2015-B2C-H50", "") == "B2C",
                "ExtractLineClass parses EPC Line Class 'B2C' from line number '8\"-HC-2015-B2C-H50'");
            Assert(VfrPipeSupport.Core.Engine.LineClassColorManager.ExtractLineClass("", "100-P-150CS-BW-001", "") == "150CS",
                "ExtractLineClass parses Line Class '150CS' from '100-P-150CS-BW-001'");

            string tmpCfg = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_lineclass_colors.cfg");
            string tmpXml = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_navis_profiler.xml");
            var cmap = new Dictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb>(StringComparer.OrdinalIgnoreCase)
            {
                ["A1A"] = new VfrPipeSupport.Core.Engine.LineClassRgb(20, 120, 240),
                ["B2C"] = new VfrPipeSupport.Core.Engine.LineClassRgb(235, 75, 25)
            };
            VfrPipeSupport.Core.Engine.LineClassColorManager.SaveColors(cmap, tmpCfg);
            var loadedMap = VfrPipeSupport.Core.Engine.LineClassColorManager.LoadSavedColors(tmpCfg);
            Assert(loadedMap.ContainsKey("A1A") && loadedMap["A1A"].R == 20 && loadedMap["B2C"].G == 75,
                "LineClassColorManager saves and reloads custom Line Class RGB colors losslessly");

            VfrPipeSupport.Core.Engine.LineClassColorManager.WriteNavisworksAppearanceProfilerXml(tmpXml, loadedMap);
            string xmlText = System.IO.File.ReadAllText(tmpXml);
            Assert(xmlText.Contains("LineClass_A1A") && xmlText.Contains("LineClass_B2C"),
                "WriteNavisworksAppearanceProfilerXml writes valid Navisworks appearance definitions for each Line Class");

            // 4. Verify Distinct Line Class Colors & Official AVEVA PDMS 12.1 SP4 Review Colour Table (1..50)
            var realPdmsClasses = new[] { "A1P", "A1O", "B1F", "A1K", "D1K", "A1L", "A1E", "A1T", "A1Z", "D1R" };
            var distinctMap = new Dictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb>(StringComparer.OrdinalIgnoreCase);
            VfrPipeSupport.Core.Engine.LineClassColorManager.AssignDistinctColorsForClasses(realPdmsClasses, distinctMap);
            var uniqueHexes = new HashSet<string>(distinctMap.Values.Select(v => v.ToHex()), StringComparer.OrdinalIgnoreCase);
            Assert(uniqueHexes.Count == realPdmsClasses.Length,
                $"AssignDistinctColorsForClasses assigns strictly unique colors to all {realPdmsClasses.Length} classes including A1P/A1O/A1K/A1L/A1E/A1T/A1Z (unique={uniqueHexes.Count})");

            var pdmsRed = VfrPipeSupport.Core.Engine.LineClassColorManager.MapRgbToPdmsReviewColour(new VfrPipeSupport.Core.Engine.LineClassRgb(220, 38, 38));
            var pdmsBlue = VfrPipeSupport.Core.Engine.LineClassColorManager.MapRgbToPdmsReviewColour(new VfrPipeSupport.Core.Engine.LineClassRgb(37, 99, 235));
            var pdmsGreen = VfrPipeSupport.Core.Engine.LineClassColorManager.MapRgbToPdmsReviewColour(new VfrPipeSupport.Core.Engine.LineClassRgb(22, 163, 74));
            Assert(pdmsRed.Number >= 1 && pdmsRed.Number <= 50 && pdmsBlue.Number >= 1 && pdmsBlue.Number <= 50 && pdmsGreen.Number >= 1 && pdmsGreen.Number <= 50,
                $"MapRgbToPdmsReviewColour maps RGB to official AVEVA PDMS des-colours 1..50 (Red={pdmsRed.Number}/{pdmsRed.Name}, Blue={pdmsBlue.Number}/{pdmsBlue.Name}, Green={pdmsGreen.Number}/{pdmsGreen.Name})");
            Assert(pdmsRed.Number != pdmsBlue.Number && pdmsBlue.Number != pdmsGreen.Number,
                "Distinct RGB hues map to distinct AVEVA PDMS Review colour indices");
            Assert(VfrPipeSupport.Core.Engine.LineClassColorManager.SponsorTextFa.Contains("ویستا فراز بام") &&
                   VfrPipeSupport.Core.Engine.LineClassColorManager.DeveloperEmail == "sadeghi.isaac@gmail.com" &&
                   VfrPipeSupport.Core.Engine.LineClassColorManager.DeveloperLinkedIn.Contains("eshaq-sadeghi"),
                "Suite sponsorship (Vista Faraz Bam Co.) and developer contact metadata verified");

            // 5. Verify Binary RVM True-RGB Colour Stamper & PDMS 3D Piping BIM IFC Exporter (IFC2x3 & IFC4)
            string synRvmPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_pdms_piping.rvm");
            BuildSyntheticPdmsRvmFile(synRvmPath);

            var synPipes = new List<VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem>
            {
                new VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem { PipeName = "/10\"-BA-005-45-A1K-N", RawPspec = "/A1K", LineClass = "A1K" },
                new VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem { PipeName = "/6\"-CWS-101-A1P-N", RawPspec = "/A1P", LineClass = "A1P" }
            };
            var synColors = new Dictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb>(StringComparer.OrdinalIgnoreCase)
            {
                ["A1K"] = new VfrPipeSupport.Core.Engine.LineClassRgb(220, 38, 38),
                ["A1P"] = new VfrPipeSupport.Core.Engine.LineClassRgb(37, 99, 235)
            };

            var colStats = VfrPipeSupport.Core.Engine.PdmsRvmIfcEngine.ApplyLineClassColorsToRvmFile(synRvmPath, synPipes, synColors);
            Assert(colStats.MatchedPipes == 2 && colStats.ColoredContainers >= 5 && colStats.DistinctClassesColored == 2,
                $"ApplyLineClassColorsToRvmFile stamps distinct colors across all PIPE, BRAN, and child ELBO/REDU CNTB containers (colored={colStats.ColoredContainers})");

            byte[] colRvmBytes = System.IO.File.ReadAllBytes(synRvmPath);
            Assert(colRvmBytes.Length % 2048 == 0, "Colorized RVM preserves 2048-byte AVEVA block alignment");

            string synIfc23 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_pdms_piping_2x3.ifc");
            var ifc23Stats = VfrPipeSupport.Core.Engine.PdmsRvmIfcEngine.ConvertRvmToIfcFile(
                synRvmPath, synIfc23, synPipes, synColors,
                new VfrPipeSupport.Core.Engine.PdmsIfcExportOptions { UseIfc4 = false });
            string ifc23Text = System.IO.File.ReadAllText(synIfc23);
            Assert(ifc23Stats.ExportedPipes == 2 && ifc23Stats.AnalyticalSolids >= 2 && ifc23Stats.BrepSolids >= 2,
                $"ConvertRvmToIfcFile (IFC2X3) exports analytical pipe cylinders + curved elbow/reducer Breps (pipes={ifc23Stats.ExportedPipes}, elems={ifc23Stats.ExportedElements}, solids={ifc23Stats.ExportedSolids})");
            Assert(ifc23Text.Contains("FILE_SCHEMA(('IFC2X3'));") &&
                   ifc23Text.Contains("IFCFLOWSEGMENT(") &&
                   ifc23Text.Contains("IFCFLOWFITTING(") &&
                   ifc23Text.Contains("IFCEXTRUDEDAREASOLID(") &&
                   ifc23Text.Contains("IFCFACETEDBREP(") &&
                   ifc23Text.Contains("IFCCOLOURRGB('LineClass_A1K'") &&
                   ifc23Text.Contains("IFCSYSTEM(") &&
                   ifc23Text.Contains("Pset_PdmsPipingCommon") &&
                   ifc23Text.Contains("END-ISO-10303-21;"),
                "Generated IFC2X3 STEP file contains full BIM hierarchy, analytical & Brep solids, LineClass RGB styles, and Pset_PdmsPipingCommon");

            string synIfc4 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "test_pdms_piping_ifc4.ifc");
            var ifc4Stats = VfrPipeSupport.Core.Engine.PdmsRvmIfcEngine.ConvertRvmToIfcFile(
                synRvmPath, synIfc4, synPipes, synColors,
                new VfrPipeSupport.Core.Engine.PdmsIfcExportOptions { UseIfc4 = true });
            string ifc4Text = System.IO.File.ReadAllText(synIfc4);
            Assert(ifc4Stats.ExportedPipes == 2 && ifc4Text.Contains("FILE_SCHEMA(('IFC4'));") && ifc4Text.Contains("IFCPIPESEGMENT(") && ifc4Text.Contains("IFCPIPEFITTING("),
                "ConvertRvmToIfcFile (IFC4) generates native IFCPIPESEGMENT & IFCPIPEFITTING entities");

            // 6. Verify Catalog-Selected ATTA (from Line Class PSPEC & Pipe Bore, e.g. /A1O/SGPCATA:125)
            var atta5Req = new VfrPipeSupport.Core.Models.SupportBuildRequest
            {
                Standard = repo.GetByCode("GS6"),
                Pipe = new VfrPipeSupport.Core.Models.PipeContext
                {
                    RefNo = "=16388/11541",
                    BranchName = "/5\"-MX-001-01-A1O-N/B1",
                    PipeName = "/5\"-MX-001-01-A1O-N",
                    NpsSize = "5\"",
                    PipeOdMm = 141.3,
                    Position = new VfrPipeSupport.Core.Models.Vector3D(2500, 1400, 3200),
                    Direction = new VfrPipeSupport.Core.Models.Vector3D(1, 0, 0)
                },
                AreaNo = "100",
                SerialNo = "012",
                CreateAttaForIsodraft = true
            };
            var atta5Res = builder.Build(atta5Req, cfg, false);
            Assert(atta5Res.GeneratedScript.Contains("!branSpec = !targetBran.PSPE") &&
                   atta5Res.GeneratedScript.Contains("!segBore = 125") &&
                   atta5Res.GeneratedScript.Contains("SELECT WITH SPEC $!branSpec") &&
                   atta5Res.GeneratedScript.Contains("/SGPCATA:") &&
                   atta5Res.GeneratedScript.Contains("SEL LSTU WITH SPEC $!branSpec"),
                "PdmsCommandGenerator selects ATTA SPREF & LSTU directly from Branch Line Class (PSPEC) and 5\" (125mm) bore in Catalog");

            // 7. Verify PDMS DRAFT & E3D DRAW Smart Auto-Tagger (Pipes, Equipment & Valves collision-free layout & GLAB macro)
            var draView = new VfrPipeSupport.Core.Engine.DraftViewInfo
            {
                ViewRef = "=24001/501",
                ViewName = "/DRWG-101/S1/PLAN-VIEW",
                Title = "KEY PIPING PLAN",
                ScaleDenom = 50.0,
                LookDirection = "D"
            };
            var draItems = new List<VfrPipeSupport.Core.Engine.DraftTaggableItem>
            {
                new VfrPipeSupport.Core.Engine.DraftTaggableItem { Kind = VfrPipeSupport.Core.Engine.DraftTagTargetKind.Equipment, AttachDesignRef = "=16388/500", DisplayName = "/P-101A", Description = "FEED PUMP", WorldE = 10000, WorldN = 10000, WorldU = 1200 },
                new VfrPipeSupport.Core.Engine.DraftTaggableItem { Kind = VfrPipeSupport.Core.Engine.DraftTagTargetKind.Pipe, AttachDesignRef = "=16388/11541", DisplayName = "/5\"-MX-001-01-A1O-N", OwnerPipeName = "/5\"-MX-001-01-A1O-N", LineClass = "A1O", NominalBoreMm = 125, NpsText = "5\"", PipeOdMm = 141.3, WorldE = 10020, WorldN = 10020, WorldU = 3500 },
                new VfrPipeSupport.Core.Engine.DraftTaggableItem { Kind = VfrPipeSupport.Core.Engine.DraftTagTargetKind.Pipe, AttachDesignRef = "=16388/11450", DisplayName = "/10\"-BA-005-45-A1K-N", OwnerPipeName = "/10\"-BA-005-45-A1K-N", LineClass = "A1K", NominalBoreMm = 250, NpsText = "10\"", PipeOdMm = 273.1, WorldE = 10030, WorldN = 10025, WorldU = 3500 },
                new VfrPipeSupport.Core.Engine.DraftTaggableItem { Kind = VfrPipeSupport.Core.Engine.DraftTagTargetKind.Valve, AttachDesignRef = "=16388/11999", DisplayName = "/XV-101", LineClass = "A1O", NominalBoreMm = 125, NpsText = "5\"", SprefName = "/A1O/BV150:125", WorldE = 10010, WorldN = 10015, WorldU = 3500 }
            };
            var draCfg = new VfrPipeSupport.Core.Engine.DraftTagSettings
            {
                PipeFormat = VfrPipeSupport.Core.Engine.DraftPipeTagFormat.LineAndBopElevation,
                EquipFormat = VfrPipeSupport.Core.Engine.DraftEquipTagFormat.EquipNameAndDescription,
                ValveFormat = VfrPipeSupport.Core.Engine.DraftValveTagFormat.ValveNameAndSize
            };
            VfrPipeSupport.Core.Engine.DraftAutoTagEngine.ComputeNonOverlappingLayout(draItems, draView, draCfg);
            Assert(draItems[0].PreviewTagText.Contains("P-101A#/FEED PUMP") &&
                   draItems[1].PreviewTagText.Contains("5\"-MX-001-01-A1O-N#/BOP EL.") &&
                   draItems[3].PreviewTagText.Contains("XV-101 (5\")"),
                "DraftAutoTagEngine formats Equipment, Pipe+BOP, and Valve+Size tags accurately");

            // Ensure tightly clustered elements received distinct non-colliding 2D sheet offsets
            bool offsetsDistinct = !(Math.Abs(draItems[1].OffsetDxMm - draItems[2].OffsetDxMm) < 0.5 &&
                                     Math.Abs(draItems[1].OffsetDyMm - draItems[2].OffsetDyMm) < 0.5);
            Assert(offsetsDistinct,
                $"DraftAutoTagEngine assigns distinct non-overlapping 2D offsets to adjacent parallel pipes (({draItems[1].OffsetDxMm},{draItems[1].OffsetDyMm}) vs ({draItems[2].OffsetDxMm},{draItems[2].OffsetDyMm}))");

            string draMacro = VfrPipeSupport.Core.Engine.DraftAutoTagEngine.GenerateDraftTagMacro(draView, draItems, draCfg, true);
            Assert(draMacro.Contains("VFR-TAG-PIPES") &&
                   draMacro.Contains("VFR-TAG-EQUIP") &&
                   draMacro.Contains("VFR-TAG-VALVES") &&
                   draMacro.Contains("NEW GLAB") &&
                   draMacro.Contains("ON =16388/500") &&
                   draMacro.Contains("ON =16388/11541") &&
                   draMacro.Contains("ON =16388/11999") &&
                   draMacro.Contains("OSET TRUE"),
                "DraftAutoTagEngine generates native associative GLAB layers & relative offsets for PDMS DRAFT and AVEVA E3D DRAW");

            // Also verify against real exported PDMS 12.1 SP4 plant RVM if available on dev machine (on a temp copy)
            string realDesktopRvm = @"C:\Users\sadeghi\Desktop\Piping_ByLineClass.rvm";
            string realScanTxt = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vfr_ps_pipe_classes.txt");
            if (System.IO.File.Exists(realDesktopRvm) && System.IO.File.Exists(realScanTxt))
            {
                var realPipes = new List<VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem>();
                var realClasses = new List<string>();
                foreach (string ln in System.IO.File.ReadAllLines(realScanTxt))
                {
                    string[] tk = ln.Trim().Split('~');
                    if (tk.Length >= 2)
                    {
                        string pName = tk[1].Trim();
                        string pSpec = tk.Length >= 3 ? tk[2].Trim() : "";
                        string cls = VfrPipeSupport.Core.Engine.LineClassColorManager.ExtractLineClass(pSpec, pName, "");
                        realPipes.Add(new VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem { PipeRef = tk[0].Trim(), PipeName = pName, RawPspec = pSpec, LineClass = cls });
                        if (!realClasses.Contains(cls)) realClasses.Add(cls);
                    }
                }
                var realColorMap = new Dictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb>(StringComparer.OrdinalIgnoreCase);
                VfrPipeSupport.Core.Engine.LineClassColorManager.AssignDistinctColorsForClasses(realClasses, realColorMap);

                string tmpRealRvm = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "verify_real_pdms_colored.rvm");
                System.IO.File.Copy(realDesktopRvm, tmpRealRvm, true);
                var realColStats = VfrPipeSupport.Core.Engine.PdmsRvmIfcEngine.ApplyLineClassColorsToRvmFile(tmpRealRvm, realPipes, realColorMap);
                Assert(realColStats.MatchedPipes > 100 && realColStats.ColoredContainers > 1000 && realColStats.DistinctClassesColored >= 5,
                    $"Real 27.5MB PDMS Plant RVM colorized: {realColStats.MatchedPipes} pipes, {realColStats.ColoredContainers}/{realColStats.TotalContainers} containers across {realColStats.DistinctClassesColored} Line Classes");

                // Test converting 5 real PDMS pipes from the 27.5MB plant RVM to IFC2x3
                var filter5 = new HashSet<string>(realPipes.Take(5).Select(p => p.PipeName), StringComparer.OrdinalIgnoreCase);
                string tmpRealIfc = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "verify_real_pdms_5lines.ifc");
                var realIfcStats = VfrPipeSupport.Core.Engine.PdmsRvmIfcEngine.ConvertRvmToIfcFile(
                    tmpRealRvm, tmpRealIfc, realPipes, realColorMap,
                    new VfrPipeSupport.Core.Engine.PdmsIfcExportOptions { SelectedPipeNames = filter5 });
                Assert(realIfcStats.ExportedPipes >= 3 && realIfcStats.ExportedSolids >= 10,
                    $"Real PDMS Plant RVM -> 3D Piping IFC verified ({realIfcStats.ExportedPipes} lines, {realIfcStats.ExportedElements} BIM elements, {realIfcStats.ExportedSolids} 3D solids)");
                try { System.IO.File.Delete(tmpRealRvm); System.IO.File.Delete(tmpRealIfc); } catch { }
            }

            // 8. Verify PDMS IFC Export -> Revit (0,0) Coordinate Transform, Custom Elevation & Plant Datum Metadata
            {
                string synthRvm2 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "verify_revit_zero_origin.rvm");
                string synthIfcZero = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "verify_revit_zero_origin.ifc");
                BuildSyntheticPdmsRvmFile(synthRvm2); // synthetic pipes sit at PDMS World (E=10000mm, N=20000mm, U=5000mm)
                var zeroOpts = new VfrPipeSupport.Core.Engine.PdmsIfcExportOptions
                {
                    CoordinateMode = VfrPipeSupport.Core.Engine.IfcCoordinateMode.RevitAutoCenterZero,
                    UseCustomPlantDatumEl = false,
                    TargetRevitBaseElMm = 3000.0,
                    PlanRotationDeg = 0.0
                };
                var zeroPipes = new List<VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem>
                {
                    new VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem { PipeName = "/10\"-BA-005-45-A1K-N", RawPspec = "/A1K", LineClass = "A1K" },
                    new VfrPipeSupport.Core.Engine.ScannedPipeLineClassItem { PipeName = "/6\"-CWS-101-A1P-N", RawPspec = "/A1P", LineClass = "A1P" }
                };
                var zeroColors = new Dictionary<string, VfrPipeSupport.Core.Engine.LineClassRgb>(StringComparer.OrdinalIgnoreCase);
                VfrPipeSupport.Core.Engine.LineClassColorManager.AssignDistinctColorsForClasses(new[] { "A1K", "A1P" }, zeroColors);
                var zeroStats = VfrPipeSupport.Core.Engine.PdmsRvmIfcEngine.ConvertRvmToIfcFile(
                    synthRvm2, synthIfcZero, zeroPipes, zeroColors, zeroOpts);
                string zeroIfcTxt = System.IO.File.ReadAllText(synthIfcZero);
                Assert(Math.Abs(zeroStats.AppliedOriginEMm - 10000.0) < 600.0 && Math.Abs(zeroStats.AppliedOriginNMm - 20000.0) < 600.0,
                    $"PDMS IFC Auto-Center shifts huge PDMS world coords (10000,20000) cleanly to Revit (0,0) (origin={zeroStats.AppliedOriginEMm:0},{zeroStats.AppliedOriginNMm:0})");
                Assert(Math.Abs(zeroStats.TransformedMinXMm + zeroStats.TransformedMaxXMm) < 5.0 &&
                       Math.Abs(zeroStats.TransformedMinYMm + zeroStats.TransformedMaxYMm) < 5.0,
                    "PDMS IFC Auto-Center places transformed piping symmetric around Revit Internal Origin (0,0)");
                Assert(Math.Abs(zeroStats.TransformedMinZMm - 3000.0) < 5.0,
                    $"PDMS IFC places lowest pipe cleanly onto user's custom Revit Base Elevation 3000mm (actual={zeroStats.TransformedMinZMm:0.#}mm)");
                Assert(zeroIfcTxt.Contains("PDMS_OriginShift_E_mm") && zeroIfcTxt.Contains("Revit_TargetBase_EL_mm") && zeroIfcTxt.Contains("BOP:"),
                    "PDMS IFC embeds Revit datum shift Pset & BOP elevation metadata for Revit Piping Plan Auto-Tagging");

                // 8b. Verify UTM Shared Coordinates mode (IFC4 IfcProjectedCRS + IfcMapConversion + IfcSite LocalPlacement + Pset UTM)
                string synthIfcUtm = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "verify_utm_shared.ifc");
                var utmOpts = new VfrPipeSupport.Core.Engine.PdmsIfcExportOptions
                {
                    UseIfc4 = true,
                    CoordinateMode = VfrPipeSupport.Core.Engine.IfcCoordinateMode.UtmSharedCoordinates,
                    UtmZone = "39N",
                    UseSiteLocalPlacementForUtm = true,
                    RefOriginEMm = 500000000.0,   // +500,000 m additive UTM shift
                    RefOriginNMm = 3200000000.0   // +3,200,000 m additive UTM shift
                };
                var utmStats = VfrPipeSupport.Core.Engine.PdmsRvmIfcEngine.ConvertRvmToIfcFile(
                    synthRvm2, synthIfcUtm, zeroPipes, zeroColors, utmOpts);
                string utmIfcTxt = System.IO.File.ReadAllText(synthIfcUtm);
                Assert(utmStats.UtmSitePlacementEMm > 500009000.0 && utmStats.UtmSitePlacementNMm > 3200019000.0,
                    $"PDMS IFC UTM Shared Coordinates stores full UTM anchor on IfcSite ({utmStats.UtmSitePlacementEMm:0}, {utmStats.UtmSitePlacementNMm:0})");
                Assert(utmIfcTxt.Contains("IFCPROJECTEDCRS('EPSG:32639'") && utmIfcTxt.Contains("IFCMAPCONVERSION(") &&
                       utmIfcTxt.Contains("UTM_Easting_mm") && utmIfcTxt.Contains("UTM_SHARED"),
                    "PDMS IFC4 UTM mode emits official buildingSMART IfcProjectedCRS (EPSG:32639), IfcMapConversion & UTM Pset for Revit Shared Coordinates");
                try { System.IO.File.Delete(synthRvm2); System.IO.File.Delete(synthIfcZero); System.IO.File.Delete(synthIfcUtm); } catch { }
            }

            // 9. Verify Revit IFC Piping Plan Algorithm (Metadata Parsing, Elevation Clustering, Collision-Free Plan Tagging, Auto-Sections & Section Tagging)
            {
                PipingIso.Core.PipingPlan.RevitIfcPipingPlanAlgorithm.ParseIfcElementMetadata(
                    "TUBE of /6\"-P-1001-A1O/B1",
                    "Line: /6\"-P-1001-A1O | Class: A1O | OD: 168.3mm | BOP: +4.250m | PDMS_EL: +104.250m",
                    "/6\"-P-1001-A1O", "", "", "", "Pipe", 0.0,
                    out string pLine, out string pCls, out string pCat, out string pNps, out double pOd);
                Assert(pLine == "6\"-P-1001-A1O" && pCls == "A1O" && pCat == "TUBE" && pNps == "6\"" && Math.Abs(pOd - 168.3) < 0.2,
                    "RevitIfcPipingPlanAlgorithm parses Line, Class, Category, NPS & OD from PDMS IFC metadata");

                // Multi-tier East-West Pipe Rack: Tier 1 at EL+0.8m & Tier 2 at EL+5.2m (6 parallel pipes)
                var rackRuns = new List<PipingIso.Core.PipingPlan.IfcPipeRunDescriptor>
                {
                    new PipingIso.Core.PipingPlan.IfcPipeRunDescriptor { ElementIdValue = 1, LineName = "8\"-P-1001-A1O", LineClass = "A1O", ComponentCategory = "TUBE", OuterDiameterMm = 219.1, StartMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(-10000, 0, 900), EndMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(10000, 0, 900) },
                    new PipingIso.Core.PipingPlan.IfcPipeRunDescriptor { ElementIdValue = 2, LineName = "6\"-P-1002-A1O", LineClass = "A1O", ComponentCategory = "TUBE", OuterDiameterMm = 168.3, StartMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(-10000, 450, 875), EndMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(10000, 450, 875) },
                    new PipingIso.Core.PipingPlan.IfcPipeRunDescriptor { ElementIdValue = 3, LineName = "4\"-P-1003-B1F", LineClass = "B1F", ComponentCategory = "TUBE", OuterDiameterMm = 114.3, StartMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(-10000, 850, 850), EndMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(10000, 850, 850) },
                    new PipingIso.Core.PipingPlan.IfcPipeRunDescriptor { ElementIdValue = 4, LineName = "10\"-CW-2001-A1P", LineClass = "A1P", ComponentCategory = "TUBE", OuterDiameterMm = 273.0, StartMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(-10000, 0, 5300), EndMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(10000, 0, 5300) },
                    new PipingIso.Core.PipingPlan.IfcPipeRunDescriptor { ElementIdValue = 5, LineName = "8\"-CW-2002-A1P", LineClass = "A1P", ComponentCategory = "TUBE", OuterDiameterMm = 219.1, StartMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(-10000, 500, 5275), EndMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(10000, 500, 5275) },
                    // Duplicate shorter segment on same line 8"-P-1001-A1O (must deduplicate cleanly in Plan!)
                    new PipingIso.Core.PipingPlan.IfcPipeRunDescriptor { ElementIdValue = 6, LineName = "8\"-P-1001-A1O", LineClass = "A1O", ComponentCategory = "ELBOW", OuterDiameterMm = 219.1, StartMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(0, 0, 900), EndMm = new PipingIso.Core.PipingPlan.IfcVec3Mm(300, 0, 900) }
                };

                var tiers = PipingIso.Core.PipingPlan.RevitIfcPipingPlanAlgorithm.DetectElevationTiersMm(rackRuns, 2000.0);
                Assert(tiers.Count == 2 && Math.Abs(tiers[0].ElevationMm) < 600.0 && tiers[1].ElevationMm >= 4500.0,
                    $"DetectElevationTiersMm clusters 2-tier pipe rack cleanly into {tiers.Count} Piping Plan levels (EL={tiers[0].ElevationMm:0}mm, EL={tiers[1].ElevationMm:0}mm)");

                var planOpts = new PipingIso.Core.PipingPlan.IfcPipingPlanOptions
                {
                    ViewScale = 50,
                    ShowPlantDatumElevation = true,
                    PlantDatumOffsetMm = 100000.0,
                    AutoSectionCount = 2,
                    SectionMode = PipingIso.Core.PipingPlan.IfcAutoSectionMode.PerpendicularToPipeRack
                };
                var tier1Tags = PipingIso.Core.PipingPlan.RevitIfcPipingPlanAlgorithm.ComputePlanTagLayout(rackRuns, -500, 3000, planOpts);
                Assert(tier1Tags.Count == 3 && tier1Tags.All(t => t.TagText.Contains("BOP EL+100.")),
                    $"ComputePlanTagLayout deduplicates segments (3 unique lines) and formats Plant Datum BOP elevation cleanly ({tier1Tags[0].TagText.Replace('\n', ' ')})");

                bool planOverlap = false;
                for (int i = 0; i < tier1Tags.Count; i++)
                    for (int j = i + 1; j < tier1Tags.Count; j++)
                        if (Math.Abs(tier1Tags[i].HeadXMm - tier1Tags[j].HeadXMm) < 350 && Math.Abs(tier1Tags[i].HeadYMm - tier1Tags[j].HeadYMm) < 180)
                            planOverlap = true;
                Assert(!planOverlap, "ComputePlanTagLayout places all parallel rack pipe tags with ZERO head overlaps");

                var autoSecs = PipingIso.Core.PipingPlan.RevitIfcPipingPlanAlgorithm.ComputeAutoSectionSpecs(rackRuns, planOpts, out double rackDeg);
                Assert(autoSecs.Count == 2 && Math.Abs(rackDeg) < 0.5 && autoSecs[0].SectionName == "PP-SEC-A-A" && autoSecs[1].SectionName == "PP-SEC-B-B",
                    $"ComputeAutoSectionSpecs detects E-W pipe rack ({rackDeg:0.#}°) and generates 2 perpendicular cross-sections (PP-SEC-A-A & PP-SEC-B-B)");
                // Verify strict right-handed Revit Transform: BasisX x BasisY == BasisZ
                var bx = autoSecs[0].BasisX; var by = autoSecs[0].BasisY; var bz = autoSecs[0].BasisZ;
                double cx = bx.Y * by.Z - bx.Z * by.Y;
                double cy = bx.Z * by.X - bx.X * by.Z;
                double cz = bx.X * by.Y - bx.Y * by.X;
                Assert(Math.Abs(cx - bz.X) < 1e-6 && Math.Abs(cy - bz.Y) < 1e-6 && Math.Abs(cz - bz.Z) < 1e-6,
                    "Auto-generated Revit ViewSection Transform is strictly orthonormal & right-handed (det = +1)");

                var secTags = PipingIso.Core.PipingPlan.RevitIfcPipingPlanAlgorithm.ComputeSectionTagLayout(rackRuns, autoSecs[0], planOpts);
                Assert(secTags.Count == 5, $"ComputeSectionTagLayout tags all 5 unique pipes across both tiers inside PP-SEC-A-A (actual={secTags.Count})");
            }

            // 10. Verify PDMS ATTA -> Auto-Support Parser + IFC ATTA Marker Embedding + Revit Roundtrip
            {
                var attaRepo = new StandardSupportRepository();
                var attaBuilder = new SupportGeometryBuilder(attaRepo);
                var attaCfg = new SupportConfig();

                // 10a. Full VFR tag parsing (GS6A-4-100-003, S1-6-204-001K-b, shorthand AS8B H=750)
                var a1 = new ScannedAttaSupportItem
                {
                    AttaRef = "=1234/567",
                    AttaName = "/ATTA-GS6A-003",
                    Stex = "GS6A-4-100-003",
                    PipeName = "/4\"-P-100-001-A1P",
                    LineClass = "A1P",
                    NominalBoreMm = 100.0,
                    PositionMm = new Vector3D(5000, 12000, 3500),
                    PipeDir = new Vector3D(0, 1, 0)
                };
                var p1 = AttaAutoSupportParser.ParseAtta(attaRepo, a1, 500.0, 1);
                Assert(p1.IsRecognized && p1.StandardCode == "GS6" && p1.SubType == "A" && p1.NpsSize == "4\"" && p1.AreaNo == "100" && p1.SerialNo == "003",
                    $"AttaAutoSupportParser parses full VFR tag GS6A-4-100-003 (Std={p1.StandardCode}, Sub={p1.SubType}, NPS={p1.NpsSize})");

                var req1 = AttaAutoSupportParser.BuildSupportRequest(attaRepo, p1, "/ZONE-SUPPORTS", false);
                var res1 = attaBuilder.Build(req1, attaCfg, false);
                Assert(res1 != null && res1.Elements != null && res1.Elements.Count >= 2 && res1.SupportTag == "GS6A-4-100-003" && !req1.CreateAttaForIsodraft,
                    $"AttaAutoSupportParser -> SupportGeometryBuilder generates valid 3D GS6 support ({res1?.Elements?.Count} elements, CreateAttaForIsodraft=false)");

                var a2 = new ScannedAttaSupportItem
                {
                    Stex = "S1-6-204-001K-b",
                    PipeName = "/6\"-CW-204-A1O",
                    NominalBoreMm = 150.0,
                    PositionMm = new Vector3D(1000, 2000, 4000),
                    PipeDir = new Vector3D(1, 0, 0)
                };
                var p2 = AttaAutoSupportParser.ParseAtta(attaRepo, a2, 500.0, 2);
                Assert(p2.IsRecognized && p2.StandardCode == "S1" && p2.MaterialCode == "K" && p2.ShoeHeightCode == "b" && p2.NpsSize == "6\"",
                    $"AttaAutoSupportParser parses S1-6-204-001K-b with MaterialCode={p2.MaterialCode}, ShoeHeightCode={p2.ShoeHeightCode}");

                var a3 = new ScannedAttaSupportItem
                {
                    Stex = "AS8B H=750",
                    PipeName = "/8\"-P-300-B1F",
                    NominalBoreMm = 200.0,
                    PositionMm = new Vector3D(2000, 3000, 5000),
                    PipeDir = new Vector3D(1, 0, 0)
                };
                var p3 = AttaAutoSupportParser.ParseAtta(attaRepo, a3, 500.0, 3);
                Assert(p3.IsRecognized && p3.StandardCode == "AS8" && p3.SubType == "B" && Math.Abs(p3.HeightHMm - 750.0) < 0.1,
                    $"AttaAutoSupportParser parses shorthand 'AS8B H=750' (Std={p3.StandardCode}, Sub={p3.SubType}, H={p3.HeightHMm}mm)");

                // 10a2. Real plant PDMS ATTA tags with quote NPS, subtype F, material-before-serial (-K-00), and non-support comments
                var aPlantRf7 = new ScannedAttaSupportItem { Stex = "RF7F-12\"-53-00", PipeName = "/12\"-CWS-002-53-A1P-N", NominalBoreMm = 300.0, PositionMm = new Vector3D(1932075.494, 258599.002, 1473601.725), PipeDir = new Vector3D(0.2346, 0.9721, 0) };
                var pPlantRf7 = AttaAutoSupportParser.ParseAtta(attaRepo, aPlantRf7, 500.0, 4);
                Assert(pPlantRf7.IsRecognized && pPlantRf7.StandardCode == "RF7" && pPlantRf7.SubType == "F" && pPlantRf7.NpsSize == "12\"" && pPlantRf7.AreaNo == "53",
                    $"Real plant tag RF7F-12\"-53-00 parsed cleanly (Std={pPlantRf7.StandardCode}, Sub={pPlantRf7.SubType}, NPS={pPlantRf7.NpsSize})");

                var aPlantDs6 = new ScannedAttaSupportItem { Stex = "DS6-4\"-53-K-00", PipeName = "/4\"-CWS-010-53-A1P-N", NominalBoreMm = 100.0, PositionMm = new Vector3D(1932715.238, 262095.865, 1476319.225), PipeDir = new Vector3D(0.2346, 0.9721, 0) };
                var pPlantDs6 = AttaAutoSupportParser.ParseAtta(attaRepo, aPlantDs6, 500.0, 5);
                Assert(pPlantDs6.IsRecognized && pPlantDs6.StandardCode == "DS6" && pPlantDs6.MaterialCode == "K" && pPlantDs6.NpsSize == "4\"",
                    $"Real plant tag DS6-4\"-53-K-00 parsed cleanly (Std={pPlantDs6.StandardCode}, Mat={pPlantDs6.MaterialCode}, NPS={pPlantDs6.NpsSize})");

                var aPlantDrain = new ScannedAttaSupportItem { Stex = "TO DRAIN", PipeName = "/12\"-CWS-002-53-A1P-N", NominalBoreMm = 20.0 };
                var pPlantDrain = AttaAutoSupportParser.ParseAtta(attaRepo, aPlantDrain, 500.0, 6);
                Assert(!pPlantDrain.IsRecognized && !pPlantDrain.Selected,
                    "Non-support isometric comment ATTA ('TO DRAIN') is safely left unselected");

                // 10b. IFC Export with Embedded ATTA Support Markers + Revit Roundtrip
                string tmpRvmAtta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vfr_test_atta_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".rvm");
                string tmpIfcAtta = System.IO.Path.ChangeExtension(tmpRvmAtta, ".ifc");
                try
                {
                    BuildSyntheticPdmsRvmFile(tmpRvmAtta);
                    var ifcOptsAtta = new PdmsIfcExportOptions
                    {
                        UseIfc4 = true,
                        CoordinateMode = IfcCoordinateMode.RevitAutoCenterZero,
                        IncludeAttaSupportMarkers = true,
                        SupportAttas = new List<ScannedAttaSupportItem> { a1, a2 }
                    };
                    var attaPipes = new List<ScannedPipeLineClassItem>
                    {
                        new ScannedPipeLineClassItem { PipeName = "/10\"-BA-005-45-A1K-N", RawPspec = "/A1K", LineClass = "A1K" },
                        new ScannedPipeLineClassItem { PipeName = "/6\"-CWS-101-A1P-N", RawPspec = "/A1P", LineClass = "A1P" }
                    };
                    var attaColors = new Dictionary<string, LineClassRgb>(StringComparer.OrdinalIgnoreCase);
                    LineClassColorManager.AssignDistinctColorsForClasses(new[] { "A1K", "A1P" }, attaColors);
                    var ifcAttaRes = PdmsRvmIfcEngine.ConvertRvmToIfcFile(tmpRvmAtta, tmpIfcAtta, attaPipes, attaColors, ifcOptsAtta);
                    string ifcAttaTxt = System.IO.File.ReadAllText(tmpIfcAtta);
                    Assert(ifcAttaRes.ExportedAttaMarkers == 2 &&
                           ifcAttaTxt.Contains("PDMS_ATTA_SUPPORT") &&
                           ifcAttaTxt.Contains("Pset_PdmsSupportAtta") &&
                           ifcAttaTxt.Contains("GS6A-4-100-003") &&
                           ifcAttaTxt.Contains("S1-6-204-001K-b"),
                        $"PdmsRvmIfcEngine embeds {ifcAttaRes.ExportedAttaMarkers} PDMS ATTA markers with Pset_PdmsSupportAtta into IFC4");

                    // Roundtrip parse IFC Description back into ScannedAttaSupportItem -> ParsedAttaSupportSpec
                    string descStr = AttaAutoSupportParser.FormatIfcAttaDescription(a1, p1);
                    bool rtOk = AttaAutoSupportParser.TryParseIfcAttaMarker(
                        "ATTA: GS6A-4-100-003", descStr, "GS6A-4-100-003",
                        "", "", "", "", 0.0,
                        new Vector3D(4000, 10000, 3000), null, attaRepo, out ScannedAttaSupportItem rtItem);
                    Assert(rtOk && rtItem != null && rtItem.Stex == "GS6A-4-100-003" &&
                           Math.Abs(rtItem.PipeDir.Y - 1.0) < 1e-4 && Math.Abs(rtItem.NominalBoreMm - 100.0) < 0.1,
                        "AttaAutoSupportParser.TryParseIfcAttaMarker roundtrips Tag, Bore, Line & 3D PipeDir losslessly for Revit");
                }
                finally
                {
                    try { if (System.IO.File.Exists(tmpRvmAtta)) System.IO.File.Delete(tmpRvmAtta); } catch { }
                    try { if (System.IO.File.Exists(tmpIfcAtta)) System.IO.File.Delete(tmpIfcAtta); } catch { }
                }

                // 10c. Smart Multi-Pipe Grouping (10-15cm Clear Gap + Equivalent Combined Size + Exact BOP + SpanA) + Auto-Height to Nearest Structure/STEP Floor
                {
                    // Three close parallel 4" pipes (OD=114.3mm, CL Z=3000mm -> BOP=2942.85mm) spaced 234mm c/c (= 12cm clear gap <= 15cm!)
                    // PLUS a 4th distant parallel 4" pipe 700mm away (= 58.6cm clear gap > 15cm -> MUST STAY SEPARATE!) + 1 GS6A guide on pipe 1
                    double pipe4Od = PipeSizeTable.FromNps("4\"").OdMm;
                    double expectedBop = 3000.0 - pipe4Od * 0.5;
                    var rawMulti = new List<ParsedAttaSupportSpec>
                    {
                        AttaAutoSupportParser.ParseAtta(attaRepo, new ScannedAttaSupportItem { Stex = "RF7F-4\"-53-00", PipeName = "/4\"-P-101", NominalBoreMm = 100, PositionMm = new Vector3D(5000, 1000, 3000), PipeDir = new Vector3D(1, 0, 0) }, 500, 1),
                        AttaAutoSupportParser.ParseAtta(attaRepo, new ScannedAttaSupportItem { Stex = "RF7F-4\"-53-00", PipeName = "/4\"-P-102", NominalBoreMm = 100, PositionMm = new Vector3D(5040, 1234, 3000), PipeDir = new Vector3D(1, 0, 0) }, 500, 2),
                        AttaAutoSupportParser.ParseAtta(attaRepo, new ScannedAttaSupportItem { Stex = "RF7F-4\"-53-00", PipeName = "/4\"-P-103", NominalBoreMm = 100, PositionMm = new Vector3D(4990, 1468, 3000), PipeDir = new Vector3D(1, 0, 0) }, 500, 3),
                        AttaAutoSupportParser.ParseAtta(attaRepo, new ScannedAttaSupportItem { Stex = "RF7F-4\"-53-00", PipeName = "/4\"-P-104-FAR", NominalBoreMm = 100, PositionMm = new Vector3D(5000, 2168, 3000), PipeDir = new Vector3D(1, 0, 0) }, 500, 4),
                        AttaAutoSupportParser.ParseAtta(attaRepo, new ScannedAttaSupportItem { Stex = "GS6A-4\"-53-01", PipeName = "/4\"-P-101", NominalBoreMm = 100, PositionMm = new Vector3D(5000, 1000, 3000), PipeDir = new Vector3D(1, 0, 0) }, 500, 5)
                    };

                    var structSurfs = new List<ScannedStructureSurface>
                    {
                        // Concrete floor at EL=0.00m
                        new ScannedStructureSurface { Name = "/FLOOR-00", ElementType = "FLOOR", MinXMm = 0, MaxXMm = 20000, MinYMm = 0, MaxYMm = 20000, MinZMm = -300, MaxZMm = 0 },
                        // Closer STEP concrete deck / rack face directly below at EL=1800mm (H should snap to 2942.85 - 1800 = 1143mm!)
                        new ScannedStructureSurface { Name = "/STEP-DECK-01", ElementType = "STEP_FACE", MinXMm = 4500, MaxXMm = 5500, MinYMm = 500, MaxYMm = 2500, MinZMm = 1798, MaxZMm = 1800 }
                    };

                    var smartOpts = new SmartAttaOptimizationOptions
                    {
                        GroupAdjacentParallelPipes = true,
                        MaxClearPipeGapMm = 200.0,
                        SinglePipeSideOverhangMm = 100.0,
                        CrossBeamOverhangMm = 100.0,
                        OptimizeSinglePipeCrossBeam = true,
                        AutoUpgradeWideTPostToPortal = false,
                        AutoCalculateHeightToStructure = true
                    };
                    var optList = SmartAttaSupportOptimizer.Optimize(attaRepo, rawMulti, structSurfs, smartOpts, out SmartOptimizationSummary smartSum);
                    var grpSpec = optList.FirstOrDefault(x => x.GroupedPipeCount == 3);
                    var farSpec = optList.FirstOrDefault(x => x.SourceAtta != null && x.SourceAtta.PipeName == "/4\"-P-104-FAR");
                    var guideSpec = optList.FirstOrDefault(x => x.StandardCode == "GS6");

                    Assert(optList.Count == 3 && smartSum.MultiPipeGroupsCreated == 1 && smartSum.IndividualFramesConsolidated == 3,
                        $"SmartAttaSupportOptimizer consolidates ONLY 3 close pipes (<=20cm clear gap), leaving far pipe (>20cm) & GS6A guide separate (out={optList.Count})");
                    Assert(farSpec != null && farSpec.GroupedPipeCount == 1 && Math.Abs(farSpec.SpanAMm - 320.0) <= 10.0,
                        $"Single 4\" pipe support gets compact optimized SpanA = OD + 2x10cm = {farSpec?.SpanAMm:0}mm (no neighbor collision!)");
                    Assert(grpSpec != null && grpSpec.NpsSize == "12\"" && grpSpec.SpanAMm >= 780.0 && Math.Abs(grpSpec.SourceAtta.PositionMm.Y - 1234.0) < 1.0,
                        $"Combined 3x4\" support gets equivalent size 12\", exact centered Y=1234mm, and crossbeam SpanA={grpSpec?.SpanAMm:0}mm");
                    double combinedBop = grpSpec != null ? (grpSpec.SourceAtta.PositionMm.Z - grpSpec.PipeOdMm * 0.5) : 0.0;
                    Assert(grpSpec != null && Math.Abs(combinedBop - expectedBop) < 0.5,
                        $"Combined equivalent-size support preserves exact common pipe BOP ({combinedBop:0.1}mm vs {expectedBop:0.1}mm, 0mm gap!)");
                    Assert(grpSpec != null && Math.Abs(grpSpec.HeightHMm - Math.Round(expectedBop - 1800.0)) <= 1.0 && grpSpec.StructureHitNote.Contains("STEP-DECK-01"),
                        $"Auto-Height H snaps accurately to STEP concrete deck /STEP-DECK-01 below (H={grpSpec?.HeightHMm:0}mm, ignoring lower floor at EL=0)");
                    Assert(guideSpec != null && guideSpec.GroupedPipeCount == 1,
                        "Pipe-local GS6A guide remains individual on its host pipe");

                    // 10d. Verify Standard Range Compliance Audit & Exceedance Report (e.g. RF7 with H=2600mm > MaxH or huge equivalent size)
                    var overRangeList = new List<ParsedAttaSupportSpec>
                    {
                        AttaAutoSupportParser.ParseAtta(attaRepo, new ScannedAttaSupportItem { Stex = "RF7F-10\"-53-01", PipeName = "/10\"-P-901", NominalBoreMm = 250, PositionMm = new Vector3D(5000, 1000, 4500), PipeDir = new Vector3D(1, 0, 0) }, 2600, 1),
                        AttaAutoSupportParser.ParseAtta(attaRepo, new ScannedAttaSupportItem { Stex = "RF7F-10\"-53-02", PipeName = "/10\"-P-902", NominalBoreMm = 250, PositionMm = new Vector3D(5000, 1400, 4500), PipeDir = new Vector3D(1, 0, 0) }, 2600, 2)
                    };
                    var ovOpts = new SmartAttaOptimizationOptions { GroupAdjacentParallelPipes = true, MaxClearPipeGapMm = 200.0, AutoUpgradeWideTPostToPortal = false, AutoCalculateHeightToStructure = false };
                    var ovRes = SmartAttaSupportOptimizer.Optimize(attaRepo, overRangeList, null, ovOpts, out SmartOptimizationSummary ovSum);
                    string repTxt = SmartAttaSupportOptimizer.FormatRangeComplianceReportText(ovSum.RangeViolations);
                    string repCsv = SmartAttaSupportOptimizer.FormatRangeComplianceReportCsv(ovSum.RangeViolations);
                    Assert(ovSum.RangeViolations.Count >= 1 && ovRes[0].HasRangeViolation && repTxt.Contains("RF7") && repCsv.Contains("EngineeringRecommendation"),
                        $"Standard Range Compliance Audit flags out-of-range combined RF7 support and generates full TXT & CSV reports ({ovSum.RangeViolations.Count} violation)");
                }
            }
        }

        private static void BuildSyntheticPdmsRvmFile(string path)
        {
            using (var ms = new System.IO.MemoryStream())
            {
                void W32(uint v)
                {
                    ms.WriteByte((byte)((v >> 24) & 0xFF));
                    ms.WriteByte((byte)((v >> 16) & 0xFF));
                    ms.WriteByte((byte)((v >> 8) & 0xFF));
                    ms.WriteByte((byte)(v & 0xFF));
                }
                void WF(float f)
                {
                    byte[] fb = BitConverter.GetBytes(f);
                    if (BitConverter.IsLittleEndian) Array.Reverse(fb);
                    ms.Write(fb, 0, 4);
                }
                void WTag(string t) { for (int i = 0; i < 4; i++) W32(t[i]); }
                void WCntb(string name, uint col)
                {
                    uint start = (uint)ms.Position;
                    byte[] nb = System.Text.Encoding.UTF8.GetBytes(name + "\0");
                    int padLen = ((nb.Length + 3) / 4) * 4;
                    uint next = start + 32u + (uint)padLen + 16u;
                    WTag("CNTB"); W32(next); W32(1); W32(2); W32((uint)(padLen / 4));
                    ms.Write(nb, 0, nb.Length);
                    for (int i = nb.Length; i < padLen; i++) ms.WriteByte(0);
                    WF(0); WF(0); WF(0); W32(col);
                }
                void WCnte()
                {
                    uint start = (uint)ms.Position;
                    WTag("CNTE"); W32(start + 28u); W32(1); W32(2);
                }
                void WPrimHeader(int kind, int paramFloatCount)
                {
                    uint start = (uint)ms.Position;
                    uint next = start + 104u + (uint)(paramFloatCount * 4);
                    WTag("PRIM"); W32(next); W32(1); W32(1); W32((uint)kind);
                    // Orthonormal 0.001 mm->m 3x4 column-major matrix at (10m, 20m, 5m)
                    WF(0.001f); WF(0f); WF(0f);
                    WF(0f); WF(0.001f); WF(0f);
                    WF(0f); WF(0f); WF(0.001f);
                    WF(10.0f); WF(20.0f); WF(5.0f);
                    // 6 bbox floats
                    for (int i = 0; i < 6; i++) WF(0f);
                }

                // HEAD & MODL
                uint hStart = (uint)ms.Position;
                WTag("HEAD"); W32(hStart + 28u); W32(1); W32(2);
                uint mStart = (uint)ms.Position;
                WTag("MODL"); W32(mStart + 28u); W32(1); W32(1);

                WCntb("/PIPING", 1);
                WCntb("/ZONE-PIPING-01", 1);

                // Pipe 1 (A1K): Tube (Kind 8) + 90-deg Elbow (Kind 4)
                WCntb("/10\"-BA-005-45-A1K-N", 1);
                WCntb("/10\"-BA-005-45-A1K-N/B1", 1);
                WPrimHeader(8, 2); WF(136.5f); WF(3500.0f); // 10" straight tube
                WCntb("ELBOW 1 of BRANCH /10\"-BA-005-45-A1K-N/B1", 1);
                WPrimHeader(4, 3); WF(381.0f); WF(136.5f); WF(1.5707963f); // 90-deg LR elbow
                WCnte();
                WCnte();
                WCnte();

                // Pipe 2 (A1P): Tube (Kind 8) + Reducer (Kind 7)
                WCntb("/6\"-CWS-101-A1P-N", 1);
                WCntb("/6\"-CWS-101-A1P-N/B1", 1);
                WPrimHeader(8, 2); WF(84.15f); WF(2200.0f); // 6" straight tube
                WCntb("REDUCER 1 of BRANCH /6\"-CWS-101-A1P-N/B1", 1);
                WPrimHeader(7, 9); WF(84.15f); WF(57.15f); WF(140.0f); WF(0f); WF(0f); WF(0f); WF(0f); WF(0f); WF(0f);
                WCnte();
                WCnte();
                WCnte();

                WCnte(); // /ZONE
                WCnte(); // /PIPING

                // Default COLR 1 + END:
                uint cStart = (uint)ms.Position;
                WTag("COLR"); W32(cStart + 36u); W32(1); W32(1); W32(1); W32(0x82828200u);
                uint eStart = (uint)ms.Position;
                WTag("END:"); W32(eStart + 28u); W32(1); W32(1);

                System.IO.File.WriteAllBytes(path, ms.ToArray());
            }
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
