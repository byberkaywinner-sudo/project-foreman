using System.Collections.Generic;

namespace ProjectForeman.App.Presentation.ViewModels
{
    public sealed class DiagnosticRowViewModel
    {
        public string Code { get; set; } = string.Empty;
        public bool IsError { get; set; }
        public string Severity { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    public sealed class LegendItemViewModel
    {
        public LegendItemViewModel(string code, string text)
        {
            Code = code;
            Text = text;
        }

        public string Code { get; }
        public string Text { get; }
    }

    public sealed class BuildAttemptViewModel
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public StatusKind Kind { get; set; } = StatusKind.NotRun;
        public string StatusText { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public List<string> GateLines { get; } = new List<string>();
        public List<DiagnosticRowViewModel> Diagnostics { get; } = new List<DiagnosticRowViewModel>();
        public List<LegendItemViewModel> Legend { get; } = new List<LegendItemViewModel>();
        public string NotRunReason { get; set; } = string.Empty;
    }

    public sealed class BuildValidationViewModel
    {
        public bool HasRun { get; set; }
        public bool IsRunning { get; set; }
        public string Message { get; set; } = string.Empty;
        public string ScopeNote { get; set; } = string.Empty;
        public string DefaultKey { get; set; } = string.Empty;
        public List<BuildAttemptViewModel> Attempts { get; } = new List<BuildAttemptViewModel>();
    }

    public sealed class ReasonRowViewModel
    {
        public string Tag { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string Explanation { get; set; } = string.Empty;
    }

    public sealed class FindingRowViewModel
    {
        public string Cwe { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public string Cvss { get; set; } = string.Empty;
        public bool Blocking { get; set; }
        public string Location { get; set; } = string.Empty;
        public string Snippet { get; set; } = string.Empty;
    }

    public sealed class SecurityAttemptViewModel
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public StatusKind Kind { get; set; } = StatusKind.NotRun;
        public string StatusText { get; set; } = string.Empty;

        public StatusKind SastKind { get; set; } = StatusKind.NotRun;
        public string SastSummary { get; set; } = string.Empty;
        public List<FindingRowViewModel> Findings { get; } = new List<FindingRowViewModel>();
        public List<string> SastNotes { get; } = new List<string>();

        public bool SecurityRan { get; set; }
        public string SecurityReport { get; set; } = string.Empty;
        public string SecurityNote { get; set; } = string.Empty;

        public bool ReviewerRan { get; set; }
        public StatusKind ReviewerKind { get; set; } = StatusKind.NotRun;
        public string ReviewerVerdict { get; set; } = string.Empty;
        public string ReviewerRaw { get; set; } = string.Empty;

        public StatusKind GateKind { get; set; } = StatusKind.NotRun;
        public string GateText { get; set; } = string.Empty;
        public List<ReasonRowViewModel> GateReasons { get; } = new List<ReasonRowViewModel>();
        public string StepError { get; set; } = string.Empty;
    }

    public sealed class AuditFileViewModel
    {
        public string Path { get; set; } = string.Empty;
        public bool Exists { get; set; }
        public string Info { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public bool Truncated { get; set; }
        public string Note { get; set; } = string.Empty;
    }

    public sealed class SecurityAuditViewModel
    {
        public bool HasRun { get; set; }
        public bool IsRunning { get; set; }
        public string Message { get; set; } = string.Empty;
        public StatusKind FinalKind { get; set; } = StatusKind.NotRun;
        public string FinalText { get; set; } = string.Empty;
        public List<ReasonRowViewModel> FinalReasons { get; } = new List<ReasonRowViewModel>();
        public string DefaultKey { get; set; } = string.Empty;
        public List<SecurityAttemptViewModel> Attempts { get; } = new List<SecurityAttemptViewModel>();
        public AuditFileViewModel Audit { get; set; } = new AuditFileViewModel();
    }
}
