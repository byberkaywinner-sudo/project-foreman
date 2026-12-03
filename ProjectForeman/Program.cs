using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProjectForeman
{
    // ---------------------------
    // Interface
    // ---------------------------
    public interface IAgent
    {
        Task<string> ExecuteTaskAsync(string taskDescription);
    }

    // ---------------------------
    // Güvenlik Politikası (tek yerde tanımlı sabitler)
    // ---------------------------
    public static class SecurityPolicy
    {
        // CVSS >= bu değer ENGELLEYİCİ sayılır. Önem derecesi çözümlenemeyen (CVSS yok/geçersiz) bulgular da ENGELLEYİCİDİR.
        public const double BlockingCvssThreshold = 7.0;

        // Tüm regex'lerde zaman aşımı; zaman aşımı "temiz tarama" DEĞİL, "tarama başarısız" demektir.
        public static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

        // Reviewer'a gönderilen (normalize edilmiş) Security raporunun KESİN karakter üst sınırı
        public const int MaxReviewerInputChars = 4000;
    }

    public enum GateStatus { Pass, Fail, Error }

    public enum ReviewerVerdict { Pass, Fail, Undecided }

    public enum ScanState { Complete, Partial, Failed }

    // ---------------------------
    // AgentOutputFilter: Foreman/Planner çıktısından ve hafızadan kod bloklarını ayıklar;
    // Developer yanıtında birden fazla blok varsa değerlendirilecek tek C#/SQL çiftini seçer.
    // ---------------------------
    public static class AgentOutputFilter
    {
        public const string RemovedBlockMarker = "[kod bloğu çıkarıldı]";

        public static string StripCodeBlocks(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains("```"))
            {
                return text ?? string.Empty;
            }

            string normalized = text.Replace("\r", string.Empty);
            string stripped = Regex.Replace(normalized, @"```[A-Za-z#+]*[ \t]*\n?.*?```", RemovedBlockMarker,
                RegexOptions.Singleline, SecurityPolicy.RegexTimeout);
            int open = stripped.IndexOf("```", StringComparison.Ordinal);
            if (open >= 0)
            {
                // Kapanmamış çit: sonuna kadar kod sayılır
                stripped = stripped.Substring(0, open) + RemovedBlockMarker;
            }

            return stripped;
        }

        // Yanıtta birden fazla ```csharp veya ```sql bloğu varsa YALNIZCA ilk ```csharp ve ilk ```sql bloğu değerlendirilir.
        // Taranan, derlenen, incelenen ve (PASS ise) diske yazılan metin aynıdır; yok sayılan bloklar hiçbir yere yazılmaz.
        // Kapanmamış çit, tanınmayan dilde blok veya eksik blok varsa metin DEĞİŞMEZ (mevcut fail-closed yollar geçerli kalır).
        public static string SelectEvaluatedBlocks(string developerOutput, out int droppedBlocks)
        {
            droppedBlocks = 0;
            FenceParseResult parsed = CodeFenceParser.Parse(developerOutput);
            if (parsed.HasUnclosedFence || parsed.Blocks.Any(b => b.Kind == "other"))
            {
                return developerOutput;
            }

            List<FencedBlock> cs = parsed.Blocks.Where(b => b.Kind == "csharp").ToList();
            List<FencedBlock> sql = parsed.Blocks.Where(b => b.Kind == "sql").ToList();
            if (cs.Count == 0 || sql.Count == 0 || (cs.Count == 1 && sql.Count == 1))
            {
                return developerOutput;
            }

            droppedBlocks = cs.Count - 1 + sql.Count - 1;
            return "```csharp\n" + cs[0].Text.Trim() + "\n```\n```sql\n" + sql[0].Text.Trim() + "\n```";
        }
    }

    // ---------------------------
    // ProjectMemory (Hafıza Sistemi)
    // ---------------------------
    public static class ProjectMemory
    {
        public static List<string> History { get; } = new List<string>();

        public static void AddLog(string log)
        {
            if (string.IsNullOrWhiteSpace(log))
            {
                return;
            }

            string timestamp = DateTime.Now.ToString("HH:mm:ss");
            History.Add($"[{timestamp}] {log}");
        }

        public static string GetContext()
        {
            if (History.Count == 0)
            {
                return "Henüz kayıtlı bir proje geçmişi yok. Bu ilk görev.";
            }

            // Hafıza her ajanın system prompt'una eklenir. Kod blokları ve uzun çıktılar modele geri verilmez:
            // küçük modeller hafızadaki kodu yanıtına aynen kopyalıyordu (yinelenen sınıflar, SqlConnection, örnek Main).
            // History tam kalır (denetim/test); yalnızca modele giden bağlam kısaltılır.
            var entries = new List<string>();
            int total = 0;
            for (int i = History.Count - 1; i >= 0; i--)
            {
                string e = AgentOutputFilter.StripCodeBlocks(History[i]).Trim();
                if (e.Length > MaxEntryChars)
                {
                    e = e.Substring(0, MaxEntryChars).TrimEnd() + " …";
                }

                if (total + e.Length > MaxContextChars)
                {
                    break;
                }

                entries.Insert(0, e);
                total += e.Length;
            }

            return "=== Proje Hafızası (Önceki Adımlar ve Mimari Kararlar) ===\n" +
                   "(Yalnızca bağlamdır; bu metni veya içindeki kodu yanıtına KOPYALAMA. Kod blokları hafızaya alınmaz.)\n" +
                   string.Join("\n---\n", entries) +
                   "\n=== Hafıza Sonu ===";
        }

        public const int MaxEntryChars = 400;
        public const int MaxContextChars = 2400;
    }

    // ---------------------------
    // Ortak HTTP Altyapısı (Tüm ajanlar tarafından paylaşılır)
    // ---------------------------
    public static class LocalAiClient
    {
        private const int TimeoutSeconds = 300;

        // NOT: HttpClient.Timeout varsayılanı 100 sn'dir ve CancellationToken'dan bağımsız olarak devreye girer.
        // Bu yüzden 300 sn'lik süreyi hem HttpClient'a hem de CancellationTokenSource'a veriyoruz.
        private static readonly HttpClient _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(TimeoutSeconds)
        };

        private const string ApiEndpoint = "http://localhost:1234/v1/chat/completions";

        // Bir ajan yanıtının hata mesajı olup olmadığını belirler (hata metni bir sonraki ajana aktarılmaz)
        public static bool IsErrorResponse(string? response)
        {
            if (string.IsNullOrWhiteSpace(response))
            {
                return true;
            }

            return response.StartsWith("Hata:", StringComparison.OrdinalIgnoreCase) ||
                   response.StartsWith("Beklenmeyen hata:", StringComparison.OrdinalIgnoreCase);
        }

        public static async Task<string> SendChatRequestAsync(string systemPrompt, string userContent)
        {
            if (string.IsNullOrWhiteSpace(userContent))
            {
                return "Hata: Girdi (input) boş olamaz.";
            }

            try
            {
                // Hafızadaki bağlam (context), sistem prompt'una enjekte edilir
                string enrichedSystemPrompt = $"{systemPrompt}\n\n{ProjectMemory.GetContext()}";

                var requestBody = new
                {
                    model = "local-model",
                    messages = new object[]
                    {
                        new { role = "system", content = enrichedSystemPrompt },
                        new { role = "user", content = userContent }
                    },
                    temperature = 0.2

                };

                string jsonPayload = JsonConvert.SerializeObject(requestBody);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));

                HttpResponseMessage response;
                try
                {
                    response = await _httpClient.PostAsync(ApiEndpoint, content, cts.Token);
                }
                catch (TaskCanceledException)
                {
                    return "Hata: İstek zaman aşımına uğradı. Yerel AI sunucusu yanıt vermedi.";
                }

                string responseBody = await response.Content.ReadAsStringAsync() ?? string.Empty;

                if (!response.IsSuccessStatusCode)
                {
                    return $"Hata: Sunucu {(int)response.StatusCode} kodu döndürdü. Detay: {responseBody}";
                }

                JObject parsed = JObject.Parse(responseBody);
                string result = parsed["choices"]?[0]?["message"]?["content"]?.ToString() ?? string.Empty;

                return string.IsNullOrWhiteSpace(result)
                    ? "Hata: Sunucudan beklenen formatta yanıt alınamadı."
                    : result.Trim();
            }
            catch (HttpRequestException ex)
            {
                return $"Hata: Bağlantı kurulamadı. Yerel AI sunucusunun (localhost:1234) çalıştığından emin olun. Detay: {ex.Message}";
            }
            catch (JsonException ex)
            {
                return $"Hata: Yanıt JSON formatında ayrıştırılamadı. Detay: {ex.Message}";
            }
            catch (Exception ex)
            {
                return $"Beklenmeyen hata: {ex.Message}";
            }
        }
    }

    // ---------------------------
    // ForemanAgent
    // ---------------------------
    public class ForemanAgent : IAgent
    {
        private const string SystemPrompt =
            "Sen Project Foreman'ın şantiye şefisin. Kullanıcının görevini analiz et. Görevin alanını " +
            "(ör. bankacılık, kütüphane, e-ticaret) ve kullanıcının kendi terimlerini AYNEN koru; görevde olmayan " +
            "bir alana, örneğe veya varlığa geçme. Yanıtın yalnızca şu dört satırdan oluşsun:\n" +
            "ALAN: <tek ifade>\n" +
            "VARLIKLAR: <yalnızca görevin gerektirdiği ana veri varlıkları, tekil adlarla; en fazla 4, sayıyı doldurmak için varlık ekleme>\n" +
            "İŞLEMLER: <yalnızca görevde istenen temel işlemler; en fazla 4>\n" +
            "GÜVENLİK: <yalnızca görevin gerektirdiği güvenlik ihtiyaçları (ör. parola saklama, yetkisiz işlem, bakiye/stok tutarlılığı)>\n" +
            "KAPSAM: Kullanıcı görevinde istenmeyen varlık veya özellik EKLEME (ör. görevde geçmiyorsa anahtar/özel anahtar saklama, " +
            "bildirim, rol yönetimi, raporlama).\n" +
            "KOD YAZMA: Kod, örnek kullanım veya ``` bloğu yazma; kodu Developer yazar.\n" +
            "TOKEN EKONOMİSİ KURALI: En fazla 100 kelime. Selam, giriş veya açıklama yazma.";

        public async Task<string> ExecuteTaskAsync(string taskDescription)
        {
            // Model kural dışı kod yazarsa kod sonraki ajana ve hafızaya taşınmaz
            return AgentOutputFilter.StripCodeBlocks(await LocalAiClient.SendChatRequestAsync(SystemPrompt, taskDescription));
        }
    }

    // ---------------------------
    // PlannerAgent
    // ---------------------------
    public class PlannerAgent : IAgent
    {
        private const string SystemPrompt =
            "Sen Project Foreman'ın Planlamacısısın (Planner). Girdide [KULLANICI GÖREVİ] ve [FOREMAN ANALİZİ] bulunur. " +
            "Kullanıcının alanını ve terimlerini koru; başka bir alana ait varlık ekleme. Yanıtın iki bölümden oluşsun:\n" +
            "VERİ SÖZLEŞMESİ: Her varlık için tek satır: <Ad>: Id int, <alan> <tür>, ... Türler yalnızca: int, string, " +
            "decimal, bool, DateTime. Her varlıkta Id int olsun; ilişkiyi <Varlık>Id int alanıyla kur. En fazla 4 varlık. " +
            "Parola gereken varlıkta düz parola alanı YAZMA; SifreHash string ve SifreSalt string alanlarını kullan.\n" +
            "GÖREVLER: Developer'ın uygulayacağı en fazla 6 numaralı teknik görev; her biri tek cümle.\n" +
            "KAPSAM: Yalnızca [KULLANICI GÖREVİ]'nde istenen varlık ve işlemleri planla. Foreman analizinde görevde istenmeyen bir varlık/özellik " +
            "(ör. anahtar saklama) varsa onu plana ALMA.\n" +
            "KOD YAZMA: Kod, örnek kullanım veya ``` bloğu yazma; kodu Developer yazar.\n" +
            "TOKEN EKONOMİSİ KURALI: En fazla 150 kelime. Selam, giriş veya açıklama yazma.";

        public async Task<string> ExecuteTaskAsync(string taskDescription)
        {
            // Model kural dışı kod yazarsa (ör. SqlConnection'lı örnek) kod Developer'ın girdisine ve hafızaya taşınmaz
            return AgentOutputFilter.StripCodeBlocks(await LocalAiClient.SendChatRequestAsync(SystemPrompt, taskDescription));
        }
    }

    // ---------------------------
    // DeveloperAgent
    // ---------------------------
    public class DeveloperAgent : IAgent
    {
        private const string SystemPrompt =
            "Sen Project Foreman'ın Yazılımcısısın (Developer). Girdideki [KULLANICI GÖREVİ] ile [PLAN] içindeki " +
            "VERİ SÖZLEŞMESİ ve GÖREVLER'i, görevin kendi alanında uygula. Başka bir alana ait sınıf veya tablo yazma.\n" +
            "ÇIKTI (ZORUNLU ŞABLON): Yanıtın tam olarak İKİ kod bloğundan oluşur, önce C#, sonra SQL. İkisi de ZORUNLUDUR; " +
            "SQL bloğu olmayan yanıt reddedilir. Bunların dışında hiçbir metin yazma:\n" +
            "```csharp\nusing System;\nusing System.Collections.Generic;\nusing System.Linq;\nusing System.Security.Cryptography;\nusing System.Text;\n// C# sınıfları ve servisleri\n```\n" +
            "```sql\nCREATE TABLE ... ( ... );\n```\n" +
            "C# KURALLARI:\n" +
            "1) .NET 8 ve yalnızca .NET temel kütüphanesi (BCL). NuGet paketi YOK (BCrypt.Net, Entity Framework, Dapper, " +
            "SqlClient kullanma). C# kodu veritabanına bağlanmaz; veriyi List<T> ile bellekte tutar.\n" +
            "USING KURALI: C# dosyası şu beş satırla BAŞLAR: using System; using System.Collections.Generic; using System.Linq; " +
            "using System.Security.Cryptography; using System.Text;\n" +
            "VERİTABANI YASAĞI: SqlConnection, SqlCommand, System.Data.SqlClient ve Microsoft.Data.SqlClient ASLA kullanma. " +
            "Veriyi yalnızca bellek içi List<T> koleksiyonlarında tut. SQL yalnızca ayrı ```sql bloğunda şema (CREATE TABLE) olarak yazılır.\n" +
            "TEK BLOK KURALI: Tüm C# kodu TEK bir ```csharp bloğunda olsun ve her sınıf bir kez tanımlansın. Program sınıfı, Main metodu " +
            "veya örnek kullanım yazma. Proje hafızasını veya önceki ajanların metnini yanıtına kopyalama.\n" +
            "TUTAR KURALI: Tutar/miktar/adet alan her metot, değer <= 0 ise istisna fırlatsın (negatif tutarla ters yönde para çekilemesin).\n" +
            "OTURUM KURALI: Giriş gerektiren işlemler (para transferi, bakiye sorgulama vb.) işlemi yapan kullanıcıyı e-posta/ID parametresinden " +
            "DEĞİL, GirisYap'ın başarılı girişte ürettiği oturum anahtarından (Guid; bellekte Dictionary<string,int>) bulsun. Alıcı e-posta/ID ile " +
            "seçilebilir. Parola yalnızca kayıt ve giriş metotlarında kullanılır; başka metoda parametre olarak taşınmaz.\n" +
            "2) Çağırdığın her metot ve sınıf bu kodda tanımlı olsun. Constructor çağrıları, tanımladığın parametrelerle " +
            "birebir uyumlu olsun. Gerekli using satırlarını ekle.\n" +
            "3) Sözleşmedeki her varlık için bir sınıf yaz: public int Id { get; set; } ve diğer alanlar { get; set; } özelliği olarak.\n" +
            "4) Parolayı düz metin saklama veya karşılaştırma. Kayıt metodunun İÇİNDE: byte[] salt = RandomNumberGenerator.GetBytes(16); " +
            "byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32); sonra " +
            "SifreHash = Convert.ToBase64String(hash), SifreSalt = Convert.ToBase64String(salt). Giriş metodunun İÇİNDE aynı " +
            "tuzla yeniden hesapla ve CryptographicOperations.FixedTimeEquals ile karşılaştır (using System.Security.Cryptography;). " +
            "Sınıf ve metot adları kullandığın algoritmayı doğru anlatsın.\n" +
            "5) Gizli anahtar veya API şifresini koda yazma; gerekiyorsa metot içinde Environment.GetEnvironmentVariable ile oku.\n" +
            "6) Para veya stok işlemlerinde sıfır/negatif tutarı ve yetersiz bakiye veya stoku reddet.\n" +
            "7) Güvenlik denetiminden kaçmak için ad veya yapı değiştirme; güvenli davranışı gerçekten uygula.\n" +
            "SQL KURALLARI (SQL yalnızca şema tanımıdır, çalıştırılmaz):\n" +
            "8) Yalnızca CREATE TABLE <Ad> ( ... ); biçimini kullan. Tablo adı C# sınıf adıyla, sütun adları özellik adlarıyla aynı olsun.\n" +
            "9) Her C# varlık sınıfı için bir tablo ve her tablo için bir C# varlık sınıfı olsun; fazladan tablo yazma.\n" +
            "10) Tür eşlemesi: int=INT, string=NVARCHAR(200), decimal=DECIMAL(18,2), bool=BIT, DateTime=DATETIME2.\n" +
            "TOKEN EKONOMİSİ KURALI: Sohbet, açıklama veya selam yazma. Kodu kısa ve derlenebilir tut; en fazla 4 varlık.";

        public async Task<string> ExecuteTaskAsync(string taskDescription)
        {
            return await LocalAiClient.SendChatRequestAsync(SystemPrompt, taskDescription);
        }
    }

    // ---------------------------
    // SecurityAgent (Hibrit: SAST bulguları + Developer kodu alır)
    // ---------------------------
    public class SecurityAgent : IAgent
    {
        private const string SystemPrompt =
            "Sen Project Foreman'ın Siber Güvenlik Uzmanısın (Red Team / Penetration Tester). " +
            "Girdi iki bölümden oluşur: [C# SAST MOTORU BULGULARI] (deterministik tarayıcının kesin tespitleri) " +
            "ve [DEVELOPER KODU]. " +
            "GÖREVİN: (1) SAST motorunun bulduğu CWE açıklarını koda bakarak ONAYLA veya yanlış pozitifse belirt. " +
            "(2) SAST'ın kaçırdığı ekstra mantıksal açıklar (yetkilendirme hataları, eksik girdi doğrulama, " +
            "zayıf kriptografi vb.) varsa bunları da bul ve her birine [CWE-XXX] etiketi ile 'CVSS Risk Skoru: X.X' ata. " +
            "Girdide [SAST ONAYI] varsa bulgu yokluğu bir güvenlik riski DEĞİLDİR; zafiyet uydurma. " +
            "Girdide [SAST DOĞRULANAMADI] varsa tarama güvenlik onayı DEĞİLDİR; bunu belirt. " +
            "ÇIKTI KURALLARI (BAĞLAYICI): Developer kodunu yanıtında ASLA yeniden üretme; C# veya SQL kodunu, kod satırlarını " +
            "ya da uzun alıntıları kopyalama; markdown kod çiti (```) açma; yeni kod yazma. " +
            "Yalnızca bulguları yaz: CWE numarası, önem derecesi, etkilenen bileşenin KISA adı ve düzeltme önerisi. " +
            "SAST bulgusu varsa onu kısaca değerlendir. SAST temizse bunu tek kısa cümleyle belirt, uzun açıklama yazma. " +
            "TOKEN EKONOMİSİ KURALI: Yanıtını KESİNLİKLE en fazla 120 kelime ve 1500 karakter ile sınırla. Kısa, net, madde madde yaz; " +
            "her madde formatı: [CWE-XXX] Bileşen - CVSS X.X - Kısa çözüm. Selam, giriş veya gevezelik yapma. " +
            "PROTOTİP KAPSAMI: Kod, yalnızca .NET BCL ve bellek içi List<T> kullanan bir prototiptir; veritabanı bağlantısı, " +
            "çalıştırılan SQL, ağ/HTTP, dosya ve harici loglama YOKTUR. Riski bu kodda bulunmayan bir bileşene bağlı maddeleri " +
            "(çalıştırılmayan SQL için injection, HTTPS, rate limiting, veritabanı transaction'ı, harici loglama, dağıtım) [CWE-XXX] olarak YAZMA; " +
            "gerekirse '[ÖNERİ] Bileşen - kısa öneri' biçiminde yaz. Koddaki somut açıklar (yetkilendirme/IDOR, girdi doğrulama, " +
            "zayıf veya yanlış kriptografi, düz metin parola, bakiye/tutar mantığı) HER ZAMAN [CWE-XXX] olarak yazılır; bunlar ASLA [ÖNERİ] değildir. " +
            "ETİKET KURALI: [CWE-XXX] etiketini YALNIZCA bu kodda gerçekten var olan, sömürülebilir somut bir açık için kullan. Olumlu tespitleri ve " +
            "övgüleri (ör. 'PBKDF2 ve FixedTimeEquals doğru kullanılmış') ASLA [CWE-XXX] ile başlatma; bunları yalnızca [SAST ONAYI] satırında kısaca yaz. " +
            "Kodda SQL bağlantısı veya çalıştırılan SQL sorgusu yoksa [CWE-89] yazma. .NET'te var olmayan bir API veya metot önerme " +
            "(CryptographicOperations.FixedTimeEquals doğru sabit süreli karşılaştırmadır).";

        public async Task<string> ExecuteTaskAsync(string taskDescription)
        {
            return await LocalAiClient.SendChatRequestAsync(SystemPrompt, taskDescription);
        }
    }

    // ---------------------------
    // ReviewerOutputParser: serbest metni PASS / FAIL / UNDECIDED'a çevirir (fail-closed)
    // ---------------------------
    // UYARI: Bu bir doğal dil anlayışı DEĞİLDİR; kelime tabanlı, muhafazakâr bir doğrulayıcıdır.
    // PASS yalnızca ilk satır TAM OLARAK "PASS" / "KARAR: PASS" ise ve metinde olumsuz/çelişkili işaret yoksa üretilir.
    public static class ReviewerOutputParser
    {
        private static readonly HashSet<string> NegativeWords = new HashSet<string>
        {
            "BASARISIZ", "BASARISIZLIK", "KALDI", "RED", "REDDEDILDI", "REDDEDILDIR",
            "GECMEDI", "REJECT", "REJECTED", "DEGIL", "DEGILDIR"
        };

        private static readonly HashSet<string> NegationWords = new HashSet<string> { "NOT", "NO", "NEVER", "CANNOT" };

        public static ReviewerVerdict Parse(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return ReviewerVerdict.Undecided;
            }

            string norm = Normalize(raw);
            List<string> allWords = Words(norm);
            if (allWords.Count == 0)
            {
                return ReviewerVerdict.Undecided;
            }

            // "NOT PASS", "NO PASS", "PASS DEĞİL" => açıkça olumsuz
            for (int i = 0; i < allWords.Count; i++)
            {
                bool isPassLike = allWords[i] == "PASS" || allWords[i] == "PASSED" || allWords[i] == "PASSES";
                if (!isPassLike)
                {
                    continue;
                }

                if (i > 0 && NegationWords.Contains(allWords[i - 1]))
                {
                    return ReviewerVerdict.Fail;
                }

                if (i + 1 < allWords.Count && (allWords[i + 1] == "DEGIL" || allWords[i + 1] == "DEGILDIR"))
                {
                    return ReviewerVerdict.Fail;
                }
            }

            bool failWord = allWords.Any(w => w.StartsWith("FAIL", StringComparison.Ordinal) || NegativeWords.Contains(w));
            bool passWord = allWords.Contains("PASS");

            if (failWord && passWord)
            {
                return ReviewerVerdict.Undecided; // çelişkili işaret
            }

            if (failWord)
            {
                return ReviewerVerdict.Fail;
            }

            string firstLine = norm.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
            List<string> first = Words(firstLine);

            bool firstIsPass =
                first.SequenceEqual(new[] { "PASS" }) ||
                first.SequenceEqual(new[] { "KARAR", "PASS" }) ||
                first.SequenceEqual(new[] { "VERDICT", "PASS" });

            return firstIsPass ? ReviewerVerdict.Pass : ReviewerVerdict.Undecided;
        }

        public static string ToCanonical(ReviewerVerdict v)
        {
            switch (v)
            {
                case ReviewerVerdict.Pass: return "PASS";
                case ReviewerVerdict.Fail: return "FAIL";
                default: return "UNDECIDED";
            }
        }

        // Türkçe karakter/aksan duyarsız, büyük harf
        private static string Normalize(string raw)
        {
            string decomposed = raw.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                sb.Append(c == '\u0131' ? 'i' : c); // dotless ı
            }

            return sb.ToString().ToUpperInvariant().Replace("\r", string.Empty);
        }

        private static List<string> Words(string upper)
        {
            return Regex.Matches(upper, "[A-Z]+", RegexOptions.None, SecurityPolicy.RegexTimeout)
                .Cast<Match>()
                .Select(m => m.Value)
                .ToList();
        }
    }

    // ---------------------------
    // ReviewerAgent (kontrollü çıktı biçimi + C# tarafında doğrulama)
    // ---------------------------
    public class ReviewerAgent : IAgent
    {
        private const string SystemPrompt =
            "Sen bir baş denetmensin. Gelen siber güvenlik raporunu incele. " +
            "Yanıtın TEK satır olmalı ve şu iki biçimden BİRİ olmalı: \"KARAR: PASS\" veya \"KARAR: FAIL\". " +
            "ETİKETE DEĞİL İÇERİĞE BAK. Bir madde koddaki somut, sömürülebilir bir açığı anlatıyorsa etiketi [CWE-XXX], [ÖNERİ] veya etiketsiz " +
            "olsun \"KARAR: FAIL\" yaz: yetkilendirme/IDOR (işlemi yapan kullanıcı doğrulanmıyor), eksik tutar veya girdi doğrulaması " +
            "(negatif/sıfır tutar), düz metin veya zayıf parola, yanlış kriptografi, bakiye mantığı hatası. " +
            "Raporda [SAST ONAYI] varsa ve maddelerin hepsi yalnızca olumlu değerlendirme (açık anlatmayan, 'doğru/güvenli/iyi bir uygulama' diyen " +
            "maddeler; başında [CWE-XXX] olsa bile) veya bu kodda bulunmayan altyapıya ait öneriler (çalıştırılmayan SQL için injection, HTTPS, " +
            "rate limiting, veritabanı transaction'ı, harici loglama) ise \"KARAR: PASS\" yaz. Hiç bulgu yoksa \"KARAR: PASS\" yaz. " +
            "Başka hiçbir metin, açıklama veya noktalama ekleme.";

        // Denetim izi için modelin ham çıktısı (karar yalnızca normalize edilmiş sonuçtan alınır)
        public string LastRawOutput { get; private set; } = string.Empty;

        public async Task<string> ExecuteTaskAsync(string taskDescription)
        {
            LastRawOutput = string.Empty;
            string raw = await LocalAiClient.SendChatRequestAsync(SystemPrompt, taskDescription);
            LastRawOutput = raw ?? string.Empty;

            // Hata mesajları olduğu gibi döner (üst katman retry/sonlandırma kararı verir)
            if (LocalAiClient.IsErrorResponse(raw))
            {
                return raw ?? string.Empty;
            }

            return ReviewerOutputParser.ToCanonical(ReviewerOutputParser.Parse(raw));
        }
    }

    // ---------------------------
    // Ortak kod çiti (```) ayrıştırıcısı: Tarayıcı ve FileGenerator AYNI blokları görür
    // ---------------------------
    public class FencedBlock
    {
        public string Language { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;

        // "csharp" | "sql" | "other"
        public string Kind
        {
            get
            {
                string l = Language.Trim().ToLowerInvariant();
                if (l == "csharp" || l == "cs" || l == "c#") return "csharp";
                if (l == "sql" || l == "tsql") return "sql";
                return "other";
            }
        }
    }

    public class FenceParseResult
    {
        public List<FencedBlock> Blocks { get; } = new List<FencedBlock>();
        public bool HasUnclosedFence { get; set; }

        public string JoinKind(string kind)
        {
            return string.Join("\n\n", Blocks.Where(b => b.Kind == kind).Select(b => b.Text.Trim()));
        }
    }

    public static class CodeFenceParser
    {
        public static FenceParseResult Parse(string source)
        {
            var result = new FenceParseResult();
            string normalized = (source ?? string.Empty).Replace("\r", string.Empty);

            MatchCollection matches = Regex.Matches(
                normalized,
                @"```([A-Za-z#+]*)[ \t]*\n?(.*?)```",
                RegexOptions.Singleline,
                SecurityPolicy.RegexTimeout);

            foreach (Match m in matches)
            {
                string text = m.Groups[2].Value;
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                result.Blocks.Add(new FencedBlock { Language = m.Groups[1].Value, Text = text });
            }

            int fenceCount = Regex.Matches(normalized, "```", RegexOptions.None, SecurityPolicy.RegexTimeout).Count;
            result.HasUnclosedFence = fenceCount % 2 == 1;
            return result;
        }
    }

    // ---------------------------
    // SAST: Bulgu ve Sonuç Modelleri
    // ---------------------------
    public class SastFinding
    {
        public string CweId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public double Cvss { get; set; }
        public string Location { get; set; } = string.Empty;
        public string Snippet { get; set; } = string.Empty;

        // Önem derecesi geçerli bir CVSS (0 < x <= 10) olarak çözümlenebiliyor mu?
        public bool SeverityKnown
        {
            get { return !double.IsNaN(Cvss) && Cvss > 0.0 && Cvss <= 10.0; }
        }

        // POLİTİKA: CVSS >= eşik engelleyicidir. Önemi çözümlenemeyen bulgu SESSİZCE önemsiz sayılmaz; engelleyicidir.
        public bool IsBlocking
        {
            get { return !SeverityKnown || Cvss >= SecurityPolicy.BlockingCvssThreshold; }
        }

        public string Severity
        {
            get
            {
                if (!SeverityKnown) return "Belirsiz";
                if (Cvss >= 9.0) return "Kritik";
                if (Cvss >= 7.0) return "Yüksek";
                if (Cvss >= 4.0) return "Orta";
                return "Düşük";
            }
        }
    }

    public class ScanResult
    {
        public List<SastFinding> Findings { get; } = new List<SastFinding>();

        // Tarama eksik/kısmi: kapanmamış çit, kod bloğu yok, eksik C#/SQL bloğu, tanınmayan dil vb.
        public List<string> Warnings { get; } = new List<string>();

        // Tarama başarısız: istisna, regex zaman aşımı, boş girdi vb.
        public List<string> Errors { get; } = new List<string>();

        // Bilgilendirme (taramayı geçersiz kılmaz)
        public List<string> Notes { get; } = new List<string>();

        public ScanState State
        {
            get
            {
                if (Errors.Count > 0) return ScanState.Failed;
                if (Warnings.Count > 0) return ScanState.Partial;
                return ScanState.Complete;
            }
        }

        public bool Completed
        {
            get { return State == ScanState.Complete; }
        }

        public IEnumerable<SastFinding> BlockingFindings
        {
            get { return Findings.Where(f => f.IsBlocking); }
        }

        public static ScanResult Failure(string reason)
        {
            var r = new ScanResult();
            r.Errors.Add(reason);
            return r;
        }

        public string StateLabel
        {
            get
            {
                switch (State)
                {
                    case ScanState.Complete: return "Tamamlandı";
                    case ScanState.Partial: return "KISMİ / doğrulanamadı";
                    default: return "BAŞARISIZ";
                }
            }
        }

        // Konsol çıktısı
        public string ToConsoleText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Tarama durumu: {StateLabel}");
            foreach (string e in Errors) sb.AppendLine($"  [HATA] {e}");
            foreach (string w in Warnings) sb.AppendLine($"  [UYARI] {w}");
            foreach (string n in Notes) sb.AppendLine($"  [NOT] {n}");

            if (Findings.Count == 0)
            {
                sb.Append(Completed
                    ? "Kural tabanlı tarayıcı herhangi bir bulgu tespit etmedi."
                    : "Tarama tamamlanamadığı için 'bulgu yok' sonucu DOĞRULANAMADI.");
                return sb.ToString();
            }

            int i = 1;
            foreach (SastFinding f in Findings)
            {
                sb.AppendLine($"[{i}] {f.CweId} | CVSS (tahmini): {f.Cvss:0.0} ({f.Severity}){(f.IsBlocking ? " | ENGELLEYİCİ" : string.Empty)} | {f.Location}");
                sb.AppendLine($"    Açık  : {f.Title}");
                sb.AppendLine($"    Kod   : {f.Snippet}");
                i++;
            }

            double max = Findings.Max(f => f.Cvss);
            sb.Append($"Toplam bulgu: {Findings.Count} (engelleyici: {BlockingFindings.Count()}) | En yüksek tahmini CVSS: {max:0.0}");
            return sb.ToString();
        }

        // SecurityAgent'a gidecek kompakt metin (token tasarrufu için kısa tutulur)
        public string ToPromptText()
        {
            if (!Completed)
            {
                // Onay metni YALNIZCA tarama gerçekten tamamlandığında üretilir
                var parts = Errors.Concat(Warnings).ToList();
                string reasons = parts.Count == 0 ? "bilinmeyen neden" : string.Join("; ", parts);
                string found = Findings.Count == 0
                    ? string.Empty
                    : "\nKısmi bulgular:\n" + BuildFindingLines();
                return "[SAST DOĞRULANAMADI: Tarama tamamlanamadı (" + reasons + "). Bu bir güvenlik onayı DEĞİLDİR.]" + found;
            }

            if (Findings.Count == 0)
            {
                return "[SAST ONAYI: Kural tabanlı taramada HİÇBİR ZAFİYET BULUNMADI. " +
                       "Kod temel güvenlik kurallarını geçmiştir. " +
                       "Sadece çok kritik bir mantık hatası yoksa kodu ONAYLA ve zafiyet uydurma.]";
            }

            return BuildFindingLines();
        }

        // Düzeltme talimatına eklenecek yalnızca engelleyici bulgular
        public string ToBlockingPromptText()
        {
            return BuildFindingLines(BlockingFindings);
        }

        private string BuildFindingLines()
        {
            return BuildFindingLines(Findings);
        }

        private static string BuildFindingLines(IEnumerable<SastFinding> findings)
        {
            var sb = new StringBuilder();
            foreach (SastFinding f in findings)
            {
                string shortSnippet = f.Snippet.Length > 70 ? f.Snippet.Substring(0, 70) + "..." : f.Snippet;
                string cvss = f.SeverityKnown ? $"CVSS {f.Cvss:0.0}" : "CVSS belirsiz";
                sb.AppendLine($"- {f.CweId} ({cvss}) {f.Location}: {f.Title} | {shortSnippet}");
            }

            return sb.ToString().TrimEnd();
        }

        // Markdown tablosu (Denetim raporu için; kod parçaları gizli bilgilerden arındırılır)
        public string ToMarkdownTable()
        {
            if (Findings.Count == 0)
            {
                return Completed
                    ? "_Kural tabanlı tarayıcı herhangi bir bulgu tespit etmedi._"
                    : "_Bulgu listesi boş, ancak tarama tamamlanmadığı için bu 'temiz' anlamına GELMEZ._";
            }

            var sb = new StringBuilder();
            sb.AppendLine("| # | CWE | Açık | CVSS (tahmini) | Önem | Engelleyici | Konum | Kod Parçası |");
            sb.AppendLine("|---|-----|------|----------------|------|-------------|-------|-------------|");
            int i = 1;
            foreach (SastFinding f in Findings)
            {
                string snippet = AuditRedactor.Redact(f.Snippet).Replace("|", "\\|").Replace("`", "'");
                string cvss = f.SeverityKnown ? f.Cvss.ToString("0.0", CultureInfo.InvariantCulture) : "?";
                sb.AppendLine($"| {i} | {f.CweId} | {f.Title.Replace("|", "\\|")} | {cvss} | {f.Severity} | {(f.IsBlocking ? "Evet" : "Hayır")} | {f.Location} | `{snippet}` |");
                i++;
            }

            return sb.ToString().TrimEnd();
        }
    }

    // ---------------------------
    // StaticVulnerabilityScanner (Kural Tabanlı C# SAST Motoru)
    // ---------------------------
    // SINIRLAMALAR (heuristik): satır tabanlı regex + hafif bir kapsam (brace) çözümlemesi kullanır.
    // Veri akışı/tür analizi YAPMAZ; çok satırlı ifadeleri, yansımayı, başka dosyalardaki kodu ve
    // enterpolasyonlu string içindeki iç içe tırnakları güvenilir şekilde çözümleyemez.
    // "Bulgu yok" = "kural seti bir şey yakalamadı"; "güvenli" kanıtı değildir.
    public static class StaticVulnerabilityScanner
    {
        private enum CodeLanguage { CSharp, Sql, Unknown }

        private enum RuleScope { Any, CSharpOnly, SqlOnly }

        private class CodeBlock
        {
            public CodeLanguage Language { get; set; }
            public string Text { get; set; } = string.Empty;
            public string Label { get; set; } = string.Empty;
        }

        private class ScanRule
        {
            public string CweId { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public double Cvss { get; set; }
            public RuleScope Scope { get; set; }
            public Regex[] Patterns { get; set; } = Array.Empty<Regex>();
        }

        private class Scope
        {
            public int StartLine { get; set; }
            public int EndLine { get; set; }
            public string Header { get; set; } = string.Empty;
            public bool IsType { get; set; }
            public bool IsMethodLike { get; set; }
        }

        private class PreparedBlock
        {
            public CodeBlock Block { get; set; } = new CodeBlock();
            public string[] Lines { get; set; } = Array.Empty<string>(); // yorum + string içeriği maskeli
            public string FullCode { get; set; } = string.Empty;
            public List<Scope> Scopes { get; set; } = new List<Scope>();
        }

        private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private const string SqlKw = @"(?:SELECT\s|INSERT\s+INTO|UPDATE\s|DELETE\s+FROM)";
        private const int MaxFindingsPerCwe = 25;

        // Kaynağı/niteliği doğrulanamayan parola benzeri veri aktarımı: kesin CWE-256 DEĞİLDİR, engelleyici değildir (CVSS 4.0)
        public const string UncertainPasswordId = "UNVERIFIED-PW";

        private static Regex R(string pattern)
        {
            return new Regex(pattern, Opts, SecurityPolicy.RegexTimeout);
        }

        // ---- Parola koruması: SADECE parola için tasarlanmış KDF kullanımı yeterli sayılır ----
        // SHA-256/512 tek başına YETERLİ DEĞİLDİR (hızlı hash, tuz/iş faktörü yok).

        // NOT: Aşağıdaki listeler, bilinen genel API ADLARINI tanır. Tarayıcı, taranan kodun hangi NuGet
        // paketlerine sahip olduğunu BİLMEZ; bir API'nin projede gerçekten kurulu olduğunu doğrulamaz.
        // Bir sınıf adında "BCrypt"/"Argon2"/"Hasher" geçmesi tek başına güvenli hash kanıtı DEĞİLDİR.

        // BCrypt.Net-Next: tam nitelikli çağrı her bağlamda kabul edilir
        private static readonly Regex BCryptQualified = R(
            @"\bBCrypt\s*\.\s*Net\s*\.\s*BCrypt\s*\.\s*(?:Enhanced)?(?:HashPassword|Verify)\s*\(");

        // Çıplak BCrypt.HashPassword(...): yalnızca "using BCrypt.Net;" bağlamı varsa ve yerel bir BCrypt tanımı yoksa
        private static readonly Regex BCryptBare = R(
            @"(?<![\w\.])BCrypt\s*\.\s*(?:Enhanced)?(?:HashPassword|Verify)\s*\(");

        private static readonly Regex BCryptUsingContext = R(
            @"\busing\s+BCrypt\s*\.\s*Net\s*;");

        private static readonly Regex LocalBCryptDefinition = R(
            @"\b(?:class|struct|record|interface)\s+BCrypt\b|\bnamespace\s+BCrypt\b");

        private static readonly Regex Pbkdf2Usage = R(
            @"\bnew\s+Rfc2898DeriveBytes\s*\(|\bRfc2898DeriveBytes\s*\.\s*Pbkdf2\s*\(|\bKeyDerivation\s*\.\s*Pbkdf2\s*\(");

        // Argon2 (Konscious: new Argon2id/i/d(...); Isopoh: Argon2.Hash/Verify), libsodium (PasswordHash.ArgonHashString/ScryptHashString),
        // Scrypt.NET (ScryptEncoder.Encode/Compare), CryptSharp (SCrypt.ComputeDerivedKey)
        private static readonly Regex OtherKdfUsage = R(
            @"\bnew\s+Argon2(?:id|i|d)\s*\(" +
            @"|\bArgon2\s*\.\s*(?:Hash|Verify)\s*\(" +
            @"|\bPasswordHash\s*\.\s*(?:ArgonHashString|ScryptHashString)\s*\(" +
            @"|\bSCrypt\s*\.\s*ComputeDerivedKey\s*\(");

        // Scrypt.NET: ScryptEncoder tipi VE .Encode(/.Compare( çağrısı aynı kapsamda birlikte bulunmalı
        private static readonly Regex ScryptEncoderType = R(@"\bScryptEncoder\b");

        private static readonly Regex EncodeCompareCall = R(@"\.\s*(?:Encode|Compare)\s*\(");

        // Doğrulanamayan özel hasher tipi (ör. BCryptPasswordHasher<T>): yalnızca bulguyu AÇIKLAMAK için; asla bastırmaz
        private static readonly Regex UnverifiedHasherType = R(
            @"\b(?!I?PasswordHasher\b)([A-Z]\w*Hasher\w*)\b");

        private static readonly Regex HasherCall = R(
            @"\.\s*(?:HashPassword|VerifyHashedPassword)\s*\(");

        // Alıcısı yakalanan biçimler: KDF kabulü için alıcının koddaki tip bildirimine BAĞLANMASI gerekir
        private static readonly Regex HasherCallWithReceiver = R(
            @"\b(\w+)\s*\.\s*(?:HashPassword|VerifyHashedPassword)\s*\(");

        // ASP.NET Core Identity: parolayı kendi PasswordHasher'ı ile işler. Yalnızca UserManager<T>/SignInManager<T> tipli alıcıda kabul edilir.
        private static readonly Regex IdentityCallWithReceiver = R(
            @"\b(\w+)\s*\.\s*(?:CreateAsync|ChangePasswordAsync|ResetPasswordAsync|AddPasswordAsync|CheckPasswordAsync|PasswordSignInAsync|CheckPasswordSignInAsync)\s*\(");

        private static readonly Regex EncoderCallWithReceiver = R(
            @"\b(\w+)\s*\.\s*(?:Encode|Compare)\s*\(");

        // Kodda bu adlarla YEREL bir tip tanımlıysa ilgili KDF kalıbına güvenilmez (sahte/gölgeleyen sınıf)
        private static readonly Regex LocalKdfTypeDefinition = R(
            @"\b(?:class|struct|record|interface)\s+(Rfc2898DeriveBytes|KeyDerivation|Argon2id|Argon2i|Argon2d|Argon2|PasswordHash|SCrypt|ScryptEncoder|PasswordHasher|BCrypt|UserManager|SignInManager)\b");

        private static readonly Regex HasherTypeUsage = R(
            @"\bI?PasswordHasher\s*<");

        private static readonly Regex OwnHasherDefinition = R(
            @"\s[\w<>\[\],\.]+\s+(?:HashPassword|VerifyHashedPassword)\s*\([^)]*\)\s*(?:\{|=>)");

        private static readonly Regex Sha2Usage = R(
            @"\bSHA(?:256|384|512)\w*\s*\.\s*(?:Create|HashData)\s*\(|\bnew\s+SHA(?:256|384|512)\w*\s*\(");

        private static readonly Regex HashCall = R(
            @"\.\s*(?:ComputeHash|TryComputeHash|HashData)\s*\(");

        // Parola ile ilgili tanımlayıcı (alt dize: ParolaSha256, UserPassword, sifreHash, pwd, passwd, pass...)
        private static readonly Regex PasswordIdentifier = R(
            @"(?:password|passwd|pwd|parola|sifre|şifre|passcode)" +
            @"|(?<![A-Za-z])(?:pass|pw)(?![a-z])" +           // pass, pass1, pw, _pw (passport/pwBytes değil)
            @"|(?<=[a-z])(?-i:Pass|Pw)(?![a-z])");            // userPass, newPw (bypass değil)

        // Zayıf ad (secret, pin): isim tek başına parola kanıtı değildir => yalnızca engelleyici olmayan belirsizlik bulgusu
        private static readonly Regex WeakSecretIdentifier = R(
            @"(?<![A-Za-z])(?:secret|pin)(?![a-z])|(?<=[a-z])(?-i:Secret|Pin)(?![a-z])");

        // Hash/salt/digest adı taşısa da düz metni anlatan adlar (unhashed, plain, raw, clear, salted…)
        private static readonly Regex NegatedHashName = R(
            @"(?:un|non|not|pre)_?hash|plain|raw|clear|before|unsalted|salted(?!\w*hash)");

        // Değer değil, tip/API adı olan tanımlayıcılar (PascalCase + tip son eki)
        private static readonly Regex TypeLikeName = R(
            @"^(?-i:I?[A-Z]\w*(?:Result|Options|Settings|Policy|Policies|Validator|Service|Manager|Provider|Factory|Helper|Exception|Attribute|Type|Kind|Mode|Status|Strength|Requirements?|Rules?|Builder|Handler|Controller|Repository|Dto|DTO|Request|Response|Model|ViewModel|Command|Query|Event|Config|Configuration|Hasher|Encoder|Verifier|Generator))$");

        private static readonly Regex SaltOnlyName = R(@"^(?!.*(?:hash|digest)).*salt");

        private static readonly Regex DtoTypeName = R(@"(?-i:(?:Request|Dto|DTO|Model|ViewModel|Command|Input|Form|Payload))$");

        private static readonly Regex TypeDeclPrefix = R(@"\b(?:class|struct|interface|record|enum|new|typeof)\s+$");

        // Sınıf düzeyindeki bildirimde "saklanan hash" adı (atama/kullanım noktaları yine kapsam kontrolüne girer)
        private static readonly Regex StoredHashName = R(@"hash|salt|digest");

        private static readonly Regex ControlKeyword = R(
            @"^(?:if|else|for|foreach|while|switch|using|lock|try|catch|finally|do|unsafe|checked|unchecked|fixed)\b");

        private static readonly Regex TypeKeyword = R(
            @"\b(?:class|struct|interface|namespace|enum|record)\b");

        private static readonly List<ScanRule> Rules = new List<ScanRule>
        {
            // CWE-89: SQL Injection
            new ScanRule
            {
                CweId = "CWE-89",
                Title = "SQL Injection: SQL sorgusunda string birleştirme / interpolasyon",
                Cvss = 9.8,
                Scope = RuleScope.Any,
                Patterns = new[]
                {
                    R(@"(?:\$@|@\$|\$)""[^""]*\b" + SqlKw + @"[^""]*\{[^}]+\}"),
                    R(@"""[^""]*\b" + SqlKw + @"[^""]*""\s*\+"),
                    R(@"\+\s*""[^""]*\b" + SqlKw),
                    R(@"""[^""]*\b(?:WHERE|AND|OR|VALUES|SET|LIKE)\b[^""]*""\s*\+\s*\w"),
                    R(@"string\.Format\s*\(\s*""[^""]*\b" + SqlKw + @"[^""]*\{\d+\}"),
                    R(@"\bEXEC(?:UTE)?\s*\(\s*(?:'[^']*'\s*\+|@\w+\s*\+)")
                }
            },

            // CWE-798: Hardcoded Credentials
            new ScanRule
            {
                CweId = "CWE-798",
                Title = "Hardcoded Credentials: Kod içinde sabit şifre/anahtar tanımı",
                Cvss = 8.8,
                Scope = RuleScope.Any,
                Patterns = new[]
                {
                    R(@"\b(?:password|passwd|pwd|parola|sifre|secret|api_?key)\w*\s*=\s*@?""[^""{}\s][^""{}]*"""),
                    R(@"""[^""]*\b(?:password|pwd)\s*=\s*[^;""'\s{}@]"),
                    R(@"\bPASSWORD\s*=\s*'[^']+'"),
                    R(@"\bIDENTIFIED\s+BY\s+'[^']+'")
                }
            },

            // CWE-327: Weak Cryptography
            new ScanRule
            {
                CweId = "CWE-327",
                Title = "Weak Cryptography: Zayıf/kırılmış algoritma kullanımı (MD5, SHA1, DES vb.)",
                Cvss = 7.5,
                Scope = RuleScope.Any,
                Patterns = new[]
                {
                    R(@"(?<![A-Za-z])(?:MD5|SHA-?1)(?![0-9])"),
                    R(@"\b(?:TripleDES|DESCryptoServiceProvider|RC2CryptoServiceProvider)\b")
                }
            },

            // CWE-256: SQL tarafında düz metin parola sütunu
            new ScanRule
            {
                CweId = "CWE-256",
                Title = "Plaintext Password Storage: Parola sütunu düz metin (VARCHAR/TEXT) olarak tanımlı",
                Cvss = 7.5,
                Scope = RuleScope.SqlOnly,
                Patterns = new[]
                {
                    R(@"^\s*[\[""`]?(?:password|passwd|pwd|parola|sifre)[\]""`]?\s+(?:n?varchar|n?char|text)\b")
                }
            }
        };

        public static ScanResult Scan(string developerOutput)
        {
            var result = new ScanResult();

            if (string.IsNullOrWhiteSpace(developerOutput))
            {
                result.Errors.Add("Taranacak Developer çıktısı boş.");
                return result;
            }

            try
            {
                List<CodeBlock> blocks = ExtractBlocks(developerOutput, result);
                var prepared = new List<PreparedBlock>();
                var seen = new HashSet<string>();

                // 1) Bloğu hazırla: yorum maskele, string içeriklerini ayrıca maskele, kapsamları çıkar
                foreach (CodeBlock block in blocks)
                {
                    bool sql = block.Language == CodeLanguage.Sql;
                    string text = block.Text.Replace("\r", string.Empty);

                    bool u1;
                    bool u2;
                    string commentMasked = Mask(text, sql, false, out u1);
                    string fullMasked = Mask(text, sql, true, out u2);

                    if (u1 || u2)
                    {
                        result.Warnings.Add($"{block.Label}: kapanmamış yorum veya string literal; çözümleme güvenilir olmayabilir.");
                    }

                    var pb = new PreparedBlock
                    {
                        Block = block,
                        FullCode = fullMasked,
                        Lines = fullMasked.Split('\n')
                    };

                    if (block.Language != CodeLanguage.Sql)
                    {
                        pb.Scopes = ParseScopes(fullMasked);
                    }

                    prepared.Add(pb);

                    // 2) Satır bazlı kural taraması (yorumlar maskeli; string içeriği görünür)
                    string[] lines = commentMasked.Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        string trimmed = line.Trim();
                        if (trimmed.Length == 0)
                        {
                            continue;
                        }

                        foreach (ScanRule rule in Rules)
                        {
                            if (!RuleAppliesTo(rule, block.Language))
                            {
                                continue;
                            }

                            if (!rule.Patterns.Any(p => p.IsMatch(line)))
                            {
                                continue;
                            }

                            string key = $"{rule.CweId}|{block.Label}|{i + 1}";
                            if (!seen.Add(key))
                            {
                                continue;
                            }

                            result.Findings.Add(new SastFinding
                            {
                                CweId = rule.CweId,
                                Title = rule.Title,
                                Cvss = rule.Cvss,
                                Location = $"{block.Label}, satır {i + 1}",
                                Snippet = Shorten(trimmed)
                            });
                        }
                    }
                }

                // 3) CWE-256 / CWE-916: parola kullanım noktaları KAPSAM BAZINDA değerlendirilir (global bastırma yok)
                CheckPasswordHandling(prepared, result, seen);

                result.Findings.Sort((a, b) => b.Cvss.CompareTo(a.Cvss));
            }
            catch (RegexMatchTimeoutException ex)
            {
                // Zaman aşımı "temiz tarama" DEĞİLDİR
                result.Errors.Add($"Regex zaman aşımı (tarama tamamlanamadı): {ex.Message}");
            }
            catch (Exception ex)
            {
                result.Errors.Add($"SAST taraması beklenmeyen hatayla durdu: {ex.Message}");
            }

            return result;
        }

        // ------------------------------------------------------------------
        // Parola kullanım noktaları
        // ------------------------------------------------------------------
        private static void CheckPasswordHandling(List<PreparedBlock> prepared, ScanResult result, HashSet<string> seen)
        {
            List<PreparedBlock> csBlocks = prepared.Where(p => p.Block.Language != CodeLanguage.Sql).ToList();
            if (csBlocks.Count == 0)
            {
                return;
            }

            string allCode = string.Join("\n", csBlocks.Select(p => p.FullCode));
            bool hasherTypeInCode = HasherTypeUsage.IsMatch(allCode) && !OwnHasherDefinition.IsMatch(allCode);

            // Çıplak "BCrypt.HashPassword(" yalnızca "using BCrypt.Net;" varsa ve yerel bir BCrypt tanımı yoksa geçerli sayılır
            bool bcryptBareAllowed = BCryptUsingContext.IsMatch(allCode) && !LocalBCryptDefinition.IsMatch(allCode);
            var unverifiedNoted = new HashSet<string>();

            // Yerel olarak tanımlanmış (gölgeleyen) KDF tip adları
            var localKdfTypes = new HashSet<string>(LocalKdfTypeDefinition.Matches(allCode).Cast<Match>().Select(m => m.Groups[1].Value));

            // Alıcı bağlama: '.HashPassword(' yalnızca (I)PasswordHasher<T> tipli alıcıda, '.Encode('/'.Compare(' yalnızca ScryptEncoder tipli alıcıda KDF'dir
            var hasherReceivers = new HashSet<string>();
            bool userManagerInCode = Regex.IsMatch(allCode, @"\bUserManager\s*<", RegexOptions.None, SecurityPolicy.RegexTimeout);
            if ((hasherTypeInCode || userManagerInCode) && !localKdfTypes.Contains("PasswordHasher") && !OwnHasherDefinition.IsMatch(allCode))
            {
                foreach (Match m in Regex.Matches(allCode, @"\bI?PasswordHasher\s*<[^<>;]*>\s+(\w+)", RegexOptions.None, SecurityPolicy.RegexTimeout)) hasherReceivers.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(allCode, @"\b(\w+)\s*=\s*new\s+PasswordHasher\s*<", RegexOptions.None, SecurityPolicy.RegexTimeout)) hasherReceivers.Add(m.Groups[1].Value);
                if (userManagerInCode) hasherReceivers.Add("PasswordHasher"); // userManager.PasswordHasher.HashPassword(...)
            }

            var scryptReceivers = new HashSet<string>();
            if (!localKdfTypes.Contains("ScryptEncoder"))
            {
                foreach (Match m in Regex.Matches(allCode, @"\bScryptEncoder\s+(\w+)", RegexOptions.None, SecurityPolicy.RegexTimeout)) scryptReceivers.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(allCode, @"\b(\w+)\s*=\s*new\s+ScryptEncoder\s*\(", RegexOptions.None, SecurityPolicy.RegexTimeout)) scryptReceivers.Add(m.Groups[1].Value);
            }

            var identityReceivers = new HashSet<string>();
            foreach (Match m in Regex.Matches(allCode, @"\b(UserManager|SignInManager)\s*<[^<>;]*>\s+(\w+)", RegexOptions.None, SecurityPolicy.RegexTimeout))
            {
                if (!localKdfTypes.Contains(m.Groups[1].Value)) identityReceivers.Add(m.Groups[2].Value);
            }

            // Yerel KDF yardımcıları: ad -> tanımlayan tip(ler) ve uyguladıkları arayüzler. Aday analizi sırasında boştur.
            var helperOwners = new Dictionary<string, HashSet<string>>();
            Regex? helperCall = null;

            bool KdfMatchAccepted(Regex rg, Match mm)
            {
                string mt = mm.Value;
                if (localKdfTypes.Any(t => Regex.IsMatch(mt, @"\b" + t + @"\b", RegexOptions.None, SecurityPolicy.RegexTimeout))) return false;
                if (ReferenceEquals(rg, HasherCallWithReceiver)) return hasherReceivers.Contains(mm.Groups[1].Value);
                if (ReferenceEquals(rg, EncoderCallWithReceiver)) return scryptReceivers.Contains(mm.Groups[1].Value);
                if (ReferenceEquals(rg, IdentityCallWithReceiver)) return identityReceivers.Contains(mm.Groups[1].Value);
                if (helperCall != null && ReferenceEquals(rg, helperCall))
                {
                    string recv = mm.Groups[1].Value;
                    if (recv.Length == 0 || recv == "this") return true; // aynı tipten çağrı
                    if (!helperOwners.TryGetValue(mm.Groups[2].Value, out HashSet<string>? owners)) return false;
                    if (owners.Contains(recv)) return true; // statik çağrı: Tip.Ad(...)
                    return owners.Any(o => Regex.IsMatch(allCode,
                        @"\b" + Regex.Escape(o) + @"\s*(?:<[^<>;]*>)?\s+" + Regex.Escape(recv) + @"\b|\b" + Regex.Escape(recv) + @"\s*=\s*new\s+" + Regex.Escape(o) + @"\s*[\(<]",
                        RegexOptions.None, SecurityPolicy.RegexTimeout));
                }

                return true;
            }

            Func<string, List<int[]>> SpansFor(string scopeText)
            {
                return stmt =>
                {
                    var regs = new List<Regex> { BCryptQualified, Pbkdf2Usage, OtherKdfUsage, HasherCallWithReceiver, EncoderCallWithReceiver, IdentityCallWithReceiver };
                    if (bcryptBareAllowed) regs.Add(BCryptBare);
                    if (helperCall != null) regs.Add(helperCall);

                    var spans = new List<int[]>();
                    foreach (Regex rg in regs)
                    {
                        foreach (Match mm in rg.Matches(stmt))
                        {
                            if (!KdfMatchAccepted(rg, mm)) continue;
                            int open = mm.Index + mm.Length - 1;
                            int close = MatchingParen(stmt, open);
                            spans.Add(new[] { mm.Index, close < 0 ? stmt.Length : close + 1, open });
                        }
                    }

                    return spans;
                };
            }

            // Yardımcı adayları: TÜM dönüş ifadeleri KDF sonucu olan metotlar. Aynı adla KDF döndürmeyen başka bir
            // tanım varsa (ör. Weak.Hash) ad belirsizdir ve hiçbiri yardımcı sayılmaz. Tek seviye çözümleme.
            var helperOk = new Dictionary<string, bool>();
            foreach (PreparedBlock pb in csBlocks)
            {
                List<Scope> ms = OutermostMethods(pb.Scopes).ToList();
                var defs = new List<Tuple<string, string, int, bool>>(); // ad, metin, başlangıç satırı, expression-bodied
                foreach (Scope sc in ms)
                {
                    Match nm = Regex.Match(sc.Header, @"(\w+)\s*(?:<[^>]*>)?\s*\(", RegexOptions.None, SecurityPolicy.RegexTimeout);
                    if (nm.Success) defs.Add(Tuple.Create(nm.Groups[1].Value, ScopeText(pb, sc), sc.StartLine, false));
                }

                foreach (ExprMember em in FindExpressionMembers(pb, ms))
                {
                    Match nm = Regex.Match(em.Text, @"(\w+)\s*(?:<[^>]*>)?\s*\([^)]*\)\s*\{", RegexOptions.None, SecurityPolicy.RegexTimeout);
                    if (nm.Success) defs.Add(Tuple.Create(nm.Groups[1].Value, em.Text, em.StartLine, true));
                }

                foreach (var d in defs)
                {
                    AnalyzePasswordUses(d.Item2, SpansFor(d.Item2), d.Item4, out bool returnsKdf);
                    helperOk[d.Item1] = (helperOk.TryGetValue(d.Item1, out bool prev) ? prev : true) && returnsKdf;
                    if (!returnsKdf) continue;

                    if (!helperOwners.TryGetValue(d.Item1, out HashSet<string>? owners)) helperOwners[d.Item1] = owners = new HashSet<string>();
                    Scope? type = pb.Scopes.Where(t => t.IsType && t.StartLine <= d.Item3 && d.Item3 <= t.EndLine)
                                           .OrderBy(t => t.EndLine - t.StartLine).FirstOrDefault();
                    if (type == null) continue;
                    Match tn = Regex.Match(type.Header, @"\b(?:class|struct|record)\s+(\w+)\s*(?::\s*([^{]+))?", RegexOptions.None, SecurityPolicy.RegexTimeout);
                    if (!tn.Success) continue;
                    owners.Add(tn.Groups[1].Value);
                    foreach (string b in tn.Groups[2].Value.Split(','))
                    {
                        string bn = Regex.Replace(b, @"<.*$", string.Empty).Trim();
                        if (bn.Length > 0) owners.Add(bn);
                    }
                }
            }

            List<string> kdfMethods = helperOk.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
            if (kdfMethods.Count > 0)
            {
                helperCall = new Regex(@"(?:\b(\w+)\s*\.\s*)?\b(" + string.Join("|", kdfMethods.Select(Regex.Escape)) + @")\s*\(", RegexOptions.None, SecurityPolicy.RegexTimeout);
            }

            int count256 = 0;
            int count916 = 0;
            bool capped = false;

            int countUncertain = 0;
            void AddUncertain(PreparedBlock pbx, int line, string why)
            {
                if (countUncertain >= MaxFindingsPerCwe || !seen.Add($"{UncertainPasswordId}|{pbx.Block.Label}|{line + 1}")) return;
                countUncertain++;
                string[] ol = pbx.Block.Text.Replace("\r", string.Empty).Split('\n');
                result.Findings.Add(new SastFinding
                {
                    CweId = UncertainPasswordId,
                    Title = "Belirsiz (kesin CWE-256 değil): " + why,
                    Cvss = 4.0,
                    Location = $"{pbx.Block.Label}, satır {line + 1}",
                    Snippet = Shorten(line < ol.Length ? ol[line].Trim() : string.Empty)
                });
            }

            foreach (PreparedBlock pb in csBlocks)
            {
                List<Scope> methods = OutermostMethods(pb.Scopes).ToList();

                // Metot içi parola kullanımları ifade (statement) düzeyinde değerlendirilir:
                // metottaki başka bir KDF çağrısı, diğer kullanım noktalarını aklamaz.
                var uncoveredLines = new HashSet<int>();
                var uncertainLines = new Dictionary<int, string>(); // satır -> belirsizlik gerekçesi (engelleyici değil)
                void Collect(string text, int baseLine, bool exprBody = false)
                {
                    List<PwUse> uses = AnalyzePasswordUses(text, SpansFor(text), exprBody, out _);
                    bool methodHasKdfUse = uses.Any(u => !u.IsHeader && u.ViaKdf);
                    // Gövdedeki parola kullanımlarının TAMAMI kapsanıyorsa (yalnızca doğrulama/temizleme) imzadaki parametre de muaftır
                    List<PwUse> body = uses.Where(u => !u.IsHeader && !u.Weak).ToList();
                    bool bodyFullyCovered = body.Count > 0 && body.All(u => u.Covered);
                    foreach (PwUse u in uses)
                    {
                        // Metot imzasındaki parametre bildirimi, yalnızca metot gerçekten KDF ile işliyorsa muaftır
                        if (u.Uncertain)
                        {
                            uncertainLines[baseLine + u.Line] = "hash/parola alanına kaynağı doğrulanamayan bir değer atanıyor (KDF sonucu olduğu kanıtlanamadı; düz metin olduğu da kanıtlanamadı)";
                        }

                        if (u.Covered || (u.IsHeader && (methodHasKdfUse || bodyFullyCovered))) continue;
                        if (u.Weak)
                        {
                            uncertainLines[baseLine + u.Line] = "Zayıf ad (secret/pin): isim tek başına parola kanıtı değildir; düz metin aktarımı doğrulanamadı";
                        }
                        else
                        {
                            uncoveredLines.Add(baseLine + u.Line);
                        }
                    }
                }

                foreach (Scope method0 in methods)
                {
                    Collect(ScopeText(pb, method0), Math.Max(0, method0.StartLine));
                }

                // Expression-bodied üyeler (=>): metot gibi ifade düzeyinde analiz edilir
                var exprLines = new Dictionary<int, string>();
                foreach (ExprMember em in FindExpressionMembers(pb, methods))
                {
                    Collect(em.Text, em.StartLine, true);
                    for (int ln = em.StartLine; ln <= em.EndLine; ln++) exprLines[ln] = em.Text;
                }

                for (int i = 0; i < pb.Lines.Length; i++)
                {
                    string line = pb.Lines[i];
                    if (line.Trim().Length == 0)
                    {
                        continue;
                    }

                    Scope? method = methods.FirstOrDefault(s => s.StartLine <= i && i <= s.EndLine);

                    // Metot / expression-bodied üye içi: karar ifade analizinden gelir (takma ad satırında parola adı geçmeyebilir).
                    // Diğer class düzeyi satırlar (alan/özellik): token düzeyinde düz metin parola adı gerekir.
                    bool analyzed = method != null || exprLines.ContainsKey(i);
                    if (analyzed && !uncoveredLines.Contains(i) && uncertainLines.TryGetValue(i, out string? why))
                    {
                        AddUncertain(pb, i, why);
                        continue;
                    }

                    if (analyzed ? !uncoveredLines.Contains(i) : !ClassLevelPlainPasswordToken(line))
                    {
                        continue;
                    }

                    string cwe;
                    string title;

                    if (!analyzed)
                    {
                        // DTO / istek modeli (LoginRequest, RegisterDto, positional record...): parola geçici taşınır;
                        // kalıcı saklanıp saklanmadığı bu tipten anlaşılamaz => kesin bulgu değil, belirsizlik
                        Scope? owner = pb.Scopes.Where(t => t.IsType && t.StartLine <= i && i <= t.EndLine).OrderBy(t => t.EndLine - t.StartLine).FirstOrDefault();
                        Match tn = Regex.Match(owner != null ? owner.Header : line, @"\b(?:class|struct|record)\s+(\w+)", RegexOptions.None, SecurityPolicy.RegexTimeout);
                        if (owner == null)
                        {
                            Match rec = Regex.Match(line, @"\brecord\s+(?:class\s+|struct\s+)?(\w+)", RegexOptions.None, SecurityPolicy.RegexTimeout);
                            if (rec.Success) tn = rec;
                        }

                        if (tn.Success && DtoTypeName.IsMatch(tn.Groups[1].Value))
                        {
                            AddUncertain(pb, i, $"'{tn.Groups[1].Value}' bir DTO/istek modeli; parola geçici taşınıyor olabilir, kalıcı düz metin saklama doğrulanamadı");
                            continue;
                        }

                        // Metot dışı bildirim (alan/özellik); hash/salt adlı alanlar ClassLevelPlainPasswordToken'da token düzeyinde elendi.
                        cwe = "CWE-256";
                        title = "Plaintext Password Storage: Parola alanı/özelliği düz metin (string) olarak tanımlı";
                    }
                    else
                    {
                        string scopeText = method != null ? ScopeText(pb, method) : exprLines[i];

                        if (Sha2Usage.IsMatch(scopeText) && HashCall.IsMatch(scopeText))
                        {
                            cwe = "CWE-916";
                            title = "Insufficient Password Hash Strength: Parola yalnızca hızlı SHA-2 ile hash'leniyor (KDF, tuz ve iş faktörü yok)";
                        }
                        else
                        {
                            cwe = "CWE-256";
                            title = "Plaintext Password Storage: Bu kullanım noktasında parola gerçek bir KDF (BCrypt, PBKDF2/Rfc2898DeriveBytes, Argon2, SCrypt, PasswordHasher) uygulanmadan kullanılıyor";

                            // Belirsiz/özel wrapper: bulgu SUSTURULMAZ, yalnızca nedeni açıklanır
                            Match uh = UnverifiedHasherType.Match(scopeText);
                            if (!uh.Success)
                            {
                                uh = UnverifiedHasherType.Match(allCode);
                            }

                            if (uh.Success)
                            {
                                string typeName = uh.Groups[1].Value;
                                bool localDef = Regex.IsMatch(allCode, @"\b(?:class|struct|record)\s+" + Regex.Escape(typeName) + @"\b",
                                    RegexOptions.None, SecurityPolicy.RegexTimeout);
                                title += $". Doğrulanamayan özel hasher '{typeName}': " +
                                         (localDef
                                             ? "kod içinde tanımlı ancak gövdesinde gerçek bir KDF çağrısı doğrulanamadı"
                                             : "bilinen/kanıtlanmış bir parola hash API'si olduğu doğrulanamadı (sınıf adı güvenli hash kanıtı değildir)");
                                if (unverifiedNoted.Add(typeName))
                                {
                                    result.Notes.Add($"Doğrulanamayan özel hasher '{typeName}': güvenli sayılmadı; CWE-256 bulgusu korundu.");
                                }
                            }
                        }
                    }

                    if (cwe == "CWE-256" ? count256 >= MaxFindingsPerCwe : count916 >= MaxFindingsPerCwe)
                    {
                        capped = true;
                        continue;
                    }

                    string key = $"{cwe}|{pb.Block.Label}|{i + 1}";
                    if (!seen.Add(key))
                    {
                        continue;
                    }

                    if (cwe == "CWE-256") count256++; else count916++;

                    string[] origLines = pb.Block.Text.Replace("\r", string.Empty).Split('\n');
                    string snippet = i < origLines.Length ? origLines[i].Trim() : line.Trim();

                    result.Findings.Add(new SastFinding
                    {
                        CweId = cwe,
                        Title = title,
                        Cvss = 7.5,
                        Location = $"{pb.Block.Label}, satır {i + 1}",
                        Snippet = Shorten(snippet)
                    });
                }
            }

            if (capped)
            {
                result.Notes.Add($"CWE-256/916 bulguları tür başına {MaxFindingsPerCwe} ile sınırlandı (fazlası listelenmedi; zaten engelleyici).");
            }

            result.Notes.Add("CWE-256/916 kontrolü heuristiktir: ifade (statement) bazlı kalıp eşleştirme + metot içi sınırlı takma ad (alias) izleme; metotlar arası, alan/özellik üzerinden ve dinamik veri akışı analizi yapılmaz.");
        }

        // ------------------------------------------------------------------
        // İfade (statement) düzeyi kapsama analizi
        // Bir metotta başka bir yerde KDF olması, o metottaki DİĞER parola kullanımlarını aklamaz.
        // Her parola tanımlayıcısı (token) tek tek şu durumlardan biriyle kapsanmalıdır:
        //  (a) bir KDF çağrısının (callee + argüman aralığı) içinde,
        //  (b) bir KDF sonucunu alan atamanın sol tarafında,
        //  (c) KDF sonucundan türeyen değişkenin atandığı hedefte,
        //  (d) sonradan KDF argümanına giren yerel değişkeni (bildirimle) üreten ifadede,
        //  (e) dar doğrulama kalıplarının içinde (.Length, IsNullOrEmpty, == null, nameof, confirm karşılaştırması),
        //  (f) sabitle temizlemede (password = null / string.Empty),
        //  (g) saklanan hash/salt adı taşıyan tanımlayıcıda (hash|salt|digest; class düzeyindeki mevcut kuralla aynı).
        // Takma ad (alias): 'var c = password;' ile taşınan değerin sonraki kullanımları da izlenir (yalnızca BİLDİRİMLE; bkz. aliasSet).
        // Alan/özellik/başka metot üzerinden akış ve atama (bildirimsiz) ile taşıma izlenmez.
        // ------------------------------------------------------------------
        private const string PwTok = @"(?:\w*(?:password|passwd|pwd|parola|sifre|şifre|passcode)\w*|\w*?(?:(?<![A-Za-z])(?:pass|pw)|(?<=[a-z])(?-i:Pass|Pw))(?![a-z])\w*)";
        private const string ConfTok = @"\w*(?:confirm|repeat|retype|again|tekrar|onay)\w*";

        // Dar doğrulama/temizleme kalıpları. {T}: parola tanımlayıcısı (PwTok) veya takma ad adı.
        private static readonly string[] AtomTemplates =
        {
            @"{T}\s*\.\s*(?:Length|Count|Any|All|Contains|StartsWith|EndsWith)\b",
            @"{T}\s*\.\s*Distinct\s*\(\s*\)\s*\.\s*Count\b",
            @"\b(?:ArgumentException|ArgumentNullException)\s*\.\s*ThrowIfNull(?:OrEmpty|OrWhiteSpace)?\s*\(\s*{T}\s*[,)]",
            @"\b(?:string|String)\s*\.\s*IsNullOr(?:Empty|WhiteSpace)\s*\(\s*(?:\w+\s*\.\s*)*{T}\s*\)",
            @"{T}\s*(?:==|!=)\s*null\b",
            @"\bnull\s*(?:==|!=)\s*{T}(?![\w\.\(\[])",
            @"{T}\s+is\s+(?:not\s+)?null\b",
            @"\bnameof\s*\(\s*(?:\w+\s*\.\s*)*{T}\s*\)",
            @"\bRegex\s*\.\s*IsMatch\s*\(\s*{T}\s*,",
            @"(?<![\w\.]){T}\s*(?:==|!=)\s*" + ConfTok + @"(?![\w\.\(\[])",
            @"(?<![\w\.])" + ConfTok + @"\s*(?:==|!=)\s*{T}(?![\w\.\(\[])",
            // bellekten silme: değer okunmaz, yalnızca sıfırlanır
            @"\bCryptographicOperations\s*\.\s*ZeroMemory\s*\(\s*{T}\s*\)",
            @"\bArray\s*\.\s*Clear\s*\(\s*{T}\s*[,)]"
        };

        private static readonly Regex[] ValidationAtoms = AtomTemplates.Select(t => R(t.Replace("{T}", PwTok))).ToArray();

        private static readonly Regex ControlHead = R(
            @"\G\s*(?:(?:else\s+)?(?:if|while|for|foreach|using|lock|switch|catch|fixed|checked|unchecked)\s*\(|else\b)");

        private static readonly Regex DeclLhs = R(
            @"^(?:(?:using|await|readonly|const|ref)\s+)*(?:var|[A-Za-z_][\w\.<>\[\],\?]*)\s+[A-Za-z_]\w*$");

        private static readonly Regex ConstantRhs = R(
            @"^(?:null|default(?:\s*\(\s*\w+\s*\))?|(?:string|String)\s*\.\s*Empty|""\s*"")$");

        private static readonly Regex WordToken = R(@"\w+");

        private sealed class StmtPart
        {
            public string Text = string.Empty;
            public int Offset;
            public bool IsHeader;
            public List<int[]> Spans = new List<int[]>();   // KDF çağrıları [başlangıç, bitiş)
            public List<int[]> Atoms = new List<int[]>();   // doğrulama kalıpları [başlangıç, bitiş)
            public int EqIdx = -1;
            public string Target = string.Empty;
            public bool IsDecl;         // bildirim YA DA bu metotta bildirilmiş yerel değişkene/parametreye atama
            public bool IsBareLhs;
            public bool KdfInRhs;
            public bool ConstRhs;
            public HashSet<string> RhsIds = new HashSet<string>();
            public HashSet<string> RhsPlainIds = new HashSet<string>(); // KDF çağrısı DIŞINDaki sağ taraf tanımlayıcıları
        }

        private sealed class PwUse
        {
            public bool Weak;           // yalnızca zayıf ad (secret/pin): kesin bulgu değil, belirsizlik
            public bool Uncertain;      // hash/parola alanına kaynağı doğrulanamayan değer atanıyor (kesin bulgu değil)
            public int Line;            // kapsam metnine göre 0 tabanlı satır
            public bool Covered;
            public bool ViaKdf;
            public bool IsHeader;
        }

        private static int MatchingParen(string s, int open)
        {
            int depth = 0;
            for (int i = open; i < s.Length; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')' && --depth == 0) return i;
            }

            return -1;
        }

        private static int FindAssign(string s)
        {
            int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '(' || c == '[') depth++;
                else if (c == ')' || c == ']') { if (depth > 0) depth--; }
                else if (c == '=' && depth == 0)
                {
                    char prev = i > 0 ? s[i - 1] : '\0';
                    char next = i + 1 < s.Length ? s[i + 1] : '\0';
                    if (next == '=') { i++; continue; }
                    if (next == '>' || prev == '=' || prev == '!' || prev == '<' || prev == '>') continue;
                    return i;
                }
            }

            return -1;
        }

        private static List<StmtPart> SplitParts(string text)
        {
            var raw = new List<KeyValuePair<int, string>>();
            var delimsBefore = new List<char>();
            var delimsAfter = new List<char>();
            int depth = 0;
            int start = 0;
            char prev = '\0';
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '(' || c == '[') depth++;
                else if (c == ')' || c == ']') { if (depth > 0) depth--; }
                bool cut = c == '{' || c == '}' || (c == ';' && depth == 0);
                if (c == '{' || c == '}') depth = 0;
                if (cut)
                {
                    raw.Add(new KeyValuePair<int, string>(start, text.Substring(start, i - start)));
                    delimsBefore.Add(prev);
                    delimsAfter.Add(c);
                    start = i + 1;
                    prev = c;
                }
            }

            if (start < text.Length)
            {
                raw.Add(new KeyValuePair<int, string>(start, text.Substring(start)));
                delimsBefore.Add(prev);
                delimsAfter.Add('\0');
            }

            var parts = new List<StmtPart>();
            for (int k = 0; k < raw.Count; k++)
            {
                string s = raw[k].Value;
                int off = raw[k].Key;

                if (k == 0 && delimsAfter[k] == '{')
                {
                    parts.Add(new StmtPart { Text = s, Offset = off, IsHeader = true });
                    continue;
                }

                // kontrol anahtar sözcükleri: koşul/baş kısım ayrı ifade, gövde ayrı ifade
                int pos = 0;
                while (pos < s.Length)
                {
                    Match m = ControlHead.Match(s, pos);
                    if (!m.Success) break;
                    if (!m.Value.EndsWith("(", StringComparison.Ordinal))
                    {
                        pos += m.Length; // yalnız 'else'
                        continue;
                    }

                    int open = pos + m.Length - 1;
                    int close = MatchingParen(s, open);
                    if (close < 0)
                    {
                        parts.Add(new StmtPart { Text = s.Substring(open + 1), Offset = off + open + 1 });
                        pos = s.Length;
                        break;
                    }

                    parts.Add(new StmtPart { Text = s.Substring(open + 1, close - open - 1), Offset = off + open + 1 });
                    pos = close + 1;
                }

                if (pos >= s.Length) continue;

                string rest = s.Substring(pos);
                int restOff = off + pos;

                // nesne/koleksiyon başlatıcı: üst düzey virgüllerle ayır
                if (delimsBefore[k] == '{' || delimsBefore[k] == ',')
                {
                    int d = 0;
                    int segStart = 0;
                    for (int i = 0; i < rest.Length; i++)
                    {
                        char c = rest[i];
                        if (c == '(' || c == '[') d++;
                        else if (c == ')' || c == ']') { if (d > 0) d--; }
                        else if (c == ',' && d == 0)
                        {
                            parts.Add(new StmtPart { Text = rest.Substring(segStart, i - segStart), Offset = restOff + segStart });
                            segStart = i + 1;
                        }
                    }

                    parts.Add(new StmtPart { Text = rest.Substring(segStart), Offset = restOff + segStart });
                }
                else
                {
                    parts.Add(new StmtPart { Text = rest, Offset = restOff });
                }
            }

            return parts;
        }

        // KDF argümanında parolayı DEĞİŞTİRMEDEN dönüştüren, yan etkisiz kabul edilen çağrılar.
        // Bunların dışındaki bir çağrı (ör. Persist(password)) parolayı KDF'den ÖNCE başka yere taşıyabilir.
        private static readonly Regex PureKdfArgCall = R(
            @"^(?:GetBytes|Trim|TrimStart|TrimEnd|Normalize|ToCharArray|AsSpan|AsMemory|ToArray|ToString|Concat|FromBase64String|ToBase64String|ToLowerInvariant|ToUpperInvariant)$");

        private static readonly Regex TrailingIdentifier = R(@"(\w+)\s*$");

        // pos, span içindeki "saf" bir konumda mı? span = [başlangıç, bitiş, açılış parantezi]
        private static bool InPureSpan(string text, int[] span, int pos)
        {
            if (pos < span[0] || pos >= span[1]) return false;
            if (span.Length < 3 || pos < span[2]) return true; // çağrılan API adı

            int open = span[2];
            int end = Math.Min(span[1], text.Length);

            // 1) Argüman listesinde atama varsa (ör. HashPassword(this.plain = password)) aralık aklanmaz
            if (FindAssignAnyDepth(text, open + 1, end) >= 0) return false;

            // 2) pos'u saran her çağrı saf dönüşüm olmalı (gruplama/cast parantezi serbest)
            int depth = 0;
            for (int k = pos - 1; k > open; k--)
            {
                char c = text[k];
                if (c == ')') depth++;
                else if (c == '(')
                {
                    if (depth > 0) { depth--; continue; }
                    Match m = TrailingIdentifier.Match(text.Substring(open + 1, k - open - 1));
                    if (m.Success && !PureKdfArgCall.IsMatch(m.Groups[1].Value)) return false;
                }
            }

            return true;
        }

        private static int FindAssignAnyDepth(string s, int from, int to)
        {
            for (int i = from; i < to && i < s.Length; i++)
            {
                if (s[i] != '=') continue;
                char prev = i > 0 ? s[i - 1] : '\0';
                char next = i + 1 < s.Length ? s[i + 1] : '\0';
                if (next == '=') { i++; continue; }
                if (next == '>' || prev == '=' || prev == '!' || prev == '<' || prev == '>') continue;
                return i;
            }

            return -1;
        }

        // Saklanan hash/salt/digest adı mı? (unhashedPassword, plainPasswordHash, saltedPassword vb. HARİÇ)
        private static bool IsStoredHashToken(string tok)
        {
            return StoredHashName.IsMatch(tok) && !NegatedHashName.IsMatch(tok);
        }

        // Tanımlayıcı bir DEĞER değil de metot/tip adı mı? (ChangePassword(, PasswordHasher<, new PasswordOptions, PasswordVerificationResult.Success)
        private static bool IsNonValueIdentifier(string text, int pos, string tok)
        {
            int after = pos + tok.Length;
            while (after < text.Length && char.IsWhiteSpace(text[after])) after++;
            if (after < text.Length && (text[after] == '(' || text[after] == '<')) return true;
            if (TypeLikeName.IsMatch(tok)) return true;
            return TypeDeclPrefix.IsMatch(text.Substring(Math.Max(0, pos - 20), pos - Math.Max(0, pos - 20)));
        }

        // Bir metot kapsamındaki TÜM parola tanımlayıcılarını tek tek kapsama durumuyla döndürür.
        private static List<PwUse> AnalyzePasswordUses(string text, Func<string, List<int[]>> kdfSpans)
        {
            return AnalyzePasswordUses(text, kdfSpans, false, out _);
        }

        // exprBody: expression-bodied üye (başlık dışındaki gövde bir 'return' ifadesidir).
        // returnsKdf: metodun TÜM dönüş ifadeleri bir KDF çağrısı ya da KDF sonucundan türeyen değer mi (yerel yardımcı kabulü için)?
        private static List<PwUse> AnalyzePasswordUses(string text, Func<string, List<int[]>> kdfSpans, bool exprBody, out bool returnsKdf)
        {
            List<StmtPart> parts = SplitParts(text);

            foreach (StmtPart p in parts)
            {
                if (p.IsHeader) continue;

                p.Spans = kdfSpans(p.Text);
                foreach (Regex atom in ValidationAtoms)
                {
                    foreach (Match m in atom.Matches(p.Text))
                    {
                        p.Atoms.Add(new[] { m.Index, m.Index + m.Length });
                    }
                }

                p.EqIdx = FindAssign(p.Text);
                if (p.EqIdx >= 0)
                {
                    string lhs = p.Text.Substring(0, p.EqIdx).Trim();
                    string rhs = p.Text.Substring(p.EqIdx + 1);
                    MatchCollection ids = WordToken.Matches(lhs);
                    p.Target = ids.Count > 0 ? ids[ids.Count - 1].Value : string.Empty;
                    p.IsDecl = DeclLhs.IsMatch(lhs);
                    p.IsBareLhs = Regex.IsMatch(lhs, @"^[A-Za-z_]\w*$", RegexOptions.None, SecurityPolicy.RegexTimeout);
                    p.KdfInRhs = p.Spans.Any(sp => sp[0] > p.EqIdx);
                    p.ConstRhs = ConstantRhs.IsMatch(rhs.Trim());
                    foreach (Match m in WordToken.Matches(rhs)) p.RhsIds.Add(m.Value);
                    foreach (Match m in WordToken.Matches(p.Text))
                    {
                        if (m.Index > p.EqIdx && !InPure(p, m.Index)) p.RhsPlainIds.Add(m.Value);
                    }
                }
            }

            // Bu metotta bildirilen yerel adlar (ilk değerli/değersiz bildirimler + parametreler). Bildirimsiz atama
            // ('string c; c = password;') yalnızca hedef böyle bir YEREL ad ise yerel hedef sayılır (alan/özellik değil).
            var localNames = new HashSet<string>();
            foreach (StmtPart p in parts)
            {
                if (p.IsHeader)
                {
                    int lp = p.Text.IndexOf('(');
                    if (lp >= 0)
                    {
                        foreach (Match m in Regex.Matches(p.Text.Substring(lp), @"[\w\]>\?]\s+([A-Za-z_]\w*)\s*(?=[,)=])", RegexOptions.None, SecurityPolicy.RegexTimeout))
                        {
                            localNames.Add(m.Groups[1].Value);
                        }
                    }

                    continue;
                }

                if (p.EqIdx >= 0 && p.IsDecl) localNames.Add(p.Target);
                else if (p.EqIdx < 0 && DeclLhs.IsMatch(p.Text.Trim()))
                {
                    MatchCollection ids = WordToken.Matches(p.Text);
                    if (ids.Count > 0) localNames.Add(ids[ids.Count - 1].Value);
                }
            }

            foreach (StmtPart p in parts)
            {
                if (!p.IsHeader && p.EqIdx >= 0 && !p.IsDecl && p.IsBareLhs && localNames.Contains(p.Target)) p.IsDecl = true;
            }

            // KDF sonucundan türeyen değişkenler (ileri yayılım)
            var resultVars = new HashSet<string>();
            for (int round = 0; round < 8; round++)
            {
                bool changed = false;
                foreach (StmtPart p in parts)
                {
                    if (p.IsHeader || p.EqIdx < 0 || p.Target.Length == 0 || resultVars.Contains(p.Target)) continue;
                    if (p.KdfInRhs || p.RhsIds.Overlaps(resultVars))
                    {
                        resultVars.Add(p.Target);
                        changed = true;
                    }
                }

                if (!changed) break;
            }

            // Sonradan KDF argümanına giren değişkenler (geriye yayılım; yalnızca BİLDİRİM ifadeleriyle)
            var inputVars = new HashSet<string>();
            foreach (StmtPart p in parts)
            {
                foreach (Match m in WordToken.Matches(p.Text))
                {
                    if (InPure(p, m.Index)) inputVars.Add(m.Value);
                }
            }

            for (int round = 0; round < 8; round++)
            {
                bool changed = false;
                foreach (StmtPart p in parts)
                {
                    if (p.IsHeader || p.EqIdx < 0 || !p.IsDecl || !inputVars.Contains(p.Target)) continue;
                    foreach (string id in p.RhsIds)
                    {
                        if (inputVars.Add(id)) changed = true;
                    }
                }

                if (!changed) break;
            }

            // Takma adlar (alias): düz metin parolayı KDF/doğrulama DIŞINDA bir yerel değişkene BİLDİRİMLE taşıyan ifadeler.
            // Böyle bir değişkenin her kullanımı da bir parola kullanımıdır; yalnızca KDF argümanı, '.Length' veya
            // başka bir takma adı/KDF ara değişkenini üreten bildirim güvenlidir. Hash adı taşıması aklamaz.
            var aliasSet = new HashSet<string>();
            for (int round = 0; round < 8; round++)
            {
                bool changed = false;
                foreach (StmtPart p in parts)
                {
                    if (p.IsHeader || p.EqIdx < 0 || !p.IsDecl || p.Target.Length == 0 || aliasSet.Contains(p.Target)) continue;
                    if (PasswordIdentifier.IsMatch(p.Target) && !IsStoredHashToken(p.Target)) continue; // zaten token olarak izlenir

                    bool plainPw = false;
                    foreach (Match tk in WordToken.Matches(p.Text))
                    {
                        if (tk.Index <= p.EqIdx || !PasswordIdentifier.IsMatch(tk.Value) || IsStoredHashToken(tk.Value) || IsNonValueIdentifier(p.Text, tk.Index, tk.Value)) continue;
                        if (In(p.Atoms, tk.Index) || InPure(p, tk.Index)) continue;
                        plainPw = true;
                        break;
                    }

                    if (plainPw || p.RhsPlainIds.Overlaps(aliasSet))
                    {
                        aliasSet.Add(p.Target);
                        changed = true;
                    }
                }

                if (!changed) break;
            }

            var aliasAtomCache = new Dictionary<string, Regex[]>();
            // Takma ad a için doğrulama/temizleme kalıbı q içinde pos'u kapsıyor mu? (ör. 'trimmed != confirmPassword' her iki ucu da kapsar)
            bool AliasAtomCovers(StmtPart q, int pos, string a)
            {
                if (q.Text.IndexOf(a, StringComparison.Ordinal) < 0) return false;
                if (!aliasAtomCache.TryGetValue(a, out Regex[]? atoms))
                {
                    aliasAtomCache[a] = atoms = AtomTemplates.Select(t => R(t.Replace("{T}", @"\b" + Regex.Escape(a) + @"\b"))).ToArray();
                }

                return atoms.Any(rx => rx.Matches(q.Text).Cast<Match>().Any(m => pos >= m.Index && pos < m.Index + m.Length));
            }

            bool AliasUseSafe(StmtPart q, int pos, string a)
            {
                if (InPure(q, pos)) return true;

                if (AliasAtomCovers(q, pos, a)) return true;
                if (Regex.IsMatch(q.Text.Substring(pos + a.Length), @"^\s*\.\s*Length\b", RegexOptions.None, SecurityPolicy.RegexTimeout)) return true;
                if (q.EqIdx >= 0 && pos > q.EqIdx && q.IsDecl && (inputVars.Contains(q.Target) || aliasSet.Contains(q.Target))) return true;
                return false;
            }

            bool IsOwnDecl(StmtPart q, int pos, string a) => q.EqIdx >= 0 && pos < q.EqIdx && q.IsDecl && q.Target == a;

            var badAlias = new HashSet<string>();
            foreach (StmtPart q in parts)
            {
                if (q.IsHeader) continue;
                foreach (Match tk in WordToken.Matches(q.Text))
                {
                    if (aliasSet.Contains(tk.Value) && !IsOwnDecl(q, tk.Index, tk.Value) && !AliasUseSafe(q, tk.Index, tk.Value))
                    {
                        badAlias.Add(tk.Value);
                    }
                }
            }

            for (int round = 0; round < 8; round++) // güvensiz takma ada akan önceki takma adlar da güvensizdir
            {
                bool changed = false;
                foreach (StmtPart q in parts)
                {
                    if (q.IsHeader || q.EqIdx < 0 || !q.IsDecl || !badAlias.Contains(q.Target)) continue;
                    foreach (string id in q.RhsPlainIds)
                    {
                        if (aliasSet.Contains(id) && badAlias.Add(id)) changed = true;
                    }
                }

                if (!changed) break;
            }

            // satır başlangıçları
            var lineStarts = new List<int> { 0 };
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n') lineStarts.Add(i + 1);
            }

            int LineOf(int offset)
            {
                int idx = lineStarts.BinarySearch(offset);
                return idx >= 0 ? idx : ~idx - 1;
            }

            bool In(List<int[]> ranges, int pos) => ranges.Any(r => pos >= r[0] && pos < r[1]);
            bool InPure(StmtPart part, int pos) => part.Spans.Any(sp => InPureSpan(part.Text, sp, pos));

            var uses = new List<PwUse>();
            foreach (StmtPart p in parts)
            {
                foreach (Match tok in WordToken.Matches(p.Text))
                {
                    bool isPw = PasswordIdentifier.IsMatch(tok.Value);
                    bool isWeak = !isPw && WeakSecretIdentifier.IsMatch(tok.Value);
                    bool isAlias = !p.IsHeader && aliasSet.Contains(tok.Value);
                    if (!isPw && !isAlias && !isWeak) continue;
                    if (!isAlias && IsNonValueIdentifier(p.Text, tok.Index, tok.Value)) continue; // metot/tip adı: değer değil
                    if (isWeak && p.IsHeader) continue; // zayıf ad imzada raporlanmaz
                    if (isAlias && !isPw && IsOwnDecl(p, tok.Index, tok.Value)) continue; // takma adın bildirimi bir kullanım değildir

                    var u = new PwUse { Line = LineOf(p.Offset + tok.Index), IsHeader = p.IsHeader, Weak = isWeak && !isAlias };
                    uses.Add(u);

                    if (isAlias && !IsOwnDecl(p, tok.Index, tok.Value))
                    {
                        // takma ad kullanımı: hash adı taşısa bile isim güveni uygulanmaz
                        u.Covered = AliasUseSafe(p, tok.Index, tok.Value);
                        u.ViaKdf = u.Covered && InPure(p, tok.Index);
                        continue;
                    }

                    if (IsStoredHashToken(tok.Value))   // (g): adı hash/salt taşıyan tanımlayıcı düz metin parola sayılmaz...
                    {
                        u.Covered = true;
                        // ...ama hash ALANINA yazılan değerin kaynağı kanıtlanamıyorsa isimle güvenilmez: belirsizlik (salt adları hariç: salt gizli değildir)
                        if (!p.IsHeader && p.EqIdx >= 0 && tok.Index < p.EqIdx && !SaltOnlyName.IsMatch(tok.Value) &&
                            !p.KdfInRhs && !p.RhsIds.Overlaps(resultVars) && !p.ConstRhs)
                        {
                            u.Uncertain = true;
                        }

                        continue;
                    }
                    if (p.IsHeader) continue;

                    int pos = tok.Index;
                    if (In(p.Atoms, pos) || aliasSet.Any(a => AliasAtomCovers(p, pos, a))) { u.Covered = true; continue; }   // (e)
                    if (InPure(p, pos)) { u.Covered = true; u.ViaKdf = true; continue; }     // (a)

                    if (p.EqIdx >= 0 && pos < p.EqIdx)
                    {
                        if (p.KdfInRhs || p.RhsIds.Overlaps(resultVars)) { u.Covered = true; u.ViaKdf = true; }       // (b), (c)
                        else if (p.ConstRhs) { u.Covered = true; }                                                    // (f)
                        else if (p.IsDecl && inputVars.Contains(p.Target)) { u.Covered = true; u.ViaKdf = true; }     // (d)
                    }
                    else if (p.EqIdx >= 0 && pos > p.EqIdx)
                    {
                        if (p.IsDecl && inputVars.Contains(p.Target) && !badAlias.Contains(p.Target)) { u.Covered = true; u.ViaKdf = true; }          // (d)
                    }
                }
            }

            var returnParts = parts.Where(q => !q.IsHeader && (exprBody || Regex.IsMatch(q.Text, @"^\s*return\b", RegexOptions.None, SecurityPolicy.RegexTimeout))).ToList();
            returnsKdf = returnParts.Count > 0 && returnParts.All(q =>
                q.Spans.Count > 0 || WordToken.Matches(q.Text).Cast<Match>().Any(m => resultVars.Contains(m.Value)));

            return uses;
        }

        private sealed class ExprMember
        {
            public string Text = string.Empty; // '=>' -> '{ ', ';' -> '}' ile metot biçimine çevrilmiş metin (uzunluk/satır korunur)
            public int StartLine;
            public int EndLine;
        }

        // Class düzeyindeki expression-bodied üyeleri ('... ) => ifade;' ve 'Tip Ad => ifade;') bulur.
        // Alan başlatıcıdaki lambdalar ('Func<..> f = x => x;') üye sayılmaz.
        private static List<ExprMember> FindExpressionMembers(PreparedBlock pb, List<Scope> methods)
        {
            var list = new List<ExprMember>();
            string full = pb.FullCode;
            var lineStarts = new List<int> { 0 };
            for (int k = 0; k < full.Length; k++) if (full[k] == '\n') lineStarts.Add(k + 1);
            int LineOf(int off) { int idx = lineStarts.BinarySearch(off); return idx >= 0 ? idx : ~idx - 1; }

            int pos = 0;
            while (true)
            {
                int arrow = full.IndexOf("=>", pos, StringComparison.Ordinal);
                if (arrow < 0) break;
                pos = arrow + 2;

                int line = LineOf(arrow);
                if (methods.Any(m => m.StartLine <= line && line <= m.EndLine)) continue;

                int start = arrow - 1;
                while (start >= 0 && full[start] != ';' && full[start] != '{' && full[start] != '}') start--;
                start++;
                string header = full.Substring(start, arrow - start);
                if (header.Trim().Length == 0 || FindAssign(header) >= 0) continue;

                int depth = 0;
                int end = -1;
                for (int k = arrow + 2; k < full.Length; k++)
                {
                    char c = full[k];
                    if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']' || c == '}') { if (depth == 0) break; depth--; }
                    else if (c == ';' && depth == 0) { end = k; break; }
                }

                if (end < 0) continue;

                string text = header + "{ " + full.Substring(arrow + 2, end - arrow - 2) + "}";
                list.Add(new ExprMember { Text = text, StartLine = LineOf(start), EndLine = LineOf(end) });
                pos = end + 1;
            }

            return list;
        }

        // Class düzeyi satırda, saklanan hash/salt adı TAŞIMAYAN bir parola tanımlayıcısı var mı?
        private static bool ClassLevelPlainPasswordToken(string line)
        {
            // Gövdesiz metot bildirimi (arayüz/abstract: 'string Hash(string password);'): parametreler saklanan veri değildir.
            // Positional record ('record X(string Password);') hariç: parametreleri özelliktir.
            bool bodylessSignature = !Regex.IsMatch(line, @"\brecord\b", RegexOptions.None, SecurityPolicy.RegexTimeout) &&
                                     Regex.IsMatch(line, @"\w\s*\([^()]*\)\s*;", RegexOptions.None, SecurityPolicy.RegexTimeout);
            foreach (Match tok in WordToken.Matches(line))
            {
                if (!PasswordIdentifier.IsMatch(tok.Value) || IsStoredHashToken(tok.Value) || IsNonValueIdentifier(line, tok.Index, tok.Value)) continue;
                if (bodylessSignature && InsideParens(line, tok.Index)) continue;
                // Alan/özellik tipi bir servis/yardımcı tipiyse (PasswordService _passwords) değer parola değildir
                Match decl = Regex.Match(line.Substring(0, tok.Index), @"([A-Za-z_][\w\.]*)\s*(?:<[^<>]*>)?\s+$", RegexOptions.None, SecurityPolicy.RegexTimeout);
                if (decl.Success && TypeLikeName.IsMatch(decl.Groups[1].Value.Split('.').Last())) continue;
                return true;
            }

            return false;
        }

        private static bool InsideParens(string text, int pos)
        {
            int depth = 0;
            for (int k = 0; k < pos && k < text.Length; k++)
            {
                if (text[k] == '(') depth++;
                else if (text[k] == ')' && depth > 0) depth--;
            }

            return depth > 0;
        }

        private static bool UsesRealKdf(string scopeText, bool hasherTypeInCode, bool bcryptBareAllowed)
        {
            if (BCryptQualified.IsMatch(scopeText) || Pbkdf2Usage.IsMatch(scopeText) || OtherKdfUsage.IsMatch(scopeText))
            {
                return true;
            }

            if (bcryptBareAllowed && BCryptBare.IsMatch(scopeText))
            {
                return true;
            }

            if (ScryptEncoderType.IsMatch(scopeText) && EncodeCompareCall.IsMatch(scopeText))
            {
                return true;
            }

            // PasswordHasher: yalnızca alan bildirimi yetmez; gerçek .HashPassword/.VerifyHashedPassword ÇAĞRISI gerekir
            return hasherTypeInCode && HasherCall.IsMatch(scopeText);
        }

        private static string ScopeText(PreparedBlock pb, Scope s)
        {
            int start = Math.Max(0, s.StartLine);
            int end = Math.Min(pb.Lines.Length - 1, s.EndLine);
            if (end < start)
            {
                return string.Empty;
            }

            return string.Join("\n", pb.Lines.Skip(start).Take(end - start + 1));
        }

        // En dıştaki metot benzeri kapsamlar (iç içe lambda/yerel fonksiyonlar dıştakine dahil edilir)
        private static IEnumerable<Scope> OutermostMethods(List<Scope> scopes)
        {
            List<Scope> methods = scopes.Where(s => !s.IsType && s.IsMethodLike).ToList();
            return methods.Where(s => !methods.Any(o => !ReferenceEquals(o, s) &&
                                                       o.StartLine <= s.StartLine && o.EndLine >= s.EndLine &&
                                                       (o.EndLine - o.StartLine) > (s.EndLine - s.StartLine)));
        }

        private static List<Scope> ParseScopes(string code)
        {
            var scopes = new List<Scope>();
            var stack = new Stack<KeyValuePair<int, string>>();
            var header = new StringBuilder();
            int headerLine = -1;
            int line = 0;

            foreach (char c in code)
            {
                if (c == '\n')
                {
                    line++;
                    if (header.Length > 0)
                    {
                        header.Append(' ');
                    }

                    continue;
                }

                if (c == '{')
                {
                    stack.Push(new KeyValuePair<int, string>(headerLine >= 0 ? headerLine : line, header.ToString().Trim()));
                    header.Clear();
                    headerLine = -1;
                }
                else if (c == '}')
                {
                    if (stack.Count > 0)
                    {
                        KeyValuePair<int, string> top = stack.Pop();
                        scopes.Add(BuildScope(top.Key, line, top.Value));
                    }

                    header.Clear();
                    headerLine = -1;
                }
                else if (c == ';')
                {
                    header.Clear();
                    headerLine = -1;
                }
                else
                {
                    if (!char.IsWhiteSpace(c) && headerLine < 0)
                    {
                        headerLine = line;
                    }

                    header.Append(c);
                }
            }

            while (stack.Count > 0)
            {
                KeyValuePair<int, string> top = stack.Pop();
                scopes.Add(BuildScope(top.Key, line, top.Value));
            }

            return scopes;
        }

        private static Scope BuildScope(int startLine, int endLine, string header)
        {
            bool isType = TypeKeyword.IsMatch(header);
            bool control = ControlKeyword.IsMatch(header) || header.Contains("=>");
            bool accessor = Regex.IsMatch(header, @"^(?:get|set|init)\b", RegexOptions.IgnoreCase, SecurityPolicy.RegexTimeout);

            return new Scope
            {
                StartLine = startLine,
                EndLine = endLine,
                Header = header,
                IsType = isType,
                IsMethodLike = !isType && !control && (header.Contains("(") || accessor)
            };
        }

        // ------------------------------------------------------------------
        // Yorum / string maskeleme (satır numaraları korunur)
        // ------------------------------------------------------------------
        // Interpolasyon deliğini ('{' konumundan) kopyalar: süslü parantezler '(' / ')' olur,
        // delik içindeki iç içe string'lerin içeriği maskelenir. Döndürülen değer deliğin sonrasındaki konumdur.
        private static int CopyInterpolationHole(string text, int i, StringBuilder sb)
        {
            int n = text.Length;
            int depth = 0;
            while (i < n)
            {
                char c = text[i];
                if (c == '{')
                {
                    depth++;
                    sb.Append('(');
                    i++;
                    continue;
                }

                if (c == '}')
                {
                    depth--;
                    sb.Append(')');
                    i++;
                    if (depth == 0) return i;
                    continue;
                }

                if (c == '"')
                {
                    sb.Append('"');
                    i++;
                    while (i < n && text[i] != '"' && text[i] != '\n')
                    {
                        if (text[i] == '\\' && i + 1 < n && text[i + 1] != '\n')
                        {
                            sb.Append("  ");
                            i += 2;
                            continue;
                        }

                        sb.Append(' ');
                        i++;
                    }

                    if (i < n && text[i] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }

                    continue;
                }

                sb.Append(c);
                i++;
            }

            return i;
        }

        private static string Mask(string text, bool sql, bool maskStrings, out bool unterminated)
        {
            unterminated = false;
            var sb = new StringBuilder(text.Length);
            int n = text.Length;
            int i = 0;

            while (i < n)
            {
                char c = text[i];
                char nx = i + 1 < n ? text[i + 1] : '\0';

                // satır yorumu
                if ((!sql && c == '/' && nx == '/') || (sql && c == '-' && nx == '-'))
                {
                    while (i < n && text[i] != '\n')
                    {
                        sb.Append(' ');
                        i++;
                    }

                    continue;
                }

                // blok yorum
                if (c == '/' && nx == '*')
                {
                    sb.Append("  ");
                    i += 2;
                    bool closed = false;
                    while (i < n)
                    {
                        if (text[i] == '*' && i + 1 < n && text[i + 1] == '/')
                        {
                            sb.Append("  ");
                            i += 2;
                            closed = true;
                            break;
                        }

                        sb.Append(text[i] == '\n' ? '\n' : ' ');
                        i++;
                    }

                    if (!closed)
                    {
                        unterminated = true;
                    }

                    continue;
                }

                if (sql)
                {
                    if (c == '\'')
                    {
                        sb.Append('\'');
                        i++;
                        bool closed = false;
                        while (i < n)
                        {
                            if (text[i] == '\'')
                            {
                                if (i + 1 < n && text[i + 1] == '\'')
                                {
                                    sb.Append(maskStrings ? "  " : "''");
                                    i += 2;
                                    continue;
                                }

                                sb.Append('\'');
                                i++;
                                closed = true;
                                break;
                            }

                            sb.Append(maskStrings && text[i] != '\n' ? ' ' : text[i]);
                            i++;
                        }

                        if (!closed)
                        {
                            unterminated = true;
                        }

                        continue;
                    }

                    sb.Append(c);
                    i++;
                    continue;
                }

                // C# string
                if (c == '"')
                {
                    bool verbatim = (i > 0 && text[i - 1] == '@') || (i > 1 && text[i - 1] == '$' && text[i - 2] == '@');
                    // Interpolasyonlu string ($"", $@"", @$""): {…} delikleri C# İFADESİDİR; maskelenmez.
                    // Tam maskeli metinde delik '(' … ')' olarak korunur (kapsam/ifade ayrıştırıcısı süslü parantez görmez).
                    bool interpolated = (i > 0 && text[i - 1] == '$') ||
                                        (i > 1 && text[i - 1] == '@' && text[i - 2] == '$') ||
                                        (i > 1 && text[i - 1] == '$' && text[i - 2] == '@');
                    sb.Append('"');
                    i++;
                    bool closed = false;

                    while (i < n)
                    {
                        char ch = text[i];

                        if (interpolated && maskStrings && (ch == '{' || ch == '}'))
                        {
                            if (i + 1 < n && text[i + 1] == ch)
                            {
                                sb.Append("  "); // {{ veya }} kaçışı: düz metin
                                i += 2;
                                continue;
                            }

                            if (ch == '}')
                            {
                                sb.Append(' ');
                                i++;
                                continue;
                            }

                            i = CopyInterpolationHole(text, i, sb);
                            continue;
                        }

                        if (verbatim)
                        {
                            if (ch == '"')
                            {
                                if (i + 1 < n && text[i + 1] == '"')
                                {
                                    sb.Append(maskStrings ? "  " : "\"\"");
                                    i += 2;
                                    continue;
                                }

                                sb.Append('"');
                                i++;
                                closed = true;
                                break;
                            }
                        }
                        else
                        {
                            if (ch == '\\' && i + 1 < n && text[i + 1] != '\n')
                            {
                                sb.Append(maskStrings ? "  " : text.Substring(i, 2));
                                i += 2;
                                continue;
                            }

                            if (ch == '"')
                            {
                                sb.Append('"');
                                i++;
                                closed = true;
                                break;
                            }

                            if (ch == '\n')
                            {
                                break; // normal string satır sonunda biter; kapanmadı
                            }
                        }

                        sb.Append(maskStrings && ch != '\n' ? ' ' : ch);
                        i++;
                    }

                    if (!closed)
                    {
                        unterminated = true;
                    }

                    continue;
                }

                // C# char literal
                if (c == '\'')
                {
                    sb.Append('\'');
                    i++;
                    int guard = 0;
                    while (i < n && text[i] != '\n' && guard < 6)
                    {
                        if (text[i] == '\\' && i + 1 < n)
                        {
                            sb.Append(text[i]).Append(text[i + 1]);
                            i += 2;
                            guard += 2;
                            continue;
                        }

                        if (text[i] == '\'')
                        {
                            sb.Append('\'');
                            i++;
                            break;
                        }

                        sb.Append(text[i]);
                        i++;
                        guard++;
                    }

                    continue;
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static string Shorten(string s)
        {
            return s.Length > 120 ? s.Substring(0, 120) + "..." : s;
        }

        private static bool RuleAppliesTo(ScanRule rule, CodeLanguage language)
        {
            if (language == CodeLanguage.Unknown || rule.Scope == RuleScope.Any)
            {
                return true;
            }

            if (rule.Scope == RuleScope.CSharpOnly)
            {
                return language == CodeLanguage.CSharp;
            }

            return language == CodeLanguage.Sql;
        }

        private static List<CodeBlock> ExtractBlocks(string source, ScanResult result)
        {
            var blocks = new List<CodeBlock>();
            FenceParseResult parsed = CodeFenceParser.Parse(source);

            if (parsed.HasUnclosedFence)
            {
                result.Warnings.Add("Kapanmamış kod çiti (```) tespit edildi; çıktı kesilmiş veya bozuk olabilir.");
            }

            int csCount = 0;
            int sqlCount = 0;
            int unkCount = 0;

            foreach (FencedBlock fb in parsed.Blocks)
            {
                var block = new CodeBlock { Text = fb.Text };

                switch (fb.Kind)
                {
                    case "csharp":
                        csCount++;
                        block.Language = CodeLanguage.CSharp;
                        block.Label = csCount == 1 ? "C# blok" : $"C# blok #{csCount}";
                        break;
                    case "sql":
                        sqlCount++;
                        block.Language = CodeLanguage.Sql;
                        block.Label = sqlCount == 1 ? "SQL blok" : $"SQL blok #{sqlCount}";
                        break;
                    default:
                        unkCount++;
                        block.Language = CodeLanguage.Unknown;
                        block.Label = unkCount == 1 ? "Kod bloğu" : $"Kod bloğu #{unkCount}";
                        result.Warnings.Add($"{block.Label}: dil etiketi tanınmadı ('{fb.Language}'); bu blok dosyaya yazılmaz.");
                        break;
                }

                blocks.Add(block);
            }

            if (blocks.Count == 0)
            {
                // Hiç kod bloğu yok: ham metin yine taranır ama tarama TAMAM sayılmaz
                result.Warnings.Add("Developer çıktısında hiç markdown kod bloğu bulunamadı; ham metin tarandı (doğrulanamadı).");
                blocks.Add(new CodeBlock
                {
                    Language = CodeLanguage.Unknown,
                    Text = source,
                    Label = "Ham metin"
                });
            }
            else
            {
                if (csCount == 0)
                {
                    result.Warnings.Add("C# kod bloğu yok; C#/SQL çifti eksik.");
                }

                if (sqlCount == 0)
                {
                    result.Warnings.Add("SQL kod bloğu yok; C#/SQL çifti eksik.");
                }
            }

            return blocks;
        }
    }

    // ---------------------------
    // GateDecision + SecurityGate: TEK nihai karar mekanizması
    // ---------------------------
    public class GateDecision
    {
        public GateStatus Status { get; }
        public IReadOnlyList<string> Reasons { get; }

        // Onaylanan kodun SHA-256 parmak izi; FileGenerator yalnızca birebir aynı kodu yazar
        public string? ReviewedCodeFingerprint { get; }

        internal GateDecision(GateStatus status, IEnumerable<string> reasons, string? fingerprint)
        {
            Status = status;
            Reasons = reasons.ToList().AsReadOnly();
            ReviewedCodeFingerprint = fingerprint;
        }

        public bool IsApproved
        {
            get { return Status == GateStatus.Pass; }
        }

        public static GateDecision Error(string reason)
        {
            return new GateDecision(GateStatus.Error, new[] { reason }, null);
        }

        public static string Fingerprint(string code)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(code ?? string.Empty));
                return BitConverter.ToString(hash).Replace("-", string.Empty);
            }
        }

        public static string Label(GateStatus s)
        {
            switch (s)
            {
                case GateStatus.Pass: return "PASS (Onaylandı)";
                case GateStatus.Fail: return "FAIL (Reddedildi)";
                default: return "ERROR (Karar süreci tamamlanamadı)";
            }
        }
    }

    public static class SecurityGate
    {
        // Karar kuralları (sabit sıra):
        //  1) SAST yok/başarısız/kısmi                        => ERROR
        //  2) SecurityAgent çalışmadı                         => ERROR
        //  3) ReviewerAgent çalışmadı veya çıktı UNDECIDED    => ERROR
        //  4) SAST'ta engelleyici bulgu                       => FAIL
        //  5) Reviewer FAIL (SAST temiz olsa da)              => FAIL
        //  6) Aksi halde                                      => PASS
        // SecurityAgent'ın serbest metin raporu karara GİRMEZ. SAST-0 override'ı YOKTUR.
        public static GateDecision Decide(ScanResult? scan, bool securityAgentSucceeded, ReviewerVerdict? reviewer, string? reviewedCode)
        {
            var reasons = new List<string>();

            if (scan == null)
            {
                reasons.Add("[R1] SAST sonucu yok; tarama doğrulanamadı.");
                return new GateDecision(GateStatus.Error, reasons, null);
            }

            if (!scan.Completed)
            {
                reasons.Add($"[R1] SAST taraması tamamlanmadı/doğrulanamadı (durum: {scan.StateLabel}).");
                reasons.AddRange(scan.Errors.Select(e => "     hata: " + e));
                reasons.AddRange(scan.Warnings.Select(w => "     uyarı: " + w));
                int blockingPartial = scan.BlockingFindings.Count();
                if (blockingPartial > 0)
                {
                    reasons.Add($"     ayrıca kısmi taramada {blockingPartial} engelleyici bulgu görüldü.");
                }

                return new GateDecision(GateStatus.Error, reasons, null);
            }

            if (!securityAgentSucceeded)
            {
                reasons.Add("[R2] SecurityAgent çalıştırılamadı; güvenlik karar süreci tamamlanmadı.");
                return new GateDecision(GateStatus.Error, reasons, null);
            }

            if (reviewer == null)
            {
                reasons.Add("[R3] ReviewerAgent çalıştırılamadı; güvenlik karar süreci tamamlanmadı.");
                return new GateDecision(GateStatus.Error, reasons, null);
            }

            if (reviewer == ReviewerVerdict.Undecided)
            {
                reasons.Add("[R3] Reviewer çıktısı boş, belirsiz, çelişkili veya geçersiz biçimde (UNDECIDED).");
                return new GateDecision(GateStatus.Error, reasons, null);
            }

            bool fail = false;

            foreach (SastFinding f in scan.BlockingFindings)
            {
                fail = true;
                string sev = f.SeverityKnown
                    ? $"CVSS {f.Cvss.ToString("0.0", CultureInfo.InvariantCulture)} >= {SecurityPolicy.BlockingCvssThreshold.ToString("0.0", CultureInfo.InvariantCulture)}"
                    : "önem derecesi çözümlenemedi (belirsiz => engelleyici)";
                reasons.Add($"[R4] Engelleyici SAST bulgusu: {f.CweId} ({sev}) - {f.Location}");
            }

            if (reviewer == ReviewerVerdict.Fail)
            {
                fail = true;
                reasons.Add("[R5] Reviewer kararı FAIL (SAST sonucu bunu geçersiz kılmaz).");
            }

            if (fail)
            {
                return new GateDecision(GateStatus.Fail, reasons, null);
            }

            int nonBlocking = scan.Findings.Count;
            reasons.Add($"[R6] SAST tamamlandı, engelleyici bulgu yok (engelleyici olmayan bulgu: {nonBlocking}); SecurityAgent çalıştı; Reviewer PASS.");
            return new GateDecision(
                GateStatus.Pass,
                reasons,
                reviewedCode == null ? null : GateDecision.Fingerprint(reviewedCode));
        }
    }

    // ---------------------------
    // SecurityReportNormalizer: Security yanıtını Reviewer'a göndermeden ÖNCE temizler ve sınırlar
    // ---------------------------
    // Sıra: (1) kapanmamış çit kontrolü -> (2) fenced kod bloklarını çıkar -> (3) Markdown dışı kod tekrarlarını çıkar
    //       -> (4) belirsizse kontrollü özet -> (5) kesin karakter sınırı.
    // Normalizasyon başarısızsa Ok=false döner (çağıran taraf ERROR üretir; sessizce "bulgu yok" denmez).
    // SAST bulguları bu sınıftan ETKİLENMEZ; ayrı ve deterministik veri olarak ScanResult'ta tutulur.
    public class NormalizedSecurityReport
    {
        public bool Ok { get; set; }
        public string Text { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public int RawLength { get; set; }
        public int RemovedFencedBlocks { get; set; }
        public int RemovedCodeRuns { get; set; }
        public bool SummaryMode { get; set; }
        public bool Truncated { get; set; }

        public bool Modified
        {
            get { return RemovedFencedBlocks > 0 || RemovedCodeRuns > 0 || SummaryMode || Truncated; }
        }

        // Kod çıkarımı dışındaki bilgi kaybı (özet modu / satır kısaltma): bu durumda PASS verilmez
        public bool Lossy
        {
            get { return SummaryMode || Truncated; }
        }

        public string Describe()
        {
            return $"{RemovedFencedBlocks} kod bloğu, {RemovedCodeRuns} kod tekrarı çıkarıldı" +
                   (SummaryMode ? "; kontrollü özet modu" : string.Empty) +
                   (Truncated ? "; sınır nedeniyle kısaltıldı" : string.Empty) +
                   $"; {RawLength} -> {Text.Length} karakter";
        }
    }

    public static class SecurityReportNormalizer
    {
        private const int MinRunLength = 4;     // art arda bu kadar kod benzeri satır => kod tekrarı
        private const int MaxLineChars = 400;
        private const int NoteReserve = 330;    // normalizasyon notu + kısaltma bildirimi için ayrılan pay

        private static readonly Regex FindingLine = new Regex(@"CWE-\d+|CVSS|SAST",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, SecurityPolicy.RegexTimeout);

        private static readonly Regex CodeLine = new Regex(
            @"^(?:using\s+[\w\.]+\s*;" +
            @"|namespace\s+[\w\.]+" +
            @"|(?:public|private|protected|internal|static|sealed|abstract|partial|override|virtual|readonly)\s+[\w<\[]" +
            @"|(?:class|struct|interface|enum|record)\s+\w+" +
            @"|(?:CREATE|ALTER|DROP)\s+(?:TABLE|INDEX|PROCEDURE|DATABASE|VIEW)\b" +
            @"|INSERT\s+INTO\b|UPDATE\s+\w+\s+SET\b|DELETE\s+FROM\b|SELECT\s.+\sFROM\b" +
            @"|(?:var|int|string|bool|void|double|decimal|long|byte\[\])\s+\w+\s*(?:=|;|\()" +
            @"|(?:if|for|foreach|while|switch|using|catch)\s*\(" +
            @"|return\b.*;" +
            @"|\w+\s+(?:INT|BIGINT|VARCHAR|NVARCHAR|CHAR|DATETIME|DATETIME2|BIT|DECIMAL|TEXT|UNIQUEIDENTIFIER)\b.*,?\s*$" +
            @"|[{}]\s*;?\s*$" +
            @"|\)\s*;?\s*$" +
            @"|.*[;{]\s*$" +
            @"|\s{4,}(?![-*\d])\S.*[{};=()]" +
            @"|\t(?![-*\d])\S.*[{};=()])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, SecurityPolicy.RegexTimeout);

        private static bool LooksLikeCode(string rawLine)
        {
            string line = rawLine.TrimEnd();
            if (line.Trim().Length == 0)
            {
                return false;
            }

            // Bulgu satırları (CWE/CVSS) kod sayılmaz
            if (FindingLine.IsMatch(line))
            {
                return false;
            }

            // Girintisiz biçim (ör. "    }" veya "    public ...") ve ham biçim (girinti tabanlı kalıplar için) birlikte denenir
            return CodeLine.IsMatch(line) || CodeLine.IsMatch(line.TrimStart());
        }

        private static NormalizedSecurityReport Fail(NormalizedSecurityReport r, string reason)
        {
            r.Ok = false;
            r.Text = string.Empty;
            r.Reason = reason;
            return r;
        }

        private static string Clip(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max) + "...";
        }

        public static NormalizedSecurityReport Normalize(string? raw, int maxChars = SecurityPolicy.MaxReviewerInputChars)
        {
            var r = new NormalizedSecurityReport { RawLength = raw == null ? 0 : raw.Length };

            try
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return Fail(r, "Security yanıtı boş.");
                }

                string text = raw.Replace("\r", string.Empty);

                // (1) Kod çiti sınırları eksik/hatalıysa kalan metin kontrolsüz aktarılmaz
                int fenceCount = Regex.Matches(text, "```", RegexOptions.None, SecurityPolicy.RegexTimeout).Count;
                if (fenceCount % 2 == 1)
                {
                    return Fail(r, "Security yanıtında kod çiti (```) kapanmamış/hatalı; yanıt kontrolsüz aktarılamaz.");
                }

                // (2) Kapalı fenced bloklar (csharp, sql ve etiketsiz dahil; başta/ortada/sonda) çıkarılır
                text = Regex.Replace(text, "```.*?```", m =>
                {
                    r.RemovedFencedBlocks++;
                    return "\n";
                }, RegexOptions.Singleline, SecurityPolicy.RegexTimeout);

                // (3) Markdown dışı kod tekrarı: art arda >= 4 kod benzeri satır (aralardaki boş satırlar tolere edilir)
                string[] lines = text.Split('\n').Select(l => l.TrimEnd()).ToArray();
                var kept = new List<string>();
                int leftoverCode = 0;
                int idx = 0;

                while (idx < lines.Length)
                {
                    if (!LooksLikeCode(lines[idx]))
                    {
                        kept.Add(lines[idx]);
                        idx++;
                        continue;
                    }

                    int j = idx;
                    int codeCount = 0;
                    int lastCode = idx;
                    while (j < lines.Length && (lines[j].Trim().Length == 0 || LooksLikeCode(lines[j])))
                    {
                        if (lines[j].Trim().Length > 0)
                        {
                            codeCount++;
                            lastCode = j;
                        }

                        j++;
                    }

                    if (codeCount >= MinRunLength)
                    {
                        r.RemovedCodeRuns++;
                    }
                    else
                    {
                        // Kısa/izole kod benzeri satırlar: güvenilir ayrıştırılamaz
                        leftoverCode += codeCount;
                        for (int k = idx; k <= lastCode; k++)
                        {
                            kept.Add(lines[k]);
                        }
                    }

                    idx = lastCode + 1;
                }

                List<string> body = kept.Where(l => l.Trim().Length > 0).Select(l => l.Trim()).ToList();

                // (4) Belirsizlik: izole kod benzeri satırlar kaldıysa ham metin geçirilmez; yalnızca bulgu satırları özetlenir
                if (leftoverCode > 0)
                {
                    r.SummaryMode = true;
                    body = body.Where(l => FindingLine.IsMatch(l) && !LooksLikeCode(l)).ToList();
                    if (body.Count == 0)
                    {
                        return Fail(r, "Yanıtta güvenilir biçimde ayrıştırılamayan kod benzeri satırlar var ve özetlenebilecek CWE/CVSS/SAST satırı yok.");
                    }
                }

                if (body.Count == 0)
                {
                    return Fail(r, "Kod çıkarıldıktan sonra anlamlı bir Security raporu kalmadı (yanıt yalnızca koddan oluşuyordu).");
                }

                // Not satırı (Reviewer'a içerik değiştiğini bildirir)
                string note = string.Empty;
                if (r.RemovedFencedBlocks > 0 || r.RemovedCodeRuns > 0 || r.SummaryMode)
                {
                    note = $"[Normalizasyon: {r.RemovedFencedBlocks} kod bloğu, {r.RemovedCodeRuns} kod tekrarı çıkarıldı" +
                           (r.SummaryMode ? "; yalnızca CWE/CVSS/SAST satırları aktarıldı" : string.Empty) + "]";
                }

                // (5) Kesin sınır: önce bulgu satırları, sonra diğer satırlar, orijinal sırayla
                int budget = Math.Max(0, maxChars - NoteReserve);
                var clipped = body.Select(l => Clip(l, MaxLineChars)).ToList();
                var selected = new bool[clipped.Count];
                int used = 0;

                for (int i = 0; i < clipped.Count; i++)
                {
                    if (FindingLine.IsMatch(clipped[i]) && used + clipped[i].Length + 1 <= budget)
                    {
                        selected[i] = true;
                        used += clipped[i].Length + 1;
                    }
                }

                for (int i = 0; i < clipped.Count; i++)
                {
                    if (!selected[i] && !FindingLine.IsMatch(clipped[i]) && used + clipped[i].Length + 1 <= budget)
                    {
                        selected[i] = true;
                        used += clipped[i].Length + 1;
                    }
                }

                int dropped = selected.Count(x => !x);
                if (dropped > 0 || body.Any(l => l.Length > MaxLineChars))
                {
                    r.Truncated = true;
                }

                var sb = new StringBuilder();
                if (note.Length > 0)
                {
                    sb.Append(note).Append('\n'); // bütçe hesabıyla aynı: satır sonu 1 karakter (Windows'ta AppendLine \r\n ekler)
                }

                for (int i = 0; i < clipped.Count; i++)
                {
                    if (selected[i])
                    {
                        sb.Append(clipped[i]).Append('\n'); // bütçe hesabıyla aynı: satır sonu 1 karakter (Windows'ta AppendLine \r\n ekler)
                    }
                }

                if (dropped > 0)
                {
                    sb.Append($"[... {dropped} satır sınır nedeniyle kısaltıldı]").Append('\n'); // bütçe hesabıyla aynı: satır sonu 1 karakter (Windows'ta AppendLine \r\n ekler)
                }

                string result = sb.ToString().Trim();
                if (result.Length > maxChars)
                {
                    result = result.Substring(0, maxChars); // mutlak güvence
                    r.Truncated = true;
                }

                if (result.Length == 0 || selected.All(x => !x))
                {
                    return Fail(r, "Karakter sınırı sonrası aktarılabilir içerik kalmadı.");
                }

                r.Ok = true;
                r.Text = result;
                return r;
            }
            catch (RegexMatchTimeoutException ex)
            {
                return Fail(r, $"Normalizasyon regex zaman aşımı: {ex.Message}");
            }
            catch (Exception ex)
            {
                return Fail(r, $"Normalizasyon beklenmeyen hatayla durdu: {ex.Message}");
            }
        }
    }

    // ---------------------------
    // Denetim Raporu Gizli Bilgi Temizleyici
    // ---------------------------
    public static class AuditRedactor
    {
        private static readonly Regex[] Patterns =
        {
            new Regex(@"(\b(?:password|passwd|pwd|parola|sifre|secret|api_?key|token)\w*\s*=\s*@?)""[^""\r\n]*""",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, SecurityPolicy.RegexTimeout),
            new Regex(@"(\b(?:password|pwd)\s*=\s*)[^;""'\s{}@]+",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, SecurityPolicy.RegexTimeout),
            new Regex(@"(\bPASSWORD\s*=\s*)'[^']*'",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, SecurityPolicy.RegexTimeout),
            new Regex(@"(\bIDENTIFIED\s+BY\s+)'[^']*'",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, SecurityPolicy.RegexTimeout)
        };

        private static readonly string[] Replacements =
        {
            "$1\"***REDACTED***\"",
            "$1***REDACTED***",
            "$1'***REDACTED***'",
            "$1'***REDACTED***'"
        };

        public static string Redact(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            try
            {
                string result = text;
                for (int i = 0; i < Patterns.Length; i++)
                {
                    result = Patterns[i].Replace(result, Replacements[i]);
                }

                return result;
            }
            catch (RegexMatchTimeoutException)
            {
                // Fail-closed: temizlenemeyen içerik rapora yazılmaz
                return "[İçerik gizli bilgi temizleme zaman aşımı nedeniyle rapora yazılmadı]";
            }
        }
    }

    // ---------------------------
    // Denetim Raporu için Deneme Kaydı ve Boru Hattı Sonucu
    // ---------------------------
    // ---------------------------
    // Build & Consistency Validator
    // ---------------------------
    // Developer'ın ürettiği C# kodunu, Foreman'ın KENDİ projesinden bağımsız geçici bir .NET proje dizinine yazar ve
    // Roslyn (Microsoft.CodeAnalysis.CSharp) ile YALNIZCA .NET BCL referanslarına karşı TAM SEMANTİK derleme yapar.
    // Ardından C# varlık sınıfları ile SQL CREATE TABLE tanımları arasında temel ad/tür tutarlılığını kontrol eder.
    // Bu bir güvenlik taraması değildir; SecurityGate kurallarını değiştirmez. Pipeline'a enjekte edilir (varsayılan: kapalı).
    public enum BuildValidationStatus { Passed, Failed, Error }

    public enum BuildDiagnosticCategory { Input, Compilation, Consistency }

    public class BuildDiagnostic
    {
        public BuildDiagnosticCategory Category { get; set; }
        public bool IsError { get; set; } = true;
        public string File { get; set; } = string.Empty;
        public int Line { get; set; }
        public int Column { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;

        public override string ToString()
        {
            return $"{File}({Line},{Column}): {(IsError ? "error" : "warning")} {Code}: {Message}";
        }
    }

    public class BuildValidationResult
    {
        public BuildValidationStatus Status { get; set; }
        public List<BuildDiagnostic> Diagnostics { get; } = new List<BuildDiagnostic>();
        public string ErrorReason { get; set; } = string.Empty;
        public string WorkDirectory { get; set; } = string.Empty;
        public int TruncatedDiagnostics { get; set; }

        public IEnumerable<BuildDiagnostic> Errors
        {
            get { return Diagnostics.Where(d => d.IsError); }
        }

        public static BuildValidationResult FromError(string reason)
        {
            return new BuildValidationResult { Status = BuildValidationStatus.Error, ErrorReason = reason };
        }

        public string StatusLabel
        {
            get
            {
                switch (Status)
                {
                    case BuildValidationStatus.Passed: return "BAŞARILI";
                    case BuildValidationStatus.Failed: return "BAŞARISIZ";
                    default: return "ÇALIŞTIRILAMADI (ERROR)";
                }
            }
        }

        public string ToConsoleText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Doğrulama durumu: {StatusLabel} (Roslyn, yalnızca .NET BCL; hata: {Errors.Count()}, uyarı: {Diagnostics.Count(d => !d.IsError)})");
            if (Status == BuildValidationStatus.Error)
            {
                sb.AppendLine($"  Neden: {ErrorReason}");
            }

            foreach (BuildDiagnostic d in Diagnostics)
            {
                sb.AppendLine("  " + d);
            }

            if (TruncatedDiagnostics > 0)
            {
                sb.AppendLine($"  ... ve {TruncatedDiagnostics} hata daha (listelenmedi)");
            }

            return sb.ToString().TrimEnd();
        }

        // Developer'ın sonraki deneme girdisine eklenen bölüm (yalnızca hatalar; 8192 token bağlamı için kısa)
        public string ToPromptText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[DERLEME VE TUTARLILIK HATALARI] (Roslyn ile derlendi; yalnızca .NET BCL kullanılabilir; biçim: dosya(satır,sütun): kod: mesaj)");
            foreach (BuildDiagnostic d in Errors)
            {
                sb.AppendLine("- " + d);
            }

            if (TruncatedDiagnostics > 0)
            {
                sb.AppendLine($"- ... ve {TruncatedDiagnostics} hata daha");
            }

            sb.AppendLine("Kurallar: Yalnızca .NET BCL kullan (harici NuGet paketi yok). Tanımlamadığın metot/sınıf/alan kullanma; " +
                          "constructor çağrılarını tanımladığın imzayla uyumlu yaz; gerekli using yönergelerini ekle. " +
                          "Her Id'li C# varlığı için bir CREATE TABLE ve her SQL tablosu için bir C# modeli olsun; her C# varlık özelliği için tabloda aynı adlı ve uyumlu türde bir sütun olsun. " +
                          "Parola hash örneği (BCL): System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2.");
            return sb.ToString().TrimEnd();
        }
    }

    public class BuildValidatorOptions
    {
        // Geçici proje dizinlerinin oluşturulacağı kök (varsayılan: sistem geçici dizini). Foreman çıktı dizini KULLANILMAZ.
        public string? TempRoot { get; set; }

        // true ise geçici dizin silinmez (inceleme/test amaçlı)
        public bool KeepWorkDirectory { get; set; }
    }

    public sealed class BuildValidator
    {
        // FileGenerator'ın yazacağı dosya adlarıyla aynı: doğrulanan dosya, diske yazılacak dosyanın birebir aynısıdır
        public const string CsFileName = "Generated_Library.cs";
        public const string SqlFileName = "Generated_Database.sql";
        public const string ProjectFileName = "ForemanGenerated.csproj";
        private const int MaxErrors = 30;

        // 'dotnet new classlib' (net8.0, ImplicitUsings=enable) ile aynı örtük using kümesi
        private static readonly string[] ImplicitUsings =
        {
            "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks"
        };

        private const string ProjectFileText =
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n" +
            "  <!-- Foreman BuildValidator tarafından oluşturulan GEÇİCİ doğrulama projesi. Yalnızca .NET BCL; PackageReference YOK. -->\n" +
            "  <PropertyGroup>\n    <TargetFramework>net8.0</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n" +
            "</Project>\n";

        private static readonly Lazy<IReadOnlyList<Microsoft.CodeAnalysis.MetadataReference>> BclReferences =
            new Lazy<IReadOnlyList<Microsoft.CodeAnalysis.MetadataReference>>(LoadBclReferences);

        private readonly BuildValidatorOptions _options;

        public BuildValidator(BuildValidatorOptions? options = null)
        {
            _options = options ?? new BuildValidatorOptions();
        }

        // Pipeline'a enjekte edilen varsayılan doğrulayıcı (Main: buildValidator: BuildValidator.Validate)
        public static BuildValidationResult Validate(string developerOutput)
        {
            return new BuildValidator().Run(developerOutput);
        }

        public BuildValidationResult Run(string developerOutput)
        {
            var result = new BuildValidationResult();
            string? work = null;

            try
            {
                FenceParseResult parsed = CodeFenceParser.Parse(developerOutput);
                string cs = parsed.JoinKind("csharp");
                string sql = parsed.JoinKind("sql");

                if (parsed.HasUnclosedFence)
                {
                    AddInput(result, "BV003", "Kapanmamış kod çiti (```) var; dosyalar güvenilir biçimde ayrıştırılamaz.");
                }

                if (string.IsNullOrWhiteSpace(cs))
                {
                    AddInput(result, "BV001", "```csharp bloğu yok; derlenecek C# kodu bulunamadı.");
                }

                if (string.IsNullOrWhiteSpace(sql))
                {
                    AddInput(result, "BV002", "```sql bloğu yok; şema tutarlılığı kontrol edilemez.");
                }

                // 1) Geçici .NET proje dizini (Foreman'ın kendi proje/çıktı dizinlerinden AYRI)
                string root = _options.TempRoot ?? Path.GetTempPath();
                work = Path.Combine(root, "foreman-build-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(work);
                result.WorkDirectory = work;

                File.WriteAllText(Path.Combine(work, ProjectFileName), ProjectFileText, Encoding.UTF8);
                File.WriteAllText(Path.Combine(work, "GlobalUsings.g.cs"),
                    string.Join("\n", ImplicitUsings.Select(u => $"global using global::{u};")) + "\n", Encoding.UTF8);
                File.WriteAllText(Path.Combine(work, CsFileName), cs, Encoding.UTF8);
                File.WriteAllText(Path.Combine(work, SqlFileName), sql, Encoding.UTF8);

                if (!string.IsNullOrWhiteSpace(cs))
                {
                    // 2) Roslyn: geçici projedeki dosyalar okunur ve TAM derlenir (Emit: semantik + bağlama hataları)
                    var parseOptions = new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp12);
                    Microsoft.CodeAnalysis.SyntaxTree codeTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
                        File.ReadAllText(Path.Combine(work, CsFileName)), parseOptions, CsFileName, Encoding.UTF8);
                    Microsoft.CodeAnalysis.SyntaxTree usingsTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
                        File.ReadAllText(Path.Combine(work, "GlobalUsings.g.cs")), parseOptions, "GlobalUsings.g.cs", Encoding.UTF8);

                    // Üst düzey ifadeler (top-level statements) varsa konsol uygulaması, yoksa sınıf kitaplığı olarak derlenir
                    bool topLevel = codeTree.GetRoot().DescendantNodes()
                        .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.GlobalStatementSyntax>().Any();
                    var compilationOptions = new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(
                        topLevel ? Microsoft.CodeAnalysis.OutputKind.ConsoleApplication : Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary,
                        nullableContextOptions: Microsoft.CodeAnalysis.NullableContextOptions.Enable);

                    Microsoft.CodeAnalysis.CSharp.CSharpCompilation compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
                        "ForemanGenerated", new[] { codeTree, usingsTree }, BclReferences.Value, compilationOptions);

                    using (var pe = new MemoryStream())
                    {
                        Microsoft.CodeAnalysis.Emit.EmitResult emit = compilation.Emit(pe);
                        var errors = emit.Diagnostics
                            .Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
                            .OrderBy(d => d.Location.GetLineSpan().StartLinePosition.Line)
                            .ToList();

                        foreach (Microsoft.CodeAnalysis.Diagnostic d in errors.Take(MaxErrors))
                        {
                            Microsoft.CodeAnalysis.FileLinePositionSpan span = d.Location.GetLineSpan();
                            result.Diagnostics.Add(new BuildDiagnostic
                            {
                                Category = BuildDiagnosticCategory.Compilation,
                                IsError = true,
                                File = string.IsNullOrEmpty(span.Path) ? CsFileName : span.Path,
                                Line = span.StartLinePosition.Line + 1,
                                Column = span.StartLinePosition.Character + 1,
                                Code = d.Id,
                                Message = d.GetMessage(CultureInfo.InvariantCulture)
                            });
                        }

                        result.TruncatedDiagnostics += Math.Max(0, errors.Count - MaxErrors);
                    }

                    // 3) C# modelleri <-> SQL tabloları
                    if (!string.IsNullOrWhiteSpace(sql))
                    {
                        SchemaConsistencyChecker.Check(codeTree, sql, result);
                    }
                }

                result.Status = result.Diagnostics.Any(d => d.IsError) ? BuildValidationStatus.Failed : BuildValidationStatus.Passed;
                return result;
            }
            catch (Exception ex)
            {
                // Doğrulayıcı çalışamadıysa sonuç ASLA Passed değildir (fail-closed)
                var err = BuildValidationResult.FromError($"{ex.GetType().Name}: {ex.Message}");
                err.WorkDirectory = work ?? string.Empty;
                return err;
            }
            finally
            {
                if (work != null && !_options.KeepWorkDirectory)
                {
                    try
                    {
                        if (Directory.Exists(work)) Directory.Delete(work, true);
                    }
                    catch (IOException)
                    {
                        // geçici dizin silinemedi: sonuç değişmez
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        private static void AddInput(BuildValidationResult r, string code, string message)
        {
            r.Diagnostics.Add(new BuildDiagnostic
            {
                Category = BuildDiagnosticCategory.Input, IsError = true, File = "(Developer çıktısı)", Line = 0, Column = 0, Code = code, Message = message
            });
        }

        // Yalnızca .NET BCL: çalışan paylaşılan framework'ün (Microsoft.NETCore.App) yönetilen derlemeleri.
        // Foreman'ın kendi uygulama bağımlılıkları (Newtonsoft.Json, Microsoft.CodeAnalysis...) bu dizinde değildir ve EKLENMEZ.
        private static IReadOnlyList<Microsoft.CodeAnalysis.MetadataReference> LoadBclReferences()
        {
            string frameworkDir = Path.GetDirectoryName(typeof(object).Assembly.Location) ?? string.Empty;
            if (frameworkDir.Length == 0 || !Directory.Exists(frameworkDir))
            {
                throw new InvalidOperationException(".NET çalışma zamanı (BCL) dizini bulunamadı.");
            }

            var refs = new List<Microsoft.CodeAnalysis.MetadataReference>();
            foreach (string dll in Directory.GetFiles(frameworkDir, "*.dll"))
            {
                string name = Path.GetFileNameWithoutExtension(dll);
                bool bclName = name == "mscorlib" || name == "netstandard" || name.StartsWith("System.", StringComparison.Ordinal) ||
                               name == "System" || name.StartsWith("Microsoft.Win32.", StringComparison.Ordinal) ||
                               name == "Microsoft.CSharp" || name == "Microsoft.VisualBasic" || name == "Microsoft.VisualBasic.Core";
                if (!bclName)
                {
                    continue;
                }

                try
                {
                    System.Reflection.AssemblyName.GetAssemblyName(dll); // yerel (native) DLL'leri ele
                    refs.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(dll));
                }
                catch (BadImageFormatException)
                {
                }
            }

            if (!refs.Any())
            {
                throw new InvalidOperationException("BCL referans derlemeleri yüklenemedi.");
            }

            return refs;
        }
    }

    // C# varlık sınıfları ile SQL CREATE TABLE tanımları arasında temel ad/tür tutarlılığı (bilinçli olarak dar kapsamlı).
    //
    // DESTEKLENEN SQL: 'CREATE TABLE [IF NOT EXISTS] ad ( sütun tür ..., kısıt ... );' — ad şema önekli ve [köşeli],
    //   "çift tırnaklı" veya `backtick`li olabilir; büyük/küçük harf duyarsız; '--' ve '/* */' yorumları; satır içi ve
    //   tablo düzeyi kısıtlar (CONSTRAINT/PRIMARY KEY/FOREIGN KEY/UNIQUE/CHECK/INDEX/KEY); DEFAULT(...), IDENTITY(1,1),
    //   NVARCHAR(MAX), DECIMAL(18,2) gibi parantezli tür/değerler. Diğer ifadeler (INSERT, SELECT, CREATE VIEW/INDEX/PROC) yok sayılır.
    // DESTEKLENMEYEN (BV104 => doğrulama BAŞARISIZ): CREATE TEMPORARY/GLOBAL/LOCAL ... TABLE, CREATE TABLE ... AS SELECT,
    //   sütun listesi olmayan veya kapanmamış parantezli CREATE TABLE, hiç sütun içermeyen tablo.
    //   Tırnaklı ad içinde boşluk/nokta, sütun tanımı içinde iç içe yorum gibi biçimler güvenilir çözümlenmez.
    // KURALLAR: en az bir CREATE TABLE zorunlu (BV103); her SQL tablosu için adı eşleşen C# modeli zorunlu (BV202);
    //   Id (veya <Sınıf>Id) özellikli her C# varlığı için SQL tablosu zorunlu (BV105); eşleşen sınıfta basit türlü her
    //   özellik için sütun (BV101) ve uyumlu tür (BV102) zorunlu. C# modeli olmayan sütunlar yalnızca uyarıdır (BV201).
    public static class SchemaConsistencyChecker
    {
        private sealed class SqlColumn
        {
            public string Name = string.Empty;
            public string Type = string.Empty;
            public int Line;
        }

        private sealed class SqlTable
        {
            public string Name = string.Empty;
            public int Line;
            public List<SqlColumn> Columns = new List<SqlColumn>();
        }

        private static readonly Dictionary<string, string> CsFamily = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "string", "text" }, { "String", "text" }, { "char", "text" }, { "Char", "text" },
            { "int", "integer" }, { "Int32", "integer" }, { "long", "integer" }, { "Int64", "integer" },
            { "short", "integer" }, { "Int16", "integer" }, { "byte", "integer" }, { "Byte", "integer" },
            { "uint", "integer" }, { "ulong", "integer" }, { "ushort", "integer" }, { "sbyte", "integer" },
            { "bool", "bool" }, { "Boolean", "bool" },
            { "decimal", "decimal" }, { "Decimal", "decimal" },
            { "double", "floating" }, { "Double", "floating" }, { "float", "floating" }, { "Single", "floating" },
            { "DateTime", "datetime" }, { "DateTimeOffset", "datetime" }, { "DateOnly", "datetime" },
            { "TimeSpan", "time" }, { "TimeOnly", "time" },
            { "Guid", "guid" },
            { "byte[]", "binary" }, { "Byte[]", "binary" }
        };

        private static readonly Dictionary<string, string> SqlFamily = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "CHAR", "text" }, { "NCHAR", "text" }, { "VARCHAR", "text" }, { "NVARCHAR", "text" }, { "TEXT", "text" }, { "NTEXT", "text" },
            { "CHARACTER", "text" }, { "VARCHAR2", "text" }, { "NVARCHAR2", "text" }, { "CLOB", "text" }, { "MEDIUMTEXT", "text" }, { "LONGTEXT", "text" },
            { "INT", "integer" }, { "INTEGER", "integer" }, { "BIGINT", "integer" }, { "SMALLINT", "integer" }, { "TINYINT", "integer" },
            { "MEDIUMINT", "integer" }, { "SERIAL", "integer" }, { "BIGSERIAL", "integer" },
            { "BIT", "bool" }, { "BOOL", "bool" }, { "BOOLEAN", "bool" },
            { "DECIMAL", "decimal" }, { "NUMERIC", "decimal" }, { "MONEY", "decimal" }, { "SMALLMONEY", "decimal" }, { "NUMBER", "decimal" },
            { "FLOAT", "floating" }, { "REAL", "floating" }, { "DOUBLE", "floating" },
            { "DATE", "datetime" }, { "DATETIME", "datetime" }, { "DATETIME2", "datetime" }, { "SMALLDATETIME", "datetime" },
            { "DATETIMEOFFSET", "datetime" }, { "TIMESTAMP", "datetime" },
            { "TIME", "time" },
            { "UNIQUEIDENTIFIER", "guid" }, { "UUID", "guid" },
            { "BINARY", "binary" }, { "VARBINARY", "binary" }, { "BLOB", "binary" }, { "IMAGE", "binary" }, { "BYTEA", "binary" }, { "ROWVERSION", "binary" }
        };

        // Bilinçli olarak hoşgörülü eşleşmeler (yanlış pozitifi azaltmak için)
        private static bool Compatible(string csFamily, string sqlFamily)
        {
            if (csFamily == sqlFamily) return true;
            if (csFamily == "bool" && sqlFamily == "integer") return true;   // TINYINT/INTEGER ile saklanan bool
            if (csFamily == "guid" && sqlFamily == "text") return true;      // CHAR(36) ile saklanan Guid
            if (csFamily == "integer" && sqlFamily == "decimal") return true; // NUMBER(10) vb.
            return false;
        }

        public static void Check(Microsoft.CodeAnalysis.SyntaxTree codeTree, string sql, BuildValidationResult result)
        {
            var unparsed = new List<KeyValuePair<int, string>>();
            List<SqlTable> tables = ParseTables(sql, unparsed);

            // SQL çözümlenemiyorsa ya da tablo tanımı yoksa doğrulama BAŞARILI SAYILMAZ (sessizce geçilmez)
            foreach (KeyValuePair<int, string> u in unparsed)
            {
                result.Diagnostics.Add(Err(u.Key, "BV104", "CREATE TABLE güvenilir biçimde çözümlenemedi: " + u.Value +
                    ". Desteklenen biçim: CREATE TABLE ad ( sütun tür, ... );"));
            }

            if (tables.Count == 0 && unparsed.Count == 0)
            {
                result.Diagnostics.Add(Err(1, "BV103", "SQL bloğunda çözümlenebilir hiçbir CREATE TABLE tanımı yok; şema tutarlılığı doğrulanamaz."));
            }

            var classes = codeTree.GetRoot().DescendantNodes()
                .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax>()
                .Where(t => t is Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax || t is Microsoft.CodeAnalysis.CSharp.Syntax.RecordDeclarationSyntax)
                .ToList();

            // Kalıcı varlık sayılan C# sınıfları (Id veya <Sınıf>Id otomatik özelliği olan): her biri için SQL tablosu zorunlu
            foreach (Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax c in classes.Where(IsPersistentEntity))
            {
                if (!tables.Any(t => NameMatchesTable(c.Identifier.Text, t.Name)))
                {
                    int line = c.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    result.Diagnostics.Add(new BuildDiagnostic
                    {
                        Category = BuildDiagnosticCategory.Consistency, IsError = true, File = BuildValidator.CsFileName, Line = line, Column = 1,
                        Code = "BV105", Message = $"C# varlığı '{c.Identifier.Text}' için SQL'de karşılık gelen CREATE TABLE yok."
                    });
                }
            }

            foreach (SqlTable table in tables)
            {
                Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax? entity = classes.FirstOrDefault(c => NameMatchesTable(c.Identifier.Text, table.Name));
                if (entity == null)
                {
                    result.Diagnostics.Add(Err(table.Line, "BV202", $"SQL tablosu '{table.Name}' için adı eşleşen bir C# varlık sınıfı yok (her SQL tablosu için bir C# modeli beklenir)."));
                    continue;
                }

                string cls = entity.Identifier.Text;
                var props = entity.Members.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax>()
                    .Where(p => p.Modifiers.Any(m => m.Text == "public") && !p.Modifiers.Any(m => m.Text == "static") && IsAutoProperty(p))
                    .ToList();

                foreach (Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax p in props)
                {
                    string csType = p.Type.ToString().Replace(" ", string.Empty).TrimEnd('?');
                    if (csType.StartsWith("System.", StringComparison.Ordinal)) csType = csType.Substring(7);
                    if (!CsFamily.TryGetValue(csType, out string? csFam))
                    {
                        continue; // navigasyon/koleksiyon/enum/özel tür: kontrol dışı
                    }

                    string prop = p.Identifier.Text;
                    SqlColumn? col = table.Columns.FirstOrDefault(c => Norm(c.Name) == Norm(prop));
                    if (col == null)
                    {
                        result.Diagnostics.Add(Err(table.Line, "BV101",
                            $"{cls}.{prop} C# modelinde var ({csType}) ancak SQL '{table.Name}' tablosunda karşılık gelen sütun yok."));
                        continue;
                    }

                    if (SqlFamily.TryGetValue(col.Type, out string? sqlFam) && !Compatible(csFam, sqlFam))
                    {
                        result.Diagnostics.Add(Err(col.Line, "BV102",
                            $"{cls}.{prop} türü uyumsuz: C# '{csType}' ↔ SQL '{table.Name}.{col.Name}' {col.Type}."));
                    }
                }

                foreach (SqlColumn col in table.Columns.Where(c => !props.Any(p => Norm(p.Identifier.Text) == Norm(c.Name))))
                {
                    result.Diagnostics.Add(Warn(col.Line, "BV201", $"SQL '{table.Name}.{col.Name}' sütununun C# '{cls}' modelinde karşılığı yok."));
                }
            }
        }

        private static bool IsPersistentEntity(Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax c)
        {
            string idName = Norm(c.Identifier.Text) + "id";
            return c.Members.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax>()
                .Any(p => p.Modifiers.Any(m => m.Text == "public") && !p.Modifiers.Any(m => m.Text == "static") && IsAutoProperty(p) &&
                          (Norm(p.Identifier.Text) == "id" || Norm(p.Identifier.Text) == idName));
        }

        private static bool IsAutoProperty(Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax p)
        {
            return p.AccessorList != null && p.ExpressionBody == null &&
                   p.AccessorList.Accessors.Any(a => a.Keyword.Text == "get") &&
                   p.AccessorList.Accessors.All(a => a.Body == null && a.ExpressionBody == null);
        }

        private static string Norm(string name)
        {
            return name.Trim('[', ']', '"', '`').Replace("_", string.Empty).ToLowerInvariant();
        }

        // Kullanici <-> Kullanici / Kullanicilar / Kullanicis ; Hesap <-> Hesaplar ; Category <-> Categories ; User <-> Users
        private static bool NameMatchesTable(string cls, string table)
        {
            string c = Norm(cls);
            string t = Norm(table);
            if (t == c || t == c + "s" || t == c + "es" || t == c + "ler" || t == c + "lar") return true;
            return c.EndsWith("y", StringComparison.Ordinal) && t == c.Substring(0, c.Length - 1) + "ies";
        }

        private static BuildDiagnostic Err(int line, string code, string msg)
        {
            return new BuildDiagnostic { Category = BuildDiagnosticCategory.Consistency, IsError = true, File = BuildValidator.SqlFileName, Line = line, Column = 1, Code = code, Message = msg };
        }

        private static BuildDiagnostic Warn(int line, string code, string msg)
        {
            return new BuildDiagnostic { Category = BuildDiagnosticCategory.Consistency, IsError = false, File = BuildValidator.SqlFileName, Line = line, Column = 1, Code = code, Message = msg };
        }

        // Küçük DDL ayrıştırıcısı: CREATE TABLE ad ( sütun tür ..., kısıt ... ). Yorumlar satır yapısı korunarak silinir.
        private static List<SqlTable> ParseTables(string sql, List<KeyValuePair<int, string>> unparsed)
        {
            string text = StripComments(sql.Replace("\r", string.Empty));
            var tables = new List<SqlTable>();
            int pos = 0;
            while (true)
            {
                int idx = IndexOfWord(text, "CREATE", pos);
                if (idx < 0) break;
                pos = idx + 6;
                int k = SkipWs(text, pos);
                if (!WordAt(text, k, "TABLE"))
                {
                    // CREATE TEMPORARY TABLE / CREATE GLOBAL TEMPORARY TABLE vb.: tablo tanımı ama desteklenmeyen biçim
                    int w = k;
                    for (int n = 0; n < 2 && w < text.Length; n++)
                    {
                        while (w < text.Length && (char.IsLetterOrDigit(text[w]) || text[w] == '_')) w++;
                        w = SkipWs(text, w);
                        if (WordAt(text, w, "TABLE"))
                        {
                            unparsed.Add(new KeyValuePair<int, string>(LineOf(text, idx), "'CREATE " + text.Substring(k, w - k).Trim() + " TABLE' biçimi desteklenmiyor"));
                            break;
                        }
                    }

                    continue;
                }
                k = SkipWs(text, k + 5);
                if (WordAt(text, k, "IF"))
                {
                    // IF NOT EXISTS
                    k = SkipWs(text, k + 2);
                    if (WordAt(text, k, "NOT")) k = SkipWs(text, k + 3);
                    if (WordAt(text, k, "EXISTS")) k = SkipWs(text, k + 6);
                }

                int nameStart = k;
                while (k < text.Length && text[k] != '(' && !char.IsWhiteSpace(text[k])) k++;
                string fullName = text.Substring(nameStart, k - nameStart);
                string name = fullName.Split('.').Last().Trim('[', ']', '"', '`');
                k = SkipWs(text, k);
                if (name.Length == 0)
                {
                    unparsed.Add(new KeyValuePair<int, string>(LineOf(text, idx), "tablo adı bulunamadı"));
                    continue;
                }

                if (k >= text.Length || text[k] != '(')
                {
                    unparsed.Add(new KeyValuePair<int, string>(LineOf(text, idx), $"'{name}' için sütun listesi '(' ile başlamıyor (ör. CREATE TABLE ... AS SELECT desteklenmiyor)"));
                    continue;
                }

                int close = MatchParen(text, k);
                if (close < 0)
                {
                    unparsed.Add(new KeyValuePair<int, string>(LineOf(text, idx), $"'{name}' tanımında kapanmamış parantez"));
                    break;
                }

                var table = new SqlTable { Name = name, Line = LineOf(text, nameStart) };

                foreach (KeyValuePair<int, string> item in SplitTopLevel(text, k + 1, close))
                {
                    string def = item.Value.Trim();
                    if (def.Length == 0) continue;
                    string first = def.Split(new[] { ' ', '\t', '\n', '(' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                    string upper = first.ToUpperInvariant();
                    if (upper == "CONSTRAINT" || upper == "PRIMARY" || upper == "FOREIGN" || upper == "UNIQUE" ||
                        upper == "CHECK" || upper == "INDEX" || upper == "KEY")
                    {
                        continue;
                    }

                    string rest = def.Substring(def.IndexOf(first, StringComparison.Ordinal) + first.Length).TrimStart();
                    string type = new string(rest.TakeWhile(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray());
                    int offset = item.Key + item.Value.IndexOf(first, StringComparison.Ordinal);
                    table.Columns.Add(new SqlColumn { Name = first.Trim('[', ']', '"', '`'), Type = type, Line = LineOf(text, offset) });
                }

                if (table.Columns.Count == 0)
                {
                    unparsed.Add(new KeyValuePair<int, string>(table.Line, $"'{name}' tablosunda hiç sütun tanımı yok"));
                }
                else
                {
                    tables.Add(table);
                }

                pos = close;
            }

            return tables;
        }

        private static string StripComments(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '-' && i + 1 < s.Length && s[i + 1] == '-')
                {
                    while (i < s.Length && s[i] != '\n') { sb.Append(' '); i++; }
                    if (i < s.Length) sb.Append('\n');
                    continue;
                }

                if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    while (i < s.Length && !(s[i] == '*' && i + 1 < s.Length && s[i + 1] == '/')) { sb.Append(s[i] == '\n' ? '\n' : ' '); i++; }
                    sb.Append("  ");
                    i++;
                    continue;
                }

                sb.Append(s[i]);
            }

            return sb.ToString();
        }

        private static int IndexOfWord(string s, string word, int from)
        {
            int i = from;
            while ((i = s.IndexOf(word, i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                bool startOk = i == 0 || !(char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '_');
                bool endOk = i + word.Length >= s.Length || !(char.IsLetterOrDigit(s[i + word.Length]) || s[i + word.Length] == '_');
                if (startOk && endOk) return i;
                i += word.Length;
            }

            return -1;
        }

        private static bool WordAt(string s, int i, string word)
        {
            return i >= 0 && i + word.Length <= s.Length &&
                   string.Compare(s, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0 &&
                   (i + word.Length == s.Length || !(char.IsLetterOrDigit(s[i + word.Length]) || s[i + word.Length] == '_'));
        }

        private static int SkipWs(string s, int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            return i;
        }

        private static int MatchParen(string s, int open)
        {
            int depth = 0;
            for (int i = open; i < s.Length; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')' && --depth == 0) return i;
            }

            return -1;
        }

        private static IEnumerable<KeyValuePair<int, string>> SplitTopLevel(string s, int from, int to)
        {
            int depth = 0;
            int start = from;
            for (int i = from; i < to; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')') depth--;
                else if (s[i] == ',' && depth == 0)
                {
                    yield return new KeyValuePair<int, string>(start, s.Substring(start, i - start));
                    start = i + 1;
                }
            }

            yield return new KeyValuePair<int, string>(start, s.Substring(start, Math.Max(0, to - start)));
        }

        private static int LineOf(string s, int offset)
        {
            int line = 1;
            for (int i = 0; i < offset && i < s.Length; i++)
            {
                if (s[i] == '\n') line++;
            }

            return line;
        }
    }

    public class AttemptRecord
    {
        public BuildValidationResult? BuildValidation { get; set; }
        public int Attempt { get; set; }
        public string DeveloperOutput { get; set; } = string.Empty;
        // Developer'ın ham yanıtı (DeveloperOutput: değerlendirilen metin; fazladan blok yoksa ikisi aynıdır)
        public string RawDeveloperOutput { get; set; } = string.Empty;
        public int DroppedCodeBlocks { get; set; }
        public ScanResult? Scan { get; set; }
        public string SecurityReport { get; set; } = string.Empty;
        public string RawReviewerOutput { get; set; } = string.Empty;
        public ReviewerVerdict? ReviewerVerdict { get; set; }
        public GateDecision? Gate { get; set; }
        public string StepError { get; set; } = string.Empty;
        public bool SecurityAgentRan { get; set; }
        public bool ReviewerAgentRan { get; set; }

        // Security raporu normalizasyonu (denetim izi için)
        public string SecurityNormalizationNote { get; set; } = string.Empty;
    }

    public class PipelineResult
    {
        public List<AttemptRecord> Attempts { get; } = new List<AttemptRecord>();
        public int AttemptLimit { get; set; }
        public int AttemptsUsed { get; set; }
        public string AbortReason { get; set; } = string.Empty;
        public ScanResult? FirstScan { get; set; }
        public GateDecision FinalDecision { get; set; } = GateDecision.Error("Karar süreci çalıştırılmadı.");

        // YALNIZCA nihai karar PASS ise dolu; aksi halde boş
        public string ApprovedCode { get; set; } = string.Empty;
    }

    public class PublishResult
    {
        public bool Written { get; set; }
        public string Reason { get; set; } = string.Empty;
        public List<string> Paths { get; } = new List<string>();

        public static PublishResult NotWritten(string reason)
        {
            return new PublishResult { Written = false, Reason = reason };
        }
    }

    // ---------------------------
    // QualityPipeline: Developer -> SAST -> Security -> Reviewer -> Karar kapısı (self-healing döngüsü)
    // ---------------------------
    public static class QualityPipeline
    {
        // Parola güvenliği bulgusunda Developer'a eklenen yönlendirme (kısa: 8192 token bağlamı için)
        public const string PasswordFixGuidance =
            "[PAROLA GÜVENLİĞİ YÖNERGESİ]\n" +
            "- Parolayı düz metin saklama veya düz metin karşılaştırma.\n" +
            "- Mevcut projede zaten kullanılan ve doğrulanmış bir parola hash/KDF API'sini tercih et. " +
            "Önce projenin mevcut bağımlılıklarını değerlendir; desteklenmeyen paket veya API varmış gibi davranma.\n" +
            "- Projede BCrypt.Net-Next bağımlılığı VARSA örnek: BCrypt.Net.BCrypt.HashPassword(password) ile hash üret, " +
            "girişte BCrypt.Net.BCrypt.Verify(password, hash) ile doğrula. " +
            "Bağımlılık yoksa ek paket gerektirmeyen System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2 (tuz + yüksek iterasyon) kullanılabilir. " +
            "Bunlar örnektir; derlenme garantisi yoktur, API'yi mevcut bağımlılıklara göre seç.\n" +
            "- BCryptPasswordHasher<T> gibi projede tanımlı olduğu doğrulanmamış sınıfları UYDURMA.\n" +
            "- Güvenli parola SAKLAMA (kayıtta hash üretme) ile girişte parola DOĞRULAMAYI (hash'i yeniden hesaplayıp güvenli karşılaştırma / Verify) karıştırma.";

        // Bir ajan adımını çalıştırır; "Hata:" dönerse 1 kez yeniden dener.
        // Hata metni ASLA başarılı çıktı gibi döndürülmez (Success = false olur).
        public static async Task<(bool Success, string Output)> RunAgentWithRetryAsync(IAgent agent, string stepName, string input)
        {
            const int maxRetries = 1;
            string output = string.Empty;

            for (int t = 0; t <= maxRetries; t++)
            {
                if (t > 0)
                {
                    Console.WriteLine($"[Uyarı] {stepName} adımı hata verdi, 1 kez yeniden deneniyor...\n");
                }

                output = await agent.ExecuteTaskAsync(input);

                if (!LocalAiClient.IsErrorResponse(output))
                {
                    return (true, output);
                }

                Console.WriteLine($"[Hata] {stepName} adımı başarısız (girişim {t + 1}/{maxRetries + 1}): {output}\n");
            }

            return (false, output);
        }

        public static async Task<PipelineResult> RunQualityLoopAsync(
            IAgent developer,
            IAgent security,
            IAgent reviewer,
            string plannerTasks,
            int maxAttempts = 2,
            Func<string, ScanResult>? scanner = null,
            Func<string, BuildValidationResult>? buildValidator = null)
        {
            Func<string, ScanResult> scan = scanner ?? StaticVulnerabilityScanner.Scan;

            var result = new PipelineResult { AttemptLimit = maxAttempts };
            string developerInput = plannerTasks;
            int attempt = 1;

            while (attempt <= maxAttempts)
            {
                Console.WriteLine($"--- Deneme {attempt} ---\n");

                var record = new AttemptRecord { Attempt = attempt };
                result.Attempts.Add(record);
                result.AttemptsUsed = attempt;

                // 1) Developer
                Console.WriteLine("Developer kod üretiyor...\n");
                var dev = await RunAgentWithRetryAsync(developer, "Developer", developerInput);
                if (!dev.Success)
                {
                    record.StepError = $"Developer adımı {attempt}. denemede hata verdi: {dev.Output}";
                    record.Gate = GateDecision.Error(record.StepError);
                    result.AbortReason = record.StepError;
                    Console.WriteLine("Developer adımı tamamlanamadı. Hata metni kod sanılmayacak; döngü sonlandırılıyor.\n");
                    break;
                }

                record.RawDeveloperOutput = dev.Output;
                string code = AgentOutputFilter.SelectEvaluatedBlocks(dev.Output, out int droppedBlocks);
                record.DeveloperOutput = code;
                record.DroppedCodeBlocks = droppedBlocks;

                Console.WriteLine("--- Yazılımcı (Developer) Kod Çıktısı ---");
                Console.WriteLine(dev.Output);
                Console.WriteLine("--------------------------------------------\n");
                if (droppedBlocks > 0)
                {
                    Console.WriteLine($"[Değerlendirme] Yanıtta birden fazla kod bloğu var; yalnızca ilk ```csharp ve ilk ```sql bloğu " +
                                      $"değerlendirilecek. {droppedBlocks} fazladan blok yok sayıldı (taranmaz, yazılmaz).\n");
                }

                ProjectMemory.AddLog($"[Developer] Deneme {attempt} Kod Çıktısı: {code}");

                // 2) SAST (deterministik ön tarama)
                ScanResult scanResult;
                try
                {
                    scanResult = scan(code);
                }
                catch (Exception ex)
                {
                    scanResult = ScanResult.Failure($"SAST motoru istisna fırlattı: {ex.Message}");
                }

                if (result.FirstScan == null)
                {
                    result.FirstScan = scanResult;
                }

                record.Scan = scanResult;

                Console.WriteLine("--- [C# SAST Motoru] Ön Tarama Bulguları ---");
                Console.WriteLine(scanResult.ToConsoleText());
                Console.WriteLine("--------------------------------------------------\n");

                // SAST tamamlanmadıysa Security/Reviewer çalıştırılmaz: onay zaten mümkün değil.
                // Tek istisna (self-healing): kısmi taramanın TEK nedeni eksik ```csharp/```sql bloğuysa ve deneme hakkı
                // kalmışsa, bu denemenin kararı yine SecurityGate ile kaydedilir (ERROR) ama döngü bir sonraki denemeye geçer.
                // Son denemede veya başka bir kısmi tarama nedeninde davranış değişmez (fail-closed, dosya yazılmaz).
                if (!scanResult.Completed && attempt < maxAttempts && OnlyMissingCodeBlocks(scanResult))
                {
                    record.Gate = SecurityGate.Decide(scanResult, false, null, code);
                    Console.WriteLine($"Deneme {attempt}: Developer yanıtında kod bloğu eksik ({string.Join(" ", scanResult.Warnings)}). " +
                                      "Security/Reviewer atlandı; Developer'a eksik blok uyarısı gönderiliyor...\n");
                    developerInput = BuildMissingBlockFixInput(scanResult, plannerTasks);
                    attempt++;
                    continue;
                }

                if (!scanResult.Completed)
                {
                    record.Gate = SecurityGate.Decide(scanResult, false, null, code);
                    result.AbortReason = "SAST taraması tamamlanamadı/doğrulanamadı.";
                    Console.WriteLine("SAST taraması doğrulanamadığı için Security/Reviewer adımlarına geçilmedi; döngü sonlandırılıyor.\n");
                    break;
                }

                // 2b) Build & Consistency doğrulaması (enjekte edilir; null ise KAPALI ve davranış eskisiyle aynıdır)
                if (buildValidator != null)
                {
                    BuildValidationResult build;
                    try
                    {
                        build = buildValidator(code) ?? BuildValidationResult.FromError("Doğrulayıcı sonuç döndürmedi.");
                    }
                    catch (Exception ex)
                    {
                        build = BuildValidationResult.FromError($"Doğrulayıcı istisna fırlattı: {ex.Message}");
                    }

                    record.BuildValidation = build;
                    Console.WriteLine("--- [Build & Consistency Validator] Derleme ve Şema Tutarlılığı ---");
                    Console.WriteLine(build.ToConsoleText());
                    Console.WriteLine("--------------------------------------------------\n");

                    if (build.Status == BuildValidationStatus.Error)
                    {
                        // Doğrulama yapılamadı: onay mümkün değil (fail-closed), Security/Reviewer çalıştırılmaz
                        record.StepError = $"Derleme/tutarlılık doğrulaması {attempt}. denemede çalıştırılamadı: {build.ErrorReason}";
                        record.Gate = GateDecision.Error("[B9] " + record.StepError + " Doğrulanmamış kod onaylanamaz.");
                        result.AbortReason = record.StepError;
                        Console.WriteLine("Derleme doğrulaması çalıştırılamadı (ERROR). Security/Reviewer atlandı; döngü sonlandırılıyor.\n");
                        break;
                    }

                    if (build.Status == BuildValidationStatus.Failed)
                    {
                        // Derlenmeyen/tutarsız kod: Security ve Reviewer gereksiz yere çalıştırılmaz; karar FAIL ([B1]).
                        // SecurityGate.Decide çağrılmaz ve değiştirilmez; [N2] ile aynı desende pipeline düzeyinde karar.
                        var reasons = new List<string>
                        {
                            $"[B1] Derleme/tutarlılık doğrulaması BAŞARISIZ: {build.Errors.Count()} hata" +
                            (build.TruncatedDiagnostics > 0 ? $" (+{build.TruncatedDiagnostics} listelenmedi)" : string.Empty) +
                            "; Security ve Reviewer bu denemede çalıştırılmadı."
                        };
                        reasons.AddRange(build.Errors.Take(10).Select(d => "[B1] " + d));
                        int sastBlocking = scanResult.BlockingFindings.Count();
                        if (sastBlocking > 0)
                        {
                            reasons.Add($"[B2] Ayrıca SAST engelleyici bulgu: {sastBlocking} (düzeltme talimatına eklendi).");
                        }

                        record.Gate = new GateDecision(GateStatus.Fail, reasons, null);
                        Console.WriteLine($"--- Güvenlik Kapısı Kararı: {GateDecision.Label(record.Gate.Status)} ---");
                        foreach (string r in record.Gate.Reasons)
                        {
                            Console.WriteLine($"  {r}");
                        }

                        Console.WriteLine();
                        if (attempt >= maxAttempts)
                        {
                            Console.WriteLine($"Deneme {attempt}: maxAttempts sınırına ulaşıldı. Kod derlenmedi/tutarsız; onaylanmadı (FAIL).\n");
                            break;
                        }

                        Console.WriteLine($"Deneme {attempt}: Derleme/tutarlılık doğrulaması başarısız. Developer'a hatalar gönderiliyor...\n");
                        developerInput = BuildFixInput(scanResult, build, null) + BuildRetryContext(record, plannerTasks);
                        attempt++;
                        continue;
                    }
                }

                // 3) Security (hibrit giriş)
                string securityInput =
                    "[C# SAST MOTORU BULGULARI]\n" +
                    scanResult.ToPromptText() +
                    "\n\n[DEVELOPER KODU]\n" +
                    code;

                Console.WriteLine("SAST bulguları + Developer kodu Security'ye aktarılıyor...\n");
                var sec = await RunAgentWithRetryAsync(security, "Security", securityInput);
                record.SecurityAgentRan = true;
                if (!sec.Success)
                {
                    record.StepError = $"Security adımı {attempt}. denemede hata verdi: {sec.Output}";
                    record.Gate = SecurityGate.Decide(scanResult, false, null, code);
                    result.AbortReason = record.StepError;
                    Console.WriteLine("Security adımı tamamlanamadı. Hata metni Reviewer'a aktarılmayacak; döngü sonlandırılıyor.\n");
                    break;
                }

                // Security yanıtı Reviewer'a gitmeden ÖNCE normalize edilir (kod blokları/tekrarları çıkar, 4.000 karakter sınırı).
                // SAST bulguları (scanResult) bundan etkilenmez; ayrı ve deterministik veri olarak korunur.
                NormalizedSecurityReport norm = SecurityReportNormalizer.Normalize(sec.Output);
                if (!norm.Ok)
                {
                    record.SecurityNormalizationNote = "Normalizasyon başarısız: " + norm.Reason;
                    record.StepError = $"Security raporu {attempt}. denemede normalize edilemedi: {norm.Reason}";
                    record.Gate = GateDecision.Error(
                        "[N1] " + record.StepError + " Güvenlik karar süreci tamamlanamadı; Reviewer'a içerik aktarılmadı.");
                    result.AbortReason = record.StepError;
                    Console.WriteLine("Security raporu normalize edilemedi. Reviewer'a aktarılmayacak; döngü sonlandırılıyor.\n");
                    break;
                }

                string securityReport = norm.Text;
                record.SecurityReport = securityReport;
                record.SecurityNormalizationNote = norm.Modified ? norm.Describe() : string.Empty;

                Console.WriteLine("--- Siber Güvenlik (Security) Analiz Raporu ---");
                Console.WriteLine(securityReport);
                if (norm.Modified)
                {
                    Console.WriteLine($"[Normalizasyon] {norm.Describe()}");
                }

                Console.WriteLine("--------------------------------------------------\n");

                ProjectMemory.AddLog($"[Security] Deneme {attempt} Rapor: {securityReport}");

                // 4) Reviewer
                Console.WriteLine("Security raporu Reviewer'a aktarılıyor...\n");
                var rev = await RunAgentWithRetryAsync(reviewer, "Reviewer", securityReport);
                record.ReviewerAgentRan = true;
                if (!rev.Success)
                {
                    record.StepError = $"Reviewer adımı {attempt}. denemede hata verdi: {rev.Output}";
                    record.Gate = SecurityGate.Decide(scanResult, true, null, code);
                    result.AbortReason = record.StepError;
                    Console.WriteLine("Reviewer adımı tamamlanamadı; döngü sonlandırılıyor.\n");
                    break;
                }

                record.RawReviewerOutput = (reviewer as ReviewerAgent)?.LastRawOutput ?? rev.Output;
                ReviewerVerdict verdict = ReviewerOutputParser.Parse(rev.Output);
                record.ReviewerVerdict = verdict;

                // 5) Tek nihai karar kapısı
                GateDecision gate = SecurityGate.Decide(scanResult, true, verdict, code);

                // İçerik kaybı (özet modu / satır kısaltma) güvenlik kararını belirsizleştiriyorsa PASS verilmez.
                // (FAIL/ERROR değiştirilmez; yalnızca PASS düşürülür. SecurityGate kuralları değişmedi.)
                if (gate.Status == GateStatus.Pass && norm.Lossy)
                {
                    gate = GateDecision.Error(
                        "[N2] Security raporu bilgi kaybıyla özetlendi/kısaltıldı (" + norm.Describe() + "); bu durumda PASS verilmez.");
                }

                if (buildValidator != null && gate.Status == GateStatus.Pass)
                {
                    if (record.BuildValidation == null || record.BuildValidation.Status != BuildValidationStatus.Passed)
                    {
                        gate = GateDecision.Error("[B9] Derleme/tutarlılık doğrulaması başarılı değil; doğrulanmamış kod onaylanamaz.");
                    }
                    else
                    {
                        gate = new GateDecision(gate.Status,
                            new[] { "[B0] Derleme ve şema tutarlılığı doğrulandı (Roslyn, yalnızca .NET BCL; 0 hata)." }.Concat(gate.Reasons),
                            gate.ReviewedCodeFingerprint);
                    }
                }

                record.Gate = gate;

                Console.WriteLine("--- Denetmen (Reviewer) Kararı ---");
                Console.WriteLine(ReviewerOutputParser.ToCanonical(verdict));
                Console.WriteLine("-------------------------------------\n");

                Console.WriteLine($"--- Güvenlik Kapısı Kararı: {GateDecision.Label(gate.Status)} ---");
                foreach (string r in gate.Reasons)
                {
                    Console.WriteLine($"  {r}");
                }

                Console.WriteLine();

                if (gate.Status == GateStatus.Pass)
                {
                    Console.WriteLine($"Deneme {attempt}: Güvenlik kapısı PASS verdi. Döngü sonlandırılıyor.\n");
                    break;
                }

                if (gate.Status == GateStatus.Error)
                {
                    result.AbortReason = string.Join(" ", gate.Reasons);
                    Console.WriteLine($"Deneme {attempt}: Karar süreci tamamlanamadı (ERROR). Döngü sonlandırılıyor.\n");
                    break;
                }

                if (attempt >= maxAttempts)
                {
                    Console.WriteLine($"Deneme {attempt}: maxAttempts sınırına ulaşıldı. Kod onaylanmadı (FAIL).\n");
                    break;
                }

                Console.WriteLine($"Deneme {attempt}: Kapı FAIL verdi. Developer'a düzeltme talimatı gönderiliyor...\n");

                // FAIL durumunda: Developer'a (varsa) engelleyici SAST bulguları + Security raporu + düzeltme talimatı gönderilir
                developerInput = BuildFixInput(scanResult, null, securityReport) + BuildRetryContext(record, plannerTasks);

                attempt++;
            }

            AttemptRecord? last = result.Attempts.LastOrDefault();
            if (last?.Gate == null)
            {
                result.FinalDecision = GateDecision.Error("Karar süreci tamamlanamadı (hiç deneme kaydı/karar yok).");
            }
            else
            {
                result.FinalDecision = last.Gate;
                if (last.Gate.Status == GateStatus.Pass)
                {
                    result.ApprovedCode = last.DeveloperOutput;
                }
            }

            return result;
        }

        // Self-healing girdisi: [derleme/tutarlılık hataları] + [SAST engelleyici bulgular] + [parola yönergesi] + [Security raporu].
        // build == null iken metin, doğrulayıcı eklenmeden önceki biçimle birebir aynıdır.
        private const string MissingCSharpWarning = "C# kod bloğu yok; C#/SQL çifti eksik.";
        private const string MissingSqlWarning = "SQL kod bloğu yok; C#/SQL çifti eksik.";

        // Kısmi taramanın TEK nedeni eksik C#/SQL bloğu mu? (hata yok; her uyarı bu iki uyarıdan biri)
        private static bool OnlyMissingCodeBlocks(ScanResult scanResult)
        {
            return scanResult.State == ScanState.Partial &&
                   scanResult.Errors.Count == 0 &&
                   scanResult.Warnings.Count > 0 &&
                   scanResult.Warnings.All(w => w == MissingCSharpWarning || w == MissingSqlWarning);
        }

        // Eksik blok için düzeltme girdisi: uyarı + mevcut düzeltme metni (SAST engelleyici bulgular, parola yönergesi) + özgün görev/plan
        private static string BuildMissingBlockFixInput(ScanResult scanResult, string originalTaskInput)
        {
            bool noCs = scanResult.Warnings.Contains(MissingCSharpWarning);
            bool noSql = scanResult.Warnings.Contains(MissingSqlWarning);
            string missing = noCs && noSql ? "```csharp ve ```sql kod blokları" : noCs ? "```csharp kod bloğu" : "```sql kod bloğu";
            var fix = new StringBuilder();
            fix.Append("[EKSİK KOD BLOĞU]\n");
            fix.Append($"Yanıtında {missing} eksik; mutlaka hem ```csharp hem de ```sql kod bloğu üret.\n\n");
            fix.Append(BuildFixInput(scanResult, null, null));
            fix.Append("\n\n[ÖZGÜN GÖREV VE PLAN]\n");
            fix.Append(originalTaskInput);
            return fix.ToString();
        }

        // Derleme hatası raporuna (BuildValidator çıktısı; validator değişmez) göre 2. deneme için Türkçe ipuçları.
        // Yalnızca CS0246/CS1069 (ve SqlClient/kripto türü adı geçen CS0103/CS0234) için; diğer hatalarda ipucu yok.
        internal const string SqlClientHint =
            "[İPUCU] SqlConnection kullanma, bellek içi List kullan: SqlConnection, SqlCommand, System.Data.SqlClient ve " +
            "Microsoft.Data.SqlClient bu ortamda YOK ve yasaktır. Bu using satırlarını ve veritabanı kodunu sil; veriyi " +
            "List<T> koleksiyonlarında bellekte tut. SQL yalnızca ayrı ```sql bloğunda CREATE TABLE şeması olarak kalsın.";
        internal const string CryptoUsingHint =
            "[İPUCU] Rfc2898DeriveBytes, RandomNumberGenerator, HashAlgorithmName ve CryptographicOperations " +
            "System.Security.Cryptography ad alanındadır: dosyanın en üstüne using System.Security.Cryptography; ekle. " +
            "Dosya using System; using System.Collections.Generic; using System.Linq; using System.Security.Cryptography; " +
            "using System.Text; satırlarıyla başlasın. Parolayı Pbkdf2 ile hash'lemeye devam et.";
        internal const string UnknownTypeHint =
            "[İPUCU] CS0246: bulunamayan türü ya bu kodda tanımla ya da doğru .NET BCL using satırını ekle; NuGet paketi kullanılamaz.";

        internal const string SingleBlockHint =
            "[İPUCU] Kodun birden fazla kopyası birleşti (yinelenen sınıf/üye veya dosya ortasında using). Tüm C# kodunu TEK ```csharp " +
            "bloğunda yaz; using satırları en üstte, her sınıf bir kez. Program sınıfı, Main veya örnek kullanım yazma; hafızayı kopyalama.";
        internal const string Pbkdf2ApiHint =
            "[İPUCU] Rfc2898DeriveBytes.Create/ComputeHash yoktur. Parola için: byte[] salt = RandomNumberGenerator.GetBytes(16); " +
            "byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);";
        // Gerçek qwen3.5 cüzdan çalıştırmasında 1. deneme kodu 5.843 karakterdi ve 4.000 sınırı yüzünden 2. denemeye gönderilmedi
        // (Developer kodu baştan yazdı). 10.000 karakter ≈ 3.300 token: en büyük istek yanıtla birlikte ~11K token; 12K+ bağlam gerekir.
        public const int MaxPreviousCodeChars = 10000;

        // 2. denemede Developer'ın çalışan kodu baştan bozmasını önler (gerçek Qwen 3.5 günlüğü: 1. deneme derlendi ve SAST temizdi;
        // 2. denemede sınıflar yeniden düzenlendi → CS0103, CS0019 ve parolanın metotlar arası taşınmasından 4×CWE-256).
        internal const string NarrowFixAfterReview =
            "[DAR DÜZELTME] Önceki kodun DERLENDİ. Kodu baştan YAZMA: [ÖNCEKİ KODUN]'u temel al ve YALNIZCA yukarıda listelenen " +
            "SAST ve [CWE-XXX] bulgularını gidermek için gereken satırları değiştir. Sınıf yapısını, bulguyla ilgisi olmayan metot imzalarını " +
            "ve çalışan parola kodunu (Pbkdf2 + FixedTimeEquals) AYNEN koru; metotları başka sınıfa taşıma, yeni yardımcı sınıf ekleme. " +
            "'[ÖNERİ]' ile başlayan maddeler prototip kapsamı dışıdır; onlar için kod değiştirme. " +
            NoResubmitAndScope;
        internal const string NarrowFixAfterBuild =
            "[DAR DÜZELTME] Kodu baştan YAZMA: [ÖNCEKİ KODUN]'u temel al ve YALNIZCA yukarıdaki derleme hatalarını ve SAST bulgularını " +
            "gidermek için gereken satırları değiştir; çalışan sınıf yapısını ve metot imzalarını koru. [HATALI SATIRLAR] bölümündeki satırları düzelt. " +
            NoResubmitAndScope;
        internal const string NoResubmitAndScope =
            "Önceki kodu DEĞİŞTİRMEDEN geri gönderme; aynı kod yeniden reddedilir. Kullanıcı görevinde istenmeyen bir özellik " +
            "(ör. AnahtarCifti/anahtar saklama) hataya yol açıyorsa onu düzeltmek yerine sınıfı, metotları ve SQL tablosuyla birlikte KALDIR.";
        public const int MaxErrorLines = 8;

        /// <summary>
        /// Derleme hatalarının işaret ettiği kaynak satırlarını (BuildValidator'ın derlediği Generated_Library.cs ile aynı satır numaralarıyla) verir.
        /// Model yalnızca "satır 184" bilgisiyle hatalı satırı bulamıyordu (gerçek qwen3.5: 2. deneme 1. denemenin birebir kopyası).
        /// </summary>
        internal static string ErrorLinesText(BuildValidationResult? build, string developerOutput)
        {
            if (build == null || build.Status != BuildValidationStatus.Failed) return string.Empty;
            string[] lines = CodeFenceParser.Parse(developerOutput).JoinKind("csharp").Replace("\r", string.Empty).Split('\n');
            var sb = new StringBuilder();
            foreach (int n in build.Errors.Where(e => string.Equals(e.File, "Generated_Library.cs", StringComparison.OrdinalIgnoreCase) && e.Line >= 1 && e.Line <= lines.Length)
                                          .Select(e => e.Line).Distinct().OrderBy(n => n).Take(MaxErrorLines))
            {
                string text = lines[n - 1].Trim();
                if (text.Length > 240) text = text.Substring(0, 240) + " …";
                sb.Append("satır ").Append(n).Append(": ").Append(text).Append('\n');
            }

            return sb.Length == 0 ? string.Empty : "[HATALI SATIRLAR] (Generated_Library.cs; BuildValidator'ın satır numaraları)\n" + sb.ToString().TrimEnd('\n');
        }
        internal const string AuthorizationFixGuidance =
            "[YETKİLENDİRME YÖNERGESİ] (CWE-863/IDOR) Para transferi gibi işlemlerde göndereni çağıranın verdiği ID'ye güvenerek seçme. " +
            "GirisYap başarılı olunca bir oturum anahtarı (Guid) üret, bellekteki Dictionary<string,int> içinde kullanıcıya eşle ve döndür " +
            "(başarısızsa null); " +
            "transfer metodu göndereni bu oturum anahtarından bulsun. Parolayı başka metotlara parametre olarak TAŞIMA " +
            "(parola yalnızca KayitOl/GirisYap içinde Pbkdf2'ye girer).";
        internal const string EncodingIsNotEncryptionGuidance =
            "[ŞİFRELEME YÖNERGESİ] (CWE-327/311) Base64 bir kodlamadır, şifreleme DEĞİLDİR. Kullanıcı görevinde açıkça istenmeyen gizli veri/anahtar " +
            "saklama özelliğini (ör. AnahtarCifti) tamamen KALDIR; koda sabit anahtar (hardcoded key) ekleme.";

        internal static List<string> SecurityFindingGuidance(string? securityReport)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(securityReport)) return list;
            // Yalnızca [CWE-XXX] satırları dikkate alınır; [ÖNERİ] satırları kapsam dışıdır
            string[] cweLines = securityReport.Replace("\r", string.Empty).Split('\n')
                .Where(l => l.TrimStart().StartsWith("[CWE-", StringComparison.Ordinal)).ToArray();
            // Yetkilendirme: içerik esas (gerçek qwen3.5 günlüğü #3'te IDOR yanlışlıkla [ÖNERİ] olarak etiketlendi)
            bool idorAnywhere = securityReport.IndexOf("IDOR", StringComparison.OrdinalIgnoreCase) >= 0;
            if (idorAnywhere || cweLines.Any(l => l.Contains("[CWE-863]") || l.Contains("[CWE-639]") || l.Contains("[CWE-284]") || l.Contains("[CWE-285]")))
            {
                list.Add(AuthorizationFixGuidance);
            }

            // Yalnızca Base64'ü şifreleme sanan [CWE] bulgusu (gerçek günlük #3: uydurma "ConstantTimeEquals" için CWE-327 bu yönergeyi tetiklememeli)
            if (cweLines.Any(l => l.IndexOf("Base64", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                list.Add(EncodingIsNotEncryptionGuidance);
            }

            return list;
        }

        // 2. denemede Developer'ın kendi kodunu ve görevi görmesi için (önceden yalnızca hata listesi gidiyordu).
        internal static string BuildRetryContext(AttemptRecord record, string originalTaskInput)
        {
            var sb = new StringBuilder();
            if (record.BuildValidation != null && record.BuildValidation.Status == BuildValidationStatus.Passed)
            {
                foreach (string g in SecurityFindingGuidance(record.SecurityReport)) sb.Append("\n\n").Append(g);
                sb.Append("\n\n").Append(NarrowFixAfterReview);
            }
            else if (record.BuildValidation != null && record.BuildValidation.Status == BuildValidationStatus.Failed)
            {
                string errorLines = ErrorLinesText(record.BuildValidation, record.DeveloperOutput);
                if (errorLines.Length > 0) sb.Append("\n\n").Append(errorLines);
                // Kodda KDF zaten varken CWE-256 bulunduysa sebep parolanın başka metoda taşınmasıdır (SAST metotlar arası akışı izlemez)
                if (record.Scan != null && record.Scan.BlockingFindings.Any(f => f.CweId == "CWE-256") &&
                    record.DeveloperOutput.Contains("Rfc2898DeriveBytes.Pbkdf2", StringComparison.Ordinal))
                {
                    sb.Append("\n\n").Append(AuthorizationFixGuidance);
                }

                sb.Append("\n\n").Append(NarrowFixAfterBuild);
            }

            if (record.DroppedCodeBlocks > 0)
            {
                sb.Append("\n\n[İPUCU] Yanıtında birden fazla kod bloğu vardı; yalnızca ilk ```csharp ve ilk ```sql bloğu değerlendirildi. ")
                  .Append("Tüm C# kodunu TEK ```csharp bloğunda yaz; hafızayı, planı veya örnek kullanımı yanıtına kopyalama.");
            }

            string previous = record.DeveloperOutput.Trim();
            if (previous.Length <= MaxPreviousCodeChars)
            {
                sb.Append("\n\n[ÖNCEKİ KODUN] (Bu kodu yukarıdaki hatalara göre DÜZELT; yeniden yazarken aynı şablonu kullan)\n").Append(previous);
            }
            else
            {
                sb.Append($"\n\n[ÖNCEKİ KODUN] {previous.Length} karakterdi; bağlam sınırı nedeniyle eklenmedi. Daha kısa yaz.");
            }

            sb.Append("\n\n[ÖZGÜN GÖREV VE PLAN]\n").Append(originalTaskInput);
            return sb.ToString();
        }

        private static readonly string[] SqlClientNames = { "SqlConnection", "SqlCommand", "SqlClient", "SqlDataReader", "SqlParameter" };
        private static readonly string[] CryptoNames = { "Rfc2898DeriveBytes", "RandomNumberGenerator", "HashAlgorithmName", "CryptographicOperations" };

        internal static List<string> BuildErrorHints(BuildValidationResult build)
        {
            var hints = new List<string>();
            List<BuildDiagnostic> errors = build.Errors.ToList();
            Func<BuildDiagnostic, string[], bool> mentions = (d, names) => names.Any(n => d.Message.Contains(n, StringComparison.Ordinal));
            Func<BuildDiagnostic, bool> missingName = d => d.Code == "CS0246" || d.Code == "CS0103" || d.Code == "CS0234";

            bool sql = errors.Any(d => d.Code == "CS1069" || (missingName(d) && mentions(d, SqlClientNames)));
            bool crypto = errors.Any(d => missingName(d) && mentions(d, CryptoNames));
            bool otherUnknownType = errors.Any(d => d.Code == "CS0246" && !mentions(d, SqlClientNames) && !mentions(d, CryptoNames));
            bool duplicated = errors.Any(d => d.Code == "CS1529" || d.Code == "CS0101" || d.Code == "CS0111" || d.Code == "CS0229" || d.Code == "CS0121");
            bool pbkdf2Api = errors.Any(d => (d.Code == "CS0117" || d.Code == "CS1061") && d.Message.Contains("Rfc2898DeriveBytes", StringComparison.Ordinal));

            if (sql) hints.Add(SqlClientHint);
            if (crypto) hints.Add(CryptoUsingHint);
            if (otherUnknownType) hints.Add(UnknownTypeHint);
            if (duplicated) hints.Add(SingleBlockHint);
            if (pbkdf2Api) hints.Add(Pbkdf2ApiHint);
            return hints;
        }

        private static string BuildFixInput(ScanResult scanResult, BuildValidationResult? build, string? securityReport)
        {
            var fix = new StringBuilder("Bu hataları düzelterek C# ve SQL kodunu yeniden yaz:\n\n");
            if (build != null && build.Status == BuildValidationStatus.Failed)
            {
                fix.AppendLine(build.ToPromptText());
                foreach (string hint in BuildErrorHints(build))
                {
                    fix.AppendLine(hint);
                }
                fix.AppendLine();
            }

            string blocking = scanResult.ToBlockingPromptText();
            if (!string.IsNullOrWhiteSpace(blocking))
            {
                fix.AppendLine("[SAST ENGELLEYİCİ BULGULAR]");
                fix.AppendLine(blocking);
                fix.AppendLine();
            }

            if (scanResult.BlockingFindings.Any(f => f.CweId == "CWE-256" || f.CweId == "CWE-916"))
            {
                fix.AppendLine(PasswordFixGuidance);
                fix.AppendLine();
            }

            if (securityReport != null)
            {
                fix.Append(securityReport);
            }

            // Security raporu varsa metin eski biçimle birebir aynı; yalnızca derleme yolunda (rapor yok) sondaki boş satırlar kırpılır
            return securityReport != null ? fix.ToString() : fix.ToString().TrimEnd('\n');
        }

        // Dosya yazımı: YALNIZCA nihai karar PASS ise denenir (FileGenerator ayrıca kendi kontrolünü yapar)
        public static PublishResult PublishIfApproved(PipelineResult pipeline, string? outputDirectory = null)
        {
            if (pipeline.FinalDecision.Status != GateStatus.Pass)
            {
                return PublishResult.NotWritten(
                    $"Nihai karar {pipeline.FinalDecision.Status.ToString().ToUpperInvariant()}; onaysız kod yazılmadı, mevcut dosyalar korundu.");
            }

            return FileGenerator.PublishApprovedCode(pipeline.ApprovedCode, pipeline.FinalDecision, outputDirectory);
        }
    }

    // ---------------------------
    // FileGenerator
    // ---------------------------
    public static class FileGenerator
    {
        private const string CsFileName = "Generated_Library.cs";
        private const string SqlFileName = "Generated_Database.sql";
        private const string AuditReportFileName = "Security_Audit_Report.md";

        // Onay koşulu BURADA da zorunludur (savunma derinliği):
        //  - karar PASS olmalı,
        //  - karar, yazılacak kodun parmak izini taşımalı ve eşleşmeli,
        //  - C# ve SQL blokları İKİSİ de bulunmalı (çift tutarlılığı),
        //  - yazım geçici dosya + geri alma ile "ya ikisi ya hiçbiri" yapılır.
        public static PublishResult PublishApprovedCode(string developerOutput, GateDecision? decision, string? outputDirectory = null)
        {
            if (decision == null || decision.Status != GateStatus.Pass)
            {
                string st = decision == null ? "YOK" : decision.Status.ToString().ToUpperInvariant();
                return PublishResult.NotWritten($"Nihai karar PASS değil ({st}); dosya yazılmadı.");
            }

            if (string.IsNullOrWhiteSpace(developerOutput))
            {
                return PublishResult.NotWritten("Yazılacak kod boş; başarılı tamamlanma sayılmadı, dosya yazılmadı.");
            }

            if (string.IsNullOrEmpty(decision.ReviewedCodeFingerprint) ||
                !string.Equals(decision.ReviewedCodeFingerprint, GateDecision.Fingerprint(developerOutput), StringComparison.Ordinal))
            {
                return PublishResult.NotWritten("Kod, onaylanan/taranan koddan farklı (parmak izi uyuşmuyor); dosya yazılmadı.");
            }

            try
            {
                FenceParseResult parsed = CodeFenceParser.Parse(developerOutput);
                string csharpCode = parsed.JoinKind("csharp");
                string sqlCode = parsed.JoinKind("sql");

                if (string.IsNullOrWhiteSpace(csharpCode) || string.IsNullOrWhiteSpace(sqlCode))
                {
                    return PublishResult.NotWritten("C# ve SQL bloklarının İKİSİ de gerekli (dosya çifti tutarlılığı); dosya yazılmadı, eski dosyalar korundu.");
                }

                string dir = outputDirectory ?? Directory.GetCurrentDirectory();
                string csPath = Path.Combine(dir, CsFileName);
                string sqlPath = Path.Combine(dir, SqlFileName);
                string suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
                string csTmp = csPath + suffix;
                string sqlTmp = sqlPath + suffix;

                byte[]? oldCs = File.Exists(csPath) ? File.ReadAllBytes(csPath) : null;
                byte[]? oldSql = File.Exists(sqlPath) ? File.ReadAllBytes(sqlPath) : null;
                bool csReplaced = false;

                try
                {
                    File.WriteAllText(csTmp, csharpCode, Encoding.UTF8);
                    File.WriteAllText(sqlTmp, sqlCode, Encoding.UTF8);

                    File.Move(csTmp, csPath, true);
                    csReplaced = true;
                    File.Move(sqlTmp, sqlPath, true);
                }
                catch
                {
                    // Geri alma: ya ikisi ya hiçbiri
                    try
                    {
                        if (csReplaced)
                        {
                            if (oldCs != null) File.WriteAllBytes(csPath, oldCs);
                            else if (File.Exists(csPath)) File.Delete(csPath);
                        }
                    }
                    catch
                    {
                        // geri alma başarısız olursa dış catch asıl hatayı raporlar
                    }

                    throw;
                }
                finally
                {
                    TryDelete(csTmp);
                    TryDelete(sqlTmp);
                }

                var ok = new PublishResult { Written = true, Reason = "Onaylı C# ve SQL dosyaları birlikte yazıldı." };
                ok.Paths.Add(csPath);
                ok.Paths.Add(sqlPath);
                Console.WriteLine($"Dosyalar başarıyla oluşturuldu: {csPath}");
                Console.WriteLine($"Dosyalar başarıyla oluşturuldu: {sqlPath}");
                return ok;
            }
            catch (IOException ex)
            {
                return PublishResult.NotWritten($"I/O hatası nedeniyle dosyalar yazılmadı (geri alındı). Detay: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                return PublishResult.NotWritten($"Yazma izni reddedildi; dosyalar yazılmadı. Detay: {ex.Message}");
            }
            catch (Exception ex)
            {
                return PublishResult.NotWritten($"Beklenmeyen hata; dosyalar yazılmadı. Detay: {ex.Message}");
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // geçici dosya temizliği en iyi çabayla yapılır
            }
        }

        // Profesyonel Güvenlik Denetim Raporu (Markdown) - APPEND modu: önceki görevlerin geçmişi korunur
        public static void SaveAuditReport(string userTask, PipelineResult pipeline, PublishResult publish, string? outputDirectory = null)
        {
            try
            {
                string dir = outputDirectory ?? Directory.GetCurrentDirectory();
                string reportPath = Path.Combine(dir, AuditReportFileName);
                bool exists = File.Exists(reportPath);

                int taskNumber = 1;
                if (exists)
                {
                    string existing = File.ReadAllText(reportPath, Encoding.UTF8);
                    taskNumber = Regex.Matches(existing, @"^## Görev #\d+", RegexOptions.Multiline, SecurityPolicy.RegexTimeout).Count + 1;
                }

                var sb = new StringBuilder();

                if (!exists)
                {
                    sb.AppendLine("# Security Audit Report - Project Foreman");
                    sb.AppendLine();
                    sb.AppendLine("_Bu rapor, C# kural tabanlı SAST motoru, yapay zeka ajanları (Security + Reviewer) ve deterministik bir karar kapısı tarafından üretilmiştir. Her görev, `---` ayıracı ile alt alta eklenir. Gizli bilgiler (parola/anahtar değerleri) rapora yazılmaz._");
                    sb.AppendLine();
                }
                else
                {
                    sb.AppendLine();
                    sb.AppendLine("---");
                    sb.AppendLine();
                }

                sb.Append(BuildTaskSection(taskNumber, userTask, pipeline, publish));

                File.AppendAllText(reportPath, sb.ToString(), Encoding.UTF8);
                Console.WriteLine($"Dosyalar başarıyla oluşturuldu: {reportPath} (Görev #{taskNumber} rapora eklendi)");
            }
            catch (IOException ex)
            {
                Console.WriteLine($"Hata: Denetim raporu yazılırken I/O hatası oluştu. Detay: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Console.WriteLine($"Hata: Denetim raporu yazma izni reddedildi. Detay: {ex.Message}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Beklenmeyen hata (SaveAuditReport): {ex.Message}");
            }
        }

        private static string BuildTaskSection(int taskNumber, string userTask, PipelineResult pipeline, PublishResult publish)
        {
            GateDecision final = pipeline.FinalDecision;
            string finalLabel = GateDecision.Label(final.Status);
            string processStatus = string.IsNullOrWhiteSpace(pipeline.AbortReason)
                ? (final.Status == GateStatus.Fail ? "Tamamlandı (kod reddedildi)" : "Tamamlandı")
                : "Erken sonlandırıldı: " + EscapeTableCell(AuditRedactor.Redact(pipeline.AbortReason));

            var sb = new StringBuilder();

            sb.AppendLine($"## Görev #{taskNumber} - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine();

            sb.AppendLine("### 1. Genel Bilgiler ve Nihai Karar");
            sb.AppendLine();
            sb.AppendLine("| Alan | Değer |");
            sb.AppendLine("|------|-------|");
            sb.AppendLine($"| Tarih / Saat | {DateTime.Now:yyyy-MM-dd HH:mm:ss} |");
            sb.AppendLine($"| Kullanıcı Görevi | {EscapeTableCell(AuditRedactor.Redact(userTask))} |");
            sb.AppendLine($"| Deneme (kullanılan / limit) | {pipeline.AttemptsUsed} / {pipeline.AttemptLimit} |");
            sb.AppendLine($"| **Nihai Karar** | **{finalLabel}** |");
            sb.AppendLine($"| Süreç Durumu | {processStatus} |");
            sb.AppendLine($"| Kod diske yazıldı mı | {(publish.Written ? "Evet" : "HAYIR")} - {EscapeTableCell(publish.Reason)} |");
            sb.AppendLine($"| Karar politikası | Engelleyici eşik CVSS >= {SecurityPolicy.BlockingCvssThreshold.ToString("0.0", CultureInfo.InvariantCulture)}; önemi çözümlenemeyen bulgu engelleyici; SAST tamamlanmadıysa/Reviewer belirsizse onay yok; SAST-0 override YOK |");
            sb.AppendLine();
            sb.AppendLine("**Nihai karar gerekçeleri:**");
            sb.AppendLine();
            foreach (string r in final.Reasons)
            {
                sb.AppendLine($"- {AuditRedactor.Redact(r).Replace("\n", " ").Trim()}");
            }

            sb.AppendLine();

            sb.AppendLine("### 2. C# Statik Tarayıcı (SAST) İlk Tespitleri (Deneme 1)");
            sb.AppendLine();
            sb.AppendLine("_Developer ajanının ilk ürettiği kod üzerinde, yapay zeka devreye girmeden önce çalışan deterministik tarama sonuçlarıdır._");
            sb.AppendLine();
            if (pipeline.FirstScan == null)
            {
                sb.AppendLine("_SAST taraması yapılamadı (Developer kod üretemedi)._");
            }
            else
            {
                sb.AppendLine($"Tarama durumu: **{pipeline.FirstScan.StateLabel}**");
                sb.AppendLine();
                sb.AppendLine(pipeline.FirstScan.ToMarkdownTable());
            }

            sb.AppendLine();

            sb.AppendLine("### 3. Deneme Detayları");
            sb.AppendLine();
            foreach (AttemptRecord a in pipeline.Attempts)
            {
                sb.AppendLine($"#### Deneme {a.Attempt}");
                sb.AppendLine();

                if (!string.IsNullOrWhiteSpace(a.StepError))
                {
                    sb.AppendLine($"- Adım hatası: {AuditRedactor.Redact(a.StepError).Replace("\n", " ")}");
                }

                if (string.IsNullOrWhiteSpace(a.DeveloperOutput))
                {
                    sb.AppendLine("- Developer: kod üretilemedi.");
                }
                else if (a.Scan != null)
                {
                    sb.AppendLine($"- SAST tarama durumu: **{a.Scan.StateLabel}**");
                    foreach (string e in a.Scan.Errors) sb.AppendLine($"  - HATA: {AuditRedactor.Redact(e)}");
                    foreach (string w in a.Scan.Warnings) sb.AppendLine($"  - UYARI: {AuditRedactor.Redact(w)}");
                    foreach (string n in a.Scan.Notes) sb.AppendLine($"  - NOT: {n}");
                    sb.AppendLine($"- SAST bulguları: {a.Scan.Findings.Count} (engelleyici: {a.Scan.BlockingFindings.Count()})");
                    if (a.Attempt != 1 && a.Scan.Findings.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine(a.Scan.ToMarkdownTable());
                        sb.AppendLine();
                    }
                }

                if (!string.IsNullOrWhiteSpace(a.SecurityNormalizationNote))
                {
                    sb.AppendLine($"- Security raporu normalizasyonu: {AuditRedactor.Redact(a.SecurityNormalizationNote)}");
                }

                if (a.SecurityAgentRan && !string.IsNullOrWhiteSpace(a.SecurityReport))
                {
                    sb.AppendLine("- SecurityAgent raporu (serbest metin; karar kapısına GİRMEZ):");
                    sb.AppendLine();
                    foreach (string line in AuditRedactor.Redact(a.SecurityReport).Replace("\r", string.Empty).Split('\n'))
                    {
                        sb.AppendLine($"  > {line}");
                    }

                    sb.AppendLine();
                }
                else
                {
                    sb.AppendLine($"- SecurityAgent: {(a.SecurityAgentRan ? "çalıştı ancak rapor alınamadı" : "çalıştırılmadı")}");
                }

                if (a.ReviewerAgentRan && a.ReviewerVerdict.HasValue)
                {
                    string raw = AuditRedactor.Redact(a.RawReviewerOutput).Replace("\r", " ").Replace("\n", " ").Trim();
                    if (raw.Length > 200) raw = raw.Substring(0, 200) + "...";
                    sb.AppendLine($"- Reviewer: ham çıktı `{raw.Replace("`", "'")}` -> normalize karar **{ReviewerOutputParser.ToCanonical(a.ReviewerVerdict.Value)}**");
                }
                else
                {
                    sb.AppendLine($"- Reviewer: {(a.ReviewerAgentRan ? "çalıştı ancak karar alınamadı" : "çalıştırılmadı")}");
                }

                if (a.Gate != null)
                {
                    sb.AppendLine($"- Kapı kararı: **{GateDecision.Label(a.Gate.Status)}**");
                    foreach (string r in a.Gate.Reasons)
                    {
                        sb.AppendLine($"  - {AuditRedactor.Redact(r).Replace("\n", " ").Trim()}");
                    }
                }

                sb.AppendLine("- Override / özel karar kuralı: uygulanmadı (SAST-0 override mekanizması kaldırıldı).");
                sb.AppendLine();
            }

            sb.AppendLine("### 4. Kod Evrimi (Before / After)");
            sb.AppendLine();

            List<AttemptRecord> withCode = pipeline.Attempts
                .Where(a => !string.IsNullOrWhiteSpace(a.DeveloperOutput))
                .ToList();

            if (withCode.Count == 0)
            {
                sb.AppendLine("_Karşılaştırılacak kod kaydı bulunmuyor._");
                sb.AppendLine();
            }
            else
            {
                AttemptRecord before = withCode.First();
                AttemptRecord after = withCode.Last();

                string AfterLabel()
                {
                    if (final.Status == GateStatus.Pass) return "son kod, ONAYLANDI";
                    return $"son kod, ONAYLANMADI - nihai karar {final.Status.ToString().ToUpperInvariant()} (yamalanmış/başarılı sayılmaz)";
                }

                if (ReferenceEquals(before, after))
                {
                    sb.AppendLine($"_Yalnızca tek kod üretildi (Deneme {before.Attempt}); kod evrimi oluşmadı. Durum: {(final.Status == GateStatus.Pass ? "ONAYLANDI" : "ONAYLANMADI - " + final.Status.ToString().ToUpperInvariant())}._");
                    sb.AppendLine();
                    sb.AppendLine(RenderCodeForMarkdown(before.DeveloperOutput));
                    sb.AppendLine();
                }
                else
                {
                    sb.AppendLine($"#### Before - Deneme {before.Attempt} (ilk kod | SAST: {(before.Scan == null ? "?" : before.Scan.Findings.Count.ToString())} bulgu)");
                    sb.AppendLine();
                    sb.AppendLine(RenderCodeForMarkdown(before.DeveloperOutput));
                    sb.AppendLine();
                    sb.AppendLine($"#### After - Deneme {after.Attempt} ({AfterLabel()} | SAST: {(after.Scan == null ? "?" : after.Scan.Findings.Count.ToString())} bulgu)");
                    sb.AppendLine();
                    sb.AppendLine(RenderCodeForMarkdown(after.DeveloperOutput));
                    sb.AppendLine();
                }
            }

            sb.AppendLine("### 5. Sınırlamalar");
            sb.AppendLine();
            sb.AppendLine("- SAST motoru regex/kapsam tabanlı **heuristik** bir ön tarayıcıdır; veri akışı analizi yapmaz, çok satırlı ifadeleri ve başka dosyalardaki kodu çözümlemez. Bulgu yokluğu güvenlik kanıtı değildir.");
            sb.AppendLine("- CVSS değerleri zafiyet sınıfına göre kural tabanlı **tahmini** skorlardır; resmi CVSS hesabı değildir.");
            sb.AppendLine("- SecurityAgent ve ReviewerAgent yerel bir LLM'dir (halüsinasyon yapabilir); Reviewer çıktısı kelime tabanlı muhafazakâr bir doğrulayıcıdan geçer, doğal dil anlayışı garantisi yoktur.");
            sb.AppendLine("- Rapordaki kod ve metinlerden bilinen parola/anahtar kalıpları maskelenir; maskeleme de heuristiktir.");
            sb.AppendLine();

            sb.AppendLine("### 6. Sonuç");
            sb.AppendLine();
            sb.AppendLine($"- Nihai karar: **{finalLabel}**");
            sb.AppendLine($"- Deneme: **{pipeline.AttemptsUsed} / {pipeline.AttemptLimit}**");
            sb.AppendLine($"- Kod diske yazıldı mı: **{(publish.Written ? "Evet" : "Hayır")}**");
            sb.AppendLine($"- Süreç durumu: {processStatus}");
            sb.AppendLine();

            return sb.ToString();
        }

        // Developer çıktısından C# ve SQL bloklarını ayıklayıp (gizli bilgiler maskelenmiş) yeniden çitler
        private static string RenderCodeForMarkdown(string developerOutput)
        {
            FenceParseResult parsed = CodeFenceParser.Parse(developerOutput);
            string csharpCode = AuditRedactor.Redact(parsed.JoinKind("csharp"));
            string sqlCode = AuditRedactor.Redact(parsed.JoinKind("sql"));

            var sb = new StringBuilder();

            if (!string.IsNullOrWhiteSpace(csharpCode))
            {
                sb.AppendLine("```csharp");
                sb.AppendLine(csharpCode);
                sb.AppendLine("```");
            }

            if (!string.IsNullOrWhiteSpace(sqlCode))
            {
                sb.AppendLine("```sql");
                sb.AppendLine(sqlCode);
                sb.AppendLine("```");
            }

            if (sb.Length == 0)
            {
                sb.AppendLine("```text");
                sb.AppendLine(AuditRedactor.Redact(developerOutput).Replace("```", "'''"));
                sb.AppendLine("```");
            }

            return sb.ToString().TrimEnd();
        }

        private static string EscapeTableCell(string value)
        {
            return (value ?? string.Empty)
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Replace("|", "\\|");
        }
    }

    // ---------------------------
    // Program
    // ---------------------------
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("=== Project Foreman - DevSecOps (SAST + Fail-Closed Karar Kapısı + Append Denetim Raporu) ===");
            Console.WriteLine("Agent'lar başlatılıyor (Foreman -> Planner -> [Developer -> SAST -> Security -> Reviewer -> Kapı] Loop -> FileGenerator)...");
            Console.WriteLine("Çıkmak için görev yerine 'exit' yazın.\n");

            IAgent foreman = new ForemanAgent();
            IAgent planner = new PlannerAgent();
            IAgent developer = new DeveloperAgent();
            IAgent security = new SecurityAgent();
            IAgent reviewer = new ReviewerAgent();

            while (true)
            {
                Console.Write("Görev girin (çıkmak için 'exit'): ");
                string? userInput = Console.ReadLine();

                if (string.IsNullOrWhiteSpace(userInput))
                {
                    Console.WriteLine("Uyarı: Boş görev girildi. Lütfen tekrar deneyin.\n");
                    continue;
                }

                if (userInput.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Program sonlandırılıyor. İyi çalışmalar!");
                    break;
                }

                string userTask = userInput.Trim();
                Console.WriteLine($"\nKullanıcı görevi Foreman'a gönderiliyor: \"{userTask}\"\n");

                // 1. Adım: Foreman genel analizi yapar (hata olursa 1 retry, yine hata ise görev sonlandırılır)
                var foremanResult = await QualityPipeline.RunAgentWithRetryAsync(foreman, "Foreman", userTask);
                if (!foremanResult.Success)
                {
                    Console.WriteLine("Foreman adımı tamamlanamadı. Hata mesajı sonraki ajana aktarılmadı; görev sonlandırıldı. Kod üretilmedi, dosya yazılmadı.");
                    Console.WriteLine("Yeni bir görev girebilir veya 'exit' yazarak çıkabilirsiniz.\n");
                    Console.WriteLine(new string('=', 60) + "\n");
                    continue;
                }

                string foremanAnalysis = foremanResult.Output;

                Console.WriteLine("--- Şantiye Şefi (Foreman) Analizi ---");
                Console.WriteLine(foremanAnalysis);
                Console.WriteLine("---------------------------------------\n");

                ProjectMemory.AddLog($"[Foreman] Görev: \"{userTask}\" -> Analiz: {foremanAnalysis}");

                // 2. Adım: Foreman'ın çıktısı, Planner'a girdi olarak aktarılır
                Console.WriteLine("Kullanıcı görevi ve Foreman analizi Planner'a aktarılıyor...\n");
                // Planner, kullanıcının özgün görev metnini de görür (alan ve terimler özet içinde kaybolmasın)
                string plannerInput = $"[KULLANICI GÖREVİ]\n{userTask}\n\n[FOREMAN ANALİZİ]\n{foremanAnalysis}";
                var plannerResult = await QualityPipeline.RunAgentWithRetryAsync(planner, "Planner", plannerInput);
                if (!plannerResult.Success)
                {
                    Console.WriteLine("Planner adımı tamamlanamadı. Hata mesajı sonraki ajana aktarılmadı; görev sonlandırıldı. Kod üretilmedi, dosya yazılmadı.");
                    Console.WriteLine("Yeni bir görev girebilir veya 'exit' yazarak çıkabilirsiniz.\n");
                    Console.WriteLine(new string('=', 60) + "\n");
                    continue;
                }

                string plannerTasks = plannerResult.Output;

                Console.WriteLine("--- Planlamacı (Planner) Görev Listesi ---");
                Console.WriteLine(plannerTasks);
                Console.WriteLine("-------------------------------------------\n");

                ProjectMemory.AddLog($"[Planner] Alt Görev Listesi: {plannerTasks}");

                // 3. Adım: Kalite Kontrol Döngüsü (Developer -> SAST -> Security -> Reviewer -> Kapı)
                // Build & Consistency Validator gerçek akışta AÇIKÇA etkinleştirilir (testlerde varsayılan: kapalı)
                // Developer, kullanıcının özgün görevini ve Planner'ın planını (veri sözleşmesi + görevler) birlikte alır
                string developerTaskInput = $"[KULLANICI GÖREVİ]\n{userTask}\n\n[PLAN]\n{plannerTasks}";
                PipelineResult pipeline = await QualityPipeline.RunQualityLoopAsync(developer, security, reviewer, developerTaskInput, 2,
                    buildValidator: BuildValidator.Validate);

                Console.WriteLine("=== Kalite Kontrol Döngüsü Tamamlandı ===");
                Console.WriteLine($"Toplam Deneme Sayısı: {pipeline.AttemptsUsed} / {pipeline.AttemptLimit}");
                Console.WriteLine($"NİHAİ KARAR: {GateDecision.Label(pipeline.FinalDecision.Status)}");
                foreach (string r in pipeline.FinalDecision.Reasons)
                {
                    Console.WriteLine($"  {r}");
                }

                if (!string.IsNullOrWhiteSpace(pipeline.AbortReason))
                {
                    Console.WriteLine($"Uyarı: Süreç erken sonlandırıldı. Neden: {pipeline.AbortReason}");
                }

                Console.WriteLine();

                // 4. Adım: Dosyalar YALNIZCA nihai karar PASS ise yazılır
                Console.WriteLine("=== Dosya Oluşturma İşlemi Başlıyor ===");
                PublishResult publish = QualityPipeline.PublishIfApproved(pipeline);
                Console.WriteLine(publish.Written
                    ? "Onaylı dosyalar yazıldı."
                    : $"Dosya YAZILMADI: {publish.Reason}");

                // 5. Adım: Resmi Güvenlik Denetim Raporu (append) - her sonuçta (PASS/FAIL/ERROR) yazılır
                FileGenerator.SaveAuditReport(userTask, pipeline, publish);
                Console.WriteLine("=== Dosya Oluşturma İşlemi Tamamlandı ===\n");

                Console.WriteLine("Görev tamamlandı. Yeni bir görev girebilir veya 'exit' yazarak çıkabilirsiniz.\n");
                Console.WriteLine(new string('=', 60) + "\n");
            }
        }
    }
}
