using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ProjectForeman.WinForms.Theme
{
    /// <summary>Ortak çizim yardımcıları: yuvarlak köşeli dikdörtgen ve basit vektör ikonları.</summary>
    public static class Draw
    {
        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(0f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }

            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, Color color, RectangleF r, float radius)
        {
            using (GraphicsPath p = RoundedRect(r, radius))
            using (var b = new SolidBrush(color))
            {
                g.FillPath(b, p);
            }
        }

        public static void StrokeRounded(Graphics g, Color color, float width, RectangleF r, float radius)
        {
            using (GraphicsPath p = RoundedRect(r, radius))
            using (var pen = new Pen(color, width))
            {
                g.DrawPath(pen, p);
            }
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }
    }

    public enum IconKind
    {
        Dashboard,
        NewTask,
        Workflow,
        CSharp,
        Sql,
        Build,
        Shield,
        Settings,
        Copy,
        Folder,
        Check,
        Cross,
        Dot,
        Play,
        Warning
    }

    /// <summary>
    /// Yazı tipi ikonuna bağlı kalmamak için (yanlış glif = kutu) ikonlar çizgiyle çizilir. Tüm ikonlar 16×16 mantıksal
    /// kutuya göre tasarlanmıştır; <paramref name="box"/> içinde ölçeklenir.
    /// </summary>
    public static class Icons
    {
        public static void Paint(Graphics g, IconKind kind, RectangleF box, Color color, float stroke)
        {
            GraphicsState state = g.Save();
            Draw.Smooth(g);
            g.TranslateTransform(box.X, box.Y);
            float s = Math.Min(box.Width, box.Height) / 16f;
            g.ScaleTransform(s, s);
            float w = stroke / s;
            using (var pen = new Pen(color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
            {
                switch (kind)
                {
                    case IconKind.Dashboard:
                        Rect(g, pen, 2, 2, 5, 6); Rect(g, pen, 9, 2, 5, 3.5f); Rect(g, pen, 9, 7.5f, 5, 6.5f); Rect(g, pen, 2, 10, 5, 4);
                        break;
                    case IconKind.NewTask:
                        g.DrawEllipse(pen, 1.75f, 1.75f, 12.5f, 12.5f); g.DrawLine(pen, 8, 5, 8, 11); g.DrawLine(pen, 5, 8, 11, 8);
                        break;
                    case IconKind.Workflow:
                        g.DrawEllipse(pen, 1.5f, 6, 4, 4); g.DrawEllipse(pen, 10.5f, 1.5f, 4, 4); g.DrawEllipse(pen, 10.5f, 10.5f, 4, 4);
                        g.DrawLine(pen, 5.5f, 7.2f, 10.5f, 4.2f); g.DrawLine(pen, 5.5f, 8.8f, 10.5f, 11.8f);
                        break;
                    case IconKind.CSharp:
                        g.DrawLines(pen, new[] { new PointF(5.5f, 3), new PointF(1.5f, 8), new PointF(5.5f, 13) });
                        g.DrawLines(pen, new[] { new PointF(10.5f, 3), new PointF(14.5f, 8), new PointF(10.5f, 13) });
                        g.DrawLine(pen, 9, 3.5f, 7, 12.5f);
                        break;
                    case IconKind.Sql:
                        g.DrawEllipse(pen, 2.5f, 1.5f, 11, 4);
                        g.DrawLine(pen, 2.5f, 3.5f, 2.5f, 12.5f); g.DrawLine(pen, 13.5f, 3.5f, 13.5f, 12.5f);
                        g.DrawArc(pen, 2.5f, 6, 11, 4, 0, 180); g.DrawArc(pen, 2.5f, 10.5f, 11, 4, 0, 180);
                        break;
                    case IconKind.Build:
                        Rect(g, pen, 2, 2, 12, 12);
                        g.DrawLines(pen, new[] { new PointF(4.8f, 8.2f), new PointF(7, 10.4f), new PointF(11.4f, 5.6f) });
                        break;
                    case IconKind.Shield:
                        g.DrawLines(pen, new[] { new PointF(8, 1.5f), new PointF(13.5f, 3.5f), new PointF(13.5f, 8), new PointF(8, 14.5f), new PointF(2.5f, 8), new PointF(2.5f, 3.5f), new PointF(8, 1.5f) });
                        g.DrawLines(pen, new[] { new PointF(5.6f, 8), new PointF(7.4f, 9.8f), new PointF(10.6f, 6.2f) });
                        break;
                    case IconKind.Settings:
                        g.DrawLine(pen, 2, 4, 14, 4); g.DrawLine(pen, 2, 8, 14, 8); g.DrawLine(pen, 2, 12, 14, 12);
                        g.FillEllipse(brush, 9, 2.25f, 3.5f, 3.5f); g.FillEllipse(brush, 3.5f, 6.25f, 3.5f, 3.5f); g.FillEllipse(brush, 7.5f, 10.25f, 3.5f, 3.5f);
                        break;
                    case IconKind.Copy:
                        Rect(g, pen, 5, 5, 9, 9); g.DrawLines(pen, new[] { new PointF(11, 3), new PointF(11, 2), new PointF(2, 2), new PointF(2, 11), new PointF(3, 11) });
                        break;
                    case IconKind.Folder:
                        g.DrawLines(pen, new[] { new PointF(1.5f, 4), new PointF(6, 4), new PointF(7.5f, 5.5f), new PointF(14.5f, 5.5f), new PointF(14.5f, 13), new PointF(1.5f, 13), new PointF(1.5f, 4) });
                        break;
                    case IconKind.Check:
                        g.DrawLines(pen, new[] { new PointF(3, 8.5f), new PointF(6.5f, 12), new PointF(13, 4.5f) });
                        break;
                    case IconKind.Cross:
                        g.DrawLine(pen, 4, 4, 12, 12); g.DrawLine(pen, 12, 4, 4, 12);
                        break;
                    case IconKind.Dot:
                        g.FillEllipse(brush, 4.5f, 4.5f, 7, 7);
                        break;
                    case IconKind.Play:
                        g.FillPolygon(brush, new[] { new PointF(4.5f, 2.5f), new PointF(13, 8), new PointF(4.5f, 13.5f) });
                        break;
                    case IconKind.Warning:
                        g.DrawLines(pen, new[] { new PointF(8, 2), new PointF(14.5f, 13.5f), new PointF(1.5f, 13.5f), new PointF(8, 2) });
                        g.DrawLine(pen, 8, 6.5f, 8, 9.5f); g.FillEllipse(brush, 7.2f, 11, 1.6f, 1.6f);
                        break;
                }
            }

            g.Restore(state);
        }

        private static void Rect(Graphics g, Pen pen, float x, float y, float w, float h)
        {
            using (GraphicsPath p = Draw.RoundedRect(new RectangleF(x, y, w, h), 1.2f))
            {
                g.DrawPath(pen, p);
            }
        }
    }
}
