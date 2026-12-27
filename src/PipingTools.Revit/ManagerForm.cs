using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PipingIso.Core;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    public partial class ManagerForm : Form
    {
        readonly RevitBridge _rb;
        ProjectSettings _st = new ProjectSettings();
        List<FamilyRow> _fam = new List<FamilyRow>();
        ExtractResult _res = new ExtractResult();
        List<IsoDrawing> _sheets = new List<IsoDrawing>();
        readonly string[] _symbolNames;

        TabControl _tabs;
        DataGridView _gf, _gl;
        ListView _lv;
        PreviewControl _prev;
        ComboBox _cLine, _cPage;
        TextBox _tLineParam, _tProject, _tOut;
        TextBox _txtLineSearch;
        Label _lblLinesQuickStats;
        readonly Dictionary<string, TextBox> _tInfo = new Dictionary<string, TextBox>();
        ComboBox _cSheet, _cNorth, _cElbow;
        NumericUpDown _nMin, _nText, _nSym;
        CheckBox _kWeld, _kWeldNo, _kField, _kEl, _kLine, _kCut;
        Label _status;
        bool _loading;
        bool _fillingFam;
        static readonly System.ComponentModel.BindingList<string> KindItems = new System.ComponentModel.BindingList<string>(SkeyCatalog.Kinds.ToList());
        static readonly string[] WeldTypeItems = { "Shop", "Field", "Auto" };

        public ManagerForm(RevitBridge rb)
        {
            _rb = rb;
            _symbolNames = new[] { "" }.Concat(SymbolDb.Default().Symbols.Keys).ToArray();
            Text = "Piping ISO Manager — Industrial Isometric & MTO Suite";
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            BackColor = Color.FromArgb(238, 243, 250);
            Width = 1380; Height = 865;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            BuildUi();
            Shown += (s, e) => LoadAll();
        }

        internal static void AttachGlassPanelPaint(Control ctrl, Color topGrad, Color botGrad, Color borderCol, Color accentBottomLine)
        {
            ctrl.Paint += (s, e) =>
            {
                var r = ctrl.ClientRectangle;
                if (r.Width <= 1 || r.Height <= 1) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                try
                {
                    using (var br = new LinearGradientBrush(r, topGrad, botGrad, LinearGradientMode.Vertical))
                    {
                        e.Graphics.FillRectangle(br, r);
                    }
                }
                catch
                {
                    e.Graphics.Clear(topGrad);
                }
                // Inner top glass specular highlight
                using (var hiPen = new Pen(Color.FromArgb(175, 255, 255, 255), 1f))
                {
                    e.Graphics.DrawLine(hiPen, 1, 1, r.Width - 2, 1);
                }
                // Subtle outer glass frame
                using (var bPen = new Pen(borderCol, 1f))
                {
                    e.Graphics.DrawRectangle(bPen, 0, 0, r.Width - 1, r.Height - 1);
                }
                if (accentBottomLine.A > 0)
                {
                    using (var accPen = new Pen(accentBottomLine, 1.5f))
                    {
                        e.Graphics.DrawLine(accPen, 0, r.Height - 1, r.Width, r.Height - 1);
                    }
                }
            };
            ctrl.Resize += (s, e) => ctrl.Invalidate();
        }

        static Button Btn(string text, EventHandler h)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                Padding = new Padding(10, 3, 10, 3),
                Margin = new Padding(3, 3, 3, 3),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(248, 251, 255),
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Segoe UI Semibold", 8.8F, FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(186, 206, 228);
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(224, 242, 254);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(186, 230, 253);
            b.Click += h;
            return b;
        }

        static FlowLayoutPanel Toolbar()
        {
            var flp = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(6, 5, 6, 5),
                WrapContents = false,
                BackColor = Color.FromArgb(243, 248, 254)
            };
            AttachGlassPanelPaint(
                flp,
                Color.FromArgb(250, 253, 255),
                Color.FromArgb(232, 241, 251),
                Color.FromArgb(203, 218, 236),
                Color.FromArgb(125, 211, 252));
            return flp;
        }

        static DataGridView NewGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = true,
                EditMode = DataGridViewEditMode.EditOnEnter,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                BackgroundColor = Color.FromArgb(246, 249, 253),
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(216, 226, 238),
                EnableHeadersVisualStyles = false,
                RowTemplate = { Height = 30 }
            };
            g.ColumnHeadersHeight = 36;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(241, 245, 249),
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 0, 0)
            };
            g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(241, 246, 252)
            };
            g.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(252, 254, 255),
                ForeColor = Color.FromArgb(15, 23, 42),
                SelectionBackColor = Color.FromArgb(214, 236, 255),
                SelectionForeColor = Color.FromArgb(7, 89, 133),
                Padding = new Padding(5, 0, 5, 0)
            };

            // CAD Glassmorphic Header & Soft Row Selection Painting
            g.CellPainting += (s, e) =>
            {
                if (e.RowIndex == -1 && e.ColumnIndex >= 0 && e.CellBounds.Width > 1 && e.CellBounds.Height > 1)
                {
                    e.Handled = true;
                    try
                    {
                        using (var br = new LinearGradientBrush(
                            e.CellBounds,
                            Color.FromArgb(22, 34, 56),
                            Color.FromArgb(12, 20, 36),
                            LinearGradientMode.Vertical))
                        {
                            e.Graphics.FillRectangle(br, e.CellBounds);
                        }
                    }
                    catch
                    {
                        e.Graphics.FillRectangle(Brushes.DarkSlateGray, e.CellBounds);
                    }
                    // Top inner glass highlight
                    using (var topPen = new Pen(Color.FromArgb(55, 255, 255, 255), 1f))
                    {
                        e.Graphics.DrawLine(topPen, e.CellBounds.Left, e.CellBounds.Top, e.CellBounds.Right, e.CellBounds.Top);
                    }
                    // Bottom CAD cyan glow accent
                    using (var botPen = new Pen(Color.FromArgb(180, 56, 189, 248), 2f))
                    {
                        e.Graphics.DrawLine(botPen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
                    }
                    // Subtle right separator
                    using (var sepPen = new Pen(Color.FromArgb(45, 148, 163, 184), 1f))
                    {
                        e.Graphics.DrawLine(sepPen, e.CellBounds.Right - 1, e.CellBounds.Top + 6, e.CellBounds.Right - 1, e.CellBounds.Bottom - 6);
                    }
                    e.PaintContent(e.ClipBounds);
                }
            };
            return g;
        }

        static DataGridViewTextBoxColumn Txt(string name, string header, int w, bool ro = false) =>
            new DataGridViewTextBoxColumn { Name = name, HeaderText = header, Width = w, ReadOnly = ro };

        void BuildUi()
        {
            // Top CAD Glassmorphism Banner
            var topHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 52,
                Padding = new Padding(14, 6, 14, 6),
                BackColor = Color.FromArgb(15, 23, 42)
            };
            AttachGlassPanelPaint(
                topHeader,
                Color.FromArgb(19, 31, 53),
                Color.FromArgb(11, 18, 33),
                Color.FromArgb(30, 58, 138),
                Color.FromArgb(14, 165, 233));

            var lblBannerTitle = new Label
            {
                Text = "PIPING ISOMETRIC, MTO & 3D STRESS / CFD CAD SUITE",
                ForeColor = Color.FromArgb(56, 189, 248),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 7)
            };
            var lblBannerSub = new Label
            {
                Text = "Isometric Sheet Generator • SKEY & End-Type Catalog • Line Spec & Gasket Configurator • CAESAR II Stress & ANSYS 3D CFD",
                ForeColor = Color.FromArgb(186, 206, 228),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.3F, FontStyle.Regular),
                AutoSize = true,
                Location = new Point(15, 28)
            };
            topHeader.Controls.Add(lblBannerTitle);
            topHeader.Controls.Add(lblBannerSub);

            _tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
            var bottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10, 7, 10, 7),
                BackColor = Color.FromArgb(236, 243, 251)
            };
            AttachGlassPanelPaint(
                bottom,
                Color.FromArgb(248, 251, 255),
                Color.FromArgb(226, 236, 248),
                Color.FromArgb(191, 211, 233),
                Color.FromArgb(56, 189, 248));

            _status = new Label
            {
                AutoSize = true,
                Padding = new Padding(10, 8, 0, 0),
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(30, 58, 138),
                Font = new Font("Segoe UI Semibold", 8.8F, FontStyle.Bold)
            };
            Controls.Add(_tabs);
            Controls.Add(topHeader);
            Controls.Add(bottom);

            var btnClose = Btn("Close", (s, e) => Close());
            var btnGenIso = Btn("Generate ISO...", (s, e) => Generate(true));
            btnGenIso.BackColor = Color.FromArgb(2, 132, 199);
            btnGenIso.ForeColor = Color.White;
            btnGenIso.FlatAppearance.BorderColor = Color.FromArgb(3, 105, 161);

            var btnStress = Btn("Piping Stress (CAESAR/ANSYS)...", (s, e) => OpenPipingStress());
            btnStress.BackColor = Color.FromArgb(237, 233, 254);
            btnStress.ForeColor = Color.FromArgb(91, 33, 182);
            btnStress.FlatAppearance.BorderColor = Color.FromArgb(196, 181, 253);

            var btnHyd = Btn("Fluid Hydraulics & 3D CFD...", (s, e) => OpenHydraulics());
            btnHyd.BackColor = Color.FromArgb(224, 242, 254);
            btnHyd.ForeColor = Color.FromArgb(3, 105, 161);
            btnHyd.FlatAppearance.BorderColor = Color.FromArgb(125, 211, 252);

            bottom.Controls.Add(btnClose);
            bottom.Controls.Add(btnGenIso);
            bottom.Controls.Add(Btn("Revit sheets...", (s, e) => CreateRevitSheets()));
            bottom.Controls.Add(Btn("Export PCF...", (s, e) => Generate(false)));
            bottom.Controls.Add(Btn("Export 3D (NWC/IFC/STEP)...", (s, e) => OpenLineExporter()));
            bottom.Controls.Add(btnHyd);
            bottom.Controls.Add(btnStress);
            bottom.Controls.Add(Btn("Save to model", (s, e) => SaveToModel()));
            bottom.Controls.Add(Btn("Donate ♥", (s, e) => SelectDonateTab()));
            bottom.Controls.Add(_status);

            BuildFamiliesTab();
            BuildLinesTab();
            BuildPreviewTab();
            BuildIssuesTab();
            BuildSettingsTab();
            BuildTitleTab();
            BuildSkeyTab();
            BuildDonateTab();
            _tabs.SelectedIndexChanged += (s, e) =>
            {
                if (_tabs.SelectedTab != null && _tabs.SelectedTab.Text == "Preview" && !_loading) BuildPreview();
            };
        }

        void BuildFamiliesTab()
        {
            var page = new TabPage("Families");
            _gf = NewGrid();
            _gf.Columns.Add(Txt("Category", "Category", 95, true));
            _gf.Columns.Add(Txt("Family", "Family", 170, true));
            _gf.Columns.Add(Txt("Type", "Type", 140, true));
            _gf.Columns.Add(new DataGridViewComboBoxColumn { Name = "Kind", HeaderText = "Kind", Width = 110, DataSource = KindItems, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FlatStyle = FlatStyle.Standard });
            _gf.Columns.Add(new DataGridViewComboBoxColumn { Name = "Role", HeaderText = "Role", Width = 65, DataSource = RoleItems, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FlatStyle = FlatStyle.Standard });
            _gf.Columns.Add(Txt("Count", "Count", 50, true));

            // ستون SKEY به صورت Dropdown ComboBox همراه با تمام کدهای استاندارد کاتالوگ
            var defaultSkeys = new[] { "" }.Concat(SkeyCatalog.Default().Select(x => x.Code)).Distinct().OrderBy(x => x).ToArray();
            _gf.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Skey", HeaderText = "SKEY (Dropdown)", Width = 105,
                DataSource = defaultSkeys,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                FlatStyle = FlatStyle.Standard
            });

            _gf.Columns.Add(Txt("Meaning", "SKEY meaning", 200, true));
            _gf.Columns.Add(new DataGridViewComboBoxColumn { Name = "Symbol", HeaderText = "Symbol", Width = 100, DataSource = _symbolNames, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FlatStyle = FlatStyle.Standard });
            _gf.Columns.Add(Txt("ItemCode", "Item code", 110));
            _gf.Columns.Add(Txt("Description", "Description ({ND} {ANGLE})", 240));
            _gf.Columns.Add(Txt("Material", "Material", 70));
            _gf.Columns.Add(Txt("SchClass", "Sch/Class", 75));
            _gf.Columns.Add(new DataGridViewComboBoxColumn { Name = "EndType", HeaderText = "End", Width = 60, DataSource = new[] { "", "BW", "SW", "FL", "SC", "CP", "PL" }, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FlatStyle = FlatStyle.Standard });
            _gf.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Ignore", HeaderText = "Ignore", Width = 50 });
            _gf.DataError += (s, e) => { e.ThrowException = false; };
            _gf.CellClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && _gf.Columns[e.ColumnIndex] is DataGridViewComboBoxColumn)
                {
                    _gf.CurrentCell = _gf.Rows[e.RowIndex].Cells[e.ColumnIndex];
                    _gf.BeginEdit(true);
                    if (_gf.EditingControl is ComboBox cb) cb.DroppedDown = true;
                }
            };
            _gf.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_gf.IsCurrentCellDirty && _gf.CurrentCell is DataGridViewComboBoxCell) _gf.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _gf.CellValueChanged += (s, e) =>
            {
                if (_fillingFam || _loading || e.RowIndex < 0 || e.ColumnIndex < 0) return;
                string col = _gf.Columns[e.ColumnIndex].Name;
                var row = _gf.Rows[e.RowIndex];
                if (col == "Kind") KindChanged(row);
                else if (col == "EndType") EndTypeChanged(row);
                else if (col == "Skey")
                {
                    string skVal = S(row, "Skey");
                    row.Cells["Meaning"].Value = SkeyMeaning(skVal);
                    if (skVal.Length >= 4)
                    {
                        string end2 = skVal.Substring(skVal.Length - 2).ToUpperInvariant();
                        if (new[] { "BW", "SW", "FL", "SC", "CP", "PL" }.Contains(end2))
                        {
                            _fillingFam = true;
                            row.Cells["EndType"].Value = end2;
                            _fillingFam = false;
                        }
                    }
                    UpdateSymbolPreview();
                }
                else if (col == "Symbol") UpdateSymbolPreview();
            };

            _gf.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && _gf.Columns[e.ColumnIndex].Name == "Description")
                    OpenAsmeAssistant();
            };

            var bar = Toolbar();
            var btnAsme = Btn("ASME Description Assistant...", (s, e) => OpenAsmeAssistant());
            btnAsme.BackColor = Color.FromArgb(2, 132, 199);
            btnAsme.ForeColor = Color.White;
            btnAsme.FlatStyle = FlatStyle.Flat;
            bar.Controls.Add(btnAsme);

            var btnSpec = Btn("Line Tag & Spec Configurator (BW/SW/Gasket)...", (s, e) => OpenLineSpecConfigurator());
            btnSpec.BackColor = Color.FromArgb(16, 185, 129);
            btnSpec.ForeColor = Color.White;
            btnSpec.FlatStyle = FlatStyle.Flat;
            bar.Controls.Add(btnSpec);

            bar.Controls.Add(Btn("Auto-fill ALL ASME Specs", (s, e) => AutoFillAllAsmeSpecs()));
            bar.Controls.Add(Btn("Auto-fill empty", (s, e) =>
            {
                FamiliesToSettings();
                foreach (var r in _fam) FamilyGuess.Fill(r.Entry, r.PartType);
                FillFamilies();
            }));
            bar.Controls.Add(Btn("Select in Revit", (s, e) =>
            {
                var ids = _gf.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag as FamilyRow)
                             .Where(r => r != null).SelectMany(r => r.Ids);
                SelectInRevit(ids);
            }));
            bar.Controls.Add(Btn("Import profile...", (s, e) => ImportProfile()));
            bar.Controls.Add(Btn("Export profile...", (s, e) => ExportProfile()));
            bar.Controls.Add(Btn("Write to family types", (s, e) => WriteToFamilyTypes()));
            bar.Controls.Add(Btn("Read from family types", (s, e) => ReadFromFamilyTypes()));
            bar.Controls.Add(new Label { AutoSize = true, Padding = new Padding(10, 8, 0, 0),
                Text = "Click any SKEY or End cell to open dropdown. Graphical Symbol Preview is shown below." });

            // پنل پیش‌نمایش گرافیکی زنده نماد SKEY و نوع انتهای آن (BW / SW / SC / FL) در پایین تب Families
            var symPanel = new Panel { Dock = DockStyle.Bottom, Height = 195, Padding = new Padding(4) };
            var symHdr = new Label
            {
                Dock = DockStyle.Top, Height = 22,
                Text = "LIVE SKEY & END-TYPE GRAPHICAL PREVIEW (BW = Weld Dot, SW = Socket Box, SC = Threaded Lines, FL = Flanged):",
                Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(14, 116, 144)
            };
            _symPrev = new PreviewControl { Dock = DockStyle.Fill };
            symPanel.Controls.Add(_symPrev);
            symPanel.Controls.Add(symHdr);

            _gf.SelectionChanged += (s, e) => UpdateSymbolPreview();
            page.Controls.Add(_gf);
            page.Controls.Add(symPanel);
            page.Controls.Add(bar);
            _tabs.TabPages.Add(page);
        }

        void EndTypeChanged(DataGridViewRow row)
        {
            string end = S(row, "EndType");
            string sk = S(row, "Skey");
            if (string.IsNullOrEmpty(end) || sk.Length < 4 || sk.StartsWith("FL", StringComparison.OrdinalIgnoreCase) || sk.StartsWith("SP", StringComparison.OrdinalIgnoreCase))
            {
                UpdateSymbolPreview();
                return;
            }
            string newSk = sk.Substring(0, sk.Length - 2) + end;
            EnsureSkeyInDropdown(newSk);
            _fillingFam = true;
            try
            {
                row.Cells["Skey"].Value = newSk;
                row.Cells["Meaning"].Value = SkeyMeaning(newSk);
            }
            finally { _fillingFam = false; }
            UpdateSymbolPreview();
        }

        void EnsureSkeyInDropdown(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return;
            var skCol = _gf?.Columns["Skey"] as DataGridViewComboBoxColumn;
            if (skCol == null) return;
            var list = (skCol.DataSource as IEnumerable<string>)?.ToList() ?? new List<string>();
            if (!list.Contains(code))
            {
                list.Add(code);
                skCol.DataSource = list.OrderBy(x => x).ToArray();
            }
        }

        void BuildLinesTab()
        {
            var page = new TabPage("Lines") { BackColor = Color.FromArgb(241, 246, 252) };
            _gl = NewGrid();
            _gl.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Include", HeaderText = "Include", Width = 60 });
            _gl.Columns.Add(Txt("Line", "Piping Isometric Line Number", 200, true));
            _gl.Columns.Add(Txt("Items", "Items", 58, true));
            _gl.Columns.Add(Txt("Sheets", "Sheets (0=auto)", 95));
            var headers = new Dictionary<string, string>
            {
                ["Service"] = "Service", ["PipeSpec"] = "Pipe spec", ["Pressure"] = "Max pressure", ["Temperature"] = "Max temperature",
                ["PidNo"] = "P&ID", ["InsulationSpec"] = "Insulation spec", ["InsulationThk"] = "Insulation thk",
                ["FromNozzle"] = "From nozzle / equip", ["ToNozzle"] = "To nozzle / equip", ["WeldType"] = "Weld type (Shop/Field/Auto)"
            };
            foreach (var f in LineInfo.Fields)
            {
                if (f == "WeldType")
                {
                    _gl.Columns.Add(new DataGridViewComboBoxColumn
                    {
                        Name = f, HeaderText = headers[f], Width = 145,
                        DataSource = WeldTypeItems,
                        DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                        FlatStyle = FlatStyle.Standard
                    });
                }
                else
                {
                    _gl.Columns.Add(Txt(f, headers[f], 125));
                }
            }
            _gl.DataError += (s, e) => { e.ThrowException = false; };
            _gl.CellClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && _gl.Columns[e.ColumnIndex] is DataGridViewComboBoxColumn)
                {
                    _gl.CurrentCell = _gl.Rows[e.RowIndex].Cells[e.ColumnIndex];
                    _gl.BeginEdit(true);
                    if (_gl.EditingControl is ComboBox cb) cb.DroppedDown = true;
                }
            };
            _gl.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_gl.IsCurrentCellDirty && _gl.CurrentCell is DataGridViewComboBoxCell)
                    _gl.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };

            var bar = Toolbar();
            bar.Controls.Add(Btn("Refresh from model", (s, e) => RefreshModel(false)));
            bar.Controls.Add(Btn("Overwrite from Revit parameters", (s, e) => RefreshModel(true)));
            bar.Controls.Add(Btn("Select line in Revit", (s, e) =>
            {
                var ids = new List<long>();
                foreach (DataGridViewRow r in _gl.SelectedRows)
                {
                    var pl = r.Tag as PipeLine;
                    if (pl != null && _res.Members.TryGetValue(pl.Reference, out var m)) ids.AddRange(m);
                }
                SelectInRevit(ids);
            }));
            bar.Controls.Add(Btn("Include all", (s, e) => SetInclude(true)));
            bar.Controls.Add(Btn("Include none", (s, e) => SetInclude(false)));
            bar.Controls.Add(Btn("Write line data to elements", (s, e) => WriteLineData()));
            bar.Controls.Add(Btn("Assign line no. to selection...", (s, e) => AssignLineToSelection()));

            var btnLineSpec = Btn("Line Tag & Spec Configurator (BW/SW/Gasket)...", (s, e) => OpenLineSpecConfigurator());
            btnLineSpec.BackColor = Color.FromArgb(16, 185, 129);
            btnLineSpec.ForeColor = Color.White;
            btnLineSpec.FlatStyle = FlatStyle.Flat;
            bar.Controls.Add(btnLineSpec);

            // CAD Glassmorphic Quick Filter & Line Summary Sub-Banner
            var filterGlassBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                Padding = new Padding(8, 5, 8, 5),
                WrapContents = false,
                BackColor = Color.FromArgb(232, 242, 254)
            };
            AttachGlassPanelPaint(
                filterGlassBar,
                Color.FromArgb(241, 248, 255),
                Color.FromArgb(221, 236, 252),
                Color.FromArgb(186, 214, 242),
                Color.FromArgb(56, 189, 248));

            var lblFilter = new Label
            {
                Text = "🔍 فیلتر سریع لیست خطوط ایزومتریک (Filter by Line / Service / Spec):",
                AutoSize = true,
                Padding = new Padding(4, 5, 4, 0),
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(3, 105, 161),
                Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            };
            _txtLineSearch = new TextBox
            {
                Width = 240,
                BackColor = Color.FromArgb(252, 254, 255),
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Segoe UI", 9F)
            };
            _txtLineSearch.TextChanged += (s, e) => ApplyLineListSearchFilter();

            _lblLinesQuickStats = new Label
            {
                Text = "Piping Isometric Lines Ready",
                AutoSize = true,
                Padding = new Padding(14, 5, 4, 0),
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(30, 58, 138),
                Font = new Font("Consolas", 8.8F, FontStyle.Bold)
            };

            filterGlassBar.Controls.Add(lblFilter);
            filterGlassBar.Controls.Add(_txtLineSearch);
            filterGlassBar.Controls.Add(_lblLinesQuickStats);

            page.Controls.Add(_gl);
            page.Controls.Add(filterGlassBar);
            page.Controls.Add(bar);
            _tabs.TabPages.Add(page);
        }

        void ApplyLineListSearchFilter()
        {
            if (_gl == null) return;
            string q = (_txtLineSearch?.Text ?? "").Trim().ToLowerInvariant();
            int visCount = 0;
            foreach (DataGridViewRow row in _gl.Rows)
            {
                if (string.IsNullOrEmpty(q))
                {
                    row.Visible = true;
                    visCount++;
                    continue;
                }
                string ln = S(row, "Line").ToLowerInvariant();
                string svc = S(row, "Service").ToLowerInvariant();
                string spc = S(row, "PipeSpec").ToLowerInvariant();
                bool match = ln.Contains(q) || svc.Contains(q) || spc.Contains(q);
                row.Visible = match;
                if (match) visCount++;
            }
            if (_lblLinesQuickStats != null && _res?.Lines != null)
            {
                int totalItems = _res.Lines.Sum(x => x.Items.Count);
                _lblLinesQuickStats.Text = $"Showing {visCount} / {_res.Lines.Count} Isometric Lines   •   Total 3D Elements: {totalItems}";
            }
        }

        void BuildPreviewTab()
        {
            var page = new TabPage("Preview");
            _prev = new PreviewControl { Dock = DockStyle.Fill };
            var bar = Toolbar();
            _cLine = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
            _cPage = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
            _cLine.SelectedIndexChanged += (s, e) => { if (!_loading) BuildPreview(); };
            _cPage.SelectedIndexChanged += (s, e) =>
            {
                int i = _cPage.SelectedIndex;
                if (i >= 0 && i < _sheets.Count) _prev.SetDrawing(_sheets[i]);
            };
            bar.Controls.Add(new Label { Text = "Line", AutoSize = true, Padding = new Padding(0, 8, 4, 0) });
            bar.Controls.Add(_cLine);
            bar.Controls.Add(new Label { Text = "Sheet", AutoSize = true, Padding = new Padding(10, 8, 4, 0) });
            bar.Controls.Add(_cPage);
            bar.Controls.Add(Btn("Refresh", (s, e) => BuildPreview()));
            page.Controls.Add(_prev);
            page.Controls.Add(bar);
            _tabs.TabPages.Add(page);
        }

        void BuildIssuesTab()
        {
            var page = new TabPage("Validation");
            _lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = true };
            _lv.Columns.Add("Severity", 90);
            _lv.Columns.Add("Message", 900);
            var bar = Toolbar();
            bar.Controls.Add(Btn("Select in Revit", (s, e) =>
            {
                var ids = new List<long>();
                foreach (ListViewItem it in _lv.SelectedItems)
                {
                    var issue = it.Tag as ValidationIssue;
                    if (issue != null) ids.AddRange(issue.Ids);
                }
                SelectInRevit(ids);
            }));
            bar.Controls.Add(Btn("Re-check", (s, e) => RefreshModel(false)));
            page.Controls.Add(_lv);
            page.Controls.Add(bar);
            _tabs.TabPages.Add(page);
        }

        void BuildSettingsTab()
        {
            var page = new TabPage("Settings") { BackColor = Color.FromArgb(241, 246, 252) };
            var tl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                AutoScroll = true,
                Padding = new Padding(18, 14, 18, 14),
                BackColor = Color.FromArgb(244, 249, 254)
            };
            AttachGlassPanelPaint(
                tl,
                Color.FromArgb(250, 253, 255),
                Color.FromArgb(232, 242, 252),
                Color.FromArgb(196, 214, 235),
                Color.FromArgb(56, 189, 248));
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            void Row(string label, Control c)
            {
                tl.RowCount++;
                tl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                tl.Controls.Add(new Label
                {
                    Text = label,
                    AutoSize = true,
                    BackColor = Color.Transparent,
                    ForeColor = Color.FromArgb(30, 41, 59),
                    Font = new Font("Segoe UI Semibold", 8.8F, FontStyle.Regular),
                    Padding = new Padding(0, 6, 0, 0)
                }, 0, tl.RowCount - 1);
                tl.Controls.Add(c, 1, tl.RowCount - 1);
            }

            _tLineParam = new TextBox { Width = 300 };
            Row("Revit parameter: Line number", _tLineParam);
            foreach (var f in LineInfo.Fields)
            {
                var t = new TextBox { Width = 300 };
                _tInfo[f] = t;
                Row("Revit parameter: " + f, t);
            }
            _tProject = new TextBox { Width = 300 };
            Row("Project name (empty = Revit title)", _tProject);

            _cSheet = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
            _cSheet.Items.AddRange(new object[] { "A4", "A3", "A2" });
            Row("Sheet size", _cSheet);
            _cNorth = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
            _cNorth.Items.AddRange(new object[] { "0", "90", "180", "270" });
            Row("North rotation", _cNorth);
            _nMin = new NumericUpDown { Minimum = 0, Maximum = 40, Width = 80 };
            Row("Multi-sheet: min mm per metre (0 = off)", _nMin);
            _nText = new NumericUpDown { Minimum = 1.5M, Maximum = 5M, DecimalPlaces = 1, Increment = 0.1M, Width = 80 };
            Row("Text height (mm)", _nText);
            _nSym = new NumericUpDown { Minimum = 0.5M, Maximum = 3M, DecimalPlaces = 1, Increment = 0.1M, Width = 80 };
            Row("Symbol scale", _nSym);
            _cElbow = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
            _cElbow.Items.AddRange(new object[] { "", "miter", "arc" });
            Row("Elbow style (empty = symbols.json)", _cElbow);
            _cDim = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
            _cDim.Items.AddRange(new object[] { "segments", "run", "both" });
            Row("Dimensions (segments = pipe up to valves/fittings)", _cDim);

            _kWeld = new CheckBox { Text = "Weld dots", AutoSize = true };
            _kWeldNo = new CheckBox { Text = "Weld numbers", AutoSize = true };
            _kField = new CheckBox { Text = "Field welds next to valves", AutoSize = true };
            _kEl = new CheckBox { Text = "Elevation labels (EL)", AutoSize = true };
            _kLine = new CheckBox { Text = "Line label on pipe", AutoSize = true };
            _kCut = new CheckBox { Text = "Cut piece list", AutoSize = true };
            Row("Drawing", _kWeld); Row("", _kWeldNo); Row("", _kField); Row("", _kEl); Row("", _kLine); Row("", _kCut);
            _kDimSup = new CheckBox { Text = "Dimension supports (split pipe dimensions at supports)", AutoSize = true };
            Row("", _kDimSup);
            _nSupR = new NumericUpDown { Minimum = 50, Maximum = 3000, Increment = 50, Width = 80 };
            Row("Support search radius (mm)", _nSupR);

            _tOut = new TextBox { Width = 380 };
            var outPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            outPanel.Controls.Add(_tOut);
            outPanel.Controls.Add(Btn("Browse...", (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog())
                    if (dlg.ShowDialog(this) == DialogResult.OK) _tOut.Text = dlg.SelectedPath;
            }));
            Row("Output folder", outPanel);
            _kFlange = new CheckBox { Text = "Auto-add flanges at both ends of flanged valves (SKEY ending FL)", AutoSize = true };
            Row("Flanges", _kFlange);
            _cFlangeRating = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
            foreach (var rt in FlangeTool.Ratings) _cFlangeRating.Items.Add(rt.Display);
            Row("Flange standard & rating (ASME / EN DN)", _cFlangeRating);
            _cFlangeFam = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
            Row("Flange family for auto-flanges (a 2-end flange, not a tee/elbow)", _cFlangeFam);
            _kFlangeSwap = new CheckBox { Text = "Reverse flange orientation (use the other end of the flange family facing the valve)", AutoSize = true };
            Row("Flange orientation", _kFlangeSwap);
            _cBom = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
            _cBom.Items.AddRange(new object[] { "spec", "plant" });
            Row("Material table style (spec = Fabrication / Erection)", _cBom);
            _nSheets = new NumericUpDown { Minimum = 0, Maximum = 30, Width = 80 };
            Row("Default sheets per line (0 = auto)", _nSheets);
            Row("Shared parameters", Btn("Create shared parameters...", (s, e) => SetupParameters()));

            page.Controls.Add(tl);
            _tabs.TabPages.Add(page);
        }

        void LoadAll()
        {
            _loading = true;
            UseWaitCursor = true;
            try
            {
                _st = _rb.LoadSettings();
                SettingsToControls();
                _fam = _rb.ReadFamilies(_st);
                FillFamilies();
                RefreshModel(false);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
            finally { UseWaitCursor = false; _loading = false; }
        }

        void RefreshModel(bool overwriteInfo)
        {
            bool prev = _loading;
            _loading = true;
            UseWaitCursor = true;
            try
            {
                FamiliesToSettings(); LinesToSettings(); ControlsToSettings();
                _res = _rb.Extract(_st, overwriteInfo);
                FillLines(); FillIssues(); FillLineCombo();
                _status.Text = $"{_res.Lines.Count} lines, {_res.Lines.Sum(l => l.Items.Count)} components, {_res.Issues.Count} notes";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
            finally { UseWaitCursor = false; _loading = prev; }
        }

        static string S(DataGridViewRow r, string col)
        {
            object v = r.Cells[col].Value;
            return v == null ? "" : v.ToString().Trim();
        }

        void KindChanged(DataGridViewRow row)
        {
            string kind = S(row, "Kind"), sk = S(row, "Skey");
            _fillingFam = true;
            try
            {
                string end = S(row, "EndType");
                if (string.IsNullOrEmpty(end)) end = "BW";

                if (kind == "Flange")
                {
                    EnsureSkeyInDropdown("FLWN");
                    if (!sk.StartsWith("FL", StringComparison.OrdinalIgnoreCase)) row.Cells["Skey"].Value = "FLWN";
                    row.Cells["EndType"].Value = "FL";
                }
                else if (kind == "Cap")
                {
                    if (end != "BW" && end != "SW" && end != "SC") end = "BW";
                    string cSk = "CA" + end;
                    EnsureSkeyInDropdown(cSk);
                    row.Cells["Skey"].Value = cSk;
                    row.Cells["EndType"].Value = end;
                    row.Cells["Symbol"].Value = "CAP";
                }
                else if (kind == "Elbow")
                {
                    if (end != "BW" && end != "SW" && end != "SC") end = "BW";
                    string eSk = "EL" + end;
                    EnsureSkeyInDropdown(eSk);
                    row.Cells["Skey"].Value = eSk;
                    row.Cells["EndType"].Value = end;
                }
                else if (kind == "Tee")
                {
                    if (end != "BW" && end != "SW" && end != "SC") end = "BW";
                    string tSk = "TE" + end;
                    EnsureSkeyInDropdown(tSk);
                    row.Cells["Skey"].Value = tSk;
                    row.Cells["EndType"].Value = end;
                }
                else if (kind == "Transition")
                {
                    if (end != "BW" && end != "SW" && end != "SC") end = "BW";
                    string rSk = "RC" + end;
                    EnsureSkeyInDropdown(rSk);
                    row.Cells["Skey"].Value = rSk;
                    row.Cells["EndType"].Value = end;
                }
                else
                {
                    string prefix = SkeyCatalog.PrefixForKind(kind);
                    if (prefix == null && kind == "Valve") prefix = SkeyCatalog.ValvePrefixFromName(S(row, "Family") + " " + S(row, "Type"));
                    if (prefix != null)
                    {
                        if (end != "BW" && end != "SW" && end != "FL" && end != "SC") end = "FL";
                        string vSk = prefix + end;
                        EnsureSkeyInDropdown(vSk);
                        row.Cells["Skey"].Value = vSk;
                        row.Cells["EndType"].Value = end;
                    }
                }
                row.Cells["Meaning"].Value = SkeyMeaning(S(row, "Skey"));
            }
            finally { _fillingFam = false; }
            UpdateSymbolPreview();
        }

        void FillFamilies()
        {
            _fillingFam = true;
            try { FillFamiliesCore(); } finally { _fillingFam = false; }
        }

        void RefreshSkeyColumnItems()
        {
            var skCol = _gf?.Columns["Skey"] as DataGridViewComboBoxColumn;
            if (skCol == null) return;
            var allCodes = new List<string> { "" };
            foreach (var s in SkeyCatalog.Default())
                if (!string.IsNullOrWhiteSpace(s.Code) && !allCodes.Contains(s.Code)) allCodes.Add(s.Code);
            foreach (var s in _st.Skeys ?? new List<SkeyInfo>())
                if (!string.IsNullOrWhiteSpace(s.Code) && !allCodes.Contains(s.Code)) allCodes.Add(s.Code);
            foreach (var r in _fam)
                if (!string.IsNullOrWhiteSpace(r.Entry?.Skey) && !allCodes.Contains(r.Entry.Skey)) allCodes.Add(r.Entry.Skey);
            skCol.DataSource = allCodes.OrderBy(x => x).ToArray();
        }

        void FillFamiliesCore()
        {
            foreach (var fr in _fam)
            {
                string k = fr.Entry.Kind;
                if (!string.IsNullOrWhiteSpace(k) && !KindItems.Contains(k)) KindItems.Add(k);
            }
            RefreshSkeyColumnItems();
            _gf.Rows.Clear();
            foreach (var r in _fam.OrderBy(x => x.Entry.Category).ThenBy(x => x.Entry.Family).ThenBy(x => x.Entry.Type))
            {
                var en = r.Entry;
                int i = _gf.Rows.Add();
                var row = _gf.Rows[i];
                row.Tag = r;
                row.Cells["Category"].Value = en.Category;
                row.Cells["Family"].Value = en.Family;
                row.Cells["Type"].Value = en.Type;
                row.Cells["Kind"].Value = en.Kind ?? "";
                row.Cells["Role"].Value = RoleItems.Contains(en.Role ?? "") ? (en.Role ?? "") : "";
                row.Cells["Count"].Value = r.Count;
                EnsureSkeyInDropdown(en.Skey);
                row.Cells["Skey"].Value = en.Skey ?? "";
                row.Cells["Meaning"].Value = SkeyMeaning(en.Skey);
                row.Cells["Symbol"].Value = _symbolNames.Contains(en.Symbol ?? "") ? (en.Symbol ?? "") : "";
                row.Cells["ItemCode"].Value = en.ItemCode ?? "";
                row.Cells["Description"].Value = en.Description ?? "";
                row.Cells["Material"].Value = en.Material ?? "";
                row.Cells["SchClass"].Value = en.SchClass ?? "";
                var end = en.EndType ?? "";
                row.Cells["EndType"].Value = new[] { "", "BW", "SW", "FL", "SC", "CP", "PL" }.Contains(end) ? end : "";
                row.Cells["Ignore"].Value = en.Ignore;
                if (en.Category != "Pipe" && string.IsNullOrWhiteSpace(en.Description))
                    row.Cells["Description"].Style.BackColor = Color.LightYellow;
            }
        }

        void FamiliesToSettings()
        {
            try { _gf?.EndEdit(); } catch { }
            foreach (DataGridViewRow r in _gf.Rows)
            {
                var fr = r.Tag as FamilyRow;
                if (fr == null) continue;
                var en = fr.Entry;
                en.Kind = S(r, "Kind");
                en.Role = S(r, "Role");
                en.Skey = S(r, "Skey"); en.Symbol = S(r, "Symbol"); en.ItemCode = S(r, "ItemCode");
                en.Description = S(r, "Description"); en.Material = S(r, "Material"); en.SchClass = S(r, "SchClass");
                en.EndType = S(r, "EndType");
                en.Ignore = r.Cells["Ignore"].Value is bool b && b;
            }
        }

        void FillLines()
        {
            _gl.Rows.Clear();
            foreach (var pl in _res.Lines)
            {
                int i = _gl.Rows.Add();
                var row = _gl.Rows[i];
                row.Tag = pl;
                var info = pl.Info ?? new LineInfo { Name = pl.Reference };
                row.Cells["Include"].Value = info.Include;
                row.Cells["Line"].Value = pl.Reference;
                row.Cells["Line"].Style.Font = new Font("Consolas", 9.2F, FontStyle.Bold);
                row.Cells["Line"].Style.ForeColor = Color.FromArgb(3, 105, 161);
                row.Cells["Items"].Value = pl.Items.Count;
                row.Cells["Sheets"].Value = info.Sheets;
                foreach (var f in LineInfo.Fields)
                {
                    string val = info.Get(f) ?? "";
                    if (f == "WeldType" && !WeldTypeItems.Contains(val)) val = "Shop";
                    row.Cells[f].Value = val;
                }
            }
            ApplyLineListSearchFilter();
        }

        void LinesToSettings()
        {
            try { _gl?.EndEdit(); } catch { }
            foreach (DataGridViewRow r in _gl.Rows)
            {
                var pl = r.Tag as PipeLine;
                if (pl == null || pl.Info == null) continue;
                pl.Info.Include = r.Cells["Include"].Value is bool b && b;
                int sh; int.TryParse(S(r, "Sheets"), out sh); pl.Info.Sheets = Math.Max(0, sh);
                foreach (var f in LineInfo.Fields) pl.Info.Set(f, S(r, f));
            }
        }

        void SetInclude(bool v)
        {
            foreach (DataGridViewRow r in _gl.Rows) r.Cells["Include"].Value = v;
        }

        void FillIssues()
        {
            _lv.Items.Clear();
            foreach (var issue in _res.Issues)
            {
                var it = new ListViewItem(issue.Severity ?? "") { Tag = issue };
                it.SubItems.Add(issue.Message ?? "");
                _lv.Items.Add(it);
            }
        }

        void FillLineCombo()
        {
            string keep = _cLine.SelectedItem as string;
            _cLine.Items.Clear();
            foreach (var pl in _res.Lines) _cLine.Items.Add(pl.Reference);
            if (keep != null && _cLine.Items.Contains(keep)) _cLine.SelectedItem = keep;
            else if (_cLine.Items.Count > 0) _cLine.SelectedIndex = 0;
        }

        void BuildPreview()
        {
            FamiliesToSettings(); LinesToSettings(); ControlsToSettings();
            string name = _cLine.SelectedItem as string;
            var line = _res.Lines.FirstOrDefault(l => l.Reference == name);
            if (line == null) { _sheets = new List<IsoDrawing>(); _prev.SetDrawing(null); return; }
            try
            {
                _sheets = IsoLayout.BuildSheets(_st.Prepare(line), _st.ToIsoOptions(_rb.DocTitle));
                _cPage.Items.Clear();
                for (int i = 0; i < _sheets.Count; i++) _cPage.Items.Add($"{i + 1} / {_sheets.Count}");
                if (_cPage.Items.Count > 0) _cPage.SelectedIndex = 0;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Piping ISO"); }
        }

        static decimal Clamp(double v, decimal lo, decimal hi)
        {
            decimal d = (decimal)v;
            return d < lo ? lo : d > hi ? hi : d;
        }

        void FillFlangeFamilies(string select)
        {
            _cFlangeFam.Items.Clear();
            _cFlangeFam.Items.Add("(auto - first 2-end flange family found)");
            try { foreach (var k in _rb.FlangeFamilyKeys()) _cFlangeFam.Items.Add(k); } catch { }
            int idx = string.IsNullOrEmpty(select) ? -1 : _cFlangeFam.Items.IndexOf(select);
            _cFlangeFam.SelectedIndex = idx >= 0 ? idx : 0;
        }

        void SettingsToControls()
        {
            _tLineParam.Text = _st.LineNumberParam ?? "";
            foreach (var f in LineInfo.Fields)
                _tInfo[f].Text = _st.InfoParams != null && _st.InfoParams.TryGetValue(f, out var v) ? v : "";
            _tProject.Text = _st.Project ?? "";
            _tOut.Text = _st.OutputDir ?? "";
            _cSheet.SelectedItem = _st.Sheet ?? "A3";
            if (_cSheet.SelectedIndex < 0) _cSheet.SelectedIndex = 1;
            _cNorth.SelectedItem = _st.North.ToString();
            if (_cNorth.SelectedIndex < 0) _cNorth.SelectedIndex = 0;
            _cElbow.SelectedItem = _st.ElbowStyle ?? "";
            if (_cElbow.SelectedIndex < 0) _cElbow.SelectedIndex = 0;
            _cDim.SelectedItem = _st.DimMode ?? "segments";
            if (_cDim.SelectedIndex < 0) _cDim.SelectedIndex = 0;
            FillTitleTab(); FillSkeyTab();
            _kFlange.Checked = _st.AutoFlanges;
            string normRate = FlangeTool.Normalize(_st.FlangeRating);
            int rIdx = Array.FindIndex(FlangeTool.Ratings, x => x.Code == normRate);
            _cFlangeRating.SelectedIndex = rIdx >= 0 ? rIdx : 0;
            FillFlangeFamilies(_st.FlangeFamilyKey);
            _kFlangeSwap.Checked = _st.FlangeSwapEnds;
            _cBom.SelectedItem = _st.BomStyle ?? "spec"; if (_cBom.SelectedIndex < 0) _cBom.SelectedIndex = 0;
            _nMin.Value = Clamp(_st.MinPerM, 0, 40);
            _nSheets.Value = Math.Max(0, Math.Min(30, _st.ForceSheets));
            _nText.Value = Clamp(_st.TextH, 1.5M, 5M);
            _nSym.Value = Clamp(_st.SymbolScale, 0.5M, 3M);
            _kWeld.Checked = _st.WeldDots; _kWeldNo.Checked = _st.WeldNumbers; _kField.Checked = _st.FieldWeldsAtValves;
            _kEl.Checked = _st.ElevationLabels; _kLine.Checked = _st.LineLabel; _kCut.Checked = _st.CutList;
            _kDimSup.Checked = _st.DimSupports; _nSupR.Value = Clamp(_st.SupportSearchMm, 50, 3000);
        }

        void ControlsToSettings()
        {
            _st.LineNumberParam = _tLineParam.Text.Trim();
            if (_st.InfoParams == null) _st.InfoParams = new Dictionary<string, string>();
            foreach (var f in LineInfo.Fields) _st.InfoParams[f] = _tInfo[f].Text.Trim();
            _st.Project = _tProject.Text.Trim();
            _st.OutputDir = _tOut.Text.Trim();
            _st.Sheet = (_cSheet.SelectedItem as string) ?? "A3";
            int north; int.TryParse(_cNorth.SelectedItem as string, out north); _st.North = north;
            _st.ElbowStyle = (_cElbow.SelectedItem as string) ?? "";
            _st.DimMode = (_cDim.SelectedItem as string) ?? "segments";
            TitleToSettings(); SkeysToSettings();
            _st.AutoFlanges = _kFlange.Checked;
            int rIdx = _cFlangeRating.SelectedIndex;
            _st.FlangeRating = (rIdx >= 0 && rIdx < FlangeTool.Ratings.Length) ? FlangeTool.Ratings[rIdx].Code : FlangeTool.Asme150;
            _st.FlangeFamilyKey = _cFlangeFam.SelectedIndex <= 0 ? "" : (_cFlangeFam.SelectedItem as string) ?? "";
            _st.FlangeSwapEnds = _kFlangeSwap.Checked; _st.BomStyle = (_cBom.SelectedItem as string) ?? "spec";
            _st.MinPerM = (double)_nMin.Value; _st.ForceSheets = (int)_nSheets.Value; _st.TextH = (double)_nText.Value; _st.SymbolScale = (double)_nSym.Value;
            _st.WeldDots = _kWeld.Checked; _st.WeldNumbers = _kWeldNo.Checked; _st.FieldWeldsAtValves = _kField.Checked;
            _st.ElevationLabels = _kEl.Checked; _st.LineLabel = _kLine.Checked; _kCut.Checked = _st.CutList;
            _st.DimSupports = _kDimSup.Checked; _st.SupportSearchMm = (double)_nSupR.Value;
        }

        void SelectInRevit(IEnumerable<long> ids)
        {
            var list = ids.Distinct().ToList();
            if (list.Count == 0) { _status.Text = "Nothing to select"; return; }
            try
            {
                _rb.Select(list);
                _status.Text = $"{list.Count} element(s) selected in Revit - close the Manager to see them";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Piping ISO"); }
        }

        void SaveToModel()
        {
            try
            {
                FamiliesToSettings(); LinesToSettings(); ControlsToSettings();
                _rb.SaveSettings(_st);
                _status.Text = "Settings saved inside the Revit model";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }

        void ImportProfile()
        {
            using (var dlg = new OpenFileDialog { Filter = "Profile (*.json)|*.json" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    FamiliesToSettings();
                    _st.ImportProfile(File.ReadAllText(dlg.FileName));
                    _loading = true;
                    SettingsToControls();
                    _fam = _rb.ReadFamilies(_st);
                    FillFamilies();
                    _loading = false;
                    RefreshModel(false);
                    _status.Text = "Profile imported";
                }
                catch (Exception ex) { _loading = false; MessageBox.Show(this, ex.Message, "Piping ISO"); }
            }
        }

        void ExportProfile()
        {
            FamiliesToSettings(); ControlsToSettings();
            using (var dlg = new SaveFileDialog { Filter = "Profile (*.json)|*.json", FileName = "piping-iso-profile.json" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dlg.FileName, _st.ExportProfile());
                _status.Text = "Profile exported";
            }
        }

        void Generate(bool iso)
        {
            string dir = _tOut.Text.Trim();
            using (var dlg = new FolderBrowserDialog { Description = "Output folder", SelectedPath = Directory.Exists(dir) ? dir : "" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                dir = dlg.SelectedPath;
            }
            _tOut.Text = dir;
            try
            {
                RefreshModel(false);
                var sum = IsoRunner.Run(_res.Lines, _st, dir, _rb.DocTitle, true, iso);
                string msg = $"PCF files: {sum.Pcf}";
                if (iso) msg += $"\nSheets: {sum.Sheets}\nDWG: {sum.Dwg}" + (sum.Dwg == 0 ? "  (install ODA File Converter for DWG; DXF is always written)" : "");
                if (sum.Warnings.Count > 0) msg += "\n\n" + string.Join("\n", sum.Warnings.Take(8));
                MessageBox.Show(this, msg, "Piping ISO");
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }

        void OpenLineExporter()
        {
            try
            {
                using (var form = new LineExporterForm(_rb.Doc, _st))
                {
                    form.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Error launching Line Exporter: " + ex.Message, "Piping ISO", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void OpenHydraulics()
        {
            try
            {
                RefreshModel(false);
                string selectedLineName = _cLine?.Text;
                if (_gl?.CurrentRow != null && _gl.CurrentRow.Cells["Name"]?.Value != null)
                {
                    selectedLineName = _gl.CurrentRow.Cells["Name"].Value.ToString();
                }

                var allLines = new List<PipeLine>(_res?.Lines ?? new List<PipeLine>());
                try
                {
                    if (_rb?.UiDoc?.Document != null)
                        allLines.AddRange(DuctExtractor.ExtractDuctLines(_rb.UiDoc.Document, _st));
                }
                catch { }

                using (var form = new HydraulicsForm(_rb.UiDoc, allLines, _st, selectedLineName))
                {
                    form.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Error launching Fluid Hydraulics: " + ex.Message, "Piping ISO", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void OpenPipingStress()
        {
            try
            {
                RefreshModel(false);
                string selectedLineName = _cLine?.Text;
                if (_gl?.CurrentRow != null && _gl.CurrentRow.Cells["Name"]?.Value != null)
                {
                    selectedLineName = _gl.CurrentRow.Cells["Name"].Value.ToString();
                }

                var allLines = new List<PipeLine>(_res?.Lines ?? new List<PipeLine>());
                try
                {
                    if (_rb?.UiDoc?.Document != null)
                        allLines.AddRange(DuctExtractor.ExtractDuctLines(_rb.UiDoc.Document, _st));
                }
                catch { }

                using (var form = new PipingStressForm(_rb.UiDoc, allLines, _st, selectedLineName))
                {
                    form.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Error launching Piping Stress Analyzer: " + ex.Message, "Piping ISO", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void OpenLineSpecConfigurator()
        {
            try
            {
                LinesToSettings();
                if ((_st.Lines == null || _st.Lines.Count == 0) && _res?.Lines != null)
                {
                    foreach (var pl in _res.Lines)
                    {
                        _st.GetOrAddLine(pl.Reference);
                    }
                }

                using (var dlg = new LineSpecConfiguratorForm(_st.Lines, _st, () =>
                {
                    FillLines();
                    SaveToModel();
                }))
                {
                    dlg.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Error launching Line Tag & Spec Configurator: " + ex.Message, "Piping ISO", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}