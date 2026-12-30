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
        AlignLinkedIfcsToUtm = 4
    }

    /// <summary>
    /// Modern Revit Studio for IFC Piping Plan Deliverables:
    /// - Define custom Elevation Levels or Auto-Detect Pipe Rack Tiers
    /// - Collision-Free Auto-Tagging on IFC (Open/Import/Link) &amp; Native Pipes
    /// - Automatic Pipe-Rack Cross-Sections (ViewSection) + Auto-Tagging inside Sections
    /// - Interactive 2-Point Custom Section on Plan
    /// </summary>
    public class RevitIfcPipingPlanForm : System.Windows.Forms.Form
    {
        private readonly RevitIfcScanSummary _scan;
        private readonly IfcPipingPlanOptions _opts;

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

        public RevitIfcPipingPlanForm(RevitIfcScanSummary scan)
        {
            _scan = scan ?? new RevitIfcScanSummary();
            _opts = new IfcPipingPlanOptions
            {
                PlantDatumOffsetMm = Math.Abs(_scan.DetectedPdmsDatumOffsetMm) > 1.0 ? Math.Round(_scan.DetectedPdmsDatumOffsetMm, 0) : 0.0,
                ShowPlantDatumElevation = Math.Abs(_scan.DetectedPdmsDatumOffsetMm) > 1.0,
                ElevationPlans = RevitIfcPipingPlanAlgorithm.DetectElevationTiersMm(_scan.Runs)
            };

            BuildUi();
            PopulateLevelsGrid(_opts.ElevationPlans);
        }

        private void BuildUi()
        {
            Text = "Piping Tools — تولید خودکار Piping Plan، تگ‌گذاری و سکشن از مدل‌های IFC در Revit";
            Size = new Size(920, 720);
            MinimumSize = new Size(840, 620);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);
            BackColor = VfrBrandingBar.CanvasLight;

            // ================= HEADER =================
            var header = new System.Windows.Forms.Panel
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
                Text = "موتور هوشمند Piping Plan، تگ‌گذاری و سکشن خودکار مدل‌های IFC در Revit",
                ForeColor = System.Drawing.Color.White,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new System.Drawing.Point(16, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "پشتیبانی از Open IFC، Link IFC و لوله‌های بومی Revit — تعریف الویشن دلخواه، تگ بدون تداخل و سکشن‌گیری عمود بر پایپ‌رک",
                ForeColor = VfrBrandingBar.SlateMuted,
                Font = new Font("Segoe UI", 8.4F),
                AutoSize = true,
                Location = new System.Drawing.Point(17, 36)
            });
            header.Controls.Add(new Label
            {
                Text = "REVIT IFC PLAN",
                ForeColor = System.Drawing.Color.FromArgb(186, 230, 253),
                BackColor = System.Drawing.Color.FromArgb(30, 58, 138),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                AutoSize = false,
                Size = new Size(124, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new System.Drawing.Point(header.Width - 140, 18)
            });

            // ================= SCAN SUMMARY & HOST UTM BANNER =================
            var scanBar = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = System.Drawing.Color.FromArgb(240, 249, 255),
                Padding = new Padding(14, 6, 14, 6)
            };
            scanBar.Paint += (s, e) =>
            {
                using (var p = new Pen(System.Drawing.Color.FromArgb(125, 211, 252), 1))
                    e.Graphics.DrawLine(p, 0, scanBar.Height - 1, scanBar.Width, scanBar.Height - 1);
            };
            _lblScanStats = new Label
            {
                AutoSize = true,
                Location = new System.Drawing.Point(14, 8),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(3, 105, 161),
                Text = _scan.Runs.Count > 0
                    ? string.Format(CultureInfo.InvariantCulture,
                        "مدل اسکن شد: {0} المان ({1} لاین مجزا | {2} محلی + {3} لینک IFC) | محدوده: X=[{4:0.0}..{5:0.0}]m, Y=[{6:0.0}..{7:0.0}]m, Z=[{8:0.0}..{9:0.0}]m | زاویه پایپ‌رک: {10:0.#}°",
                        _scan.Runs.Count, _scan.DistinctLineCount, _scan.LocalIfcOrPipeCount, _scan.LinkedIfcElementCount,
                        _scan.MinXMm / 1000.0, _scan.MaxXMm / 1000.0, _scan.MinYMm / 1000.0, _scan.MaxYMm / 1000.0,
                        _scan.MinZMm / 1000.0, _scan.MaxZMm / 1000.0, _scan.DominantRackAngleDeg)
                    : "هشدار: هیچ المان لوله یا IFC در سند فعلی یافت نشد. ابتدا فایل IFC را در Revit باز یا Link کنید."
            };
            var lblHostUtm = new Label
            {
                AutoSize = true,
                Location = new System.Drawing.Point(14, 34),
                Font = new Font("Consolas", 8.3F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(21, 128, 61),
                Text = string.Format(CultureInfo.InvariantCulture,
                    "Revit Shared UTM (Internal Origin 0,0): E = {0:0.#} mm ({1:0.000}m) | N = {2:0.#} mm ({3:0.000}m) | EL = {4:0.#} mm | True North = {5:0.##}°",
                    _scan.HostOriginUtmEMm, _scan.HostOriginUtmEMm / 1000.0,
                    _scan.HostOriginUtmNMm, _scan.HostOriginUtmNMm / 1000.0,
                    _scan.HostOriginUtmElMm, _scan.HostTrueNorthDeg)
            };
            var btnCopyUtm = new Button
            {
                Text = "کپی UTM رویت برای PDMS",
                Location = new System.Drawing.Point(scanBar.Width - 178, 28),
                Width = 164,
                Height = 25,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleSecondaryButton(btnCopyUtm);
            btnCopyUtm.Click += (s, e) =>
            {
                string clip = string.Format(CultureInfo.InvariantCulture,
                    "Ref E (mm) = {0:0.#} | Ref N (mm) = {1:0.#} | EL (mm) = {2:0.#} | Angle = {3:0.##}",
                    _scan.HostOriginUtmEMm, _scan.HostOriginUtmNMm, _scan.HostOriginUtmElMm, _scan.HostTrueNorthDeg);
                try { Clipboard.SetText(clip); } catch { }
                MessageBox.Show("مختصات UTM مبدا داخلی Revit در کلیپ‌بورد کپی شد:\r\n" + clip, "Revit UTM Coordinates", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            scanBar.Controls.Add(_lblScanStats);
            scanBar.Controls.Add(lblHostUtm);
            scanBar.Controls.Add(btnCopyUtm);

            // ================= BODY: ELEVATIONS TABLE + SETTINGS =================
            var body = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 10, 14, 8),
                BackColor = VfrBrandingBar.CanvasLight
            };

            // Card 1: Elevation Levels Definition
            var grpElev = new GroupBox
            {
                Text = "۱. تعریف الویشن‌ها و پلان‌های پایپینگ (Elevation Levels & Plan View Range — mm)",
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid,
                Padding = new Padding(10, 8, 10, 8)
            };

            var elevTools = new System.Windows.Forms.Panel { Dock = DockStyle.Top, Height = 36 };
            var btnAutoDetect = new Button { Text = "↻ تشخیص خودکار ترازهای پایپ‌رک", Location = new System.Drawing.Point(0, 3), Width = 216, Height = 27 };
            VfrBrandingBar.StyleModernButton(btnAutoDetect, VfrBrandingBar.AccentBlue, System.Drawing.Color.White, true);
            btnAutoDetect.Click += (s, e) =>
            {
                var detected = RevitIfcPipingPlanAlgorithm.DetectElevationTiersMm(_scan.Runs);
                PopulateLevelsGrid(detected);
            };

            var btnAddElev = new Button { Text = "+ افزودن الویشن جدید", Location = new System.Drawing.Point(224, 3), Width = 148, Height = 27 };
            VfrBrandingBar.StyleSecondaryButton(btnAddElev);
            btnAddElev.Click += OnAddElevationRowClick;

            var btnDelElev = new Button { Text = "× حذف سطر انتخابی", Location = new System.Drawing.Point(380, 3), Width = 136, Height = 27 };
            VfrBrandingBar.StyleSecondaryButton(btnDelElev);
            btnDelElev.Click += (s, e) =>
            {
                if (_gridLevels.SelectedRows.Count > 0)
                {
                    foreach (DataGridViewRow r in _gridLevels.SelectedRows)
                        if (!r.IsNewRow) _gridLevels.Rows.Remove(r);
                }
            };

            var lblPfx = new Label { Text = "پیشوند نام نما:", AutoSize = true, Location = new System.Drawing.Point(532, 8), Font = new Font("Segoe UI", 8.4F, FontStyle.Bold) };
            _txtPrefix = new System.Windows.Forms.TextBox { Text = "PP", Location = new System.Drawing.Point(616, 5), Width = 68, Font = new Font("Consolas", 9F, FontStyle.Bold) };

            var lblScale = new Label { Text = "مقیاس (Scale):", AutoSize = true, Location = new System.Drawing.Point(696, 8), Font = new Font("Segoe UI", 8.4F, FontStyle.Bold) };
            _cmbScale = new ComboBox { Location = new System.Drawing.Point(782, 5), Width = 86, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbScale.Items.AddRange(new object[] { "1:25", "1:50", "1:75", "1:100", "1:150", "1:200" });
            _cmbScale.SelectedIndex = 1; // 1:50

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
            _gridLevels.RowTemplate.Height = 27;
            _gridLevels.ColumnHeadersHeight = 30;
            _gridLevels.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = VfrBrandingBar.SlateMid,
                ForeColor = System.Drawing.Color.White,
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold)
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
                Height = 104,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };

            var lblFmt = new Label { Text = "قالب متن تگ:", AutoSize = true, Location = new System.Drawing.Point(14, 29), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _cmbTagFormat = new ComboBox { Location = new System.Drawing.Point(100, 26), Width = 290, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.6F) };
            _cmbTagFormat.Items.AddRange(new object[]
            {
                "شماره خط + تراز کف لوله (Line + BOP)",
                "شماره خط + تراز محور لوله (Line + CL)",
                "سایز + شماره خط + کلاس + BOP",
                "فقط شماره خط (Line Name Only)"
            });
            _cmbTagFormat.SelectedIndex = 0;

            var lblTh = new Label { Text = "ارتفاع فونت (mm):", AutoSize = true, Location = new System.Drawing.Point(406, 29), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numTextH = new NumericUpDown { Location = new System.Drawing.Point(512, 26), Width = 62, Minimum = 1.5M, Maximum = 6.0M, DecimalPlaces = 1, Increment = 0.2M, Value = 2.2M };

            _chkBoxed = new CheckBox { Text = "کادر دور تگ (Boxed)", Checked = true, AutoSize = true, Location = new System.Drawing.Point(588, 28), Font = new Font("Segoe UI", 8.5F) };
            _chkIncludeValves = new CheckBox { Text = "تگ شیرآلات و تجهیزات", Checked = true, AutoSize = true, Location = new System.Drawing.Point(728, 28), Font = new Font("Segoe UI", 8.5F) };

            _chkShowPlantDatum = new CheckBox
            {
                Text = "نمایش تراز واقعی پلنت در تگ‌ها (جمع با افست EL mm):",
                Checked = _opts.ShowPlantDatumElevation,
                AutoSize = true,
                Location = new System.Drawing.Point(14, 65),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(30, 64, 175)
            };
            _numPlantDatumMm = new NumericUpDown
            {
                Location = new System.Drawing.Point(324, 62),
                Width = 104,
                Minimum = -500000,
                Maximum = 5000000,
                DecimalPlaces = 0,
                Increment = 1000,
                Value = (decimal)Math.Max(-500000, Math.Min(5000000, _opts.PlantDatumOffsetMm)),
                Enabled = _opts.ShowPlantDatumElevation
            };
            _chkShowPlantDatum.CheckedChanged += (s, e) => _numPlantDatumMm.Enabled = _chkShowPlantDatum.Checked;
            var lblDatumHint = new Label
            {
                Text = "(مثال: اگر EL+100000 PDMS به 0.000 رویت منتقل شده، اینجا 100000 بگذارید تا تگ‌ها EL+104.250 چاپ شوند)",
                AutoSize = true,
                Location = new System.Drawing.Point(436, 67),
                Font = new Font("Segoe UI", 7.8F),
                ForeColor = System.Drawing.Color.FromArgb(71, 85, 105)
            };

            grpTag.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                lblFmt, _cmbTagFormat, lblTh, _numTextH, _chkBoxed, _chkIncludeValves,
                _chkShowPlantDatum, _numPlantDatumMm, lblDatumHint
            });

            // Card 3: Automatic Section Definition
            var grpSec = new GroupBox
            {
                Text = "۳. تعریف خودکار سکشن‌ها و تگ‌گذاری داخل سکشن (Automatic Pipe-Rack Sections)",
                Dock = DockStyle.Bottom,
                Height = 84,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };

            var lblSecM = new Label { Text = "الگوریتم سکشن:", AutoSize = true, Location = new System.Drawing.Point(14, 29), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _cmbSecMode = new ComboBox { Location = new System.Drawing.Point(110, 26), Width = 266, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.5F) };
            _cmbSecMode.Items.AddRange(new object[]
            {
                "خودکار عمود بر محور پایپ‌رک (Perpendicular)",
                "دو سکشن متعامد X-X و Y-Y (Orthogonal)",
                "بدون ساخت سکشن خودکار (فقط پلان)"
            });
            _cmbSecMode.SelectedIndex = 0;

            var lblCnt = new Label { Text = "تعداد:", AutoSize = true, Location = new System.Drawing.Point(388, 29), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numSecCount = new NumericUpDown { Location = new System.Drawing.Point(430, 26), Width = 48, Minimum = 1, Maximum = 6, Value = 2 };

            var lblDep = new Label { Text = "عمق برش (mm):", AutoSize = true, Location = new System.Drawing.Point(490, 29), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numSecDepth = new NumericUpDown { Location = new System.Drawing.Point(586, 26), Width = 78, Minimum = 1000, Maximum = 25000, Increment = 500, Value = 3500 };

            var lblMar = new Label { Text = "حاشیه (mm):", AutoSize = true, Location = new System.Drawing.Point(674, 29), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numSecMargin = new NumericUpDown { Location = new System.Drawing.Point(752, 26), Width = 72, Minimum = 500, Maximum = 8000, Increment = 200, Value = 1800 };

            _chkTagSections = new CheckBox { Text = "تگ‌گذاری خودکار تمام لوله‌های برش‌خورده در داخل هر سکشن (Line + BOP / CL)", Checked = true, AutoSize = true, Location = new System.Drawing.Point(14, 56), Font = new Font("Segoe UI", 8.4F, FontStyle.Bold), ForeColor = VfrBrandingBar.AccentGreen };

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
                Height = 62,
                BackColor = System.Drawing.Color.White,
                Padding = new Padding(14, 10, 14, 10)
            };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            var btnAlignUtm = new Button
            {
                Text = "⊕ سوار کردن IFC روی UTM",
                Location = new System.Drawing.Point(12, 11),
                Width = 176,
                Height = 38
            };
            VfrBrandingBar.StyleModernButton(btnAlignUtm, VfrBrandingBar.AccentAmber, System.Drawing.Color.White, true);
            btnAlignUtm.Click += (s, e) =>
            {
                ReadOptionsFromUi();
                ChosenAction = IfcPipingPlanDialogAction.AlignLinkedIfcsToUtm;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnTagActive = new Button
            {
                Text = "تگ‌گذاری نمای فعلی",
                Location = new System.Drawing.Point(194, 11),
                Width = 148,
                Height = 38
            };
            VfrBrandingBar.StyleModernButton(btnTagActive, VfrBrandingBar.AccentBlue, System.Drawing.Color.White, true);
            btnTagActive.Click += (s, e) =>
            {
                ReadOptionsFromUi();
                ChosenAction = IfcPipingPlanDialogAction.AutoTagActiveViewOnly;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnPickSec = new Button
            {
                Text = "سکشن دستی (۲ کلیک)",
                Location = new System.Drawing.Point(348, 11),
                Width = 158,
                Height = 38
            };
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
                Location = new System.Drawing.Point(footer.Width - 344, 11),
                Width = 242,
                Height = 38,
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
                Location = new System.Drawing.Point(footer.Width - 94, 11),
                Width = 80,
                Height = 38,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            VfrBrandingBar.StyleSecondaryButton(btnClose);
            btnClose.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            footer.Controls.AddRange(new System.Windows.Forms.Control[] { btnAlignUtm, btnTagActive, btnPickSec, btnGenerateAll, btnClose });

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(body);
            Controls.Add(scanBar);
            Controls.Add(footer);
            Controls.Add(sponsorBar);
            Controls.Add(header);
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

                RevitIfcScanSummary scan = RevitIfcPipingPlanEngine.ScanDocumentForIfcAndNativePipes(uidoc.Document);
                using (var dlg = new RevitIfcPipingPlanForm(scan))
                {
                    if (dlg.ShowDialog() != DialogResult.OK || dlg.ChosenAction == IfcPipingPlanDialogAction.None)
                        return Result.Cancelled;

                    string statusMsg;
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
                    else if (dlg.ChosenAction == IfcPipingPlanDialogAction.AlignLinkedIfcsToUtm)
                    {
                        RevitIfcPipingPlanEngine.AlignLinkedIfcsToHostUtm(uidoc, out statusMsg);
                        TaskDialog.Show("Piping Tools — Align Linked IFC to Revit UTM", statusMsg);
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
