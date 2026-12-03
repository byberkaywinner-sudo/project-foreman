using System;
using System.Threading.Tasks;
using ProjectForeman.App.Events;
using ProjectForeman.App.History;
using ProjectForeman.App.Logging;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Settings;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Arayüzün tek bir çalıştırmayı yönetmesi için (WinForms'tan bağımsız; ForemanAppTests ile test edilir):
    /// - Orkestratör Task.Run ile arka planda çalışır (SAST ve Roslyn derlemesi senkron; arayüz iş parçacığı kilitlenmez).
    /// - Olaylar arayüz iş parçacığında oluşturulan Progress&lt;T&gt; ile arayüze taşınır.
    /// - Aynı anda tek çalıştırma; iptal yok (çekirdekte iptal desteği bulunmuyor).
    /// </summary>
    public sealed class RunCoordinator
    {
        private readonly ConsoleCapture _capture;
        private readonly RunHistoryStore _history;

        private readonly Func<ForemanAgents> _agentFactory;

        /// <param name="agentFactory">Test için; arayüz varsayılanı (gerçek ajanlar) kullanır.</param>
        public RunCoordinator(ConsoleCapture capture, RunHistoryStore history, Func<ForemanAgents>? agentFactory = null)
        {
            _capture = capture ?? throw new ArgumentNullException(nameof(capture));
            _history = history ?? throw new ArgumentNullException(nameof(history));
            _agentFactory = agentFactory ?? ForemanAgents.CreateDefault;
        }

        public RunSession? Current { get; private set; }

        public bool IsRunning
        {
            get { return (Current != null && !Current.IsFinished) || ForemanOrchestrator.IsRunning; }
        }

        /// <summary>Olay geldiğinde, çalıştırma başladığında ve bittiğinde (arayüz iş parçacığında).</summary>
        public event EventHandler? Changed;

        /// <summary>Geçmiş kaydı yazılamadığında (çalıştırma sonucu etkilenmez).</summary>
        public event EventHandler<string>? HistoryError;

        public RunHistoryStore History
        {
            get { return _history; }
        }

        /// <summary>
        /// Arayüz iş parçacığından çağrılmalıdır (Progress bağlamı orada yakalanır). Zaten bir çalıştırma varsa null döner
        /// ve hiçbir şey başlatmaz.
        /// </summary>
        public async Task<RunOutcome?> StartAsync(string task, string outputDirectory)
        {
            if (IsRunning) return null;

            _capture.Reset();
            var session = new RunSession(task, outputDirectory);
            Current = session;
            var progress = new Progress<PipelineEvent>(e =>
            {
                session.Add(e);
                Changed?.Invoke(this, EventArgs.Empty);
            });
            Changed?.Invoke(this, EventArgs.Empty);

            var orchestrator = new ForemanOrchestrator(_agentFactory());
            RunOutcome outcome;
            try
            {
                outcome = await Task.Run(() => orchestrator.RunAsync(task, outputDirectory, progress));
            }
            catch (Exception ex)
            {
                // Orkestratör istisnaları kendisi yakalar; buraya yalnızca beklenmeyen altyapı hataları düşer.
                outcome = new RunOutcome((task ?? string.Empty).Trim(), outputDirectory) { Status = RunStatus.Crashed, ErrorMessage = ex.GetType().Name + ": " + ex.Message };
            }

            session.Complete(outcome);
            if (outcome.Status != RunStatus.Busy)
            {
                try
                {
                    _history.Append(RunHistoryEntry.From(outcome, CoreInfo.ProgramSha256));
                }
                catch (Exception ex)
                {
                    HistoryError?.Invoke(this, "Çalıştırma geçmişi kaydedilemedi: " + ex.Message);
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return outcome;
        }
    }
}
