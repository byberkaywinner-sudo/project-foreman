using System.Collections.Generic;

namespace ProjectForeman.App.Presentation.ViewModels
{
    public sealed class MetricViewModel
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Caption { get; set; } = string.Empty;
        public StatusKind Kind { get; set; } = StatusKind.Neutral;
    }

    public sealed class RecentRunViewModel
    {
        public string When { get; set; } = string.Empty;
        public string Task { get; set; } = string.Empty;
        public string Result { get; set; } = string.Empty;
        public StatusKind Kind { get; set; } = StatusKind.Neutral;
        public string Attempts { get; set; } = string.Empty;
        public string Files { get; set; } = string.Empty;
        public string Duration { get; set; } = string.Empty;
    }

    public sealed class DashboardViewModel
    {
        public bool HasData { get; set; }
        public List<MetricViewModel> Metrics { get; } = new List<MetricViewModel>();
        public List<RecentRunViewModel> Recent { get; } = new List<RecentRunViewModel>();
        public string SourceNote { get; set; } = string.Empty;
        public string Warning { get; set; } = string.Empty;
    }

    public sealed class SettingsViewModel
    {
        public RunConditionsViewModel Conditions { get; set; } = new RunConditionsViewModel();
        public OutputFolderViewModel OutputFolder { get; set; } = new OutputFolderViewModel();
        public string CoreSha256 { get; set; } = string.Empty;
        public string CoreExpectedSha256 { get; set; } = string.Empty;
        public bool CoreIsExpected { get; set; }
        public bool HasBuildValidator { get; set; }
        public bool HasPromptAPackage { get; set; }
        public string SettingsPath { get; set; } = string.Empty;
        public string HistoryPath { get; set; } = string.Empty;
        public string FixedValuesNote { get; set; } = string.Empty;
    }
}
