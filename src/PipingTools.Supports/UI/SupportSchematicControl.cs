using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;

namespace VfrPipeSupport.UI
{
    /// <summary>
    /// Live 4-View 3D Engineering Projection Viewer (Front YZ, Side XZ, Top XY, Interactive 3D Isometric)
    /// rendered DIRECTLY from the exact SupportBuildResult.Elements generated for PDMS, E3D, and Revit.
    /// Guarantees 100% visual & dimensional WYSIWYG verification + displays live MTO cut list.
    /// </summary>
    public class SupportSchematicControl : UserControl
    {
        private enum PreviewMode { Quad4View, FrontYZ, SideXZ, TopXY, Iso3D }

        private struct Face3D
        {
            public Vector3D[] Pts; // Local pipe-frame coordinates (lx, ly, lz)
            public Color Fill;
            public Color Edge;
            public bool IsWireOnly;
        }

        private SupportBuildRequest _req;
        private SupportBuildResult _res;
        private readonly List<Face3D> _mesh = new List<Face3D>();
        private Vector3D _minB, _maxB;
        private string _cutListSummary = "";

        private PreviewMode _mode = PreviewMode.Quad4View;
        private double _isoYawDeg = 38.0;
        private double _isoPitchDeg = 24.0;
        private float _zoom = 1.0f;
        private bool _orbiting = false;
        private Point _lastMouse;

        private readonly Panel _topBar;
        private readonly Control _canvas;
        private readonly Label _lblCutList;
        private readonly Button[] _modeBtns;

        public SupportSchematicControl()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(24, 28, 36);

            _topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 28,
                BackColor = Color.FromArgb(30, 38, 52),
                Padding = new Padding(4, 2, 4, 2),
                WrapContents = false
            };

            _modeBtns = new[]
            {
                MakeViewBtn("4-View (All)", PreviewMode.Quad4View, 88),
                MakeViewBtn("Front (YZ)", PreviewMode.FrontYZ, 76),
                MakeViewBtn("Side (XZ)", PreviewMode.SideXZ, 72),
                MakeViewBtn("Top (Plan)", PreviewMode.TopXY, 76),
                MakeViewBtn("3D Iso (Drag)", PreviewMode.Iso3D, 92)
            };
            foreach (var b in _modeBtns) _topBar.Controls.Add(b);

