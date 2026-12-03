using System;
using System.Collections.Generic;

namespace ProjectForeman.App.Presentation.ViewModels
{
    public enum StepPhase
    {
        Pending,
        Running,
        Succeeded,
        Failed,
        Warning,
        NotRun,
        AwaitingResult
    }

    /// <summary>Akıştaki tek adım satırı.</summary>
    public sealed class StepRowViewModel
    {
        public string Name { get; set; } = string.Empty;
        public StepPhase Phase { get; set; } = StepPhase.Pending;
        public string StateText { get; set; } = "Bekliyor";
        public string Detail { get; set; } = string.Empty;
        public TimeSpan? Duration { get; set; }

        /// <summary>Aynı adımın bu denemedeki çağrı sayısı (2 = 1 retry yapıldı).</summary>
        public int Calls { get; set; }

        public StatusKind Kind
        {
            get
            {
                switch (Phase)
                {
                    case StepPhase.Running: return StatusKind.Running;
                    case StepPhase.Succeeded: return StatusKind.Success;
                    case StepPhase.Failed: return StatusKind.Danger;
                    case StepPhase.Warning: return StatusKind.Warning;
                    case StepPhase.NotRun: return StatusKind.NotRun;
                    default: return StatusKind.Neutral;
                }
            }
        }
    }

    /// <summary>Başlıklı adım grubu: "Hazırlık", "Deneme 1", "Deneme 2", "Sonuç".</summary>
    public sealed class StepGroupViewModel
    {
        public string Title { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public List<StepRowViewModel> Rows { get; } = new List<StepRowViewModel>();
    }

    public sealed class WorkflowViewModel
    {
        public bool HasRun { get; set; }
        public bool IsRunning { get; set; }
        public string Task { get; set; } = string.Empty;
        public string OutputDirectory { get; set; } = string.Empty;
        public StatusKind OverallKind { get; set; } = StatusKind.Neutral;
        public string OverallText { get; set; } = "Henüz görev çalıştırılmadı";
        public TimeSpan Elapsed { get; set; }
        public List<StepGroupViewModel> Groups { get; } = new List<StepGroupViewModel>();

        /// <summary>Nihai karar ve gerekçeleri (yalnızca kalite döngüsü tamamlandıysa).</summary>
        public string DecisionText { get; set; } = string.Empty;
        public StatusKind DecisionKind { get; set; } = StatusKind.Neutral;
        public List<string> DecisionReasons { get; } = new List<string>();

        /// <summary>Kullanıcıya gösterilecek hata ve uyarılar (çekirdeğin kendi metinleri).</summary>
        public List<string> Errors { get; } = new List<string>();
        public List<string> WrittenFiles { get; } = new List<string>();
        public string PublishText { get; set; } = string.Empty;
        public string AuditReportPath { get; set; } = string.Empty;

        /// <summary>Nihai karar panelinde gösterilen dosya yolları (yazılan dosyalar veya neden yazılmadığı + denetim raporu).</summary>
        public string FilesText { get; set; } = string.Empty;
        public RevealTargetViewModel Reveal { get; set; } = new RevealTargetViewModel { Note = "Henüz bir görev çalıştırılmadı." };
        public AppGenViewModel AppGen { get; set; } = new AppGenViewModel();
    }
}
