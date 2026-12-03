using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using ProjectForeman.App.AppGen;
using ProjectForeman.App.History;
using ProjectForeman.App.Logging;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Presentation;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.App.Settings;
using ProjectForeman.WinForms.Shell;
using ProjectForeman.WinForms.Views;

namespace ProjectForeman.WinForms.Services
{
    /// <summary>
    /// Arayüzün yapıştırıcısı: ekranları kabuğa bağlar, ayarları yükler, App katmanını çağırır.
    /// İş mantığı içermez; pipeline'a yalnızca ProjectForeman.App üzerinden erişilir.
    /// </summary>
    public sealed class AppHost
    {
        private readonly ShellForm _shell;
        private readonly ConsoleCapture _capture = new ConsoleCapture();
        private readonly RunCoordinator _controller;
        private readonly NewTaskView _newTask = new NewTaskView();
        private readonly WorkflowView _workflow = new WorkflowView();
        private readonly CodeOutputView _csharp = new CodeOutputView(CodeKind.CSharp);
        private readonly CodeOutputView _sql = new CodeOutputView(CodeKind.Sql);
        private readonly BuildValidationView _build = new BuildValidationView();
        private readonly SecurityAuditView _audit = new SecurityAuditView();
        private readonly DashboardView _dashboard = new DashboardView();
        private readonly SettingsView _settings = new SettingsView();
        private readonly GeneratedAppBuilder _appBuilder = new GeneratedAppBuilder();
        private AppGenRunState _appGenState = AppGenRunState.Idle;
        private RunSession? _appGenSession;
        private readonly string _historyPath = AppSettings.DefaultHistoryPath();
        private bool _probing;
        private readonly string _startupFolderNotice;
        private object? _renderedOutputsFor;
        private readonly Timer _logPump = new Timer { Interval = 150 };
        private readonly Timer _tick = new Timer { Interval = 1000 };
        private ConnectionViewModel _connection = new ConnectionViewModel();

