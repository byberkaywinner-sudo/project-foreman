using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Controls;
using ProjectForeman.WinForms.Shell;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Views
{
    /// <summary>Genel Bakış: gerçek çalıştırma geçmişinden metrikler, son çalıştırmalar ve pipeline şeması.</summary>
    public sealed class DashboardView : PageView
    {
        private readonly FlowLayoutPanel _metrics;
        private readonly List<MetricCard> _cards = new List<MetricCard>();
        private readonly DataGridView _recent;
        private readonly Label _empty;
        private readonly Label _source;
        private readonly Label _warning;

        public DashboardView()
            : base("Genel Bakış", "Çok ajanlı, fail-closed DevSecOps kod üretim hattı")
        {
            var pipeCard = new CardPanel { Title = "Pipeline", Hint = "mimari şema · veri değildir", Dock = DockStyle.Top, Height = 190 };
            pipeCard.Controls.Add(new PipelineStrip { Dock = DockStyle.Fill });

            _metrics = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 132, BackColor = Palette.Window, WrapContents = false, AutoScroll = false, Padding = new Padding(0) };
            for (int i = 0; i < 7; i++)
            {
                var c = new MetricCard { Width = 168 };
                _cards.Add(c);
                _metrics.Controls.Add(c);
            }

            _metrics.Resize += (s, e) => LayoutCards();

            var recentCard = new CardPanel { Title = "Son çalıştırmalar", Hint = "en yeni üstte", Dock = DockStyle.Fill };
            _recent = GridStyle.Create();
            _recent.Columns.Add(GridStyle.Column("TARİH", 128, mono: true));
            _recent.Columns.Add(GridStyle.Column("GÖREV", 100, fill: true));
            _recent.Columns.Add(GridStyle.Column("SONUÇ", 150));
            _recent.Columns.Add(GridStyle.Column("DENEME", 70));
            _recent.Columns.Add(GridStyle.Column("DOSYA", 80));
            _recent.Columns.Add(GridStyle.Column("SÜRE", 96, mono: true));
            _empty = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, BackColor = Palette.Surface, Visible = false, Padding = new Padding(0, 6, 0, 0),
                Text = "Henüz bu arayüzden bir görev çalıştırılmadı. Yeni Görev ekranından başlayabilirsiniz; sonuçlar burada gerçek kayıtlardan özetlenir." };
            _warning = new Label { Dock = DockStyle.Bottom, Height = 20, ForeColor = Palette.Warning, Font = UiFonts.Small, BackColor = Palette.Surface };
            _source = new Label { Dock = DockStyle.Bottom, Height = 34, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface, AutoEllipsis = true, Padding = new Padding(0, 6, 0, 0) };
            recentCard.Controls.Add(_recent);
            recentCard.Controls.Add(_empty);
            recentCard.Controls.Add(_warning);
            recentCard.Controls.Add(_source);

            Controls.Add(recentCard);
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = 2, BackColor = Palette.Window });
            Controls.Add(_metrics);
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window });
            Controls.Add(pipeCard);
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window });
            Controls.Add(new SignatureBadge { Dock = DockStyle.Top, Height = 68, Backdrop = Palette.Window });
        }

        public event EventHandler? Refreshing;

        private void LayoutCards()
        {
            int n = _cards.Count;
            int gap = 14;
            int w = Math.Max(120, (_metrics.ClientSize.Width - gap * (n - 1)) / n);
            for (int i = 0; i < n; i++)
            {
                _cards[i].Width = w;
                _cards[i].Margin = new Padding(0, 0, i == n - 1 ? 0 : gap, 14);
            }
        }

        public void Render(DashboardViewModel vm)
        {
            for (int i = 0; i < _cards.Count; i++) _cards[i].Set(i < vm.Metrics.Count ? vm.Metrics[i] : new MetricViewModel());
            _recent.Rows.Clear();
            foreach (RecentRunViewModel r in vm.Recent)
            {
                int i = _recent.Rows.Add(r.When, r.Task, r.Result, r.Attempts, r.Files, r.Duration);
                _recent.Rows[i].Cells[2].Style.ForeColor = Palette.For(r.Kind);
            }

            _recent.ClearSelection();
            _recent.Visible = vm.HasData;
            _empty.Visible = !vm.HasData;
            _source.Text = vm.SourceNote;
            _warning.Text = vm.Warning;
            _warning.Visible = !string.IsNullOrEmpty(vm.Warning);
            LayoutCards();
        }

        public override void OnShown()
        {
            Refreshing?.Invoke(this, EventArgs.Empty);
        }
    }
}
