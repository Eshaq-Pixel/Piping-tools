using System;
using System.Collections.Generic;
using System.Globalization;

namespace PdmsPipingPlan.Core.Models
{
    public struct Point3D
    {
        public double E; // Easting (mm)
        public double N; // Northing (mm)
        public double U; // Elevation / Up (mm)

        public Point3D(double e, double n, double u)
        {
            E = e;
            N = n;
            U = u;
        }

        public double Distance2DTo(Point3D other)
        {
            double de = E - other.E;
            double dn = N - other.N;
            return Math.Sqrt(de * de + dn * dn);
        }

        public double Distance3DTo(Point3D other)
        {
            double de = E - other.E;
            double dn = N - other.N;
            double du = U - other.U;
            return Math.Sqrt(de * de + dn * dn + du * du);
        }

        public string FormatEN()
        {
            return string.Format(CultureInfo.InvariantCulture, "E {0:0} / N {1:0}", E, N);
        }

        public static string FormatElevationM(double elevMm)
        {
            double m = elevMm / 1000.0;
            return string.Format(CultureInfo.InvariantCulture, "{0}{1:0.000}", m >= 0 ? "+" : "", m);
        }
    }

    public class PlanBounds
    {
        public double EMin { get; set; }
        public double EMax { get; set; }
        public double NMin { get; set; }
        public double NMax { get; set; }
        public double ElMin { get; set; }
        public double ElMax { get; set; }

        public double WidthE { get { return Math.Max(100.0, EMax - EMin); } }
        public double HeightN { get { return Math.Max(100.0, NMax - NMin); } }
        public double CenterE { get { return 0.5 * (EMin + EMax); } }
        public double CenterN { get { return 0.5 * (NMin + NMax); } }

        public bool Contains2D(double e, double n, double tolMm)
        {
            return e >= EMin - tolMm && e <= EMax + tolMm && n >= NMin - tolMm && n <= NMax + tolMm;
        }

        public bool ContainsElevation(double u, double tolMm)
        {
            return u >= ElMin - tolMm && u <= ElMax + tolMm;
        }
    }

    public enum IsoSheetSize
    {
        A0, // 1189 x 841
        A1, // 841 x 594
        A2, // 594 x 420
        A3  // 420 x 297
    }

    public enum ElevationLabelMode
    {
        BOP, // Bottom of Pipe (Standard EPC Piping Plan for racks/horizontal lines)
        CL   // Centerline of Pipe
    }

    public enum DoubleLineMode
    {
        Threshold12Inch, // <= 10" single-line, >= 12" double-line (classic EPC standard)
        Threshold14Inch, // <= 12" single-line, >= 14" double-line
        AllDoubleLine,   // All pipes shown double-line OD + CL
        AllSingleLine    // All pipes shown single-line schematic
    }

    public class PipeSegmentItem
    {
        public string LineName { get; set; }
        public string BranchName { get; set; }
        public string PipeSpec { get; set; }
        public string NpsSize { get; set; }
        public double BoreMm { get; set; }
        public double OdMm { get; set; }
        public double InsulationThkMm { get; set; }
        public Point3D Start { get; set; }
        public Point3D End { get; set; }
        public string ServiceCode { get; set; }
        public string ZoneName { get; set; }

        public double Length2DMm { get { return Start.Distance2DTo(End); } }
        public double Length3DMm { get { return Start.Distance3DTo(End); } }
        public double DeltaU { get { return End.U - Start.U; } }

        public bool IsVertical
        {
            get { return Length2DMm < 5.0 && Math.Abs(DeltaU) >= 10.0; }
        }

        public bool IsSloped
        {
            get
            {
                if (IsVertical || Length2DMm < 100.0) return false;
                double ratio = Math.Abs(DeltaU) / Length2DMm;
                return ratio >= 0.002 && ratio <= 0.15; // 1:500 to ~1:7
            }
        }

