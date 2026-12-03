using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>
    /// Pipeline mimarisinin sabit şeması (veri değil): Foreman → Planner → kalite döngüsü (en fazla 2 deneme) →
    /// FileGenerator; denetim raporu her sonuçta. Sunumda akışı tek bakışta anlatmak içindir.
    /// </summary>
    public sealed class PipelineStrip : Control
    {
        private static readonly (string Name, string Sub, bool Deterministic)[] Steps =
        {
            ("Foreman", "analiz", false),
            ("Planner", "plan + veri sözleşmesi", false),
            ("Developer", "C# + SQL üretir", false),
            ("SAST", "kural tabanlı tarama", true),
            ("BuildValidator", "Roslyn + şema", true),
            ("Security", "rapor", false),
            ("Reviewer", "PASS / FAIL", false),
            ("Karar kapısı", "fail-closed", true),
            ("FileGenerator", "yalnızca PASS", true)
        };

        public PipelineStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 128;
            AccessibleName = "Pipeline: Foreman, Planner, Developer, SAST, BuildValidator, Security, Reviewer, Karar kapısı, FileGenerator";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Palette.Surface);
            Draw.Smooth(g);

            int n = Steps.Length;
            float gap = Dpi.Scale(this, 14f);
            float w = (Width - gap * (n - 1)) / n;
            float h = Dpi.Scale(this, 54f);
            float y = Dpi.Scale(this, 30f);

            // kalite döngüsü çerçevesi (Developer … Karar kapısı)
            float lx = 2 * (w + gap) - gap / 2f;
            float rx = 8 * (w + gap) - gap / 2f;
            var loop = new RectangleF(lx, Dpi.Scale(this, 4f), rx - lx, Height - Dpi.Scale(this, 8f));
            using (var pen = new Pen(Palette.BorderStrong, 1f) { DashStyle = DashStyle.Dash })
            using (GraphicsPath p = Draw.RoundedRect(loop, Dpi.Scale(this, 10f)))
            {
                g.DrawPath(pen, p);
            }

            TextRenderer.DrawText(g, "KALİTE DÖNGÜSÜ · EN FAZLA 2 DENEME", UiFonts.Caption, new Rectangle((int)lx + Dpi.Scale(this, 10), Dpi.Scale(this, 8), (int)(rx - lx), Dpi.Scale(this, 16)), Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "denetim raporu her sonuçta eklenir →", UiFonts.Caption, new Rectangle(0, Height - Dpi.Scale(this, 22), Width - Dpi.Scale(this, 4), Dpi.Scale(this, 16)), Palette.TextFaint, TextFormatFlags.Right | TextFormatFlags.NoPrefix);

            for (int i = 0; i < n; i++)
            {
                float x = i * (w + gap);
                var box = new RectangleF(x, y, w, h);
                var s = Steps[i];
                Color edge = s.Deterministic ? Palette.Accent : Palette.BorderStrong;
                Draw.FillRounded(g, s.Deterministic ? Palette.Tint(Palette.Accent, 0.08) : Palette.SurfaceRaised, box, Dpi.Scale(this, 8f));
                Draw.StrokeRounded(g, edge, 1f, box, Dpi.Scale(this, 8f));
                TextRenderer.DrawText(g, s.Name, UiFonts.SmallStrong, new Rectangle((int)x, (int)y + Dpi.Scale(this, 8), (int)w, Dpi.Scale(this, 18)), Palette.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, s.Sub, UiFonts.Caption, new Rectangle((int)x + 2, (int)y + Dpi.Scale(this, 28), (int)w - 4, Dpi.Scale(this, 16)), Palette.TextFaint, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (i < n - 1)
                {
                    float ax = x + w + 2;
                    float ay = y + h / 2f;
                    using (var pen = new Pen(Palette.TextFaint, Dpi.Scale(this, 1.4f)) { EndCap = LineCap.Round })
                    {
                        g.DrawLine(pen, ax, ay, ax + gap - 5, ay);
                        g.DrawLine(pen, ax + gap - 5, ay, ax + gap - 9, ay - 3);
                        g.DrawLine(pen, ax + gap - 5, ay, ax + gap - 9, ay + 3);
                    }
                }
            }

            // açıklama: amber = deterministik (LLM değil)
            float lg = Dpi.Scale(this, 8f);
            float ly = Height - Dpi.Scale(this, 18f);
            using (var b = new SolidBrush(Palette.Accent)) g.FillRectangle(b, 0, ly + 2, lg, lg);
            TextRenderer.DrawText(g, "deterministik kontrol (model değil)", UiFonts.Caption, new Rectangle((int)lg + Dpi.Scale(this, 6), (int)ly - 2, Dpi.Scale(this, 260), Dpi.Scale(this, 16)), Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
    }
}
