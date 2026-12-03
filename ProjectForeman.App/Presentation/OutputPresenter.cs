using System;
using System.IO;
using System.Linq;
using System.Text;
using ProjectForeman;
using ProjectForeman.App.Orchestration;
using ProjectForeman.App.Presentation.ViewModels;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// C# Çıktısı ve SQL Şeması ekranlarının görünüm modeli.
    /// - "Onaylı" sürüm YALNIZCA nihai karar PASS ve dosyalar yazıldıysa vardır; içerik çekirdeğin yazdığı dosyadan okunur.
    /// - Deneme sürümleri Developer çıktısıdır; karar kapısından geçmeyenler "ONAYLANMAMIŞ" şeridiyle gösterilir.
    /// - Hiçbir sürüm için kaydetme/yayınlama yolu yoktur (yayın yalnızca çekirdeğin FileGenerator'ı ile yapılır).
    /// </summary>
    public static class OutputPresenter
    {
        public const string CSharpScope =
            "Yalnızca .NET BCL kullanılır; veriler bellekte List<T> ile tutulur. Kod bir veritabanına bağlanmaz ve gerçek bir " +
            "bankacılık/e-ticaret yazılımı değildir (prototip simülasyonu, en fazla 4 varlık).";

        public const string SqlScope =
            "Yalnızca şema tanımıdır (CREATE TABLE). Hiçbir veritabanında çalıştırılmaz veya doğrulanmaz; BuildValidator yalnızca " +
            "C# modelleriyle ad ve tür tutarlılığını denetler. Çalışan bir veritabanı bağlantısı yoktur.";

        public static CodeOutputViewModel Build(RunSession? session, CodeKind kind)
        {
            var vm = new CodeOutputViewModel { Kind = kind, ScopeNote = kind == CodeKind.CSharp ? CSharpScope : SqlScope };
            vm.AppGen = AppGenPresenter.For(null, kind);
            if (session == null)
            {
                vm.Message = "Henüz bir görev çalıştırılmadı.";
                return vm;
            }

            vm.HasRun = true;
            vm.AppGen = AppGenPresenter.For(session, kind);
            RunOutcome? o = session.Outcome;
            vm.Reveal = OutputLocation.ForCode(session.OutputDirectory, (System.Collections.Generic.IReadOnlyList<string>?)o?.Publish?.Paths ?? Array.Empty<string>(), kind, o == null);
            if (o == null)
            {
                vm.IsRunning = true;
                vm.Message = "Görev çalışıyor. Kod, işlem bitince çekirdeğin kayıtlarından gösterilir.";
                return vm;
            }

            PipelineResult? p = o.Pipeline;
            if (p == null)
            {
                vm.Message = o.Status == RunStatus.ForemanFailed || o.Status == RunStatus.PlannerFailed
                    ? "Kalite döngüsü çalışmadı; Developer kod üretmedi."
                    : "Kod üretilmedi: " + o.ErrorMessage;
                return vm;
            }

            string ext = kind == CodeKind.CSharp ? "Generated_Library.cs" : "Generated_Database.sql";

            // Onaylı sürüm: yalnızca PASS + yazıldı
            if (p.FinalDecision.Status == GateStatus.Pass && o.Publish != null && o.Publish.Written)
            {
                string? path = o.Publish.Paths.FirstOrDefault(x => string.Equals(Path.GetFileName(x), ext, StringComparison.OrdinalIgnoreCase));
                var approved = new CodeVariantViewModel
                {
                    Key = "approved",
                    Label = "Onaylı",
                    IsApproved = true,
                    Kind = StatusKind.Success,
                    StatusText = "PASS · dosyaya yazıldı"
                };

                if (path != null && File.Exists(path))
                {
                    approved.Code = ReadShared(path);
                    approved.Source = path;
                }
                else
                {
                    // Dosya sonradan taşındı/silindiyse çekirdeğin onayladığı metin gösterilir
                    CodeSections cs = CodeSections.From(p.ApprovedCode);
                    approved.Code = kind == CodeKind.CSharp ? cs.CSharp : cs.Sql;
                    approved.Source = "Onaylı kod (dosya bulunamadı: " + (path ?? ext) + ")";
                }

                vm.Variants.Add(approved);
            }

            foreach (AttemptRecord a in p.Attempts)
            {
                var v = new CodeVariantViewModel { Key = "attempt" + a.Attempt, Label = $"Deneme {a.Attempt}", Source = $"Deneme {a.Attempt} · Developer çıktısı" };
                CodeSections cs = CodeSections.From(a.DeveloperOutput);
                v.Code = kind == CodeKind.CSharp ? cs.CSharp : cs.Sql;
                bool passed = a.Gate != null && a.Gate.Status == GateStatus.Pass;
                v.IsApproved = passed;

                if (string.IsNullOrEmpty(a.DeveloperOutput))
                {
                    v.Kind = StatusKind.Danger;
                    v.StatusText = "Kod üretilmedi";
                    v.EmptyMessage = string.IsNullOrEmpty(a.StepError) ? "Developer çıktı üretmedi." : a.StepError;
                }
                else if (v.Code.Length == 0)
                {
                    v.Kind = StatusKind.Warning;
                    v.StatusText = kind == CodeKind.CSharp ? "C# bloğu yok" : "SQL bloğu yok";
                    v.EmptyMessage = (kind == CodeKind.CSharp ? "Bu denemenin çıktısında ```csharp bloğu bulunamadı." : "Bu denemenin çıktısında ```sql bloğu bulunamadı.") +
                                     (cs.HasUnclosedFence ? " (Kapanmamış kod çiti var.)" : string.Empty);
                }

                if (passed)
                {
                    v.Kind = StatusKind.Success;
                    v.StatusText = "PASS";
                }
                else
                {
                    string gate = a.Gate == null ? "karar yok" : a.Gate.Status.ToString().ToUpperInvariant();
                    if (v.StatusText.Length == 0)
                    {
                        v.Kind = StatusKind.Danger;
                        v.StatusText = "Onaylanmadı · " + gate;
                    }

                    v.Banner = $"ONAYLANMAMIŞ — Bu kod karar kapısından geçmedi ({gate}) ve dosyaya yazılmadı. Yalnızca inceleme içindir.";
                    v.CopyHeader = CopyHeader(kind, a.Attempt, gate);
                }

                vm.Variants.Add(v);
            }

            vm.DefaultKey = vm.Variants.FirstOrDefault(x => x.Key == "approved")?.Key ?? vm.Variants.LastOrDefault()?.Key ?? string.Empty;
            return vm;
        }

        private static string CopyHeader(CodeKind kind, int attempt, string gate)
        {
            string c = kind == CodeKind.CSharp ? "//" : "--";
            var sb = new StringBuilder();
            sb.Append(c).Append(" ONAYLANMAMIŞ KOD — Project Foreman karar kapısı: ").Append(gate).Append(" (deneme ").Append(attempt).Append(")\n");
            sb.Append(c).Append(" Bu kod güvenlik/derleme denetiminden geçmedi ve Generated_* dosyalarına yazılmadı. Üretimde kullanmayın.\n");
            return sb.ToString();
        }

        private static string ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                return r.ReadToEnd();
            }
        }
    }
}
