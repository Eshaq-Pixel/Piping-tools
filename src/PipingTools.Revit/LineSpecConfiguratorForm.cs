using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using PipingIso.Core;

namespace PipingIso.Revit
{
    public class LineSpecConfiguratorForm : Form
    {
        private ComboBox _cmbSize;
        private ComboBox _cmbService;
        private ComboBox _cmbJointType;
        private ComboBox _cmbMaterial;
        private ComboBox _cmbRating;
        private ComboBox _cmbGasket;
        private ComboBox _cmbInsulation;
        private ComboBox _cmbNamingPattern;
        private TextBox _txtSeqNum;
        private TextBox _txtFormattedLineTag;
        private TextBox _txtPipeSpecCode;
        private TextBox _txtGasketDescription;
        private TextBox _txtFullLineDescription;
        private Label _lblPreviewBanner;
        private List<LineInfo> _targetLines;
        private ProjectSettings _settings;
        private Action _onAppliedCallback;

        public LineSpecConfiguratorForm(List<LineInfo> lines, ProjectSettings settings, Action onAppliedCallback = null)
        {
            _targetLines = lines ?? new List<LineInfo>();
            _settings = settings ?? new ProjectSettings();
            _onAppliedCallback = onAppliedCallback;

            InitializeFormUi();
            PopulateDefaults();
            UpdateFormattedTagAndDescriptions();
        }

        private void InitializeFormUi()
        {
            Text = "سیستم تنظیم هوشمند شماره خط و مشخصات فنی (Piping Line Tag & Technical Spec Configurator)";
            Width = 980;
            Height = 720;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(238, 244, 251);
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);

            // Header Banner with CAD Dark Glassmorphism
            var pnlHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 74,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(16, 12, 16, 10)
            };
            ManagerForm.AttachGlassPanelPaint(
                pnlHeader,
                Color.FromArgb(20, 32, 56),
                Color.FromArgb(11, 18, 33),
                Color.FromArgb(30, 58, 138),
                Color.FromArgb(56, 189, 248));

            var lblHeaderTitle = new Label
            {
                Text = "تنظیمات پیشرفته مشخصات لوله‌کشی و شماره خط (Piping Spec & Tag Generator)",
                ForeColor = Color.FromArgb(56, 189, 248),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI Semibold", 11.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 12)
            };

