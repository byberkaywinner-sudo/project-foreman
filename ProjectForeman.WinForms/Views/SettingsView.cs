using System;
using System.Drawing;
using System.Windows.Forms;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.WinForms.Controls;
using ProjectForeman.WinForms.Shell;
using ProjectForeman.WinForms.Theme;

namespace ProjectForeman.WinForms.Views
{
    /// <summary>
    /// Ayarlar: yalnızca çıktı klasörü değiştirilebilir. Model adresi, zaman aşımı, deneme sınırı ve doğrulama adımları
    /// çekirdekte sabittir ve burada salt okunur gösterilir. Bağlantı testi model çağrısı yapmaz (/v1/models).
    /// </summary>
    public sealed class SettingsView : PageView
    {
        private readonly StatusBadge _connBadge;
        private readonly Label _connDetail;
        private readonly FlatButton _test;
        private readonly Label _folderPath;
        private readonly Label _folderMessage;
        private readonly TableLayoutPanel _fixed;
        private readonly Label _fixedNote;
        private readonly TableLayoutPanel _core;
        private readonly Label _settingsPath;
        private readonly Label _historyPath;
        private SettingsViewModel _vm = new SettingsViewModel();

        public SettingsView()
            : base("Ayarlar", "Bağlantı, çıktı klasörü ve çekirdek bilgisi")
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Palette.Window };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

