using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PipingIso.Core.PipingPlan;
using VfrPipeSupport.UI;
using ComboBox = System.Windows.Forms.ComboBox;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;
using TextBox = System.Windows.Forms.TextBox;

namespace PipingIso.Revit
{
    public enum IfcPipingPlanDialogAction
    {
        None = 0,
        GenerateAll = 1,
        AutoTagActiveViewOnly = 2,
        PickCustomTwoPointSection = 3,
        LinkNewIfcOnUtm = 4,
        AlignSelectedLinkOnUtm = 5,
        AutoBuildSupportsFromIfcAttas = 6
    }

    /// <summary>
    /// Fast, Instant-Open Revit Studio for IFC UTM Linking, Piping Plans, Auto-Tagging &amp; Sections:
    /// - Opens in ~50ms (zero slow upfront geometry scan!)
    /// - Select exact IFC Link (or Link a new .IFC file directly onto Revit UTM + Custom Elevation without rotating other links!)
    /// - Fast BoundingBox-first scan strictly on the selected IFC Link / Model
    /// - Define custom Elevation Levels, Collision-Free Auto-Tags &amp; Pipe-Rack Cross-Sections
    /// </summary>
    public class RevitIfcPipingPlanForm : System.Windows.Forms.Form
    {
        private readonly Document _doc;
        private readonly RevitHostUtmSummary _hostInfo;
        private RevitIfcScanSummary _scan;
        private readonly IfcPipingPlanOptions _opts;

        private ComboBox _cmbSourceLink;
        private NumericUpDown _numUtmTargetEl;
        private ComboBox _cmbUtmElMode;
        private CheckBox _chkApplyTrueNorth;
        private NumericUpDown _numExtraAngle;
        private DataGridView _gridLevels;
        private TextBox _txtPrefix;
        private ComboBox _cmbScale;
        private ComboBox _cmbTagFormat;
        private NumericUpDown _numTextH;
        private CheckBox _chkBoxed;
        private CheckBox _chkIncludeValves;
        private CheckBox _chkShowPlantDatum;
        private NumericUpDown _numPlantDatumMm;
        private ComboBox _cmbSecMode;
        private NumericUpDown _numSecCount;
        private NumericUpDown _numSecDepth;
        private NumericUpDown _numSecMargin;
        private CheckBox _chkTagSections;
        private Label _lblScanStats;

        public IfcPipingPlanDialogAction ChosenAction { get; private set; } = IfcPipingPlanDialogAction.None;
        public IfcPipingPlanOptions ResultOptions => _opts;
        public RevitUtmPlacementOptions UtmPlacementOptions { get; private set; } = new RevitUtmPlacementOptions();
        public RevitIfcScanSummary CurrentScan => _scan;
        public long SelectedSourceLinkId
        {
            get
            {
                var item = _cmbSourceLink?.SelectedItem as RevitLinkSourceEntry;
                return item != null ? item.LinkInstanceIdValue : -1;
            }
        }

        public RevitIfcPipingPlanForm(Document doc, RevitHostUtmSummary hostInfo)
        {
            _doc = doc;
            _hostInfo = hostInfo ?? new RevitHostUtmSummary();
            _scan = new RevitIfcScanSummary();
            _opts = new IfcPipingPlanOptions
            {
                ElevationPlans = new List<IfcElevationLevelSpec>
                {
                    new IfcElevationLevelSpec { LevelName = "PP-EL+0.000", ElevationMm = 0, BottomOffsetMm = -500, CutOffsetMm = 1800, TopOffsetMm = 3200 }
                }
            };

            BuildUi();
            PopulateLevelsGrid(_opts.ElevationPlans);
        }

