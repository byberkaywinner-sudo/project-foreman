using System;
using System.IO;

namespace ProjectForeman.App.Settings
{
    public sealed class OutputDirectoryCheck
    {
        public bool Ok { get; set; }
        public string FullPath { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    /// <summary>
    /// Üretilen dosyaların (Generated_Library.cs, Generated_Database.sql, Security_Audit_Report.md) yazılacağı klasörü denetler.
    /// Klasör veya üst klasörlerinden biri bir .NET proje/çözüm klasörüyse reddedilir:
    /// - SDK projeleri klasördeki tüm *.cs dosyalarını derler; Generated_Library.cs bir projeye düşerse o projenin derlemesine karışır.
    /// - Böylece ana proje dahil hiçbir proje klasörüne yanlışlıkla çıktı yazılamaz.
    /// </summary>
    public static class OutputDirectoryPolicy
    {
        public static OutputDirectoryCheck Check(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return Fail(string.Empty, "Çıktı klasörü seçilmedi.");
            }

            string full;
            try
            {
                if (!Path.IsPathRooted(directory))
                {
                    return Fail(directory, "Çıktı klasörü tam (mutlak) bir yol olmalı.");
                }

                full = Path.GetFullPath(directory);
            }
            catch (Exception ex)
            {
                return Fail(directory, "Geçersiz klasör yolu: " + ex.Message);
            }

            if (File.Exists(full))
            {
                return Fail(full, "Seçilen yol bir dosya; klasör olmalı.");
            }

            try
            {
                var current = new DirectoryInfo(full);
                while (current != null)
                {
                    string[] blocking = current.Exists ? ProjectFiles(current) : new string[0];
                    if (blocking.Length > 0)
                    {
                        // Kural değişmedi; mesaj engelleyen dosyayı adıyla gösterir (teşhis için)
                        return Fail(full, $"Seçilen klasör bir .NET proje/çözüm klasörünün içinde ({current.FullName}). " +
                                          $"Engelleyen dosya: {string.Join(", ", blocking)}. " +
                                          "Üretilen .cs dosyası o projenin derlemesine karışabilir; proje klasörlerinin dışında bir klasör seçin.");
                    }

                    current = current.Parent;
                }
            }
            catch (Exception ex)
            {
                return Fail(full, "Klasör denetlenemedi: " + ex.Message);
            }

            return new OutputDirectoryCheck { Ok = true, FullPath = full };
        }

        private static readonly string[] ProjectPatterns = { "*.csproj", "*.sln", "*.slnx", "*.vbproj", "*.fsproj" };

        /// <summary>Klasörde (yalnızca üst düzeyde) bulunan proje/çözüm dosyalarının adları.</summary>
        private static string[] ProjectFiles(DirectoryInfo dir)
        {
            var found = new System.Collections.Generic.List<string>();
            try
            {
                foreach (string pattern in ProjectPatterns)
                {
                    foreach (FileInfo f in dir.GetFiles(pattern, SearchOption.TopDirectoryOnly)) found.Add(f.Name);
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Okunamayan üst klasör (ör. sistem kökü) proje klasörü sayılmaz
            }

            // Windows'ta "*.sln" deseni ".slnx" dosyalarını da eşleyebilir; aynı ad bir kez listelenir
            var unique = new System.Collections.Generic.SortedSet<string>(found, StringComparer.OrdinalIgnoreCase);
            return new System.Collections.Generic.List<string>(unique).ToArray();
        }

        private static OutputDirectoryCheck Fail(string path, string reason)
        {
            return new OutputDirectoryCheck { Ok = false, FullPath = path, Reason = reason };
        }
    }
}
