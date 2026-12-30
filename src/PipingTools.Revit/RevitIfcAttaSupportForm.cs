using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.UI;
using ComboBox = System.Windows.Forms.ComboBox;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;
using TextBox = System.Windows.Forms.TextBox;

namespace PipingIso.Revit
{
    /// <summary>
    /// Modern Revit Studio for Auto-Building Parametric Pipe Support Families (119 VFR Standards)
    /// directly from PDMS ATTA Support Tags embedded inside linked/imported IFC files!
    /// </summary>
    public class RevitIfcAttaSupportForm : System.Windows.Forms.Form
    {
        private readonly Document _doc;
        private readonly RevitHostUtmSummary _hostInfo;
        private readonly StandardSupportRepository _repo = new StandardSupportRepository();
        private readonly List<string> _allStdCodes = new List<string>();
        private List<ParsedAttaSupportSpec> _specs = new List<ParsedAttaSupportSpec>();
        private RevitIfcAttaScanResult _lastRawScan = new RevitIfcAttaScanResult();
        private List<StandardRangeViolation> _lastViolations = new List<StandardRangeViolation>();

        private ComboBox _cmbSourceLink;
        private NumericUpDown _numDefaultH;
        private CheckBox _chkGroupParallel;
        private NumericUpDown _numMaxPipeGapCm;
        private CheckBox _chkAutoPortal;
        private CheckBox _chkAutoHeight;
        private CheckBox _chkFallbackFloor;
        private NumericUpDown _numFallbackFloorM;
        private Button _btnRangeReport;
        private Label _lblStats;
        private DataGridView _grid;
        private TextBox _txtSearch;

        public IList<ParsedAttaSupportSpec> SelectedSpecsToBuild { get; private set; } = new List<ParsedAttaSupportSpec>();
        public long SelectedLinkInstanceId
        {
            get
            {
                var item = _cmbSourceLink?.SelectedItem as RevitLinkSourceEntry;
                return item != null ? item.LinkInstanceIdValue : -1;
            }
        }

        public RevitIfcAttaSupportForm(Document doc, RevitHostUtmSummary hostInfo, long initialLinkInstanceId = 0)
        {
            _doc = doc;
            _hostInfo = hostInfo ?? RevitIfcPipingPlanEngine.ReadHostUtmAndLinksFast(doc);

            foreach (var std in _repo.GetAll())
                _allStdCodes.Add(std.Code);
            _allStdCodes.Sort(StringComparer.OrdinalIgnoreCase);

            BuildUi(initialLinkInstanceId);
        }

        private void BuildUi(long initialLinkInstanceId)
        {
            Text = "Piping Tools — ساخت خودکار فمیلی‌های ساپورت در Revit از روی تگ‌های ATTA داخل IFC";
            Size = new Size(1080, 700);
            MinimumSize = new Size(980, 580);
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
                using (var p = new Pen(VfrBrandingBar.AccentGreen, 3))
                    e.Graphics.DrawLine(p, 0, header.Height - 2, header.Width, header.Height - 2);
            };
            header.Controls.Add(new Label
            {
                Text = "ساخت خودکار ساپورت‌های پارامتریک در Revit از روی تگ‌های ATTA (خروجی IFC از PDMS)",
                ForeColor = System.Drawing.Color.White,
                Font = new Font("Segoe UI", 11.2F, FontStyle.Bold),
                AutoSize = true,
                Location = new System.Drawing.Point(16, 8)
            });
            header.Controls.Add(new Label
            {
                Text = "خواندن تگ‌های ATTA از فایل IFC لینک‌شده (با مختصات دقیق UTM و تراز اعمالی) و جایگذاری خودکار فمیلی‌های ۱۱٩ تیپ استاندارد VFR",
                ForeColor = System.Drawing.Color.FromArgb(167, 243, 208),
                Font = new Font("Segoe UI", 8.4F),
                AutoSize = true,
                Location = new System.Drawing.Point(17, 36)
            });

