using System;
using System.Diagnostics;
using System.Threading.Tasks;
using ProjectForeman;

namespace ProjectForeman.App.Events
{
    /// <summary>
    /// Bir çalıştırmanın gerçek çağrılarını izler ve olay üretir. Yeni bir ajan DEĞİLDİR:
    /// prompt'u yoktur, modeli çağırmaz; sardığı ajan/fonksiyona girdiyi aynen iletir, sonucu ve
    /// istisnayı aynen geri verir.
    ///
    /// Deneme numarası, QualityPipeline'ın mevcut davranışından türetilir:
    /// - Her deneme bir Developer çağrısıyla başlar.
    /// - RunAgentWithRetryAsync, hata yanıtından hemen sonra aynı ajanı 1 kez yeniden çağırır;
    ///   bu yüzden hata veren bir çağrının hemen ardından gelen aynı adım çağrısı aynı denemenin retry'ıdır.
    /// </summary>
    public sealed class StepObserver
    {
        private readonly IProgress<PipelineEvent>? _progress;
        private readonly object _lock = new object();
        private int _attempt;
        private PipelineStage? _lastStage;
        private bool _lastFailed;
        private int _lastCall;

        public StepObserver(IProgress<PipelineEvent>? progress)
        {
            _progress = progress;
        }

        public int CurrentAttempt
        {
            get { lock (_lock) { return _attempt; } }
        }

        public IAgent Wrap(IAgent inner, PipelineStage stage)
        {
            if (inner == null) throw new ArgumentNullException(nameof(inner));

            // Çekirdek, denetim izi için Reviewer'ın ham model çıktısını TÜR KONTROLÜYLE alır:
            //   record.RawReviewerOutput = (reviewer as ReviewerAgent)?.LastRawOutput ?? rev.Output;
            // Düz bir sarmalayıcı türü gizler ve rapora ham çıktı yerine normalize karar yazılır.
            // Bu yüzden gerçek ReviewerAgent, ReviewerAgent'tan türeyen gözlemciyle değiştirilir: aynı prompt,
            // aynı model çağrısı (base.ExecuteTaskAsync), LastRawOutput aynı nesnede dolar.
            if (inner.GetType() == typeof(ReviewerAgent))
            {
                return new ObservedReviewerAgent(stage, this);
            }

            return new ObservedAgent(inner, stage, this);
        }

        public Func<string, ScanResult> WrapScanner(Func<string, ScanResult> inner)
        {
            if (inner == null) throw new ArgumentNullException(nameof(inner));
            return code =>
            {
                (int attempt, int call) = Begin(PipelineStage.Sast);
                var sw = Stopwatch.StartNew();
                try
                {
                    ScanResult r = inner(code);
                    End(PipelineStage.Sast, attempt, call, failed: false, DescribeScan(r), sw.Elapsed);
                    return r;
                }
                catch (Exception ex)
                {
                    End(PipelineStage.Sast, attempt, call, failed: true, "SAST istisnası: " + ex.Message, sw.Elapsed);
                    throw;
                }
            };
        }

        public Func<string, BuildValidationResult> WrapBuildValidator(Func<string, BuildValidationResult> inner)
        {
            if (inner == null) throw new ArgumentNullException(nameof(inner));
            return code =>
            {
                (int attempt, int call) = Begin(PipelineStage.BuildValidation);
                var sw = Stopwatch.StartNew();
                try
                {
                    BuildValidationResult r = inner(code);
                    bool failed = r == null || r.Status != BuildValidationStatus.Passed;
                    string msg = r == null ? "Doğrulayıcı sonuç döndürmedi." : DescribeBuild(r);
                    End(PipelineStage.BuildValidation, attempt, call, failed, msg, sw.Elapsed);
                    return r!;
                }
                catch (Exception ex)
                {
                    End(PipelineStage.BuildValidation, attempt, call, failed: true, "Doğrulayıcı istisnası: " + ex.Message, sw.Elapsed);
                    throw;
                }
            };
        }

        public void Report(PipelineEvent e)
        {
            _progress?.Report(e);
        }

