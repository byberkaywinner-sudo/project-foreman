using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ProjectForeman.App.Presentation;

namespace ProjectForeman.App.AppGen
{
    public sealed class GeneratedAppResult
    {
        public bool Ok { get; set; }

        /// <summary>Uygun değilse (PASS değil vb.) true: hiçbir klasör oluşturulmadı, hiçbir süreç başlatılmadı.</summary>
        public bool NotEligible { get; set; }
        public string Message { get; set; } = string.Empty;
        public string ProjectFolder { get; set; } = string.Empty;
        public string ProjectPath { get; set; } = string.Empty;
        public string ExePath { get; set; } = string.Empty;
        public string BuildLogPath { get; set; } = string.Empty;
        public List<string> BuildTail { get; } = new List<string>();
        public int TypeCount { get; set; }
        public int MethodCount { get; set; }
        public TimeSpan Duration { get; set; }
    }

    /// <summary>
    /// "Arayüz Oluştur ve Çalıştır (.exe)" motoru:
    /// uygunluk (yalnızca PASS) → Roslyn ile API okuma → yeni klasöre proje yazma → dotnet build -c Release → GeneratedApp.exe yolu.
    /// Uygulamayı BAŞLATMAZ; başlatma kullanıcı onayıyla arayüz katmanında yapılır. Aynı anda tek derleme.
    /// </summary>
    public sealed class GeneratedAppBuilder
    {
        public static readonly TimeSpan BuildTimeout = TimeSpan.FromMinutes(5);
        private readonly IProcessRunner _runner;
        private readonly Func<DateTime> _clock;
        private readonly SemaphoreSlim _single = new SemaphoreSlim(1, 1);

        public GeneratedAppBuilder(IProcessRunner? runner = null, Func<DateTime>? clock = null)
        {
            _runner = runner ?? new SystemProcessRunner();
            _clock = clock ?? (() => DateTime.Now);
        }

        public bool IsBusy => _single.CurrentCount == 0;

        public static string ExeRelativePath => Path.Combine("bin", "Release", GeneratedAppSources.TargetFramework, GeneratedAppSources.AssemblyName + ".exe");

        public static IReadOnlyList<string> BuildArguments(string projectPath)
        {
            return new[] { "build", projectPath, "-c", "Release", "-nologo", "-v", "minimal", "-p:UseAppHost=true" };
        }

        public async Task<GeneratedAppResult> BuildAsync(RunSession? session, IProgress<string>? progress = null)
        {
            DateTime started = _clock();
            var result = new GeneratedAppResult();

            // Fail-closed: karar eylem anında yeniden denetlenir (düğme durumu yeterli sayılmaz)
            AppGenEligibility e = GeneratedAppEligibility.Check(session);
            if (!e.Ok)
            {
                result.NotEligible = true;
                result.Message = e.Reason;
                return result;
            }

            if (!await _single.WaitAsync(0).ConfigureAwait(false))
            {
                result.NotEligible = true;
                result.Message = "Bir arayüz derlemesi zaten sürüyor.";
                return result;
            }

            try
            {
                progress?.Report("Generated_Library.cs okunuyor (Roslyn)…");
                LibraryApi api = LibraryApiReader.Read(e.LibraryCode);
                result.TypeCount = api.Types.Count;
                result.MethodCount = api.Types.Sum(t => t.Methods.Count + t.Constructors.Count);

                progress?.Report("Proje dosyaları oluşturuluyor…");
                string folder = GeneratedAppProjectWriter.NewProjectFolder(e.OutputDirectory, started);
                Dictionary<string, string> files = GeneratedAppSources.Create(e.LibraryCode, api, e.TaskTitle, started);
                GeneratedAppProjectWriter.Write(e.OutputDirectory, folder, files);
                result.ProjectFolder = folder;
                result.ProjectPath = Path.Combine(folder, GeneratedAppSources.ProjectFile);

                progress?.Report("dotnet build -c Release çalışıyor…");
                ProcessRunResult run = await _runner.RunAsync("dotnet", BuildArguments(result.ProjectPath), folder, BuildTimeout, progress).ConfigureAwait(false);
                string log = "> dotnet " + string.Join(" ", BuildArguments(result.ProjectPath)) + Environment.NewLine + run.StartError + run.Output +
                             Environment.NewLine + (run.TimedOut ? "ZAMAN AŞIMI" : "Çıkış kodu: " + run.ExitCode) + Environment.NewLine;
                result.BuildLogPath = GeneratedAppProjectWriter.WriteBuildLog(folder, log);
                result.BuildTail.AddRange(Tail(run.StartError + run.Output, 15));

                string exe = Path.Combine(folder, ExeRelativePath);
                if (!run.Started)
                {
                    result.Message = ".NET SDK (dotnet) çalıştırılamadı. Bu özellik için .NET 8 SDK gerekir. " + run.StartError;
                }
                else if (run.TimedOut)
                {
                    result.Message = $"Derleme {BuildTimeout.TotalMinutes:0} dakikada bitmedi ve durduruldu.";
                }
                else if (run.ExitCode != 0)
                {
                    result.Message = "dotnet build başarısız (çıkış kodu " + run.ExitCode + "). Ayrıntı: " + result.BuildLogPath;
                }
                else if (!File.Exists(exe))
                {
                    result.Message = "Derleme başarılı göründü ama GeneratedApp.exe bulunamadı: " + exe;
                }
                else
                {
                    result.Ok = true;
                    result.ExePath = exe;
                    result.Message = $"GeneratedApp.exe hazır ({result.TypeCount} sınıf, {result.MethodCount} işlem).";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                result.Message = "Arayüz projesi oluşturulamadı: " + ex.Message;
            }
            finally
            {
                result.Duration = _clock() - started;
                _single.Release();
            }

            return result;
        }

        private static IEnumerable<string> Tail(string text, int n)
        {
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).ToArray();
            return lines.Skip(Math.Max(0, lines.Length - n));
        }
    }
}
