using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using PipingIso.Core;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    public partial class ManagerForm
    {
        DataGridView _gt, _gr, _gref, _gk, _gFiles;
        TextBox _tCompany, _tClient, _tClientLogo, _tConsultant, _tConsLogo, _tProjTitle, _tDwgSubTitle, _tDwgTitle, _tDocNo, _tJobNo, _tRevNo;
        TextBox _tTestPress, _tRadio;
        TextBox _tFileSearch;
        ComboBox _cFileFilter;
        Label _lblFileSummary;
        PreviewControl _symPrev, _skeyPrev, _titleLivePrev;
        ComboBox _cDim;
        CheckBox _kDimSup, _kFlange;
        ComboBox _cBom;
        ComboBox _cFlangeRating, _cFlangeFam;
        CheckBox _kFlangeSwap;
        NumericUpDown _nSheets;
        NumericUpDown _nSupR;
        NumericUpDown _nTitleWidth;
        bool _updatingTitleUi;
        static readonly string[] RoleItems = { "", "Olet", "Tee", "Support", "Valve" };
        readonly SymbolDb _symDb = SymbolDb.Default();

        void BuildTitleTab()
        {
            var page = new TabPage("Title block");

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterDistance = 740
            };

            var leftPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6) };

            var hdrBox = new GroupBox
            {
                Text = "Client, Consultant, Logos & Drawing Details (Real-Time Live Preview on Right)",
                Dock = DockStyle.Top,
                Height = 225
            };
            var tl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(6, 2, 6, 2) };
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            TextBox MkBox(bool multiline = false)
            {
                var tb = new TextBox { Dock = DockStyle.Fill, Multiline = multiline };
                tb.TextChanged += (s, e) => RefreshTitleLivePreview(false);
                return tb;
            }

            _tClient = MkBox(); _tClientLogo = MkBox();
            _tConsultant = MkBox(); _tConsLogo = MkBox();
            _tProjTitle = MkBox(); _tDwgSubTitle = MkBox();
            _tDwgTitle = MkBox(); _tCompany = MkBox();
            _tDocNo = MkBox(); _tRevNo = MkBox();
            _tJobNo = MkBox(); _tTestPress = MkBox(); _tRadio = MkBox();

            Control MakeLogoPicker(TextBox target)
            {
                var p = new Panel { Dock = DockStyle.Fill };
                var bBrowse = new Button { Text = "...", Width = 32, Dock = DockStyle.Right };
                var bClear = new Button { Text = "×", Width = 24, Dock = DockStyle.Right };
                target.Dock = DockStyle.Fill;
                bBrowse.Click += (s, e) =>
                {
                    using var dlg = new OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
                    if (dlg.ShowDialog(this) == DialogResult.OK) { target.Text = dlg.FileName; RefreshTitleLivePreview(false); }
                };
                bClear.Click += (s, e) => { target.Text = ""; RefreshTitleLivePreview(false); };
                p.Controls.Add(target);
                p.Controls.Add(bClear);
                p.Controls.Add(bBrowse);
                return p;
            }

            void AddPair(int row, string l1, Control c1, string l2, Control c2)
            {
                tl.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
                tl.Controls.Add(new Label { Text = l1, AutoSize = true, Padding = new Padding(0, 5, 0, 0) }, 0, row);
                tl.Controls.Add(c1, 1, row);
                tl.Controls.Add(new Label { Text = l2, AutoSize = true, Padding = new Padding(4, 5, 0, 0) }, 2, row);
                tl.Controls.Add(c2, 3, row);
            }

            AddPair(0, "Client Name:", _tClient, "Client Logo Image:", MakeLogoPicker(_tClientLogo));
            AddPair(1, "Consultant:", _tConsultant, "Consultant Logo:", MakeLogoPicker(_tConsLogo));
            AddPair(2, "Project Title:", _tProjTitle, "Area / Sub-Title:", _tDwgSubTitle);
            AddPair(3, "Drawing Title:", _tDwgTitle, "Document No.:", _tDocNo);
            AddPair(4, "Job Number:", _tJobNo, "Current Rev:", _tRevNo);
            AddPair(5, "Test Pressure:", _tTestPress, "Radiography (RT):", _tRadio);
            hdrBox.Controls.Add(tl);

            var bar = Toolbar();
            bar.Controls.Add(new Label { Text = "Title Block Width (mm):", AutoSize = true, Padding = new Padding(4, 7, 2, 0), Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold) });
            _nTitleWidth = new NumericUpDown { Minimum = 75, Maximum = 175, Increment = 5, DecimalPlaces = 0, Value = 87, Width = 62, Margin = new Padding(2, 4, 8, 2) };
            _nTitleWidth.ValueChanged += (s, e) => RefreshTitleLivePreview(true);
            bar.Controls.Add(_nTitleWidth);
            bar.Controls.Add(Btn("Add custom row", (s, e) => { AddTitleRow(new TitleRow { Label = "NEW", Field = "TEXT", HideEmpty = false }); RefreshTitleLivePreview(false); }));
            bar.Controls.Add(Btn("Delete row", (s, e) => { if (_gt.CurrentRow != null && !_gt.CurrentRow.IsNewRow) { _gt.Rows.Remove(_gt.CurrentRow); RefreshTitleLivePreview(false); } }));
            bar.Controls.Add(Btn("Move up ▲", (s, e) => MoveTitleRow(-1)));
            bar.Controls.Add(Btn("Move down ▼", (s, e) => MoveTitleRow(1)));
            bar.Controls.Add(Btn("Reset Default", (s, e) => { _st.TitleBlock = new TitleBlockConfig(); FillTitleTab(); RefreshTitleLivePreview(true); }));
            bar.Controls.Add(Btn("Export Total MTO (CSV)...", (s, e) => ExportTotalMtoCsv()));

            var botSplit = new SplitContainer
            {
                Dock = DockStyle.Bottom,
                Height = 250,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 115
            };

            _gref = NewGrid();
            _gref.AllowUserToAddRows = true;
            _gref.AllowUserToDeleteRows = true;
            _gref.Columns.Add(Txt("DocNo", "DOCUMENT NO. (Left Column)", 230));
            _gref.Columns.Add(Txt("Title", "TITLE (Right Column)", 380));
            _gref.CellValueChanged += (s, e) => RefreshTitleLivePreview(false);
            _gref.RowsRemoved += (s, e) => RefreshTitleLivePreview(false);
            botSplit.Panel1.Controls.Add(_gref);
            botSplit.Panel1.Controls.Add(new Label { Dock = DockStyle.Top, Height = 20, Text = "REFERENCE DOCUMENTS Table (Left side of Title Block):", Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold) });

            _gr = NewGrid();
            _gr.AllowUserToAddRows = true;
            _gr.AllowUserToDeleteRows = true;
            _gr.Columns.Add(Txt("Rev", "REV", 45));
            _gr.Columns.Add(Txt("Date", "DATE", 85));
            _gr.Columns.Add(Txt("Description", "DESCRIPTION", 190));
            _gr.Columns.Add(Txt("DrawBy", "DRAW. BY", 70));
            _gr.Columns.Add(Txt("DesgBy", "DESG. BY", 70));
            _gr.Columns.Add(Txt("ChkdBy", "CHKD.", 70));
            _gr.Columns.Add(Txt("ApprBy", "APPR.", 70));
            _gr.Columns.Add(Txt("AuthBy", "AUTH. BY", 70));
            _gr.CellValueChanged += (s, e) => RefreshTitleLivePreview(false);
            _gr.RowsRemoved += (s, e) => RefreshTitleLivePreview(false);
            botSplit.Panel2.Controls.Add(_gr);
            botSplit.Panel2.Controls.Add(new Label { Dock = DockStyle.Top, Height = 20, Text = "8-Column REVISIONS Table (Full width above Reference Docs & Client):", Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold) });

            _gt = NewGrid();
            _gt.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Show", HeaderText = "Show", Width = 45 });
            _gt.Columns.Add(Txt("Label", "Row Label", 140));
            _gt.Columns.Add(new DataGridViewComboBoxColumn { Name = "Field", HeaderText = "Source Field", Width = 140, DataSource = TitleBlockConfig.FieldNames, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton });
            _gt.Columns.Add(Txt("Text", "Custom Text / Tokens ({LINE} {PROJECT} {SERVICE} ...)", 290));
            _gt.Columns.Add(new DataGridViewCheckBoxColumn { Name = "HideEmpty", HeaderText = "Hide empty", Width = 75 });
            _gt.DataError += (s, e) => { e.ThrowException = false; };
            _gt.CellClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && _gt.Columns[e.ColumnIndex] is DataGridViewComboBoxColumn)
                {
                    _gt.CurrentCell = _gt.Rows[e.RowIndex].Cells[e.ColumnIndex];
                    _gt.BeginEdit(true);
                    if (_gt.EditingControl is ComboBox cb) cb.DroppedDown = true;
                }
            };
            _gt.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_gt.IsCurrentCellDirty) _gt.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _gt.CellValueChanged += (s, e) => RefreshTitleLivePreview(false);

            leftPanel.Controls.Add(_gt);
            leftPanel.Controls.Add(botSplit);
            leftPanel.Controls.Add(bar);
            leftPanel.Controls.Add(hdrBox);

            var rightPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4) };
            var prevHdr = new Label
            {
                Dock = DockStyle.Top, Height = 26,
                Text = "REAL-TIME TITLE BLOCK PREVIEW (Scroll = Zoom, Drag = Pan, Double-Click = Fit)",
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(14, 116, 144),
                Padding = new Padding(4, 4, 0, 0)
            };
            _titleLivePrev = new PreviewControl { Dock = DockStyle.Fill };
            rightPanel.Controls.Add(_titleLivePrev);
            rightPanel.Controls.Add(prevHdr);

            split.Panel1.Controls.Add(leftPanel);
            split.Panel2.Controls.Add(rightPanel);
            page.Controls.Add(split);
            _tabs.TabPages.Add(page);

            BuildFileManagerTab();
        }

        void RefreshTitleLivePreview(bool resetZoom = false)
        {
            if (_loading || _updatingTitleUi || _titleLivePrev == null) return;
            try
            {
                TitleToSettings();
                var sampleLine = _res?.Lines?.FirstOrDefault();
                var opts = _st.ToIsoOptions(_rb.DocTitle);
                _titleLivePrev.SetDrawing(IsoLayout.BuildTitleBlockPreview(opts, sampleLine), resetZoom);
            }
            catch { }
        }

        void BuildFileManagerTab()
        {
            var page = new TabPage("File Manager");

            var topBar = Toolbar();
            topBar.Height = 44;
            topBar.Controls.Add(new Label { Text = "Filter:", AutoSize = true, Padding = new Padding(4, 8, 2, 0) });
            _cFileFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 135 };
            _cFileFilter.Items.AddRange(new object[] { "All Files (*.*)", "PDF Drawings (*.pdf)", "CAD DWG/DXF (*.dwg;*.dxf)", "PCF Files (*.pcf)", "MTO Excel (*.csv)" });
            _cFileFilter.SelectedIndex = 0;
            _cFileFilter.SelectedIndexChanged += (s, e) => RefreshFileManagerGrid();
            topBar.Controls.Add(_cFileFilter);

            topBar.Controls.Add(new Label { Text = "Search:", AutoSize = true, Padding = new Padding(8, 8, 2, 0) });
            _tFileSearch = new TextBox { Width = 170 };
            _tFileSearch.TextChanged += (s, e) => RefreshFileManagerGrid();
            topBar.Controls.Add(_tFileSearch);

            topBar.Controls.Add(Btn("Refresh List", (s, e) => RefreshFileManagerGrid()));
            topBar.Controls.Add(Btn("Open Selected", (s, e) => OpenSelectedOutputFile()));
            topBar.Controls.Add(Btn("Open Folder in Explorer", (s, e) =>
            {
                string dir = _tOut?.Text?.Trim();
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
                else MessageBox.Show(this, "Output folder is not selected or does not exist yet.", "File Manager");
            }));
            topBar.Controls.Add(Btn("Archive Snapshot (Rev Folder)...", (s, e) => ArchiveRevisionSnapshot()));
            topBar.Controls.Add(Btn("Delete Selected", (s, e) => DeleteSelectedOutputFiles()));

            _lblFileSummary = new Label
            {
                Dock = DockStyle.Bottom, Height = 28,
                Padding = new Padding(10, 6, 0, 0),
                BackColor = Color.FromArgb(241, 245, 249),
                Text = "Ready."
            };

            _gFiles = NewGrid();
            _gFiles.Columns.Add(Txt("FileName", "File Name", 280, true));
            _gFiles.Columns.Add(Txt("Type", "Format / Type", 130, true));
            _gFiles.Columns.Add(Txt("LineRef", "Associated Line", 180, true));
            _gFiles.Columns.Add(Txt("SizeKb", "Size (KB)", 95, true));
            _gFiles.Columns.Add(Txt("Modified", "Last Modified", 155, true));
            _gFiles.Columns.Add(Txt("FullPath", "Full Path", 420, true));
            _gFiles.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OpenSelectedOutputFile(); };

            page.Controls.Add(_gFiles);
            page.Controls.Add(_lblFileSummary);
            page.Controls.Add(topBar);
            _tabs.TabPages.Add(page);

            _tabs.SelectedIndexChanged += (s, e) =>
            {
                if (_tabs.SelectedTab == page) RefreshFileManagerGrid();
                else if (_tabs.SelectedTab != null && _tabs.SelectedTab.Text == "Title block") RefreshTitleLivePreview(false);
            };
        }

        void RefreshFileManagerGrid()
        {
            if (_gFiles == null) return;
            _gFiles.Rows.Clear();
            string dir = _tOut?.Text?.Trim();
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                _lblFileSummary.Text = "Output folder is not set or does not exist yet. Set 'Output folder' in Settings or click 'Generate ISO...'.";
                return;
            }

            string search = (_tFileSearch?.Text ?? "").Trim().ToLowerInvariant();
            int filterIdx = _cFileFilter?.SelectedIndex ?? 0;

            var files = new DirectoryInfo(dir).GetFiles("*.*", SearchOption.AllDirectories)
                .OrderByDescending(f => f.LastWriteTime).ToList();

            int count = 0; long totalBytes = 0;
            foreach (var f in files)
            {
                string ext = f.Extension.ToLowerInvariant();
                if (filterIdx == 1 && ext != ".pdf") continue;
                if (filterIdx == 2 && ext != ".dwg" && ext != ".dxf") continue;
                if (filterIdx == 3 && ext != ".pcf") continue;
                if (filterIdx == 4 && ext != ".csv") continue;
                if (!string.IsNullOrEmpty(search) && !f.Name.ToLowerInvariant().Contains(search)) continue;

                string fType = ext switch
                {
                    ".pdf" => "PDF Isometric",
                    ".dwg" => "AutoCAD DWG",
                    ".dxf" => "AutoCAD DXF",
                    ".pcf" => "Isogen PCF",
                    ".csv" => "MTO Excel CSV",
                    _ => ext.ToUpperInvariant()
                };

                string baseNoExt = Path.GetFileNameWithoutExtension(f.Name);
                var matchedLine = _res?.Lines?.FirstOrDefault(l => IsoRunner.SafeFileName(l.Reference).Equals(baseNoExt, StringComparison.OrdinalIgnoreCase));
                string lineName = matchedLine != null ? matchedLine.Reference : baseNoExt;

                int r = _gFiles.Rows.Add();
                var row = _gFiles.Rows[r];
                row.Tag = f.FullName;
                row.Cells["FileName"].Value = f.Name;
                row.Cells["Type"].Value = fType;
                row.Cells["LineRef"].Value = lineName;
                row.Cells["SizeKb"].Value = (f.Length / 1024.0).ToString("0.0", CultureInfo.InvariantCulture);
                row.Cells["Modified"].Value = f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
                row.Cells["FullPath"].Value = f.FullName;
                count++;
                totalBytes += f.Length;
            }
            _lblFileSummary.Text = $"Folder: {dir}   |   Showing {count} file(s)   |   Total Size: {(totalBytes / 1024.0):0.0} KB   |   (Double-click any row to open)";
        }

        void OpenSelectedOutputFile()
        {
            if (_gFiles?.CurrentRow == null) return;
            string path = _gFiles.CurrentRow.Tag as string;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "File Manager"); }
            }
        }

        void ArchiveRevisionSnapshot()
        {
            string dir = _tOut?.Text?.Trim();
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                MessageBox.Show(this, "Output folder does not exist yet. Please generate isometric files first.", "File Manager");
                return;
            }
            string rev = string.IsNullOrWhiteSpace(_st?.TitleBlock?.CurrentRev) ? "0" : _st.TitleBlock.CurrentRev.Trim();
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmm");
            string snapDir = Path.Combine(dir, "Archive", $"Rev_{rev}_{stamp}");
            Directory.CreateDirectory(snapDir);

            int copied = 0;
            foreach (var file in Directory.GetFiles(dir, "*.*", SearchOption.TopDirectoryOnly))
            {
                string dest = Path.Combine(snapDir, Path.GetFileName(file));
                File.Copy(file, dest, true);
                copied++;
            }
            RefreshFileManagerGrid();
            MessageBox.Show(this, $"{copied} file(s) archived successfully to:\n{snapDir}", "Archive Snapshot");
        }

        void DeleteSelectedOutputFiles()
        {
            if (_gFiles == null || _gFiles.SelectedRows.Count == 0) return;
            var ask = MessageBox.Show(this, $"Are you sure you want to delete {_gFiles.SelectedRows.Count} selected file(s) from disk?", "File Manager", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (ask != DialogResult.Yes) return;
            foreach (DataGridViewRow r in _gFiles.SelectedRows)
            {
                string p = r.Tag as string;
                try { if (!string.IsNullOrEmpty(p) && File.Exists(p)) File.Delete(p); } catch { }
            }
            RefreshFileManagerGrid();
        }

        void ExportTotalMtoCsv()
        {
            RefreshModel(false);
            var includedLines = _res.Lines.Where(l => l.Info == null || l.Info.Include).ToList();
            if (includedLines.Count == 0)
            {
                MessageBox.Show(this, "No piping lines are selected for export.", "Piping ISO");
                return;
            }

            using (var dlg = new SaveFileDialog { Filter = "Excel CSV (*.csv)|*.csv", FileName = $"{_rb.DocTitle}_Total_MTO_and_Welds.csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                var sb = new StringBuilder();
                var inv = CultureInfo.InvariantCulture;
                string Esc(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";

                sb.AppendLine("SECTION,LINE NO,FROM NOZZLE,TO NOZZLE,CATEGORY,ITEM CODE,DESCRIPTION,N.S. (MM),MATERIAL,SCH/CLASS,QTY,UNIT");

                var summaryMap = new Dictionary<string, (string Cat, string Code, string Desc, string Nd, string Mat, double Qty, string Unit)>();

                foreach (var rawLine in includedLines)
                {
                    var line = _st.Prepare(rawLine);
                    string fromNoz = line.Info?.FromNozzle ?? "";
                    string toNoz = line.Info?.ToNozzle ?? "";
                    foreach (var c in line.Items)
                    {
                        string cat = c.Type == CompType.Pipe ? "PIPE" : c.Type == CompType.Flange ? "FLANGES"
                                   : c.Type == CompType.Valve ? "VALVES" : c.Type == CompType.Support ? "SUPPORTS" : "FITTINGS";
                        string sec = (cat == "FLANGES" || cat == "VALVES") ? "ERECTION" : "FABRICATION";
                        string nd = Math.Round(c.Bore1).ToString("0", inv);
                        if (c.Type == CompType.Reducer)
                            nd = Math.Round(Math.Max(c.Bore1, c.Bore2)).ToString("0", inv) + "x" + Math.Round(Math.Min(c.Bore1, c.Bore2)).ToString("0", inv);
                        double qty = c.Type == CompType.Pipe ? (c.End2 - c.End1).Length / 1000.0 : 1.0;
                        string unit = c.Type == CompType.Pipe ? "M" : "EA";
                        string code = c.ItemCode ?? c.Skey ?? c.Type.ToString();
                        string desc = c.Description ?? code;
                        string mat = string.IsNullOrWhiteSpace(c.Material) ? "CS" : c.Material;

                        sb.AppendLine($"{sec},{Esc(line.Reference)},{Esc(fromNoz)},{Esc(toNoz)},{cat},{Esc(code)},{Esc(desc)},{Esc(nd)},{Esc(mat)},{Esc(c.SchClass)},{qty.ToString("0.00", inv)},{unit}");

                        string sumKey = $"{cat}|{code}|{desc}|{nd}|{mat}|{unit}";
                        if (!summaryMap.TryGetValue(sumKey, out var cur))
                            cur = (cat, code, desc, nd, mat, 0, unit);
                        cur.Qty += qty;
                        summaryMap[sumKey] = cur;
                    }

                    foreach (var fg in line.Items.Where(x => x.Type == CompType.Flange && !(x.Skey ?? "").StartsWith("CA", StringComparison.OrdinalIgnoreCase)).GroupBy(x => Math.Round(x.Bore1).ToString("0", inv)))
                    {
                        int fCount = FlangeJoints.Joints(line.Items, fg);
                        int bSets = FlangeJoints.BoltSets(line.Items, fg);
                        double nb = fg.First().Bore1;
                        int bolts = bSets * FlangeTool.Bolts(nb, _st.FlangeRating);
                        string rate = FlangeTool.ShortRating(_st.FlangeRating);
                        string nd = fg.Key;

                        sb.AppendLine($"ERECTION,{Esc(line.Reference)},{Esc(fromNoz)},{Esc(toNoz)},GASKETS,GASK-{nd},{Esc(_st.GasketDescEff().Replace("{ND}", nd))},{nd},NON-ASBESTOS,{rate},{fCount},EA");
                        sb.AppendLine($"FABRICATION,{Esc(line.Reference)},{Esc(fromNoz)},{Esc(toNoz)},BOLTS,BOLT-{nd},{Esc(_st.BoltDescEff().Replace("{ND}", nd))},{nd},A193-B7,{rate},{bolts},EA");
                    }
                }

                sb.AppendLine();
                sb.AppendLine("=== PROJECT TOTAL MATERIAL TAKE-OFF (MTO SUMMARY) ===");
                sb.AppendLine("CATEGORY,ITEM CODE,DESCRIPTION,N.S. (MM),MATERIAL,TOTAL QTY,UNIT");
                foreach (var item in summaryMap.Values.OrderBy(x => x.Cat).ThenBy(x => x.Code))
                {
                    sb.AppendLine($"{item.Cat},{Esc(item.Code)},{Esc(item.Desc)},{Esc(item.Nd)},{Esc(item.Mat)},{item.Qty.ToString("0.00", inv)},{item.Unit}");
                }

                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                _status.Text = "Total MTO exported to CSV";
                try { Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch { }
            }
        }

        void AddTitleRow(TitleRow r)
        {
            int i = _gt.Rows.Add();
            var row = _gt.Rows[i];
            row.Cells["Show"].Value = r.Visible;
            row.Cells["Label"].Value = r.Label ?? "";
            string f = (r.Field ?? "TEXT").ToUpperInvariant();
            row.Cells["Field"].Value = TitleBlockConfig.FieldNames.Contains(f) ? f : "TEXT";
            row.Cells["Text"].Value = r.Text ?? "";
            row.Cells["HideEmpty"].Value = r.HideEmpty;
        }

        void FillTitleTab()
        {
            _updatingTitleUi = true;
            try
            {
                var tb = _st.TitleBlock ?? (_st.TitleBlock = new TitleBlockConfig());
                tb.SanitizeLegacyDefaults();
                if (_tCompany != null) _tCompany.Text = tb.Company ?? "";
                if (_tClient != null) _tClient.Text = tb.Client ?? "";
                if (_tClientLogo != null) _tClientLogo.Text = tb.ClientLogoPath ?? "";
                if (_tConsultant != null) _tConsultant.Text = tb.Consultant ?? "";
                if (_tConsLogo != null) _tConsLogo.Text = tb.ConsultantLogoPath ?? "";
                if (_tProjTitle != null) _tProjTitle.Text = tb.ProjectTitle ?? "";
                if (_tDwgSubTitle != null) _tDwgSubTitle.Text = tb.DrawingSubTitle ?? "";
                if (_tDwgTitle != null) _tDwgTitle.Text = tb.DrawingTitle ?? "";
                if (_tDocNo != null) _tDocNo.Text = tb.DocumentNo ?? "";
                if (_tJobNo != null) _tJobNo.Text = tb.JobNumber ?? "";
                if (_tRevNo != null) _tRevNo.Text = tb.CurrentRev ?? "";
                if (_tTestPress != null) _tTestPress.Text = tb.TestPressure ?? "";
                if (_tRadio != null) _tRadio.Text = tb.Radiography ?? "";
                if (_nTitleWidth != null)
                {
                    decimal wVal = (decimal)(tb.WidthMm >= 75 && tb.WidthMm <= 175 ? tb.WidthMm : 105);
                    _nTitleWidth.Value = wVal;
                }

                _gt.Rows.Clear();
                foreach (var r in tb.Rows) AddTitleRow(r);

                _gref.Rows.Clear();
                if (tb.RefDocs != null)
                    foreach (var d in tb.RefDocs)
                    {
                        int i = _gref.Rows.Add();
                        _gref.Rows[i].Cells["DocNo"].Value = d.DocNo;
                        _gref.Rows[i].Cells["Title"].Value = d.Title;
                    }

                _gr.Rows.Clear();
                if (tb.Revisions != null)
                    foreach (var v in tb.Revisions)
                    {
                        int i = _gr.Rows.Add();
                        var row = _gr.Rows[i];
                        row.Cells["Rev"].Value = v.Rev;
                        row.Cells["Date"].Value = v.Date;
                        row.Cells["Description"].Value = v.Description;
                        row.Cells["DrawBy"].Value = !string.IsNullOrEmpty(v.DrawBy) ? v.DrawBy : v.By;
                        row.Cells["DesgBy"].Value = v.DesgBy;
                        row.Cells["ChkdBy"].Value = v.ChkdBy;
                        row.Cells["ApprBy"].Value = v.ApprBy;
                        row.Cells["AuthBy"].Value = v.AuthBy;
                    }
            }
            finally { _updatingTitleUi = false; }
            RefreshTitleLivePreview(false);
        }

        void TitleToSettings()
        {
            if (_gt == null || _gr == null || _gref == null) return;
            try { _gt.EndEdit(); _gr.EndEdit(); _gref.EndEdit(); } catch { }
            var tb = _st.TitleBlock ?? (_st.TitleBlock = new TitleBlockConfig());
            tb.Client = _tClient?.Text?.Trim() ?? "";
            tb.ClientLogoPath = _tClientLogo?.Text?.Trim() ?? "";
            tb.Consultant = _tConsultant?.Text?.Trim() ?? "";
            tb.ConsultantLogoPath = _tConsLogo?.Text?.Trim() ?? "";
            tb.ProjectTitle = _tProjTitle?.Text?.Trim() ?? "";
            tb.DrawingSubTitle = _tDwgSubTitle?.Text?.Trim() ?? "";
            tb.DrawingTitle = _tDwgTitle?.Text?.Trim() ?? "";
            tb.DocumentNo = _tDocNo?.Text?.Trim() ?? "";
            tb.JobNumber = _tJobNo?.Text?.Trim() ?? "";
            tb.CurrentRev = _tRevNo?.Text?.Trim() ?? "";
            tb.TestPressure = _tTestPress?.Text?.Trim() ?? "";
            tb.Radiography = _tRadio?.Text?.Trim() ?? "";
            if (_nTitleWidth != null) tb.WidthMm = (double)_nTitleWidth.Value;

            tb.Rows = new List<TitleRow>();
            foreach (DataGridViewRow r in _gt.Rows)
            {
                if (r.IsNewRow) continue;
                bool show = r.Cells["Show"].Value is bool a && a;
                bool hide = r.Cells["HideEmpty"].Value is bool b && b;
                tb.Rows.Add(new TitleRow { Visible = show, Label = S(r, "Label"), Field = S(r, "Field"), Text = S(r, "Text"), HideEmpty = hide });
            }

            tb.RefDocs = new List<RefDocEntry>();
            foreach (DataGridViewRow r in _gref.Rows)
            {
                if (r.IsNewRow) continue;
                var d = new RefDocEntry { DocNo = S(r, "DocNo"), Title = S(r, "Title") };
                if ((d.DocNo + d.Title).Length > 0) tb.RefDocs.Add(d);
            }

            tb.Revisions = new List<RevisionEntry>();
            foreach (DataGridViewRow r in _gr.Rows)
            {
                if (r.IsNewRow) continue;
                var e = new RevisionEntry
                {
                    Rev = S(r, "Rev"), Date = S(r, "Date"), Description = S(r, "Description"),
                    DrawBy = S(r, "DrawBy"), DesgBy = S(r, "DesgBy"), ChkdBy = S(r, "ChkdBy"),
                    ApprBy = S(r, "ApprBy"), AuthBy = S(r, "AuthBy"), By = S(r, "DrawBy")
                };
                if ((e.Rev + e.Date + e.Description + e.DrawBy).Length > 0) tb.Revisions.Add(e);
            }
        }

        void MoveTitleRow(int delta)
        {
            if (_gt.CurrentRow == null || _gt.CurrentRow.IsNewRow) return;
            int i = _gt.CurrentRow.Index, j = i + delta;
            if (j < 0 || j >= _gt.Rows.Count) return;
            TitleToSettings();
            var rows = _st.TitleBlock.Rows;
            if (i >= rows.Count || j >= rows.Count) return;
            var t = rows[i]; rows[i] = rows[j]; rows[j] = t;
            FillTitleTab();
            _gt.CurrentCell = _gt.Rows[j].Cells["Label"];
            RefreshTitleLivePreview(false);
        }

        void BuildSkeyTab()
        {
            var page = new TabPage("SKEY catalog");
            _gk = NewGrid();
            _gk.AllowUserToAddRows = true;
            _gk.Columns.Add(Txt("Code", "SKEY", 70));
            _gk.Columns.Add(Txt("Description", "Meaning", 360));
            _gk.Columns.Add(Txt("Category", "Category", 90));
            _gk.Columns.Add(Txt("End", "End", 50));
            _gk.Columns.Add(new DataGridViewComboBoxColumn { Name = "Symbol", HeaderText = "Symbol", Width = 110, DataSource = _symbolNames });
            _gk.Columns.Add(Txt("Note", "Source", 330, true));
            _gk.DataError += (s, e) => { e.ThrowException = false; };
            _gk.SelectionChanged += (s, e) => UpdateSkeyPreview();
            _gk.CellValueChanged += (s, e) => { if (!_loading && e.RowIndex >= 0) UpdateSkeyPreview(); };

            _skeyPrev = new PreviewControl { Dock = DockStyle.Bottom, Height = 150 };

            var bar = Toolbar();
            bar.Controls.Add(Btn("Use for selected families", (s, e) => ApplySkeyToFamilies()));
            bar.Controls.Add(Btn("Export SKEY chart (PDF)...", (s, e) => ExportSkeyChart()));
            bar.Controls.Add(Btn("Official SKEY reference", (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo(SkeyCatalog.ReferenceUrl) { UseShellExecute = true }); } catch { }
            }));
            bar.Controls.Add(Btn("Reset catalog", (s, e) => { _st.ResetSkeys(); FillSkeyTab(); }));
            bar.Controls.Add(new Label { AutoSize = true, Padding = new Padding(10, 8, 0, 0),
                Text = "SKEY = 2 letters component type + 2 letters end type (BW SW FL SC CP PL). Add your own rows at the bottom." });

            page.Controls.Add(_gk);
            page.Controls.Add(_skeyPrev);
            page.Controls.Add(bar);
            _tabs.TabPages.Add(page);
        }

        void FillSkeyTab()
        {
            _gk.Rows.Clear();
            foreach (var k in _st.Skeys ?? new List<SkeyInfo>())
            {
                int i = _gk.Rows.Add();
                var row = _gk.Rows[i];
                row.Cells["Code"].Value = k.Code; row.Cells["Description"].Value = k.Description;
                row.Cells["Category"].Value = k.Category; row.Cells["End"].Value = k.EndType;
                row.Cells["Symbol"].Value = _symbolNames.Contains(k.Symbol ?? "") ? (k.Symbol ?? "") : "";
                row.Cells["Note"].Value = k.Note;
            }
        }

        SkeyInfo RowToSkey(DataGridViewRow r) => new SkeyInfo
        {
            Code = S(r, "Code"), Description = S(r, "Description"), Category = S(r, "Category"),
            EndType = S(r, "End"), Symbol = S(r, "Symbol"),
            Note = string.IsNullOrEmpty(S(r, "Note")) ? "Custom" : S(r, "Note")
        };

        void SkeysToSettings()
        {
            if (_gk == null) return;
            _gk.EndEdit();
            var list = new List<SkeyInfo>();
            foreach (DataGridViewRow r in _gk.Rows)
            {
                if (r.IsNewRow) continue;
                var k = RowToSkey(r);
                if (!string.IsNullOrEmpty(k.Code)) list.Add(k);
            }
            _st.Skeys = list;
        }

        void UpdateSkeyPreview()
        {
            if (_skeyPrev == null || _gk.CurrentRow == null || _gk.CurrentRow.IsNewRow) return;
            try { _skeyPrev.SetDrawing(SymbolChart.PreviewOf(RowToSkey(_gk.CurrentRow), _symDb)); } catch { }
        }

        void ApplySkeyToFamilies()
        {
            if (_gk.CurrentRow == null || _gk.CurrentRow.IsNewRow) return;
            string code = S(_gk.CurrentRow, "Code");
            var rows = _gf.SelectedRows.Cast<DataGridViewRow>().ToList();
            if (rows.Count == 0)
            {
                MessageBox.Show(this, "First select one or more rows in the Families tab, then come back here.", "Piping ISO");
                return;
            }
            foreach (var r in rows) { r.Cells["Skey"].Value = code; r.Cells["Symbol"].Value = ""; }
            foreach (TabPage p in _tabs.TabPages) if (p.Text == "Families") _tabs.SelectedTab = p;
            _status.Text = $"SKEY {code} applied to {rows.Count} row(s)";
        }

        void ExportSkeyChart()
        {
            SkeysToSettings();
            using (var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = "SKEY-chart.pdf" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllBytes(dlg.FileName, PdfExporter.Write(SymbolChart.Build(_st.Skeys, _symDb)));
                    Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Piping ISO"); }
            }
        }

        string SkeyMeaning(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return "";
            var sk = _st.FindSkey(code.Trim());
            return sk == null ? "(not in catalog)" : sk.Description;
        }

        void UpdateSymbolPreview()
        {
            if (_symPrev == null) return;
            var row = _gf.CurrentRow;
            var fr = row == null ? null : row.Tag as FamilyRow;
            if (fr == null) { _symPrev.SetDrawing(null); return; }
            string code = S(row, "Skey"), symCell = S(row, "Symbol");
            var known = _st.FindSkey(code);
            string kind = S(row, "Kind");
            if (kind == "Transition") kind = "Reducer";
            var sk = new SkeyInfo
            {
                Code = code,
                Description = known != null ? known.Description : (string.IsNullOrEmpty(code) ? "(no SKEY yet)" : "(not in catalog)"),
                Category = known != null ? known.Category : kind,
                EndType = known != null ? known.EndType : S(row, "EndType"),
                Symbol = !string.IsNullOrEmpty(symCell) ? symCell : (known != null ? known.Symbol : "")
            };
            try { _symPrev.SetDrawing(SymbolChart.PreviewOf(sk, _symDb)); } catch { }
        }

        static string Prompt(IWin32Window owner, string title, string label, string def)
        {
            using (var f = new Form { Text = title, Width = 430, Height = 165, StartPosition = FormStartPosition.CenterParent,
                                      FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false })
            {
                var l = new Label { Text = label, Left = 12, Top = 12, Width = 390 };
                var t = new TextBox { Left = 12, Top = 38, Width = 390, Text = def };
                var ok = new Button { Text = "OK", Left = 242, Top = 78, Width = 76, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancel", Left = 326, Top = 78, Width = 76, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { l, t, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(owner) == DialogResult.OK ? t.Text.Trim() : null;
            }
        }

        void SetupParameters()
        {
            var ask = MessageBox.Show(this,
                "Create the shared parameters (group PipingISO) and bind them to Pipes, Pipe Fittings, Pipe Accessories and Flex Pipes in this project?\n\n" +
                "Line parameters (ISO Line Number, Service, ...) are Instance parameters.\nFamily parameters (ISO SKEY, Item Code, Description, ...) are Type parameters.",
                "Piping ISO", MessageBoxButtons.YesNo);
            if (ask != DialogResult.Yes) return;
            try
            {
                string msg = _rb.SetupParameters();
                IsoParams.ApplyNames(_st);
                _loading = true; SettingsToControls(); _loading = false;
                MessageBox.Show(this, msg + "\n\nThe parameter names were set in this tab.\nNext: Lines > 'Write line data to elements' and Families > 'Write to family types'.", "Piping ISO");
            }
            catch (Exception ex) { _loading = false; MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }

        void WriteToFamilyTypes()
        {
            try
            {
                FamiliesToSettings();
                int n = _rb.WriteFamilyTypes(_fam);
                _status.Text = n == 0 ? "Nothing written - create the shared parameters first (Settings tab)" : $"SKEY / description data written to {n} family type(s)";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }

        void ReadFromFamilyTypes()
        {
            try
            {
                int n = _rb.ReadFamilyTypes(_fam);
                FillFamilies();
                _status.Text = $"Values read from {n} family type(s)";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }

        void WriteLineData()
        {
            try
            {
                RefreshModel(false);
                int n = _rb.WriteLineData(_res, _st);
                _status.Text = n == 0 ? "Nothing written - create the shared parameters first (Settings tab)" : $"Line number and line data written to {n} element(s)";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }

        void AssignLineToSelection()
        {
            int count = _rb.SelectionCount;
            if (count == 0)
            {
                MessageBox.Show(this, "No elements are selected in Revit.\nSelect the pipes first, then open the Manager.", "Piping ISO");
                return;
            }
            string line = Prompt(this, "Line number", $"Line number for the {count} selected element(s):", "");
            if (string.IsNullOrEmpty(line)) return;
            bool conn = MessageBox.Show(this, "Also assign it to connected pipes, fittings and accessories that have NO line number yet\nor already have this number? (Elements of other lines are not touched.)", "Piping ISO", MessageBoxButtons.YesNo) == DialogResult.Yes;
            try
            {
                int n = _rb.AssignLine(_st, line, conn);
                RefreshModel(false);
                _status.Text = n == 0 ? "Nothing assigned - create the shared parameters first (Settings tab)" : $"Line number '{line}' assigned to {n} element(s)";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }

        void CreateRevitSheets()
        {
            try
            {
                RefreshModel(false);
                var opts = _st.ToIsoOptions(_rb.DocTitle);
                var drawings = new List<IsoDrawing>();
                foreach (var l in _res.Lines.Where(x => x.Info == null || x.Info.Include))
                    drawings.AddRange(IsoLayout.BuildSheets(_st.Prepare(l), opts));
                if (drawings.Count == 0) { MessageBox.Show(this, "No lines are included.", "Piping ISO"); return; }
                var ask = MessageBox.Show(this,
                    $"Create {drawings.Count} drafting view(s) with sheets in this Revit model?\n(Large lines can take a minute.)",
                    "Piping ISO", MessageBoxButtons.YesNo);
                if (ask != DialogResult.Yes) return;
                UseWaitCursor = true;
                string msg = _rb.CreateSheets(drawings);
                UseWaitCursor = false;
                MessageBox.Show(this, msg, "Piping ISO");
            }
            catch (Exception ex) { UseWaitCursor = false; MessageBox.Show(this, ex.ToString(), "Piping ISO"); }
        }
    

        void OpenAsmeAssistant()
        {
            FamiliesToSettings();
            var selectedRows = _gf.SelectedRows.Cast<DataGridViewRow>().ToList();
            if (selectedRows.Count == 0 && _gf.CurrentRow != null)
                selectedRows.Add(_gf.CurrentRow);

            var firstFr = selectedRows.Select(r => r.Tag as FamilyRow).FirstOrDefault(r => r?.Entry != null);
            if (firstFr == null)
            {
                MessageBox.Show(this, "Please select one or more rows in the Families table first.", "ASME Assistant", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dlg = new AsmeAssistantForm(firstFr.Entry))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                foreach (var row in selectedRows)
                {
                    if (row.Tag is not FamilyRow fr || fr.Entry == null) continue;
                    fr.Entry.Kind = dlg.ResultKind;
                    fr.Entry.Skey = dlg.ResultSkey;
                    fr.Entry.EndType = dlg.ResultEndType;
                    fr.Entry.ItemCode = dlg.ResultItemCode;
                    fr.Entry.Description = dlg.ResultDescription;
                    fr.Entry.Material = dlg.ResultMaterial;
                    fr.Entry.SchClass = dlg.ResultSchClass;
                }

                FillFamilies();
                UpdateSymbolPreview();
                _status.Text = $"ASME Specification applied to {selectedRows.Count} family row(s)";
            }
        }

        void AutoFillAllAsmeSpecs()
        {
            FamiliesToSettings();
            var ask = MessageBox.Show(this,
                "Fill all family rows using family/type names and ASME standards (B16.9, B16.5, B16.11, B16.34, B36.10M)? Existing ASME fields will be overwritten.",
                "Auto-Fill ASME Specifications", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ask != DialogResult.Yes) return;

            foreach (var r in _fam)
                FamilyGuess.Fill(r.Entry, r.PartType, overwriteAsme: true);

            FillFamilies();
            UpdateSymbolPreview();
            _status.Text = $"All {_fam.Count} family rows populated with ASME standard descriptions";
        }

        public const string DonateWalletAddress = "TAkCFh3cQaGbt8BtixzUtLDGXu6UN8Hh9j";
        public const string SupportEmailAddress = "sadeghi.isaac@gmail.com";
        public const string SupportLinkedInUrl = "https://www.linkedin.com/in/eshaq-sadeghi/";

        public void SelectDonateTab()
        {
            foreach (TabPage tp in _tabs.TabPages)
            {
                if (tp.Text.StartsWith("Donate", StringComparison.OrdinalIgnoreCase))
                {
                    _tabs.SelectedTab = tp;
                    break;
                }
            }
        }

        void BuildDonateTab()
        {
            var page = new TabPage("Donate ♥") { BackColor = Color.FromArgb(248, 250, 252), Padding = new Padding(24) };

            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(32, 24, 32, 24),
                AutoScroll = true
            };

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 10
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            var lblHeader = new Label
            {
                Text = "Support, Donate & Contact  |  حمایت از توسعه و ارتباط با توسعه‌دهنده",
                Font = new Font("Segoe UI Semibold", 14F, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 12)
            };

            var lblFa = new Label
            {
                Text = "همکار و مهندس گرامی،\r\n" +
                       "این افزونه با هدف تسریع، استانداردسازی و خودکارسازی تولید نقشه‌های ایزومتریک لوله‌کشی (Piping Isometric)، جدول اقلام (MTO / Cut List)، خروجی استاندارد PCF و ابزارهای هوشمند مدل‌سازی سه‌بعدی در محیط Autodesk Revit توسعه یافته است.\r\n\r\n" +
                       "اگر این ابزار در پروژه‌های صنعتی، نفت، گاز، پتروشیمی و تأسیسات برای شما مفید بوده و در زمان مهندسی شما صرفه‌جویی کرده است، می‌توانید با حمایت مالی (Donate) ما را در توسعه قابلیت‌های پیشرفته‌تر، پشتیبانی از نسخه‌های جدید رویت و ارتقای مستمر الگوریتم‌های ترسیم همراهی کنید.",
                Font = new Font("Tahoma", 9.75F, FontStyle.Regular),
                ForeColor = Color.FromArgb(51, 65, 85),
                RightToLeft = RightToLeft.Yes,
                AutoSize = true,
                MaximumSize = new Size(880, 0),
                Margin = new Padding(0, 0, 0, 12)
            };

            var lblEn = new Label
            {
                Text = "If Piping ISO Suite has saved you engineering hours on your industrial piping projects, please consider supporting its ongoing development, maintenance, and new ISO/ASME features via TRON (TRC20 / TRX / USDT-TRC20) at the address below:",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                ForeColor = Color.FromArgb(71, 85, 105),
                AutoSize = true,
                MaximumSize = new Size(880, 0),
                Margin = new Padding(0, 0, 0, 14)
            };

            var walletBox = new Panel
            {
                Height = 84,
                Width = 860,
                BackColor = Color.FromArgb(241, 245, 249),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(16, 10, 16, 10),
                Margin = new Padding(0, 0, 0, 14)
            };

            var lblNet = new Label
            {
                Text = "Donation Wallet Address (TRON Network - TRC20 / USDT / TRX):",
                Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(14, 116, 144),
                Dock = DockStyle.Top,
                Height = 22
            };

            var rowPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };

            var txtAddr = new TextBox
            {
                Text = DonateWalletAddress,
                ReadOnly = true,
                Width = 430,
                Font = new Font("Consolas", 11.25F, FontStyle.Bold),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(15, 23, 42)
            };

            var lblCopyMsg = new Label
            {
                Text = "",
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 9.25F, FontStyle.Bold),
                ForeColor = Color.FromArgb(5, 150, 105),
                Padding = new Padding(8, 6, 0, 0)
            };

            var btnCopy = new Button
            {
                Text = "Copy Wallet Address",
                AutoSize = true,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(14, 116, 144),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(10, 0, 0, 0)
            };
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(DonateWalletAddress);
                    lblCopyMsg.Text = "✓ Wallet address copied to clipboard!";
                    _status.Text = "Donate address copied to clipboard: " + DonateWalletAddress;
                }
                catch
                {
                    txtAddr.SelectAll();
                    txtAddr.Copy();
                    lblCopyMsg.Text = "✓ Copied!";
                }
            };

            rowPanel.Controls.Add(txtAddr);
            rowPanel.Controls.Add(btnCopy);
            rowPanel.Controls.Add(lblCopyMsg);
            walletBox.Controls.Add(rowPanel);
            walletBox.Controls.Add(lblNet);

            // --- بنر رسمی حمایت شرکت ویستا فراز بام (Vista Faraz Bam Co.) ---
            var sponsorBox = new Panel
            {
                Height = 70,
                Width = 860,
                BackColor = Color.FromArgb(240, 249, 255),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(16, 10, 16, 10),
                Margin = new Padding(0, 0, 0, 14)
            };
            sponsorBox.Controls.Add(new Label
            {
                Text = "■ حمایت‌شده توسط شرکت ویستا فراز بام  |  Supported by Vista Faraz Bam Co.",
                Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161),
                Dock = DockStyle.Top,
                Height = 26
            });
            sponsorBox.Controls.Add(new Label
            {
                Text = "با تشکر از حمایت مهندسی و اجرایی شرکت ویستا فراز بام در توسعه ابزارهای بومی پایپینگ (PDMS / E3D / Revit)",
                Font = new Font("Tahoma", 9F, FontStyle.Regular),
                ForeColor = Color.FromArgb(51, 65, 85),
                Dock = DockStyle.Top,
                Height = 22
            });

            // --- بخش گزارش باگ، پیشنهادات و ارتباط با توسعه‌دهنده (Email & LinkedIn) ---
            var contactBox = new Panel
            {
                Height = 128,
                Width = 860,
                BackColor = Color.FromArgb(248, 250, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(16, 12, 16, 12),
                Margin = new Padding(0, 0, 0, 14)
            };

            var lblContactHdr = new Label
            {
                Text = "Bug Reports, Feature Requests & Developer Contact  |  گزارش باگ و ارتباط با من:",
                Font = new Font("Segoe UI Semibold", 9.75F, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 41, 59),
                Dock = DockStyle.Top,
                Height = 24
            };

            var emailRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };
            emailRow.Controls.Add(new Label { Text = "Email (Bug Reports & Feedback):", Width = 210, Padding = new Padding(0, 6, 0, 0), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold) });
            var txtEmail = new TextBox { Text = SupportEmailAddress, ReadOnly = true, Width = 310, Font = new Font("Consolas", 10F, FontStyle.Bold), BackColor = Color.White };
            var btnCopyEmail = new Button { Text = "Copy Email", AutoSize = true, Height = 28, Margin = new Padding(8, 0, 0, 0) };
            btnCopyEmail.Click += (s, e) =>
            {
                try { Clipboard.SetText(SupportEmailAddress); _status.Text = "Email copied to clipboard: " + SupportEmailAddress; } catch { }
            };
            var btnSendEmail = new Button { Text = "Send Email...", AutoSize = true, Height = 28, Margin = new Padding(6, 0, 0, 0) };
            btnSendEmail.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("mailto:" + SupportEmailAddress + "?subject=Piping%20ISO%20Feedback%20/%20Bug%20Report") { UseShellExecute = true }); } catch { }
            };
            emailRow.Controls.Add(txtEmail);
            emailRow.Controls.Add(btnCopyEmail);
            emailRow.Controls.Add(btnSendEmail);

            var linkedInRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };
            linkedInRow.Controls.Add(new Label { Text = "LinkedIn Profile:", Width = 210, Padding = new Padding(0, 6, 0, 0), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold) });
            var txtLinkedIn = new TextBox { Text = SupportLinkedInUrl, ReadOnly = true, Width = 310, Font = new Font("Consolas", 9.5F, FontStyle.Regular), BackColor = Color.White };
            var btnOpenLinkedIn = new Button
            {
                Text = "Open LinkedIn Profile",
                AutoSize = true,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(10, 102, 194),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                Margin = new Padding(8, 0, 0, 0)
            };
            btnOpenLinkedIn.FlatAppearance.BorderSize = 0;
            btnOpenLinkedIn.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo(SupportLinkedInUrl) { UseShellExecute = true }); } catch { }
            };
            var btnCopyLinkedIn = new Button { Text = "Copy Link", AutoSize = true, Height = 28, Margin = new Padding(6, 0, 0, 0) };
            btnCopyLinkedIn.Click += (s, e) =>
            {
                try { Clipboard.SetText(SupportLinkedInUrl); _status.Text = "LinkedIn URL copied to clipboard."; } catch { }
            };
            linkedInRow.Controls.Add(txtLinkedIn);
            linkedInRow.Controls.Add(btnOpenLinkedIn);
            linkedInRow.Controls.Add(btnCopyLinkedIn);

            contactBox.Controls.Add(linkedInRow);
            contactBox.Controls.Add(emailRow);
            contactBox.Controls.Add(lblContactHdr);

            var lblThanks = new Label
            {
                Text = "Thank you for your valuable engineering feedback and support!  |  از همراهی و حمایت ارزشمند شما صمیمانه سپاسگزاریم.",
                Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 118, 110),
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 0)
            };

            stack.Controls.Add(lblHeader);
            stack.Controls.Add(sponsorBox);
            stack.Controls.Add(lblFa);
            stack.Controls.Add(lblEn);
            stack.Controls.Add(walletBox);
            stack.Controls.Add(contactBox);
            stack.Controls.Add(lblThanks);

            card.Controls.Add(stack);
            page.Controls.Add(card);
            _tabs.TabPages.Add(page);
        }
    }
}
