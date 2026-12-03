using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>
    /// Yuvarlak köşeli, ince kenarlıklı kart. İsteğe bağlı başlık ve sağ üstte açıklama metni çizer; içerik
    /// <see cref="Panel.Padding"/> içinde yerleşir (başlık varsa üst boşluk otomatik eklenir).
    /// </summary>
    public class CardPanel : Panel
    {
        private string _title = string.Empty;
        private string _hint = string.Empty;
        private Color? _accentEdge;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Palette.Surface;
            ForeColor = Palette.Text;
            Padding = new Padding(18, 16, 18, 16);
            Margin = new Padding(0, 0, 0, 14);
        }

        public string Title
        {
            get { return _title; }
            set { _title = value ?? string.Empty; UpdatePadding(); Invalidate(); }
        }

        /// <summary>Başlık satırının sağında soluk açıklama (ör. "yalnızca okunur").</summary>
        public string Hint
        {
            get { return _hint; }
            set { _hint = value ?? string.Empty; Invalidate(); }
        }

        /// <summary>Sol kenarda ince durum şeridi (ör. reddedilen kod için kırmızı). Null = yok.</summary>
        public Color? AccentEdge
        {
            get { return _accentEdge; }
            set { _accentEdge = value; Invalidate(); }
        }

        public int TitleHeight
        {
            get { return string.IsNullOrEmpty(_title) ? 0 : 30; }
        }

        private void UpdatePadding()
        {
            int top = 16 + TitleHeight;
            if (Padding.Top != top) Padding = new Padding(Padding.Left, top, Padding.Right, Padding.Bottom);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : Palette.Window;
            e.Graphics.Clear(parentBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Draw.Smooth(g);
            float r = Dpi.Scale(this, 10f);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Draw.FillRounded(g, BackColor, rect, r);
            Draw.StrokeRounded(g, Palette.Border, 1f, rect, r);

            if (_accentEdge.HasValue)
            {
                using (var clip = Draw.RoundedRect(rect, r))
                {
                    Region old = g.Clip;
                    g.SetClip(clip);
                    using (var b = new SolidBrush(_accentEdge.Value))
                    {
                        g.FillRectangle(b, 0, 0, Dpi.Scale(this, 3f), Height);
                    }

                    g.Clip = old;
                }
            }

            if (!string.IsNullOrEmpty(_title))
            {
                int left = Dpi.Scale(this, 18);
                int top = Dpi.Scale(this, 14);
                var titleRect = new Rectangle(left, top, Width - left * 2, Dpi.Scale(this, 22));
                TextRenderer.DrawText(g, _title, UiFonts.Section, titleRect, Palette.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (!string.IsNullOrEmpty(_hint))
                {
                    TextRenderer.DrawText(g, _hint, UiFonts.Small, titleRect, Palette.TextFaint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            base.OnPaint(e);
        }
    }
}
