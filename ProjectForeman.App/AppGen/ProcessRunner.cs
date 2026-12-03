using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectForeman.App.AppGen
{
    public sealed class ProcessRunResult
    {
        public bool Started { get; set; }
        public bool TimedOut { get; set; }
        public int ExitCode { get; set; } = -1;
        public string Output { get; set; } = string.Empty;
        public string StartError { get; set; } = string.Empty;
    }

    /// <summary>Dış süreç çalıştırıcı (testlerde sahtesi kullanılır).</summary>
    public interface IProcessRunner
    {
        Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout, IProgress<string>? lines);
    }

    /// <summary>
    /// Gerçek süreç: kabuk kullanmaz (UseShellExecute=false, ArgumentList ile; yol/boşluk kaçışı sorunsuz), çıktıyı toplar,
    /// zaman aşımında süreç ağacını sonlandırır. MSBuild düğümleri arkada kalmasın diye node reuse kapatılır.
    /// </summary>
    public sealed class SystemProcessRunner : IProcessRunner
    {
        public async Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout, IProgress<string>? lines)
        {
            var result = new ProcessRunResult();
            var output = new StringBuilder();
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (string a in arguments) psi.ArgumentList.Add(a);
            psi.Environment["DOTNET_NOLOGO"] = "1";
            psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            psi.Environment["MSBUILDDISABLENODEREUSE"] = "1";
            psi.Environment["DOTNET_CLI_UI_LANGUAGE"] = "tr";

            using (var p = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                DataReceivedEventHandler onLine = (s, e) =>
                {
                    if (e.Data == null) return;
                    lock (output) output.AppendLine(e.Data);
                    lines?.Report(e.Data);
                };
                p.OutputDataReceived += onLine;
                p.ErrorDataReceived += onLine;
                try
                {
                    if (!p.Start())
                    {
                        result.StartError = fileName + " başlatılamadı.";
                        return result;
                    }
                }
                catch (Win32Exception ex)
                {
                    result.StartError = fileName + " bulunamadı veya başlatılamadı: " + ex.Message;
                    return result;
                }

                result.Started = true;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                using (var cts = new CancellationTokenSource(timeout))
                {
                    try
                    {
                        await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        result.TimedOut = true;
                        try { p.Kill(true); } catch (InvalidOperationException) { } catch (Win32Exception) { }
                        try { p.WaitForExit(5000); } catch (InvalidOperationException) { }
                    }
                }

                if (!result.TimedOut)
                {
                    p.WaitForExit(); // akış okumalarının tamamlanması için
                    result.ExitCode = p.ExitCode;
                }

                lock (output) result.Output = output.ToString();
                return result;
            }
        }
    }
}
