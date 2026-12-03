using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ProjectForeman;

namespace ForemanAppTests
{
    /// <summary>Sahte ajan: girdileri kaydeder, ortak çağrı günlüğüne adını yazar, sırayla çıktı döndürür.</summary>
    internal sealed class FakeAgent : IAgent
    {
        private readonly Queue<Func<string, Task<string>>> _behaviors = new Queue<Func<string, Task<string>>>();
        private readonly List<string>? _log;
        private Func<string, Task<string>>? _last;

        public FakeAgent(string name, List<string>? log, params string[] outputs)
        {
            Name = name;
            _log = log;
            foreach (string o in outputs)
            {
                string copy = o;
                _behaviors.Enqueue(_ => Task.FromResult(copy));
            }
        }

        public string Name { get; }
        public int Calls { get; private set; }
        public List<string> Inputs { get; } = new List<string>();

        public FakeAgent Then(Func<string, Task<string>> behavior)
        {
            _behaviors.Enqueue(behavior);
            return this;
        }

        public Task<string> ExecuteTaskAsync(string taskDescription)
        {
            Calls++;
            Inputs.Add(taskDescription);
            _log?.Add(Name);
            if (_behaviors.Count > 0) _last = _behaviors.Dequeue();
            return _last == null ? Task.FromResult(string.Empty) : _last(taskDescription);
        }
    }

    internal static class Fx
    {
        // ForemanTests'teki BV-9 fixture'larının aynısı (bankacılık senaryosunun küçük, derlenebilir sürümü)
        public const string BvCs =
            "using System;\nusing System.Collections.Generic;\nusing System.Security.Cryptography;\n\n" +
            "public class Kullanici\n{\n" +
            "    public int Id { get; set; }\n" +
            "    public string KullaniciAdi { get; set; } = string.Empty;\n" +
            "    public string SifreHash { get; set; } = string.Empty;\n" +
            "    public List<Hesap> Hesaplar { get; set; } = new List<Hesap>();\n}\n\n" +
            "public class Hesap\n{\n" +
            "    public int Id { get; set; }\n" +
            "    public int KullaniciId { get; set; }\n" +
            "    public string Iban { get; set; } = string.Empty;\n" +
            "    public decimal Bakiye { get; set; }\n}\n\n" +
            "public class KdfServisi\n{\n" +
            "    private readonly int _iterasyon;\n" +
            "    public KdfServisi(int iterasyon) { _iterasyon = iterasyon; }\n" +
            "    public string Hash(string sifre)\n    {\n" +
            "        byte[] salt = RandomNumberGenerator.GetBytes(16);\n" +
            "        byte[] key = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, _iterasyon, HashAlgorithmName.SHA256, 32);\n" +
            "        return Convert.ToBase64String(salt) + \":\" + Convert.ToBase64String(key);\n    }\n}\n\n" +
            "public class HavaleServisi\n{\n" +
            "    private readonly KdfServisi _kdf = new KdfServisi(100000);\n" +
            "    public bool Havale(Hesap gonderen, Hesap alici, decimal tutar)\n    {\n" +
            "        if (tutar <= 0 || gonderen.Bakiye < tutar) return false;\n" +
            "        gonderen.Bakiye -= tutar;\n        alici.Bakiye += tutar;\n        return true;\n    }\n}\n";

        public const string BvSql =
            "CREATE TABLE Kullanici (\n    Id INT PRIMARY KEY IDENTITY,\n    KullaniciAdi NVARCHAR(50) NOT NULL,\n    SifreHash NVARCHAR(256) NOT NULL\n);\n" +
            "CREATE TABLE Hesaplar (\n    Id INT PRIMARY KEY IDENTITY,\n    KullaniciId INT NOT NULL FOREIGN KEY REFERENCES Kullanici(Id),\n    Iban NVARCHAR(34) NOT NULL,\n    Bakiye DECIMAL(18,2) NOT NULL\n);\n";

        public static string BvOut(string cs, string sql) => "```csharp\n" + cs + "```\n```sql\n" + sql + "```";

        public static readonly string Good = BvOut(BvCs, BvSql);

        /// <summary>Derlenmeyen kod (BV-9 ile aynı: tanımsız metot) → [B1].</summary>
        public static readonly string BuildBroken = BvOut(BvCs.Replace(
            "return Convert.ToBase64String(salt) + \":\" + Convert.ToBase64String(key);",
            "return CombineHashAndPassword(key, salt);"), BvSql);

        /// <summary>SQL enjeksiyonu (SAST engelleyici bulgu).</summary>
        public static readonly string Sqli = BvOut(BvCs.Replace(
            "public class HavaleServisi\n{\n",
            "public class HavaleServisi\n{\n    public string Bul(string ad)\n    {\n        var q = \"SELECT * FROM Kullanici WHERE KullaniciAdi = '\" + ad + \"'\";\n        return q;\n    }\n"), BvSql);

