using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// 1-Click Automatic 3D Pipe Support Generator from PDMS/E3D ATTA Tags (STEX / Name / Description).
    /// Scans all ATTAs in the chosen SITE / ZONE / CE, auto-identifies the VFR 119-Standard Support Type &amp; SubType,
    /// allows editing Height H / Rotation / Type before building, and batch-creates all 3D Supports in PDMS/E3D!
    /// Strictly .NET Framework 3.5 compatible.
    /// </summary>
    public class AttaAutoSupportForm : Form
    {
        private readonly IHostBridge _host;
        private readonly INwdLineClassHost _nwdHost;
        private readonly StandardSupportRepository _repo;
        private readonly SupportGeometryBuilder _builder;
        private readonly SupportConfig _config;
        private readonly List<ParsedAttaSupportSpec> _rows = new List<ParsedAttaSupportSpec>();
        private List<ScannedAttaSupportItem> _cachedRawAttas = new List<ScannedAttaSupportItem>();
        private List<ScannedStructureSurface> _cachedStructures = new List<ScannedStructureSurface>();
        private List<StandardRangeViolation> _lastViolations = new List<StandardRangeViolation>();
        private string _lastScanMsg = "";

        private ComboBox _cmbScope;
        private ComboBox _cmbTargetZone;
        private NumericUpDown _numDefaultH;
        private CheckBox _chkGroupParallel;
        private NumericUpDown _numMaxPipeGapCm;
        private CheckBox _chkAutoPortal;
        private CheckBox _chkAutoHeight;
        private CheckBox _chkFallbackFloor;
        private NumericUpDown _numFallbackFloorM;
        private Button _btnRangeReport;
        private Button _btnBuild;
        private ProgressBar _progressBar;
        private bool _isBuilding;
        private bool _cancelRequested;
        private DataGridView _grid;
        private Label _lblStatus;
        private Label _lblBadge;

        public AttaAutoSupportForm(
            IHostBridge host,
            INwdLineClassHost nwdHost,
            StandardSupportRepository repo,
            SupportConfig config,
            string initialTargetZone)
        {
            _host = host;
            _nwdHost = nwdHost;
            _repo = repo ?? new StandardSupportRepository();
            _builder = new SupportGeometryBuilder(_repo);
            _config = config ?? new SupportConfig();

            BuildUi(initialTargetZone);
            // Open instantaneously (<100ms): let user pick SITE/ZONE/[CE] first before running PDMS scan!
        }

        private void BuildUi(string initialTargetZone)
        {
            Text = "Piping Tools — ساخت خودکار ساپورت‌های سه‌بعدی از روی تگ ATTA در PDMS / E3D";
            Size = new Size(1020, 680);
            MinimumSize = new Size(880, 560);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9F);
            BackColor = VfrBrandingBar.CanvasLight;

            // ================= HEADER =================
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 66,
                BackColor = VfrBrandingBar.SlateDark,
                Padding = new Padding(16, 10, 16, 10)
            };
            header.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.AccentCyan, 3))
                    e.Graphics.DrawLine(p, 0, header.Height - 2, header.Width, header.Height - 2);
            };
            header.Controls.Add(new Label
            {
                Text = "ساخت خودکار ساپورت‌های سه‌بعدی از روی تگ‌های ATTA (Auto-Build Supports from ATTA)",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11.2F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "اسکن اتچمنت‌های لوله (STEX / Name)، تشخیص خودکار تیپ از ۱۱9 استاندارد کاتالوگ و ساخت یک‌جای ساپورت‌ها بدون ایجاد ATTA تکراری",
                ForeColor = VfrBrandingBar.SlateMuted,
                Font = new Font("Segoe UI", 8.3F),
                AutoSize = true,
                Location = new Point(17, 36)
            });
            _lblBadge = new Label
            {
                Text = "0 ATTAs",
                ForeColor = Color.FromArgb(186, 230, 253),
                BackColor = Color.FromArgb(30, 58, 138),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                AutoSize = false,
                Size = new Size(120, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 136, 18)
            };
            header.Controls.Add(_lblBadge);

            // ================= TOP SCOPE, TARGET ZONE & SMART OPTIMIZATION BAR =================
            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 122,
                BackColor = Color.White,
                Padding = new Padding(14, 8, 14, 8)
            };
            topBar.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            var lblScope = new Label { Text = "محدوده اسکن (SITE / ZONE):", AutoSize = true, Location = new Point(14, 12), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = VfrBrandingBar.SlateMid };
            _cmbScope = new ComboBox { Location = new Point(176, 9), Width = 310, DropDownWidth = 460, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbScope.Items.Add(new PdmsScopeItem { Kind = "ALL", PdmsExpr = "", DisplayText = "(All Piping Sites in MDB)" });
            int defaultScopeIdx = 0;
            var cachedZones = new List<string>();
            if (_nwdHost != null)
            {
                string ceLabel;
                string ceExpr = _nwdHost.GetActiveCeScopeExpression(out ceLabel);
                if (!string.IsNullOrEmpty(ceExpr))
                {
                    _cmbScope.Items.Add(new PdmsScopeItem { Kind = "CE", PdmsExpr = ceExpr, DisplayText = "[CE] " + ceLabel });
                    defaultScopeIdx = 1; // Default to active [CE] for fast targeted scanning!
                }
                foreach (var sc in _nwdHost.GetAvailableSitesAndZones())
                {
                    _cmbScope.Items.Add(sc);
                    if (sc != null && string.Equals(sc.Kind, "ZONE", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(sc.PdmsExpr))
                        cachedZones.Add(sc.PdmsExpr);
                }
            }
            _cmbScope.SelectedIndex = defaultScopeIdx;

            var btnScan = new Button { Text = "↻ اسکن ATTAها از PDMS", Location = new Point(496, 8), Width = 172, Height = 28 };
            VfrBrandingBar.StyleModernButton(btnScan, VfrBrandingBar.AccentBlue, Color.White, true);
            btnScan.Click += (s, e) => ScanAttasFromPdms();

            var lblH = new Label { Text = "ارتفاع پیش‌فرض H (mm):", AutoSize = true, Location = new Point(682, 12), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numDefaultH = new NumericUpDown { Location = new Point(822, 9), Width = 84, Minimum = 100, Maximum = 5000, Increment = 50, Value = 500 };

            // Row 2: Target Support Zone (reuses already-fetched ZONE list for instant startup!) + Select buttons
            var lblZone = new Label { Text = "زون ذخیره ساپورت (Target ZONE):", AutoSize = true, Location = new Point(14, 48), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = VfrBrandingBar.SlateMid };
            _cmbTargetZone = new ComboBox { Location = new Point(196, 45), Width = 290, DropDownStyle = ComboBoxStyle.DropDown };
            foreach (string z in cachedZones)
                if (!string.IsNullOrEmpty(z) && !_cmbTargetZone.Items.Contains(z))
                    _cmbTargetZone.Items.Add(z);
            _cmbTargetZone.Text = string.IsNullOrEmpty(initialTargetZone) ? "/ZONE-PIPE-SUPPORTS" : initialTargetZone;

            var btnSelRecognized = new Button { Text = "انتخاب شناسایی‌شده‌ها", Location = new Point(496, 44), Width = 148, Height = 27 };
            VfrBrandingBar.StyleSecondaryButton(btnSelRecognized);
            btnSelRecognized.Click += (s, e) => SetSelectionMode(true, true);

            var btnSelAll = new Button { Text = "انتخاب همه", Location = new Point(650, 44), Width = 92, Height = 27 };
            VfrBrandingBar.StyleSecondaryButton(btnSelAll);
            btnSelAll.Click += (s, e) => SetSelectionMode(true, false);

            var btnSelNone = new Button { Text = "عدم انتخاب", Location = new Point(748, 44), Width = 92, Height = 27 };
            VfrBrandingBar.StyleSecondaryButton(btnSelNone);
            btnSelNone.Click += (s, e) => SetSelectionMode(false, false);

            // Row 3: Smart Engineering Optimization Controls (Multi-Pipe Clear Gap 10-15cm + Auto-Height to Structure/STEP)
            _chkGroupParallel = new CheckBox
            {
                Text = "تجمیع لوله‌های مجاور (سایز معادل)",
                Checked = true,
                AutoSize = true,
                Location = new Point(14, 86),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161)
            };
            _chkGroupParallel.CheckedChanged += (s, e) =>
            {
                if (_numMaxPipeGapCm != null) _numMaxPipeGapCm.Enabled = _chkGroupParallel.Checked;
                ApplySmartOptimizationAndBind();
            };

            var lblGap = new Label
            {
                Text = "فاصله≤(cm):",
                AutoSize = true,
                Location = new Point(220, 87),
                Font = new Font("Segoe UI", 8.0F, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161)
            };
            _numMaxPipeGapCm = new NumericUpDown
            {
                Location = new Point(292, 84),
                Width = 54,
                Minimum = 1,
                Maximum = 100,
                DecimalPlaces = 0,
                Increment = 5,
                Value = 20
            };
            _numMaxPipeGapCm.ValueChanged += (s, e) => ApplySmartOptimizationAndBind();

            _chkAutoPortal = new CheckBox
            {
                Text = "دوپایه (>1.4m)",
                Checked = true,
                AutoSize = true,
                Location = new Point(354, 86),
                Font = new Font("Segoe UI", 8.0F),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _chkAutoPortal.CheckedChanged += (s, e) => ApplySmartOptimizationAndBind();

            _chkAutoHeight = new CheckBox
            {
                Text = "ارتفاع خودکار تا سازه/STEP",
                Checked = true,
                AutoSize = true,
                Location = new Point(462, 86),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                ForeColor = Color.FromArgb(21, 128, 61)
            };
            _chkAutoHeight.CheckedChanged += (s, e) => ApplySmartOptimizationAndBind();

            _chkFallbackFloor = new CheckBox
            {
                Text = "کف جایگزین (m):",
                Checked = false,
                AutoSize = true,
                Location = new Point(650, 86),
                Font = new Font("Segoe UI", 8.0F),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _chkFallbackFloor.CheckedChanged += (s, e) =>
            {
                _numFallbackFloorM.Enabled = _chkFallbackFloor.Checked;
                ApplySmartOptimizationAndBind();
            };

            _numFallbackFloorM = new NumericUpDown
            {
                Location = new Point(764, 84),
                Width = 86,
                Minimum = -5000M,
                Maximum = 10000M,
                DecimalPlaces = 2,
                Increment = 0.5M,
                Value = 0.00M,
                Enabled = false
            };
            _numFallbackFloorM.ValueChanged += (s, e) => ApplySmartOptimizationAndBind();

            topBar.Controls.AddRange(new Control[]
            {
                lblScope, _cmbScope, btnScan, lblH, _numDefaultH,
                lblZone, _cmbTargetZone, btnSelRecognized, btnSelAll, btnSelNone,
                _chkGroupParallel, lblGap, _numMaxPipeGapCm, _chkAutoPortal, _chkAutoHeight, _chkFallbackFloor, _numFallbackFloorM
            });

            // ================= DATA GRID =================
            var gridWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 8), BackColor = VfrBrandingBar.CanvasLight };
            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                EnableHeadersVisualStyles = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            _grid.RowTemplate.Height = 28;
            _grid.ColumnHeadersHeight = 32;
            _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = VfrBrandingBar.SlateMid,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold)
            };

            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ColSel", HeaderText = "ساخت", FillWeight = 5 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColTag", HeaderText = "تگ ATTA / گروه", FillWeight = 15 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColStd", HeaderText = "تیپ", FillWeight = 7 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColSub", HeaderText = "زیرتیپ", FillWeight = 5 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColNps", HeaderText = "سایز معادل", FillWeight = 7, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColH", HeaderText = "ارتفاع H", FillWeight = 7 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColSpanA", HeaderText = "دهانه A", FillWeight = 7 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColRot", HeaderText = "چرخش °", FillWeight = 6 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColLine", HeaderText = "شماره خط (PIPE)", FillWeight = 14, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColPos", HeaderText = "مختصات E, N, U (m)", FillWeight = 13, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColNote", HeaderText = "وضعیت هوشمند (سایز معادل / سازه)", FillWeight = 18, ReadOnly = true });

            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += OnGridCellValueChanged;

            gridWrap.Controls.Add(_grid);

            // ================= FOOTER =================
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 74, BackColor = Color.White, Padding = new Padding(14, 8, 14, 8) };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            _lblStatus = new Label { Text = "آماده — محدوده (CE / ZONE / SITE) را انتخاب و دکمه «↻ اسکن ATTAها از PDMS» را بزنید.", AutoSize = true, Location = new Point(14, 10), ForeColor = Color.FromArgb(30, 64, 175), Font = new Font("Segoe UI", 8.4F, FontStyle.Bold) };

            _progressBar = new ProgressBar
            {
                Location = new Point(14, 38),
                Size = new Size(380, 20),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };

            _btnRangeReport = new Button
            {
                Text = "گزارش رنج استاندارد (0)",
                Width = 188,
                Height = 40,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleSecondaryButton(_btnRangeReport);
            _btnRangeReport.Click += (s, e) => ShowRangeComplianceReportDialog();

            _btnBuild = new Button
            {
                Text = "» ساخت خودکار ساپورت‌های انتخابی در PDMS",
                Width = 274,
                Height = 40,
                Font = new Font("Segoe UI", 9.2F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(_btnBuild, VfrBrandingBar.AccentGreen, Color.White, true);
            _btnBuild.Click += OnBuildSelectedSupportsClick;

            var btnClose = new Button
            {
                Text = "بستن",
                Width = 86,
                Height = 40
            };
            VfrBrandingBar.StyleSecondaryButton(btnClose);
            btnClose.Click += (s, e) => Close();

            Action layoutPdmsFooter = () =>
            {
                int w = footer.ClientSize.Width;
                btnClose.Location = new Point(Math.Max(420, w - btnClose.Width - 12), 18);
                _btnBuild.Location = new Point(Math.Max(220, btnClose.Left - _btnBuild.Width - 8), 18);
                _btnRangeReport.Location = new Point(Math.Max(14, _btnBuild.Left - _btnRangeReport.Width - 8), 18);
                _progressBar.Width = Math.Max(160, _btnRangeReport.Left - 24);
            };
            footer.Resize += (s, e) => layoutPdmsFooter();

            footer.Controls.AddRange(new Control[] { _lblStatus, _progressBar, _btnRangeReport, _btnBuild, btnClose });
            layoutPdmsFooter();

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(gridWrap);
            Controls.Add(topBar);
            Controls.Add(footer);
            Controls.Add(sponsorBar);
            Controls.Add(header);
        }

        private string GetSelectedScopeExpression()
        {
            if (_cmbScope == null || _cmbScope.SelectedIndex <= 0) return "";
            var item = _cmbScope.SelectedItem as PdmsScopeItem;
            return item != null ? (item.PdmsExpr ?? "") : _cmbScope.SelectedItem.ToString();
        }

        private void ScanAttasFromPdms()
        {
            if (_nwdHost == null) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                string msg;
                _cachedRawAttas = _nwdHost.ScanPipeAttasForAutoSupport(GetSelectedScopeExpression(), _cmbTargetZone.Text, out msg);
                _lastScanMsg = msg;

                string structMsg = "";
                if (_chkAutoHeight != null && _chkAutoHeight.Checked && _cachedRawAttas.Count > 0)
                {
                    double minX = double.MaxValue, maxX = double.MinValue;
                    double minY = double.MaxValue, maxY = double.MinValue;
                    double minZ = double.MaxValue, maxZ = double.MinValue;
                    for (int i = 0; i < _cachedRawAttas.Count; i++)
                    {
                        Vector3D p = _cachedRawAttas[i].PositionMm;
                        if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                        if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                        if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
                    }
                    _cachedStructures = _nwdHost.ScanStructureSurfacesForAutoHeight(
                        minX, maxX, minY, maxY, minZ, maxZ, out structMsg);
                }
                else
                {
                    _cachedStructures = new List<ScannedStructureSurface>();
                }

                if (!string.IsNullOrEmpty(structMsg))
                    _lastScanMsg = msg + " | " + structMsg;

                ApplySmartOptimizationAndBind();
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void ApplySmartOptimizationAndBind()
        {
            if (_grid == null) return;
            _rows.Clear();
            _grid.Rows.Clear();

            double defH = _numDefaultH != null ? (double)_numDefaultH.Value : 500.0;
            var rawParsed = new List<ParsedAttaSupportSpec>();
            int serial = 1;
            for (int i = 0; i < _cachedRawAttas.Count; i++)
                rawParsed.Add(AttaAutoSupportParser.ParseAtta(_repo, _cachedRawAttas[i], defH, serial++));

            var smartOpts = new SmartAttaOptimizationOptions
            {
                GroupAdjacentParallelPipes = _chkGroupParallel != null && _chkGroupParallel.Checked,
                MaxClearPipeGapMm = _numMaxPipeGapCm != null ? ((double)_numMaxPipeGapCm.Value * 10.0) : 200.0,
                SinglePipeSideOverhangMm = 100.0,
                CrossBeamOverhangMm = 100.0,
                OptimizeSinglePipeCrossBeam = true,
                AutoUpgradeWideTPostToPortal = _chkAutoPortal != null && _chkAutoPortal.Checked,
                AutoCalculateHeightToStructure = _chkAutoHeight != null && _chkAutoHeight.Checked,
                UseFallbackFloorElevation = _chkFallbackFloor != null && _chkFallbackFloor.Checked,
                FallbackFloorElevationMm = _numFallbackFloorM != null ? ((double)_numFallbackFloorM.Value * 1000.0) : 0.0
            };

            SmartOptimizationSummary smartSum;
            var optimized = SmartAttaSupportOptimizer.Optimize(_repo, rawParsed, _cachedStructures, smartOpts, out smartSum);
            _lastViolations = smartSum.RangeViolations;

            int recognized = 0;
            for (int i = 0; i < optimized.Count; i++)
            {
                var parsed = optimized[i];
                var a = parsed.SourceAtta ?? new ScannedAttaSupportItem();
                if (parsed.IsRecognized) recognized++;
                _rows.Add(parsed);

                string posStr = string.Format(CultureInfo.InvariantCulture,
                    "E={0:0.00}, N={1:0.00}, U={2:0.00}",
                    a.PositionMm.X / 1000.0, a.PositionMm.Y / 1000.0, a.PositionMm.Z / 1000.0);
                string spanTxt = parsed.SpanAMm > 0 ? parsed.SpanAMm.ToString("0", CultureInfo.InvariantCulture) : "Auto";

                int idx = _grid.Rows.Add(
                    parsed.Selected,
                    parsed.SupportTag,
                    parsed.StandardCode,
                    parsed.SubType,
                    parsed.NpsSize,
                    parsed.HeightHMm.ToString("0", CultureInfo.InvariantCulture),
                    spanTxt,
                    parsed.RotationDeg.ToString("0", CultureInfo.InvariantCulture),
                    a.PipeName,
                    posStr,
                    parsed.ParseNote);
                _grid.Rows[idx].Tag = parsed;

                if (parsed.HasRangeViolation)
                    _grid.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(254, 226, 226);
                else if (!parsed.IsRecognized)
                    _grid.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(254, 243, 199);
                else if (a.AlreadyHasSupport)
                    _grid.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(241, 245, 249);
                else if (parsed.GroupedPipeCount >= 2)
                    _grid.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(224, 242, 254);
                else if (!string.IsNullOrEmpty(parsed.StructureHitNote))
                    _grid.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(240, 253, 244);
            }

            if (_btnRangeReport != null)
            {
                int vc = _lastViolations.Count;
                _btnRangeReport.Text = vc > 0
                    ? string.Format("⚠ گزارش خروج از رنج ({0})", vc)
                    : "✓ کنترل رنج استاندارد (0)";
                if (vc > 0)
                    VfrBrandingBar.StyleModernButton(_btnRangeReport, Color.FromArgb(220, 38, 38), Color.White, true);
                else
                    VfrBrandingBar.StyleSecondaryButton(_btnRangeReport);
            }

            _lblBadge.Text = string.Format("{0} / {1} Ready", recognized, _rows.Count);
            _lblStatus.Text = string.Format(
                "{0} | گروه: {1} ({2} لوله) | طول خودکار: {3} | خارج از رنج: {4}",
                _lastScanMsg,
                smartSum.MultiPipeGroupsCreated,
                smartSum.IndividualFramesConsolidated,
                smartSum.AutoHeightMatchedToStructureCount + smartSum.AutoHeightFallbackFloorCount,
                _lastViolations.Count);
        }

        private void SetSelectionMode(bool select, bool onlyRecognizedAndNew)
        {
            foreach (DataGridViewRow gr in _grid.Rows)
            {
                var p = gr.Tag as ParsedAttaSupportSpec;
                if (p == null) continue;
                bool val = select && (!onlyRecognizedAndNew || (p.IsRecognized && (p.SourceAtta == null || !p.SourceAtta.AlreadyHasSupport)));
                p.Selected = val;
                gr.Cells[0].Value = val;
            }
        }

        private void OnGridCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var p = _grid.Rows[e.RowIndex].Tag as ParsedAttaSupportSpec;
            if (p == null) return;

            if (e.ColumnIndex == 0)
                p.Selected = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[0].Value);
            else if (e.ColumnIndex == 1)
                p.SupportTag = (_grid.Rows[e.RowIndex].Cells[1].Value ?? "").ToString().Trim();
            else if (e.ColumnIndex == 2)
                p.StandardCode = (_grid.Rows[e.RowIndex].Cells[2].Value ?? "S1").ToString().Trim().ToUpperInvariant();
            else if (e.ColumnIndex == 3)
                p.SubType = (_grid.Rows[e.RowIndex].Cells[3].Value ?? "A").ToString().Trim().ToUpperInvariant();
            else if (e.ColumnIndex == 5)
            {
                double h;
                if (double.TryParse((_grid.Rows[e.RowIndex].Cells[5].Value ?? "").ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out h) && h >= 50)
                    p.HeightHMm = h;
            }
            else if (e.ColumnIndex == 6)
            {
                double spA;
                if (double.TryParse((_grid.Rows[e.RowIndex].Cells[6].Value ?? "").ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out spA) && spA >= 150)
                    p.SpanAMm = spA;
            }
            else if (e.ColumnIndex == 7)
            {
                double r;
                if (double.TryParse((_grid.Rows[e.RowIndex].Cells[7].Value ?? "").ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out r))
                    p.RotationDeg = r;
            }
        }

        private void OnBuildSelectedSupportsClick(object sender, EventArgs e)
        {
            if (_host == null) return;
            if (_isBuilding)
            {
                _cancelRequested = true;
                if (_btnBuild != null) _btnBuild.Text = "در حال توقف...";
                return;
            }

            var toBuild = new List<ParsedAttaSupportSpec>();
            foreach (var p in _rows)
                if (p.Selected) toBuild.Add(p);

            if (toBuild.Count == 0)
            {
                MessageBox.Show("لطفاً حداقل یک ATTA را برای ساخت خودکار ساپورت تیک بزنید.", "Auto-Build Supports", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string targetZone = string.IsNullOrEmpty(_cmbTargetZone.Text.Trim()) ? "/ZONE-PIPE-SUPPORTS" : _cmbTargetZone.Text.Trim();
            int builtCount = 0;
            int failCount = 0;

            _isBuilding = true;
            _cancelRequested = false;
            if (_progressBar != null)
            {
                _progressBar.Minimum = 0;
                _progressBar.Maximum = Math.Max(1, toBuild.Count);
                _progressBar.Value = 0;
            }
            if (_btnBuild != null)
            {
                _btnBuild.Text = "■ توقف عملیات ساخت";
                VfrBrandingBar.StyleModernButton(_btnBuild, Color.FromArgb(220, 38, 38), Color.White, true);
            }

            Cursor = Cursors.WaitCursor;
            try
            {
                var usedBatchTags = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < toBuild.Count; i++)
                {
                    if (_cancelRequested) break;
                    var spec = toBuild[i];
                    // Ensure unique PDMS STRU name when multiple ATTAs share the same generic tag (e.g. RF7F-12"-53-00)
                    string baseTag = string.IsNullOrEmpty(spec.SupportTag) ? (spec.StandardCode + "-" + (i + 1)) : spec.SupportTag.Trim();
                    int dupIdx;
                    if (usedBatchTags.TryGetValue(baseTag, out dupIdx))
                    {
                        dupIdx++;
                        usedBatchTags[baseTag] = dupIdx;
                        spec.SupportTag = baseTag + "-" + dupIdx.ToString("00", CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        usedBatchTags[baseTag] = 1;
                    }

                    double pct = 100.0 * (i + 1) / toBuild.Count;
                    if (_progressBar != null) _progressBar.Value = i + 1;
                    _lblStatus.Text = string.Format("در حال ساخت ({0} از {1} — {2:0.0}%): {3} [{4}]", i + 1, toBuild.Count, pct, spec.SupportTag, spec.StandardCode);
                    Application.DoEvents();

                    // Do NOT create duplicate ATTA because the ATTA already exists on the pipe!
                    SupportBuildRequest req = AttaAutoSupportParser.BuildSupportRequest(_repo, spec, targetZone, false);
                    SupportBuildResult res = _builder.Build(req, _config, _host.IsE3d);
                    string runMsg;
                    if (_host.ExecuteBuild(req, res, out runMsg))
                    {
                        builtCount++;
                        if (spec.SourceAtta != null) spec.SourceAtta.AlreadyHasSupport = true;
                    }
                    else
                    {
                        failCount++;
                    }
                }
            }
            finally
            {
                _isBuilding = false;
                if (_btnBuild != null)
                {
                    _btnBuild.Text = "» ساخت خودکار ساپورت‌های انتخابی در PDMS";
                    VfrBrandingBar.StyleModernButton(_btnBuild, VfrBrandingBar.AccentGreen, Color.White, true);
                }
                Cursor = Cursors.Default;
            }

            string summary = string.Format(
                "ساخت خودکار ساپورت‌ها از روی ATTAها در {0} تکمیل شد:\r\n• ساپورت‌های ساخته‌شده: {1} عدد\r\n• خطا/ناموفق: {2} عدد\r\n• زون هدف: {3}",
                _host.HostName, builtCount, failCount, targetZone);

            if (_lastViolations != null && _lastViolations.Count > 0)
            {
                string autoPath = SaveComplianceReportAuto(_lastViolations);
                summary += string.Format(
                    "\r\n\r\n⚠ هشدار استاندارد: {0} ساپورت از رنج مجاز کاتالوگ (سایز / دهانه A / ارتفاع H) خارج شده است.\r\n• گزارش مهندسی ذخیره شد در:\r\n  {1}",
                    _lastViolations.Count, autoPath);
            }

            _lblStatus.Text = summary.Replace("\r\n", " | ");
            MessageBox.Show(summary, "Auto-Build Supports from ATTA", MessageBoxButtons.OK,
                (_lastViolations != null && _lastViolations.Count > 0) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private string SaveComplianceReportAuto(IList<StandardRangeViolation> violations)
        {
            try
            {
                string folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder))
                    folder = System.IO.Path.GetTempPath();
                string csvPath = System.IO.Path.Combine(folder,
                    string.Format("PipingTools_Support_Range_Report_{0:yyyyMMdd_HHmmss}.csv", DateTime.Now));
                System.IO.File.WriteAllText(csvPath, SmartAttaSupportOptimizer.FormatRangeComplianceReportCsv(violations), System.Text.Encoding.UTF8);
                return csvPath;
            }
            catch
            {
                return "(خطا در ذخیره خودکار فایل گزارش)";
            }
        }

        private void ShowRangeComplianceReportDialog()
        {
            string reportTxt = SmartAttaSupportOptimizer.FormatRangeComplianceReportText(_lastViolations);
            using (var dlg = new Form())
            {
                dlg.Text = "گزارش کنترل رنج استاندارد پایپ ساپورت (P0206-000000-VFR-DRW-PD-001)";
                dlg.Size = new Size(860, 560);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.Font = new Font("Segoe UI", 9F);

                var txt = new TextBox
                {
                    Dock = DockStyle.Fill,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Both,
                    WordWrap = false,
                    Font = new Font("Consolas", 9F),
                    Text = reportTxt
                };

                var pnl = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(10, 8, 10, 8) };
                var btnCsv = new Button { Text = "ذخیره خروجی اکسل (CSV)", Location = new Point(12, 8), Width = 175, Height = 30 };
                VfrBrandingBar.StyleModernButton(btnCsv, VfrBrandingBar.AccentGreen, Color.White, true);
                btnCsv.Click += (s, e) =>
                {
                    using (var sfd = new SaveFileDialog { Filter = "CSV Excel Report (*.csv)|*.csv|Text Report (*.txt)|*.txt", FileName = "PipingTools_Support_Range_Report.csv" })
                    {
                        if (sfd.ShowDialog(dlg) == DialogResult.OK)
                        {
                            string content = sfd.FileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                                ? reportTxt
                                : SmartAttaSupportOptimizer.FormatRangeComplianceReportCsv(_lastViolations);
                            System.IO.File.WriteAllText(sfd.FileName, content, System.Text.Encoding.UTF8);
                            MessageBox.Show("گزارش با موفقیت ذخیره شد:\r\n" + sfd.FileName, "گزارش رنج استاندارد", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }
                };
                var btnOk = new Button { Text = "بستن", Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(750, 8), Width = 84, Height = 30 };
                VfrBrandingBar.StyleSecondaryButton(btnOk);
                btnOk.Click += (s, e) => dlg.Close();

                pnl.Controls.AddRange(new Control[] { btnCsv, btnOk });
                dlg.Controls.Add(txt);
                dlg.Controls.Add(pnl);
                dlg.ShowDialog(this);
            }
        }
    }
}
