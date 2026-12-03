using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Controls;
using ProjectForeman.WinForms.Shell;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Views
{
    /// <summary>Derleme Doğrulama: BuildValidator'ın deneme bazında sonucu ve tanıları (salt okunur).</summary>
    public sealed class BuildValidationView : PageView
    {
        private readonly Panel _empty;
        private readonly Label _emptyText;
        private readonly Panel _body;
        private readonly SegmentedControl _attempts;
        private readonly StatusBadge _status;
        private readonly Label _summary;
        private readonly Label _gate;
        private readonly Label _scope;
        private readonly DataGridView _grid;
        private readonly Label _notRun;
        private readonly Label _legend;
        private BuildValidationViewModel _vm = new BuildValidationViewModel();

        public BuildValidationView()
            : base("Derleme Doğrulama", "BuildValidator · Roslyn derlemesi ve SQL ↔ C# şema tutarlılığı")
        {
            _empty = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var emptyCard = new CardPanel { Title = "Doğrulama sonucu yok", Dock = DockStyle.Top, Height = 110 };
            _emptyText = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, BackColor = Palette.Surface };
            emptyCard.Controls.Add(_emptyText);
            _empty.Controls.Add(emptyCard);

            _body = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Visible = false };
            var head = new CardPanel { Dock = DockStyle.Top, Height = 150, Padding = new Padding(18, 14, 18, 12) };
            var row = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Palette.Surface };
            _attempts = new SegmentedControl { Dock = DockStyle.Left };
            _attempts.SelectionChanged += (s, key) => ShowAttempt(key);
            _status = new StatusBadge { Dock = DockStyle.Right, Width = 220, Height = 28 };
            var statusHost = new Panel { Dock = DockStyle.Right, Width = 240, BackColor = Palette.Surface, Padding = new Padding(0, 4, 0, 4) };
            statusHost.Controls.Add(_status);
            row.Controls.Add(_attempts);
            row.Controls.Add(statusHost);
            _summary = new Label { Dock = DockStyle.Top, Height = 28, ForeColor = Palette.Text, Font = UiFonts.Body, BackColor = Palette.Surface, Padding = new Padding(0, 8, 0, 0), AutoEllipsis = true };
            _gate = new Label { Dock = DockStyle.Top, Height = 24, ForeColor = Palette.TextMuted, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, AutoEllipsis = true };
            _scope = new Label { Dock = DockStyle.Top, Height = 34, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface };
            head.Controls.Add(_scope);
            head.Controls.Add(_gate);
            head.Controls.Add(_summary);
            head.Controls.Add(row);

            var gridCard = new CardPanel { Title = "Tanılar", Hint = "salt okunur · satırlar seçilip kopyalanabilir (Ctrl+C)", Dock = DockStyle.Fill };
            _grid = GridStyle.Create();
            _grid.Columns.Add(GridStyle.Column("KOD", 70, mono: true));
            _grid.Columns.Add(GridStyle.Column("TÜR", 64));
            _grid.Columns.Add(GridStyle.Column("KATEGORİ", 90));
            _grid.Columns.Add(GridStyle.Column("KONUM", 236, mono: true));
            _grid.Columns.Add(GridStyle.Column("MESAJ", 100, fill: true));
            _notRun = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, BackColor = Palette.Surface, Visible = false, Padding = new Padding(0, 6, 0, 0) };
            gridCard.Controls.Add(_grid);
            gridCard.Controls.Add(_notRun);

            var legendCard = new CardPanel { Title = "Kod açıklamaları", Dock = DockStyle.Bottom, Height = 150 };
            _legend = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface };
            legendCard.Controls.Add(_legend);

            _body.Controls.Add(gridCard);
            _body.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 14, BackColor = Palette.Window });
            _body.Controls.Add(legendCard);
            _body.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window });
            _body.Controls.Add(head);

            Controls.Add(_body);
            Controls.Add(_empty);
        }

        public void Render(BuildValidationViewModel vm)
        {
            _vm = vm ?? new BuildValidationViewModel();
            bool has = _vm.Attempts.Count > 0;
            _empty.Visible = !has;
            _body.Visible = has;
            if (!has)
            {
                _emptyText.Text = string.IsNullOrEmpty(_vm.Message) ? "Henüz bir görev çalıştırılmadı." : _vm.Message;
                return;
            }

            _scope.Text = _vm.ScopeNote;
            string keep = _vm.Attempts.Any(a => a.Key == _attempts.SelectedKey) ? _attempts.SelectedKey : _vm.DefaultKey;
            _attempts.SetItems(_vm.Attempts.Select(a => (a.Key, a.Label, a.Kind)), keep);
            ShowAttempt(_attempts.SelectedKey);
        }

        private void ShowAttempt(string key)
        {
            BuildAttemptViewModel? a = _vm.Attempts.FirstOrDefault(x => x.Key == key);
            if (a == null) return;
            _status.Set(a.Kind, a.StatusText);
            _status.Width = Math.Min(_status.PreferredWidth(), 236);
            _summary.Text = a.Kind == StatusKind.NotRun ? a.NotRunReason : a.Summary;
            _gate.Text = a.GateLines.Count == 0 ? string.Empty : "Karar kapısı: " + a.GateLines[0];

            bool notRun = a.Kind == StatusKind.NotRun;
            _grid.Visible = !notRun;
            _notRun.Visible = notRun;
            _notRun.Text = a.NotRunReason;
            _grid.Rows.Clear();
            foreach (DiagnosticRowViewModel d in a.Diagnostics)
            {
                int i = _grid.Rows.Add(d.Code, d.Severity, d.Category, d.Location, d.Message);
                _grid.Rows[i].Cells[1].Style.ForeColor = d.IsError ? Palette.Danger : Palette.Warning;
                _grid.Rows[i].Cells[0].Style.ForeColor = d.IsError ? Palette.Blend(Palette.Danger, Palette.Text, 0.4) : Palette.Warning;
            }

            _grid.ClearSelection();
            if (!notRun && a.Diagnostics.Count == 0)
            {
                _grid.Visible = false;
                _notRun.Visible = true;
                _notRun.Text = "Tanı yok: kod BCL referanslarıyla derlendi ve şema C# modelleriyle tutarlı.";
            }

            _legend.Text = a.Legend.Count == 0
                ? "Bu denemede açıklanacak kod yok."
                : string.Join("\n", a.Legend.Select(l => $"{l.Code}  —  {l.Text}"));
        }
    }
}