        public AppHost(ShellForm shell)
        {
            _shell = shell ?? throw new ArgumentNullException(nameof(shell));
            SettingsPath = AppSettings.DefaultSettingsPath();
            Settings = AppSettings.Load(SettingsPath);

            // Çıktı klasörü güvenlik kuralına göre çözülür (kural gevşetilmez); değiştiyse kullanıcıya nedeni gösterilir
            OutputDirectoryResolution resolved = AppSettings.ResolveOutputDirectory(Settings.OutputDirectory);
            Settings.OutputDirectory = resolved.Path;
            _startupFolderNotice = resolved.Reason;

            // Çekirdeğin konsol çıktısı yalnızca "Ham günlük" paneli için yakalanır (durum bilgisi olaylardan gelir)
            Console.SetOut(_capture);
            _controller = new RunCoordinator(_capture, new RunHistoryStore(_historyPath));
            _controller.Changed += (s, e) => RenderRun();
            _controller.HistoryError += (s, msg) => _shell.ShowToast(msg);

            _shell.RegisterPage(AppPage.Dashboard, _dashboard);
            _shell.RegisterPage(AppPage.NewTask, _newTask);
            _shell.RegisterPage(AppPage.Workflow, _workflow);
            _shell.RegisterPage(AppPage.CSharpOutput, _csharp);
            _shell.RegisterPage(AppPage.SqlOutput, _sql);
            _shell.RegisterPage(AppPage.BuildValidation, _build);
            _shell.RegisterPage(AppPage.SecurityAudit, _audit);
            _shell.RegisterPage(AppPage.Settings, _settings);

            WireNewTask();
            WireWorkflow();
            _csharp.StatusMessage += (s, msg) => _shell.ShowToast(msg);
            _sql.StatusMessage += (s, msg) => _shell.ShowToast(msg);
            _csharp.RevealRequested += (s, target) => Reveal(target);
            _csharp.AppGenRequested += async (s, e) => await GenerateAppAsync();
            _sql.RevealRequested += (s, target) => Reveal(target);
            _audit.StatusMessage += (s, msg) => _shell.ShowToast(msg);
            _audit.OpenFolderRequested += (s, path) => OpenFolder(string.IsNullOrEmpty(path) ? Settings.OutputDirectory : (Path.GetDirectoryName(path) ?? Settings.OutputDirectory));
            _audit.ReloadRequested += (s, e) => _audit.Render(AuditPresenter.Security(_controller.Current));
            RenderOutputs();
            _dashboard.Refreshing += (s, e) => RenderDashboard();
            _settings.Render(DashboardPresenter.Settings(Settings.OutputDirectory, SettingsPath, _historyPath));
            _settings.SetConnection(_connection, false);
            _settings.TestConnectionRequested += async (s, e) => await CheckConnectionAsync();
            _settings.ChooseFolderRequested += (s, e) => ChooseFolder();
            _settings.OpenFolderRequested += (s, path) => OpenFolder(path);

            _logPump.Tick += (s, e) =>
            {
                string chunk = _capture.Drain();
                if (chunk.Length > 0) _workflow.AppendLog(chunk);
            };
            _logPump.Start();
            _tick.Tick += (s, e) => { if (_controller.IsRunning) RenderRun(); };
            _tick.Start();

            _shell.ConfirmClose = ConfirmClose;
            _shell.SetCoreVersion(ShellPresenter.CoreVersion());
            _shell.Shown += async (s, e) =>
            {
                if (!string.IsNullOrEmpty(_startupFolderNotice))
                {
                    MessageBox.Show(_shell, _startupFolderNotice, "Çıktı klasörü", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }

                await CheckConnectionAsync();
            };
            _shell.FormClosed += (s, e) => { _logPump.Dispose(); _tick.Dispose(); };
            _workflow.Render(WorkflowPresenter.Empty());
            _shell.Navigate(AppPage.Dashboard);
        }

        public AppSettings Settings { get; }
        public string SettingsPath { get; }

        // ------------------------------------------------------------------ Yeni Görev

        private void WireNewTask()
        {
            _newTask.CanRunRule = (task, folder, running) => TaskPresenter.CanRun(task, folder, running || _controller.IsRunning);
            _newTask.SetConditions(TaskPresenter.RunConditions());
            _newTask.SetFolder(TaskPresenter.OutputFolder(Settings.OutputDirectory));
            _newTask.StartRequested += async (s, task) => await StartRunAsync(task);
            _newTask.ChooseFolderRequested += (s, e) => ChooseFolder();
            _newTask.OpenFolderRequested += (s, path) => OpenFolder(path);
        }

        private void ChooseFolder()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Üretilen dosyaların ve denetim raporunun yazılacağı klasör (proje klasörlerinin dışında)", ShowNewFolderButton = true })
            {
                if (Directory.Exists(Settings.OutputDirectory)) dlg.SelectedPath = Settings.OutputDirectory;
                if (dlg.ShowDialog(_shell) != DialogResult.OK) return;
                OutputFolderViewModel vm = TaskPresenter.OutputFolder(dlg.SelectedPath);
                _newTask.SetFolder(vm);
                _settings.SetFolder(vm);
                if (!vm.IsValid) return;
                Settings.OutputDirectory = vm.Path;
                try
                {
                    Settings.Save(SettingsPath);
                }
                catch (Exception ex)
                {
                    _shell.ShowToast("Ayar kaydedilemedi: " + ex.Message);
                }
            }
        }

