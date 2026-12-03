using System;

namespace ProjectForeman.App.Events
{
    /// <summary>Pipeline'daki adımlar. Sıra, gerçek çalışma sırasıdır.</summary>
    public enum PipelineStage
    {
        Run,
        Foreman,
        Planner,
        Developer,
        Sast,
        BuildValidation,
        Security,
        Reviewer,
        Gate,
        Publish,
        Audit
    }

    public enum StageState
    {
        Started,
        Succeeded,
        Failed,
        Info
    }

    /// <summary>
    /// Gerçek çağrılardan üretilen olay. Started/Succeeded/Failed olayları ajan, SAST ve BuildValidator
    /// çağrılarının kendisini saran sarmalayıcılardan gelir; konsol metninden ayrıştırılmaz.
    /// Gate olayları çalışma bittikten sonra PipelineResult'tan üretilir (IsFinalResult = true).
    /// </summary>
    public sealed class PipelineEvent
    {
        public PipelineEvent(PipelineStage stage, StageState state, int attempt, int call, string message, TimeSpan? duration, bool isFinalResult)
        {
            Stage = stage;
            State = state;
            Attempt = attempt;
            Call = call;
            Message = message ?? string.Empty;
            Duration = duration;
            IsFinalResult = isFinalResult;
            TimestampUtc = DateTime.UtcNow;
        }

        public PipelineStage Stage { get; }
        public StageState State { get; }

        /// <summary>Kalite döngüsü deneme numarası (1..maxAttempts). Foreman/Planner/Run için 0.</summary>
        public int Attempt { get; }

        /// <summary>Aynı adımın aynı denemedeki çağrı sırası: 1 = ilk çağrı, 2 = mevcut 1 retry.</summary>
        public int Call { get; }

        public string Message { get; }
        public TimeSpan? Duration { get; }
        public bool IsFinalResult { get; }
        public DateTime TimestampUtc { get; }

        public override string ToString()
        {
            return $"{Stage}/{State} a{Attempt} c{Call}" + (Message.Length > 0 ? ": " + Message : string.Empty);
        }
    }
}
