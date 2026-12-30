using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using VfrPipeSupport.Core.Engine;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Host bridge implemented by AVEVA PDMS 12.1 SP4 DRAFT &amp; AVEVA E3D 2.10/3.1 DRAW
    /// (and Standalone demo host) to scan active 2D Drawing Views and place associative GLAB tags.
    /// </summary>
    public interface IDraftTagHost
    {
        string HostName { get; }
        bool IsE3dDraw { get; }
        bool IsConnected { get; }
        List<DraftViewInfo> GetCurrentSheetViews(out string statusMessage);
        List<DraftTaggableItem> ScanViewTaggableElements(DraftViewInfo view, out string statusMessage);
        bool ExecuteDraftMacro(string macroText, out string statusMessage);
    }

    /// <summary>
    /// Modern Smart Auto-Tagging Workbench for AVEVA PDMS 12.1 SP4 DRAFT &amp; AVEVA E3D 2.10 / 3.1 DRAW.
    /// Tags Pipes (PIPE/BRAN), Equipment (EQUI), and Valves (VALV/INST) with collision-free 2D leader layout
    /// or single-click interactive Pick &amp; Tag on the drawing sheet.
    /// </summary>
    public class DraftAutoTagForm : Form
    {
        private readonly IDraftTagHost _host;
        private readonly DraftTagSettings _settings = new DraftTagSettings();
        private List<DraftViewInfo> _views = new List<DraftViewInfo>();
        private List<DraftTaggableItem> _scannedItems = new List<DraftTaggableItem>();
        private bool _suppressUiEvents;

        private ComboBox _cmbView;
        private CheckBox _chkPipes;
        private CheckBox _chkEquip;
        private CheckBox _chkValves;
        private TextBox _txtSearch;
        private DataGridView _grid;
        private Label _lblBadge;
        private Label _lblStatus;

        // Right styling controls
        private ComboBox _cmbPipeFmt;
        private TextBox _txtPipeCustom;
        private NumericUpDown _numPipeH;
        private CheckBox _chkBoxPipe;

        private ComboBox _cmbEquipFmt;
        private TextBox _txtEquipCustom;
        private NumericUpDown _numEquipH;
        private CheckBox _chkBoxEquip;

        private ComboBox _cmbValveFmt;
        private TextBox _txtValveCustom;
        private NumericUpDown _numValveH;
        private CheckBox _chkBoxValve;

        private ComboBox _cmbLeaderStyle;
        private ComboBox _cmbTerminator;
        private NumericUpDown _numLeaderAng;
        private NumericUpDown _numLeaderLen;
        private CheckBox _chkBlankBg;
        private CheckBox _chkReplaceOld;

        public DraftAutoTagForm(IDraftTagHost host)
        {
            _host = host;
            BuildUi();
            Shown += (s, e) => RefreshViewsAndScan();
        }

        private void BuildUi()
        {
            string hostTitle = _host != null ? _host.HostName : "AVEVA PDMS DRAFT / E3D DRAW";
            Text = "Piping Tools — تگ‌گذاری هوشمند لوله‌ها، تجهیزات و شیرآلات در Draft / E3D Draw | " + hostTitle;
            Size = new Size(1160, 740);
            MinimumSize = new Size(980, 620);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);
            BackColor = VfrBrandingBar.CanvasLight;

            // ================= EXECUTIVE HEADER =================
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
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
                Text = "تگ‌گذاری هوشمند نقشه‌های PDMS DRAFT و AVEVA E3D DRAW (لوله‌ها، تجهیزات و شیرآلات)",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "تشخیص خودکار المان‌های موجود در VIEW فعال، چیدمان بدون تداخل لیدرها (GLAB)، فرمت‌های استاندارد EPC و تگ تکی با کلیک روی نقشه",
                ForeColor = VfrBrandingBar.SlateMuted,
                Font = new Font("Segoe UI", 8.4F),
                AutoSize = true,
                Location = new Point(17, 36)
            });
            _lblBadge = new Label
            {
                Text = (_host != null && _host.IsE3dDraw) ? "E3D DRAW" : "PDMS DRAFT",
                ForeColor = Color.FromArgb(186, 230, 253),
                BackColor = Color.FromArgb(30, 58, 138),
                Font = new Font("Segoe UI", 8.3F, FontStyle.Bold),
                AutoSize = false,
                Size = new Size(135, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 152, 18)
            };
            header.Controls.Add(_lblBadge);

            // ================= TOP VIEW & QUICK ACTION TOOLBAR =================
            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 84,
                BackColor = Color.White,
                Padding = new Padding(14, 8, 14, 8)
            };
            topBar.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            var lblView = new Label
            {
                Text = "ویو فعال نقشه (VIEW):",
                AutoSize = true,
                Location = new Point(14, 12),
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _cmbView = new ComboBox
            {
                Location = new Point(148, 9),
                Width = 340,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbView.SelectedIndexChanged += (s, e) => { if (!_suppressUiEvents) ScanSelectedView(); };

            var btnScanView = new Button { Text = "↻ اسکن المان‌های ویو", Location = new Point(498, 8), Width = 158, Height = 28 };
            VfrBrandingBar.StyleModernButton(btnScanView, VfrBrandingBar.AccentBlue, Color.White, true);
            btnScanView.Click += (s, e) => RefreshViewsAndScan();

            var btnInteractivePick = new Button { Text = "+ تگ تکی با کلیک روی نقشه (Pick & Tag)", Location = new Point(664, 8), Width = 248, Height = 28 };
            VfrBrandingBar.StyleModernButton(btnInteractivePick, VfrBrandingBar.AccentPurple, Color.White, true);
            btnInteractivePick.Click += OnInteractivePickAndTagClick;

            var btnClearTags = new Button { Text = "× حذف تگ‌های ویو", Location = new Point(920, 8), Width = 138, Height = 28 };
            VfrBrandingBar.StyleModernButton(btnClearTags, VfrBrandingBar.AccentRed, Color.White, true);
            btnClearTags.Click += OnClearViewTagsClick;

            // Row 2: Category checkboxes + Search + Select All/None
            _chkPipes = new CheckBox
            {
                Text = "لوله‌ها (Pipes)",
                Checked = true,
                AutoSize = true,
                Location = new Point(14, 48),
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161)
            };
            _chkPipes.CheckedChanged += (s, e) => OnSettingsChanged();

            _chkEquip = new CheckBox
            {
                Text = "تجهیزات (Equipment)",
                Checked = true,
                AutoSize = true,
                Location = new Point(132, 48),
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(21, 128, 61)
            };
            _chkEquip.CheckedChanged += (s, e) => OnSettingsChanged();

            _chkValves = new CheckBox
            {
                Text = "شیرآلات (Valves & Inst)",
                Checked = true,
                AutoSize = true,
                Location = new Point(282, 48),
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(180, 83, 9)
            };
            _chkValves.CheckedChanged += (s, e) => OnSettingsChanged();

            var lblSearch = new Label { Text = "جستجو:", AutoSize = true, Location = new Point(458, 50), Font = new Font("Segoe UI", 8.6F, FontStyle.Bold) };
            _txtSearch = new TextBox { Location = new Point(512, 47), Width = 210 };
            _txtSearch.TextChanged += (s, e) => PopulateGrid();

            var btnAll = new Button { Text = "انتخاب همه", Location = new Point(730, 46), Width = 92, Height = 26 };
            VfrBrandingBar.StyleSecondaryButton(btnAll);
            btnAll.Click += (s, e) => SetVisibleSelection(true);

            var btnNone = new Button { Text = "عدم انتخاب", Location = new Point(828, 46), Width = 92, Height = 26 };
            VfrBrandingBar.StyleSecondaryButton(btnNone);
            btnNone.Click += (s, e) => SetVisibleSelection(false);

            topBar.Controls.AddRange(new Control[]
            {
                lblView, _cmbView, btnScanView, btnInteractivePick, btnClearTags,
                _chkPipes, _chkEquip, _chkValves, lblSearch, _txtSearch, btnAll, btnNone
            });

            // ================= MAIN SPLIT (LEFT: LIVE PREVIEW GRID | RIGHT: TAG TEMPLATES & LEADER STYLE) =================
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 740,
                FixedPanel = FixedPanel.Panel2,
                Padding = new Padding(10, 8, 10, 8),
                BackColor = VfrBrandingBar.CanvasLight
            };

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = VfrBrandingBar.BorderSubtle,
                EnableHeadersVisualStyles = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            _grid.RowTemplate.Height = 29;
            _grid.ColumnHeadersHeight = 33;
            _grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = VfrBrandingBar.SlateMid,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                Padding = new Padding(6, 0, 6, 0)
            };
            _grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(248, 250, 252)
            };

            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ColSel", HeaderText = "تگ", FillWeight = 7 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColKind", HeaderText = "دسته المان", FillWeight = 18, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColName", HeaderText = "نام المان در مدل 3D", FillWeight = 28, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColSize", HeaderText = "سایز / کلاس", FillWeight = 14, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColPreview", HeaderText = "پیش‌نمایش دقیق تگ روی نقشه (GLAB BTEX)", FillWeight = 33, ReadOnly = true });

            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty)
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 0)
                {
                    var item = _grid.Rows[e.RowIndex].Tag as DraftTaggableItem;
                    if (item != null)
                    {
                        item.Selected = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[0].Value);
                        RecomputeLayoutAndPreviews();
                        UpdateBadgeCount();
                    }
                }
            };
            _grid.CellFormatting += OnGridCellFormatting;
            split.Panel1.Controls.Add(_grid);

            // Right Side: Tag Templates & Leader Appearance Card
            var rightCard = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                AutoScroll = true,
                Padding = new Padding(12, 10, 12, 10)
            };
            BuildRightSettingsCard(rightCard);
            split.Panel2.Controls.Add(rightCard);

            // ================= FOOTER ACTION BAR =================
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 72,
                BackColor = Color.White,
                Padding = new Padding(14, 8, 14, 8)
            };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            _lblStatus = new Label
            {
                Text = "آماده اسکن ویو فعال در PDMS DRAFT / E3D DRAW.",
                AutoSize = true,
                Location = new Point(14, 24),
                ForeColor = Color.FromArgb(51, 65, 85),
                Font = new Font("Segoe UI", 8.8F)
            };

            var btnApplyTags = new Button
            {
                Text = "» تگ‌گذاری خودکار المان‌های انتخابی در نقشه",
                Location = new Point(footer.Width - 548, 14),
                Width = 286,
                Height = 42,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(btnApplyTags, VfrBrandingBar.AccentGreen, Color.White, true);
            btnApplyTags.Click += OnApplyAutoTagClick;

            var btnExportMac = new Button
            {
                Text = "ذخیره ماکرو .mac",
                Location = new Point(footer.Width - 252, 14),
                Width = 132,
                Height = 42,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            VfrBrandingBar.StyleSecondaryButton(btnExportMac);
            btnExportMac.Click += OnExportMacroClick;

            var btnClose = new Button
            {
                Text = "بستن",
                Location = new Point(footer.Width - 110, 14),
                Width = 96,
                Height = 42,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            VfrBrandingBar.StyleSecondaryButton(btnClose);
            btnClose.Click += (s, e) => Close();

            footer.Controls.AddRange(new Control[] { _lblStatus, btnApplyTags, btnExportMac, btnClose });

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(split);
            Controls.Add(topBar);
            Controls.Add(footer);
            Controls.Add(sponsorBar);
            Controls.Add(header);
        }

        private void BuildRightSettingsCard(Panel card)
        {
            int y = 8;
            int w = 355;

            AddSectionHeader(card, "1. فرمت تگ لوله‌ها (Pipe Tags)", Color.FromArgb(3, 105, 161), ref y);
            _cmbPipeFmt = new ComboBox { Left = 12, Top = y, Width = w, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbPipeFmt.Items.AddRange(new object[]
            {
                "شماره خط لوله (مثلاً 10\"-BA-005-A1K)",
                "سایز + شماره خط + کلاس خط [Spec]",
                "شماره خط + تراز زیر لوله (BOP EL.)",
                "شماره خط + تراز محور لوله (CL EL.)",
                "فرمول سفارشی / هوشمند (#NAME / {LINE})"
            });
            _cmbPipeFmt.SelectedIndex = 0;
            _cmbPipeFmt.SelectedIndexChanged += (s, e) =>
            {
                _txtPipeCustom.Enabled = (_cmbPipeFmt.SelectedIndex == 4);
                OnSettingsChanged();
            };
            card.Controls.Add(_cmbPipeFmt);
            y += 28;

            _txtPipeCustom = new TextBox { Left = 12, Top = y, Width = 185, Text = "{LINE} [{SPEC}]", Enabled = false };
            _txtPipeCustom.TextChanged += (s, e) => OnSettingsChanged();
            var lblPH = new Label { Text = "سایز قلم:", AutoSize = true, Left = 204, Top = y + 4 };
            _numPipeH = MakeDecNum(1.5M, 10M, 2.5M, 260, y, 48);
            _chkBoxPipe = new CheckBox { Text = "کادر", AutoSize = true, Left = 314, Top = y + 3, Checked = false };
            _chkBoxPipe.CheckedChanged += (s, e) => OnSettingsChanged();
            card.Controls.AddRange(new Control[] { _txtPipeCustom, lblPH, _numPipeH, _chkBoxPipe });
            y += 34;

            AddSectionHeader(card, "2. فرمت تگ تجهیزات (Equipment Tags)", Color.FromArgb(21, 128, 61), ref y);
            _cmbEquipFmt = new ComboBox { Left = 12, Top = y, Width = w, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbEquipFmt.Items.AddRange(new object[]
            {
                "تگ تجهیز (مثلاً P-101A / V-201)",
                "تگ تجهیز + شرح (Name + Description)",
                "تگ تجهیز + مختصات مرکز (E / N)",
                "فرمول سفارشی (#NAME(C2:)#/#DESC)"
            });
            _cmbEquipFmt.SelectedIndex = 0;
            _cmbEquipFmt.SelectedIndexChanged += (s, e) =>
            {
                _txtEquipCustom.Enabled = (_cmbEquipFmt.SelectedIndex == 3);
                OnSettingsChanged();
            };
            card.Controls.Add(_cmbEquipFmt);
            y += 28;

            _txtEquipCustom = new TextBox { Left = 12, Top = y, Width = 185, Text = "{NAME}#/{DESC}", Enabled = false };
            _txtEquipCustom.TextChanged += (s, e) => OnSettingsChanged();
            var lblEH = new Label { Text = "سایز قلم:", AutoSize = true, Left = 204, Top = y + 4 };
            _numEquipH = MakeDecNum(1.5M, 12M, 3.2M, 260, y, 48);
            _chkBoxEquip = new CheckBox { Text = "کادر", AutoSize = true, Left = 314, Top = y + 3, Checked = true };
            _chkBoxEquip.CheckedChanged += (s, e) => OnSettingsChanged();
            card.Controls.AddRange(new Control[] { _txtEquipCustom, lblEH, _numEquipH, _chkBoxEquip });
            y += 34;

            AddSectionHeader(card, "3. فرمت تگ شیرآلات (Valve & Inst Tags)", Color.FromArgb(180, 83, 9), ref y);
            _cmbValveFmt = new ComboBox { Left = 12, Top = y, Width = w, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbValveFmt.Items.AddRange(new object[]
            {
                "تگ شیرآلات (مثلاً XV-101)",
                "تگ شیرآلات + سایز اینچی (XV-101 (4\"))",
                "کد کاتالوگ شیر + سایز (SPREF + Size)",
                "فرمول سفارشی ({NAME} - {SIZE})"
            });
            _cmbValveFmt.SelectedIndex = 1;
            _cmbValveFmt.SelectedIndexChanged += (s, e) =>
            {
                _txtValveCustom.Enabled = (_cmbValveFmt.SelectedIndex == 3);
                OnSettingsChanged();
            };
            card.Controls.Add(_cmbValveFmt);
            y += 28;

            _txtValveCustom = new TextBox { Left = 12, Top = y, Width = 185, Text = "{NAME} ({SIZE})", Enabled = false };
            _txtValveCustom.TextChanged += (s, e) => OnSettingsChanged();
            var lblVH = new Label { Text = "سایز قلم:", AutoSize = true, Left = 204, Top = y + 4 };
            _numValveH = MakeDecNum(1.2M, 10M, 2.2M, 260, y, 48);
            _chkBoxValve = new CheckBox { Text = "کادر", AutoSize = true, Left = 314, Top = y + 3, Checked = true };
            _chkBoxValve.CheckedChanged += (s, e) => OnSettingsChanged();
            card.Controls.AddRange(new Control[] { _txtValveCustom, lblVH, _numValveH, _chkBoxValve });
            y += 36;

            AddSectionHeader(card, "4. استایل لیدر و چیدمان بدون تداخل", VfrBrandingBar.SlateMid, ref y);

            card.Controls.Add(new Label { Text = "شکل خط راهنما (Leader):", AutoSize = true, Left = 12, Top = y + 4 });
            _cmbLeaderStyle = new ComboBox { Left = 158, Top = y, Width = 208, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbLeaderStyle.Items.AddRange(new object[]
            {
                "زاویه‌دار + افقی (45° -> Horizontal)",
                "افقی + زاویه‌دار (Horizontal -> 45°)",
                "خط مستقیم (Straight Leader)",
                "بدون لیدر - روی خط لوله (Inline)"
            });
            _cmbLeaderStyle.SelectedIndex = 0;
            _cmbLeaderStyle.SelectedIndexChanged += (s, e) => OnSettingsChanged();
            card.Controls.Add(_cmbLeaderStyle);
            y += 28;

            card.Controls.Add(new Label { Text = "نوع سر پیکان (Arrow):", AutoSize = true, Left = 12, Top = y + 4 });
            _cmbTerminator = new ComboBox { Left = 158, Top = y, Width = 208, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbTerminator.Items.AddRange(new object[] { "Arrow (پیکان استاندارد)", "Dot (نقطه توپر)", "Slash (مورب)", "None (بدون پیکان)" });
            _cmbTerminator.SelectedIndex = 0;
            _cmbTerminator.SelectedIndexChanged += (s, e) => OnSettingsChanged();
            card.Controls.Add(_cmbTerminator);
            y += 28;

            card.Controls.Add(new Label { Text = "زاویه لیدر (°):", AutoSize = true, Left = 12, Top = y + 4 });
            _numLeaderAng = MakeDecNum(15M, 85M, 45M, 102, y, 54);
            _numLeaderAng.DecimalPlaces = 0;

            card.Controls.Add(new Label { Text = "طول پایه لیدر (mm):", AutoSize = true, Left = 168, Top = y + 4 });
            _numLeaderLen = MakeDecNum(6M, 60M, 14M, 298, y, 68);
            card.Controls.AddRange(new Control[] { _numLeaderAng, _numLeaderLen });
            y += 30;

            _chkBlankBg = new CheckBox
            {
                Text = "پاکسازی خطوط زیر متن تگ (Blanking / Mask ON)",
                AutoSize = true,
                Left = 12,
                Top = y,
                Checked = true
            };
            _chkBlankBg.CheckedChanged += (s, e) => OnSettingsChanged();
            card.Controls.Add(_chkBlankBg);
            y += 24;

            _chkReplaceOld = new CheckBox
            {
                Text = "جایگزینی تگ‌های قبلی همین دسته در اجرای مجدد",
                AutoSize = true,
                Left = 12,
                Top = y,
                Checked = true
            };
            _chkReplaceOld.CheckedChanged += (s, e) => OnSettingsChanged();
            card.Controls.Add(_chkReplaceOld);
        }

        private static void AddSectionHeader(Panel parent, string title, Color color, ref int y)
        {
            var lbl = new Label
            {
                Text = "■ " + title,
                AutoSize = true,
                Left = 10,
                Top = y,
                ForeColor = color,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold)
            };
            parent.Controls.Add(lbl);
            y += 21;
        }

        private NumericUpDown MakeDecNum(decimal min, decimal max, decimal val, int x, int y, int width)
        {
            var n = new NumericUpDown
            {
                Left = x,
                Top = y,
                Width = width,
                Minimum = min,
                Maximum = max,
                DecimalPlaces = 1,
                Increment = 0.5M,
                Value = val
            };
            n.ValueChanged += (s, e) => OnSettingsChanged();
            return n;
        }

        private void SyncSettingsFromUi()
        {
            _settings.IncludePipes = _chkPipes.Checked;
            _settings.IncludeEquipment = _chkEquip.Checked;
            _settings.IncludeValves = _chkValves.Checked;

            _settings.PipeFormat = (DraftPipeTagFormat)Math.Max(0, _cmbPipeFmt.SelectedIndex);
            _settings.CustomPipeFormula = _txtPipeCustom.Text;
            _settings.PipeTextHeightMm = (double)_numPipeH.Value;
            _settings.BoxPipeTags = _chkBoxPipe.Checked;

            _settings.EquipFormat = (DraftEquipTagFormat)Math.Max(0, _cmbEquipFmt.SelectedIndex);
            _settings.CustomEquipFormula = _txtEquipCustom.Text;
            _settings.EquipTextHeightMm = (double)_numEquipH.Value;
            _settings.BoxEquipTags = _chkBoxEquip.Checked;

            _settings.ValveFormat = (DraftValveTagFormat)Math.Max(0, _cmbValveFmt.SelectedIndex);
            _settings.CustomValveFormula = _txtValveCustom.Text;
            _settings.ValveTextHeightMm = (double)_numValveH.Value;
            _settings.BoxValveTags = _chkBoxValve.Checked;

            _settings.LeaderStyle = (DraftLeaderStyle)Math.Max(0, _cmbLeaderStyle.SelectedIndex);
            _settings.Terminator = (DraftTerminatorStyle)Math.Max(0, _cmbTerminator.SelectedIndex);
            _settings.LeaderAngleDeg = (double)_numLeaderAng.Value;
            _settings.BaseLeaderLengthMm = (double)_numLeaderLen.Value;
            _settings.BlankBackground = _chkBlankBg.Checked;
            _settings.ReplaceExistingCategoryLayer = _chkReplaceOld.Checked;
        }

        private void OnSettingsChanged()
        {
            if (_suppressUiEvents) return;
            SyncSettingsFromUi();
            RecomputeLayoutAndPreviews();
            PopulateGrid();
        }

        private DraftViewInfo GetSelectedView()
        {
            if (_cmbView != null && _cmbView.SelectedIndex >= 0 && _cmbView.SelectedIndex < _views.Count)
                return _views[_cmbView.SelectedIndex];
            return _views.Count > 0 ? _views[0] : new DraftViewInfo();
        }

        private void RefreshViewsAndScan()
        {
            if (_host == null) return;
            string msg;
            Cursor = Cursors.WaitCursor;
            try
            {
                _suppressUiEvents = true;
                _views = _host.GetCurrentSheetViews(out msg) ?? new List<DraftViewInfo>();
                _cmbView.Items.Clear();
                foreach (var v in _views)
                    _cmbView.Items.Add(v);
                if (_cmbView.Items.Count > 0)
                    _cmbView.SelectedIndex = 0;
                _suppressUiEvents = false;

                if (_views.Count > 0)
                    ScanSelectedView();
                else
                    _lblStatus.Text = msg;
            }
            finally
            {
                _suppressUiEvents = false;
                Cursor = Cursors.Default;
            }
        }

        private void ScanSelectedView()
        {
            if (_host == null) return;
            DraftViewInfo view = GetSelectedView();
            string msg;
            Cursor = Cursors.WaitCursor;
            try
            {
                _scannedItems = _host.ScanViewTaggableElements(view, out msg) ?? new List<DraftTaggableItem>();
                SyncSettingsFromUi();
                RecomputeLayoutAndPreviews();
                PopulateGrid();
                _lblStatus.Text = msg;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void RecomputeLayoutAndPreviews()
        {
            DraftAutoTagEngine.ComputeNonOverlappingLayout(_scannedItems, GetSelectedView(), _settings);
        }

        private void PopulateGrid()
        {
            _grid.Rows.Clear();
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();

            foreach (var it in _scannedItems)
            {
                if (it.Kind == DraftTagTargetKind.Pipe && !_settings.IncludePipes) continue;
                if (it.Kind == DraftTagTargetKind.Equipment && !_settings.IncludeEquipment) continue;
                if (it.Kind == DraftTagTargetKind.Valve && !_settings.IncludeValves) continue;

                if (!string.IsNullOrEmpty(q))
                {
                    string n = (it.DisplayName ?? "").ToLowerInvariant();
                    string p = (it.PreviewTagText ?? "").ToLowerInvariant();
                    string c = (it.LineClass ?? "").ToLowerInvariant();
                    if (!n.Contains(q) && !p.Contains(q) && !c.Contains(q))
                        continue;
                }

                string sizeSpec = it.NpsText ?? "";
                if (!string.IsNullOrEmpty(it.LineClass) && it.LineClass != "UNCLASSIFIED")
                    sizeSpec = string.IsNullOrEmpty(sizeSpec) ? it.LineClass : (sizeSpec + " / " + it.LineClass);

                string prettyPreview = (it.PreviewTagText ?? "").Replace("#/", "  ↵  ");
                int idx = _grid.Rows.Add(it.Selected, it.CategoryLabel, it.DisplayName,
                    string.IsNullOrEmpty(sizeSpec) ? "-" : sizeSpec, prettyPreview);
                _grid.Rows[idx].Tag = it;
            }

            UpdateBadgeCount();
        }

        private void UpdateBadgeCount()
        {
            int p = 0, eq = 0, v = 0;
            foreach (var it in _scannedItems)
            {
                if (!it.Selected) continue;
                if (it.Kind == DraftTagTargetKind.Pipe && _settings.IncludePipes) p++;
                else if (it.Kind == DraftTagTargetKind.Equipment && _settings.IncludeEquipment) eq++;
                else if (it.Kind == DraftTagTargetKind.Valve && _settings.IncludeValves) v++;
            }
            if (_lblBadge != null)
                _lblBadge.Text = string.Format("P:{0} | E:{1} | V:{2}", p, eq, v);
        }

        private void SetVisibleSelection(bool sel)
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                row.Cells[0].Value = sel;
                var it = row.Tag as DraftTaggableItem;
                if (it != null) it.Selected = sel;
            }
            RecomputeLayoutAndPreviews();
            UpdateBadgeCount();
        }

        private void OnGridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var it = _grid.Rows[e.RowIndex].Tag as DraftTaggableItem;
            if (it == null) return;

            if (e.ColumnIndex == 1)
            {
                if (it.Kind == DraftTagTargetKind.Pipe)
                    e.CellStyle.ForeColor = Color.FromArgb(3, 105, 161);
                else if (it.Kind == DraftTagTargetKind.Equipment)
                    e.CellStyle.ForeColor = Color.FromArgb(21, 128, 61);
                else
                    e.CellStyle.ForeColor = Color.FromArgb(180, 83, 9);
                e.CellStyle.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            }
            else if (e.ColumnIndex == 4)
            {
                e.CellStyle.Font = new Font("Consolas", 9F, FontStyle.Bold);
                e.CellStyle.ForeColor = Color.FromArgb(15, 23, 42);
            }
        }

        private void OnApplyAutoTagClick(object sender, EventArgs e)
        {
            if (_host == null) return;
            SyncSettingsFromUi();
            DraftViewInfo view = GetSelectedView();
            RecomputeLayoutAndPreviews();

            int activeCount = 0;
            foreach (var it in _scannedItems)
            {
                if (!it.Selected) continue;
                if ((it.Kind == DraftTagTargetKind.Pipe && _settings.IncludePipes) ||
                    (it.Kind == DraftTagTargetKind.Equipment && _settings.IncludeEquipment) ||
                    (it.Kind == DraftTagTargetKind.Valve && _settings.IncludeValves))
                    activeCount++;
            }

            if (activeCount == 0)
            {
                MessageBox.Show("هیچ المانی (لوله، تجهیز یا شیرآلات) برای تگ‌گذاری انتخاب نشده است.",
                    "Draft / E3D Draw Auto-Tagger", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string macro = DraftAutoTagEngine.GenerateDraftTagMacro(view, _scannedItems, _settings, _host.IsE3dDraw);
            string msg;
            Cursor = Cursors.WaitCursor;
            try
            {
                bool ok = _host.ExecuteDraftMacro(macro, out msg);
                _lblStatus.Text = msg;
                MessageBox.Show(
                    string.Format("تگ‌گذاری هوشمند انجام شد: {0} برچسب استاندارد (GLAB) بدون تداخل روی ویو {1} ایجاد گردید.\r\n{2}",
                        activeCount, view.ViewName, msg),
                    "Draft / Draw Auto-Tagging Complete",
                    MessageBoxButtons.OK,
                    ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void OnInteractivePickAndTagClick(object sender, EventArgs e)
        {
            if (_host == null || !_host.IsConnected) return;
            SyncSettingsFromUi();
            DraftViewInfo view = GetSelectedView();
            string macro = DraftAutoTagEngine.GenerateInteractivePickAndTagMacro(
                !string.IsNullOrEmpty(view.ViewRef) ? view.ViewRef : view.ViewName,
                _settings);

            _lblStatus.Text = "روی نقشه کلیک کنید: ابتدا لوله/تجهیز/شیر را انتخاب کنید و سپس محل قرارگیری تگ را کلیک کنید (ESC برای پایان)...";
            string msg;
            _host.ExecuteDraftMacro(macro, out msg);
            _lblStatus.Text = msg;
        }

        private void OnClearViewTagsClick(object sender, EventArgs e)
        {
            if (_host == null || !_host.IsConnected) return;
            DraftViewInfo view = GetSelectedView();
            if (MessageBox.Show("آیا تگ‌های اتوماتیک ایجادشده (VFR-TAG-*) روی ویو " + view.ViewName + " حذف شوند؟",
                "Clear View Tags", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            string macro = DraftAutoTagEngine.GenerateClearViewTagsMacro(
                !string.IsNullOrEmpty(view.ViewRef) ? view.ViewRef : view.ViewName);
            string msg;
            _host.ExecuteDraftMacro(macro, out msg);
            _lblStatus.Text = "تگ‌های اتوماتیک ویو پاکسازی شدند.";
        }

        private void OnExportMacroClick(object sender, EventArgs e)
        {
            SyncSettingsFromUi();
            DraftViewInfo view = GetSelectedView();
            RecomputeLayoutAndPreviews();
            string macro = DraftAutoTagEngine.GenerateDraftTagMacro(view, _scannedItems, _settings, _host != null && _host.IsE3dDraw);

            using (var sfd = new SaveFileDialog())
            {
                sfd.Title = "ذخیره ماکروی تگ‌گذاری PDMS DRAFT / E3D DRAW";
                sfd.Filter = "AVEVA Draft / Draw Macro (*.mac)|*.mac";
                sfd.FileName = "Vfr_AutoTag_View.mac";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, macro, Encoding.ASCII);
                    _lblStatus.Text = "ماکروی تگ‌گذاری ذخیره شد: " + sfd.FileName;
                }
            }
        }
    }
}
