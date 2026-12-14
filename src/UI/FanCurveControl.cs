using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SpectreHelper.UI
{
    public class FanCurveControl : Control
    {
        private List<CurvePoint> _points = new List<CurvePoint>();
        private int _dragIndex = -1;
        private double _currentTempC = double.NaN;

        public event EventHandler CurveChanged;

        public FanCurveControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
        }

        public void SetCurve(List<CurvePoint> points)
        {
            _points = points ?? AppSettings.DefaultCurve();
            Invalidate();
        }

        public void SetCurrentTemp(double tempC)
        {
            _currentTempC = tempC;
            Invalidate();
        }

        private float GetScale(Graphics g)
        {
            try
            {
                if (g != null && g.DpiX > 0) return Math.Max(1.0f, g.DpiX / 96.0f);
                using (var cg = CreateGraphics())
                    return Math.Max(1.0f, cg.DpiX / 96.0f);
            }
            catch { return 1.0f; }
        }

        private Rectangle PlotRect(float s)
        {
            int left = (int)Math.Round(42 * s);
            int top = (int)Math.Round(12 * s);
            int right = (int)Math.Round(14 * s);
            int bottom = (int)Math.Round(24 * s);
            int w = Math.Max(40, Width - left - right);
            int h = Math.Max(40, Height - top - bottom);
            return new Rectangle(left, top, w, h);
        }

        private PointF DataToPoint(int tempC, int level, Rectangle r)
        {
            float tx = (float)((tempC - 30.0) / 70.0); // 30°C .. 100°C
            float ty = (float)(level / 51.0);         // 0 .. 51
            if (tx < 0) tx = 0; if (tx > 1) tx = 1;
            if (ty < 0) ty = 0; if (ty > 1) ty = 1;
            return new PointF(r.Left + tx * r.Width, r.Bottom - ty * r.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = GetScale(g);
            var r = PlotRect(s);

            using (var bg = new SolidBrush(Theme.CardAlt))
                g.FillRectangle(bg, r);
            using (var border = new Pen(Theme.Border, 1f))
                g.DrawRectangle(border, r);

            using (var gridPen = new Pen(Color.FromArgb(48, 52, 64), 1f))
            using (var labelFont = Theme.MakeFont(7.5f, FontStyle.Regular))
            using (var labelBr = new SolidBrush(Theme.Muted))
            using (var rightFmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            using (var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
            {
                // Horizontal grid (0, 25, 50, 75, 100%)
                for (int pct = 0; pct <= 100; pct += 25)
                {
                    int lv = (int)Math.Round(pct * 51.0 / 100.0);
                    float y = DataToPoint(30, lv, r).Y;
                    g.DrawLine(gridPen, r.Left, y, r.Right, y);
                    g.DrawString(pct + "%", labelFont, labelBr, new RectangleF(2, y - 8 * s, r.Left - 6 * s, 16 * s), rightFmt);
                }
                // Vertical grid (30..100°C)
                for (int t = 30; t <= 100; t += 10)
                {
                    float x = DataToPoint(t, 0, r).X;
                    g.DrawLine(gridPen, x, r.Top, x, r.Bottom);
                    g.DrawString(t + "°", labelFont, labelBr, new RectangleF(x - 16 * s, r.Bottom + 3 * s, 32 * s, 18 * s), centerFmt);
                }
            }

            // Current live temp vertical marker
            if (!double.IsNaN(_currentTempC) && _currentTempC >= 30 && _currentTempC <= 100)
            {
                float cx = DataToPoint((int)Math.Round(_currentTempC), 0, r).X;
                using (var tp = new Pen(Theme.Warn, Math.Max(1.5f, 1.5f * s)) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(tp, cx, r.Top, cx, r.Bottom);
                }
            }

            if (_points == null || _points.Count < 2) return;

            var pts = new PointF[_points.Count];
            for (int i = 0; i < _points.Count; i++)
                pts[i] = DataToPoint(_points[i].TempC, _points[i].Level, r);

            // Filled area under curve
            using (var path = new GraphicsPath())
            {
                path.AddLine(pts[0].X, r.Bottom, pts[0].X, pts[0].Y);
                path.AddLines(pts);
                path.AddLine(pts[pts.Length - 1].X, pts[pts.Length - 1].Y, pts[pts.Length - 1].X, r.Bottom);
                path.CloseFigure();
                using (var fill = new SolidBrush(Color.FromArgb(45, Theme.Accent)))
                    g.FillPath(fill, path);
            }

            using (var linePen = new Pen(Theme.Accent, Math.Max(2f, 2f * s)))
                g.DrawLines(linePen, pts);

            using (var nodeBr = new SolidBrush(Theme.Accent))
            using (var hotBr = new SolidBrush(Color.White))
            using (var tipFont = Theme.MakeFont(7.5f, FontStyle.Bold))
            {
                for (int i = 0; i < pts.Length; i++)
                {
                    float rad = ((i == _dragIndex) ? 6.5f : 5f) * s;
                    g.FillEllipse(i == _dragIndex ? hotBr : nodeBr, pts[i].X - rad, pts[i].Y - rad, rad * 2, rad * 2);
                    using (var ring = new Pen(Color.White, Math.Max(1.2f, 1.2f * s)))
                        g.DrawEllipse(ring, pts[i].X - rad, pts[i].Y - rad, rad * 2, rad * 2);

                    if (i == _dragIndex)
                    {
                        string lbl = string.Format("{0}°C → {1}%", _points[i].TempC, (int)Math.Round(_points[i].Level * 100.0 / 51.0));
                        SizeF sz = g.MeasureString(lbl, tipFont);
                        float lx = Math.Max(r.Left + 4, Math.Min(r.Right - sz.Width - 4, pts[i].X - sz.Width / 2f));
                        float ly = Math.Max(r.Top + 2, pts[i].Y - sz.Height - rad - 3);
                        g.DrawString(lbl, tipFont, hotBr, lx, ly);
                    }
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_points == null) return;
            float s = GetScale(null);
            var r = PlotRect(s);
            _dragIndex = -1;
            float bestDist = 18f * s;
            for (int i = 0; i < _points.Count; i++)
            {
                var p = DataToPoint(_points[i].TempC, _points[i].Level, r);
                float dx = e.X - p.X;
                float dy = e.Y - p.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d < bestDist)
                {
                    bestDist = d;
                    _dragIndex = i;
                }
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragIndex < 0 || _points == null || _dragIndex >= _points.Count) return;

            float s = GetScale(null);
            var r = PlotRect(s);
            double tx = (e.X - r.Left) / (double)Math.Max(1, r.Width);
            double ty = (r.Bottom - e.Y) / (double)Math.Max(1, r.Height);

            int tempC = (int)Math.Round(30.0 + tx * 70.0);
            int level = (int)Math.Round(ty * 51.0);

            int minT = _dragIndex > 0 ? _points[_dragIndex - 1].TempC + 2 : 30;
            int maxT = _dragIndex < _points.Count - 1 ? _points[_dragIndex + 1].TempC - 2 : 98;
            tempC = AppSettings.Clamp(tempC, minT, maxT);
            level = AppSettings.Clamp(level, 0, 51);

            _points[_dragIndex].TempC = tempC;
            _points[_dragIndex].Level = level;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragIndex >= 0)
            {
                _dragIndex = -1;
                Invalidate();
                var h = CurveChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }
    }
}
