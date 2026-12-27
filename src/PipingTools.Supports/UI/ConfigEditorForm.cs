using System;
using System.Drawing;
using System.Windows.Forms;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.UI
{
    public class ConfigEditorForm : Form
    {
        private readonly SupportConfig _config;
        private readonly string _configPath;

        private TextBox _txtSite;
        private TextBox _txtZone;
        private TextBox _txtAttaSpref;
        private ComboBox _cmbAttaType;
        private CheckBox _chkUseGensec;
        private CheckBox _chkFallbackBox;
        private CheckBox _chkAlwaysExtr;
        private DataGridView _gridProfiles;

        public ConfigEditorForm(SupportConfig config, string configPath)
        {
            _config = config;
            _configPath = configPath;
            InitializeUi();
            LoadValues();
        }

        private void InitializeUi()
        {
            Text = "Catalog & SPREF Settings (SupportConfig.json)";
            Size = new Size(640, 560);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(560, 480);
            Font = new Font("Segoe UI", 9F);

            var topPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 190,
                ColumnCount = 2,
                Padding = new Padding(10),
                AutoSize = false
            };
            topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
            topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _txtSite = new TextBox { Dock = DockStyle.Fill };
            _txtZone = new TextBox { Dock = DockStyle.Fill };
            _txtAttaSpref = new TextBox { Dock = DockStyle.Fill };
            _cmbAttaType = new ComboBox { Dock = DockStyle.Left, Width = 140, DropDownStyle = ComboBoxStyle.DropDown };
            _cmbAttaType.Items.AddRange(new object[] { "CCCC", "CCTA", "CCNN", "FLOW" });
            _chkUseGensec = new CheckBox { Text = "Use GENSEC instead of SCTN in AVEVA E3D", AutoSize = true };
            _chkFallbackBox = new CheckBox { Text = "Auto-create REAL 3D extruded profile (L-Angle / U-Channel / H-Beam) if SPREF missing", AutoSize = true };
            _chkAlwaysExtr = new CheckBox { Text = "Always use real 3D extruded profiles (skip project catalog SPREF lookup)", AutoSize = true };

            AddRow(topPanel, 0, "Default Support SITE:", _txtSite);
            AddRow(topPanel, 1, "Default Support ZONE:", _txtZone);
            AddRow(topPanel, 2, "Isodraft ATTA SPREF:", _txtAttaSpref);
            AddRow(topPanel, 3, "ATTA Type (ATTY):", _cmbAttaType);
            topPanel.Controls.Add(_chkUseGensec, 1, 4);
            topPanel.Controls.Add(_chkFallbackBox, 1, 5);
            topPanel.Controls.Add(_chkAlwaysExtr, 1, 6);

            var lblGrid = new Label
            {
                Text = "Page 3 Profile Symbol -> PDMS / E3D Catalog SPREF Mapping (A3..A25, C10..C30, H10..H30):",
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(10, 4, 10, 0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            _gridProfiles = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = true,
                AllowUserToDeleteRows = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false,
                BackgroundColor = SystemColors.Window
            };
            _gridProfiles.Columns.Add("Symbol", "PDF Symbol");
            _gridProfiles.Columns.Add("Designation", "Standard Size (Page 3)");
            _gridProfiles.Columns.Add("Spref", "PDMS / E3D Catalog SPREF");
            _gridProfiles.Columns[0].FillWeight = 20;
            _gridProfiles.Columns[1].FillWeight = 32;
            _gridProfiles.Columns[1].ReadOnly = true;
            _gridProfiles.Columns[2].FillWeight = 48;

            var btnPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 46,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(10, 8, 10, 8)
            };

            var btnSave = new Button { Text = "Save Settings", Width = 115, Height = 30 };
            var btnCancel = new Button { Text = "Cancel", Width = 90, Height = 30 };
            var btnReset = new Button { Text = "Reset Defaults", Width = 110, Height = 30 };

            btnSave.Click += OnSaveClick;
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            btnReset.Click += (s, e) =>
            {
                var def = new SupportConfig();
                _config.DefaultSiteName = def.DefaultSiteName;
                _config.DefaultZoneName = def.DefaultZoneName;
                _config.AttaSpref = def.AttaSpref;
                _config.AttaType = def.AttaType;
                _config.UseGensecForE3d = def.UseGensecForE3d;
                _config.FallbackBoxWhenSprefMissing = def.FallbackBoxWhenSprefMissing;
                _config.AlwaysUseExtrudedProfiles = def.AlwaysUseExtrudedProfiles;
                _config.ProfileSprefMap = def.ProfileSprefMap;
                LoadValues();
            };

            btnPanel.Controls.Add(btnCancel);
            btnPanel.Controls.Add(btnSave);
            btnPanel.Controls.Add(btnReset);

            Controls.Add(_gridProfiles);
            Controls.Add(lblGrid);
            Controls.Add(topPanel);
            Controls.Add(btnPanel);
        }

        private static void AddRow(TableLayoutPanel panel, int row, string label, Control ctrl)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
            panel.Controls.Add(lbl, 0, row);
            panel.Controls.Add(ctrl, 1, row);
        }

        private void LoadValues()
        {
            _txtSite.Text = _config.DefaultSiteName;
            _txtZone.Text = _config.DefaultZoneName;
            _txtAttaSpref.Text = _config.AttaSpref;
            _cmbAttaType.Text = _config.AttaType;
            _chkUseGensec.Checked = _config.UseGensecForE3d;
            _chkFallbackBox.Checked = _config.FallbackBoxWhenSprefMissing;
            _chkAlwaysExtr.Checked = _config.AlwaysUseExtrudedProfiles;

            _gridProfiles.Rows.Clear();
            foreach (var prof in StructuralProfileTable.All)
            {
                string spref = _config.ResolveProfileSpref(prof.Symbol);
                _gridProfiles.Rows.Add(prof.Symbol, prof.Designation, spref);
            }
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            _config.DefaultSiteName = _txtSite.Text.Trim();
            _config.DefaultZoneName = _txtZone.Text.Trim();
            _config.AttaSpref = _txtAttaSpref.Text.Trim();
            _config.AttaType = _cmbAttaType.Text.Trim();
            _config.UseGensecForE3d = _chkUseGensec.Checked;
            _config.FallbackBoxWhenSprefMissing = _chkFallbackBox.Checked;
            _config.AlwaysUseExtrudedProfiles = _chkAlwaysExtr.Checked;

            _config.ProfileSprefMap.Clear();
            foreach (DataGridViewRow row in _gridProfiles.Rows)
            {
                if (row.IsNewRow) continue;
                string sym = row.Cells[0].Value != null ? row.Cells[0].Value.ToString().Trim() : "";
                string spref = row.Cells[2].Value != null ? row.Cells[2].Value.ToString().Trim() : "";
                if (!string.IsNullOrEmpty(sym) && !string.IsNullOrEmpty(spref))
                    _config.ProfileSprefMap[sym.ToUpperInvariant()] = spref;
            }

            try
            {
                if (!string.IsNullOrEmpty(_configPath))
                    _config.Save(_configPath);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error saving configuration: " + ex.Message, "Save Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
