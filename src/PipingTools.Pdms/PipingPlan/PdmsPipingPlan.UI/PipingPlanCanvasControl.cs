using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using PdmsPipingPlan.Core.Models;

namespace PdmsPipingPlan.UI
{
    /// <summary>
    /// Interactive 2D CAD Piping Plan sheet preview control with smooth zoom/pan,
    /// Dark CAD / Light Paper mode toggle, and high-resolution PNG export.
    /// </summary>
    public class PipingPlanCanvasControl : Control
    {
        private ComputedPipingPlan _plan;
        private bool _darkCadTheme = false;
        private float _zoom = 1.0f;
        private float _panX = 0f;
        private float _panY = 0f;
        private bool _dragging = false;
        private Point _lastMouse;

        // Interactive Draw-Rectangle (Crop Area Box) state
        private bool _drawAreaBoxMode = false;
        private bool _drawingBox = false;
        private Point _boxStartScreen;
        private Point _boxCurScreen;
        private float _lastScale = 1f;
        private float _lastOx = 0f;
        private float _lastOy = 0f;
        private string _hoverCoordText = "";

        public event Action<double, double, double, double> AreaBoxSelected;
        public event Action DrawModeCancelled;

        public bool DrawAreaBoxMode
        {
            get { return _drawAreaBoxMode; }
            set
            {
                _drawAreaBoxMode = value;
                _drawingBox = false;
                Cursor = value ? Cursors.Cross : Cursors.Default;
                Invalidate();
            }
        }

        public bool DarkCadTheme
        {
            get { return _darkCadTheme; }
            set { _darkCadTheme = value; Invalidate(); }
        }

        public ComputedPipingPlan Plan
        {
            get { return _plan; }
            set { _plan = value; Invalidate(); }
        }

        public PipingPlanCanvasControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = System.Drawing.Color.FromArgb(42, 46, 54);
        }

        public void ResetView()
        {
            _zoom = 1.0f;
            _panX = 0f;
            _panY = 0f;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float factor = e.Delta > 0 ? 1.18f : (1.0f / 1.18f);
            float oldZoom = _zoom;
            _zoom = Math.Max(0.4f, Math.Min(12.0f, _zoom * factor));
            float ratio = _zoom / oldZoom;
            _panX = e.X - ratio * (e.X - _panX);
            _panY = e.Y - ratio * (e.Y - _panY);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (_drawAreaBoxMode && e.Button == MouseButtons.Left)
            {
                _drawingBox = true;
                _boxStartScreen = e.Location;
                _boxCurScreen = e.Location;
                Invalidate();
                return;
            }
            if (_drawAreaBoxMode && e.Button == MouseButtons.Right)
            {
                CancelDrawMode();
                return;
            }
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle)
            {
                _dragging = true;
                _lastMouse = e.Location;
                Cursor = Cursors.Hand;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_plan != null && _plan.Sheet != null)
            {
                double we, wn;
                if (TryScreenToWorldEN(e.Location, out we, out wn))
                    _hoverCoordText = string.Format(CultureInfo.InvariantCulture, "E {0:0} mm   N {1:0} mm", we, wn);
                else
                    _hoverCoordText = "";
            }

            if (_drawingBox)
            {
                _boxCurScreen = e.Location;
                Invalidate();
                return;
            }

