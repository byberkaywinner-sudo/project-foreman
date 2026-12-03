using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Controls
{
    /// <summary>Bölümlü seçici (ör. "Onaylı | Deneme 1 | Deneme 2"). Her bölümde küçük bir durum noktası vardır.</summary>
    public sealed class SegmentedControl : Control
    {
        private readonly List<(string Key, string Text, StatusKind Kind)> _items = new List<(string, string, StatusKind)>();
        private readonly List<RectangleF> _bounds = new List<RectangleF>();
        private int _selected = -1;
        private int _hover = -1;

        public SegmentedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Height = 34;
            Font = UiFonts.SmallStrong;
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public event EventHandler<string>? SelectionChanged;

        public string SelectedKey
        {
            get { return _selected >= 0 && _selected < _items.Count ? _items[_selected].Key : string.Empty; }
        }

        public void SetItems(IEnumerable<(string Key, string Text, StatusKind Kind)> items, string selectedKey)
        {
            _items.Clear();
            _items.AddRange(items);
            _selected = _items.FindIndex(x => x.Key == selectedKey);
            if (_selected < 0 && _items.Count > 0) _selected = 0;
            Width = PreferredWidth();
            Invalidate();
        }

        public void Select(string key)
        {
            int i = _items.FindIndex(x => x.Key == key);
            if (i < 0 || i == _selected) return;
            _selected = i;
            Invalidate();
            SelectionChanged?.Invoke(this, key);
        }

        public int PreferredWidth()
        {
            int w = Dpi.Scale(this, 8);
            foreach (var it in _items) w += SegmentWidth(it.Text);
            return w;
        }

        private int SegmentWidth(string text)
        {
            return TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Dpi.Scale(this, 40);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = _bounds.FindIndex(b => b.Contains(e.Location));
            if (h != _hover) { _hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = _bounds.FindIndex(b => b.Contains(e.Location));
            if (i >= 0) Select(_items[i].Key);
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_items.Count > 0 && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right))
            {
                int i = Math.Max(0, Math.Min(_items.Count - 1, _selected + (e.KeyCode == Keys.Left ? -1 : 1)));
                Select(_items[i].Key);
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Palette.Surface);
            Draw.Smooth(g);
            var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float r = Dpi.Scale(this, 8f);
            Draw.FillRounded(g, Palette.SurfaceRaised, outer, r);
            Draw.StrokeRounded(g, Focused && ShowFocusCues ? Palette.Accent : Palette.Border, 1f, outer, r);

            _bounds.Clear();
            float x = Dpi.Scale(this, 4f);
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                float w = SegmentWidth(it.Text);
                var seg = new RectangleF(x, Dpi.Scale(this, 3f), w, Height - Dpi.Scale(this, 6f));
                _bounds.Add(seg);
                if (i == _selected) Draw.FillRounded(g, Palette.SurfaceHover, seg, r - 2f);
                else if (i == _hover) Draw.FillRounded(g, Palette.Surface, seg, r - 2f);

                float d = Dpi.Scale(this, 7f);
                using (var b = new SolidBrush(Palette.For(it.Kind))) g.FillEllipse(b, seg.X + Dpi.Scale(this, 12f), seg.Y + (seg.Height - d) / 2f, d, d);
                var tr = new Rectangle((int)(seg.X + Dpi.Scale(this, 25f)), (int)seg.Y, (int)(w - Dpi.Scale(this, 28f)), (int)seg.Height);
                TextRenderer.DrawText(g, it.Text, Font, tr, i == _selected ? Palette.Text : Palette.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                x += w;
            }
        }
    }
}
