using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using VfrPipeSupport.Core.Engine;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Shared modern CAD/Fluent UI helpers and Sponsor/Developer Contact Bar
    /// compatible with .NET 3.5 (AVEVA PDMS 12.1 SP4), .NET 4.0 (E3D), .NET 4.8, and .NET 8.0 (Revit).
    /// Avoids 4-byte surrogate-pair Unicode emojis that render as empty boxes in .NET 3.5 GDI+.
    /// </summary>
    public static class VfrBrandingBar
    {
        public static readonly Color SlateDark = Color.FromArgb(15, 23, 42);
        public static readonly Color SlateMid = Color.FromArgb(30, 41, 59);
        public static readonly Color SlateMuted = Color.FromArgb(148, 163, 184);
        public static readonly Color CanvasLight = Color.FromArgb(248, 250, 252);
        public static readonly Color CardBg = Color.White;
        public static readonly Color AccentCyan = Color.FromArgb(14, 165, 233);
        public static readonly Color AccentBlue = Color.FromArgb(2, 132, 199);
        public static readonly Color AccentGreen = Color.FromArgb(21, 128, 61);
        public static readonly Color AccentPurple = Color.FromArgb(109, 40, 217);
        public static readonly Color AccentAmber = Color.FromArgb(180, 83, 9);
        public static readonly Color AccentRed = Color.FromArgb(185, 28, 28);
        public static readonly Color BorderSubtle = Color.FromArgb(226, 232, 240);

        public static void OpenExternalUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                var psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                try { Clipboard.SetText(url); } catch { }
            }
        }

        public static void StyleModernButton(Button btn, Color backColor, Color foreColor, bool bold)
        {
            if (btn == null) return;
            btn.BackColor = backColor;
            btn.ForeColor = foreColor;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(backColor, 0.12f);
            btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(backColor, 0.10f);
            btn.Cursor = Cursors.Hand;
            if (bold)
                btn.Font = new Font("Segoe UI", btn.Font != null ? btn.Font.Size : 8.5F, FontStyle.Bold);
        }

        public static void StyleSecondaryButton(Button btn)
        {
            if (btn == null) return;
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(30, 41, 59);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            btn.Cursor = Cursors.Hand;
        }

        /// <summary>
        /// Creates a sleek dark bottom sponsorship & developer contact bar with clickable Email and LinkedIn links.
        /// </summary>
        public static Panel CreateSponsorFooterBar()
        {
            var bar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 32,
                BackColor = SlateDark,
                Padding = new Padding(12, 0, 12, 0)
            };

            bar.Paint += (s, e) =>
            {
                using (var p = new Pen(AccentCyan, 2))
                    e.Graphics.DrawLine(p, 0, 0, bar.Width, 0);
            };

            var leftFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 7, 0, 0)
            };

            var lblDot = new Label
            {
                Text = "■",
                AutoSize = true,
                ForeColor = AccentCyan,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Margin = new Padding(0, 0, 4, 0)
            };

            var lblSponsor = new Label
            {
                Text = LineClassColorManager.SponsorTextFa + "  |  " + LineClassColorManager.SponsorTextEn,
                AutoSize = true,
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                Margin = new Padding(0, 0, 8, 0)
            };

            leftFlow.Controls.Add(lblDot);
            leftFlow.Controls.Add(lblSponsor);

            var rightFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 7, 0, 0)
            };

            var lnkEmail = new LinkLabel
            {
                Text = "Email: " + LineClassColorManager.DeveloperEmail,
                AutoSize = true,
                LinkColor = Color.FromArgb(125, 211, 252),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(125, 211, 252),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = new Font("Segoe UI", 8.2F, FontStyle.Regular),
                Margin = new Padding(0, 0, 10, 0)
            };
            lnkEmail.LinkClicked += (s, e) =>
                OpenExternalUrl("mailto:" + LineClassColorManager.DeveloperEmail + "?subject=PipingTools%20Feedback");

            var lblSep = new Label
            {
                Text = "|",
                AutoSize = true,
                ForeColor = Color.FromArgb(100, 116, 139),
                Font = new Font("Segoe UI", 8.2F),
                Margin = new Padding(0, 0, 10, 0)
            };

            var lnkLinkedIn = new LinkLabel
            {
                Text = "LinkedIn: eshaq-sadeghi",
                AutoSize = true,
                LinkColor = Color.FromArgb(56, 189, 248),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(56, 189, 248),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 0)
            };
            lnkLinkedIn.LinkClicked += (s, e) => OpenExternalUrl(LineClassColorManager.DeveloperLinkedIn);

            rightFlow.Controls.Add(lnkEmail);
            rightFlow.Controls.Add(lblSep);
            rightFlow.Controls.Add(lnkLinkedIn);

            bar.Controls.Add(leftFlow);
            bar.Controls.Add(rightFlow);
            return bar;
        }

        /// <summary>
        /// Opens a sleek modal About / Sponsorship / Developer Contact card (used by compact toolbars like Revit QuickBar).
        /// </summary>
        public static void ShowAboutSponsorDialog(IWin32Window owner)
        {
            using (var dlg = new Form())
            {
                dlg.Text = "Piping Tools Suite — About & Sponsorship";
                dlg.Size = new Size(540, 310);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = CanvasLight;
                dlg.Font = new Font("Segoe UI", 9F);

                var hdr = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = SlateDark, Padding = new Padding(16, 10, 16, 8) };
                hdr.Paint += (s, e) =>
                {
                    using (var p = new Pen(AccentCyan, 3))
                        e.Graphics.DrawLine(p, 0, hdr.Height - 2, hdr.Width, hdr.Height - 2);
                };
                hdr.Controls.Add(new Label
                {
                    Text = "Piping Tools Engineering Suite",
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                    AutoSize = true,
                    Location = new Point(16, 10)
                });
                hdr.Controls.Add(new Label
                {
                    Text = "AVEVA PDMS 12.1 SP4  •  AVEVA E3D  •  Autodesk Revit 2024–2027",
                    ForeColor = Color.FromArgb(148, 163, 184),
                    Font = new Font("Segoe UI", 8.5F),
                    AutoSize = true,
                    Location = new Point(17, 36)
                });

                var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 12), BackColor = Color.White };

                var sponsorCard = new Panel
                {
                    Location = new Point(18, 14),
                    Size = new Size(486, 62),
                    BackColor = Color.FromArgb(240, 249, 255),
                    BorderStyle = BorderStyle.FixedSingle
                };
                sponsorCard.Controls.Add(new Label
                {
                    Text = LineClassColorManager.SponsorTextFa,
                    ForeColor = Color.FromArgb(3, 105, 161),
                    Font = new Font("Tahoma", 10F, FontStyle.Bold),
                    AutoSize = true,
                    Location = new Point(14, 10)
                });
                sponsorCard.Controls.Add(new Label
                {
                    Text = LineClassColorManager.SponsorTextEn,
                    ForeColor = Color.FromArgb(51, 65, 85),
                    Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
                    AutoSize = true,
                    Location = new Point(14, 34)
                });

                var lblDev = new Label
                {
                    Text = "Developer & Engineering Support (Eshaq Sadeghi):",
                    ForeColor = Color.FromArgb(30, 41, 59),
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                    AutoSize = true,
                    Location = new Point(18, 92)
                };

                var lnkEmail = new LinkLabel
                {
                    Text = "Email: " + LineClassColorManager.DeveloperEmail,
                    AutoSize = true,
                    Location = new Point(22, 118),
                    LinkColor = AccentBlue,
                    Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
                };
                lnkEmail.LinkClicked += (s, e) => OpenExternalUrl("mailto:" + LineClassColorManager.DeveloperEmail);

                var lnkLi = new LinkLabel
                {
                    Text = "LinkedIn: " + LineClassColorManager.DeveloperLinkedIn,
                    AutoSize = true,
                    Location = new Point(22, 144),
                    LinkColor = Color.FromArgb(10, 102, 194),
                    Font = new Font("Segoe UI", 9.2F, FontStyle.Bold)
                };
                lnkLi.LinkClicked += (s, e) => OpenExternalUrl(LineClassColorManager.DeveloperLinkedIn);

                var btnClose = new Button { Text = "Close", Location = new Point(414, 174), Width = 90, Height = 30 };
                StyleModernButton(btnClose, SlateMid, Color.White, true);
                btnClose.Click += (s, e) => dlg.Close();

                body.Controls.Add(sponsorCard);
                body.Controls.Add(lblDev);
                body.Controls.Add(lnkEmail);
                body.Controls.Add(lnkLi);
                body.Controls.Add(btnClose);

                dlg.Controls.Add(body);
                dlg.Controls.Add(hdr);
                dlg.ShowDialog(owner);
            }
        }
    }

    /// <summary>
    /// Modern Interactive Line Class (Pipe Spec / PSPEC) Color Configurator &amp; PDMS/Revit Navisworks RVM/NWD Exporter.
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
        private Label _lblSummaryBadge;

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
                var missing = new List<string>();
                foreach (var kv in initialClassCounts)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    _classPipeCounts[kv.Key] = kv.Value;
                    if (!_colorMap.ContainsKey(kv.Key))
                        missing.Add(kv.Key);
                }
                if (missing.Count > 0)
                {
                    LineClassColorManager.AssignDistinctColorsForClasses(missing, _colorMap);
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
                ? "Piping Tools — رنگ‌بندی کلاس خطوط و خروجی رنگی Navisworks (RVM / NWD)"
                : "Piping Tools — رنگ‌بندی کلاس خطوط (Line Class / Pipe Spec Colors)";
            Size = new Size(isAveva ? 860 : 790, isAveva ? 660 : 590);
            MinimumSize = new Size(740, 520);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9F);
            BackColor = VfrBrandingBar.CanvasLight;

            // ================= MODERN EXECUTIVE HEADER =================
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

            var lblTitle = new Label
            {
                Text = "رنگ‌بندی هوشمند لوله‌ها بر اساس کلاس خط (Line Class / Pipe Spec)",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10)
            };
            var lblSub = new Label
            {
                Text = isAveva
                    ? "اسکن خودکار PSPEC از PDMS/E3D، اعمال AutoColour در نمای 3D و خروجی مستقیم رنگی RVM / NWD برای Navisworks"
                    : "روی ستون رنگ هر کلاس خط کلیک کنید تا رنگ اختصاصی آن برای خروجی Navisworks (NWC/NWD)، IFC و DWG ذخیره شود",
                ForeColor = VfrBrandingBar.SlateMuted,
                Font = new Font("Segoe UI", 8.4F),
                AutoSize = true,
                Location = new Point(17, 36)
            };
            _lblSummaryBadge = new Label
            {
                Text = isAveva ? "PDMS / E3D" : "REVIT NWC/NWD",
                ForeColor = Color.FromArgb(186, 230, 253),
                BackColor = Color.FromArgb(30, 58, 138),
                Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
                AutoSize = false,
                Size = new Size(118, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 134, 18)
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);
            header.Controls.Add(_lblSummaryBadge);

            // ================= PDMS SCOPE & SCAN TOOLBAR =================
            Panel topBar = null;
            if (isAveva)
            {
                topBar = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 46,
                    BackColor = Color.FromArgb(239, 246, 255),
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
                    Location = new Point(12, 13),
                    ForeColor = VfrBrandingBar.SlateMid,
                    Font = new Font("Segoe UI", 8.6F, FontStyle.Bold)
                };
                _cmbScope = new ComboBox
                {
                    Location = new Point(142, 10),
                    Width = 285,
                    DropDownWidth = 460,
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Font = new Font("Segoe UI", 8.8F)
                };
                _cmbScope.Items.Add(new PdmsScopeItem { Kind = "ALL", PdmsExpr = "", DisplayText = "(All Piping Sites in MDB)" });
                string ceLbl;
                string ceExpr = _avevaHost.GetActiveCeScopeExpression(out ceLbl);
                if (!string.IsNullOrEmpty(ceExpr))
                {
                    _cmbScope.Items.Add(new PdmsScopeItem { Kind = "CE", PdmsExpr = ceExpr, DisplayText = "[CE] " + ceLbl });
                }
                foreach (var scItem in _avevaHost.GetAvailableSitesAndZones())
                {
                    _cmbScope.Items.Add(scItem);
                }
                _cmbScope.SelectedIndex = 0;
                _cmbScope.SelectedIndexChanged += (s, e) => ScanFromAvevaHost();

                var btnScan = new Button
                {
                    Text = "↻ اسکن کلاس خطوط",
                    Location = new Point(435, 8),
                    Width = 158,
                    Height = 29
                };
                VfrBrandingBar.StyleModernButton(btnScan, VfrBrandingBar.AccentBlue, Color.White, true);
                btnScan.Click += (s, e) => ScanFromAvevaHost();

                var btnAutoDistinct = new Button
                {
                    Text = "● رنگ‌های متمایز خودکار",
                    Location = new Point(600, 8),
                    Width = 166,
                    Height = 29
                };
                VfrBrandingBar.StyleModernButton(btnAutoDistinct, VfrBrandingBar.AccentPurple, Color.White, true);
                btnAutoDistinct.Click += OnAssignDistinctColorsClick;

                topBar.Controls.Add(lblScope);
                topBar.Controls.Add(_cmbScope);
                topBar.Controls.Add(btnScan);
                topBar.Controls.Add(btnAutoDistinct);
            }

            // ================= CUSTOM CLASS BAR =================
            var addBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = Color.White,
                Padding = new Padding(14, 7, 14, 7)
            };
            addBar.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, addBar.Height - 1, addBar.Width, addBar.Height - 1);
            };

            var lblAdd = new Label
            {
                Text = "افزودن کلاس خط جدید:",
                AutoSize = true,
                Location = new Point(14, 12),
                ForeColor = Color.FromArgb(51, 65, 85),
                Font = new Font("Segoe UI", 8.8F, FontStyle.Bold)
            };
            _txtNewClass = new TextBox
            {
                Location = new Point(150, 9),
                Width = 148,
                Font = new Font("Consolas", 9.5F, FontStyle.Bold)
            };
            var btnAddClass = new Button
            {
                Text = "+ افزودن و انتخاب رنگ",
                Location = new Point(306, 7),
                Width = 152,
                Height = 27
            };
            VfrBrandingBar.StyleSecondaryButton(btnAddClass);
            btnAddClass.Click += OnAddCustomClassClick;

            var btnResetDefaults = new Button
            {
                Text = "بازنشانی به پالت متمایز",
                Location = new Point(466, 7),
                Width = 156,
                Height = 27
            };
            VfrBrandingBar.StyleSecondaryButton(btnResetDefaults);
            btnResetDefaults.Click += OnAssignDistinctColorsClick;

            addBar.Controls.Add(lblAdd);
            addBar.Controls.Add(_txtNewClass);
            addBar.Controls.Add(btnAddClass);
            addBar.Controls.Add(btnResetDefaults);

            // ================= MODERN DATA GRID =================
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
                GridColor = Color.FromArgb(226, 232, 240),
                EnableHeadersVisualStyles = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            _grid.RowTemplate.Height = 32;
            _grid.ColumnHeadersHeight = 34;
            _grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = VfrBrandingBar.SlateMid,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Padding = new Padding(6, 0, 6, 0)
            };
            _grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                Font = new Font("Segoe UI", 9F),
                ForeColor = VfrBrandingBar.SlateDark,
                SelectionBackColor = Color.FromArgb(224, 242, 254),
                SelectionForeColor = VfrBrandingBar.SlateDark,
                Padding = new Padding(6, 0, 6, 0)
            };
            _grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(248, 250, 252)
            };

            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColClass", HeaderText = "کلاس خط (Line Class / Spec)", FillWeight = 28, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ColCount",
                HeaderText = "تعداد لاین",
                FillWeight = 12,
                ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ColHex", HeaderText = "کد رنگ (Hex / RGB)", FillWeight = 22, ReadOnly = true });
            if (isAveva)
            {
                _grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = "ColPdms",
                    HeaderText = "رنگ PDMS / RVM",
                    FillWeight = 17,
                    ReadOnly = true
                });
            }
            _grid.Columns.Add(new DataGridViewButtonColumn
            {
                Name = "ColPick",
                HeaderText = "تغییر رنگ (کلیک کنید)",
                FillWeight = 21,
                FlatStyle = FlatStyle.Flat
            });
            _grid.CellClick += OnGridCellClick;
            _grid.CellFormatting += OnGridCellFormatting;

            gridWrap.Controls.Add(_grid);

            // ================= ACTION FOOTER =================
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 82,
                BackColor = Color.White,
                Padding = new Padding(14, 6, 14, 8)
            };
            footer.Paint += (s, e) =>
            {
                using (var p = new Pen(VfrBrandingBar.BorderSubtle, 1))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            _lblStatus = new Label
            {
                Text = "روی ستون رنگ هر کلاس خط کلیک کنید تا رنگ اختصاصی آن تغییر و ذخیره شود.",
                AutoSize = true,
                Location = new Point(14, 8),
                ForeColor = Color.FromArgb(71, 85, 105),
                Font = new Font("Segoe UI", 8.5F)
            };

            if (isAveva)
            {
                var btnApply3D = new Button
                {
                    Text = "■ اعمال رنگ در 3D PDMS",
                    Location = new Point(14, 34),
                    Width = 186,
                    Height = 36
                };
                VfrBrandingBar.StyleModernButton(btnApply3D, VfrBrandingBar.AccentBlue, Color.White, true);
                btnApply3D.Click += OnApplyAveva3DClick;

                var btnExportNwd = new Button
                {
                    Text = "» خروجی رنگی RVM / NWD",
                    Location = new Point(208, 34),
                    Width = 204,
                    Height = 36
                };
                VfrBrandingBar.StyleModernButton(btnExportNwd, VfrBrandingBar.AccentGreen, Color.White, true);
                btnExportNwd.Click += OnExportAvevaRvmNwdClick;

                var btnExportIfc = new Button
                {
                    Text = "» خروجی IFC لوله‌ها",
                    Location = new Point(420, 34),
                    Width = 176,
                    Height = 36
                };
                VfrBrandingBar.StyleModernButton(btnExportIfc, Color.FromArgb(14, 116, 144), Color.White, true);
                btnExportIfc.Click += OnOpenIfcExporterClick;

                var btnSaveClose = new Button
                {
                    Text = "ذخیره و بستن",
                    Location = new Point(footer.Width - 134, 34),
                    Width = 120,
                    Height = 36,
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right
                };
                VfrBrandingBar.StyleModernButton(btnSaveClose, VfrBrandingBar.SlateMid, Color.White, true);
                btnSaveClose.Click += (s, e) =>
                {
                    LineClassColorManager.SaveColors(_colorMap);
                    DialogResult = DialogResult.OK;
                    Close();
                };

                footer.Controls.Add(btnApply3D);
                footer.Controls.Add(btnExportNwd);
                footer.Controls.Add(btnExportIfc);
                footer.Controls.Add(btnSaveClose);
            }
            else
            {
                var btnOk = new Button
                {
                    Text = "ذخیره جدول رنگ کلاس خطوط",
                    Location = new Point(footer.Width - 332, 34),
                    Width = 210,
                    Height = 36,
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right
                };
                VfrBrandingBar.StyleModernButton(btnOk, VfrBrandingBar.AccentGreen, Color.White, true);
                btnOk.Click += (s, e) =>
                {
                    LineClassColorManager.SaveColors(_colorMap);
                    DialogResult = DialogResult.OK;
                    Close();
                };

                var btnCancel = new Button
                {
                    Text = "انصراف",
                    Location = new Point(footer.Width - 112, 34),
                    Width = 98,
                    Height = 36,
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right
                };
                VfrBrandingBar.StyleSecondaryButton(btnCancel);
                btnCancel.Click += (s, e) =>
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                };

                footer.Controls.Add(btnOk);
                footer.Controls.Add(btnCancel);
            }

            footer.Controls.Add(_lblStatus);

            // ================= SPONSOR & CONTACT FOOTER BAR =================
            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            // WinForms Dock order: outer edges added LAST, Fill added FIRST
            Controls.Add(gridWrap);
            Controls.Add(addBar);
            if (topBar != null) Controls.Add(topBar);
            Controls.Add(footer);
            Controls.Add(sponsorBar);
            Controls.Add(header);
        }

        private string GetSelectedScopeExpression()
        {
            if (_cmbScope == null || _cmbScope.SelectedIndex <= 0)
                return "";
            var item = _cmbScope.SelectedItem as PdmsScopeItem;
            if (item != null)
                return item.PdmsExpr ?? "";
            return _cmbScope.SelectedItem.ToString();
        }

        private void ScanFromAvevaHost()
        {
            if (_avevaHost == null) return;
            string scope = GetSelectedScopeExpression();
            string msg;
            Cursor = Cursors.WaitCursor;
            try
            {
                _scannedAvevaPipes = _avevaHost.ScanPipingLineClasses(scope, out msg) ?? new List<ScannedPipeLineClassItem>();
                _classPipeCounts.Clear();
                var discoveredClasses = new List<string>();
                foreach (var p in _scannedAvevaPipes)
                {
                    string cls = string.IsNullOrEmpty(p.LineClass) ? "UNCLASSIFIED" : p.LineClass;
                    int cur;
                    _classPipeCounts.TryGetValue(cls, out cur);
                    _classPipeCounts[cls] = cur + 1;
                    if (!discoveredClasses.Contains(cls))
                        discoveredClasses.Add(cls);
                }

                // Detect legacy duplicate #2563EB blue saved from earlier version and upgrade smoothly to distinct colors
                int legacyBlueCount = 0;
                int unmappedCount = 0;
                foreach (string cls in discoveredClasses)
                {
                    LineClassRgb existing;
                    if (!_colorMap.TryGetValue(cls, out existing))
                    {
                        unmappedCount++;
                    }
                    else if (existing.R == 37 && existing.G == 99 && existing.B == 235)
                    {
                        legacyBlueCount++;
                    }
                }

                if (discoveredClasses.Count > 1 && (unmappedCount == discoveredClasses.Count || legacyBlueCount >= 3))
                {
                    LineClassColorManager.AssignDistinctColorsForClasses(discoveredClasses, _colorMap);
                    LineClassColorManager.SaveColors(_colorMap);
                }
                else if (unmappedCount > 0)
                {
                    var missing = new List<string>();
                    foreach (string cls in discoveredClasses)
                        if (!_colorMap.ContainsKey(cls)) missing.Add(cls);
                    LineClassColorManager.AssignDistinctColorsForClasses(missing, _colorMap);
                }

                PopulateGrid();
                _lblStatus.Text = msg;
                if (_lblSummaryBadge != null)
                    _lblSummaryBadge.Text = string.Format("{0} Classes", discoveredClasses.Count);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void PopulateGrid()
        {
            _grid.Rows.Clear();
            bool isAveva = (_avevaHost != null);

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
                string rgbText = string.Format("{0} ({1},{2},{3})", rgb.ToHex(), rgb.R, rgb.G, rgb.B);

                int idx;
                if (isAveva)
                {
                    PdmsStandardColour pdmsCol = LineClassColorManager.MapRgbToPdmsReviewColour(rgb);
                    string pdmsLabel = string.Format("Col {0} ({1})", pdmsCol.Number, pdmsCol.Name);
                    idx = _grid.Rows.Add(cls, cnt > 0 ? cnt.ToString() : "-", rgbText, pdmsLabel, "انتخاب رنگ...");
                }
                else
                {
                    idx = _grid.Rows.Add(cls, cnt > 0 ? cnt.ToString() : "-", rgbText, "انتخاب رنگ...");
                }
                _grid.Rows[idx].Tag = cls;
            }
        }

        private void OnGridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count) return;
            string cls = _grid.Rows[e.RowIndex].Tag as string;
            if (string.IsNullOrEmpty(cls)) return;

            int pickColIdx = _grid.Columns.Count - 1;
            if (e.ColumnIndex == 2 || e.ColumnIndex == pickColIdx)
            {
                LineClassRgb c = LineClassColorManager.ResolveColor(cls, _colorMap);
                Color bg = Color.FromArgb(c.R, c.G, c.B);
                double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                e.CellStyle.BackColor = bg;
                e.CellStyle.ForeColor = lum > 150 ? Color.FromArgb(15, 23, 42) : Color.White;
                e.CellStyle.SelectionBackColor = bg;
                e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
                e.CellStyle.Font = new Font("Segoe UI", 8.8F, FontStyle.Bold);
            }
        }

        private void OnGridCellClick(object sender, DataGridViewCellEventArgs e)
        {
            int pickColIdx = _grid.Columns.Count - 1;
            if (e.RowIndex < 0 || (e.ColumnIndex != 2 && e.ColumnIndex != pickColIdx)) return;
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
                    _grid.Rows[e.RowIndex].Cells[2].Value = string.Format("{0} ({1},{2},{3})", next.ToHex(), next.R, next.G, next.B);
                    if (_avevaHost != null && _grid.Columns.Count >= 5)
                    {
                        PdmsStandardColour pdmsCol = LineClassColorManager.MapRgbToPdmsReviewColour(next);
                        _grid.Rows[e.RowIndex].Cells[3].Value = string.Format("Col {0} ({1})", pdmsCol.Number, pdmsCol.Name);
                    }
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

        private void OnAssignDistinctColorsClick(object sender, EventArgs e)
        {
            var keys = new List<string>();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                string cls = row.Tag as string;
                if (!string.IsNullOrEmpty(cls) && !keys.Contains(cls))
                    keys.Add(cls);
            }
            foreach (string k in _colorMap.Keys)
                if (!keys.Contains(k)) keys.Add(k);

            LineClassColorManager.AssignDistinctColorsForClasses(keys, _colorMap);

            LineClassColorManager.SaveColors(_colorMap);
            PopulateGrid();
            _lblStatus.Text = "رنگ‌های متمایز و سازگار با جدول Review PDMS به تمامی کلاس‌های خط تخصیص داده شد.";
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

        private PdmsIfcExportForm _ifcForm;

        private void OnOpenIfcExporterClick(object sender, EventArgs e)
        {
            if (_avevaHost == null) return;
            LineClassColorManager.SaveColors(_colorMap);
            if (_ifcForm != null && !_ifcForm.IsDisposed)
            {
                _ifcForm.BringToFront();
                _ifcForm.Activate();
                return;
            }
            _ifcForm = new PdmsIfcExportForm(_avevaHost, _colorMap);
            _ifcForm.FormClosed += (s, args) => { _ifcForm = null; };
            _ifcForm.Show(this);
        }

        private void OnExportAvevaRvmNwdClick(object sender, EventArgs e)
        {
            if (_avevaHost == null) return;
            LineClassColorManager.SaveColors(_colorMap);
            if (_scannedAvevaPipes.Count == 0) ScanFromAvevaHost();

            string scope = GetSelectedScopeExpression();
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
