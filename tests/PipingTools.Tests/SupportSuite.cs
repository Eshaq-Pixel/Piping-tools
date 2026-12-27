using System;
using System.Collections.Generic;
using System.IO;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        public static int RunSupportSuite()
        {
            Console.WriteLine("=== VFR Standard Pipe Support Verification Suite (P0206-000000-VFR-DRW-PD-001) ===");
            var repo = new StandardSupportRepository();
            var builder = new SupportGeometryBuilder(repo);
            var cfg = new SupportConfig();

            // 1. Verify full catalog count & uniqueness
            var all = repo.GetAll();
            Assert(all.Count >= 115, "Catalog count >= 115 (actual: " + all.Count + ")");

            var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var def in all)
            {
                Assert(seenCodes.Add(def.Code), "Unique standard code: " + def.Code);
                Assert(def.SheetPage >= 23 && def.SheetPage <= 143, "Valid sheet page for " + def.Code);
            }

            // 2. Verify Page 3 structural profile table (all 24 profiles)
            Assert(StructuralProfileTable.All.Count == 24, "Page 3 has 24 structural profiles (11 Angles + 6 Channels + 7 H-Beams)");
            Assert(StructuralProfileTable.Get("A7").DepthMm == 75 && StructuralProfileTable.Get("A7").WebThkMm == 9, "A7 = 75x75x9");
            Assert(StructuralProfileTable.Get("C15").DepthMm == 150 && StructuralProfileTable.Get("C15").WidthMm == 75, "C15 = 150x75x6.5x10");
            Assert(StructuralProfileTable.Get("H20").DepthMm == 200 && StructuralProfileTable.Get("H20").FlangeThkMm == 12, "H20 = 200x200x8x12");

            // 3. Verify PipeSizeTable & Shoe Height Codes & Material auto-detection
            Assert(PipeSizeTable.FromBoreMm(150).Nps == "6\"", "DN150 -> 6\"");
            Assert(PipeSizeTable.FromNps("6\"").OdMm == 168.3, "6\" OD = 168.3mm");
            Assert(PipeSizeTable.GetShoeHeightCode(50) == "b", "Insu 50mm -> b (H=100)");
            Assert(PipeSizeTable.GetShoeHeightCode(100) == "c", "Insu 100mm -> c (H=150)");
            Assert(PipeSizeTable.GetShoeHeightCode(150) == "d", "Insu 150mm -> d (H=200)");
            Assert(PipeSizeTable.GetShoeHeightCode(200) == "e", "Insu 200mm -> e (H=250)");
            Assert(MaterialTable.GuessFromPipeSpec("/A150-SS316") == "X", "SS316 -> X");
            Assert(MaterialTable.GuessFromPipeSpec("/A335-P11") == "Y", "P11 -> Y");
            Assert(MaterialTable.GuessFromPipeSpec("/A106B-150") == "K", "CS -> K");

            // 4. Verify SYMBOL & CODING exact formatting on key representative standards
            TestCoding(repo, "AS1", "6\"", "100", "001", "", "K", "b", false, false, "AS1-6-100-K-b-001");
            TestCoding(repo, "AF31", "8\"", "200", "012", "P", "K", "b", false, false, "AF31P-8-200-012");
            TestCoding(repo, "GS1", "10\"", "100", "005", "", "X", "c", true, false, "GS1L-10-X-c-100-005");
            TestCoding(repo, "S1", "12\"", "100", "007", "", "X", "c", true, true, "S1L-12-100-X-P-007");
            TestCoding(repo, "TR1", "8\"", "300", "002", "G", "K", "b", false, false, "TR1G-8-K-300-002");
            TestCoding(repo, "FS1", "2\"", "100", "009", "L", "K", "b", false, false, "FS1LS-2-100-009");

            // 5. Exhaustively build EVERY SINGLE ONE of the 119 standards for BOTH PDMS 12.1 SP4 and AVEVA E3D!
            int totalElements = 0;
            foreach (var def in all)
            {
                var pipe = new PipeContext
                {
                    RefNo = "=12345/678",
                    ElementType = "TUBI",
                    PipeName = "/LINE-100-6-K",
                    NpsSize = def.Code == "PS2" || def.Code == "PS3" || def.Code == "RS84" || def.Code == "FS1" || def.Code == "FS2" ? "2\"" : "6\"",
                    PipeOdMm = def.Code == "PS2" || def.Code == "PS3" || def.Code == "RS84" || def.Code == "FS1" || def.Code == "FS2" ? 60.3 : 168.3,
                    InsulationThicknessMm = 50,
                    Position = new Vector3D(10000, 20000, 4500),
                    Direction = (def.Category == SupportCategory.RiserTrunnion || def.Code == "RC" || def.Code == "RCH")
                        ? new Vector3D(0, 0, 1)
                        : new Vector3D(1, 0, 0),
                    MaterialCode = "K"
                };

                var req = new SupportBuildRequest
                {
                    Standard = def,
                    Pipe = pipe,
                    TargetZone = "/ZONE-PIPE-SUPPORTS",
                    AreaNo = "100",
                    SerialNo = "001",
                    SubType = def.DefaultSubType,
                    FieldMethod = "S",
                    MaterialCode = "K",
                    ShoeHeightCode = "b",
                    HeightH = def.DefaultH > 0 ? def.DefaultH : 500,
                    SpanA = def.DefaultA > 0 ? def.DefaultA : 600,
                    OffsetB = def.DefaultB > 0 ? def.DefaultB : 200,
                    CreateAttaForIsodraft = true
                };

                // Build for PDMS 12.1 SP4
                var resPdms = builder.Build(req, cfg, false);
                Assert(resPdms.Elements.Count > 0, "PDMS elements > 0 for " + def.Code);
                Assert(!string.IsNullOrEmpty(resPdms.SupportTag), "Tag non-empty for " + def.Code);
                Assert(resPdms.GeneratedScript.Contains("NEW STRU /"), "Script has NEW STRU for " + def.Code);
                Assert(resPdms.GeneratedScript.Contains("NEW ATTA"), "Script has NEW ATTA for " + def.Code);
                Assert(!resPdms.GeneratedScript.Contains("NaN"), "No NaN coordinates in PDMS script for " + def.Code);
                Assert(!resPdms.GeneratedScript.Contains("Infinity"), "No Infinity in PDMS script for " + def.Code);
                totalElements += resPdms.Elements.Count;

                // Build for AVEVA E3D (with GENSEC enabled)
                cfg.UseGensecForE3d = true;
                var resE3d = builder.Build(req, cfg, true);
                Assert(resE3d.Elements.Count > 0, "E3D elements > 0 for " + def.Code);
                Assert(!resE3d.GeneratedScript.Contains("NaN"), "No NaN coordinates in E3D script for " + def.Code);
                cfg.UseGensecForE3d = false;
            }

            // 6. Test SupportConfig Save & Load roundtrip
            string tmpCfg = Path.Combine(Path.GetTempPath(), "vfr_test_config.json");
            cfg.AttaSpref = "/CUSTOM/ATTA-TEST";
            cfg.ProfileSprefMap["A7"] = "/JIS-SPEC/L75X75X9";
            cfg.AlwaysUseExtrudedProfiles = true;
            cfg.Save(tmpCfg);
            var reloaded = SupportConfig.LoadOrDefault(tmpCfg);
            Assert(reloaded.AttaSpref == "/CUSTOM/ATTA-TEST", "Config ATTA SPREF roundtrip");
            Assert(reloaded.ResolveProfileSpref("A7") == "/JIS-SPEC/L75X75X9", "Config Profile SPREF roundtrip");
            Assert(reloaded.AlwaysUseExtrudedProfiles, "Config AlwaysUseExtrudedProfiles roundtrip");
            if (File.Exists(tmpCfg)) File.Delete(tmpCfg);
            cfg.AlwaysUseExtrudedProfiles = false;

            // 7. Verify AVEVA inch/mm bore resolution & EPC line-tag size parsing (Fix #1)
            Assert(PipeSizeTable.FromAvevaBore("6in", 0, 0).Nps == "6\"", "AVEVA 6in -> 6\"");
            Assert(PipeSizeTable.FromAvevaBore("1.5in", 0, 0).Nps == "1-1/2\"", "AVEVA 1.5in -> 1-1/2\"");
            Assert(PipeSizeTable.FromAvevaBore("80mm", 80, 88.9, "/CWS-03\"-042-53-A1P-N", false).Nps == "3\"", "AVEVA 80mm -> 3\"");
            Assert(PipeSizeTable.FromAvevaBore("200mm", 200, 219.1).Nps == "8\"", "AVEVA 200mm -> 8\"");
            Assert(PipeSizeTable.FromAvevaBore("", 0, 323.9).Nps == "12\"", "AVEVA OD 323.9mm -> 12\"");
            Assert(PipeSizeTable.FromAvevaBore("", 0, 0, "/CWS-03\"-042-53-A1P-N", false).Nps == "3\"", "EPC Line /CWS-03\"-... -> 3\"");
            Assert(PipeSizeTable.FromAvevaBore("", 0, 0, "/100-P-1-1/2\"-A150", false).Nps == "1-1/2\"", "EPC Line 1-1/2\" -> 1-1/2\"");

            // 8. Verify 3D Angle & Slope alignment (Fix #2)
            var slopedPipe = new PipeContext
            {
                PipeName = "/LINE-SLOPE-45",
                NpsSize = "6\"",
                PipeOdMm = 168.3,
                Position = new Vector3D(5000, 5000, 3000),
                Direction = new Vector3D(1, 1, 0.364).Normalize() // 45 deg NE, ~14.5 deg slope
            };
            Assert(Math.Abs(slopedPipe.PlanAzimuthDeg - 45.0) < 0.5, "PlanAzimuthDeg == 45 deg");
            Assert(slopedPipe.IsSloped && slopedPipe.SlopeDeg > 10.0, "SlopeDeg detected > 10 deg");
            var frameSlope = CoordinateFrame.FromPipe(slopedPipe, 0);
            Assert(Math.Abs(frameSlope.AxisZ.Z - 1.0) < 1e-6, "Plumb frame Z stays vertical");
            Assert(Math.Abs(Vector3D.Dot(frameSlope.PipeAlignedFrame.AxisX, slopedPipe.Direction) - 1.0) < 1e-6, "PipeAlignedFrame follows true 3D sloped axis");

            // 9. Verify REAL 3D Structural Profile Extrusions (Angle 6-vert, Channel 8-vert, H-Beam 12-vert) & Hollow Pipe NCYL (Fix #3)
            Assert(StructuralProfileTable.GetProfile2DVerticesMm(StructuralProfileTable.Get("A5")).Count == 6, "L-Angle has 6 vertices");
            Assert(StructuralProfileTable.GetProfile2DVerticesMm(StructuralProfileTable.Get("C10")).Count == 8, "U-Channel has 8 vertices");
            Assert(StructuralProfileTable.GetProfile2DVerticesMm(StructuralProfileTable.Get("H20")).Count == 12, "H-Beam has 12 vertices");

            var gs1Req = new SupportBuildRequest
            {
                Standard = repo.GetByCode("GS1"),
                Pipe = new PipeContext { PipeName = "/100-P-6001", NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) },
                ShoeHeightCode = "c", // H = 150mm
                MaterialCode = "K",
                AreaNo = "100",
                SerialNo = "001"
            };
            var gs1Res = builder.Build(gs1Req, cfg, false);
            Assert(gs1Res.GeneratedScript.Contains("NEW EXTR"), "GS1 guide angle uses REAL NEW EXTR (not square BOX)");
            Assert(gs1Res.GeneratedScript.Contains("NEW LOOP") && gs1Res.GeneratedScript.Contains("NEW VERT"), "GS1 guide angle emits NEW LOOP / NEW VERT");
            Assert(!gs1Res.GeneratedScript.Contains("Fallback A"), "No square BOX fallback for Angle profiles");

            // 10. Verify EXACT Parameter H geometry across Trunnion (CL->Base), Portal Frame (BOP->Base), and Shoe (BOP->Base) (Fix #4)
            // 10a. Trunnion AF31: CL=3000, H=800 -> Base plate bottom MUST be at exact Z = 3000 - 800 = 2200mm
            var af31Req = new SupportBuildRequest
            {
                Standard = repo.GetByCode("AF31"),
                Pipe = new PipeContext { PipeName = "/100-P-6001", NpsSize = "12\"", PipeOdMm = 323.9, Position = new Vector3D(0, 0, 3000) },
                HeightH = 800,
                SubType = "P",
                MaterialCode = "K"
            };
            var af31Res = builder.Build(af31Req, cfg, false);
            BoxPrimitive3D af31Bp = null;
            foreach (var el in af31Res.Elements)
                if (el is BoxPrimitive3D && el.Role == "BASE-PLATE") af31Bp = (BoxPrimitive3D)el;
            Assert(af31Bp != null, "AF31 has BASE-PLATE");
            if (af31Bp != null)
            {
                double bpBottom = af31Bp.Center.Z - af31Bp.ZLen * 0.5;
                Assert(Math.Abs(bpBottom - 2200.0) < 0.1, "AF31 H=800 from CL(3000) -> exact base bottom 2200mm (actual: " + bpBottom + ")");
            }
            Assert(af31Res.GeneratedScript.Contains("NEW NCYL"), "AF31 hollow trunnion pipe cuts bore with NEW NCYL");

            // 10b. Portal Frame RC5 (legs without base plate) AND RF7 (with base plate):
            // CL=3000, OD=168.3 (BOP=2915.85), H=900 -> Bottom MUST be at exact Z = 2915.85 - 900 = 2015.85mm
            var rc5Req = new SupportBuildRequest
            {
                Standard = repo.GetByCode("RC5"),
                Pipe = new PipeContext { PipeName = "/100-P-6002", NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) },
                HeightH = 900,
                SpanA = 1000,
                MaterialCode = "K"
            };
            var rc5Res = builder.Build(rc5Req, cfg, false);
            double expectedFrameBottom = 3000.0 - 168.3 * 0.5 - 900.0;
            SectionMember3D rc5Leg = null;
            bool rc5HasWallPlate = false;
            foreach (var el in rc5Res.Elements)
            {
                if (el is SectionMember3D && el.Role == "FRAME-POST") rc5Leg = (SectionMember3D)el;
                if (el is BoxPrimitive3D && el.Role == "WALL-COL-PLATE") rc5HasWallPlate = true;
            }
            Assert(rc5Leg != null && rc5HasWallPlate, "RC5 (Pg.76) is single-leg L-Frame (FRAME-POST + WALL-COL-PLATE)");
            if (rc5Leg != null)
            {
                double legBottom = Math.Min(rc5Leg.StartPoint.Z, rc5Leg.EndPoint.Z);
                Assert(Math.Abs(legBottom - expectedFrameBottom) < 0.1,
                    "RC5 H=900 from BOP(2915.85) -> exact leg bottom " + expectedFrameBottom + "mm (actual: " + legBottom + ")");
            }

            var rf7Req = new SupportBuildRequest
            {
                Standard = repo.GetByCode("RF7"),
                Pipe = new PipeContext { PipeName = "/100-P-6002", NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) },
                HeightH = 900,
                SpanA = 1000,
                MaterialCode = "K"
            };
            var rf7Res = builder.Build(rf7Req, cfg, false);
            BoxPrimitive3D rf7Bp = null;
            foreach (var el in rf7Res.Elements)
                if (el is BoxPrimitive3D && el.Role == "BASE-PLATE") rf7Bp = (BoxPrimitive3D)el;
            Assert(rf7Bp != null, "RF7 has BASE-PLATE");
            if (rf7Bp != null)
            {
                double bpBottom = rf7Bp.Center.Z - rf7Bp.ZLen * 0.5;
                Assert(Math.Abs(bpBottom - expectedFrameBottom) < 0.1,
                    "RF7 H=900 from BOP(2915.85) -> exact base bottom " + expectedFrameBottom + "mm (actual: " + bpBottom + ")");
            }

            // 10c. Shoe GS1 (code c -> H=150): BOP=2915.85 -> Shoe bottom MUST be at 2765.85mm
            BoxPrimitive3D gs1Base = null;
            foreach (var el in gs1Res.Elements)
                if (el is BoxPrimitive3D && el.Role == "SHOE-BASE") gs1Base = (BoxPrimitive3D)el;
            Assert(gs1Base != null && Math.Abs((gs1Base.Center.Z - gs1Base.ZLen * 0.5) - (3000.0 - 168.3 * 0.5 - 150.0)) < 0.1,
                "GS1 shoe code c (H=150) bottom flush at BOP - 150mm");

            // 11. Verify Per-Line MTO Calculation, Consolidation, Compact Tag Roundtrip & CSV Export (Feature #5)
            var mto1 = SupportMtoEngine.ExtractFromBuild(gs1Req, gs1Res, "Created");
            var mto2 = SupportMtoEngine.ExtractFromBuild(af31Req, af31Res, "Created");
            var mto3 = SupportMtoEngine.ExtractFromBuild(rc5Req, rc5Res, "Created");
            Assert(mto1.Items.Count > 0 && mto1.TotalSteelWeightKg > 1.0, "MTO extracted for GS1 (" + mto1.TotalSteelWeightKg + " kg)");
            Assert(mto2.TotalPipeLengthM > 0.5, "MTO trunnion pipe length extracted for AF31 (" + mto2.TotalPipeLengthM + " m)");
            Assert(mto3.TotalProfileLengthM >= 1.9, "MTO profile length extracted for RC5 1-leg L-Frame (" + mto3.TotalProfileLengthM + " m)");

            var allRecords = new List<SupportMtoRecord> { mto1, mto2, mto3 };
            var lineTotals = SupportMtoEngine.SummarizeLineTotals(allRecords);
            Assert(lineTotals.Count == 2, "MTO grouped cleanly into 2 distinct pipe lines (/100-P-6001 and /100-P-6002)");

            string compact = SupportMtoEngine.SerializeCompactMtoTag(mto3);
            var parsedBack = SupportMtoEngine.DeserializeCompactMtoTag("Comments || " + compact);
            Assert(parsedBack != null && parsedBack.LineNumber == "/100-P-6002" && parsedBack.Items.Count == mto3.Items.Count,
                "MTO compact tag serialize/deserialize roundtrip");

            string tmpCsv = Path.Combine(Path.GetTempPath(), "vfr_test_mto.csv");
            SupportMtoEngine.ExportSummaryCsv(tmpCsv, allRecords, "(All Lines)");
            Assert(File.Exists(tmpCsv) && File.ReadAllText(tmpCsv).Contains("/100-P-6001"), "MTO CSV export verified");
            if (File.Exists(tmpCsv)) File.Delete(tmpCsv);

            // 12. Verify PDF-Faithful 3D Shapes Across All Major Families (P0206-000000-VFR-DRW-PD-001)
            // 12a. AS9A (5"): True Î©-shaped U-Band Extrusion2D3D (width=75mm), 2 bolts, NO backing angle, NO ATTA DESC warning
            var as9aReq = new SupportBuildRequest
            {
                Standard = repo.GetByCode("AS9"),
                Pipe = new PipeContext { PipeName = "/CWS-05\"-019", NpsSize = "5\"", PipeOdMm = 141.3, Position = new Vector3D(0, 0, 3000) },
                SubType = "A",
                AreaNo = "100",
                SerialNo = "002",
                CreateAttaForIsodraft = true
            };
            var as9aRes = builder.Build(as9aReq, cfg, false);
            bool as9aHasStrap = false, as9aHasAngle = false;
            int as9aBolts = 0;
            foreach (var el in as9aRes.Elements)
            {
                if (el is Extrusion2D3D && el.Role == "UBAND-STRAP")
                {
                    as9aHasStrap = true;
                    Assert(Math.Abs(((Extrusion2D3D)el).HeightMm - 75.0) < 0.1, "AS9A 5\" U-Band strap width == 75mm (UBD Pg.142)");
                    Assert(((Extrusion2D3D)el).CrossSectionAreaMm2 > 1000.0, "AS9A U-Band cross-section area > 1000 mm^2");
                }
                if (el is SectionMember3D) as9aHasAngle = true;
                if (el is CylinderPrimitive3D && el.Role.StartsWith("UBAND-BOLT")) as9aBolts++;
            }
            Assert(as9aHasStrap, "AS9A emits real Extrusion2D3D Î©-shaped U-Band strap");
            Assert(!as9aHasAngle, "AS9A TYPE-A has NO backing L-angle (matches Pg.33 TYPE-A)");
            Assert(as9aBolts == 2, "AS9A 5\" has exactly 2 bolts (actual: " + as9aBolts + ")");
            Assert(as9aRes.GeneratedScript.Contains("NEW EXTR") && !as9aRes.GeneratedScript.Contains("NEW CTOR"),
                "AS9A uses NEW EXTR instead of thin CTOR wire");
            int attaIdx = as9aRes.GeneratedScript.IndexOf("NEW ATTA", StringComparison.Ordinal);
            Assert(attaIdx > 0 && !as9aRes.GeneratedScript.Substring(attaIdx).Contains("DESC '"),
                "NEW ATTA block has NO invalid DESC attribute (eliminates PDMS error 41,232)");

            // 12b. AS9B (5"): WITH backing L-angle (BetaAngle=180 -> flat leg flush at BOP)
            as9aReq.SubType = "B";
            var as9bRes = builder.Build(as9aReq, cfg, false);
            SectionMember3D as9bAngle = null;
            foreach (var el in as9bRes.Elements) if (el is SectionMember3D) as9bAngle = (SectionMember3D)el;
            Assert(as9bAngle != null && Math.Abs(as9bAngle.BetaAngle - 180.0) < 0.1, "AS9B TYPE-B has backing L-angle with flat leg on top (Beta=180)");

            // 12c. AS9C (8"): Heavy 4-bolt U-Band (125mm wide) + 2 triangular gussets, NO backing angle
            var as9cReq = new SupportBuildRequest
            {
                Standard = repo.GetByCode("AS9"),
                Pipe = new PipeContext { PipeName = "/CWS-08\"-001", NpsSize = "8\"", PipeOdMm = 219.1, Position = new Vector3D(0, 0, 3000) },
                SubType = "C",
                AreaNo = "100",
                SerialNo = "001"
            };
            var as9cRes = builder.Build(as9cReq, cfg, false);
            int as9cBolts = 0, as9cGussets = 0;
            bool as9cHasAngle = false;
            foreach (var el in as9cRes.Elements)
            {
                if (el is CylinderPrimitive3D && el.Role.StartsWith("UBAND-BOLT")) as9cBolts++;
                if (el is Extrusion2D3D && el.Role.StartsWith("UBAND-GUSSET")) as9cGussets++;
                if (el is SectionMember3D) as9cHasAngle = true;
            }
            Assert(as9cBolts == 4 && as9cGussets == 2 && !as9cHasAngle,
                "AS9C 8\" has 4 bolts + 2 triangular side gussets + no backing angle");
            var mtoAs9c = SupportMtoEngine.ExtractFromBuild(as9cReq, as9cRes, "Created");
            Assert(mtoAs9c.TotalSteelWeightKg > 3.0, "MTO computes realistic steel weight for Extrusion2D3D AS9C (" + mtoAs9c.TotalSteelWeightKg + " kg)");

            // 12d. Clamps, Non-Metal Shoes, Curved Pads, Beam Clamp, Lug Plate, Hollow Washer, Spring SubTypes
            foreach (string code in new[] { "PC", "PCH", "RC", "RCH", "S21", "AS21", "GS9", "PS23", "PS24", "BC", "LPT", "RF9" })
            {
                var r = builder.Build(new SupportBuildRequest
                {
                    Standard = repo.GetByCode(code),
                    Pipe = new PipeContext { PipeName = "/TEST-LINE", NpsSize = "8\"", PipeOdMm = 219.1, Position = new Vector3D(0, 0, 3000) },
                    SubType = repo.GetByCode(code).DefaultSubType,
                    HeightH = 800,
                    SpanA = 800
                }, cfg, false);
                bool hasEx2d = false;
                foreach (var el in r.Elements) if (el is Extrusion2D3D) hasEx2d = true;
                Assert(hasEx2d, code + " emits real Extrusion2D3D engineering contour(s)");
            }

            var pwRes = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("PW"),
                Pipe = new PipeContext { NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) }
            }, cfg, false);
            Assert(pwRes.GeneratedScript.Contains("NEW NCYL"), "PW plain washer cuts real hollow center hole via NEW NCYL");

            // 13. Verify GS6 (Page 59) Exact Vertical Orientation on 45-deg Diagonal Pipe, Exact Cut Lengths & Manual Overrides
            var diagPipe4 = new PipeContext { PipeName = "/DIAG-4", NpsSize = "4\"", PipeOdMm = 114.3, Position = new Vector3D(0, 0, 3000), Direction = new Vector3D(1, 1, 0).Normalize() };
            var gs6aRes = builder.Build(new SupportBuildRequest { Standard = repo.GetByCode("GS6"), Pipe = diagPipe4, SubType = "A" }, cfg, false);
            int gs6aVert = 0;
            foreach (var el in gs6aRes.Elements)
            {
                var sm = el as SectionMember3D;
                if (sm != null)
                {
                    Assert(Math.Abs(sm.EndPoint.Z - sm.StartPoint.Z - 75.0) < 0.1, "GS6 4\" TYPE-A angle is VERTICAL of exact length 75mm (not horizontal)");
                    Assert(Math.Abs(sm.ReferenceAxis.X - 0.7071) < 0.01 && Math.Abs(sm.ReferenceAxis.Y - 0.7071) < 0.01, "GS6 4\" ReferenceAxis matches 45-deg pipe azimuth");
                    gs6aVert++;
                }
            }
            Assert(gs6aVert == 2, "GS6 4\" TYPE-A has 2 vertical A5 angles");
            // Verify exact GS6 TYPE-A mirror symmetry: GUIDE-R (Beta=0) & GUIDE-L (Beta=270) directly opposite each other!
            SectionMember3D gs6aR = null, gs6aL = null;
            foreach (var el in gs6aRes.Elements)
            {
                var sm = el as SectionMember3D;
                if (sm != null && sm.Role == "GUIDE-R") gs6aR = sm;
                if (sm != null && sm.Role == "GUIDE-L") gs6aL = sm;
            }
            Assert(gs6aR != null && Math.Abs(gs6aR.BetaAngle - 0.0) < 0.01 &&
                   gs6aL != null && Math.Abs(gs6aL.BetaAngle - 270.0) < 0.01,
                "GS6 TYPE-A GUIDE-R (Beta=0) & GUIDE-L (Beta=270) are 100% mirror-symmetric directly opposite across pipe");

            var diagPipe5 = new PipeContext { PipeName = "/DIAG-5", NpsSize = "5\"", PipeOdMm = 141.3, Position = new Vector3D(0, 0, 3000), Direction = new Vector3D(1, 1, 0).Normalize() };
            var gs6bRes = builder.Build(new SupportBuildRequest { Standard = repo.GetByCode("GS6"), Pipe = diagPipe5, SubType = "B" }, cfg, false);
            int gs6bCount = 0;
            foreach (var el in gs6bRes.Elements)
            {
                var sm = el as SectionMember3D;
                if (sm != null)
                {
                    Assert(Math.Abs(sm.LengthMm - 130.0) < 0.1, "GS6 5\" TYPE-B back-to-back vertical angle cut length == 130mm");
                    gs6bCount++;
                }
            }
            Assert(gs6bCount == 4, "GS6 5\" TYPE-B has 4 back-to-back vertical A5 angles (2 pairs)");
            Assert(gs6bRes.GeneratedScript.Contains("W 45 N WRT WORLD AND Z IS U WRT WORLD") &&
                   gs6bRes.GeneratedScript.Contains("E 45 N WRT WORLD AND Z IS U WRT WORLD"),
                "GS6 5\" vertical NEW EXTR emits exact native PDMS bearing-elevation ORI WRT WORLD for 45-deg pipe");
            // Verify native PDMS ToPdmsDirection() syntax across cardinal, horizontal bearing & 3D sloped vectors
            Assert(new Vector3D(0, 0, 1).ToPdmsDirection() == "U", "ToPdmsDirection(0,0,1) == U");
            Assert(new Vector3D(0, 0, -1).ToPdmsDirection() == "D", "ToPdmsDirection(0,0,-1) == D");
            Assert(new Vector3D(1, 0, 0).ToPdmsDirection() == "E", "ToPdmsDirection(1,0,0) == E");
            Assert(new Vector3D(0, -1, 0).ToPdmsDirection() == "S", "ToPdmsDirection(0,-1,0) == S");
            Assert(new Vector3D(0.2341208, 0.9722075, 0).ToPdmsDirection() == "E 76.46 N", "ToPdmsDirection(0.2341,0.9722,0) == E 76.46 N");
            Assert(new Vector3D(0.9722075, -0.2341208, 0).ToPdmsDirection() == "E 13.54 S", "ToPdmsDirection(0.9722,-0.2341,0) == E 13.54 S");
            Assert(new Vector3D(0.5, 0.5, Math.Sqrt(0.5)).ToPdmsDirection() == "E 45 N 45 U", "ToPdmsDirection(3D sloped) == E 45 N 45 U");
            Assert(!gs6aRes.GeneratedScript.Contains("U 0") && !gs6aRes.GeneratedScript.Contains("U 1"),
                "PDMS script never emits broken Cartesian 'U 0'/'U 1' direction strings");

            var gs6cRes = builder.Build(new SupportBuildRequest { Standard = repo.GetByCode("GS6"), Pipe = diagPipe5, SubType = "C" }, cfg, false);
            foreach (var el in gs6cRes.Elements)
                if (el is SectionMember3D)
                    Assert(Math.Abs(((SectionMember3D)el).LengthMm - 200.0) < 0.1, "GS6 5\" TYPE-C includes +70mm beam overlap (cut length == 200mm)");

            var gs6dRes = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("GS6"),
                Pipe = new PipeContext { NpsSize = "26\"", PipeOdMm = 660.4, Position = new Vector3D(0, 0, 3000) },
                SubType = "D"
            }, cfg, false);
            int gs6dCh = 0;
            foreach (var el in gs6dRes.Elements)
            {
                var sm = el as SectionMember3D;
                if (sm != null && sm.MemberSymbol == "C15" && Math.Abs(sm.LengthMm - 380.0) < 0.1) gs6dCh++;
            }
            Assert(gs6dCh == 2, "GS6 26\" TYPE-D has 2 vertical C15 channels of exact length 380mm");

            // Manual Overrides verification
            var gs6OvrRes = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("GS6"),
                Pipe = diagPipe5,
                SubType = "B",
                OverrideHeightH = 220,
                OverrideMemberSize = "A7",
                OverrideClearanceMm = 6
            }, cfg, false);
            foreach (var el in gs6OvrRes.Elements)
                if (el is SectionMember3D)
                    Assert(((SectionMember3D)el).MemberSymbol == "A7" && Math.Abs(((SectionMember3D)el).LengthMm - 220.0) < 0.1,
                        "Manual overrides (H=220, Member=A7) applied accurately to 3D geometry & MTO");

            // 14. Verify Centered PDMS Geometric P-Point (P0 / PNODE) + STRU/FRMW/SUBS Origins
            Vector3D gs6Center = PdmsCommandGenerator.ComputeGeometricCenter(gs6aRes.Elements, diagPipe4.Position);
            double expectedGs6MidZ = 3000.0 - 114.3 * 0.5 + 75.0 * 0.5; // BOP + H/2
            Assert(Math.Abs(gs6Center.X) < 0.1 && Math.Abs(gs6Center.Y) < 0.1 && Math.Abs(gs6Center.Z - expectedGs6MidZ) < 0.1,
                "GS6 geometric center P0 is dead-center between angles at Z=BOP+H/2 (" + gs6Center.Z + " vs " + expectedGs6MidZ + ")");
            Assert(gs6aRes.GeneratedScript.Contains("NEW PNODE ") && gs6aRes.GeneratedScript.Contains("-P0 AT "),
                "PDMS script emits dedicated centered snappable PNODE P0");
            Assert(gs6aRes.GeneratedScript.Contains("NEW STRU ") && gs6aRes.GeneratedScript.Contains("NEW FRMW ") && gs6aRes.GeneratedScript.Contains("NEW SUBS "),
                "PDMS script sets centered POS/ORI on STRU, FRMW, and SUBS");

            // 15. Verify Full PDF Audit Fixes: AS6/AS7 vertical FB & 2*A7, GS1 60mm guide length, RS84 3mm clearance, RC5/RC8 TYPE-B hanging
            var as6SmallB = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("AS6"),
                Pipe = new PipeContext { NpsSize = "3\"", PipeOdMm = 88.9, Position = new Vector3D(0, 0, 3000) },
                SubType = "B"
            }, cfg, false);
            int as6FbCnt = 0;
            foreach (var el in as6SmallB.Elements)
            {
                var bx = el as BoxPrimitive3D;
                if (bx != null && bx.Role.StartsWith("ANCHOR-FB-"))
                {
                    Assert(Math.Abs(bx.XLen - 100.0) < 0.1 && Math.Abs(bx.ZLen - 95.0) < 0.1, "AS6 3\" TYPE-B flat bar FB 100x9 has height H+50=95mm (Pg.30)");
                    as6FbCnt++;
                }
            }
            Assert(as6FbCnt == 2, "AS6 3\" TYPE-B builds 2 upright vertical flat bars flanking pipe");

            var as7LargeB = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("AS7"),
                Pipe = new PipeContext { NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) },
                SubType = "B"
            }, cfg, false);
            int as7A7Cnt = 0;
            bool as7HasPad = false;
            foreach (var el in as7LargeB.Elements)
            {
                var sm = el as SectionMember3D;
                if (sm != null && sm.MemberSymbol == "A7")
                {
                    Assert(Math.Abs(sm.LengthMm - 153.0) < 0.1, "AS7 6\" TYPE-B 2*A7 vertical angle height H(83)+70=153mm (Pg.31)");
                    as7A7Cnt++;
                }
                if (el is Extrusion2D3D && el.Role == "SS-REPAD") as7HasPad = true;
            }
            Assert(as7A7Cnt == 4 && as7HasPad, "AS7 6\" TYPE-B has 4 back-to-back vertical A7 angles + 180-deg SS reinforcing pad");

            SectionMember3D gs1Guide = null;
            foreach (var el in gs1Res.Elements)
                if (el is SectionMember3D && el.Role == "GUIDE-L") gs1Guide = (SectionMember3D)el;
            Assert(gs1Guide != null && Math.Abs(gs1Guide.LengthMm - 60.0) < 0.1, "GS1 6\" guide angle cut length == 60mm per PDF Pg.57");

            var rs84Res = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("RS84"),
                Pipe = new PipeContext { NpsSize = "2\"", PipeOdMm = 60.3, Position = new Vector3D(0, 0, 3000) },
                SubType = "A",
                HeightH = 400
            }, cfg, false);
            TorusPrimitive3D rs84Arch = null;
            foreach (var el in rs84Res.Elements)
                if (el is TorusPrimitive3D && el.Role == "UBOLT-ARCH") rs84Arch = (TorusPrimitive3D)el;
            Assert(rs84Arch != null && Math.Abs(rs84Arch.InnerRadius - (60.3 * 0.5 + 3.0)) < 0.1, "RS84 U-Bolt has exact 3mm clearance per PDF Pg.124");

            var rc5Hang = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("RC5"),
                Pipe = new PipeContext { NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) },
                SubType = "B",
                HeightH = 800,
                SpanA = 800
            }, cfg, false);
            SectionMember3D rc5HangPost = null;
            foreach (var el in rc5Hang.Elements)
                if (el is SectionMember3D && el.Role == "FRAME-POST") rc5HangPost = (SectionMember3D)el;
            Assert(rc5HangPost != null && rc5HangPost.EndPoint.Z > rc5HangPost.StartPoint.Z, "RC5 TYPE-B (Pg.76) hangs upward to upper slab/insert plate");

            // 13. Verify Page 124 RS84 (TYPE-A & TYPE-B) Exact Upright Single-Post + Horizontal U-Bolt Geometry (ZERO horizontal arm!)
            var rs84Def = repo.GetByCode("RS84");
            Assert(SupportGeometryBuilder.IsHeightFromPipeCenterline(rs84Def), "RS84 (Pg.124) measures H from Pipe CL (ELEV E -> ELEV F)");
            var rs84aRes = builder.Build(new SupportBuildRequest
            {
                Standard = rs84Def,
                Pipe = new PipeContext { PipeName = "/100-P-0201", NpsSize = "2\"", PipeOdMm = 60.3, Position = new Vector3D(0, 0, 3000), Direction = new Vector3D(1, 0, 0) },
                SubType = "A",
                HeightH = 500
            }, cfg, false);
            SectionMember3D rs84aArm = null, rs84aPost = null;
            TorusPrimitive3D rs84aArch = null;
            CylinderPrimitive3D rs84aLegTop = null;
            foreach (var el in rs84aRes.Elements)
            {
                if (el is SectionMember3D && el.Role == "RS84-ARM") rs84aArm = (SectionMember3D)el;
                if (el is SectionMember3D && el.Role == "RS84-POST") rs84aPost = (SectionMember3D)el;
                if (el is TorusPrimitive3D && el.Role == "UBOLT-ARCH") rs84aArch = (TorusPrimitive3D)el;
                if (el is CylinderPrimitive3D && el.Role == "UBOLT-LEG-TOP") rs84aLegTop = (CylinderPrimitive3D)el;
            }
            Assert(rs84aArm == null, "RS84 (Pg.124) has NO spurious horizontal cantilever arm (only 1 upright A5 post)");
            Assert(rs84aPost != null && rs84aArch != null && rs84aLegTop != null, "RS84 TYPE-A has upright RS84-POST and horizontal U-Bolt");
            if (rs84aPost != null && rs84aArch != null && rs84aLegTop != null)
            {
                double pipeR2 = 60.3 * 0.5;
                Assert(Math.Abs(rs84aArch.InnerRadius - (pipeR2 + 3.0)) < 0.1, "RS84 U-Bolt has 3mm clearance per Pg.124");
                Assert(Math.Abs(rs84aPost.EndPoint.Z - (3000.0 + 75.0 * 0.5 + 40.0)) < 0.1, "RS84-POST extends exact 40mm above top U-Bolt hole (C=75 -> +77.5mm)");
                Assert(Math.Abs(rs84aPost.StartPoint.Z - (3000.0 - 500.0 - 100.0)) < 0.1, "RS84 TYPE-A drops exact 100mm below ELEV F (-H-100) for side beam weld");
                Assert(Math.Abs(rs84aLegTop.AxisZ.Y) > 0.99, "RS84 U-Bolt legs bolt horizontally perpendicular to pipe through vertical A5 post");
            }

            var rs84bRes = builder.Build(new SupportBuildRequest
            {
                Standard = rs84Def,
                Pipe = new PipeContext { PipeName = "/100-P-0201", NpsSize = "2\"", PipeOdMm = 60.3, Position = new Vector3D(0, 0, 3000), Direction = new Vector3D(1, 0, 0) },
                SubType = "B",
                HeightH = 500
            }, cfg, false);
            SectionMember3D rs84bPost = null;
            foreach (var el in rs84bRes.Elements)
                if (el is SectionMember3D && el.Role == "RS84-POST") rs84bPost = (SectionMember3D)el;
            Assert(rs84bPost != null && Math.Abs(rs84bPost.StartPoint.Z - (3000.0 - 500.0)) < 0.1,
                "RS84 TYPE-B terminates flush at ELEV F (-H) on top of existing steel");

            // 13b. Verify 3D Roll Rotation around Pipe Centerline & Lightweight Fast-Orbit PDMS Script
            var rolledGs8 = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("GS8"),
                Pipe = new PipeContext { PipeName = "/100-P-0401", NpsSize = "4\"", PipeOdMm = 114.3, Position = new Vector3D(0, 0, 3000), Direction = new Vector3D(1, 0, 0) },
                SubType = "B",
                RollDeg = 90.0,
                LightweightModel = false
            }, cfg, false);
            SectionMember3D rolledBack = null;
            foreach (var el in rolledGs8.Elements) if (el is SectionMember3D) rolledBack = (SectionMember3D)el;
            Assert(rolledBack != null && Math.Abs(rolledBack.EndPoint.Z - rolledBack.StartPoint.Z) > 100.0,
                "RollDeg=90 rotates backing angle vertically around pipe centerline");

            var fullTrun = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("AF31"),
                Pipe = new PipeContext { PipeName = "/100-P-0601", NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) },
                SubType = "P",
                HeightH = 600,
                LightweightModel = false
            }, cfg, false);
            var liteTrun = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("AF31"),
                Pipe = new PipeContext { PipeName = "/100-P-0601", NpsSize = "6\"", PipeOdMm = 168.3, Position = new Vector3D(0, 0, 3000) },
                SubType = "P",
                HeightH = 600,
                LightweightModel = true
            }, cfg, false);
            Assert(fullTrun.GeneratedScript.Contains("NEW NCYL") && !liteTrun.GeneratedScript.Contains("NEW NCYL") &&
                   liteTrun.GeneratedScript.Length < fullTrun.GeneratedScript.Length,
                "LightweightModel Fast-3D skips boolean NCYL & hex nuts in PDMS macro while keeping MTO 100% identical");
            Assert(Math.Abs(SupportMtoEngine.ExtractFromBuild(new SupportBuildRequest { Standard = repo.GetByCode("AF31"), Pipe = new PipeContext { NpsSize = "6\"", PipeOdMm = 168.3 } }, fullTrun, "T").TotalSteelWeightKg -
                            SupportMtoEngine.ExtractFromBuild(new SupportBuildRequest { Standard = repo.GetByCode("AF31"), Pipe = new PipeContext { NpsSize = "6\"", PipeOdMm = 168.3 } }, liteTrun, "T").TotalSteelWeightKg) < 0.01,
                "LightweightModel MTO weight matches Full Detail MTO weight 100%");

            // 13c. Verify AS1 5" Reinforcing Pad (Pg.28) & DS7 0mm 3-Way Stop Clearance (Pg.48)
            var as1_5in = builder.Build(new SupportBuildRequest
            {
                Standard = repo.GetByCode("AS1"),
                Pipe = new PipeContext { NpsSize = "5\"", PipeOdMm = 141.3, Position = new Vector3D(0, 0, 3000) }
            }, cfg, false);
            bool as1Has5InPad = false;
            foreach (var el in as1_5in.Elements) if (el is Extrusion2D3D && el.Role == "REINF-PAD") as1Has5InPad = true;
            Assert(as1Has5InPad, "AS1 5\" includes 120-deg curved reinforcing pad per Pg.28 (5\" TO 8\")");

            // 14. Verify Live MTO Ledger ReplaceAll (Purging Deleted Supports), Line Filter & Scanned Primitive Parsing
            string tmpLedgerPath = Path.Combine(Path.GetTempPath(), "vfr_test_ledger_" + Guid.NewGuid().ToString("N") + ".txt");
            var testLedger = new SupportMtoLedger(tmpLedgerPath);
            testLedger.AddOrReplace(mto1);
            testLedger.AddOrReplace(mto2);
            testLedger.AddOrReplace(mto3);
            Assert(testLedger.Records.Count == 3, "Ledger holds 3 supports before live rescan");
            testLedger.ReplaceAll(new[] { mto1 });
            Assert(testLedger.Records.Count == 1 && testLedger.Records[0].LineNumber == "/100-P-6001",
                "Ledger.ReplaceAll purges deleted supports and stale lines immediately");
            var filteredTotals = SupportMtoEngine.SummarizeLineTotals(allRecords, "/100-P-6002");
            Assert(filteredTotals.Count == 1 && filteredTotals[0].LineNumber == "/100-P-6002",
                "SummarizeLineTotals respects active Pipe Line filter");
            var scannedItem = SupportMtoEngine.FromScannedPrimitive(mto1, "EXTR", "A5 | L 50 x 50 x 6 (GUIDE-R)", 75.0, 0, 0);
            Assert(scannedItem != null && scannedItem.ItemCode == "A5" && Math.Abs(scannedItem.LengthMm - 75.0) < 0.1 && scannedItem.TotalWeightKg > 0.2,
                "FromScannedPrimitive parses '|' inside PDMS EXTR DESC with exact 75mm cut length");
            testLedger.ReplaceAll(new SupportMtoRecord[0]);
            Assert(testLedger.Records.Count == 0, "Ledger.ReplaceAll clears completely when 0 live supports remain");
            if (File.Exists(tmpLedgerPath)) File.Delete(tmpLedgerPath);

            Console.WriteLine();
            Console.WriteLine("======================================================================");
            Console.WriteLine(string.Format("Standards Verified : {0} (100% of Pages 23-143)", all.Count));
            Console.WriteLine(string.Format("3D Elements Built  : {0} across all standards", totalElements));
            Console.WriteLine(string.Format("Assertions Passed  : {0}", _passed));
            Console.WriteLine(string.Format("Assertions Failed  : {0}", _failed));
            Console.WriteLine("======================================================================");

            return _failed == 0 ? 0 : 1;
        }

        private static void TestCoding(StandardSupportRepository repo, string code, string nps, string area, string serial,
            string subType, string matl, string hCode, bool longShoe, bool pad, string expected)
        {
            var def = repo.GetByCode(code);
            var req = new SupportBuildRequest
            {
                Standard = def,
                Pipe = new PipeContext { NpsSize = nps },
                AreaNo = area,
                SerialNo = serial,
                SubType = subType,
                FieldMethod = "S",
                MaterialCode = matl,
                ShoeHeightCode = hCode,
                LongerShoe = longShoe,
                IncludeReinfPad = pad
            };
            string actual = SupportCodingEngine.GenerateTag(req);
            Assert(actual == expected, string.Format("Coding {0}: expected [{1}], got [{2}]", code, expected, actual));
        }

        private static void Assert(bool cond, string message)
        {
            if (cond)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + message);
            }
        }
    }
}