        internal (int Attempt, int Call) Begin(PipelineStage stage)
        {
            int attempt;
            int call;
            lock (_lock)
            {
                bool isRetry = _lastStage == stage && _lastFailed;
                if (stage == PipelineStage.Developer && !isRetry)
                {
                    _attempt++;
                }

                attempt = (stage == PipelineStage.Foreman || stage == PipelineStage.Planner) ? 0 : _attempt;
                call = isRetry ? _lastCall + 1 : 1;
                _lastStage = stage;
                _lastFailed = false;
                _lastCall = call;
            }

            Report(new PipelineEvent(stage, StageState.Started, attempt, call, string.Empty, null, false));
            return (attempt, call);
        }

        internal void End(PipelineStage stage, int attempt, int call, bool failed, string message, TimeSpan duration)
        {
            lock (_lock)
            {
                _lastFailed = failed;
            }

            Report(new PipelineEvent(stage, failed ? StageState.Failed : StageState.Succeeded, attempt, call, message, duration, false));
        }

        private static string DescribeScan(ScanResult? r)
        {
            if (r == null) return "SAST sonuç döndürmedi.";
            return $"Durum: {r.State}, bulgu: {r.Findings.Count}";
        }

        private static string DescribeBuild(BuildValidationResult r)
        {
            int errors = 0;
            foreach (var _ in r.Errors) errors++;
            return r.Status == BuildValidationStatus.Error
                ? "Doğrulayıcı hatası: " + r.ErrorReason
                : $"Durum: {r.Status}, hata: {errors}";
        }

        /// <summary>
        /// Gerçek ReviewerAgent'ın gözlemlenen hâli. Kendi prompt'u veya mantığı yoktur; işin tamamı
        /// base.ExecuteTaskAsync'tedir. IAgent yeniden uygulandığı için çekirdek bu metodu çağırır.
        /// </summary>
        private sealed class ObservedReviewerAgent : ReviewerAgent, IAgent
        {
            private readonly PipelineStage _stage;
            private readonly StepObserver _owner;

            public ObservedReviewerAgent(PipelineStage stage, StepObserver owner)
            {
                _stage = stage;
                _owner = owner;
            }

            public new async Task<string> ExecuteTaskAsync(string taskDescription)
            {
                (int attempt, int call) = _owner.Begin(_stage);
                var sw = Stopwatch.StartNew();
                string output;
                try
                {
                    output = await base.ExecuteTaskAsync(taskDescription);
                }
                catch (Exception ex)
                {
                    _owner.End(_stage, attempt, call, failed: true, "İstisna: " + ex.Message, sw.Elapsed);
                    throw;
                }

                bool isError = LocalAiClient.IsErrorResponse(output);
                _owner.End(_stage, attempt, call, isError, isError ? ObservedAgent.Shorten(output) : string.Empty, sw.Elapsed);
                return output;
            }
        }

        private sealed class ObservedAgent : IAgent
        {
            private readonly IAgent _inner;
            private readonly PipelineStage _stage;
            private readonly StepObserver _owner;

            public ObservedAgent(IAgent inner, PipelineStage stage, StepObserver owner)
            {
                _inner = inner;
                _stage = stage;
                _owner = owner;
            }

            public async Task<string> ExecuteTaskAsync(string taskDescription)
            {
                (int attempt, int call) = _owner.Begin(_stage);
                var sw = Stopwatch.StartNew();
                string output;
                try
                {
                    output = await _inner.ExecuteTaskAsync(taskDescription);
                }
                catch (Exception ex)
                {
                    _owner.End(_stage, attempt, call, failed: true, "İstisna: " + ex.Message, sw.Elapsed);
                    throw;
                }

                bool isError = LocalAiClient.IsErrorResponse(output);
                _owner.End(_stage, attempt, call, isError, isError ? Shorten(output) : string.Empty, sw.Elapsed);
                return output;
            }

            internal static string Shorten(string? s)
            {
                s = s ?? string.Empty;
                return s.Length <= 400 ? s : s.Substring(0, 400) + "…";
            }
        }
    }
}