        /// <summary>Yalnızca C# bloğu (```sql yok) — gerçek Llama 3.2 3B'de görülen durum.</summary>
        public static readonly string NoSql = "```csharp\n" + BvCs + "```\n";

        public const string ForemanOut = "ALAN: bankacılık\nVARLIKLAR: Kullanici, Hesap\nİŞLEMLER: giriş, havale\nGÜVENLİK: PBKDF2";
        public const string PlannerOut = "VERİ SÖZLEŞMESİ:\n- Kullanici(Id, KullaniciAdi, SifreHash)\n- Hesap(Id, KullaniciId, Iban, Bakiye)\nGÖREVLER:\n1. Havale";
        public const string SecurityOut = "SAST bulgularını değerlendirdim.";
        public const string ReviewerPass = "KARAR: PASS";
        public const string ReviewerFail = "KARAR: FAIL\nGerekçe: eksik doğrulama";

        public sealed class TestRootResult
        {
            public bool Ok { get; set; }
            public string Root { get; set; } = string.Empty;
            public List<string> Notes { get; } = new List<string>();
        }

        private static string? _testRoot;

        /// <summary>
        /// Bu test çalıştırmasının kök klasörünü seçer. Her aday, ÜRETİMDEKİ OutputDirectoryPolicy ile denetlenir
        /// (kural gevşetilmez) ve yazılabilir olmalıdır. Sıra: FOREMAN_TEST_TMP ortam değişkeni, sistem geçici klasörü
        /// (%TEMP%), ortak belgeler (%PUBLIC%\Documents), ProgramData, (Windows dışı) /tmp. Reddedilen adaylar nedenleriyle
        /// raporlanır. Her çalıştırma kendi benzersiz kökünü, her test kökün altında kendi benzersiz klasörünü kullanır.
        /// </summary>
        public static TestRootResult InitTestRoot()
        {
            var r = new TestRootResult();
            var candidates = new List<(string Label, string? Path)>
            {
                ("FOREMAN_TEST_TMP", Environment.GetEnvironmentVariable("FOREMAN_TEST_TMP")),
                ("%TEMP%", Path.GetTempPath()),
                ("Ortak Belgeler", Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments)),
                ("ProgramData", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))
            };
            if (!OperatingSystem.IsWindows()) candidates.Add(("/tmp", "/tmp"));

            string run = "run-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            foreach (var (label, basePath) in candidates)
            {
                if (string.IsNullOrWhiteSpace(basePath)) continue;
                string root = Path.Combine(basePath, "ForemanAppTests", run);
                var check = ProjectForeman.App.Settings.OutputDirectoryPolicy.Check(root);
                if (!check.Ok)
                {
                    r.Notes.Add($"[reddedildi] {label}: {check.Reason}");
                    continue;
                }

                try
                {
                    Directory.CreateDirectory(root);
                    string probe = Path.Combine(root, "yazma-denemesi.txt");
                    File.WriteAllText(probe, "ok");
                    File.Delete(probe);
                }
                catch (Exception ex)
                {
                    r.Notes.Add($"[yazılamadı] {label}: {root} — {ex.Message}");
                    continue;
                }

                r.Ok = true;
                r.Root = root;
                r.Notes.Add($"[seçildi] {label}: {root}");
                _testRoot = root;
                return r;
            }

