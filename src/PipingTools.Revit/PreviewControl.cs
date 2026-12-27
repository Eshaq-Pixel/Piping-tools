using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using PipingIso.Core;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    public class PreviewControl : Control
    {
        IsoDrawing _d;
        double _zoom = 1, _px, _py;
        System.Drawing.Point _last;
        bool _drag;
        static readonly Dictionary<string, Image> _imgCache = new(StringComparer.OrdinalIgnoreCase);

        public PreviewControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(58, 63, 70);
        }

        public void SetDrawing(IsoDrawing d, bool resetZoom = true)
        {
            bool first = _d == null;
            _d = d;
            if (resetZoom || first) { _zoom = 1; _px = 0; _py = 0; }
            Invalidate();
        }

        static Image LoadCachedImage(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            if (_imgCache.TryGetValue(path, out var img)) return img;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                using var ms = new MemoryStream(bytes);
                img = Image.FromStream(ms);
                _imgCache[path] = img;
                return img;
            }
            catch { return null; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_d == null) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;

            double fit = Math.Min((Width - 20.0) / _d.Width, (Height - 20.0) / _d.Height);
            double k = fit * _zoom;
            double ox = (Width - _d.Width * k) / 2 + _px, oy = (Height - _d.Height * k) / 2 + _py;
            float X(double x) => (float)(ox + x * k);
            float Y(double y) => (float)(oy + (_d.Height - y) * k);

            g.FillRectangle(Brushes.White, (float)ox, (float)oy, (float)(_d.Width * k), (float)(_d.Height * k));

            // Draw embedded logos (Client / Consultant)
            if (_d.Images != null)
            {
                foreach (var im in _d.Images)
                {
                    var pic = LoadCachedImage(im.ImagePath);
                    if (pic == null) continue;
                    float ix = X(im.Pos.X);
                    float iy = Y(im.Pos.Y + im.Height);
                    float iw = (float)(im.Width * k);
                    float ih = (float)(im.Height * k);
                    g.DrawImage(pic, ix, iy, iw, ih);
                }
            }

            foreach (var layer in IsoDrawing.Layers.Values)
            {
                var col = Color.FromArgb(layer.R, layer.G, layer.B);
                using (var pen = new Pen(col, Math.Max(1f, (float)(layer.WidthMm * k))))
                using (var brush = new SolidBrush(col))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    foreach (var l in _d.Lines)
                        if (l.Layer == layer.Name) g.DrawLine(pen, X(l.A.X), Y(l.A.Y), X(l.B.X), Y(l.B.Y));
                    foreach (var c in _d.Circles)
                        if (c.Layer == layer.Name)
                        {
                            float r = (float)(c.R * k);
                            if (c.Filled) g.FillEllipse(brush, X(c.C.X) - r, Y(c.C.Y) - r, 2 * r, 2 * r);
                            else g.DrawEllipse(pen, X(c.C.X) - r, Y(c.C.Y) - r, 2 * r, 2 * r);
                        }
                    foreach (var pg in _d.Polys)
                    {
                        if (pg.Layer != layer.Name || pg.Pts.Length < 3) continue;
                        var pts = new PointF[pg.Pts.Length];
                        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(X(pg.Pts[i].X), Y(pg.Pts[i].Y));
                        g.FillPolygon(brush, pts);
                    }
                    foreach (var t in _d.Texts)
                    {
                        if (t.Layer != layer.Name) continue;
                        float px = (float)Math.Max(2.0, t.Height * k);
                        using (var font = new Font("Arial", px, FontStyle.Regular, GraphicsUnit.Pixel))
                        {
                            SizeF sz = g.MeasureString(t.Text, font);
                            GraphicsState gs = g.Save();
                            g.TranslateTransform(X(t.Pos.X), Y(t.Pos.Y));
                            g.RotateTransform((float)(-t.RotationDeg));
                            g.DrawString(t.Text, font, brush, t.Center ? -sz.Width / 2 : 0, -sz.Height / 2);
                            g.Restore(gs);
                        }
                    }
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            double f = e.Delta > 0 ? 1.15 : 1 / 1.15;
            _zoom *= f;
            _px *= f; _py *= f;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _drag = true; _last = e.Location; Cursor = Cursors.SizeAll; Focus(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; Cursor = Cursors.Default; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_drag) return;
            _px += e.X - _last.X; _py += e.Y - _last.Y; _last = e.Location; Invalidate();
        }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); _zoom = 1; _px = 0; _py = 0; Invalidate(); }
    }
}