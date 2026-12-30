using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace VfrEngineeringSuite.Setup
{
    public class SetupForm : Form
    {
        private CheckBox _chkPdmsSupport, _chkPdmsPlan, _chkE3d, _chkRevit2024, _chkRevit2025, _chkRevit2026, _chkRevit2027, _chkAllUsers;
        private TextBox _txtPdmsDir, _txtE3dDir, _txtLog;
        private Button _btnInstall, _btnUninstall;

        public SetupForm()
        {
            Text = "Piping Tools Suite — Unified Setup Installer (Autodesk Revit 2024–2027 & AVEVA PDMS / E3D)";
            Size = new Size(760, 692);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(248, 250, 252);

            BuildUi();
            AutoDetectAndPopulate();
        }

        private void BuildUi()
        {
            var hdr = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Color.FromArgb(15, 23, 42), Padding = new Padding(16, 10, 16, 8) };
            hdr.Controls.Add(new Label
            {
                Text = "Piping Tools Suite — All-in-One Engineering Plugin Installer",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                AutoSize = true,
                Left = 16,
                Top = 10
            });
            hdr.Controls.Add(new Label
            {
                Text = "Isometric Drawings (DXF/PDF/PCF/Revit) + Pipe & Duct CFD Hydraulics + 3D FEA Stress + 119 Standard Supports + Piping Plan",
                ForeColor = Color.FromArgb(125, 211, 252),
                Font = new Font("Segoe UI", 8.5f),
                AutoSize = true,
                Left = 18,
                Top = 40
            });
            Controls.Add(hdr);

            int y = 84;

            // Group 1: Autodesk Revit 2024–2027
            var grpRevit = new GroupBox { Text = "1. Autodesk Revit (Unified 'Piping Tools' Ribbon Tab)", Left = 16, Top = y, Width = 712, Height = 118 };
            _chkRevit2024 = new CheckBox { Text = "Autodesk Revit 2024 (.NET 4.8 x64)", Left = 14, Top = 26, Width = 330 };
            _chkRevit2025 = new CheckBox { Text = "Autodesk Revit 2025 (.NET 8.0 x64)", Left = 360, Top = 26, Width = 330 };
            _chkRevit2026 = new CheckBox { Text = "Autodesk Revit 2026 (.NET 8.0 x64)", Left = 14, Top = 54, Width = 330 };
            _chkRevit2027 = new CheckBox { Text = "Autodesk Revit 2027 (.NET 8.0 x64)", Left = 360, Top = 54, Width = 330 };
            _chkAllUsers = new CheckBox
            {
                Text = "Install for ALL Users on this PC (C:\\ProgramData\\Autodesk\\Revit\\Addins — Recommended)",
                Left = 14,
                Top = 86,
                Width = 670,
                Checked = true
            };
            grpRevit.Controls.AddRange(new Control[] { _chkRevit2024, _chkRevit2025, _chkRevit2026, _chkRevit2027, _chkAllUsers });
            Controls.Add(grpRevit);
            y += 128;

            // Group 2: AVEVA PDMS 12.1 SP4
            var grpPdms = new GroupBox { Text = "2. AVEVA PDMS 12.1 SP4", Left = 16, Top = y, Width = 712, Height = 122 };
            grpPdms.Controls.Add(new Label { Text = "PDMS Folder:", Left = 12, Top = 26, Width = 92 });
            _txtPdmsDir = new TextBox { Left = 108, Top = 23, Width = 498 };
            Button btnBrowsePdms = new Button { Text = "Browse...", Left = 614, Top = 21, Width = 82, Height = 26 };
            btnBrowsePdms.Click += (s, e) => BrowseFolder(_txtPdmsDir, "Select AVEVA PDMS 12.1 SP4 installation folder (contains PMLNet.dll)");

            _chkPdmsSupport = new CheckBox
            {
                Text = "Install Pipe Support Studio + 3D IFC/NWD Exporter + DRAFT Auto-Tagger (Pipes/Equip/Valves)",
                Left = 14,
                Top = 58,
                Width = 685,
                Checked = true
            };
            _chkPdmsPlan = new CheckBox
            {
                Text = "Install Piping Plan Generator (DXF / Vector PDF / DRAFT Macro + Design & Draft Buttons)",
                Left = 14,
                Top = 86,
                Width = 670,
                Checked = true
            };
            grpPdms.Controls.AddRange(new Control[] { _txtPdmsDir, btnBrowsePdms, _chkPdmsSupport, _chkPdmsPlan });
            Controls.Add(grpPdms);
            y += 132;

            // Group 3: Optional AVEVA E3D (Model + Draw Auto-Tagger)
            var grpE3d = new GroupBox { Text = "3. AVEVA E3D 2.10 / 3.1 (Model Supports + DRAW Auto-Tagger)", Left = 16, Top = y, Width = 712, Height = 64 };
            _chkE3d = new CheckBox { Text = "Install E3D Model & Draw:", Left = 14, Top = 25, Width = 185 };
            _txtE3dDir = new TextBox { Left = 204, Top = 23, Width = 402 };
            Button btnBrowseE3d = new Button { Text = "Browse...", Left = 614, Top = 21, Width = 82, Height = 26 };
            btnBrowseE3d.Click += (s, e) => BrowseFolder(_txtE3dDir, "Select AVEVA E3D installation folder");
            grpE3d.Controls.AddRange(new Control[] { _chkE3d, _txtE3dDir, btnBrowseE3d });
            Controls.Add(grpE3d);
            y += 74;

            // Log output box
            Controls.Add(new Label { Text = "Installation Log:", Left = 16, Top = y, AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold) });
            y += 20;
            _txtLog = new TextBox
            {
                Left = 16,
                Top = y,
                Width = 712,
                Height = 112,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(248, 250, 252),
                Font = new Font("Consolas", 8.5f)
            };
            Controls.Add(_txtLog);
            y += 122;

            _btnInstall = new Button
            {
                Text = "Install Piping Tools Suite",
                Left = 16,
                Top = y,
                Width = 245,
                Height = 38,
                BackColor = Color.FromArgb(22, 130, 82),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };
            _btnInstall.Click += (s, e) => RunInstall();

            _btnUninstall = new Button
            {
                Text = "Uninstall / Restore PDMS",
                Left = 274,
                Top = y,
                Width = 205,
                Height = 38,
                BackColor = Color.FromArgb(165, 52, 48),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _btnUninstall.Click += (s, e) => RunUninstall();

            Button btnClose = new Button
            {
                Text = "Close",
                Left = 628,
                Top = y,
                Width = 100,
                Height = 38,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => Close();

            _btnInstall.FlatAppearance.BorderSize = 0;
            _btnUninstall.FlatAppearance.BorderSize = 0;

            Controls.AddRange(new Control[] { _btnInstall, _btnUninstall, btnClose });

            // Modern Sponsorship & Developer Contact Footer Strip
            var sponsorBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(14, 0, 14, 0)
            };
            sponsorBar.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(14, 165, 233), 2))
                    e.Graphics.DrawLine(p, 0, 0, sponsorBar.Width, 0);
            };
            sponsorBar.Controls.Add(new Label
            {
                Text = "حمایت‌شده توسط شرکت ویستا فراز بام  |  Supported by Vista Faraz Bam Co.",
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
                AutoSize = true,
                Left = 14,
                Top = 10
            });
            var lnkEmail = new LinkLabel
            {
                Text = "sadeghi.isaac@gmail.com",
                AutoSize = true,
                Left = 450,
                Top = 10,
                LinkColor = Color.FromArgb(125, 211, 252),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(125, 211, 252),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = new Font("Segoe UI", 8.3f)
            };
            lnkEmail.LinkClicked += (s, e) => { try { Process.Start(new ProcessStartInfo("mailto:sadeghi.isaac@gmail.com") { UseShellExecute = true }); } catch { } };
            var lnkLi = new LinkLabel
            {
                Text = "LinkedIn: eshaq-sadeghi",
                AutoSize = true,
                Left = 602,
                Top = 10,
                LinkColor = Color.FromArgb(56, 189, 248),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(56, 189, 248),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = new Font("Segoe UI", 8.3f, FontStyle.Bold)
            };
            lnkLi.LinkClicked += (s, e) => { try { Process.Start(new ProcessStartInfo("https://www.linkedin.com/in/eshaq-sadeghi/") { UseShellExecute = true }); } catch { } };
            sponsorBar.Controls.Add(lnkEmail);
            sponsorBar.Controls.Add(lnkLi);
            Controls.Add(sponsorBar);
        }

        private void AutoDetectAndPopulate()
        {
            DetectedEnvironment env = InstallerEngine.Detect();
            _txtPdmsDir.Text = env.PdmsDir;
            _chkPdmsSupport.Checked = !string.IsNullOrEmpty(env.PdmsDir);
            _chkPdmsPlan.Checked = !string.IsNullOrEmpty(env.PdmsDir);

            _txtE3dDir.Text = env.E3dDir;
            _chkE3d.Checked = !string.IsNullOrEmpty(env.E3dDir);

            _chkRevit2024.Checked = env.HasRevit2024;
            _chkRevit2025.Checked = env.HasRevit2025;
            _chkRevit2026.Checked = env.HasRevit2026;
            _chkRevit2027.Checked = env.HasRevit2027;

            Log("Auto-detection finished:");
            Log("  Revit 2024: " + (env.HasRevit2024 ? "Detected" : "Not detected"));
            Log("  Revit 2025: " + (env.HasRevit2025 ? "Detected" : "Not detected"));
            Log("  Revit 2026: " + (env.HasRevit2026 ? "Detected" : "Not detected"));
            Log("  Revit 2027: " + (env.HasRevit2027 ? "Detected" : "Not detected"));
            Log("  PDMS 12.1 : " + (string.IsNullOrEmpty(env.PdmsDir) ? "(Not detected — click Browse if installed)" : env.PdmsDir));
            Log("  AVEVA E3D : " + (string.IsNullOrEmpty(env.E3dDir) ? "(Not detected)" : env.E3dDir));
        }

        private InstallOptions ReadOptions()
        {
            return new InstallOptions
            {
                InstallPdmsSupport = _chkPdmsSupport.Checked,
                InstallPdmsPipingPlan = _chkPdmsPlan.Checked,
                PdmsDir = _txtPdmsDir.Text.Trim(),
                InstallE3dSupport = _chkE3d.Checked,
                E3dDir = _txtE3dDir.Text.Trim(),
                InstallRevit2024 = _chkRevit2024.Checked,
                InstallRevit2025 = _chkRevit2025.Checked,
                InstallRevit2026 = _chkRevit2026.Checked,
                InstallRevit2027 = _chkRevit2027.Checked,
                RevitAllUsers = _chkAllUsers.Checked
            };
        }

        private void RunInstall()
        {
            InstallOptions opt = ReadOptions();
            if (!opt.InstallPdmsSupport && !opt.InstallPdmsPipingPlan && !opt.InstallE3dSupport &&
                !opt.InstallRevit2024 && !opt.InstallRevit2025 && !opt.InstallRevit2026 && !opt.InstallRevit2027)
            {
                MessageBox.Show("Please select at least one component to install.", "Piping Tools Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            List<string> running = InstallerEngine.FindRunningHostProcesses(opt);
            if (running.Count > 0)
            {
                MessageBox.Show("Please close the following application(s) before installing so DLL files are not locked:\n\n- " +
                    string.Join("\n- ", running.ToArray()), "Close Running Applications", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _txtLog.Clear();
            try
            {
                bool ok = InstallerEngine.Install(opt, Log);
                if (ok)
                {
                    MessageBox.Show(
                        "Piping Tools Suite installed successfully!\n\n" +
                        "• In Autodesk Revit (2024–2027): open the unified 'Piping Tools' Ribbon Tab (Isometric, Pipe & Duct Hydraulics/Stress, 119 Standard Supports).\n" +
                        "• In AVEVA PDMS Design/Draft: click the toolbar buttons (or run 'call !!vfrsupport()' / 'call !!pipingplan()').",
                        "Installation Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                Log("ERROR: " + ex.Message);
                MessageBox.Show("Installation failed:\n" + ex.Message, "Setup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RunUninstall()
        {
            if (MessageBox.Show("Uninstall Piping Tools plugins and restore original PDMS menu files?", "Confirm Uninstall",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            _txtLog.Clear();
            try
            {
                InstallerEngine.Uninstall(ReadOptions(), Log);
                MessageBox.Show("Uninstallation complete.", "Uninstall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log("ERROR: " + ex.Message);
                MessageBox.Show("Uninstall error:\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BrowseFolder(TextBox target, string desc)
        {
            using (var dlg = new FolderBrowserDialog { Description = desc, SelectedPath = target.Text })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    target.Text = dlg.SelectedPath;
            }
        }

        private void Log(string line)
        {
            _txtLog.AppendText(line + "\r\n");
        }
    }
}
