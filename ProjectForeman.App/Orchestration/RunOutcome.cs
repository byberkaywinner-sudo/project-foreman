using System;
using ProjectForeman;

namespace ProjectForeman.App.Orchestration
{
    public enum RunStatus
    {
        /// <summary>Kalite döngüsü çalıştı; nihai karar Pipeline.FinalDecision içindedir (PASS/FAIL/ERROR).</summary>
        Completed,
        ForemanFailed,
        PlannerFailed,
        InvalidInput,
        InvalidOutputDirectory,
        Busy,
        Crashed
    }

    /// <summary>Bir çalıştırmanın sonucu. Kesin veriler çekirdeğin kendi nesnelerinden (PipelineResult, PublishResult) gelir.</summary>
    public sealed class RunOutcome
    {
        public RunOutcome(string userTask, string outputDirectory)
        {
            UserTask = userTask ?? string.Empty;
            OutputDirectory = outputDirectory ?? string.Empty;
        }

        public RunStatus Status { get; set; }
        public string UserTask { get; }
        public string OutputDirectory { get; }
        public string ForemanAnalysis { get; set; } = string.Empty;
        public string PlannerTasks { get; set; } = string.Empty;
        public PipelineResult? Pipeline { get; set; }
        public PublishResult? Publish { get; set; }
        public string AuditReportPath { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
        public DateTime StartedUtc { get; set; }
        public DateTime FinishedUtc { get; set; }
        public TimeSpan Duration { get; set; }

        /// <summary>Kalite döngüsü çalışmadıysa null. Çalıştıysa çekirdeğin verdiği nihai karar.</summary>
        public GateStatus? FinalGate
        {
            get { return Pipeline?.FinalDecision.Status; }
        }

        public bool FilesWritten
        {
            get { return Publish != null && Publish.Written; }
        }

        internal static RunOutcome NotStarted(RunStatus status, string? userTask, string? outputDirectory, string reason)
        {
            return new RunOutcome((userTask ?? string.Empty).Trim(), outputDirectory ?? string.Empty)
            {
                Status = status,
                ErrorMessage = reason,
                StartedUtc = DateTime.UtcNow,
                FinishedUtc = DateTime.UtcNow
            };
        }
    }
}
