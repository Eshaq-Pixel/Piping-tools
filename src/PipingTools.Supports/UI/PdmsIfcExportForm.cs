using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using VfrPipeSupport.Core.Engine;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Modern 3D BIM Piping IFC Exporter Form for AVEVA PDMS 12.1 SP4 &amp; AVEVA E3D.
    /// Exports analytical straight pipes (IfcExtrudedAreaSolid), curved elbows, reducers, flanges, tees, valves,
    /// spatial hierarchy (Site / Zone / Pipe System), Pset_PdmsPipingCommon, and True-RGB Line Class colors to IFC2x3 / IFC4.
    /// </summary>
    public class PdmsIfcExportForm : Form
    {
        private sealed class PipeSelectRow
        {
            public bool Selected;
            public ScannedPipeLineClassItem Item;
        }

        private readonly INwdLineClassHost _host;
        private Dictionary<string, LineClassRgb> _colorMap;
        private readonly List<PipeSelectRow> _allPipes = new List<PipeSelectRow>();
        private string _ceExpr = "";

        private ComboBox _cmbScope;
        private TextBox _txtSearch;
        private DataGridView _grid;
        private ComboBox _cmbSchema;
        private ComboBox _cmbQuality;
        private CheckBox _chkInsulation;
        private CheckBox _chkSupports;
        private CheckBox _chkAttaMarkers;
        private CheckBox _chkSeparatePerLine;
        private ComboBox _cmbCoordMode;
        private ComboBox _cmbUtmZone;
        private CheckBox _chkUtmSitePlacement;
        private NumericUpDown _numRevitBaseEl;
        private CheckBox _chkCustomPlantDatum;
        private NumericUpDown _numPlantDatumEl;
        private NumericUpDown _numRefE;
        private NumericUpDown _numRefN;
        private NumericUpDown _numRotDeg;
        private Label _lblStatus;
        private Label _lblBadge;

        public PdmsIfcExportForm(INwdLineClassHost host, IDictionary<string, LineClassRgb> initialColors = null)
        {
            _host = host;
            _colorMap = LineClassColorManager.LoadSavedColors();
            if (initialColors != null)
            {
                foreach (var kv in initialColors)
                    _colorMap[kv.Key] = kv.Value;
            }

            BuildUi();
            Shown += (s, e) => ScanPipesFromPdms();
        }

        private void BuildUi()
        {
            Text = "Piping Tools — خروجی مدل سه‌بعدی IFC لوله‌ها از PDMS / E3D با تبدیل مختصات Revit (0,0)";
            Size = new Size(960, 770);
            MinimumSize = new Size(860, 640);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9F);
            BackColor = VfrBrandingBar.CanvasLight;

            // ================= HEADER =================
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
                Text = "خروجی استاندارد BIM / IFC از خطوط لوله PDMS و E3D (3D Piping IFC Exporter)",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10)
            });
            header.Controls.Add(new Label
            {
                Text = "تبدیل دقیق هندسه سه‌بعدی لوله‌ها، زانویی‌ها، فلنج‌ها، شیرآلات و متادیتای PSPEC با رنگ‌بندی کلاس خط به IFC2x3 و IFC4",
                ForeColor = VfrBrandingBar.SlateMuted,
                Font = new Font("Segoe UI", 8.4F),
                AutoSize = true,
                Location = new Point(17, 36)
            });
            _lblBadge = new Label
            {
                Text = "IFC2x3 / IFC4",
                ForeColor = Color.FromArgb(186, 230, 253),
                BackColor = Color.FromArgb(30, 58, 138),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                AutoSize = false,
                Size = new Size(124, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 140, 18)
            };
            header.Controls.Add(_lblBadge);

            // ================= TOP SCOPE & FILTER BAR =================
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

            var lblScope = new Label
            {
                Text = "محدوده (SITE / ZONE):",
                AutoSize = true,
                Location = new Point(12, 12),
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _cmbScope = new ComboBox
            {
                Location = new Point(144, 9),
                Width = 330,
                DropDownWidth = 480,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbScope.Items.Add(new PdmsScopeItem { Kind = "ALL", PdmsExpr = "", DisplayText = "(All Piping Sites in MDB)" });
            if (_host != null)
            {
                string ceLabel;
                _ceExpr = _host.GetActiveCeScopeExpression(out ceLabel);
                if (!string.IsNullOrEmpty(_ceExpr))
                    _cmbScope.Items.Add(new PdmsScopeItem { Kind = "CE", PdmsExpr = _ceExpr, DisplayText = "[CE] " + ceLabel });

                foreach (var scItem in _host.GetAvailableSitesAndZones())
                {
                    _cmbScope.Items.Add(scItem);
                }
            }
            _cmbScope.SelectedIndex = 0;
            _cmbScope.SelectedIndexChanged += (s, e) => ScanPipesFromPdms();

            var btnScan = new Button
            {
                Text = "↻ اسکن خطوط لوله از PDMS",
                Location = new Point(484, 8),
                Width = 186,
                Height = 28
            };
            VfrBrandingBar.StyleModernButton(btnScan, VfrBrandingBar.AccentBlue, Color.White, true);
            btnScan.Click += (s, e) => ScanPipesFromPdms();

            var btnColors = new Button
            {
                Text = "■ تنظیم رنگ کلاس خطوط",
                Location = new Point(678, 8),
                Width = 184,
                Height = 28
            };
            VfrBrandingBar.StyleModernButton(btnColors, VfrBrandingBar.AccentPurple, Color.White, true);
            btnColors.Click += OnEditLineClassColorsClick;

            // Row 2 of topBar: Search + Select All / Deselect All
            var lblSearch = new Label
            {
                Text = "جستجوی لاین / کلاس:",
                AutoSize = true,
                Location = new Point(14, 49),
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold),
                ForeColor = Color.FromArgb(51, 65, 85)
            };
            _txtSearch = new TextBox
            {
                Location = new Point(136, 46),
                Width = 250
            };
            _txtSearch.TextChanged += (s, e) => RefreshGrid();

            var btnSelAll = new Button { Text = "انتخاب همه", Location = new Point(396, 45), Width = 96, Height = 26 };
            VfrBrandingBar.StyleSecondaryButton(btnSelAll);
            btnSelAll.Click += (s, e) => SetVisibleSelection(true);

            var btnSelNone = new Button { Text = "عدم انتخاب", Location = new Point(498, 45), Width = 96, Height = 26 };
            VfrBrandingBar.StyleSecondaryButton(btnSelNone);
            btnSelNone.Click += (s, e) => SetVisibleSelection(false);

            topBar.Controls.AddRange(new Control[]
            {
                lblScope, _cmbScope, btnScan, btnColors,
                lblSearch, _txtSearch, btnSelAll, btnSelNone
            });

            // ================= LINES GRID =================
            var gridWrap = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 10, 14, 8),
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
            _grid.ColumnHeadersHeight = 32;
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

            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ColSel", HeaderText = "انتخاب", FillWeight = 9 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColPipe", HeaderText = "شماره لاین (PDMS PIPE)", FillWeight = 42, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColClass", HeaderText = "کلاس خط (Line Class)", FillWeight = 18, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColSpec", HeaderText = "مشخصه کاتالوگ (PSPEC)", FillWeight = 16, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColColor", HeaderText = "رنگ IFC", FillWeight = 15, ReadOnly = true });

            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty)
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 0)
                {
                    var rowObj = _grid.Rows[e.RowIndex].Tag as PipeSelectRow;
                    if (rowObj != null)
                        rowObj.Selected = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[0].Value);
                    UpdateSelectedCountBadge();
                }
            };
            _grid.CellFormatting += OnGridCellFormatting;
            gridWrap.Controls.Add(_grid);

            // ================= UTM / REVIT (0,0) COORDINATE & ELEVATION CARD =================
            var coordCard = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 112,
                BackColor = Color.FromArgb(240, 249, 255),
                Padding = new Padding(14, 6, 14, 6)
            };
            coordCard.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(125, 211, 252), 1))
                    e.Graphics.DrawLine(p, 0, 0, coordCard.Width, 0);
            };

            var lblCoordMode = new Label
            {
                Text = "سیستم مختصات IFC:",
                AutoSize = true,
                Location = new Point(14, 12),
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161)
            };
            _cmbCoordMode = new ComboBox
            {
                Location = new Point(134, 9),
                Width = 372,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbCoordMode.Items.AddRange(new object[]
            {
                "UTM / Shared Coordinates — سوار شدن روی UTM رویت و PDMS (پیشنهادی)",
                "Revit (0,0) خودکار — مرکز مدل روی (0,0) + تراز دلخواه",
                "Revit (0,0) خودکار — گوشه پایین‌چپ (Min E,N) روی (0,0)",
                "مختصات مرجع دستی (مبدا Revit UTM / Ref E, N, EL -> 0,0)",
                "مختصات خام PDMS World (بدون تغییر)"
            });
            _cmbCoordMode.SelectedIndex = 0;

            var lblUtmZone = new Label
            {
                Text = "UTM Zone:",
                AutoSize = true,
                Location = new Point(516, 12),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161)
            };
            _cmbUtmZone = new ComboBox
            {
                Location = new Point(584, 9),
                Width = 104,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbUtmZone.Items.AddRange(new object[] { "38N", "39N", "40N", "41N", "37N", "42N" });
            _cmbUtmZone.SelectedIndex = 1; // 39N default (Iran central)

            var lblRot = new Label
            {
                Text = "چرخش پلان (°):",
                AutoSize = true,
                Location = new Point(700, 12),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _numRotDeg = new NumericUpDown
            {
                Location = new Point(792, 9),
                Width = 74,
                Minimum = -360,
                Maximum = 360,
                DecimalPlaces = 2,
                Increment = 90,
                Value = 0
            };

            _chkUtmSitePlacement = new CheckBox
            {
                Text = "ذخیره مختصات UTM روی IfcSite / IfcMapConversion (جلوگیری از خطای ۲۰ مایل Revit در UTMهای بزرگ)",
                Checked = true,
                AutoSize = true,
                Location = new Point(14, 41),
                Font = new Font("Segoe UI", 8.3F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.AccentGreen
            };

            var lblRevitEl = new Label
            {
                Text = "تراز پایه Revit (mm):",
                AutoSize = true,
                Location = new Point(628, 42),
                Font = new Font("Segoe UI", 8.4F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _numRevitBaseEl = new NumericUpDown
            {
                Location = new Point(742, 39),
                Width = 104,
                Minimum = -500000,
                Maximum = 5000000,
                DecimalPlaces = 0,
                Increment = 500,
                Value = 0
            };

            _chkCustomPlantDatum = new CheckBox
            {
                Text = "تراز مبدا پلنت PDMS (EL mm):",
                Checked = false,
                AutoSize = true,
                Location = new Point(14, 74),
                Font = new Font("Segoe UI", 8.3F, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 64, 175)
            };
            _numPlantDatumEl = new NumericUpDown
            {
                Location = new Point(196, 71),
                Width = 96,
                Minimum = -5000000,
                Maximum = 50000000,
                DecimalPlaces = 0,
                Increment = 1000,
                Value = 100000,
                Enabled = false
            };

            var lblRefE = new Label { Text = "Ref/Shift E (mm):", AutoSize = true, Location = new Point(304, 74), Font = new Font("Segoe UI", 8.3F, FontStyle.Bold) };
            _numRefE = new NumericUpDown
            {
                Location = new Point(406, 71),
                Width = 136,
                Minimum = -20000000000M,
                Maximum = 20000000000M,
                DecimalPlaces = 0,
                Increment = 1000,
                Value = 0,
                Enabled = true
            };
            var lblRefN = new Label { Text = "Ref/Shift N (mm):", AutoSize = true, Location = new Point(552, 74), Font = new Font("Segoe UI", 8.3F, FontStyle.Bold) };
            _numRefN = new NumericUpDown
            {
                Location = new Point(656, 71),
                Width = 136,
                Minimum = -20000000000M,
                Maximum = 20000000000M,
                DecimalPlaces = 0,
                Increment = 1000,
                Value = 0,
                Enabled = true
            };

            Action syncCoordEnable = () =>
            {
                int idx = _cmbCoordMode.SelectedIndex;
                bool isUtm = (idx == 0);
                bool isRaw = (idx == 4);
                bool isCustomOrUtm = (idx == 0 || idx == 3);
                _cmbUtmZone.Enabled = isUtm;
                _chkUtmSitePlacement.Enabled = isUtm;
                _numRevitBaseEl.Enabled = !isRaw;
                _numRotDeg.Enabled = !isRaw;
                _chkCustomPlantDatum.Enabled = !isRaw;
                _numPlantDatumEl.Enabled = !isRaw && _chkCustomPlantDatum.Checked;
                _numRefE.Enabled = isCustomOrUtm;
                _numRefN.Enabled = isCustomOrUtm;
            };
            _cmbCoordMode.SelectedIndexChanged += (s, e) => syncCoordEnable();
            _chkCustomPlantDatum.CheckedChanged += (s, e) => syncCoordEnable();
            syncCoordEnable();

            coordCard.Controls.AddRange(new Control[]
            {
                lblCoordMode, _cmbCoordMode, lblUtmZone, _cmbUtmZone, lblRot, _numRotDeg,
                _chkUtmSitePlacement, lblRevitEl, _numRevitBaseEl,
                _chkCustomPlantDatum, _numPlantDatumEl, lblRefE, _numRefE, lblRefN, _numRefN
            });

            // ================= OPTIONS & EXPORT FOOTER =================
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 114,
                BackColor = Color.White,
                Padding = new Padding(14, 8, 14, 8)
            };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            var lblSchema = new Label { Text = "استاندارد IFC:", AutoSize = true, Location = new Point(14, 13), Font = new Font("Segoe UI", 8.6F, FontStyle.Bold) };
            _cmbSchema = new ComboBox { Location = new Point(100, 10), Width = 232, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbSchema.Items.AddRange(new object[]
            {
                "IFC 2x3 Coordination View 2.0 (پیشنهادی)",
                "IFC 4 Reference View"
            });
            _cmbSchema.SelectedIndex = 0;

            var lblQual = new Label { Text = "دقت منحنی:", AutoSize = true, Location = new Point(344, 13), Font = new Font("Segoe UI", 8.6F, FontStyle.Bold) };
            _cmbQuality = new ComboBox { Location = new Point(414, 10), Width = 128, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbQuality.Items.AddRange(new object[] { "Fast (سریع)", "Standard (استاندارد)", "High (دقت بالا)" });
            _cmbQuality.SelectedIndex = 1;

            _chkSupports = new CheckBox { Text = "شامل ساپورت‌ها", Checked = true, AutoSize = true, Location = new Point(556, 12) };
            _chkInsulation = new CheckBox { Text = "شامل عایق لوله‌ها", Checked = false, AutoSize = true, Location = new Point(666, 12) };
            _chkAttaMarkers = new CheckBox { Text = "درج تگ‌های ATTA (مخفی داخل محور لوله — برای ساخت ساپورت در Revit)", Checked = true, AutoSize = true, Location = new Point(216, 42), Font = new Font("Segoe UI", 8.3F, FontStyle.Bold), ForeColor = VfrBrandingBar.AccentGreen };
            _chkSeparatePerLine = new CheckBox { Text = "فایل IFC جدا برای هر لاین", Checked = false, AutoSize = true, Location = new Point(14, 42), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = VfrBrandingBar.AccentBlue };

            _lblStatus = new Label
            {
                Text = "آماده اسکن و استخراج مدل سه‌بعدی IFC از PDMS.",
                AutoSize = true,
                Location = new Point(14, 74),
                ForeColor = Color.FromArgb(71, 85, 105),
                Font = new Font("Segoe UI", 8.5F)
            };

            var btnExportIfc = new Button
            {
                Text = "» خروجی مدل سه‌بعدی IFC لوله‌ها",
                Location = new Point(footer.Width - 364, 56),
                Width = 236,
                Height = 42,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(btnExportIfc, VfrBrandingBar.AccentGreen, Color.White, true);
            btnExportIfc.Click += OnExportIfcClick;

            var btnClose = new Button
            {
                Text = "بستن",
                Location = new Point(footer.Width - 118, 56),
                Width = 104,
                Height = 42,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            VfrBrandingBar.StyleSecondaryButton(btnClose);
            btnClose.Click += (s, e) => Close();

            footer.Controls.AddRange(new Control[]
            {
                lblSchema, _cmbSchema, lblQual, _cmbQuality, _chkSupports, _chkInsulation, _chkAttaMarkers,
                _chkSeparatePerLine, _lblStatus, btnExportIfc, btnClose
            });

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(gridWrap);
            Controls.Add(topBar);
            Controls.Add(coordCard);
            Controls.Add(footer);
            Controls.Add(sponsorBar);
            Controls.Add(header);
        }

        private string GetSelectedScopeExpression()
        {
            if (_cmbScope == null || _cmbScope.SelectedIndex <= 0)
                return "";
            var scItem = _cmbScope.SelectedItem as PdmsScopeItem;
            if (scItem != null)
                return scItem.PdmsExpr ?? "";
            string txt = _cmbScope.SelectedItem.ToString();
            if (txt.StartsWith("[CE] ") && !string.IsNullOrEmpty(_ceExpr))
                return _ceExpr;
            return txt;
        }

        private void ScanPipesFromPdms()
        {
            if (_host == null) return;
            string scope = GetSelectedScopeExpression();
            string msg;
            Cursor = Cursors.WaitCursor;
            try
            {
                var scanned = _host.ScanPipingLineClasses(scope, out msg) ?? new List<ScannedPipeLineClassItem>();
                _allPipes.Clear();

                var classes = new List<string>();
                foreach (var p in scanned)
                {
                    string cls = string.IsNullOrEmpty(p.LineClass) ? "UNCLASSIFIED" : p.LineClass;
                    if (!classes.Contains(cls)) classes.Add(cls);
                    _allPipes.Add(new PipeSelectRow { Selected = true, Item = p });
                }

                // Ensure every discovered class has a distinct color
                var missing = new List<string>();
                foreach (string c in classes)
                    if (!_colorMap.ContainsKey(c)) missing.Add(c);
                if (missing.Count > 0)
                    LineClassColorManager.AssignDistinctColorsForClasses(missing, _colorMap);

                RefreshGrid();
                _lblStatus.Text = msg;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void RefreshGrid()
        {
            _grid.Rows.Clear();
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();

            foreach (var row in _allPipes)
            {
                if (!string.IsNullOrEmpty(q))
                {
                    string pn = (row.Item.PipeName ?? "").ToLowerInvariant();
                    string lc = (row.Item.LineClass ?? "").ToLowerInvariant();
                    string ps = (row.Item.RawPspec ?? "").ToLowerInvariant();
                    if (!pn.Contains(q) && !lc.Contains(q) && !ps.Contains(q))
                        continue;
                }

                string cls = string.IsNullOrEmpty(row.Item.LineClass) ? "UNCLASSIFIED" : row.Item.LineClass;
                LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, _colorMap);
                int idx = _grid.Rows.Add(row.Selected, row.Item.PipeName, cls,
                    string.IsNullOrEmpty(row.Item.RawPspec) ? "-" : row.Item.RawPspec, rgb.ToHex());
                _grid.Rows[idx].Tag = row;
            }

            UpdateSelectedCountBadge();
        }

        private void UpdateSelectedCountBadge()
        {
            int sel = 0;
            foreach (var r in _allPipes) if (r.Selected) sel++;
            if (_lblBadge != null)
                _lblBadge.Text = string.Format("{0} / {1} Lines", sel, _allPipes.Count);
        }

        private void SetVisibleSelection(bool selected)
        {
            foreach (DataGridViewRow gr in _grid.Rows)
            {
                gr.Cells[0].Value = selected;
                var r = gr.Tag as PipeSelectRow;
                if (r != null) r.Selected = selected;
            }
            UpdateSelectedCountBadge();
        }

        private void OnGridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 4) return;
            var r = _grid.Rows[e.RowIndex].Tag as PipeSelectRow;
            if (r == null || r.Item == null) return;
            string cls = string.IsNullOrEmpty(r.Item.LineClass) ? "UNCLASSIFIED" : r.Item.LineClass;
            LineClassRgb c = LineClassColorManager.ResolveColor(cls, _colorMap);
            Color bg = Color.FromArgb(c.R, c.G, c.B);
            double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            e.CellStyle.BackColor = bg;
            e.CellStyle.ForeColor = lum > 150 ? VfrBrandingBar.SlateDark : Color.White;
            e.CellStyle.SelectionBackColor = bg;
            e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
            e.CellStyle.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        }

        private void OnEditLineClassColorsClick(object sender, EventArgs e)
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in _allPipes)
            {
                string cls = string.IsNullOrEmpty(r.Item.LineClass) ? "UNCLASSIFIED" : r.Item.LineClass;
                int c;
                counts.TryGetValue(cls, out c);
                counts[cls] = c + 1;
            }

            using (var dlg = new LineClassColorForm(counts, _colorMap, null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _colorMap = new Dictionary<string, LineClassRgb>(dlg.ColorMap, StringComparer.OrdinalIgnoreCase);
                    RefreshGrid();
                }
            }
        }

        private void OnExportIfcClick(object sender, EventArgs e)
        {
            if (_host == null) return;

            var selectedItems = new List<ScannedPipeLineClassItem>();
            var selectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in _allPipes)
            {
                if (r.Selected && r.Item != null)
                {
                    selectedItems.Add(r.Item);
                    if (!string.IsNullOrEmpty(r.Item.PipeName))
                        selectedSet.Add(r.Item.PipeName);
                }
            }

            if (_allPipes.Count > 0 && selectedItems.Count == 0)
            {
                MessageBox.Show("لطفاً حداقل یک خط لوله را از جدول برای خروجی IFC انتخاب کنید.",
                    "PDMS Piping IFC Exporter", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string targetPath;
            if (_chkSeparatePerLine.Checked)
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    fbd.Description = "پوشه ذخیره فایل‌های مجزای .IFC برای هر خط لوله را انتخاب کنید:";
                    if (fbd.ShowDialog(this) != DialogResult.OK) return;
                    targetPath = Path.Combine(fbd.SelectedPath, "PDMS_Piping.ifc");
                }
            }
            else
            {
                using (var sfd = new SaveFileDialog())
                {
                    sfd.Title = "ذخیره مدل سه‌بعدی BIM / IFC خطوط لوله PDMS";
                    sfd.Filter = "Industry Foundation Classes (*.ifc)|*.ifc";
                    sfd.FileName = "PDMS_Piping_Model.ifc";
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    targetPath = sfd.FileName;
                }
            }

            var opts = new PdmsIfcExportOptions
            {
                UseIfc4 = (_cmbSchema.SelectedIndex == 1),
                MeshQuality = _cmbQuality.SelectedIndex,
                IncludeSupports = _chkSupports.Checked,
                IncludeInsulation = _chkInsulation.Checked,
                IncludeAttaSupportMarkers = _chkAttaMarkers.Checked,
                SeparateFilePerLine = _chkSeparatePerLine.Checked,
                SelectedPipeNames = (selectedItems.Count < _allPipes.Count) ? selectedSet : null,
                CoordinateMode = (IfcCoordinateMode)_cmbCoordMode.SelectedIndex,
                UtmZone = (_cmbUtmZone.SelectedItem ?? "39N").ToString(),
                UseSiteLocalPlacementForUtm = _chkUtmSitePlacement.Checked,
                TargetRevitBaseElMm = (double)_numRevitBaseEl.Value,
                UseCustomPlantDatumEl = _chkCustomPlantDatum.Checked,
                PlantBaseDatumElMm = (double)_numPlantDatumEl.Value,
                RefOriginEMm = (double)_numRefE.Value,
                RefOriginNMm = (double)_numRefN.Value,
                PlanRotationDeg = (double)_numRotDeg.Value
            };

            string scope = GetSelectedScopeExpression();
            string msg;
            PdmsIfcExportStats stats;
            Cursor = Cursors.WaitCursor;
            _lblStatus.Text = "در حال استخراج هندسه سه‌بعدی از PDMS و ساخت فایل استاندارد IFC...";
            Application.DoEvents();
            try
            {
                bool ok = _host.ExportPipingIfc(scope, targetPath,
                    selectedItems.Count > 0 ? selectedItems : null,
                    _colorMap, opts, out stats, out msg);

                _lblStatus.Text = msg.Replace("\r\n", " | ");
                if (ok)
                {
                    string outFolder = Path.GetDirectoryName(targetPath) ?? ".";
                    var ask = MessageBox.Show(msg + "\r\n\r\nآیا مایلید پوشه خروجی IFC باز شود؟",
                        "PDMS Piping IFC Export Complete", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (ask == DialogResult.Yes)
                    {
                        try { Process.Start(new ProcessStartInfo(outFolder) { UseShellExecute = true }); } catch { }
                    }
                }
                else
                {
                    MessageBox.Show(msg, "IFC Export Notice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }
    }
}
