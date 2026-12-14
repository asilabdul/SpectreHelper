using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SpectreHelper.UI
{
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(20, 22, 27);
        public static readonly Color Card = Color.FromArgb(30, 33, 41);
        public static readonly Color CardAlt = Color.FromArgb(38, 42, 52);
        public static readonly Color MenuBg = Color.FromArgb(27, 30, 38);
        public static readonly Color MenuHover = Color.FromArgb(46, 118, 212);
        public static readonly Color Border = Color.FromArgb(52, 57, 70);
        public static readonly Color Text = Color.FromArgb(238, 240, 244);
        public static readonly Color Muted = Color.FromArgb(148, 156, 170);
        public static readonly Color Accent = Color.FromArgb(56, 148, 255);
        public static readonly Color AccentDark = Color.FromArgb(26, 92, 180);
        public static readonly Color Good = Color.FromArgb(46, 204, 113);
        public static readonly Color Warn = Color.FromArgb(240, 190, 40);
        public static readonly Color Danger = Color.FromArgb(240, 85, 65);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
            }
            catch { }
        }

        public static Font MakeFont(float size, FontStyle style)
        {
            return new Font("Segoe UI", size, style, GraphicsUnit.Point);
        }

        public static Panel MakeFlowCard()
        {
            var p = new Panel();
            p.BackColor = Card;
            p.Dock = DockStyle.Fill;
            p.AutoSize = true;
            p.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            p.Padding = new Padding(12, 10, 12, 10);
            p.Margin = new Padding(0, 0, 0, 8);
            p.Resize += delegate { p.Invalidate(); };
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Border, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return p;
        }

        public static Panel MakeFillCard(int minHeight)
        {
            var p = new Panel();
            p.BackColor = Card;
            p.Dock = DockStyle.Fill;
            p.AutoSize = true;
            p.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            p.MinimumSize = new Size(0, minHeight);
            p.Padding = new Padding(12, 10, 12, 10);
            p.Margin = new Padding(0, 0, 0, 4);
            p.Resize += delegate { p.Invalidate(); };
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Border, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return p;
        }

        public static Label MakeAutoLabel(string text, float size, FontStyle style, Color color)
        {
            var l = new Label();
            l.Text = text;
            l.UseMnemonic = false;
            l.Font = MakeFont(size, style);
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            l.AutoSize = true;
            l.Margin = new Padding(0, 2, 6, 2);
            return l;
        }

        public static Button MakeFlatButton(string text, Color back, float fontSize, FontStyle style)
        {
            var b = new Button();
            b.Text = text;
            b.UseMnemonic = false;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 58, 74);
            b.BackColor = back;
            b.ForeColor = Text;
            b.Font = MakeFont(fontSize, style);
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Padding = new Padding(8, 2, 8, 2);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
            return b;
        }

        public static Button MakeFillButton(string text, Color back, float fontSize, FontStyle style)
        {
            var b = new Button();
            b.Text = text;
            b.UseMnemonic = false;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 58, 74);
            b.BackColor = back;
            b.ForeColor = Text;
            b.Font = MakeFont(fontSize, style);
            b.Dock = DockStyle.Fill;
            b.AutoEllipsis = false;
            b.Padding = new Padding(2, 0, 2, 0);
            b.Margin = new Padding(2, 2, 2, 2);
            b.MinimumSize = new Size(0, 28);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
            return b;
        }

        public static void StylePill(Button b, bool active)
        {
            b.BackColor = active ? Accent : CardAlt;
            b.ForeColor = active ? Color.White : Text;
            b.FlatAppearance.BorderColor = active ? Accent : Border;
            b.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(72, 160, 255) : Color.FromArgb(52, 58, 74);
        }

        public static Icon LoadAppIcon()
        {
            try
            {
                string exe = Application.ExecutablePath;
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                {
                    var extracted = Icon.ExtractAssociatedIcon(exe);
                    if (extracted != null) return extracted;
                }
            }
            catch { }
            return CreateTurbineIcon(64, true);
        }

        public static Icon CreateTrayIcon(bool elevated)
        {
            return CreateTurbineIcon(32, elevated);
        }

        public static Icon CreateTurbineIcon(int size, bool elevated)
        {
            using (var bmp = new Bitmap(size, size))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float s = size;
                float pad = s * 0.055f;
                float x0 = pad, y0 = pad, x1 = s - pad, y1 = s - pad;
                float ch = s * 0.21f;

                using (var badge = new GraphicsPath())
                {
                    badge.AddPolygon(new PointF[]
                    {
                        new PointF(x0 + ch, y0),
                        new PointF(x1 - ch, y0),
                        new PointF(x1, y0 + ch),
                        new PointF(x1, y1 - ch),
                        new PointF(x1 - ch, y1),
                        new PointF(x0 + ch, y1),
                        new PointF(x0, y1 - ch),
                        new PointF(x0, y0 + ch)
                    });

                    using (var bg = new LinearGradientBrush(new PointF(0, 0), new PointF(s, s),
                        Color.FromArgb(255, 30, 36, 48), Color.FromArgb(255, 11, 13, 19)))
                    {
                        g.FillPath(bg, badge);
                    }

                    float cx = s * 0.5f, cy = s * 0.5f;
                    float shroudR = s * 0.34f;
                    using (var sp = new Pen(Color.FromArgb(140, 72, 162, 255), Math.Max(1f, s * 0.025f)))
                        g.DrawEllipse(sp, cx - shroudR, cy - shroudR, shroudR * 2, shroudR * 2);

                    for (int i = 0; i < 6; i++)
                    {
                        var st = g.Save();
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(i * 60f);
                        using (var blade = new GraphicsPath())
                        {
                            blade.AddBezier(
                                new PointF(s * 0.06f, -s * 0.04f),
                                new PointF(s * 0.14f, -s * 0.16f),
                                new PointF(s * 0.23f, -s * 0.25f),
                                new PointF(s * 0.31f, -s * 0.17f));
                            blade.AddBezier(
                                new PointF(s * 0.31f, -s * 0.17f),
                                new PointF(s * 0.22f, -s * 0.14f),
                                new PointF(s * 0.15f, -s * 0.06f),
                                new PointF(s * 0.08f, s * 0.01f));
                            blade.CloseFigure();
                            using (var bb = new LinearGradientBrush(
                                new PointF(s * 0.05f, -s * 0.02f),
                                new PointF(s * 0.31f, -s * 0.22f),
                                Color.FromArgb(255, 56, 152, 255),
                                Color.FromArgb(255, 226, 244, 255)))
                            {
                                g.FillPath(bb, blade);
                            }
                        }
                        g.Restore(st);
                    }

                    float hubR = s * 0.105f;
                    using (var hf = new SolidBrush(Color.FromArgb(255, 17, 21, 30)))
                        g.FillEllipse(hf, cx - hubR, cy - hubR, hubR * 2, hubR * 2);
                    using (var hp = new Pen(Color.FromArgb(255, 150, 214, 255), Math.Max(1f, s * 0.03f)))
                        g.DrawEllipse(hp, cx - hubR, cy - hubR, hubR * 2, hubR * 2);
                    float dotR = s * 0.038f;
                    using (var db = new SolidBrush(Color.FromArgb(255, 235, 247, 255)))
                        g.FillEllipse(db, cx - dotR, cy - dotR, dotR * 2, dotR * 2);

                    Color rimA = elevated ? Color.FromArgb(255, 110, 206, 255) : Color.FromArgb(255, 255, 210, 86);
                    Color rimB = elevated ? Color.FromArgb(255, 36, 114, 232) : Color.FromArgb(255, 215, 140, 24);
                    using (var rb = new LinearGradientBrush(new PointF(0, 0), new PointF(s, s), rimA, rimB))
                    using (var rp = new Pen(rb, Math.Max(1.4f, s * 0.055f)))
                    {
                        rp.LineJoin = LineJoin.Miter;
                        g.DrawPath(rp, badge);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }
    }

    public class DarkMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.MenuBg; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Accent; } }
        public override Color MenuItemSelected { get { return Theme.MenuHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.MenuHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.MenuHover; } }
        public override Color ImageMarginGradientBegin { get { return Theme.MenuBg; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.MenuBg; } }
        public override Color ImageMarginGradientEnd { get { return Theme.MenuBg; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.MenuBg; } }
        public override Color CheckBackground { get { return Theme.AccentDark; } }
        public override Color CheckSelectedBackground { get { return Theme.Accent; } }
        public override Color CheckPressedBackground { get { return Theme.Accent; } }
    }

    public class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.MenuBg))
                e.Graphics.FillRectangle(br, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Border, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item != null && !e.Item.Enabled)
                e.TextColor = Theme.Muted;
            else
                e.TextColor = e.Item != null && e.Item.Selected ? Color.White : Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item != null && e.Item.Selected ? Color.White : Theme.Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Theme.Border, 1f))
                e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var r = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            if (e.Item.Selected && e.Item.Enabled)
            {
                using (var br = new SolidBrush(Theme.MenuHover))
                    e.Graphics.FillRectangle(br, r);
            }
            else
            {
                using (var br = new SolidBrush(Theme.MenuBg))
                    e.Graphics.FillRectangle(br, new Rectangle(0, 0, e.Item.Width, e.Item.Height));
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new Rectangle(e.ImageRectangle.Left + 2, e.ImageRectangle.Top + 2, e.ImageRectangle.Width - 4, e.ImageRectangle.Height - 4);
            using (var bg = new SolidBrush(Theme.Accent))
                g.FillEllipse(bg, box);
            using (var pen = new Pen(Color.White, 1.8f))
            {
                float x = box.Left + box.Width * 0.24f;
                float y = box.Top + box.Height * 0.52f;
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(x, y),
                    new PointF(box.Left + box.Width * 0.44f, box.Top + box.Height * 0.72f),
                    new PointF(box.Left + box.Width * 0.78f, box.Top + box.Height * 0.30f)
                });
            }
        }
    }
}
