using System;
using System.Globalization;
using System.Linq;
using ProjectForeman.App.History;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Presentation.ViewModels;
using ProjectForeman.App.Settings;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Genel Bakış ve Ayarlar ekranlarının görünüm modelleri. Genel Bakış'taki her sayı run_history.jsonl'deki gerçek
    /// kayıtlardan hesaplanır; kayıt yoksa değerler "—" gösterilir, örnek/tahmini veri üretilmez.
    /// </summary>
    public static class DashboardPresenter
    {
        public static DashboardViewModel Build(HistoryLoadResult history, string historyPath, TimeZoneInfo? zone = null)
        {
            zone = zone ?? TimeZoneInfo.Local;
            var vm = new DashboardViewModel
            {
                HasData = history.Entries.Count > 0,
                SourceNote = "Kaynak: " + historyPath + " · yalnızca bu arayüzden yapılan çalıştırmalar sayılır (konsol programı ve gerçek model test koşturucusu dahil değildir)."
            };
            if (history.UnreadableLines > 0) vm.Warning = $"Geçmiş dosyasında okunamayan {history.UnreadableLines} satır atlandı.";

            DashboardStats s = DashboardStats.From(history.Entries);
            string Num(int v) => vm.HasData ? v.ToString(CultureInfo.InvariantCulture) : "—";

            vm.Metrics.Add(new MetricViewModel { Label = "Çalıştırma", Value = Num(s.TotalRuns), Caption = vm.HasData ? $"{s.CompletedRuns} döngüye ulaştı" : "henüz kayıt yok", Kind = StatusKind.Accent });
            vm.Metrics.Add(new MetricViewModel { Label = "PASS", Value = Num(s.Pass), Caption = "onaylandı, yazıldı", Kind = StatusKind.Success });
            vm.Metrics.Add(new MetricViewModel { Label = "FAIL", Value = Num(s.Fail), Caption = "kapıda reddedildi", Kind = StatusKind.Danger });
            vm.Metrics.Add(new MetricViewModel { Label = "ERROR / erken", Value = vm.HasData ? (s.Error + s.EarlyStops).ToString(CultureInfo.InvariantCulture) : "—", Caption = $"ERROR {Num(s.Error)} · erken {Num(s.EarlyStops)}", Kind = StatusKind.Warning });
            vm.Metrics.Add(new MetricViewModel { Label = "Derleme hatası", Value = Num(s.BuildFailures), Caption = "başarısız deneme", Kind = StatusKind.Danger });
            vm.Metrics.Add(new MetricViewModel { Label = "Engelleyici SAST", Value = Num(s.SastBlockingFindings), Caption = "engelleyici bulgu", Kind = StatusKind.Danger });
            vm.Metrics.Add(new MetricViewModel
            {
                Label = "Ortalama süre",
                Value = s.AverageDurationSeconds.HasValue ? FormatCompact(s.AverageDurationSeconds.Value) : "—",
                Caption = s.AverageDurationSeconds.HasValue ? FormatDuration(s.AverageDurationSeconds.Value) : "çalıştırma başına",
                Kind = StatusKind.Neutral
            });

            foreach (RunHistoryEntry e in s.Recent)
            {
                DateTime local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(e.StartedUtc, DateTimeKind.Utc), zone);
                var r = new RecentRunViewModel
                {
                    When = local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
                    Task = e.Task,
                    Attempts = e.AttemptsUsed > 0 ? e.AttemptsUsed.ToString(CultureInfo.InvariantCulture) : "—",
                    Files = e.FilesWritten ? "Yazıldı" : "Yok",
                    Duration = FormatDuration(e.DurationSeconds)
                };

                if (e.Status == nameof(RunStatus.Completed))
                {
                    r.Result = e.FinalGate;
                    r.Kind = e.FinalGate == "PASS" ? StatusKind.Success : StatusKind.Danger;
                }
                else
                {
                    r.Result = e.Status switch
                    {
                        nameof(RunStatus.ForemanFailed) => "Foreman hatası",
                        nameof(RunStatus.PlannerFailed) => "Planner hatası",
                        nameof(RunStatus.Crashed) => "Beklenmeyen hata",
                        _ => e.Status
                    };
                    r.Kind = StatusKind.Warning;
                }

                if (!string.IsNullOrEmpty(e.CoreSha256) && !string.Equals(e.CoreSha256, CoreInfo.ExpectedProgramSha256, StringComparison.Ordinal))
                {
                    r.Result += " (farklı çekirdek)";
                }

                vm.Recent.Add(r);
            }

            return vm;
        }

        public static SettingsViewModel Settings(string outputDirectory, string settingsPath, string historyPath)
        {
            return new SettingsViewModel
            {
                Conditions = TaskPresenter.RunConditions(),
                OutputFolder = TaskPresenter.OutputFolder(outputDirectory),
                CoreSha256 = CoreInfo.ProgramSha256,
                CoreExpectedSha256 = CoreInfo.ExpectedProgramSha256,
                CoreIsExpected = CoreInfo.IsExpectedVersion,
                HasBuildValidator = CoreInfo.HasBuildValidator,
                HasPromptAPackage = CoreInfo.HasPromptAPackage,
                SettingsPath = settingsPath,
                HistoryPath = historyPath,
                FixedValuesNote = "Bu değerler çekirdekte (Program.cs) sabittir ve arayüzden değiştirilemez. BuildValidator, SAST ve karar kapısı " +
                                  "kapatılamaz; deneme sınırı ve zaman aşımı konsol programıyla aynıdır."
            };
        }

        /// <summary>Kart değeri için kısa biçim: "12.5 sn", "8.2 dk".</summary>
        public static string FormatCompact(double seconds)
        {
            if (seconds < 60) return seconds.ToString("0.0", CultureInfo.InvariantCulture) + " sn";
            return (seconds / 60.0).ToString("0.0", CultureInfo.InvariantCulture) + " dk";
        }

        public static string FormatDuration(double seconds)
        {
            if (seconds < 60) return seconds.ToString("0.0", CultureInfo.InvariantCulture) + " sn";
            var t = TimeSpan.FromSeconds(seconds);
            return $"{(int)t.TotalMinutes} dk {t.Seconds:00} sn";
        }
    }
}