        public double SlopeDenominator
        {
            get
            {
                if (!IsSloped || Math.Abs(DeltaU) < 1e-6) return 0;
                return Math.Round(Length2DMm / Math.Abs(DeltaU));
            }
        }

        public double MidE { get { return 0.5 * (Start.E + End.E); } }
        public double MidN { get { return 0.5 * (Start.N + End.N); } }
        public double MidU { get { return 0.5 * (Start.U + End.U); } }
        public double BopElevMm { get { return MidU - OdMm * 0.5; } }
    }

    public class PipingComponentItem
    {
        public string CompType { get; set; } // ELBO, BEND, TEE, OLET, REDU, FLAN, VALV, INST, ATTA, CAP, BLIND
        public string SubType { get; set; }  // GATE, GLOBE, CHECK, BALL, BUTTERFLY, CONTROL, PSV, ECC-FOB, ECC-FOT, CONC
        public string LineName { get; set; }
        public string Tag { get; set; }
        public string Stex { get; set; }
        public string Spec { get; set; }
        public Point3D Position { get; set; }
        public double DirE { get; set; }
        public double DirN { get; set; }
        public double DirU { get; set; }
        public double BoreMm { get; set; }
        public double Bore2Mm { get; set; }
        public double OdMm { get; set; }
        public double LengthMm { get; set; }
        public bool IsRiserUp { get; set; }
        public bool IsRiserDown { get; set; }
        public double RiserTargetElevMm { get; set; }
    }

    public class NozzleItem
    {
        public string Name { get; set; }
        public string Tag { get; set; }
        public Point3D Position { get; set; }
        public double DirE { get; set; }
        public double DirN { get; set; }
        public double DirU { get; set; }
        public double BoreMm { get; set; }
        public string NpsSize { get; set; }
        public string Rating { get; set; }
    }

    public class EquipmentItem
    {
        public string Name { get; set; }
        public string Tag { get; set; }
        public string Description { get; set; }
        public Point3D Position { get; set; }
        public Point3D BoxMin { get; set; }
        public Point3D BoxMax { get; set; }
        public bool IsVerticalCylinder { get; set; }
        public bool IsHorizontalCylinder { get; set; }
        public double DiameterMm { get; set; }
        public double LengthMm { get; set; }
        public double OrientationDeg { get; set; }
        public double TangentElevMm { get; set; }
        public string ZoneName { get; set; }
        public List<NozzleItem> Nozzles { get; set; }

        public EquipmentItem()
        {
            Nozzles = new List<NozzleItem>();
        }
    }

    public class StructuralItem
    {
        public string Name { get; set; }
        public string Kind { get; set; } // COLUMN, BEAM, PLATFORM, FOUNDATION, SLEEPER, STAIR, ROAD
        public string Profile { get; set; }
        public Point3D Start { get; set; }
        public Point3D End { get; set; }
        public Point3D BoxMin { get; set; }
        public Point3D BoxMax { get; set; }
        public double TosElevMm { get; set; }
        public string ZoneName { get; set; }
    }

    public class GridLineItem
    {
        public string Label { get; set; }
        public bool IsEastWest { get; set; } // true = constant Northing (horizontal line), false = constant Easting (vertical line)
        public double CoordinateMm { get; set; }
    }

    public class SupportTagItem
    {
        public string Tag { get; set; }
        public string SupportType { get; set; } // S1, GS1, AS1, DS1, TR1, SF61, etc.
        public string LineName { get; set; }
        public Point3D Position { get; set; }
    }

    public class TieInItem
    {
        public string Tag { get; set; } // TP-01, BL-01
        public string LineName { get; set; }
        public string Description { get; set; }
        public Point3D Position { get; set; }
    }

    public class RevisionRow
    {
        public string Rev { get; set; }
        public string Date { get; set; }
        public string Description { get; set; }
        public string PreparedBy { get; set; }
        public string CheckedBy { get; set; }
        public string ApprovedBy { get; set; }
    }

