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
    /// Yeni Görev ekranı: görev metni, çıktı klasörü ve salt okunur çalıştırma koşulları.
    /// Ekran yalnızca istek üretir (StartRequested); çalıştırmayı AppHost/RunController yapar.
    /// </summary>
    public sealed class NewTaskView : PageView
    {
        private readonly TextBox _task;
        private readonly Label _counter;
        private readonly Label _folderPath;
        private readonly Label _folderMessage;
        private readonly FlatButton _run;
        private readonly Label _runReason;
        private readonly Label _connection;
        private readonly TableLayoutPanel _conditions;
        private OutputFolderViewModel _folder = new OutputFolderViewModel();
        private bool _running;

        public NewTaskView()
            : base("Yeni Görev", "Doğal dilde bir yazılım görevi tanımlayın; ajanlar planlar, üretir ve doğrular")
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Palette.Window, Padding = new Padding(0) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));

            // ---------------- sol: görev
            var left = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Padding = new Padding(0, 0, 14, 0) };

            var taskCard = new CardPanel { Title = "Görev", Hint = "Foreman'a gönderilecek metin", Dock = DockStyle.Fill };
            _task = new TextBox
            {
                Multiline = true,
                BorderStyle = BorderStyle.None,
                Font = new Font(UiFonts.UiFamily, 11.5f),
                ScrollBars = ScrollBars.Vertical,
                AcceptsReturn = true,
                MaxLength = 4000
            };
            NativeTheme.ApplyDarkScrollBars(_task);
            _task.TextChanged += (s, e) => UpdateState();
            var frame = new InputFrame(_task) { Dock = DockStyle.Fill };

            var samples = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, BackColor = Palette.Surface, Padding = new Padding(0, 10, 0, 0), WrapContents = false };
            samples.Controls.Add(new Label { Text = "Örnek görevler:", AutoSize = true, ForeColor = Palette.TextFaint, Font = UiFonts.Small, Margin = new Padding(0, 9, 8, 0), BackColor = Palette.Surface });
            foreach (SampleTaskViewModel st in SampleTasks.All)
            {
                var b = new FlatButton(st.Label, FlatButtonStyle.Secondary) { Height = 30, Margin = new Padding(0, 0, 8, 0) };
                b.Width = b.PreferredWidth() - 8;
                string text = st.Text;
                b.Click += (s, e) => { _task.Text = text; _task.Focus(); _task.SelectionStart = _task.TextLength; };
                samples.Controls.Add(b);
            }

            _counter = new Label { Dock = DockStyle.Bottom, Height = 22, TextAlign = ContentAlignment.MiddleRight, ForeColor = Palette.TextFaint, Font = UiFonts.Small, BackColor = Palette.Surface };
            taskCard.Controls.Add(frame);
            taskCard.Controls.Add(_counter);
            taskCard.Controls.Add(samples);

            var actionCard = new CardPanel { Dock = DockStyle.Bottom, Height = 92, Padding = new Padding(18, 18, 18, 18) };
            _run = new FlatButton("Görevi çalıştır", FlatButtonStyle.Primary, IconKind.Play) { Dock = DockStyle.Right, Width = 190, Height = 44 };
            _run.Click += (s, e) => RequestStart();
            _runReason = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Palette.TextMuted, Font = UiFonts.Body, BackColor = Palette.Surface };
            actionCard.Controls.Add(_runReason);
            actionCard.Controls.Add(_run);

            var spacer = new Panel { Dock = DockStyle.Bottom, Height = 14, BackColor = Palette.Window };
            left.Controls.Add(taskCard);
            left.Controls.Add(spacer);
            left.Controls.Add(actionCard);

            // ---------------- sağ: klasör + koşullar
            var right = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Window, Padding = new Padding(0) };

            var folderCard = new CardPanel { Title = "Çıktı klasörü", Dock = DockStyle.Top, Height = 176 };
            _folderPath = new Label { Dock = DockStyle.Top, Height = 44, ForeColor = Palette.Text, Font = UiFonts.CodeSmall, BackColor = Palette.Surface, AutoEllipsis = true };
            _folderMessage = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface };
            var folderButtons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, BackColor = Palette.Surface, WrapContents = false };
            var change = new FlatButton("Değiştir…", FlatButtonStyle.Secondary, IconKind.Folder) { Height = 32, Margin = new Padding(0, 0, 8, 0) };
            change.Width = change.PreferredWidth();
            change.Click += (s, e) => ChooseFolderRequested?.Invoke(this, EventArgs.Empty);
            var open = new FlatButton("Klasörü aç", FlatButtonStyle.Ghost) { Height = 32 };
            open.Width = open.PreferredWidth();
            open.Click += (s, e) => OpenFolderRequested?.Invoke(this, _folder.Path);
            folderButtons.Controls.Add(change);
            folderButtons.Controls.Add(open);
            folderCard.Controls.Add(folderButtons);
            folderCard.Controls.Add(_folderMessage);
            folderCard.Controls.Add(_folderPath);

            var condCard = new CardPanel { Title = "Çalıştırma koşulları", Hint = "çekirdekte sabit · salt okunur", Dock = DockStyle.Fill };
            _conditions = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, BackColor = Palette.Surface };
            _conditions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130f));
            _conditions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _connection = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = Palette.TextMuted, Font = UiFonts.Small, BackColor = Palette.Surface, Padding = new Padding(0, 8, 0, 0) };
            var note = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = Palette.TextFaint,
                Font = UiFonts.Small,
                BackColor = Palette.Surface,
                Padding = new Padding(0, 10, 0, 0),
                Text = "BuildValidator, SAST ve karar kapısı her çalıştırmada zorunludur ve arayüzden kapatılamaz. " +
                       "Dosyalar yalnızca nihai karar PASS ise yazılır; denetim raporu her sonuçta eklenir.\n\n" +
                       "Çalışan bir görev iptal edilemez (çekirdekte iptal desteği yoktur); tamamlanmasını bekleyin."
            };
            condCard.Controls.Add(note);
            condCard.Controls.Add(_connection);
            condCard.Controls.Add(_conditions);

            var rspacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Palette.Window };
            right.Controls.Add(condCard);
            right.Controls.Add(rspacer);
            right.Controls.Add(folderCard);

            root.Controls.Add(left, 0, 0);
            root.Controls.Add(right, 1, 0);
            Controls.Add(root);
            UpdateState();
        }

        public event EventHandler<string>? StartRequested;
        public event EventHandler? ChooseFolderRequested;
        public event EventHandler<string>? OpenFolderRequested;

        /// <summary>Ön koşulları değerlendiren dış kural (App.TaskPresenter.CanRun).</summary>
        public Func<string, OutputFolderViewModel, bool, (bool CanRun, string Reason)>? CanRunRule { get; set; }

        public string TaskText
        {
            get { return _task.Text; }
        }

        public void SetConditions(RunConditionsViewModel vm)
        {
            _conditions.SuspendLayout();
            _conditions.Controls.Clear();
            AddCondition("Model uç noktası", vm.Endpoint);
            AddCondition("Model", $"{vm.Model} · temperature {vm.Temperature}");
            AddCondition("Zaman aşımı", vm.Timeout);
            AddCondition("Kalite döngüsü", vm.MaxAttempts);
            AddCondition("Çekirdek", vm.CoreLabel, vm.CoreIsExpected ? (Color?)null : Palette.Danger);
            _conditions.ResumeLayout(true);
        }

        private void AddCondition(string key, string value, Color? valueColor = null)
        {
            _conditions.Controls.Add(new Label { Text = key, AutoSize = true, ForeColor = Palette.TextFaint, Font = UiFonts.Small, Margin = new Padding(0, 5, 8, 5), BackColor = Palette.Surface });
            _conditions.Controls.Add(new Label { Text = value, AutoSize = true, ForeColor = valueColor ?? Palette.Text, Font = UiFonts.Small, Margin = new Padding(0, 5, 0, 5), BackColor = Palette.Surface, MaximumSize = new Size(360, 0) });
        }

        public void SetFolder(OutputFolderViewModel vm)
        {
            _folder = vm ?? new OutputFolderViewModel();
            _folderPath.Text = string.IsNullOrEmpty(_folder.Path) ? "—" : _folder.Path;
            _folderMessage.Text = _folder.Message;
            _folderMessage.ForeColor = _folder.IsValid ? Palette.TextMuted : Palette.Danger;
            UpdateState();
        }

        public void SetConnection(ConnectionViewModel vm)
        {
            Color c = vm.State == ConnectionState.Connected ? Palette.Success : vm.State == ConnectionState.Unreachable ? Palette.Warning : Palette.TextMuted;
            _connection.ForeColor = c;
            _connection.Text = vm.State == ConnectionState.Unreachable
                ? vm.Text + " — görev çalıştırılabilir ama ajan adımları hata verir (Main ile aynı davranış)."
                : vm.Text;
        }

        public void SetRunning(bool running)
        {
            _running = running;
            _task.ReadOnly = running;
            UpdateState();
        }

        private void UpdateState()
        {
            _counter.Text = $"{_task.TextLength} / {_task.MaxLength}";
            (bool ok, string reason) = CanRunRule != null ? CanRunRule(_task.Text, _folder, _running) : (false, "Hazırlanıyor…");
            _run.Enabled = ok;
            _runReason.Text = ok ? "Görev Foreman → Planner → kalite döngüsü sırasıyla çalışır." : reason;
            _runReason.ForeColor = ok ? Palette.TextMuted : (_running ? Palette.Running : Palette.TextMuted);
        }

        public void RefreshState()
        {
            UpdateState();
        }

        private void RequestStart()
        {
            (bool ok, string _) = CanRunRule != null ? CanRunRule(_task.Text, _folder, _running) : (false, string.Empty);
            if (!ok) return;
            StartRequested?.Invoke(this, _task.Text);
        }

        public override void OnShown()
        {
            if (!_running) _task.Focus();
        }
    }
}
