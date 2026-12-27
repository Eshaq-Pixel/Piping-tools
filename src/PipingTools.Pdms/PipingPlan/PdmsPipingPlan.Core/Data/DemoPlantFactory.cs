using System.Collections.Generic;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.Core.Data
{
    /// <summary>
    /// Realistic EPC Process Unit + 2-Tier Pipe Rack demo model for instant CAD preview,
    /// training, and automated verification of all Piping Plan requirements.
    /// </summary>
    public static class DemoPlantFactory
    {
        public static PlantModelData CreateProcessUnitDemo()
        {
            var m = new PlantModelData
            {
                SourceDescription = "Demo EPC Process Unit 100 (Separator, Heat Exchanger, Pumps & 2-Tier Pipe Rack)"
            };
            m.IncludedZones.AddRange(new[] { "/ZONE-100-PIPING", "/ZONE-100-EQUIPMENT", "/ZONE-100-STEEL", "/ZONE-PIPE-SUPPORTS" });

            // 1. Structural Column Gridlines (Grid 1..5 along East, Grid A..D along North)
            double[] gridE = { 2000, 8000, 14000, 20000 };
            double[] gridN = { 2000, 7500, 11500, 15500 };
            for (int i = 0; i < gridE.Length; i++)
                m.GridLines.Add(new GridLineItem { Label = (i + 1).ToString(), IsEastWest = false, CoordinateMm = gridE[i] });
            for (int i = 0; i < gridN.Length; i++)
                m.GridLines.Add(new GridLineItem { Label = ((char)('A' + i)).ToString(), IsEastWest = true, CoordinateMm = gridN[i] });

            // 2. Pipe Rack Steel Columns & Beams (between Grid B N=7500 and Grid C N=11500, Tiers at TOS +4500 and +6500)
            foreach (double e in gridE)
            {
                foreach (double n in new[] { 7500.0, 11500.0 })
                {
                    m.Structures.Add(new StructuralItem
                    {
                        Name = string.Format("COL-E{0}-N{1}", e, n),
                        Kind = "COLUMN",
                        Profile = "H25",
                        Start = new Point3D(e, n, 0),
                        End = new Point3D(e, n, 7500),
                        BoxMin = new Point3D(e - 125, n - 125, 0),
                        BoxMax = new Point3D(e + 125, n + 125, 7500),
                        TosElevMm = 7500,
                        ZoneName = "/ZONE-100-STEEL"
                    });
                }

                // Transverse Rack Bent Beams at Tier 1 (TOS +4500) & Tier 2 (TOS +6500)
                foreach (double tos in new[] { 4500.0, 6500.0 })
                {
                    m.Structures.Add(new StructuralItem
                    {
                        Name = string.Format("BEAM-E{0}-EL{1}", e, tos),
                        Kind = "BEAM",
                        Profile = "H20",
                        Start = new Point3D(e, 7500, tos),
                        End = new Point3D(e, 11500, tos),
                        BoxMin = new Point3D(e - 100, 7500, tos - 200),
                        BoxMax = new Point3D(e + 100, 11500, tos),
                        TosElevMm = tos,
                        ZoneName = "/ZONE-100-STEEL"
                    });
                }
            }

            // Longitudinal Rack Stringers along Grid B and Grid C
            foreach (double n in new[] { 7500.0, 11500.0 })
            {
                m.Structures.Add(new StructuralItem
                {
                    Name = "STRINGER-N" + n,
                    Kind = "BEAM",
                    Profile = "H15",
                    Start = new Point3D(2000, n, 4500),
                    End = new Point3D(20000, n, 4500),
                    BoxMin = new Point3D(2000, n - 75, 4350),
                    BoxMax = new Point3D(20000, n + 75, 4500),
                    TosElevMm = 4500,
                    ZoneName = "/ZONE-100-STEEL"
                });
            }

            // Equipment Maintenance Platform around V-101
            m.Structures.Add(new StructuralItem
            {
                Name = "PLAT-V101",
                Kind = "PLATFORM",
                Profile = "GRATING",
                Start = new Point3D(2500, 2200, 3500),
                End = new Point3D(6800, 6200, 3500),
                BoxMin = new Point3D(2500, 2200, 3450),
                BoxMax = new Point3D(6800, 6200, 3500),
                TosElevMm = 3500,
                ZoneName = "/ZONE-100-STEEL"
            });

            // 3. Equipment + Nozzles
            var v101 = new EquipmentItem
            {
                Name = "/V-101",
                Tag = "V-101",
                Description = "FEED SEPARATOR DRUM",
                Position = new Point3D(4500, 4200, 3200),
                BoxMin = new Point3D(3300, 3000, 600),
                BoxMax = new Point3D(5700, 5400, 6800),
                IsVerticalCylinder = true,
                DiameterMm = 2400,
                LengthMm = 6200,
                TangentElevMm = 1400,
                ZoneName = "/ZONE-100-EQUIPMENT"
            };
            v101.Nozzles.Add(new NozzleItem { Name = "N1", Tag = "N1", Position = new Point3D(4500, 5450, 4700), DirN = 1, BoreMm = 300, NpsSize = "12\"", Rating = "150#" });
            v101.Nozzles.Add(new NozzleItem { Name = "N2", Tag = "N2", Position = new Point3D(5750, 4200, 2400), DirE = 1, BoreMm = 200, NpsSize = "8\"", Rating = "150#" });
            v101.Nozzles.Add(new NozzleItem { Name = "N3", Tag = "N3", Position = new Point3D(4500, 2950, 1200), DirN = -1, BoreMm = 100, NpsSize = "4\"", Rating = "150#" });
            m.Equipment.Add(v101);

            var e201 = new EquipmentItem
            {
                Name = "/E-201",
                Tag = "E-201",
                Description = "SHELL & TUBE FEED EXCHANGER",
                Position = new Point3D(11200, 4200, 2200),
                BoxMin = new Point3D(8800, 3500, 1400),
                BoxMax = new Point3D(13600, 4900, 3000),
                IsHorizontalCylinder = true,
                DiameterMm = 1200,
                LengthMm = 4800,
                OrientationDeg = 0,
                TangentElevMm = 2200,
                ZoneName = "/ZONE-100-EQUIPMENT"
            };
            e201.Nozzles.Add(new NozzleItem { Name = "S1", Tag = "S1", Position = new Point3D(9400, 4200, 2900), DirU = 1, BoreMm = 200, NpsSize = "8\"", Rating = "300#" });
            e201.Nozzles.Add(new NozzleItem { Name = "S2", Tag = "S2", Position = new Point3D(13000, 4200, 2900), DirU = 1, BoreMm = 200, NpsSize = "8\"", Rating = "300#" });
            m.Equipment.Add(e201);

            var p101a = new EquipmentItem
            {
                Name = "/P-101A",
                Tag = "P-101A",
                Description = "PROCESS TRANSFER PUMP A",
                Position = new Point3D(16200, 4200, 1100),
                BoxMin = new Point3D(15400, 3500, 400),
                BoxMax = new Point3D(17000, 4900, 1500),
                DiameterMm = 800,
                LengthMm = 1600,
                ZoneName = "/ZONE-100-EQUIPMENT"
            };
            p101a.Nozzles.Add(new NozzleItem { Name = "SUC", Tag = "N1", Position = new Point3D(15400, 4200, 1100), DirE = -1, BoreMm = 150, NpsSize = "6\"", Rating = "150#" });
            p101a.Nozzles.Add(new NozzleItem { Name = "DIS", Tag = "N2", Position = new Point3D(16200, 4200, 1550), DirU = 1, BoreMm = 100, NpsSize = "4\"", Rating = "300#" });
            m.Equipment.Add(p101a);

            var p101b = new EquipmentItem
            {
                Name = "/P-101B",
                Tag = "P-101B",
                Description = "PROCESS TRANSFER PUMP B (STANDBY)",
                Position = new Point3D(18600, 4200, 1100),
                BoxMin = new Point3D(17800, 3500, 400),
                BoxMax = new Point3D(19400, 4900, 1500),
                DiameterMm = 800,
                LengthMm = 1600,
                ZoneName = "/ZONE-100-EQUIPMENT"
            };
            p101b.Nozzles.Add(new NozzleItem { Name = "SUC", Tag = "N1", Position = new Point3D(17800, 4200, 1100), DirE = -1, BoreMm = 150, NpsSize = "6\"", Rating = "150#" });
            p101b.Nozzles.Add(new NozzleItem { Name = "DIS", Tag = "N2", Position = new Point3D(18600, 4200, 1550), DirU = 1, BoreMm = 100, NpsSize = "4\"", Rating = "300#" });
            m.Equipment.Add(p101b);

            // 4. Process & Utility Pipe Rack Headers (Tier 1 BOP +4600 w/ 100mm shoe, Tier 2 BOP +6600)
            // 16" Process Main Header (Double Line + 50mm Hot Insulation)
            AddPipeRun(m, "16\"-P-1001-A150-H50", "A150", "16\"", 400, 406.4, 50, new Point3D(500, 8400, 4803.2), new Point3D(21500, 8400, 4803.2));
            // 12" Vapor Feed Header (Double Line + 50mm Insulation) -> branches down to V-101 N1
            AddPipeRun(m, "12\"-P-1002-A150-H50", "A150", "12\"", 300, 323.9, 50, new Point3D(500, 9100, 4762.0), new Point3D(21500, 9100, 4762.0));
            AddPipeRun(m, "12\"-P-1002-A150-H50", "A150", "12\"", 300, 323.9, 50, new Point3D(4500, 9100, 4762.0), new Point3D(4500, 5450, 4762.0));
            // 8" Cooling Water Supply (Single Line, Bare)
            AddPipeRun(m, "8\"-CWS-1010-A1P", "A1P", "8\"", 200, 219.1, 0, new Point3D(500, 9750, 4609.5), new Point3D(21500, 9750, 4609.5));
            // 8" Cooling Water Return (Single Line, Bare)
            AddPipeRun(m, "8\"-CWR-1011-A1P", "A1P", "8\"", 200, 219.1, 0, new Point3D(500, 10200, 4609.5), new Point3D(21500, 10200, 4609.5));
            // 6" Steam Header (Tier 2, Hot Insulated 75mm)
            AddPipeRun(m, "6\"-LS-1020-B300-H75", "B300", "6\"", 150, 168.3, 75, new Point3D(500, 10750, 6684.2), new Point3D(21500, 10750, 6684.2));
            // 4" Instrument Air Header (Bare)
            AddPipeRun(m, "4\"-IA-1030-A1P", "A1P", "4\"", 100, 114.3, 0, new Point3D(500, 11150, 4557.2), new Point3D(21500, 11150, 4557.2));

            // Process Lines between Equipment (V-101 -> E-201 -> P-101A/B -> Pipe Rack)
            AddPipeRun(m, "8\"-P-1005-A150-H50", "A150", "8\"", 200, 219.1, 50, new Point3D(5750, 4200, 2400), new Point3D(9400, 4200, 2400));
            AddPipeRun(m, "8\"-P-1005-A150-H50", "A150", "8\"", 200, 219.1, 50, new Point3D(9400, 4200, 2400), new Point3D(9400, 4200, 2900));
            AddPipeRun(m, "6\"-P-1006-A150", "A150", "6\"", 150, 168.3, 0, new Point3D(13000, 4200, 2900), new Point3D(13000, 4200, 1100));
            AddPipeRun(m, "6\"-P-1006-A150", "A150", "6\"", 150, 168.3, 0, new Point3D(13000, 4200, 1100), new Point3D(15400, 4200, 1100));
            AddPipeRun(m, "6\"-P-1006-A150", "A150", "6\"", 150, 168.3, 0, new Point3D(14400, 4200, 1100), new Point3D(14400, 2600, 1100));
            AddPipeRun(m, "6\"-P-1006-A150", "A150", "6\"", 150, 168.3, 0, new Point3D(14400, 2600, 1100), new Point3D(17400, 2600, 1100));
            AddPipeRun(m, "6\"-P-1006-A150", "A150", "6\"", 150, 168.3, 0, new Point3D(17400, 2600, 1100), new Point3D(17400, 4200, 1100));
            AddPipeRun(m, "6\"-P-1006-A150", "A150", "6\"", 150, 168.3, 0, new Point3D(17400, 4200, 1100), new Point3D(17800, 4200, 1100));

            // Pump Discharge 4" rising up to Pipe Rack Header
            AddPipeRun(m, "4\"-P-1008-B300", "B300", "4\"", 100, 114.3, 0, new Point3D(16200, 4200, 1550), new Point3D(16200, 4200, 4800));
            AddPipeRun(m, "4\"-P-1008-B300", "B300", "4\"", 100, 114.3, 0, new Point3D(16200, 4200, 4800), new Point3D(16200, 8400, 4800));
            AddPipeRun(m, "4\"-P-1009-B300", "B300", "4\"", 100, 114.3, 0, new Point3D(18600, 4200, 1550), new Point3D(18600, 4200, 4800));
            AddPipeRun(m, "4\"-P-1009-B300", "B300", "4\"", 100, 114.3, 0, new Point3D(18600, 4200, 4800), new Point3D(18600, 8400, 4800));

            // Sloped 4" Closed Drain Line (SLOPE 1:100) from V-101 N3 to Drain Header
            AddPipeRun(m, "4\"-CD-1050-A1P", "A1P", "4\"", 100, 114.3, 0, new Point3D(4500, 2950, 1200), new Point3D(4500, 1600, 1186));
            AddPipeRun(m, "4\"-CD-1050-A1P", "A1P", "4\"", 100, 114.3, 0, new Point3D(4500, 1600, 1186), new Point3D(12500, 1600, 1106));

            // 5. Valves, Control Valves, Reducers, Elbows, Tees, Flanges
            m.Components.Add(new PipingComponentItem { CompType = "TEE", LineName = "12\"-P-1002-A150-H50", Position = new Point3D(4500, 9100, 4762), DirE = 1, BoreMm = 300, OdMm = 323.9 });
            m.Components.Add(new PipingComponentItem { CompType = "VALV", SubType = "GATE", Tag = "HV-101", LineName = "12\"-P-1002-A150-H50", Position = new Point3D(4500, 7000, 4762), DirN = -1, BoreMm = 300, OdMm = 323.9 });
            m.Components.Add(new PipingComponentItem { CompType = "VALV", SubType = "CONTROL", Tag = "FV-105", LineName = "8\"-P-1005-A150-H50", Position = new Point3D(7600, 4200, 2400), DirE = 1, BoreMm = 200, OdMm = 219.1 });
            m.Components.Add(new PipingComponentItem { CompType = "VALV", SubType = "GATE", Tag = "HV-106A", LineName = "6\"-P-1006-A150", Position = new Point3D(14800, 4200, 1100), DirE = 1, BoreMm = 150, OdMm = 168.3 });
            m.Components.Add(new PipingComponentItem { CompType = "VALV", SubType = "CHECK", Tag = "CV-108", LineName = "4\"-P-1008-B300", Position = new Point3D(16200, 6200, 4800), DirN = 1, BoreMm = 100, OdMm = 114.3 });
            m.Components.Add(new PipingComponentItem { CompType = "VALV", SubType = "GATE", Tag = "HV-108", LineName = "4\"-P-1008-B300", Position = new Point3D(16200, 7100, 4800), DirN = 1, BoreMm = 100, OdMm = 114.3 });
            m.Components.Add(new PipingComponentItem { CompType = "VALV", SubType = "CHECK", Tag = "CV-109", LineName = "4\"-P-1009-B300", Position = new Point3D(18600, 6200, 4800), DirN = 1, BoreMm = 100, OdMm = 114.3 });
            m.Components.Add(new PipingComponentItem { CompType = "VALV", SubType = "BALL", Tag = "HV-150", LineName = "4\"-CD-1050-A1P", Position = new Point3D(8200, 1600, 1149), DirE = 1, BoreMm = 100, OdMm = 114.3 });
            m.Components.Add(new PipingComponentItem { CompType = "REDU", SubType = "ECC-FOB", LineName = "6\"-P-1006-A150", Position = new Point3D(15150, 4200, 1100), DirE = 1, BoreMm = 150, Bore2Mm = 100, OdMm = 168.3 });
            m.Components.Add(new PipingComponentItem { CompType = "INST", SubType = "FE", Tag = "FE-1001", LineName = "16\"-P-1001-A150-H50", Position = new Point3D(11000, 8400, 4803), DirE = 1, BoreMm = 400, OdMm = 406.4 });
            m.Components.Add(new PipingComponentItem { CompType = "ELBO", LineName = "4\"-P-1008-B300", Position = new Point3D(16200, 4200, 4800), IsRiserUp = true, RiserTargetElevMm = 4800, BoreMm = 100, OdMm = 114.3 });
            m.Components.Add(new PipingComponentItem { CompType = "ELBO", LineName = "4\"-P-1009-B300", Position = new Point3D(18600, 4200, 4800), IsRiserUp = true, RiserTargetElevMm = 4800, BoreMm = 100, OdMm = 114.3 });

            // 6. Standard Pipe Supports (P0206-000000-VFR-DRW-PD-001 tags)
            m.Supports.Add(new SupportTagItem { Tag = "AS1-16-100-K-b-001", SupportType = "AS1", LineName = "16\"-P-1001-A150-H50", Position = new Point3D(8000, 8400, 4803) });
            m.Supports.Add(new SupportTagItem { Tag = "GS1-16-K-b-100-002", SupportType = "GS1", LineName = "16\"-P-1001-A150-H50", Position = new Point3D(14000, 8400, 4803) });
            m.Supports.Add(new SupportTagItem { Tag = "S1-12-100-K-003", SupportType = "S1", LineName = "12\"-P-1002-A150-H50", Position = new Point3D(2000, 9100, 4762) });
            m.Supports.Add(new SupportTagItem { Tag = "DS1-12-100-K-b-004", SupportType = "DS1", LineName = "12\"-P-1002-A150-H50", Position = new Point3D(14000, 9100, 4762) });
            m.Supports.Add(new SupportTagItem { Tag = "GS8A-8-100-005", SupportType = "GS8", LineName = "8\"-CWS-1010-A1P", Position = new Point3D(8000, 9750, 4610) });
            m.Supports.Add(new SupportTagItem { Tag = "AF31P-8-100-006", SupportType = "AF31", LineName = "8\"-P-1005-A150-H50", Position = new Point3D(6600, 4200, 2400) });
            m.Supports.Add(new SupportTagItem { Tag = "SF61C-6-K-100-007", SupportType = "SF61", LineName = "6\"-P-1006-A150", Position = new Point3D(13800, 4200, 1100) });
            m.Supports.Add(new SupportTagItem { Tag = "AS9A-4-100-008", SupportType = "AS9", LineName = "4\"-IA-1030-A1P", Position = new Point3D(20000, 11150, 4557) });

            // 7. Tie-in Points
            m.TieIns.Add(new TieInItem { Tag = "TP-01", LineName = "16\"-P-1001-A150-H50", Description = "EXIST. HEADER TIE-IN", Position = new Point3D(1100, 8400, 4803) });
            m.TieIns.Add(new TieInItem { Tag = "TP-02", LineName = "8\"-CWS-1010-A1P", Description = "UTILITY CWS TIE-IN", Position = new Point3D(20800, 9750, 4610) });

            return m;
        }

        private static void AddPipeRun(PlantModelData m, string line, string spec, string nps, double bore, double od, double insu, Point3D s, Point3D e)
        {
            m.PipeSegments.Add(new PipeSegmentItem
            {
                LineName = line,
                BranchName = line + "/B1",
                PipeSpec = spec,
                NpsSize = nps,
                BoreMm = bore,
                OdMm = od,
                InsulationThkMm = insu,
                Start = s,
                End = e,
                ZoneName = "/ZONE-100-PIPING"
            });
        }
    }
}