    public class PlantModelData
    {
        public string SourceDescription { get; set; }
        public List<string> IncludedZones { get; set; }
        public List<PipeSegmentItem> PipeSegments { get; set; }
        public List<PipingComponentItem> Components { get; set; }
        public List<EquipmentItem> Equipment { get; set; }
        public List<StructuralItem> Structures { get; set; }
        public List<GridLineItem> GridLines { get; set; }
        public List<SupportTagItem> Supports { get; set; }
        public List<TieInItem> TieIns { get; set; }

        public PlantModelData()
        {
            IncludedZones = new List<string>();
            PipeSegments = new List<PipeSegmentItem>();
            Components = new List<PipingComponentItem>();
            Equipment = new List<EquipmentItem>();
            Structures = new List<StructuralItem>();
            GridLines = new List<GridLineItem>();
            Supports = new List<SupportTagItem>();
            TieIns = new List<TieInItem>();
        }

        public PlanBounds ComputeOverallBounds()
        {
            double eMin = double.MaxValue, eMax = double.MinValue;
            double nMin = double.MaxValue, nMax = double.MinValue;
            double uMin = double.MaxValue, uMax = double.MinValue;

            Action<Point3D> addPt = p =>
            {
                if (p.E < eMin) eMin = p.E;
                if (p.E > eMax) eMax = p.E;
                if (p.N < nMin) nMin = p.N;
                if (p.N > nMax) nMax = p.N;
                if (p.U < uMin) uMin = p.U;
                if (p.U > uMax) uMax = p.U;
            };

            foreach (var s in PipeSegments) { addPt(s.Start); addPt(s.End); }
            foreach (var c in Components) addPt(c.Position);
            foreach (var eq in Equipment) { addPt(eq.BoxMin); addPt(eq.BoxMax); addPt(eq.Position); }
            foreach (var st in Structures) { addPt(st.Start); addPt(st.End); addPt(st.BoxMin); addPt(st.BoxMax); }

            if (eMin > eMax)
                return new PlanBounds { EMin = 0, EMax = 20000, NMin = 0, NMax = 15000, ElMin = 0, ElMax = 10000 };

            double padE = Math.Max(1500.0, (eMax - eMin) * 0.08);
            double padN = Math.Max(1500.0, (nMax - nMin) * 0.08);
            return new PlanBounds
            {
                EMin = Math.Floor((eMin - padE) / 500.0) * 500.0,
                EMax = Math.Ceiling((eMax + padE) / 500.0) * 500.0,
                NMin = Math.Floor((nMin - padN) / 500.0) * 500.0,
                NMax = Math.Ceiling((nMax + padN) / 500.0) * 500.0,
                ElMin = Math.Floor((uMin - 500.0) / 500.0) * 500.0,
                ElMax = Math.Ceiling((uMax + 1000.0) / 500.0) * 500.0
            };
        }
    }

    public class PipingPlanSettings
    {
        // Sheet & Scale
        public IsoSheetSize SheetSize { get; set; }
        public double ScaleDenominator { get; set; } // 25, 30, 50, 75, 100
        public bool AutoFitBounds { get; set; }
        public bool AutoScaleToFit { get; set; }
        public PlanBounds ClipBounds { get; set; }
        public bool FilterByElevationSlice { get; set; }

