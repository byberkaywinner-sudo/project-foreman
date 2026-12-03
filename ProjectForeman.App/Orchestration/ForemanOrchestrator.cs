using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ProjectForeman;
using ProjectForeman.App.Events;
using ProjectForeman.App.Settings;

namespace ProjectForeman.App.Orchestration
{
    /// <summary>Çalıştırmada kullanılan beş ajan. Arayüz her zaman <see cref="CreateDefault"/> kullanır.</summary>
    public sealed class ForemanAgents
    {
        public ForemanAgents(IAgent foreman, IAgent planner, IAgent developer, IAgent security, IAgent reviewer)
        {
            Foreman = foreman ?? throw new ArgumentNullException(nameof(foreman));
            Planner = planner ?? throw new ArgumentNullException(nameof(planner));
            Developer = developer ?? throw new ArgumentNullException(nameof(developer));
            Security = security ?? throw new ArgumentNullException(nameof(security));
            Reviewer = reviewer ?? throw new ArgumentNullException(nameof(reviewer));
        }

        public IAgent Foreman { get; }
        public IAgent Planner { get; }
        public IAgent Developer { get; }
        public IAgent Security { get; }
        public IAgent Reviewer { get; }

        /// <summary>Main'deki ile aynı gerçek ajanlar (LM Studio üzerinden).</summary>
        public static ForemanAgents CreateDefault()
        {
            return new ForemanAgents(new ForemanAgent(), new PlannerAgent(), new DeveloperAgent(), new SecurityAgent(), new ReviewerAgent());
        }
    }

    /// <summary>
    /// Main'deki tek görev akışının (adım 1–5) arayüzden kullanılabilir kopyası. Main DEĞİŞTİRİLMEDİ.
    ///
    /// Main ile birebir aynı olanlar (ForemanAppTests'teki eşdeğerlik testleriyle doğrulanır):
    /// - Foreman/Planner/Developer girdi metinleri, ajan sırası, RunAgentWithRetryAsync ile retry
    /// - ProjectMemory.AddLog kayıtları (model isteklerindeki hafıza bağlamını belirler)
    /// - RunQualityLoopAsync(…, maxAttempts: 2, BuildValidator.Validate) — doğrulayıcı her zaman açık
    /// - QualityPipeline.PublishIfApproved → FileGenerator; ardından FileGenerator.SaveAuditReport
    /// - Foreman/Planner başarısız olursa kod üretilmez, dosya ve denetim kaydı yazılmaz
    /// - Konsola yazılan görev metinleri
    ///
    /// Main'den bilinçli farklar (yalnızca arayüz gereği):
    /// - Konsol döngüsüne özgü satırlar ("…'exit' yazarak çıkabilirsiniz", ayraç) yazılmaz.
    /// - Çıktı klasörü çalışma dizini yerine açıkça verilir ve önce <see cref="OutputDirectoryPolicy"/> ile denetlenir.
    /// - Aynı anda yalnızca bir çalıştırma (ProjectMemory ve HttpClient statik/global).
    /// - Beklenmeyen istisna programı kapatmaz; Crashed sonucu döner (denetim kaydı yazılmaz — Main'de de yazılmazdı).
    /// - İptal yoktur: çekirdekte CancellationToken bulunmaz.
    /// </summary>
    public sealed class ForemanOrchestrator
    {
        /// <summary>Main ile aynı: kalite döngüsü deneme sınırı. Değiştirilemez.</summary>
        public const int MaxAttempts = 2;

        private static readonly SemaphoreSlim RunLock = new SemaphoreSlim(1, 1);

        private readonly ForemanAgents _agents;

        public ForemanOrchestrator(ForemanAgents agents)
        {
            _agents = agents ?? throw new ArgumentNullException(nameof(agents));
        }

        public static bool IsRunning
        {
            get { return RunLock.CurrentCount == 0; }
        }

        public async Task<RunOutcome> RunAsync(string userInput, string outputDirectory, IProgress<PipelineEvent>? progress = null)
        {
            if (!RunLock.Wait(0))
            {
                return RunOutcome.NotStarted(RunStatus.Busy, userInput, outputDirectory, "Başka bir görev çalışıyor. Aynı anda yalnızca bir görev çalıştırılabilir.");
            }

            try
            {
                return await RunCoreAsync(userInput, outputDirectory, progress);
            }
            finally
            {
                RunLock.Release();
            }
        }

