using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using PipingIso.Core;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    public class AsmeAssistantForm : Form
    {
        private readonly FamilyEntry _entry;
        private ComboBox _cmbKind, _cmbSubType, _cmbEnd, _cmbFacing, _cmbSchClass, _cmbMaterial, _cmbStandard, _cmbValveTrim, _cmbRefSize;
        private TextBox _txtSkey, _txtItemCode, _txtPreview;
        private Label _lblDimInfo;
        private bool _updating;

        public string ResultDescription => _txtPreview.Text.Trim();
        public string ResultSkey => _txtSkey.Text.Trim();
        public string ResultKind => _cmbKind.Text.Trim();
        public string ResultEndType => _cmbEnd.Text.Trim();
        public string ResultItemCode => _txtItemCode.Text.Trim();
        public string ResultMaterial => AsmeAssistant.CleanMaterialName(_cmbMaterial.Text);
        public string ResultSchClass => _cmbSchClass.Text.Trim();

        public AsmeAssistantForm(FamilyEntry entry)
        {
            _entry = entry ?? new FamilyEntry();
            InitializeUi();
            LoadInitialGuess(false);
        }

        private void InitializeUi()
        {
            Text = $"ASME Specification & Description Assistant — {_entry.Family} : {_entry.Type}";
            Size = new Size(760, 680);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.FromArgb(248, 250, 252);

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14),
                ColumnCount = 2,
                RowCount = 12
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _cmbKind = CreateCombo(SkeyCatalog.Kinds.Where(k => !string.IsNullOrEmpty(k)).ToArray());
            _cmbSubType = CreateCombo();
            _cmbEnd = CreateCombo(new[] { "BW", "SW", "FL", "SC", "PL" });
            _cmbFacing = CreateCombo(new[] { "", "RF (Raised Face)", "FF (Flat Face)", "RTJ (Ring Type Joint)" });
            _cmbSchClass = CreateCombo();
            _cmbMaterial = CreateCombo();
            _cmbStandard = CreateCombo();
            _cmbValveTrim = CreateCombo(AsmeAssistant.ValveDesignOptions);
            _txtSkey = new TextBox { Width = 140 };
            _txtItemCode = new TextBox { Width = 220 };

            var skeyCodePanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            skeyCodePanel.Controls.Add(_txtSkey);
            skeyCodePanel.Controls.Add(new Label { Text = "   Item Code:", AutoSize = true, Padding = new Padding(4, 5, 4, 0) });
            skeyCodePanel.Controls.Add(_txtItemCode);

            _txtPreview = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                Height = 56,
                Font = new Font("Consolas", 10F, FontStyle.Bold),
                BackColor = Color.FromArgb(239, 246, 255),
                ForeColor = Color.FromArgb(30, 58, 138)
            };

            var tokenBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            tokenBar.Controls.Add(new Label { Text = "Insert Dynamic Token:", AutoSize = true, Padding = new Padding(0, 5, 6, 0) });
            tokenBar.Controls.Add(MakeTokenBtn("+ {ND} (Size)", " {ND}"));
            tokenBar.Controls.Add(MakeTokenBtn("+ {ANGLE} (Bend Deg)", " {ANGLE}"));
            tokenBar.Controls.Add(MakeTokenBtn("Reset from Fields", null));

            var refGroup = new GroupBox
            {
                Text = "ASME Dimensional Quick Reference (B36.10M / B16.9 / B16.5 / B16.10)",
                Dock = DockStyle.Fill,
                Height = 115,
                Padding = new Padding(10, 6, 10, 6)
            };
            var refTop = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, WrapContents = false };
            refTop.Controls.Add(new Label { Text = "Select Size (NPS / DN):", AutoSize = true, Padding = new Padding(0, 4, 6, 0) });
            _cmbRefSize = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
            foreach (var d in AsmeAssistant.StandardDimensions)
                _cmbRefSize.Items.Add($"{d.Nps}  (DN {d.Dn})");
            _cmbRefSize.SelectedIndex = 4; // 2" (DN 50)
            _cmbRefSize.SelectedIndexChanged += (_, _) => UpdateDimensionLookup();
            refTop.Controls.Add(_cmbRefSize);

            _lblDimInfo = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 8.75F),
                ForeColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(4, 4, 0, 0)
            };
            refGroup.Controls.Add(_lblDimInfo);
            refGroup.Controls.Add(refTop);

            AddRow(mainLayout, 0, "1. Component Kind:", _cmbKind);
            AddRow(mainLayout, 1, "2. ASME Sub-Type:", _cmbSubType);
            AddRow(mainLayout, 2, "3. End Connection:", _cmbEnd);
            AddRow(mainLayout, 3, "4. Flange Facing:", _cmbFacing);
            AddRow(mainLayout, 4, "5. Schedule / Class:", _cmbSchClass);
            AddRow(mainLayout, 5, "6. ASTM Material Grade:", _cmbMaterial);
            AddRow(mainLayout, 6, "7. ASME / API Standard:", _cmbStandard);
            AddRow(mainLayout, 7, "8. Valve Trim / Design:", _cmbValveTrim);
            AddRow(mainLayout, 8, "9. SKEY & Item Code:", skeyCodePanel);
            AddRow(mainLayout, 9, "10. Dynamic Tokens:", tokenBar);
            AddRow(mainLayout, 10, "Generated Description:\n(Editable for MTO/BOM)", _txtPreview);

            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
            mainLayout.Controls.Add(refGroup, 0, 11);
            mainLayout.SetColumnSpan(refGroup, 2);

            _cmbKind.SelectedIndexChanged += (_, _) => { if (!_updating) OnKindOrEndChanged(true); };
            _cmbSubType.SelectedIndexChanged += (_, _) => { if (!_updating) OnSubTypeChanged(); };
            _cmbEnd.SelectedIndexChanged += (_, _) => { if (!_updating) OnKindOrEndChanged(false); };
            _cmbFacing.TextChanged += (_, _) => UpdatePreview();
            _cmbSchClass.TextChanged += (_, _) => UpdatePreview();
            _cmbMaterial.TextChanged += (_, _) => UpdatePreview();
            _cmbStandard.TextChanged += (_, _) => UpdatePreview();
            _cmbValveTrim.TextChanged += (_, _) => UpdatePreview();

            var btnPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 50,
                Padding = new Padding(10, 8, 14, 8),
                BackColor = Color.FromArgb(241, 245, 249)
            };

            var btnApply = new Button
            {
                Text = "Apply to Selected Row(s)",
                DialogResult = DialogResult.OK,
                Width = 175,
                Height = 32,
                BackColor = Color.FromArgb(2, 132, 199),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
            };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90, Height = 32 };
            var btnAutoGuess = new Button { Text = "Auto-Detect from Revit Name", Width = 195, Height = 32 };
            btnAutoGuess.Click += (_, _) => LoadInitialGuess(true);

            btnPanel.Controls.Add(btnApply);
            btnPanel.Controls.Add(btnCancel);
            btnPanel.Controls.Add(btnAutoGuess);

            Controls.Add(mainLayout);
            Controls.Add(btnPanel);
            AcceptButton = btnApply;
            CancelButton = btnCancel;

            UpdateDimensionLookup();
        }

        private Button MakeTokenBtn(string label, string token)
        {
            var b = new Button { Text = label, AutoSize = true, Height = 26, Padding = new Padding(4, 0, 4, 0) };
            b.Click += (_, _) =>
            {
                if (token == null) UpdatePreview();
                else if (!_txtPreview.Text.Contains(token.Trim()))
                    _txtPreview.Text = _txtPreview.Text.TrimEnd() + token;
            };
            return b;
        }

        private void UpdateDimensionLookup()
        {
            int idx = _cmbRefSize.SelectedIndex;
            if (idx < 0 || idx >= AsmeAssistant.StandardDimensions.Length) return;
            var d = AsmeAssistant.StandardDimensions[idx];
            var inv = CultureInfo.InvariantCulture;
            _lblDimInfo.Text =
                $"Pipe OD (B36.10M): {d.OdMm.ToString("0.0", inv)} mm   |   SCH 40 Wall: {d.Sch40Thk.ToString("0.00", inv)} mm   |   SCH 80 Wall: {d.Sch80Thk.ToString("0.00", inv)} mm\n" +
                $"90° Elbow C-to-E (B16.9): {d.Elbow90LrMm.ToString("0", inv)} mm   |   Tee C-to-E (B16.9): {d.TeeCenterToEndMm.ToString("0", inv)} mm   |   Gate Valve F-to-F (B16.10 CL150): {d.GateValveFl150Mm.ToString("0", inv)} mm\n" +
                $"Flange CL150 OD (B16.5): {d.FlangeOd150Mm.ToString("0", inv)} mm   |   CL150 Bolting: {d.Bolts150}";
        }

        private void LoadInitialGuess(bool forceFromName)
        {
            _updating = true;
            var sug = AsmeAssistant.SuggestFromFamily(
                forceFromName ? "" : _entry.Kind,
                _entry.Family,
                _entry.Type,
                forceFromName ? "" : _entry.Skey);

            _cmbKind.Text = sug.Kind;
            PopulateDependentLists(sug.Kind, sug.EndConnection);

            _cmbSubType.Text = sug.SubType;
            _cmbEnd.Text = !forceFromName && !string.IsNullOrWhiteSpace(_entry.EndType) ? _entry.EndType : sug.EndConnection;
            // Map short facing codes to combo display text
            string face = sug.FacingOrTrim ?? "";
            if (face == "RF") face = "RF (Raised Face)";
            else if (face == "FF") face = "FF (Flat Face)";
            else if (face == "RTJ") face = "RTJ (Ring Type Joint)";
            _cmbFacing.Text = face;
            _cmbSchClass.Text = !forceFromName && !string.IsNullOrWhiteSpace(_entry.SchClass) ? _entry.SchClass : sug.SchOrClass;
            _cmbMaterial.Text = !forceFromName && !string.IsNullOrWhiteSpace(_entry.Material) && _entry.Material != "CS" ? _entry.Material : sug.MaterialGrade;
            _cmbStandard.Text = sug.AsmeStandard;
            _txtSkey.Text = sug.Skey;
            _txtItemCode.Text = !forceFromName && !string.IsNullOrWhiteSpace(_entry.ItemCode) ? _entry.ItemCode : sug.ItemCodePrefix;

            _updating = false;

            if (!forceFromName && !string.IsNullOrWhiteSpace(_entry.Description))
                _txtPreview.Text = _entry.Description;
            else
                UpdatePreview();
        }

        private void OnKindOrEndChanged(bool kindChanged)
        {
            _updating = true;
            string kind = _cmbKind.Text;

            if (kindChanged)
            {
                var subs = AsmeAssistant.GetSubTypes(kind);
                _cmbSubType.Items.Clear();
                foreach (var s in subs) _cmbSubType.Items.Add(s.subName);
                if (_cmbSubType.Items.Count > 0) _cmbSubType.SelectedIndex = 0;

                var firstSub = subs.FirstOrDefault();
                if (!string.IsNullOrEmpty(firstSub.defaultEnd)) _cmbEnd.Text = firstSub.defaultEnd;
                if (!string.IsNullOrEmpty(firstSub.defaultSkey))
                {
                    _txtSkey.Text = firstSub.defaultSkey;
                    _txtItemCode.Text = firstSub.defaultSkey;
                }
            }
            else
            {
                string sk = _txtSkey.Text.Trim();
                string end = _cmbEnd.Text.Trim();
                if (sk.Length >= 4 && end.Length == 2 && !sk.StartsWith("FL", StringComparison.OrdinalIgnoreCase))
                {
                    _txtSkey.Text = sk.Substring(0, sk.Length - 2) + end;
                    _txtItemCode.Text = _txtSkey.Text;
                }
            }

            PopulateDependentLists(kind, _cmbEnd.Text);
            _updating = false;
            UpdatePreview();
        }

        private void OnSubTypeChanged()
        {
            string kind = _cmbKind.Text;
            var subs = AsmeAssistant.GetSubTypes(kind);
            var match = subs.FirstOrDefault(x => x.subName == _cmbSubType.Text);
            if (!string.IsNullOrEmpty(match.subName))
            {
                _updating = true;
                if (!string.IsNullOrEmpty(match.defaultEnd)) _cmbEnd.Text = match.defaultEnd;
                if (!string.IsNullOrEmpty(match.defaultSkey))
                {
                    _txtSkey.Text = match.defaultSkey;
                    _txtItemCode.Text = match.defaultSkey;
                }
                PopulateDependentLists(kind, _cmbEnd.Text);
                _updating = false;
            }
            UpdatePreview();
        }

        private void PopulateDependentLists(string kind, string end)
        {
            string matGroup = AsmeAssistant.GetMaterialGroup(kind, end);
            _cmbMaterial.Items.Clear();
            if (AsmeAssistant.MaterialGradesByGroup.TryGetValue(matGroup, out var grades))
                _cmbMaterial.Items.AddRange(grades);
            if (_cmbMaterial.Items.Count > 0) _cmbMaterial.SelectedIndex = 0;

            _cmbSchClass.Items.Clear();
            if (kind is "Flange" or "Spectacle blind" || end == "FL")
                _cmbSchClass.Items.AddRange(AsmeAssistant.FlangeClasses);
            else if (end is "SW" or "SC" || kind is "Union" or "Coupling")
                _cmbSchClass.Items.AddRange(AsmeAssistant.ForgedRatings);
            else
                _cmbSchClass.Items.AddRange(AsmeAssistant.Schedules);
            if (_cmbSchClass.Items.Count > 0) _cmbSchClass.SelectedIndex = 0;

            _cmbStandard.Items.Clear();
            _cmbStandard.Items.AddRange(AsmeAssistant.GetStandardsFor(kind, end));
            if (_cmbStandard.Items.Count > 0) _cmbStandard.SelectedIndex = 0;

            bool isFlanged = kind is "Flange" or "Spectacle blind" || end == "FL";
            _cmbFacing.Enabled = isFlanged;
            if (!isFlanged) _cmbFacing.Text = "";
            else if (string.IsNullOrWhiteSpace(_cmbFacing.Text)) _cmbFacing.Text = "RF (Raised Face)";

            bool isValve = kind is "Valve" or "Safety valve" or "Control valve";
            _cmbValveTrim.Enabled = isValve;
            if (!isValve) _cmbValveTrim.Text = "";
        }

        private void UpdatePreview()
        {
            if (_updating) return;
            var spec = new AsmeSpecSuggestion
            {
                Kind = _cmbKind.Text,
                SubType = _cmbSubType.Text,
                EndConnection = _cmbEnd.Text,
                FacingOrTrim = _cmbFacing.Text,
                SchOrClass = _cmbSchClass.Text,
                MaterialGrade = _cmbMaterial.Text,
                AsmeStandard = _cmbStandard.Text,
                Skey = _txtSkey.Text
            };
            _txtPreview.Text = AsmeAssistant.BuildDescription(spec, _cmbValveTrim.Text);
        }

        private static ComboBox CreateCombo(string[] items = null)
        {
            var c = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
            if (items != null) c.Items.AddRange(items);
            return c;
        }

        private static void AddRow(TableLayoutPanel panel, int row, string labelText, Control ctrl)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var lbl = new Label
            {
                Text = labelText,
                AutoSize = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Top,
                Margin = new Padding(0, 6, 0, 0)
            };
            panel.Controls.Add(lbl, 0, row);
            panel.Controls.Add(ctrl, 1, row);
        }
    }
}