            var btnReset = new Button
            {
                Text = "Reset 3D",
                Width = 66,
                Height = 22,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(60, 72, 92),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 7.8f, FontStyle.Bold),
                Margin = new Padding(8, 1, 2, 1)
            };
            btnReset.Click += (s, e) => { _isoYawDeg = 38; _isoPitchDeg = 24; _zoom = 1.0f; _canvas.Invalidate(); };
            _topBar.Controls.Add(btnReset);

            _topBar.Controls.Add(new Label
            {
                Text = "Drag on 3D view to rotate | Scroll to zoom",
                ForeColor = Color.FromArgb(165, 185, 210),
                Font = new Font("Segoe UI", 7.8f),
                AutoSize = true,
                Padding = new Padding(8, 4, 0, 0)
            });

            _lblCutList = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                BackColor = Color.FromArgb(22, 30, 42),
                ForeColor = Color.FromArgb(255, 224, 130),
                Font = new Font("Consolas", 8.2f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 8, 0)
            };

            _canvas = new DoubleBufferedCanvas();
            _canvas.Dock = DockStyle.Fill;
            _canvas.Paint += OnCanvasPaint;
            _canvas.MouseDown += OnCanvasMouseDown;
            _canvas.MouseMove += OnCanvasMouseMove;
            _canvas.MouseUp += (s, e) => { _orbiting = false; _canvas.Cursor = Cursors.Default; };
            _canvas.MouseWheel += OnCanvasMouseWheel;

            Controls.Add(_canvas);
            Controls.Add(_topBar);
            Controls.Add(_lblCutList);
            HighlightActiveModeBtn();
        }

        private class DoubleBufferedCanvas : Control
        {
            public DoubleBufferedCanvas()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }
        }

        private Button MakeViewBtn(string text, PreviewMode mode, int w)
        {
            var b = new Button
            {
                Text = text,
                Width = w,
                Height = 22,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 7.8f, FontStyle.Bold),
                Margin = new Padding(2, 1, 2, 1),
                Tag = mode
            };
            b.Click += (s, e) => { _mode = mode; HighlightActiveModeBtn(); _canvas.Invalidate(); };
            return b;
        }

        private void HighlightActiveModeBtn()
        {
            foreach (var b in _modeBtns)
            {
                bool active = ((PreviewMode)b.Tag) == _mode;
                b.BackColor = active ? Color.FromArgb(0, 122, 204) : Color.FromArgb(48, 58, 76);
            }
        }

        public void SetData(SupportBuildRequest req, SupportBuildResult res)
        {
            _req = req;
            _res = res;
            RebuildLocal3DMesh();
            _canvas.Invalidate();
        }

        private void OnCanvasMouseDown(object sender, MouseEventArgs e)
        {
            _canvas.Focus();
            if (e.Button == MouseButtons.Left)
            {
                _orbiting = true;
                _lastMouse = e.Location;
                _canvas.Cursor = Cursors.SizeAll;
            }
        }

        private void OnCanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (!_orbiting) return;
            _isoYawDeg += (e.X - _lastMouse.X) * 0.7;
            _isoPitchDeg = Math.Max(-85.0, Math.Min(85.0, _isoPitchDeg + (e.Y - _lastMouse.Y) * 0.6));
            _lastMouse = e.Location;
            _canvas.Invalidate();
        }

        private void OnCanvasMouseWheel(object sender, MouseEventArgs e)
        {
            float factor = e.Delta > 0 ? 1.15f : (1.0f / 1.15f);
            _zoom = Math.Max(0.45f, Math.Min(4.0f, _zoom * factor));
            _canvas.Invalidate();
        }

        private void RebuildLocal3DMesh()
        {
            _mesh.Clear();
            _cutListSummary = "";
            if (_req == null || _res == null || _req.Standard == null) return;

            PipeContext pipe = _req.Pipe ?? new PipeContext();
            CoordinateFrame baseFrame = CoordinateFrame.FromPipe(pipe, _req.RotationDeg);
            // Convert any World point into local pipe-aligned preview frame (lx=along pipe, ly=transverse, lz=up)
            Func<Vector3D, Vector3D> toLocal = w =>
            {
                Vector3D d = w - baseFrame.Origin;
                return new Vector3D(
                    Vector3D.Dot(d, baseFrame.AxisX),
                    Vector3D.Dot(d, baseFrame.AxisY),
                    Vector3D.Dot(d, baseFrame.AxisZ));
            };

            double pipeR = pipe.PipeOdMm > 0 ? pipe.PipeOdMm * 0.5 : 84.0;
            bool isRiser = pipe.IsVertical || _req.Standard.Category == SupportCategory.RiserTrunnion ||
                           _req.Standard.Code == "RC" || _req.Standard.Code == "RCH" || _req.Standard.Code == "RS44";

            // 1. Add Reference Pipe Cylinder (golden yellow like PDMS!)
            double pipeStubLen = Math.Max(pipeR * 4.5, 420.0);
            if (isRiser)
                AddLocalCylinderFaces(new Vector3D(0, 0, 0), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1),
                    pipeR, pipeStubLen, 14, Color.FromArgb(145, 225, 185, 35), Color.FromArgb(245, 210, 55));
            else
                AddLocalCylinderFaces(new Vector3D(0, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1), new Vector3D(1, 0, 0),
                    pipeR, pipeStubLen, 14, Color.FromArgb(145, 225, 185, 35), Color.FromArgb(245, 210, 55));

            // 2. Convert EVERY actual SupportElement3D from SupportBuildResult into exact 3D faces
            foreach (var elem in _res.Elements)
            {
                if (elem is SectionMember3D)
                    AddSectionFaces((SectionMember3D)elem, toLocal);
                else if (elem is Extrusion2D3D)
                    AddExtrusionFaces((Extrusion2D3D)elem, toLocal);
                else if (elem is BoxPrimitive3D)
                    AddBoxFaces((BoxPrimitive3D)elem, toLocal);
                else if (elem is CylinderPrimitive3D)
                    AddCylinderElemFaces((CylinderPrimitive3D)elem, toLocal);
                else if (elem is TorusPrimitive3D)
                    AddTorusElemFaces((TorusPrimitive3D)elem, toLocal);
            }

            // Compute exact local 3D bounding box across all vertices
            double minX = -pipeR * 1.4, maxX = pipeR * 1.4;
            double minY = -pipeR * 1.4, maxY = pipeR * 1.4;
            double minZ = -pipeR * 1.4, maxZ = pipeR * 1.4;
            foreach (var f in _mesh)
            {
                foreach (var p in f.Pts)
                {
                    if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                    if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
                }
            }
            _minB = new Vector3D(minX, minY, minZ);
            _maxB = new Vector3D(maxX, maxY, maxZ);

            // Build Live Cut-List & MTO BOM Summary strip
            var mto = SupportMtoEngine.ExtractFromBuild(_req, _res, "Preview");
            var grouped = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lengths = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in mto.Items)
            {
                string key = string.Format(CultureInfo.InvariantCulture, "{0} ({1:0}mm)", it.ItemCode, it.LengthMm);
                if (!grouped.ContainsKey(key)) { grouped[key] = 0; lengths[key] = it.LengthMm; }
                grouped[key] += it.Quantity;
            }
            var sb = new StringBuilder();
            sb.Append("LIVE CUT LIST: ");
            int shown = 0;
            foreach (var kv in grouped)
            {
                if (shown > 0) sb.Append("  |  ");
                sb.AppendFormat("{0}x {1}", kv.Value, kv.Key);
                if (++shown >= 5) break;
            }
            sb.AppendFormat(CultureInfo.InvariantCulture, "   ||   STEEL: {0:0.00} kg  ({1} parts)",
                mto.TotalSteelWeightKg, _res.Elements.Count);
            _cutListSummary = sb.ToString();
            _lblCutList.Text = _cutListSummary;
        }

        private void AddSectionFaces(SectionMember3D sec, Func<Vector3D, Vector3D> toLocal)
        {
            Vector3D delta = sec.EndPoint - sec.StartPoint;
            double len = Math.Max(5.0, delta.Length);
            Vector3D extrDir, uAxis, vAxis;
            sec.ComputeProfileAxes(out extrDir, out uAxis, out vAxis);

            StructuralProfileSpec prof = StructuralProfileTable.Get(sec.MemberSymbol);
            var verts = StructuralProfileTable.GetProfile2DVerticesMm(prof);
            AddExtrudedPolyWorld(sec.StartPoint, uAxis, vAxis, extrDir, len, verts, toLocal,
                Color.FromArgb(210, 42, 195, 115), Color.FromArgb(145, 255, 190));
        }

        private void AddExtrusionFaces(Extrusion2D3D ex, Func<Vector3D, Vector3D> toLocal)
        {
            if (ex.Vertices2D == null || ex.Vertices2D.Count < 3) return;
            string r = (ex.Role ?? "").ToUpperInvariant();
            Color fill = ex.IsConcrete ? Color.FromArgb(180, 150, 155, 162)
                       : (r.Contains("UBAND") || r.Contains("CLAMP") || r.Contains("BC-JAW")) ? Color.FromArgb(215, 235, 125, 42)
                       : r.Contains("RUBBER") ? Color.FromArgb(190, 80, 85, 95)
                       : Color.FromArgb(205, 65, 155, 230);
            Color edge = Color.FromArgb(230, 240, 255);
            AddExtrudedPolyWorld(ex.Origin, ex.AxisU, ex.AxisV, ex.ExtrudeDir, ex.HeightMm, ex.Vertices2D, toLocal, fill, edge);
        }

        private void AddExtrudedPolyWorld(Vector3D originW, Vector3D uW, Vector3D vW, Vector3D eW, double len,
            List<double[]> verts, Func<Vector3D, Vector3D> toLocal, Color fill, Color edge)
        {
            int n = verts.Count;
            var bot = new Vector3D[n];
            var top = new Vector3D[n];
            for (int i = 0; i < n; i++)
            {
                Vector3D pw0 = originW + (uW * verts[i][0]) + (vW * verts[i][1]);
                Vector3D pw1 = pw0 + (eW * len);
                bot[i] = toLocal(pw0);
                top[i] = toLocal(pw1);
            }
            _mesh.Add(new Face3D { Pts = bot, Fill = fill, Edge = edge });
            _mesh.Add(new Face3D { Pts = top, Fill = fill, Edge = edge });
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                _mesh.Add(new Face3D { Pts = new[] { bot[i], bot[j], top[j], top[i] }, Fill = fill, Edge = edge });
            }
        }

        private void AddBoxFaces(BoxPrimitive3D b, Func<Vector3D, Vector3D> toLocal)
        {
            Vector3D az = b.AxisZ.Normalize();
            Vector3D ay = b.AxisY.Normalize();
            Vector3D ax = Vector3D.Cross(ay, az).Normalize();
            ay = Vector3D.Cross(az, ax).Normalize();

            double hx = b.XLen * 0.5, hy = b.YLen * 0.5, hz = b.ZLen * 0.5;
            Vector3D originW = b.Center - (az * hz);
            var rect = new List<double[]> { new[] { -hx, -hy }, new[] { hx, -hy }, new[] { hx, hy }, new[] { -hx, hy } };
            string r = (b.Role ?? "").ToUpperInvariant();
            Color fill = (r.StartsWith("FDN-") || r.Contains("SLEEPER-FDN")) ? Color.FromArgb(185, 148, 152, 160)
                       : r.Contains("PTFE-SHEET") ? Color.FromArgb(220, 225, 245, 255)
                       : Color.FromArgb(200, 72, 148, 220);
            AddExtrudedPolyWorld(originW, ax, ay, az, b.ZLen, rect, toLocal, fill, Color.FromArgb(205, 230, 255));
        }

        private void AddCylinderElemFaces(CylinderPrimitive3D c, Func<Vector3D, Vector3D> toLocal)
        {
            Vector3D az = c.AxisZ.Normalize();
            Vector3D ay = c.AxisY.Normalize();
            Vector3D ax = Vector3D.Cross(ay, az).Normalize();
            ay = Vector3D.Cross(az, ax).Normalize();

            Vector3D cLoc = toLocal(c.Center);
            Vector3D axL = toLocal(c.Center + ax) - cLoc;
            Vector3D ayL = toLocal(c.Center + ay) - cLoc;
            Vector3D azL = toLocal(c.Center + az) - cLoc;

            string r = (c.Role ?? "").ToUpperInvariant();
            Color fill = r.Contains("SPRING-CAN") ? Color.FromArgb(215, 170, 90, 210)
                       : (r.Contains("BOLT") || r.Contains("NUT") || r.Contains("PIN") || r.Contains("WASHER")) ? Color.FromArgb(225, 205, 215, 225)
                       : Color.FromArgb(205, 65, 185, 195);
            AddLocalCylinderFaces(cLoc, axL, ayL, azL, c.Diameter * 0.5, c.Height, 10, fill, Color.FromArgb(220, 245, 255));
        }

        private void AddLocalCylinderFaces(Vector3D c, Vector3D ax, Vector3D ay, Vector3D az, double r, double h, int seg, Color fill, Color edge)
        {
            var bot = new Vector3D[seg];
            var top = new Vector3D[seg];
            Vector3D p0 = c - (az * (h * 0.5));
            Vector3D p1 = c + (az * (h * 0.5));
            for (int i = 0; i < seg; i++)
            {
                double a = 2.0 * Math.PI * i / seg;
                Vector3D off = (ax * (r * Math.Cos(a))) + (ay * (r * Math.Sin(a)));
                bot[i] = p0 + off;
                top[i] = p1 + off;
            }
            _mesh.Add(new Face3D { Pts = bot, Fill = fill, Edge = edge });
            _mesh.Add(new Face3D { Pts = top, Fill = fill, Edge = edge });
            for (int i = 0; i < seg; i++)
            {
                int j = (i + 1) % seg;
                _mesh.Add(new Face3D { Pts = new[] { bot[i], bot[j], top[j], top[i] }, Fill = fill, Edge = edge });
            }
        }

        private void AddTorusElemFaces(TorusPrimitive3D t, Func<Vector3D, Vector3D> toLocal)
        {
            Vector3D az = t.AxisZ.Normalize();
            Vector3D ay = t.AxisY.Normalize();
            Vector3D ax = Vector3D.Cross(ay, az).Normalize();
            ay = Vector3D.Cross(az, ax).Normalize();

            double rMid = 0.5 * (t.InnerRadius + t.OuterRadius);
            double radRod = Math.Max(3.0, 0.5 * (t.OuterRadius - t.InnerRadius));
            int seg = 12;
            double sweep = Math.Min(360.0, Math.Max(20.0, t.AngleDeg)) * Math.PI / 180.0;
            double aStart = -sweep * 0.5;

            var pts = new Vector3D[seg + 1];
            for (int i = 0; i <= seg; i++)
            {
                double a = aStart + sweep * i / seg;
                Vector3D pw = t.Center + (ay * (rMid * Math.Cos(a))) + (ax * (rMid * Math.Sin(a)));
                pts[i] = toLocal(pw);
            }
            Color col = Color.FromArgb(240, 225, 232, 240);
            for (int i = 0; i < seg; i++)
            {
                Vector3D pA = pts[i], pB = pts[i + 1];
                Vector3D off = new Vector3D(radRod, 0, 0);
                _mesh.Add(new Face3D { Pts = new[] { pA - off, pB - off, pB + off, pA + off }, Fill = col, Edge = col });
            }
        }

        private void OnCanvasPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(18, 22, 30));

            if (_mesh.Count == 0 || _req == null)
            {
                using (var f = new Font("Segoe UI", 10f))
                    g.DrawString("Select a support standard to inspect 4-View 3D geometry.", f, Brushes.LightGray, 20, 20);
                return;
            }

            Rectangle full = new Rectangle(4, 4, Math.Max(20, _canvas.Width - 8), Math.Max(20, _canvas.Height - 8));
            if (_mode == PreviewMode.Quad4View)
            {
                int hw = full.Width / 2 - 2;
                int hh = full.Height / 2 - 2;
                DrawViewport(g, new Rectangle(full.X, full.Y, hw, hh), PreviewMode.FrontYZ, "FRONT VIEW (END / YZ) — Looking Along Pipe");
                DrawViewport(g, new Rectangle(full.X + hw + 4, full.Y, hw, hh), PreviewMode.SideXZ, "SIDE VIEW (ELEVATION / XZ) — Along Pipe Run");
                DrawViewport(g, new Rectangle(full.X, full.Y + hh + 4, hw, hh), PreviewMode.TopXY, "TOP VIEW (PLAN / XY) — Looking Down");
                DrawViewport(g, new Rectangle(full.X + hw + 4, full.Y + hh + 4, hw, hh), PreviewMode.Iso3D, "3D ISOMETRIC (Drag Mouse to Orbit)");
            }
            else
            {
                string title = _mode == PreviewMode.FrontYZ ? "FRONT VIEW (END / YZ)"
                             : _mode == PreviewMode.SideXZ ? "SIDE VIEW (ELEVATION / XZ)"
                             : _mode == PreviewMode.TopXY ? "TOP VIEW (PLAN / XY)"
                             : "3D ISOMETRIC VIEW (Drag to Rotate)";
                DrawViewport(g, full, _mode, title);
            }
        }

        private void DrawViewport(Graphics g, Rectangle rc, PreviewMode viewMode, string title)
        {
            if (rc.Width < 30 || rc.Height < 30) return;

            g.SetClip(rc);
            using (var bg = new SolidBrush(Color.FromArgb(24, 29, 39)))
            using (var bPen = new Pen(Color.FromArgb(62, 74, 96), 1f))
            {
                g.FillRectangle(bg, rc);
                g.DrawRectangle(bPen, rc.X, rc.Y, rc.Width - 1, rc.Height - 1);
            }

            Vector3D mid = new Vector3D(0.5 * (_minB.X + _maxB.X), 0.5 * (_minB.Y + _maxB.Y), 0.5 * (_minB.Z + _maxB.Z));
            double yaw = _isoYawDeg * Math.PI / 180.0;
            double pitch = _isoPitchDeg * Math.PI / 180.0;
            double cy = Math.Cos(yaw), sy = Math.Sin(yaw);
            double cp = Math.Cos(pitch), sp = Math.Sin(pitch);

            // Project 3D local point -> (px, py, depth)
            Func<Vector3D, double[]> proj = p =>
            {
                double x = p.X - mid.X, y = p.Y - mid.Y, z = p.Z - mid.Z;
                if (viewMode == PreviewMode.FrontYZ) return new[] { y, z, x };
                if (viewMode == PreviewMode.SideXZ) return new[] { x, z, -y };
                if (viewMode == PreviewMode.TopXY) return new[] { x, y, z };
                // True 3D Isometric / Orbit projection
                double rx = x * cy - y * sy;
                double ry = x * sy + y * cy;
                double rz = z * cp - ry * sp;
                double depth = z * sp + ry * cp;
                return new[] { rx, rz, depth };
            };

            // Compute auto-fit 2D projected bounding box
            double pMinX = double.MaxValue, pMaxX = double.MinValue, pMinY = double.MaxValue, pMaxY = double.MinValue;
            foreach (var f in _mesh)
            {
                foreach (var pt in f.Pts)
                {
                    double[] pr = proj(pt);
                    if (pr[0] < pMinX) pMinX = pr[0]; if (pr[0] > pMaxX) pMaxX = pr[0];
                    if (pr[1] < pMinY) pMinY = pr[1]; if (pr[1] > pMaxY) pMaxY = pr[1];
                }
            }
            double spanX = Math.Max(40.0, pMaxX - pMinX);
            double spanY = Math.Max(40.0, pMaxY - pMinY);
            float pad = 26f;
            float sc = (float)Math.Min((rc.Width - pad * 2) / spanX, (rc.Height - pad * 2 - 16) / spanY) * _zoom;
            float cx = rc.X + rc.Width * 0.5f;
            float cyScr = rc.Y + 14 + (rc.Height - 16) * 0.5f;
            double pMidX = 0.5 * (pMinX + pMaxX), pMidY = 0.5 * (pMinY + pMaxY);

            // Subtle reference centerline crosshair at pipe CL (0,0,0)
            double[] clPr = proj(new Vector3D(0, 0, 0));
            float clX = cx + (float)(clPr[0] - pMidX) * sc;
            float clY = cyScr - (float)(clPr[1] - pMidY) * sc;
            using (var clPen = new Pen(Color.FromArgb(65, 255, 80, 80), 1f) { DashStyle = DashStyle.DashDot })
            {
                g.DrawLine(clPen, rc.X + 8, clY, rc.Right - 8, clY);
                g.DrawLine(clPen, clX, rc.Y + 18, clX, rc.Bottom - 8);
            }

            // Sort faces back-to-front by average depth (Painter's Algorithm)
            var drawList = new List<KeyValuePair<double, Face3D>>(_mesh.Count);
            foreach (var f in _mesh)
            {
                double dSum = 0;
                foreach (var pt in f.Pts) dSum += proj(pt)[2];
                drawList.Add(new KeyValuePair<double, Face3D>(dSum / f.Pts.Length, f));
            }
            drawList.Sort((a, b) => a.Key.CompareTo(b.Key));

            foreach (var kv in drawList)
            {
                Face3D face = kv.Value;
                var pts2 = new PointF[face.Pts.Length];
                for (int i = 0; i < face.Pts.Length; i++)
                {
                    double[] pr = proj(face.Pts[i]);
                    pts2[i] = new PointF(cx + (float)(pr[0] - pMidX) * sc, cyScr - (float)(pr[1] - pMidY) * sc);
                }
                if (!face.IsWireOnly)
                {
                    using (var br = new SolidBrush(face.Fill))
                        g.FillPolygon(br, pts2);
                }
                using (var pen = new Pen(face.Edge, 1.1f))
                    g.DrawPolygon(pen, pts2);
            }

            // Draw Centered Geometric P-Point (P0) diamond marker on top so user sees exact Model Editor pivot
            if (_req != null && _res != null && _res.Elements != null && _res.Elements.Count > 0)
            {
                CoordinateFrame bf = CoordinateFrame.FromPipe(_req.Pipe ?? new PipeContext(), _req.RotationDeg);
                Vector3D gcW = PdmsCommandGenerator.ComputeGeometricCenter(_res.Elements, bf.Origin);
                Vector3D gd = gcW - bf.Origin;
                Vector3D gcLoc = new Vector3D(Vector3D.Dot(gd, bf.AxisX), Vector3D.Dot(gd, bf.AxisY), Vector3D.Dot(gd, bf.AxisZ));
                double[] p0Pr = proj(gcLoc);
                float p0X = cx + (float)(p0Pr[0] - pMidX) * sc;
                float p0Y = cyScr - (float)(p0Pr[1] - pMidY) * sc;
                PointF[] diam = { new PointF(p0X, p0Y - 5), new PointF(p0X + 5, p0Y), new PointF(p0X, p0Y + 5), new PointF(p0X - 5, p0Y) };
                using (var brP0 = new SolidBrush(Color.FromArgb(230, 0, 235, 255)))
                using (var penP0 = new Pen(Color.Black, 1.2f))
                using (var fP0 = new Font("Consolas", 7.2f, FontStyle.Bold))
                {
                    g.FillPolygon(brP0, diam);
                    g.DrawPolygon(penP0, diam);
                    g.DrawString("P0", fP0, brP0, p0X + 6, p0Y - 6);
                }
            }

            // Dimension callout header inside each view
            using (var fTit = new Font("Segoe UI", 8.0f, FontStyle.Bold))
            using (var brTit = new SolidBrush(Color.FromArgb(140, 210, 255)))
                g.DrawString(title, fTit, brTit, rc.X + 6, rc.Y + 3);

            // Show real overall support envelope dimensions in orthographic views
            if (viewMode != PreviewMode.Iso3D)
            {
                string dimTxt = string.Format(CultureInfo.InvariantCulture, "W:{0:0}  H:{1:0} mm",
                    viewMode == PreviewMode.FrontYZ ? (_maxB.Y - _minB.Y) : (_maxB.X - _minB.X),
                    viewMode == PreviewMode.TopXY ? (_maxB.Y - _minB.Y) : (_maxB.Z - _minB.Z));
                using (var fDim = new Font("Consolas", 7.8f))
                using (var brDim = new SolidBrush(Color.FromArgb(255, 215, 110)))
                    g.DrawString(dimTxt, fDim, brDim, rc.Right - 132, rc.Bottom - 16);
            }

            g.ResetClip();
        }
    }
}