        private async Task<RunOutcome> RunCoreAsync(string userInput, string outputDirectory, IProgress<PipelineEvent>? progress)
        {
            // Main ile aynı giriş kuralları (boş görev ve 'exit' hiçbir ajana gönderilmez)
            if (string.IsNullOrWhiteSpace(userInput))
            {
                return RunOutcome.NotStarted(RunStatus.InvalidInput, userInput, outputDirectory, "Boş görev girildi.");
            }

            if (userInput.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
            {
                return RunOutcome.NotStarted(RunStatus.InvalidInput, userInput, outputDirectory, "'exit' konsol programında çıkış komutudur; görev olarak çalıştırılmaz.");
            }

            OutputDirectoryCheck dirCheck = OutputDirectoryPolicy.Check(outputDirectory);
            if (!dirCheck.Ok)
            {
                return RunOutcome.NotStarted(RunStatus.InvalidOutputDirectory, userInput, outputDirectory, dirCheck.Reason);
            }

            string dir = dirCheck.FullPath;
            string userTask = userInput.Trim();
            var outcome = new RunOutcome(userTask, dir) { StartedUtc = DateTime.UtcNow };
            var total = Stopwatch.StartNew();
            var observer = new StepObserver(progress);
            observer.Report(new PipelineEvent(PipelineStage.Run, StageState.Started, 0, 1, userTask, null, false));

            try
            {
                Directory.CreateDirectory(dir);

                IAgent foreman = observer.Wrap(_agents.Foreman, PipelineStage.Foreman);
                IAgent planner = observer.Wrap(_agents.Planner, PipelineStage.Planner);
                IAgent developer = observer.Wrap(_agents.Developer, PipelineStage.Developer);
                IAgent security = observer.Wrap(_agents.Security, PipelineStage.Security);
                IAgent reviewer = observer.Wrap(_agents.Reviewer, PipelineStage.Reviewer);

                Console.WriteLine($"\nKullanıcı görevi Foreman'a gönderiliyor: \"{userTask}\"\n");

                // 1. Adım: Foreman (Main ile aynı)
                var foremanResult = await QualityPipeline.RunAgentWithRetryAsync(foreman, "Foreman", userTask);
                if (!foremanResult.Success)
                {
                    Console.WriteLine("Foreman adımı tamamlanamadı. Hata mesajı sonraki ajana aktarılmadı; görev sonlandırıldı. Kod üretilmedi, dosya yazılmadı.");
                    outcome.Status = RunStatus.ForemanFailed;
                    outcome.ErrorMessage = foremanResult.Output;
                    return Finish(outcome, observer, total);
                }

                string foremanAnalysis = foremanResult.Output;
                outcome.ForemanAnalysis = foremanAnalysis;

                Console.WriteLine("--- Şantiye Şefi (Foreman) Analizi ---");
                Console.WriteLine(foremanAnalysis);
                Console.WriteLine("---------------------------------------\n");

                ProjectMemory.AddLog($"[Foreman] Görev: \"{userTask}\" -> Analiz: {foremanAnalysis}");

                // 2. Adım: Planner (Main ile aynı girdi)
                Console.WriteLine("Kullanıcı görevi ve Foreman analizi Planner'a aktarılıyor...\n");
                string plannerInput = $"[KULLANICI GÖREVİ]\n{userTask}\n\n[FOREMAN ANALİZİ]\n{foremanAnalysis}";
                var plannerResult = await QualityPipeline.RunAgentWithRetryAsync(planner, "Planner", plannerInput);
                if (!plannerResult.Success)
                {
                    Console.WriteLine("Planner adımı tamamlanamadı. Hata mesajı sonraki ajana aktarılmadı; görev sonlandırıldı. Kod üretilmedi, dosya yazılmadı.");
                    outcome.Status = RunStatus.PlannerFailed;
                    outcome.ErrorMessage = plannerResult.Output;
                    return Finish(outcome, observer, total);
                }

                string plannerTasks = plannerResult.Output;
                outcome.PlannerTasks = plannerTasks;

                Console.WriteLine("--- Planlamacı (Planner) Görev Listesi ---");
                Console.WriteLine(plannerTasks);
                Console.WriteLine("-------------------------------------------\n");

                ProjectMemory.AddLog($"[Planner] Alt Görev Listesi: {plannerTasks}");

                // 3. Adım: Kalite döngüsü. SAST ve BuildValidator Main'deki gerçek fonksiyonlardır; yalnızca gözlem için sarılır.
                string developerTaskInput = $"[KULLANICI GÖREVİ]\n{userTask}\n\n[PLAN]\n{plannerTasks}";
                PipelineResult pipeline = await QualityPipeline.RunQualityLoopAsync(developer, security, reviewer, developerTaskInput, MaxAttempts,
                    scanner: observer.WrapScanner(StaticVulnerabilityScanner.Scan),
                    buildValidator: observer.WrapBuildValidator(BuildValidator.Validate));
                outcome.Pipeline = pipeline;

                Console.WriteLine("=== Kalite Kontrol Döngüsü Tamamlandı ===");
                Console.WriteLine($"Toplam Deneme Sayısı: {pipeline.AttemptsUsed} / {pipeline.AttemptLimit}");
                Console.WriteLine($"NİHAİ KARAR: {GateDecision.Label(pipeline.FinalDecision.Status)}");
                foreach (string r in pipeline.FinalDecision.Reasons)
                {
                    Console.WriteLine($"  {r}");
                }

                if (!string.IsNullOrWhiteSpace(pipeline.AbortReason))
                {
                    Console.WriteLine($"Uyarı: Süreç erken sonlandırıldı. Neden: {pipeline.AbortReason}");
                }

                Console.WriteLine();

                // Kapı kararları: döngü bittikten sonra gerçek kayıtlardan (canlı değil)
                foreach (AttemptRecord a in pipeline.Attempts)
                {
                    if (a.Gate == null) continue;
                    observer.Report(new PipelineEvent(PipelineStage.Gate, a.Gate.Status == GateStatus.Pass ? StageState.Succeeded : StageState.Failed,
                        a.Attempt, 1, GateDecision.Label(a.Gate.Status), null, true));
                }

                // 4. Adım: Dosyalar YALNIZCA nihai karar PASS ise, çekirdeğin kendi yayın yolu üzerinden yazılır
                Console.WriteLine("=== Dosya Oluşturma İşlemi Başlıyor ===");
                PublishResult publish = QualityPipeline.PublishIfApproved(pipeline, dir);
                outcome.Publish = publish;
                Console.WriteLine(publish.Written
                    ? "Onaylı dosyalar yazıldı."
                    : $"Dosya YAZILMADI: {publish.Reason}");
                observer.Report(new PipelineEvent(PipelineStage.Publish, publish.Written ? StageState.Succeeded : StageState.Info, 0, 1,
                    publish.Written ? "Onaylı dosyalar yazıldı." : publish.Reason, null, true));

                // 5. Adım: Denetim raporu (append) — her kalite döngüsü sonucunda
                FileGenerator.SaveAuditReport(userTask, pipeline, publish, dir);
                outcome.AuditReportPath = Path.Combine(dir, "Security_Audit_Report.md");
                Console.WriteLine("=== Dosya Oluşturma İşlemi Tamamlandı ===\n");
                observer.Report(new PipelineEvent(PipelineStage.Audit, File.Exists(outcome.AuditReportPath) ? StageState.Succeeded : StageState.Failed, 0, 1,
                    outcome.AuditReportPath, null, true));

                outcome.Status = RunStatus.Completed;
                return Finish(outcome, observer, total);
            }
            catch (Exception ex)
            {
                outcome.Status = RunStatus.Crashed;
                outcome.ErrorMessage = ex.GetType().Name + ": " + ex.Message;
                return Finish(outcome, observer, total);
            }
        }

        private static RunOutcome Finish(RunOutcome outcome, StepObserver observer, Stopwatch total)
        {
            outcome.Duration = total.Elapsed;
            outcome.FinishedUtc = DateTime.UtcNow;
            bool ok = outcome.Status == RunStatus.Completed;
            observer.Report(new PipelineEvent(PipelineStage.Run, ok ? StageState.Succeeded : StageState.Failed, 0, 1,
                outcome.Status + (string.IsNullOrEmpty(outcome.ErrorMessage) ? string.Empty : ": " + outcome.ErrorMessage), total.Elapsed, true));
            return outcome;
        }
    }
}
