using System;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    public enum FlatButtonStyle
    {
        Primary,
        Secondary,
        Ghost
    }

    /// <summary>Tema ile uyumlu düz düğme. Devre dışıyken soluk çizilir ve tıklanamaz.</summary>
    public sealed class FlatButton : Control, IButtonControl
    {
        private bool _hover;
        private bool _pressed;

        public FlatButton(string text, FlatButtonStyle style = FlatButtonStyle.Secondary, IconKind? icon = null)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Text = text;
            Style = style;
            Icon = icon;
            Font = UiFonts.BodyStrong;
            Height = 36;
            Width = PreferredWidth();
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = text;
        }

        public FlatButtonStyle Style { get; set; }
        public IconKind? Icon { get; set; }
        public DialogResult DialogResult { get; set; }

        public void NotifyDefault(bool value) { }

        public void PerformClick()
        {
            if (Enabled) OnClick(EventArgs.Empty);
        }

        public int PreferredWidth()
        {
            Size t = TextRenderer.MeasureText(Text ?? string.Empty, Font, new Size(int.MaxValue, 40), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return t.Width + 36 + (Icon.HasValue ? 24 : 0);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            AccessibleName = Text;
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && Enabled)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Palette.Window);
            Draw.Smooth(g);

            Color bg, fg, border;
            switch (Style)
            {
                case FlatButtonStyle.Primary:
                    bg = _pressed ? Palette.Blend(Palette.Accent, Palette.Window, 0.15) : (_hover ? Palette.AccentHover : Palette.Accent);
                    fg = Palette.AccentText;
                    border = bg;
                    break;
                case FlatButtonStyle.Ghost:
                    bg = _pressed ? Palette.SurfaceHover : (_hover ? Palette.SurfaceRaised : (Parent != null ? Parent.BackColor : Palette.Surface));
                    fg = Palette.TextMuted;
                    border = bg;
                    if (_hover) fg = Palette.Text;
                    break;
                default:
                    bg = _pressed ? Palette.SurfaceHover : (_hover ? Palette.SurfaceHover : Palette.SurfaceRaised);
                    fg = Palette.Text;
                    border = Palette.BorderStrong;
                    break;
            }

            if (!Enabled)
            {
                // Devre dışı düğme stilden bağımsız olarak nötr görünür (renkli ama soluk bir düğme tıklanabilir sanılır)
                bg = Style == FlatButtonStyle.Ghost ? (Parent != null ? Parent.BackColor : Palette.Surface) : Palette.SurfaceRaised;
                fg = Palette.TextFaint;
                border = Style == FlatButtonStyle.Ghost ? bg : Palette.Border;
            }

            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = Dpi.Scale(this, 7f);
            Draw.FillRounded(g, bg, r, radius);
            Draw.StrokeRounded(g, border, 1f, r, radius);
            if (Focused && ShowFocusCues)
            {
                Draw.StrokeRounded(g, Palette.Accent, 1.5f, RectangleF.Inflate(r, -2f, -2f), radius - 1f);
            }

            Size ts = TextRenderer.MeasureText(Text ?? string.Empty, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            float iconSize = Dpi.Scale(this, 15f);
            float gap = Icon.HasValue ? Dpi.Scale(this, 8f) : 0f;
            float total = ts.Width + (Icon.HasValue ? iconSize + gap : 0f);
            float x = (Width - total) / 2f;
            if (Icon.HasValue)
            {
                Icons.Paint(g, Icon.Value, new RectangleF(x, (Height - iconSize) / 2f, iconSize, iconSize), fg, Dpi.Scale(this, 1.6f));
                x += iconSize + gap;
            }

            TextRenderer.DrawText(g, Text, Font, new Rectangle((int)x, 0, ts.Width + 2, Height), fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
