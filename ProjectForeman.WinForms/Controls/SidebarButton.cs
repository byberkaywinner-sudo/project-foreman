using System;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>Kenar çubuğu gezinme düğmesi: ikon + metin, seçiliyken amber gösterge çubuğu.</summary>
    public sealed class SidebarButton : Control
    {
        private bool _selected;
        private bool _hover;
        private bool _pressed;

        public SidebarButton(string text, IconKind icon)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Text = text;
            Icon = icon;
            Height = 38;
            Cursor = Cursors.Hand;
            Font = UiFonts.Body;
            BackColor = Palette.Sidebar;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = text;
        }

        public IconKind Icon { get; }

        /// <summary>Sağ tarafta küçük durum noktası (ör. çalıştırma sürerken Ajan Akışı'nda). Null = yok.</summary>
        public Color? Indicator { get; private set; }

        public bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
            }
        }

        public void SetIndicator(Color? color)
        {
            Indicator = color;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Palette.Sidebar);
            Draw.Smooth(g);

            float pad = Dpi.Scale(this, 10f);
            var pill = new RectangleF(pad, 2, Width - pad * 2, Height - 4);
            Color bg = _selected ? Palette.SurfaceRaised : (_pressed ? Palette.SurfaceHover : (_hover ? Palette.Surface : Palette.Sidebar));
            if (bg != Palette.Sidebar) Draw.FillRounded(g, bg, pill, Dpi.Scale(this, 7f));

            if (_selected)
            {
                float barH = Height * 0.46f;
                Draw.FillRounded(g, Palette.Accent, new RectangleF(pad - Dpi.Scale(this, 2f), (Height - barH) / 2f, Dpi.Scale(this, 3f), barH), Dpi.Scale(this, 1.5f));
            }

            if (Focused && ShowFocusCues)
            {
                Draw.StrokeRounded(g, Palette.BorderStrong, 1f, pill, Dpi.Scale(this, 7f));
            }

            float iconSize = Dpi.Scale(this, 16f);
            float iconX = pad + Dpi.Scale(this, 12f);
            Color fg = _selected ? Palette.Text : (_hover ? Palette.Text : Palette.TextMuted);
            Icons.Paint(g, Icon, new RectangleF(iconX, (Height - iconSize) / 2f, iconSize, iconSize), _selected ? Palette.Accent : fg, Dpi.Scale(this, 1.5f));

            int textX = (int)(iconX + iconSize + Dpi.Scale(this, 11f));
            var textRect = new Rectangle(textX, 0, Width - textX - (int)pad - Dpi.Scale(this, 14), Height);
            TextRenderer.DrawText(g, Text, _selected ? UiFonts.BodyStrong : UiFonts.Body, textRect, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (Indicator.HasValue)
            {
                float d = Dpi.Scale(this, 7f);
                using (var b = new SolidBrush(Indicator.Value))
                {
                    g.FillEllipse(b, Width - pad - Dpi.Scale(this, 12f) - d / 2f, (Height - d) / 2f, d, d);
                }
            }
        }
    }
}