            // ================= TOP CONTROLS CARD =================
            var topCard = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Top,
                Height = 142,
                BackColor = System.Drawing.Color.White,
                Padding = new Padding(14, 10, 14, 6)
            };
            topCard.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, topCard.Height - 1, topCard.Width, topCard.Height - 1);
            };

            var lblSrc = new Label
            {
                Text = "منبع لینک IFC:",
                AutoSize = true,
                Location = new System.Drawing.Point(14, 15),
                Font = new Font("Segoe UI", 8.6F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _cmbSourceLink = new ComboBox
            {
                Location = new System.Drawing.Point(110, 12),
                Width = 390,
                DropDownWidth = 520,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            foreach (var src in _hostInfo.AvailableSources)
                _cmbSourceLink.Items.Add(src);

            int selIdx = 0;
            if (initialLinkInstanceId != 0)
            {
                for (int i = 0; i < _cmbSourceLink.Items.Count; i++)
                {
                    if (_cmbSourceLink.Items[i] is RevitLinkSourceEntry entry && entry.LinkInstanceIdValue == initialLinkInstanceId)
                    {
                        selIdx = i;
                        break;
                    }
                }
            }
            if (_cmbSourceLink.Items.Count > 0)
                _cmbSourceLink.SelectedIndex = selIdx;

            var lblDefH = new Label
            {
                Text = "ارتفاع پیش‌فرض H (mm):",
                AutoSize = true,
                Location = new System.Drawing.Point(512, 15),
                Font = new Font("Segoe UI", 8.4F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _numDefaultH = new NumericUpDown
            {
                Location = new System.Drawing.Point(654, 12),
                Width = 78,
                Minimum = 100,
                Maximum = 6000,
                Increment = 50,
                Value = 500
            };

            var btnScan = new Button
            {
                Text = "↻ اسکن تگ‌های ATTA از IFC",
                Location = new System.Drawing.Point(746, 10),
                Width = 210,
                Height = 30
            };
            VfrBrandingBar.StyleModernButton(btnScan, VfrBrandingBar.AccentBlue, System.Drawing.Color.White, true);
            btnScan.Click += (s, e) => RunScan();

            _chkGroupParallel = new CheckBox
            {
                Text = "تجمیع لوله‌های مجاور (سایز معادل)",
                Checked = true,
                AutoSize = true,
                Location = new System.Drawing.Point(14, 48),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(3, 105, 161)
            };
            _chkGroupParallel.CheckedChanged += (s, e) =>
            {
                if (_numMaxPipeGapCm != null) _numMaxPipeGapCm.Enabled = _chkGroupParallel.Checked;
                ReapplySmartOptimization();
            };

            var lblGap = new Label
            {
                Text = "فاصله≤(cm):",
                AutoSize = true,
                Location = new System.Drawing.Point(224, 49),
                Font = new Font("Segoe UI", 8.0F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(3, 105, 161)
            };
            _numMaxPipeGapCm = new NumericUpDown
            {
                Location = new System.Drawing.Point(296, 46),
                Width = 54,
                Minimum = 1,
                Maximum = 100,
                DecimalPlaces = 0,
                Increment = 5,
                Value = 20
            };
            _numMaxPipeGapCm.ValueChanged += (s, e) => ReapplySmartOptimization();

            _chkAutoPortal = new CheckBox
            {
                Text = "دوپایه (>1.4m)",
                Checked = true,
                AutoSize = true,
                Location = new System.Drawing.Point(358, 48),
                Font = new Font("Segoe UI", 8.0F),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _chkAutoPortal.CheckedChanged += (s, e) => ReapplySmartOptimization();

            _chkAutoHeight = new CheckBox
            {
                Text = "ارتفاع خودکار تا سازه/STEP",
                Checked = true,
                AutoSize = true,
                Location = new System.Drawing.Point(468, 48),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(21, 128, 61)
            };
            _chkAutoHeight.CheckedChanged += (s, e) => ReapplySmartOptimization();

            _chkFallbackFloor = new CheckBox
            {
                Text = "کف جایگزین (m):",
                Checked = false,
                AutoSize = true,
                Location = new System.Drawing.Point(664, 48),
                Font = new Font("Segoe UI", 8.0F),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _chkFallbackFloor.CheckedChanged += (s, e) =>
            {
                _numFallbackFloorM.Enabled = _chkFallbackFloor.Checked;
                ReapplySmartOptimization();
            };

            _numFallbackFloorM = new NumericUpDown
            {
                Location = new System.Drawing.Point(778, 45),
                Width = 90,
                Minimum = -5000M,
                Maximum = 10000M,
                DecimalPlaces = 2,
                Increment = 0.5M,
                Value = 0.00M,
                Enabled = false
            };
            _numFallbackFloorM.ValueChanged += (s, e) => ReapplySmartOptimization();

            var lblSearch = new Label
            {
                Text = "فیلتر لاین / تگ / تیپ:",
                AutoSize = true,
                Location = new System.Drawing.Point(14, 82),
                Font = new Font("Segoe UI", 8.3F, FontStyle.Bold),
                ForeColor = VfrBrandingBar.SlateMid
            };
            _txtSearch = new TextBox
            {
                Location = new System.Drawing.Point(132, 79),
                Width = 260
            };
            _txtSearch.TextChanged += (s, e) => ApplySearchFilter();

            _lblStats = new Label
            {
                AutoSize = true,
                Location = new System.Drawing.Point(14, 112),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = System.Drawing.Color.FromArgb(30, 64, 175),
                Text = "لینک IFC مورد نظر را انتخاب و «اسکن تگ‌های ATTA از IFC» را کلیک کنید (تمام تگ‌های صادرشده از PDMS شناسایی می‌شوند)."
            };

            topCard.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                lblSrc, _cmbSourceLink, lblDefH, _numDefaultH, btnScan,
                _chkGroupParallel, lblGap, _numMaxPipeGapCm, _chkAutoPortal, _chkAutoHeight, _chkFallbackFloor, _numFallbackFloorM,
                lblSearch, _txtSearch, _lblStats
            });

            // ================= DATA GRID =================
            var gridPanel = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 8, 14, 6),
                BackColor = VfrBrandingBar.CanvasLight
            };

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = System.Drawing.Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeight = 30
            };
            _grid.EnableHeadersVisualStyles = false;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = VfrBrandingBar.SlateMid;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = System.Drawing.Color.White;
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);

            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ColBuild", HeaderText = "ساخت", FillWeight = 38 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColTag", HeaderText = "تگ ATTA / شماره ساپورت", FillWeight = 130 });

            var colStd = new DataGridViewComboBoxColumn
            {
                Name = "ColStd",
                HeaderText = "تیپ استاندارد",
                FillWeight = 72,
                FlatStyle = FlatStyle.Flat
            };
            foreach (string code in _allStdCodes) colStd.Items.Add(code);
            _grid.Columns.Add(colStd);

            var colSub = new DataGridViewComboBoxColumn
            {
                Name = "ColSub",
                HeaderText = "زیرتیپ",
                FillWeight = 46,
                FlatStyle = FlatStyle.Flat
            };
            colSub.Items.AddRange("A", "B", "C", "D", "E", "F", "G", "P", "R", "S", "T");
            _grid.Columns.Add(colSub);

            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColNps", HeaderText = "سایز معادل", FillWeight = 52 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColH", HeaderText = "ارتفاع H (mm)", FillWeight = 62 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColSpanA", HeaderText = "دهانه A", FillWeight = 54 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColRot", HeaderText = "چرخش °", FillWeight = 46 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColLine", HeaderText = "شماره خط (Line)", FillWeight = 110, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColPos", HeaderText = "مختصات Revit (m)", FillWeight = 112, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColStatus", HeaderText = "وضعیت هوشمند (سایز معادل / سازه)", FillWeight = 165, ReadOnly = true });
            _grid.DataError += (s, e) => { e.ThrowException = false; };

            gridPanel.Controls.Add(_grid);

            // ================= FOOTER ACTIONS =================
            var footer = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = System.Drawing.Color.White,
                Padding = new Padding(12, 9, 12, 9)
            };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            var btnSelRecognized = new Button { Text = "انتخاب شناسایی‌شده‌ها", Location = new System.Drawing.Point(12, 11), Width = 140, Height = 32 };
            VfrBrandingBar.StyleSecondaryButton(btnSelRecognized);
            btnSelRecognized.Click += (s, e) => SetSelectionMode(true, true);

            var btnSelAll = new Button { Text = "انتخاب همه", Location = new System.Drawing.Point(158, 11), Width = 84, Height = 32 };
            VfrBrandingBar.StyleSecondaryButton(btnSelAll);
            btnSelAll.Click += (s, e) => SetSelectionMode(true, false);

            var btnSelNone = new Button { Text = "عدم انتخاب", Location = new System.Drawing.Point(248, 11), Width = 84, Height = 32 };
            VfrBrandingBar.StyleSecondaryButton(btnSelNone);
            btnSelNone.Click += (s, e) => SetSelectionMode(false, false);

            _btnRangeReport = new Button
            {
                Text = "✓ کنترل رنج استاندارد (0)",
                Location = new System.Drawing.Point(338, 11),
                Width = 176,
                Height = 32
            };
            VfrBrandingBar.StyleSecondaryButton(_btnRangeReport);
            _btnRangeReport.Click += (s, e) => ShowRangeComplianceReportDialog();

            var btnBuild = new Button
            {
                Text = "» ساخت خودکار فمیلی‌های ساپورت در Revit",
                Width = 286,
                Height = 36,
                Font = new Font("Segoe UI", 9.0F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(btnBuild, VfrBrandingBar.AccentGreen, System.Drawing.Color.White, true);
            btnBuild.Click += OnBuildClick;

            var btnClose = new Button
            {
                Text = "بستن",
                Width = 78,
                Height = 36
            };
            VfrBrandingBar.StyleSecondaryButton(btnClose);
            btnClose.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            // Dynamic resize layout (never pushed off-screen regardless of DPI or Form width!)
            Action layoutFooter = () =>
            {
                int w = footer.ClientSize.Width;
                btnClose.Location = new System.Drawing.Point(Math.Max(520, w - btnClose.Width - 12), 10);
                btnBuild.Location = new System.Drawing.Point(Math.Max(520, btnClose.Left - btnBuild.Width - 8), 10);
            };
            footer.Resize += (s, e) => layoutFooter();

            footer.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                btnSelRecognized, btnSelAll, btnSelNone, _btnRangeReport, btnBuild, btnClose
            });
            layoutFooter();

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(gridPanel);
            Controls.Add(topCard);
            Controls.Add(header);
            Controls.Add(footer);
            Controls.Add(sponsorBar);

            Shown += (s, e) => RunScan();
        }

        private SmartAttaOptimizationOptions BuildSmartOptions()
        {
            return new SmartAttaOptimizationOptions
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
        }

        private void RunScan()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                // Scan raw ATTAs + Revit Structural Framing/Floors once, then apply smart optimizer live
                _lastRawScan = RevitIfcAttaSupportEngine.ScanSelectedSourceForIfcAttas(
                    _doc, SelectedLinkInstanceId, (double)_numDefaultH.Value, null);
                ReapplySmartOptimization();
            }
            catch (Exception ex)
            {
                _lblStats.ForeColor = System.Drawing.Color.Crimson;
                _lblStats.Text = "خطا در اسکن IFC: " + ex.Message;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void ReapplySmartOptimization()
        {
            if (_grid == null || _lastRawScan == null) return;

            double defH = _numDefaultH != null ? (double)_numDefaultH.Value : 500.0;
            var freshParsed = new List<ParsedAttaSupportSpec>();
            for (int i = 0; i < _lastRawScan.RawAttas.Count; i++)
                freshParsed.Add(AttaAutoSupportParser.ParseAtta(_repo, _lastRawScan.RawAttas[i], defH, i + 1));

            SmartOptimizationSummary sum;
            _specs = SmartAttaSupportOptimizer.Optimize(_repo, freshParsed, _lastRawScan.StructureSurfaces, BuildSmartOptions(), out sum);
            _lastViolations = sum.RangeViolations;
            BindGrid();

            if (_btnRangeReport != null)
            {
                int vc = _lastViolations.Count;
                _btnRangeReport.Text = vc > 0
                    ? string.Format("⚠ گزارش خروج از رنج ({0})", vc)
                    : "✓ کنترل رنج استاندارد (0)";
                if (vc > 0)
                    VfrBrandingBar.StyleModernButton(_btnRangeReport, System.Drawing.Color.FromArgb(220, 38, 38), System.Drawing.Color.White, true);
                else
                    VfrBrandingBar.StyleSecondaryButton(_btnRangeReport);
            }

            if (_lastRawScan.TotalAttasFound == 0)
            {
                _lblStats.ForeColor = System.Drawing.Color.FromArgb(180, 83, 9);
                _lblStats.Text = "هیچ تگ ATTA در منبع انتخابی یافت نشد — مطمئن شوید هنگام خروجی IFC در PDMS گزینه «شامل تگ‌های ATTA ساپورت» فعال بوده باشد.";
            }
            else
            {
                _lblStats.ForeColor = _lastViolations.Count > 0 ? System.Drawing.Color.FromArgb(185, 28, 28) : System.Drawing.Color.FromArgb(21, 128, 61);
                _lblStats.Text = string.Format(CultureInfo.InvariantCulture,
                    "منبع: {0} | ATTA: {1} → ساپورت: {2} (گروه: {3}) | سازه/STEP: {4} | طول خودکار: {5} | خارج از رنج: {6}",
                    _lastRawScan.SourceLabel, _lastRawScan.TotalAttasFound, _specs.Count,
                    sum.MultiPipeGroupsCreated, _lastRawScan.StructureSurfaces.Count,
                    sum.AutoHeightMatchedToStructureCount + sum.AutoHeightFallbackFloorCount,
                    _lastViolations.Count);
            }
        }

        private void BindGrid()
        {
            _grid.Rows.Clear();
            for (int i = 0; i < _specs.Count; i++)
            {
                var sp = _specs[i];
                var src = sp.SourceAtta ?? new ScannedAttaSupportItem();
                string stdVal = _allStdCodes.Contains(sp.StandardCode) ? sp.StandardCode : "S1";
                string subVal = !string.IsNullOrEmpty(sp.SubType) && "ABCDEFGPRST".IndexOf(sp.SubType[0]) >= 0
                    ? sp.SubType[0].ToString()
                    : "A";
                string posTxt = string.Format(CultureInfo.InvariantCulture,
                    "X={0:0.00}, Y={1:0.00}, Z={2:0.00}",
                    src.PositionMm.X / 1000.0, src.PositionMm.Y / 1000.0, src.PositionMm.Z / 1000.0);
                string spanTxt = sp.SpanAMm > 0 ? sp.SpanAMm.ToString("0", CultureInfo.InvariantCulture) : "Auto";

                int r = _grid.Rows.Add(
                    sp.Selected,
                    sp.SupportTag,
                    stdVal,
                    subVal,
                    sp.NpsSize,
                    sp.HeightHMm.ToString("0", CultureInfo.InvariantCulture),
                    spanTxt,
                    sp.RotationDeg.ToString("0", CultureInfo.InvariantCulture),
                    src.PipeName,
                    posTxt,
                    sp.ParseNote);

                if (sp.HasRangeViolation)
                    _grid.Rows[r].DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(254, 226, 226);
                else if (src.AlreadyHasSupport)
                    _grid.Rows[r].DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(241, 245, 249);
                else if (sp.GroupedPipeCount >= 2)
                    _grid.Rows[r].DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(224, 242, 254);
                else if (sp.IsRecognized)
                    _grid.Rows[r].DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(240, 253, 244);
                else
                    _grid.Rows[r].DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(255, 251, 235);
            }
            ApplySearchFilter();
        }

        private void ApplySearchFilter()
        {
            if (_grid == null) return;
            string q = (_txtSearch?.Text ?? "").Trim();
            for (int i = 0; i < _grid.Rows.Count && i < _specs.Count; i++)
            {
                if (string.IsNullOrEmpty(q))
                {
                    _grid.Rows[i].Visible = true;
                }
                else
                {
                    var sp = _specs[i];
                    string hay = (sp.SupportTag ?? "") + " " + (sp.StandardCode ?? "") + " " + (sp.SourceAtta?.PipeName ?? "") + " " + (sp.ParseNote ?? "");
                    _grid.Rows[i].Visible = hay.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
        }

        private void SetSelectionMode(bool check, bool recognizedNewOnly)
        {
            for (int i = 0; i < _grid.Rows.Count && i < _specs.Count; i++)
            {
                if (!_grid.Rows[i].Visible) continue;
                bool val = check;
                if (recognizedNewOnly)
                    val = _specs[i].IsRecognized && (_specs[i].SourceAtta == null || !_specs[i].SourceAtta.AlreadyHasSupport);
                _grid.Rows[i].Cells[0].Value = val;
            }
        }

        private void OnBuildClick(object sender, EventArgs e)
        {
            _grid.EndEdit();
            var list = new List<ParsedAttaSupportSpec>();
            for (int i = 0; i < _grid.Rows.Count && i < _specs.Count; i++)
            {
                var row = _grid.Rows[i];
                bool sel = row.Cells[0].Value is bool b && b;
                if (!sel) continue;

                var sp = _specs[i];
                sp.Selected = true;
                sp.SupportTag = (row.Cells[1].Value ?? sp.SupportTag).ToString().Trim();
                sp.StandardCode = (row.Cells[2].Value ?? sp.StandardCode).ToString().Trim().ToUpperInvariant();
                sp.SubType = (row.Cells[3].Value ?? "A").ToString().Trim().ToUpperInvariant();
                sp.NpsSize = (row.Cells[4].Value ?? sp.NpsSize).ToString().Trim();
                if (double.TryParse((row.Cells[5].Value ?? "500").ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double h) && h >= 50.0)
                    sp.HeightHMm = h;
                if (double.TryParse((row.Cells[6].Value ?? "0").ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double spA) && spA >= 150.0)
                    sp.SpanAMm = spA;
                if (double.TryParse((row.Cells[7].Value ?? "0").ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double rot))
                    sp.RotationDeg = rot;

                var sz = PipeSizeTable.FromNps(sp.NpsSize);
                if (sz != null)
                {
                    sp.NpsSize = sz.Nps;
                    sp.PipeOdMm = sz.OdMm;
                }
                list.Add(sp);
            }

            if (list.Count == 0)
            {
                MessageBox.Show("لطفاً حداقل یک ردیف ATTA را برای ساخت انتخاب کنید.", "ساخت خودکار ساپورت",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SelectedSpecsToBuild = list;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ShowRangeComplianceReportDialog()
        {
            string reportTxt = SmartAttaSupportOptimizer.FormatRangeComplianceReportText(_lastViolations);
            using (var dlg = new System.Windows.Forms.Form())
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

                var pnl = new System.Windows.Forms.Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(10, 8, 10, 8) };
                var btnCsv = new Button { Text = "ذخیره خروجی اکسل (CSV)", Location = new System.Drawing.Point(12, 8), Width = 175, Height = 30 };
                VfrBrandingBar.StyleModernButton(btnCsv, VfrBrandingBar.AccentGreen, System.Drawing.Color.White, true);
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
                var btnOk = new Button { Text = "بستن", Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new System.Drawing.Point(750, 8), Width = 84, Height = 30 };
                VfrBrandingBar.StyleSecondaryButton(btnOk);
                btnOk.Click += (s, e) => dlg.Close();

                pnl.Controls.AddRange(new System.Windows.Forms.Control[] { btnCsv, btnOk });
                dlg.Controls.Add(txt);
                dlg.Controls.Add(pnl);
                dlg.ShowDialog(this);
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class RevitIfcAttaSupportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = commandData.Application.ActiveUIDocument;
                if (uidoc == null || uidoc.Document == null)
                {
                    TaskDialog.Show("Piping Tools — Auto-Build Supports from IFC ATTA", "لطفاً ابتدا یک پروژه Revit را باز کنید.");
                    return Result.Cancelled;
                }

                return RunInteractiveAutoBuild(uidoc, 0);
            }
            catch (Exception ex)
            {
                string detail = string.IsNullOrWhiteSpace(ex.Message)
                    ? ex.ToString()
                    : (ex.GetType().Name + ": " + ex.Message + "\r\n\r\n" + ex.StackTrace);
                message = detail;
                TaskDialog.Show("Piping Tools — Auto-Build Supports Error", detail);
                return Result.Failed;
            }
        }

        public static Result RunInteractiveAutoBuild(UIDocument uidoc, long initialLinkInstanceId)
        {
            var hostInfo = RevitIfcPipingPlanEngine.ReadHostUtmAndLinksFast(uidoc.Document);
            using (var dlg = new RevitIfcAttaSupportForm(uidoc.Document, hostInfo, initialLinkInstanceId))
            {
                if (dlg.ShowDialog() != DialogResult.OK || dlg.SelectedSpecsToBuild.Count == 0)
                    return Result.Cancelled;

                int created, failed;
                string statusMsg;
                RevitIfcAttaSupportEngine.BatchBuildRevitSupportsFromAttas(
                    uidoc, dlg.SelectedSpecsToBuild, out created, out failed, out statusMsg);

                TaskDialog.Show("Piping Tools — Auto-Build Supports from IFC ATTA", statusMsg);
                return Result.Succeeded;
            }
        }
    }
}