            // ---------------- sol
            var left = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Padding = new Padding(0, 0, 14, 0) };

            var conn = new CardPanel { Title = "LM Studio bağlantısı", Hint = "GET /v1/models · model çağrısı yapmaz", Dock = DockStyle.Top, Height = 170 };
            var connRow = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Palette.Surface };
            _connBadge = new StatusBadge { Dock = DockStyle.Left, Width = 260 };
            _test = new FlatButton("Bağlantıyı test et", FlatButtonStyle.Secondary) { Dock = DockStyle.Right, Height = 32 };
            _test.Width = _test.PreferredWidth();
            _test.Click += (s, e) => TestConnectionRequested?.Invoke(this, EventArgs.Empty);
            connRow.Controls.Add(_connBadge);
            connRow.Controls.Add(_test);
            _connDetail = new Label { Dock = DockStyle.Fill, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface, Padding = new Padding(0, 10, 0, 0) };
            conn.Controls.Add(_connDetail);
            conn.Controls.Add(connRow);

            var folder = new CardPanel { Title = "Çıktı klasörü", Hint = "değiştirilebilir tek ayar", Dock = DockStyle.Top, Height = 176 };
            _folderPath = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = Palette.Text, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, AutoEllipsis = true };
            _folderMessage = new Label { Dock = DockStyle.Top, Height = 38, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface };
            var folderButtons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, BackColor = Palette.Surface, WrapContents = false };
            var change = new FlatButton("Değiştir…", FlatButtonStyle.Secondary, IconKind.Folder) { Height = 32, Margin = new Padding(0, 0, 8, 0) };
            change.Width = change.PreferredWidth();
            change.Click += (s, e) => ChooseFolderRequested?.Invoke(this, EventArgs.Empty);
            var open = new FlatButton("Klasörü aç", FlatButtonStyle.Ghost) { Height = 32 };
            open.Width = open.PreferredWidth();
            open.Click += (s, e) => OpenFolderRequested?.Invoke(this, _vm.OutputFolder.Path);
            folderButtons.Controls.Add(change);
            folderButtons.Controls.Add(open);
            folder.Controls.Add(folderButtons);
            folder.Controls.Add(_folderMessage);
            folder.Controls.Add(_folderPath);

            var filesCard = new CardPanel { Title = "Veri dosyaları", Hint = "arayüze ait", Dock = DockStyle.Fill };
            var filesBox = new Panel { Dock = DockStyle.Top, Height = 104, BackColor = Palette.Surface };
            _historyPath = PathLabel();
            _settingsPath = PathLabel();
            filesBox.Controls.Add(_historyPath);
            filesBox.Controls.Add(KeyLabel("Çalıştırma geçmişi"));
            filesBox.Controls.Add(_settingsPath);
            filesBox.Controls.Add(KeyLabel("Ayar dosyası"));
            var filesNote = new Label { Dock = DockStyle.Bottom, Height = 52, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface,
                Text = "Üretilen kod ve Security_Audit_Report.md yalnızca çekirdek tarafından, çıktı klasörüne yazılır. Arayüz bu dosyaları yalnızca okur." };
            filesCard.Controls.Add(filesBox);
            filesCard.Controls.Add(filesNote);

            left.Controls.Add(filesCard);
            left.Controls.Add(Spacer());
            left.Controls.Add(folder);
            left.Controls.Add(Spacer());
            left.Controls.Add(conn);

            // ---------------- sağ
            var right = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window };
            var fixedCard = new CardPanel { Title = "Sabit çalıştırma değerleri", Hint = "salt okunur", Dock = DockStyle.Top, Height = 270 };
            _fixed = NewTable();
            _fixedNote = new Label { Dock = DockStyle.Bottom, Height = 58, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface };
            fixedCard.Controls.Add(_fixed);
            fixedCard.Controls.Add(_fixedNote);

            var coreCard = new CardPanel { Title = "Çekirdek", Hint = "ProjectForeman/Program.cs", Dock = DockStyle.Fill };
            _core = NewTable();
            coreCard.Controls.Add(_core);

            right.Controls.Add(coreCard);
            right.Controls.Add(Spacer());
            right.Controls.Add(fixedCard);

            root.Controls.Add(left, 0, 0);
            root.Controls.Add(right, 1, 0);
            Controls.Add(root);
        }

        public event EventHandler? TestConnectionRequested;
        public event EventHandler? ChooseFolderRequested;
        public event EventHandler<string>? OpenFolderRequested;

        private static Panel Spacer()
        {
            return new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window };
        }

        private static Label KeyLabel(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Top, Height = 20, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface };
        }

        private static Label PathLabel()
        {
            return new Label { Dock = DockStyle.Top, Height = 30, ForeColor = Palette.TextMuted, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, AutoEllipsis = true };
        }

        private static TableLayoutPanel NewTable()
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, BackColor = Palette.Surface };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150f));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            return t;
        }

        private static void Row(TableLayoutPanel t, string key, string value, Color? color = null, bool mono = false)
        {
            t.Controls.Add(new Label { Text = key, AutoSize = true, ForeColor = Palette.TextFaint, Font = UiFonts.Small, Margin = new Padding(0, 6, 8, 6), BackColor = Palette.Surface });
            t.Controls.Add(new Label { Text = value, AutoSize = true, ForeColor = color ?? Palette.Text, Font = mono ? UiFonts.CodeSmall : UiFonts.Small, Margin = new Padding(0, 6, 0, 6), BackColor = Palette.Surface, MaximumSize = new Size(420, 0) });
        }

        public void Render(SettingsViewModel vm)
        {
            _vm = vm ?? new SettingsViewModel();
            SetFolder(_vm.OutputFolder);

            _fixed.SuspendLayout();
            _fixed.Controls.Clear();
            Row(_fixed, "Model uç noktası", _vm.Conditions.Endpoint, mono: true);
            Row(_fixed, "Model / sıcaklık", $"{_vm.Conditions.Model} · {_vm.Conditions.Temperature}");
            Row(_fixed, "Zaman aşımı", _vm.Conditions.Timeout);
            Row(_fixed, "Kalite döngüsü", _vm.Conditions.MaxAttempts);
            Row(_fixed, "BuildValidator", "Her zaman açık (kapatılamaz)", Palette.Success);
            Row(_fixed, "SAST + karar kapısı", "Her zaman açık · fail-closed", Palette.Success);
            Row(_fixed, "İptal", "Desteklenmiyor (çekirdekte iptal yok)", Palette.TextMuted);
            _fixed.ResumeLayout(true);
            _fixedNote.Text = _vm.FixedValuesNote;

            _core.SuspendLayout();
            _core.Controls.Clear();
            Row(_core, "Sürüm", _vm.Conditions.CoreLabel, _vm.CoreIsExpected ? (Color?)null : Palette.Danger);
            Row(_core, "SHA-256", _vm.CoreSha256, _vm.CoreIsExpected ? Palette.TextMuted : Palette.Danger, mono: true);
            if (!_vm.CoreIsExpected) Row(_core, "Beklenen", _vm.CoreExpectedSha256, Palette.TextMuted, mono: true);
            Row(_core, "BuildValidator", _vm.HasBuildValidator ? "Var" : "YOK", _vm.HasBuildValidator ? Palette.Success : Palette.Danger);
            Row(_core, "A paketi görev aktarımı", _vm.HasPromptAPackage ? "Var" : "YOK", _vm.HasPromptAPackage ? Palette.Success : Palette.Danger);
            _core.ResumeLayout(true);

            _settingsPath.Text = _vm.SettingsPath;
            _historyPath.Text = _vm.HistoryPath;
        }

        public void SetFolder(OutputFolderViewModel vm)
        {
            _vm.OutputFolder = vm ?? new OutputFolderViewModel();
            _folderPath.Text = string.IsNullOrEmpty(_vm.OutputFolder.Path) ? "—" : _vm.OutputFolder.Path;
            _folderMessage.Text = _vm.OutputFolder.Message;
            _folderMessage.ForeColor = _vm.OutputFolder.IsValid ? Palette.TextMuted : Palette.Danger;
        }

        public void SetConnection(ConnectionViewModel vm, bool testing)
        {
            StatusKind k = vm.State == ConnectionState.Connected ? StatusKind.Success : vm.State == ConnectionState.Unreachable ? StatusKind.Danger : vm.State == ConnectionState.Checking ? StatusKind.Running : StatusKind.NotRun;
            _connBadge.Set(k, vm.Text);
            _connBadge.Width = Math.Min(_connBadge.PreferredWidth(), 320);
            _connDetail.Text = string.IsNullOrEmpty(vm.Detail) ? "Uç nokta: http://localhost:1234/v1/models" : vm.Detail;
            _test.Enabled = !testing;
        }
    }
}
