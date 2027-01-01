using System.Drawing.Drawing2D;

namespace CustomTranslator.Win
{
    public sealed class ThemePalette
    {
        public bool IsDark { get; init; }
        public Color WindowBg { get; init; }
        public Color CardBg { get; init; }
        public Color CardBorder { get; init; }
        public Color CardBorderFocus { get; init; }
        public Color TextPrimary { get; init; }
        public Color TextMuted { get; init; }
        public Color Primary { get; init; }
        public Color PrimaryHover { get; init; }
        public Color PrimaryText { get; init; }
        public Color SecondaryBg { get; init; }
        public Color SecondaryHover { get; init; }
        public Color SecondaryBorder { get; init; }
        public Color BadgeBg { get; init; }
        public Color BadgeText { get; init; }
        public Color StatusBarBg { get; init; }
        public Color SuccessText { get; init; }

        public static ThemePalette Light { get; } = new ThemePalette
        {
            IsDark = false,
            WindowBg = Color.FromArgb(244, 246, 250),
            CardBg = Color.White,
            CardBorder = Color.FromArgb(226, 232, 240),
            CardBorderFocus = Color.FromArgb(59, 130, 246),
            TextPrimary = Color.FromArgb(15, 23, 42),
            TextMuted = Color.FromArgb(100, 116, 139),
            Primary = Color.FromArgb(37, 99, 235),
            PrimaryHover = Color.FromArgb(29, 78, 216),
            PrimaryText = Color.White,
            SecondaryBg = Color.FromArgb(248, 250, 252),
            SecondaryHover = Color.FromArgb(238, 242, 248),
            SecondaryBorder = Color.FromArgb(203, 213, 225),
            BadgeBg = Color.FromArgb(239, 246, 255),
            BadgeText = Color.FromArgb(29, 78, 216),
            StatusBarBg = Color.FromArgb(236, 240, 247),
            SuccessText = Color.FromArgb(22, 163, 74)
        };

        public static ThemePalette Dark { get; } = new ThemePalette
        {
            IsDark = true,
            WindowBg = Color.FromArgb(15, 23, 42),
            CardBg = Color.FromArgb(30, 41, 59),
            CardBorder = Color.FromArgb(51, 65, 85),
            CardBorderFocus = Color.FromArgb(96, 165, 250),
            TextPrimary = Color.FromArgb(241, 245, 249),
            TextMuted = Color.FromArgb(148, 163, 184),
            Primary = Color.FromArgb(59, 130, 246),
            PrimaryHover = Color.FromArgb(37, 99, 235),
            PrimaryText = Color.White,
            SecondaryBg = Color.FromArgb(38, 51, 71),
            SecondaryHover = Color.FromArgb(51, 65, 85),
            SecondaryBorder = Color.FromArgb(71, 85, 105),
            BadgeBg = Color.FromArgb(30, 58, 138),
            BadgeText = Color.FromArgb(191, 219, 254),
            StatusBarBg = Color.FromArgb(12, 19, 34),
            SuccessText = Color.FromArgb(74, 222, 128)
        };
    }

    public class RoundedCardPanel : Panel
    {
        private int _cornerRadius = 12;
        private Color _fillColor = Color.White;
        private Color _borderColor = Color.FromArgb(226, 232, 240);
        private float _borderThickness = 1f;

        public int CornerRadius
        {
            get => _cornerRadius;
            set { _cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public Color FillColor
        {
            get => _fillColor;
            set { _fillColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get => _borderColor;
            set { _borderColor = value; Invalidate(); }
        }

        public float BorderThickness
        {
            get => _borderThickness;
            set { _borderThickness = Math.Max(0f, value); Invalidate(); }
        }

        public RoundedCardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw
                   | ControlStyles.UserPaint
                   | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using var path = CreateRoundedPath(rect, _cornerRadius);
            using var fillBrush = new SolidBrush(_fillColor);
            e.Graphics.FillPath(fillBrush, path);

            if (_borderThickness > 0f)
            {
                using var pen = new Pen(_borderColor, _borderThickness);
                e.Graphics.DrawPath(pen, path);
            }
        }

        public static GraphicsPath CreateRoundedPath(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            if (d <= 0f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public class RoundedButton : Button
    {
        private int _cornerRadius = 8;
        private Color _normalColor = Color.FromArgb(37, 99, 235);
        private Color _hoverColor = Color.FromArgb(29, 78, 216);
        private Color _borderColor = Color.Transparent;
        private bool _isHovered;
        private bool _isPressed;

        public int CornerRadius
        {
            get => _cornerRadius;
            set { _cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public Color NormalColor
        {
            get => _normalColor;
            set { _normalColor = value; Invalidate(); }
        }

        public Color HoverColor
        {
            get => _hoverColor;
            set { _hoverColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get => _borderColor;
            set { _borderColor = value; Invalidate(); }
        }

        public RoundedButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw
                   | ControlStyles.UserPaint
                   | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _isHovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _isHovered = false;
            _isPressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left)
            {
                _isPressed = true;
                Invalidate();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _isPressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Paint parent background behind corners cleanly
            Color parentBg = Parent?.BackColor ?? SystemColors.Control;
            if (parentBg == Color.Transparent && Parent is RoundedCardPanel card)
            {
                parentBg = card.FillColor;
            }
            g.Clear(parentBg);

            var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            if (rect.Width <= 0 || rect.Height <= 0) return;

            Color bg = !Enabled
                ? ControlPaint.Light(_normalColor, 0.35f)
                : _isPressed
                    ? ControlPaint.Dark(_hoverColor, 0.08f)
                    : _isHovered
                        ? _hoverColor
                        : _normalColor;

            using var path = RoundedCardPanel.CreateRoundedPath(rect, _cornerRadius);
            using var brush = new SolidBrush(bg);
            g.FillPath(brush, path);

            if (_borderColor != Color.Transparent && _borderColor.A > 0)
            {
                using var pen = new Pen(_borderColor, 1f);
                g.DrawPath(pen, path);
            }

            Color textColor = Enabled ? ForeColor : Color.FromArgb(148, 163, 184);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(0, 0, Width, Height),
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }
}
