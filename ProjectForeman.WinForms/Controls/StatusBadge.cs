using System;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>Hap biçimli durum rozeti: renkli nokta + metin. Renk tek başına anlam taşımaz; metin her zaman vardır.</summary>
    public sealed class StatusBadge : Control
    {
        private StatusKind _kind = StatusKind.Neutral;

        public StatusBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Font = UiFonts.SmallStrong;
            Height = 24;
            TabStop = false;
        }

        public StatusKind Kind
        {
            get { return _kind; }
            set { _kind = value; Invalidate(); }
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value;
                AccessibleName = value;
                if (AutoSize) Width = PreferredWidth();
                Invalidate();
            }
        }

        public void Set(StatusKind kind, string text)
        {
            _kind = kind;
            Text = text;
        }

        public int PreferredWidth()
        {
            Size t = TextRenderer.MeasureText(Text ?? string.Empty, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return t.Width + Dpi.Scale(this, 30);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Palette.Surface);
            Draw.Smooth(g);
            Color c = Palette.For(_kind);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Draw.FillRounded(g, Palette.Tint(c, 0.16), r, Height / 2f);
            Draw.StrokeRounded(g, Palette.Tint(c, 0.38), 1f, r, Height / 2f);

            float d = Dpi.Scale(this, 7f);
            float x = Dpi.Scale(this, 10f);
            using (var b = new SolidBrush(c))
            {
                g.FillEllipse(b, x, (Height - d) / 2f, d, d);
            }

            var tr = new Rectangle((int)(x + d + Dpi.Scale(this, 6f)), 0, Width, Height);
            TextRenderer.DrawText(g, Text, Font, tr, Palette.Blend(c, Palette.Text, 0.45), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