        // Representation Rules (EPC Piping Plan Standard)
        public DoubleLineMode DoubleLineRule { get; set; }
        public ElevationLabelMode ElevationMode { get; set; }
        public bool ShowInsulationEnvelope { get; set; }
        public bool ShowLineNumbers { get; set; }
        public bool ShowElevations { get; set; }
        public bool ShowFlowArrows { get; set; }
        public bool ShowSlopeArrows { get; set; }
        public bool ShowValvesAndFittings { get; set; }
        public bool ShowSupportTags { get; set; }
        public bool ShowEquipmentOutlines { get; set; }
        public bool ShowEquipmentCoords { get; set; }
        public bool ShowNozzleTags { get; set; }
        public bool ShowStructuralSteel { get; set; }
        public bool ShowCoordinateGrid { get; set; }
        public bool ShowStructuralGridBubbles { get; set; }
        public bool ShowAutoDimensions { get; set; }
        public bool ShowMatchLines { get; set; }
        public bool ShowKeyPlan { get; set; }
        public bool ShowLegendAndNotes { get; set; }
        public bool ShowTieInFlags { get; set; }
        public double PlantNorthAngleDeg { get; set; } // 0 = Plant North UP

        // Section / Elevation Cut Viewport (SECTION A-A)
        public bool IncludeSectionCutA { get; set; }
        public bool SectionCutIsEastWest { get; set; } // true = cut line runs E-W (looking North), false = runs N-S (looking East)
        public double SectionCutCoordMm { get; set; }
        public double SectionCutDepthMm { get; set; }

        // Title Block & Match Line Metadata
        public string ProjectName { get; set; }
        public string ClientName { get; set; }
        public string ContractorName { get; set; }
        public string DrawingTitle { get; set; }
        public string DrawingNumber { get; set; }
        public string AreaUnit { get; set; }
        public string SheetOfSheets { get; set; }
        public string Revision { get; set; }
        public string IssuePurpose { get; set; }
        public string DrawnBy { get; set; }
        public string CheckedBy { get; set; }
        public string ApprovedBy { get; set; }

        public string MatchLineNorthDwg { get; set; }
        public string MatchLineSouthDwg { get; set; }
        public string MatchLineEastDwg { get; set; }
        public string MatchLineWestDwg { get; set; }

        // PDMS Draft Target Hierarchy
        public string DraftDeptName { get; set; }
        public string DraftRegiName { get; set; }

        public List<RevisionRow> Revisions { get; set; }
        public List<string> GeneralNotes { get; set; }
        public List<string> ReferenceDrawings { get; set; }