        private void BuildUi()
        {
            Text = "Piping Tools — درج IFC روی UTM + تولید خودکار Piping Plan، تگ‌گذاری و سکشن در Revit";
            Size = new Size(940, 770);
            MinimumSize = new Size(860, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);
            BackColor = VfrBrandingBar.CanvasLight;

            // ================= HEADER =================
            var header = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = VfrBrandingBar.SlateDark,
                Padding = new Padding(16, 8, 16, 8)
            };
            header.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.AccentCyan, 3))
                    e.Graphics.DrawLine(p, 0, header.Height - 2, header.Width, header.Height - 2);
            };
            header.Controls.Add(new Label
            {
                Text = "درج IFC روی UTM و تراز دلخواه + موتور سریع Piping Plan، تگ و سکشن در Revit",
                ForeColor = System.Drawing.Color.White,
                Font = new Font("Segoe UI", 11.2F, FontStyle.Bold),
                AutoSize = true,
                Location = new System.Drawing.Point(16, 8)
            });
            header.Controls.Add(new Label
            {
                Text = string.Format(CultureInfo.InvariantCulture,
                    "Revit Shared UTM (0,0): E = {0:0.00} m | N = {1:0.00} m | EL = {2:0.00} m | True North = {3:0.##}°",
                    _hostInfo.HostOriginUtmEMm / 1000.0, _hostInfo.HostOriginUtmNMm / 1000.0,
                    _hostInfo.HostOriginUtmElMm / 1000.0, _hostInfo.HostTrueNorthDeg),
                ForeColor = System.Drawing.Color.FromArgb(125, 211, 252),
                Font = new Font("Consolas", 8.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new System.Drawing.Point(17, 36)
            });

            // ================= SOURCE LINK & UTM PLACEMENT CARD =================
            var utmCard = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Top,
                Height = 136,
                BackColor = System.Drawing.Color.FromArgb(240, 249, 255),
                Padding = new Padding(14, 8, 14, 6)
            };
            utmCard.Paint += (s, e) =>
            {
                using (var p = new Pen(System.Drawing.Color.FromArgb(125, 211, 252), 1))
                    e.Graphics.DrawLine(p, 0, utmCard.Height - 1, utmCard.Width, utmCard.Height - 1);
            };

            // Row 1: Link / Source selector + Fast Scan
            var lblSrc = new Label
            {
                Text = "انتخاب لینک IFC / منبع:",
                AutoSize = true,
                Location = new System.Drawing.Point(14, 12),
                Font = new Font("Segoe UI", 8.7F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _cmbSourceLink = new ComboBox
            {
                Location = new System.Drawing.Point(154, 9),
                Width = 392,
                DropDownWidth = 520,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8.6F)
            };
            foreach (var src in _hostInfo.AvailableSources)
                _cmbSourceLink.Items.Add(src);
            if (_cmbSourceLink.Items.Count > 0)
                _cmbSourceLink.SelectedIndex = 0;

            var btnFastScan = new Button
            {
                Text = "↻ اسکن سریع همین لینک",
                Location = new System.Drawing.Point(554, 8),
                Width = 172,
                Height = 28
            };
            VfrBrandingBar.StyleModernButton(btnFastScan, VfrBrandingBar.AccentBlue, System.Drawing.Color.White, true);
            btnFastScan.Click += (s, e) => RunFastScanSelectedSource();

            var btnCopyUtm = new Button
            {
                Text = "کپی UTM برای PDMS",
                Location = new System.Drawing.Point(734, 8),
                Width = 156,
                Height = 28
            };
            VfrBrandingBar.StyleSecondaryButton(btnCopyUtm);
            btnCopyUtm.Click += (s, e) =>
            {
                string clip = string.Format(CultureInfo.InvariantCulture,
                    "Ref E (mm) = {0:0.#} | Ref N (mm) = {1:0.#} | EL (mm) = {2:0.#} | Angle = {3:0.##}",
                    _hostInfo.HostOriginUtmEMm, _hostInfo.HostOriginUtmNMm, _hostInfo.HostOriginUtmElMm, _hostInfo.HostTrueNorthDeg);
                try { Clipboard.SetText(clip); } catch { }
                MessageBox.Show("مختصات UTM مبدا داخلی Revit در کلیپ‌بورد کپی شد:\r\n" + clip, "Revit UTM", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            // Row 2: Manual Vertical Drop (m) & Optional Rotation for UTM Import / Single-Link Align
            var lblTargetEl = new Label
            {
                Text = "کاهش ارتفاع (متر پایین):",
                AutoSize = true,
                Location = new System.Drawing.Point(14, 48),
                Font = new Font("Segoe UI", 8.4F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(3, 105, 161)
            };
            _numUtmTargetEl = new NumericUpDown
            {
                Location = new System.Drawing.Point(150, 45),
                Width = 96,
                Minimum = -10000M,
                Maximum = 10000M,
                DecimalPlaces = 3,
                Increment = 1.0M,
                Value = 0.000M
            };

            _cmbUtmElMode = new ComboBox
            {
                Location = new System.Drawing.Point(252, 45),
                Width = 236,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8.2F)
            };
            _cmbUtmElMode.Items.AddRange(new object[]
            {
                "کاهش ارتفاع دستی (متر پایین بیاید)",
                "کف پایین‌ترین لوله (BOP) روی این تراز (m)",
                "حفظ تراز اصلی UTM داخل فایل IFC"
            });
            _cmbUtmElMode.SelectedIndex = 0;
            _cmbUtmElMode.SelectedIndexChanged += (s, e) =>
            {
                if (_cmbUtmElMode.SelectedIndex == 0)
                {
                    lblTargetEl.Text = "کاهش ارتفاع (متر پایین):";
                    _numUtmTargetEl.Enabled = true;
                }
                else if (_cmbUtmElMode.SelectedIndex == 1)
                {
                    lblTargetEl.Text = "تراز هدف BOP (متر):";
                    _numUtmTargetEl.Enabled = true;
                }
                else
                {
                    lblTargetEl.Text = "تراز خودکار UTM:";
                    _numUtmTargetEl.Enabled = false;
                }
            };

            _chkApplyTrueNorth = new CheckBox
            {
                Text = Math.Abs(_hostInfo.HostTrueNorthDeg) > 0.05
                    ? string.Format(CultureInfo.InvariantCulture, "هم‌راستاسازی با True North ({0:0.##}°)", _hostInfo.HostTrueNorthDeg)
                    : "چرخش هم‌راستا با True North",
                Checked = Math.Abs(_hostInfo.HostTrueNorthDeg) > 0.05,
                AutoSize = true,
                Location = new System.Drawing.Point(496, 48),
                Font = new Font("Segoe UI", 8.1F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            var lblAng = new Label { Text = "زاویه دستی (°):", AutoSize = true, Location = new System.Drawing.Point(692, 48), Font = new Font("Segoe UI", 8.2F) };
            _numExtraAngle = new NumericUpDown
            {
                Location = new System.Drawing.Point(774, 45),
                Width = 68,
                Minimum = -360,
                Maximum = 360,
                DecimalPlaces = 2,
                Increment = 90,
                Value = 0
            };

            // Row 3: Direct Single-Link UTM Import / Align Buttons + Live Scan Status
            var btnLinkNewIfc = new Button
            {
                Text = "+ انتخاب فایل IFC جدید و درج روی UTM و تراز بالا",
                Location = new System.Drawing.Point(14, 78),
                Width = 296,
                Height = 30
            };
            VfrBrandingBar.StyleModernButton(btnLinkNewIfc, VfrBrandingBar.AccentGreen, System.Drawing.Color.White, true);
            btnLinkNewIfc.Click += OnLinkNewIfcClick;

            var btnAlignThisLink = new Button
            {
                Text = "⊕ تراز فقط لینک انتخابی بالا روی UTM و تراز",
                Location = new System.Drawing.Point(318, 78),
                Width = 276,
                Height = 30
            };
            VfrBrandingBar.StyleModernButton(btnAlignThisLink, VfrBrandingBar.AccentAmber, System.Drawing.Color.White, true);
            btnAlignThisLink.Click += OnAlignSelectedLinkClick;

            var btnAutoBuildAtta = new Button
            {
                Text = "⚡ ساخت خودکار ساپورت از ATTA",
                Location = new System.Drawing.Point(602, 78),
                Width = 288,
                Height = 30
            };
            VfrBrandingBar.StyleModernButton(btnAutoBuildAtta, System.Drawing.Color.FromArgb(13, 148, 136), System.Drawing.Color.White, true);
            btnAutoBuildAtta.Click += (s, e) =>
            {
                ReadOptionsFromUi();
                ChosenAction = IfcPipingPlanDialogAction.AutoBuildSupportsFromIfcAttas;
                DialogResult = DialogResult.OK;
                Close();
            };

            _lblScanStats = new Label
            {
                AutoSize = true,
                Location = new System.Drawing.Point(14, 113),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(30, 64, 175),
                Text = "آماده — برای سرعت بالا اسکن اولیه متوقف است؛ لینک IFC مورد نظر را انتخاب و «اسکن سریع» یا مستقیم «تولید پلان» را بزنید."
            };

            utmCard.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                lblSrc, _cmbSourceLink, btnFastScan, btnCopyUtm,
                lblTargetEl, _numUtmTargetEl, _cmbUtmElMode, _chkApplyTrueNorth, lblAng, _numExtraAngle,
                btnLinkNewIfc, btnAlignThisLink, btnAutoBuildAtta, _lblScanStats
            });

            // ================= BODY: ELEVATIONS TABLE + SETTINGS =================
            var body = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 8, 14, 6),
                BackColor = VfrBrandingBar.CanvasLight
            };

            var grpElev = new GroupBox
            {
                Text = "۱. تعریف الویشن‌ها و پلان‌های پایپینگ (Elevation Levels & View Range — mm)",
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid,
                Padding = new Padding(10, 6, 10, 6)
            };

            var elevTools = new System.Windows.Forms.Panel { Dock = DockStyle.Top, Height = 34 };
            var btnAutoDetect = new Button { Text = "↻ تشخیص خودکار ترازهای پایپ‌رک", Location = new System.Drawing.Point(0, 2), Width = 216, Height = 27 };
            VfrBrandingBar.StyleModernButton(btnAutoDetect, VfrBrandingBar.AccentBlue, System.Drawing.Color.White, true);
            btnAutoDetect.Click += (s, e) =>
            {
                if (_scan.Runs.Count == 0) RunFastScanSelectedSource();
                var detected = RevitIfcPipingPlanAlgorithm.DetectElevationTiersMm(_scan.Runs);
                PopulateLevelsGrid(detected);
            };

            var btnAddElev = new Button { Text = "+ افزودن الویشن", Location = new System.Drawing.Point(224, 2), Width = 122, Height = 27 };
            VfrBrandingBar.StyleSecondaryButton(btnAddElev);
            btnAddElev.Click += OnAddElevationRowClick;

            var btnDelElev = new Button { Text = "× حذف سطر", Location = new System.Drawing.Point(354, 2), Width = 100, Height = 27 };
            VfrBrandingBar.StyleSecondaryButton(btnDelElev);
            btnDelElev.Click += (s, e) =>
            {
                if (_gridLevels.SelectedRows.Count > 0)
                    foreach (DataGridViewRow r in _gridLevels.SelectedRows)
                        if (!r.IsNewRow) _gridLevels.Rows.Remove(r);
            };

            var lblPfx = new Label { Text = "پیشوند نام نما:", AutoSize = true, Location = new System.Drawing.Point(470, 7), Font = new Font("Segoe UI", 8.4F, FontStyle.Bold) };
            _txtPrefix = new TextBox { Text = "PP", Location = new System.Drawing.Point(554, 4), Width = 68, Font = new Font("Consolas", 9F, FontStyle.Bold) };

            var lblScale = new Label { Text = "مقیاس (Scale):", AutoSize = true, Location = new System.Drawing.Point(634, 7), Font = new Font("Segoe UI", 8.4F, FontStyle.Bold) };
            _cmbScale = new ComboBox { Location = new System.Drawing.Point(720, 4), Width = 86, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbScale.Items.AddRange(new object[] { "1:25", "1:50", "1:75", "1:100", "1:150", "1:200" });
            _cmbScale.SelectedIndex = 1;

            elevTools.Controls.AddRange(new System.Windows.Forms.Control[] { btnAutoDetect, btnAddElev, btnDelElev, lblPfx, _txtPrefix, lblScale, _cmbScale });

            _gridLevels = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = System.Drawing.Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                EnableHeadersVisualStyles = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Font = new Font("Segoe UI", 8.8F)
            };
            _gridLevels.RowTemplate.Height = 26;
            _gridLevels.ColumnHeadersHeight = 28;
            _gridLevels.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = VfrBrandingBar.SlateMid,
                ForeColor = System.Drawing.Color.White,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            _gridLevels.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColName", HeaderText = "نام لول / پلان (View Name)", FillWeight = 26 });
            _gridLevels.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColEl", HeaderText = "الویشن پایه (mm)", FillWeight = 16 });
            _gridLevels.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColBot", HeaderText = "Bottom Offset (mm)", FillWeight = 15 });
            _gridLevels.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColCut", HeaderText = "Cut Plane (mm)", FillWeight = 15 });
            _gridLevels.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColTop", HeaderText = "Top Offset (mm)", FillWeight = 15 });
            _gridLevels.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColCnt", HeaderText = "لوله‌های این تراز", FillWeight = 13, ReadOnly = true });

            grpElev.Controls.Add(_gridLevels);
            grpElev.Controls.Add(elevTools);

            // Card 2: Auto-Tagging Settings
            var grpTag = new GroupBox
            {
                Text = "۲. تنظیمات تگ‌گذاری خودکار (Collision-Free Auto-Tagging)",
                Dock = DockStyle.Bottom,
                Height = 98,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };

            var lblFmt = new Label { Text = "قالب متن تگ:", AutoSize = true, Location = new System.Drawing.Point(14, 27), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _cmbTagFormat = new ComboBox { Location = new System.Drawing.Point(100, 24), Width = 290, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.6F) };
            _cmbTagFormat.Items.AddRange(new object[]
            {
                "شماره خط + تراز کف لوله (Line + BOP)",
                "شماره خط + تراز محور لوله (Line + CL)",
                "سایز + شماره خط + کلاس + BOP",
                "فقط شماره خط (Line Name Only)"
            });
            _cmbTagFormat.SelectedIndex = 0;

            var lblTh = new Label { Text = "ارتفاع فونت (mm):", AutoSize = true, Location = new System.Drawing.Point(406, 27), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numTextH = new NumericUpDown { Location = new System.Drawing.Point(512, 24), Width = 62, Minimum = 1.5M, Maximum = 6.0M, DecimalPlaces = 1, Increment = 0.2M, Value = 2.2M };
            _chkBoxed = new CheckBox { Text = "کادر دور تگ (Boxed)", Checked = true, AutoSize = true, Location = new System.Drawing.Point(588, 26), Font = new Font("Segoe UI", 8.5F) };
            _chkIncludeValves = new CheckBox { Text = "تگ شیرآلات و تجهیزات", Checked = true, AutoSize = true, Location = new System.Drawing.Point(728, 26), Font = new Font("Segoe UI", 8.5F) };

            _chkShowPlantDatum = new CheckBox
            {
                Text = "نمایش تراز واقعی پلنت در تگ‌ها (جمع با افست EL mm):",
                Checked = false,
                AutoSize = true,
                Location = new System.Drawing.Point(14, 61),
                Font = new Font("Segoe UI", 8.4F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(30, 64, 175)
            };
            _numPlantDatumMm = new NumericUpDown
            {
                Location = new System.Drawing.Point(324, 58),
                Width = 104,
                Minimum = -500000,
                Maximum = 5000000,
                DecimalPlaces = 0,
                Increment = 1000,
                Value = 0,
                Enabled = false
            };
            _chkShowPlantDatum.CheckedChanged += (s, e) => _numPlantDatumMm.Enabled = _chkShowPlantDatum.Checked;
            grpTag.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                lblFmt, _cmbTagFormat, lblTh, _numTextH, _chkBoxed, _chkIncludeValves, _chkShowPlantDatum, _numPlantDatumMm
            });

            // Card 3: Automatic Section Definition
            var grpSec = new GroupBox
            {
                Text = "۳. تعریف خودکار سکشن‌ها و تگ‌گذاری داخل سکشن (Automatic Pipe-Rack Sections)",
                Dock = DockStyle.Bottom,
                Height = 82,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };

            var lblSecM = new Label { Text = "الگوریتم سکشن:", AutoSize = true, Location = new System.Drawing.Point(14, 27), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _cmbSecMode = new ComboBox { Location = new System.Drawing.Point(110, 24), Width = 266, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.5F) };
            _cmbSecMode.Items.AddRange(new object[]
            {
                "خودکار عمود بر محور پایپ‌رک (Perpendicular)",
                "دو سکشن متعامد X-X و Y-Y (Orthogonal)",
                "بدون ساخت سکشن خودکار (فقط پلان)"
            });
            _cmbSecMode.SelectedIndex = 0;

            var lblCnt = new Label { Text = "تعداد:", AutoSize = true, Location = new System.Drawing.Point(388, 27), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numSecCount = new NumericUpDown { Location = new System.Drawing.Point(430, 24), Width = 48, Minimum = 1, Maximum = 6, Value = 2 };
            var lblDep = new Label { Text = "عمق برش (mm):", AutoSize = true, Location = new System.Drawing.Point(490, 27), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numSecDepth = new NumericUpDown { Location = new System.Drawing.Point(586, 24), Width = 78, Minimum = 1000, Maximum = 25000, Increment = 500, Value = 3500 };
            var lblMar = new Label { Text = "حاشیه (mm):", AutoSize = true, Location = new System.Drawing.Point(674, 27), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numSecMargin = new NumericUpDown { Location = new System.Drawing.Point(752, 24), Width = 72, Minimum = 500, Maximum = 8000, Increment = 200, Value = 1800 };
            _chkTagSections = new CheckBox { Text = "تگ‌گذاری خودکار تمام لوله‌های برش‌خورده در داخل هر سکشن (Line + BOP / CL)", Checked = true, AutoSize = true, Location = new System.Drawing.Point(14, 54), Font = new Font("Segoe UI", 8.4F, FontStyle.Bold), ForeColor = VfrBrandingBar.AccentGreen };

            _cmbSecMode.SelectedIndexChanged += (s, e) =>
            {
                bool hasSec = (_cmbSecMode.SelectedIndex != 2);
                _numSecCount.Enabled = (_cmbSecMode.SelectedIndex == 0);
                _numSecDepth.Enabled = hasSec;
                _numSecMargin.Enabled = hasSec;
                _chkTagSections.Enabled = hasSec;
            };

            grpSec.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                lblSecM, _cmbSecMode, lblCnt, _numSecCount, lblDep, _numSecDepth, lblMar, _numSecMargin, _chkTagSections
            });

            body.Controls.Add(grpElev);
            body.Controls.Add(grpTag);
            body.Controls.Add(grpSec);

            // ================= ACTION FOOTER =================
            var footer = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Bottom,
                Height = 58,
                BackColor = System.Drawing.Color.White,
                Padding = new Padding(14, 8, 14, 8)
            };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            var btnTagActive = new Button { Text = "تگ‌گذاری نمای فعلی (Plan / Section)", Location = new System.Drawing.Point(14, 10), Width = 224, Height = 36 };
            VfrBrandingBar.StyleModernButton(btnTagActive, VfrBrandingBar.AccentBlue, System.Drawing.Color.White, true);
            btnTagActive.Click += (s, e) =>
            {
                ReadOptionsFromUi();
                ChosenAction = IfcPipingPlanDialogAction.AutoTagActiveViewOnly;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnPickSec = new Button { Text = "ترسیم سکشن دستی (۲ کلیک در پلان)", Location = new System.Drawing.Point(246, 10), Width = 220, Height = 36 };
            VfrBrandingBar.StyleModernButton(btnPickSec, VfrBrandingBar.AccentPurple, System.Drawing.Color.White, true);
            btnPickSec.Click += (s, e) =>
            {
                ReadOptionsFromUi();
                ChosenAction = IfcPipingPlanDialogAction.PickCustomTwoPointSection;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnGenerateAll = new Button
            {
                Text = "» تولید پلان الویشن + تگ + سکشن",
                Location = new System.Drawing.Point(footer.Width - 352, 10),
                Width = 248,
                Height = 36,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Font = new Font("Segoe UI", 9.0F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(btnGenerateAll, VfrBrandingBar.AccentGreen, System.Drawing.Color.White, true);
            btnGenerateAll.Click += (s, e) =>
            {
                ReadOptionsFromUi();
                ChosenAction = IfcPipingPlanDialogAction.GenerateAll;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnClose = new Button
            {
                Text = "بستن",
                Location = new System.Drawing.Point(footer.Width - 96, 10),
                Width = 82,
                Height = 36,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            VfrBrandingBar.StyleSecondaryButton(btnClose);
            btnClose.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            footer.Controls.AddRange(new System.Windows.Forms.Control[] { btnTagActive, btnPickSec, btnGenerateAll, btnClose });

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(body);
            Controls.Add(utmCard);
            Controls.Add(footer);
            Controls.Add(sponsorBar);
            Controls.Add(header);
        }

        private void RunFastScanSelectedSource()
        {
            if (_doc == null) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                _scan = RevitIfcPipingPlanEngine.ScanSelectedSourceFast(_doc, SelectedSourceLinkId);
                if (_scan.Runs.Count > 0)
                {
                    _lblScanStats.Text = string.Format(CultureInfo.InvariantCulture,
                        "اسکن سریع '{0}': {1} المان ({2} لاین مجزا) | X=[{3:0.0}..{4:0.0}]m, Y=[{5:0.0}..{6:0.0}]m, Z=[{7:0.0}..{8:0.0}]m | زاویه پایپ‌رک: {9:0.#}°",
                        _scan.ScannedSourceLabel, _scan.Runs.Count, _scan.DistinctLineCount,
                        _scan.MinXMm / 1000.0, _scan.MaxXMm / 1000.0, _scan.MinYMm / 1000.0, _scan.MaxYMm / 1000.0,
                        _scan.MinZMm / 1000.0, _scan.MaxZMm / 1000.0, _scan.DominantRackAngleDeg);

                    if (Math.Abs(_scan.DetectedPdmsDatumOffsetMm) > 1.0)
                    {
                        _numPlantDatumMm.Value = (decimal)Math.Max(-500000, Math.Min(5000000, Math.Round(_scan.DetectedPdmsDatumOffsetMm, 0)));
                        _chkShowPlantDatum.Checked = true;
                    }

                    var detected = RevitIfcPipingPlanAlgorithm.DetectElevationTiersMm(_scan.Runs);
                    PopulateLevelsGrid(detected);
                }
                else
                {
                    _lblScanStats.Text = "هیچ لوله یا المان IFC در منبع انتخاب‌شده یافت نشد.";
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void OnLinkNewIfcClick(object sender, EventArgs e)
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = "انتخاب فایل IFC خروجی PDMS برای درج مستقیم روی UTM و تراز دلخواه";
                ofd.Filter = "IFC Models (*.ifc)|*.ifc";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                ReadOptionsFromUi();
                UtmPlacementOptions.NewIfcFilePath = ofd.FileName;
                ChosenAction = IfcPipingPlanDialogAction.LinkNewIfcOnUtm;
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void OnAlignSelectedLinkClick(object sender, EventArgs e)
        {
            if (SelectedSourceLinkId <= 0)
            {
                MessageBox.Show("لطفاً ابتدا از منوی کشویی بالا دقیقاً همان لینک IFC مورد نظر را انتخاب کنید.",
                    "انتخاب لینک IFC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ReadOptionsFromUi();
            ChosenAction = IfcPipingPlanDialogAction.AlignSelectedLinkOnUtm;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void PopulateLevelsGrid(IList<IfcElevationLevelSpec> levels)
        {
            _gridLevels.Rows.Clear();
            if (levels == null) return;
            foreach (var lv in levels)
            {
                _gridLevels.Rows.Add(
                    lv.LevelName,
                    lv.ElevationMm.ToString("0", CultureInfo.InvariantCulture),
                    lv.BottomOffsetMm.ToString("0", CultureInfo.InvariantCulture),
                    lv.CutOffsetMm.ToString("0", CultureInfo.InvariantCulture),
                    lv.TopOffsetMm.ToString("0", CultureInfo.InvariantCulture),
                    lv.PipeCountInSlice.ToString(CultureInfo.InvariantCulture));
            }
        }

        private void OnAddElevationRowClick(object sender, EventArgs e)
        {
            double nextEl = 0.0;
            if (_gridLevels.Rows.Count > 0)
            {
                double last = ParseD(_gridLevels.Rows[_gridLevels.Rows.Count - 1].Cells[1].Value, 0.0);
                nextEl = last + 3500.0;
            }
            string pfx = string.IsNullOrWhiteSpace(_txtPrefix.Text) ? "PP" : _txtPrefix.Text.Trim();
            string nm = RevitIfcPipingPlanAlgorithm.FormatElevationLevelName(pfx, nextEl);
            _gridLevels.Rows.Add(nm, nextEl.ToString("0", CultureInfo.InvariantCulture), "-300", "2200", "3200", "-");
        }

        private void ReadOptionsFromUi()
        {
            UtmPlacementOptions = new RevitUtmPlacementOptions
            {
                SelectedLinkInstanceId = SelectedSourceLinkId,
                ElevationValueMeters = (double)_numUtmTargetEl.Value,
                ElevationMode = (IfcElevationAlignMode)_cmbUtmElMode.SelectedIndex,
                ApplyTrueNorthRotation = _chkApplyTrueNorth.Checked,
                ManualExtraRotationDeg = (double)_numExtraAngle.Value
            };

            _opts.ViewNamePrefix = string.IsNullOrWhiteSpace(_txtPrefix.Text) ? "PP" : _txtPrefix.Text.Trim();
            string scTxt = (_cmbScale.SelectedItem ?? "1:50").ToString();
            int colon = scTxt.IndexOf(':');
            if (colon >= 0 && int.TryParse(scTxt.Substring(colon + 1), out int sc))
                _opts.ViewScale = sc;

            _opts.TagFormat = (IfcPlanTagFormat)_cmbTagFormat.SelectedIndex;
            _opts.TagTextHeightMm = (double)_numTextH.Value;
            _opts.BoxedTags = _chkBoxed.Checked;
            _opts.IncludeValvesAndEquipment = _chkIncludeValves.Checked;
            _opts.ShowPlantDatumElevation = _chkShowPlantDatum.Checked;
            _opts.PlantDatumOffsetMm = (double)_numPlantDatumMm.Value;

            _opts.SectionMode = (IfcAutoSectionMode)_cmbSecMode.SelectedIndex;
            _opts.AutoSectionCount = (int)_numSecCount.Value;
            _opts.SectionDepthMm = (double)_numSecDepth.Value;
            _opts.SectionMarginMm = (double)_numSecMargin.Value;
            _opts.AutoTagInsideSections = _chkTagSections.Checked;

            _opts.ElevationPlans = new List<IfcElevationLevelSpec>();
            foreach (DataGridViewRow row in _gridLevels.Rows)
            {
                if (row.IsNewRow) continue;
                double el = ParseD(row.Cells[1].Value, 0.0);
                string nm = (row.Cells[0].Value ?? "").ToString().Trim();
                if (string.IsNullOrEmpty(nm))
                    nm = RevitIfcPipingPlanAlgorithm.FormatElevationLevelName(_opts.ViewNamePrefix, el);

                _opts.ElevationPlans.Add(new IfcElevationLevelSpec
                {
                    LevelName = nm,
                    ElevationMm = el,
                    BottomOffsetMm = ParseD(row.Cells[2].Value, -300.0),
                    CutOffsetMm = ParseD(row.Cells[3].Value, 2000.0),
                    TopOffsetMm = ParseD(row.Cells[4].Value, 3200.0)
                });
            }
        }

        private static double ParseD(object val, double def)
        {
            if (val == null) return def;
            return double.TryParse(val.ToString().Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : def;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class RevitIfcPipingPlanCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = commandData.Application.ActiveUIDocument;
                if (uidoc == null || uidoc.Document == null)
                {
                    TaskDialog.Show("Piping Tools — IFC Piping Plan", "لطفاً ابتدا یک پروژه Revit را باز کنید.");
                    return Result.Cancelled;
                }

                // Instant (~5 ms) startup: read Host UTM + Link names ONLY (zero upfront geometry scan!)
                RevitHostUtmSummary hostInfo = RevitIfcPipingPlanEngine.ReadHostUtmAndLinksFast(uidoc.Document);
                using (var dlg = new RevitIfcPipingPlanForm(uidoc.Document, hostInfo))
                {
                    if (dlg.ShowDialog() != DialogResult.OK || dlg.ChosenAction == IfcPipingPlanDialogAction.None)
                        return Result.Cancelled;

                    string statusMsg;
                    if (dlg.ChosenAction == IfcPipingPlanDialogAction.LinkNewIfcOnUtm)
                    {
                        RevitIfcPipingPlanEngine.LinkNewIfcOnUtmAndElevation(uidoc, dlg.UtmPlacementOptions, out statusMsg);
                        TaskDialog.Show("Piping Tools — Link IFC on UTM & Elevation", statusMsg);
                    }
                    else if (dlg.ChosenAction == IfcPipingPlanDialogAction.AlignSelectedLinkOnUtm)
                    {
                        RevitIfcPipingPlanEngine.AlignSelectedLinkToUtmAndElevation(uidoc, dlg.UtmPlacementOptions, out statusMsg);
                        TaskDialog.Show("Piping Tools — Align Selected IFC Link", statusMsg);
                    }
                    else if (dlg.ChosenAction == IfcPipingPlanDialogAction.AutoBuildSupportsFromIfcAttas)
                    {
                        RevitIfcAttaSupportCommand.RunInteractiveAutoBuild(uidoc, dlg.SelectedSourceLinkId);
                    }
                    else
                    {
                        // Fast on-demand scan ONLY for the selected link/source if user hasn't clicked Scan yet
                        var scan = dlg.CurrentScan;
                        if (scan == null || scan.Runs.Count == 0)
                            scan = RevitIfcPipingPlanEngine.ScanSelectedSourceFast(uidoc.Document, dlg.SelectedSourceLinkId);

                        if (dlg.ChosenAction == IfcPipingPlanDialogAction.GenerateAll)
                        {
                            RevitIfcPipingPlanEngine.BuildPipingPlansTagsAndSections(uidoc, scan.Runs, dlg.ResultOptions, out statusMsg);
                            TaskDialog.Show("Piping Tools — IFC Piping Plan & Sections", statusMsg);
                        }
                        else if (dlg.ChosenAction == IfcPipingPlanDialogAction.AutoTagActiveViewOnly)
                        {
                            RevitIfcPipingPlanEngine.AutoTagActiveView(uidoc, scan.Runs, dlg.ResultOptions, out statusMsg);
                            TaskDialog.Show("Piping Tools — IFC Auto-Tag", statusMsg);
                        }
                        else if (dlg.ChosenAction == IfcPipingPlanDialogAction.PickCustomTwoPointSection)
                        {
                            RevitIfcPipingPlanEngine.CreateCustomTwoPointSection(uidoc, scan.Runs, dlg.ResultOptions, out statusMsg);
                            TaskDialog.Show("Piping Tools — Custom IFC Section", statusMsg);
                        }
                    }
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                string detail = string.IsNullOrWhiteSpace(ex.Message)
                    ? ex.ToString()
                    : (ex.GetType().Name + ": " + ex.Message + "\r\n\r\n" + ex.StackTrace);
                message = detail;
                TaskDialog.Show("Piping Tools — IFC Piping Plan Error", detail);
                return Result.Failed;
            }
        }
    }
}
