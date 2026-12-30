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

        private ComboBox _cmbScope;
        private ComboBox _cmbTargetZone;
        private NumericUpDown _numDefaultH;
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
            Shown += (s, e) => ScanAttasFromPdms();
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

            // ================= TOP SCOPE & TARGET ZONE BAR =================
            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 82,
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
            if (_nwdHost != null)
            {
                string ceLbl;
                string ceExpr = _nwdHost.GetActiveCeScopeExpression(out ceLbl);
                if (!string.IsNullOrEmpty(ceExpr))
                    _cmbScope.Items.Add(new PdmsScopeItem { Kind = "CE", PdmsExpr = ceExpr, DisplayText = "[CE] " + ceLbl });
                foreach (var sc in _nwdHost.GetAvailableSitesAndZones())
                    _cmbScope.Items.Add(sc);
            }
            _cmbScope.SelectedIndex = 0;

            var btnScan = new Button { Text = "↻ اسکن ATTAها از PDMS", Location = new Point(496, 8), Width = 172, Height = 28 };
            VfrBrandingBar.StyleModernButton(btnScan, VfrBrandingBar.AccentBlue, Color.White, true);
            btnScan.Click += (s, e) => ScanAttasFromPdms();

            var lblH = new Label { Text = "ارتفاع پیش‌فرض H (mm):", AutoSize = true, Location = new Point(682, 12), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _numDefaultH = new NumericUpDown { Location = new Point(822, 9), Width = 84, Minimum = 100, Maximum = 5000, Increment = 50, Value = 500 };

            // Row 2: Target Support Zone + Select buttons
            var lblZone = new Label { Text = "زون ذخیره ساپورت (Target ZONE):", AutoSize = true, Location = new Point(14, 48), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = VfrBrandingBar.SlateMid };
            _cmbTargetZone = new ComboBox { Location = new Point(196, 45), Width = 290, DropDownStyle = ComboBoxStyle.DropDown };
            if (_host != null)
            {
                foreach (string z in _host.GetAvailableZones())
                    if (!string.IsNullOrEmpty(z) && !_cmbTargetZone.Items.Contains(z))
                        _cmbTargetZone.Items.Add(z);
            }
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

            topBar.Controls.AddRange(new Control[]
            {
                lblScope, _cmbScope, btnScan, lblH, _numDefaultH,
                lblZone, _cmbTargetZone, btnSelRecognized, btnSelAll, btnSelNone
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
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColTag", HeaderText = "تگ ATTA (STEX)", FillWeight = 16 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColStd", HeaderText = "تیپ", FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColSub", HeaderText = "زیرتیپ", FillWeight = 6 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColNps", HeaderText = "سایز", FillWeight = 6, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColH", HeaderText = "ارتفاع H", FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColRot", HeaderText = "چرخش °", FillWeight = 7 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColLine", HeaderText = "شماره خط (PIPE)", FillWeight = 15, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColPos", HeaderText = "مختصات E, N, U (m)", FillWeight = 16, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColNote", HeaderText = "وضعیت تشخیص", FillWeight = 13, ReadOnly = true });

            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += OnGridCellValueChanged;

            gridWrap.Controls.Add(_grid);

            // ================= FOOTER =================
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Color.White, Padding = new Padding(14, 10, 14, 10) };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            _lblStatus = new Label { Text = "آماده اسکن ATTAها از PDMS.", AutoSize = true, Location = new Point(14, 22), ForeColor = Color.FromArgb(51, 65, 85), Font = new Font("Segoe UI", 8.6F) };

            var btnBuild = new Button
            {
                Text = "» ساخت خودکار ساپورت‌های انتخابی در PDMS",
                Location = new Point(footer.Width - 388, 12),
                Width = 274,
                Height = 40,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Font = new Font("Segoe UI", 9.2F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(btnBuild, VfrBrandingBar.AccentGreen, Color.White, true);
            btnBuild.Click += OnBuildSelectedSupportsClick;

            var btnClose = new Button
            {
                Text = "بستن",
                Location = new Point(footer.Width - 104, 12),
                Width = 90,
                Height = 40,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            VfrBrandingBar.StyleSecondaryButton(btnClose);
            btnClose.Click += (s, e) => Close();

            footer.Controls.AddRange(new Control[] { _lblStatus, btnBuild, btnClose });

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
                var rawAttas = _nwdHost.ScanPipeAttasForAutoSupport(GetSelectedScopeExpression(), _cmbTargetZone.Text, out msg);
                _rows.Clear();
                _grid.Rows.Clear();

                double defH = (double)_numDefaultH.Value;
                int serial = 1;
                int recognized = 0;
                foreach (var a in rawAttas)
                {
                    var parsed = AttaAutoSupportParser.ParseAtta(_repo, a, defH, serial++);
                    if (parsed.IsRecognized) recognized++;
                    _rows.Add(parsed);

                    string posStr = string.Format(CultureInfo.InvariantCulture,
                        "E={0:0.00}, N={1:0.00}, U={2:0.00}",
                        a.PositionMm.X / 1000.0, a.PositionMm.Y / 1000.0, a.PositionMm.Z / 1000.0);
                    int idx = _grid.Rows.Add(
                        parsed.Selected,
                        parsed.SupportTag,
                        parsed.StandardCode,
                        parsed.SubType,
                        parsed.NpsSize,
                        parsed.HeightHMm.ToString("0", CultureInfo.InvariantCulture),
                        parsed.RotationDeg.ToString("0", CultureInfo.InvariantCulture),
                        a.PipeName,
                        posStr,
                        parsed.ParseNote);
                    _grid.Rows[idx].Tag = parsed;
                    if (!parsed.IsRecognized)
                        _grid.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(254, 243, 199);
                    else if (a.AlreadyHasSupport)
                        _grid.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(241, 245, 249);
                }

                _lblBadge.Text = string.Format("{0} / {1} Ready", recognized, _rows.Count);
                _lblStatus.Text = string.Format("{0} ({1} تیپ استاندارد به‌طور خودکار شناسایی شد)", msg, recognized);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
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
                double r;
                if (double.TryParse((_grid.Rows[e.RowIndex].Cells[6].Value ?? "").ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out r))
                    p.RotationDeg = r;
            }
        }

        private void OnBuildSelectedSupportsClick(object sender, EventArgs e)
        {
            if (_host == null) return;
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

            Cursor = Cursors.WaitCursor;
            try
            {
                var usedBatchTags = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < toBuild.Count; i++)
                {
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

                    _lblStatus.Text = string.Format("در حال ساخت ساپورت {0} از {1}: {2} ({3})...", i + 1, toBuild.Count, spec.SupportTag, spec.StandardCode);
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
                Cursor = Cursors.Default;
            }

            string summary = string.Format(
                "ساخت خودکار ساپورت‌ها از روی ATTAها در {0} تکمیل شد:\r\n• ساپورت‌های ساخته‌شده: {1} عدد\r\n• خطا/ناموفق: {2} عدد\r\n• زون هدف: {3}",
                _host.HostName, builtCount, failCount, targetZone);
            _lblStatus.Text = summary.Replace("\r\n", " | ");
            MessageBox.Show(summary, "Auto-Build Supports from ATTA", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
