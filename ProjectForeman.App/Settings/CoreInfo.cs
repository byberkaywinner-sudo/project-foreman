using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace ProjectForeman.App.Settings
{
    /// <summary>
    /// Bağlı olunan çekirdeğin (ProjectForeman/Program.cs) kimliği ve salt okunur ayarları.
    /// Değerler çekirdekte private const olduğu için burada yalnızca GÖSTERİM amaçlı tekrarlanır;
    /// ForemanAppTests bunların çekirdek kaynağındaki değerlerle aynı olduğunu doğrular.
    /// </summary>
    public static class CoreInfo
    {
        /// <summary>A paketi + BuildValidator + normalizer satır sonu düzeltmesi + eksik kod bloğunda yeniden deneme + using/SqlClient prompt kuralları ve derleme hatası ipuçları + hafıza/kod bloğu ayıklama ve bağlamlı 2. deneme + prototip kapsamı ve dar düzeltme + görev kapsamı ve hatalı satır geri bildirimi + içerik tabanlı Reviewer ve tutar/oturum kuralı (182/182) çekirdeğinin SHA-256 değeri.</summary>
        public const string ExpectedProgramSha256 = "7595cba02960dc754aebc05bf907e9599e146df61851ef6cb4322b1d349b5c54";

        public const string ApiEndpoint = "http://localhost:1234/v1/chat/completions";
        public const string ModelsEndpoint = "http://localhost:1234/v1/models";
        public const string ModelName = "local-model";
        public const double Temperature = 0.2;
        public const int TimeoutSeconds = 300;
        public const int MaxAttempts = 2;

        private static readonly Lazy<string> SourceText = new Lazy<string>(LoadSource);

        public static string ProgramSource
        {
            get { return SourceText.Value; }
        }

        public static string ProgramSha256
        {
            get
            {
                // Dosya baytları üzerinden (sha256sum ile aynı sonuç)
                byte[] bytes = LoadSourceBytes();
                using (SHA256 sha = SHA256.Create())
                {
                    return Convert.ToHexString(sha.ComputeHash(bytes)).ToLowerInvariant();
                }
            }
        }

        public static bool IsExpectedVersion
        {
            get { return string.Equals(ProgramSha256, ExpectedProgramSha256, StringComparison.Ordinal); }
        }

        public static bool HasBuildValidator
        {
            get
            {
                string s = ProgramSource;
                return s.Contains("public sealed class BuildValidator") &&
                       s.Contains("public static class SchemaConsistencyChecker") &&
                       s.Contains("buildValidator: BuildValidator.Validate");
            }
        }

        public static bool HasPromptAPackage
        {
            get
            {
                string s = ProgramSource;
                return s.Contains("$\"[KULLANICI GÖREVİ]\\n{userTask}\\n\\n[FOREMAN ANALİZİ]\\n{foremanAnalysis}\"") &&
                       s.Contains("$\"[KULLANICI GÖREVİ]\\n{userTask}\\n\\n[PLAN]\\n{plannerTasks}\"");
            }
        }

        public static string VersionLabel
        {
            get
            {
                string shortSha = ProgramSha256.Substring(0, 8);
                if (IsExpectedVersion) return $"A paketi + BuildValidator ({shortSha}…)";
                if (HasBuildValidator && HasPromptAPackage) return $"Beklenmeyen sürüm ({shortSha}…) — A paketi işaretleri var, hash farklı";
                return $"UYUMSUZ ÇEKİRDEK ({shortSha}…) — A paketi/BuildValidator bulunamadı";
            }
        }

        private static byte[] LoadSourceBytes()
        {
            Assembly asm = typeof(CoreInfo).Assembly;
            using (Stream? s = asm.GetManifestResourceStream("ProjectForeman.App.CoreSource.Program.cs"))
            {
                if (s == null) return Array.Empty<byte>();
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        private static string LoadSource()
        {
            return Encoding.UTF8.GetString(LoadSourceBytes());
        }
    }
}
