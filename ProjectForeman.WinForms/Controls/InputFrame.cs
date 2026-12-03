using System;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>
    /// Kenarlıksız bir giriş kontrolünü (TextBox/RichTextBox) yuvarlak, koyu bir çerçeveye yerleştirir.
    /// İçteki kontrol odaklandığında kenarlık amber olur.
    /// </summary>
    public sealed class InputFrame : Panel
    {
        private readonly Control _inner;
        private bool _focused;

        public InputFrame(Control inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Palette.SurfaceRaised;
            Padding = new Padding(12, 10, 8, 10);
            _inner.BackColor = Palette.SurfaceRaised;
            _inner.ForeColor = Palette.Text;
            _inner.Dock = DockStyle.Fill;
            _inner.GotFocus += (s, e) => { _focused = true; Invalidate(); };
            _inner.LostFocus += (s, e) => { _focused = false; Invalidate(); };
            Controls.Add(_inner);
        }

        public Control Inner
        {
            get { return _inner; }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Palette.Surface);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Draw.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = Dpi.Scale(this, 8f);
            Draw.FillRounded(g, BackColor, r, radius);
            Draw.StrokeRounded(g, _focused ? Palette.Accent : Palette.BorderStrong, _focused ? 1.5f : 1f, r, radius);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _inner.Focus();
            base.OnMouseDown(e);
        }
    }
}
