using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>
    /// Pipeline adımlarını gruplar hâlinde çizer (Hazırlık, Deneme N, Sonuç). Yükseklik içeriğe göre ayarlanır;
    /// kaydırma için kaydırılabilir bir panele yerleştirilir. Çalışan adımın simgesi nabız gibi yanıp söner.
    /// </summary>
    public sealed class StepList : Control
    {
        private readonly List<StepGroupViewModel> _groups = new List<StepGroupViewModel>();
        private readonly Timer _pulse = new Timer { Interval = 90 };
        private float _phase;
        private readonly ToolTip _tip = new ToolTip();
        private readonly List<(Rectangle Bounds, string Text)> _hit = new List<(Rectangle, string)>();
        private string _lastTip = string.Empty;

        public StepList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Palette.Surface;
            _pulse.Tick += (s, e) => { _phase = (_phase + 0.12f) % 1f; Invalidate(); };
        }

        private int RowH => Dpi.Scale(this, 44);
        private int GroupH => Dpi.Scale(this, 34);
        private int NoteH => Dpi.Scale(this, 22);

        public void SetGroups(IEnumerable<StepGroupViewModel> groups)
        {
            _groups.Clear();
            _groups.AddRange(groups);
            bool anyRunning = false;
            foreach (var g in _groups) foreach (var r in g.Rows) if (r.Phase == StepPhase.Running) anyRunning = true;
            _pulse.Enabled = anyRunning;
            Height = ContentHeight();
            Invalidate();
        }

        public int ContentHeight()
        {
            int h = Dpi.Scale(this, 4);
            foreach (var g in _groups)
            {
                h += GroupH + g.Rows.Count * RowH + (string.IsNullOrEmpty(g.Note) ? 0 : NoteH) + Dpi.Scale(this, 8);
            }

            return h;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string text = string.Empty;
            foreach (var h in _hit) if (h.Bounds.Contains(e.Location)) { text = h.Text; break; }
            if (text != _lastTip)
            {
                _lastTip = text;
                _tip.SetToolTip(this, text);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Draw.Smooth(g);
            _hit.Clear();

            int y = Dpi.Scale(this, 2);
            int left = Dpi.Scale(this, 4);
            int right = Width - Dpi.Scale(this, 4);
            float icon = Dpi.Scale(this, 20f);

            foreach (var grp in _groups)
            {
                var gr = new Rectangle(left, y, right - left, GroupH);
                TextRenderer.DrawText(g, grp.Title.ToUpperInvariant(), UiFonts.Caption, gr, Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix);
                y += GroupH;

                for (int i = 0; i < grp.Rows.Count; i++)
                {
                    StepRowViewModel row = grp.Rows[i];
                    var rr = new Rectangle(left, y, right - left, RowH);
                    float cx = left + Dpi.Scale(this, 12f);
                    float cy = y + RowH / 2f;

                    // bağlantı çizgisi
                    if (i < grp.Rows.Count - 1)
                    {
                        using (var pen = new Pen(Palette.Border, Dpi.Scale(this, 1.5f)))
                        {
                            g.DrawLine(pen, cx, cy + icon / 2f + 2, cx, y + RowH + RowH / 2f - icon / 2f - 2);
                        }
                    }

                    PaintStatusIcon(g, row.Phase, new RectangleF(cx - icon / 2f, cy - icon / 2f, icon, icon));

                    int tx = (int)(cx + icon / 2f + Dpi.Scale(this, 12f));
                    int stateW = Dpi.Scale(this, 170);
                    int durW = Dpi.Scale(this, 62);
                    var nameRect = new Rectangle(tx, y + Dpi.Scale(this, 4), Math.Max(10, right - tx - stateW - durW), Dpi.Scale(this, 20));
                    TextRenderer.DrawText(g, row.Name, UiFonts.BodyStrong, nameRect, row.Phase == StepPhase.Pending ? Palette.TextMuted : Palette.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    if (!string.IsNullOrEmpty(row.Detail))
                    {
                        var detRect = new Rectangle(tx, y + Dpi.Scale(this, 22), Math.Max(10, right - tx - durW), Dpi.Scale(this, 18));
                        TextRenderer.DrawText(g, row.Detail.Replace("\r", " ").Replace("\n", " "), UiFonts.Small, detRect, Palette.TextFaint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                        _hit.Add((rr, row.Name + ": " + row.Detail));
                    }

                    Color sc = row.Phase == StepPhase.AwaitingResult ? Palette.TextMuted : Palette.For(row.Kind);
                    string state = row.StateText + (row.Calls > 1 && row.Phase == StepPhase.Running ? $" · {row.Calls}. çağrı" : string.Empty);
                    var stRect = new Rectangle(right - durW - stateW, y + Dpi.Scale(this, 4), stateW - Dpi.Scale(this, 10), Dpi.Scale(this, 20));
                    TextRenderer.DrawText(g, state, UiFonts.SmallStrong, stRect, sc, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    if (row.Duration.HasValue)
                    {
                        var dRect = new Rectangle(right - durW, y + Dpi.Scale(this, 4), durW, Dpi.Scale(this, 20));
                        TextRenderer.DrawText(g, FormatDuration(row.Duration.Value), UiFonts.CodeSmall, dRect, Palette.TextMuted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    }

                    y += RowH;
                }

                if (!string.IsNullOrEmpty(grp.Note))
                {
                    var nr = new Rectangle(left + Dpi.Scale(this, 36), y, right - left - Dpi.Scale(this, 36), NoteH);
                    TextRenderer.DrawText(g, grp.Note, UiFonts.Small, nr, Palette.Danger, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    _hit.Add((nr, grp.Note));
                    y += NoteH;
                }

                y += Dpi.Scale(this, 8);
            }
        }

        private void PaintStatusIcon(Graphics g, StepPhase phase, RectangleF r)
        {
            Color c;
            switch (phase)
            {
                case StepPhase.Succeeded: c = Palette.Success; break;
                case StepPhase.Failed: c = Palette.Danger; break;
                case StepPhase.Warning: c = Palette.Warning; break;
                case StepPhase.Running: c = Palette.Running; break;
                default: c = Palette.NotRun; break;
            }

            float stroke = Dpi.Scale(this, 1.6f);
            switch (phase)
            {
                case StepPhase.Succeeded:
                case StepPhase.Failed:
                case StepPhase.Warning:
                    using (var b = new SolidBrush(Palette.Tint(c, 0.22))) g.FillEllipse(b, r);
                    using (var p = new Pen(c, 1f)) g.DrawEllipse(p, r);
                    var inner = RectangleF.Inflate(r, -r.Width * 0.22f, -r.Height * 0.22f);
                    Icons.Paint(g, phase == StepPhase.Succeeded ? IconKind.Check : phase == StepPhase.Failed ? IconKind.Cross : IconKind.Warning, inner, c, stroke);
                    break;
                case StepPhase.Running:
                    float pulse = 0.5f + 0.5f * (float)Math.Sin(_phase * Math.PI * 2);
                    using (var b = new SolidBrush(Palette.Tint(c, 0.15 + 0.2 * pulse))) g.FillEllipse(b, RectangleF.Inflate(r, 2f * pulse, 2f * pulse));
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, RectangleF.Inflate(r, -r.Width * 0.3f, -r.Height * 0.3f));
                    break;
                case StepPhase.NotRun:
                    using (var p = new Pen(c, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot }) g.DrawEllipse(p, r);
                    using (var p = new Pen(c, stroke)) g.DrawLine(p, r.X + r.Width * 0.32f, r.Y + r.Height / 2f, r.Right - r.Width * 0.32f, r.Y + r.Height / 2f);
                    break;
                case StepPhase.AwaitingResult:
                    using (var p = new Pen(Palette.TextMuted, 1f)) g.DrawEllipse(p, r);
                    using (var b = new SolidBrush(Palette.TextMuted))
                    {
                        float d = r.Width * 0.12f;
                        for (int i = -1; i <= 1; i++) g.FillEllipse(b, r.X + r.Width / 2f + i * d * 2.2f - d / 2f, r.Y + r.Height / 2f - d / 2f, d, d);
                    }

                    break;
                default:
                    using (var p = new Pen(Palette.BorderStrong, 1f)) g.DrawEllipse(p, r);
                    break;
            }
        }

        private static string FormatDuration(TimeSpan t)
        {
            if (t.TotalSeconds < 1) return $"{t.TotalMilliseconds:0} ms";
            if (t.TotalMinutes < 1) return $"{t.TotalSeconds:0.0} sn";
            return $"{(int)t.TotalMinutes}:{t.Seconds:00}";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pulse.Dispose();
                _tip.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
