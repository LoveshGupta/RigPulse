using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LhmDashboard.Setup
{
    internal static class DrawUtil
    {
        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class ModernCardPanel : Panel
    {
        public int CornerRadius { get; set; }
        public Color CardColor { get; set; }
        public Color BorderColor { get; set; }

        public ModernCardPanel()
        {
            DoubleBuffered = true;
            CornerRadius = 12;
            CardColor = Color.FromArgb(18, 24, 38);
            BorderColor = Color.FromArgb(34, 45, 70);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = DrawUtil.RoundedRect(rect, CornerRadius))
            using (var fill = new SolidBrush(CardColor))
            using (var pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal sealed class ModernButton : Control
    {
        private bool _hover;
        private bool _pressed;

        public bool IsPrimary { get; set; }
        public int CornerRadius { get; set; }

        public ModernButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            CornerRadius = 8;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 9.5f);
            Size = new Size(110, 36);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = DrawUtil.RoundedRect(rect, CornerRadius))
            {
                if (!Enabled)
                {
                    using (var b = new SolidBrush(Color.FromArgb(30, 38, 56)))
                    using (var p = new Pen(Color.FromArgb(44, 54, 78), 1f))
                    {
                        g.FillPath(b, path);
                        g.DrawPath(p, path);
                    }
                    TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.FromArgb(100, 112, 138),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    return;
                }

                if (IsPrimary)
                {
                    Color c1 = _pressed ? Color.FromArgb(62, 108, 224) : (_hover ? Color.FromArgb(104, 152, 255) : Color.FromArgb(84, 132, 248));
                    Color c2 = _pressed ? Color.FromArgb(38, 186, 140) : (_hover ? Color.FromArgb(56, 236, 178) : Color.FromArgb(42, 212, 158));
                    using (var brush = new LinearGradientBrush(rect, c1, c2, 12f))
                        g.FillPath(brush, path);
                    TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.FromArgb(8, 14, 24),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                else
                {
                    Color fill = _pressed ? Color.FromArgb(36, 46, 70) : (_hover ? Color.FromArgb(42, 54, 82) : Color.FromArgb(28, 36, 56));
                    Color border = _hover ? Color.FromArgb(72, 92, 132) : Color.FromArgb(48, 62, 92);
                    using (var b = new SolidBrush(fill))
                    using (var p = new Pen(border, 1f))
                    {
                        g.FillPath(b, path);
                        g.DrawPath(p, path);
                    }
                    TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.FromArgb(220, 228, 242),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
        }
    }

    internal sealed class ModernToggleRow : Control
    {
        private bool _checked;
        private bool _hover;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public ModernToggleRow()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.25f);
            Size = new Size(480, 28);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            if (Enabled) Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            if (_hover && Enabled)
            {
                using (GraphicsPath hp = DrawUtil.RoundedRect(new RectangleF(0, 0, Width - 1, Height - 1), 6))
                using (var hb = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }

            float sw = 34f, sh = 18f;
            float sx = 4f, sy = (Height - sh) / 2f;
            var trackRect = new RectangleF(sx, sy, sw, sh);
            using (GraphicsPath tp = DrawUtil.RoundedRect(trackRect, sh / 2f))
            {
                if (_checked)
                {
                    using (var tb = new LinearGradientBrush(trackRect, Color.FromArgb(84, 132, 248), Color.FromArgb(46, 224, 166), 0f))
                        g.FillPath(tb, tp);
                }
                else
                {
                    using (var tb = new SolidBrush(Color.FromArgb(40, 50, 72)))
                    using (var pen = new Pen(Color.FromArgb(62, 76, 108), 1f))
                    {
                        g.FillPath(tb, tp);
                        g.DrawPath(pen, tp);
                    }
                }
            }

            float knobSize = 14f;
            float kx = _checked ? (sx + sw - knobSize - 2f) : (sx + 2f);
            float ky = sy + 2f;
            using (var kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx, ky, knobSize, knobSize);

            var textRect = new Rectangle((int)(sx + sw + 10), 0, Width - (int)(sx + sw + 14), Height);
            Color txCol = Enabled ? Color.FromArgb(222, 228, 240) : Color.FromArgb(110, 120, 142);
            TextRenderer.DrawText(g, Text, Font, textRect, txCol, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class ModernProgressBar : Control
    {
        private int _value;
        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(0, Math.Min(100, value));
                if (_value == v) return;
                _value = v;
                Invalidate();
            }
        }

        public ModernProgressBar()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            Height = 8;
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new RectangleF(0, 0, Width - 1f, Height - 1f);
            using (GraphicsPath tp = DrawUtil.RoundedRect(track, track.Height / 2f))
            using (var tb = new SolidBrush(Color.FromArgb(26, 34, 52)))
                g.FillPath(tb, tp);

            if (_value > 0)
            {
                float fw = Math.Max(Height, (Width - 1f) * (_value / 100f));
                var fillRect = new RectangleF(0, 0, Math.Min(Width - 1f, fw), Height - 1f);
                using (GraphicsPath fp = DrawUtil.RoundedRect(fillRect, fillRect.Height / 2f))
                using (var fb = new LinearGradientBrush(track, Color.FromArgb(91, 140, 255), Color.FromArgb(46, 230, 166), 0f))
                    g.FillPath(fb, fp);
            }
        }
    }
}
