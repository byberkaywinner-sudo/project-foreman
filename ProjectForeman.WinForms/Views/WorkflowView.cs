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
    /// Ajan Akışı: adımların canlı durumu (gerçek çağrı olaylarından), işlem sonunda çekirdeğin kesin kararı ve
    /// ham konsol günlüğü. Yalnızca WorkflowViewModel alır.
    /// </summary>
    public sealed class WorkflowView : PageView
    {
        private readonly Panel _empty;
        private readonly Panel _body;
        private readonly Label _task;
        private readonly Label _meta;
        private readonly StepList _steps;
        private readonly Panel _stepsScroll;
        private readonly StatusBadge _decision;
        private readonly Label _decisionHint;
        private readonly Label _reasons;
        private readonly Label _errors;
        private readonly FlowLayoutPanel _links;
        private readonly Label _files;
        private readonly FlatButton _appGen;
        private readonly FlatButton _appGenFolder;
        private readonly Label _appGenStatus;
        private AppGenViewModel _appGenVm = new AppGenViewModel();
        private AppGenRunState _appGenState = AppGenRunState.Idle;
        private readonly FlatButton _openFolder;
        private readonly FlatButton _openFolderSteps;
        private readonly Label _publishFolder;
        private readonly ToolTip _tips = new ToolTip();
        private readonly CodeView _log;
        private RevealTargetViewModel _reveal = new RevealTargetViewModel();

        public WorkflowView()
            : base("Ajan Akışı", "Foreman → Planner → [Developer → SAST → BuildValidator → Security → Reviewer → Karar kapısı] → Yayın")
        {
            // ---------------- boş durum
            _empty = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var emptyCard = new CardPanel { Title = "Henüz bir görev çalıştırılmadı", Dock = DockStyle.Top, Height = 150 };
            var emptyText = new Label { Text = "Bu ekran, bir görev çalışırken her adımın gerçek durumunu gösterir. Başlamak için Yeni Görev ekranını kullanın.", Dock = DockStyle.Top, Height = 40, ForeColor = Palette.TextMuted, BackColor = Palette.Surface };
            var go = new FlatButton("Yeni görev", FlatButtonStyle.Primary, IconKind.NewTask) { Height = 36 };
            go.Width = go.PreferredWidth();
            go.Click += (s, e) => NavigateRequested?.Invoke(this, AppPage.NewTask);
            var goHost = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Palette.Surface };
            goHost.Controls.Add(go);
            emptyCard.Controls.Add(goHost);
            emptyCard.Controls.Add(emptyText);
            _empty.Controls.Add(emptyCard);

            // ---------------- özet
            _body = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Visible = false };
            var summary = new CardPanel { Dock = DockStyle.Top, Height = 88, Padding = new Padding(18, 14, 18, 12) };
            _task = new Label { Dock = DockStyle.Top, Height = 30, ForeColor = Palette.Text, Font = UiFonts.Section, AutoEllipsis = true, BackColor = Palette.Surface };
            _meta = new Label { Dock = DockStyle.Top, Height = 24, ForeColor = Palette.TextMuted, Font = UiFonts.Small, AutoEllipsis = true, BackColor = Palette.Surface };
            summary.Controls.Add(_meta);
            summary.Controls.Add(_task);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Palette.Window };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));

            // ---------------- sol: adımlar
            var stepsCard = new CardPanel { Title = "Adımlar", Hint = "gerçek çağrı olaylarından", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
            _stepsScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Palette.Surface };
            _steps = new StepList { Dock = DockStyle.Top };
            _stepsScroll.Controls.Add(_steps);
            NativeTheme.ApplyDarkScrollBars(_stepsScroll);
            stepsCard.Controls.Add(_stepsScroll);

            // "Dosya yayını" satırının hemen altında: çıktı klasörü ve tek tıkla açma
            var publishBar = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = Palette.Surface, Padding = new Padding(0, 8, 0, 4) };
            _openFolderSteps = new FlatButton("Çıktı Klasörünü Aç", FlatButtonStyle.Secondary, IconKind.Folder) { Dock = DockStyle.Right, Height = 32 };
            _openFolderSteps.Width = _openFolderSteps.PreferredWidth();
            _openFolderSteps.Click += (s, e) => RaiseReveal();
            _publishFolder = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 7, 8, 7) };
            publishBar.Controls.Add(_publishFolder);
            publishBar.Controls.Add(_openFolderSteps);
            stepsCard.Controls.Add(publishBar);

            // ---------------- sağ: karar + günlük
            var right = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var decisionCard = new CardPanel { Title = "Nihai karar", Hint = "çekirdeğin kaydı", Dock = DockStyle.Top, Height = 444 };
            var decisionRow = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Palette.Surface };
            _decision = new StatusBadge { Dock = DockStyle.Left, Width = 220, Height = 28 };
            _decisionHint = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface, Padding = new Padding(10, 0, 0, 0) };
            decisionRow.Controls.Add(_decisionHint);
            decisionRow.Controls.Add(_decision);
            _openFolder = new FlatButton("Çıktı Klasörünü Aç", FlatButtonStyle.Primary, IconKind.Folder) { Dock = DockStyle.Right, Height = 30 };
            _openFolder.Width = _openFolder.PreferredWidth();
            _openFolder.Click += (s, e) => RaiseReveal();
            decisionRow.Controls.Add(_openFolder);
            _reasons = new Label { Dock = DockStyle.Top, Height = 66, ForeColor = Palette.Text, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, AutoEllipsis = true, Padding = new Padding(0, 8, 0, 0) };
            _errors = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = Palette.Danger, Font = UiFonts.Small, BackColor = Palette.Surface, AutoEllipsis = true };
            _files = new Label { Dock = DockStyle.Top, Height = 92, ForeColor = Palette.TextMuted, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, AutoEllipsis = true, Padding = new Padding(0, 6, 0, 0) };
            _links = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38, BackColor = Palette.Surface, WrapContents = false };
            AddLink("C# çıktısı", AppPage.CSharpOutput);
            AddLink("Derleme", AppPage.BuildValidation);
            AddLink("Denetim", AppPage.SecurityAudit);
            // "Arayüz Oluştur ve Çalıştır (.exe)": yalnızca PASS sonrası etkin; durum satırı derleme ilerlemesini gösterir
            var appGenRow = new Panel { Dock = DockStyle.Bottom, Height = 76, BackColor = Palette.Surface, Padding = new Padding(0, 6, 0, 2) };
            var appGenButtons = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = Palette.Surface };
            _appGen = new FlatButton(AppGenViewModel.ButtonText, FlatButtonStyle.Primary, IconKind.Play) { Dock = DockStyle.Left, Height = 32 };
            _appGen.Width = _appGen.PreferredWidth();
            _appGen.Click += (s, e) =>
            {
                if (_appGenVm.Enabled && !_appGenState.Busy) AppGenRequested?.Invoke(this, EventArgs.Empty);
                else StatusMessage?.Invoke(this, _appGenState.Busy ? "Arayüz derlemesi sürüyor…" : _appGenVm.Note);
            };
            _appGenFolder = new FlatButton("Klasörde göster", FlatButtonStyle.Secondary, IconKind.Folder) { Dock = DockStyle.Right, Height = 32, Visible = false };
            _appGenFolder.Width = _appGenFolder.PreferredWidth();
            _appGenFolder.Click += (s, e) =>
            {
                if (File.Exists(_appGenState.ExePath))
                    RevealRequested?.Invoke(this, new RevealTargetViewModel { Enabled = true, Folder = Path.GetDirectoryName(_appGenState.ExePath) ?? string.Empty, SelectPath = _appGenState.ExePath });
            };
            _appGenStatus = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface, AutoEllipsis = true, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(0, 5, 0, 0) };
            appGenButtons.Controls.Add(_appGenFolder);
            appGenButtons.Controls.Add(_appGen);
            appGenRow.Controls.Add(_appGenStatus);
            appGenRow.Controls.Add(appGenButtons);
            decisionCard.Controls.Add(_files);
            decisionCard.Controls.Add(_errors);
            decisionCard.Controls.Add(_reasons);
            decisionCard.Controls.Add(decisionRow);
            decisionCard.Controls.Add(_links);
            decisionCard.Controls.Add(appGenRow);

            _log = new CodeView("Ham günlük") { Dock = DockStyle.Fill, MaxChars = 400_000 };
            var save = new FlatButton("Kaydet…", FlatButtonStyle.Ghost) { Height = 32 };
            save.Width = save.PreferredWidth();
            save.Click += (s, e) => SaveLogRequested?.Invoke(this, _log.Content);
            _log.AddBarButton(save);
            _log.Copied += (s, msg) => StatusMessage?.Invoke(this, msg);

            var rspacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window };
            right.Controls.Add(_log);
            right.Controls.Add(rspacer);
            right.Controls.Add(decisionCard);

            grid.Controls.Add(stepsCard, 0, 0);
            grid.Controls.Add(right, 1, 0);

            var spacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window };
            _body.Controls.Add(grid);
            _body.Controls.Add(spacer);
            _body.Controls.Add(summary);

            Controls.Add(_body);
            Controls.Add(_empty);
            _stepsScroll.Resize += (s, e) => _steps.Width = _stepsScroll.ClientSize.Width;
        }

        public event EventHandler<AppPage>? NavigateRequested;
        public event EventHandler<string>? SaveLogRequested;
        public event EventHandler<string>? StatusMessage;

        /// <summary>"Çıktı Klasörünü Aç": Dosya Gezgini'nde açılacak klasör ve seçilecek dosya (App/OutputLocation).</summary>
        public event EventHandler<RevealTargetViewModel>? RevealRequested;

        /// <summary>"Arayüz Oluştur ve Çalıştır (.exe)" tıklandı (uygunluk AppHost'ta eylem anında yeniden denetlenir).</summary>
        public event EventHandler? AppGenRequested;

        /// <summary>Arayüz derlemesinin durumu (AppHost günceller): sürüyor / hazır / hata.</summary>
        public void SetAppGenState(AppGenRunState state)
        {
            _appGenState = state ?? AppGenRunState.Idle;
            ApplyAppGen();
        }

        private void ApplyAppGen()
        {
            _appGen.Enabled = _appGenVm.Enabled && !_appGenState.Busy;
            _appGen.Text = _appGenState.Busy ? "Derleniyor…" : AppGenViewModel.ButtonText;
            _appGenFolder.Visible = !_appGenState.Busy && File.Exists(_appGenState.ExePath);
            if (!string.IsNullOrEmpty(_appGenState.Message))
            {
                _appGenStatus.Text = _appGenState.Message;
                _appGenStatus.ForeColor = _appGenState.IsError ? Palette.Danger : _appGenState.Busy ? Palette.TextMuted : Palette.Success;
            }
            else
            {
                _appGenStatus.Text = _appGenVm.Enabled ? "PASS: onaylı koddan masaüstü uygulaması üretilebilir." : _appGenVm.Note;
                _appGenStatus.ForeColor = Palette.TextFaint;
            }

            _tips.SetToolTip(_appGen, _appGenVm.Note);
            _tips.SetToolTip(_appGenStatus, _appGenStatus.Text + (string.IsNullOrEmpty(_appGenState.ExePath) ? string.Empty : "\n" + _appGenState.ExePath));
        }

        private void RaiseReveal()
        {
            if (_reveal.Enabled) RevealRequested?.Invoke(this, _reveal);
            else StatusMessage?.Invoke(this, _reveal.Note);
        }

        private void AddLink(string text, AppPage page)
        {
            var b = new FlatButton(text, FlatButtonStyle.Secondary) { Height = 30, Margin = new Padding(0, 0, 8, 0) };
            b.Width = b.PreferredWidth() - 6;
            b.Click += (s, e) => NavigateRequested?.Invoke(this, page);
            _links.Controls.Add(b);
        }

        public void Render(WorkflowViewModel vm)
        {
            _empty.Visible = !vm.HasRun;
            _body.Visible = vm.HasRun;
            if (!vm.HasRun) return;

            _task.Text = vm.Task;
            string elapsed = $"{(int)vm.Elapsed.TotalMinutes:00}:{vm.Elapsed.Seconds:00}";
            _meta.Text = $"Süre {elapsed}   ·   Çıktı klasörü: {vm.OutputDirectory}";

            int scroll = _stepsScroll.VerticalScroll.Value;
            _steps.Width = _stepsScroll.ClientSize.Width;
            _steps.SetGroups(vm.Groups);
            if (scroll > 0 && scroll <= _stepsScroll.VerticalScroll.Maximum) _stepsScroll.AutoScrollPosition = new Point(0, scroll);

            if (vm.IsRunning)
            {
                _decision.Set(StatusKind.NotRun, "Karar bekleniyor");
                _decisionHint.Text = "Karar kapısının sonucu işlem bitince gösterilir.";
                _reasons.Text = string.Empty;
            }
            else if (!string.IsNullOrEmpty(vm.DecisionText))
            {
                _decision.Set(vm.DecisionKind, vm.DecisionText);
                _decisionHint.Text = vm.PublishText;
                _reasons.Text = string.Join("\n", vm.DecisionReasons.Take(4)) + (vm.DecisionReasons.Count > 4 ? $"\n… (+{vm.DecisionReasons.Count - 4} gerekçe, Güvenlik Denetimi ekranında)" : string.Empty);
            }
            else
            {
                _decision.Set(StatusKind.NotRun, "Karar yok");
                _decisionHint.Text = "Kalite döngüsü çalışmadı.";
                _reasons.Text = string.Empty;
            }

            _decision.Width = Math.Min(_decision.PreferredWidth(), 260);
            _errors.Text = string.Join("\n", vm.Errors.Where(e => !string.IsNullOrWhiteSpace(e)).Take(2));
            foreach (Control c in _links.Controls) c.Enabled = !vm.IsRunning && !string.IsNullOrEmpty(vm.DecisionText);

            _reveal = vm.Reveal ?? new RevealTargetViewModel();
            _files.Text = vm.FilesText;
            _files.ForeColor = vm.WrittenFiles.Count > 0 ? Palette.Text : Palette.TextMuted;
            _openFolder.Enabled = _reveal.Enabled;
            _openFolderSteps.Enabled = _reveal.Enabled;
            string tip = _reveal.Enabled ? (string.IsNullOrEmpty(_reveal.SelectPath) ? _reveal.Folder : _reveal.SelectPath) : _reveal.Note;
            _tips.SetToolTip(_openFolder, tip);
            _tips.SetToolTip(_openFolderSteps, tip);
            _tips.SetToolTip(_publishFolder, vm.OutputDirectory);

            _appGenVm = vm.AppGen ?? new AppGenViewModel();
            ApplyAppGen();
            _tips.SetToolTip(_files, vm.FilesText);
            _publishFolder.Text = vm.IsRunning ? "Dosya yayını: karar kapısı sonucunu bekliyor" : "Dosya yayını · " + vm.OutputDirectory;
        }

        public void AppendLog(string chunk)
        {
            _log.Append(chunk);
        }

        public void ClearLog()
        {
            _log.Clear();
        }
    }
}
