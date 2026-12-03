using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Tanı kodları ve karar kapısı gerekçe etiketlerinin açıklamaları. Metinler çekirdeğin (BuildValidator,
    /// SchemaConsistencyChecker, SecurityGate, QualityPipeline) davranışından alınmıştır; ForemanAppTests her kodun
    /// çekirdek kaynağında gerçekten üretildiğini doğrular.
    /// </summary>
    public static class CodeCatalog
    {
        public static readonly IReadOnlyDictionary<string, string> BuildCodes = new Dictionary<string, string>
        {
            ["BV001"] = "```csharp bloğu yok; derlenecek C# kodu bulunamadı.",
            ["BV002"] = "```sql bloğu yok veya boş; şema tutarlılığı denetlenemez.",
            ["BV003"] = "Kapanmamış kod çiti (```); dosyalar güvenilir biçimde ayrıştırılamaz.",
            ["BV101"] = "C# varlığındaki basit türlü bir özellik için SQL tablosunda sütun yok.",
            ["BV102"] = "C# özelliği ile SQL sütununun türü uyumsuz.",
            ["BV103"] = "SQL bloğunda çözümlenebilir hiçbir CREATE TABLE yok.",
            ["BV104"] = "CREATE TABLE var ama desteklenmeyen veya çözümlenemeyen biçimde.",
            ["BV105"] = "Id (veya <Sınıf>Id) özellikli C# varlığı için SQL tablosu yok.",
            ["BV201"] = "SQL sütununun C# modelinde karşılığı yok (yalnızca uyarı).",
            ["BV202"] = "SQL tablosu için adı eşleşen C# varlık sınıfı yok."
        };

        public static readonly IReadOnlyDictionary<string, string> GateTags = new Dictionary<string, string>
        {
            ["R1"] = "SAST sonucu yok ya da tarama tamamlanmadı (fail-closed).",
            ["R2"] = "SecurityAgent çalıştırılamadı.",
            ["R3"] = "Reviewer çalıştırılamadı veya kararı belirsiz/geçersiz.",
            ["R4"] = "Engelleyici SAST bulgusu (CVSS eşiği üstü veya belirsiz önem).",
            ["R5"] = "Reviewer kararı FAIL.",
            ["R6"] = "SAST temiz, Security çalıştı, Reviewer PASS.",
            ["N1"] = "Security adımı tamamlanamadı; Reviewer'a içerik aktarılmadı.",
            ["N2"] = "Security raporu bilgi kaybıyla özetlendi; bu durumda PASS verilmez.",
            ["B0"] = "Derleme ve şema tutarlılığı doğrulandı (Roslyn, yalnızca BCL).",
            ["B1"] = "Derleme veya şema tutarlılığı doğrulaması başarısız.",
            ["B2"] = "Derleme hatasına ek olarak engelleyici SAST bulgusu.",
            ["B9"] = "Doğrulayıcı hata verdi; doğrulanmamış kod onaylanamaz."
        };

        public static string ExplainBuildCode(string code)
        {
            string? t;
            if (BuildCodes.TryGetValue(code, out t)) return t;
            if (Regex.IsMatch(code ?? string.Empty, @"^CS\d{4}$")) return "C# derleyici (Roslyn) tanısı.";
            return string.Empty;
        }

        /// <summary>"[B1] metin" → ("B1", "metin"). Etiket yoksa Tag boş döner.</summary>
        public static (string Tag, string Text) SplitReason(string reason)
        {
            Match m = Regex.Match(reason ?? string.Empty, @"^\s*\[([A-Z]\d)\]\s*(.*)$", RegexOptions.Singleline);
            return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : (string.Empty, (reason ?? string.Empty).Trim());
        }

        public static string ExplainTag(string tag)
        {
            string? t;
            return GateTags.TryGetValue(tag ?? string.Empty, out t) ? t : string.Empty;
        }
    }
}
