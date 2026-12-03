using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ProjectForeman;
using ProjectForeman.App.Orchestration;

namespace ProjectForeman.App.History
{
    /// <summary>Dashboard için bir çalıştırmanın özeti. Yalnızca gerçek RunOutcome'dan üretilir.</summary>
    public sealed class RunHistoryEntry
    {
        public DateTime StartedUtc { get; set; }
        public double DurationSeconds { get; set; }
        public string Task { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string FinalGate { get; set; } = string.Empty;
        public int AttemptsUsed { get; set; }
        public bool FilesWritten { get; set; }
        public string OutputDirectory { get; set; } = string.Empty;
        public string AuditReportPath { get; set; } = string.Empty;
        public List<string> BuildStatuses { get; set; } = new List<string>();
        public int SastBlockingFindings { get; set; }
        public string CoreSha256 { get; set; } = string.Empty;
        public string Error { get; set; } = string.Empty;

        public static RunHistoryEntry From(RunOutcome o, string coreSha256)
        {
            var e = new RunHistoryEntry
            {
                StartedUtc = o.StartedUtc,
                DurationSeconds = Math.Round(o.Duration.TotalSeconds, 3),
                Task = o.UserTask,
                Status = o.Status.ToString(),
                FinalGate = o.FinalGate?.ToString().ToUpperInvariant() ?? string.Empty,
                AttemptsUsed = o.Pipeline?.AttemptsUsed ?? 0,
                FilesWritten = o.FilesWritten,
                OutputDirectory = o.OutputDirectory,
                AuditReportPath = o.AuditReportPath,
                CoreSha256 = coreSha256 ?? string.Empty,
                Error = o.ErrorMessage
            };

            if (o.Pipeline != null)
            {
                foreach (AttemptRecord a in o.Pipeline.Attempts)
                {
                    e.BuildStatuses.Add(a.BuildValidation == null ? "NotRun" : a.BuildValidation.Status.ToString());
                    if (a.Scan != null) e.SastBlockingFindings += a.Scan.BlockingFindings.Count();
                }
            }

            return e;
        }
    }

    public sealed class HistoryLoadResult
    {
        public List<RunHistoryEntry> Entries { get; } = new List<RunHistoryEntry>();
        public int UnreadableLines { get; set; }
    }

    /// <summary>
    /// Arayüzün kendi çalıştırma geçmişi (JSON Lines, yalnızca ekleme). Security_Audit_Report.md'ye dokunmaz;
    /// resmi denetim kaydı yine çekirdeğin FileGenerator.SaveAuditReport çıktısıdır.
    /// </summary>
    public sealed class RunHistoryStore
    {
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly object _lock = new object();

        public RunHistoryStore(string filePath)
        {
            FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
        }

        public string FilePath { get; }

        public void Append(RunHistoryEntry entry)
        {
            string line = JsonSerializer.Serialize(entry, Json);
            lock (_lock)
            {
                string? dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(FilePath, line + Environment.NewLine, new UTF8Encoding(false));
            }
        }

        public HistoryLoadResult Load()
        {
            var result = new HistoryLoadResult();
            lock (_lock)
            {
                if (!File.Exists(FilePath)) return result;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try
                    {
                        RunHistoryEntry? e = JsonSerializer.Deserialize<RunHistoryEntry>(line, Json);
                        if (e != null) result.Entries.Add(e);
                        else result.UnreadableLines++;
                    }
                    catch (JsonException)
                    {
                        result.UnreadableLines++;
                    }
                }
            }

            return result;
        }
    }

    /// <summary>Dashboard kartları. Kayıt yoksa tüm sayılar 0'dır; tahmin/örnek veri üretilmez.</summary>
    public sealed class DashboardStats
    {
        public int TotalRuns { get; private set; }
        public int CompletedRuns { get; private set; }
        public int Pass { get; private set; }
        public int Fail { get; private set; }
        public int Error { get; private set; }
        public int EarlyStops { get; private set; }
        public int FilesWritten { get; private set; }
        public int BuildFailures { get; private set; }
        public int SastBlockingFindings { get; private set; }
        public double? AverageDurationSeconds { get; private set; }
        public List<RunHistoryEntry> Recent { get; } = new List<RunHistoryEntry>();

        public static DashboardStats From(IEnumerable<RunHistoryEntry> entries, int recentCount = 8)
        {
            var list = entries.ToList();
            var s = new DashboardStats { TotalRuns = list.Count };
            var completed = list.Where(e => e.Status == nameof(RunStatus.Completed)).ToList();
            s.CompletedRuns = completed.Count;
            s.Pass = completed.Count(e => e.FinalGate == "PASS");
            s.Fail = completed.Count(e => e.FinalGate == "FAIL");
            s.Error = completed.Count(e => e.FinalGate == "ERROR");
            s.EarlyStops = list.Count(e => e.Status == nameof(RunStatus.ForemanFailed) || e.Status == nameof(RunStatus.PlannerFailed) || e.Status == nameof(RunStatus.Crashed));
            s.FilesWritten = list.Count(e => e.FilesWritten);
            s.BuildFailures = list.Sum(e => e.BuildStatuses.Count(b => b == nameof(BuildValidationStatus.Failed) || b == nameof(BuildValidationStatus.Error)));
            s.SastBlockingFindings = list.Sum(e => e.SastBlockingFindings);
            // Geçmişteki her kayıt başlamış bir çalıştırmadır (Busy kaydedilmez); kısa süreli kayıtlar da ortalamaya girer
            s.AverageDurationSeconds = list.Count == 0 ? (double?)null : Math.Round(list.Average(e => Math.Max(0, e.DurationSeconds)), 1);
            s.Recent.AddRange(list.OrderByDescending(e => e.StartedUtc).Take(recentCount));
            return s;
        }
    }
}
