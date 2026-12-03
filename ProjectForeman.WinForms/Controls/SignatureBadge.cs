using System;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>
    /// Geliştirici imzası: baş harf rozeti, "Berkay Tunçdemir tarafından geliştirilmiştir" ve "Geliştirme Aşamasında" hapı.
    /// Compact = kenar çubuğu kartı; aksi hâlde Genel Bakış'taki geniş şerit. Metinler <see cref="Branding"/>'den gelir.
    /// </summary>
    public sealed class SignatureBadge : Control
    {
        private bool _compact;

        public SignatureBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = Branding.Signature;
            Text = Branding.Signature;
        }

        public bool Compact
        {
            get { return _compact; }
            set { _compact = value; Invalidate(); }
        }

        /// <summary>Kartın arkasındaki zemin (kenar çubuğu veya pencere rengi).</summary>
        public Color Backdrop { get; set; } = Palette.Window;

        public static string Initials
        {
            get
            {
                string[] parts = Branding.Developer.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                return parts.Length >= 2 ? (parts[0].Substring(0, 1) + parts[parts.Length - 1].Substring(0, 1)).ToUpperInvariant() : "BT";
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Backdrop);
            Draw.Smooth(g);
            if (_compact) PaintCompact(g);
            else PaintBanner(g);
        }

        private float S(float v)
        {
            return Dpi.Scale(this, v);
        }

        private void PaintCompact(Graphics g)
        {
            var card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Draw.FillRounded(g, Palette.SurfaceRaised, card, S(8f));
            Draw.StrokeRounded(g, Palette.Border, 1f, card, S(8f));

            float pad = S(10f);
            float av = S(28f);
            var avatar = new RectangleF(pad, pad, av, av);
            PaintAvatar(g, avatar, UiFonts.Caption);

            int tx = (int)(avatar.Right + S(9f));
            int tw = Math.Max(10, Width - tx - (int)pad);
            TextRenderer.DrawText(g, Branding.Developer, UiFonts.SmallStrong, new Rectangle(tx, (int)(pad - S(2f)), tw, (int)S(17f)), Palette.Text, Flags);
            TextRenderer.DrawText(g, "tarafından geliştirilmiştir", UiFonts.Small, new Rectangle(tx, (int)(pad + S(14f)), tw, (int)S(16f)), Palette.TextMuted, Flags);

            PaintStagePill(g, new PointF(pad, avatar.Bottom + S(7f)), UiFonts.Caption);
        }

        private void PaintBanner(Graphics g)
        {
            var card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = S(10f);
            Draw.FillRounded(g, Palette.Surface, card, radius);
            Draw.StrokeRounded(g, Palette.Border, 1f, card, radius);
            using (var accent = new SolidBrush(Palette.Accent))
            {
                g.FillRectangle(accent, 0, S(12f), S(3f), Height - S(24f));
            }

            float av = S(38f);
            var avatar = new RectangleF(S(20f), (Height - av) / 2f, av, av);
            PaintAvatar(g, avatar, UiFonts.BodyStrong);

            SizeF pill = StagePillSize(UiFonts.SmallStrong);
            float pillX = Width - pill.Width - S(20f);
            int tx = (int)(avatar.Right + S(14f));
            int tw = Math.Max(10, (int)(pillX - S(12f)) - tx);
            int mid = Height / 2;
            TextRenderer.DrawText(g, Branding.DevelopedBy, UiFonts.Section, new Rectangle(tx, mid - (int)S(22f), tw, (int)S(24f)), Palette.Text, Flags);
            TextRenderer.DrawText(g, "Project Foreman · çok ajanlı, fail-closed DevSecOps kod üretim hattı", UiFonts.Small, new Rectangle(tx, mid + (int)S(3f), tw, (int)S(18f)), Palette.TextMuted, Flags);

            PaintStagePill(g, new PointF(pillX, (Height - pill.Height) / 2f), UiFonts.SmallStrong);
        }

        private void PaintAvatar(Graphics g, RectangleF r, Font font)
        {
            using (var b = new SolidBrush(Palette.Accent)) g.FillEllipse(b, r);
            TextRenderer.DrawText(g, Initials, font, Rectangle.Round(r), Palette.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private SizeF StagePillSize(Font font)
        {
            Size t = TextRenderer.MeasureText(Branding.Stage, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return new SizeF(t.Width + S(32f), t.Height + S(8f));
        }

        private void PaintStagePill(Graphics g, PointF at, Font font)
        {
            SizeF size = StagePillSize(font);
            var r = new RectangleF(at.X, at.Y, size.Width, size.Height);
            Draw.FillRounded(g, Palette.Tint(Palette.Warning, 0.16), r, r.Height / 2f);
            Draw.StrokeRounded(g, Palette.Tint(Palette.Warning, 0.45), 1f, r, r.Height / 2f);
            float d = S(6f);
            using (var b = new SolidBrush(Palette.Warning)) g.FillEllipse(b, r.X + S(9f), r.Y + (r.Height - d) / 2f, d, d);
            var tr = new Rectangle((int)(r.X + S(19f)), (int)r.Y, (int)(r.Width - S(19f)), (int)r.Height);
            TextRenderer.DrawText(g, Branding.Stage, font, tr, Palette.Warning, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
    }
}
