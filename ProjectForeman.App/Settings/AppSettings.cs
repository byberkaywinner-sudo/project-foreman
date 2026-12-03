using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ProjectForeman.App.Settings
{
    /// <summary>Çıktı klasörü çözümünün sonucu (bkz. AppSettings.ResolveOutputDirectory).</summary>
    public sealed class OutputDirectoryResolution
    {
        public OutputDirectoryResolution(string path, bool changed, string reason)
        {
            Path = path;
            Changed = changed;
            Reason = reason;
        }

        public string Path { get; }

        /// <summary>Kayıtlı/varsayılan klasör kurala takıldığı için başka bir aday seçildi.</summary>
        public bool Changed { get; }

        /// <summary>Değişikliğin veya (geçerli aday yoksa) kullanılamamanın nedeni.</summary>
        public string Reason { get; }
    }

    /// <summary>
    /// Arayüzün değiştirebildiği tek ayarlar. Pipeline davranışını etkileyen hiçbir değer (timeout, maxAttempts,
    /// BuildValidator, model adresi) burada YOKTUR; onlar çekirdekte sabittir ve yalnızca gösterilir (CoreInfo).
    /// </summary>
    public sealed class AppSettings
    {
        public string OutputDirectory { get; set; } = DefaultOutputDirectory();

        public static string DefaultRoot()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(docs)) docs = Path.GetTempPath();
            return Path.Combine(docs, "ProjectForeman");
        }

        public static string DefaultOutputDirectory()
        {
            return Path.Combine(DefaultRoot(), "Çıktılar");
        }

        /// <summary>
        /// Varsayılan klasör güvenlik kuralına takılırsa denenecek adaylar (sırayla). Kural değiştirilmez; yalnızca kuralı
        /// geçen bir klasör seçilir. Ortak Belgeler (%PUBLIC%\Documents) kullanıcı ev klasörünün dışındadır.
        /// </summary>
        public static string[] OutputDirectoryCandidates()
        {
            var list = new System.Collections.Generic.List<string> { DefaultOutputDirectory() };
            string pub = Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments);
            if (!string.IsNullOrEmpty(pub)) list.Add(Path.Combine(pub, "ProjectForeman", "Çıktılar"));
            return list.ToArray();
        }

        /// <summary>
        /// Kullanılacak çıktı klasörünü belirler: kayıtlı klasör geçerliyse o; değilse kuralı geçen ilk aday.
        /// Hiçbiri geçmezse kayıtlı (veya varsayılan) klasör döner ve Reason neden kullanılamadığını açıklar; çalıştırma
        /// arayüzde engellenir. Güvenlik kuralı hiçbir durumda gevşetilmez.
        /// </summary>
        public static OutputDirectoryResolution ResolveOutputDirectory(string? saved)
        {
            return ResolveOutputDirectory(saved, OutputDirectoryCandidates());
        }

        public static OutputDirectoryResolution ResolveOutputDirectory(string? saved, string[] candidates)
        {
            string preferred = string.IsNullOrWhiteSpace(saved) ? DefaultOutputDirectory() : saved!;
            OutputDirectoryCheck first = OutputDirectoryPolicy.Check(preferred);
            if (first.Ok) return new OutputDirectoryResolution(first.FullPath, false, string.Empty);

            foreach (string candidate in candidates)
            {
                OutputDirectoryCheck c = OutputDirectoryPolicy.Check(candidate);
                if (c.Ok)
                {
                    return new OutputDirectoryResolution(c.FullPath, true,
                        "Önceki çıktı klasörü kullanılamıyor: " + first.Reason + " Bunun yerine şu klasör kullanılacak: " + c.FullPath);
                }
            }

            return new OutputDirectoryResolution(preferred, false, first.Reason);
        }

        public static string DefaultSettingsPath()
        {
            return Path.Combine(DefaultRoot(), "settings.json");
        }

        public static string DefaultHistoryPath()
        {
            return Path.Combine(DefaultRoot(), "run_history.jsonl");
        }

        public static AppSettings Load(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    AppSettings? s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path, Encoding.UTF8));
                    if (s != null && !string.IsNullOrWhiteSpace(s.OutputDirectory)) return s;
                }
            }
            catch (Exception)
            {
                // Bozuk ayar dosyası: varsayılanlarla devam edilir (dosya silinmez)
            }

            return new AppSettings();
        }

        public void Save(string path)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
    }
}
