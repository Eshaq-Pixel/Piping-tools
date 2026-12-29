using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using PdmsPipingPlan.Core.Data;
using PdmsPipingPlan.Core.Engine;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.UI
{
    /// <summary>
    /// Main EPC Piping Plan Deliverable Workbench for AVEVA PDMS 12.1 SP4 (Design & Draft) and Standalone.
    /// </summary>
    public class MainPipingPlanForm : Form
    {
        private readonly IPdmsPlanHostBridge _host;
        private PlantModelData _model;
        private readonly PipingPlanSettings _settings;
        private ComputedPipingPlan _currentPlan;

        private PipingPlanCanvasControl _canvas;
        private Label _lblStatus;
        private CheckedListBox _chkZones;
        private Button _btnDrawBox;
        private bool _suppressUiEvents = false;

        // Scope & Slice controls
        private CheckBox _chkAutoFit, _chkElevSlice, _chkSecA;
        private NumericUpDown _numEMin, _numEMax, _numNMin, _numNMax, _numElMin, _numElMax, _numSecCoord, _numSecDepth;
        private ComboBox _cmbSecDir;

        // Sheet & Rules controls
        private ComboBox _cmbSheet, _cmbScale, _cmbDblLine, _cmbElevMode;
        private CheckBox _chkInsu, _chkLineNo, _chkElev, _chkFlow, _chkSlope, _chkValv, _chkSupp, _chkEqui, _chkEqCoord, _chkNozz, _chkStru, _chkCoordGrid, _chkGridBub, _chkDims, _chkMatch, _chkKeyPlan, _chkNotes, _chkTieIn;
        private CheckBox _chkDarkTheme;

        // Title Block controls
        private TextBox _txtProject, _txtClient, _txtContractor, _txtTitle, _txtDwgNo, _txtArea, _txtSheetOf, _txtRev, _txtPurpose;
        private TextBox _txtDrawn, _txtChecked, _txtApproved, _txtMlN, _txtMlS, _txtMlE, _txtMlW, _txtDraftDept, _txtDraftRegi;

        // QC Grid
        private DataGridView _gridQc;

        public MainPipingPlanForm(IPdmsPlanHostBridge host)
        {
            _host = host;
            _settings = new PipingPlanSettings();
            _model = DemoPlantFactory.CreateProcessUnitDemo();
            _settings.SectionCutIsEastWest = false;
            _settings.SectionCutCoordMm = 11000.0;

            Text = "AVEVA PDMS Piping Plan Deliverable Generator — " + (host != null ? host.HostName : "Standalone");
            Size = new Size(1380, 860);
            MinimumSize = new Size(1060, 700);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);

            BuildLayout();
            LoadZonesFromHost();
            SyncControlsFromSettings();
            RebuildPlan();
        }

        private void BuildLayout()
        {
            // Top Action Toolbar
            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(8, 6, 8, 4),
                BackColor = Color.FromArgb(26, 38, 56),
                WrapContents = false
            };

            Button btnExtract = MakeToolbarBtn("Extract Live PDMS", Color.FromArgb(22, 130, 88), 135);
            btnExtract.Click += (s, e) => ExtractFromPdms(false);

            Button btnExtractCe = MakeToolbarBtn("Extract CE Only", Color.FromArgb(35, 110, 165), 110);
            btnExtractCe.Click += (s, e) => ExtractFromPdms(true);

            _btnDrawBox = MakeToolbarBtn("Draw Area Box", Color.FromArgb(225, 118, 18), 118);
            _btnDrawBox.Click += (s, e) => ToggleDrawBoxMode();

            Button btnFullArea = MakeToolbarBtn("Full Area", Color.FromArgb(72, 102, 138), 78);
            btnFullArea.Click += (s, e) => ResetToFullArea();

            Button btnDemo = MakeToolbarBtn("Demo Unit", Color.FromArgb(85, 95, 112), 88);
            btnDemo.Click += (s, e) =>
            {
                _model = DemoPlantFactory.CreateProcessUnitDemo();
                _settings.AutoFitBounds = true;
                _settings.AutoScaleToFit = true;
                _settings.SectionCutIsEastWest = false;
                _settings.SectionCutCoordMm = 11000.0;
                SyncControlsFromSettings();
                RebuildPlan();
                SetStatus("Loaded Demo EPC Process Unit 100 (" + _model.PipeSegments.Count + " pipe segments, " + _model.Equipment.Count + " equipment).");
            };

            Button btnDxf = MakeToolbarBtn("DXF", Color.FromArgb(190, 95, 20), 58);
            btnDxf.Click += (s, e) => ExportDxf();

            Button btnPdf = MakeToolbarBtn("PDF", Color.FromArgb(178, 36, 42), 56);
            btnPdf.Click += (s, e) => ExportPdf();

            Button btnPng = MakeToolbarBtn("PNG", Color.FromArgb(92, 68, 152), 56);
            btnPng.Click += (s, e) => ExportPng();

            Button btnDraft = MakeToolbarBtn(_host != null && _host.IsDraftModule ? "Build DRAFT" : "DRAFT Macro", Color.FromArgb(18, 115, 135), 105);
            btnDraft.Click += (s, e) => BuildOrExportDraftMacro();

            Button btnCsv = MakeToolbarBtn("CSV", Color.FromArgb(46, 125, 50), 54);
            btnCsv.Click += (s, e) => ExportSchedulesCsv();

            _chkDarkTheme = new CheckBox
            {
                Text = "Dark",
                ForeColor = Color.White,
                AutoSize = true,
                Margin = new Padding(8, 7, 4, 0)
            };
            _chkDarkTheme.CheckedChanged += (s, e) => _canvas.DarkCadTheme = _chkDarkTheme.Checked;

            Button btnResetZoom = MakeToolbarBtn("Fit View", Color.FromArgb(70, 78, 92), 68);
            btnResetZoom.Click += (s, e) => _canvas.ResetView();

            topBar.Controls.AddRange(new Control[] { btnExtract, btnExtractCe, _btnDrawBox, btnFullArea, btnDemo, btnDxf, btnPdf, btnPng, btnDraft, btnCsv, _chkDarkTheme, btnResetZoom });

            // Bottom Status Bar
            var botBar = new Panel { Dock = DockStyle.Bottom, Height = 26, BackColor = Color.FromArgb(236, 240, 246), Padding = new Padding(8, 4, 8, 2) };
            _lblStatus = new Label { Dock = DockStyle.Fill, Text = "Ready — Scroll wheel to Zoom, Drag to Pan, Double-click to Fit.", ForeColor = Color.FromArgb(30, 45, 70) };
            botBar.Controls.Add(_lblStatus);

            // Main Split Container
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 405,
                FixedPanel = FixedPanel.Panel1
            };

            // Left: 4-Tab Configuration Panel
            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildScopeTab());
            tabs.TabPages.Add(BuildRulesTab());
            tabs.TabPages.Add(BuildTitleBlockTab());
            tabs.TabPages.Add(BuildQcTab());
            split.Panel1.Controls.Add(tabs);

            // Right: Live Interactive 2D CAD Sheet Preview
            _canvas = new PipingPlanCanvasControl { Dock = DockStyle.Fill };
            _canvas.AreaBoxSelected += OnAreaBoxDrawn;
            _canvas.DrawModeCancelled += () =>
            {
                UpdateDrawBoxButtonVisual(false);
                SetStatus("Draw Area Box cancelled.");
            };
            split.Panel2.Controls.Add(_canvas);

            // Bottom Sponsor & Contact Bar
            var sponsorBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(12, 0, 12, 0)
            };
            sponsorBar.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(14, 165, 233), 2))
                    e.Graphics.DrawLine(p, 0, 0, sponsorBar.Width, 0);
            };
            sponsorBar.Controls.Add(new Label
            {
                Text = "■ حمایت‌شده توسط شرکت ویستا فراز بام  |  Supported by Vista Faraz Bam Co.",
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                AutoSize = true,
                Dock = DockStyle.Left,
                Padding = new Padding(0, 7, 0, 0)
            });
            var contactFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 7, 0, 0)
            };
            var lnkPlanEmail = new LinkLabel
            {
                Text = "Email: sadeghi.isaac@gmail.com",
                AutoSize = true,
                LinkColor = Color.FromArgb(125, 211, 252),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(125, 211, 252),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = new Font("Segoe UI", 8.2f),
                Margin = new Padding(0, 0, 10, 0)
            };
            lnkPlanEmail.LinkClicked += (s, e) => { try { Process.Start(new ProcessStartInfo("mailto:sadeghi.isaac@gmail.com") { UseShellExecute = true }); } catch { } };
            var lnkPlanLi = new LinkLabel
            {
                Text = "LinkedIn: eshaq-sadeghi",
                AutoSize = true,
                LinkColor = Color.FromArgb(56, 189, 248),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(56, 189, 248),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            lnkPlanLi.LinkClicked += (s, e) => { try { Process.Start(new ProcessStartInfo("https://www.linkedin.com/in/eshaq-sadeghi/") { UseShellExecute = true }); } catch { } };
            contactFlow.Controls.Add(lnkPlanEmail);
            contactFlow.Controls.Add(lnkPlanLi);
            sponsorBar.Controls.Add(contactFlow);

            Controls.Add(split);
            Controls.Add(topBar);
            Controls.Add(botBar);
            Controls.Add(sponsorBar);
        }

        private TabPage BuildScopeTab()
        {
            var tp = new TabPage("1. Scope & Slice") { AutoScroll = true, Padding = new Padding(8) };
            int y = 8;

            AddLabel(tp, "PDMS Design Zones to Include on Plan:", 8, y, true); y += 20;
            _chkZones = new CheckedListBox { Left = 8, Top = y, Width = 365, Height = 115, CheckOnClick = true };
            tp.Controls.Add(_chkZones);
            y += 122;

            Button btnRefreshZones = new Button { Text = "Refresh PDMS Zones", Left = 8, Top = y, Width = 145, Height = 26 };
            btnRefreshZones.Click += (s, e) => LoadZonesFromHost();
            Button btnSelAll = new Button { Text = "Select All", Left = 160, Top = y, Width = 95, Height = 26 };
            btnSelAll.Click += (s, e) => { for (int i = 0; i < _chkZones.Items.Count; i++) _chkZones.SetItemChecked(i, true); };
            Button btnSelNone = new Button { Text = "Clear", Left = 262, Top = y, Width = 80, Height = 26 };
            btnSelNone.Click += (s, e) => { for (int i = 0; i < _chkZones.Items.Count; i++) _chkZones.SetItemChecked(i, false); };
            tp.Controls.AddRange(new Control[] { btnRefreshZones, btnSelAll, btnSelNone });
            y += 36;

            // Area Clipping Box (Match Lines)
            AddLabel(tp, "Area Clipping Box / Match-Line Limits (mm):", 8, y, true); y += 22;
            Button btnTabDrawBox = new Button { Text = "Draw Rectangle on Plan", Left = 8, Top = y, Width = 178, Height = 26, BackColor = Color.FromArgb(225, 118, 18), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnTabDrawBox.Click += (s, e) => ToggleDrawBoxMode();
            Button btnCeBox = new Button { Text = "Use PDMS CE Box", Left = 192, Top = y, Width = 176, Height = 26, BackColor = Color.FromArgb(40, 108, 168), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnCeBox.Click += (s, e) => ApplyPdmsCeBounds();
            tp.Controls.AddRange(new Control[] { btnTabDrawBox, btnCeBox }); y += 30;

            _chkAutoFit = new CheckBox { Text = "Auto-Fit Full Plant Area (Uncheck for Cropped Box)", Left = 8, Top = y, Width = 340, Checked = true };
            _chkAutoFit.CheckedChanged += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(_chkAutoFit); y += 24;

            _numEMin = AddNum(tp, "East Min:", 8, y, -500000, 500000, 0);
            _numEMax = AddNum(tp, "East Max:", 192, y, -500000, 500000, 24000); y += 28;
            _numNMin = AddNum(tp, "North Min:", 8, y, -500000, 500000, 0);
            _numNMax = AddNum(tp, "North Max:", 192, y, -500000, 500000, 16000); y += 34;

            // Elevation Slice
            AddLabel(tp, "Elevation Slice Filter (Plan Cut Height, mm):", 8, y, true); y += 22;
            _chkElevSlice = new CheckBox { Text = "Filter by Elevation Slice (Hide other tiers)", Left = 8, Top = y, Width = 320, Checked = true };
            _chkElevSlice.CheckedChanged += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(_chkElevSlice); y += 24;

            _numElMin = AddNum(tp, "EL Min:", 8, y, -50000, 200000, 0);
            _numElMax = AddNum(tp, "EL Max:", 192, y, -50000, 200000, 8000); y += 30;

            Button bFull = new Button { Text = "Full Height", Left = 8, Top = y, Width = 86, Height = 24 };
            bFull.Click += (s, e) => { _chkElevSlice.Checked = false; ApplySettingsAndRebuild(); };
            Button bGrade = new Button { Text = "Grade 0-4m", Left = 98, Top = y, Width = 88, Height = 24 };
            bGrade.Click += (s, e) => { _chkElevSlice.Checked = true; _numElMin.Value = 0; _numElMax.Value = 4000; ApplySettingsAndRebuild(); };
            Button bTier1 = new Button { Text = "Rack 4-6m", Left = 190, Top = y, Width = 86, Height = 24 };
            bTier1.Click += (s, e) => { _chkElevSlice.Checked = true; _numElMin.Value = 4000; _numElMax.Value = 6000; ApplySettingsAndRebuild(); };
            Button bTier2 = new Button { Text = "Rack 6-9m", Left = 280, Top = y, Width = 88, Height = 24 };
            bTier2.Click += (s, e) => { _chkElevSlice.Checked = true; _numElMin.Value = 6000; _numElMax.Value = 9000; ApplySettingsAndRebuild(); };
            tp.Controls.AddRange(new Control[] { bFull, bGrade, bTier1, bTier2 });
            y += 36;

            // Section A-A Cut
            AddLabel(tp, "Key Elevation / Pipe Rack Cut (SECTION A-A):", 8, y, true); y += 22;
            _chkSecA = new CheckBox { Text = "Include SECTION A-A Viewport on Sheet", Left = 8, Top = y, Width = 320, Checked = true };
            _chkSecA.CheckedChanged += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(_chkSecA); y += 26;

            AddLabel(tp, "Cut Plane:", 8, y + 3, false);
            _cmbSecDir = new ComboBox { Left = 82, Top = y, Width = 285, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbSecDir.Items.AddRange(new object[] { "N-S Cut (Constant Easting — Pipe Rack X-Sec)", "E-W Cut (Constant Northing — Looking North)" });
            _cmbSecDir.SelectedIndex = 0;
            _cmbSecDir.SelectedIndexChanged += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(_cmbSecDir); y += 30;

            _numSecCoord = AddNum(tp, "Cut Coord:", 8, y, -500000, 500000, 11000);
            _numSecDepth = AddNum(tp, "Depth:", 192, y, 500, 30000, 4000); y += 34;

            Button btnApply = new Button { Text = "Apply Scope & Update Plan", Left = 8, Top = y, Width = 360, Height = 32, BackColor = Color.FromArgb(24, 98, 178), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnApply.Click += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(btnApply);

            return tp;
        }

        private TabPage BuildRulesTab()
        {
            var tp = new TabPage("2. Sheet & Rules") { AutoScroll = true, Padding = new Padding(8) };
            int y = 10;

            AddLabel(tp, "ISO Sheet Size:", 8, y + 3, false);
            _cmbSheet = new ComboBox { Left = 135, Top = y, Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbSheet.Items.AddRange(new object[] { "A0 (1189 x 841 mm)", "A1 (841 x 594 mm)", "A2 (594 x 420 mm)", "A3 (420 x 297 mm)" });
            _cmbSheet.SelectedIndex = 1;
            _cmbSheet.SelectedIndexChanged += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(_cmbSheet); y += 30;

            AddLabel(tp, "Drawing Scale:", 8, y + 3, false);
            _cmbScale = new ComboBox { Left = 135, Top = y, Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbScale.Items.AddRange(new object[] { "1:20", "1:25", "1:30", "1:33.3", "1:50", "1:75", "1:100", "1:150", "1:200" });
            _cmbScale.SelectedIndex = 4;
            _cmbScale.SelectedIndexChanged += (s, e) => { _settings.AutoScaleToFit = false; ApplySettingsAndRebuild(); };
            tp.Controls.Add(_cmbScale); y += 30;

            AddLabel(tp, "Double-Line Rule:", 8, y + 3, false);
            _cmbDblLine = new ComboBox { Left = 135, Top = y, Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbDblLine.Items.AddRange(new object[] { ">= 12\" Double-Line (EPC Std)", ">= 14\" Double-Line", "All Pipes Double-Line", "All Pipes Single-Line" });
            _cmbDblLine.SelectedIndex = 0;
            _cmbDblLine.SelectedIndexChanged += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(_cmbDblLine); y += 30;

            AddLabel(tp, "Elevation Callout:", 8, y + 3, false);
            _cmbElevMode = new ComboBox { Left = 135, Top = y, Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbElevMode.Items.AddRange(new object[] { "BOP EL. (Bottom of Pipe — Std)", "CL EL. (Centerline of Pipe)" });
            _cmbElevMode.SelectedIndex = 0;
            _cmbElevMode.SelectedIndexChanged += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(_cmbElevMode); y += 36;

            AddLabel(tp, "Piping Plan Mandatory Layers & Annotations:", 8, y, true); y += 24;
            _chkLineNo = AddChk(tp, "Line Numbers (Size-Service-No-Spec)", 8, y, true);
            _chkElev = AddChk(tp, "BOP / CL Elevations & Risers", 195, y, true); y += 24;
            _chkInsu = AddChk(tp, "Insulation Dashed Envelope", 8, y, true);
            _chkFlow = AddChk(tp, "Flow Direction Arrows", 195, y, true); y += 24;
            _chkSlope = AddChk(tp, "Slope Callouts (1:100)", 8, y, true);
            _chkValv = AddChk(tp, "Valves, Reducers & Inst.", 195, y, true); y += 24;
            _chkSupp = AddChk(tp, "Pipe Support Symbols & Tags", 8, y, true);
            _chkTieIn = AddChk(tp, "Tie-In Point Flags (TP)", 195, y, true); y += 24;
            _chkEqui = AddChk(tp, "Equipment Outlines & CL", 8, y, true);
            _chkEqCoord = AddChk(tp, "Equipment E/N Coords", 195, y, true); y += 24;
            _chkNozz = AddChk(tp, "Nozzle Tags & Elevations", 8, y, true);
            _chkStru = AddChk(tp, "Structural Steel Background", 195, y, true); y += 24;
            _chkCoordGrid = AddChk(tp, "Coordinate Ticks (E / N)", 8, y, true);
            _chkGridBub = AddChk(tp, "Structural Grid Bubbles", 195, y, true); y += 24;
            _chkDims = AddChk(tp, "Auto-Dimensions (Grid/Pipe/Eq)", 8, y, true);
            _chkMatch = AddChk(tp, "4-Side Match Lines", 195, y, true); y += 24;
            _chkKeyPlan = AddChk(tp, "Key Plan & Plant North", 8, y, true);
            _chkNotes = AddChk(tp, "General Notes & Legend", 195, y, true);

            return tp;
        }

        private TabPage BuildTitleBlockTab()
        {
            var tp = new TabPage("3. Title & Match") { AutoScroll = true, Padding = new Padding(8) };
            int y = 8;
            _txtProject = AddTxt(tp, "Project Name:", 8, ref y, _settings.ProjectName);
            _txtClient = AddTxt(tp, "Client:", 8, ref y, _settings.ClientName);
            _txtContractor = AddTxt(tp, "Contractor:", 8, ref y, _settings.ContractorName);
            _txtTitle = AddTxt(tp, "Drawing Title:", 8, ref y, _settings.DrawingTitle);
            _txtDwgNo = AddTxt(tp, "Drawing No:", 8, ref y, _settings.DrawingNumber);
            _txtArea = AddTxt(tp, "Area / Unit:", 8, ref y, _settings.AreaUnit);
            _txtSheetOf = AddTxt(tp, "Sheet No:", 8, ref y, _settings.SheetOfSheets);
            _txtRev = AddTxt(tp, "Revision:", 8, ref y, _settings.Revision);
            _txtPurpose = AddTxt(tp, "Issue Purpose:", 8, ref y, _settings.IssuePurpose);
            _txtDrawn = AddTxt(tp, "Drawn By:", 8, ref y, _settings.DrawnBy);
            _txtChecked = AddTxt(tp, "Checked By:", 8, ref y, _settings.CheckedBy);
            _txtApproved = AddTxt(tp, "Approved By:", 8, ref y, _settings.ApprovedBy);

            y += 6;
            AddLabel(tp, "Match-Line Adjacent Drawing Numbers:", 8, y, true); y += 22;
            _txtMlN = AddTxt(tp, "Match North:", 8, ref y, _settings.MatchLineNorthDwg);
            _txtMlS = AddTxt(tp, "Match South:", 8, ref y, _settings.MatchLineSouthDwg);
            _txtMlE = AddTxt(tp, "Match East:", 8, ref y, _settings.MatchLineEastDwg);
            _txtMlW = AddTxt(tp, "Match West:", 8, ref y, _settings.MatchLineWestDwg);

            y += 6;
            AddLabel(tp, "PDMS DRAFT Target Hierarchy:", 8, y, true); y += 22;
            _txtDraftDept = AddTxt(tp, "DRAFT DEPT:", 8, ref y, _settings.DraftDeptName);
            _txtDraftRegi = AddTxt(tp, "DRAFT REGI:", 8, ref y, _settings.DraftRegiName);

            y += 6;
            Button btnUpd = new Button { Text = "Update Title Block on Preview", Left = 8, Top = y, Width = 355, Height = 30 };
            btnUpd.Click += (s, e) => ApplySettingsAndRebuild();
            tp.Controls.Add(btnUpd);
            return tp;
        }

        private TabPage BuildQcTab()
        {
            var tp = new TabPage("4. QC Audit") { Padding = new Padding(6) };
            _gridQc = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            _gridQc.Columns.Add("Sev", "Severity");
            _gridQc.Columns.Add("Cat", "Category");
            _gridQc.Columns.Add("El", "Element");
            _gridQc.Columns.Add("Msg", "QC Finding");
            _gridQc.Columns[0].FillWeight = 16;
            _gridQc.Columns[1].FillWeight = 20;
            _gridQc.Columns[2].FillWeight = 22;
            _gridQc.Columns[3].FillWeight = 42;
            tp.Controls.Add(_gridQc);
            return tp;
        }

        private void LoadZonesFromHost()
        {
            _chkZones.Items.Clear();
            if (_host != null && _host.IsConnected)
            {
                var zones = _host.GetAvailableZones();
                foreach (string z in zones)
                    _chkZones.Items.Add(z, true);
                SetStatus("Connected to " + _host.HostName + " — " + zones.Count + " Design Zone(s) found.");
            }
            else
            {
                foreach (string z in _model.IncludedZones)
                    _chkZones.Items.Add(z, true);
                SetStatus("Standalone Preview Mode — Demo Process Unit loaded.");
            }
        }

        private void ExtractFromPdms(bool ceOnly)
        {
            if (_host == null || !_host.IsConnected)
            {
                MessageBox.Show("PDMS is not connected in Standalone mode. Launch via PDMS Design/Draft toolbar or 'call !!pipingplan()'.",
                    "PDMS Piping Plan", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var selected = new List<string>();
            foreach (object item in _chkZones.CheckedItems)
                selected.Add(item.ToString());

            Cursor = Cursors.WaitCursor;
            try
            {
                string msg;
                PlantModelData extracted = _host.ExtractModelFromPdms(selected, ceOnly, out msg);
                if (extracted != null && (extracted.PipeSegments.Count > 0 || extracted.Equipment.Count > 0 || extracted.Structures.Count > 0))
                {
                    _model = extracted;
                    _settings.AutoFitBounds = true;
                    PlanBounds ob = _model.ComputeOverallBounds();
                    _settings.ClipBounds = ob;
                    _settings.SectionCutCoordMm = _settings.SectionCutIsEastWest ? ob.CenterN : ob.CenterE;
                    SyncControlsFromSettings();
                    RebuildPlan();
                }
                SetStatus(msg);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void ToggleDrawBoxMode()
        {
            bool next = !_canvas.DrawAreaBoxMode;
            _canvas.DrawAreaBoxMode = next;
            UpdateDrawBoxButtonVisual(next);
            if (next)
                SetStatus("DRAW AREA BOX ACTIVE: Click and drag a rectangle on the 2D Plan preview to generate Piping Plan for that region (ESC to cancel).");
            else
                SetStatus("Draw Area Box mode turned off.");
        }

        private void UpdateDrawBoxButtonVisual(bool active)
        {
            if (_btnDrawBox == null) return;
            _btnDrawBox.Text = active ? "Drawing Box..." : "Draw Area Box";
            _btnDrawBox.BackColor = active ? Color.FromArgb(220, 45, 35) : Color.FromArgb(225, 118, 18);
        }

        private void OnAreaBoxDrawn(double eMin, double eMax, double nMin, double nMax)
        {
            UpdateDrawBoxButtonVisual(false);
            _settings.AutoFitBounds = false;
            _settings.AutoScaleToFit = true;
            _settings.ClipBounds.EMin = eMin;
            _settings.ClipBounds.EMax = eMax;
            _settings.ClipBounds.NMin = nMin;
            _settings.ClipBounds.NMax = nMax;
            _settings.SectionCutCoordMm = _settings.SectionCutIsEastWest ? (0.5 * (nMin + nMax)) : (0.5 * (eMin + eMax));

            SyncControlsFromSettings();
            RebuildPlan();
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                "Cropped Piping Plan to Drawn Box: E {0:0}..{1:0} ({2:0.1}m) x N {3:0}..{4:0} ({5:0.1}m) | Scale 1:{6:0} | Ready for DXF/PDF/DRAFT!",
                eMin, eMax, (eMax - eMin) / 1000.0, nMin, nMax, (nMax - nMin) / 1000.0, _currentPlan.Sheet.ScaleDenom));
        }

        private void ResetToFullArea()
        {
            _canvas.DrawAreaBoxMode = false;
            UpdateDrawBoxButtonVisual(false);
            _settings.AutoFitBounds = true;
            _settings.AutoScaleToFit = true;
            PlanBounds ob = _model.ComputeOverallBounds();
            _settings.ClipBounds.EMin = ob.EMin;
            _settings.ClipBounds.EMax = ob.EMax;
            _settings.ClipBounds.NMin = ob.NMin;
            _settings.ClipBounds.NMax = ob.NMax;
            _settings.SectionCutCoordMm = _settings.SectionCutIsEastWest ? ob.CenterN : ob.CenterE;
            SyncControlsFromSettings();
            _canvas.ResetView();
            RebuildPlan();
            SetStatus("Reset to Full Plant Area (" + _model.PipeSegments.Count + " pipe segments).");
        }

        private void ApplyPdmsCeBounds()
        {
            if (_host == null || !_host.IsConnected)
            {
                MessageBox.Show("Use 'Draw Area Box' on the 2D preview in Standalone mode, or launch inside PDMS Design to use CE Volume Box.",
                    "PDMS CE Box", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            PlanBounds cb;
            string msg;
            if (_host.ReadCurrentElementBounds(out cb, out msg))
            {
                _settings.AutoFitBounds = false;
                _settings.AutoScaleToFit = true;
                _settings.ClipBounds = cb;
                _settings.SectionCutCoordMm = _settings.SectionCutIsEastWest ? cb.CenterN : cb.CenterE;
                SyncControlsFromSettings();
                _canvas.ResetView();
                RebuildPlan();
            }
            SetStatus(msg);
        }

        private void SyncControlsFromSettings()
        {
            _suppressUiEvents = true;
            try
            {
                _chkAutoFit.Checked = _settings.AutoFitBounds;
                _chkElevSlice.Checked = _settings.FilterByElevationSlice;
                SetNum(_numEMin, _settings.ClipBounds.EMin);
                SetNum(_numEMax, _settings.ClipBounds.EMax);
                SetNum(_numNMin, _settings.ClipBounds.NMin);
                SetNum(_numNMax, _settings.ClipBounds.NMax);
                SetNum(_numElMin, _settings.ClipBounds.ElMin);
                SetNum(_numElMax, _settings.ClipBounds.ElMax);
                _chkSecA.Checked = _settings.IncludeSectionCutA;
                _cmbSecDir.SelectedIndex = _settings.SectionCutIsEastWest ? 1 : 0;
                SetNum(_numSecCoord, _settings.SectionCutCoordMm);
                SetNum(_numSecDepth, _settings.SectionCutDepthMm);
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        private void ApplySettingsAndRebuild()
        {
            if (_suppressUiEvents) return;
            _settings.AutoFitBounds = _chkAutoFit.Checked;
            _settings.FilterByElevationSlice = _chkElevSlice.Checked;
            _settings.ClipBounds.EMin = (double)_numEMin.Value;
            _settings.ClipBounds.EMax = Math.Max(_settings.ClipBounds.EMin + 1000, (double)_numEMax.Value);
            _settings.ClipBounds.NMin = (double)_numNMin.Value;
            _settings.ClipBounds.NMax = Math.Max(_settings.ClipBounds.NMin + 1000, (double)_numNMax.Value);
            _settings.ClipBounds.ElMin = (double)_numElMin.Value;
            _settings.ClipBounds.ElMax = Math.Max(_settings.ClipBounds.ElMin + 500, (double)_numElMax.Value);

            _settings.IncludeSectionCutA = _chkSecA.Checked;
            _settings.SectionCutIsEastWest = (_cmbSecDir.SelectedIndex == 1);
            _settings.SectionCutCoordMm = (double)_numSecCoord.Value;
            _settings.SectionCutDepthMm = (double)_numSecDepth.Value;

            _settings.SheetSize = (IsoSheetSize)Math.Max(0, _cmbSheet.SelectedIndex);
            double[] scales = { 20, 25, 30, 33.33, 50, 75, 100, 150, 200 };
            if (_cmbScale.SelectedIndex >= 0 && _cmbScale.SelectedIndex < scales.Length)
                _settings.ScaleDenominator = scales[_cmbScale.SelectedIndex];
            _settings.DoubleLineRule = (DoubleLineMode)Math.Max(0, _cmbDblLine.SelectedIndex);
            _settings.ElevationMode = (_cmbElevMode.SelectedIndex == 1) ? ElevationLabelMode.CL : ElevationLabelMode.BOP;

            _settings.ShowLineNumbers = _chkLineNo.Checked;
            _settings.ShowElevations = _chkElev.Checked;
            _settings.ShowInsulationEnvelope = _chkInsu.Checked;
            _settings.ShowFlowArrows = _chkFlow.Checked;
            _settings.ShowSlopeArrows = _chkSlope.Checked;
            _settings.ShowValvesAndFittings = _chkValv.Checked;
            _settings.ShowSupportTags = _chkSupp.Checked;
            _settings.ShowTieInFlags = _chkTieIn.Checked;
            _settings.ShowEquipmentOutlines = _chkEqui.Checked;
            _settings.ShowEquipmentCoords = _chkEqCoord.Checked;
            _settings.ShowNozzleTags = _chkNozz.Checked;
            _settings.ShowStructuralSteel = _chkStru.Checked;
            _settings.ShowCoordinateGrid = _chkCoordGrid.Checked;
            _settings.ShowStructuralGridBubbles = _chkGridBub.Checked;
            _settings.ShowAutoDimensions = _chkDims.Checked;
            _settings.ShowMatchLines = _chkMatch.Checked;
            _settings.ShowKeyPlan = _chkKeyPlan.Checked;
            _settings.ShowLegendAndNotes = _chkNotes.Checked;

            _settings.ProjectName = _txtProject.Text;
            _settings.ClientName = _txtClient.Text;
            _settings.ContractorName = _txtContractor.Text;
            _settings.DrawingTitle = _txtTitle.Text;
            _settings.DrawingNumber = _txtDwgNo.Text;
            _settings.AreaUnit = _txtArea.Text;
            _settings.SheetOfSheets = _txtSheetOf.Text;
            _settings.Revision = _txtRev.Text;
            _settings.IssuePurpose = _txtPurpose.Text;
            _settings.DrawnBy = _txtDrawn.Text;
            _settings.CheckedBy = _txtChecked.Text;
            _settings.ApprovedBy = _txtApproved.Text;
            _settings.MatchLineNorthDwg = _txtMlN.Text;
            _settings.MatchLineSouthDwg = _txtMlS.Text;
            _settings.MatchLineEastDwg = _txtMlE.Text;
            _settings.MatchLineWestDwg = _txtMlW.Text;
            _settings.DraftDeptName = _txtDraftDept.Text;
            _settings.DraftRegiName = _txtDraftRegi.Text;

            RebuildPlan();
        }

        private void RebuildPlan()
        {
            _currentPlan = PipingPlanLayoutEngine.BuildPlan(_model, _settings);
            _canvas.Plan = _currentPlan;

            _gridQc.Rows.Clear();
            foreach (var q in _currentPlan.QcIssues)
            {
                int idx = _gridQc.Rows.Add(q.Severity.ToString(), q.Category, q.ElementName, q.Message);
                if (q.Severity == QcSeverity.Error) _gridQc.Rows[idx].DefaultCellStyle.BackColor = Color.MistyRose;
                else if (q.Severity == QcSeverity.Warning) _gridQc.Rows[idx].DefaultCellStyle.BackColor = Color.LemonChiffon;
            }
            SetStatus(string.Format(CultureInfo.InvariantCulture,
                "Plan [{0}] | ISO {1} | Scale 1:{2:0} | Pipes: {3} | Equip: {4} | Supports: {5} | Dims: {6} | QC: {7} item(s)",
                _settings.DrawingNumber, _settings.SheetSize, _currentPlan.Sheet.ScaleDenom,
                _currentPlan.VisiblePipes.Count, _currentPlan.VisibleEquipment.Count,
                _currentPlan.VisibleSupports.Count, _currentPlan.Dimensions.Count, _currentPlan.QcIssues.Count));
        }

        private void ExportDxf()
        {
            ApplySettingsAndRebuild();
            using (var sfd = new SaveFileDialog { Filter = "AutoCAD DXF (*.dxf)|*.dxf", FileName = _settings.DrawingNumber + ".dxf" })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                DxfPlanExporter.Export(_currentPlan, sfd.FileName);
                SetStatus("Exported AutoCAD DXF: " + sfd.FileName);
                MessageBox.Show("AutoCAD DXF Piping Plan exported successfully:\n" + sfd.FileName, "DXF Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ExportPdf()
        {
            ApplySettingsAndRebuild();
            using (var sfd = new SaveFileDialog { Filter = "Vector PDF (*.pdf)|*.pdf", FileName = _settings.DrawingNumber + ".pdf" })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                PdfPlanExporter.Export(_currentPlan, sfd.FileName);
                SetStatus("Exported Vector PDF: " + sfd.FileName);
                MessageBox.Show("Vector PDF Piping Plan exported successfully:\n" + sfd.FileName, "PDF Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ExportPng()
        {
            ApplySettingsAndRebuild();
            using (var sfd = new SaveFileDialog { Filter = "High-Res PNG (*.png)|*.png", FileName = _settings.DrawingNumber + ".png" })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                using (Bitmap bmp = _canvas.RenderToBitmap(3200))
                    bmp.Save(sfd.FileName, ImageFormat.Png);
                SetStatus("Exported High-Res PNG: " + sfd.FileName);
                MessageBox.Show("High-Resolution PNG exported successfully:\n" + sfd.FileName, "PNG Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void BuildOrExportDraftMacro()
        {
            ApplySettingsAndRebuild();
            string macro = PdmsDraftMacroGenerator.Generate(_currentPlan, _model, null);

            if (_host != null && _host.IsConnected && _host.IsDraftModule)
            {
                string msg;
                bool ok = _host.ExecuteDraftMacro(macro, out msg);
                SetStatus(msg);
                MessageBox.Show(msg, ok ? "PDMS DRAFT Created" : "PDMS DRAFT Error", MessageBoxButtons.OK,
                    ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                return;
            }

            using (var sfd = new SaveFileDialog { Filter = "PDMS DRAFT Macro (*.mac)|*.mac", FileName = _settings.DrawingNumber + "_DRAFT.mac" })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(sfd.FileName, macro);
                SetStatus("Exported PDMS DRAFT Macro: " + sfd.FileName);
                MessageBox.Show("PDMS DRAFT Macro saved:\n" + sfd.FileName + "\n\nRun in PDMS DRAFT via: $M \"" + sfd.FileName.Replace("\\", "/") + "\"",
                    "PDMS DRAFT Macro", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ExportSchedulesCsv()
        {
            ApplySettingsAndRebuild();
            using (var fbd = new FolderBrowserDialog { Description = "Select folder for Piping Plan Schedules (Line List, Equipment/Nozzles, Valves, Supports)" })
            {
                if (fbd.ShowDialog(this) != DialogResult.OK) return;
                var files = ScheduleCsvExporter.ExportAll(_currentPlan, fbd.SelectedPath);
                SetStatus("Exported " + files.Count + " engineering CSV schedules to " + fbd.SelectedPath);
                MessageBox.Show("Exported 4 Excel-ready schedules:\n- " + string.Join("\n- ", files.ToArray()),
                    "Schedules Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void SetStatus(string msg)
        {
            if (_lblStatus != null) _lblStatus.Text = msg;
        }

        private static Button MakeToolbarBtn(string text, Color bg, int w)
        {
            return new Button
            {
                Text = text,
                Width = w,
                Height = 30,
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Margin = new Padding(2, 1, 2, 1)
            };
        }

        private static void AddLabel(Control parent, string text, int x, int y, bool bold)
        {
            parent.Controls.Add(new Label
            {
                Text = text,
                Left = x,
                Top = y,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.75f, bold ? FontStyle.Bold : FontStyle.Regular)
            });
        }

        private NumericUpDown AddNum(Control parent, string label, int x, int y, decimal min, decimal max, decimal val)
        {
            parent.Controls.Add(new Label { Text = label, Left = x, Top = y + 3, Width = 68 });
            var n = new NumericUpDown { Left = x + 70, Top = y, Width = 104, Minimum = min, Maximum = max, Increment = 500, Value = val };
            parent.Controls.Add(n);
            return n;
        }

        private static void SetNum(NumericUpDown n, double val)
        {
            decimal d = (decimal)Math.Max((double)n.Minimum, Math.Min((double)n.Maximum, Math.Round(val)));
            n.Value = d;
        }

        private CheckBox AddChk(Control parent, string text, int x, int y, bool chk)
        {
            var c = new CheckBox { Text = text, Left = x, Top = y, Width = 184, Checked = chk };
            c.CheckedChanged += (s, e) => ApplySettingsAndRebuild();
            parent.Controls.Add(c);
            return c;
        }

        private static TextBox AddTxt(Control parent, string label, int x, ref int y, string val)
        {
            parent.Controls.Add(new Label { Text = label, Left = x, Top = y + 3, Width = 102 });
            var tb = new TextBox { Left = x + 106, Top = y, Width = 258, Text = val ?? "" };
            parent.Controls.Add(tb);
            y += 26;
            return tb;
        }
    }
}