            var lblHeaderSub = new Label
            {
                Text = "تنظیمات اتصالات (Butt Weld, Socket Weld, Threaded)، جنس لوله، کلاس فشار و تعیین نوع دقیق گسکت (Gasket Spec)",
                ForeColor = Color.FromArgb(203, 213, 225),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.8F, FontStyle.Regular),
                AutoSize = true,
                Location = new Point(16, 38)
            };

            pnlHeader.Controls.Add(lblHeaderTitle);
            pnlHeader.Controls.Add(lblHeaderSub);
            Controls.Add(pnlHeader);

            // Main Layout Container
            var mainTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(12),
                BackColor = Color.FromArgb(236, 243, 251)
            };
            mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            Controls.Add(mainTable);

            // Left Group: Technical Parameter Selection (Glassmorphic Card)
            var grpParameters = new GroupBox
            {
                Text = "پارامترهای فنی لوله‌کشی (Piping Technical Parameters)",
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                BackColor = Color.FromArgb(247, 251, 255),
                Padding = new Padding(10)
            };

            var paramGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 9,
                Padding = new Padding(8, 6, 8, 6),
                BackColor = Color.FromArgb(245, 250, 255)
            };
            ManagerForm.AttachGlassPanelPaint(
                paramGrid,
                Color.FromArgb(252, 254, 255),
                Color.FromArgb(233, 243, 253),
                Color.FromArgb(191, 212, 235),
                Color.FromArgb(56, 189, 248));
            paramGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165F));
            paramGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            void AddRow(int row, string labelText, Control ctrl)
            {
                paramGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
                var lbl = new Label
                {
                    Text = labelText,
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 8.8F, FontStyle.Regular),
                    ForeColor = Color.FromArgb(30, 41, 59)
                };
                ctrl.Dock = DockStyle.Fill;
                ctrl.Margin = new Padding(0, 4, 0, 4);
                paramGrid.Controls.Add(lbl, 0, row);
                paramGrid.Controls.Add(ctrl, 1, row);
            }

            _cmbSize = CreateComboBox();
            _cmbService = CreateComboBox();
            _cmbJointType = CreateComboBox();
            _cmbMaterial = CreateComboBox();
            _cmbRating = CreateComboBox();
            _cmbGasket = CreateComboBox();
            _cmbInsulation = CreateComboBox();
            _txtSeqNum = new TextBox { Text = "001", Font = new Font("Segoe UI", 9F), BackColor = Color.FromArgb(252, 254, 255) };
            _txtSeqNum.TextChanged += (s, e) => UpdateFormattedTagAndDescriptions();

            _cmbNamingPattern = CreateComboBox();

            AddRow(0, "سایز اسمی (Nominal Size):", _cmbSize);
            AddRow(1, "کد سرویس سیال (Service):", _cmbService);
            AddRow(2, "نوع اتصال (Joint Type):", _cmbJointType);
            AddRow(3, "جنس لوله (Pipe Material):", _cmbMaterial);
            AddRow(4, "کلاس فشار (Class / Rating):", _cmbRating);
            AddRow(5, "نوع گسکت (Gasket Type):", _cmbGasket);
            AddRow(6, "کلاس عایق (Insulation):", _cmbInsulation);
            AddRow(7, "شماره ردیف (Sequence No):", _txtSeqNum);
            AddRow(8, "الگوی نام‌گذاری (Pattern):", _cmbNamingPattern);

            grpParameters.Controls.Add(paramGrid);
            mainTable.Controls.Add(grpParameters, 0, 0);

            // Right Group: Live Preview & Generated Spec (Glassmorphic Card)
            var grpPreview = new GroupBox
            {
                Text = "پیش‌نمایش خروجی و مشخصات فنی (Output Preview & MTO Spec)",
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                BackColor = Color.FromArgb(247, 251, 255),
                Padding = new Padding(10)
            };

            var pnlRightInner = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(8),
                BackColor = Color.FromArgb(245, 250, 255)
            };
            ManagerForm.AttachGlassPanelPaint(
                pnlRightInner,
                Color.FromArgb(252, 254, 255),
                Color.FromArgb(233, 243, 253),
                Color.FromArgb(191, 212, 235),
                Color.FromArgb(16, 185, 129));

            _lblPreviewBanner = new Label
            {
                Dock = DockStyle.Top,
                Height = 48,
                BackColor = Color.FromArgb(224, 242, 254),
                ForeColor = Color.FromArgb(3, 105, 161),
                Font = new Font("Consolas", 11.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                BorderStyle = BorderStyle.FixedSingle,
                Text = "100-P-150CS-BW-SWG-H50-001"
            };

            var lblTagHeader = new Label { Text = "شماره خط تولیدشده (Generated Line Number Tag):", Dock = DockStyle.Top, Height = 22, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
            _txtFormattedLineTag = new TextBox { Dock = DockStyle.Top, Height = 28, Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42), BackColor = Color.FromArgb(252, 254, 255) };
            _txtFormattedLineTag.TextChanged += (s, e) => _lblPreviewBanner.Text = _txtFormattedLineTag.Text;

            var lblSpecHeader = new Label { Text = "کد مشخصات فنی لوله‌کشی (Pipe Spec Code):", Dock = DockStyle.Top, Height = 22, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), Padding = new Padding(0, 4, 0, 0) };
            _txtPipeSpecCode = new TextBox { Dock = DockStyle.Top, Height = 28, Font = new Font("Segoe UI", 9F), ReadOnly = true, BackColor = Color.FromArgb(248, 251, 255) };

            var lblGasketHeader = new Label { Text = "مشخصات فنی گسکت برای MTO / BOM (Gasket Spec):", Dock = DockStyle.Top, Height = 22, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), Padding = new Padding(0, 4, 0, 0) };
            _txtGasketDescription = new TextBox { Dock = DockStyle.Top, Height = 64, Multiline = true, Font = new Font("Segoe UI", 8.8F), ReadOnly = true, BackColor = Color.FromArgb(248, 251, 255), ScrollBars = ScrollBars.Vertical };

            var lblFullDescHeader = new Label { Text = "خلاصه مشخصات فنی سیستم (Full Technical Summary):", Dock = DockStyle.Top, Height = 22, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), Padding = new Padding(0, 4, 0, 0) };
            _txtFullLineDescription = new TextBox { Dock = DockStyle.Fill, Multiline = true, Font = new Font("Segoe UI", 8.8F), ReadOnly = true, BackColor = Color.FromArgb(248, 251, 255), ScrollBars = ScrollBars.Vertical };

            pnlRightInner.Controls.Add(_txtFullLineDescription);
            pnlRightInner.Controls.Add(lblFullDescHeader);
            pnlRightInner.Controls.Add(_txtGasketDescription);
            pnlRightInner.Controls.Add(lblGasketHeader);
            pnlRightInner.Controls.Add(_txtPipeSpecCode);
            pnlRightInner.Controls.Add(lblSpecHeader);
            pnlRightInner.Controls.Add(_txtFormattedLineTag);
            pnlRightInner.Controls.Add(lblTagHeader);
            pnlRightInner.Controls.Add(_lblPreviewBanner);

            grpPreview.Controls.Add(pnlRightInner);
            mainTable.Controls.Add(grpPreview, 1, 0);

            // Bottom Buttons Bar (Glassmorphic)
            var pnlBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                BackColor = Color.FromArgb(236, 243, 251),
                Padding = new Padding(12, 8, 12, 8)
            };
            ManagerForm.AttachGlassPanelPaint(
                pnlBottom,
                Color.FromArgb(248, 252, 255),
                Color.FromArgb(226, 237, 249),
                Color.FromArgb(191, 211, 233),
                Color.FromArgb(56, 189, 248));

            var btnApplyActive = new Button
            {
                Text = "اعمال بر روی خط فعال (Apply to Active Line)",
                AutoSize = true,
                Height = 34,
                BackColor = Color.FromArgb(2, 132, 199),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                Dock = DockStyle.Right,
                Margin = new Padding(6, 0, 0, 0)
            };
            btnApplyActive.FlatAppearance.BorderSize = 0;
            btnApplyActive.Click += (s, e) => ApplyToLines(false);

            var btnApplyAll = new Button
            {
                Text = "اعمال بر روی تمام خطوط پروژه (Apply to ALL Lines)",
                AutoSize = true,
                Height = 34,
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                Dock = DockStyle.Right,
                Margin = new Padding(6, 0, 6, 0)
            };
            btnApplyAll.FlatAppearance.BorderSize = 0;
            btnApplyAll.Click += (s, e) => ApplyToLines(true);

            var btnCancel = new Button
            {
                Text = "انصراف (Cancel)",
                Width = 90,
                Height = 34,
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(248, 251, 255)
            };
            btnCancel.FlatAppearance.BorderColor = Color.FromArgb(186, 206, 228);
            btnCancel.Click += (s, e) => Close();

            pnlBottom.Controls.Add(btnApplyActive);
            pnlBottom.Controls.Add(btnApplyAll);
            pnlBottom.Controls.Add(btnCancel);
            Controls.Add(pnlBottom);
        }

        private ComboBox CreateComboBox()
        {
            var cb = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9F)
            };
            cb.SelectedIndexChanged += (s, e) => UpdateFormattedTagAndDescriptions();
            return cb;
        }

        private void PopulateDefaults()
        {
            // 1. Pipe Nominal Sizes
            _cmbSize.Items.AddRange(new object[]
            {
                "15 (1/2\")",
                "20 (3/4\")",
                "25 (1\")",
                "40 (1.5\")",
                "50 (2\")",
                "80 (3\")",
                "100 (4\")",
                "150 (6\")",
                "200 (8\")",
                "250 (10\")",
                "300 (12\")",
                "400 (16\")",
                "500 (20\")",
                "600 (24\")"
            });
            _cmbSize.SelectedIndex = 6; // DN100 (4")

            // 2. Services
            _cmbService.Items.AddRange(new object[]
            {
                "P - Process Hydrocarbon",
                "W - Cooling Water",
                "S - High Pressure Steam",
                "C - Chemical & Acid",
                "G - Natural Gas / Fuel",
                "IA - Instrument Air",
                "PA - Plant Air",
                "D - Drain & Effluent",
                "V - Vent / Relief",
                "O - Lube Oil"
            });
            _cmbService.SelectedIndex = 0; // P

            // 3. Joint Types (BW, SW, THD, FLG)
            _cmbJointType.Items.AddRange(new object[]
            {
                "BW - Butt Weld (جوش لب‌به‌لب)",
                "SW - Socket Weld (جوش ساکت)",
                "THD - Threaded NPT (رزوه‌ای)",
                "FLG - Flanged Connection (اتصال فلنجی)"
            });
            _cmbJointType.SelectedIndex = 0; // BW

            // 4. Pipe Material Grades
            _cmbMaterial.Items.AddRange(new object[]
            {
                "CS (ASTM A106 Gr.B / Carbon Steel)",
                "SS316L (ASTM A312 TP316L Stainless Steel)",
                "SS304L (ASTM A312 TP304L Stainless Steel)",
                "LTCS (ASTM A333 Gr.6 Low Temp Steel)",
                "AS (ASTM A335 P11 / P22 Alloy Steel)",
                "DUPLEX (ASTM A790 UNS S31803 / S32205)"
            });
            _cmbMaterial.SelectedIndex = 0; // CS

            // 5. Pressure Class / Rating
            _cmbRating.Items.AddRange(new object[]
            {
                "150# (PN20 Rating)",
                "300# (PN50 Rating)",
                "600# (PN100 Rating)",
                "900# (PN150 Rating)",
                "1500# (PN250 Rating)",
                "2500# (PN420 Rating)"
            });
            _cmbRating.SelectedIndex = 0; // 150#

            // 6. Gaskets (Explicitly requested by user)
            _cmbGasket.Items.AddRange(new object[]
            {
                "SWG-316/GR - Spiral Wound SS316L / Flexible Graphite (ASME B16.20)",
                "RTJ-SOFT - Ring Type Joint Soft Iron Oval/Octagonal Ring (ASME B16.20)",
                "RTJ-316 - Ring Type Joint SS316 Metal Ring Gasket (ASME B16.20)",
                "CNAF-N - Compressed Non-Asbestos Fiber Ring Gasket (ASME B16.21)",
                "PTFE-ENV - PTFE Envelope Gasket for Corrosive Services",
                "FG-TANGED - Flexible Graphite Sheet with Tanged SS316 Core",
                "RUBBER-EPDM - EPDM / Neoprene Full Face Rubber Gasket"
            });
            _cmbGasket.SelectedIndex = 0; // Spiral Wound

            // 7. Insulation Classes
            _cmbInsulation.Items.AddRange(new object[]
            {
                "N - None (بدون عایق)",
                "H50 - Thermal Conservation Rockwool 50mm",
                "H75 - Thermal Conservation Rockwool 75mm",
                "C50 - Cold Insulation Polyurethane 50mm",
                "PP - Personal Protection Safety Mesh"
            });
            _cmbInsulation.SelectedIndex = 1; // H50

            // 8. Naming Patterns
            _cmbNamingPattern.Items.AddRange(new object[]
            {
                "Standard ASME Tag: {SIZE}-{SERVICE}-{RATING}{MAT}-{JOINT}-{GASKET}-{INS}-{SEQ}",
                "Industrial Compact Tag: {SIZE}\"-{SERVICE}-{SPEC}-{SEQ}",
                "Process Plant Tag: {SERVICE}-{SIZE}-{SPEC}-{JOINT}",
                "Custom Manual Tag (ویرایش دستی)"
            });
            _cmbNamingPattern.SelectedIndex = 0;
        }

        private void UpdateFormattedTagAndDescriptions()
        {
            string sizeStr = ExtractCode(_cmbSize.SelectedItem as string, "100");
            string sizeNumOnly = sizeStr.Split(' ')[0].Trim();
            string sizeInch = GetInchLabel(sizeNumOnly);

            string serviceCode = ExtractCode(_cmbService.SelectedItem as string, "P");
            string jointCode = ExtractCode(_cmbJointType.SelectedItem as string, "BW");
            string matCode = ExtractCode(_cmbMaterial.SelectedItem as string, "CS");
            string ratingCode = ExtractCode(_cmbRating.SelectedItem as string, "150");
            string gasketCode = ExtractCode(_cmbGasket.SelectedItem as string, "SWG");
            string insCode = ExtractCode(_cmbInsulation.SelectedItem as string, "H50");
            string seqStr = !string.IsNullOrWhiteSpace(_txtSeqNum.Text) ? _txtSeqNum.Text.Trim() : "001";

            string specCode = $"{matCode}-{ratingCode}#{jointCode}";
            _txtPipeSpecCode.Text = specCode;

            // Format Line Tag according to selected pattern
            int patternIdx = _cmbNamingPattern.SelectedIndex;
            string formattedTag = patternIdx switch
            {
                1 => $"{sizeInch}-{serviceCode}-{ratingCode}{matCode}-{seqStr}",
                2 => $"{serviceCode}-{sizeNumOnly}-{specCode}-{jointCode}",
                3 => _txtFormattedLineTag.Text, // Manual
                _ => $"{sizeNumOnly}-{serviceCode}-{ratingCode}{matCode}-{jointCode}-{gasketCode}-{insCode}-{seqStr}"
            };

            _txtFormattedLineTag.Text = formattedTag;
            _lblPreviewBanner.Text = formattedTag;

            // Generate Detailed Gasket Description for BOM / MTO
            string gasketFullDesc = _cmbGasket.SelectedIndex switch
            {
                1 => $"GASKET, RING TYPE JOINT (RTJ), ASME B16.20, SOFT IRON, OCTAGONAL/OVAL, CLASS {ratingCode}# FOR DN{sizeNumOnly}",
                2 => $"GASKET, RING TYPE JOINT (RTJ), ASME B16.20, STAINLESS STEEL 316, CLASS {ratingCode}# FOR DN{sizeNumOnly}",
                3 => $"GASKET, FLAT RING, COMPRESSED NON-ASBESTOS FIBER (CNAF), ASME B16.21, CLASS {ratingCode}#, THK 1.5mm FOR DN{sizeNumOnly}",
                4 => $"GASKET, PTFE ENVELOPE WITH FLEXIBLE GRAPHITE CORE, CORROSIVE SERVICE, CLASS {ratingCode}# FOR DN{sizeNumOnly}",
                5 => $"GASKET, FLEXIBLE GRAPHITE SHEET WITH TANGED 0.1mm SS316 INSERT, ASME B16.21, CLASS {ratingCode}# FOR DN{sizeNumOnly}",
                6 => $"GASKET, FULL FACE, EPDM / NEOPRENE RUBBER, ASME B16.21, THK 3.0mm, CLASS {ratingCode}# FOR DN{sizeNumOnly}",
                _ => $"GASKET, SPIRAL WOUND, ASME B16.20, OUTER RING CS, INNER RING SS316L, FILLER FLEXIBLE GRAPHITE, CLASS {ratingCode}# FOR DN{sizeNumOnly}"
            };
            _txtGasketDescription.Text = gasketFullDesc;

            // Generate Full Line Technical Summary
            _txtFullLineDescription.Text =
                $"• Line Number Tag: {formattedTag}\r\n" +
                $"• Nominal Size: DN{sizeNumOnly} ({sizeInch})\r\n" +
                $"• Service: {_cmbService.SelectedItem}\r\n" +
                $"• Connection Type: {_cmbJointType.SelectedItem}\r\n" +
                $"• Material Grade: {_cmbMaterial.SelectedItem}\r\n" +
                $"• Rating Class: {ratingCode}# ASME B16.5\r\n" +
                $"• Insulation: {_cmbInsulation.SelectedItem}\r\n" +
                $"• Gasket MTO Specification:\r\n  {gasketFullDesc}";
        }

        private static string ExtractCode(string fullText, string fallback)
        {
            if (string.IsNullOrWhiteSpace(fullText)) return fallback;
            int dashIdx = fullText.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIdx > 0) return fullText.Substring(0, dashIdx).Trim();
            int spaceIdx = fullText.IndexOf(' ');
            return spaceIdx > 0 ? fullText.Substring(0, spaceIdx).Trim() : fullText.Trim();
        }

        private static string GetInchLabel(string dnMm)
        {
            return dnMm switch
            {
                "15" => "1/2\"",
                "20" => "3/4\"",
                "25" => "1\"",
                "40" => "1.5\"",
                "50" => "2\"",
                "80" => "3\"",
                "100" => "4\"",
                "150" => "6\"",
                "200" => "8\"",
                "250" => "10\"",
                "300" => "12\"",
                "400" => "16\"",
                "500" => "20\"",
                "600" => "24\"",
                _ => $"{dnMm}mm"
            };
        }

        private void ApplyToLines(bool applyToAll)
        {
            if (_targetLines == null || _targetLines.Count == 0)
            {
                MessageBox.Show(this, "هیچ خطی برای اعمال مشخصات وجود ندارد.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string newTag = _txtFormattedLineTag.Text.Trim();
            string specCode = _txtPipeSpecCode.Text.Trim();
            string serviceCode = ExtractCode(_cmbService.SelectedItem as string, "P");
            string insulationCode = ExtractCode(_cmbInsulation.SelectedItem as string, "N");
            string gasketDesc = _txtGasketDescription.Text.Trim();
            string jointCode = ExtractCode(_cmbJointType.SelectedItem as string, "BW");

            var linesToUpdate = applyToAll ? _targetLines : _targetLines.Take(1).ToList();

            foreach (var l in linesToUpdate)
            {
                l.Name = newTag;
                l.PipeSpec = specCode;
                l.Service = serviceCode;
                l.InsulationSpec = insulationCode;
                l.InsulationThk = insulationCode.Contains("50") ? "50mm" : insulationCode.Contains("75") ? "75mm" : "0mm";
                l.WeldType = jointCode.Contains("BW") ? "Shop" : jointCode.Contains("SW") ? "Field" : "Auto";
            }

            _onAppliedCallback?.Invoke();

            MessageBox.Show(
                this,
                $"✅ مشخصات فنی و شماره خط با موفقیت بر روی {(applyToAll ? $"{_targetLines.Count} خط" : "خط انتخاب‌شده")} اعمال گردید!\n\n" +
                $"• شماره خط: {newTag}\n" +
                $"• اسپک فنی: {specCode}\n" +
                $"• نوع اتصال: {jointCode}\n" +
                $"• مشخصات گسکت: {gasketDesc}",
                "اعمال مشخصات فنی (Spec Applied)",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