        public PipingPlanSettings()
        {
            SheetSize = IsoSheetSize.A1;
            ScaleDenominator = 50.0;
            AutoFitBounds = true;
            AutoScaleToFit = true;
            ClipBounds = new PlanBounds { EMin = 0, EMax = 24000, NMin = 0, NMax = 16000, ElMin = 0, ElMax = 8000 };
            FilterByElevationSlice = true;

            DoubleLineRule = DoubleLineMode.Threshold12Inch;
            ElevationMode = ElevationLabelMode.BOP;
            ShowInsulationEnvelope = true;
            ShowLineNumbers = true;
            ShowElevations = true;
            ShowFlowArrows = true;
            ShowSlopeArrows = true;
            ShowValvesAndFittings = true;
            ShowSupportTags = true;
            ShowEquipmentOutlines = true;
            ShowEquipmentCoords = true;
            ShowNozzleTags = true;
            ShowStructuralSteel = true;
            ShowCoordinateGrid = true;
            ShowStructuralGridBubbles = true;
            ShowAutoDimensions = true;
            ShowMatchLines = true;
            ShowKeyPlan = true;
            ShowLegendAndNotes = true;
            ShowTieInFlags = true;
            PlantNorthAngleDeg = 0.0;

            IncludeSectionCutA = true;
            SectionCutIsEastWest = true;
            SectionCutCoordMm = 8000.0;
            SectionCutDepthMm = 4000.0;

            ProjectName = "INDUSTRIAL PROCESS PLANT PROJECT";
            ClientName = "CLIENT / OWNER";
            ContractorName = "EPC ENGINEERING";
            DrawingTitle = "PIPING PLAN - AREA 100 (PROCESS UNIT & PIPE RACK)";
            DrawingNumber = "P0206-100-PP-001";
            AreaUnit = "AREA 100";
            SheetOfSheets = "1 OF 4";
            Revision = "0A";
            IssuePurpose = "ISSUED FOR REVIEW (IFR)";
            DrawnBy = "SADEGHI";
            CheckedBy = "LEAD PIPING";
            ApprovedBy = "ENG. MGR";

            MatchLineNorthDwg = "P0206-100-PP-002";
            MatchLineSouthDwg = "BATTERY LIMIT / ROAD";
            MatchLineEastDwg = "P0206-100-PP-003";
            MatchLineWestDwg = "P0206-100-PP-004";

            DraftDeptName = "/DEPT-PIPING-PLANS";
            DraftRegiName = "/REGI-AREA-100";

            Revisions = new List<RevisionRow>
            {
                new RevisionRow { Rev = "0A", Date = DateTime.Now.ToString("yyyy-MM-dd"), Description = "ISSUED FOR REVIEW (IFR)", PreparedBy = "SADEGHI", CheckedBy = "L.P.", ApprovedBy = "P.M." }
            };

            GeneralNotes = new List<string>
            {
                "1. ALL DIMENSIONS ARE IN MILLIMETERS (mm) AND ELEVATIONS ARE IN METERS (m) UNLESS OTHERWISE NOTED.",
                "2. ALL COORDINATES REFER TO PLANT NORTH (E = EASTING, N = NORTHING).",
                "3. PIPES 10\" AND SMALLER ARE SHOWN SINGLE-LINE; PIPES 12\" AND LARGER ARE SHOWN DOUBLE-LINE.",
                "4. HORIZONTAL PIPE ELEVATIONS ARE GIVEN TO BOTTOM OF PIPE (BOP) UNLESS MARKED CL (CENTERLINE).",
                "5. MINIMUM CLEARANCE BETWEEN INSULATED PIPES / STRUCTURES SHALL BE 50 mm.",
                "6. ALL PIPE SUPPORTS SHALL CONFORM TO STANDARD PIPE SUPPORT DRAWING P0206-000000-VFR-DRW-PD-001.",
                "7. VALVE HANDWHEELS SHALL BE ORIENTED FOR SAFE OPERATION AND ACCESSIBILITY FROM GRADE/PLATFORMS.",
                "8. DO NOT SCALE FROM THIS DRAWING. USE WRITTEN DIMENSIONS AND COORDINATES ONLY."
            };

            ReferenceDrawings = new List<string>
            {
                "P0206-000-PL-001  OVERALL PLOT PLAN",
                "P0206-100-PID-001 PROCESS P&ID SHEETS",
                "P0206-000-VFR-001 STANDARD PIPE SUPPORTS",
                "P0206-100-ST-001  PIPE RACK STRUCTURAL STEEL"
            };
        }

        public bool ShouldDrawDoubleLine(double boreMm)
        {
            if (DoubleLineRule == DoubleLineMode.AllDoubleLine) return true;
            if (DoubleLineRule == DoubleLineMode.AllSingleLine) return false;
            if (DoubleLineRule == DoubleLineMode.Threshold14Inch) return boreMm >= 340.0; // >= 14"
            return boreMm >= 290.0; // >= 12" (DN300)
        }
    }

    public class SheetLayoutGeometry
    {
        public double SheetW { get; set; }
        public double SheetH { get; set; }
        public double MarginLeft { get; set; }
        public double MarginOther { get; set; }

        // Inner drawing frame
        public double FrameX { get; set; }
        public double FrameY { get; set; }
        public double FrameW { get; set; }
        public double FrameH { get; set; }

        // Right-hand side information panel (Title block, Revisions, Key Plan, North Arrow, Notes/Legend)
        public double SidePanelX { get; set; }
        public double SidePanelW { get; set; }

        // Plan Viewport (mm in paper coordinates, origin bottom-left)
        public double PlanViewX { get; set; }
        public double PlanViewY { get; set; }
        public double PlanViewW { get; set; }
        public double PlanViewH { get; set; }

