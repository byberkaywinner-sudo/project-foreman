using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectForeman;
using ProjectForeman.App.Events;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Presentation.ViewModels;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Ajan Akışı ekranının görünüm modeli. Kaynaklar:
    /// - Çalışırken: StepObserver'ın gerçek çağrı olayları (başladı/bitti/hata, süre, retry).
    /// - Bitince: çekirdeğin AttemptRecord/PipelineResult/PublishResult nesneleri (kesin kaynak; olaylarla çelişirse bunlar geçerlidir).
    /// Karar kapısı satırı, döngü bitmeden asla sonuç göstermez.
    /// </summary>
    public static class WorkflowPresenter
    {
        private static readonly PipelineStage[] AttemptStages =
        {
            PipelineStage.Developer, PipelineStage.Sast, PipelineStage.BuildValidation, PipelineStage.Security, PipelineStage.Reviewer
        };

        public static WorkflowViewModel Empty()
        {
            return new WorkflowViewModel();
        }

        public static WorkflowViewModel Build(RunSession session, DateTime nowUtc)
        {
            if (session == null) return Empty();
            List<PipelineEvent> events = session.EventsSnapshot();
            RunOutcome? outcome = session.Outcome;
            bool finished = outcome != null;
            var live = Collect(events);

            var vm = new WorkflowViewModel
            {
                HasRun = true,
                IsRunning = !finished,
                Task = session.Task,
                OutputDirectory = session.OutputDirectory,
                Elapsed = finished ? outcome!.Duration : nowUtc - session.StartedUtc
            };

            // Hazırlık
            var prep = new StepGroupViewModel { Title = "Hazırlık" };
            prep.Rows.Add(AgentRow("Foreman", live, PipelineStage.Foreman, 0, finished, nowUtc));
            prep.Rows.Add(AgentRow("Planner", live, PipelineStage.Planner, 0, finished, nowUtc));
            vm.Groups.Add(prep);

            // Denemeler
            int attempts = Math.Max(live.Keys.Where(k => k.Attempt > 0).Select(k => k.Attempt).DefaultIfEmpty(0).Max(),
                                    outcome?.Pipeline?.Attempts.Count ?? 0);
            for (int a = 1; a <= attempts; a++)
            {
                AttemptRecord? rec = outcome?.Pipeline?.Attempts.FirstOrDefault(x => x.Attempt == a);
                vm.Groups.Add(AttemptGroup(a, live, rec, finished, nowUtc, outcome?.Pipeline?.AttemptLimit ?? ForemanOrchestrator.MaxAttempts));
            }

            // Sonuç (yayın + denetim)
            vm.Groups.Add(ResultGroup(outcome));

            ApplyOverall(vm, outcome);
            vm.FilesText = OutputLocation.FilesText(outcome?.FilesWritten ?? false, vm.WrittenFiles, vm.AuditReportPath, !finished);
            vm.Reveal = OutputLocation.ForWorkflow(vm.OutputDirectory, vm.WrittenFiles, vm.AuditReportPath, !finished);
            vm.AppGen = AppGenPresenter.For(session);
            return vm;
        }

        // ------------------------------------------------------------------ olay toplama

        private sealed class LiveStep
        {
            public int Calls;
            public bool Running;
            public bool Ended;
            public bool LastFailed;
            public DateTime StartedUtc;
            public TimeSpan Total;
            public string Message = string.Empty;
        }

        private static Dictionary<(PipelineStage Stage, int Attempt), LiveStep> Collect(List<PipelineEvent> events)
        {
            var map = new Dictionary<(PipelineStage Stage, int Attempt), LiveStep>();
            foreach (PipelineEvent e in events)
            {
                if (e.IsFinalResult || e.Stage == PipelineStage.Run) continue;
                var key = (e.Stage, e.Attempt);
                LiveStep? s;
                if (!map.TryGetValue(key, out s))
                {
                    s = new LiveStep();
                    map[key] = s;
                }

                if (e.State == StageState.Started)
                {
                    s.Calls = Math.Max(s.Calls, e.Call);
                    s.Running = true;
                    s.StartedUtc = e.TimestampUtc;
                }
                else if (e.State == StageState.Succeeded || e.State == StageState.Failed)
                {
                    s.Running = false;
                    s.Ended = true;
                    s.LastFailed = e.State == StageState.Failed;
                    if (e.Duration.HasValue) s.Total += e.Duration.Value;
                    s.Message = e.Message;
                }
            }

            return map;
        }

        private static StepRowViewModel AgentRow(string name, Dictionary<(PipelineStage Stage, int Attempt), LiveStep> live, PipelineStage stage, int attempt, bool finished, DateTime now)
        {
            var row = new StepRowViewModel { Name = name };
            LiveStep? s;
            if (!live.TryGetValue((stage, attempt), out s))
            {
                row.Phase = finished ? StepPhase.NotRun : StepPhase.Pending;
                row.StateText = finished ? "Çalışmadı" : "Bekliyor";
                return row;
            }

            row.Calls = s.Calls;
            if (s.Running)
            {
                row.Phase = finished ? StepPhase.Failed : StepPhase.Running;
                row.StateText = finished ? "Yarıda kaldı" : "Çalışıyor";
                row.Duration = s.Total + (now - s.StartedUtc);
                row.Detail = s.Calls > 1 ? $"{s.Calls}. çağrı (yeniden deneme)" : string.Empty;
                return row;
            }

            row.Duration = s.Total;
            if (s.LastFailed)
            {
                row.Phase = StepPhase.Failed;
                row.StateText = "Hata";
                row.Detail = s.Message;
            }
            else
            {
                row.Phase = StepPhase.Succeeded;
                row.StateText = "Tamamlandı";
                row.Detail = s.Calls > 1 ? "1. çağrı hata verdi, yeniden denendi" : string.Empty;
            }

            return row;
        }

        // ------------------------------------------------------------------ deneme grubu

        private static StepGroupViewModel AttemptGroup(int attempt, Dictionary<(PipelineStage Stage, int Attempt), LiveStep> live, AttemptRecord? rec, bool finished, DateTime now, int limit)
        {
            var g = new StepGroupViewModel { Title = $"Deneme {attempt} / {limit}" };
            string[] names = { "Developer", "SAST", "BuildValidator", "Security", "Reviewer" };
            AttemptSummary? summary = rec != null ? AttemptSummary.From(rec) : null;

            for (int i = 0; i < AttemptStages.Length; i++)
            {
                StepRowViewModel row = AgentRow(names[i], live, AttemptStages[i], attempt, finished, now);
                if (summary != null)
                {
                    StepView sv = summary.Steps[i];
                    ApplySummary(row, sv, AttemptStages[i]);
                }

                g.Rows.Add(row);
            }

            var gate = new StepRowViewModel { Name = "Karar kapısı" };
            if (rec?.Gate != null && finished)
            {
                gate.Phase = rec.Gate.Status == GateStatus.Pass ? StepPhase.Succeeded : StepPhase.Failed;
                gate.StateText = rec.Gate.Status == GateStatus.Pass ? "PASS" : rec.Gate.Status == GateStatus.Fail ? "FAIL" : "ERROR";
                gate.Detail = string.Join("  ", rec.Gate.Reasons.Take(2));
            }
            else if (finished)
            {
                gate.Phase = StepPhase.NotRun;
                gate.StateText = "Karar yok";
            }
            else
            {
                // Kapı kararı canlı gösterilmez (ilk sürüm kararı). Yalnızca gözlenen olgu yazılır.
                bool loopMovedOn = live.Keys.Any(k => k.Attempt > attempt);
                gate.Phase = StepPhase.AwaitingResult;
                gate.StateText = loopMovedOn ? "Yeni denemeye geçildi" : "Sonuçta gösterilir";
                gate.Detail = "Karar ve gerekçeler işlem bitince çekirdeğin kaydından gösterilir.";
            }

            g.Rows.Add(gate);
            if (rec != null && !string.IsNullOrEmpty(rec.StepError)) g.Note = rec.StepError;
            return g;
        }

        private static void ApplySummary(StepRowViewModel row, StepView sv, PipelineStage stage)
        {
            switch (sv.Outcome)
            {
                case StepOutcome.NotRun:
                    row.Phase = StepPhase.NotRun;
                    row.StateText = "Çalışmadı";
                    break;
                case StepOutcome.Passed:
                    row.Phase = StepPhase.Succeeded;
                    row.StateText = stage == PipelineStage.Reviewer ? "PASS" : stage == PipelineStage.Sast ? "Temiz" : stage == PipelineStage.BuildValidation ? "Derlendi" : "Tamamlandı";
                    break;
                case StepOutcome.Warning:
                    row.Phase = StepPhase.Warning;
                    row.StateText = stage == PipelineStage.Reviewer ? "Belirsiz" : stage == PipelineStage.BuildValidation ? "Derlendi (uyarı)" : "Uyarı";
                    break;
                case StepOutcome.Failed:
                    row.Phase = StepPhase.Failed;
                    row.StateText = stage == PipelineStage.Reviewer ? "FAIL" : stage == PipelineStage.Sast ? "Engelleyici bulgu" : "Başarısız";
                    break;
                default:
                    row.Phase = StepPhase.Failed;
                    row.StateText = "Hata";
                    break;
            }

            // Retry bilgisi korunur; ayrıntı çekirdeğin kaydından gelir
            string retry = row.Calls > 1 && stage != PipelineStage.Sast && stage != PipelineStage.BuildValidation ? " · yeniden denendi" : string.Empty;
            row.Detail = (sv.Outcome == StepOutcome.NotRun ? string.Empty : sv.Detail) + retry;
        }

        // ------------------------------------------------------------------ sonuç

        private static StepGroupViewModel ResultGroup(RunOutcome? o)
        {
            var g = new StepGroupViewModel { Title = "Sonuç" };
            var publish = new StepRowViewModel { Name = "Dosya yayını" };
            var audit = new StepRowViewModel { Name = "Denetim raporu" };

            if (o == null)
            {
                publish.StateText = "Bekliyor";
                publish.Detail = "Dosyalar yalnızca nihai karar PASS ise yazılır.";
                audit.StateText = "Bekliyor";
            }
            else if (o.Status == RunStatus.Completed)
            {
                if (o.Publish != null && o.Publish.Written)
                {
                    publish.Phase = StepPhase.Succeeded;
                    publish.StateText = "Yazıldı";
                    publish.Detail = string.Join(", ", o.Publish.Paths.Select(Path.GetFileName));
                }
                else
                {
                    publish.Phase = StepPhase.NotRun;
                    publish.StateText = "Yazılmadı";
                    publish.Detail = o.Publish?.Reason ?? string.Empty;
                }

                bool exists = !string.IsNullOrEmpty(o.AuditReportPath) && File.Exists(o.AuditReportPath);
                audit.Phase = exists ? StepPhase.Succeeded : StepPhase.Failed;
                audit.StateText = exists ? "Eklendi" : "Bulunamadı";
                audit.Detail = o.AuditReportPath;
            }
            else
            {
                publish.Phase = StepPhase.NotRun;
                publish.StateText = "Yazılmadı";
                audit.Phase = StepPhase.NotRun;
                audit.StateText = "Yazılmadı";
                switch (o.Status)
                {
                    case RunStatus.ForemanFailed:
                    case RunStatus.PlannerFailed:
                        publish.Detail = "Kalite döngüsü çalışmadı; kod üretilmedi.";
                        audit.Detail = "Foreman/Planner tamamlanamadığında denetim kaydı yazılmaz (konsol programıyla aynı).";
                        break;
                    case RunStatus.Crashed:
                        audit.Phase = StepPhase.Failed;
                        audit.Detail = "Beklenmeyen hata nedeniyle çalıştırma yarıda kaldı.";
                        break;
                    default:
                        publish.Detail = "Görev başlatılmadı.";
                        break;
                }
            }

            g.Rows.Add(publish);
            g.Rows.Add(audit);
            return g;
        }

        private static void ApplyOverall(WorkflowViewModel vm, RunOutcome? o)
        {
            if (o == null)
            {
                vm.OverallKind = StatusKind.Running;
                vm.OverallText = "Çalışıyor";
                return;
            }

            if (!string.IsNullOrEmpty(o.AuditReportPath)) vm.AuditReportPath = o.AuditReportPath;
            if (o.Publish != null)
            {
                vm.PublishText = o.Publish.Written ? "Onaylı dosyalar yazıldı." : "Dosya yazılmadı: " + o.Publish.Reason;
                vm.WrittenFiles.AddRange(o.Publish.Paths);
            }

            switch (o.Status)
            {
                case RunStatus.Completed:
                    GateDecision d = o.Pipeline!.FinalDecision;
                    vm.DecisionText = GateDecision.Label(d.Status);
                    vm.DecisionKind = d.Status == GateStatus.Pass ? StatusKind.Success : StatusKind.Danger;
                    vm.DecisionReasons.AddRange(d.Reasons);
                    vm.OverallKind = vm.DecisionKind;
                    vm.OverallText = d.Status == GateStatus.Pass ? "PASS · onaylandı" : d.Status == GateStatus.Fail ? "FAIL · reddedildi" : "ERROR · karar tamamlanamadı";
                    if (!string.IsNullOrWhiteSpace(o.Pipeline.AbortReason)) vm.Errors.Add("Süreç erken sonlandırıldı: " + o.Pipeline.AbortReason);
                    foreach (AttemptRecord a in o.Pipeline.Attempts)
                    {
                        if (!string.IsNullOrWhiteSpace(a.StepError) && !vm.Errors.Any(x => x.Contains(a.StepError))) vm.Errors.Add(a.StepError);
                    }

                    break;
                case RunStatus.ForemanFailed:
                    vm.OverallKind = StatusKind.Danger;
                    vm.OverallText = "Foreman adımı tamamlanamadı";
                    vm.Errors.Add(o.ErrorMessage);
                    break;
                case RunStatus.PlannerFailed:
                    vm.OverallKind = StatusKind.Danger;
                    vm.OverallText = "Planner adımı tamamlanamadı";
                    vm.Errors.Add(o.ErrorMessage);
                    break;
                case RunStatus.Crashed:
                    vm.OverallKind = StatusKind.Danger;
                    vm.OverallText = "Beklenmeyen hata";
                    vm.Errors.Add(o.ErrorMessage);
                    break;
                default:
                    vm.OverallKind = StatusKind.Warning;
                    vm.OverallText = "Başlatılmadı";
                    vm.Errors.Add(o.ErrorMessage);
                    break;
            }
        }

        /// <summary>Başlıktaki rozet için.</summary>
        public static RunBadgeViewModel Badge(RunSession? session)
        {
            if (session == null) return RunBadgeViewModel.Idle();
            if (session.Outcome == null)
                return new RunBadgeViewModel { Kind = StatusKind.Running, Text = "Çalışıyor", IsRunning = true, StartedUtc = session.StartedUtc };
            WorkflowViewModel vm = Build(session, DateTime.UtcNow);
            return new RunBadgeViewModel { Kind = vm.OverallKind, Text = vm.OverallText };
        }
    }
}
