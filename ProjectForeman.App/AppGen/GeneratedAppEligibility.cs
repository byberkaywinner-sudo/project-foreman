using System;
using System.IO;
using System.Linq;
using ProjectForeman;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Presentation;

namespace ProjectForeman.App.AppGen
{
    public sealed class AppGenEligibility
    {
        public bool Ok { get; private set; }
        public string Reason { get; private set; } = string.Empty;

        /// <summary>Onaylı C# kodu (çekirdeğin PASS ile yazdığı Generated_Library.cs ile birebir aynı).</summary>
        public string LibraryCode { get; private set; } = string.Empty;
        public string LibraryPath { get; private set; } = string.Empty;
        public string OutputDirectory { get; private set; } = string.Empty;
        public string TaskTitle { get; private set; } = string.Empty;

        internal static AppGenEligibility No(string reason)
        {
            return new AppGenEligibility { Ok = false, Reason = reason };
        }

        internal static AppGenEligibility Yes(string code, string path, string dir, string task)
        {
            return new AppGenEligibility { Ok = true, LibraryCode = code, LibraryPath = path, OutputDirectory = dir, TaskTitle = task };
        }
    }

    /// <summary>
    /// "Arayüz Oluştur ve Çalıştır (.exe)" yalnızca şu koşulların HEPSİ sağlanınca etkindir (fail-closed):
    /// görev bitti; çekirdeğin nihai kararı PASS; çekirdek dosyaları yazdı; karar, incelenen kodun parmak izine bağlı;
    /// diskteki Generated_Library.cs onaylı C# kodu ile birebir aynı. Aksi hâlde düğme pasif ve neden yazılır.
    /// Kapı kararı burada ÜRETİLMEZ; yalnızca çekirdeğin kaydı okunur.
    /// </summary>
    public static class GeneratedAppEligibility
    {
        public static AppGenEligibility Check(RunSession? session)
        {
            if (session == null) return AppGenEligibility.No("Henüz bir görev çalıştırılmadı.");
            return Check(session.Outcome);
        }

        public static AppGenEligibility Check(RunOutcome? outcome)
        {
            if (outcome == null) return AppGenEligibility.No("Görev çalışıyor; arayüz yalnızca PASS sonucundan sonra oluşturulabilir.");
            GateStatus? gate = outcome.FinalGate;
            if (outcome.Status != RunStatus.Completed || gate != GateStatus.Pass)
            {
                string st = gate?.ToString().ToUpperInvariant() ?? outcome.Status.ToString();
                return AppGenEligibility.No($"Yalnızca çekirdekten PASS almış görevler için kullanılabilir (bu görev: {st}).");
            }

            PipelineResult? pipeline = outcome.Pipeline;
            if (!outcome.FilesWritten || pipeline == null || string.IsNullOrWhiteSpace(pipeline.ApprovedCode))
            {
                return AppGenEligibility.No("Onaylı kod diske yazılmadı; arayüz oluşturulamaz.");
            }

            GateDecision decision = pipeline.FinalDecision;
            if (string.IsNullOrEmpty(decision.ReviewedCodeFingerprint) ||
                !string.Equals(decision.ReviewedCodeFingerprint, GateDecision.Fingerprint(pipeline.ApprovedCode), StringComparison.Ordinal))
            {
                return AppGenEligibility.No("Onaylı kodun parmak izi karar kaydıyla uyuşmuyor; arayüz oluşturulmadı.");
            }

            string expected = CodeFenceParser.Parse(pipeline.ApprovedCode).JoinKind("csharp");
            string? path = outcome.Publish?.Paths.FirstOrDefault(p => string.Equals(Path.GetFileName(p), OutputLocation.CSharpFile, StringComparison.OrdinalIgnoreCase));
            if (path == null || !File.Exists(path))
            {
                return AppGenEligibility.No("Generated_Library.cs çıktı klasöründe bulunamadı.");
            }

            string onDisk;
            try
            {
                onDisk = ReadShared(path);
            }
            catch (Exception ex)
            {
                return AppGenEligibility.No("Generated_Library.cs okunamadı: " + ex.Message);
            }

            if (!string.Equals(Normalize(onDisk), Normalize(expected), StringComparison.Ordinal))
            {
                return AppGenEligibility.No("Diskteki Generated_Library.cs onaylı koddan farklı (sonradan değiştirilmiş olabilir); arayüz oluşturulmadı.");
            }

            return AppGenEligibility.Yes(expected, path, outcome.OutputDirectory, outcome.UserTask);
        }

        private static string Normalize(string s)
        {
            return s.Replace("\r\n", "\n").TrimEnd('\n', ' ', '\t');
        }

        private static string ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs))
            {
                return reader.ReadToEnd();
            }
        }
    }
}
