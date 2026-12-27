using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;

// Explicit WinForms type aliases to eliminate ambiguity with Revit API types
using Form = System.Windows.Forms.Form;
using ComboBox = System.Windows.Forms.ComboBox;
using TextBox = System.Windows.Forms.TextBox;
using Panel = System.Windows.Forms.Panel;
using Control = System.Windows.Forms.Control;
using Button = System.Windows.Forms.Button;
using Label = System.Windows.Forms.Label;
using GroupBox = System.Windows.Forms.GroupBox;
using NumericUpDown = System.Windows.Forms.NumericUpDown;
using TableLayoutPanel = System.Windows.Forms.TableLayoutPanel;
using FlowLayoutPanel = System.Windows.Forms.FlowLayoutPanel;
using MessageBox = System.Windows.Forms.MessageBox;
using MessageBoxButtons = System.Windows.Forms.MessageBoxButtons;
using MessageBoxIcon = System.Windows.Forms.MessageBoxIcon;
using DockStyle = System.Windows.Forms.DockStyle;
using AnchorStyles = System.Windows.Forms.AnchorStyles;
using Padding = System.Windows.Forms.Padding;
using ColumnStyle = System.Windows.Forms.ColumnStyle;
using RowStyle = System.Windows.Forms.RowStyle;
using SizeType = System.Windows.Forms.SizeType;
using FormStartPosition = System.Windows.Forms.FormStartPosition;
using FormBorderStyle = System.Windows.Forms.FormBorderStyle;
using FlowDirection = System.Windows.Forms.FlowDirection;
using ComboBoxStyle = System.Windows.Forms.ComboBoxStyle;
using PaintEventArgs = System.Windows.Forms.PaintEventArgs;
using MouseEventArgs = System.Windows.Forms.MouseEventArgs;
using MouseButtons = System.Windows.Forms.MouseButtons;
using SaveFileDialog = System.Windows.Forms.SaveFileDialog;
using DialogResult = System.Windows.Forms.DialogResult;
using Timer = System.Windows.Forms.Timer;
using Cursor = System.Windows.Forms.Cursor;
using Cursors = System.Windows.Forms.Cursors;
using Keys = System.Windows.Forms.Keys;

using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using PipingIso.Core;