            if (_dragging)
            {
                _panX += (e.X - _lastMouse.X);
                _panY += (e.Y - _lastMouse.Y);
                _lastMouse = e.Location;
                Invalidate();
            }
            else if (_drawAreaBoxMode)
            {
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_drawingBox && e.Button == MouseButtons.Left)
            {
                _drawingBox = false;
                _boxCurScreen = e.Location;
                double e1, n1, e2, n2;
                if (Math.Abs(_boxCurScreen.X - _boxStartScreen.X) >= 8 &&
                    Math.Abs(_boxCurScreen.Y - _boxStartScreen.Y) >= 8 &&
                    TryScreenToWorldEN(_boxStartScreen, out e1, out n1) &&
                    TryScreenToWorldEN(_boxCurScreen, out e2, out n2))
                {
                    double eMin = Math.Floor(Math.Min(e1, e2) / 100.0) * 100.0;
                    double eMax = Math.Ceiling(Math.Max(e1, e2) / 100.0) * 100.0;
                    double nMin = Math.Floor(Math.Min(n1, n2) / 100.0) * 100.0;
                    double nMax = Math.Ceiling(Math.Max(n1, n2) / 100.0) * 100.0;
                    if (eMax - eMin < 500.0) { double mid = 0.5 * (eMin + eMax); eMin = mid - 250.0; eMax = mid + 250.0; }
                    if (nMax - nMin < 500.0) { double mid = 0.5 * (nMin + nMax); nMin = mid - 250.0; nMax = mid + 250.0; }

                    _drawAreaBoxMode = false;
                    Cursor = Cursors.Default;
                    ResetView();
                    if (AreaBoxSelected != null) AreaBoxSelected(eMin, eMax, nMin, nMax);
                }
                else
                {
                    Invalidate();
                }
                return;
            }
            _dragging = false;
            Cursor = _drawAreaBoxMode ? Cursors.Cross : Cursors.Default;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && _drawAreaBoxMode)
            {
                CancelDrawMode();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void CancelDrawMode()
        {
            _drawAreaBoxMode = false;
            _drawingBox = false;
            Cursor = Cursors.Default;
            Invalidate();
            if (DrawModeCancelled != null) DrawModeCancelled();
        }

        private bool TryScreenToWorldEN(Point screenPt, out double worldE, out double worldN)
        {
            worldE = 0;
            worldN = 0;
            if (_plan == null || _plan.Sheet == null || _lastScale <= 1e-6f) return false;
            double paperX = (screenPt.X - _lastOx) / _lastScale;
            double paperY = _plan.Sheet.SheetH - ((screenPt.Y - _lastOy) / _lastScale);
            worldE = _plan.Sheet.PaperXToWorldE(paperX);
            worldN = _plan.Sheet.PaperYToWorldN(paperY);
            return true;
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            ResetView();
        }

        public Bitmap RenderToBitmap(int widthPx)
        {
            if (_plan == null || _plan.Sheet == null) return new Bitmap(800, 600);
            int heightPx = Math.Max(400, (int)Math.Round(widthPx * (_plan.Sheet.SheetH / _plan.Sheet.SheetW)));
            var bmp = new Bitmap(widthPx, heightPx);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                RenderSheet(g, widthPx, heightPx, 1.0f, 0f, 0f, false);
            }
            return bmp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_darkCadTheme ? System.Drawing.Color.FromArgb(20, 22, 27) : System.Drawing.Color.FromArgb(56, 62, 72));

            if (_plan == null || _plan.Sheet == null)
            {
                using (var f = new Font("Segoe UI", 11f, FontStyle.Bold))
                using (var br = new SolidBrush(System.Drawing.Color.LightGray))
                    g.DrawString("Extract from PDMS or Load Demo Plant to preview PIPING PLAN.", f, br, 24, 24);
                return;
            }

            RenderSheet(g, Width, Height, _zoom, _panX, _panY, _darkCadTheme);
            DrawInteractiveOverlays(g);
        }

        private void DrawInteractiveOverlays(Graphics g)
        {
            if (_drawAreaBoxMode)
            {
                using (var bg = new SolidBrush(Color.FromArgb(220, 215, 95, 18)))
                using (var f = new Font("Segoe UI", 9.5f, FontStyle.Bold))
                {
                    string banner = "DRAW AREA RECTANGLE: Click and drag a box over the desired Piping Plan region (Right-Click or ESC to cancel)";
                    SizeF sz = g.MeasureString(banner, f);
                    g.FillRectangle(bg, 12, 10, sz.Width + 20, sz.Height + 10);
                    g.DrawString(banner, f, Brushes.White, 22, 15);
                }
            }

            if (_drawingBox)
            {
                int rx = Math.Min(_boxStartScreen.X, _boxCurScreen.X);
                int ry = Math.Min(_boxStartScreen.Y, _boxCurScreen.Y);
                int rw = Math.Abs(_boxCurScreen.X - _boxStartScreen.X);
                int rh = Math.Abs(_boxCurScreen.Y - _boxStartScreen.Y);
                if (rw > 2 && rh > 2)
                {
                    using (var fill = new SolidBrush(Color.FromArgb(55, 255, 140, 20)))
                    using (var pen = new Pen(Color.FromArgb(240, 255, 110, 10), 2.2f) { DashStyle = DashStyle.Dash })
                    {
                        g.FillRectangle(fill, rx, ry, rw, rh);
                        g.DrawRectangle(pen, rx, ry, rw, rh);
                    }

                    double e1, n1, e2, n2;
                    if (TryScreenToWorldEN(_boxStartScreen, out e1, out n1) && TryScreenToWorldEN(_boxCurScreen, out e2, out n2))
                    {
                        double eMin = Math.Min(e1, e2), eMax = Math.Max(e1, e2);
                        double nMin = Math.Min(n1, n2), nMax = Math.Max(n1, n2);
                        string hud = string.Format(CultureInfo.InvariantCulture,
                            "E {0:0}..{1:0} ({2:0.0}m)  x  N {3:0}..{4:0} ({5:0.0}m)",
                            eMin, eMax, (eMax - eMin) / 1000.0, nMin, nMax, (nMax - nMin) / 1000.0);
                        using (var hudBg = new SolidBrush(Color.FromArgb(225, 20, 32, 48)))
                        using (var f = new Font("Consolas", 9f, FontStyle.Bold))
                        {
                            SizeF sz = g.MeasureString(hud, f);
                            float hx = Math.Min(Width - sz.Width - 16, Math.Max(8, rx));
                            float hy = ry > 32 ? (ry - sz.Height - 10) : (ry + rh + 6);
                            g.FillRectangle(hudBg, hx, hy, sz.Width + 12, sz.Height + 6);
                            g.DrawString(hud, f, Brushes.Gold, hx + 6, hy + 3);
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(_hoverCoordText) && _drawAreaBoxMode && !_drawingBox)
            {
                using (var bg = new SolidBrush(Color.FromArgb(200, 18, 28, 42)))
                using (var f = new Font("Consolas", 8.5f, FontStyle.Bold))
                {
                    SizeF sz = g.MeasureString(_hoverCoordText, f);
                    g.FillRectangle(bg, 12, Height - sz.Height - 16, sz.Width + 14, sz.Height + 8);
                    g.DrawString(_hoverCoordText, f, Brushes.Cyan, 19, Height - sz.Height - 12);
                }
            }
        }

        private void RenderSheet(Graphics g, int viewW, int viewH, float zoom, float panX, float panY, bool dark)
        {
            var sh = _plan.Sheet;
            var cfg = _plan.Settings;

            float pad = 16f;
            float baseScale = Math.Min((viewW - pad * 2) / (float)sh.SheetW, (viewH - pad * 2) / (float)sh.SheetH);
            float scale = baseScale * zoom;
            float ox = (viewW - (float)sh.SheetW * baseScale) * 0.5f * zoom + panX;
            float oy = (viewH - (float)sh.SheetH * baseScale) * 0.5f * zoom + panY;

            // Save latest interactive screen transform for Draw-Rectangle coordinate conversion
            if (viewW == Width && viewH == Height)
            {
                _lastScale = scale;
                _lastOx = ox;
                _lastOy = oy;
            }

            // Paper mm (origin bottom-left) -> screen px (origin top-left)
            Func<double, float> sx = px => ox + (float)px * scale;
            Func<double, float> sy = py => oy + (float)(sh.SheetH - py) * scale;
            Func<double, float> sd = d => (float)d * scale;

            Color bgCol = dark ? Color.FromArgb(14, 17, 23) : Color.White;
            Color inkCol = dark ? Color.FromArgb(228, 234, 242) : Color.FromArgb(20, 24, 30);
            Color pipeCol = dark ? Color.FromArgb(0, 220, 255) : Color.FromArgb(12, 86, 175);
            Color pipeClCol = dark ? Color.FromArgb(255, 95, 95) : Color.FromArgb(200, 35, 35);
            Color insuCol = dark ? Color.FromArgb(255, 170, 50) : Color.FromArgb(215, 115, 20);
            Color eqCol = dark ? Color.FromArgb(80, 235, 125) : Color.FromArgb(20, 128, 58);
            Color struCol = dark ? Color.FromArgb(115, 125, 140) : Color.FromArgb(135, 142, 152);
            Color dimCol = dark ? Color.FromArgb(255, 225, 85) : Color.FromArgb(155, 88, 12);
            Color suppCol = dark ? Color.FromArgb(255, 115, 235) : Color.FromArgb(168, 28, 148);
            Color valvCol = dark ? Color.FromArgb(255, 85, 85) : Color.FromArgb(195, 25, 25);
            Color mlCol = dark ? Color.FromArgb(225, 105, 255) : Color.FromArgb(145, 32, 132);
            Color secCol = dark ? Color.FromArgb(110, 175, 255) : Color.FromArgb(30, 72, 168);

            // Paper sheet background & drop shadow
            if (!dark)
            {
                using (var shBr = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                    g.FillRectangle(shBr, sx(0) + 5, sy(sh.SheetH) + 5, sd(sh.SheetW), sd(sh.SheetH));
            }
            using (var bgBr = new SolidBrush(bgCol))
                g.FillRectangle(bgBr, sx(0), sy(sh.SheetH), sd(sh.SheetW), sd(sh.SheetH));

            using (var penBorder = new Pen(inkCol, Math.Max(1.0f, sd(0.6))))
            using (var penThin = new Pen(inkCol, Math.Max(0.7f, sd(0.3))))
            using (var penGrid = new Pen(struCol, Math.Max(0.6f, sd(0.22))) { DashStyle = DashStyle.DashDot })
            using (var penStru = new Pen(struCol, Math.Max(0.8f, sd(0.32))))
            using (var penEq = new Pen(eqCol, Math.Max(1.1f, sd(0.5))))
            using (var penPipe = new Pen(pipeCol, Math.Max(1.4f, sd(0.65))))
            using (var penPipeDbl = new Pen(pipeCol, Math.Max(1.1f, sd(0.45))))
            using (var penCl = new Pen(pipeClCol, Math.Max(0.7f, sd(0.22))) { DashStyle = DashStyle.DashDot })
            using (var penInsu = new Pen(insuCol, Math.Max(0.7f, sd(0.24))) { DashStyle = DashStyle.Dash })
            using (var penValv = new Pen(valvCol, Math.Max(1.1f, sd(0.45))))
            using (var penSupp = new Pen(suppCol, Math.Max(1.0f, sd(0.42))))
            using (var penDim = new Pen(dimCol, Math.Max(0.7f, sd(0.25))))
            using (var penMl = new Pen(mlCol, Math.Max(1.0f, sd(0.45))) { DashStyle = DashStyle.DashDotDot })
            using (var penSec = new Pen(secCol, Math.Max(1.0f, sd(0.45))))
            using (var brInk = new SolidBrush(inkCol))
            using (var brEq = new SolidBrush(eqCol))
            using (var brDim = new SolidBrush(dimCol))
            using (var brSupp = new SolidBrush(suppCol))
            using (var brMl = new SolidBrush(mlCol))
            using (var brSec = new SolidBrush(secCol))
            {
                // 1. Sheet frame & Side Panel
                g.DrawRectangle(penBorder, sx(sh.FrameX), sy(sh.FrameY + sh.FrameH), sd(sh.FrameW), sd(sh.FrameH));
                g.DrawRectangle(penThin, sx(sh.FrameX + 5), sy(sh.FrameY + sh.FrameH - 5), sd(sh.FrameW - 10), sd(sh.FrameH - 10));

                double spX = sh.SidePanelX, spW = sh.SidePanelW - 5, spBot = sh.FrameY + 5, spTop = sh.FrameY + sh.FrameH - 5;
                g.DrawLine(penBorder, sx(spX), sy(spBot), sx(spX), sy(spTop));

                // Title Block
                double tbH = 92.0;
                g.DrawRectangle(penBorder, sx(spX), sy(spBot + tbH), sd(spW), sd(tbH));
                foreach (double dy in new[] { 16.0, 32.0, 54.0, 74.0 })
                    g.DrawLine(penThin, sx(spX), sy(spBot + dy), sx(spX + spW), sy(spBot + dy));

                DrawTxt(g, brInk, "PROJECT: " + cfg.ProjectName, sx(spX + 3), sy(spBot + 89), sd(2.9), true);
                DrawTxt(g, brInk, "CLIENT: " + cfg.ClientName + " | " + cfg.ContractorName, sx(spX + 3), sy(spBot + 81), sd(2.1), false);
                DrawTxt(g, brInk, cfg.DrawingTitle, sx(spX + 3), sy(spBot + 70), sd(2.8), true);
                DrawTxt(g, brInk, string.Format(CultureInfo.InvariantCulture, "AREA: {0} | EL. {1} TO {2}",
                    cfg.AreaUnit, Point3D.FormatElevationM(sh.ActiveBounds.ElMin), Point3D.FormatElevationM(sh.ActiveBounds.ElMax)),
                    sx(spX + 3), sy(spBot + 61), sd(2.0), false);
                DrawTxt(g, brInk, "DRAWN: " + cfg.DrawnBy + " | CHK: " + cfg.CheckedBy + " | APP: " + cfg.ApprovedBy,
                    sx(spX + 3), sy(spBot + 49), sd(1.9), false);
                DrawTxt(g, brInk, "PURPOSE: " + cfg.IssuePurpose, sx(spX + 3), sy(spBot + 40), sd(2.0), false);
                DrawTxt(g, brInk, string.Format(CultureInfo.InvariantCulture, "SCALE 1:{0:0} | SHEET {1} | ISO {2}",
                    sh.ScaleDenom, cfg.SheetOfSheets, cfg.SheetSize), sx(spX + 3), sy(spBot + 27), sd(2.2), true);
                using (var brRed = new SolidBrush(valvCol))
                    DrawTxt(g, brRed, cfg.DrawingNumber + "   REV " + cfg.Revision, sx(spX + 3), sy(spBot + 12), sd(3.4), true);

                // Revisions + Key Plan + North Arrow + Notes
                double revY = spBot + tbH;
                g.DrawRectangle(penThin, sx(spX), sy(revY + 38), sd(spW), sd(38));
                DrawTxt(g, brInk, "REVISION HISTORY", sx(spX + 3), sy(revY + 36), sd(2.2), true);
                double ry = revY + 29;
                foreach (var r in cfg.Revisions)
                {
                    if (ry < revY + 4) break;
                    DrawTxt(g, brInk, r.Rev + " | " + r.Date + " | " + r.Description, sx(spX + 3), sy(ry), sd(1.9), false);
                    ry -= 6;
                }

                double kpY = revY + 38;
                if (cfg.ShowKeyPlan)
                {
                    g.DrawRectangle(penThin, sx(spX), sy(kpY + 62), sd(spW), sd(62));
                    DrawTxt(g, brInk, "KEY PLAN (NTS) & PLANT NORTH", sx(spX + 3), sy(kpY + 59), sd(2.2), true);
                    double gx = spX + 8, gy = kpY + 8, gw = spW * 0.52, gh = 42;
                    g.DrawRectangle(penThin, sx(gx), sy(gy + gh), sd(gw), sd(gh));
                    using (var hBr = new HatchBrush(HatchStyle.ForwardDiagonal, pipeCol, Color.Transparent))
                        g.FillRectangle(hBr, sx(gx), sy(gy + gh * 0.5), sd(gw * 0.5), sd(gh * 0.5));
                    // North Arrow
                    double nCx = spX + spW * 0.78, nCy = kpY + 29, nR = 12;
                    g.DrawEllipse(penThin, sx(nCx - nR), sy(nCy + nR), sd(nR * 2), sd(nR * 2));
                    g.DrawLine(penBorder, sx(nCx), sy(nCy - nR), sx(nCx), sy(nCy + nR * 1.25));
                    g.DrawLine(penBorder, sx(nCx), sy(nCy + nR * 1.25), sx(nCx - 4), sy(nCy + nR * 0.4));
                    g.DrawLine(penBorder, sx(nCx), sy(nCy + nR * 1.25), sx(nCx + 4), sy(nCy + nR * 0.4));
                    DrawTxt(g, brInk, "PLANT N", sx(nCx - 9), sy(nCy + nR + 7), sd(2.4), true);
                }

                double nY = kpY + (cfg.ShowKeyPlan ? 62 : 0);
                if (cfg.ShowLegendAndNotes && spTop - nY > 30)
                {
                    g.DrawRectangle(penThin, sx(spX), sy(spTop), sd(spW), sd(spTop - nY));
                    double cy = spTop - 4;
                    DrawTxt(g, brInk, "GENERAL NOTES & LEGEND:", sx(spX + 3), sy(cy), sd(2.3), true);
                    cy -= 6;
                    foreach (string note in cfg.GeneralNotes)
                    {
                        if (cy < nY + 12) break;
                        string t = note.Length > 58 ? note.Substring(0, 58) + "..." : note;
                        DrawTxt(g, brInk, t, sx(spX + 3), sy(cy), sd(1.75), false);
                        cy -= 4.8;
                    }
                }

                // 2. Plan Viewport: Match Lines & Grid Bubbles
                var b = sh.ActiveBounds;
                double x0 = sh.WorldEToPaperX(b.EMin), x1 = sh.WorldEToPaperX(b.EMax);
                double y0 = sh.WorldNToPaperY(b.NMin), y1 = sh.WorldNToPaperY(b.NMax);

                if (cfg.ShowMatchLines)
                {
                    g.DrawRectangle(penMl, sx(x0), sy(y1), sd(x1 - x0), sd(y1 - y0));
                    DrawTxt(g, brMl, string.Format(CultureInfo.InvariantCulture, "M.L. N {0:0} - CONT. ON {1}", b.NMax, cfg.MatchLineNorthDwg),
                        sx(0.5 * (x0 + x1) - 36), sy(y1 + 5.5), sd(2.3), true);
                    DrawTxt(g, brMl, string.Format(CultureInfo.InvariantCulture, "M.L. N {0:0} - {1}", b.NMin, cfg.MatchLineSouthDwg),
                        sx(0.5 * (x0 + x1) - 34), sy(y0 - 2.0), sd(2.3), true);
                }

                if (cfg.ShowStructuralGridBubbles)
                {
                    foreach (var gr in _plan.GridLines)
                    {
                        if (gr.IsEastWest)
                        {
                            double py = sh.WorldNToPaperY(gr.CoordinateMm);
                            g.DrawLine(penGrid, sx(x0 - 4), sy(py), sx(x1 + 4), sy(py));
                            g.DrawEllipse(penStru, sx(x0 - 11.5), sy(py + 3.5), sd(7), sd(7));
                            DrawTxt(g, brInk, gr.Label, sx(x0 - 9.2), sy(py + 1.8), sd(2.3), true);
                        }
                        else
                        {
                            double px = sh.WorldEToPaperX(gr.CoordinateMm);
                            g.DrawLine(penGrid, sx(px), sy(y0 - 4), sx(px), sy(y1 + 4));
                            g.DrawEllipse(penStru, sx(px - 3.5), sy(y1 + 11.5), sd(7), sd(7));
                            DrawTxt(g, brInk, gr.Label, sx(px - 1.3), sy(y1 + 9.8), sd(2.3), true);
                        }
                    }
                }

                // 3. Structural Steel
                if (cfg.ShowStructuralSteel)
                {
                    foreach (var st in _plan.VisibleStructures)
                    {
                        if (string.Equals(st.Kind, "COLUMN", StringComparison.OrdinalIgnoreCase))
                        {
                            double cx = sh.WorldEToPaperX(st.Start.E), cy = sh.WorldNToPaperY(st.Start.N);
                            g.DrawRectangle(penStru, sx(cx - 2), sy(cy + 2), sd(4), sd(4));
                        }
                        else if (string.Equals(st.Kind, "BEAM", StringComparison.OrdinalIgnoreCase))
                        {
                            g.DrawLine(penStru, sx(sh.WorldEToPaperX(st.Start.E)), sy(sh.WorldNToPaperY(st.Start.N)),
                                sx(sh.WorldEToPaperX(st.End.E)), sy(sh.WorldNToPaperY(st.End.N)));
                        }
                        else
                        {
                            double rx = sh.WorldEToPaperX(st.BoxMin.E), ry2 = sh.WorldNToPaperY(st.BoxMax.N);
                            double rw = sh.WorldEToPaperX(st.BoxMax.E) - rx;
                            double rh = ry2 - sh.WorldNToPaperY(st.BoxMin.N);
                            if (rw > 0.5 && rh > 0.5)
                                g.DrawRectangle(penStru, sx(rx), sy(ry2), sd(rw), sd(rh));
                        }
                    }
                }

                // 4. Equipment & Nozzles
                if (cfg.ShowEquipmentOutlines)
                {
                    foreach (var eq in _plan.VisibleEquipment)
                    {
                        double cx = sh.WorldEToPaperX(eq.Position.E), cy = sh.WorldNToPaperY(eq.Position.N);
                        if (eq.IsVerticalCylinder && eq.DiameterMm > 50)
                        {
                            double r = (eq.DiameterMm * 0.5) / sh.ScaleDenom;
                            g.DrawEllipse(penEq, sx(cx - r), sy(cy + r), sd(r * 2), sd(r * 2));
                            g.DrawLine(penGrid, sx(cx - r - 2), sy(cy), sx(cx + r + 2), sy(cy));
                            g.DrawLine(penGrid, sx(cx), sy(cy - r - 2), sx(cx), sy(cy + r + 2));
                        }
                        else
                        {
                            double rx = sh.WorldEToPaperX(eq.BoxMin.E), ryTop = sh.WorldNToPaperY(eq.BoxMax.N);
                            double rw = Math.Max(3, sh.WorldEToPaperX(eq.BoxMax.E) - rx);
                            double rh = Math.Max(3, ryTop - sh.WorldNToPaperY(eq.BoxMin.N));
                            g.DrawRectangle(penEq, sx(rx), sy(ryTop), sd(rw), sd(rh));
                        }
                    }
                }

                // 5. Piping Runs
                foreach (var p in _plan.VisiblePipes)
                {
                    double px1 = sh.WorldEToPaperX(p.Start.E), py1 = sh.WorldNToPaperY(p.Start.N);
                    double px2 = sh.WorldEToPaperX(p.End.E), py2 = sh.WorldNToPaperY(p.End.N);
                    if (p.IsVertical)
                    {
                        double r = Math.Max(1.4, (p.OdMm * 0.5) / sh.ScaleDenom);
                        g.DrawEllipse(penPipe, sx(px1 - r), sy(py1 + r), sd(r * 2), sd(r * 2));
                        continue;
                    }
                    double dx = px2 - px1, dy = py2 - py1, len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 0.2) continue;
                    double nx = -dy / len, ny = dx / len;
                    bool dbl = cfg.ShouldDrawDoubleLine(p.BoreMm);
                    double hOd = Math.Max(1.0, (p.OdMm * 0.5) / sh.ScaleDenom);

                    if (dbl)
                    {
                        g.DrawLine(penPipeDbl, sx(px1 + nx * hOd), sy(py1 + ny * hOd), sx(px2 + nx * hOd), sy(py2 + ny * hOd));
                        g.DrawLine(penPipeDbl, sx(px1 - nx * hOd), sy(py1 - ny * hOd), sx(px2 - nx * hOd), sy(py2 - ny * hOd));
                        g.DrawLine(penCl, sx(px1), sy(py1), sx(px2), sy(py2));
                    }
                    else
                    {
                        g.DrawLine(penPipe, sx(px1), sy(py1), sx(px2), sy(py2));
                    }

                    if (cfg.ShowInsulationEnvelope && p.InsulationThkMm > 5)
                    {
                        double hIn = ((p.OdMm * 0.5) + p.InsulationThkMm) / sh.ScaleDenom;
                        g.DrawLine(penInsu, sx(px1 + nx * hIn), sy(py1 + ny * hIn), sx(px2 + nx * hIn), sy(py2 + ny * hIn));
                        g.DrawLine(penInsu, sx(px1 - nx * hIn), sy(py1 - ny * hIn), sx(px2 - nx * hIn), sy(py2 - ny * hIn));
                    }
                }

                // 6. Valves & Supports
                if (cfg.ShowValvesAndFittings)
                {
                    foreach (var c in _plan.VisibleComponents)
                    {
                        if (!string.Equals(c.CompType, "VALV", StringComparison.OrdinalIgnoreCase)) continue;
                        double vx = sh.WorldEToPaperX(c.Position.E), vy = sh.WorldNToPaperY(c.Position.N);
                        g.DrawLine(penValv, sx(vx - 2.6), sy(vy - 1.8), sx(vx + 2.6), sy(vy + 1.8));
                        g.DrawLine(penValv, sx(vx - 2.6), sy(vy + 1.8), sx(vx + 2.6), sy(vy - 1.8));
                        g.DrawLine(penValv, sx(vx - 2.6), sy(vy - 1.8), sx(vx - 2.6), sy(vy + 1.8));
                        g.DrawLine(penValv, sx(vx + 2.6), sy(vy - 1.8), sx(vx + 2.6), sy(vy + 1.8));
                    }
                }
                if (cfg.ShowSupportTags)
                {
                    foreach (var sup in _plan.VisibleSupports)
                    {
                        double mx = sh.WorldEToPaperX(sup.Position.E), my = sh.WorldNToPaperY(sup.Position.N);
                        g.DrawRectangle(penSupp, sx(mx - 2.2), sy(my + 2.2), sd(4.4), sd(4.4));
                    }
                }

                // 7. Labels
                foreach (var lb in _plan.Labels)
                {
                    Brush br = lb.Category == "EQUI" || lb.Category == "NOZZ" ? brEq
                             : lb.Category == "SUPP" ? brSupp
                             : lb.Category == "TIEIN" ? brMl : brInk;
                    if (lb.HasLeader)
                        g.DrawLine(penThin, sx(lb.AnchorX), sy(lb.AnchorY), sx(lb.PaperX), sy(lb.PaperY + 1));
                    DrawTxt(g, br, lb.Text, sx(lb.PaperX), sy(lb.PaperY + lb.TextHeightMm), sd(lb.TextHeightMm), lb.Category == "EQUI");
                    if (!string.IsNullOrEmpty(lb.SubText))
                        DrawTxt(g, br, lb.SubText, sx(lb.PaperX), sy(lb.PaperY - 0.3), sd(lb.TextHeightMm * 0.85), false);
                }

                // 8. Auto Dimensions
                if (cfg.ShowAutoDimensions)
                {
                    foreach (var d in _plan.Dimensions)
                    {
                        if (d.IsHorizontal)
                        {
                            double dy = d.Y1 + d.DimLineOffsetMm;
                            g.DrawLine(penDim, sx(d.X1), sy(d.Y1), sx(d.X1), sy(dy));
                            g.DrawLine(penDim, sx(d.X2), sy(d.Y2), sx(d.X2), sy(dy));
                            g.DrawLine(penDim, sx(d.X1), sy(dy), sx(d.X2), sy(dy));
                            DrawTxt(g, brDim, d.Label, sx(0.5 * (d.X1 + d.X2) - 4), sy(dy + 3.2), sd(2.0), false);
                        }
                        else
                        {
                            double dx = d.X1 + d.DimLineOffsetMm;
                            g.DrawLine(penDim, sx(d.X1), sy(d.Y1), sx(dx), sy(d.Y1));
                            g.DrawLine(penDim, sx(d.X2), sy(d.Y2), sx(dx), sy(d.Y2));
                            g.DrawLine(penDim, sx(dx), sy(d.Y1), sx(dx), sy(d.Y2));
                            DrawTxt(g, brDim, d.Label, sx(dx + 1.5), sy(0.5 * (d.Y1 + d.Y2) + 1.5), sd(1.9), false);
                        }
                    }
                }

                // 9. SECTION A-A Cut & Viewport
                if (cfg.IncludeSectionCutA && sh.HasSectionView)
                {
                    if (cfg.SectionCutIsEastWest)
                    {
                        double cy = sh.WorldNToPaperY(cfg.SectionCutCoordMm);
                        g.DrawLine(penSec, sx(x0 - 3), sy(cy), sx(x1 + 3), sy(cy));
                        DrawTxt(g, brSec, "A", sx(x0 - 7), sy(cy + 5), sd(3.2), true);
                        DrawTxt(g, brSec, "A", sx(x1 + 4), sy(cy + 5), sd(3.2), true);
                    }
                    else
                    {
                        double cx = sh.WorldEToPaperX(cfg.SectionCutCoordMm);
                        g.DrawLine(penSec, sx(cx), sy(y0 - 3), sx(cx), sy(y1 + 3));
                        DrawTxt(g, brSec, "A", sx(cx + 3), sy(y1 + 5), sd(3.2), true);
                    }

                    g.DrawRectangle(penSec, sx(sh.SecViewX), sy(sh.SecViewY + sh.SecViewH), sd(sh.SecViewW), sd(sh.SecViewH));
                    DrawTxt(g, brSec, string.Format(CultureInfo.InvariantCulture, "SECTION A-A (PIPING RACK / ELEVATION CUT - SCALE 1:{0:0})", sh.ScaleDenom),
                        sx(sh.SecViewX + 4), sy(sh.SecViewY + sh.SecViewH - 2.5), sd(2.5), true);

                    double hMin = cfg.SectionCutIsEastWest ? b.EMin : b.NMin;
                    double hMax = cfg.SectionCutIsEastWest ? b.EMax : b.NMax;
                    double elMin = Math.Min(0, b.ElMin);
                    double elMax = Math.Max(elMin + 3000, b.ElMax + 1000);
                    double secSc = Math.Max((hMax - hMin) / Math.Max(40, sh.SecViewW - 30), (elMax - elMin) / Math.Max(30, sh.SecViewH - 20));
                    double oxS = sh.SecViewX + 18, oyS = sh.SecViewY + 8;

                    double yG = oyS + (0 - elMin) / secSc;
                    g.DrawLine(penStru, sx(oxS - 4), sy(yG), sx(oxS + (hMax - hMin) / secSc + 4), sy(yG));
                    DrawTxt(g, brInk, "GRADE EL. +0.000", sx(oxS - 2), sy(yG - 1), sd(1.8), false);

                    foreach (var bm in _plan.SectionBeams)
                    {
                        double bx1 = oxS + (bm.HorizStartMm - hMin) / secSc;
                        double bx2 = oxS + (bm.HorizEndMm - hMin) / secSc;
                        double byT = oyS + (bm.TosElevMm - elMin) / secSc;
                        double bh = Math.Max(2, bm.DepthMm / secSc);
                        g.DrawRectangle(penStru, sx(bx1), sy(byT), sd(Math.Max(2, bx2 - bx1)), sd(bh));
                        DrawTxt(g, brInk, "TOS " + Point3D.FormatElevationM(bm.TosElevMm), sx(bx2 + 2), sy(byT + 1), sd(1.8), false);
                    }
                    foreach (var sp in _plan.SectionPipes)
                    {
                        double px = oxS + (sp.HorizCoordMm - hMin) / secSc;
                        double py = oyS + (sp.ElevCenterMm - elMin) / secSc;
                        double r = Math.Max(1.4, (sp.OdMm * 0.5) / secSc);
                        g.DrawEllipse(penPipe, sx(px - r), sy(py + r), sd(r * 2), sd(r * 2));
                        DrawTxt(g, brInk, sp.NpsSize + " " + Point3D.FormatElevationM(sp.BopElevMm), sx(px - 4), sy(py + r + 3.5), sd(1.6), false);
                    }
                }
            }
        }

        private static void DrawTxt(Graphics g, Brush br, string txt, float x, float y, float pxH, bool bold)
        {
            if (string.IsNullOrEmpty(txt) || pxH < 3.0f) return;
            float em = Math.Max(4.5f, Math.Min(42f, pxH * 0.92f));
            using (var f = new Font("Consolas", em, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                g.DrawString(txt, f, br, x, y);
        }
    }
}
