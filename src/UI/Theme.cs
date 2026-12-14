using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SpectreHelper.UI
{
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(20, 22, 27);
        public static readonly Color Card = Color.FromArgb(30, 33, 41);
        public static readonly Color CardAlt = Color.FromArgb(38, 42, 52);
        public static readonly Color Border = Color.FromArgb(52, 57, 70);
        public static readonly Color Text = Color.FromArgb(238, 240, 244);
        public static readonly Color Muted = Color.FromArgb(148, 156, 170);
        public static readonly Color Accent = Color.FromArgb(56, 148, 255);
        public static readonly Color AccentDark = Color.FromArgb(26, 92, 180);
        public static readonly Color Good = Color.FromArgb(46, 204, 113);
        public static readonly Color Warn = Color.FromArgb(240, 190, 40);
        public static readonly Color Danger = Color.FromArgb(240, 85, 65);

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
            b.BackColor = back;
            b.ForeColor = Text;
            b.Font = MakeFont(fontSize, style);
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Padding = new Padding(8, 3, 8, 3);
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
            b.BackColor = back;
            b.ForeColor = Text;
            b.Font = MakeFont(fontSize, style);
            b.Dock = DockStyle.Fill;
            b.AutoEllipsis = false;
            b.Padding = new Padding(2, 0, 2, 0);
            b.Margin = new Padding(2, 2, 2, 2);
            b.MinimumSize = new Size(0, 30);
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
        }

        public static Icon CreateTrayIcon(bool elevated)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var br = new SolidBrush(elevated ? Accent : Warn))
                {
                    g.FillEllipse(br, 2, 2, 28, 28);
                }
                using (var f = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var tbr = new SolidBrush(Color.White))
                {
                    g.DrawString("S", f, tbr, new RectangleF(0, 1, 32, 31), sf);
                }
                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }
}
