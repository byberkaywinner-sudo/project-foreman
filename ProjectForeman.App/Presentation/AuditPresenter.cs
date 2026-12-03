using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ProjectForeman;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Presentation.ViewModels;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Derleme Doğrulama ve Güvenlik Denetimi ekranlarının görünüm modelleri. Tüm veriler çekirdeğin
    /// AttemptRecord / GateDecision / BuildValidationResult / ScanResult nesnelerinden ve çekirdeğin yazdığı
    /// Security_Audit_Report.md dosyasından (salt okunur) gelir. Kod parçaları çekirdeğin AuditRedactor'ı ile maskelenir.
    /// </summary>
    public static class AuditPresenter
    {
        public const string BuildScope =
            "BuildValidator, C# kodunu Roslyn ile yalnızca .NET BCL referanslarıyla derler ve SQL şemasını C# modelleriyle ad/tür " +
            "düzeyinde karşılaştırır. SQL hiçbir veritabanında çalıştırılmaz. Doğrulama her çalıştırmada zorunludur.";

        /// <summary>Denetim raporundan ekranda gösterilecek en fazla karakter (dosyanın kendisi değişmez).</summary>
        public const int MaxAuditChars = 200_000;

        // ------------------------------------------------------------------ Derleme Doğrulama

        public static BuildValidationViewModel Build(RunSession? session)
        {
            var vm = new BuildValidationViewModel { ScopeNote = BuildScope };
            PipelineResult? p = Pipeline(session, vm.GetType(), out string message, out bool running);
            vm.HasRun = session != null;
            vm.IsRunning = running;
            vm.Message = message;
            if (p == null) return vm;

            foreach (AttemptRecord a in p.Attempts)
            {
                var av = new BuildAttemptViewModel { Key = "attempt" + a.Attempt, Label = $"Deneme {a.Attempt}" };
                if (a.Gate != null) av.GateLines.AddRange(a.Gate.Reasons.Where(r => Regex.IsMatch(r, @"^\[B\d\]")).Take(3));
                BuildValidationResult? b = a.BuildValidation;
                if (b == null)
                {
                    av.Kind = StatusKind.NotRun;
                    av.StatusText = "Çalışmadı";
                    av.NotRunReason = NotRunReason(a);
                }
                else
                {
                    int errors = b.Errors.Count();
                    int warnings = b.Diagnostics.Count(d => !d.IsError);
                    switch (b.Status)
                    {
                        case BuildValidationStatus.Passed:
                            av.Kind = warnings > 0 ? StatusKind.Warning : StatusKind.Success;
                            av.StatusText = warnings > 0 ? "Derlendi · uyarı var" : "Derlendi · şema tutarlı";
                            break;
                        case BuildValidationStatus.Failed:
                            av.Kind = StatusKind.Danger;
                            av.StatusText = "Başarısız";
                            break;
                        default:
                            av.Kind = StatusKind.Danger;
                            av.StatusText = "Doğrulayıcı hatası";
                            break;
                    }

                    av.Summary = $"{errors} hata · {warnings} uyarı" +
                                 (b.TruncatedDiagnostics > 0 ? $" · {b.TruncatedDiagnostics} tanı listelenmedi (sınır)" : string.Empty) +
                                 (string.IsNullOrEmpty(b.ErrorReason) ? string.Empty : " · " + b.ErrorReason);
                    foreach (BuildDiagnostic d in b.Diagnostics)
                    {
                        av.Diagnostics.Add(new DiagnosticRowViewModel
                        {
                            Code = d.Code,
                            IsError = d.IsError,
                            Severity = d.IsError ? "Hata" : "Uyarı",
                            Category = d.Category == BuildDiagnosticCategory.Input ? "Girdi" : d.Category == BuildDiagnosticCategory.Compilation ? "Derleme" : "Tutarlılık",
                            Location = string.IsNullOrEmpty(d.File) ? string.Empty : $"{d.File}:{d.Line}:{d.Column}",
                            Message = d.Message
                        });
                    }

                    foreach (string code in av.Diagnostics.Select(x => x.Code).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                    {
                        string text = CodeCatalog.ExplainBuildCode(code);
                        if (text.Length > 0) av.Legend.Add(new LegendItemViewModel(code, text));
                    }
                }

                vm.Attempts.Add(av);
            }

            vm.DefaultKey = vm.Attempts.LastOrDefault()?.Key ?? string.Empty;
            return vm;
        }

        private static string NotRunReason(AttemptRecord a)
        {
            if (string.IsNullOrEmpty(a.DeveloperOutput)) return "Developer çıktı üretmediği için doğrulama çalışmadı." + (string.IsNullOrEmpty(a.StepError) ? string.Empty : " " + a.StepError);
            if (a.Scan == null || a.Scan.State == ScanState.Failed) return "SAST taraması tamamlanamadığı için döngü doğrulamadan önce durdu." + (string.IsNullOrEmpty(a.StepError) ? string.Empty : " " + a.StepError);
            if (a.Scan.State == ScanState.Partial) return "SAST taraması kısmi kaldı (" + string.Join(" ", a.Scan.Warnings) + "); bu denemede derleme doğrulaması çalışmadı.";
            return string.IsNullOrEmpty(a.StepError) ? "Bu denemede doğrulama kaydı yok." : a.StepError;
        }

        // ------------------------------------------------------------------ Güvenlik Denetimi

        public static SecurityAuditViewModel Security(RunSession? session)
        {
            var vm = new SecurityAuditViewModel();
            PipelineResult? p = Pipeline(session, vm.GetType(), out string message, out bool running);
            vm.HasRun = session != null;
            vm.IsRunning = running;
            vm.Message = message;
            RunOutcome? o = session?.Outcome;
            vm.Audit = AuditFile(o);
            if (p == null) return vm;

            GateDecision d = p.FinalDecision;
            vm.FinalKind = d.Status == GateStatus.Pass ? StatusKind.Success : StatusKind.Danger;
            vm.FinalText = GateDecision.Label(d.Status);
            vm.FinalReasons.AddRange(d.Reasons.Select(Reason));

            foreach (AttemptRecord a in p.Attempts)
            {
                var av = new SecurityAttemptViewModel { Key = "attempt" + a.Attempt, Label = $"Deneme {a.Attempt}", StepError = a.StepError };

                if (a.Scan == null)
                {
                    av.SastKind = StatusKind.NotRun;
                    av.SastSummary = "SAST çalışmadı.";
                }
                else
                {
                    int blocking = a.Scan.BlockingFindings.Count();
                    av.SastKind = a.Scan.State == ScanState.Failed ? StatusKind.Danger : blocking > 0 ? StatusKind.Danger : (a.Scan.State == ScanState.Partial || a.Scan.Findings.Count > 0) ? StatusKind.Warning : StatusKind.Success;
                    av.SastSummary = $"Tarama: {a.Scan.StateLabel} · {a.Scan.Findings.Count} bulgu · {blocking} engelleyici";
                    foreach (SastFinding f in a.Scan.Findings)
                    {
                        av.Findings.Add(new FindingRowViewModel
                        {
                            Cwe = f.CweId,
                            Title = f.Title,
                            Severity = f.Severity,
                            Cvss = f.SeverityKnown ? f.Cvss.ToString("0.0", CultureInfo.InvariantCulture) : "—",
                            Blocking = f.IsBlocking,
                            Location = f.Location,
                            Snippet = AuditRedactor.Redact(f.Snippet)
                        });
                    }

                    av.SastNotes.AddRange(a.Scan.Errors.Select(x => "[HATA] " + x));
                    av.SastNotes.AddRange(a.Scan.Warnings.Select(x => "[UYARI] " + x));
                    av.SastNotes.AddRange(a.Scan.Notes.Select(x => "[NOT] " + x));
                }

                av.SecurityRan = a.SecurityAgentRan;
                av.SecurityReport = a.SecurityAgentRan ? AuditRedactor.Redact(a.SecurityReport) : string.Empty;
                av.SecurityNote = a.SecurityAgentRan
                    ? (string.IsNullOrEmpty(a.SecurityNormalizationNote) ? "Normalize edilmiş rapor (çekirdek ham yanıtı saklamaz)." : a.SecurityNormalizationNote)
                    : "Security ajanı bu denemede çalışmadı.";

                av.ReviewerRan = a.ReviewerAgentRan;
                av.ReviewerRaw = a.ReviewerAgentRan ? AuditRedactor.Redact(a.RawReviewerOutput) : string.Empty;
                if (!a.ReviewerAgentRan)
                {
                    av.ReviewerKind = StatusKind.NotRun;
                    av.ReviewerVerdict = "Çalışmadı";
                }
                else
                {
                    av.ReviewerKind = a.ReviewerVerdict == ReviewerVerdict.Pass ? StatusKind.Success : a.ReviewerVerdict == ReviewerVerdict.Fail ? StatusKind.Danger : StatusKind.Warning;
                    av.ReviewerVerdict = a.ReviewerVerdict == ReviewerVerdict.Pass ? "PASS" : a.ReviewerVerdict == ReviewerVerdict.Fail ? "FAIL" : "Belirsiz (UNDECIDED)";
                }

                if (a.Gate == null)
                {
                    av.GateKind = StatusKind.NotRun;
                    av.GateText = "Karar yok";
                }
                else
                {
                    av.GateKind = a.Gate.Status == GateStatus.Pass ? StatusKind.Success : StatusKind.Danger;
                    av.GateText = GateDecision.Label(a.Gate.Status);
                    av.GateReasons.AddRange(a.Gate.Reasons.Select(Reason));
                }

                av.Kind = av.GateKind;
                av.StatusText = av.GateText;
                vm.Attempts.Add(av);
            }

            vm.DefaultKey = vm.Attempts.LastOrDefault()?.Key ?? string.Empty;
            return vm;
        }

        private static ReasonRowViewModel Reason(string r)
        {
            (string tag, string text) = CodeCatalog.SplitReason(r);
            return new ReasonRowViewModel { Tag = tag, Text = text, Explanation = CodeCatalog.ExplainTag(tag) };
        }

        /// <summary>Denetim raporunu salt okunur açar (FileShare.ReadWrite); dosyayı hiçbir koşulda değiştirmez.</summary>
        public static AuditFileViewModel AuditFile(RunOutcome? o)
        {
            var a = new AuditFileViewModel();
            if (o == null) return a;
            a.Path = string.IsNullOrEmpty(o.AuditReportPath) ? System.IO.Path.Combine(o.OutputDirectory, "Security_Audit_Report.md") : o.AuditReportPath;
            if (o.Status == RunStatus.ForemanFailed || o.Status == RunStatus.PlannerFailed)
                a.Note = "Bu çalıştırma için denetim kaydı eklenmedi (Foreman/Planner tamamlanamadı; konsol programıyla aynı davranış). Aşağıda önceki kayıtlar varsa gösterilir.";

            try
            {
                if (!File.Exists(a.Path))
                {
                    a.Info = "Rapor dosyası yok.";
                    return a;
                }

                string text;
                using (var fs = new FileStream(a.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs, Encoding.UTF8, true))
                {
                    text = r.ReadToEnd();
                }

                a.Exists = true;
                int tasks = Regex.Matches(text, @"^## Görev #\d+", RegexOptions.Multiline).Count;
                a.Info = $"{tasks} görev kaydı · {new FileInfo(a.Path).Length / 1024.0:0.0} KB · yalnızca ekleme yapılır, arayüz bu dosyayı değiştirmez";
                if (text.Length > MaxAuditChars)
                {
                    int cut = text.LastIndexOf("\n---", text.Length - MaxAuditChars + 1, StringComparison.Ordinal);
                    if (cut < 0) cut = text.Length - MaxAuditChars;
                    a.Content = text.Substring(cut);
                    a.Truncated = true;
                    a.Info += " · ekranda son kayıtlar gösteriliyor";
                }
                else
                {
                    a.Content = text;
                }
            }
            catch (Exception ex)
            {
                a.Info = "Rapor okunamadı: " + ex.Message;
            }

            return a;
        }

        private static PipelineResult? Pipeline(RunSession? session, Type _, out string message, out bool running)
        {
            running = false;
            if (session == null)
            {
                message = "Henüz bir görev çalıştırılmadı.";
                return null;
            }

            if (session.Outcome == null)
            {
                running = true;
                message = "Görev çalışıyor. Sonuçlar işlem bitince çekirdeğin kayıtlarından gösterilir.";
                return null;
            }

            RunOutcome o = session.Outcome;
            if (o.Pipeline == null)
            {
                message = o.Status == RunStatus.ForemanFailed || o.Status == RunStatus.PlannerFailed
                    ? "Kalite döngüsü çalışmadı; SAST, BuildValidator ve karar kapısı devreye girmedi."
                    : "Kalite döngüsü çalışmadı: " + o.ErrorMessage;
                return null;
            }

            message = string.Empty;
            return o.Pipeline;
        }
    }
}