        // Optional Section A-A Viewport (bottom of drawing area)
        public bool HasSectionView { get; set; }
        public double SecViewX { get; set; }
        public double SecViewY { get; set; }
        public double SecViewW { get; set; }
        public double SecViewH { get; set; }

        // Paper-to-World mapping for Plan View
        public double ScaleDenom { get; set; }
        public double PlanOriginPaperX { get; set; }
        public double PlanOriginPaperY { get; set; }
        public PlanBounds ActiveBounds { get; set; }

        public double WorldEToPaperX(double eMm)
        {
            return PlanOriginPaperX + (eMm - ActiveBounds.EMin) / ScaleDenom;
        }

        public double WorldNToPaperY(double nMm)
        {
            return PlanOriginPaperY + (nMm - ActiveBounds.NMin) / ScaleDenom;
        }

        public double PaperXToWorldE(double paperX)
        {
            return ActiveBounds.EMin + (paperX - PlanOriginPaperX) * ScaleDenom;
        }

        public double PaperYToWorldN(double paperY)
        {
            return ActiveBounds.NMin + (paperY - PlanOriginPaperY) * ScaleDenom;
        }

        public static SheetLayoutGeometry Create(PipingPlanSettings cfg, PlanBounds bounds)
        {
            double w = 841, h = 594;
            switch (cfg.SheetSize)
            {
                case IsoSheetSize.A0: w = 1189; h = 841; break;
                case IsoSheetSize.A1: w = 841; h = 594; break;
                case IsoSheetSize.A2: w = 594; h = 420; break;
                case IsoSheetSize.A3: w = 420; h = 297; break;
            }

            double mL = 22.0;
            double mO = 10.0;
            double sideW = (cfg.SheetSize == IsoSheetSize.A3) ? 110.0 : (cfg.SheetSize == IsoSheetSize.A2 ? 145.0 : 185.0);

            var g = new SheetLayoutGeometry
            {
                SheetW = w,
                SheetH = h,
                MarginLeft = mL,
                MarginOther = mO,
                FrameX = mL,
                FrameY = mO,
                FrameW = w - mL - mO,
                FrameH = h - 2 * mO,
                SidePanelW = sideW,
                SidePanelX = w - mO - sideW,
                ActiveBounds = bounds,
                HasSectionView = cfg.IncludeSectionCutA
            };

            double workX = g.FrameX + 16.0;
            double workW = (g.SidePanelX - 8.0) - workX;
            double workY = g.FrameY + 16.0;
            double workH = (g.FrameY + g.FrameH - 16.0) - workY;

            if (cfg.IncludeSectionCutA)
            {
                double secH = Math.Max(70.0, workH * 0.25);
                g.SecViewX = workX;
                g.SecViewY = workY;
                g.SecViewW = workW;
                g.SecViewH = secH;

                g.PlanViewX = workX;
                g.PlanViewY = workY + secH + 14.0;
                g.PlanViewW = workW;
                g.PlanViewH = workH - secH - 14.0;
            }
            else
            {
                g.PlanViewX = workX;
                g.PlanViewY = workY;
                g.PlanViewW = workW;
                g.PlanViewH = workH;
            }

            double scale = cfg.ScaleDenominator > 1 ? cfg.ScaleDenominator : 50.0;
            if (cfg.AutoFitBounds || cfg.AutoScaleToFit)
            {
                // Snap to nearest standard EPC scale that fits comfortably with margin for dimensions
                double availW = Math.Max(50.0, g.PlanViewW - 36.0);
                double availH = Math.Max(50.0, g.PlanViewH - 36.0);
                double reqScale = Math.Max(bounds.WidthE / availW, bounds.HeightN / availH);
                double[] stdScales = { 10, 15, 20, 25, 30, 33.33, 50, 75, 100, 150, 200, 250, 500 };
                scale = stdScales[stdScales.Length - 1];
                foreach (double s in stdScales)
                {
                    if (s >= reqScale) { scale = s; break; }
                }
            }

            g.ScaleDenom = scale;
            double drawnW = bounds.WidthE / scale;
            double drawnH = bounds.HeightN / scale;
            g.PlanOriginPaperX = g.PlanViewX + (g.PlanViewW - drawnW) * 0.5;
            g.PlanOriginPaperY = g.PlanViewY + (g.PlanViewH - drawnH) * 0.5;

            return g;
        }
    }

