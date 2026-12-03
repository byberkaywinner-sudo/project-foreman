using System.Collections.Generic;
using System.Linq;
using ProjectForeman;

namespace ProjectForeman.App.Presentation
{
    public enum StepOutcome
    {
        NotRun,
        Passed,
        Warning,
        Failed,
        Error
    }

    public sealed class StepView
    {
        public StepView(string name, StepOutcome outcome, string detail)
        {
            Name = name;
            Outcome = outcome;
            Detail = detail ?? string.Empty;
        }

        public string Name { get; }
        public StepOutcome Outcome { get; }
        public string Detail { get; }
    }

    /// <summary>
    /// Bir denemenin adım adım özeti; yalnızca AttemptRecord alanlarından türetilir.
    /// Kural: kaydı olmayan adım "Çalışmadı" gösterilir, asla "Geçti" sayılmaz.
    /// </summary>
    public sealed class AttemptSummary
    {
        public int Attempt { get; private set; }
        public List<StepView> Steps { get; } = new List<StepView>();
        public GateStatus? Gate { get; private set; }
        public IReadOnlyList<string> GateReasons { get; private set; } = new List<string>();

        public static AttemptSummary From(AttemptRecord a)
        {
            var s = new AttemptSummary { Attempt = a.Attempt };

            bool devOk = !string.IsNullOrEmpty(a.DeveloperOutput);
            s.Steps.Add(new StepView("Developer",
                devOk ? StepOutcome.Passed : (string.IsNullOrEmpty(a.StepError) ? StepOutcome.NotRun : StepOutcome.Error),
                devOk ? $"{a.DeveloperOutput.Length} karakter" : a.StepError));

            s.Steps.Add(Sast(a.Scan));
            s.Steps.Add(Build(a.BuildValidation));

            s.Steps.Add(new StepView("Security",
                a.SecurityAgentRan ? StepOutcome.Passed : StepOutcome.NotRun,
                a.SecurityAgentRan ? (string.IsNullOrEmpty(a.SecurityNormalizationNote) ? "Rapor alındı" : a.SecurityNormalizationNote) : "Çalışmadı"));

            if (!a.ReviewerAgentRan)
            {
                s.Steps.Add(new StepView("Reviewer", StepOutcome.NotRun, "Çalışmadı"));
            }
            else
            {
                StepOutcome o = a.ReviewerVerdict == ReviewerVerdict.Pass ? StepOutcome.Passed
                    : a.ReviewerVerdict == ReviewerVerdict.Fail ? StepOutcome.Failed
                    : StepOutcome.Warning;
                s.Steps.Add(new StepView("Reviewer", o, "Karar: " + (a.ReviewerVerdict?.ToString() ?? "yok")));
            }

            if (a.Gate == null)
            {
                s.Steps.Add(new StepView("Karar kapısı", StepOutcome.NotRun, "Karar yok"));
            }
            else
            {
                s.Gate = a.Gate.Status;
                s.GateReasons = a.Gate.Reasons;
                StepOutcome o = a.Gate.Status == GateStatus.Pass ? StepOutcome.Passed
                    : a.Gate.Status == GateStatus.Fail ? StepOutcome.Failed
                    : StepOutcome.Error;
                s.Steps.Add(new StepView("Karar kapısı", o, GateDecision.Label(a.Gate.Status)));
            }

            return s;
        }

        private static StepView Sast(ScanResult? scan)
        {
            if (scan == null) return new StepView("SAST", StepOutcome.NotRun, "Çalışmadı");
            int blocking = scan.BlockingFindings.Count();
            int total = scan.Findings.Count;
            if (scan.State == ScanState.Failed) return new StepView("SAST", StepOutcome.Error, "Tarama tamamlanamadı: " + string.Join("; ", scan.Errors));
            if (blocking > 0) return new StepView("SAST", StepOutcome.Failed, $"{blocking} engelleyici / {total} bulgu");
            if (scan.State == ScanState.Partial || total > 0) return new StepView("SAST", StepOutcome.Warning, $"{total} bulgu, durum: {scan.StateLabel}");
            return new StepView("SAST", StepOutcome.Passed, "Bulgu yok");
        }

        private static StepView Build(BuildValidationResult? b)
        {
            if (b == null) return new StepView("BuildValidator", StepOutcome.NotRun, "Çalışmadı");
            int errors = b.Errors.Count();
            int warnings = b.Diagnostics.Count(d => !d.IsError);
            switch (b.Status)
            {
                case BuildValidationStatus.Passed:
                    return new StepView("BuildValidator", warnings > 0 ? StepOutcome.Warning : StepOutcome.Passed,
                        warnings > 0 ? $"Derlendi, {warnings} uyarı" : "Derlendi, şema tutarlı");
                case BuildValidationStatus.Failed:
                    return new StepView("BuildValidator", StepOutcome.Failed, $"{errors} hata");
                default:
                    return new StepView("BuildValidator", StepOutcome.Error, "Doğrulayıcı hatası: " + b.ErrorReason);
            }
        }
    }
}