            return r;
        }

        /// <summary>Her çağrıda test kökü altında yeni ve benzersiz bir klasör.</summary>
        public static string TempDir()
        {
            if (_testRoot == null) throw new InvalidOperationException("Test kökü seçilmedi (InitTestRoot).");
            string d = Path.Combine(_testRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        /// <summary>Bu çalıştırmanın kökünü siler (yalnızca bu çalıştırmanın oluşturduğu klasör).</summary>
        public static string CleanupTestRoot()
        {
            if (_testRoot == null || !Directory.Exists(_testRoot)) return string.Empty;
            try
            {
                Directory.Delete(_testRoot, recursive: true);
                string? parent = Path.GetDirectoryName(_testRoot);
                if (parent != null && Directory.Exists(parent) && Directory.GetFileSystemEntries(parent).Length == 0) Directory.Delete(parent);
                return "Test çıktı kökü silindi: " + _testRoot;
            }
            catch (Exception ex)
            {
                return "Test çıktı kökü silinemedi (elle silinebilir): " + _testRoot + " — " + ex.Message;
            }
        }

        /// <summary>Bir AttemptRecord'un karşılaştırılabilir imzası (geçici klasör/GUID gibi değişken bilgiler hariç).</summary>
        public static string Signature(AttemptRecord a)
        {
            var sb = new StringBuilder();
            sb.Append("attempt=").Append(a.Attempt).Append('\n');
            sb.Append("dev=").Append(a.DeveloperOutput).Append('\n');
            if (a.Scan == null) sb.Append("scan=null\n");
            else
            {
                sb.Append("scan=").Append(a.Scan.State).Append('\n');
                foreach (SastFinding f in a.Scan.Findings) sb.Append("  f ").Append(f.CweId).Append('|').Append(f.Title).Append('|').Append(f.Cvss).Append('|').Append(f.Location).Append('|').Append(f.Snippet).Append('\n');
                foreach (string w in a.Scan.Warnings) sb.Append("  w ").Append(w).Append('\n');
                foreach (string e in a.Scan.Errors) sb.Append("  e ").Append(e).Append('\n');
                foreach (string n in a.Scan.Notes) sb.Append("  n ").Append(n).Append('\n');
            }

            if (a.BuildValidation == null) sb.Append("build=null\n");
            else
            {
                sb.Append("build=").Append(a.BuildValidation.Status).Append('|').Append(a.BuildValidation.ErrorReason).Append('|').Append(a.BuildValidation.TruncatedDiagnostics).Append('\n');
                foreach (BuildDiagnostic d in a.BuildValidation.Diagnostics) sb.Append("  d ").Append(d.ToString()).Append('\n');
            }

            sb.Append("sec=").Append(a.SecurityReport).Append('\n');
            sb.Append("secNote=").Append(a.SecurityNormalizationNote).Append('\n');
            sb.Append("rev=").Append(a.RawReviewerOutput).Append('\n');
            sb.Append("verdict=").Append(a.ReviewerVerdict?.ToString() ?? "null").Append('\n');
            sb.Append("secRan=").Append(a.SecurityAgentRan).Append(" revRan=").Append(a.ReviewerAgentRan).Append('\n');
            sb.Append("stepError=").Append(a.StepError).Append('\n');
            if (a.Gate == null) sb.Append("gate=null\n");
            else
            {
                sb.Append("gate=").Append(a.Gate.Status).Append('|').Append(a.Gate.ReviewedCodeFingerprint).Append('\n');
                foreach (string r in a.Gate.Reasons) sb.Append("  r ").Append(r).Append('\n');
            }

            return NormalizeVolatile(sb.ToString());
        }

        public static string Signature(PipelineResult p)
        {
            var sb = new StringBuilder();
            sb.Append("limit=").Append(p.AttemptLimit).Append(" used=").Append(p.AttemptsUsed).Append('\n');
            sb.Append("abort=").Append(p.AbortReason).Append('\n');
            sb.Append("final=").Append(p.FinalDecision.Status).Append('|').Append(p.FinalDecision.ReviewedCodeFingerprint).Append('\n');
            foreach (string r in p.FinalDecision.Reasons) sb.Append("  r ").Append(r).Append('\n');
            sb.Append("approved=").Append(p.ApprovedCode).Append('\n');
            sb.Append("firstScan=").Append(p.FirstScan == null ? "null" : p.FirstScan.State + "/" + p.FirstScan.Findings.Count).Append('\n');
            foreach (AttemptRecord a in p.Attempts) sb.Append("--\n").Append(Signature(a));
            return NormalizeVolatile(sb.ToString());
        }

        public static string NormalizeVolatile(string s)
        {
            s = Regex.Replace(s, @"foreman-build-[0-9a-fA-F-]{32,36}", "foreman-build-<GUID>");
            return s;
        }

        /// <summary>Zaman damgası ve geçici klasör yollarını normalize eder (iki çalıştırmayı karşılaştırmak için).</summary>
        public static string NormalizeRun(string s, params string[] dirs)
        {
            foreach (string d in dirs.Where(x => !string.IsNullOrEmpty(x)).OrderByDescending(x => x.Length))
            {
                s = s.Replace(d, "<DIR>");
            }

            s = Regex.Replace(s, @"\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}(:\d{2}(\.\d+)?)?( ?[+-]\d{2}:?\d{2}|Z)?", "<TARIH>");
            s = Regex.Replace(s, @"\d{2}\.\d{2}\.\d{4}( \d{2}:\d{2}(:\d{2})?)?", "<TARIH>");
            s = Regex.Replace(s, @"\[\d{2}:\d{2}:\d{2}\]", "[<SAAT>]");
            s = Regex.Replace(s, @"\b\d+(\.\d+)? ?(ms|sn)\b", "<SÜRE>");
            s = Regex.Replace(s, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "<GUID>");
            s = Regex.Replace(s, @"(?<![0-9a-fA-F])[0-9a-fA-F]{32}(?![0-9a-fA-F])", "<GUID32>");
            return NormalizeVolatile(s);
        }

        /// <summary>İki metnin ilk farklı satırını gösterir.</summary>
        public static string FirstDiff(string a, string b)
        {
            string[] la = a.Replace("\r\n", "\n").Split('\n');
            string[] lb = b.Replace("\r\n", "\n").Split('\n');
            int n = Math.Max(la.Length, lb.Length);
            for (int i = 0; i < n; i++)
            {
                string x = i < la.Length ? la[i] : "<YOK>";
                string y = i < lb.Length ? lb[i] : "<YOK>";
                if (x != y) return $"satır {i + 1}:\n    A: {x}\n    B: {y}";
            }

            return "fark yok";
        }
    }
}
