using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Main WinForms application window for AVEVA PDMS 12.1 SP4, AVEVA E3D 2.10/3.1, and Standalone mode.
    /// Implements all 119 pipe support standards from P0206-000000-VFR-DRW-PD-001 (Pages 1-143).
    /// </summary>
    public class MainSupportForm : Form
    {
        private readonly IHostBridge _host;
        private readonly StandardSupportRepository _repo;
        private readonly SupportGeometryBuilder _builder;
        private readonly SupportConfig _config;
        private readonly SupportMtoLedger _mtoLedger;
        private readonly string _configPath;

        private PipeContext _pipe = new PipeContext();
        private SupportStandardDef _selectedStd;
        private bool _suppressUpdate;
        private Vector3D? _lastBuiltPos;

        // Left: Catalog Explorer
        private ComboBox _cmbCategory;
        private TextBox _txtSearch;
        private ListView _lvStandards;
        private Label _lblCount;

        // Top-Right: Pipe Context (Auto-read from CE + 3D Placement)
        private Button _btnReadCe;
        private Button _btnPick3DPoint;
        private CheckBox _chkAutoFollow;
        private CheckBox _chkShow3DAid;
        private CheckBox _chkFast3DModel;
        private Button _btnFastOrbit;
        private bool _fastOrbitActive;
        private NumericUpDown _numSlideStep;
        private Button _btnMoveLast;
        private Button _btnRotLast;
        private TextBox _txtPipeName;
        private ComboBox _cmbNps;
        private NumericUpDown _numOd;
        private NumericUpDown _numInsu;
        private TextBox _txtPosE;
        private TextBox _txtPosN;
        private TextBox _txtPosU;
        private TextBox _txtDirE;
        private TextBox _txtDirN;
        private TextBox _txtDirU;
        private Label _lblPipeStatus;

        // Middle-Right: Support Parameters & Coding
        private ComboBox _cmbZone;
        private TextBox _txtAreaNo;
        private TextBox _txtSerialNo;
        private CheckBox _chkAutoIncSerial;
        private ComboBox _cmbSubType;
        private ComboBox _cmbFieldMethod;
        private ComboBox _cmbMatl;
        private ComboBox _cmbShoeHeight;
        private CheckBox _chkLongShoe;
        private CheckBox _chkReinfPad;
        private CheckBox _chkCreateAtta;
        private Label _lblHeightH;
        private NumericUpDown _numH;
        private NumericUpDown _numA;
        private NumericUpDown _numB;
        private NumericUpDown _numRot;
        private NumericUpDown _numRoll;
        private ComboBox _cmbMotherPipe;
        private ComboBox _cmbMemberOverride;

        // Manual Parameter Overrides (0 = Auto from P0206 PDF Table)
        private NumericUpDown _numOvrH;
        private NumericUpDown _numOvrL;
        private NumericUpDown _numOvrW;
        private NumericUpDown _numOvrT;
        private NumericUpDown _numOvrGap;
        private ComboBox _cmbTrunnionOverride;

        // Live Tag, Smart Tagging Mode, Engineering Info, Schematic & Script Preview
        private ComboBox _cmbTagMode;
        private TextBox _txtLiveTag;
        private Button _btnNextFreeSerial;
        private CheckBox _chkAutoAreaFromPipe;
        private Button _btnToggle3DTags;
        private Button _btnSafeDeleteSuppAtta;
        private bool _3dTagsVisible;
        private LineClassColorForm _nwdColorForm;
        private PdmsIfcExportForm _ifcExportForm;
        private AttaAutoSupportForm _attaAutoForm;
        private Label _lblStdInfo;
        private Label _lblWarnings;
        private SupportSchematicControl _schematic;
        private TextBox _txtScriptPreview;
        private Label _lblFooterStatus;
        private MtoReportForm _mtoForm;
        private Button _btnCreateMain;
        private Button _btnEditSupportTop;
        private Button _btnEditSupportBottom;
        private Button _btnExitEditMode;
        private bool _isEditingExistingInstance;
        private string _editingStruRef = "";
        private string _editingAttaRef = "";
        private string _editingOrigTag = "";

        public MainSupportForm(IHostBridge host, string configPath)
        {
            _host = host;
            _configPath = configPath;
            _repo = new StandardSupportRepository();
            _builder = new SupportGeometryBuilder(_repo);
            _config = SupportConfig.LoadOrDefault(configPath);
            string mtoDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VfrPipeSupport");
            string hostKey = "Standalone";
            if (_host != null && !string.IsNullOrEmpty(_host.HostName))
            {
                if (_host.HostName.IndexOf("Revit", StringComparison.OrdinalIgnoreCase) >= 0) hostKey = "Revit";
                else if (_host.IsE3d) hostKey = "E3D";
                else if (_host.IsConnected) hostKey = "PDMS";
            }
            string mtoStore = Path.Combine(mtoDir, "MtoLedger_" + hostKey + ".txt");
            _mtoLedger = new SupportMtoLedger(mtoStore);

            InitializeUi();
            PopulateLookups();
            RefreshStandardList();

            // Auto-read selected Pipe / Line / Size / Direction on startup for ALL connected hosts (PDMS, E3D, Revit)
            if (_host.IsConnected)
            {
                string initMsg;
                PipeContext pre = _host.ReadCurrentPipe(out initMsg);
                if (pre != null)
                {
                    _pipe = pre;
                    SetStatus(initMsg);
                }
                else if (!string.IsNullOrEmpty(initMsg))
                {
                    SetStatus(initMsg);
                }
            }

            BindPipeContextToUi();

            if (_lvStandards.Items.Count > 0)
                _lvStandards.Items[0].Selected = true;

            RefreshZones();
            UpdatePreview();

            // If user launched the plugin in PDMS/E3D while an existing VFR Support STRU/element is selected as CE,
            // automatically load that support into Edit Mode right away!
            var editHost = _host as ISupportEditHost;
            if (editHost != null)
            {
                editHost.ExistingSupportLoadedForEdit += OnHostExistingSupportLoaded;
                if (_host.IsConnected)
                    TryLoadSelectedSupportFromHost(false);
            }

            // Subscribe to live pipe selection / 3D point pick notifications from PDMS/E3D
            if (_host != null && _host.IsConnected)
            {
                _host.ActivePipeChanged += OnHostActivePipeChanged;
                if (_chkAutoFollow != null && _chkAutoFollow.Checked)
                    _host.SetLiveTracking(true);
            }

            FormClosing += (s, e) =>
            {
                // When temporarily pausing modal ShowDialog() for an external host pick (Revit PickObject),
                // keep subscriptions intact so the form resumes seamlessly with full state preserved.
                if (DialogResult == DialogResult.Retry && (_host is IExternalPickHost))
                    return;

                if (editHost != null)
                {
                    editHost.CancelSupportEditPick();
                    editHost.ExistingSupportLoadedForEdit -= OnHostExistingSupportLoaded;
                }

                if (_host != null)
                {
                    _host.SetLiveTracking(false);
                    _host.ClearPlacementAid();
                    _host.ActivePipeChanged -= OnHostActivePipeChanged;
                }
            };
        }

        private void InitializeUi()
        {
            Text = string.Format("Piping Tools — Standard Pipe Support Studio (P0206-VFR) | {0}", _host.HostName);
            Size = new Size(1280, 868);
            MinimumSize = new Size(1080, 740);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);
            BackColor = VfrBrandingBar.CanvasLight;

            // ================= MODERN EXECUTIVE HEADER BAR =================
            var appHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = VfrBrandingBar.SlateDark,
                Padding = new Padding(14, 0, 14, 0)
            };
            appHeader.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.AccentCyan, 3))
                    e.Graphics.DrawLine(p, 0, appHeader.Height - 2, appHeader.Width, appHeader.Height - 2);
            };
            appHeader.Controls.Add(new Label
            {
                Text = "■  PIPING TOOLS  |  Standard Pipe Support Generator (119 Standards — P0206-VFR)",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 12)
            });
            appHeader.Controls.Add(new Label
            {
                Text = _host.HostName ?? "Standalone",
                ForeColor = Color.FromArgb(186, 230, 253),
                BackColor = Color.FromArgb(30, 58, 138),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                AutoSize = false,
                Size = new Size(185, 22),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(appHeader.Width - 200, 11)
            });

            var mainSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 395,
                FixedPanel = FixedPanel.Panel1,
                Padding = new Padding(6),
                BackColor = VfrBrandingBar.CanvasLight
            };

            // ================= LEFT PANEL: CATALOG =================
            var leftTop = new TableLayoutPanel { Dock = DockStyle.Top, Height = 64, ColumnCount = 2, Padding = new Padding(2) };
            leftTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 75));
            leftTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _cmbCategory = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbCategory.SelectedIndexChanged += (s, e) => RefreshStandardList();

            _txtSearch = new TextBox { Dock = DockStyle.Fill };
            _txtSearch.TextChanged += (s, e) => RefreshStandardList();

            leftTop.Controls.Add(new Label { Text = "Category:", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
            leftTop.Controls.Add(_cmbCategory, 1, 0);
            leftTop.Controls.Add(new Label { Text = "Search:", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
            leftTop.Controls.Add(_txtSearch, 1, 1);

            _lvStandards = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HideSelection = false,
                MultiSelect = false
            };
            _lvStandards.Columns.Add("Code", 68);
            _lvStandards.Columns.Add("Pg", 36);
            _lvStandards.Columns.Add("Size Range", 85);
            _lvStandards.Columns.Add("Description", 210);
            _lvStandards.SelectedIndexChanged += OnStandardSelected;

            _lblCount = new Label { Dock = DockStyle.Bottom, Height = 22, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.DimGray };

            mainSplit.Panel1.Controls.Add(_lvStandards);
            mainSplit.Panel1.Controls.Add(leftTop);
            mainSplit.Panel1.Controls.Add(_lblCount);

            // ================= RIGHT PANEL =================
            var rightContainer = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(4) };

            // --- Group 1: Pipe Context & Smart 3D Placement ---
            var extPick = _host as IExternalPickHost;
            var grpPipe = new GroupBox
            {
                Text = extPick != null
                    ? "1. Pipe Context & Revit 3D Selection (Pipes, Insulated Pipes, Fittings, Fabrication & Linked Models)"
                    : "1. Pipe Context & Interactive 3D Placement (Auto-Follows Selected Pipe in PDMS)",
                Dock = DockStyle.Top,
                Height = 190,
                Padding = new Padding(8, 6, 8, 4)
            };

            var pipeGrid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 122, ColumnCount = 6 };
            pipeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            pipeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            pipeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            pipeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            pipeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            pipeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));

            _btnReadCe = new Button
            {
                Text = (_host.HostName != null && _host.HostName.Contains("Revit")) ? "Pick Pipe in Revit" : "Read Selected Pipe (CE)",
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(0, 102, 204),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            _btnReadCe.Click += OnReadCeClick;

            _txtPipeName = new TextBox { Dock = DockStyle.Fill };
            _txtPipeName.TextChanged += OnAnyInputChanged;

            _lblPipeStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.DarkGreen, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };

            _cmbNps = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbNps.SelectedIndexChanged += OnNpsChanged;

            _numOd = MakeNum(10, 2500, 1, 168.3M);
            _numInsu = MakeNum(0, 500, 0, 0M);
            _numInsu.ValueChanged += OnInsulationChanged;

            _txtPosE = MakeCoordBox("0");
            _txtPosN = MakeCoordBox("0");
            _txtPosU = MakeCoordBox("3000");
            _txtDirE = MakeCoordBox("1");
            _txtDirN = MakeCoordBox("0");
            _txtDirU = MakeCoordBox("0");

            pipeGrid.Controls.Add(_btnReadCe, 0, 0);
            pipeGrid.SetColumnSpan(_btnReadCe, 2);
            pipeGrid.Controls.Add(new Label { Text = "Pipe / Line:", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 0);
            pipeGrid.Controls.Add(_txtPipeName, 3, 0);
            pipeGrid.Controls.Add(_lblPipeStatus, 4, 0);
            pipeGrid.SetColumnSpan(_lblPipeStatus, 2);

            pipeGrid.Controls.Add(new Label { Text = "NPS Size:", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
            pipeGrid.Controls.Add(_cmbNps, 1, 1);
            pipeGrid.Controls.Add(new Label { Text = "Pipe OD(mm):", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 1);
            pipeGrid.Controls.Add(_numOd, 3, 1);
            pipeGrid.Controls.Add(new Label { Text = "Insu (mm):", Anchor = AnchorStyles.Left, AutoSize = true }, 4, 1);
            pipeGrid.Controls.Add(_numInsu, 5, 1);

            pipeGrid.Controls.Add(new Label { Text = "Pos E (mm):", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
            pipeGrid.Controls.Add(_txtPosE, 1, 2);
            pipeGrid.Controls.Add(new Label { Text = "Pos N (mm):", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 2);
            pipeGrid.Controls.Add(_txtPosN, 3, 2);
            pipeGrid.Controls.Add(new Label { Text = "Pos U (mm):", Anchor = AnchorStyles.Left, AutoSize = true }, 4, 2);
            pipeGrid.Controls.Add(_txtPosU, 5, 2);

            pipeGrid.Controls.Add(new Label { Text = "Dir dE:", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 3);
            pipeGrid.Controls.Add(_txtDirE, 1, 3);
            pipeGrid.Controls.Add(new Label { Text = "Dir dN:", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 3);
            pipeGrid.Controls.Add(_txtDirN, 3, 3);
            pipeGrid.Controls.Add(new Label { Text = "Dir dU:", Anchor = AnchorStyles.Left, AutoSize = true }, 4, 3);
            pipeGrid.Controls.Add(_txtDirU, 5, 3);

            // Smart 3D Placement Bar (Pick 3D Point, Auto-Follow, Slide Along Pipe, 3D Preview Marker, Move Last)
            var placeBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                Padding = new Padding(0, 4, 0, 0),
                WrapContents = false,
                BackColor = Color.FromArgb(242, 247, 253)
            };

            _btnPick3DPoint = new Button
            {
                Text = extPick != null ? extPick.SecondaryPickButtonText : "Pick Exact 3D Point",
                Width = extPick != null ? 152 : 132,
                Height = 26,
                BackColor = Color.FromArgb(180, 83, 9),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                Enabled = _host.SupportsInteractive3DPick || (extPick != null)
            };
            _btnPick3DPoint.Click += OnPick3DPointClick;

            _chkAutoFollow = new CheckBox
            {
                Text = "Auto-Follow Pipe",
                AutoSize = true,
                Padding = new Padding(4, 4, 2, 0),
                Checked = _host.SupportsInteractive3DPick,
                Enabled = _host.SupportsInteractive3DPick
            };
            _chkAutoFollow.CheckedChanged += (s, e) => _host.SetLiveTracking(_chkAutoFollow.Checked);

            _chkShow3DAid = new CheckBox
            {
                Text = "3D Marker",
                AutoSize = true,
                Padding = new Padding(2, 4, 2, 0),
                Checked = false,
                Enabled = _host.SupportsInteractive3DPick
            };
            _chkShow3DAid.CheckedChanged += (s, e) =>
            {
                if (_chkShow3DAid.Checked) UpdatePlacementAidInHost();
                else _host.ClearPlacementAid();
            };

            var lblSlide = new Label { Text = "Slide:", AutoSize = true, Padding = new Padding(2, 6, 0, 0), Font = new Font("Segoe UI", 8.2F, FontStyle.Bold) };
            _numSlideStep = new NumericUpDown
            {
                Minimum = 10,
                Maximum = 20000,
                Increment = 100,
                Value = 500,
                Width = 58,
                Height = 24,
                Margin = new Padding(1, 3, 1, 0)
            };

            var btnSlideBack = new Button { Text = "< -Step", Width = 54, Height = 26 };
            btnSlideBack.Click += (s, e) => SlideAlongPipe(-(double)_numSlideStep.Value);
            var btnSlideFwd = new Button { Text = "+Step >", Width = 54, Height = 26 };
            btnSlideFwd.Click += (s, e) => SlideAlongPipe((double)_numSlideStep.Value);

            _btnMoveLast = new Button
            {
                Text = "Move Last",
                Width = 76,
                Height = 26,
                Enabled = false
            };
            _btnMoveLast.Click += OnMoveLastSupportClick;

            _btnRotLast = new Button
            {
                Text = "Rot Last +90°",
                Width = 88,
                Height = 26,
                Enabled = false
            };
            _btnRotLast.Click += (s, e) =>
            {
                string rMsg;
                if (_host.RotateLastCreatedSupport(90.0, out rMsg))
                    SetStatus(rMsg);
                else
                    SetStatus(rMsg);
            };

            _btnFastOrbit = new Button
            {
                Text = "Fast 3D",
                Width = 68,
                Height = 26,
                Font = new Font("Segoe UI", 8.0F, FontStyle.Bold),
                Visible = _host.SupportsInteractive3DPick
            };
            VfrBrandingBar.StyleModernButton(_btnFastOrbit, Color.FromArgb(245, 240, 215), Color.FromArgb(120, 65, 0), true);
            _btnFastOrbit.Click += (s, e) =>
            {
                _fastOrbitActive = !_fastOrbitActive;
                string fMsg;
                _host.SetFastOrbitDisplayMode(_fastOrbitActive, out fMsg);
                _btnFastOrbit.Text = _fastOrbitActive ? "Full 3D" : "Fast 3D";
                _btnFastOrbit.BackColor = _fastOrbitActive ? Color.FromArgb(215, 245, 225) : Color.FromArgb(245, 240, 215);
                if (_chkFast3DModel != null && _fastOrbitActive) _chkFast3DModel.Checked = true;
                SetStatus(fMsg);
            };

            _btnEditSupportTop = new Button
            {
                Text = "Edit Sup",
                Width = 68,
                Height = 26,
                Font = new Font("Segoe UI", 8.0F, FontStyle.Bold),
                Visible = (_host is ISupportEditHost)
            };
            VfrBrandingBar.StyleModernButton(_btnEditSupportTop, VfrBrandingBar.AccentPurple, Color.White, true);
            _btnEditSupportTop.Click += OnEditExistingSupportClick;

            _btnSafeDeleteSuppAtta = new Button
            {
                Text = "× Del ATTA/Sup",
                Width = 98,
                Height = 26,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Visible = (_host is ISupportEditHost)
            };
            VfrBrandingBar.StyleModernButton(_btnSafeDeleteSuppAtta, VfrBrandingBar.AccentRed, Color.White, true);
            _btnSafeDeleteSuppAtta.Click += OnSafeDeleteSupportOrAttaClick;

            var btnFixNullAttas = new Button
            {
                Text = "Fix ATTA Spref",
                Width = 92,
                Height = 26,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Visible = (_host is ISupportEditHost)
            };
            VfrBrandingBar.StyleModernButton(btnFixNullAttas, Color.FromArgb(14, 116, 144), Color.White, true);
            btnFixNullAttas.Click += (s, e) =>
            {
                var eh = _host as ISupportEditHost;
                if (eh == null) return;
                string fMsg;
                eh.RepairNullSprefAttas(out fMsg);
                SetStatus(fMsg);
                MessageBox.Show(fMsg, "ATTA Line Class Catalog Repair", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            _btnToggle3DTags = new Button
            {
                Text = "3D Tags",
                Width = 64,
                Height = 26,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Visible = (_host is ISupportEditHost)
            };
            VfrBrandingBar.StyleModernButton(_btnToggle3DTags, Color.FromArgb(224, 242, 254), Color.FromArgb(3, 105, 161), true);
            _btnToggle3DTags.Click += OnToggle3DSupportTagsClick;

            placeBar.Controls.Add(_btnPick3DPoint);
            placeBar.Controls.Add(_btnEditSupportTop);
            placeBar.Controls.Add(_btnSafeDeleteSuppAtta);
            placeBar.Controls.Add(btnFixNullAttas);
            placeBar.Controls.Add(_btnToggle3DTags);
            placeBar.Controls.Add(_chkAutoFollow);
            placeBar.Controls.Add(_chkShow3DAid);
            placeBar.Controls.Add(lblSlide);
            placeBar.Controls.Add(btnSlideBack);
            placeBar.Controls.Add(_numSlideStep);
            placeBar.Controls.Add(btnSlideFwd);
            placeBar.Controls.Add(_btnMoveLast);
            placeBar.Controls.Add(_btnRotLast);
            placeBar.Controls.Add(_btnFastOrbit);

            grpPipe.Controls.Add(placeBar);
            grpPipe.Controls.Add(pipeGrid);

            // --- Group 2: Support Parameters & Coding ---
            var grpParams = new GroupBox
            {
                Text = "2. Standard Parameters, Manual Overrides (0 = PDF Auto) & Live Support Number / Tag Preview",
                Dock = DockStyle.Top,
                Height = 272,
                Padding = new Padding(8, 6, 8, 4)
            };

            var pGrid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 160, ColumnCount = 6, RowCount = 5 };
            pGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            pGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            pGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            pGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            pGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            pGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            for (int rIdx = 0; rIdx < 5; rIdx++)
                pGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 31F));

            _cmbZone = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
            _cmbZone.TextChanged += OnAnyInputChanged;
            _txtAreaNo = new TextBox { Dock = DockStyle.Fill, Text = "100" };
            _txtAreaNo.TextChanged += OnAnyInputChanged;
            _txtSerialNo = new TextBox { Dock = DockStyle.Fill, Text = "001" };
            _txtSerialNo.TextChanged += OnAnyInputChanged;

            _cmbSubType = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbSubType.SelectedIndexChanged += OnAnyInputChanged;

            _cmbFieldMethod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbFieldMethod.Items.AddRange(new object[] { "S - Steel", "C - Concrete" });
            _cmbFieldMethod.SelectedIndex = 0;
            _cmbFieldMethod.SelectedIndexChanged += OnAnyInputChanged;

            _cmbMatl = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbMatl.SelectedIndexChanged += OnAnyInputChanged;

            _cmbShoeHeight = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbShoeHeight.Items.AddRange(new object[] { "b (H=100mm)", "c (H=150mm)", "d (H=200mm)", "e (H=250mm)" });
            _cmbShoeHeight.SelectedIndex = 0;
            _cmbShoeHeight.SelectedIndexChanged += OnShoeHeightCodeChanged;

            _numH = MakeNum(50, 5000, 0, 500M);
            _numA = MakeNum(50, 10000, 0, 600M);
            _numB = MakeNum(0, 5000, 0, 200M);
            _numRot = MakeNum(-360, 360, 0, 0M);
            _numRoll = MakeMiniNum(-180, 180, 0, 0M, 50);
            _chkFast3DModel = new CheckBox
            {
                Text = "Lite 3D",
                AutoSize = true,
                Checked = _host.SupportsInteractive3DPick,
                Margin = new Padding(4, 5, 0, 0),
                ForeColor = Color.FromArgb(15, 95, 50),
                Font = new Font("Segoe UI", 8.0F, FontStyle.Bold),
                Visible = !(_host is IExternalPickHost)
            };
            _chkFast3DModel.CheckedChanged += OnAnyInputChanged;

            _cmbMotherPipe = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbMotherPipe.SelectedIndexChanged += OnAnyInputChanged;

            _cmbMemberOverride = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbMemberOverride.SelectedIndexChanged += OnAnyInputChanged;

            _chkLongShoe = new CheckBox { Text = "Longer Shoe (L)", AutoSize = true };
            _chkLongShoe.CheckedChanged += OnAnyInputChanged;
            _chkReinfPad = new CheckBox { Text = "Reinf. Pad (P)", AutoSize = true };
            _chkReinfPad.CheckedChanged += OnAnyInputChanged;
            _chkCreateAtta = new CheckBox { Text = "Create ATTA on Pipe (Isodraft)", AutoSize = true, Checked = true };
            _chkCreateAtta.CheckedChanged += OnAnyInputChanged;
            _chkAutoIncSerial = new CheckBox { Text = "Auto++", AutoSize = true, Checked = true, Margin = new Padding(4, 5, 2, 0) };
            _chkAutoAreaFromPipe = new CheckBox { Text = "Auto Area/#", AutoSize = true, Checked = true, Margin = new Padding(2, 5, 2, 0) };

            _cmbTagMode = new ComboBox
            {
                Width = 112,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 2, 4, 0)
            };
            _cmbTagMode.Items.AddRange(new object[]
            {
                "P0206 Coding",
                "PS-Area-No",
                "Std-Area-No",
                "Manual Tag"
            });
            _cmbTagMode.SelectedIndex = 0;
            _cmbTagMode.SelectedIndexChanged += (s, e) =>
            {
                bool isManual = (_cmbTagMode.SelectedIndex == 3);
                _txtLiveTag.ReadOnly = !isManual;
                _txtLiveTag.BackColor = isManual ? Color.White : (_isEditingExistingInstance ? Color.FromArgb(255, 243, 205) : Color.FromArgb(236, 246, 255));
                if (!_suppressUpdate) UpdatePreview();
            };

            _txtLiveTag = new TextBox
            {
                Width = 240,
                ReadOnly = true,
                BackColor = Color.FromArgb(224, 242, 254),
                ForeColor = Color.FromArgb(12, 74, 110),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 11.2F, FontStyle.Bold),
                Margin = new Padding(4, 2, 6, 0)
            };
            _txtLiveTag.TextChanged += (s, e) =>
            {
                if (!_suppressUpdate && _cmbTagMode != null && _cmbTagMode.SelectedIndex == 3)
                    UpdatePreview();
            };

            _btnNextFreeSerial = new Button
            {
                Text = "# Next Free",
                Width = 88,
                Height = 24,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Margin = new Padding(2, 1, 4, 0)
            };
            VfrBrandingBar.StyleModernButton(_btnNextFreeSerial, Color.FromArgb(224, 242, 254), Color.FromArgb(3, 105, 161), true);
            _btnNextFreeSerial.Click += (s, e) => SyncNextAvailableSerialForArea(true);

            pGrid.Controls.Add(new Label { Text = "Target ZONE:", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
            pGrid.Controls.Add(_cmbZone, 1, 0);
            pGrid.Controls.Add(new Label { Text = "Area No:", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 0);
            pGrid.Controls.Add(_txtAreaNo, 3, 0);
            pGrid.Controls.Add(new Label { Text = "Serial No:", Anchor = AnchorStyles.Left, AutoSize = true }, 4, 0);
            pGrid.Controls.Add(_txtSerialNo, 5, 0);

            pGrid.Controls.Add(new Label { Text = "Sub-Type:", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
            pGrid.Controls.Add(_cmbSubType, 1, 1);
            pGrid.Controls.Add(new Label { Text = "Material:", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 1);
            pGrid.Controls.Add(_cmbMatl, 3, 1);
            pGrid.Controls.Add(new Label { Text = "Shoe H Code:", Anchor = AnchorStyles.Left, AutoSize = true }, 4, 1);
            pGrid.Controls.Add(_cmbShoeHeight, 5, 1);

            _lblHeightH = new Label { Text = "H (BOP->Base):", Anchor = AnchorStyles.Left, AutoSize = true };
            pGrid.Controls.Add(_lblHeightH, 0, 2);
            pGrid.Controls.Add(_numH, 1, 2);
            pGrid.Controls.Add(new Label { Text = "Span A(mm):", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 2);
            pGrid.Controls.Add(_numA, 3, 2);
            pGrid.Controls.Add(new Label { Text = "Offset B(mm):", Anchor = AnchorStyles.Left, AutoSize = true }, 4, 2);
            pGrid.Controls.Add(_numB, 5, 2);

            // Orientation cell with quick +90° / 180° rotation buttons
            var rotPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            _numRot.Dock = DockStyle.None;
            _numRot.Width = 56;
            var btnYaw90 = new Button { Text = "+90°", Width = 40, Height = 23, Margin = new Padding(2, 0, 1, 0), Font = new Font("Segoe UI", 7.8F) };
            btnYaw90.Click += (s, e) => { decimal next = _numRot.Value + 90M; if (next > 180M) next -= 360M; _numRot.Value = next; };
            var btnYaw180 = new Button { Text = "180°", Width = 38, Height = 23, Margin = new Padding(1, 0, 0, 0), Font = new Font("Segoe UI", 7.8F) };
            btnYaw180.Click += (s, e) => { decimal next = _numRot.Value + 180M; if (next > 180M) next -= 360M; _numRot.Value = next; };
            rotPanel.Controls.Add(_numRot);
            rotPanel.Controls.Add(btnYaw90);
            rotPanel.Controls.Add(btnYaw180);

            pGrid.Controls.Add(new Label { Text = "Rotate Z(°):", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 3);
            pGrid.Controls.Add(rotPanel, 1, 3);
            pGrid.Controls.Add(new Label { Text = "Mother Pipe:", Anchor = AnchorStyles.Left, AutoSize = true }, 2, 3);
            pGrid.Controls.Add(_cmbMotherPipe, 3, 3);
            pGrid.Controls.Add(new Label { Text = "Member Ovr:", Anchor = AnchorStyles.Left, AutoSize = true }, 4, 3);
            pGrid.Controls.Add(_cmbMemberOverride, 5, 3);

            pGrid.Controls.Add(new Label { Text = "FS Method:", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 4);
            pGrid.Controls.Add(_cmbFieldMethod, 1, 4);
            pGrid.Controls.Add(_chkLongShoe, 2, 4);
            pGrid.Controls.Add(_chkReinfPad, 3, 4);
            pGrid.Controls.Add(_chkCreateAtta, 4, 4);
            pGrid.SetColumnSpan(_chkCreateAtta, 2);

            // Dedicated Prominent Unclipped Live Support Number / Tag Preview Banner
            var tagPreviewBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = Color.FromArgb(239, 246, 255),
                Padding = new Padding(8, 6, 6, 4)
            };
            tagPreviewBar.Paint += (s, e) =>
            {
                using (var pAccent = new Pen(VfrBrandingBar.AccentCyan, 4))
                    e.Graphics.DrawLine(pAccent, 0, 0, 0, tagPreviewBar.Height);
                using (var pBorder = new Pen(Color.FromArgb(186, 230, 253), 1))
                    e.Graphics.DrawRectangle(pBorder, 0, 0, tagPreviewBar.Width - 1, tagPreviewBar.Height - 1);
            };

            var tagStrip = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            var lblTagTitle = new Label
            {
                Text = "پیش‌نمایش شماره ساپورت (Support Tag):",
                AutoSize = true,
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                Padding = new Padding(2, 5, 4, 0)
            };
            tagStrip.Controls.Add(lblTagTitle);
            tagStrip.Controls.Add(_txtLiveTag);
            tagStrip.Controls.Add(_cmbTagMode);
            tagStrip.Controls.Add(_btnNextFreeSerial);
            tagStrip.Controls.Add(_chkAutoIncSerial);
            tagStrip.Controls.Add(_chkAutoAreaFromPipe);
            tagPreviewBar.Controls.Add(tagStrip);

            // Manual Override Strip (allows manual H, L, W, T, Gap, Trunnion Q on ANY standard; 0 = PDF Table Auto)
            var ovrBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                Padding = new Padding(0, 4, 0, 0),
                WrapContents = false,
                BackColor = Color.FromArgb(252, 248, 236)
            };

            _numOvrH = MakeMiniNum(0, 5000, 0, 0M, 56);
            _numOvrL = MakeMiniNum(0, 5000, 0, 0M, 56);
            _numOvrW = MakeMiniNum(0, 3000, 0, 0M, 54);
            _numOvrT = MakeMiniNum(0, 100, 0, 0M, 46);
            _numOvrGap = MakeMiniNum(-1, 50, 0, -1M, 46);
            _cmbTrunnionOverride = new ComboBox { Width = 78, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 3, 4, 0) };
            _cmbTrunnionOverride.SelectedIndexChanged += OnAnyInputChanged;

            var btnRoll90 = new Button { Text = "Roll+90°", Width = 60, Height = 24, Margin = new Padding(2, 2, 2, 0), Font = new Font("Segoe UI", 7.8F) };
            btnRoll90.Click += (s, e) => { decimal next = _numRoll.Value + 90M; if (next > 180M) next -= 360M; _numRoll.Value = next; };

            var btnResetOvr = new Button { Text = "Reset", Width = 54, Height = 24, Margin = new Padding(3, 2, 0, 0) };
            btnResetOvr.Click += (s, e) => ResetManualOverrides();

            ovrBar.Controls.Add(new Label { Text = "Manual(0=Auto):", AutoSize = true, Padding = new Padding(2, 6, 1, 0), Font = new Font("Segoe UI", 8.0F, FontStyle.Bold), ForeColor = Color.FromArgb(140, 72, 0) });
            ovrBar.Controls.Add(new Label { Text = "H:", AutoSize = true, Padding = new Padding(1, 6, 0, 0) });
            ovrBar.Controls.Add(_numOvrH);
            ovrBar.Controls.Add(new Label { Text = "L:", AutoSize = true, Padding = new Padding(2, 6, 0, 0) });
            ovrBar.Controls.Add(_numOvrL);
            ovrBar.Controls.Add(new Label { Text = "W:", AutoSize = true, Padding = new Padding(2, 6, 0, 0) });
            ovrBar.Controls.Add(_numOvrW);
            ovrBar.Controls.Add(new Label { Text = "T:", AutoSize = true, Padding = new Padding(2, 6, 0, 0) });
            ovrBar.Controls.Add(_numOvrT);
            ovrBar.Controls.Add(new Label { Text = "Gap:", AutoSize = true, Padding = new Padding(2, 6, 0, 0) });
            ovrBar.Controls.Add(_numOvrGap);
            ovrBar.Controls.Add(new Label { Text = "Trun:", AutoSize = true, Padding = new Padding(2, 6, 0, 0) });
            ovrBar.Controls.Add(_cmbTrunnionOverride);
            ovrBar.Controls.Add(new Label { Text = "Roll°:", AutoSize = true, Padding = new Padding(3, 6, 0, 0), Font = new Font("Segoe UI", 8.0F, FontStyle.Bold) });
            ovrBar.Controls.Add(_numRoll);
            ovrBar.Controls.Add(btnRoll90);
            ovrBar.Controls.Add(btnResetOvr);
            ovrBar.Controls.Add(_chkFast3DModel);

            grpParams.Controls.Add(ovrBar);
            grpParams.Controls.Add(tagPreviewBar);
            grpParams.Controls.Add(pGrid);

            // --- Group 3: Live Engineering Drawing & Script Preview ---
            var grpInfo = new GroupBox
            {
                Text = "3. Live Schematic Drawing (with Parameters) & PDMS / E3D Command Script",
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 4, 6, 4)
            };

            _lblStdInfo = new Label
            {
                Dock = DockStyle.Top,
                Height = 36,
                ForeColor = Color.FromArgb(30, 30, 30),
                BackColor = Color.FromArgb(248, 248, 248),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(6, 2, 6, 2)
            };

            _lblWarnings = new Label
            {
                Dock = DockStyle.Top,
                Height = 20,
                ForeColor = Color.DarkRed,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };

            var tabs = new TabControl { Dock = DockStyle.Fill };

            var tabDrawing = new TabPage("4-View Live 3D Engineering Preview (Front / Side / Top / 3D Iso)");
            _schematic = new SupportSchematicControl { Dock = DockStyle.Fill };
            tabDrawing.Controls.Add(_schematic);

            var tabScript = new TabPage("PDMS / E3D Command Script");
            _txtScriptPreview = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 8.5F),
                BackColor = Color.White
            };
            tabScript.Controls.Add(_txtScriptPreview);

            tabs.TabPages.Add(tabDrawing);
            tabs.TabPages.Add(tabScript);

            grpInfo.Controls.Add(tabs);
            grpInfo.Controls.Add(_lblWarnings);
            grpInfo.Controls.Add(_lblStdInfo);

            // --- Action Bar ---
            var actionBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(6, 6, 6, 6),
                BackColor = Color.FromArgb(242, 244, 247)
            };

            var btnCreate = new Button
            {
                Text = _host.IsConnected ? "Create Support in Model" : "Generate & Copy Macro",
                Width = 185,
                Height = 34,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(btnCreate, VfrBrandingBar.AccentGreen, Color.White, true);
            btnCreate.Click += OnCreateSupportClick;
            _btnCreateMain = btnCreate;

            var btnExport = new Button { Text = "Export .mac File", Width = 122, Height = 34 };
            VfrBrandingBar.StyleSecondaryButton(btnExport);
            btnExport.Click += OnExportMacroClick;

            var btnCopy = new Button { Text = "Copy Script", Width = 96, Height = 34 };
            VfrBrandingBar.StyleSecondaryButton(btnCopy);
            btnCopy.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_txtScriptPreview.Text))
                {
                    Clipboard.SetText(_txtScriptPreview.Text);
                    SetStatus("Command script copied to clipboard.");
                }
            };

            var btnConfig = new Button { Text = "Catalog (SPREF)", Width = 124, Height = 34 };
            VfrBrandingBar.StyleSecondaryButton(btnConfig);
            btnConfig.Click += OnOpenConfigClick;

            var btnMto = new Button
            {
                Text = "MTO Report (Line)",
                Width = 142,
                Height = 34,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(btnMto, VfrBrandingBar.AccentAmber, Color.White, true);
            btnMto.Click += OnOpenMtoClick;

            _btnEditSupportBottom = new Button
            {
                Text = "Edit Support (CE / 3D)",
                Width = 152,
                Height = 34,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                Visible = (_host is ISupportEditHost)
            };
            VfrBrandingBar.StyleModernButton(_btnEditSupportBottom, VfrBrandingBar.AccentPurple, Color.White, true);
            _btnEditSupportBottom.Click += OnEditExistingSupportClick;

            _btnExitEditMode = new Button
            {
                Text = "+ New Support",
                Width = 112,
                Height = 34,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                Visible = false
            };
            VfrBrandingBar.StyleModernButton(_btnExitEditMode, VfrBrandingBar.AccentGreen, Color.White, true);
            _btnExitEditMode.Click += (s, e) => ExitEditMode();

            var btnNwdColors = new Button
            {
                Text = "■ NWD Colors",
                Width = 112,
                Height = 34,
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold),
                Visible = (_host is INwdLineClassHost)
            };
            VfrBrandingBar.StyleModernButton(btnNwdColors, VfrBrandingBar.AccentBlue, Color.White, true);
            btnNwdColors.Click += OnOpenNwdLineClassColorsClick;

            var btnIfcExport = new Button
            {
                Text = "» Export IFC",
                Width = 108,
                Height = 34,
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold),
                Visible = (_host is INwdLineClassHost)
            };
            VfrBrandingBar.StyleModernButton(btnIfcExport, Color.FromArgb(14, 116, 144), Color.White, true);
            btnIfcExport.Click += OnOpenPdmsIfcExporterClick;

            var btnAutoAtta = new Button
            {
                Text = "⚡ Build from ATTA",
                Width = 132,
                Height = 34,
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold),
                Visible = (_host is INwdLineClassHost)
            };
            VfrBrandingBar.StyleModernButton(btnAutoAtta, VfrBrandingBar.AccentAmber, Color.White, true);
            btnAutoAtta.Click += OnOpenAutoBuildFromAttaClick;

            actionBar.Controls.Add(btnCreate);
            actionBar.Controls.Add(_btnExitEditMode);
            actionBar.Controls.Add(_btnEditSupportBottom);
            actionBar.Controls.Add(btnMto);
            actionBar.Controls.Add(btnAutoAtta);
            actionBar.Controls.Add(btnNwdColors);
            actionBar.Controls.Add(btnIfcExport);
            actionBar.Controls.Add(btnExport);
            actionBar.Controls.Add(btnCopy);
            actionBar.Controls.Add(btnConfig);

            rightContainer.Controls.Add(grpInfo);
            rightContainer.Controls.Add(grpParams);
            rightContainer.Controls.Add(grpPipe);

            mainSplit.Panel2.Controls.Add(rightContainer);
            mainSplit.Panel2.Controls.Add(actionBar);

            _lblFooterStatus = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(51, 65, 85),
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                Text = "Ready — Loaded 119 pipe support standards from P0206-000000-VFR-DRW-PD-001 (Pages 1-143)."
            };

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(mainSplit);
            Controls.Add(_lblFooterStatus);
            Controls.Add(sponsorBar);
            Controls.Add(appHeader);
        }

        private NumericUpDown MakeMiniNum(decimal min, decimal max, int decimals, decimal val, int width)
        {
            var n = new NumericUpDown
            {
                Width = width,
                Height = 22,
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Value = val,
                Margin = new Padding(1, 3, 2, 0)
            };
            n.ValueChanged += OnAnyInputChanged;
            return n;
        }

        private void ResetManualOverrides()
        {
            _suppressUpdate = true;
            _numOvrH.Value = 0;
            _numOvrL.Value = 0;
            _numOvrW.Value = 0;
            _numOvrT.Value = 0;
            _numOvrGap.Value = -1;
            _numRot.Value = 0;
            if (_numRoll != null) _numRoll.Value = 0;
            _cmbMemberOverride.SelectedIndex = 0;
            if (_cmbTrunnionOverride.Items.Count > 0) _cmbTrunnionOverride.SelectedIndex = 0;
            _suppressUpdate = false;
            UpdatePreview();
        }

        private void AutoSyncSubTypeForPipeSize()
        {
            if (_selectedStd == null || !_cmbSubType.Enabled) return;
            double sz = PipeSizeTable.ParseInches(_cmbNps.SelectedItem != null ? _cmbNps.SelectedItem.ToString() : "6\"");
            string cur = _cmbSubType.SelectedItem != null ? _cmbSubType.SelectedItem.ToString() : "";
            if (_selectedStd.Code == "GS6")
            {
                string target = sz <= 4.0 ? "A" : (sz <= 24.0 ? (cur == "C" ? "C" : "B") : "D");
                if (_cmbSubType.Items.Contains(target)) _cmbSubType.SelectedItem = target;
            }
            else if (_selectedStd.Code == "AS9")
            {
                string target = sz <= 5.0 ? (cur == "B" ? "B" : "A") : (cur == "D" ? "D" : "C");
                if (_cmbSubType.Items.Contains(target)) _cmbSubType.SelectedItem = target;
            }
        }

        private NumericUpDown MakeNum(decimal min, decimal max, int decimals, decimal val)
        {
            var n = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Value = val
            };
            n.ValueChanged += OnAnyInputChanged;
            return n;
        }

        private TextBox MakeCoordBox(string initial)
        {
            var tb = new TextBox { Dock = DockStyle.Fill, Text = initial };
            tb.TextChanged += OnAnyInputChanged;
            return tb;
        }

        private void PopulateLookups()
        {
            _suppressUpdate = true;

            _cmbCategory.Items.Clear();
            _cmbCategory.Items.Add("All Categories (119 Standards)");
            foreach (SupportCategory cat in Enum.GetValues(typeof(SupportCategory)))
                _cmbCategory.Items.Add(cat);
            _cmbCategory.SelectedIndex = 0;

            _cmbNps.Items.Clear();
            _cmbMotherPipe.Items.Clear();
            foreach (var sz in PipeSizeTable.AllSizes)
            {
                _cmbNps.Items.Add(sz.Nps);
                _cmbMotherPipe.Items.Add(sz.Nps);
            }
            _cmbNps.SelectedItem = "6\"";
            _cmbMotherPipe.SelectedItem = "10\"";

            _cmbMatl.Items.Clear();
            foreach (var m in MaterialTable.All)
                _cmbMatl.Items.Add(m.Code + " - " + m.PipeMaterial);
            _cmbMatl.SelectedIndex = 0;

            _cmbMemberOverride.Items.Clear();
            _cmbMemberOverride.Items.Add("(Auto from Standard Table)");
            foreach (var p in StructuralProfileTable.All)
                _cmbMemberOverride.Items.Add(p.Symbol + " (" + p.Designation + ")");
            _cmbMemberOverride.SelectedIndex = 0;

            _cmbTrunnionOverride.Items.Clear();
            _cmbTrunnionOverride.Items.Add("(Auto)");
            foreach (var sz in PipeSizeTable.AllSizes)
                _cmbTrunnionOverride.Items.Add(sz.Nps);
            _cmbTrunnionOverride.SelectedIndex = 0;

            _suppressUpdate = false;
        }

        private void RefreshZones()
        {
            string cur = _cmbZone.Text;
            _cmbZone.Items.Clear();
            var zones = _host.GetAvailableZones();
            if (zones != null)
            {
                foreach (var z in zones)
                    if (!string.IsNullOrEmpty(z)) _cmbZone.Items.Add(z);
            }
            if (!_cmbZone.Items.Contains(_config.DefaultZoneName))
                _cmbZone.Items.Insert(0, _config.DefaultZoneName);

            _cmbZone.Text = string.IsNullOrEmpty(cur) ? _config.DefaultZoneName : cur;
        }

        private void RefreshStandardList()
        {
            SupportCategory? cat = null;
            if (_cmbCategory.SelectedItem is SupportCategory)
                cat = (SupportCategory)_cmbCategory.SelectedItem;

            var items = _repo.Filter(cat, _txtSearch.Text);
            _lvStandards.BeginUpdate();
            _lvStandards.Items.Clear();
            foreach (var def in items)
            {
                var lvi = new ListViewItem(def.Code);
                lvi.SubItems.Add(def.SheetPage.ToString(CultureInfo.InvariantCulture));
                lvi.SubItems.Add(def.PipeSizeRange);
                lvi.SubItems.Add(def.Description);
                lvi.Tag = def;
                _lvStandards.Items.Add(lvi);
            }
            _lvStandards.EndUpdate();
            _lblCount.Text = string.Format("  Showing {0} of {1} standards (P0206-000000-VFR-DRW-PD-001)", items.Count, _repo.GetAll().Count);
        }

        private void OnStandardSelected(object sender, EventArgs e)
        {
            if (_lvStandards.SelectedItems.Count == 0) return;
            _selectedStd = _lvStandards.SelectedItems[0].Tag as SupportStandardDef;
            if (_selectedStd == null) return;

            _suppressUpdate = true;

            _cmbSubType.Items.Clear();
            if (_selectedStd.UsesSubType && _selectedStd.SubTypes != null && _selectedStd.SubTypes.Length > 0)
            {
                foreach (var st in _selectedStd.SubTypes) _cmbSubType.Items.Add(st);
                _cmbSubType.SelectedItem = _selectedStd.DefaultSubType;
                if (_cmbSubType.SelectedIndex < 0) _cmbSubType.SelectedIndex = 0;
                _cmbSubType.Enabled = true;
            }
            else
            {
                _cmbSubType.Items.Add("-");
                _cmbSubType.SelectedIndex = 0;
                _cmbSubType.Enabled = false;
            }

            _cmbFieldMethod.Enabled = (_selectedStd.Archetype == GeometryArchetype.FieldSupportFrame);
            _cmbShoeHeight.Enabled = _selectedStd.UsesShoeHeightCode;
            _chkLongShoe.Enabled = _selectedStd.UsesLongerShoeOption;
            if (!_selectedStd.UsesLongerShoeOption) _chkLongShoe.Checked = false;
            _chkReinfPad.Enabled = _selectedStd.UsesReinfPadOption;
            if (!_selectedStd.UsesReinfPadOption) _chkReinfPad.Checked = false;

            _numH.Enabled = _selectedStd.UsesHeightH;
            if (_selectedStd.UsesShoeHeightCode)
            {
                _lblHeightH.Text = "H (Shoe BOP):";
                string hc = _cmbShoeHeight.SelectedItem != null ? _cmbShoeHeight.SelectedItem.ToString().Substring(0, 1) : "b";
                decimal sh = (decimal)PipeSizeTable.GetShoeHeightFromCode(hc);
                if (sh >= _numH.Minimum && sh <= _numH.Maximum) _numH.Value = sh;
            }
            else if (SupportGeometryBuilder.IsHeightFromPipeCenterline(_selectedStd))
            {
                _lblHeightH.Text = "H (CL->Base):";
                double defH = Math.Max(_selectedStd.DefaultH, Math.Ceiling(_pipe.PipeOdMm * 0.5 + 150.0));
                if (defH >= (double)_numH.Minimum && defH <= (double)_numH.Maximum)
                    _numH.Value = (decimal)defH;
            }
            else
            {
                _lblHeightH.Text = "H (BOP->Base):";
                if (_selectedStd.DefaultH >= (double)_numH.Minimum && _selectedStd.DefaultH <= (double)_numH.Maximum)
                    _numH.Value = (decimal)_selectedStd.DefaultH;
            }

            _numA.Enabled = _selectedStd.UsesSpanA;
            if (_selectedStd.DefaultA >= (double)_numA.Minimum && _selectedStd.DefaultA <= (double)_numA.Maximum)
                _numA.Value = (decimal)_selectedStd.DefaultA;

            _numB.Enabled = _selectedStd.UsesCantileverB;
            if (_selectedStd.DefaultB >= (double)_numB.Minimum && _selectedStd.DefaultB <= (double)_numB.Maximum)
                _numB.Value = (decimal)_selectedStd.DefaultB;

            _cmbMotherPipe.Enabled = _selectedStd.UsesMotherPipe;
            _cmbMemberOverride.SelectedIndex = 0;
            if (_cmbTrunnionOverride.Items.Count > 0) _cmbTrunnionOverride.SelectedIndex = 0;
            _numOvrH.Value = 0;
            _numOvrL.Value = 0;
            _numOvrW.Value = 0;
            _numOvrT.Value = 0;
            _numOvrGap.Value = -1;
            AutoSyncSubTypeForPipeSize();

            _suppressUpdate = false;
            UpdatePreview();
        }

        private void OnReadCeClick(object sender, EventArgs e)
        {
            var extPick = _host as IExternalPickHost;
            if (extPick != null)
            {
                // Exit modal ShowDialog cleanly so Revit's 3D viewport regains 100% native Win32 focus before PickObject!
                extPick.PendingPickAction = ExternalPickAction.PickHostPipe;
                DialogResult = DialogResult.Retry;
                return;
            }

            string msg;
            PipeContext read = _host.PickPipeInteractive(this, out msg);
            if (read != null)
            {
                _pipe = read;
                BindPipeContextToUi();
                RefreshZones();
                UpdatePreview();
                UpdatePlacementAidInHost();
            }
            SetStatus(msg);
        }

        /// <summary>
        /// Applies a PipeContext returned by an external modal host picker (Autodesk Revit) before re-showing the dialog.
        /// </summary>
        public void ApplyExternalPickResult(PipeContext picked, string statusMessage)
        {
            if (picked != null)
            {
                _pipe = picked;
                BindPipeContextToUi();
                RefreshZones();
                UpdatePreview();
            }
            if (!string.IsNullOrEmpty(statusMessage))
                SetStatus(statusMessage);
        }

        private void OnHostActivePipeChanged(PipeContext ctx, string msg)
        {
            if (IsDisposed || ctx == null) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<PipeContext, string>(OnHostActivePipeChanged), ctx, msg);
                return;
            }
            // While editing an existing placed support in PDMS/E3D, only explicit 3D pipe pick ("3D PICKED:") relocates it;
            // background CE hover/clicks should not accidentally clobber the support being edited.
            if (_isEditingExistingInstance && (_host is ISupportEditHost) &&
                (string.IsNullOrEmpty(msg) || !msg.StartsWith("3D PICKED:", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }
            _pipe = ctx;
            BindPipeContextToUi();
            UpdatePreview();
            UpdatePlacementAidInHost();
            if (!string.IsNullOrEmpty(msg)) SetStatus(msg);
        }

        private void OnEditExistingSupportClick(object sender, EventArgs e)
        {
            if (!TryLoadSelectedSupportFromHost(true))
            {
                var editHost = _host as ISupportEditHost;
                if (editHost != null)
                {
                    string pickMsg;
                    editHost.StartInteractiveSupportEditPick(_repo, out pickMsg);
                    SetStatus(pickMsg);
                }
            }
        }

        /// <summary>
        /// Checks if the current selection (CE) in PDMS/E3D is an existing VFR support STRU/primitive; if so, loads it into Edit Mode.
        /// </summary>
        public bool TryLoadSelectedSupportFromHost(bool showStatusIfNotSupport)
        {
            var editHost = _host as ISupportEditHost;
            if (editHost == null || !_host.IsConnected) return false;

            string msg;
            SupportBuildRequest req = editHost.TryReadSelectedSupportForEdit(_repo, out msg);
            if (req != null)
            {
                LoadRequestForEdit(req);
                if (!string.IsNullOrEmpty(msg)) SetStatus(msg);
                return true;
            }
            if (showStatusIfNotSupport && !string.IsNullOrEmpty(msg))
                SetStatus(msg);
            return false;
        }

        private void OnHostExistingSupportLoaded(SupportBuildRequest req, string msg)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<SupportBuildRequest, string>(OnHostExistingSupportLoaded), req, msg);
                return;
            }
            if (req != null)
            {
                LoadRequestForEdit(req);
            }
            if (!string.IsNullOrEmpty(msg))
                SetStatus(msg);
        }

        private void ExitEditMode()
        {
            _isEditingExistingInstance = false;
            _editingStruRef = "";
            _editingAttaRef = "";
            _editingOrigTag = "";
            if (_btnCreateMain != null)
            {
                _btnCreateMain.Text = _host.IsConnected ? "Create Support in Model" : "Generate & Copy Macro";
                _btnCreateMain.BackColor = Color.FromArgb(22, 130, 62);
            }
            if (_btnExitEditMode != null)
                _btnExitEditMode.Visible = false;
            if (_txtLiveTag != null)
                _txtLiveTag.BackColor = Color.FromArgb(236, 246, 255);
            if (_chkAutoIncSerial != null)
                _chkAutoIncSerial.Checked = true;
            UpdatePreview();
            SetStatus("Switched to New Support Mode — select a Pipe (CE) or Pick 3D Point to create a new support.");
        }

        private void OnPick3DPointClick(object sender, EventArgs e)
        {
            var extPick = _host as IExternalPickHost;
            if (extPick != null)
            {
                extPick.PendingPickAction = ExternalPickAction.PickLinkedPipe;
                DialogResult = DialogResult.Retry;
                return;
            }

            string msg;
            _host.StartInteractive3DPointPick(out msg);
            SetStatus(msg);
        }

        private void SlideAlongPipe(double deltaMm)
        {
            Vector3D pos = new Vector3D(ParseD(_txtPosE.Text, 0), ParseD(_txtPosN.Text, 0), ParseD(_txtPosU.Text, 3000));
            Vector3D dir = new Vector3D(ParseD(_txtDirE.Text, 1), ParseD(_txtDirN.Text, 0), ParseD(_txtDirU.Text, 0)).Normalize();
            Vector3D next = pos + (dir * deltaMm);

            _suppressUpdate = true;
            _txtPosE.Text = next.X.ToString("0.#", CultureInfo.InvariantCulture);
            _txtPosN.Text = next.Y.ToString("0.#", CultureInfo.InvariantCulture);
            _txtPosU.Text = next.Z.ToString("0.#", CultureInfo.InvariantCulture);
            _suppressUpdate = false;

            UpdatePreview();
            UpdatePlacementAidInHost();
            SetStatus(string.Format(CultureInfo.InvariantCulture, "Slid placement point {0:+0;-0}mm along pipe -> ({1:0.#}, {2:0.#}, {3:0.#})mm",
                deltaMm, next.X, next.Y, next.Z));
        }

        private void OnMoveLastSupportClick(object sender, EventArgs e)
        {
            if (!_lastBuiltPos.HasValue) return;
            Vector3D target = new Vector3D(ParseD(_txtPosE.Text, 0), ParseD(_txtPosN.Text, 0), ParseD(_txtPosU.Text, 3000));
            Vector3D delta = target - _lastBuiltPos.Value;
            if (delta.Length < 0.5)
            {
                SetStatus("Target position is identical to last created support position.");
                return;
            }
            string msg;
            if (_host.MoveLastCreatedSupport(delta, out msg))
            {
                _lastBuiltPos = target;
                UpdatePlacementAidInHost();
            }
            SetStatus(msg);
        }

        private void UpdatePlacementAidInHost()
        {
            if (_host == null || !_host.SupportsInteractive3DPick || _chkShow3DAid == null || !_chkShow3DAid.Checked || _selectedStd == null)
                return;
            var req = CollectRequest();
            bool clH = SupportGeometryBuilder.IsHeightFromPipeCenterline(_selectedStd);
            double effH = _selectedStd.UsesShoeHeightCode ? PipeSizeTable.GetShoeHeightFromCode(req.ShoeHeightCode) : req.HeightH;
            _host.ShowPlacementAid(req.Pipe.Position, req.Pipe.Direction, effH, clH, req.Pipe.PipeOdMm, _txtLiveTag.Text);
        }

        private void BindPipeContextToUi()
        {
            _suppressUpdate = true;
            _txtPipeName.Text = _pipe.PipeName;
            if (_cmbNps.Items.Contains(_pipe.NpsSize))
                _cmbNps.SelectedItem = _pipe.NpsSize;

            decimal od = (decimal)_pipe.PipeOdMm;
            if (od >= _numOd.Minimum && od <= _numOd.Maximum) _numOd.Value = od;

            decimal insu = (decimal)_pipe.InsulationThicknessMm;
            if (insu >= _numInsu.Minimum && insu <= _numInsu.Maximum) _numInsu.Value = insu;

            _txtPosE.Text = _pipe.Position.X.ToString("0.#", CultureInfo.InvariantCulture);
            _txtPosN.Text = _pipe.Position.Y.ToString("0.#", CultureInfo.InvariantCulture);
            _txtPosU.Text = _pipe.Position.Z.ToString("0.#", CultureInfo.InvariantCulture);
            _txtDirE.Text = _pipe.Direction.X.ToString("0.####", CultureInfo.InvariantCulture);
            _txtDirN.Text = _pipe.Direction.Y.ToString("0.####", CultureInfo.InvariantCulture);
            _txtDirU.Text = _pipe.Direction.Z.ToString("0.####", CultureInfo.InvariantCulture);

            // Auto-select Shoe Height Code from Insulation Thickness
            string hCode = PipeSizeTable.GetShoeHeightCode(_pipe.InsulationThicknessMm);
            for (int i = 0; i < _cmbShoeHeight.Items.Count; i++)
            {
                if (_cmbShoeHeight.Items[i].ToString().StartsWith(hCode, StringComparison.OrdinalIgnoreCase))
                {
                    _cmbShoeHeight.SelectedIndex = i;
                    break;
                }
            }

            // Auto-select Material Code from PSPEC
            string matl = string.IsNullOrEmpty(_pipe.MaterialCode) ? "K" : _pipe.MaterialCode;
            for (int i = 0; i < _cmbMatl.Items.Count; i++)
            {
                if (_cmbMatl.Items[i].ToString().StartsWith(matl + " ", StringComparison.OrdinalIgnoreCase))
                {
                    _cmbMatl.SelectedIndex = i;
                    break;
                }
            }

            // Auto-extract AreaNo from Pipe Line Number & auto-pick next free serial so tags never collide!
            if (!_isEditingExistingInstance && _chkAutoAreaFromPipe != null && _chkAutoAreaFromPipe.Checked &&
                !string.IsNullOrEmpty(_pipe.PipeName))
            {
                string autoArea = SupportCodingEngine.ExtractAreaFromPipeName(_pipe.PipeName, _txtAreaNo.Text);
                if (!string.IsNullOrEmpty(autoArea))
                    _txtAreaNo.Text = autoArea;
                SyncNextAvailableSerialForArea(false);
            }

            _lblPipeStatus.Text = string.Format(CultureInfo.InvariantCulture,
                "{0} | {1} | Az {2:0.#}° | Slp {3:0.#}° | BOP={4:0}",
                _pipe.ElementType,
                _pipe.IsVertical ? "VERTICAL" : (_pipe.IsSloped ? "SLOPED" : "HORIZ"),
                _pipe.PlanAzimuthDeg, _pipe.SlopeDeg, _pipe.BopElevationMm);

            _suppressUpdate = false;
        }

        private void OnShoeHeightCodeChanged(object sender, EventArgs e)
        {
            if (_suppressUpdate) return;
            if (_selectedStd != null && _selectedStd.UsesShoeHeightCode && _cmbShoeHeight.SelectedItem != null)
            {
                string hc = _cmbShoeHeight.SelectedItem.ToString().Substring(0, 1);
                decimal sh = (decimal)PipeSizeTable.GetShoeHeightFromCode(hc);
                _suppressUpdate = true;
                if (sh >= _numH.Minimum && sh <= _numH.Maximum) _numH.Value = sh;
                _suppressUpdate = false;
            }
            UpdatePreview();
        }

        private void OnNpsChanged(object sender, EventArgs e)
        {
            if (_suppressUpdate || _cmbNps.SelectedItem == null) return;
            var info = PipeSizeTable.FromNps(_cmbNps.SelectedItem.ToString());
            _suppressUpdate = true;
            _numOd.Value = (decimal)info.OdMm;
            AutoSyncSubTypeForPipeSize();
            _suppressUpdate = false;
            UpdatePreview();
        }

        private void OnInsulationChanged(object sender, EventArgs e)
        {
            if (_suppressUpdate) return;
            string hCode = PipeSizeTable.GetShoeHeightCode((double)_numInsu.Value);
            _suppressUpdate = true;
            for (int i = 0; i < _cmbShoeHeight.Items.Count; i++)
            {
                if (_cmbShoeHeight.Items[i].ToString().StartsWith(hCode, StringComparison.OrdinalIgnoreCase))
                {
                    _cmbShoeHeight.SelectedIndex = i;
                    break;
                }
            }
            if (_selectedStd != null && _selectedStd.UsesShoeHeightCode)
            {
                decimal sh = (decimal)PipeSizeTable.GetShoeHeightFromCode(hCode);
                if (sh >= _numH.Minimum && sh <= _numH.Maximum) _numH.Value = sh;
            }
            _suppressUpdate = false;
            UpdatePreview();
        }

        private void OnAnyInputChanged(object sender, EventArgs e)
        {
            if (!_suppressUpdate) UpdatePreview();
        }

        private SupportBuildRequest CollectRequest()
        {
            _pipe.PipeName = _txtPipeName.Text.Trim();
            _pipe.NpsSize = _cmbNps.SelectedItem != null ? _cmbNps.SelectedItem.ToString() : "6\"";
            _pipe.PipeOdMm = (double)_numOd.Value;
            _pipe.InsulationThicknessMm = (double)_numInsu.Value;
            _pipe.Position = new Vector3D(ParseD(_txtPosE.Text, 0), ParseD(_txtPosN.Text, 0), ParseD(_txtPosU.Text, 3000));
            _pipe.Direction = new Vector3D(ParseD(_txtDirE.Text, 1), ParseD(_txtDirN.Text, 0), ParseD(_txtDirU.Text, 0)).Normalize();

            string matlCode = "K";
            if (_cmbMatl.SelectedItem != null)
                matlCode = _cmbMatl.SelectedItem.ToString().Substring(0, 1);
            _pipe.MaterialCode = matlCode;

            string hCode = "b";
            if (_cmbShoeHeight.SelectedItem != null)
                hCode = _cmbShoeHeight.SelectedItem.ToString().Substring(0, 1);

            string fieldMethod = "S";
            if (_cmbFieldMethod.SelectedItem != null)
                fieldMethod = _cmbFieldMethod.SelectedItem.ToString().Substring(0, 1);

            string memberOvr = "";
            if (_cmbMemberOverride.SelectedIndex > 0)
                memberOvr = _cmbMemberOverride.SelectedItem.ToString().Split(' ')[0];

            string trunOvr = "";
            if (_cmbTrunnionOverride != null && _cmbTrunnionOverride.SelectedIndex > 0)
                trunOvr = _cmbTrunnionOverride.SelectedItem.ToString();

            SupportTagNamingMode tagMode = SupportTagNamingMode.StandardP0206;
            if (_cmbTagMode != null && _cmbTagMode.SelectedIndex >= 0 && _cmbTagMode.SelectedIndex <= 3)
                tagMode = (SupportTagNamingMode)_cmbTagMode.SelectedIndex;

            return new SupportBuildRequest
            {
                Standard = _selectedStd,
                Pipe = _pipe,
                TargetZone = _cmbZone.Text.Trim(),
                AreaNo = _txtAreaNo.Text.Trim(),
                SerialNo = _txtSerialNo.Text.Trim(),
                TagNamingMode = tagMode,
                CustomTagOverride = (tagMode == SupportTagNamingMode.CustomManual && _txtLiveTag != null) ? _txtLiveTag.Text.Trim() : "",
                SubType = (_cmbSubType.Enabled && _cmbSubType.SelectedItem != null) ? _cmbSubType.SelectedItem.ToString() : "",
                FieldMethod = fieldMethod,
                MaterialCode = matlCode,
                ShoeHeightCode = hCode,
                LongerShoe = _chkLongShoe.Checked,
                IncludeReinfPad = _chkReinfPad.Checked,
                CreateAttaForIsodraft = _chkCreateAtta.Checked,
                HeightH = (double)_numH.Value,
                SpanA = (double)_numA.Value,
                OffsetB = (double)_numB.Value,
                RotationDeg = (double)_numRot.Value,
                RollDeg = _numRoll != null ? (double)_numRoll.Value : 0.0,
                LightweightModel = _chkFast3DModel != null && _chkFast3DModel.Checked,
                MotherPipeSize = _cmbMotherPipe.SelectedItem != null ? _cmbMotherPipe.SelectedItem.ToString() : "10\"",
                OverrideMemberSize = memberOvr,
                OverrideHeightH = (double)_numOvrH.Value,
                OverrideLengthL = (double)_numOvrL.Value,
                OverrideWidthB = (double)_numOvrW.Value,
                OverrideThicknessT = (double)_numOvrT.Value,
                OverrideClearanceMm = (double)_numOvrGap.Value,
                OverrideTrunnionSize = trunOvr,
                ReplaceExistingStruRef = _isEditingExistingInstance ? _editingStruRef : "",
                ReplaceExistingAttaRef = _isEditingExistingInstance ? _editingAttaRef : "",
                ReplaceExistingTag = _isEditingExistingInstance ? _editingOrigTag : ""
            };
        }

        private SupportBuildResult UpdatePreview()
        {
            if (_selectedStd == null) return null;
            try
            {
                var req = CollectRequest();
                var res = _builder.Build(req, _config, _host.IsE3d);

                if (_cmbTagMode == null || _cmbTagMode.SelectedIndex != 3)
                {
                    _suppressUpdate = true;
                    _txtLiveTag.Text = res.SupportTag;
                    _suppressUpdate = false;
                }
                var d = res.ResolvedDimension;
                string memberText = string.IsNullOrEmpty(d.MemberSize) ? "-" : d.MemberSize + " (" + StructuralProfileTable.Get(d.MemberSize).Designation + ")";
                string trunText = string.IsNullOrEmpty(d.TrunnionSize) ? "-" : d.TrunnionSize;
                bool clH = SupportGeometryBuilder.IsHeightFromPipeCenterline(_selectedStd);
                double elevE = clH ? req.Pipe.Position.Z : req.Pipe.BopElevationMm;
                double effH = _selectedStd.UsesShoeHeightCode ? PipeSizeTable.GetShoeHeightFromCode(req.ShoeHeightCode) : req.HeightH;
                double elevF = (_selectedStd.Archetype == GeometryArchetype.PortalFrameHanging || _selectedStd.Code == "RS28")
                    ? (elevE + effH) : (elevE - effH);
                var mtoPreview = SupportMtoEngine.ExtractFromBuild(req, res, "Preview");

                _lblStdInfo.Text = string.Format(CultureInfo.InvariantCulture,
                    "TAG: [ {0} ]  |  Pg.{1} | {2} ({3}) | Member: {4} | Trunnion: {5} | Est. Steel: {6:0.0} kg\r\nELEV \"E\" ({7})={8:0}mm | ELEV \"F\"={9:0}mm (H={10:0}mm) | Az={11:0.#}° | Slope={12:0.#}° | Matl: {13}",
                    res.SupportTag, _selectedStd.SheetPage, _selectedStd.Code, _selectedStd.PipeSizeRange,
                    memberText, trunText, mtoPreview.TotalSteelWeightKg,
                    clH ? "CL" : "BOP", elevE, elevF, effH,
                    req.Pipe.PlanAzimuthDeg, req.Pipe.SlopeDeg, _selectedStd.MaterialSummary);

                _lblWarnings.Text = res.Warnings.Count > 0 ? "WARNING: " + string.Join(" | ", res.Warnings.ToArray()) : "";
                _txtScriptPreview.Text = res.GeneratedScript;
                if (_schematic != null) _schematic.SetData(req, res);
                return res;
            }
            catch (Exception ex)
            {
                _lblWarnings.Text = "Error: " + ex.Message;
                return null;
            }
        }

        private void OnCreateSupportClick(object sender, EventArgs e)
        {
            var res = UpdatePreview();
            if (res == null) return;

            if (_host.IsConnected)
            {
                string msg;
                var req = CollectRequest();
                bool ok = _host.ExecuteBuild(req, res, out msg);
                SetStatus(msg);
                if (ok)
                {
                    _lastBuiltPos = req.Pipe.Position;
                    bool canTransform = _host.SupportsInteractive3DPick || (_host is IExternalPickHost);
                    if (_btnMoveLast != null) _btnMoveLast.Enabled = canTransform;
                    if (_btnRotLast != null) _btnRotLast.Enabled = canTransform;
                    if (_isEditingExistingInstance && !string.IsNullOrEmpty(_editingOrigTag) &&
                        !string.Equals(_editingOrigTag, res.SupportTag, StringComparison.OrdinalIgnoreCase))
                    {
                        _mtoLedger.RemoveByTag(_editingOrigTag);
                    }
                    _mtoLedger.AddOrReplace(SupportMtoEngine.ExtractFromBuild(req, res, _isEditingExistingInstance ? "Updated" : "Created"));
                    if (!_isEditingExistingInstance && _chkAutoIncSerial.Checked) IncrementSerial();
                    MessageBox.Show((_isEditingExistingInstance ? "Support updated successfully:\r\n" : "Support created successfully:\r\n") + res.SupportTag + "\r\n\r\n" + msg,
                        _isEditingExistingInstance ? "Support Updated" : "Support Created", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    if (_isEditingExistingInstance)
                    {
                        if (_host is IExternalPickHost)
                        {
                            DialogResult = DialogResult.OK;
                            Close();
                        }
                        else
                        {
                            // In modeless PDMS / E3D, update tracked refs to the newly rebuilt STRU & ATTA
                            // so the designer can keep tweaking parameters or click "+ New Support" anytime!
                            var editHost = _host as ISupportEditHost;
                            if (editHost != null && !string.IsNullOrEmpty(editHost.LastCreatedSupportRef))
                                _editingStruRef = editHost.LastCreatedSupportRef;
                            else
                                _editingStruRef = SupportCodingEngine.ToPdmsName(res.SupportTag);

                            _editingAttaRef = (editHost != null) ? (editHost.LastCreatedAttaRef ?? "") : "";
                            _editingOrigTag = res.SupportTag;
                            UpdatePreview();
                            SetStatus("Updated support [" + res.SupportTag + "] in " + _host.HostName + ". Tweak further or click '+ New Support'.");
                        }
                    }
                }
                else
                {
                    MessageBox.Show("Execution reported an issue:\r\n" + msg,
                        "Host Notice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                Clipboard.SetText(res.GeneratedScript);
                if (_chkAutoIncSerial.Checked) IncrementSerial();
                SetStatus("Standalone mode: Macro for " + res.SupportTag + " copied to clipboard.");
                MessageBox.Show("Standalone Preview Mode:\r\nSupport macro for [" + res.SupportTag + "] has been copied to clipboard.\r\nYou can paste it directly into PDMS/E3D Command Window or use Export .mac.",
                    "Macro Ready", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void OnExportMacroClick(object sender, EventArgs e)
        {
            var res = UpdatePreview();
            if (res == null) return;

            using (var sfd = new SaveFileDialog())
            {
                sfd.Filter = "AVEVA Macro (*.mac)|*.mac|Text File (*.txt)|*.txt";
                sfd.FileName = res.SupportTag.Replace("\"", "") + ".mac";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, res.GeneratedScript, Encoding.ASCII);
                    SetStatus("Exported macro to: " + sfd.FileName);
                }
            }
        }

        private void OnOpenMtoClick(object sender, EventArgs e)
        {
            string activeLine = _txtPipeName != null ? _txtPipeName.Text.Trim() : (_pipe != null ? _pipe.PipeName : "");
            Func<SupportMtoRecord> previewFactory = () =>
            {
                var res = UpdatePreview();
                return res != null ? SupportMtoEngine.ExtractFromBuild(CollectRequest(), res, "Preview") : null;
            };

            // Revit uses a modal ExternalCommand transaction lifecycle -> ShowDialog;
            // AVEVA PDMS 12.1 SP4 & E3D MUST open modelessly so Command.RunInPdms() is never blocked by a nested modal loop!
            if (_host is IExternalPickHost)
            {
                using (var dlg = new MtoReportForm(_host, _mtoLedger, _cmbZone.Text.Trim(), previewFactory, activeLine))
                {
                    dlg.ShowDialog(this);
                }
                return;
            }

            if (_mtoForm != null && !_mtoForm.IsDisposed)
            {
                _mtoForm.BringToFront();
                _mtoForm.Activate();
                _mtoForm.SyncForActiveLine(activeLine);
                return;
            }

            _mtoForm = new MtoReportForm(_host, _mtoLedger, _cmbZone.Text.Trim(), previewFactory, activeLine);
            _mtoForm.FormClosed += (s, args) => { _mtoForm = null; };
            _mtoForm.Show(this);
        }

        private void OnOpenConfigClick(object sender, EventArgs e)
        {
            using (var dlg = new ConfigEditorForm(_config, _configPath))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    RefreshZones();
                    UpdatePreview();
                    SetStatus("Catalog configuration saved.");
                }
            }
        }

        /// <summary>
        /// Pre-loads an existing placed support's full parametric state (e.g. for "Edit Selected Support" in Revit).
        /// </summary>
        public void LoadRequestForEdit(SupportBuildRequest existingReq)
        {
            if (existingReq == null) return;
            _isEditingExistingInstance = true;
            _editingStruRef = existingReq.ReplaceExistingStruRef ?? "";
            _editingAttaRef = existingReq.ReplaceExistingAttaRef ?? "";
            _editingOrigTag = existingReq.ReplaceExistingTag ?? "";

            bool isRevitModal = (_host is IExternalPickHost);
            if (_btnCreateMain != null)
            {
                _btnCreateMain.Text = isRevitModal ? "Update Support Family" : "Update Support in Model";
                _btnCreateMain.BackColor = Color.FromArgb(0, 102, 204);
            }
            if (_btnExitEditMode != null)
                _btnExitEditMode.Visible = !isRevitModal;
            if (_txtLiveTag != null)
                _txtLiveTag.BackColor = Color.FromArgb(255, 243, 205);
            if (_chkAutoIncSerial != null) _chkAutoIncSerial.Checked = false;

            if (existingReq.Pipe != null)
            {
                _pipe = existingReq.Pipe;
                BindPipeContextToUi();
            }

            if (existingReq.Standard != null)
            {
                _suppressUpdate = true;
                _cmbCategory.SelectedIndex = 0;
                _txtSearch.Text = "";
                _suppressUpdate = false;
                RefreshStandardList();

                foreach (ListViewItem lvi in _lvStandards.Items)
                {
                    var def = lvi.Tag as SupportStandardDef;
                    if (def != null && string.Equals(def.Code, existingReq.Standard.Code, StringComparison.OrdinalIgnoreCase))
                    {
                        lvi.Selected = true;
                        lvi.EnsureVisible();
                        break;
                    }
                }
            }

            _suppressUpdate = true;
            if (!string.IsNullOrEmpty(existingReq.TargetZone) && _cmbZone != null)
                _cmbZone.Text = existingReq.TargetZone;
            if (!string.IsNullOrEmpty(existingReq.AreaNo)) _txtAreaNo.Text = existingReq.AreaNo;
            if (!string.IsNullOrEmpty(existingReq.SerialNo)) _txtSerialNo.Text = existingReq.SerialNo;
            if (!string.IsNullOrEmpty(existingReq.SubType) && _cmbSubType.Items.Contains(existingReq.SubType))
                _cmbSubType.SelectedItem = existingReq.SubType;
            if (!string.IsNullOrEmpty(existingReq.FieldMethod))
            {
                for (int i = 0; i < _cmbFieldMethod.Items.Count; i++)
                    if (_cmbFieldMethod.Items[i].ToString().StartsWith(existingReq.FieldMethod + " ", StringComparison.OrdinalIgnoreCase))
                    { _cmbFieldMethod.SelectedIndex = i; break; }
            }
            if (!string.IsNullOrEmpty(existingReq.MaterialCode))
            {
                for (int i = 0; i < _cmbMatl.Items.Count; i++)
                    if (_cmbMatl.Items[i].ToString().StartsWith(existingReq.MaterialCode + " ", StringComparison.OrdinalIgnoreCase))
                    { _cmbMatl.SelectedIndex = i; break; }
            }
            if (!string.IsNullOrEmpty(existingReq.ShoeHeightCode))
            {
                for (int i = 0; i < _cmbShoeHeight.Items.Count; i++)
                    if (_cmbShoeHeight.Items[i].ToString().StartsWith(existingReq.ShoeHeightCode, StringComparison.OrdinalIgnoreCase))
                    { _cmbShoeHeight.SelectedIndex = i; break; }
            }
            _chkLongShoe.Checked = existingReq.LongerShoe;
            _chkReinfPad.Checked = existingReq.IncludeReinfPad;
            _chkCreateAtta.Checked = existingReq.CreateAttaForIsodraft;
            SetDecimalSafe(_numH, existingReq.HeightH);
            SetDecimalSafe(_numA, existingReq.SpanA);
            SetDecimalSafe(_numB, existingReq.OffsetB);
            SetDecimalSafe(_numRot, existingReq.RotationDeg);
            if (_numRoll != null) SetDecimalSafe(_numRoll, existingReq.RollDeg);
            SetDecimalSafe(_numOvrH, existingReq.OverrideHeightH);
            SetDecimalSafe(_numOvrL, existingReq.OverrideLengthL);
            SetDecimalSafe(_numOvrW, existingReq.OverrideWidthB);
            SetDecimalSafe(_numOvrT, existingReq.OverrideThicknessT);
            SetDecimalSafe(_numOvrGap, existingReq.OverrideClearanceMm);
            if (!string.IsNullOrEmpty(existingReq.MotherPipeSize) && _cmbMotherPipe.Items.Contains(existingReq.MotherPipeSize))
                _cmbMotherPipe.SelectedItem = existingReq.MotherPipeSize;
            if (!string.IsNullOrEmpty(existingReq.OverrideMemberSize))
            {
                for (int i = 1; i < _cmbMemberOverride.Items.Count; i++)
                    if (_cmbMemberOverride.Items[i].ToString().StartsWith(existingReq.OverrideMemberSize + " ", StringComparison.OrdinalIgnoreCase))
                    { _cmbMemberOverride.SelectedIndex = i; break; }
            }
            if (!string.IsNullOrEmpty(existingReq.OverrideTrunnionSize) && _cmbTrunnionOverride.Items.Contains(existingReq.OverrideTrunnionSize))
                _cmbTrunnionOverride.SelectedItem = existingReq.OverrideTrunnionSize;
            _suppressUpdate = false;
            UpdatePreview();
            SetStatus(isRevitModal
                ? "Editing existing Revit Pipe Support Family [" + _txtLiveTag.Text + "] — adjust parameters and click 'Update Support Family'."
                : "EDIT MODE: Editing existing support [" + (!string.IsNullOrEmpty(_editingOrigTag) ? _editingOrigTag : _txtLiveTag.Text) + "] — modify any parameter/type and click 'Update Support in Model'.");
        }

        private static void SetDecimalSafe(NumericUpDown num, double val)
        {
            if (num == null) return;
            decimal d = (decimal)val;
            if (d < num.Minimum) d = num.Minimum;
            if (d > num.Maximum) d = num.Maximum;
            num.Value = d;
        }

        private void IncrementSerial()
        {
            SyncNextAvailableSerialForArea(false);
        }

        private void SyncNextAvailableSerialForArea(bool scanLiveModelIfConnected)
        {
            var existingTags = new List<string>();
            if (_mtoLedger != null && _mtoLedger.Records != null)
            {
                foreach (var r in _mtoLedger.Records)
                {
                    if (r != null && !string.IsNullOrEmpty(r.SupportTag))
                        existingTags.Add(r.SupportTag);
                }
            }

            if (scanLiveModelIfConnected && _host != null && _host.IsConnected)
            {
                string scanMsg;
                var liveRecs = _host.ScanModelSupportsForMto(_cmbZone != null ? _cmbZone.Text.Trim() : "", out scanMsg);
                if (liveRecs != null)
                {
                    foreach (var lr in liveRecs)
                    {
                        if (lr != null && !string.IsNullOrEmpty(lr.SupportTag))
                            existingTags.Add(lr.SupportTag);
                    }
                }
            }

            int width = Math.Max(3, (_txtSerialNo != null ? _txtSerialNo.Text.Trim().Length : 3));
            string nextSer = SupportCodingEngine.FindNextAvailableSerial(existingTags, _txtAreaNo != null ? _txtAreaNo.Text.Trim() : "100", width);

            // Also ensure it advances past current typed serial if current serial wasn't in ledger yet
            int curN, nextN;
            if (int.TryParse(_txtSerialNo != null ? _txtSerialNo.Text.Trim() : "0", out curN) &&
                int.TryParse(nextSer, out nextN) &&
                !scanLiveModelIfConnected && curN >= nextN)
            {
                nextSer = (curN + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');
            }

            bool prevSup = _suppressUpdate;
            _suppressUpdate = true;
            if (_txtSerialNo != null) _txtSerialNo.Text = nextSer;
            _suppressUpdate = prevSup;

            if (!prevSup)
            {
                UpdatePreview();
                if (scanLiveModelIfConnected)
                    SetStatus("Auto-assigned next unused Serial No [" + nextSer + "] for Area " + _txtAreaNo.Text.Trim() + ".");
            }
        }

        private void OnSafeDeleteSupportOrAttaClick(object sender, EventArgs e)
        {
            var editHost = _host as ISupportEditHost;
            if (editHost == null || !_host.IsConnected) return;

            string delTag;
            string msg;
            if (editHost.DeleteSelectedSupportOrAtta(out delTag, out msg))
            {
                if (!string.IsNullOrEmpty(delTag) && _mtoLedger != null)
                    _mtoLedger.RemoveByTag(delTag);
                if (_isEditingExistingInstance && string.Equals(_editingOrigTag, delTag, StringComparison.OrdinalIgnoreCase))
                    ExitEditMode();
            }
            SetStatus(msg);
        }

        private void OnToggle3DSupportTagsClick(object sender, EventArgs e)
        {
            var editHost = _host as ISupportEditHost;
            if (editHost == null || !_host.IsConnected) return;

            _3dTagsVisible = !_3dTagsVisible;
            string msg;
            editHost.Set3DSupportTagsVisible(_3dTagsVisible, _cmbZone != null ? _cmbZone.Text.Trim() : "", out msg);
            if (_btnToggle3DTags != null)
            {
                _btnToggle3DTags.Text = _3dTagsVisible ? "Hide Tags" : "3D Tags";
                _btnToggle3DTags.BackColor = _3dTagsVisible ? Color.FromArgb(22, 163, 74) : Color.FromArgb(224, 242, 254);
                _btnToggle3DTags.ForeColor = _3dTagsVisible ? Color.White : Color.FromArgb(3, 105, 161);
            }
            SetStatus(msg);
        }

        private void OnOpenAutoBuildFromAttaClick(object sender, EventArgs e)
        {
            var nwdHost = _host as INwdLineClassHost;
            if (nwdHost == null) return;

            if (_attaAutoForm != null && !_attaAutoForm.IsDisposed)
            {
                _attaAutoForm.BringToFront();
                _attaAutoForm.Activate();
                return;
            }

            string zone = (_cmbZone != null && !string.IsNullOrEmpty(_cmbZone.Text)) ? _cmbZone.Text : "/ZONE-PIPE-SUPPORTS";
            _attaAutoForm = new AttaAutoSupportForm(_host, nwdHost, _repo, _config, zone);
            _attaAutoForm.FormClosed += (s, args) => { _attaAutoForm = null; };
            _attaAutoForm.Show(this);
        }

        private void OnOpenPdmsIfcExporterClick(object sender, EventArgs e)
        {
            var nwdHost = _host as INwdLineClassHost;
            if (nwdHost == null) return;

            if (_ifcExportForm != null && !_ifcExportForm.IsDisposed)
            {
                _ifcExportForm.BringToFront();
                _ifcExportForm.Activate();
                return;
            }

            _ifcExportForm = new PdmsIfcExportForm(nwdHost);
            _ifcExportForm.FormClosed += (s, args) => { _ifcExportForm = null; };
            _ifcExportForm.Show(this);
        }

        private void OnOpenNwdLineClassColorsClick(object sender, EventArgs e)
        {
            var nwdHost = _host as INwdLineClassHost;
            if (nwdHost == null) return;

            // Open modelessly in PDMS 12.1 SP4 / E3D so Command.RunInPdms() executes freely without modal loop blocking!
            if (_nwdColorForm != null && !_nwdColorForm.IsDisposed)
            {
                _nwdColorForm.BringToFront();
                _nwdColorForm.Activate();
                return;
            }

            _nwdColorForm = new LineClassColorForm(null, null, nwdHost);
            _nwdColorForm.FormClosed += (s, args) => { _nwdColorForm = null; };
            _nwdColorForm.Show(this);
        }

        private void SetStatus(string msg)
        {
            _lblFooterStatus.Text = msg;
        }

        private static double ParseD(string text, double fallback)
        {
            double v;
            if (double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }
    }
}