        private void OpenFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                _shell.ShowToast("Klasör henüz yok; ilk çalıştırmada oluşturulur.");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _shell.ShowToast("Klasör açılamadı: " + ex.Message);
            }
        }

        private async Task StartRunAsync(string task)
        {
            if (_controller.IsRunning) return;
            _workflow.ClearLog();
            _newTask.SetRunning(true);
            _shell.Navigate(AppPage.Workflow);
            try
            {
                RunOutcome? outcome = await _controller.StartAsync(task, Settings.OutputDirectory);
                if (outcome != null && outcome.Status != RunStatus.Completed && outcome.Status != RunStatus.ForemanFailed && outcome.Status != RunStatus.PlannerFailed)
                {
                    _shell.ShowToast(outcome.ErrorMessage);
                }
            }
            finally
            {
                _newTask.SetRunning(false);
                RenderDashboard();
                string rest = _capture.Drain();
                if (rest.Length > 0) _workflow.AppendLog(rest);
                RenderRun();
            }
        }

        // ------------------------------------------------------------------ Ajan Akışı

        private void WireWorkflow()
        {
            _workflow.NavigateRequested += (s, page) => _shell.Navigate(page);
            _workflow.StatusMessage += (s, msg) => _shell.ShowToast(msg);
            _workflow.SaveLogRequested += (s, text) => SaveLog(text);
            _workflow.RevealRequested += (s, target) => Reveal(target);
            _workflow.AppGenRequested += async (s, e) => await GenerateAppAsync();
        }

        // ------------------------------------------------------------------ Arayüz Oluştur ve Çalıştır (.exe)

        /// <summary>
        /// Yalnızca çekirdekten PASS almış görev için: kullanıcı onayı → GeneratedAppBuilder (Roslyn + proje + dotnet build -c Release)
        /// → başarılıysa GeneratedApp.exe'yi başlatır. Uygunluk düğme durumuna güvenilmeden eylem anında yeniden denetlenir.
        /// </summary>
        private async Task GenerateAppAsync()
        {
            RunSession? session = _controller.Current;
            if (_appBuilder.IsBusy)
            {
                _shell.ShowToast("Arayüz derlemesi zaten sürüyor.");
                return;
            }

            AppGenEligibility eligibility = GeneratedAppEligibility.Check(session);
            if (!eligibility.Ok)
            {
                _shell.ShowToast(eligibility.Reason);
                return;
            }

            DialogResult answer = MessageBox.Show(_shell,
                "Karar kapısından PASS almış Generated_Library.cs kodu yeni bir .NET 8 Windows Forms projesine sarılacak, " +
                "\"dotnet build -c Release\" ile derlenecek ve oluşan GeneratedApp.exe bu bilgisayarda başlatılacak.\n\n" +
                "Proje klasörü: " + Path.Combine(eligibility.OutputDirectory, GeneratedAppProjectWriter.PackageFolderName) + "\\…\n" +
                "Not: Uygulama, model tarafından üretilen (ve denetimden geçen) kodu çalıştırır. Bu özellik .NET 8 SDK gerektirir.\n\nDevam edilsin mi?",
                AppGenPresenter.ButtonText, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (answer != DialogResult.Yes) return;

            _appGenSession = session;
            SetAppGenState(new AppGenRunState { Busy = true, Message = "Hazırlanıyor…" });
            var progress = new Progress<string>(line =>
            {
                if (!_appBuilder.IsBusy || string.IsNullOrWhiteSpace(line)) return;
                string shown = line.Trim();
                SetAppGenState(new AppGenRunState { Busy = true, Message = shown.Length > 160 ? shown.Substring(0, 157) + "…" : shown });
            });

            GeneratedAppResult result = await _appBuilder.BuildAsync(session, progress);
            if (result.Ok && File.Exists(result.ExePath))
            {
                string started;
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = result.ExePath, WorkingDirectory = Path.GetDirectoryName(result.ExePath) ?? string.Empty, UseShellExecute = true });
                    started = "GeneratedApp.exe başlatıldı";
                }
                catch (Exception ex)
                {
                    started = "GeneratedApp.exe oluşturuldu ama başlatılamadı (" + ex.Message + ")";
                }

                string msg = $"{started} · {result.TypeCount} sınıf, {result.MethodCount} işlem · {result.Duration.TotalSeconds:0} sn\n{result.ExePath}";
                SetAppGenState(new AppGenRunState { Message = msg, ExePath = result.ExePath });
                _shell.ShowToast(started + ".");
            }
            else
            {
                SetAppGenState(new AppGenRunState { IsError = true, Message = result.Message });
                string tail = result.BuildTail.Count > 0 ? "\n\nSon satırlar:\n" + string.Join("\n", result.BuildTail) : string.Empty;
                MessageBox.Show(_shell, result.Message + tail, AppGenPresenter.ButtonText, MessageBoxButtons.OK,
                    result.NotEligible ? MessageBoxIcon.Information : MessageBoxIcon.Error);
            }
        }

        private void SetAppGenState(AppGenRunState state)
        {
            _appGenState = state;
            _workflow.SetAppGenState(state);
            _csharp.SetAppGenState(state);
        }

        /// <summary>Çıktı klasörünü Dosya Gezgini'nde açar; dosya varsa seçili gösterir (yalnızca açar, dosyaya dokunmaz).</summary>
        private void Reveal(RevealTargetViewModel target)
        {
            if (target == null || !target.Enabled)
            {
                _shell.ShowToast(target?.Note ?? "Açılacak klasör yok.");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = OutputLocation.ExplorerArguments(target), UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _shell.ShowToast("Klasör açılamadı: " + ex.Message);
            }
        }

        private void SaveLog(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                _shell.ShowToast("Kaydedilecek günlük yok.");
                return;
            }

            using (var dlg = new SaveFileDialog { Filter = "Günlük dosyası (*.log)|*.log|Metin (*.txt)|*.txt", FileName = $"foreman_{DateTime.Now:yyyyMMdd_HHmmss}.log", OverwritePrompt = true })
            {
                if (Directory.Exists(Settings.OutputDirectory)) dlg.InitialDirectory = Settings.OutputDirectory;
                if (dlg.ShowDialog(_shell) != DialogResult.OK) return;
                (bool ok, string message) = RunLogWriter.Save(dlg.FileName, _capture.GetAllText().Length > 0 ? _capture.GetAllText() : text);
                _shell.ShowToast(message);
            }
        }

        private void RenderRun()
        {
            RunSession? session = _controller.Current;
            if (session == null) return;
            _workflow.Render(WorkflowPresenter.Build(session, DateTime.UtcNow));
            _shell.SetRunBadge(WorkflowPresenter.Badge(session));
            _newTask.RefreshState();
            RenderOutputs();
        }

        /// <summary>Çıktı ekranları yalnızca oturum veya sonucu değiştiğinde yeniden çizilir (kaydırma konumu korunur).</summary>
        private void RenderOutputs()
        {
            RunSession? session = _controller.Current;
            object key = (object?)session?.Outcome ?? (object?)session ?? this;
            if (ReferenceEquals(key, _renderedOutputsFor)) return;
            _renderedOutputsFor = key;
            // Yeni görevde önceki arayüz derlemesinin sonucu gösterilmez (sürüyorsa bitene kadar korunur)
            if (!_appBuilder.IsBusy && !ReferenceEquals(session, _appGenSession) && (_appGenState.Busy || _appGenState.Message.Length > 0))
            {
                SetAppGenState(AppGenRunState.Idle);
            }

            _csharp.Render(OutputPresenter.Build(session, CodeKind.CSharp));
            _sql.Render(OutputPresenter.Build(session, CodeKind.Sql));
            _build.Render(AuditPresenter.Build(session));
            _audit.Render(AuditPresenter.Security(session));
        }

        private bool ConfirmClose()
        {
            if (_appBuilder.IsBusy)
            {
                DialogResult b = MessageBox.Show(_shell, "Arayüz derlemesi (dotnet build) sürüyor. Şimdi kapatırsanız GeneratedApp.exe başlatılmaz.\n\nYine de kapatılsın mı?",
                    "Project Foreman", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (b != DialogResult.Yes) return false;
            }

            if (!_controller.IsRunning) return true;
            DialogResult r = MessageBox.Show(_shell,
                "Bir görev çalışıyor ve iptal edilemez.\n\nŞimdi kapatırsanız çalıştırma yarıda kalır: denetim raporu ve onaylı dosyalar yazılmayabilir.\n\nYine de kapatılsın mı?",
                "Project Foreman", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            return r == DialogResult.Yes;
        }

        // ------------------------------------------------------------------ bağlantı

        public async Task CheckConnectionAsync()
        {
            if (_probing) return;
            _probing = true;
            try
            {
                _connection = ShellPresenter.Checking();
                _shell.SetConnection(_connection);
                _settings.SetConnection(_connection, true);
                ProbeResult r = await LmStudioProbe.CheckAsync(CoreInfo.ModelsEndpoint, TimeSpan.FromSeconds(5));
                if (_shell.IsDisposed) return;
                _connection = ShellPresenter.Connection(r);
                _shell.SetConnection(_connection);
                _newTask.SetConnection(_connection);
                _settings.SetConnection(_connection, false);
            }
            finally
            {
                _probing = false;
            }
        }

        private void RenderDashboard()
        {
            HistoryLoadResult h;
            try
            {
                h = _controller.History.Load();
            }
            catch (Exception ex)
            {
                h = new HistoryLoadResult();
                _shell.ShowToast("Çalıştırma geçmişi okunamadı: " + ex.Message);
            }

            _dashboard.Render(DashboardPresenter.Build(h, _historyPath));
        }
    }
}
