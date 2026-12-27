using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using PipingIso.Core;

using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    /// <summary>
    /// CAESAR II & ANSYS Mechanical 3D Piping Stress, Thermal Flexibility & ASME B31.3 Analyzer Form
    /// Includes:
    /// - 3D Shaded Valves, Flanges, Reducers, Elbows, Equipment Vessels & Green 3D CAESAR II Restraint Symbols
    /// - Interactive Manual Support & Fitting Entry (Click on 3D Pipe or Insert at Exact Distance)
    /// - Revit Family Selector (.rfa Loader + Loaded FamilySymbol Picker + 3D DirectShape Generator) to place supports at exact 3D coordinates in Revit
    /// - Automated Persian Engineering Diagnostics & Complete Interactive Stress Guide
    /// </summary>
    public class PipingStressForm : Form
    {
        private readonly Autodesk.Revit.UI.UIDocument _uiDoc;
        private readonly List<PipeLine> _isoLines;
        private readonly ProjectSettings _settings;

        private PipingStressInput _input = new PipingStressInput();
        private PipingStressResult _result = new PipingStressResult();

        // Top controls
        private ComboBox _cmbIsoLine;
        private ComboBox _cmbMaterial;
        private ComboBox _cmbSchedule;
        private NumericUpDown _numOpTemp;
        private NumericUpDown _numAmbTemp;
        private NumericUpDown _numDesPress;
        private NumericUpDown _numCorrAllow;
        private NumericUpDown _numSeismicG;
        private ComboBox _cmbLoadCase;
        private ComboBox _cmbContourField;
        private TrackBar _trkDeformScale;
        private Label _lblDeformScale;
        private CheckBox _chkShowGhost;
        private CheckBox _chkShowSupports;
        private ComboBox _cmbNodeTagFilter;
        private ComboBox _cmbReportViewMode;
        private TextBox _txtPreparedBy;
        private TextBox _txtCheckedBy;
        private TextBox _txtApprovedBy;

        // Manual Support & Revit Family Placement Controls
        private ComboBox _cmbManualSupportType;
        private NumericUpDown _numInsertDistM;
        private Button _btnClickPlace3D;
        private bool _isClickSupportMode;
        private int _hoverNodeIndex = -1;
        private PointF _hoverScreenPt = PointF.Empty;
        private string _lastSupportPlacedMsg = "";
        private Timer _toastTimer;
        private ComboBox _cmbRevitFamily;
        private CheckBox _chkPlaceSelectedOnly;
        private readonly List<RevitSupportFamilyItem> _loadedSupportFamilies = new List<RevitSupportFamilyItem>();

        // KPI Banner Labels
        private Label _lblBannerStatus;
        private Label _lblKpiCodeRatio;
        private Label _lblKpiMaxSus;
        private Label _lblKpiMaxExp;
        private Label _lblKpiMaxVm;
        private Label _lblKpiMaxDisp;
        private Label _lblKpiAnchorF;

        // Main Split & Tabs
        private TabControl _rightTabs;
        private DoubleBufferedPanel _canvas3D;
        private DoubleBufferedPanel _canvas2D;
        private DataGridView _gridNodes;
        private DataGridView _gridSupports;
        private DataGridView _gridSprings;
        private DataGridView _gridNozzles;
        private DataGridView _gridFormulas;
        private DataGridView _gridDiagnostics;
        private TextBox _txtGuideContent;
        private bool _suppressEvents;

        // 3D Camera Orbit State & Hit Testing
        private float _yawDeg = -38f;
        private float _pitchDeg = 24f;
        private float _zoom = 1.05f;
        private PointF _panOffset = PointF.Empty;
        private Point _lastMouse;
        private bool _isDragging;
        private bool _isPanning;
        private readonly List<(PointF p1, PointF p2, int nodeIndex)> _screenSegments3D = new List<(PointF p1, PointF p2, int nodeIndex)>();

        private sealed class RevitSupportFamilyItem
        {
            public Autodesk.Revit.DB.FamilySymbol Symbol { get; set; }
            public string DisplayName { get; set; } = "";
            public bool IsBuiltInDirectShape { get; set; }
            public override string ToString() => DisplayName;
        }

        private sealed class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }
        }

        public PipingStressForm(
            Autodesk.Revit.UI.UIDocument uiDoc,
            List<PipeLine> isoLines,
            ProjectSettings settings,
            string initialLineName = null)
        {
            _uiDoc = uiDoc;
            _isoLines = isoLines ?? new List<PipeLine>();
            _settings = settings ?? new ProjectSettings();

            Text = "Piping Tools — 3D Piping & Duct Stress / Flexibility Analyzer (CAESAR II / ANSYS 3D / ASME B31.3 & SMACNA)";
            Width = 1560;
            Height = 940;
            MinimumSize = new Size(1260, 780);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 23, 42);
            ForeColor = Color.FromArgb(241, 245, 249);
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);

            BuildUi();
            PopulateRevitSupportFamilies();
            PopulateIsoLines(initialLineName);
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(10)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128)); // Top Config Bar
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));  // KPI Summary Strip
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Split Workspace
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));  // Bottom Sign-Off & Report Bar

            root.Controls.Add(BuildTopConfigPanel(), 0, 0);
            root.Controls.Add(BuildKpiStripPanel(), 0, 1);
            root.Controls.Add(BuildWorkspaceSplit(), 0, 2);
            root.Controls.Add(BuildBottomBar(), 0, 3);

            Controls.Add(root);
        }

        private Control BuildTopConfigPanel()
        {
            var card = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.FromArgb(24, 35, 54),
                Padding = new Padding(10, 6, 10, 6)
            };
            ManagerForm.AttachGlassPanelPaint(
                card,
                Color.FromArgb(30, 44, 68),
                Color.FromArgb(16, 25, 42),
                Color.FromArgb(51, 78, 115),
                Color.FromArgb(56, 189, 248));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Row 1: ISO Line, Pipe Material, Schedule, T_op, T_amb, P_des, Corr, Seismic
            var row1 = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };

            _cmbIsoLine = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 210,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White
            };
            _cmbIsoLine.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                LoadSelectedIsoLine();
            };
            row1.Controls.Add(LabeledControl("ISO Line Number:", _cmbIsoLine, 215));

            _cmbMaterial = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 210,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White
            };
            foreach (var mat in PipingStressCalculator.Materials)
                _cmbMaterial.Items.Add(mat.Code);
            _cmbMaterial.SelectedIndex = 0;
            _cmbMaterial.SelectedIndexChanged += (s, e) => Recalculate();
            row1.Controls.Add(LabeledControl("Material Spec (ASME B31.3):", _cmbMaterial, 215));

            _cmbSchedule = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 85,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White
            };
            _cmbSchedule.Items.AddRange(new object[]
            {
                "STD", "40", "80", "XS", "160", "10S",
                "SMACNA-Auto", "26ga (0.55)", "24ga (0.70)", "22ga (0.85)", "20ga (1.00)", "18ga (1.31)", "16ga (1.61)", "3mm Flue"
            });
            _cmbSchedule.SelectedIndex = 1;
            _cmbSchedule.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                ApplyScheduleThickness();
                Recalculate();
            };
            row1.Controls.Add(LabeledControl("Schedule:", _cmbSchedule, 90));

            _numOpTemp = MakeNumeric(-50, 650, 185, 1, "°C");
            _numOpTemp.ValueChanged += (s, e) => Recalculate();
            row1.Controls.Add(LabeledControl("T_oper (°C):", _numOpTemp, 95));

            _numAmbTemp = MakeNumeric(-40, 60, 21, 1, "°C");
            _numAmbTemp.ValueChanged += (s, e) => Recalculate();
            row1.Controls.Add(LabeledControl("T_amb (°C):", _numAmbTemp, 90));

            _numDesPress = MakeNumeric(0, 250, 16, 3, "bar");
            _numDesPress.ValueChanged += (s, e) => Recalculate();
            row1.Controls.Add(LabeledControl("P_design (bar):", _numDesPress, 100));

            _numCorrAllow = MakeNumeric(0, 6, 1.5m, 1, "mm");
            _numCorrAllow.ValueChanged += (s, e) => Recalculate();
            row1.Controls.Add(LabeledControl("Corr. c (mm):", _numCorrAllow, 95));

            _numSeismicG = MakeNumeric(0, 1.5m, 0.25m, 2, "g");
            _numSeismicG.Increment = 0.05m;
            _numSeismicG.ValueChanged += (s, e) => Recalculate();
            row1.Controls.Add(LabeledControl("Seismic (g):", _numSeismicG, 90));

            var btnOpenGuideTop = MakeButton("📘 تحلیل هوشمند و راهنما", Color.FromArgb(124, 58, 237), (s, e) =>
            {
                if (_rightTabs != null && _rightTabs.TabCount >= 5)
                    _rightTabs.SelectedIndex = 4;
            });
            btnOpenGuideTop.Margin = new Padding(8, 16, 4, 0);
            row1.Controls.Add(btnOpenGuideTop);

            // Row 2: CAESAR II Load Case, ANSYS Contour Field, Deformation Magnification Slider, Toggles
            var row2 = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };

            _cmbLoadCase = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 235,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(56, 189, 248)
            };
            _cmbLoadCase.Items.AddRange(new object[]
            {
                "L3: OPE = W + P1 + T1 (Operating)",
                "L2: SUS = W + P1 (Sustained SL <= Sh)",
                "L4: EXP = L3 - L2 (Thermal SE <= SA)",
                "L5: OCC = W + P1 + EQ (Occasional <= 1.33Sh)",
                "L1: HYD = W + Ph (Hydrotest 1.5xP)"
            });
            _cmbLoadCase.SelectedIndex = 0;
            _cmbLoadCase.SelectedIndexChanged += (s, e) =>
            {
                _canvas3D?.Invalidate();
                _canvas2D?.Invalidate();
            };
            row2.Controls.Add(LabeledControl("CAESAR II Load Case:", _cmbLoadCase, 240));

            _cmbContourField = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 215,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(250, 204, 21)
            };
            _cmbContourField.Items.AddRange(new object[]
            {
                "Von Mises Stress σ_vm (MPa)",
                "B31.3 Code Utilization (%)",
                "Thermal Displacement |U| (mm)",
                "Sustained Stress SL (MPa)",
                "Expansion Stress SE (MPa)"
            });
            _cmbContourField.SelectedIndex = 0;
            _cmbContourField.SelectedIndexChanged += (s, e) =>
            {
                _canvas3D?.Invalidate();
                _canvas2D?.Invalidate();
            };
            row2.Controls.Add(LabeledControl("ANSYS 3D Contour Field:", _cmbContourField, 220));

            _trkDeformScale = new TrackBar
            {
                Minimum = 1,
                Maximum = 100,
                Value = 25,
                Width = 120,
                TickStyle = TickStyle.None,
                Height = 26
            };
            _lblDeformScale = new Label
            {
                Text = "Deform Scale: 25x",
                AutoSize = true,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold)
            };
            _trkDeformScale.Scroll += (s, e) =>
            {
                _lblDeformScale.Text = $"Deform Scale: {_trkDeformScale.Value}x";
                _canvas3D?.Invalidate();
                _canvas2D?.Invalidate();
            };
            var deformBox = new Panel { Width = 130, Height = 46, BackColor = Color.Transparent };
            _lblDeformScale.Location = new Point(2, 0);
            _trkDeformScale.Location = new Point(0, 17);
            deformBox.Controls.Add(_lblDeformScale);
            deformBox.Controls.Add(_trkDeformScale);
            row2.Controls.Add(deformBox);

            _chkShowGhost = new CheckBox
            {
                Text = "Ghost Wireframe",
                Checked = true,
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(226, 232, 240),
                Padding = new Padding(4, 14, 4, 0)
            };
            _chkShowGhost.CheckedChanged += (s, e) => { _canvas3D?.Invalidate(); _canvas2D?.Invalidate(); };
            row2.Controls.Add(_chkShowGhost);

            _chkShowSupports = new CheckBox
            {
                Text = "3D Green Supports & Valves",
                Checked = true,
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(134, 239, 172),
                Padding = new Padding(4, 14, 4, 0)
            };
            _chkShowSupports.CheckedChanged += (s, e) => { _canvas3D?.Invalidate(); _canvas2D?.Invalidate(); };
            row2.Controls.Add(_chkShowSupports);

            _cmbNodeTagFilter = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 195,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(226, 232, 240)
            };
            _cmbNodeTagFilter.Items.AddRange(new object[]
            {
                "📌 نودها: فقط اصلی و انتخابی",
                "📌 نودها: تمامی نودها",
                "📌 نودها: غیرفعال (مخفی)"
            });
            _cmbNodeTagFilter.SelectedIndex = 0;
            _cmbNodeTagFilter.SelectedIndexChanged += (s, e) => { _canvas3D?.Invalidate(); _canvas2D?.Invalidate(); };
            row2.Controls.Add(LabeledControl("نمایش برچسب‌ها:", _cmbNodeTagFilter, 200));

            var btnZoomIn = MakeButton("➕ زوم +", Color.FromArgb(51, 65, 85), (s, e) =>
            {
                _zoom = Math.Min(30.0f, _zoom * 1.35f);
                _canvas3D?.Invalidate();
            });
            btnZoomIn.Margin = new Padding(4, 12, 1, 0);
            row2.Controls.Add(btnZoomIn);

            var btnZoomOut = MakeButton("➖ زوم -", Color.FromArgb(51, 65, 85), (s, e) =>
            {
                _zoom = Math.Max(0.2f, _zoom * 0.74f);
                _canvas3D?.Invalidate();
            });
            btnZoomOut.Margin = new Padding(1, 12, 3, 0);
            row2.Controls.Add(btnZoomOut);

            var btnReset3D = MakeButton("🔍 Fit View", Color.FromArgb(51, 65, 85), (s, e) =>
            {
                _yawDeg = -38f;
                _pitchDeg = 24f;
                _zoom = 1.0f;
                _panOffset = PointF.Empty;
                _canvas3D?.Invalidate();
            });
            btnReset3D.Margin = new Padding(3, 12, 4, 0);
            row2.Controls.Add(btnReset3D);

            card.Controls.Add(row1, 0, 0);
            card.Controls.Add(row2, 0, 1);
            return card;
        }

        private Control BuildKpiStripPanel()
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 7,
                RowCount = 1,
                BackColor = Color.FromArgb(15, 23, 42),
                Margin = new Padding(0, 4, 0, 4)
            };
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            for (int i = 0; i < 7; i++)
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 7f));

            _lblBannerStatus = MakeKpiCard(grid, 0, "ASME B31.3 STATUS", "PASS", Color.FromArgb(16, 185, 129));
            _lblKpiCodeRatio = MakeKpiCard(grid, 1, "MAX CODE RATIO", "0.0 %", Color.FromArgb(56, 189, 248));
            _lblKpiMaxSus = MakeKpiCard(grid, 2, "SUSTAINED SL / Sh", "0.0 / 138 MPa", Color.FromArgb(96, 165, 250));
            _lblKpiMaxExp = MakeKpiCard(grid, 3, "EXPANSION SE / SA", "0.0 / 207 MPa", Color.FromArgb(250, 204, 21));
            _lblKpiMaxVm = MakeKpiCard(grid, 4, "PEAK VON MISES σ_vm", "0.0 MPa", Color.FromArgb(244, 114, 182));
            _lblKpiMaxDisp = MakeKpiCard(grid, 5, "MAX THERMAL DISP", "0.0 mm", Color.FromArgb(52, 211, 153));
            _lblKpiAnchorF = MakeKpiCard(grid, 6, "MAX SUPPORT LOAD", "0 N", Color.FromArgb(167, 139, 250));

            return grid;
        }

        private Label MakeKpiCard(TableLayoutPanel parent, int col, string title, string initialValue, Color accent)
        {
            var cardLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.FromArgb(26, 38, 59),
                Margin = new Padding(3),
                Padding = new Padding(8, 5, 8, 5)
            };
            ManagerForm.AttachGlassPanelPaint(
                cardLayout,
                Color.FromArgb(32, 46, 71),
                Color.FromArgb(17, 26, 44),
                Color.FromArgb(51, 75, 110),
                accent);
            cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
            cardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var lblTitle = new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            var lblVal = new Label
            {
                Text = initialValue,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = accent,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            cardLayout.Controls.Add(lblTitle, 0, 0);
            cardLayout.Controls.Add(lblVal, 0, 1);
            parent.Controls.Add(cardLayout, col, 0);
            return lblVal;
        }

        private Control BuildWorkspaceSplit()
        {
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterDistance = 595,
                BackColor = Color.FromArgb(15, 23, 42)
            };

            // Left Panel: Interactive Node Grid + Manual Support Entry + Revit Family Placement Box
            var leftPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.FromArgb(24, 35, 54),
                Padding = new Padding(6)
            };
            ManagerForm.AttachGlassPanelPaint(
                leftPanel,
                Color.FromArgb(30, 44, 68),
                Color.FromArgb(16, 25, 42),
                Color.FromArgb(51, 78, 115),
                Color.FromArgb(56, 189, 248));
            leftPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));  // Top action buttons
            leftPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));  // Editable Nodes/Supports Grid
            leftPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 152f)); // Manual Support Insertion & Revit 3D Placement Box

            var leftHeader = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(2, 2, 2, 2)
            };
            var lblLeftTitle = new Label
            {
                Text = "CAESAR II Nodes, Valves, Flanges & Supports:",
                Dock = DockStyle.Left,
                AutoSize = false,
                Width = 245,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 8.8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(56, 189, 248)
            };
            var rightBtnFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0)
            };
            var btnAutoSupports = MakeButton("چیدمان خودکار ساپورت", Color.FromArgb(14, 116, 144), (s, e) => AutoAssignSupports());
            var btnAddValve = MakeButton("+ درج شیر/فلنج", Color.FromArgb(217, 119, 6), (s, e) => InsertInlineValveWithFlanges());
            var btnAddLoop = MakeButton("+ Expansion Loop", Color.FromArgb(79, 70, 229), (s, e) => InsertExpansionLoop());
            rightBtnFlow.Controls.Add(btnAutoSupports);
            rightBtnFlow.Controls.Add(btnAddValve);
            rightBtnFlow.Controls.Add(btnAddLoop);

            leftHeader.Controls.Add(rightBtnFlow);
            leftHeader.Controls.Add(lblLeftTitle);

            _gridNodes = CreateStyledGrid();
            _gridNodes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Node", HeaderText = "Node", Width = 52, ReadOnly = true });
            _gridNodes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Segment / Fitting", Width = 118 });
            _gridNodes.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Kind",
                HeaderText = "Type (نوع)",
                Width = 82,
                DataSource = Enum.GetNames(typeof(StressComponentKind)),
                FlatStyle = FlatStyle.Flat
            });
            _gridNodes.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Support",
                HeaderText = "Support (ساپورت)",
                Width = 108,
                DataSource = Enum.GetNames(typeof(PipeSupportType)),
                FlatStyle = FlatStyle.Flat
            });
            _gridNodes.Columns.Add(new DataGridViewTextBoxColumn { Name = "DN", HeaderText = "DN", Width = 46 });
            _gridNodes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Thk", HeaderText = "t (mm)", Width = 50 });
            _gridNodes.Columns.Add(new DataGridViewTextBoxColumn { Name = "SIF", HeaderText = "SIF i", Width = 48, ReadOnly = true });
            _gridNodes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ratio", HeaderText = "Code %", Width = 60, ReadOnly = true });

            _gridNodes.CellValueChanged += (s, e) =>
            {
                if (_suppressEvents || e.RowIndex < 0) return;
                SyncGridToInput();
                Recalculate();
            };
            _gridNodes.SelectionChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                _canvas3D?.Invalidate();
                _canvas2D?.Invalidate();
            };
            _gridNodes.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_gridNodes.IsCurrentCellDirty && _gridNodes.CurrentCell is DataGridViewComboBoxCell)
                    _gridNodes.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };

            leftPanel.Controls.Add(leftHeader, 0, 0);
            leftPanel.Controls.Add(_gridNodes, 0, 1);
            leftPanel.Controls.Add(BuildManualSupportAndRevitPlacementCard(), 0, 2);
            split.Panel1.Controls.Add(leftPanel);

            // Right Panel: Tabbed 3D ANSYS Deformed View, 2D Plan Stress Sheet, Support & Spring Table, Formula Audit, Engineering Analysis & Guide
            _rightTabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
            };

            // Tab 1: 3D ANSYS Mechanical Deformed & Stress Contour Viewport
            var tab3D = new TabPage("3D ANSYS Stress, Valves & Supports");
            _canvas3D = new DoubleBufferedPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(9, 13, 22) };
            _canvas3D.Paint += Paint3DStressViewport;
            Attach3DMouseHandlers(_canvas3D);
            tab3D.Controls.Add(_canvas3D);
            _rightTabs.TabPages.Add(tab3D);

            // Tab 2: 2D Engineering Plan & Isometric Stress Sheet
            var tab2D = new TabPage("2D Plan & Elevation Stress Sheet");
            _canvas2D = new DoubleBufferedPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(15, 23, 42) };
            _canvas2D.Paint += Paint2DStressPlan;
            tab2D.Controls.Add(_canvas2D);
            _rightTabs.TabPages.Add(tab2D);

            // Tab 3: Support Reactions, Spring Hanger Sizing & API 610 Nozzle Check
            var tabSupports = new TabPage("Supports, Spring Hangers & Nozzles");
            tabSupports.Controls.Add(BuildSupportsAndNozzlesTab());
            _rightTabs.TabPages.Add(tabSupports);

            // Tab 4: Step-by-Step ASME B31.3 Formula Verification Audit
            var tabAudit = new TabPage("ASME B31.3 Formula Audit");
            tabAudit.Controls.Add(BuildFormulaAuditTab());
            _rightTabs.TabPages.Add(tabAudit);

            // Tab 5: Intelligent Engineering Analysis & Comprehensive Guide (تحلیل هوشمند و راهنمای جامع)
            var tabGuide = new TabPage("📘 تحلیل مهندسی و راهنمای جامع");
            tabGuide.Controls.Add(BuildAnalysisAndGuideTab());
            _rightTabs.TabPages.Add(tabGuide);

            split.Panel2.Controls.Add(_rightTabs);
            return split;
        }

        private Control BuildManualSupportAndRevitPlacementCard()
        {
            var box = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(8, 6, 8, 6),
                Margin = new Padding(0, 4, 0, 0)
            };
            box.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
            box.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));
            box.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var lblHdr = new Label
            {
                Text = "🔧 درج دستی ساپورت در محیط تحلیل و نشاندن فمیلی ساپورت در مدل سه‌بعدی رویت (Revit 3D Support Placement):",
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(74, 222, 128)
            };
            box.Controls.Add(lblHdr, 0, 0);

            // Row 1: Manual Support Insertion (Type + Distance + Insert Button + Click on 3D Pipe Button + Delete Support)
            var manualFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = new Padding(0)
            };

            _cmbManualSupportType = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 148,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(134, 239, 172)
            };
            _cmbManualSupportType.Items.AddRange(new object[]
            {
                "ShoeZ (کفشک تکیه‌گاهی)",
                "GuideXY (گاید جانبی)",
                "SpringHanger (اسپرینگ هنگر)",
                "Anchor (تکیه‌گاه صلب گیردار)",
                "Snubber (ضربه‌گیر لرزه‌ای)",
                "None (حذف ساپورت)"
            });
            _cmbManualSupportType.SelectedIndex = 0;
            _cmbManualSupportType.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                if (!_isClickSupportMode)
                {
                    _isClickSupportMode = true;
                    if (_btnClickPlace3D != null)
                    {
                        _btnClickPlace3D.Text = "🎯 کلیک روی لوله فعال...";
                        _btnClickPlace3D.BackColor = Color.FromArgb(225, 29, 72);
                    }
                    if (_canvas3D != null) _canvas3D.Cursor = Cursors.Cross;
                }
                _canvas3D?.Invalidate();
            };
            manualFlow.Controls.Add(LabeledControl("نوع ساپورت دستی:", _cmbManualSupportType, 152));

            _numInsertDistM = MakeNumeric(0.1m, 50.0m, 1.0m, 2, "m");
            _numInsertDistM.Increment = 0.25m;
            _numInsertDistM.Width = 70;
            manualFlow.Controls.Add(LabeledControl("فاصله در قطعه (m):", _numInsertDistM, 102));

            var btnInsertAtDist = MakeButton("+ درج ساپورت در فاصله", Color.FromArgb(22, 163, 74), (s, e) => InsertManualSupportAtDistance());
            btnInsertAtDist.Margin = new Padding(4, 16, 4, 0);
            manualFlow.Controls.Add(btnInsertAtDist);

            _btnClickPlace3D = MakeButton("🎯 کلیک روی لوله 3D", Color.FromArgb(2, 132, 199), (s, e) => ToggleClickSupportMode());
            _btnClickPlace3D.Margin = new Padding(4, 16, 4, 0);
            manualFlow.Controls.Add(_btnClickPlace3D);

            var btnQuickShoe = MakeButton("👞 ShoeZ", Color.FromArgb(16, 185, 129), (s, e) => ApplySupportToCurrentNode(PipeSupportType.ShoeZ));
            btnQuickShoe.Margin = new Padding(2, 16, 2, 0);
            manualFlow.Controls.Add(btnQuickShoe);

            var btnQuickGuide = MakeButton("↔️ Guide", Color.FromArgb(14, 116, 144), (s, e) => ApplySupportToCurrentNode(PipeSupportType.GuideXY));
            btnQuickGuide.Margin = new Padding(2, 16, 2, 0);
            manualFlow.Controls.Add(btnQuickGuide);

            var btnQuickSpring = MakeButton("🌀 Spring", Color.FromArgb(124, 58, 237), (s, e) => ApplySupportToCurrentNode(PipeSupportType.SpringHanger));
            btnQuickSpring.Margin = new Padding(2, 16, 2, 0);
            manualFlow.Controls.Add(btnQuickSpring);

            var btnClearAll = MakeButton("🗑️ حذف همه", Color.FromArgb(185, 28, 28), (s, e) => ClearAllSupports());
            btnClearAll.Margin = new Padding(4, 16, 2, 0);
            manualFlow.Controls.Add(btnClearAll);

            box.Controls.Add(manualFlow, 0, 1);

            // Row 2: Revit Support Family Selector + Load .rfa + Place in Revit 3D Model
            var revitFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = new Padding(0)
            };

            _cmbRevitFamily = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 225,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(250, 204, 21)
            };
            revitFlow.Controls.Add(LabeledControl("انتخاب فمیلی ساپورت در رویت (Support Family):", _cmbRevitFamily, 230));

            var btnLoadRfa = MakeButton("📂 بارگذاری .rfa", Color.FromArgb(71, 85, 105), (s, e) => LoadSupportFamilyFromDisk());
            btnLoadRfa.Margin = new Padding(3, 16, 3, 0);
            revitFlow.Controls.Add(btnLoadRfa);

            _chkPlaceSelectedOnly = new CheckBox
            {
                Text = "فقط گره انتخابی",
                Checked = false,
                AutoSize = true,
                ForeColor = Color.FromArgb(203, 213, 225),
                Padding = new Padding(2, 18, 2, 0)
            };
            revitFlow.Controls.Add(_chkPlaceSelectedOnly);

            var btnPlaceInRevit = MakeButton("📌 نشاندن در مدل رویت", Color.FromArgb(225, 29, 72), (s, e) => PlaceSupportsInRevitModel());
            btnPlaceInRevit.Margin = new Padding(4, 16, 2, 0);
            revitFlow.Controls.Add(btnPlaceInRevit);

            var btnVfrCatalog = MakeButton("🔧 ۱۱۹ ساپورت VFR", Color.FromArgb(215, 90, 35), (s, e) => OpenVfrStandardSupportDialog());
            btnVfrCatalog.Margin = new Padding(2, 16, 2, 0);
            revitFlow.Controls.Add(btnVfrCatalog);

            box.Controls.Add(revitFlow, 0, 2);
            return box;
        }

        private Control BuildSupportsAndNozzlesTab()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.FromArgb(15, 23, 42)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 29f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 29f));

            _gridSupports = CreateStyledGrid();
            _gridSupports.ReadOnly = true;
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Node", HeaderText = "Node", Width = 65 });
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Location", HeaderText = "Location", Width = 140 });
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Restraint Type", Width = 120 });
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fx", HeaderText = "Fx (N)", Width = 90 });
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fy", HeaderText = "Fy (N)", Width = 90 });
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fz", HeaderText = "Fz Vertical (N)", Width = 110 });
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fr", HeaderText = "|F_res| (N)", Width = 100 });
            _gridSupports.Columns.Add(new DataGridViewTextBoxColumn { Name = "Mr", HeaderText = "|M_res| (N·m)", Width = 110 });

            _gridSprings = CreateStyledGrid();
            _gridSprings.ReadOnly = true;
            _gridSprings.Columns.Add(new DataGridViewTextBoxColumn { Name = "Node", HeaderText = "Hanger Node", Width = 90 });
            _gridSprings.Columns.Add(new DataGridViewTextBoxColumn { Name = "Travel", HeaderText = "Vertical Travel ΔZ (mm)", Width = 150 });
            _gridSprings.Columns.Add(new DataGridViewTextBoxColumn { Name = "HotLoad", HeaderText = "Hot Load (N)", Width = 110 });
            _gridSprings.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColdLoad", HeaderText = "Cold Set Load (N)", Width = 125 });
            _gridSprings.Columns.Add(new DataGridViewTextBoxColumn { Name = "Rate", HeaderText = "Spring Rate k (N/mm)", Width = 135 });
            _gridSprings.Columns.Add(new DataGridViewTextBoxColumn { Name = "Var", HeaderText = "Variability (%) [<=25%]", Width = 140 });
            _gridSprings.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fig", HeaderText = "Recommended Hanger", Width = 180 });

            _gridNozzles = CreateStyledGrid();
            _gridNozzles.ReadOnly = true;
            _gridNozzles.Columns.Add(new DataGridViewTextBoxColumn { Name = "Node", HeaderText = "Nozzle Node", Width = 90 });
            _gridNozzles.Columns.Add(new DataGridViewTextBoxColumn { Name = "Tag", HeaderText = "Equipment / Nozzle", Width = 150 });
            _gridNozzles.Columns.Add(new DataGridViewTextBoxColumn { Name = "Std", HeaderText = "Standard", Width = 160 });
            _gridNozzles.Columns.Add(new DataGridViewTextBoxColumn { Name = "F", HeaderText = "Actual / Allow Force (N)", Width = 155 });
            _gridNozzles.Columns.Add(new DataGridViewTextBoxColumn { Name = "M", HeaderText = "Actual / Allow Moment (N·m)", Width = 165 });
            _gridNozzles.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ratio", HeaderText = "Combined Ratio (%)", Width = 130 });
            _gridNozzles.Columns.Add(new DataGridViewTextBoxColumn { Name = "Pass", HeaderText = "Status", Width = 90 });

            layout.Controls.Add(WrapGridWithTitle("1. Restraint & Support Reactions (Operating Case)", _gridSupports), 0, 0);
            layout.Controls.Add(WrapGridWithTitle("2. Variable Spring Hanger Sizing Table (MSS SP-58)", _gridSprings), 0, 1);
            layout.Controls.Add(WrapGridWithTitle("3. Equipment Nozzle Load Compliance (API 610 / NEMA SM23)", _gridNozzles), 0, 2);
            return layout;
        }

        private Control BuildFormulaAuditTab()
        {
            _gridFormulas = CreateStyledGrid();
            _gridFormulas.ReadOnly = true;
            _gridFormulas.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "Verification Step", Width = 185 });
            _gridFormulas.Columns.Add(new DataGridViewTextBoxColumn { Name = "Code", HeaderText = "Standard Reference", Width = 175 });
            _gridFormulas.Columns.Add(new DataGridViewTextBoxColumn { Name = "Eq", HeaderText = "Symbolic Equation", Width = 230 });
            _gridFormulas.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sub", HeaderText = "Numerical Substitution", Width = 260 });
            _gridFormulas.Columns.Add(new DataGridViewTextBoxColumn { Name = "Res", HeaderText = "Result & Criterion", Width = 180 });
            return WrapGridWithTitle("Independent ASME B31.3 Engineering Hand-Calculation Audit Trail", _gridFormulas);
        }

        private Control BuildAnalysisAndGuideTab()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(8)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));

            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(30, 41, 59),
                Padding = new Padding(8, 5, 8, 5),
                WrapContents = false
            };
            var lblDiagTitle = new Label
            {
                Text = "تحلیل مهندسی هوشمند خط و راهکارهای بهینه‌سازی تنش (ASME B31.3 Smart Diagnostics):",
                AutoSize = true,
                ForeColor = Color.FromArgb(56, 189, 248),
                Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
                Padding = new Padding(0, 4, 16, 0)
            };
            var btnAutoOptimize = MakeButton("⚡ بهینه‌سازی خودکار ساپورت‌ها و رفع اضافه‌تنش (Auto-Optimize Line)", Color.FromArgb(16, 185, 129), (s, e) => AutoOptimizeStressAndSupports());
            topBar.Controls.Add(lblDiagTitle);
            topBar.Controls.Add(btnAutoOptimize);
            layout.Controls.Add(topBar, 0, 0);

            _gridDiagnostics = CreateStyledGrid();
            _gridDiagnostics.ReadOnly = true;
            _gridDiagnostics.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            _gridDiagnostics.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            _gridDiagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sev", HeaderText = "وضعیت", Width = 80 });
            _gridDiagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Node", HeaderText = "گره (Node)", Width = 85 });
            _gridDiagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Cat", HeaderText = "بخش / معیار مهندسی", Width = 185 });
            _gridDiagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Find", HeaderText = "یافته تحلیل تنش (Engineering Finding)", Width = 290 });
            _gridDiagnostics.Columns.Add(new DataGridViewTextBoxColumn { Name = "Rec", HeaderText = "راهکار و پیشنهاد اجرایی (Actionable Recommendation)", Width = 330 });
            layout.Controls.Add(WrapGridWithTitle("۱. جدول عیب‌یابی هوشمند و پیشنهادهای اصلاحی خط فعلی", _gridDiagnostics), 0, 1);

            _txtGuideContent = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Segoe UI", 9.2f, FontStyle.Regular),
                BorderStyle = BorderStyle.FixedSingle,
                Text = GetPersianEngineeringGuideText()
            };

            var guidePanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4) };
            var lblGuideHdr = new Label
            {
                Text = "۲. راهنمای جامع تحلیل تنش پایپینگ (CAESAR II / ANSYS)، مفهوم ساپورت‌ها و نحوه جایگذاری در مدل رویت:",
                Dock = DockStyle.Top,
                Height = 24,
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(250, 204, 21)
            };
            guidePanel.Controls.Add(_txtGuideContent);
            guidePanel.Controls.Add(lblGuideHdr);
            layout.Controls.Add(guidePanel, 0, 2);

            return layout;
        }

        private static string GetPersianEngineeringGuideText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("══════════════════════════════════════════════════════════════════════════════════════════");
            sb.AppendLine("   راهنمای جامع محیط تحلیل تنش و انعطاف‌پذیری حرارتی (ASME B31.3 — CAESAR II & ANSYS 3D)");
            sb.AppendLine("══════════════════════════════════════════════════════════════════════════════════════════\r\n");

            sb.AppendLine("۱) نمایش سه‌بعدی شیرآلات، فلنج‌ها، تبدیل‌ها، تجهیزات و ساپورت‌های سبز رنگ (CAESAR II Style):");
            sb.AppendLine("   • شیرآلات (Valves): به صورت بدنه سه‌بعدی دوقطعه مخروطی (Double-Cone) همراه با دو فلنج در ابتدا و انتها و عملگر/فلکه عمودی (Handwheel/Actuator) نمایش داده می‌شوند.");
            sb.AppendLine("   • فلنج‌ها (Flanges): به صورت دیسک‌های فلزی برجسته عمود بر محور لوله در محل اتصال به تجهیزات و شیرآلات ترسیم می‌شوند.");
            sb.AppendLine("   • مخازن و نازل‌های تجهیزات (Equipment Vessels & Nozzles): در گره‌های ابتدایی و انتهایی (Anchor/Nozzle) مخزن استوانه‌ای عمودی با شاسی قرمز و نازل فلنجی نمایش داده می‌شود.");
            sb.AppendLine("   • نمادهای سه‌بعدی سبز رنگ ساپورت‌ها (Green 3D Restraints): مطابق استاندارد نرم‌افزارهای CAESAR II و AutoPIPE، مخروط‌های سبز رنگ جهت مهار حرکت لوله را نشان می‌دهند.\r\n");

            sb.AppendLine("۲) معرفی انواع ساپورت‌ها و کاربرد مهندسی هر کدام:");
            sb.AppendLine("   • ShoeZ (کفشک تکیه‌گاهی عمودی - Resting Support): وزن لوله، سیال و شیرآلات را در جهت عمودی (+Z) تحمل می‌کند و اجازه انبساط طولی با اصطکاک (μ=0.3) می‌دهد.");
            sb.AppendLine("   • GuideXY (گاید جانبی دوطرفه - Lateral Guide): با ۴ مخروط سبز رنگ دور لوله نمایش داده می‌شود؛ از کمانش و انحراف جانبی لوله جلوگیری کرده و فقط اجازه حرکت محوری در راستای لوله را می‌دهد.");
            sb.AppendLine("   • SpringHanger (آویز فنری متغیر - Variable Spring Hanger MSS SP-58): در رایزرهای عمودی داغ استفاده می‌شود تا لوله بتواند بدون ایجاد تنش حرارتی بالا یا جدا شدن از تکیه‌گاه، به سمت بالا/پایین منبسط شود.");
            sb.AppendLine("   • Anchor (تکیه‌گاه گیردار کامل ۶ درجه آزادی): هر ۳ انتقال (X,Y,Z) و هر ۳ دوران را قفل می‌کند (معمولاً در نازل تجهیزات یا نقاط جداسازی خطوط).");
            sb.AppendLine("   • Snubber (ضربه‌گیر دینامیکی/لرزه‌ای): در برابر انبساط تدریجی حرارتی آزاد است اما در برابر بار ناگهانی زلزله یا ضربه قوچ قفل می‌شود.\r\n");

            sb.AppendLine("۳) نحوه افزودن دستی ساپورت و نشاندن دقیق فمیلی ساپورت در مدل سه‌بعدی رویت (Revit):");
            sb.AppendLine("   • روش اول (کلیک مستقیم روی لوله 3D): دکمه «🎯 کلیک روی لوله 3D» را بزنید، نوع ساپورت (مثلاً ShoeZ یا GuideXY) را انتخاب کنید و روی هر نقطه از لوله در نمای سه‌بعدی کلیک کنید تا ساپورت دقیقاً در همان نقطه ایجاد و تحلیل تنش به‌روزرسانی شود.");
            sb.AppendLine("   • روش دوم (درج در فاصله دقیق): در جدول سمت چپ روی قطعه لوله مورد نظر کلیک کنید، فاصله از ابتدای لوله (به متر) را وارد نمایید و دکمه «+ درج ساپورت در فاصله» را بزنید.");
            sb.AppendLine("   • نشاندن در مدل رویت (Place in Revit Model): از لیست «انتخاب فمیلی ساپورت در رویت» یکی از فمیلی‌های پروژه را انتخاب کنید (یا با دکمه «📂 بارگذاری .rfa» فایل فمیلی ساپورت خود را لود کنید و یا گزینه ساخت خودکار ساپورت سه‌بعدی را انتخاب نمایید)، سپس دکمه «📌 نشاندن ساپورت‌ها در مدل رویت» را بزنید تا ساپورت‌ها دقیقاً در مختصات سه‌بعدی و زاویه همان لوله در مدل رویت قرار بگیرند!\r\n");

            sb.AppendLine("۴) معیارهای قبولی تنش طبق کد ASME B31.3:");
            sb.AppendLine("   • تنش بارهای دائمی (Sustained Stress S_L <= S_h): ناشی از فشار داخلی و وزن لوله/سیال/شیرآلات/عایق. در صورت بالا بودن، فاصله بین ساپورت‌های ShoeZ را کم کنید.");
            sb.AppendLine("   • تنش انبساط حرارتی (Expansion Stress S_E <= S_A): ناشی از تغییر دما ΔT. در صورت بالا بودن، از «+ Expansion Loop» استفاده کنید یا ساپورت صلب نزدیک زانویی را به SpringHanger تغییر دهید.");
            sb.AppendLine("   • تنش بارهای اتفاقی و زلزله (Occasional Stress S_Occ <= 1.33 × S_h): در صورت بالا بودن، ساپورت GuideXY یا Snubber اضافه نمایید.");
            return sb.ToString();
        }

        private Control BuildBottomBar()
        {
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(30, 41, 59),
                Padding = new Padding(8, 6, 8, 6),
                WrapContents = false
            };

            _txtPreparedBy = new TextBox { Text = "Lead Piping Stress Eng.", Width = 135, BackColor = Color.FromArgb(15, 23, 42), ForeColor = Color.White };
            _txtCheckedBy = new TextBox { Text = "Mechanical Checker", Width = 125, BackColor = Color.FromArgb(15, 23, 42), ForeColor = Color.White };
            _txtApprovedBy = new TextBox { Text = "Chief Lead Engineer", Width = 125, BackColor = Color.FromArgb(15, 23, 42), ForeColor = Color.White };

            bar.Controls.Add(InlineLabel("Prepared:"));
            bar.Controls.Add(_txtPreparedBy);
            bar.Controls.Add(InlineLabel("Checked:"));
            bar.Controls.Add(_txtCheckedBy);
            bar.Controls.Add(InlineLabel("Approved:"));
            bar.Controls.Add(_txtApprovedBy);

            bar.Controls.Add(InlineLabel("Report Graphics:"));
            _cmbReportViewMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 170,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(56, 189, 248)
            };
            _cmbReportViewMode.Items.AddRange(new object[]
            {
                "Both 3D ANSYS + 2D Plan",
                "3D ANSYS Deformed Only",
                "2D Plan Stress Sheet Only"
            });
            _cmbReportViewMode.SelectedIndex = 0;
            bar.Controls.Add(_cmbReportViewMode);

            var btnExportHtml = MakeButton("Export ASME B31.3 Stress Report (HTML/PDF)...", Color.FromArgb(16, 185, 129), (s, e) => ExportReport());
            var btnSelectRevit = MakeButton("Highlight Line in Revit", Color.FromArgb(2, 132, 199), (s, e) => HighlightInRevit());
            bar.Controls.Add(btnExportHtml);
            bar.Controls.Add(btnSelectRevit);

            return bar;
        }

        private void PopulateRevitSupportFamilies()
        {
            _loadedSupportFamilies.Clear();
            _cmbRevitFamily.Items.Clear();

            // Always add the built-in 3D Parametric Support Generator first so it works out-of-the-box even in projects without loaded hanger families
            var builtInItem = new RevitSupportFamilyItem
            {
                Symbol = null,
                IsBuiltInDirectShape = true,
                DisplayName = "★ ساخت خودکار ساپورت سه‌بعدی استاندارد (3D Pipe Shoe / Guide / Spring)"
            };
            _loadedSupportFamilies.Add(builtInItem);

            var doc = _uiDoc?.Document;
            if (doc != null)
            {
                try
                {
                    var cats = new[]
                    {
                        Autodesk.Revit.DB.BuiltInCategory.OST_PipeAccessory,
                        Autodesk.Revit.DB.BuiltInCategory.OST_GenericModel,
                        Autodesk.Revit.DB.BuiltInCategory.OST_MechanicalEquipment,
                        Autodesk.Revit.DB.BuiltInCategory.OST_StructuralFraming,
                        Autodesk.Revit.DB.BuiltInCategory.OST_PipeFitting
                    };

                    var candidates = new List<(Autodesk.Revit.DB.FamilySymbol sym, int priority, string label)>();
                    foreach (var bic in cats)
                    {
                        var col = new Autodesk.Revit.DB.FilteredElementCollector(doc)
                            .OfCategory(bic)
                            .OfClass(typeof(Autodesk.Revit.DB.FamilySymbol));

                        foreach (var elem in col)
                        {
                            if (elem is Autodesk.Revit.DB.FamilySymbol fs)
                            {
                                string famName = fs.Family?.Name ?? "";
                                string typeName = fs.Name ?? "";
                                string catName = fs.Category?.Name ?? "";
                                string full = $"{famName} : {typeName}";
                                string upper = full.ToUpperInvariant();

                                int prio = 1;
                                if (upper.Contains("SUPPORT") || upper.Contains("HANGER") || upper.Contains("SHOE") ||
                                    upper.Contains("GUIDE") || upper.Contains("CLAMP") || upper.Contains("CLEVIS") ||
                                    upper.Contains("SPRING") || upper.Contains("ANCHOR") || upper.Contains("UBOLT") ||
                                    upper.Contains("U-BOLT") || upper.Contains("TRAPEZE") || upper.Contains("ساپورت") || upper.Contains("بست"))
                                {
                                    prio = 10;
                                }
                                else if (bic == Autodesk.Revit.DB.BuiltInCategory.OST_PipeAccessory || bic == Autodesk.Revit.DB.BuiltInCategory.OST_GenericModel)
                                {
                                    prio = 5;
                                }

                                candidates.Add((fs, prio, $"[{catName}] {famName} : {typeName}"));
                            }
                        }
                    }

                    foreach (var c in candidates.OrderByDescending(x => x.priority).ThenBy(x => x.label))
                    {
                        _loadedSupportFamilies.Add(new RevitSupportFamilyItem
                        {
                            Symbol = c.sym,
                            IsBuiltInDirectShape = false,
                            DisplayName = c.label
                        });
                    }
                }
                catch { }
            }

            foreach (var item in _loadedSupportFamilies)
                _cmbRevitFamily.Items.Add(item);

            if (_cmbRevitFamily.Items.Count > 0)
            {
                // If a dedicated support family exists in the project, select it; otherwise select the built-in 3D generator
                int bestIdx = _loadedSupportFamilies.FindIndex(x => !x.IsBuiltInDirectShape &&
                    (x.DisplayName.IndexOf("Support", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     x.DisplayName.IndexOf("Hanger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     x.DisplayName.IndexOf("Shoe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     x.DisplayName.IndexOf("Clamp", StringComparison.OrdinalIgnoreCase) >= 0));
                _cmbRevitFamily.SelectedIndex = bestIdx >= 0 ? bestIdx : 0;
            }
        }

        private void LoadSupportFamilyFromDisk()
        {
            if (_uiDoc?.Document == null)
            {
                MessageBox.Show(this, "مدل فعال رویت یافت نشد.", "Load Family", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (var ofd = new OpenFileDialog
            {
                Title = "انتخاب فایل فمیلی ساپورت رویت (Load Pipe Support .rfa Family)",
                Filter = "Revit Family Files (*.rfa)|*.rfa"
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    var doc = _uiDoc.Document;
                    Autodesk.Revit.DB.Family loadedFam = null;
                    using (var tx = new Autodesk.Revit.DB.Transaction(doc, "Load Pipe Support Family"))
                    {
                        tx.Start();
                        doc.LoadFamily(ofd.FileName, out loadedFam);
                        tx.Commit();
                    }

                    PopulateRevitSupportFamilies();

                    if (loadedFam != null)
                    {
                        int idx = _loadedSupportFamilies.FindIndex(x => x.Symbol != null && x.Symbol.Family != null && x.Symbol.Family.Id == loadedFam.Id);
                        if (idx >= 0) _cmbRevitFamily.SelectedIndex = idx;
                        MessageBox.Show(this, $"فمیلی «{loadedFam.Name}» با موفقیت در پروژه بارگذاری و انتخاب شد.", "بارگذاری فمیلی ساپورت", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "خطا در بارگذاری فمیلی: " + ex.Message, "Load Family Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private PipeSupportType GetSelectedManualSupportType()
        {
            int idx = _cmbManualSupportType?.SelectedIndex ?? 0;
            return idx switch
            {
                0 => PipeSupportType.ShoeZ,
                1 => PipeSupportType.GuideXY,
                2 => PipeSupportType.SpringHanger,
                3 => PipeSupportType.Anchor,
                4 => PipeSupportType.Snubber,
                _ => PipeSupportType.None
            };
        }

        private void ToggleClickSupportMode()
        {
            _isClickSupportMode = !_isClickSupportMode;
            _btnClickPlace3D.Text = _isClickSupportMode ? "🎯 کلیک روی لوله فعال..." : "🎯 کلیک روی لوله 3D";
            _btnClickPlace3D.BackColor = _isClickSupportMode ? Color.FromArgb(225, 29, 72) : Color.FromArgb(2, 132, 199);
            if (_canvas3D != null)
                _canvas3D.Cursor = _isClickSupportMode ? Cursors.Cross : Cursors.Default;
            _canvas3D?.Invalidate();
        }

        private void InsertManualSupportAtDistance()
        {
            if (_input.Nodes.Count == 0) return;

            int rowIdx = _gridNodes?.CurrentRow != null ? _gridNodes.CurrentRow.Index : 0;
            if (rowIdx < 0 || rowIdx >= _input.Nodes.Count) rowIdx = 0;

            var seg = _input.Nodes[rowIdx];
            var supType = GetSelectedManualSupportType();
            double dx = seg.X_m - seg.StartX_m;
            double dy = seg.Y_m - seg.StartY_m;
            double dz = seg.Z_m - seg.StartZ_m;
            double segLenM = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            double reqDistM = (double)_numInsertDistM.Value;

            // If distance is >= segment length or segment is short, apply directly to the selected node
            if (segLenM < 0.25 || reqDistM >= segLenM - 0.08)
            {
                seg.Support = supType;
                RenumberNodesSequentially();
                Recalculate();
                SelectNodeRow(rowIdx);
                return;
            }

            // Split the selected pipe segment at exact fraction t = reqDistM / segLenM
            double t = Math.Max(0.12, Math.Min(0.88, reqDistM / segLenM));
            SplitSegmentAndInsertSupport(rowIdx, t, supType);
        }

        private void SplitSegmentAndInsertSupport(int segIndex, double tFraction, PipeSupportType supType)
        {
            if (segIndex < 0 || segIndex >= _input.Nodes.Count) return;
            var orig = _input.Nodes[segIndex];

            double midX = Math.Round(orig.StartX_m + (orig.X_m - orig.StartX_m) * tFraction, 3);
            double midY = Math.Round(orig.StartY_m + (orig.Y_m - orig.StartY_m) * tFraction, 3);
            double midZ = Math.Round(orig.StartZ_m + (orig.Z_m - orig.StartZ_m) * tFraction, 3);

            double totalLen = Math.Max(0.2, orig.LengthM);
            double len1 = Math.Max(0.1, Math.Round(totalLen * tFraction, 3));
            double len2 = Math.Max(0.1, Math.Round(totalLen * (1.0 - tFraction), 3));

            var secondHalf = new PipingStressNodeInput
            {
                NodeId = orig.NodeId + 5,
                SegmentName = orig.SegmentName + "-B",
                Kind = orig.Kind,
                NominalDiameterMm = orig.NominalDiameterMm,
                Bore2Mm = orig.Bore2Mm,
                WallThicknessMm = orig.WallThicknessMm,
                LengthM = len2,
                StartX_m = midX,
                StartY_m = midY,
                StartZ_m = midZ,
                X_m = orig.X_m,
                Y_m = orig.Y_m,
                Z_m = orig.Z_m,
                HasExplicitSegment = true,
                Support = orig.Support,
                BendAngleDeg = orig.BendAngleDeg,
                EquipmentTag = orig.EquipmentTag,
                HostElementId = orig.HostElementId
            };

            orig.X_m = midX;
            orig.Y_m = midY;
            orig.Z_m = midZ;
            orig.LengthM = len1;
            orig.Support = supType;
            orig.EquipmentTag = "";

            _input.Nodes.Insert(segIndex + 1, secondHalf);
            RenumberNodesSequentially();
            Recalculate();
            SelectNodeRow(segIndex);
        }

        private void InsertInlineValveWithFlanges()
        {
            if (_input.Nodes.Count == 0) return;
            int rowIdx = _gridNodes?.CurrentRow != null ? _gridNodes.CurrentRow.Index : _input.Nodes.Count / 2;
            if (rowIdx < 0 || rowIdx >= _input.Nodes.Count) rowIdx = 0;

            var target = _input.Nodes[rowIdx];
            target.Kind = StressComponentKind.Valve;
            if (!target.SegmentName.Contains("VALVE"))
                target.SegmentName = $"VALVE-FLG-N{target.NodeId}";
            if (target.Support == PipeSupportType.None)
                target.Support = PipeSupportType.ShoeZ;

            Recalculate();
            SelectNodeRow(rowIdx);
        }

        private void RenumberNodesSequentially()
        {
            for (int i = 0; i < _input.Nodes.Count; i++)
                _input.Nodes[i].NodeId = (i + 1) * 10;
        }

        private void SelectNodeRow(int rowIdx)
        {
            if (_gridNodes == null || rowIdx < 0 || rowIdx >= _gridNodes.Rows.Count) return;
            _suppressEvents = true;
            _gridNodes.ClearSelection();
            _gridNodes.Rows[rowIdx].Selected = true;
            _gridNodes.CurrentCell = _gridNodes.Rows[rowIdx].Cells[0];
            _suppressEvents = false;
            _canvas3D?.Invalidate();
            _canvas2D?.Invalidate();
        }

        private void AutoOptimizeStressAndSupports()
        {
            if (_input.Nodes.Count == 0) return;

            // 1. Support any unsupported Valves
            for (int i = 0; i < _input.Nodes.Count; i++)
            {
                var n = _input.Nodes[i];
                if (n.Kind == StressComponentKind.Valve && n.Support == PipeSupportType.None)
                    n.Support = PipeSupportType.ShoeZ;
            }

            // 2. Ensure risers/elbows have SpringHanger or GuideXY for thermal flexibility
            for (int i = 1; i < _input.Nodes.Count - 1; i++)
            {
                var n = _input.Nodes[i];
                double dz = Math.Abs(n.Z_m - n.StartZ_m);
                if (dz > 0.8 && n.Support == PipeSupportType.None)
                    n.Support = PipeSupportType.SpringHanger;
                else if (n.Kind == StressComponentKind.Pipe && n.LengthM > 2.2 && n.Support == PipeSupportType.None)
                    n.Support = (i % 2 == 0) ? PipeSupportType.ShoeZ : PipeSupportType.GuideXY;
            }

            Recalculate();

            // 3. If Expansion Stress still exceeds code limit, insert a 3D thermal expansion loop
            if (!_result.IsOverallPass)
            {
                InsertExpansionLoop();
            }

            MessageBox.Show(
                this,
                $"بهینه‌سازی هوشمند ساپورت‌ها و انعطاف‌پذیری خط انجام شد.\n" +
                $"• حداکثر نسبت تنش کد (Max Code Ratio): {F1(_result.MaxCodeUtilizationPct)}%\n" +
                $"• وضعیت استاندارد ASME B31.3: {(_result.IsOverallPass ? "تایید شده (PASS)" : "نیاز به بررسی تکمیلی")}",
                "بهینه‌سازی هوشمند تنش (Auto-Optimize)",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void PlaceSupportsInRevitModel()
        {
            if (_uiDoc?.Document == null)
            {
                MessageBox.Show(this, "سند فعال رویت (Active Document) در دسترس نیست.", "Place Supports in Revit", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var doc = _uiDoc.Document;
            int selectedNodeId = GetSelectedNodeId();
            bool onlySelected = _chkPlaceSelectedOnly != null && _chkPlaceSelectedOnly.Checked;

            var supportNodes = _result.Nodes
                .Where(n => n.Support != PipeSupportType.None && (!onlySelected || n.NodeId == selectedNodeId))
                .ToList();

            if (supportNodes.Count == 0)
            {
                MessageBox.Show(
                    this,
                    onlySelected
                        ? "گره انتخاب‌شده دارای ساپورت نیست. لطفاً ابتدا یک نوع ساپورت (مثلاً ShoeZ یا GuideXY) برای آن انتخاب کنید یا تیک «فقط گره انتخابی» را بردارید."
                        : "هیچ ساپورتی روی این خط تعریف نشده است.",
                    "Place Supports in Revit",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            var chosenItem = _cmbRevitFamily?.SelectedItem as RevitSupportFamilyItem;
            Autodesk.Revit.DB.FamilySymbol symbol = chosenItem?.Symbol;

            var placedIds = new List<Autodesk.Revit.DB.ElementId>();

            try
            {
                // Find nearest Level in the document for FamilyInstance placement
                var levels = new Autodesk.Revit.DB.FilteredElementCollector(doc)
                    .OfClass(typeof(Autodesk.Revit.DB.Level))
                    .Cast<Autodesk.Revit.DB.Level>()
                    .OrderBy(l => l.Elevation)
                    .ToList();

                using (var tx = new Autodesk.Revit.DB.Transaction(doc, "Place Stress Analysis Pipe Supports"))
                {
                    tx.Start();

                    if (symbol != null && !symbol.IsActive)
                    {
                        symbol.Activate();
                        doc.Regenerate();
                    }

                    foreach (var n in supportNodes)
                    {
                        // Exact 3D Revit coordinate in mm -> internal feet (1 ft = 304.8 mm)
                        double worldX_mm = _input.OriginX_mm + n.X_m * 1000.0;
                        double worldY_mm = _input.OriginY_mm + n.Y_m * 1000.0;
                        double worldZ_mm = _input.OriginZ_mm + n.Z_m * 1000.0;

                        // If node has a HostElementId in Revit, refine onto its actual LocationCurve if available
                        double dirX = n.X_m - n.StartX_m;
                        double dirY = n.Y_m - n.StartY_m;
                        double dirZ = n.Z_m - n.StartZ_m;

                        if (n.HostElementId > 0)
                        {
                            try
                            {
                                var hostElem = doc.GetElement(new Autodesk.Revit.DB.ElementId((long)n.HostElementId));
                                if (hostElem?.Location is Autodesk.Revit.DB.LocationCurve lc && lc.Curve != null)
                                {
                                    var targetPtFt = new Autodesk.Revit.DB.XYZ(worldX_mm / 304.8, worldY_mm / 304.8, worldZ_mm / 304.8);
                                    var proj = lc.Curve.Project(targetPtFt);
                                    if (proj != null && proj.XYZPoint != null && proj.Distance < 5.0)
                                    {
                                        worldX_mm = proj.XYZPoint.X * 304.8;
                                        worldY_mm = proj.XYZPoint.Y * 304.8;
                                        worldZ_mm = proj.XYZPoint.Z * 304.8;
                                    }
                                }
                            }
                            catch { }
                        }

                        var ptFeet = new Autodesk.Revit.DB.XYZ(worldX_mm / 304.8, worldY_mm / 304.8, worldZ_mm / 304.8);
                        double pipeRadiusFeet = (PipingStressCalculator.OuterDiameterMm(n.NominalDiameterMm) * 0.5) / 304.8;

                        Autodesk.Revit.DB.Element createdElem = null;

                        if (symbol != null && !(chosenItem?.IsBuiltInDirectShape ?? true))
                        {
                            try
                            {
                                var bestLevel = levels
                                    .OrderBy(l => Math.Abs(l.Elevation - ptFeet.Z))
                                    .FirstOrDefault();

                                Autodesk.Revit.DB.FamilyInstance fi = bestLevel != null
                                    ? doc.Create.NewFamilyInstance(ptFeet, symbol, bestLevel, Autodesk.Revit.DB.Structure.StructuralType.NonStructural)
                                    : doc.Create.NewFamilyInstance(ptFeet, symbol, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);

                                // Adjust vertical elevation if Level-based family resets Z to Level elevation
                                var elevParam = fi.get_Parameter(Autodesk.Revit.DB.BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM)
                                                ?? fi.get_Parameter(Autodesk.Revit.DB.BuiltInParameter.INSTANCE_ELEVATION_PARAM);
                                if (elevParam != null && !elevParam.IsReadOnly && bestLevel != null)
                                {
                                    elevParam.Set(ptFeet.Z - bestLevel.Elevation);
                                }

                                // Rotate FamilyInstance around vertical Z axis at ptFeet to align with horizontal pipe direction
                                double horizLen = Math.Sqrt(dirX * dirX + dirY * dirY);
                                if (horizLen > 1e-4)
                                {
                                    double angleRad = Math.Atan2(dirY, dirX);
                                    if (Math.Abs(angleRad) > 1e-3)
                                    {
                                        var rotAxis = Autodesk.Revit.DB.Line.CreateBound(ptFeet, ptFeet + Autodesk.Revit.DB.XYZ.BasisZ);
                                        Autodesk.Revit.DB.ElementTransformUtils.RotateElement(doc, fi.Id, rotAxis, angleRad);
                                    }
                                }

                                // Set Nominal Diameter / Radius parameter on the family instance if present
                                TrySetSupportSizeParameters(fi, n.NominalDiameterMm);
                                createdElem = fi;
                            }
                            catch
                            {
                                createdElem = null;
                            }
                        }

                        // Fallback or Built-in 3D Parametric Pipe Support Generator (DirectShape in OST_PipeAccessory)
                        if (createdElem == null)
                        {
                            createdElem = CreateBuiltIn3DSupportDirectShape(doc, ptFeet, new Autodesk.Revit.DB.XYZ(dirX, dirY, dirZ), pipeRadiusFeet, n);
                        }

                        if (createdElem != null)
                        {
                            var react = _result.SupportReactions.FirstOrDefault(r => r.NodeId == n.NodeId);
                            string loadInfo = react != null ? $"Fz={F0(react.Fz_N)}N, |F|={F0(react.ResultantForceN)}N" : "";
                            var cmtParam = createdElem.get_Parameter(Autodesk.Revit.DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                            if (cmtParam != null && !cmtParam.IsReadOnly)
                            {
                                cmtParam.Set($"CAESAR-II Stress Support N{n.NodeId} [{n.Support}] DN{F0(n.NominalDiameterMm)} {loadInfo}");
                            }
                            placedIds.Add(createdElem.Id);
                        }
                    }

                    tx.Commit();
                }

                if (placedIds.Count > 0)
                {
                    try
                    {
                        _uiDoc.Selection.SetElementIds(placedIds);
                        _uiDoc.RefreshActiveView();
                    }
                    catch { }

                    MessageBox.Show(
                        this,
                        $"✅ تعداد {placedIds.Count} عدد ساپورت سه‌بعدی با موفقیت در مختصات دقیق مدل رویت جایگذاری و انتخاب شد!\n\n" +
                        $"• گره‌های ساپورت: {string.Join(", ", supportNodes.Select(s => $"N{s.NodeId} ({s.Support})"))}\n" +
                        $"• مشخصات بارهای تکیه‌گاهی در پارامتر Comments هر ساپورت ثبت گردید.",
                        "جایگذاری ساپورت در مدل رویت (Success)",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "خطا هنگام نشاندن ساپورت در مدل رویت:\n" + ex.Message, "Revit Support Placement Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void TrySetSupportSizeParameters(Autodesk.Revit.DB.FamilyInstance fi, double dnMm)
        {
            double odFeet = PipingStressCalculator.OuterDiameterMm(dnMm) / 304.8;
            double dnFeet = dnMm / 304.8;
            foreach (Autodesk.Revit.DB.Parameter p in fi.Parameters)
            {
                if (p == null || p.IsReadOnly || p.StorageType != Autodesk.Revit.DB.StorageType.Double) continue;
                string name = (p.Definition?.Name ?? "").ToUpperInvariant();
                if (name.Contains("RADIUS") || name.Contains("شعاع"))
                {
                    try { p.Set(odFeet * 0.5); } catch { }
                }
                else if (name.Contains("OUTER DIAMETER") || name.Contains("PIPE OD"))
                {
                    try { p.Set(odFeet); } catch { }
                }
                else if (name.Contains("DIAMETER") || name.Contains("NOMINAL") || name.Contains("SIZE") || name.Contains("قطر"))
                {
                    try { p.Set(dnFeet); } catch { }
                }
            }
        }

        private void OpenVfrStandardSupportDialog()
        {
            if (_uiDoc?.Document == null)
            {
                MessageBox.Show(this, "سند فعال رویت در دسترس نیست.", "VFR Pipe Supports", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                string asmDir = Path.GetDirectoryName(typeof(PipingStressForm).Assembly.Location) ?? ".";
                string cfgPath = Path.Combine(asmDir, "SupportConfig.json");
                var bridge = new VfrPipeSupport.Revit.RevitHostBridge(_uiDoc);
                using (var form = new VfrPipeSupport.UI.MainSupportForm(bridge, cfgPath))
                {
                    while (true)
                    {
                        var dr = form.ShowDialog(this);
                        if (dr == DialogResult.Retry && bridge.PendingPickAction != VfrPipeSupport.UI.ExternalPickAction.None)
                        {
                            var act = bridge.PendingPickAction;
                            bridge.PendingPickAction = VfrPipeSupport.UI.ExternalPickAction.None;
                            string pickMsg;
                            var picked = bridge.ExecutePendingPick(act, out pickMsg);
                            form.ApplyExternalPickResult(picked, pickMsg);
                            continue;
                        }
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "خطا در باز کردن کاتالوگ ساپورت استاندارد:\n" + ex.Message, "VFR Pipe Supports", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static Autodesk.Revit.DB.DirectShape CreateBuiltIn3DSupportDirectShape(
            Autodesk.Revit.DB.Document doc,
            Autodesk.Revit.DB.XYZ centerFt,
            Autodesk.Revit.DB.XYZ pipeDir,
            double pipeRadFt,
            PipingStressNodeResult node)
        {
            double r = Math.Max(0.06, pipeRadFt);
            var solids = new List<Autodesk.Revit.DB.GeometryObject>();

            Autodesk.Revit.DB.XYZ axis = pipeDir.GetLength() > 1e-4 ? pipeDir.Normalize() : Autodesk.Revit.DB.XYZ.BasisX;
            Autodesk.Revit.DB.XYZ up = Math.Abs(axis.Z) < 0.85 ? Autodesk.Revit.DB.XYZ.BasisZ : Autodesk.Revit.DB.XYZ.BasisX;
            Autodesk.Revit.DB.XYZ side = axis.CrossProduct(up).Normalize();
            Autodesk.Revit.DB.XYZ vert = side.CrossProduct(axis).Normalize();

            // Rectangular / Oval Duct SMACNA Trapeze Hanger (Bottom L-angle bearer + 2 vertical threaded rods + ceiling plates)
            if (node.IsDuct && node.Shape != ConduitSectionShape.Circular)
            {
                double halfWFt = Math.Max(0.15, (node.WidthMm * 0.5) / 304.8);
                double halfHFt = Math.Max(0.10, (node.HeightMm * 0.5) / 304.8);
                double rodOffsetFt = halfWFt + 0.14; // ~42mm clearance outside duct wall
                double rodHeightFt = halfHFt * 2.0 + 1.2; // extends above top of duct
                double barWidthFt = rodOffsetFt * 2.0 + 0.16;

                var trapezeChannel = CreateBoxSolid(centerFt - vert * (halfHFt + 0.06), axis, side, vert, 0.16, barWidthFt, 0.10);
                var leftRod = CreateCylinderSolid(centerFt - side * rodOffsetFt - vert * (halfHFt + 0.08), vert, 0.025, rodHeightFt);
                var rightRod = CreateCylinderSolid(centerFt + side * rodOffsetFt - vert * (halfHFt + 0.08), vert, 0.025, rodHeightFt);
                var leftTopPlate = CreateBoxSolid(centerFt - side * rodOffsetFt + vert * (rodHeightFt - halfHFt - 0.08), axis, side, vert, 0.30, 0.30, 0.04);
                var rightTopPlate = CreateBoxSolid(centerFt + side * rodOffsetFt + vert * (rodHeightFt - halfHFt - 0.08), axis, side, vert, 0.30, 0.30, 0.04);
                if (trapezeChannel != null) solids.Add(trapezeChannel);
                if (leftRod != null) solids.Add(leftRod);
                if (rightRod != null) solids.Add(rightRod);
                if (leftTopPlate != null) solids.Add(leftTopPlate);
                if (rightTopPlate != null) solids.Add(rightTopPlate);

                var ductDs = Autodesk.Revit.DB.DirectShape.CreateElement(doc, new Autodesk.Revit.DB.ElementId(Autodesk.Revit.DB.BuiltInCategory.OST_DuctAccessory));
                ductDs.ApplicationId = "PipingTools.StressAnalyzer";
                ductDs.ApplicationDataId = $"DuctTrapeze_N{node.NodeId}";
                ductDs.Name = $"DuctTrapeze_{node.Support}_N{node.NodeId}_{F0(node.WidthMm)}x{F0(node.HeightMm)}";
                if (solids.Count > 0) ductDs.SetShape(solids);
                return ductDs;
            }

            // 1. Outer Pipe Clamp / Collar Ring around pipe at support point
            double clampLen = Math.Max(0.18, r * 1.4);
            double clampOuterR = r * 1.32;
            var clampSolid = CreateCylinderSolid(centerFt - axis * (clampLen * 0.5), axis, clampOuterR, clampLen);
            if (clampSolid != null) solids.Add(clampSolid);

            if (node.Support == PipeSupportType.SpringHanger)
            {
                // Top Hanger Rod + Spring Canister above pipe
                var rodStart = centerFt + vert * (r * 1.1);
                var rodSolid = CreateCylinderSolid(rodStart, vert, r * 0.25, r * 1.6);
                var canSolid = CreateCylinderSolid(rodStart + vert * (r * 1.6), vert, r * 0.95, r * 2.2);
                var topPlate = CreateBoxSolid(rodStart + vert * (r * 3.8), axis, side, vert, r * 2.2, r * 2.2, r * 0.35);
                if (rodSolid != null) solids.Add(rodSolid);
                if (canSolid != null) solids.Add(canSolid);
                if (topPlate != null) solids.Add(topPlate);
            }
            else if (node.Support == PipeSupportType.GuideXY)
            {
                // Shoe + Lateral Guide Uprights on both sides
                var shoeWeb = CreateBoxSolid(centerFt - vert * (r * 1.45), axis, side, vert, clampLen * 1.3, r * 0.35, r * 1.1);
                var basePlate = CreateBoxSolid(centerFt - vert * (r * 2.15), axis, side, vert, clampLen * 1.6, r * 3.2, r * 0.35);
                var guideL = CreateBoxSolid(centerFt - side * (r * 1.45) - vert * (r * 0.5), axis, side, vert, clampLen * 0.8, r * 0.35, r * 2.4);
                var guideR = CreateBoxSolid(centerFt + side * (r * 1.45) - vert * (r * 0.5), axis, side, vert, clampLen * 0.8, r * 0.35, r * 2.4);
                if (shoeWeb != null) solids.Add(shoeWeb);
                if (basePlate != null) solids.Add(basePlate);
                if (guideL != null) solids.Add(guideL);
                if (guideR != null) solids.Add(guideR);
            }
            else
            {
                // Standard Pipe Shoe / Anchor Pedestal below pipe
                double webH = node.Support == PipeSupportType.Anchor ? r * 1.8 : r * 1.2;
                var webSolid = CreateBoxSolid(centerFt - vert * (r + webH * 0.5), axis, side, vert, clampLen * 1.4, r * 0.45, webH);
                var basePlate = CreateBoxSolid(centerFt - vert * (r + webH + r * 0.2), axis, side, vert, clampLen * 1.8, r * 2.8, r * 0.4);
                if (webSolid != null) solids.Add(webSolid);
                if (basePlate != null) solids.Add(basePlate);
            }

            var ds = Autodesk.Revit.DB.DirectShape.CreateElement(doc, new Autodesk.Revit.DB.ElementId(Autodesk.Revit.DB.BuiltInCategory.OST_PipeAccessory));
            ds.ApplicationId = "PipingIso.StressAnalyzer";
            ds.ApplicationDataId = $"StressSupport_N{node.NodeId}";
            ds.Name = $"PipeSupport_{node.Support}_N{node.NodeId}_DN{F0(node.NominalDiameterMm)}";
            if (solids.Count > 0)
                ds.SetShape(solids);
            return ds;
        }

        private static Autodesk.Revit.DB.Solid CreateBoxSolid(
            Autodesk.Revit.DB.XYZ center,
            Autodesk.Revit.DB.XYZ dirX,
            Autodesk.Revit.DB.XYZ dirY,
            Autodesk.Revit.DB.XYZ dirZ,
            double lenX,
            double lenY,
            double lenZ)
        {
            try
            {
                double hx = Math.Max(0.02, lenX * 0.5);
                double hy = Math.Max(0.02, lenY * 0.5);
                double hz = Math.Max(0.02, lenZ * 0.5);
                var bPt = center - dirZ * hz;
                var p0 = bPt - dirX * hx - dirY * hy;
                var p1 = bPt + dirX * hx - dirY * hy;
                var p2 = bPt + dirX * hx + dirY * hy;
                var p3 = bPt - dirX * hx + dirY * hy;

                var loop = new Autodesk.Revit.DB.CurveLoop();
                loop.Append(Autodesk.Revit.DB.Line.CreateBound(p0, p1));
                loop.Append(Autodesk.Revit.DB.Line.CreateBound(p1, p2));
                loop.Append(Autodesk.Revit.DB.Line.CreateBound(p2, p3));
                loop.Append(Autodesk.Revit.DB.Line.CreateBound(p3, p0));

                return Autodesk.Revit.DB.GeometryCreationUtilities.CreateExtrusionGeometry(
                    new List<Autodesk.Revit.DB.CurveLoop> { loop },
                    dirZ,
                    hz * 2.0);
            }
            catch
            {
                return null;
            }
        }

        private static Autodesk.Revit.DB.Solid CreateCylinderSolid(
            Autodesk.Revit.DB.XYZ startPt,
            Autodesk.Revit.DB.XYZ axisDir,
            double radiusFt,
            double lengthFt)
        {
            try
            {
                double r = Math.Max(0.02, radiusFt);
                double h = Math.Max(0.02, lengthFt);
                var u = axisDir.Normalize();
                var up = Math.Abs(u.Z) < 0.85 ? Autodesk.Revit.DB.XYZ.BasisZ : Autodesk.Revit.DB.XYZ.BasisX;
                var v1 = u.CrossProduct(up).Normalize();
                var v2 = u.CrossProduct(v1).Normalize();

                var loop = new Autodesk.Revit.DB.CurveLoop();
                int sides = 12;
                for (int i = 0; i < sides; i++)
                {
                    double a0 = (2.0 * Math.PI * i) / sides;
                    double a1 = (2.0 * Math.PI * (i + 1)) / sides;
                    var p0 = startPt + v1 * (r * Math.Cos(a0)) + v2 * (r * Math.Sin(a0));
                    var p1 = startPt + v1 * (r * Math.Cos(a1)) + v2 * (r * Math.Sin(a1));
                    loop.Append(Autodesk.Revit.DB.Line.CreateBound(p0, p1));
                }

                return Autodesk.Revit.DB.GeometryCreationUtilities.CreateExtrusionGeometry(
                    new List<Autodesk.Revit.DB.CurveLoop> { loop },
                    u,
                    h);
            }
            catch
            {
                return null;
            }
        }

        private void PopulateIsoLines(string initialLineName)
        {
            _suppressEvents = true;
            _cmbIsoLine.Items.Clear();
            foreach (var pl in _isoLines)
                _cmbIsoLine.Items.Add(pl.Reference);
            if (_cmbIsoLine.Items.Count == 0)
            {
                _cmbIsoLine.Items.Add("ISO-LINE-100-P-CS150 (Demo 3D Piping Loop)");
                _cmbIsoLine.Items.Add("[DUCT] HVAC-SUPPLY-800x500 (Demo 3D Rectangular Duct)");
            }
            else if (!_isoLines.Any(x => x.IsDuct))
            {
                _cmbIsoLine.Items.Add("[DUCT] HVAC-SUPPLY-800x500 (Demo 3D Rectangular Duct)");
            }

            int idx = !string.IsNullOrEmpty(initialLineName) ? _cmbIsoLine.Items.IndexOf(initialLineName) : 0;
            _cmbIsoLine.SelectedIndex = idx >= 0 ? idx : 0;
            _suppressEvents = false;

            LoadSelectedIsoLine();
        }

        private void LoadSelectedIsoLine()
        {
            string lineName = _cmbIsoLine.SelectedItem as string;
            var line = _isoLines.FirstOrDefault(l => l.Reference == lineName);
            if (line != null)
            {
                _input = PipingStressCalculator.BuildFromPipeLine(line, _settings);
            }
            else if (!string.IsNullOrEmpty(lineName) && lineName.StartsWith("[DUCT]", StringComparison.OrdinalIgnoreCase))
            {
                _input = new PipingStressInput
                {
                    LineName = lineName,
                    IsDuct = true,
                    DominantShape = ConduitSectionShape.Rectangular,
                    DominantWidthMm = 800,
                    DominantHeightMm = 500,
                    MaterialCode = "ASTM A653 Galvanized Sheet Steel (SMACNA HVAC Duct)",
                    Schedule = "SMACNA-Auto",
                    OperatingTempC = 55.0,
                    AmbientTempC = 21.0,
                    DesignPressureBar = 0.010, // 1000 Pa
                    CorrosionAllowanceMm = 0.0,
                    FluidSpecificGravity = 0.0012,
                    InsulationThicknessMm = 25.0,
                    SeismicG = 0.25,
                    Nodes = PipingStressCalculator.BuildDemo3DDuctLoopNodes()
                };
            }
            else
            {
                _input = PipingStressCalculator.BuildFromPipeLine(null, _settings);
                _input.LineName = lineName ?? "ISO-LINE-100-P";
            }

            _suppressEvents = true;
            int matIdx = PipingStressCalculator.Materials.FindIndex(m => m.Code == _input.MaterialCode);
            if (matIdx >= 0) _cmbMaterial.SelectedIndex = matIdx;
            int schIdx = _cmbSchedule.Items.IndexOf(_input.Schedule);
            if (schIdx >= 0) _cmbSchedule.SelectedIndex = schIdx;
            _numOpTemp.Value = ClampDec(_input.OperatingTempC, _numOpTemp);
            _numAmbTemp.Value = ClampDec(_input.AmbientTempC, _numAmbTemp);
            _numDesPress.Value = ClampDec(_input.DesignPressureBar, _numDesPress);
            _numCorrAllow.Value = ClampDec(_input.CorrosionAllowanceMm, _numCorrAllow);
            _numSeismicG.Value = ClampDec(_input.SeismicG, _numSeismicG);
            _suppressEvents = false;

            Recalculate();
        }

        private void ApplyScheduleThickness()
        {
            string sch = _cmbSchedule.SelectedItem as string ?? "40";
            foreach (var n in _input.Nodes)
            {
                if (n.IsDuct || _input.IsDuct || sch.StartsWith("SMACNA") || sch.Contains("ga") || sch.Contains("Flue"))
                {
                    double maxDim = Math.Max(n.WidthMm, Math.Max(n.HeightMm, n.NominalDiameterMm));
                    n.WallThicknessMm = sch switch
                    {
                        "26ga (0.55)" => 0.55,
                        "24ga (0.70)" => 0.70,
                        "22ga (0.85)" => 0.85,
                        "20ga (1.00)" => 1.00,
                        "18ga (1.31)" => 1.31,
                        "16ga (1.61)" => 1.61,
                        "3mm Flue" => 3.00,
                        _ => PipingStressCalculator.SmacnaSheetThicknessMm(maxDim, _input.DesignPressureBar * 100000.0)
                    };
                }
                else
                {
                    double baseT = PipingStressCalculator.StandardWallThicknessMm(n.NominalDiameterMm);
                    double mult = sch == "80" || sch == "XS" ? 1.38 : sch == "160" ? 1.85 : sch == "10S" ? 0.65 : 1.0;
                    n.WallThicknessMm = Math.Round(baseT * mult, 2);
                }
            }
        }

        private void AutoAssignSupports()
        {
            if (_input.Nodes.Count == 0) return;
            for (int i = 0; i < _input.Nodes.Count; i++)
            {
                var n = _input.Nodes[i];
                if (i == 0 || i == _input.Nodes.Count - 1)
                {
                    n.Support = PipeSupportType.Anchor;
                    n.EquipmentTag = i == 0 ? "V-101 Vessel Nozzle N1" : "V-102 Receiver Nozzle N2";
                }
                else if (n.Kind == StressComponentKind.Valve)
                {
                    n.Support = PipeSupportType.ShoeZ;
                }
                else if (n.Kind == StressComponentKind.Elbow)
                {
                    n.Support = i % 2 == 0 ? PipeSupportType.SpringHanger : PipeSupportType.None;
                }
                else if (i % 2 == 1)
                {
                    n.Support = i % 3 == 0 ? PipeSupportType.GuideXY : PipeSupportType.ShoeZ;
                }
                else
                {
                    n.Support = PipeSupportType.None;
                }
            }
            Recalculate();
        }

        private void InsertExpansionLoop()
        {
            var last = _input.Nodes.LastOrDefault();
            double baseX = last != null ? last.X_m : 3.0;
            double baseY = last != null ? last.Y_m : 2.0;
            double baseZ = last != null ? last.Z_m : 1.5;
            double dn = last != null ? last.NominalDiameterMm : 100.0;
            double wt = last != null ? last.WallThicknessMm : 6.02;
            int nextNode = (_input.Nodes.Count + 1) * 10;

            if (last != null && last.Support == PipeSupportType.Anchor)
                last.Support = PipeSupportType.GuideXY;

            _input.Nodes.Add(new PipingStressNodeInput
            {
                NodeId = nextNode,
                SegmentName = "EXP-LOOP-EL1",
                Kind = StressComponentKind.Elbow,
                NominalDiameterMm = dn,
                Bore2Mm = dn,
                WallThicknessMm = wt,
                LengthM = 1.8,
                StartX_m = baseX,
                StartY_m = baseY,
                StartZ_m = baseZ,
                X_m = baseX,
                Y_m = baseY + 1.8,
                Z_m = baseZ,
                HasExplicitSegment = true,
                Support = PipeSupportType.SpringHanger,
                BendAngleDeg = 90
            });
            _input.Nodes.Add(new PipingStressNodeInput
            {
                NodeId = nextNode + 10,
                SegmentName = "EXP-LOOP-LEG",
                Kind = StressComponentKind.Pipe,
                NominalDiameterMm = dn,
                Bore2Mm = dn,
                WallThicknessMm = wt,
                LengthM = 2.0,
                StartX_m = baseX,
                StartY_m = baseY + 1.8,
                StartZ_m = baseZ,
                X_m = baseX + 2.0,
                Y_m = baseY + 1.8,
                Z_m = baseZ,
                HasExplicitSegment = true,
                Support = PipeSupportType.ShoeZ,
                BendAngleDeg = 90
            });
            _input.Nodes.Add(new PipingStressNodeInput
            {
                NodeId = nextNode + 20,
                SegmentName = "EXP-LOOP-RET",
                Kind = StressComponentKind.Elbow,
                NominalDiameterMm = dn,
                Bore2Mm = dn,
                WallThicknessMm = wt,
                LengthM = 1.8,
                StartX_m = baseX + 2.0,
                StartY_m = baseY + 1.8,
                StartZ_m = baseZ,
                X_m = baseX + 2.0,
                Y_m = baseY,
                Z_m = baseZ,
                HasExplicitSegment = true,
                Support = PipeSupportType.Anchor,
                EquipmentTag = "V-201 Nozzle N2"
            });

            Recalculate();
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
        private static string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        private static string F2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private static bool TryParseDoubleFlex(object cellVal, out double result)
        {
            result = 0;
            string s = Convert.ToString(cellVal);
            if (string.IsNullOrWhiteSpace(s)) return false;
            string norm = s.Trim().Replace('/', '.').Replace(',', '.').Replace('٫', '.');
            return double.TryParse(norm, NumberStyles.Any, CultureInfo.InvariantCulture, out result);
        }

        private void SyncGridToInput()
        {
            for (int i = 0; i < _gridNodes.Rows.Count && i < _input.Nodes.Count; i++)
            {
                var row = _gridNodes.Rows[i];
                var node = _input.Nodes[i];
                node.SegmentName = Convert.ToString(row.Cells["Name"].Value) ?? node.SegmentName;
                if (Enum.TryParse(Convert.ToString(row.Cells["Kind"].Value), out StressComponentKind kind))
                    node.Kind = kind;
                if (Enum.TryParse(Convert.ToString(row.Cells["Support"].Value), out PipeSupportType sup))
                    node.Support = sup;
                if (TryParseDoubleFlex(row.Cells["DN"].Value, out double dn) && dn >= 4 && dn <= 2000)
                    node.NominalDiameterMm = dn;
                if (TryParseDoubleFlex(row.Cells["Thk"].Value, out double thk) && thk >= 0.5 && thk <= 120)
                    node.WallThicknessMm = thk;
            }
        }

        private void Recalculate()
        {
            if (_suppressEvents) return;
            _input.MaterialCode = _cmbMaterial.SelectedItem as string ?? "ASTM A106 Gr.B (Carbon Steel)";
            _input.Schedule = _cmbSchedule.SelectedItem as string ?? "40";
            _input.OperatingTempC = (double)_numOpTemp.Value;
            _input.AmbientTempC = (double)_numAmbTemp.Value;
            _input.DesignPressureBar = (double)_numDesPress.Value;
            _input.CorrosionAllowanceMm = (double)_numCorrAllow.Value;
            _input.SeismicG = (double)_numSeismicG.Value;
            _input.PreparedBy = _txtPreparedBy?.Text ?? "Lead Piping Stress Eng.";
            _input.CheckedBy = _txtCheckedBy?.Text ?? "Mechanical Checker";
            _input.ApprovedBy = _txtApprovedBy?.Text ?? "Chief Lead Engineer";

            _result = PipingStressCalculator.Calculate(_input);
            RefreshAllDisplays();
        }

        private void RefreshAllDisplays()
        {
            _suppressEvents = true;
            try
            {
                bool pass = _result.IsOverallPass;
                string codeTag = _result.IsDuct ? "SMACNA / B31.3" : "B31.3";
                _lblBannerStatus.Text = pass ? $"CODE PASS ({codeTag})" : "OVERSTRESS ALERT";
                _lblBannerStatus.ForeColor = pass ? Color.FromArgb(16, 185, 129) : Color.FromArgb(248, 113, 113);

                _lblKpiCodeRatio.Text = $"{F1(_result.MaxCodeUtilizationPct)}% (N{_result.CriticalNodeId})";
                _lblKpiCodeRatio.ForeColor = _result.MaxCodeUtilizationPct > 100
                    ? Color.FromArgb(248, 113, 113)
                    : _result.MaxCodeUtilizationPct > 80
                        ? Color.FromArgb(250, 204, 21)
                        : Color.FromArgb(56, 189, 248);

                _lblKpiMaxSus.Text = $"{F1(_result.MaxSustainedStressMPa)} / {F0(_result.AllowableHotStressMPa)} MPa";
                _lblKpiMaxExp.Text = $"{F1(_result.MaxExpansionStressMPa)} / {F0(_result.AllowableExpansionRangeMPa)} MPa";
                _lblKpiMaxVm.Text = $"{F1(_result.MaxVonMisesStressMPa)} MPa";
                _lblKpiMaxDisp.Text = $"{F2(_result.MaxDisplacementMm)} mm";
                _lblKpiAnchorF.Text = $"{F0(_result.MaxSupportReactionN)} N";

                // Populate Left Node Grid
                _gridNodes.Rows.Clear();
                foreach (var n in _result.Nodes)
                {
                    int r = _gridNodes.Rows.Add(
                        "N" + n.NodeId,
                        n.SegmentName,
                        n.Kind.ToString(),
                        n.Support.ToString(),
                        F0(n.NominalDiameterMm),
                        F2(n.WallThicknessMm),
                        F2(Math.Max(n.SifInPlane, n.SifOutPlane)),
                        F1(n.CodeUtilizationPct) + "%"
                    );
                    var cell = _gridNodes.Rows[r].Cells["Ratio"];
                    cell.Style.ForeColor = n.CodeUtilizationPct > 100
                        ? Color.FromArgb(248, 113, 113)
                        : n.CodeUtilizationPct > 80
                            ? Color.FromArgb(250, 204, 21)
                            : Color.FromArgb(52, 211, 153);
                }

                // Populate Supports Grid
                _gridSupports.Rows.Clear();
                foreach (var sr in _result.SupportReactions)
                {
                    _gridSupports.Rows.Add(
                        "N" + sr.NodeId,
                        sr.LocationName,
                        sr.SupportType,
                        F0(sr.Fx_N),
                        F0(sr.Fy_N),
                        F0(sr.Fz_N),
                        F0(sr.ResultantForceN),
                        F1(sr.ResultantMomentNm)
                    );
                }

                // Populate Spring Hangers
                _gridSprings.Rows.Clear();
                foreach (var sp in _result.SpringHangers)
                {
                    _gridSprings.Rows.Add(
                        "N" + sp.NodeId,
                        sp.VerticalTravelMm.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture),
                        F0(sp.HotLoadN),
                        F0(sp.ColdLoadN),
                        F1(sp.SpringRateNPerMm),
                        F1(sp.VariabilityPct) + "%",
                        sp.RecommendedFigure
                    );
                }

                // Populate Nozzle Checks
                _gridNozzles.Rows.Clear();
                foreach (var nz in _result.NozzleChecks)
                {
                    int nr = _gridNozzles.Rows.Add(
                        "N" + nz.NodeId,
                        nz.EquipmentTag,
                        nz.Standard,
                        $"{F0(nz.ActualForceN)} / {F0(nz.AllowableForceN)}",
                        $"{F0(nz.ActualMomentNm)} / {F0(nz.AllowableMomentNm)}",
                        F1(nz.CombinedRatioPct) + "%",
                        nz.IsPass ? "PASS" : "EXCEEDS"
                    );
                    _gridNozzles.Rows[nr].Cells["Pass"].Style.ForeColor =
                        nz.IsPass ? Color.FromArgb(52, 211, 153) : Color.FromArgb(248, 113, 113);
                }

                // Populate Formula Audit
                _gridFormulas.Rows.Clear();
                foreach (var st in _result.FormulaAudit)
                {
                    _gridFormulas.Rows.Add(st.Title, st.StandardRef, st.SymbolicFormula, st.Substitution, st.ResultValue);
                }

                // Populate Automated Engineering Diagnostics
                if (_gridDiagnostics != null && _result.Diagnostics != null)
                {
                    _gridDiagnostics.Rows.Clear();
                    foreach (var d in _result.Diagnostics)
                    {
                        int dr = _gridDiagnostics.Rows.Add(d.Severity, d.NodeRef, d.Category, d.Finding, d.Recommendation);
                        var sevCell = _gridDiagnostics.Rows[dr].Cells["Sev"];
                        sevCell.Style.ForeColor = d.Severity == "CRITICAL"
                            ? Color.FromArgb(248, 113, 113)
                            : d.Severity == "WARNING"
                                ? Color.FromArgb(250, 204, 21)
                                : Color.FromArgb(52, 211, 153);
                    }
                }
            }
            finally
            {
                _suppressEvents = false;
            }

            _canvas3D?.Invalidate();
            _canvas2D?.Invalidate();
        }

        private void ApplySupportToCurrentNode(PipeSupportType supType)
        {
            if (_input.Nodes.Count == 0) return;
            int rowIdx = _gridNodes?.CurrentRow != null ? _gridNodes.CurrentRow.Index : 0;
            if (rowIdx < 0 || rowIdx >= _input.Nodes.Count) rowIdx = 0;

            _input.Nodes[rowIdx].Support = supType;
            Recalculate();
            SelectNodeRow(rowIdx);
        }

        private void ClearAllSupports()
        {
            if (_input.Nodes.Count == 0) return;
            if (MessageBox.Show(this, "آیا از حذف تمام ساپورت‌های این خط اطمینان دارید؟", "حذف تمام ساپورت‌ها", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            for (int i = 0; i < _input.Nodes.Count; i++)
            {
                var n = _input.Nodes[i];
                if (i == 0 || i == _input.Nodes.Count - 1)
                {
                    n.Support = PipeSupportType.Anchor;
                }
                else
                {
                    n.Support = PipeSupportType.None;
                }
            }
            Recalculate();
        }

        private void Attach3DMouseHandlers(Control canvas)
        {
            canvas.MouseDown += (s, e) =>
            {
                _lastMouse = e.Location;

                if (e.Button == MouseButtons.Right && _isClickSupportMode)
                {
                    ToggleClickSupportMode();
                    return;
                }

                if (e.Button == MouseButtons.Left)
                {
                    if (TryHandle3DSupportClick(e.Location))
                        return;
                    _isDragging = true;
                }
                else if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle)
                {
                    _isPanning = true;
                }
            };
            canvas.MouseMove += (s, e) =>
            {
                if (_isDragging)
                {
                    _yawDeg += (e.X - _lastMouse.X) * 0.45f;
                    _pitchDeg = Math.Max(-80f, Math.Min(80f, _pitchDeg + (e.Y - _lastMouse.Y) * 0.35f));
                    _lastMouse = e.Location;
                    canvas.Invalidate();
                }
                else if (_isPanning)
                {
                    _panOffset.X += e.X - _lastMouse.X;
                    _panOffset.Y += e.Y - _lastMouse.Y;
                    _lastMouse = e.Location;
                    canvas.Invalidate();
                }
                else
                {
                    Update3DHover(e.Location);
                }
            };
            canvas.MouseLeave += (s, e) =>
            {
                _hoverNodeIndex = -1;
                canvas.Invalidate();
            };
            canvas.MouseUp += (s, e) => { _isDragging = false; _isPanning = false; };
            canvas.MouseWheel += (s, e) =>
            {
                _zoom = Math.Max(0.2f, Math.Min(30.0f, _zoom * (e.Delta > 0 ? 1.15f : 0.86f)));
                canvas.Invalidate();
            };
        }

        private void Update3DHover(Point mousePt)
        {
            int bestIdx = -1;
            float bestDist = 32f;
            PointF bestPt = PointF.Empty;

            foreach (var seg in _screenSegments3D)
            {
                float dx = seg.p2.X - seg.p1.X;
                float dy = seg.p2.Y - seg.p1.Y;
                float lenSq = dx * dx + dy * dy;
                float dist;
                PointF closest;
                if (lenSq < 1f)
                {
                    closest = seg.p2;
                    dist = (float)Math.Sqrt((mousePt.X - seg.p2.X) * (mousePt.X - seg.p2.X) + (mousePt.Y - seg.p2.Y) * (mousePt.Y - seg.p2.Y));
                }
                else
                {
                    float t = Math.Max(0f, Math.Min(1f, ((mousePt.X - seg.p1.X) * dx + (mousePt.Y - seg.p1.Y) * dy) / lenSq));
                    closest = new PointF(seg.p1.X + t * dx, seg.p1.Y + t * dy);
                    dist = (float)Math.Sqrt((mousePt.X - closest.X) * (mousePt.X - closest.X) + (mousePt.Y - closest.Y) * (mousePt.Y - closest.Y));
                }

                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIdx = seg.nodeIndex;
                    bestPt = closest;
                }
            }

            if (_hoverNodeIndex != bestIdx || Math.Abs(_hoverScreenPt.X - bestPt.X) > 1f || Math.Abs(_hoverScreenPt.Y - bestPt.Y) > 1f)
            {
                _hoverNodeIndex = bestIdx;
                _hoverScreenPt = bestPt;
                _canvas3D?.Invalidate();
            }
        }

        private bool TryHandle3DSupportClick(Point clickPt)
        {
            int bestIdx = -1;
            float bestDist = 35f;
            float bestT = 0.5f;

            foreach (var seg in _screenSegments3D)
            {
                float dx = seg.p2.X - seg.p1.X;
                float dy = seg.p2.Y - seg.p1.Y;
                float lenSq = dx * dx + dy * dy;
                float t = 0.5f;
                float dist;
                if (lenSq < 1f)
                {
                    dist = (float)Math.Sqrt((clickPt.X - seg.p2.X) * (clickPt.X - seg.p2.X) + (clickPt.Y - seg.p2.Y) * (clickPt.Y - seg.p2.Y));
                }
                else
                {
                    t = Math.Max(0f, Math.Min(1f, ((clickPt.X - seg.p1.X) * dx + (clickPt.Y - seg.p1.Y) * dy) / lenSq));
                    float px = seg.p1.X + t * dx;
                    float py = seg.p1.Y + t * dy;
                    dist = (float)Math.Sqrt((clickPt.X - px) * (clickPt.X - px) + (clickPt.Y - py) * (clickPt.Y - py));
                }

                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIdx = seg.nodeIndex;
                    bestT = t;
                }
            }

            if (bestIdx < 0 || bestIdx >= _input.Nodes.Count) return false;

            var supType = GetSelectedManualSupportType();
            var targetSeg = _input.Nodes[bestIdx];

            // If user clicked in the middle portion of a pipe segment (> 0.5m), split the pipe at that exact 3D point and place the support!
            if (targetSeg.Kind == StressComponentKind.Pipe && targetSeg.LengthM >= 0.5 && bestT >= 0.18f && bestT <= 0.82f && supType != PipeSupportType.None)
            {
                SplitSegmentAndInsertSupport(bestIdx, bestT, supType);
                ShowSupportToast($"✅ ساپورت {supType} در نقطه کلیک‌شده روی لوله {targetSeg.SegmentName} قرار گرفت.");
                return true;
            }

            targetSeg.Support = supType;
            Recalculate();
            SelectNodeRow(bestIdx);
            ShowSupportToast($"✅ ساپورت {supType} در گره N{targetSeg.NodeId} ({targetSeg.SegmentName}) ثبت گردید.");
            return true;
        }

        private void ShowSupportToast(string msg)
        {
            _lastSupportPlacedMsg = msg;
            _toastTimer?.Stop();
            _toastTimer = new Timer { Interval = 3500 };
            _toastTimer.Tick += (s, e) =>
            {
                _lastSupportPlacedMsg = "";
                _toastTimer?.Stop();
                _canvas3D?.Invalidate();
            };
            _toastTimer.Start();
            _canvas3D?.Invalidate();
        }

        private double GetNodeFieldValue(PipingStressNodeResult n)
        {
            int loadIdx = _cmbLoadCase?.SelectedIndex ?? 0;
            int fieldIdx = _cmbContourField?.SelectedIndex ?? 0;

            if (fieldIdx == 1) return n.CodeUtilizationPct;
            if (fieldIdx == 2) return n.ResultantDispMm;
            if (fieldIdx == 3) return n.SustainedStressMPa;
            if (fieldIdx == 4) return n.ExpansionStressMPa;

            return loadIdx switch
            {
                1 => n.SustainedStressMPa,
                2 => n.ExpansionStressMPa,
                3 => n.OccasionalStressMPa,
                4 => n.HydrotestStressMPa,
                _ => n.VonMisesStressMPa
            };
        }

        private static Color CaesarStressColor(double codePct, double normFallback, bool useCodePctPalette)
        {
            if (!useCodePctPalette)
            {
                double t = Math.Max(0.0, Math.Min(1.0, normFallback));
                if (t < 0.28)
                    return LerpColor(Color.FromArgb(186, 204, 222), Color.FromArgb(148, 178, 212), t / 0.28);
                if (t < 0.50)
                    return LerpColor(Color.FromArgb(148, 178, 212), Color.FromArgb(30, 84, 215), (t - 0.28) / 0.22);
                if (t < 0.75)
                    return LerpColor(Color.FromArgb(30, 84, 215), Color.FromArgb(22, 163, 74), (t - 0.50) / 0.25);
                return LerpColor(Color.FromArgb(22, 163, 74), Color.FromArgb(205, 24, 24), (t - 0.75) / 0.25);
            }

            // Authentic CAESAR II "Code Stress by Percent (%)" Palette (matching image_f8997d27.png):
            // < 15%: Light Metallic Steel-Blue (#bacce0)
            // 15% - 30%: Soft Steel Blue (#8fb2d6)
            // 30% - 45%: Royal Cobalt Blue (#1e4ed8)
            // 45% - 60%: Pale Mint Green (#bbf7d0)
            // 60% - 75%: Deep Forest Green (#15803d)
            // 75% - 100%: Dark Crimson Brown-Red (#881313)
            // > 100%: Vivid Crimson Red (#dc2626)
            double p = Math.Max(0.0, codePct);
            if (p < 15.0)
                return Color.FromArgb(186, 204, 224);
            if (p < 30.0)
                return LerpColor(Color.FromArgb(186, 204, 224), Color.FromArgb(135, 170, 210), (p - 15.0) / 15.0);
            if (p < 45.0)
                return LerpColor(Color.FromArgb(135, 170, 210), Color.FromArgb(28, 72, 210), (p - 30.0) / 15.0);
            if (p < 60.0)
                return LerpColor(Color.FromArgb(28, 72, 210), Color.FromArgb(175, 225, 185), (p - 45.0) / 15.0);
            if (p < 75.0)
                return LerpColor(Color.FromArgb(175, 225, 185), Color.FromArgb(21, 138, 54), (p - 60.0) / 15.0);
            if (p < 100.0)
                return LerpColor(Color.FromArgb(21, 138, 54), Color.FromArgb(175, 24, 24), (p - 75.0) / 25.0);
            return Color.FromArgb(220, 28, 28);
        }

        private static Color LerpColor(Color a, Color b, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return Color.FromArgb(
                255,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        private static Color AnsysContourColor(double t)
        {
            return CaesarStressColor(t * 100.0, t, false);
        }

        private void Draw3DRectangularDuctSegment(
            Graphics g,
            PipingStressNodeResult n,
            double mag,
            Rectangle rect,
            double cx,
            double cy,
            double cz,
            double scale,
            Color cMain,
            Color cDark)
        {
            double sx = n.StartX_m + n.StartDX_mm * mag;
            double sy = n.StartY_m + n.StartDY_mm * mag;
            double sz = n.StartZ_m + n.StartDZ_mm * mag;
            double ex = n.X_m + n.DX_mm * mag;
            double ey = n.Y_m + n.DY_mm * mag;
            double ez = n.Z_m + n.DZ_mm * mag;

            Vec3 a = new Vec3(sx, sy, sz);
            Vec3 b = new Vec3(ex, ey, ez);
            Vec3 axis = b - a;
            double len = axis.Length;
            if (len < 1e-4) return;
            Vec3 u = axis * (1.0 / len);
            Vec3 upRef = Math.Abs(u.Z) < 0.88 ? new Vec3(0, 0, 1) : new Vec3(0, 1, 0);
            Vec3 side = u.Cross(upRef).Unit();
            Vec3 up = side.Cross(u).Unit();

            double hw1 = Math.Max(0.08, (n.WidthMm > 1 ? n.WidthMm : 400.0) * 0.0005);
            double hh1 = Math.Max(0.06, (n.HeightMm > 1 ? n.HeightMm : 300.0) * 0.0005);
            double hw2 = Math.Max(0.08, (n.EndWidthMm > 1 ? n.EndWidthMm : n.WidthMm) * 0.0005);
            double hh2 = Math.Max(0.06, (n.EndHeightMm > 1 ? n.EndHeightMm : n.HeightMm) * 0.0005);
            if (n.Kind == StressComponentKind.Flange || n.Kind == StressComponentKind.Valve)
            {
                hw1 *= 1.10; hh1 *= 1.10; hw2 *= 1.10; hh2 *= 1.10;
            }

            Vec3[] cA =
            {
                a - side * hw1 - up * hh1,
                a + side * hw1 - up * hh1,
                a + side * hw1 + up * hh1,
                a - side * hw1 + up * hh1
            };
            Vec3[] cB =
            {
                b - side * hw2 - up * hh2,
                b + side * hw2 - up * hh2,
                b + side * hw2 + up * hh2,
                b - side * hw2 + up * hh2
            };

            Color cTop = LerpColor(cMain, Color.White, 0.22);
            Color cSide = cMain;
            Color cBot = cDark;
            Color[] faceCols = { cBot, cSide, cTop, LerpColor(cMain, cDark, 0.45) };

            var faces = new List<(PointF[] poly, double depth, Color col)>();
            for (int f = 0; f < 4; f++)
            {
                int fn = (f + 1) % 4;
                PointF p0 = Project3D(cA[f].X, cA[f].Y, cA[f].Z, rect, cx, cy, cz, scale);
                PointF p1 = Project3D(cA[fn].X, cA[fn].Y, cA[fn].Z, rect, cx, cy, cz, scale);
                PointF p2 = Project3D(cB[fn].X, cB[fn].Y, cB[fn].Z, rect, cx, cy, cz, scale);
                PointF p3 = Project3D(cB[f].X, cB[f].Y, cB[f].Z, rect, cx, cy, cz, scale);
                if (!IsSafePoint(p0) || !IsSafePoint(p1) || !IsSafePoint(p2) || !IsSafePoint(p3)) continue;
                Vec3 mid = (cA[f] + cA[fn] + cB[fn] + cB[f]) * 0.25;
                double d = GetDepth3D(mid.X, mid.Y, mid.Z, cx, cy, cz);
                faces.Add((new[] { p0, p1, p2, p3 }, d, faceCols[f]));
            }

            foreach (var fc in faces.OrderByDescending(x => x.depth))
            {
                using (var br = new SolidBrush(fc.col))
                using (var edgePen = new Pen(Color.FromArgb(170, 30, 41, 59), 1.0f))
                {
                    g.FillPolygon(br, fc.poly);
                    g.DrawPolygon(edgePen, fc.poly);
                }
            }
        }

        private static bool IsSafePoint(PointF p)
        {
            return !float.IsNaN(p.X) && !float.IsInfinity(p.X)
                && !float.IsNaN(p.Y) && !float.IsInfinity(p.Y)
                && p.X > -15000f && p.X < 15000f
                && p.Y > -15000f && p.Y < 15000f;
        }

        private PointF Project3D(double x, double y, double z, Rectangle bounds, double cx, double cy, double cz, double scale)
        {
            double rx = x - cx;
            double ry = y - cy;
            double rz = z - cz;

            double yaw = _yawDeg * Math.PI / 180.0;
            double pitch = _pitchDeg * Math.PI / 180.0;

            double x1 = rx * Math.Cos(yaw) - ry * Math.Sin(yaw);
            double y1 = rx * Math.Sin(yaw) + ry * Math.Cos(yaw);
            double z1 = rz;

            double z2 = y1 * Math.Sin(pitch) + z1 * Math.Cos(pitch);

            double rawX = bounds.Width * 0.55 + x1 * scale * _zoom + _panOffset.X;
            double rawY = bounds.Height * 0.56 - z2 * scale * _zoom + _panOffset.Y;
            if (double.IsNaN(rawX) || double.IsInfinity(rawX)) rawX = bounds.Width * 0.5;
            if (double.IsNaN(rawY) || double.IsInfinity(rawY)) rawY = bounds.Height * 0.5;

            float sx = (float)Math.Max(-12000.0, Math.Min(12000.0, rawX));
            float sy = (float)Math.Max(-12000.0, Math.Min(12000.0, rawY));
            return new PointF(sx, sy);
        }

        private double GetDepth3D(double x, double y, double z, double cx, double cy, double cz)
        {
            double rx = x - cx;
            double ry = y - cy;
            double rz = z - cz;
            double yaw = _yawDeg * Math.PI / 180.0;
            double pitch = _pitchDeg * Math.PI / 180.0;
            double y1 = rx * Math.Sin(yaw) + ry * Math.Cos(yaw);
            return y1 * Math.Cos(pitch) - rz * Math.Sin(pitch);
        }

        private int GetSelectedNodeId()
        {
            if (_gridNodes?.CurrentRow != null && _gridNodes.CurrentRow.Index >= 0 && _gridNodes.CurrentRow.Index < (_result?.Nodes?.Count ?? 0))
            {
                return _result.Nodes[_gridNodes.CurrentRow.Index].NodeId;
            }
            return -1;
        }

        private void Paint3DStressViewport(object sender, PaintEventArgs e)
        {
            try
            {
                Render3DStressToGraphics(e.Graphics, _canvas3D.ClientRectangle);
            }
            catch
            {
                // Prevent any GDI+ transient paint state from crashing the Revit host process
            }
        }

        private void Render3DStressToGraphics(Graphics g, Rectangle rect)
        {
            if (rect.Width < 20 || rect.Height < 20) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Authentic CAESAR II 3D Clean Light Studio Background (matching image_f8997d27.png)
            try
            {
                using (var bgBrush = new LinearGradientBrush(
                    rect,
                    Color.FromArgb(250, 252, 255),
                    Color.FromArgb(235, 240, 247),
                    LinearGradientMode.Vertical))
                {
                    g.FillRectangle(bgBrush, rect);
                }
            }
            catch
            {
                g.Clear(Color.FromArgb(244, 247, 251));
            }

            _screenSegments3D.Clear();
            var nodes = _result?.Nodes;
            if (nodes == null || nodes.Count == 0) return;

            double minX = nodes.Min(n => Math.Min(n.StartX_m, n.X_m)), maxX = nodes.Max(n => Math.Max(n.StartX_m, n.X_m));
            double minY = nodes.Min(n => Math.Min(n.StartY_m, n.Y_m)), maxY = nodes.Max(n => Math.Max(n.StartY_m, n.Y_m));
            double minZ = nodes.Min(n => Math.Min(n.StartZ_m, n.Z_m)), maxZ = nodes.Max(n => Math.Max(n.StartZ_m, n.Z_m));

            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double cz = (minZ + maxZ) * 0.5;
            double span = Math.Max(1.2, Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ)));
            double scale = Math.Max(5.0, Math.Min(rect.Width - 150, rect.Height - 100) * 0.58 / span);

            // Subtle isometric CAD reference grid
            using (var gridPen = new Pen(Color.FromArgb(40, 148, 163, 184), 1f))
            {
                int steps = 5;
                for (int i = -steps; i <= steps; i++)
                {
                    double gx = cx + i * (span / steps);
                    double gy = cy + i * (span / steps);
                    PointF a1 = Project3D(gx, cy - span, minZ - 0.14 * span, rect, cx, cy, cz, scale);
                    PointF a2 = Project3D(gx, cy + span, minZ - 0.14 * span, rect, cx, cy, cz, scale);
                    if (IsSafePoint(a1) && IsSafePoint(a2))
                        g.DrawLine(gridPen, a1, a2);

                    PointF b1 = Project3D(cx - span, gy, minZ - 0.14 * span, rect, cx, cy, cz, scale);
                    PointF b2 = Project3D(cx + span, gy, minZ - 0.14 * span, rect, cx, cy, cz, scale);
                    if (IsSafePoint(b1) && IsSafePoint(b2))
                        g.DrawLine(gridPen, b1, b2);
                }
            }

            double valMin = nodes.Min(GetNodeFieldValue);
            double valMax = Math.Max(valMin + 1e-3, nodes.Max(GetNodeFieldValue));
            int fieldIdx = _cmbContourField?.SelectedIndex ?? 0;
            bool useCaesarCodePalette = (fieldIdx == 0 || fieldIdx == 1);

            int loadIdx = _cmbLoadCase?.SelectedIndex ?? 0;
            double deformFactor = (loadIdx == 1 || loadIdx == 4) ? 0.12 : 1.0;
            double maxDispMm = Math.Max(1.0, _result.MaxDisplacementMm);
            double rawMag = (_trkDeformScale?.Value ?? 25) * 0.001 * deformFactor;
            double maxAllowedVisualM = span * 0.14;
            double mag = Math.Min(rawMag, maxAllowedVisualM / maxDispMm);

            // Record screen segments for 3D mouse click support placement
            for (int idx = 0; idx < nodes.Count; idx++)
            {
                var n = nodes[idx];
                PointF sp1 = Project3D(n.StartX_m + n.StartDX_mm * mag, n.StartY_m + n.StartDY_mm * mag, n.StartZ_m + n.StartDZ_mm * mag, rect, cx, cy, cz, scale);
                PointF sp2 = Project3D(n.X_m + n.DX_mm * mag, n.Y_m + n.DY_mm * mag, n.Z_m + n.DZ_mm * mag, rect, cx, cy, cz, scale);
                _screenSegments3D.Add((sp1, sp2, idx));
            }

            // 1. Draw Ghost Undeformed Wireframe strictly along each segment's own Start -> End
            if (_chkShowGhost != null && _chkShowGhost.Checked)
            {
                using (var ghostPen = new Pen(Color.FromArgb(110, 148, 163, 184), 1.4f) { DashStyle = DashStyle.Dash })
                {
                    foreach (var n in nodes)
                    {
                        PointF p1 = Project3D(n.StartX_m, n.StartY_m, n.StartZ_m, rect, cx, cy, cz, scale);
                        PointF p2 = Project3D(n.X_m, n.Y_m, n.Z_m, rect, cx, cy, cz, scale);
                        if (IsSafePoint(p1) && IsSafePoint(p2) && Math.Abs(p1.X - p2.X) + Math.Abs(p1.Y - p2.Y) > 1.0f)
                            g.DrawLine(ghostPen, p1, p2);
                    }
                }
            }

            // Compute proportional 3D thickness based on physical diameter
            double maxDnInModel = Math.Max(25.0, nodes.Max(x => x.NominalDiameterMm));
            float GetPipeScreenThickness(double dnMm)
            {
                double ratio = Math.Max(0.28, Math.Sqrt(Math.Max(10.0, dnMm) / maxDnInModel));
                return (float)Math.Max(6.5, Math.Min(22.0, 14.5 * ratio * Math.Min(1.5f, Math.Sqrt(_zoom))));
            }

            Color GetNodeCaesarColor(PipingStressNodeResult n)
            {
                double vNorm = (GetNodeFieldValue(n) - valMin) / (valMax - valMin);
                return CaesarStressColor(n.CodeUtilizationPct, vNorm, useCaesarCodePalette);
            }

            // 2. Depth-sort segments (Painter's algorithm) and draw CAESAR II 3D Shaded Cylindrical Pipes, Smooth Elbows, Tees & Valves
            var depthSorted = nodes
                .OrderByDescending(n => GetDepth3D(
                    0.5 * (n.StartX_m + n.X_m),
                    0.5 * (n.StartY_m + n.Y_m),
                    0.5 * (n.StartZ_m + n.Z_m),
                    cx, cy, cz))
                .ToList();

            // Pre-pass: Smooth 3D spherical elbow/junction balls ONLY for circular pipes (skip for crisp rectangular sheet-metal ducts)
            foreach (var n in depthSorted)
            {
                if (n.IsDuct && n.Shape != ConduitSectionShape.Circular) continue;
                PointF p1 = Project3D(n.StartX_m + n.StartDX_mm * mag, n.StartY_m + n.StartDY_mm * mag, n.StartZ_m + n.StartDZ_mm * mag, rect, cx, cy, cz, scale);
                PointF p2 = Project3D(n.X_m + n.DX_mm * mag, n.Y_m + n.DY_mm * mag, n.Z_m + n.DZ_mm * mag, rect, cx, cy, cz, scale);
                if (!IsSafePoint(p1) || !IsSafePoint(p2)) continue;

                Color cMain = GetNodeCaesarColor(n);
                float thick = GetPipeScreenThickness(n.NominalDiameterMm);
                Draw3DCaesarJointSphere(g, p1, thick * 0.50f, cMain);
                Draw3DCaesarJointSphere(g, p2, thick * 0.50f, cMain);
            }

            foreach (var n in depthSorted)
            {
                PointF p1 = Project3D(
                    n.StartX_m + n.StartDX_mm * mag,
                    n.StartY_m + n.StartDY_mm * mag,
                    n.StartZ_m + n.StartDZ_mm * mag,
                    rect, cx, cy, cz, scale);
                PointF p2 = Project3D(
                    n.X_m + n.DX_mm * mag,
                    n.Y_m + n.DY_mm * mag,
                    n.Z_m + n.DZ_mm * mag,
                    rect, cx, cy, cz, scale);

                if (!IsSafePoint(p1) || !IsSafePoint(p2)) continue;

                Color cMain = GetNodeCaesarColor(n);
                Color cDark = Color.FromArgb(
                    255,
                    Math.Max(0, (int)(cMain.R * 0.62)),
                    Math.Max(0, (int)(cMain.G * 0.62)),
                    Math.Max(0, (int)(cMain.B * 0.65)));

                float thick = GetPipeScreenThickness(n.NominalDiameterMm);
                float dx = p2.X - p1.X;
                float dy = p2.Y - p1.Y;
                float segScreenLen = (float)Math.Sqrt(dx * dx + dy * dy);

                if (segScreenLen > 1.2f)
                {
                    float ux = dx / segScreenLen;
                    float uy = dy / segScreenLen;
                    float nx = -uy;
                    float ny = ux;

                    if (n.IsDuct && n.Shape != ConduitSectionShape.Circular)
                    {
                        Draw3DRectangularDuctSegment(g, n, mag, rect, cx, cy, cz, scale, cMain, cDark);
                    }
                    else if (n.Kind == StressComponentKind.Valve)
                    {
                        // Authentic CAESAR II 3D Metallic Double-Cone Valve (Clean, proportional, no huge long sticks!)
                        Draw3DValveOnSegment(g, p1, p2, ux, uy, nx, ny, thick, cMain, cDark, rect, n, mag, cx, cy, cz, scale);
                    }
                    else if (n.Kind == StressComponentKind.Flange)
                    {
                        // CAESAR II 3D Pipe Hub + Subtle Metallic Flange Ring
                        Draw3DCylinderImpostor(g, p1, p2, nx, ny, thick, cMain, cDark);
                        Draw3DFlangeDisc(g, p2, ux, uy, nx, ny, thick * 1.38f, Math.Max(3.0f, thick * 0.28f));
                    }
                    else if (n.Kind == StressComponentKind.Reducer && Math.Abs(n.NominalDiameterMm - n.Bore2Mm) > 1.0)
                    {
                        float r1 = thick * 0.50f;
                        float r2 = GetPipeScreenThickness(n.Bore2Mm) * 0.50f;
                        var poly = new[]
                        {
                            new PointF(p1.X + nx * r1, p1.Y + ny * r1),
                            new PointF(p2.X + nx * r2, p2.Y + ny * r2),
                            new PointF(p2.X - nx * r2, p2.Y - ny * r2),
                            new PointF(p1.X - nx * r1, p1.Y - ny * r1)
                        };
                        using (var br = new SolidBrush(cMain))
                        using (var penEdge = new Pen(Color.FromArgb(180, 45, 55, 72), 1.1f))
                        {
                            g.FillPolygon(br, poly);
                            g.DrawPolygon(penEdge, poly);
                        }
                    }
                    else
                    {
                        // Smooth CAESAR II 3D Shaded Cylindrical Pipe / Elbow / Tee
                        Draw3DCylinderImpostor(g, p1, p2, nx, ny, thick, cMain, cDark);
                    }
                }
            }

            int selectedNodeId = GetSelectedNodeId();

            // 3. Draw CAESAR II Green 3D Restraint Arrows, Purple Anchors & Selected Node Highlight
            foreach (var n in depthSorted)
            {
                PointF ptStart = Project3D(
                    n.StartX_m + n.StartDX_mm * mag,
                    n.StartY_m + n.StartDY_mm * mag,
                    n.StartZ_m + n.StartDZ_mm * mag,
                    rect, cx, cy, cz, scale);
                PointF ptDef = Project3D(
                    n.X_m + n.DX_mm * mag,
                    n.Y_m + n.DY_mm * mag,
                    n.Z_m + n.DZ_mm * mag,
                    rect, cx, cy, cz, scale);

                if (!IsSafePoint(ptDef)) continue;

                if (_chkShowSupports != null && _chkShowSupports.Checked && n.Support != PipeSupportType.None)
                {
                    DrawCaesarGreenSupport3D(g, ptStart, ptDef, n.Support);
                }

                // Only draw explicit node highlight ring on Selected or Critical node so pipes look clean like CAESAR II
                bool isSel = n.NodeId == selectedNodeId;
                bool isCrit = n.NodeId == _result.CriticalNodeId;
                if (isSel || isCrit)
                {
                    float rSphere = isSel ? 5.5f : 4.2f;
                    using (var bNode = new SolidBrush(isSel ? Color.FromArgb(255, 250, 204, 21) : Color.FromArgb(255, 239, 68, 68)))
                    using (var pRing = new Pen(Color.FromArgb(230, 15, 23, 42), 1.8f))
                    {
                        g.FillEllipse(bNode, ptDef.X - rSphere, ptDef.Y - rSphere, rSphere * 2f, rSphere * 2f);
                        g.DrawEllipse(pRing, ptDef.X - rSphere, ptDef.Y - rSphere, rSphere * 2f, rSphere * 2f);
                    }
                }
            }

            // 4. Smart Collision-Free Node Label Placement (Filtered Mode - Uncluttered CAESAR II Style)
            int tagFilterIdx = _cmbNodeTagFilter?.SelectedIndex ?? 0;
            if (tagFilterIdx != 2) // Index 2 = Hide
            {
                var occupied = new List<RectangleF>
                {
                    new RectangleF(0, 0, rect.Width, 48),
                    new RectangleF(0, 50, 185, 230) // Reserve CAESAR II Legend box on left
                };

                var labelCandidates = nodes
                    .OrderByDescending(n => n.NodeId == selectedNodeId ? 1000 : 0)
                    .ThenByDescending(n => n.NodeId == _result.CriticalNodeId ? 500 : 0)
                    .ThenByDescending(n => (n.Support == PipeSupportType.Anchor || n.Support == PipeSupportType.Nozzle) ? 350 : 0)
                    .ThenByDescending(n => n.Support != PipeSupportType.None ? 250 : 0)
                    .ThenByDescending(n => n.Kind == StressComponentKind.Valve ? 150 : 0)
                    .ThenByDescending(n => n.CodeUtilizationPct)
                    .ToList();

                using (var fntNode = new Font("Segoe UI Semibold", 7.8f, FontStyle.Bold))
                {
                    PointF[] candidateOffsets = new[]
                    {
                        new PointF(14f, -20f),
                        new PointF(14f, 8f),
                        new PointF(-85f, -20f),
                        new PointF(-85f, 8f),
                        new PointF(20f, -34f),
                        new PointF(20f, 20f)
                    };

                    foreach (var n in labelCandidates)
                    {
                        // In default Smart mode (tagFilterIdx == 0), only show Selected, Critical, and Active Supports (not every single Flange/Valve!)
                        bool isPriority = n.NodeId == selectedNodeId
                                          || n.NodeId == _result.CriticalNodeId
                                          || n.Support != PipeSupportType.None
                                          || tagFilterIdx == 1; // Index 1 = All Nodes

                        if (!isPriority)
                            continue;

                        PointF ptDef = Project3D(
                            n.X_m + n.DX_mm * mag,
                            n.Y_m + n.DY_mm * mag,
                            n.Z_m + n.DZ_mm * mag,
                            rect, cx, cy, cz, scale);

                        if (!IsSafePoint(ptDef) || ptDef.X < 185 || ptDef.X > rect.Width - 20 || ptDef.Y < 48 || ptDef.Y > rect.Height - 25)
                            continue;

                        string supBadge = n.Support != PipeSupportType.None ? $" [{n.Support}]" : "";
                        string tag = n.NodeId == selectedNodeId
                            ? $"★ N{n.NodeId}{supBadge} ({F0(n.CodeUtilizationPct)}%)"
                            : $"N{n.NodeId}{supBadge} ({F0(n.CodeUtilizationPct)}%)";

                        SizeF sz = g.MeasureString(tag, fntNode);
                        float bw = Math.Max(24f, sz.Width + 6f);
                        float bh = Math.Max(14f, sz.Height + 2f);

                        RectangleF chosenBox = RectangleF.Empty;
                        bool foundSpot = false;

                        foreach (var off in candidateOffsets)
                        {
                            float bx = off.X < 0 ? ptDef.X - bw - 8f : ptDef.X + off.X;
                            float by = ptDef.Y + off.Y;
                            var testBox = new RectangleF(bx, by, bw, bh);
                            if (testBox.Left < 185 || testBox.Right > rect.Width - 8 || testBox.Top < 48 || testBox.Bottom > rect.Height - 24)
                                continue;

                            var padded = RectangleF.Inflate(testBox, 8f, 5f);
                            if (!occupied.Any(r => r.IntersectsWith(padded)))
                            {
                                chosenBox = testBox;
                                foundSpot = true;
                                break;
                            }
                        }

                        if (foundSpot && chosenBox.Width > 2f && chosenBox.Height > 2f)
                        {
                            occupied.Add(chosenBox);
                            bool isSel = n.NodeId == selectedNodeId;

                            PointF boxAnchor = new PointF(
                                chosenBox.Left > ptDef.X ? chosenBox.Left : chosenBox.Right,
                                chosenBox.Top + chosenBox.Height * 0.5f);

                            using (var penLeader = new Pen(Color.FromArgb(140, 71, 85, 105), 1f))
                            using (var bTag = new SolidBrush(isSel ? Color.FromArgb(245, 254, 240, 138) : Color.FromArgb(235, 255, 255, 255)))
                            using (var pTag = new Pen(isSel ? Color.FromArgb(202, 138, 4) : Color.FromArgb(148, 163, 184), isSel ? 1.6f : 1f))
                            using (var brText = new SolidBrush(Color.FromArgb(15, 23, 42)))
                            {
                                if (IsSafePoint(boxAnchor) && Math.Abs(ptDef.X - boxAnchor.X) + Math.Abs(ptDef.Y - boxAnchor.Y) > 1.0f)
                                    g.DrawLine(penLeader, ptDef, boxAnchor);
                                g.FillRectangle(bTag, chosenBox);
                                g.DrawRectangle(pTag, chosenBox.X, chosenBox.Y, chosenBox.Width, chosenBox.Height);
                                g.DrawString(tag, fntNode, brText, chosenBox.X + 3, chosenBox.Y + 1);
                            }
                        }
                    }
                }
            }

            // 4b. Draw Hover Target Reticle & Interactive Click Feedback
            if (_hoverNodeIndex >= 0 && _hoverNodeIndex < nodes.Count && IsSafePoint(_hoverScreenPt))
            {
                var hNode = nodes[_hoverNodeIndex];
                using (var penTarget = new Pen(Color.FromArgb(2, 132, 199), 2f))
                using (var brBadge = new SolidBrush(Color.FromArgb(245, 15, 23, 42)))
                using (var penBadge = new Pen(Color.FromArgb(56, 189, 248), 1.2f))
                using (var fntHov = new Font("Segoe UI Semibold", 8.2f, FontStyle.Bold))
                {
                    float rT = 10f;
                    g.DrawEllipse(penTarget, _hoverScreenPt.X - rT, _hoverScreenPt.Y - rT, rT * 2f, rT * 2f);
                    g.DrawLine(penTarget, _hoverScreenPt.X - rT - 4f, _hoverScreenPt.Y, _hoverScreenPt.X + rT + 4f, _hoverScreenPt.Y);
                    g.DrawLine(penTarget, _hoverScreenPt.X, _hoverScreenPt.Y - rT - 4f, _hoverScreenPt.X, _hoverScreenPt.Y + rT + 4f);

                    string supName = GetSelectedManualSupportType().ToString();
                    string hovMsg = _isClickSupportMode
                        ? $"🎯 کلیک برای درج [{supName}] در گره N{hNode.NodeId}"
                        : $"N{hNode.NodeId} ({hNode.Kind}) — Code Stress: {F1(hNode.CodeUtilizationPct)}% [{hNode.Support}]";

                    var szHov = g.MeasureString(hovMsg, fntHov);
                    float bx = Math.Max(185f, Math.Min(rect.Width - szHov.Width - 15f, _hoverScreenPt.X + 14f));
                    float by = Math.Max(48f, Math.Min(rect.Height - szHov.Height - 15f, _hoverScreenPt.Y - 26f));

                    g.FillRectangle(brBadge, bx, by, szHov.Width + 10f, szHov.Height + 4f);
                    g.DrawRectangle(penBadge, bx, by, szHov.Width + 10f, szHov.Height + 4f);
                    g.DrawString(hovMsg, fntHov, Brushes.White, bx + 5f, by + 2f);
                }
            }

            // 5. Draw CAESAR II "Code Stress by Percent (%)" Floating Legend Window & Bottom-Left XYZ Triad
            DrawAnsysLegendOverlay(g, rect, valMin, valMax);
            DrawCaesar3DAxisTriad(g, rect);

            if (_isClickSupportMode)
            {
                string msg = $"🎯 حالت درج ساپورت با کلیک ({_cmbManualSupportType.Text}): جهت افزودن ساپورت روی لوله‌ها کلیک کنید (راست‌کلیک برای خروج)";
                using (var fnt = new Font("Segoe UI Semibold", 9f, FontStyle.Bold))
                using (var bg = new SolidBrush(Color.FromArgb(235, 22, 163, 74)))
                {
                    var sz = g.MeasureString(msg, fnt);
                    float bx = (rect.Width - sz.Width) * 0.5f - 10f;
                    g.FillRectangle(bg, bx, 10f, sz.Width + 20f, 26f);
                    g.DrawString(msg, fnt, Brushes.White, bx + 10f, 14f);
                }
            }

            if (!string.IsNullOrEmpty(_lastSupportPlacedMsg))
            {
                using (var fntToast = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold))
                using (var bgToast = new SolidBrush(Color.FromArgb(240, 16, 185, 129)))
                using (var penToast = new Pen(Color.White, 1.2f))
                {
                    var szT = g.MeasureString(_lastSupportPlacedMsg, fntToast);
                    float tx = (rect.Width - szT.Width) * 0.5f - 12f;
                    float ty = rect.Height - 45f;
                    g.FillRectangle(bgToast, tx, ty, szT.Width + 24f, 28f);
                    g.DrawRectangle(penToast, tx, ty, szT.Width + 24f, 28f);
                    g.DrawString(_lastSupportPlacedMsg, fntToast, Brushes.White, tx + 12f, ty + 4f);
                }
            }
        }

        private static void Draw3DCaesarJointSphere(Graphics g, PointF pt, float radius, Color cMain)
        {
            if (radius < 2f) return;
            Color cDark = Color.FromArgb(
                255,
                Math.Max(0, (int)(cMain.R * 0.65)),
                Math.Max(0, (int)(cMain.G * 0.65)),
                Math.Max(0, (int)(cMain.B * 0.68)));
            Color cSpec = Color.FromArgb(
                255,
                Math.Min(255, cMain.R + 48),
                Math.Min(255, cMain.G + 48),
                Math.Min(255, cMain.B + 48));

            using (var brDark = new SolidBrush(cDark))
            using (var brMain = new SolidBrush(cMain))
            using (var brSpec = new SolidBrush(cSpec))
            {
                g.FillEllipse(brDark, pt.X - radius, pt.Y - radius, radius * 2f, radius * 2f);
                g.FillEllipse(brMain, pt.X - radius * 0.88f, pt.Y - radius * 0.88f, radius * 1.76f, radius * 1.76f);
                g.FillEllipse(brSpec, pt.X - radius * 0.45f, pt.Y - radius * 0.52f, radius * 0.90f, radius * 0.90f);
            }
        }

        private static void Draw3DCylinderImpostor(Graphics g, PointF p1, PointF p2, float nx, float ny, float thick, Color cMain, Color cDark)
        {
            // Authentic CAESAR II 3D OpenGL-shaded cylindrical tube:
            // Smooth multi-band cylindrical shading with bright top-center specular highlight and soft metallic edge
            Color cShadowEdge = Color.FromArgb(
                255,
                Math.Max(0, (int)(cMain.R * 0.52)),
                Math.Max(0, (int)(cMain.G * 0.54)),
                Math.Max(0, (int)(cMain.B * 0.58)));

            Color cMidLight = Color.FromArgb(
                255,
                Math.Min(255, (int)(cMain.R * 1.12 + 16)),
                Math.Min(255, (int)(cMain.G * 1.12 + 16)),
                Math.Min(255, (int)(cMain.B * 1.12 + 16)));

            Color cSpecular = Color.FromArgb(
                235,
                Math.Min(255, (int)(cMain.R * 0.45 + 140)),
                Math.Min(255, (int)(cMain.G * 0.45 + 140)),
                Math.Min(255, (int)(cMain.B * 0.45 + 140)));

            using (var penOuter = new Pen(cShadowEdge, thick + 0.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var penDark = new Pen(cDark, thick * 0.92f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var penMain = new Pen(cMain, thick * 0.76f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var penLight = new Pen(cMidLight, Math.Max(2.0f, thick * 0.46f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var penSpec = new Pen(cSpecular, Math.Max(1.1f, thick * 0.18f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(penOuter, p1, p2);
                g.DrawLine(penDark, p1, p2);
                g.DrawLine(penMain, p1.X + nx * thick * 0.04f, p1.Y + ny * thick * 0.04f, p2.X + nx * thick * 0.04f, p2.Y + ny * thick * 0.04f);
                g.DrawLine(penLight, p1.X + nx * thick * 0.11f, p1.Y + ny * thick * 0.11f, p2.X + nx * thick * 0.11f, p2.Y + ny * thick * 0.11f);
                g.DrawLine(penSpec, p1.X + nx * thick * 0.17f, p1.Y + ny * thick * 0.17f, p2.X + nx * thick * 0.17f, p2.Y + ny * thick * 0.17f);
            }
        }

        private static void Draw3DFlangeDisc(Graphics g, PointF center, float ux, float uy, float nx, float ny, float diamPx, float widthPx)
        {
            float r = Math.Max(4.5f, diamPx * 0.5f);
            float hw = Math.Max(1.8f, widthPx * 0.5f);
            var poly = new[]
            {
                new PointF(center.X - ux * hw + nx * r, center.Y - uy * hw + ny * r),
                new PointF(center.X + ux * hw + nx * r, center.Y + uy * hw + ny * r),
                new PointF(center.X + ux * hw - nx * r, center.Y + uy * hw - ny * r),
                new PointF(center.X - ux * hw - nx * r, center.Y - uy * hw - ny * r)
            };
            using (var brMetal = new SolidBrush(Color.FromArgb(245, 175, 190, 208)))
            using (var brHighlight = new SolidBrush(Color.FromArgb(245, 226, 232, 240)))
            using (var penRim = new Pen(Color.FromArgb(190, 71, 85, 105), 1.1f))
            {
                g.FillPolygon(brMetal, poly);
                var specPoly = new[]
                {
                    poly[0],
                    poly[1],
                    new PointF(center.X + ux * hw + nx * (r * 0.12f), center.Y + uy * hw + ny * (r * 0.12f)),
                    new PointF(center.X - ux * hw + nx * (r * 0.12f), center.Y - uy * hw + ny * (r * 0.12f))
                };
                g.FillPolygon(brHighlight, specPoly);
                g.DrawPolygon(penRim, poly);
            }
        }

        private void Draw3DValveOnSegment(
            Graphics g,
            PointF p1,
            PointF p2,
            float ux,
            float uy,
            float nx,
            float ny,
            float thick,
            Color cMain,
            Color cDark,
            Rectangle rect,
            PipingStressNodeResult n,
            double mag,
            double cx,
            double cy,
            double cz,
            double scale)
        {
            // Authentic CAESAR II 3D Metallic Double-Cone Valve (matching image_f8997d27.png):
            // Clean silver-grey shaded double cones meeting at midpoint, without oversized vertical sticks!
            PointF mid = new PointF((p1.X + p2.X) * 0.5f, (p1.Y + p2.Y) * 0.5f);
            float rOuter = Math.Max(6.5f, thick * 0.72f);
            float rPinch = Math.Max(2.0f, thick * 0.16f);

            var cone1 = new[]
            {
                new PointF(p1.X + nx * rOuter, p1.Y + ny * rOuter),
                new PointF(mid.X + nx * rPinch, mid.Y + ny * rPinch),
                new PointF(mid.X - nx * rPinch, mid.Y - ny * rPinch),
                new PointF(p1.X - nx * rOuter, p1.Y - ny * rOuter)
            };
            var cone2 = new[]
            {
                new PointF(mid.X + nx * rPinch, mid.Y + ny * rPinch),
                new PointF(p2.X + nx * rOuter, p2.Y + ny * rOuter),
                new PointF(p2.X - nx * rOuter, p2.Y - ny * rOuter),
                new PointF(mid.X - nx * rPinch, mid.Y - ny * rPinch)
            };

            // Upper highlight half of each cone for 3D cylindrical appearance
            var cone1Spec = new[]
            {
                new PointF(p1.X + nx * (rOuter * 0.65f), p1.Y + ny * (rOuter * 0.65f)),
                new PointF(mid.X + nx * (rPinch * 0.65f), mid.Y + ny * (rPinch * 0.65f)),
                mid,
                p1
            };
            var cone2Spec = new[]
            {
                new PointF(mid.X + nx * (rPinch * 0.65f), mid.Y + ny * (rPinch * 0.65f)),
                new PointF(p2.X + nx * (rOuter * 0.65f), p2.Y + ny * (rOuter * 0.65f)),
                p2,
                mid
            };

            Color valveBase = Color.FromArgb(255, 162, 178, 198);
            Color valveSpec = Color.FromArgb(255, 222, 232, 244);

            using (var brBody = new SolidBrush(valveBase))
            using (var brSpec = new SolidBrush(valveSpec))
            using (var penOutline = new Pen(Color.FromArgb(210, 51, 65, 85), 1.2f))
            {
                g.FillPolygon(brBody, cone1);
                g.FillPolygon(brSpec, cone1Spec);
                g.DrawPolygon(penOutline, cone1);

                g.FillPolygon(brBody, cone2);
                g.FillPolygon(brSpec, cone2Spec);
                g.DrawPolygon(penOutline, cone2);

                // Subtle flange end caps
                g.DrawLine(penOutline, p1.X - nx * rOuter, p1.Y - ny * rOuter, p1.X + nx * rOuter, p1.Y + ny * rOuter);
                g.DrawLine(penOutline, p2.X - nx * rOuter, p2.Y - ny * rOuter, p2.X + nx * rOuter, p2.Y + ny * rOuter);
            }
        }

        /// <summary>
        /// Draws authentic CAESAR II 3D directional restraint arrows (bright green 3D cones/arrows) and purple pedestals
        /// matching reference screenshot image_f8997d27.png.
        /// </summary>
        private static void DrawCaesarGreenSupport3D(Graphics g, PointF ptStart, PointF pt, PipeSupportType sup)
        {
            if (!IsSafePoint(pt)) return;

            Color cGreenMain = Color.FromArgb(255, 22, 185, 52);    // Authentic CAESAR II bright green arrow
            Color cGreenDark = Color.FromArgb(255, 15, 118, 34);
            Color cGreenLight = Color.FromArgb(255, 134, 239, 172);
            Color cPurpleAnchor = Color.FromArgb(255, 126, 34, 206); // Authentic CAESAR II purple support pedestal
            Color cPurpleDark = Color.FromArgb(255, 88, 28, 135);

            void Draw3DArrow(PointF tip, float dirX, float dirY, float coneLen, float halfBase)
            {
                float nx = -dirY;
                float ny = dirX;
                PointF baseCenter = new PointF(tip.X + dirX * coneLen, tip.Y + dirY * coneLen);
                var tri = new[]
                {
                    tip,
                    new PointF(baseCenter.X + nx * halfBase, baseCenter.Y + ny * halfBase),
                    new PointF(baseCenter.X - nx * halfBase, baseCenter.Y - ny * halfBase)
                };
                using (var br = new SolidBrush(cGreenMain))
                using (var pen = new Pen(cGreenDark, 1.1f))
                using (var penShaft = new Pen(cGreenMain, 3.2f))
                {
                    g.FillPolygon(br, tri);
                    g.DrawPolygon(pen, tri);
                    g.DrawLine(penShaft, baseCenter.X, baseCenter.Y, baseCenter.X + dirX * 7f, baseCenter.Y + dirY * 7f);
                }
            }

            if (sup == PipeSupportType.ShoeZ)
            {
                // CAESAR II +Z Vertical Upward Green Arrow beneath pipe
                Draw3DArrow(new PointF(pt.X, pt.Y + 4f), 0f, 1f, 11f, 5.5f);
            }
            else if (sup == PipeSupportType.GuideXY)
            {
                // CAESAR II 4-Way Opposing Green Guide Arrows around pipe circumference (matching image_f8997d27.png)
                float dx = pt.X - ptStart.X;
                float dy = pt.Y - ptStart.Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                float nx = len > 1f ? -dy / len : 0.7f;
                float ny = len > 1f ? dx / len : 0.7f;

                Draw3DArrow(new PointF(pt.X, pt.Y + 4f), 0f, 1f, 10f, 5f);
                Draw3DArrow(new PointF(pt.X, pt.Y - 4f), 0f, -1f, 10f, 5f);
                Draw3DArrow(new PointF(pt.X + nx * 4f, pt.Y + ny * 4f), nx, ny, 10f, 5f);
                Draw3DArrow(new PointF(pt.X - nx * 4f, pt.Y - ny * 4f), -nx, -ny, 10f, 5f);
            }
            else if (sup == PipeSupportType.SpringHanger)
            {
                // Green Base Plate + Cone Support (matching bottom of image_f8997d27.png)
                var plate = new[]
                {
                    new PointF(pt.X - 10f, pt.Y + 15f),
                    new PointF(pt.X + 10f, pt.Y + 15f),
                    new PointF(pt.X + 13f, pt.Y + 21f),
                    new PointF(pt.X - 7f, pt.Y + 21f)
                };
                using (var brPlate = new SolidBrush(cGreenMain))
                using (var penPlate = new Pen(cGreenDark, 1.2f))
                {
                    g.FillPolygon(brPlate, plate);
                    g.DrawPolygon(penPlate, plate);
                }
                Draw3DArrow(new PointF(pt.X, pt.Y + 4f), 0f, 1f, 12f, 6.5f);
            }
            else if (sup == PipeSupportType.Anchor || sup == PipeSupportType.Nozzle)
            {
                // Authentic CAESAR II Purple 3D Anchor Cylinder Pedestal beneath pipe
                using (var brPurp = new SolidBrush(cPurpleAnchor))
                using (var penPurp = new Pen(cPurpleDark, 1.2f))
                {
                    g.FillEllipse(brPurp, pt.X - 7f, pt.Y + 9f, 14f, 7f);
                    g.DrawEllipse(penPurp, pt.X - 7f, pt.Y + 9f, 14f, 7f);
                    g.FillRectangle(brPurp, pt.X - 4.5f, pt.Y + 2f, 9f, 9f);
                    g.DrawRectangle(penPurp, pt.X - 4.5f, pt.Y + 2f, 9f, 9f);
                }
            }
            else if (sup == PipeSupportType.Snubber)
            {
                Draw3DArrow(new PointF(pt.X + 4f, pt.Y), 1f, 0f, 11f, 5.5f);
                Draw3DArrow(new PointF(pt.X - 4f, pt.Y), -1f, 0f, 11f, 5.5f);
            }
        }

        private void DrawCaesar3DAxisTriad(Graphics g, Rectangle rect)
        {
            // Bottom-Left 3D XYZ Axis Triad (Red X, Green Y, Blue Z) matching CAESAR II corner gizmo
            float ox = 42f;
            float oy = rect.Height - 42f;
            float axisLen = 26f;

            double yaw = _yawDeg * Math.PI / 180.0;
            double pitch = _pitchDeg * Math.PI / 180.0;

            PointF ProjectVec(double vx, double vy, double vz)
            {
                double x1 = vx * Math.Cos(yaw) - vy * Math.Sin(yaw);
                double y1 = vx * Math.Sin(yaw) + vy * Math.Cos(yaw);
                double z2 = y1 * Math.Sin(pitch) + vz * Math.Cos(pitch);
                return new PointF((float)(ox + x1 * axisLen), (float)(oy - z2 * axisLen));
            }

            PointF px = ProjectVec(1, 0, 0);
            PointF py = ProjectVec(0, 1, 0);
            PointF pz = ProjectVec(0, 0, 1);

            using (var fnt = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            using (var penX = new Pen(Color.FromArgb(220, 38, 38), 2.2f) { EndCap = LineCap.ArrowAnchor })
            using (var penY = new Pen(Color.FromArgb(22, 163, 74), 2.2f) { EndCap = LineCap.ArrowAnchor })
            using (var penZ = new Pen(Color.FromArgb(37, 99, 235), 2.2f) { EndCap = LineCap.ArrowAnchor })
            {
                g.DrawLine(penX, ox, oy, px.X, px.Y);
                g.DrawString("X", fnt, Brushes.Crimson, px.X + 2f, px.Y - 6f);

                g.DrawLine(penY, ox, oy, py.X, py.Y);
                g.DrawString("Y", fnt, Brushes.ForestGreen, py.X + 2f, py.Y - 6f);

                g.DrawLine(penZ, ox, oy, pz.X, pz.Y);
                g.DrawString("Z", fnt, Brushes.RoyalBlue, pz.X + 2f, pz.Y - 6f);
            }
        }

        private void DrawAnsysLegendOverlay(Graphics g, Rectangle rect, double valMin, double valMax)
        {
            // Authentic CAESAR II Floating Window: "Code Stress by Percent (%)" on the left (matching image_f8997d27.png)
            var box = new Rectangle(12, 54, 152, 172);
            using (var brBg = new SolidBrush(Color.FromArgb(242, 245, 248, 252)))
            using (var brHeader = new SolidBrush(Color.FromArgb(255, 215, 222, 232)))
            using (var penBorder = new Pen(Color.FromArgb(160, 100, 116, 139), 1.2f))
            using (var fntHeader = new Font("Segoe UI Semibold", 8.0f, FontStyle.Bold))
            using (var fntRow = new Font("Segoe UI", 8.2f, FontStyle.Bold))
            using (var fntTopHud = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            {
                // Top compact status bar
                string loadCase = _cmbLoadCase?.SelectedItem as string ?? "L3: OPE = W + P1 + T1";
                g.DrawString($"CAESAR II 3D Stress Plot — {loadCase} | Max Code Stress: {F1(_result.MaxCodeUtilizationPct)}% ({(_result.IsOverallPass ? "PASS" : "OVERSTRESS")})",
                    fntTopHud, new SolidBrush(Color.FromArgb(30, 41, 59)), 14, 12);

                // Floating CAESAR II Legend Window
                g.FillRectangle(brBg, box);
                g.FillRectangle(brHeader, box.X, box.Y, box.Width, 22);
                g.DrawRectangle(penBorder, box);
                g.DrawLine(penBorder, box.X, box.Y + 22, box.Right, box.Y + 22);

                using (var brTitle = new SolidBrush(Color.FromArgb(51, 65, 85)))
                {
                    g.DrawString("Code Stress by Percent (%)", fntHeader, brTitle, box.X + 6, box.Y + 3);
                }

                var levels = new (string label, Color col)[]
                {
                    ("• > 100%", Color.FromArgb(220, 28, 28)),
                    ("• > 75%",  Color.FromArgb(153, 27, 27)),
                    ("• > 60%",  Color.FromArgb(21, 128, 61)),
                    ("• > 45%",  Color.FromArgb(134, 215, 160)),
                    ("• > 30%",  Color.FromArgb(28, 72, 210)),
                    ("• > 15%",  Color.FromArgb(125, 160, 200)),
                    ("• < 15%",  Color.FromArgb(175, 195, 215))
                };

                for (int i = 0; i < levels.Length; i++)
                {
                    int ry = box.Y + 28 + i * 20;
                    using (var brTxt = new SolidBrush(levels[i].col))
                    {
                        g.DrawString(levels[i].label, fntRow, brTxt, box.X + 26, ry);
                    }
                }

                g.DrawString("LMB: Orbit 3D | RMB: Pan | Scroll: Zoom | Click 'کلیک روی لوله 3D' to place supports",
                    new Font("Segoe UI", 7.8f, FontStyle.Regular), new SolidBrush(Color.FromArgb(100, 116, 139)), 195, rect.Height - 20);
            }
        }

        private void Paint2DStressPlan(object sender, PaintEventArgs e)
        {
            try
            {
                Render2DStressToGraphics(e.Graphics, _canvas2D.ClientRectangle);
            }
            catch
            {
                // Prevent any GDI+ transient paint state from crashing the Revit host process
            }
        }

        private void Render2DStressToGraphics(Graphics g, Rectangle rect)
        {
            if (rect.Width < 40 || rect.Height < 40) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(248, 250, 252));

            var border = new Rectangle(14, 14, Math.Max(10, rect.Width - 28), Math.Max(10, rect.Height - 28));
            using (var pBorder = new Pen(Color.FromArgb(30, 41, 59), 2f))
                g.DrawRectangle(pBorder, border);

            var nodes = _result?.Nodes;
            if (nodes == null || nodes.Count == 0) return;

            double minX = nodes.Min(n => Math.Min(n.StartX_m, n.X_m)), maxX = nodes.Max(n => Math.Max(n.StartX_m, n.X_m));
            double minY = nodes.Min(n => Math.Min(n.StartY_m, n.Y_m)), maxY = nodes.Max(n => Math.Max(n.StartY_m, n.Y_m));
            double spanX = Math.Max(1.0, maxX - minX);
            double spanY = Math.Max(1.0, maxY - minY);

            var plotArea = new Rectangle(border.Left + 60, border.Top + 65, Math.Max(20, border.Width - 120), Math.Max(20, border.Height - 130));
            double scale = Math.Max(2.0, Math.Min(plotArea.Width / spanX, plotArea.Height / spanY) * 0.80);

            PointF Map2D(double x, double y)
            {
                double rawX = plotArea.Left + (plotArea.Width - spanX * scale) * 0.5 + (x - minX) * scale;
                double rawY = plotArea.Bottom - (plotArea.Height - spanY * scale) * 0.5 - (y - minY) * scale;
                float px = (float)Math.Max(-12000.0, Math.Min(12000.0, rawX));
                float py = (float)Math.Max(-12000.0, Math.Min(12000.0, rawY));
                return new PointF(px, py);
            }

            double valMin = nodes.Min(GetNodeFieldValue);
            double valMax = Math.Max(valMin + 1e-3, nodes.Max(GetNodeFieldValue));
            double maxDispMm = Math.Max(1.0, _result.MaxDisplacementMm);
            double mag = Math.Min((_trkDeformScale?.Value ?? 25) * 0.001, Math.Max(spanX, spanY) * 0.12 / maxDispMm);

            using (var pUndef = new Pen(Color.FromArgb(148, 163, 184), 1.8f) { DashStyle = DashStyle.Dash })
            {
                foreach (var n in nodes)
                {
                    PointF u1 = Map2D(n.StartX_m, n.StartY_m);
                    PointF u2 = Map2D(n.X_m, n.Y_m);
                    if (IsSafePoint(u1) && IsSafePoint(u2) && Math.Abs(u1.X - u2.X) + Math.Abs(u1.Y - u2.Y) > 1.0f)
                        g.DrawLine(pUndef, u1, u2);
                }
            }

            foreach (var n in nodes)
            {
                PointF p1 = Map2D(n.StartX_m + n.StartDX_mm * mag, n.StartY_m + n.StartDY_mm * mag);
                PointF p2 = Map2D(n.X_m + n.DX_mm * mag, n.Y_m + n.DY_mm * mag);
                if (IsSafePoint(p1) && IsSafePoint(p2) && Math.Abs(p1.X - p2.X) + Math.Abs(p1.Y - p2.Y) > 1.0f)
                {
                    double t = (GetNodeFieldValue(n) - valMin) / (valMax - valMin);
                    float w = (float)Math.Max(3.0, Math.Min(9.0, Math.Sqrt(Math.Max(6.0, n.NominalDiameterMm)) * 0.55));
                    using (var pen = new Pen(AnsysContourColor(t), w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(pen, p1, p2);
                    }
                }
            }

            int selectedNodeId = GetSelectedNodeId();
            var placed2D = new List<RectangleF>();
            using (var fnt = new Font("Segoe UI Semibold", 7.8f, FontStyle.Bold))
            {
                foreach (var n in nodes
                    .OrderByDescending(x => x.NodeId == selectedNodeId ? 1000 : 0)
                    .ThenByDescending(x => x.NodeId == _result.CriticalNodeId ? 500 : 0)
                    .ThenByDescending(x => x.Support != PipeSupportType.None ? 200 : 0))
                {
                    PointF p = Map2D(n.X_m + n.DX_mm * mag, n.Y_m + n.DY_mm * mag);
                    if (!IsSafePoint(p)) continue;

                    g.FillEllipse(Brushes.Black, p.X - 3.5f, p.Y - 3.5f, 7f, 7f);

                    string lbl = $"N{n.NodeId} [{n.Support}] σ={F1(n.VonMisesStressMPa)}MPa";
                    SizeF sz = g.MeasureString(lbl, fnt);
                    var box = new RectangleF(p.X + 6, p.Y - 14, sz.Width + 4, sz.Height + 2);
                    if (!placed2D.Any(r => r.IntersectsWith(RectangleF.Inflate(box, 4, 2))) || n.NodeId == selectedNodeId)
                    {
                        placed2D.Add(box);
                        g.DrawString(lbl, fnt, Brushes.DarkSlateGray, box.X, box.Y);
                    }
                }
            }

            using (var fntHdr = new Font("Segoe UI", 10f, FontStyle.Bold))
            using (var fntSub = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            {
                g.DrawString($"2D PIPING STRESS & FLEXIBILITY PLAN SHEET — LINE: {_input.LineName}", fntHdr, Brushes.Black, border.Left + 16, border.Top + 14);
                g.DrawString($"Material: {_input.MaterialCode} | Design: {F1(_input.OperatingTempC)}°C @ {F1(_input.DesignPressureBar)} bar | Max Ratio: {F1(_result.MaxCodeUtilizationPct)}% ({(_result.IsOverallPass ? "PASS" : "FAIL")})",
                    fntSub, Brushes.DimGray, border.Left + 16, border.Top + 34);
            }
        }

        private string RenderPanelToBase64Png(Action<Graphics, Rectangle> drawAction, int width, int height)
        {
            using (var bmp = new Bitmap(width, height))
            using (var g = Graphics.FromImage(bmp))
            using (var ms = new MemoryStream())
            {
                drawAction(g, new Rectangle(0, 0, width, height));
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        private void ExportReport()
        {
            try
            {
                using (var sfd = new SaveFileDialog
                {
                    Title = "Export ASME B31.3 Piping Stress & Flexibility Engineering Report",
                    Filter = "HTML Engineering Report (*.html)|*.html",
                    FileName = $"PipingStress_{_input.LineName}_ASME_B31_3.html"
                })
                {
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;

                    _input.PreparedBy = _txtPreparedBy.Text.Trim();
                    _input.CheckedBy = _txtCheckedBy.Text.Trim();
                    _input.ApprovedBy = _txtApprovedBy.Text.Trim();

                    int modeIdx = _cmbReportViewMode?.SelectedIndex ?? 0;
                    string viewMode = modeIdx == 1 ? "3D" : modeIdx == 2 ? "2D" : "BOTH";

                    string img3D = (viewMode == "3D" || viewMode == "BOTH")
                        ? RenderPanelToBase64Png(Render3DStressToGraphics, 1100, 620)
                        : null;
                    string img2D = (viewMode == "2D" || viewMode == "BOTH")
                        ? RenderPanelToBase64Png(Render2DStressToGraphics, 1100, 560)
                        : null;

                    string html = PipingStressCalculator.ExportHtmlReport(_input, _result, img3D, img2D, viewMode);
                    File.WriteAllText(sfd.FileName, html);
                    Process.Start(new ProcessStartInfo(sfd.FileName) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Error exporting report: " + ex.Message, "Piping Stress Analyzer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void HighlightInRevit()
        {
            try
            {
                if (_uiDoc == null) return;
                string lineName = _cmbIsoLine.SelectedItem as string;
                var line = _isoLines.FirstOrDefault(l => l.Reference == lineName);
                if (line == null) return;

                var ids = line.Items
                    .Where(it => it.ElementId > 0)
                    .Select(it => new Autodesk.Revit.DB.ElementId((long)it.ElementId))
                    .ToList();
                if (ids.Count > 0)
                {
                    _uiDoc.Selection.SetElementIds(ids);
                    MessageBox.Show(this, $"Selected {ids.Count} element(s) of line '{lineName}' in Autodesk Revit.", "Piping Stress Analyzer");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Piping Stress Analyzer");
            }
        }

        private static Panel LabeledControl(string label, Control ctrl, int width)
        {
            var p = new Panel { Width = width, Height = 44, Margin = new Padding(3, 0, 3, 0) };
            var lbl = new Label
            {
                Text = label,
                AutoSize = true,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI Semibold", 7.8f, FontStyle.Bold),
                Location = new Point(0, 0)
            };
            ctrl.Location = new Point(0, 17);
            p.Controls.Add(lbl);
            p.Controls.Add(ctrl);
            return p;
        }

        private static Label InlineLabel(string text) => new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = Color.FromArgb(203, 213, 225),
            Padding = new Padding(6, 6, 2, 0)
        };

        private static NumericUpDown MakeNumeric(decimal min, decimal max, decimal val, int decimals, string suffix)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Value = val,
                Width = 85,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White
            };
        }

        private static decimal ClampDec(double val, NumericUpDown num)
        {
            decimal d = (decimal)val;
            if (d < num.Minimum) return num.Minimum;
            if (d > num.Maximum) return num.Maximum;
            return d;
        }

        private static Button MakeButton(string text, Color bg, EventHandler onClick)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Padding = new Padding(8, 2, 8, 2),
                Margin = new Padding(4, 2, 4, 2),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += onClick;
            return b;
        }

        private static DataGridView CreateStyledGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                BackgroundColor = Color.FromArgb(15, 23, 42),
                BorderStyle = BorderStyle.None,
                GridColor = Color.FromArgb(51, 65, 85),
                EnableHeadersVisualStyles = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                RowTemplate = { Height = 26 }
            };
            g.ColumnHeadersHeight = 30;
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Segoe UI Semibold", 8.2f, FontStyle.Bold)
            };
            g.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(241, 245, 249),
                SelectionBackColor = Color.FromArgb(30, 58, 138),
                SelectionForeColor = Color.White
            };
            g.DataError += (s, e) => { e.ThrowException = false; };
            return g;
        }

        private static Control WrapGridWithTitle(string title, DataGridView grid)
        {
            var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4) };
            var lbl = new Label
            {
                Text = title,
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(56, 189, 248)
            };
            p.Controls.Add(grid);
            p.Controls.Add(lbl);
            return p;
        }
    }
}
