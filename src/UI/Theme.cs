using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskFocus.UI
{
    internal static class Theme
    {
        // Understated Windows 11 native light-office palette
        public static readonly Color BgWindow = Color.FromArgb(245, 246, 248);     // #F5F6F8
        public static readonly Color BgSurface = Color.FromArgb(255, 255, 255);    // #FFFFFF
        public static readonly Color BgSubtle = Color.FromArgb(248, 250, 252);     // #F8FAFC
        public static readonly Color BgHover = Color.FromArgb(241, 245, 249);      // #F1F5F9
        public static readonly Color BgSelected = Color.FromArgb(239, 246, 255);   // #EFF6FF
        public static readonly Color BorderLight = Color.FromArgb(226, 232, 240);  // #E2E8F0
        public static readonly Color BorderControl = Color.FromArgb(203, 213, 225);// #CBD5E1

        public static readonly Color TextPrimary = Color.FromArgb(30, 41, 59);     // #1E293B
        public static readonly Color TextSecondary = Color.FromArgb(100, 116, 139);// #64748B
        public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);    // #94A3B8

        public static readonly Color AccentBlue = Color.FromArgb(37, 99, 235);     // #2563EB (Office blue)
        public static readonly Color AccentBlueHover = Color.FromArgb(29, 78, 216);// #1D4ED8
        public static readonly Color AccentTeal = Color.FromArgb(15, 118, 110);    // #0F766E (Muted focus-active)
        public static readonly Color AccentTealHover = Color.FromArgb(13, 148, 136);
        public static readonly Color AccentOk = Color.FromArgb(22, 163, 74);       // #16A34A
        public static readonly Color AccentWarn = Color.FromArgb(180, 83, 9);      // #B45309
        public static readonly Color AccentErr = Color.FromArgb(220, 38, 38);      // #DC2626

        public static readonly Font FontTab = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
        public static readonly Font FontTabActive = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
        public static readonly Font FontSection = new Font("Microsoft YaHei UI", 8.75f, FontStyle.Bold);
        public static readonly Font FontBody = new Font("Microsoft YaHei UI", 8.75f, FontStyle.Regular);
        public static readonly Font FontSmall = new Font("Microsoft YaHei UI", 8.25f, FontStyle.Regular);
        public static readonly Font FontMono = new Font("Consolas", 9f, FontStyle.Regular);

        public static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int maxR = Math.Min(bounds.Width, bounds.Height) / 2;
            int r = Math.Min(radius, maxR);
            GraphicsPath path = new GraphicsPath();
            if (r <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            int d = r * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color ResolveOpaqueBackColor(Control control)
        {
            Control cur = control != null ? control.Parent : null;
            while (cur != null)
            {
                SurfacePanel card = cur as SurfacePanel;
                if (card != null) return card.SurfaceColor;
                if (cur.BackColor != Color.Transparent && cur.BackColor.A == 255) return cur.BackColor;
                cur = cur.Parent;
            }
            return BgWindow;
        }
    }

    internal class SurfacePanel : Panel
    {
        public int CornerRadius { get; set; }
        public Color SurfaceColor { get; set; }
        public Color BorderColor { get; set; }

        public SurfacePanel()
        {
            CornerRadius = 6;
            SurfaceColor = Theme.BgSurface;
            BorderColor = Theme.BorderLight;
            BackColor = Theme.BgSurface;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.ResolveOpaqueBackColor(this));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.CreateRoundedRect(rect, CornerRadius))
            using (SolidBrush fill = new SolidBrush(SurfaceColor))
            using (Pen border = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }
    }

    internal class FlatButton : Button
    {
        private bool _hover;
        private bool _pressed;

        public int CornerRadius { get; set; }
        public Color FillColor { get; set; }
        public Color HoverColor { get; set; }
        public Color BorderColor { get; set; }

        public FlatButton()
        {
            CornerRadius = 5;
            FillColor = Theme.BgSurface;
            HoverColor = Theme.BgHover;
            BorderColor = Theme.BorderControl;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontSmall;
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.ResolveOpaqueBackColor(this));

            Color bg = !Enabled ? Theme.BgSubtle : (_pressed ? FillColor : (_hover ? HoverColor : FillColor));
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.CreateRoundedRect(rect, CornerRadius))
            using (SolidBrush brush = new SolidBrush(bg))
            {
                g.FillPath(brush, path);
                if (BorderColor != Color.Transparent)
                {
                    using (Pen p = new Pen(BorderColor, 1f))
                    {
                        g.DrawPath(p, path);
                    }
                }
            }

            Color textColor = Enabled ? ForeColor : Theme.TextMuted;
            TextRenderer.DrawText(g, Text, Font, rect, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal class NavTabButton : Button
    {
        private bool _hover;
        public bool IsActive { get; set; }

        public NavTabButton()
        {
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            Font = Theme.FontTab;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Theme.ResolveOpaqueBackColor(this);
            g.Clear(bg);

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            if (_hover && !IsActive)
            {
                using (GraphicsPath hp = Theme.CreateRoundedRect(new Rectangle(2, 2, Width - 5, Height - 6), 4))
                using (SolidBrush hb = new SolidBrush(Theme.BgHover))
                {
                    g.FillPath(hb, hp);
                }
            }

            Font f = IsActive ? Theme.FontTabActive : Theme.FontTab;
            Color fg = IsActive ? Theme.AccentBlue : Theme.TextSecondary;
            TextRenderer.DrawText(g, Text, f, new Rectangle(0, 0, Width, Height - 3), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            if (IsActive)
            {
                int barW = Math.Max(18, Width - 14);
                int barX = (Width - barW) / 2;
                using (SolidBrush ab = new SolidBrush(Theme.AccentBlue))
                {
                    g.FillRectangle(ab, barX, Height - 3, barW, 2);
                }
            }
        }
    }

    internal class DoubleBufferedGrid : DataGridView
    {
        public string EmptyMessage { get; set; }

        public DoubleBufferedGrid()
        {
            DoubleBuffered = true;
            EmptyMessage = string.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Rows.Count == 0 && !string.IsNullOrEmpty(EmptyMessage))
            {
                Rectangle area = new Rectangle(12, ColumnHeadersHeight + 12, Math.Max(80, Width - 24), Math.Max(36, Height - ColumnHeadersHeight - 24));
                TextRenderer.DrawText(
                    e.Graphics,
                    EmptyMessage,
                    Theme.FontSmall,
                    area,
                    Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            }
        }
    }

    internal static class AppIconFactory
    {
        public static Icon CreateStatusIcon(bool isFocused, bool minimalNameMode)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                if (minimalNameMode)
                {
                    // Subtle neutral gray sync-circle system icon
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(100, 116, 139)))
                    {
                        g.FillEllipse(bg, 3, 3, 26, 26);
                    }
                    using (Pen pen = new Pen(Color.White, 2.4f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawArc(pen, 9, 9, 14, 14, 20, 145);
                        g.DrawArc(pen, 9, 9, 14, 14, 200, 145);
                    }
                }
                else
                {
                    // Neutral workspace window-pane glyph (slate-blue normally, muted teal when focused)
                    Color c1 = isFocused ? Color.FromArgb(15, 118, 110) : Color.FromArgb(51, 65, 85);
                    Color c2 = isFocused ? Color.FromArgb(13, 148, 136) : Color.FromArgb(37, 99, 235);

                    using (LinearGradientBrush grad = new LinearGradientBrush(new Rectangle(0, 0, 32, 32), c1, c2, 45f))
                    using (GraphicsPath bgPath = Theme.CreateRoundedRect(new Rectangle(2, 2, 28, 28), 6))
                    {
                        g.FillPath(grad, bgPath);
                    }

                    using (Pen p = new Pen(Color.White, 2.0f))
                    using (GraphicsPath frame = Theme.CreateRoundedRect(new Rectangle(7, 8, 18, 16), 2))
                    {
                        g.DrawPath(p, frame);
                        g.DrawLine(p, 7, 13, 25, 13);
                        g.DrawLine(p, 14, 13, 14, 24);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DeskFocus.Core.NativeMethods.DestroyIcon(hIcon);
                }
            }
        }
    }
}