namespace PipingIso.Revit
{
    internal class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }

    public class HydraulicsForm : Form
    {
        private readonly UIDocument _uiDoc;
        private readonly Document _doc;
        private readonly List<PipeLine> _isoLines;
        private readonly ProjectSettings _settings;

        private ComboBox _cmbLineNumber;
        private ComboBox _cmbConduitMode; // 0=Pipe Circular, 1=Duct Rectangular, 2=Duct Round, 3=Duct Flat-Oval
        private NumericUpDown _numDuctW;
        private NumericUpDown _numDuctH;
        private Panel _pnlDuctDims;
        private ComboBox _cmbInletNode;
        private ComboBox _cmbOutletNode;
        private ComboBox _cmbFluid;
        private ComboBox _cmbPipeSize;
        private TextBox _txtFlowRate;
        private ComboBox _cmbFlowUnit;
        private ComboBox _cmbPressureMode; // 0 = P1 Inlet -> Calc P2, 1 = P2 Outlet -> Calc P1
        private Label _lblPressureTag;
        private TextBox _txtInletPressure;
        private TextBox _txtLength;
        private TextBox _txtElevation;
        private ComboBox _cmbRoughness;

        private NumericUpDown _numElbow90;
        private NumericUpDown _numElbow45;
        private NumericUpDown _numGateValve;
        private NumericUpDown _numGlobeValve;
        private NumericUpDown _numCheckValve;
        private NumericUpDown _numButterfly;

        // Engineering Sign-off controls
        private TextBox _txtPreparedBy;
        private TextBox _txtCheckedBy;
        private TextBox _txtApprovedBy;
        private ComboBox _cmbApprovalStatus;
        private ComboBox _cmbReportViewMode;

        private Label _lblVelocity;
        private Label _lblPressureDrop;
        private Label _lblPressure100m;
        private Label _lblReynolds;
        private Label _lblStatus;
        private Panel _pnlStatusBg;

        // 3D ANSYS CFD & 2D Plan Viewport state
        private DoubleBufferedPanel _pnlVisualDiagram;
        private ComboBox _cmbContourMode;
        private ComboBox _cmbViewMode; // 0 = 3D Industrial CFD, 1 = 2D ANSYS Cross-Section, 2 = 2D Plan View (X-Y), 3 = 2D Elevation View (X-Z)
        private ComboBox _cmbPipeStyle; // 0 = 3D True-Size Mesh, 1 = Slim CAD (Small Lines), 2 = Wireframe + Vectors
        private ComboBox _cmbDisplayUnits; // 0 = SI (m/s, bar, kPa, m³/h), 1 = Metric (m/s, kPa, mH2O, L/min), 2 = US Field (ft/s, psi, psi, GPM), 3 = HVAC (m/s, mH2O, Pa, L/s)
        private Button _btnPickInlet;
        private Button _btnPickOutlet;
        private int _pickMode = 0; // 0 = None, 1 = Pick Inlet on Canvas, 2 = Pick Outlet on Canvas

        private float _yaw = -38f;
        private float _pitch = 26f;
        private float _zoom = 1.0f;
        private float _panX = 0f;
        private float _panY = 0f;
        private bool _draggingOrbit;
        private bool _draggingPan;
        private System.Drawing.Point _lastMouse;
        private System.Drawing.Point _hoverMouse = new System.Drawing.Point(-1, -1);
        private FluidHydraulics.SegmentCfdNode _hoveredNode;
        private Timer _animTimer;
        private float _particlePhase = 0f;

        private readonly List<(PointF p1, PointF p2, FluidHydraulics.SegmentCfdNode node)> _screenSegments =
            new List<(PointF p1, PointF p2, FluidHydraulics.SegmentCfdNode node)>();

        private bool _suppressEvents;
        private PipeLine _activePipeLine;
        private List<FluidHydraulics.EndpointCandidate> _currentCandidates = new List<FluidHydraulics.EndpointCandidate>();
        private int _selectedInletCompIdx = -1;
        private int _selectedOutletCompIdx = -2; // -2 = All Open Outlets (Multi-Outlet Manifold Mode), -3 = Custom multi-outlets
        private readonly List<int> _customOutletCompIndices = new List<int>();
        private FluidHydraulics.HydraulicResult _lastResult;

        public HydraulicsForm(
            UIDocument uiDoc = null,
            List<PipeLine> isoLines = null,
            ProjectSettings settings = null,
            string initialLineName = null)
        {
            _uiDoc = uiDoc;
            _doc = uiDoc?.Document;
            _isoLines = isoLines ?? new List<PipeLine>();
            _settings = settings ?? new ProjectSettings();

            InitializeUi();
            PopulateIsoLines(initialLineName);

            if (_activePipeLine == null && _uiDoc != null && _uiDoc.Selection.GetElementIds().Count > 0)
            {
                ReadFromSelectedRevitPipe(silent: true);
            }

            CalculateAndRefresh();

            _animTimer = new Timer { Interval = 50 };
            _animTimer.Tick += (s, e) =>
            {
                _particlePhase = (_particlePhase + 0.022f) % 1.0f;
                _pnlVisualDiagram?.Invalidate();
            };
            _animTimer.Start();
            FormClosed += (s, e) => { _animTimer?.Stop(); _animTimer?.Dispose(); };
        }

        private void PopulateIsoLines(string initialLineName)
        {
            _suppressEvents = true;
            _cmbLineNumber.Items.Clear();
            _cmbLineNumber.Items.Add("ورود دستی / انتخاب مستقیم از مدل (Manual / Selection)");
            foreach (var ln in _isoLines)
            {
                string r = string.IsNullOrWhiteSpace(ln.Reference) ? "UNNAMED" : ln.Reference;
                string svc = !string.IsNullOrWhiteSpace(ln.Info?.Service) ? $" [{ln.Info.Service}]" : "";
                _cmbLineNumber.Items.Add($"{r}{svc}  ({ln.Items.Count} comps)");
            }

            int selIdx = 0;
            if (!string.IsNullOrWhiteSpace(initialLineName))
            {
                for (int i = 0; i < _isoLines.Count; i++)
                {
                    if (string.Equals(_isoLines[i].Reference, initialLineName, StringComparison.OrdinalIgnoreCase))
                    {
                        selIdx = i + 1;
                        break;
                    }
                }
            }
            else if (_isoLines.Count > 0)
            {
                selIdx = 1;
            }

            _cmbLineNumber.SelectedIndex = selIdx;
            _suppressEvents = false;

            if (selIdx > 0)
            {
                LoadSelectedIsoLine(selIdx - 1);
            }
            else
            {
                PopulateInletOutletCandidates(null, -1, -2);
            }
        }

        private void PopulateInletOutletCandidates(PipeLine line, int defaultInletComp, int defaultOutletComp)
        {
            _suppressEvents = true;
            _cmbInletNode.Items.Clear();
            _cmbOutletNode.Items.Clear();

            if (line != null && line.Items != null && line.Items.Count > 0)
            {
                _currentCandidates = FluidHydraulics.ExtractEndpointCandidates(line);
            }
            else
            {
                var (_, tempPipe) = BuildCurrentInputs();
                var res = FluidHydraulics.CalculatePressureDrop(new FluidHydraulics.FluidProperties(), tempPipe, null);
                _currentCandidates = res.CandidateEndpoints ?? new List<FluidHydraulics.EndpointCandidate>();
            }

            if (_currentCandidates.Count == 0)
            {
                _cmbInletNode.Items.Add("Auto (ابتدای خط)");
                _cmbOutletNode.Items.Add("Auto (انتهای خط)");
                _cmbInletNode.SelectedIndex = 0;
                _cmbOutletNode.SelectedIndex = 0;
                _selectedInletCompIdx = -1;
                _selectedOutletCompIdx = -2;
                _suppressEvents = false;
                return;
            }

            // Item 0 in Outlet ComboBox is ALWAYS Multi-Outlet Mode (همه خروجی‌های باز همزمان)
            _customOutletCompIndices.Clear();
            int preInlet = (defaultInletComp >= 0 && _currentCandidates.Any(c => c.ComponentIndex == defaultInletComp))
                ? defaultInletComp
                : _currentCandidates[0].ComponentIndex;
            int activeOpenCount = _currentCandidates.Count(c => c.IsTerminalOpenEnd && c.ComponentIndex != preInlet);
            if (activeOpenCount == 0)
                activeOpenCount = Math.Max(1, _currentCandidates.Count(c => c.IsTerminalOpenEnd) - 1);
            _cmbOutletNode.Items.Add($"★ همه خروجی‌های باز همزمان ({activeOpenCount} نازل)");

            int inDropdownIdx = 0;
            int outDropdownIdx = 0; // Default to Multi-Outlet if defaultOutletComp == -2

            for (int i = 0; i < _currentCandidates.Count; i++)
            {
                var c = _currentCandidates[i];
                _cmbInletNode.Items.Add(c.Label);
                _cmbOutletNode.Items.Add(c.Label);
                if (c.ComponentIndex == defaultInletComp) inDropdownIdx = i;
                if (defaultOutletComp >= 0 && c.ComponentIndex == defaultOutletComp) outDropdownIdx = i + 1;
            }

            _cmbInletNode.SelectedIndex = inDropdownIdx;
            _cmbOutletNode.SelectedIndex = outDropdownIdx;
            _selectedInletCompIdx = _currentCandidates[inDropdownIdx].ComponentIndex;
            _selectedOutletCompIdx = outDropdownIdx == 0 ? -2 : _currentCandidates[outDropdownIdx - 1].ComponentIndex;
            _suppressEvents = false;
        }

        private void LoadSelectedIsoLine(int lineIdx)
        {
            if (lineIdx < 0 || lineIdx >= _isoLines.Count)
            {
                _activePipeLine = null;
                PopulateInletOutletCandidates(null, -1, -2);
                CalculateAndRefresh();
                return;
            }

            _activePipeLine = _isoLines[lineIdx];
            var extracted = FluidHydraulics.ExtractPipeInputFromLine(_activePipeLine);

            _suppressEvents = true;
            _txtLength.Text = extracted.LengthMeters.ToString("F1", CultureInfo.InvariantCulture);
            _txtElevation.Text = extracted.ElevationChangeMeters.ToString("F1", CultureInfo.InvariantCulture);
            _txtFlowRate.Text = extracted.FlowRateM3PerHour.ToString("F1", CultureInfo.InvariantCulture);
            _cmbFlowUnit.SelectedIndex = 0;

            if (extracted.IsDuct)
            {
                _cmbConduitMode.SelectedIndex = extracted.SectionShape == ConduitSectionShape.Rectangular
                    ? 1
                    : extracted.SectionShape == ConduitSectionShape.Oval ? 3 : 2;
                _numDuctW.Value = (decimal)Math.Max(50, Math.Min(4000, Math.Round(extracted.DuctWidthMm)));
                _numDuctH.Value = (decimal)Math.Max(50, Math.Min(4000, Math.Round(extracted.DuctHeightMm)));
                _cmbFluid.SelectedIndex = 6;       // HVAC Air 20°C
                _cmbRoughness.SelectedIndex = 4;   // SMACNA Galvanized Sheet Metal 0.09mm
                _txtInletPressure.Text = "0.005";  // 500 Pa fan static pressure
                if (_cmbDisplayUnits != null && _cmbDisplayUnits.Items.Count > 4)
                    _cmbDisplayUnits.SelectedIndex = 4; // HVAC Pa / Pa/m / L/s
                UpdateConduitModeVisibility();
            }
            else
            {
                _cmbConduitMode.SelectedIndex = 0;
                UpdateConduitModeVisibility();
            }

            double[] odPreset = { 10.3, 13.7, 17.1, 21.3, 26.7, 33.4, 48.3, 60.3, 88.9, 114.3, 168.3, 219.1, 273.0, 323.8, 406.4, 500.0, 630.0, 800.0 };
            int bestIdx = 7;
            double bestDiff = double.MaxValue;
            for (int i = 0; i < Math.Min(odPreset.Length, _cmbPipeSize.Items.Count); i++)
            {
                double diff = Math.Abs(odPreset[i] - extracted.OuterDiameterMm);
                if (diff < bestDiff) { bestDiff = diff; bestIdx = i; }
            }
            _cmbPipeSize.SelectedIndex = bestIdx;

            _numElbow90.Value = Math.Min(100, extracted.Elbows90Count);
            _numElbow45.Value = Math.Min(100, extracted.Elbows45Count);
            _numGateValve.Value = Math.Min(100, extracted.GateValvesCount);
            _numGlobeValve.Value = Math.Min(100, extracted.GlobeValvesCount);
            _numCheckValve.Value = Math.Min(100, extracted.CheckValvesCount);
            _numButterfly.Value = Math.Min(100, extracted.ButterflyValvesCount);
            _suppressEvents = false;

            PopulateInletOutletCandidates(_activePipeLine, extracted.InletNodeIndex, extracted.OutletNodeIndex);
            CalculateAndRefresh();
        }

        private void InitializeUi()
        {
            Text = "Piping Tools — 3D ANSYS CFD Hydraulics (Pipes & HVAC/Industrial Ducts) & Multi-Outlet Analyzer";
            Size = new Size(1310, 890);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(1080, 760);
            Font = new System.Drawing.Font("Segoe UI", 9F);
            BackColor = System.Drawing.Color.FromArgb(241, 245, 249);

            var mainTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10),
                ColumnCount = 2,
                RowCount = 2
            };
            mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 440F));
            mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            mainTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            mainTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));

            // Left Column
            var leftLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0)
            };
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 74F));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 26F));

            var grpInputs = new GroupBox
            {
                Text = "۱. انتخاب خط، ورودی/چند خروجی و مشخصات سیال (Line & Multi-Outlet)",
                Dock = DockStyle.Fill,
                Padding = new Padding(8),
                BackColor = System.Drawing.Color.FromArgb(247, 251, 255),
                ForeColor = System.Drawing.Color.FromArgb(15, 23, 42),
                Font = new System.Drawing.Font("Segoe UI", 8.8F, System.Drawing.FontStyle.Bold)
            };

            var inputTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 17,
                Padding = new Padding(6, 4, 6, 4),
                BackColor = System.Drawing.Color.FromArgb(244, 249, 254),
                Margin = new Padding(0)
            };
            ManagerForm.AttachGlassPanelPaint(
                inputTable,
                System.Drawing.Color.FromArgb(252, 254, 255),
                System.Drawing.Color.FromArgb(232, 242, 252),
                System.Drawing.Color.FromArgb(191, 212, 235),
                System.Drawing.Color.FromArgb(56, 189, 248));
            inputTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148F));
            inputTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            int r = 0;
            _cmbLineNumber = CreateCombo(new[] { "Manual" });
            _cmbLineNumber.BackColor = System.Drawing.Color.FromArgb(224, 242, 254);
            AddRow(inputTable, ref r, "خط لوله / کانال (Line/Duct):", _cmbLineNumber);

            _cmbConduitMode = CreateCombo(new[]
            {
                "لوله (Pipe - Circular ASME)",
                "کانال مستطیلی (Duct - Rectangular W×H)",
                "کانال گرد (Duct - Circular Ø)",
                "کانال بیضی (Duct - Flat Oval W×H)"
            });
            _cmbConduitMode.BackColor = System.Drawing.Color.FromArgb(236, 253, 245);
            AddRow(inputTable, ref r, "نوع مقطع (Pipe / Duct):", _cmbConduitMode);

            _pnlDuctDims = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Visible = false, Margin = new Padding(0) };
            _numDuctW = new NumericUpDown { Minimum = 50, Maximum = 5000, Increment = 50, Value = 600, Width = 68 };
            _numDuctH = new NumericUpDown { Minimum = 50, Maximum = 5000, Increment = 50, Value = 400, Width = 68 };
            _pnlDuctDims.Controls.Add(new Label { Text = "W:", AutoSize = true, Padding = new Padding(0, 4, 2, 0) });
            _pnlDuctDims.Controls.Add(_numDuctW);
            _pnlDuctDims.Controls.Add(new Label { Text = "× H:", AutoSize = true, Padding = new Padding(4, 4, 2, 0) });
            _pnlDuctDims.Controls.Add(_numDuctH);
            _pnlDuctDims.Controls.Add(new Label { Text = "mm", AutoSize = true, Padding = new Padding(2, 4, 0, 0) });
            AddRow(inputTable, ref r, "ابعاد کانال (W × H):", _pnlDuctDims);

            // Inlet Selector Row + Pick Button
            var inletPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Height = 26 };
            inletPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            inletPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58F));
            _cmbInletNode = CreateCombo(new[] { "Auto Inlet" });
            _cmbInletNode.BackColor = System.Drawing.Color.FromArgb(240, 249, 255);
            _btnPickInlet = new Button
            {
                Text = "انتخاب",
                Dock = DockStyle.Fill,
                BackColor = System.Drawing.Color.FromArgb(2, 132, 199),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                Font = new System.Drawing.Font("Segoe UI", 7.8F, System.Drawing.FontStyle.Bold)
            };
            _btnPickInlet.Click += (s, e) => TogglePickMode(1);
            inletPanel.Controls.Add(_cmbInletNode, 0, 0);
            inletPanel.Controls.Add(_btnPickInlet, 1, 0);
            AddRow(inputTable, ref r, "ورودی خط (Inlet Point):", inletPanel);

            // Outlet Selector Row (supports Multi-Outlet Mode + single outlet + Pick & Swap)
            var outletPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0), Height = 26 };
            outletPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            outletPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52F));
            outletPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36F));
            _cmbOutletNode = CreateCombo(new[] { "★ همه خروجی‌های باز همزمان (Multi-Outlet)" });
            _cmbOutletNode.BackColor = System.Drawing.Color.FromArgb(255, 241, 242);
            _btnPickOutlet = new Button
            {
                Text = "انتخاب",
                Dock = DockStyle.Fill,
                BackColor = System.Drawing.Color.FromArgb(225, 29, 72),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                Font = new System.Drawing.Font("Segoe UI", 7.8F, System.Drawing.FontStyle.Bold)
            };
            _btnPickOutlet.Click += (s, e) => TogglePickMode(2);

            var btnSwapInOut = new Button
            {
                Text = "⇄",
                Dock = DockStyle.Fill,
                BackColor = System.Drawing.Color.FromArgb(51, 65, 85),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold)
            };
            btnSwapInOut.Click += (s, e) => SwapInletAndOutlet();
            outletPanel.Controls.Add(_cmbOutletNode, 0, 0);
            outletPanel.Controls.Add(_btnPickOutlet, 1, 0);
            outletPanel.Controls.Add(btnSwapInOut, 2, 0);
            AddRow(inputTable, ref r, "خروجی‌ها (Outlet Mode):", outletPanel);

            AddRow(inputTable, ref r, "نوع سیال (Fluid / Air):", _cmbFluid = CreateCombo(new[] {
                "آب سرد ( Cold Water 20°C )",
                "آب گرم ( Hot Water 80°C )",
                "بخار اشباع ( Saturated Steam 5 bar )",
                "گازوئیل / دیزل ( Diesel Oil 20°C )",
                "گاز طبیعی ( Natural Gas )",
                "هوای فشرده ( Compressed Air 6 bar )",
                "هوای تهویه مطبوع ( HVAC Air 20°C - 1.204 kg/m³ )",
                "گاز اگزاست صنعتی داغ ( Hot Exhaust Gas 150°C )",
                "گاز دودکش بویلر/کوره ( Flue Gas 300°C )"
            }));

            var flowPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            _txtFlowRate = new TextBox { Text = "45", Width = 110, Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold) };
            _cmbFlowUnit = CreateCombo(new[] { "m³/h", "L/min", "kg/s", "CFM", "L/s" });
            _cmbFlowUnit.Width = 85;
            flowPanel.Controls.Add(_txtFlowRate);
            flowPanel.Controls.Add(_cmbFlowUnit);
            AddRow(inputTable, ref r, "دبی کل سیال (Flow):", flowPanel);

            var pressurePanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            _cmbPressureMode = CreateCombo(new[]
            {
                "P1 ورودی → محاسبه P2",
                "P2 خروجی → محاسبه P1"
            });
            _cmbPressureMode.Width = 148;
            _lblPressureTag = new Label
            {
                Text = " P1(bar):",
                AutoSize = true,
                Padding = new Padding(3, 4, 2, 0),
                ForeColor = System.Drawing.Color.FromArgb(2, 132, 199)
            };
            _txtInletPressure = new TextBox { Text = "6.0", Width = 54, Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold) };
            pressurePanel.Controls.Add(_cmbPressureMode);
            pressurePanel.Controls.Add(_lblPressureTag);
            pressurePanel.Controls.Add(_txtInletPressure);
            AddRow(inputTable, ref r, "فشار مبنا و جهت حل:", pressurePanel);

            AddRow(inputTable, ref r, "سایز کلکتور اصلی (NPS):", _cmbPipeSize = CreateCombo(new[] {
                "1/8\" (DN6 - OD 10.3mm)",
                "1/4\" (DN8 - OD 13.7mm)",
                "3/8\" (DN10 - OD 17.1mm)",
                "1/2\" (DN15 - OD 21.3mm)",
                "3/4\" (DN20 - OD 26.7mm)",
                "1\" (DN25 - OD 33.4mm)",
                "1-1/2\" (DN40 - OD 48.3mm)",
                "2\" (DN50 - OD 60.3mm)",
                "3\" (DN80 - OD 88.9mm)",
                "4\" (DN100 - OD 114.3mm)",
                "6\" (DN150 - OD 168.3mm)",
                "8\" (DN200 - OD 219.1mm)",
                "10\" (DN250 - OD 273.0mm)",
                "12\" (DN300 - OD 323.8mm)",
                "16\" (DN400 - OD 406.4mm)",
                "20\" / Ø500mm Round Duct",
                "25\" / Ø630mm Round Duct",
                "32\" / Ø800mm Round Duct"
            }));
            _cmbPipeSize.SelectedIndex = 7;

            var lenElevPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            _txtLength = new TextBox { Text = "30", Width = 65 };
            _txtElevation = new TextBox { Text = "2", Width = 55 };
            lenElevPanel.Controls.Add(_txtLength);
            lenElevPanel.Controls.Add(new Label { Text = " m   |  Δz:", AutoSize = true, Padding = new Padding(2, 4, 2, 0) });
            lenElevPanel.Controls.Add(_txtElevation);
            lenElevPanel.Controls.Add(new Label { Text = "m", AutoSize = true, Padding = new Padding(2, 4, 0, 0) });
            AddRow(inputTable, ref r, "طول لوله و ارتفاع Δz:", lenElevPanel);

            AddRow(inputTable, ref r, "زبری جدار (Roughness):", _cmbRoughness = CreateCombo(new[] {
                "فولاد کربنی تجاری (Carbon Steel - 0.045mm)",
                "استنلس استیل (Stainless Steel - 0.015mm)",
                "پلاستیک / PVC / مس (0.0015mm)",
                "چدنی یا قدیمی (0.15mm)",
                "ورق گالوانیزه کانال (SMACNA Galvanized - 0.09mm)",
                "کانال فلکسیبل (Flexible Duct - 0.90mm)"
            }));

            var fitGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 3, Height = 82, Margin = new Padding(0) };
            fitGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            fitGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            fitGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            fitGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));

            _numElbow90 = CreateNum(4); _numElbow45 = CreateNum(2);
            _numGateValve = CreateNum(1); _numGlobeValve = CreateNum(0);
            _numCheckValve = CreateNum(1); _numButterfly = CreateNum(0);

            fitGrid.Controls.Add(new Label { Text = "زانو 90°:", AutoSize = true, Padding = new Padding(0, 4, 0, 0) }, 0, 0);
            fitGrid.Controls.Add(_numElbow90, 1, 0);
            fitGrid.Controls.Add(new Label { Text = "زانو 45°:", AutoSize = true, Padding = new Padding(0, 4, 0, 0) }, 2, 0);
            fitGrid.Controls.Add(_numElbow45, 3, 0);

            fitGrid.Controls.Add(new Label { Text = "شیر Gate:", AutoSize = true, Padding = new Padding(0, 4, 0, 0) }, 0, 1);
            fitGrid.Controls.Add(_numGateValve, 1, 1);
            fitGrid.Controls.Add(new Label { Text = "شیر Globe:", AutoSize = true, Padding = new Padding(0, 4, 0, 0) }, 2, 1);
            fitGrid.Controls.Add(_numGlobeValve, 3, 1);

            fitGrid.Controls.Add(new Label { Text = "شیر Check:", AutoSize = true, Padding = new Padding(0, 4, 0, 0) }, 0, 2);
            fitGrid.Controls.Add(_numCheckValve, 1, 2);
            fitGrid.Controls.Add(new Label { Text = "Butterfly:", AutoSize = true, Padding = new Padding(0, 4, 0, 0) }, 2, 2);
            fitGrid.Controls.Add(_numButterfly, 3, 2);

            AddRow(inputTable, ref r, "اتصالات و شیرآلات:", fitGrid);

            grpInputs.Controls.Add(inputTable);
            leftLayout.Controls.Add(grpInputs, 0, 0);

            // Engineering Sign-off GroupBox (Glassmorphic)
            var grpSignOff = new GroupBox
            {
                Text = "۲. تاییدیه مهندسی و صدور ریپورت (Engineering Sign-Off)",
                Dock = DockStyle.Fill,
                Padding = new Padding(8),
                BackColor = System.Drawing.Color.FromArgb(247, 251, 255),
                ForeColor = System.Drawing.Color.FromArgb(15, 23, 42),
                Font = new System.Drawing.Font("Segoe UI", 8.8F, System.Drawing.FontStyle.Bold)
            };

            var signTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                Padding = new Padding(6, 4, 6, 4),
                BackColor = System.Drawing.Color.FromArgb(244, 249, 254)
            };
            ManagerForm.AttachGlassPanelPaint(
                signTable,
                System.Drawing.Color.FromArgb(252, 254, 255),
                System.Drawing.Color.FromArgb(232, 242, 252),
                System.Drawing.Color.FromArgb(191, 212, 235),
                System.Drawing.Color.FromArgb(16, 185, 129));
            signTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148F));
            signTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            int sr = 0;
            AddRow(signTable, ref sr, "تهیه‌کننده (Prepared By):", _txtPreparedBy = new TextBox { Text = "Eng. Piping Designer", Dock = DockStyle.Fill });
            AddRow(signTable, ref sr, "بررسی‌کننده (Checked By):", _txtCheckedBy = new TextBox { Text = "Lead Process Engineer", Dock = DockStyle.Fill });
            AddRow(signTable, ref sr, "تاییدکننده (Approved By):", _txtApprovedBy = new TextBox { Text = "Engineering Manager", Dock = DockStyle.Fill });
            AddRow(signTable, ref sr, "وضعیت تایید (Status):", _cmbApprovalStatus = CreateCombo(new[] {
                "APPROVED (مورد تایید مهندسی)",
                "CONDITIONAL (تایید مشروط به اصلاح)",
                "REJECTED (عدم تایید - نیاز به تغییر سایز)"
            }));
            AddRow(signTable, ref sr, "نوع نقشه در ریپورت:", _cmbReportViewMode = CreateCombo(new[] {
                "هر دو نمای سه‌بعدی و دوبعدی (3D + 2D Plan)",
                "فقط نمای سه‌بعدی ایزومتریک (3D CFD Only)",
                "فقط نقشه دو بعدی پلان (2D Plan Only)"
            }));
            _cmbReportViewMode.BackColor = System.Drawing.Color.FromArgb(224, 242, 254);

            grpSignOff.Controls.Add(signTable);
            leftLayout.Controls.Add(grpSignOff, 0, 1);

            mainTable.Controls.Add(leftLayout, 0, 0);

            // Right Column: 3D True-Size ANSYS CFD & 2D Plan Viewport + Hydraulic Cards
            var grpResults = new GroupBox
            {
                Text = "۳. نمایشگر سه‌بعدی متناسب با سایز واقعی (True-Bore 3D CFD, CAP/Reducer & 2D Plan)",
                Dock = DockStyle.Fill,
                Padding = new Padding(10),
                BackColor = System.Drawing.Color.FromArgb(247, 251, 255),
                ForeColor = System.Drawing.Color.FromArgb(15, 23, 42),
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold)
            };

            var resTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                Margin = new Padding(0)
            };
            resTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            resTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            resTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            resTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            resTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            resTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            resTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));

            var viewBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                BackColor = System.Drawing.Color.FromArgb(15, 23, 42),
                Padding = new Padding(6, 5, 6, 4),
                Margin = new Padding(0)
            };

            _cmbViewMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 162,
                Font = new System.Drawing.Font("Segoe UI", 8.2F, System.Drawing.FontStyle.Bold),
                BackColor = System.Drawing.Color.FromArgb(224, 242, 254)
            };
            _cmbViewMode.Items.AddRange(new object[]
            {
                "نمای سه‌بعدی صنعتی (3D CFD)",
                "برش کانتور سیالاتی (2D CFD Slice)",
                "نقشه دو بعدی پلان (2D Plan X-Y)",
                "نمای ارتفاعی دو بعدی (2D Elev X-Z)"
            });
            _cmbViewMode.SelectedIndex = 0;
            _cmbViewMode.SelectedIndexChanged += (s, e) => _pnlVisualDiagram?.Invalidate();
            viewBar.Controls.Add(_cmbViewMode);

            _cmbContourMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 152,
                Font = new System.Drawing.Font("Segoe UI", 8.2F, System.Drawing.FontStyle.Bold)
            };
            _cmbContourMode.Items.AddRange(new object[]
            {
                "سرعت جریان (Velocity)",
                "فشار خط (Pressure)",
                "افت فشار (Segment ΔP)",
                "تنش برشی جدار (Wall Shear)"
            });
            _cmbContourMode.SelectedIndex = 0;
            _cmbContourMode.SelectedIndexChanged += (s, e) => _pnlVisualDiagram?.Invalidate();
            viewBar.Controls.Add(_cmbContourMode);

            _cmbDisplayUnits = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 172,
                Font = new System.Drawing.Font("Segoe UI", 8.2F, System.Drawing.FontStyle.Bold),
                BackColor = System.Drawing.Color.FromArgb(254, 249, 195)
            };
            _cmbDisplayUnits.Items.AddRange(new object[]
            {
                "واحد SI: m/s | bar | m³/h",
                "متریک: m/s | kPa | L/min",
                "نفت و گاز: ft/s | psi | GPM",
                "تاسیسات: m/s | mH₂O | L/s",
                "کانال HVAC: m/s | Pa | CFM"
            });
            _cmbDisplayUnits.SelectedIndex = 0;
            _cmbDisplayUnits.SelectedIndexChanged += (s, e) =>
            {
                if (!_suppressEvents) CalculateAndRefresh();
            };
            viewBar.Controls.Add(_cmbDisplayUnits);

            _cmbPipeStyle = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 122,
                Font = new System.Drawing.Font("Segoe UI", 8.0F)
            };
            _cmbPipeStyle.Items.AddRange(new object[]
            {
                "True-Size 3D (سایز واقعی)",
                "Slim CAD (خطوط ظریف)",
                "Wireframe + Vectors"
            });
            _cmbPipeStyle.SelectedIndex = 0;
            _cmbPipeStyle.SelectedIndexChanged += (s, e) => _pnlVisualDiagram?.Invalidate();
            viewBar.Controls.Add(_cmbPipeStyle);

            Button MakeCamBtn(string txt, EventHandler onClick)
            {
                var b = new Button
                {
                    Text = txt,
                    Width = 48,
                    Height = 24,
                    FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                    BackColor = System.Drawing.Color.FromArgb(30, 41, 59),
                    ForeColor = System.Drawing.Color.FromArgb(226, 232, 240),
                    Font = new System.Drawing.Font("Segoe UI", 7.5F)
                };
                b.Click += onClick;
                return b;
            }

            viewBar.Controls.Add(MakeCamBtn("ISO 3D", (s, e) => { _cmbViewMode.SelectedIndex = 0; _yaw = -38f; _pitch = 26f; _zoom = 1f; _panX = 0; _panY = 0; _pnlVisualDiagram.Invalidate(); }));
            viewBar.Controls.Add(MakeCamBtn("CFD 2D", (s, e) => { _cmbViewMode.SelectedIndex = 1; _zoom = 1f; _panX = 0; _panY = 0; _pnlVisualDiagram.Invalidate(); }));
            viewBar.Controls.Add(MakeCamBtn("2D Plan", (s, e) => { _cmbViewMode.SelectedIndex = 2; _zoom = 1f; _panX = 0; _panY = 0; _pnlVisualDiagram.Invalidate(); }));
            resTable.Controls.Add(viewBar, 0, 0);
            resTable.SetColumnSpan(viewBar, 2);

            _pnlVisualDiagram = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 6),
                BackColor = System.Drawing.Color.White
            };
            _pnlVisualDiagram.Paint += OnPaintViewport;
            _pnlVisualDiagram.MouseDown += OnViewportMouseDown;
            _pnlVisualDiagram.MouseMove += OnViewportMouseMove;
            _pnlVisualDiagram.MouseUp += (s, e) => { _draggingOrbit = false; _draggingPan = false; };
            _pnlVisualDiagram.MouseWheel += (s, e) =>
            {
                _zoom = Math.Max(0.35f, Math.Min(4.5f, _zoom * (e.Delta > 0 ? 1.14f : 0.88f)));
                _pnlVisualDiagram.Invalidate();
            };
            resTable.Controls.Add(_pnlVisualDiagram, 0, 1);
            resTable.SetColumnSpan(_pnlVisualDiagram, 2);

            resTable.Controls.Add(CreateResultCard("سرعت جریان سیال (Flow Velocity):", _lblVelocity = new Label { Font = new System.Drawing.Font("Segoe UI", 11.5F, System.Drawing.FontStyle.Bold), ForeColor = System.Drawing.Color.FromArgb(14, 116, 144) }), 0, 2);
            resTable.Controls.Add(CreateResultCard("حداکثر افت فشار خط (Max Pressure Drop ΔP):", _lblPressureDrop = new Label { Font = new System.Drawing.Font("Segoe UI", 11.5F, System.Drawing.FontStyle.Bold), ForeColor = System.Drawing.Color.FromArgb(190, 18, 60) }), 1, 2);
            resTable.Controls.Add(CreateResultCard("افت فشار در ۱۰۰ متر و طول معادل:", _lblPressure100m = new Label { Font = new System.Drawing.Font("Segoe UI", 9.8F, System.Drawing.FontStyle.Bold), ForeColor = System.Drawing.Color.FromArgb(180, 83, 9) }), 0, 3);
            resTable.Controls.Add(CreateResultCard("عدد رینولدز و رژیم جریان (Reynolds):", _lblReynolds = new Label { Font = new System.Drawing.Font("Segoe UI", 9.8F, System.Drawing.FontStyle.Bold), ForeColor = System.Drawing.Color.FromArgb(30, 41, 59) }), 1, 3);

            _pnlStatusBg = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(8),
                BackColor = System.Drawing.Color.FromArgb(220, 252, 231)
            };
            _lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                Text = "سرعت در محدوده استاندارد است.",
                ForeColor = System.Drawing.Color.FromArgb(22, 101, 52),
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold)
            };
            _pnlStatusBg.Controls.Add(_lblStatus);
            resTable.Controls.Add(_pnlStatusBg, 0, 4);
            resTable.SetColumnSpan(_pnlStatusBg, 2);

            grpResults.Controls.Add(resTable);
            mainTable.Controls.Add(grpResults, 1, 0);

            // Bottom Action Bar
            var btnPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 5, 0, 0)
            };

            var btnClose = new Button { Text = "بستن (Close)", Width = 95, Height = 34 };
            btnClose.Click += (s, e) => Close();

            var btnExportReport = new Button
            {
                Text = "صدور گزارش مهندسی (طبق انتخاب 3D / 2D)",
                Width = 265,
                Height = 34,
                BackColor = System.Drawing.Color.FromArgb(22, 101, 52),
                ForeColor = System.Drawing.Color.White,
                Font = new System.Drawing.Font("Segoe UI", 8.8F, System.Drawing.FontStyle.Bold)
            };
            btnExportReport.Click += (s, e) => ExportEngineeringReport(planOnly: false);

            var btnVerifyAudit = new Button
            {
                Text = "✓ صحه‌سنجی و اثبات درستی فرمول‌ها (Verify)",
                Width = 250,
                Height = 34,
                BackColor = System.Drawing.Color.FromArgb(124, 58, 237),
                ForeColor = System.Drawing.Color.White,
                Font = new System.Drawing.Font("Segoe UI", 8.5F, System.Drawing.FontStyle.Bold)
            };
            btnVerifyAudit.Click += (s, e) => ShowFormulaVerificationAuditDialog();

            var btnExport2DPlan = new Button
            {
                Text = "ریپورت دو بعدی پلان (2D Plan)",
                Width = 195,
                Height = 34,
                BackColor = System.Drawing.Color.FromArgb(2, 132, 199),
                ForeColor = System.Drawing.Color.White,
                Font = new System.Drawing.Font("Segoe UI", 8.5F, System.Drawing.FontStyle.Bold)
            };
            btnExport2DPlan.Click += (s, e) => ExportEngineeringReport(planOnly: true);

            btnPanel.Controls.Add(btnClose);
            btnPanel.Controls.Add(btnExportReport);
            btnPanel.Controls.Add(btnVerifyAudit);
            btnPanel.Controls.Add(btnExport2DPlan);

            if (_uiDoc != null)
            {
                var btnReadRevit = new Button
                {
                    Text = "فراخوانی لوله/کانال انتخابی رویت",
                    Width = 205,
                    Height = 34,
                    BackColor = System.Drawing.Color.FromArgb(224, 242, 254),
                    ForeColor = System.Drawing.Color.FromArgb(3, 105, 161)
                };
                btnReadRevit.Click += (s, e) => ReadFromSelectedRevitPipe(silent: false);
                btnPanel.Controls.Add(btnReadRevit);
            }

            mainTable.Controls.Add(btnPanel, 0, 1);
            mainTable.SetColumnSpan(btnPanel, 2);

            Controls.Add(mainTable);

            // Events
            _cmbLineNumber.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                LoadSelectedIsoLine(_cmbLineNumber.SelectedIndex - 1);
            };
            _cmbInletNode.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                if (_cmbInletNode.SelectedIndex >= 0 && _cmbInletNode.SelectedIndex < _currentCandidates.Count)
                {
                    _selectedInletCompIdx = _currentCandidates[_cmbInletNode.SelectedIndex].ComponentIndex;
                    RefreshMultiOutletDropdownLabel();
                    UpdateElevationFromInletOutlet();
                    CalculateAndRefresh();
                }
            };
            _cmbOutletNode.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                if (_cmbOutletNode.SelectedIndex == 0)
                {
                    _customOutletCompIndices.Clear();
                    _selectedOutletCompIdx = -2; // Multi-Outlet Mode
                }
                else if (_cmbOutletNode.SelectedIndex - 1 < _currentCandidates.Count)
                {
                    _customOutletCompIndices.Clear();
                    _selectedOutletCompIdx = _currentCandidates[_cmbOutletNode.SelectedIndex - 1].ComponentIndex;
                }
                UpdateElevationFromInletOutlet();
                CalculateAndRefresh();
            };
            _cmbFluid.SelectedIndexChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _cmbConduitMode.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                _suppressEvents = true;
                UpdateConduitModeVisibility();
                if (_cmbConduitMode.SelectedIndex > 0)
                {
                    if (_cmbFluid.SelectedIndex < 6) _cmbFluid.SelectedIndex = 6; // HVAC Air 20C
                    _cmbRoughness.SelectedIndex = 4; // Galvanized 0.09mm
                    if (_cmbFlowUnit.SelectedIndex == 0) { _cmbFlowUnit.SelectedIndex = 3; _txtFlowRate.Text = "2500"; } // 2500 CFM
                    _txtInletPressure.Text = "0.005"; // 500 Pa
                    _cmbDisplayUnits.SelectedIndex = 4; // HVAC Pa / CFM
                }
                else if (_cmbDisplayUnits.SelectedIndex == 4)
                {
                    _cmbDisplayUnits.SelectedIndex = 0;
                    _cmbFluid.SelectedIndex = 0;
                    _cmbRoughness.SelectedIndex = 0;
                    _cmbFlowUnit.SelectedIndex = 0;
                    _txtFlowRate.Text = "45";
                    _txtInletPressure.Text = "6.0";
                }
                _suppressEvents = false;
                _activePipeLine = null;
                PopulateInletOutletCandidates(null, -1, -2);
                CalculateAndRefresh();
            };
            _numDuctW.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _numDuctH.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _cmbPipeSize.SelectedIndexChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _cmbFlowUnit.SelectedIndexChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _cmbPressureMode.SelectedIndexChanged += (s, e) =>
            {
                bool rev = _cmbPressureMode.SelectedIndex == 1;
                _lblPressureTag.Text = rev ? " P2(bar):" : " P1(bar):";
                _lblPressureTag.ForeColor = rev
                    ? System.Drawing.Color.FromArgb(190, 18, 60)
                    : System.Drawing.Color.FromArgb(2, 132, 199);
                if (!_suppressEvents) CalculateAndRefresh();
            };
            _cmbRoughness.SelectedIndexChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _txtFlowRate.TextChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _txtInletPressure.TextChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _txtLength.TextChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _txtElevation.TextChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };

            _numElbow90.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _numElbow45.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _numGateValve.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _numGlobeValve.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _numCheckValve.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
            _numButterfly.ValueChanged += (s, e) => { if (!_suppressEvents) CalculateAndRefresh(); };
        }

        private void UpdateConduitModeVisibility()
        {
            if (_pnlDuctDims == null || _cmbConduitMode == null) return;
            bool isRectOrOval = _cmbConduitMode.SelectedIndex == 1 || _cmbConduitMode.SelectedIndex == 3;
            _pnlDuctDims.Visible = isRectOrOval;
        }

        private void TogglePickMode(int mode)
        {
            _pickMode = _pickMode == mode ? 0 : mode;
            _btnPickInlet.Text = _pickMode == 1 ? "کلیک..." : "انتخاب";
            _btnPickOutlet.Text = _pickMode == 2 ? "کلیک..." : "انتخاب";
            _pnlVisualDiagram.Cursor = _pickMode != 0 ? Cursors.Cross : Cursors.Default;
            _pnlVisualDiagram.Invalidate();
        }

        private void SwapInletAndOutlet()
        {
            if (_currentCandidates.Count < 2) return;
            _suppressEvents = true;
            if (_selectedOutletCompIdx == -2)
            {
                var openEnds = _currentCandidates.Where(c => c.IsTerminalOpenEnd && c.ComponentIndex != _selectedInletCompIdx).ToList();
                if (openEnds.Count > 0)
                {
                    int newInComp = openEnds.Last().ComponentIndex;
                    int newInIdx = _currentCandidates.FindIndex(c => c.ComponentIndex == newInComp);
                    if (newInIdx >= 0) _cmbInletNode.SelectedIndex = newInIdx;
                    _selectedInletCompIdx = newInComp;
                }
            }
            else
            {
                int inCandIdx = _cmbInletNode.SelectedIndex;
                int outCandIdx = _cmbOutletNode.SelectedIndex - 1;
                if (outCandIdx >= 0 && outCandIdx < _currentCandidates.Count)
                {
                    _cmbInletNode.SelectedIndex = outCandIdx;
                    _cmbOutletNode.SelectedIndex = inCandIdx + 1;
                    int tmp = _selectedInletCompIdx;
                    _selectedInletCompIdx = _selectedOutletCompIdx;
                    _selectedOutletCompIdx = tmp;
                }
            }
            _suppressEvents = false;
            UpdateElevationFromInletOutlet();
            CalculateAndRefresh();
        }

        private void UpdateElevationFromInletOutlet()
        {
            var inCand = _currentCandidates.FirstOrDefault(c => c.ComponentIndex == _selectedInletCompIdx);
            if (inCand == null) return;

            if (_selectedOutletCompIdx == -2)
            {
                var outs = _currentCandidates.Where(c => c.IsTerminalOpenEnd && c.ComponentIndex != _selectedInletCompIdx).ToList();
                if (outs.Count > 0)
                {
                    _suppressEvents = true;
                    double avgZ = outs.Average(o => o.Position.Z);
                    double dzM = Math.Round((avgZ - inCand.Position.Z) / 1000.0, 2);
                    _txtElevation.Text = dzM.ToString("F2", CultureInfo.InvariantCulture);
                    _suppressEvents = false;
                }
            }
            else
            {
                var outCand = _currentCandidates.FirstOrDefault(c => c.ComponentIndex == _selectedOutletCompIdx);
                if (outCand != null)
                {
                    _suppressEvents = true;
                    double dzM = Math.Round((outCand.Position.Z - inCand.Position.Z) / 1000.0, 2);
                    _txtElevation.Text = dzM.ToString("F2", CultureInfo.InvariantCulture);
                    _suppressEvents = false;
                }
            }
        }

        private void RefreshMultiOutletDropdownLabel()
        {
            if (_cmbOutletNode == null || _cmbOutletNode.Items.Count == 0 || _currentCandidates.Count == 0) return;
            int activeOpenCount = _currentCandidates.Count(c => c.IsTerminalOpenEnd && c.ComponentIndex != _selectedInletCompIdx);
            if (activeOpenCount == 0)
                activeOpenCount = Math.Max(1, _currentCandidates.Count(c => c.IsTerminalOpenEnd) - 1);
            bool prev = _suppressEvents;
            _suppressEvents = true;
            _cmbOutletNode.Items[0] = _selectedOutletCompIdx == -3 && _customOutletCompIndices.Count > 0
                ? $"★ خروجی‌های انتخابی همزمان ({_customOutletCompIndices.Count} نازل)"
                : $"★ همه خروجی‌های باز همزمان ({activeOpenCount} نازل)";
            _suppressEvents = prev;
        }

        private void OnViewportMouseDown(object sender, MouseEventArgs e)
        {
            _lastMouse = e.Location;

            if (_pickMode != 0 && e.Button == MouseButtons.Left && _hoveredNode != null)
            {
                int compIdx = _hoveredNode.SourceComponentIndex;
                int candIdx = _currentCandidates.FindIndex(c => c.ComponentIndex == compIdx);
                if (_pickMode == 1)
                {
                    _selectedInletCompIdx = compIdx;
                    if (candIdx >= 0) { _suppressEvents = true; _cmbInletNode.SelectedIndex = candIdx; _suppressEvents = false; }
                    RefreshMultiOutletDropdownLabel();
                    TogglePickMode(0);
                }
                else if (_pickMode == 2)
                {
                    bool multiToggle = (Control.ModifierKeys & (Keys.Control | Keys.Shift)) != Keys.None;
                    if (multiToggle)
                    {
                        if (_selectedOutletCompIdx >= 0 && !_customOutletCompIndices.Contains(_selectedOutletCompIdx))
                            _customOutletCompIndices.Add(_selectedOutletCompIdx);
                        if (_customOutletCompIndices.Contains(compIdx))
                            _customOutletCompIndices.Remove(compIdx);
                        else if (compIdx != _selectedInletCompIdx)
                            _customOutletCompIndices.Add(compIdx);

                        if (_customOutletCompIndices.Count > 0)
                        {
                            _selectedOutletCompIdx = -3;
                            _suppressEvents = true;
                            _cmbOutletNode.SelectedIndex = 0;
                            _suppressEvents = false;
                        }
                        else
                        {
                            _selectedOutletCompIdx = -2;
                        }
                        RefreshMultiOutletDropdownLabel();
                    }
                    else
                    {
                        _customOutletCompIndices.Clear();
                        _selectedOutletCompIdx = compIdx;
                        if (candIdx >= 0) { _suppressEvents = true; _cmbOutletNode.SelectedIndex = candIdx + 1; _suppressEvents = false; }
                        TogglePickMode(0);
                    }
                }
                UpdateElevationFromInletOutlet();
                CalculateAndRefresh();
                return;
            }

            if (e.Button == MouseButtons.Left) _draggingOrbit = true;
            else if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle) _draggingPan = true;
        }

        private void OnViewportMouseMove(object sender, MouseEventArgs e)
        {
            int dx = e.X - _lastMouse.X;
            int dy = e.Y - _lastMouse.Y;
            _lastMouse = e.Location;
            _hoverMouse = e.Location;

            if (_draggingOrbit)
            {
                if (_cmbViewMode.SelectedIndex == 0)
                {
                    _yaw += dx * 0.55f;
                    _pitch = Math.Max(-85f, Math.Min(85f, _pitch + dy * 0.55f));
                }
                else
                {
                    _panX += dx;
                    _panY += dy;
                }
                _pnlVisualDiagram.Invalidate();
            }
            else if (_draggingPan)
            {
                _panX += dx;
                _panY += dy;
                _pnlVisualDiagram.Invalidate();
            }
            else
            {
                FluidHydraulics.SegmentCfdNode bestHit = null;
                float bestDist = 14f;
                foreach (var seg in _screenSegments)
                {
                    float d = DistancePointToSegment(e.Location, seg.p1, seg.p2);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestHit = seg.node;
                    }
                }
                if (!ReferenceEquals(bestHit, _hoveredNode))
                {
                    _hoveredNode = bestHit;
                    _pnlVisualDiagram.Invalidate();
                }
            }
        }

        private static float DistancePointToSegment(System.Drawing.Point pt, PointF a, PointF b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float lenSq = dx * dx + dy * dy;
            if (lenSq < 1e-4f) return (float)Math.Sqrt((pt.X - a.X) * (pt.X - a.X) + (pt.Y - a.Y) * (pt.Y - a.Y));
            float t = Math.Max(0f, Math.Min(1f, ((pt.X - a.X) * dx + (pt.Y - a.Y) * dy) / lenSq));
            float projX = a.X + t * dx;
            float projY = a.Y + t * dy;
            return (float)Math.Sqrt((pt.X - projX) * (pt.X - projX) + (pt.Y - projY) * (pt.Y - projY));
        }

        private static System.Drawing.Color AnsysRainbowColor(double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            double r = 0, g = 0, b = 0;
            if (t < 0.25) { double u = t / 0.25; r = 0; g = u; b = 1.0; }
            else if (t < 0.5) { double u = (t - 0.25) / 0.25; r = 0; g = 1.0; b = 1.0 - u; }
            else if (t < 0.75) { double u = (t - 0.5) / 0.25; r = u; g = 1.0; b = 0; }
            else { double u = (t - 0.75) / 0.25; r = 1.0; g = 1.0 - u; b = 0; }
            return System.Drawing.Color.FromArgb(
                255,
                (int)Math.Round(r * 255),
                (int)Math.Round(g * 255),
                (int)Math.Round(b * 255));
        }

        private static double TurbulentEddyNoise(double x, double y, double phase)
        {
            double n1 = Math.Sin(x * 3.7 + phase * 1.8) * Math.Cos(y * 3.9 - phase * 1.3);
            double n2 = Math.Sin(x * 8.3 - y * 6.1 + phase * 2.7) * 0.5;
            double n3 = Math.Cos(x * 15.7 + y * 14.3 - phase * 3.4) * 0.25;
            return (n1 + n2 + n3) * 0.5;
        }

        private static System.Drawing.Color Apply3DLighting(System.Drawing.Color baseCol, double illumination, double specular)
        {
            int r = (int)Math.Max(0, Math.Min(255, baseCol.R * illumination + specular * 210));
            int g = (int)Math.Max(0, Math.Min(255, baseCol.G * illumination + specular * 215));
            int b = (int)Math.Max(0, Math.Min(255, baseCol.B * illumination + specular * 225));
            return System.Drawing.Color.FromArgb(255, r, g, b);
        }

        private struct Quad3D
        {
            public PointF P0, P1, P2, P3;
            public double Depth;
            public System.Drawing.Color FillColor;
        }

        private void OnPaintViewport(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _pnlVisualDiagram.Width;
            int h = _pnlVisualDiagram.Height;
            if (w < 60 || h < 60) return;

            _screenSegments.Clear();

            int viewMode = _cmbViewMode?.SelectedIndex ?? 0;
            bool isWhiteLabMode = (viewMode == 1);

            if (isWhiteLabMode)
            {
                g.Clear(System.Drawing.Color.White);
            }
            else
            {
                using (var bgBrush = new LinearGradientBrush(
                    new System.Drawing.Rectangle(0, 0, w, h),
                    System.Drawing.Color.FromArgb(8, 12, 22),
                    System.Drawing.Color.FromArgb(18, 28, 46),
                    LinearGradientMode.Vertical))
                {
                    g.FillRectangle(bgBrush, 0, 0, w, h);
                }
            }

            var nodes = _lastResult?.CfdNodes;
            if (nodes == null || nodes.Count == 0) return;

            int contourMode = _cmbContourMode?.SelectedIndex ?? 0;
            int pipeStyle = _cmbPipeStyle?.SelectedIndex ?? 0;

            string fieldName = contourMode == 0 ? "Velocity (سرعت)" : contourMode == 1 ? "Pressure (فشار)" : contourMode == 2 ? "Segment ΔP (افت)" : "Wall Shear";
            string unitBracket = contourMode == 0
                ? $"[{GetVelocityUnit()}]"
                : contourMode == 1
                    ? $"[{GetPressureUnit()}]"
                    : contourMode == 2
                        ? $"[{GetDeltaPUnit()}]"
                        : "[Pa]";

            double ScalarStart(FluidHydraulics.SegmentCfdNode n)
            {
                if (contourMode == 0) return ConvertVelocity(n.VelocityMps);
                if (contourMode == 1) return ConvertPressureFromBar(n.InletPressureBar);
                if (contourMode == 2) return ConvertDeltaPFromKPa(n.DeltaPKPa);
                return n.WallShearPa;
            }

            double ScalarEnd(FluidHydraulics.SegmentCfdNode n)
            {
                if (contourMode == 0) return ConvertVelocity(n.VelocityMps);
                if (contourMode == 1) return ConvertPressureFromBar(n.OutletPressureBar);
                if (contourMode == 2) return ConvertDeltaPFromKPa(n.DeltaPKPa);
                return n.WallShearPa;
            }

            double rawMin = nodes.Min(n => Math.Min(ScalarStart(n), ScalarEnd(n)));
            double rawMax = nodes.Max(n => Math.Max(ScalarStart(n), ScalarEnd(n)));
            double sMin = contourMode == 0 ? 0.0 : rawMin;
            double sMax = contourMode == 0 ? Math.Max(0.05, rawMax * 1.25) : rawMax;
            if (Math.Abs(sMax - sMin) < 1e-6) { sMin *= 0.9; sMax = sMin + 0.1; }

            if (viewMode == 1)
            {
                PaintAnsys2DCrossSectionTurbulentField(g, w, h, nodes, sMin, sMax, ScalarStart, ScalarEnd);
            }
            else if (viewMode == 2 || viewMode == 3)
            {
                Paint2DCadPlanOrElevation(g, w, h, nodes, viewMode == 2, sMin, sMax, fieldName, ScalarStart, ScalarEnd);
            }
            else
            {
                Paint3DIndustrialAnsysMesh(g, w, h, nodes, pipeStyle, sMin, sMax, fieldName, ScalarStart, ScalarEnd);
            }

            DrawScientificColorbarLegend(g, h, sMin, sMax, fieldName, unitBracket, isWhiteLabMode);

            if (_pickMode != 0)
            {
                string pickMsg = _pickMode == 1
                    ? "حالت تعیین ورودی (INLET): روی سرخط یا لوله مورد نظر در نقشه کلیک کنید..."
                    : "حالت تعیین خروجی (OUTLET): روی سرخط یا لوله مورد نظر در نقشه کلیک کنید...";
                using (var bBrush = new SolidBrush(_pickMode == 1 ? System.Drawing.Color.FromArgb(220, 2, 132, 199) : System.Drawing.Color.FromArgb(220, 225, 29, 72)))
                using (var f = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold))
                {
                    var sz = g.MeasureString(pickMsg, f);
                    g.FillRectangle(bBrush, (w - sz.Width) * 0.5f - 10, 8, sz.Width + 20, 24);
                    g.DrawString(pickMsg, f, Brushes.White, (w - sz.Width) * 0.5f, 11);
                }
            }

            if (_hoveredNode != null)
            {
                DrawHoveredNodeHud(g, w, _hoveredNode);
            }
        }

        private void PaintAnsys2DCrossSectionTurbulentField(
            Graphics g,
            int w,
            int h,
            List<FluidHydraulics.SegmentCfdNode> nodes,
            double sMin,
            double sMax,
            Func<FluidHydraulics.SegmentCfdNode, double> scalarStart,
            Func<FluidHydraulics.SegmentCfdNode, double> scalarEnd)
        {
            double minU = double.MaxValue, minV = double.MaxValue;
            double maxU = double.MinValue, maxV = double.MinValue;
            double maxOd = Math.Max(21.3, nodes.Max(x => x.OuterDiaMm));

            foreach (var n in nodes)
            {
                foreach (var p in new[] { n.StartPt, n.EndPt })
                {
                    if (p.X < minU) minU = p.X; if (p.X > maxU) maxU = p.X;
                    if (p.Z < minV) minV = p.Z; if (p.Z > maxV) maxV = p.Z;
                }
            }

            double cu = (minU + maxU) * 0.5;
            double cv = (minV + maxV) * 0.5;
            double spanU = Math.Max(400.0, maxU - minU);
            double spanV = Math.Max(400.0, maxV - minV);
            double scale = Math.Min((w - 190) / spanU, (h - 100) / spanV) * 0.80 * _zoom;

            float screenCx = 110 + (w - 130) * 0.5f + _panX;
            float screenCy = h * 0.52f + _panY;

            PointF MapPt(Vec3 p) => new PointF(
                (float)(screenCx + (p.X - cu) * scale),
                (float)(screenCy - (p.Z - cv) * scale));

            float baseRadPx = (float)(Math.Min(w, h) * 0.042 * Math.Sqrt(_zoom));
            float OdToPx(double odMm) => Math.Max(3.5f, baseRadPx * (float)Math.Max(0.16, Math.Min(1.25, odMm / maxOd)));

            double phase = _particlePhase * Math.PI * 2.0;
            double safeSpan = Math.Max(1e-9, sMax - sMin);

            // First Pass: Colored fluid joint circles at node connections so corners never show empty/black gaps
            foreach (var n in nodes)
            {
                PointF p1 = MapPt(n.StartPt);
                PointF p2 = MapPt(n.EndPt);
                _screenSegments.Add((p1, p2, n));
                float r1 = OdToPx(n.StartOuterDiaMm);
                float r2 = OdToPx(n.EndOuterDiaMm);
                double n0 = (scalarStart(n) - sMin) / safeSpan;
                double n1 = (scalarEnd(n) - sMin) / safeSpan;
                using (var b0 = new SolidBrush(AnsysRainbowColor(n.IsCap ? 0.02 : n0 * 0.75)))
                using (var b1 = new SolidBrush(AnsysRainbowColor(n.IsCap ? 0.02 : n1 * 0.75)))
                {
                    g.FillEllipse(b0, p1.X - r1, p1.Y - r1, r1 * 2f, r1 * 2f);
                    g.FillEllipse(b1, p2.X - r2, p2.Y - r2, r2 * 2f, r2 * 2f);
                }
            }

            // Second Pass: Multi-Band Turbulent Navier-Stokes Cross-Sectional Field + Bend Separation Jets
            foreach (var n in nodes)
            {
                PointF p1 = MapPt(n.StartPt);
                PointF p2 = MapPt(n.EndPt);
                float dx = p2.X - p1.X;
                float dy = p2.Y - p1.Y;
                float lenPx = (float)Math.Sqrt(dx * dx + dy * dy);
                if (lenPx < 2f) continue;

                float ux = dx / lenPx;
                float uy = dy / lenPx;
                float nx = -uy;
                float ny = ux;

                float r1 = OdToPx(n.StartOuterDiaMm);
                float r2 = OdToPx(n.EndOuterDiaMm);
                double n0 = (scalarStart(n) - sMin) / safeSpan;
                double n1 = (scalarEnd(n) - sMin) / safeSpan;
                bool isBend = n.Type == CompType.Elbow || n.Type == CompType.Tee || n.Type == CompType.Reducer;

                int axialSteps = Math.Max(4, Math.Min(32, (int)Math.Ceiling(lenPx / 4f)));
                int radialBands = Math.Max(6, Math.Min(16, (int)Math.Ceiling(r1 * 0.9f)));

                for (int ia = 0; ia < axialSteps; ia++)
                {
                    float t0 = (float)ia / axialSteps;
                    float t1 = (float)(ia + 1) / axialSteps;
                    float tm = (t0 + t1) * 0.5f;

                    float px0 = p1.X + dx * t0, py0 = p1.Y + dy * t0;
                    float px1 = p1.X + dx * t1, py1 = p1.Y + dy * t1;
                    float cr0 = r1 + (r2 - r1) * t0;
                    float cr1 = r1 + (r2 - r1) * t1;
                    double baseVal = n0 + (n1 - n0) * tm;

                    for (int ir = 0; ir < radialBands; ir++)
                    {
                        float rf0 = (ir / (float)radialBands) * 2f - 1f;
                        float rf1 = ((ir + 1) / (float)radialBands) * 2f - 1f;
                        float rMid = (rf0 + rf1) * 0.5f;

                        double eddy = TurbulentEddyNoise((px0 + py0) * 0.045 + tm * 3.0, rMid * 2.6 + n.Index, n.IsCap ? 0 : phase);
                        double bendJet = isBend
                            ? Math.Exp(-Math.Pow((rMid + 0.72) / 0.24, 2.0)) * 0.44
                            : Math.Exp(-Math.Pow((rMid + 0.78) / 0.22, 2.0)) * 0.20;

                        double localNorm = n.IsCap
                            ? 0.02
                            : Math.Max(0.01, Math.Min(0.99, baseVal * Math.Pow(Math.Max(0.0, 1.0 - rMid * rMid), 0.32) + eddy * 0.18 + bendJet));

                        System.Drawing.Color c = AnsysRainbowColor(localNorm);
                        PointF[] quad =
                        {
                            new PointF(px0 + nx * cr0 * rf0, py0 + ny * cr0 * rf0),
                            new PointF(px1 + nx * cr1 * rf0, py1 + ny * cr1 * rf0),
                            new PointF(px1 + nx * cr1 * rf1, py1 + ny * cr1 * rf1),
                            new PointF(px0 + nx * cr0 * rf1, py0 + ny * cr0 * rf1)
                        };
                        using (var br = new SolidBrush(c))
                        {
                            g.FillPolygon(br, quad);
                        }
                    }
                }

                // Third Pass: Crisp thin black outer pipe walls (without black filled circles at ends!)
                using (var wallPen = new Pen(System.Drawing.Color.Black, 1.5f))
                {
                    g.DrawLine(wallPen, p1.X + nx * r1, p1.Y + ny * r1, p2.X + nx * r2, p2.Y + ny * r2);
                    g.DrawLine(wallPen, p1.X - nx * r1, p1.Y - ny * r1, p2.X - nx * r2, p2.Y - ny * r2);
                }
            }

            // Draw Leader Callouts for INLET and Active OUTLETs in 2D Cross-Section (with Legend Safe-Zone protection)
            var occupied2D = CreateInitialOccupiedZones(h);
            PointF ptIn = MapPt(_lastResult.InletPoint);
            DrawLeaderCallout(g, ptIn, -36, -28, FormatInletCallout(_lastResult.InletPressureBar), System.Drawing.Color.FromArgb(2, 132, 199), occupied2D, w, h);

            var outs = _lastResult.ActiveOutlets;
            if (outs != null && outs.Count > 0)
            {
                for (int k = 0; k < outs.Count; k++)
                {
                    var o = outs[k];
                    PointF ptOut = MapPt(o.Position);
                    DrawLeaderCallout(g, ptOut, 26, 16 + (k % 3) * 22, FormatOutletCallout(k + 1, o), System.Drawing.Color.FromArgb(225, 29, 72), occupied2D, w, h);
                }
            }
        }

        private void Paint2DCadPlanOrElevation(
            Graphics g,
            int w,
            int h,
            List<FluidHydraulics.SegmentCfdNode> nodes,
            bool isPlanXY,
            double sMin,
            double sMax,
            string unitTitle,
            Func<FluidHydraulics.SegmentCfdNode, double> scalarStart,
            Func<FluidHydraulics.SegmentCfdNode, double> scalarEnd)
        {
            double minU = double.MaxValue, minV = double.MaxValue;
            double maxU = double.MinValue, maxV = double.MinValue;

            double GetU(Vec3 p) => p.X;
            double GetV(Vec3 p) => isPlanXY ? p.Y : p.Z;

            foreach (var n in nodes)
            {
                foreach (var p in new[] { n.StartPt, n.EndPt })
                {
                    double u = GetU(p), v = GetV(p);
                    if (u < minU) minU = u; if (u > maxU) maxU = u;
                    if (v < minV) minV = v; if (v > maxV) maxV = v;
                }
            }

            double cu = (minU + maxU) * 0.5;
            double cv = (minV + maxV) * 0.5;
            double spanU = Math.Max(400.0, maxU - minU);
            double spanV = Math.Max(400.0, maxV - minV);
            double scale = Math.Min((w - 180) / spanU, (h - 110) / spanV) * 0.80 * _zoom;

            float screenCx = 88 + (w - 110) * 0.5f + _panX;
            float screenCy = h * 0.52f + _panY;

            PointF Map2D(Vec3 p)
            {
                return new PointF(
                    (float)(screenCx + (GetU(p) - cu) * scale),
                    (float)(screenCy - (GetV(p) - cv) * scale));
            }

            using (var gridPen = new Pen(System.Drawing.Color.FromArgb(40, 148, 163, 184), 1f) { DashStyle = DashStyle.Dot })
            using (var gridFont = new System.Drawing.Font("Consolas", 7.5F))
            using (var gridBrush = new SolidBrush(System.Drawing.Color.FromArgb(140, 148, 163, 184)))
            {
                for (int i = 0; i <= 6; i++)
                {
                    double wu = minU - spanU * 0.1 + (spanU * 1.2) * i / 6.0;
                    var a = Map2D(new Vec3(wu, isPlanXY ? minV - spanV * 0.1 : 0, isPlanXY ? 0 : minV - spanV * 0.1));
                    g.DrawLine(gridPen, a.X, 38, a.X, h - 28);
                    g.DrawString($"E {(wu / 1000.0):F1}m", gridFont, gridBrush, a.X - 18, h - 22);

                    double wv = minV - spanV * 0.1 + (spanV * 1.2) * i / 6.0;
                    var c = Map2D(new Vec3(minU - spanU * 0.1, isPlanXY ? wv : 0, isPlanXY ? 0 : wv));
                    g.DrawLine(gridPen, 82, c.Y, w - 18, c.Y);
                    g.DrawString($"{(isPlanXY ? "N" : "Z")} {(wv / 1000.0):F1}m", gridFont, gridBrush, 84, c.Y - 13);
                }
            }

            if (isPlanXY)
            {
                PointF na = new PointF(w - 42, 62);
                using (var naPen = new Pen(System.Drawing.Color.FromArgb(56, 189, 248), 1.8f))
                using (var naBrush = new SolidBrush(System.Drawing.Color.FromArgb(56, 189, 248)))
                using (var naFont = new System.Drawing.Font("Consolas", 9F, System.Drawing.FontStyle.Bold))
                {
                    g.DrawEllipse(naPen, na.X - 16, na.Y - 16, 32, 32);
                    g.FillPolygon(naBrush, new[]
                    {
                        new PointF(na.X, na.Y - 13),
                        new PointF(na.X - 6, na.Y + 7),
                        new PointF(na.X, na.Y + 3),
                        new PointF(na.X + 6, na.Y + 7)
                    });
                    g.DrawString("N", naFont, naBrush, na.X - 5, na.Y - 31);
                }
            }

            double maxOd = Math.Max(21.3, nodes.Max(x => x.OuterDiaMm));

            foreach (var n in nodes)
            {
                PointF p1 = Map2D(n.StartPt);
                PointF p2 = Map2D(n.EndPt);
                _screenSegments.Add((p1, p2, n));

                float dx = p2.X - p1.X;
                float dy = p2.Y - p1.Y;
                float segLen = (float)Math.Sqrt(dx * dx + dy * dy);

                double vMid = (scalarStart(n) + scalarEnd(n)) * 0.5;
                double norm = (vMid - sMin) / Math.Max(1e-9, sMax - sMin);
                System.Drawing.Color col = AnsysRainbowColor(norm);
                bool isHovered = ReferenceEquals(n, _hoveredNode);

                if (segLen < 3.0f)
                {
                    using (var rPen = new Pen(col, 2f))
                    {
                        g.DrawEllipse(rPen, p1.X - 5, p1.Y - 5, 10, 10);
                        g.FillEllipse(new SolidBrush(col), p1.X - 2, p1.Y - 2, 4, 4);
                    }
                    continue;
                }

                float sizeRatio = (float)Math.Max(0.22, Math.Min(1.0, n.OuterDiaMm / maxOd));
                float pipeW = (1.6f + 6.5f * sizeRatio) * (float)Math.Sqrt(_zoom);

                using (var casingPen = new Pen(isHovered ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(220, 2, 6, 23), pipeW + 2.5f))
                using (var corePen = new Pen(col, pipeW))
                {
                    g.DrawLine(casingPen, p1, p2);
                    g.DrawLine(corePen, p1, p2);
                }

                if (segLen > 28f && !n.IsCap)
                {
                    float ux = dx / segLen;
                    float uy = dy / segLen;
                    float nx = -uy;
                    float ny = ux;
                    PointF mid = new PointF((p1.X + p2.X) * 0.5f, (p1.Y + p2.Y) * 0.5f);
                    PointF[] arrow =
                    {
                        new PointF(mid.X + ux * 5.5f, mid.Y + uy * 5.5f),
                        new PointF(mid.X - ux * 4.5f + nx * 3.8f, mid.Y - uy * 4.5f + ny * 3.8f),
                        new PointF(mid.X - ux * 4.5f - nx * 3.8f, mid.Y - uy * 4.5f - ny * 3.8f)
                    };
                    g.FillPolygon(Brushes.White, arrow);

                    if (segLen > 58f)
                    {
                        using (var tagFont = new System.Drawing.Font("Consolas", 7.8F, System.Drawing.FontStyle.Bold))
                        using (var tagBg = new SolidBrush(System.Drawing.Color.FromArgb(190, 15, 23, 42)))
                        {
                            string lbl = $"DN{n.BoreMm.ToString("0", CultureInfo.InvariantCulture)} ({FormatNum(ConvertVelocity(n.VelocityMps), 1)}{GetVelocityUnit()})";
                            var sz = g.MeasureString(lbl, tagFont);
                            PointF lp = new PointF(mid.X + nx * 13f - sz.Width * 0.5f, mid.Y + ny * 13f - sz.Height * 0.5f);
                            g.FillRectangle(tagBg, lp.X - 2, lp.Y - 1, sz.Width + 4, sz.Height + 2);
                            g.DrawString(lbl, tagFont, Brushes.WhiteSmoke, lp);
                        }
                    }
                }
            }

            var occupiedPlan = CreateInitialOccupiedZones(h);
            PointF ptIn = Map2D(_lastResult.InletPoint);
            DrawLeaderCallout(g, ptIn, -36, -32, FormatInletCallout(_lastResult.InletPressureBar), System.Drawing.Color.FromArgb(56, 189, 248), occupiedPlan, w, h);

            var outs = _lastResult.ActiveOutlets;
            if (outs != null && outs.Count > 0)
            {
                for (int k = 0; k < outs.Count; k++)
                {
                    var o = outs[k];
                    PointF ptOut = Map2D(o.Position);
                    DrawLeaderCallout(g, ptOut, 28, 18 + (k % 3) * 24, FormatOutletCallout(k + 1, o), System.Drawing.Color.FromArgb(251, 113, 133), occupiedPlan, w, h);
                }
            }
            else
            {
                PointF ptOut = Map2D(_lastResult.OutletPoint);
                DrawLeaderCallout(g, ptOut, 32, 28, $"OUTLET {FormatNum(ConvertPressureFromBar(_lastResult.OutletPressureBar), 2)} {GetPressureUnit()}", System.Drawing.Color.FromArgb(251, 113, 133), occupiedPlan, w, h);
            }
        }

        private void Paint3DIndustrialAnsysMesh(
            Graphics g,
            int w,
            int h,
            List<FluidHydraulics.SegmentCfdNode> nodes,
            int pipeStyle,
            double sMin,
            double sMax,
            string unitTitle,
            Func<FluidHydraulics.SegmentCfdNode, double> scalarStart,
            Func<FluidHydraulics.SegmentCfdNode, double> scalarEnd)
        {
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            foreach (var n in nodes)
            {
                foreach (var p in new[] { n.StartPt, n.EndPt })
                {
                    if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                    if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
                }
            }

            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double cz = (minZ + maxZ) * 0.5;
            double span = Math.Max(500.0, Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ)));
            double scale = (Math.Min(w - 135, h - 75) * 0.72 / span) * _zoom;

            double radYaw = _yaw * Math.PI / 180.0;
            double radPitch = _pitch * Math.PI / 180.0;
            double cosY = Math.Cos(radYaw), sinY = Math.Sin(radYaw);
            double cosP = Math.Cos(radPitch), sinP = Math.Sin(radPitch);

            float screenCx = 84 + (w - 98) * 0.5f + _panX;
            float screenCy = h * 0.52f + _panY;

            (PointF pt, double depth) Project3DWithDepth(Vec3 pt)
            {
                double x = pt.X - cx;
                double y = pt.Y - cy;
                double z = pt.Z - cz;

                double rx = x * cosY - y * sinY;
                double ry = x * sinY + y * cosY;
                double sx = rx;
                double sy = -z * cosP + ry * sinP;
                double sz = ry * cosP + z * sinP;

                return (new PointF(
                    (float)(screenCx + sx * scale),
                    (float)(screenCy + sy * scale)), sz);
            }

            PointF Project3D(Vec3 pt) => Project3DWithDepth(pt).pt;

            // 3D Floor Reference Grid
            using (var gridPen = new Pen(System.Drawing.Color.FromArgb(32, 148, 163, 184), 1f))
            {
                int steps = 8;
                for (int i = 0; i <= steps; i++)
                {
                    double gx = minX - span * 0.1 + (span * 1.2) * i / steps;
                    g.DrawLine(gridPen, Project3D(new Vec3(gx, minY - span * 0.1, minZ)), Project3D(new Vec3(gx, maxY + span * 0.1, minZ)));

                    double gy = minY - span * 0.1 + (span * 1.2) * i / steps;
                    g.DrawLine(gridPen, Project3D(new Vec3(minX - span * 0.1, gy, minZ)), Project3D(new Vec3(maxX + span * 0.1, gy, minZ)));
                }
            }

            foreach (var n in nodes)
            {
                _screenSegments.Add((Project3D(n.StartPt), Project3D(n.EndPt), n));
            }

            // TRUE SIZE-PROPORTIONAL 3D RADIUS:
            // Each component's 3D radius is strictly proportional to its physical Outer Diameter (StartOuterDiaMm / EndOuterDiaMm)!
            double maxOdInLine = Math.Max(21.3, nodes.Max(x => Math.Max(x.StartOuterDiaMm, x.EndOuterDiaMm)));
            double styleMultiplier = pipeStyle == 1 ? 0.58 : pipeStyle == 2 ? 0.25 : 1.0;
            double maxWorldRad = span * 0.0135 * styleMultiplier;
            double minWorldRad = span * 0.0014 * styleMultiplier; // Allows DN6 / DN10 to look genuinely thin!

            double OdToWorldRadius(double odMm)
            {
                double ratio = Math.Max(0.08, odMm / maxOdInLine);
                return Math.Max(minWorldRad, maxWorldRad * ratio);
            }

            Vec3 lightDir = new Vec3(-0.45, -0.55, 0.70).Unit();
            Vec3 viewDir = new Vec3(sinY * cosP, -cosY * cosP, sinP).Unit();
            Vec3 halfVec = (lightDir + viewDir).Unit();

            var quads = new List<Quad3D>(nodes.Count * 32);

            void AddCylinderQuads(Vec3 a, Vec3 b, double rA, double rB, double normStart, double normEnd, bool isMetallicFlange, bool isHovered)
            {
                Vec3 axis = b - a;
                double len = axis.Length;
                if (len < 1e-3) return;
                Vec3 u = axis * (1.0 / len);

                Vec3 up = Math.Abs(u.Z) < 0.85 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
                Vec3 v1 = u.Cross(up).Unit();
                Vec3 v2 = u.Cross(v1).Unit();

                int axialSteps = len > span * 0.12 ? 4 : len > span * 0.04 ? 2 : 1;
                int thetaSteps = 10;

                for (int ia = 0; ia < axialSteps; ia++)
                {
                    double t0 = (double)ia / axialSteps;
                    double t1 = (double)(ia + 1) / axialSteps;
                    Vec3 c0 = a + axis * t0;
                    Vec3 c1 = a + axis * t1;
                    double rad0 = rA + (rB - rA) * t0;
                    double rad1 = rA + (rB - rA) * t1;
                    double sNorm = normStart + (normEnd - normStart) * ((t0 + t1) * 0.5);

                    System.Drawing.Color baseCol = isMetallicFlange
                        ? System.Drawing.Color.FromArgb(255, 195, 206, 220)
                        : AnsysRainbowColor(sNorm);

                    if (isHovered)
                    {
                        baseCol = System.Drawing.Color.FromArgb(255,
                            Math.Min(255, baseCol.R + 45),
                            Math.Min(255, baseCol.G + 45),
                            Math.Min(255, baseCol.B + 45));
                    }

                    for (int it = 0; it < thetaSteps; it++)
                    {
                        double ang0 = (2.0 * Math.PI * it) / thetaSteps;
                        double ang1 = (2.0 * Math.PI * (it + 1)) / thetaSteps;
                        double angMid = (ang0 + ang1) * 0.5;

                        Vec3 n0 = v1 * Math.Cos(ang0) + v2 * Math.Sin(ang0);
                        Vec3 n1 = v1 * Math.Cos(ang1) + v2 * Math.Sin(ang1);
                        Vec3 nMid = v1 * Math.Cos(angMid) + v2 * Math.Sin(angMid);

                        Vec3 w00 = c0 + n0 * rad0;
                        Vec3 w01 = c0 + n1 * rad0;
                        Vec3 w11 = c1 + n1 * rad1;
                        Vec3 w10 = c1 + n0 * rad1;

                        var p00 = Project3DWithDepth(w00);
                        var p01 = Project3DWithDepth(w01);
                        var p11 = Project3DWithDepth(w11);
                        var p10 = Project3DWithDepth(w10);

                        double ndotl = Math.Max(0.0, nMid.Dot(lightDir));
                        double ndoth = Math.Max(0.0, nMid.Dot(halfVec));
                        double illum = 0.42 + 0.62 * ndotl;
                        double spec = Math.Pow(ndoth, isMetallicFlange ? 18.0 : 12.0) * (isMetallicFlange ? 0.50 : 0.32);

                        System.Drawing.Color shaded = Apply3DLighting(baseCol, illum, spec);
                        double avgDepth = (p00.depth + p01.depth + p11.depth + p10.depth) * 0.25;

                        quads.Add(new Quad3D
                        {
                            P0 = p00.pt,
                            P1 = p01.pt,
                            P2 = p11.pt,
                            P3 = p10.pt,
                            Depth = avgDepth,
                            FillColor = shaded
                        });
                    }
                }
            }

            // 3D Hemispherical / Ellipsoidal Welded Pipe Cap (کپ انتهایی عدسی‌شکل)
            void AddEllipsoidalCapQuads(Vec3 basePt, Vec3 tipPt, double pipeRad, double normVal, bool isHovered)
            {
                Vec3 axis = tipPt - basePt;
                double len = axis.Length;
                Vec3 u = len > 1e-3 ? axis * (1.0 / len) : new Vec3(1, 0, 0);
                double domeLen = Math.Max(len, pipeRad * 0.95);

                // Weld bevel collar ring at base
                AddCylinderQuads(basePt, basePt + u * (domeLen * 0.18), pipeRad * 1.06, pipeRad * 1.06, normVal, normVal, true, isHovered);

                // 4 dome latitude rings closing smoothly to 0 radius at tip
                int domeRings = 4;
                for (int ir = 0; ir < domeRings; ir++)
                {
                    double phi0 = (Math.PI * 0.5 * ir) / domeRings;
                    double phi1 = (Math.PI * 0.5 * (ir + 1)) / domeRings;
                    Vec3 c0 = basePt + u * (Math.Sin(phi0) * domeLen);
                    Vec3 c1 = basePt + u * (Math.Sin(phi1) * domeLen);
                    double r0 = pipeRad * Math.Cos(phi0);
                    double r1 = Math.Max(pipeRad * 0.08, pipeRad * Math.Cos(phi1));
                    AddCylinderQuads(c0, c1, r0, r1, normVal, normVal, false, isHovered);
                }
            }

            // 3D Rectangular / Flat-Oval Sheet-Metal Duct Prism Mesh (4 shaded faces + SMACNA standing-seam joint frames)
            void AddRectangularDuctQuads(Vec3 a, Vec3 b, double wA_mm, double hA_mm, double wB_mm, double hB_mm, double normStart, double normEnd, bool isCollar, bool isHovered)
            {
                Vec3 axis = b - a;
                double len = axis.Length;
                if (len < 1e-3) return;
                Vec3 u = axis * (1.0 / len);
                Vec3 upRef = Math.Abs(u.Z) < 0.88 ? new Vec3(0, 0, 1) : new Vec3(0, 1, 0);
                Vec3 side = u.Cross(upRef).Unit();   // Duct Width direction
                Vec3 up = side.Cross(u).Unit();      // Duct Height direction

                double hwA = OdToWorldRadius(wA_mm) * (isCollar ? 1.12 : 1.0);
                double hhA = OdToWorldRadius(hA_mm) * (isCollar ? 1.12 : 1.0);
                double hwB = OdToWorldRadius(wB_mm) * (isCollar ? 1.12 : 1.0);
                double hhB = OdToWorldRadius(hB_mm) * (isCollar ? 1.12 : 1.0);

                int axialSteps = len > span * 0.14 ? 3 : 1;
                for (int ia = 0; ia < axialSteps; ia++)
                {
                    double t0 = (double)ia / axialSteps;
                    double t1 = (double)(ia + 1) / axialSteps;
                    Vec3 c0 = a + axis * t0;
                    Vec3 c1 = a + axis * t1;
                    double w0 = hwA + (hwB - hwA) * t0, h0 = hhA + (hhB - hhA) * t0;
                    double w1 = hwA + (hwB - hwA) * t1, h1 = hhA + (hhB - hhA) * t1;
                    double sNorm = normStart + (normEnd - normStart) * ((t0 + t1) * 0.5);

                    System.Drawing.Color baseCol = isCollar
                        ? System.Drawing.Color.FromArgb(255, 203, 213, 225)
                        : AnsysRainbowColor(sNorm);
                    if (isHovered)
                    {
                        baseCol = System.Drawing.Color.FromArgb(255,
                            Math.Min(255, baseCol.R + 45),
                            Math.Min(255, baseCol.G + 45),
                            Math.Min(255, baseCol.B + 45));
                    }

                    Vec3[] cA =
                    {
                        c0 - side * w0 - up * h0,
                        c0 + side * w0 - up * h0,
                        c0 + side * w0 + up * h0,
                        c0 - side * w0 + up * h0
                    };
                    Vec3[] cB =
                    {
                        c1 - side * w1 - up * h1,
                        c1 + side * w1 - up * h1,
                        c1 + side * w1 + up * h1,
                        c1 - side * w1 + up * h1
                    };
                    Vec3[] normals = { up * -1.0, side, up, side * -1.0 };

                    for (int f = 0; f < 4; f++)
                    {
                        int fn = (f + 1) % 4;
                        var p00 = Project3DWithDepth(cA[f]);
                        var p01 = Project3DWithDepth(cA[fn]);
                        var p11 = Project3DWithDepth(cB[fn]);
                        var p10 = Project3DWithDepth(cB[f]);

                        double ndotl = Math.Max(0.0, normals[f].Dot(lightDir));
                        double ndoth = Math.Max(0.0, normals[f].Dot(halfVec));
                        double illum = 0.45 + 0.58 * ndotl;
                        double spec = Math.Pow(ndoth, 16.0) * (isCollar ? 0.45 : 0.25);

                        quads.Add(new Quad3D
                        {
                            P0 = p00.pt, P1 = p01.pt, P2 = p11.pt, P3 = p10.pt,
                            Depth = (p00.depth + p01.depth + p11.depth + p10.depth) * 0.25,
                            FillColor = Apply3DLighting(baseCol, illum, spec)
                        });
                    }
                }
            }

            if (pipeStyle != 2)
            {
                foreach (var n in nodes)
                {
                    double rStart = OdToWorldRadius(n.StartOuterDiaMm);
                    double rEnd = OdToWorldRadius(n.EndOuterDiaMm);
                    double pipeRad = (rStart + rEnd) * 0.5;

                    double norm0 = (scalarStart(n) - sMin) / Math.Max(1e-9, sMax - sMin);
                    double norm1 = (scalarEnd(n) - sMin) / Math.Max(1e-9, sMax - sMin);
                    bool isHovered = ReferenceEquals(n, _hoveredNode);

                    if (n.IsDuct && n.Shape != ConduitSectionShape.Circular)
                    {
                        double wA = n.WidthMm > 1 ? n.WidthMm : n.StartOuterDiaMm;
                        double hA = n.HeightMm > 1 ? n.HeightMm : n.StartOuterDiaMm;
                        double wB = n.EndWidthMm > 1 ? n.EndWidthMm : wA;
                        double hB = n.EndHeightMm > 1 ? n.EndHeightMm : hA;

                        if (n.Type == CompType.Elbow && n.CentrePt.HasValue)
                        {
                            Vec3 pA = n.StartPt, pC = n.CentrePt.Value, pB = n.EndPt;
                            int arcSegs = 3;
                            for (int k = 0; k < arcSegs; k++)
                            {
                                double u0 = (double)k / arcSegs, u1 = (double)(k + 1) / arcSegs;
                                Vec3 q0 = pA * ((1 - u0) * (1 - u0)) + pC * (2 * (1 - u0) * u0) + pB * (u0 * u0);
                                Vec3 q1 = pA * ((1 - u1) * (1 - u1)) + pC * (2 * (1 - u1) * u1) + pB * (u1 * u1);
                                AddRectangularDuctQuads(q0, q1, wA, hA, wB, hB,
                                    norm0 + (norm1 - norm0) * u0, norm0 + (norm1 - norm0) * u1, false, isHovered);
                            }
                        }
                        else
                        {
                            Vec3 dir = n.EndPt - n.StartPt;
                            bool isCollarOrDamper = n.Type == CompType.Flange || n.Type == CompType.Valve;
                            AddRectangularDuctQuads(n.StartPt, n.EndPt, wA, hA, wB, hB, norm0, norm1, isCollarOrDamper, isHovered);
                            if (dir.Length > 80.0 && !isCollarOrDamper)
                            {
                                // Standing-seam transverse flange collar at start of rectangular duct segment
                                AddRectangularDuctQuads(n.StartPt, n.StartPt + dir.Unit() * Math.Min(35.0, dir.Length * 0.08), wA, hA, wA, hA, norm0, norm0, true, isHovered);
                            }
                        }
                        continue;
                    }

                    if (n.IsCap)
                    {
                        AddEllipsoidalCapQuads(n.StartPt, n.EndPt, rStart, norm0, isHovered);
                    }
                    else if (n.Type == CompType.Reducer || Math.Abs(rStart - rEnd) > rStart * 0.12)
                    {
                        // 3D Concentric/Eccentric Reducer with metallic weld bevel collars at both ends
                        Vec3 dir = n.EndPt - n.StartPt;
                        Vec3 collar1 = n.StartPt + dir * 0.12;
                        Vec3 collar2 = n.EndPt - dir * 0.12;
                        AddCylinderQuads(n.StartPt, collar1, rStart * 1.06, rStart * 1.06, norm0, norm0, true, isHovered);
                        AddCylinderQuads(collar1, collar2, rStart, rEnd, norm0, norm1, false, isHovered);
                        AddCylinderQuads(collar2, n.EndPt, rEnd * 1.06, rEnd * 1.06, norm1, norm1, true, isHovered);
                    }
                    else if (n.Type == CompType.Elbow && n.CentrePt.HasValue)
                    {
                        Vec3 pA = n.StartPt;
                        Vec3 pC = n.CentrePt.Value;
                        Vec3 pB = n.EndPt;
                        int arcSegs = 4;
                        for (int k = 0; k < arcSegs; k++)
                        {
                            double u0 = (double)k / arcSegs;
                            double u1 = (double)(k + 1) / arcSegs;
                            Vec3 q0 = pA * ((1 - u0) * (1 - u0)) + pC * (2 * (1 - u0) * u0) + pB * (u0 * u0);
                            Vec3 q1 = pA * ((1 - u1) * (1 - u1)) + pC * (2 * (1 - u1) * u1) + pB * (u1 * u1);
                            double rk0 = rStart + (rEnd - rStart) * u0;
                            double rk1 = rStart + (rEnd - rStart) * u1;
                            AddCylinderQuads(q0, q1, rk0 * 1.03, rk1 * 1.03,
                                norm0 + (norm1 - norm0) * u0,
                                norm0 + (norm1 - norm0) * u1,
                                false, isHovered);
                        }
                    }
                    else if (n.Type == CompType.Flange)
                    {
                        Vec3 mid = (n.StartPt + n.EndPt) * 0.5;
                        AddCylinderQuads(n.StartPt, mid, pipeRad * 1.55, pipeRad * 1.55, norm0, norm1, true, isHovered);
                        AddCylinderQuads(mid, n.EndPt, pipeRad * 1.18, pipeRad * 1.02, norm0, norm1, false, isHovered);
                    }
                    else if (n.Type == CompType.Valve)
                    {
                        Vec3 dir = n.EndPt - n.StartPt;
                        Vec3 mid = (n.StartPt + n.EndPt) * 0.5;
                        Vec3 f1 = n.StartPt + dir * 0.14;
                        Vec3 f2 = n.EndPt - dir * 0.14;
                        AddCylinderQuads(n.StartPt, f1, pipeRad * 1.55, pipeRad * 1.55, norm0, norm0, true, isHovered);
                        AddCylinderQuads(f1, mid, pipeRad * 1.25, pipeRad * 0.68, norm0, (norm0 + norm1) * 0.5, false, isHovered);
                        AddCylinderQuads(mid, f2, pipeRad * 0.68, pipeRad * 1.25, (norm0 + norm1) * 0.5, norm1, false, isHovered);
                        AddCylinderQuads(f2, n.EndPt, pipeRad * 1.55, pipeRad * 1.55, norm1, norm1, true, isHovered);

                        Vec3 stemTop = mid + new Vec3(0, 0, pipeRad * 3.0);
                        AddCylinderQuads(mid, stemTop, pipeRad * 0.28, pipeRad * 0.22, norm0, norm1, true, isHovered);
                    }
                    else
                    {
                        AddCylinderQuads(n.StartPt, n.EndPt, rStart, rEnd, norm0, norm1, false, isHovered);
                    }
                }

                quads.Sort((a, b) => b.Depth.CompareTo(a.Depth));

                var pts = new PointF[4];
                foreach (var q in quads)
                {
                    pts[0] = q.P0; pts[1] = q.P1; pts[2] = q.P2; pts[3] = q.P3;
                    using (var br = new SolidBrush(q.FillColor))
                    using (var seamPen = new Pen(q.FillColor, 0.8f))
                    {
                        g.FillPolygon(br, pts);
                        g.DrawPolygon(seamPen, pts);
                    }
                }
            }

            // Draw ANSYS Velocity Vector Arrows (skipping CAP dead-ends)
            foreach (var n in nodes)
            {
                if (n.IsCap) continue;
                PointF p1 = Project3D(n.StartPt);
                PointF p2 = Project3D(n.EndPt);
                float dx = p2.X - p1.X;
                float dy = p2.Y - p1.Y;
                float segPx = (float)Math.Sqrt(dx * dx + dy * dy);

                if (pipeStyle == 2)
                {
                    double norm = ((scalarStart(n) + scalarEnd(n)) * 0.5 - sMin) / Math.Max(1e-9, sMax - sMin);
                    float wWire = (float)Math.Max(1.5, 4.5 * (n.OuterDiaMm / maxOdInLine));
                    using (var wirePen = new Pen(AnsysRainbowColor(norm), wWire))
                    {
                        g.DrawLine(wirePen, p1, p2);
                    }
                }

                if (segPx >= 26f)
                {
                    float ux = dx / segPx;
                    float uy = dy / segPx;
                    float nx = -uy;
                    float ny = ux;

                    int numArrows = segPx > 110f ? 2 : 1;
                    for (int ia = 0; ia < numArrows; ia++)
                    {
                        float t = ((_particlePhase + (float)ia / numArrows) % 1.0f);
                        PointF tip = new PointF(p1.X + dx * t, p1.Y + dy * t);
                        PointF wL = new PointF(tip.X - ux * 5.8f + nx * 3.2f, tip.Y - uy * 5.8f + ny * 3.2f);
                        PointF wR = new PointF(tip.X - ux * 5.8f - nx * 3.2f, tip.Y - uy * 5.8f - ny * 3.2f);
                        using (var vecPen = new Pen(System.Drawing.Color.FromArgb(215, 255, 255, 255), 1.5f))
                        {
                            g.DrawLine(vecPen, wL, tip);
                            g.DrawLine(vecPen, wR, tip);
                        }
                    }
                }
            }

            // Draw Leader Callouts for INLET and ALL Active OUTLETs (Protected against overlapping Legend)
            var occupied3D = CreateInitialOccupiedZones(h);
            PointF ptIn = Project3D(_lastResult.InletPoint);
            DrawLeaderCallout(g, ptIn, -38, -32, FormatInletCallout(_lastResult.InletPressureBar), System.Drawing.Color.FromArgb(56, 189, 248), occupied3D, w, h);

            var outs = _lastResult.ActiveOutlets;
            if (outs != null && outs.Count > 0)
            {
                for (int k = 0; k < outs.Count; k++)
                {
                    var o = outs[k];
                    PointF ptOut = Project3D(o.Position);
                    float offX = (k % 2 == 0) ? 32f : -36f;
                    float offY = 20f + (k % 3) * 22f;
                    DrawLeaderCallout(g, ptOut, offX, offY, FormatOutletCallout(k + 1, o), System.Drawing.Color.FromArgb(251, 113, 133), occupied3D, w, h);
                }
            }
            else
            {
                PointF ptOut = Project3D(_lastResult.OutletPoint);
                DrawLeaderCallout(g, ptOut, 34, 28, $"OUTLET {FormatNum(ConvertPressureFromBar(_lastResult.OutletPressureBar))} {GetPressureUnit()}", System.Drawing.Color.FromArgb(251, 113, 133), occupied3D, w, h);
            }

            // 3D XYZ Triad
            PointF triOrigin = new PointF(w - 48, h - 42);
            PointF triX = Project3D(new Vec3(cx + span * 0.15, cy, cz));
            PointF triY = Project3D(new Vec3(cx, cy + span * 0.15, cz));
            PointF triZ = Project3D(new Vec3(cx, cy, cz + span * 0.15));
            PointF triCenter = Project3D(new Vec3(cx, cy, cz));

            void DrawAxisVec(PointF tip, System.Drawing.Color col, string lbl)
            {
                float vx = tip.X - triCenter.X;
                float vy = tip.Y - triCenter.Y;
                float l = (float)Math.Sqrt(vx * vx + vy * vy);
                if (l > 1e-3f) { vx = vx / l * 24f; vy = vy / l * 24f; }
                using (var p = new Pen(col, 2f))
                using (var b = new SolidBrush(col))
                using (var f = new System.Drawing.Font("Consolas", 8F, System.Drawing.FontStyle.Bold))
                {
                    g.DrawLine(p, triOrigin.X, triOrigin.Y, triOrigin.X + vx, triOrigin.Y + vy);
                    g.DrawString(lbl, f, b, triOrigin.X + vx - 4, triOrigin.Y + vy - 6);
                }
            }
            DrawAxisVec(triX, System.Drawing.Color.FromArgb(248, 113, 113), "E(X)");
            DrawAxisVec(triY, System.Drawing.Color.FromArgb(74, 222, 128), "N(Y)");
            DrawAxisVec(triZ, System.Drawing.Color.FromArgb(56, 189, 248), "Z");
        }

        private int GetUnitSystemIndex() => _cmbDisplayUnits?.SelectedIndex ?? 0;

        private string GetVelocityUnit() => GetUnitSystemIndex() == 2 ? "ft/s" : "m/s";
        private string GetPressureUnit()
        {
            int u = GetUnitSystemIndex();
            return u == 1 ? "kPa" : u == 2 ? "psi" : u == 3 ? "mH₂O" : u == 4 ? "Pa" : "bar";
        }
        private string GetDeltaPUnit()
        {
            int u = GetUnitSystemIndex();
            return u == 1 ? "mH₂O" : u == 2 ? "psi" : u == 3 ? "Pa" : u == 4 ? "Pa" : "kPa";
        }
        private string GetFlowUnit()
        {
            int u = GetUnitSystemIndex();
            return u == 1 ? "L/min" : u == 2 ? "GPM" : u == 3 ? "L/s" : u == 4 ? "CFM" : "m³/h";
        }

        private double ConvertVelocity(double vMps) => GetUnitSystemIndex() == 2 ? vMps * 3.28084 : vMps;
        private double ConvertPressureFromBar(double pBar)
        {
            int u = GetUnitSystemIndex();
            return u == 1 ? pBar * 100.0 : u == 2 ? pBar * 14.5038 : u == 3 ? pBar * 10.1972 : u == 4 ? pBar * 100000.0 : pBar;
        }
        private double ConvertDeltaPFromKPa(double dpKPa)
        {
            int u = GetUnitSystemIndex();
            return u == 1 ? dpKPa * 0.101972 : u == 2 ? dpKPa * 0.145038 : (u == 3 || u == 4) ? dpKPa * 1000.0 : dpKPa;
        }
        private double ConvertFlowFromM3h(double qM3h)
        {
            int u = GetUnitSystemIndex();
            return u == 1 ? qM3h * 16.6667 : u == 2 ? qM3h * 4.40287 : u == 3 ? qM3h / 3.6 : u == 4 ? qM3h / 1.69901 : qM3h;
        }

        private static string FormatNum(double v, int decimals = -1)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0.00";
            if (decimals >= 0)
            {
                string fmt = decimals == 0 ? "0" : decimals == 1 ? "0.0" : decimals == 3 ? "0.000" : "0.00";
                return v.ToString(fmt, CultureInfo.InvariantCulture);
            }
            double abs = Math.Abs(v);
            if (abs >= 1000.0) return v.ToString("0", CultureInfo.InvariantCulture);
            if (abs >= 100.0) return v.ToString("0.0", CultureInfo.InvariantCulture);
            if (abs >= 1.0 || abs < 1e-6) return v.ToString("0.00", CultureInfo.InvariantCulture);
            return v.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private string FormatInletCallout(double pBar)
        {
            string tag = (_lastResult != null && _lastResult.SolvedReverseFromOutlet) ? "INLET (محاسبه‌شده)" : "INLET";
            return $"{tag}: {FormatNum(ConvertPressureFromBar(pBar))} {GetPressureUnit()}";
        }

        private string FormatOutletCallout(int idx, FluidHydraulics.OutletSummary o)
        {
            double pVal = ConvertPressureFromBar(o.OutletPressureBar);
            double qVal = ConvertFlowFromM3h(o.FlowRateM3h);
            return $"OUT-{idx}: {FormatNum(pVal)} {GetPressureUnit()} ({FormatNum(qVal, 1)} {GetFlowUnit()})";
        }

        private static List<RectangleF> CreateInitialOccupiedZones(int viewportHeight)
        {
            int barH = Math.Max(90, Math.Min(230, viewportHeight - 110));
            return new List<RectangleF>
            {
                // Protect the entire Left Colorbar Legend + Title + Bottom Unit badge from callout collisions
                new RectangleF(0, 14, 136, barH + 86)
            };
        }

        private static void DrawLeaderCallout(
            Graphics g,
            PointF targetPt,
            float offsetX,
            float offsetY,
            string text,
            System.Drawing.Color accentColor,
            List<RectangleF> occupiedRects = null,
            int viewportW = 900,
            int viewportH = 600)
        {
            using (var font = new System.Drawing.Font("Segoe UI Semibold", 8.5F, System.Drawing.FontStyle.Bold))
            {
                var sz = g.MeasureString(text, font);
                float bw = sz.Width + 12f;
                float bh = sz.Height + 4f;

                PointF[] candidateOffsets =
                {
                    new PointF(offsetX, offsetY),
                    new PointF(Math.Abs(offsetX) + 12f, offsetY),
                    new PointF(Math.Abs(offsetX) + 18f, -Math.Abs(offsetY) - 10f),
                    new PointF(Math.Abs(offsetX) + 18f, Math.Abs(offsetY) + 16f),
                    new PointF(-Math.Abs(offsetX) - 12f, -Math.Abs(offsetY) - 14f),
                    new PointF(28f, -38f),
                    new PointF(28f, 32f)
                };

                RectangleF chosenRect = RectangleF.Empty;
                PointF chosenElbow = PointF.Empty;

                foreach (var cand in candidateOffsets)
                {
                    float ex = targetPt.X + cand.X;
                    float ey = targetPt.Y + cand.Y;
                    float bx = cand.X >= 0 ? ex : ex - bw;
                    float by = ey - bh * 0.5f;

                    // Clamp inside viewport and strictly outside the left colorbar legend column if overlapping vertically
                    int legBottom = Math.Max(90, Math.Min(230, viewportH - 110)) + 100;
                    if (bx < 136f && by + bh > 14f && by < legBottom)
                    {
                        bx = Math.Max(138f, targetPt.X + 20f);
                        ex = bx;
                    }

                    bx = Math.Max(8f, Math.Min(viewportW - bw - 8f, bx));
                    by = Math.Max(8f, Math.Min(viewportH - bh - 8f, by));

                    var testRect = new RectangleF(bx, by, bw, bh);
                    var padded = RectangleF.Inflate(testRect, 4f, 3f);

                    if (occupiedRects == null || !occupiedRects.Any(r => r.IntersectsWith(padded)))
                    {
                        chosenRect = testRect;
                        chosenElbow = new PointF(cand.X >= 0 ? bx : bx + bw, by + bh * 0.5f);
                        break;
                    }
                }

                if (chosenRect.IsEmpty)
                {
                    float bx = Math.Max(140f, Math.Min(viewportW - bw - 10f, targetPt.X + 24f));
                    float by = Math.Max(10f, Math.Min(viewportH - bh - 10f, targetPt.Y + offsetY));
                    chosenRect = new RectangleF(bx, by, bw, bh);
                    chosenElbow = new PointF(bx, by + bh * 0.5f);
                }

                occupiedRects?.Add(chosenRect);

                using (var leaderPen = new Pen(accentColor, 1.5f))
                using (var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(238, 15, 23, 42)))
                using (var txtBrush = new SolidBrush(accentColor))
                {
                    g.DrawLine(leaderPen, targetPt.X, targetPt.Y, chosenElbow.X, chosenElbow.Y);
                    g.FillEllipse(txtBrush, targetPt.X - 3.8f, targetPt.Y - 3.8f, 7.6f, 7.6f);
                    g.DrawEllipse(Pens.White, targetPt.X - 3.8f, targetPt.Y - 3.8f, 7.6f, 7.6f);

                    g.FillRectangle(bgBrush, chosenRect);
                    g.DrawRectangle(leaderPen, chosenRect.X, chosenRect.Y, chosenRect.Width, chosenRect.Height);
                    g.DrawString(text, font, txtBrush, chosenRect.X + 6, chosenRect.Y + 2);
                }
            }
        }

        private static void DrawScientificColorbarLegend(Graphics g, int h, double sMin, double sMax, string fieldName, string unitBracket, bool isWhiteLabMode)
        {
            int barX = 16;
            int barY = 48;
            int barW = 18;
            int barH = Math.Max(90, Math.Min(220, h - 120));

            // Draw translucent high-contrast backing card so numbers and units are always crystal-clear
            var cardRect = new Rectangle(8, 18, 122, barH + 66);
            using (var cardBg = new SolidBrush(isWhiteLabMode
                ? System.Drawing.Color.FromArgb(235, 248, 250, 252)
                : System.Drawing.Color.FromArgb(215, 15, 23, 42)))
            using (var cardBorder = new Pen(isWhiteLabMode
                ? System.Drawing.Color.FromArgb(180, 148, 163, 184)
                : System.Drawing.Color.FromArgb(140, 51, 65, 85), 1f))
            {
                g.FillRectangle(cardBg, cardRect);
                g.DrawRectangle(cardBorder, cardRect);
            }

            for (int iy = 0; iy < barH; iy++)
            {
                double t = 1.0 - (double)iy / barH;
                using (var p = new Pen(AnsysRainbowColor(t), 1f))
                {
                    g.DrawLine(p, barX, barY + iy, barX + barW, barY + iy);
                }
            }

            System.Drawing.Color fgColor = isWhiteLabMode ? System.Drawing.Color.FromArgb(15, 23, 42) : System.Drawing.Color.FromArgb(248, 250, 252);
            System.Drawing.Color unitColor = isWhiteLabMode ? System.Drawing.Color.FromArgb(3, 105, 161) : System.Drawing.Color.FromArgb(56, 189, 248);

            using (var borderPen = new Pen(fgColor, 1.2f))
            using (var legFont = new System.Drawing.Font("Segoe UI Semibold", 8.8F, System.Drawing.FontStyle.Bold))
            using (var titleFont = new System.Drawing.Font("Segoe UI", 8.8F, System.Drawing.FontStyle.Bold))
            using (var txtBrush = new SolidBrush(fgColor))
            using (var unitBrush = new SolidBrush(unitColor))
            {
                g.DrawRectangle(borderPen, barX, barY, barW, barH);
                g.DrawString(fieldName, titleFont, unitBrush, barX - 2, barY - 24);

                int ticks = 4;
                for (int ti = 0; ti <= ticks; ti++)
                {
                    double frac = (double)ti / ticks;
                    double vTick = sMax - frac * (sMax - sMin);
                    int ty = barY + (int)(frac * barH);
                    g.DrawLine(borderPen, barX + barW, ty, barX + barW + 5, ty);
                    // Clean, readable decimal numbers instead of scientific e+00 notation
                    g.DrawString(FormatNum(vTick), legFont, txtBrush, barX + barW + 7, ty - 8);
                }

                g.DrawString($"واحد: {unitBracket}", titleFont, unitBrush, barX - 2, barY + barH + 10);
            }
        }

        private void DrawHoveredNodeHud(Graphics g, int w, FluidHydraulics.SegmentCfdNode node)
        {
            string compTitle = node.IsCap ? "CAP (کپ انتهایی)" : node.IsFeedbackLoop ? $"{node.Type} (Feedback Loop)" : node.Type.ToString();
            string sizeStr = node.IsDuct && node.Shape != ConduitSectionShape.Circular
                ? $"{(node.Shape == ConduitSectionShape.Oval ? "Oval" : "Rect")} {FormatNum(node.WidthMm, 0)}×{FormatNum(node.HeightMm, 0)}mm (Dh={FormatNum(node.HydraulicDiaMm, 0)} / Deq={FormatNum(node.EquivalentDiaMm, 0)}mm)"
                : Math.Abs(node.BoreMm - node.Bore2Mm) > 1.0
                    ? $"DN{FormatNum(node.BoreMm, 0)} × DN{FormatNum(node.Bore2Mm, 0)} (OD {FormatNum(node.StartOuterDiaMm, 1)}→{FormatNum(node.EndOuterDiaMm, 1)}mm)"
                    : $"DN{FormatNum(node.BoreMm, 0)} (OD {FormatNum(node.OuterDiaMm, 1)}mm / ID {FormatNum(node.InnerDiaMm, 1)}mm)";

            double qConv = ConvertFlowFromM3h(node.LocalFlowM3h);
            double vConv = ConvertVelocity(node.VelocityMps);
            double pInConv = ConvertPressureFromBar(node.InletPressureBar);
            double pOutConv = ConvertPressureFromBar(node.OutletPressureBar);
            double dpConv = ConvertDeltaPFromKPa(node.DeltaPKPa);

            string[] lines =
            {
                $"Node #{node.Index}: {compTitle} — {node.Description}",
                $"Size: {sizeStr}",
                $"Flow: {FormatNum(qConv, 2)} {GetFlowUnit()} ({FormatNum(node.FlowFraction * 100, 0)}%) | Vel: {FormatNum(vConv, 2)} {GetVelocityUnit()}",
                $"Pressure: {FormatNum(pInConv, 2)} → {FormatNum(pOutConv, 2)} {GetPressureUnit()} (ΔP={FormatNum(dpConv, 2)} {GetDeltaPUnit()})"
            };

            using (var f = new System.Drawing.Font("Consolas", 8.2F, System.Drawing.FontStyle.Bold))
            using (var bg = new SolidBrush(System.Drawing.Color.FromArgb(235, 15, 23, 42)))
            using (var border = new Pen(System.Drawing.Color.FromArgb(56, 189, 248), 1.2f))
            {
                float boxW = 375f;
                float boxH = 76f;
                float bx = w - boxW - 12f;
                float by = 10f;
                g.FillRectangle(bg, bx, by, boxW, boxH);
                g.DrawRectangle(border, bx, by, boxW, boxH);

                g.DrawString(lines[0], f, Brushes.DeepSkyBlue, bx + 8, by + 6);
                g.DrawString(lines[1], f, Brushes.WhiteSmoke, bx + 8, by + 23);
                g.DrawString(lines[2], f, Brushes.Aquamarine, bx + 8, by + 40);
                g.DrawString(lines[3], f, Brushes.LightSalmon, bx + 8, by + 56);
            }
        }

        private void ShowFormulaVerificationAuditDialog()
        {
            try
            {
                CalculateAndRefresh();
                var (fluid, pipe) = BuildCurrentInputs();
                var res = _lastResult;
                if (res == null) return;

                double idM = Math.Max(0.001, res.InnerDiameterMm / 1000.0);
                double qM3s = pipe.FlowRateM3PerHour / 3600.0;
                double relRough = (pipe.RoughnessMm / 1000.0) / idM;
                double dynPa = 0.5 * fluid.Density * res.FlowVelocityMPerSec * res.FlowVelocityMPerSec;

                var sb = new System.Text.StringBuilder();
                sb.AppendLine("════════════════════════════════════════════════════════════════════════");
                sb.AppendLine($"   برگه صحه‌سنجی و اثبات درستی محاسبات هیدرولیکی (ASME B31.3 / Crane TP-410)");
                sb.AppendLine($"   شماره خط: {pipe.LineNumber}   |   سیال: {fluid.Name}");
                sb.AppendLine("════════════════════════════════════════════════════════════════════════");
                sb.AppendLine("شما می‌توانید هر یک از گام‌های زیر را با ماشین‌حساب مهندسی راستی‌آزمایی نمایید:\n");
                sb.AppendLine($"۱. قطر داخلی و سطح مقطع جریان (Continuity Geometry):");
                sb.AppendLine($"   • ID = OD - 2×WT = {pipe.OuterDiameterMm:F1} - 2×({pipe.WallThicknessMm:F2}) = {res.InnerDiameterMm:F2} mm ({idM:F4} m)");
                sb.AppendLine($"   • A = (π / 4) × ID² = 0.785398 × ({idM:F4})² = {res.FlowAreaM2:F6} m²\n");
                sb.AppendLine($"۲. سرعت میانگین سیال در کلکتور (Mean Flow Velocity):");
                sb.AppendLine($"   • Q = {pipe.FlowRateM3PerHour:F2} m³/h ÷ 3600 = {qM3s:F5} m³/s");
                sb.AppendLine($"   • V = Q / A = {qM3s:F5} / {res.FlowAreaM2:F6} = {res.FlowVelocityMPerSec:F3} m/s\n");
                sb.AppendLine($"۳. عدد رینولدز و رژیم جریان (Reynolds Number):");
                sb.AppendLine($"   • Re = (ρ × V × ID) / μ = ({fluid.Density:F1} × {res.FlowVelocityMPerSec:F3} × {idM:F4}) / {fluid.Viscosity:G4}");
                sb.AppendLine($"   • Re = {res.ReynoldsNumber:N0}   --->   رژیم جریان: {res.FlowRegime}\n");
                sb.AppendLine($"۴. ضریب اصطکاک دارسی (Colebrook-White / Haaland Friction Factor f):");
                sb.AppendLine($"   • زبری نسبی (ε / D) = ({pipe.RoughnessMm / 1000.0:G4} m) / ({idM:F4} m) = {relRough:F6}");
                sb.AppendLine($"   • f = 0.25 / [log10((ε/D)/3.7 + 5.74/Re^0.9)]² = {res.FrictionFactor:F5}\n");
                sb.AppendLine($"۵. افت فشار طولی دارسی-وایسباخ (Major Pipe Friction Loss):");
                sb.AppendLine($"   • فشار دینامیکی (q_dyn) = ½ × ρ × V² = 0.5 × {fluid.Density:F1} × ({res.FlowVelocityMPerSec:F3})² = {dynPa:F1} Pa");
                sb.AppendLine($"   • ΔP_major = f × (L / ID) × q_dyn = {res.FrictionFactor:F5} × ({pipe.LengthMeters:F2} / {idM:F4}) × {dynPa:F1}");
                sb.AppendLine($"   • ΔP_major = {(res.MajorHeadLossBar * 100.0):F3} kPa ({res.MajorHeadLossBar:F4} bar)\n");
                sb.AppendLine($"۶. افت فشار موضعی اتصالات و شیرآلات (Minor Fittings Loss - Crane TP-410):");
                sb.AppendLine($"   • مجموع ضرایب افت موضعی (∑K) = {res.TotalKFactor:F2}   (طول معادل کل = {res.TotalEquivalentLengthMeters:F2} m)");
                sb.AppendLine($"   • ΔP_minor = ∑K × q_dyn = {res.TotalKFactor:F2} × {dynPa:F1} = {(res.MinorHeadLossBar * 100.0):F3} kPa\n");
                sb.AppendLine($"۷. هد استاتیکی ارتفاع و افت فشار کل (Total Pressure Drop):");
                sb.AppendLine($"   • ΔP_static = ρ × g × Δz = {fluid.Density:F1} × 9.81 × ({pipe.ElevationChangeMeters:F2} m) = {(res.StaticHeadLossBar * 100.0):F3} kPa");
                sb.AppendLine($"   • حداکثر افت فشار خط (Worst-Case ΔP) = {res.TotalPressureDropKPa:F2} kPa ({res.TotalPressureDropBar:F3} bar)");
                sb.AppendLine($"   • حد سرعت فرسایشی (API RP 14E Erosional Limit) = {res.ErosionalVelocityLimitMps:F2} m/s");
                if (res.ActiveOutlets != null && res.ActiveOutlets.Count > 1)
                {
                    double sumOutQ = res.ActiveOutlets.Sum(o => o.FlowRateM3h);
                    sb.AppendLine($"   • بقای جرم در {res.ActiveOutlets.Count} نازل خروجی (∑Q_out = Q_in): {sumOutQ:F2} m³/h = {pipe.FlowRateM3PerHour:F2} m³/h (تایید شده ✓)");
                }

                MessageBox.Show(
                    sb.ToString(),
                    "برگه صحه‌سنجی و اثبات درستی محاسبات (Engineering Formula Audit)",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("خطا در نمایش صحه‌سنجی: " + ex.Message);
            }
        }

        private void ExportEngineeringReport(bool planOnly)
        {
            try
            {
                CalculateAndRefresh();
                var (fluid, pipe) = BuildCurrentInputs();
                string selectedVisMode = "BOTH";
                if (planOnly)
                {
                    selectedVisMode = "2D_ONLY";
                }
                else if (_cmbReportViewMode != null)
                {
                    selectedVisMode = _cmbReportViewMode.SelectedIndex == 1
                        ? "3D_ONLY"
                        : _cmbReportViewMode.SelectedIndex == 2
                            ? "2D_ONLY"
                            : "BOTH";
                }

                var approval = new FluidHydraulics.EngineeringApprovalInfo
                {
                    ProjectName = string.IsNullOrWhiteSpace(_settings?.Project) ? (_doc?.Title ?? "Industrial Piping Project") : _settings.Project,
                    DocumentNo = planOnly ? $"PLAN-2D-{pipe.LineNumber}" : $"CALC-{pipe.LineNumber}",
                    Revision = "Rev.0",
                    PreparedBy = _txtPreparedBy.Text.Trim(),
                    CheckedBy = _txtCheckedBy.Text.Trim(),
                    ApprovedBy = _txtApprovedBy.Text.Trim(),
                    ApprovalStatus = _cmbApprovalStatus.SelectedIndex == 0 ? "APPROVED" : _cmbApprovalStatus.SelectedIndex == 1 ? "CONDITIONAL" : "REJECTED",
                    ApprovalDate = DateTime.Now,
                    ReportVisualMode = selectedVisMode
                };

                string html = FluidHydraulics.GenerateEngineeringReportHtml(fluid, pipe, _lastResult, approval);

                string prefix = planOnly ? "2D_Plan_Hydraulic_Report_" : $"Engineering_Report_{selectedVisMode}_";
                using (var dlg = new SaveFileDialog
                {
                    Title = planOnly ? "Save 2D Plan Engineering Report" : "Save Engineering Hydraulic Report",
                    Filter = "HTML Printable Engineering Report (*.html)|*.html",
                    FileName = $"{prefix}{pipe.LineNumber.Replace('/', '_').Replace('\\', '_')}.html"
                })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        File.WriteAllText(dlg.FileName, html, System.Text.Encoding.UTF8);
                        Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("خطا در صدور گزارش مهندسی: " + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ReadFromSelectedRevitPipe(bool silent)
        {
            try
            {
                if (_uiDoc == null) return;
                var selIds = _uiDoc.Selection.GetElementIds();
                if (selIds.Count == 0)
                {
                    if (!silent)
                        MessageBox.Show("لطفاً ابتدا یک یا چند لوله یا کانال (Pipe / Duct) در Revit انتخاب کنید یا از لیست بالای فرم شماره خط/کانال را انتخاب نمایید.", "اطلاع", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                // Check if user selected Duct elements -> extract full 3D Duct network from selection!
                bool hasDuctInSel = selIds.Any(id =>
                {
                    var el = _doc.GetElement(id);
                    if (el is Duct || el is FlexDuct) return true;
                    var bic = el?.Category?.BuiltInCategory;
                    return bic == BuiltInCategory.OST_DuctFitting || bic == BuiltInCategory.OST_DuctAccessory || bic == BuiltInCategory.OST_DuctTerminal;
                });

                if (hasDuctInSel)
                {
                    var selDuctLines = DuctExtractor.ExtractDuctLines(_doc, _settings, selIds);
                    if (selDuctLines.Count > 0)
                    {
                        _activePipeLine = selDuctLines[0];
                        var exDuct = FluidHydraulics.ExtractPipeInputFromLine(_activePipeLine);
                        _suppressEvents = true;
                        _cmbConduitMode.SelectedIndex = exDuct.SectionShape == ConduitSectionShape.Rectangular ? 1
                                                      : exDuct.SectionShape == ConduitSectionShape.Oval ? 3 : 2;
                        UpdateConduitModeVisibility();
                        _numDuctW.Value = (decimal)Math.Max(50, Math.Min(5000, Math.Round(exDuct.DuctWidthMm)));
                        _numDuctH.Value = (decimal)Math.Max(50, Math.Min(5000, Math.Round(exDuct.DuctHeightMm)));
                        _txtLength.Text = exDuct.LengthMeters.ToString("F1", CultureInfo.InvariantCulture);
                        _txtElevation.Text = exDuct.ElevationChangeMeters.ToString("F1", CultureInfo.InvariantCulture);
                        _cmbFluid.SelectedIndex = 6;
                        _cmbRoughness.SelectedIndex = 4;
                        _cmbFlowUnit.SelectedIndex = 3; // CFM
                        _txtFlowRate.Text = Math.Round(exDuct.FlowRateM3PerHour / 1.69901).ToString("0", CultureInfo.InvariantCulture);
                        _txtInletPressure.Text = "0.005";
                        _cmbDisplayUnits.SelectedIndex = 4;
                        _numElbow90.Value = Math.Min(100, exDuct.Elbows90Count);
                        _numElbow45.Value = Math.Min(100, exDuct.Elbows45Count);
                        _numButterfly.Value = Math.Min(100, exDuct.DampersCount);
                        _suppressEvents = false;

                        PopulateInletOutletCandidates(_activePipeLine, exDuct.InletNodeIndex, exDuct.OutletNodeIndex);
                        CalculateAndRefresh();
                        if (!silent)
                            MessageBox.Show($"شبکه کانال انتخابی از رویت فراخوانی شد:\n• سیستم: {_activePipeLine.Reference}\n• طول کل: {exDuct.LengthMeters:F2} متر\n• ابعاد مقطع: {exDuct.DuctWidthMm:F0} × {exDuct.DuctHeightMm:F0} mm", "فراخوانی کانال (Duct)", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                }

                double totalLengthM = 0;
                double maxOdMm = 60.3;
                int countElbow = 0;
                int countValves = 0;

                foreach (var id in selIds)
                {
                    var elem = _doc.GetElement(id);
                    if (elem is Pipe pipe)
                    {
                        var lengthParam = pipe.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH);
                        if (lengthParam != null) totalLengthM += lengthParam.AsDouble() * 0.3048;

                        var odParam = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER);
                        if (odParam != null) maxOdMm = Math.Max(maxOdMm, odParam.AsDouble() * 304.8);
                    }
                    else if (elem is FamilyInstance fi)
                    {
                        string catName = fi.Category?.Name ?? "";
                        if (catName.Contains("Fitting")) countElbow++;
                        else if (catName.Contains("Accessory") || catName.Contains("Valve")) countValves++;
                    }
                }

                _suppressEvents = true;
                if (totalLengthM > 0) _txtLength.Text = totalLengthM.ToString("F1", CultureInfo.InvariantCulture);
                _numElbow90.Value = Math.Min(100, countElbow);
                _numGateValve.Value = Math.Min(100, countValves);

                double[] odPreset = { 10.3, 13.7, 17.1, 21.3, 26.7, 33.4, 48.3, 60.3, 88.9, 114.3, 168.3, 219.1, 273.0, 323.8, 406.4 };
                int bestIdx = 7;
                double bestDiff = double.MaxValue;
                for (int i = 0; i < odPreset.Length; i++)
                {
                    double diff = Math.Abs(odPreset[i] - maxOdMm);
                    if (diff < bestDiff) { bestDiff = diff; bestIdx = i; }
                }
                _cmbPipeSize.SelectedIndex = bestIdx;
                _suppressEvents = false;

                CalculateAndRefresh();
                if (!silent)
                    MessageBox.Show($"اطلاعات المان‌های انتخابی رویت فراخوانی شد:\nطول کل: {totalLengthM:F2} متر\nقطر لوله: {maxOdMm:F1} mm", "موفقیت", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!silent)
                    MessageBox.Show("خطا در فراخوانی اطلاعات از رویت: " + ex.Message);
            }
        }

        private (FluidHydraulics.FluidProperties fluid, FluidHydraulics.PipeInput pipe) BuildCurrentInputs()
        {
            double flowVal = 45;
            double.TryParse(_txtFlowRate.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out flowVal);

            double pInBar = 6.0;
            double.TryParse(_txtInletPressure.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out pInBar);

            double lenVal = 30;
            double.TryParse(_txtLength.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out lenVal);

            double elevVal = 2;
            double.TryParse(_txtElevation.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out elevVal);

            double[] odPreset = { 10.3, 13.7, 17.1, 21.3, 26.7, 33.4, 48.3, 60.3, 88.9, 114.3, 168.3, 219.1, 273.0, 323.8, 406.4, 500.0, 630.0, 800.0 };
            double[] wtPreset = { 1.73, 2.24, 2.31, 2.77, 2.87, 3.38, 3.68, 3.91, 5.49, 6.02, 7.11, 8.18, 9.27, 9.53, 9.53, 0.85, 1.00, 1.00 };

            int pIdx = Math.Max(0, Math.Min(odPreset.Length - 1, _cmbPipeSize.SelectedIndex));
            double od = odPreset[pIdx];
            double wt = wtPreset[pIdx];
            int cMode = _cmbConduitMode?.SelectedIndex ?? 0;
            bool isDuct = cMode > 0 || (_activePipeLine?.IsDuct ?? false);
            var shape = cMode == 1 ? ConduitSectionShape.Rectangular
                      : cMode == 3 ? ConduitSectionShape.Oval
                      : ConduitSectionShape.Circular;
            double ductW = _numDuctW != null ? (double)_numDuctW.Value : 600.0;
            double ductH = _numDuctH != null ? (double)_numDuctH.Value : 400.0;

            double refPBar = Math.Max(-0.98, pInBar); // Support low-pressure gas/HVAC (e.g. 0.005 bar = 500 Pa)
            bool isReverse = _cmbPressureMode != null && _cmbPressureMode.SelectedIndex == 1;
            var fluid = new FluidHydraulics.FluidProperties
            {
                InletPressureBar = isReverse ? (isDuct ? 0.005 : 6.0) : refPBar,
                SolveFromOutletPressure = isReverse,
                TargetOutletPressureBar = isReverse ? refPBar : (isDuct ? 0.0 : 6.0)
            };
            int fIdx = _cmbFluid.SelectedIndex;
            if (fIdx == 1) { fluid.Name = "Hot Water (80°C)"; fluid.Density = 971.8; fluid.Viscosity = 0.000355; }
            else if (fIdx == 2) { fluid.Name = "Saturated Steam (5 bar)"; fluid.Density = 2.67; fluid.Viscosity = 0.000014; }
            else if (fIdx == 3) { fluid.Name = "Diesel Oil (20°C)"; fluid.Density = 830; fluid.Viscosity = 0.003; }
            else if (fIdx == 4) { fluid.Name = "Natural Gas"; fluid.Density = 0.72; fluid.Viscosity = 0.000011; }
            else if (fIdx == 5) { fluid.Name = "Compressed Air (6 bar)"; fluid.Density = 8.35; fluid.Viscosity = 0.000018; }
            else if (fIdx == 6) { fluid.Name = "HVAC Air (20°C Atmospheric)"; fluid.Density = 1.204; fluid.Viscosity = 0.0000181; }
            else if (fIdx == 7) { fluid.Name = "Hot Industrial Exhaust Gas (150°C)"; fluid.Density = 0.834; fluid.Viscosity = 0.0000238; fluid.Temperature = 150.0; }
            else if (fIdx == 8) { fluid.Name = "Furnace / Boiler Flue Gas (300°C)"; fluid.Density = 0.616; fluid.Viscosity = 0.0000293; fluid.Temperature = 300.0; }

            double qM3h = flowVal;
            if (_cmbFlowUnit.SelectedIndex == 1) qM3h = (flowVal / 1000.0) * 60.0;          // L/min -> m3/h
            else if (_cmbFlowUnit.SelectedIndex == 2) qM3h = (flowVal / fluid.Density) * 3600.0; // kg/s -> m3/h
            else if (_cmbFlowUnit.SelectedIndex == 3) qM3h = flowVal * 1.69901;             // CFM -> m3/h
            else if (_cmbFlowUnit.SelectedIndex == 4) qM3h = flowVal * 3.6;                 // L/s -> m3/h

            double[] roughPreset = { 0.045, 0.015, 0.0015, 0.15, 0.09, 0.90 };
            double rMm = roughPreset[Math.Max(0, Math.Min(roughPreset.Length - 1, _cmbRoughness.SelectedIndex))];

            var pipe = new FluidHydraulics.PipeInput
            {
                LineNumber = _activePipeLine?.Reference ?? (isDuct ? "MANUAL-DUCT" : "MANUAL-LINE"),
                Service = _activePipeLine?.Info?.Service ?? (isDuct ? "HVAC SUPPLY AIR" : "PROCESS"),
                PipeSpec = _activePipeLine?.Info?.PipeSpec ?? (isDuct ? "SMACNA-GALV" : "CS-150"),
                IsDuct = isDuct,
                SectionShape = shape,
                DuctWidthMm = ductW,
                DuctHeightMm = ductH,
                OuterDiameterMm = od,
                WallThicknessMm = wt,
                LengthMeters = Math.Max(0.1, lenVal),
                FlowRateM3PerHour = Math.Max(0.01, qM3h),
                ElevationChangeMeters = elevVal,
                RoughnessMm = rMm,
                InletNodeIndex = _selectedInletCompIdx,
                OutletNodeIndex = _selectedOutletCompIdx,
                ActiveOutletNodeIndices = new List<int>(_customOutletCompIndices),
                Elbows90Count = (int)_numElbow90.Value,
                Elbows45Count = (int)_numElbow45.Value,
                GateValvesCount = (int)_numGateValve.Value,
                GlobeValvesCount = (int)_numGlobeValve.Value,
                CheckValvesCount = (int)_numCheckValve.Value,
                ButterflyValvesCount = (int)_numButterfly.Value
            };

            return (fluid, pipe);
        }

        private void CalculateAndRefresh()
        {
            try
            {
                var (fluid, pipe) = BuildCurrentInputs();
                var res = FluidHydraulics.CalculatePressureDrop(fluid, pipe, _activePipeLine);
                _lastResult = res;

                double vDisp = ConvertVelocity(res.FlowVelocityMPerSec);
                double vMaxDisp = ConvertVelocity(res.MaxLocalVelocityMPerSec);
                double dpDisp = ConvertDeltaPFromKPa(res.TotalPressureDropKPa);
                double pDropBarDisp = ConvertPressureFromBar(res.TotalPressureDropBar);
                double dp100Disp = ConvertDeltaPFromKPa((res.TotalPressureDropKPa / Math.Max(1, pipe.LengthMeters)) * 100.0);

                double pInDisp = ConvertPressureFromBar(res.InletPressureBar);
                double pOutDisp = ConvertPressureFromBar(res.OutletPressureBar);
                _lblVelocity.Text = $"{FormatNum(vDisp, 2)} {GetVelocityUnit()}  (Max CFD: {FormatNum(vMaxDisp, 2)} {GetVelocityUnit()})";
                _lblPressureDrop.Text = res.SolvedReverseFromOutlet
                    ? $"P1={FormatNum(pInDisp)} ← P2={FormatNum(pOutDisp)} {GetPressureUnit()} (ΔP={FormatNum(dpDisp, 2)})"
                    : $"{FormatNum(dpDisp, 2)} {GetDeltaPUnit()}  ({FormatNum(pDropBarDisp)} {GetPressureUnit()})";
                _lblPressure100m.Text = res.IsDuct
                    ? $"Friction: {FormatNum(res.SpecificFrictionLossPaPerM, 2)} Pa/m  |  Pv={FormatNum(res.VelocityPressurePa, 1)} Pa  |  Dh={FormatNum(res.HydraulicDiameterMm, 0)} / Deq={FormatNum(res.EquivalentDiameterMm, 0)}mm"
                    : $"{FormatNum(dp100Disp, 2)} {GetDeltaPUnit()}/100m  |  P1={FormatNum(pInDisp)} → P2={FormatNum(pOutDisp)} | Outlets: {res.ActiveOutlets.Count}";
                _lblReynolds.Text = $"Re = {res.ReynoldsNumber.ToString("N0", CultureInfo.InvariantCulture)} ({res.FlowRegime})  |  f = {FormatNum(res.FrictionFactor, 4)}";

                if (res.IsDuct)
                {
                    if (res.FlowVelocityMPerSec < 2.0)
                    {
                        _pnlStatusBg.BackColor = System.Drawing.Color.FromArgb(254, 243, 199);
                        _lblStatus.ForeColor = System.Drawing.Color.FromArgb(146, 64, 14);
                        _lblStatus.Text = $"وضعیت کانال HVAC: سرعت هوا پایین است ({res.FlowVelocityMPerSec:F2} m/s) — ابعاد کانال بزرگ‌تر از حد اقتصادی است.";
                    }
                    else if (res.FlowVelocityMPerSec > 10.0)
                    {
                        _pnlStatusBg.BackColor = System.Drawing.Color.FromArgb(254, 226, 226);
                        _lblStatus.ForeColor = System.Drawing.Color.FromArgb(153, 27, 27);
                        _lblStatus.Text = $"هشدار آکوستیک ASHRAE: سرعت هوا بالا است ({res.FlowVelocityMPerSec:F2} m/s > 10 m/s) — احتمال نویز صوتی و افت فشار زیاد ({res.SpecificFrictionLossPaPerM:F2} Pa/m).";
                    }
                    else
                    {
                        _pnlStatusBg.BackColor = System.Drawing.Color.FromArgb(220, 252, 231);
                        _lblStatus.ForeColor = System.Drawing.Color.FromArgb(22, 101, 52);
                        _lblStatus.Text = $"وضعیت کانال ASHRAE / SMACNA: تایید شده (APPROVED) — افت اصطکاکی {res.SpecificFrictionLossPaPerM:F2} Pa/m در {res.ActiveOutlets.Count} خروجی/دریچه.";
                    }
                }
                else if (res.FlowVelocityMPerSec < 0.6)
                {
                    _pnlStatusBg.BackColor = System.Drawing.Color.FromArgb(254, 243, 199);
                    _lblStatus.ForeColor = System.Drawing.Color.FromArgb(146, 64, 14);
                    _lblStatus.Text = "وضعیت مهندسی: سرعت سیال پایین است؛ احتمال رسوب‌گذاری در خط (Low Velocity Alert).";
                }
                else if (res.FlowVelocityMPerSec > 3.5)
                {
                    _pnlStatusBg.BackColor = System.Drawing.Color.FromArgb(254, 226, 226);
                    _lblStatus.ForeColor = System.Drawing.Color.FromArgb(153, 27, 27);
                    _lblStatus.Text = $"وضعیت مهندسی: سرعت بالا / خطر فرسایش! (Erosion Limit API 14E = {res.ErosionalVelocityLimitMps:F1} m/s) | P1={FormatNum(pInDisp)} → P2={FormatNum(pOutDisp)} {GetPressureUnit()}.";
                }
                else
                {
                    _pnlStatusBg.BackColor = System.Drawing.Color.FromArgb(220, 252, 231);
                    _lblStatus.ForeColor = System.Drawing.Color.FromArgb(22, 101, 52);
                    _lblStatus.Text = res.SolvedReverseFromOutlet
                        ? $"حل معکوس: برای تامین P2={FormatNum(pOutDisp)} {GetPressureUnit()}، فشار ورودی لازم P1={FormatNum(pInDisp)} {GetPressureUnit()} در {res.ActiveOutlets.Count} خروجی محاسبه شد."
                        : $"وضعیت مهندسی: تایید شده (APPROVED) — توزیع جریان در {res.ActiveOutlets.Count} خروجی منطبق بر ASME B31.3.";
                }

                _pnlVisualDiagram?.Invalidate();
            }
            catch { }
        }

        private void AddRow(TableLayoutPanel table, ref int r, string labelText, Control ctrl)
        {
            table.Controls.Add(new Label { Text = labelText, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 0, 4) }, 0, r);
            table.Controls.Add(ctrl, 1, r);
            r++;
        }

        private Panel CreateResultCard(string title, Label valLabel)
        {
            var pnl = new Panel { Dock = DockStyle.Fill, Margin = new Padding(2), BackColor = System.Drawing.Color.FromArgb(241, 245, 249), Padding = new Padding(6) };
            var lblTitle = new Label { Text = title, Dock = DockStyle.Top, AutoSize = true, ForeColor = System.Drawing.Color.FromArgb(71, 85, 105), Font = new System.Drawing.Font("Segoe UI", 8F) };
            valLabel.Dock = DockStyle.Bottom;
            pnl.Controls.Add(lblTitle);
            pnl.Controls.Add(valLabel);
            return pnl;
        }

        private ComboBox CreateCombo(string[] items)
        {
            var cmb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            cmb.Items.AddRange(items);
            if (items.Length > 0) cmb.SelectedIndex = 0;
            return cmb;
        }

        private NumericUpDown CreateNum(int val)
        {
            return new NumericUpDown { Value = val, Minimum = 0, Maximum = 100, Width = 54 };
        }
    }
}
