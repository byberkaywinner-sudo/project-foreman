using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>Genel Bakış kartı: etiket, büyük değer, açıklama ve sol üstte durum rengi.</summary>
    public sealed class MetricCard : Control
    {
        private MetricViewModel _vm = new MetricViewModel();

        public MetricCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(220, 118);
            Margin = new Padding(0, 0, 14, 14);
        }

        public void Set(MetricViewModel vm)
        {
            _vm = vm ?? new MetricViewModel();
            AccessibleName = _vm.Label + ": " + _vm.Value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Palette.Window);
            Draw.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = Dpi.Scale(this, 10f);
            Draw.FillRounded(g, Palette.Surface, r, radius);
            Draw.StrokeRounded(g, Palette.Border, 1f, r, radius);

            int pad = Dpi.Scale(this, 16);
            Color c = Palette.For(_vm.Kind);
            float d = Dpi.Scale(this, 8f);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, pad, pad + Dpi.Scale(this, 4), d, d);
            TextRenderer.DrawText(g, _vm.Label.ToUpperInvariant(), UiFonts.Caption, new Rectangle(pad + Dpi.Scale(this, 14), pad, Width - pad * 2, Dpi.Scale(this, 16)), Palette.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _vm.Value, UiFonts.Metric, new Rectangle(pad - Dpi.Scale(this, 2), pad + Dpi.Scale(this, 20), Width - pad * 2, Dpi.Scale(this, 46)), _vm.Value == "—" ? Palette.TextFaint : Palette.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _vm.Caption, UiFonts.Small, new Rectangle(pad, Height - pad - Dpi.Scale(this, 18), Width - pad * 2, Dpi.Scale(this, 18)), Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
