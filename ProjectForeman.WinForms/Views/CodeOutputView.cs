using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Controls;
using ProjectForeman.WinForms.Shell;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Views
{
    /// <summary>
    /// C# Çıktısı / SQL Şeması ekranı. Kod salt okunurdur; kaydetme veya yayınlama düğmesi YOKTUR (yayın yalnızca
    /// çekirdeğin karar kapısı + FileGenerator yolu ile). Onaysız kod kırmızı şeritle gösterilir.
    /// </summary>
    public sealed class CodeOutputView : PageView
    {
        private readonly CodeKind _kind;
        private readonly Panel _empty;
        private readonly Label _emptyText;
        private readonly Panel _body;
        private readonly SegmentedControl _variants;
        private readonly StatusBadge _status;
        private readonly Label _source;
        private readonly Label _scope;
        private readonly CodeView _code;
        private readonly Label _stats;
        private readonly FlatButton _revealButton;
        private readonly FlatButton _appGenButton;
        private readonly Panel _appGenHost;
        private AppGenRunState _appGenState = AppGenRunState.Idle;
        private readonly ToolTip _tips = new ToolTip();
        private CodeOutputViewModel _vm = new CodeOutputViewModel();

        public CodeOutputView(CodeKind kind)
            : base(kind == CodeKind.CSharp ? "C# Çıktısı" : "SQL Şeması",
                   kind == CodeKind.CSharp ? "Developer ajanının ürettiği C# kodu · salt okunur" : "Developer ajanının ürettiği CREATE TABLE tanımları · salt okunur")
        {
            _kind = kind;

            _empty = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var emptyCard = new CardPanel { Title = kind == CodeKind.CSharp ? "Gösterilecek C# kodu yok" : "Gösterilecek SQL yok", Dock = DockStyle.Top, Height = 110 };
            _emptyText = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, BackColor = Palette.Surface };
            emptyCard.Controls.Add(_emptyText);
            _empty.Controls.Add(emptyCard);

            _body = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Visible = false };

            var head = new CardPanel { Dock = DockStyle.Top, Height = 124, Padding = new Padding(18, 14, 18, 12) };
            var row = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Palette.Surface };
            _variants = new SegmentedControl { Dock = DockStyle.Left };
            _variants.SelectionChanged += (s, key) => ShowVariant(key);
            _status = new StatusBadge { Dock = DockStyle.Right, Width = 220, Height = 28 };
            var statusHost = new Panel { Dock = DockStyle.Right, Width = 240, BackColor = Palette.Surface, Padding = new Padding(0, 4, 0, 4) };
            statusHost.Controls.Add(_status);
            _revealButton = new FlatButton("Klasörde Göster", FlatButtonStyle.Secondary, IconKind.Folder) { Dock = DockStyle.Fill, Height = 30 };
            _revealButton.Click += (s, e) =>
            {
                RevealTargetViewModel t = _vm.Reveal ?? new RevealTargetViewModel();
                if (!t.Enabled) { StatusMessage?.Invoke(this, t.Note); return; }
                RevealRequested?.Invoke(this, t);
                if (!string.IsNullOrEmpty(t.Note)) StatusMessage?.Invoke(this, t.Note);
            };
            var revealHost = new Panel { Dock = DockStyle.Right, Width = _revealButton.PreferredWidth() + 12, BackColor = Palette.Surface, Padding = new Padding(12, 3, 0, 3) };
            revealHost.Controls.Add(_revealButton);
            _appGenButton = new FlatButton(AppGenViewModel.ButtonText, FlatButtonStyle.Primary, IconKind.Play) { Dock = DockStyle.Fill, Height = 30 };
            _appGenButton.Click += (s, e) =>
            {
                AppGenViewModel a = _vm.AppGen ?? new AppGenViewModel();
                if (a.Enabled && !_appGenState.Busy) AppGenRequested?.Invoke(this, EventArgs.Empty);
                else StatusMessage?.Invoke(this, _appGenState.Busy ? "Arayüz derlemesi sürüyor…" : a.Note);
            };
            _appGenHost = new Panel { Dock = DockStyle.Right, Width = _appGenButton.PreferredWidth() + 12, BackColor = Palette.Surface, Padding = new Padding(12, 3, 0, 3), Visible = kind == CodeKind.CSharp };
            _appGenHost.Controls.Add(_appGenButton);
            row.Controls.Add(_variants);
            row.Controls.Add(statusHost);
            row.Controls.Add(_appGenHost);
            row.Controls.Add(revealHost);
            _source = new Label { Dock = DockStyle.Top, Height = 26, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface, AutoEllipsis = true, Padding = new Padding(0, 8, 0, 0) };
            _scope = new Label { Dock = DockStyle.Top, Height = 36, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface, Padding = new Padding(0, 2, 0, 0) };
            head.Controls.Add(_scope);
            head.Controls.Add(_source);
            head.Controls.Add(row);

            _code = new CodeView(kind == CodeKind.CSharp ? "Generated_Library.cs" : "Generated_Database.sql") { Dock = DockStyle.Fill };
            _code.Copied += (s, msg) => StatusMessage?.Invoke(this, msg);
            _stats = new Label { Dock = DockStyle.Bottom, Height = 26, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Window, TextAlign = ContentAlignment.MiddleRight };

            var spacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window };
            _body.Controls.Add(_code);
            _body.Controls.Add(_stats);
            _body.Controls.Add(spacer);
            _body.Controls.Add(head);

            Controls.Add(_body);
            Controls.Add(_empty);
        }

        public event EventHandler<string>? StatusMessage;

        /// <summary>"Klasörde Göster": ilgili Generated_* dosyası seçili olarak Dosya Gezgini'nde açılır.</summary>
        public event EventHandler<RevealTargetViewModel>? RevealRequested;

        /// <summary>"Arayüz Oluştur ve Çalıştır (.exe)" (yalnızca C# Çıktısı ekranında görünür).</summary>
        public event EventHandler? AppGenRequested;

        public void SetAppGenState(AppGenRunState state)
        {
            _appGenState = state ?? AppGenRunState.Idle;
            ApplyAppGen();
        }

        private void ApplyAppGen()
        {
            AppGenViewModel a = _vm.AppGen ?? new AppGenViewModel();
            _appGenHost.Visible = a.Visible;
            _appGenButton.Enabled = a.Enabled && !_appGenState.Busy;
            _appGenButton.Text = _appGenState.Busy ? "Derleniyor…" : AppGenViewModel.ButtonText;
            _tips.SetToolTip(_appGenButton, _appGenState.Busy ? _appGenState.Message : a.Note);
        }

        public void Render(CodeOutputViewModel vm)
        {
            _vm = vm ?? new CodeOutputViewModel();
            RevealTargetViewModel r = _vm.Reveal ?? new RevealTargetViewModel();
            _revealButton.Enabled = r.Enabled;
            _tips.SetToolTip(_revealButton, r.Enabled ? (string.IsNullOrEmpty(r.SelectPath) ? r.Folder : r.SelectPath) + (string.IsNullOrEmpty(r.Note) ? string.Empty : "\n" + r.Note) : r.Note);
            ApplyAppGen();
            bool has = _vm.Variants.Count > 0;
            _empty.Visible = !has;
            _body.Visible = has;
            if (!has)
            {
                _emptyText.Text = string.IsNullOrEmpty(_vm.Message) ? "Henüz bir görev çalıştırılmadı." : _vm.Message;
                return;
            }

            _scope.Text = _vm.ScopeNote;
            string keep = _vm.Variants.Any(v => v.Key == _variants.SelectedKey) ? _variants.SelectedKey : _vm.DefaultKey;
            _variants.SetItems(_vm.Variants.Select(v => (v.Key, v.Label, v.Kind)), keep);
            ShowVariant(_variants.SelectedKey);
        }

        private void ShowVariant(string key)
        {
            CodeVariantViewModel? v = _vm.Variants.FirstOrDefault(x => x.Key == key);
            if (v == null) return;
            _status.Set(v.Kind, v.StatusText);
            _status.Width = Math.Min(_status.PreferredWidth(), 236);
            _source.Text = "Kaynak: " + v.Source;
            _code.SetBanner(v.Banner);
            _code.CopyPrefix = v.CopyHeader;
            _code.Tag2 = v.IsApproved ? "onaylı" : "onaylanmamış";
            if (v.Code.Length == 0)
            {
                _code.SetCode(string.IsNullOrEmpty(v.EmptyMessage) ? "(boş)" : "// " + v.EmptyMessage, null);
                _code.CopyPrefix = string.Empty;
                _stats.Text = string.Empty;
            }
            else
            {
                _code.SetCode(v.Code, _kind);
                int lines = v.Code.Split('\n').Length;
                _stats.Text = $"{lines} satır · {v.Code.Length} karakter";
            }
        }
    }
}
