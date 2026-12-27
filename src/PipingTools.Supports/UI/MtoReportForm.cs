using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Material Take-Off (MTO) Report window grouped by Pipe Line Number.
    /// Shows exact Structural Profile cut lengths (mm/m), Plates, Hollow Trunnion Pipes,
    /// Hardware counts, Steel & Concrete Weights (kg), live Model Scanning, and Excel CSV export.
    /// </summary>
    public class MtoReportForm : Form
    {
        private readonly IHostBridge _host;
        private readonly SupportMtoLedger _ledger;
        private readonly string _targetZone;
        private readonly string _initialActiveLine;
        private readonly Func<SupportMtoRecord> _currentPreviewFactory;

        private ComboBox _cmbScanScope;
        private ComboBox _cmbLineFilter;
        private DataGridView _gridSummary;
        private DataGridView _gridDetailed;
        private DataGridView _gridLineTotals;
        private Label _lblTotals;
        private Label _lblScanStatus;
        private bool _suppressFilterEvent;

        public MtoReportForm(IHostBridge host, SupportMtoLedger ledger, string targetZone,
            Func<SupportMtoRecord> currentPreviewFactory, string activePipeLine = "")
        {
            _host = host;
            _ledger = ledger;
            _targetZone = (targetZone ?? "").Trim();
            _initialActiveLine = (activePipeLine ?? "").Trim();
            _currentPreviewFactory = currentPreviewFactory;

            InitializeUi();

            // When connected to PDMS / E3D / Revit, immediately sync from the live model on load
            // so deleted supports and lines from other projects are automatically purged.
            if (_host != null && _host.IsConnected)
            {
                Shown += (s, e) => PerformLiveModelScan(false, _initialActiveLine);
            }
            else
            {
                RefreshAllGrids(true, _initialActiveLine);
            }
        }

        /// <summary>
        /// Refreshes the open MTO window to match a newly selected Pipe Line and resyncs from the live model.
        /// </summary>
        public void SyncForActiveLine(string activePipeLine)
        {
            if (_host != null && _host.IsConnected)
                PerformLiveModelScan(false, (activePipeLine ?? "").Trim());
            else
                RefreshAllGrids(true, (activePipeLine ?? "").Trim());
        }

        private void InitializeUi()
        {
            Text = "Pipe Support MTO Report (Per Line) — " + (_host != null ? _host.HostName : "");
            Size = new Size(1120, 700);
            MinimumSize = new Size(900, 520);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9F);

            // Top Toolbar
            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 46,
                Padding = new Padding(8, 7, 8, 6),
                BackColor = Color.FromArgb(240, 244, 250),
                WrapContents = false
            };

            topBar.Controls.Add(new Label
            {
                Text = "Pipe Line:",
                AutoSize = true,
                Padding = new Padding(0, 6, 4, 0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            });

            _cmbLineFilter = new ComboBox
            {
                Width = 215,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbLineFilter.SelectedIndexChanged += (s, e) =>
            {
                if (!_suppressFilterEvent) RefreshAllGrids(false);
            };
            topBar.Controls.Add(_cmbLineFilter);

            topBar.Controls.Add(new Label
            {
                Text = "Scope:",
                AutoSize = true,
                Padding = new Padding(6, 6, 2, 0),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            });

            _cmbScanScope = new ComboBox
            {
                Width = 155,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Enabled = _host != null && _host.IsConnected
            };
            string zoneLabel = string.IsNullOrEmpty(_targetZone) ? "(All Zones)" : _targetZone;
            _cmbScanScope.Items.Add(zoneLabel);
            if (!string.Equals(zoneLabel, "(All Zones)", StringComparison.OrdinalIgnoreCase))
                _cmbScanScope.Items.Add("(All Zones)");
            _cmbScanScope.SelectedIndex = 0;
            topBar.Controls.Add(_cmbScanScope);

            var btnScan = new Button
            {
                Text = "Scan Live Model",
                Width = 128,
                Height = 29,
                BackColor = Color.FromArgb(0, 102, 204),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Enabled = _host != null && _host.IsConnected
            };
            btnScan.Click += OnScanModelClick;
            topBar.Controls.Add(btnScan);

            var btnAddPreview = new Button { Text = "+ Add Preview", Width = 108, Height = 29 };
            btnAddPreview.Click += OnAddPreviewClick;
            topBar.Controls.Add(btnAddPreview);

            var btnExportSummary = new Button
            {
                Text = "Export Summary CSV",
                Width = 136,
                Height = 29,
                BackColor = Color.FromArgb(22, 130, 62),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            btnExportSummary.Click += OnExportSummaryClick;
            topBar.Controls.Add(btnExportSummary);

            var btnExportDetail = new Button { Text = "Export Detailed CSV", Width = 132, Height = 29 };
            btnExportDetail.Click += OnExportDetailedClick;
            topBar.Controls.Add(btnExportDetail);

            var btnClear = new Button { Text = "Clear", Width = 60, Height = 29 };
            btnClear.Click += (s, e) =>
            {
                if (MessageBox.Show("Clear all recorded MTO entries in this ledger?", "Clear MTO",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    _ledger.Clear();
                    RefreshAllGrids(true);
                }
            };
            topBar.Controls.Add(btnClear);

            _lblScanStatus = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                BackColor = Color.FromArgb(232, 244, 236),
                ForeColor = Color.FromArgb(20, 90, 45),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                Text = _host != null && _host.IsConnected
                    ? "Syncing with live model..."
                    : "Standalone mode — showing local MTO ledger."
            };

            // Tabs
            var tabs = new TabControl { Dock = DockStyle.Fill };

            var tabSummary = new TabPage("1. MTO Summary by Line & Profile / Item");
            _gridSummary = CreateGrid();
            _gridSummary.Columns.Add("Line", "Line Number");
            _gridSummary.Columns.Add("Category", "Category");
            _gridSummary.Columns.Add("ItemCode", "Profile / Item");
            _gridSummary.Columns.Add("Spec", "Specification / Size");
            _gridSummary.Columns.Add("Matl", "Matl");
            _gridSummary.Columns.Add("Qty", "Qty");
            _gridSummary.Columns.Add("LenM", "Total Length (m)");
            _gridSummary.Columns.Add("WtKg", "Total Weight (kg)");
            tabSummary.Controls.Add(_gridSummary);

            var tabDetailed = new TabPage("2. Detailed Cut-List per Support");
            _gridDetailed = CreateGrid();
            _gridDetailed.Columns.Add("Line", "Line Number");
            _gridDetailed.Columns.Add("NPS", "Pipe NPS");
            _gridDetailed.Columns.Add("Tag", "Support Tag");
            _gridDetailed.Columns.Add("Std", "Std");
            _gridDetailed.Columns.Add("Cat", "Category");
            _gridDetailed.Columns.Add("Item", "Profile / Item");
            _gridDetailed.Columns.Add("Spec", "Specification");
            _gridDetailed.Columns.Add("Matl", "Matl");
            _gridDetailed.Columns.Add("CutMm", "Cut Length (mm)");
            _gridDetailed.Columns.Add("WtKg", "Weight (kg)");
            tabDetailed.Controls.Add(_gridDetailed);

            var tabLineTotals = new TabPage("3. Executive Totals per Pipe Line");
            _gridLineTotals = CreateGrid();
            _gridLineTotals.Columns.Add("Line", "Line Number");
            _gridLineTotals.Columns.Add("Supports", "Supports");
            _gridLineTotals.Columns.Add("ProfM", "Profiles (m)");
            _gridLineTotals.Columns.Add("PipeM", "Trunnion Pipe (m)");
            _gridLineTotals.Columns.Add("Plates", "Plates (pcs)");
            _gridLineTotals.Columns.Add("Hardware", "Hardware (pcs)");
            _gridLineTotals.Columns.Add("SteelKg", "Steel Weight (kg)");
            _gridLineTotals.Columns.Add("ConcKg", "Concrete Weight (kg)");
            tabLineTotals.Controls.Add(_gridLineTotals);

            tabs.TabPages.Add(tabSummary);
            tabs.TabPages.Add(tabDetailed);
            tabs.TabPages.Add(tabLineTotals);

            _lblTotals = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                BorderStyle = BorderStyle.Fixed3D,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 65, 130)
            };

            Controls.Add(tabs);
            Controls.Add(_lblScanStatus);
            Controls.Add(topBar);
            Controls.Add(_lblTotals);
        }

        private static DataGridView CreateGrid()
        {
            return new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false,
                BackgroundColor = Color.White,
                AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(247, 250, 255) }
            };
        }

        private void OnScanModelClick(object sender, EventArgs e)
        {
            PerformLiveModelScan(true, null);
        }

        private void PerformLiveModelScan(bool showPopup, string preferredLine)
        {
            if (_host == null || !_host.IsConnected) return;
            Cursor oldCursor = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                string scope = _cmbScanScope != null && _cmbScanScope.SelectedItem != null
                    ? _cmbScanScope.SelectedItem.ToString()
                    : _targetZone;
                string msg;
                var scanned = _host.ScanModelSupportsForMto(scope, out msg);

                // Always replace ledger with live scan results (even if 0 supports remain)
                // so deleted supports & old projects NEVER linger in the MTO report!
                if (scanned != null)
                {
                    _ledger.ReplaceAll(scanned);
                }

                if (_lblScanStatus != null)
                {
                    _lblScanStatus.Text = msg;
                    bool hasErr = msg != null && (msg.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                  msg.IndexOf("No MTO scan output", StringComparison.OrdinalIgnoreCase) >= 0);
                    _lblScanStatus.BackColor = hasErr ? Color.FromArgb(254, 236, 236) : Color.FromArgb(232, 244, 236);
                    _lblScanStatus.ForeColor = hasErr ? Color.FromArgb(165, 25, 25) : Color.FromArgb(20, 90, 45);
                }

                RefreshAllGrids(true, preferredLine);
                if (showPopup)
                    MessageBox.Show(msg, "Live Model MTO Scan", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                Cursor = oldCursor;
            }
        }

        private void OnAddPreviewClick(object sender, EventArgs e)
        {
            if (_currentPreviewFactory == null) return;
            var rec = _currentPreviewFactory();
            if (rec != null)
            {
                _ledger.AddOrReplace(rec);
                RefreshAllGrids(true, rec.LineNumber);
            }
        }

        private void OnExportSummaryClick(object sender, EventArgs e)
        {
            string filter = GetSelectedFilter();
            using (var sfd = new SaveFileDialog())
            {
                sfd.Filter = "Excel CSV (*.csv)|*.csv";
                sfd.FileName = "VFR_PipeSupport_MTO_Summary.csv";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    SupportMtoEngine.ExportSummaryCsv(sfd.FileName, _ledger.Records, filter);
                    MessageBox.Show("Exported MTO Summary to:\r\n" + sfd.FileName, "CSV Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void OnExportDetailedClick(object sender, EventArgs e)
        {
            string filter = GetSelectedFilter();
            using (var sfd = new SaveFileDialog())
            {
                sfd.Filter = "Excel CSV (*.csv)|*.csv";
                sfd.FileName = "VFR_PipeSupport_MTO_Detailed.csv";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    SupportMtoEngine.ExportDetailedCsv(sfd.FileName, _ledger.Records, filter);
                    MessageBox.Show("Exported Detailed Cut-List to:\r\n" + sfd.FileName, "CSV Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private string GetSelectedFilter()
        {
            return _cmbLineFilter.SelectedItem != null ? _cmbLineFilter.SelectedItem.ToString() : "(All Lines)";
        }

        private void RefreshAllGrids(bool rebuildFilter = true, string preferredLine = null)
        {
            if (rebuildFilter)
            {
                _suppressFilterEvent = true;
                try
                {
                    string prev = GetSelectedFilter();
                    var lines = new List<string>();
                    foreach (var r in _ledger.Records)
                    {
                        if (!string.IsNullOrEmpty(r.LineNumber) && !lines.Contains(r.LineNumber))
                            lines.Add(r.LineNumber);
                    }
                    lines.Sort(StringComparer.OrdinalIgnoreCase);

                    _cmbLineFilter.Items.Clear();
                    _cmbLineFilter.Items.Add("(All Lines)");
                    foreach (var ln in lines) _cmbLineFilter.Items.Add(ln);

                    // Prefer active selected pipe line when available in live model
                    string target = !string.IsNullOrEmpty(preferredLine) ? preferredLine : prev;
                    int matchIdx = -1;
                    if (!string.IsNullOrEmpty(target) && !string.Equals(target, "(All Lines)", StringComparison.OrdinalIgnoreCase))
                    {
                        for (int i = 1; i < _cmbLineFilter.Items.Count; i++)
                        {
                            string item = _cmbLineFilter.Items[i].ToString();
                            if (string.Equals(item, target, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(item.TrimStart('/'), target.TrimStart('/'), StringComparison.OrdinalIgnoreCase))
                            {
                                matchIdx = i;
                                break;
                            }
                        }
                    }

                    if (matchIdx >= 0) _cmbLineFilter.SelectedIndex = matchIdx;
                    else _cmbLineFilter.SelectedIndex = 0;
                }
                finally
                {
                    _suppressFilterEvent = false;
                }
            }

            string filter = GetSelectedFilter();
            bool hasFilter = !string.Equals(filter, "(All Lines)", StringComparison.OrdinalIgnoreCase);

            // Tab 1: Summary by Line & Profile/Item
            _gridSummary.Rows.Clear();
            var summaryRows = SupportMtoEngine.SummarizeByLineAndItem(_ledger.Records, filter);
            double sumProfileM = 0, sumPipeM = 0, sumSteelKg = 0, sumConcKg = 0;
            foreach (var r in summaryRows)
            {
                _gridSummary.Rows.Add(
                    r.LineNumber,
                    r.Category.ToString(),
                    r.ItemCode,
                    r.Specification,
                    r.MaterialCode,
                    r.TotalPieces,
                    r.TotalLengthM.ToString("0.000", CultureInfo.InvariantCulture),
                    r.TotalWeightKg.ToString("0.00", CultureInfo.InvariantCulture));

                if (r.Category == MtoItemCategory.StructuralProfile) sumProfileM += r.TotalLengthM;
                else if (r.Category == MtoItemCategory.PipeTrunnion) sumPipeM += r.TotalLengthM;
                if (r.Category == MtoItemCategory.Concrete) sumConcKg += r.TotalWeightKg;
                else sumSteelKg += r.TotalWeightKg;
            }

            // Tab 2: Detailed per Support
            _gridDetailed.Rows.Clear();
            int supportCount = 0;
            foreach (var rec in _ledger.Records)
            {
                if (hasFilter && !string.Equals(rec.LineNumber, filter, StringComparison.OrdinalIgnoreCase))
                    continue;
                supportCount++;
                foreach (var it in rec.Items)
                {
                    _gridDetailed.Rows.Add(
                        rec.LineNumber,
                        rec.PipeNps,
                        rec.SupportTag,
                        rec.StandardCode,
                        it.Category.ToString(),
                        it.ItemCode,
                        it.Specification,
                        it.MaterialCode,
                        it.LengthMm.ToString("0.#", CultureInfo.InvariantCulture),
                        it.TotalWeightKg.ToString("0.00", CultureInfo.InvariantCulture));
                }
            }

            // Tab 3: Executive Totals per Line (respects active Pipe Line filter)
            _gridLineTotals.Rows.Clear();
            var lineTotals = SupportMtoEngine.SummarizeLineTotals(_ledger.Records, filter);
            foreach (var lt in lineTotals)
            {
                _gridLineTotals.Rows.Add(
                    lt.LineNumber,
                    lt.SupportCount,
                    lt.StructuralProfileM.ToString("0.000", CultureInfo.InvariantCulture),
                    lt.TrunnionPipeM.ToString("0.000", CultureInfo.InvariantCulture),
                    lt.PlatePieces,
                    lt.HardwarePieces,
                    lt.SteelWeightKg.ToString("0.00", CultureInfo.InvariantCulture),
                    lt.ConcreteWeightKg.ToString("0.00", CultureInfo.InvariantCulture));
            }

            _lblTotals.Text = string.Format(CultureInfo.InvariantCulture,
                "Scope: {0}  |  Supports: {1}  |  Structural Profiles: {2:0.00} m  |  Trunnion Pipes: {3:0.00} m  |  Total Steel: {4:0.00} kg  |  Concrete: {5:0.00} kg",
                filter, supportCount, sumProfileM, sumPipeM, sumSteelKg, sumConcKg);
        }
    }
}