    public class PlanAnnotationLabel
    {
        public string Category { get; set; } // LINE, ELEV, EQUI, NOZZ, SUPP, RISER, SLOPE, TIEIN, MATCHLINE
        public string Text { get; set; }
        public string SubText { get; set; }
        public double PaperX { get; set; }
        public double PaperY { get; set; }
        public double AnchorX { get; set; }
        public double AnchorY { get; set; }
        public double AngleDeg { get; set; }
        public double TextHeightMm { get; set; }
        public bool HasLeader { get; set; }
        public bool HasBox { get; set; }
    }

    public class PlanDimensionItem
    {
        public bool IsHorizontal { get; set; }
        public double X1 { get; set; } // Paper mm
        public double Y1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
        public double DimLineOffsetMm { get; set; }
        public double ValueMm { get; set; }
        public string Label { get; set; }
        public string Group { get; set; } // GRID, PIPE, EQUI
    }

    public class SectionPipeCutItem
    {
        public string LineName { get; set; }
        public string NpsSize { get; set; }
        public double HorizCoordMm { get; set; } // E or N along section cut
        public double ElevCenterMm { get; set; }
        public double OdMm { get; set; }
        public double BopElevMm { get { return ElevCenterMm - OdMm * 0.5; } }
    }

    public class SectionBeamCutItem
    {
        public string Profile { get; set; }
        public double HorizStartMm { get; set; }
        public double HorizEndMm { get; set; }
        public double TosElevMm { get; set; }
        public double DepthMm { get; set; }
    }

    public enum QcSeverity { Info, Warning, Error }

    public class QcIssueItem
    {
        public QcSeverity Severity { get; set; }
        public string Category { get; set; }
        public string ElementName { get; set; }
        public string Message { get; set; }
    }

    public class ComputedPipingPlan
    {
        public PipingPlanSettings Settings { get; set; }
        public SheetLayoutGeometry Sheet { get; set; }
        public PlanBounds OverallBounds { get; set; }
        public List<PipeSegmentItem> VisiblePipes { get; set; }
        public List<PipingComponentItem> VisibleComponents { get; set; }
        public List<EquipmentItem> VisibleEquipment { get; set; }
        public List<StructuralItem> VisibleStructures { get; set; }
        public List<GridLineItem> GridLines { get; set; }
        public List<SupportTagItem> VisibleSupports { get; set; }
        public List<TieInItem> VisibleTieIns { get; set; }
        public List<PlanAnnotationLabel> Labels { get; set; }
        public List<PlanDimensionItem> Dimensions { get; set; }
        public List<SectionPipeCutItem> SectionPipes { get; set; }
        public List<SectionBeamCutItem> SectionBeams { get; set; }
        public List<QcIssueItem> QcIssues { get; set; }

        public ComputedPipingPlan()
        {
            VisiblePipes = new List<PipeSegmentItem>();
            VisibleComponents = new List<PipingComponentItem>();
            VisibleEquipment = new List<EquipmentItem>();
            VisibleStructures = new List<StructuralItem>();
            GridLines = new List<GridLineItem>();
            VisibleSupports = new List<SupportTagItem>();
            VisibleTieIns = new List<TieInItem>();
            Labels = new List<PlanAnnotationLabel>();
            Dimensions = new List<PlanDimensionItem>();
            SectionPipes = new List<SectionPipeCutItem>();
            SectionBeams = new List<SectionBeamCutItem>();
            QcIssues = new List<QcIssueItem>();
        }
    }
}
