using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using VfrPipeSupport.Core.Engine;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Interactive Line Class (Pipe Spec / PSPEC) Color Configurator &amp; PDMS/Revit Navisworks NWD Exporter.
    /// Used in BOTH Autodesk Revit (NWC/NWD Line Exporter) AND AVEVA PDMS 12.1 SP4 / E3D (3D AutoColour + Coloured RVM/NWD Export).
    /// </summary>
    public class LineClassColorForm : Form
    {
        private readonly INwdLineClassHost _avevaHost;
        private readonly Dictionary<string, LineClassRgb> _colorMap;
        private readonly Dictionary<string, int> _classPipeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private List<ScannedPipeLineClassItem> _scannedAvevaPipes = new List<ScannedPipeLineClassItem>();

        private ComboBox _cmbScope;
        private DataGridView _grid;
        private TextBox _txtNewClass;
        private Label _lblStatus;

        public Dictionary<string, LineClassRgb> ColorMap
        {
            get { return _colorMap; }
        }

        public LineClassColorForm(
            IDictionary<string, int> initialClassCounts,
            IDictionary<string, LineClassRgb> currentColors,
            INwdLineClassHost avevaHost = null)
        {
            _avevaHost = avevaHost;
            _colorMap = new Dictionary<string, LineClassRgb>(StringComparer.OrdinalIgnoreCase);

            var diskColors = LineClassColorManager.LoadSavedColors();
            foreach (var kv in diskColors)
                _colorMap[kv.Key] = kv.Value;

            if (currentColors != null)
            {
                foreach (var kv in currentColors)
                    _colorMap[kv.Key] = kv.Value;
            }

            if (initialClassCounts != null)
            {
                foreach (var kv in initialClassCounts)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    _classPipeCounts[kv.Key] = kv.Value;
                    if (!_colorMap.ContainsKey(kv.Key))
                        _colorMap[kv.Key] = LineClassColorManager.ResolveColor(kv.Key, _colorMap);
                }
            }

            BuildUi();

            if (_avevaHost != null)
            {
                Shown += (s, e) => ScanFromAvevaHost();
            }
            else
            {
                PopulateGrid();
            }
        }

        private void BuildUi()
        {
            bool isAveva = (_avevaHost != null);
            Text = isAveva
                ? "تنظیم رنگ لوله‌ها بر اساس کلاس خط و خروجی Navisworks (RVM / NWD) — PDMS / E3D"
                : "تنظیم رنگ لوله‌ها بر اساس کلاس خط (Line Class / Pipe Spec Colors for NWC / NWD)";
            Size = new Size(760, isAveva ? 590 : 530);
            MinimumSize = new Size(660, 460);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.FromArgb(248, 250, 252);

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 58,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(14, 8, 14, 8)
            };
            var lblTitle = new Label
            {
                Text = "🎨 رنگ‌بندی هوشمند لوله‌ها بر اساس کلاس خط (Line Class / Pipe Spec)",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 8)
            };
            var lblSub = new Label
            {
                Text = isAveva
                    ? "اسکن خودکار PSPEC / کلاس خطوط از PDMS، اعمال رنگ در نمای سه‌بعدی و خروجی مستقیم فایل رنگی RVM / NWD برای Navisworks"
                    : "روی ستون رنگ هر کلاس خط کلیک کنید تا رنگ دلخواه آن برای خروجی Navisworks (NWC / NWD)، IFC و DWG تنظیم و ذخیره شود",
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 8.25F),
                AutoSize = true,
                Location = new Point(15, 33)
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);

            Panel topBar = null;
            if (isAveva)
            {
                topBar = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 40,
                    BackColor = Color.FromArgb(238, 244, 251),
                    Padding = new Padding(12, 6, 12, 6)
                };
                var lblScope = new Label { Text = "محدوده اسکن / خروجی (SITE):", AutoSize = true, Location = new Point(12, 10), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
                _cmbScope = new ComboBox
                {
                    Location = new Point(182, 7),
                    Width = 260,
                    DropDownStyle = ComboBoxStyle.DropDownList
                };
                _cmbScope.Items.Add("(All Piping Sites in MDB)");
                foreach (string s in _avevaHost.GetAvailablePipingSites())
                {
                    if (!string.IsNullOrEmpty(s) && !_cmbScope.Items.Contains(s))
                        _cmbScope.Items.Add(s);
                }
                _cmbScope.SelectedIndex = 0;

                var btnScan = new Button
                {
                    Text = "🔄 اسکن کلاس خطوط از PDMS",
                    Location = new Point(450, 6),
                    Width = 178,
                    Height = 27,
                    BackColor = Color.FromArgb(2, 132, 199),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
                };
                btnScan.Click += (s, e) => ScanFromAvevaHost();

                topBar.Controls.Add(lblScope);
                topBar.Controls.Add(_cmbScope);
                topBar.Controls.Add(btnScan);
            }

            // Add custom class bar
            var addBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Color.White,
                Padding = new Padding(12, 5, 12, 5)
            };
            var lblAdd = new Label { Text = "افزودن کلاس خط جدید:", AutoSize = true, Location = new Point(12, 9) };
            _txtNewClass = new TextBox { Location = new Point(138, 6), Width = 135 };
            var btnAddClass = new Button
            {
                Text = "+ افزودن و انتخاب رنگ",
                Location = new Point(280, 5),
                Width = 140,
                Height = 26
            };
            btnAddClass.Click += OnAddCustomClassClick;

            var btnResetDefaults = new Button
            {
                Text = "بازنشانی رنگ‌های پیش‌فرض",
                Location = new Point(428, 5),
                Width = 155,
                Height = 26
            };
            btnResetDefaults.Click += OnResetDefaultColorsClick;

            addBar.Controls.Add(lblAdd);
            addBar.Controls.Add(_txtNewClass);
            addBar.Controls.Add(btnAddClass);
            addBar.Controls.Add(btnResetDefaults);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = Color.FromArgb(226, 232, 240),
                EnableHeadersVisualStyles = false
            };
            _grid.RowTemplate.Height = 30;
            _grid.ColumnHeadersHeight = 32;
            _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColClass", HeaderText = "کلاس خط (Line Class / Pipe Spec)", Width = 220, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColCount", HeaderText = "تعداد لاین / PIPE", Width = 125, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColHex", HeaderText = "کد رنگ (RGB / Hex)", Width = 155, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewButtonColumn
            {
                Name = "ColPick",
                HeaderText = "رنگ خروجی (کلیک برای تغییر)",
                Width = 195,
                FlatStyle = FlatStyle.Popup
            });
            _grid.CellClick += OnGridCellClick;
            _grid.CellFormatting += OnGridCellFormatting;

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = isAveva ? 84 : 68,
                BackColor = Color.FromArgb(241, 245, 249),
                Padding = new Padding(12, 8, 12, 8)
            };

            _lblStatus = new Label
            {
                Text = "روی خانه رنگ هر ردیف کلیک کنید تا رنگ مخصوص آن کلاس خط تغییر کند.",
                AutoSize = true,
                Location = new Point(12, 8),
                ForeColor = Color.FromArgb(51, 65, 85)
            };

            if (isAveva)
            {
                var btnApply3D = new Button
                {
                    Text = "🎨 اعمال رنگ در نمای 3D PDMS",
                    Location = new Point(12, 34),
                    Width = 205,
                    Height = 36,
                    BackColor = Color.FromArgb(2, 132, 199),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold)
                };
                btnApply3D.Click += OnApplyAveva3DClick;

                var btnExportNwd = new Button
                {
                    Text = "📦 خروجی رنگی Navisworks (RVM / NWD)",
                    Location = new Point(225, 34),
                    Width = 265,
                    Height = 36,
                    BackColor = Color.FromArgb(21, 128, 61),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold)
                };
                btnExportNwd.Click += OnExportAvevaRvmNwdClick;

                var btnSaveClose = new Button
                {
                    Text = "ذخیره و بستن",
                    Location = new Point(615, 34),
                    Width = 115,
                    Height = 36
                };
                btnSaveClose.Click += (s, e) =>
                {
                    LineClassColorManager.SaveColors(_colorMap);
                    DialogResult = DialogResult.OK;
                    Close();
                };

                footer.Controls.Add(btnApply3D);
                footer.Controls.Add(btnExportNwd);
                footer.Controls.Add(btnSaveClose);
            }
            else
            {
                var btnOk = new Button
                {
                    Text = "✔ ذخیره جدول رنگ کلاس خطوط",
                    Location = new Point(415, 28),
                    Width = 210,
                    Height = 34,
                    BackColor = Color.FromArgb(21, 128, 61),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold)
                };
                btnOk.Click += (s, e) =>
                {
                    LineClassColorManager.SaveColors(_colorMap);
                    DialogResult = DialogResult.OK;
                    Close();
                };

                var btnCancel = new Button
                {
                    Text = "انصراف",
                    Location = new Point(635, 28),
                    Width = 95,
                    Height = 34
                };
                btnCancel.Click += (s, e) =>
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                };

                footer.Controls.Add(btnOk);
                footer.Controls.Add(btnCancel);
            }

            footer.Controls.Add(_lblStatus);

            Controls.Add(_grid);
            Controls.Add(addBar);
            if (topBar != null) Controls.Add(topBar);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private void ScanFromAvevaHost()
        {
            if (_avevaHost == null) return;
            string scope = (_cmbScope != null && _cmbScope.SelectedIndex > 0) ? _cmbScope.SelectedItem.ToString() : "";
            string msg;
            Cursor = Cursors.WaitCursor;
            try
            {
                _scannedAvevaPipes = _avevaHost.ScanPipingLineClasses(scope, out msg) ?? new List<ScannedPipeLineClassItem>();
                _classPipeCounts.Clear();
                foreach (var p in _scannedAvevaPipes)
                {
                    string cls = string.IsNullOrEmpty(p.LineClass) ? "UNCLASSIFIED" : p.LineClass;
                    int cur;
                    _classPipeCounts.TryGetValue(cls, out cur);
                    _classPipeCounts[cls] = cur + 1;
                    if (!_colorMap.ContainsKey(cls))
                        _colorMap[cls] = LineClassColorManager.ResolveColor(cls, _colorMap);
                }
                PopulateGrid();
                _lblStatus.Text = msg;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void PopulateGrid()
        {
            _grid.Rows.Clear();

            var allKeys = new List<string>();
            foreach (string k in _classPipeCounts.Keys)
                if (!allKeys.Contains(k)) allKeys.Add(k);
            foreach (string k in _colorMap.Keys)
                if (!allKeys.Contains(k)) allKeys.Add(k);

            allKeys.Sort((a, b) =>
            {
                int ca = _classPipeCounts.ContainsKey(a) ? _classPipeCounts[a] : 0;
                int cb = _classPipeCounts.ContainsKey(b) ? _classPipeCounts[b] : 0;
                if (ca != cb) return cb.CompareTo(ca);
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });

            foreach (string cls in allKeys)
            {
                LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, _colorMap);
                _colorMap[cls] = rgb;
                int cnt = _classPipeCounts.ContainsKey(cls) ? _classPipeCounts[cls] : 0;
                string rgbText = string.Format("{0}  ({1}, {2}, {3})", rgb.ToHex(), rgb.R, rgb.G, rgb.B);
                int idx = _grid.Rows.Add(cls, cnt > 0 ? cnt.ToString() : "-", rgbText, "🎨 تغییر رنگ (" + cls + ")");
                _grid.Rows[idx].Tag = cls;
            }
        }

        private void OnGridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count) return;
            string cls = _grid.Rows[e.RowIndex].Tag as string;
            if (string.IsNullOrEmpty(cls)) return;

            if (e.ColumnIndex == 2 || e.ColumnIndex == 3)
            {
                LineClassRgb c = LineClassColorManager.ResolveColor(cls, _colorMap);
                Color bg = Color.FromArgb(c.R, c.G, c.B);
                double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                e.CellStyle.BackColor = bg;
                e.CellStyle.ForeColor = lum > 145 ? Color.Black : Color.White;
                e.CellStyle.SelectionBackColor = bg;
                e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
            }
        }

        private void OnGridCellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || (e.ColumnIndex != 2 && e.ColumnIndex != 3)) return;
            string cls = _grid.Rows[e.RowIndex].Tag as string;
            if (string.IsNullOrEmpty(cls)) return;

            LineClassRgb cur = LineClassColorManager.ResolveColor(cls, _colorMap);
            using (var cd = new ColorDialog())
            {
                cd.FullOpen = true;
                cd.Color = Color.FromArgb(cur.R, cur.G, cur.B);
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    var next = new LineClassRgb(cd.Color.R, cd.Color.G, cd.Color.B);
                    _colorMap[cls] = next;
                    _grid.Rows[e.RowIndex].Cells[2].Value = string.Format("{0}  ({1}, {2}, {3})", next.ToHex(), next.R, next.G, next.B);
                    _grid.InvalidateRow(e.RowIndex);
                    LineClassColorManager.SaveColors(_colorMap);
                    _lblStatus.Text = "رنگ کلاس خط [" + cls + "] به " + next.ToHex() + " بروزرسانی و ذخیره شد.";
                }
            }
        }

        private void OnAddCustomClassClick(object sender, EventArgs e)
        {
            string cls = (_txtNewClass.Text ?? "").Trim().TrimStart('/').ToUpperInvariant();
            if (string.IsNullOrEmpty(cls))
            {
                MessageBox.Show("لطفاً کد کلاس خط (مثلاً A1A، CS150، B1B، SS316) را وارد فرمایید.", "Line Class", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            LineClassRgb def = LineClassColorManager.ResolveColor(cls, _colorMap);
            using (var cd = new ColorDialog { FullOpen = true, Color = Color.FromArgb(def.R, def.G, def.B) })
            {
                if (cd.ShowDialog(this) == DialogResult.OK)
                    _colorMap[cls] = new LineClassRgb(cd.Color.R, cd.Color.G, cd.Color.B);
                else
                    _colorMap[cls] = def;
            }

            _txtNewClass.Text = "";
            LineClassColorManager.SaveColors(_colorMap);
            PopulateGrid();
        }

        private void OnResetDefaultColorsClick(object sender, EventArgs e)
        {
            var keys = new List<string>(_colorMap.Keys);
            foreach (string k in keys)
                _colorMap[k] = LineClassColorManager.GetDefaultColorForClass(k);
            LineClassColorManager.SaveColors(_colorMap);
            PopulateGrid();
            _lblStatus.Text = "تمام رنگ‌ها به پالت استاندارد مهندسی بازنشانی شدند.";
        }

        private void OnApplyAveva3DClick(object sender, EventArgs e)
        {
            if (_avevaHost == null) return;
            LineClassColorManager.SaveColors(_colorMap);
            if (_scannedAvevaPipes.Count == 0) ScanFromAvevaHost();

            string msg;
            Cursor = Cursors.WaitCursor;
            try
            {
                _avevaHost.ApplyLineClassColorsIn3DView(_scannedAvevaPipes, _colorMap, out msg);
                _lblStatus.Text = msg;
                MessageBox.Show(msg, "PDMS / E3D Line Class Colors", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void OnExportAvevaRvmNwdClick(object sender, EventArgs e)
        {
            if (_avevaHost == null) return;
            LineClassColorManager.SaveColors(_colorMap);
            if (_scannedAvevaPipes.Count == 0) ScanFromAvevaHost();

            string scope = (_cmbScope != null && _cmbScope.SelectedIndex > 0) ? _cmbScope.SelectedItem.ToString() : "";
            using (var sfd = new SaveFileDialog())
            {
                sfd.Title = "خروجی مدل سه‌بعدی رنگی بر اساس کلاس خط برای Navisworks (RVM / NWD)";
                sfd.Filter = "AVEVA Review / Navisworks Model (*.rvm)|*.rvm|Autodesk Navisworks (*.nwd)|*.nwd";
                sfd.FileName = "Piping_ByLineClass.rvm";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                string msg;
                Cursor = Cursors.WaitCursor;
                try
                {
                    bool ok = _avevaHost.ExportColoredRvmAndNwd(scope, sfd.FileName, _scannedAvevaPipes, _colorMap, out msg);
                    _lblStatus.Text = msg;
                    MessageBox.Show(msg, ok ? "Navisworks RVM / NWD Export" : "Export Notice",
                        MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }
    }
}
