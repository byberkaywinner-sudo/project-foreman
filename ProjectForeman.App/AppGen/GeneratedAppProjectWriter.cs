using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ProjectForeman.App.AppGen
{
    /// <summary>
    /// Üretilen projeyi diske yazar. Sınırlar (ForemanAppTests AG-5 doğrular):
    /// yalnızca &lt;çıktı klasörü&gt;\Uygulama_Paketi\ altında, HER SEFERİNDE YENİ ve benzersiz bir alt klasöre yazar;
    /// mevcut hiçbir dosyanın üzerine yazmaz, hiçbir dosyayı silmez/taşımaz; çıktı klasöründeki Generated_* ve denetim
    /// raporuna dokunmaz (onaylı kod yalnızca OKUNUR ve yeni klasöre kopyalanır).
    /// </summary>
    public static class GeneratedAppProjectWriter
    {
        public const string PackageFolderName = "Uygulama_Paketi";
        public const string BuildLogFile = "derleme_gunlugu.txt";

        /// <summary>Yeni proje klasörü: Uygulama_Paketi\GeneratedApp_yyyyMMdd_HHmmss_xxxxxx</summary>
        public static string NewProjectFolder(string outputDirectory, DateTime local)
        {
            string root = Path.GetFullPath(Path.Combine(outputDirectory, PackageFolderName));
            for (int i = 0; i < 20; i++)
            {
                string name = "GeneratedApp_" + local.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                string dir = Path.Combine(root, name);
                if (!Directory.Exists(dir) && !File.Exists(dir)) return dir;
            }

            throw new IOException("Benzersiz proje klasörü adı üretilemedi.");
        }

        public static IReadOnlyList<string> Write(string outputDirectory, string projectFolder, IDictionary<string, string> files)
        {
            string outFull = Path.GetFullPath(outputDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string packageRoot = Path.Combine(outFull, PackageFolderName) + Path.DirectorySeparatorChar;
            string target = Path.GetFullPath(projectFolder);
            if (!target.StartsWith(packageRoot, StringComparison.OrdinalIgnoreCase) || target.Length <= packageRoot.Length)
            {
                throw new InvalidOperationException("Proje klasörü " + PackageFolderName + " altında olmalı: " + target);
            }

            if (Directory.Exists(target) || File.Exists(target))
            {
                throw new IOException("Proje klasörü zaten var; mevcut dosyaların üzerine yazılmaz: " + target);
            }

            Directory.CreateDirectory(target);
            var written = new List<string>();
            foreach (KeyValuePair<string, string> f in files.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (f.Key.Contains("..") || Path.IsPathRooted(f.Key) || f.Key.IndexOfAny(new[] { '/', '\\' }) >= 0)
                {
                    throw new InvalidOperationException("Geçersiz dosya adı: " + f.Key);
                }

                string path = Path.Combine(target, f.Key);
                // CreateNew: aynı adlı dosya varsa yazılmaz (üzerine yazma yok)
                using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var w = new StreamWriter(fs, new UTF8Encoding(true)))
                {
                    w.Write(f.Value);
                }

                written.Add(path);
            }

            return written;
        }

        /// <summary>Derleme günlüğünü proje klasörüne yazar (yalnızca o klasörde, yeni dosya olarak).</summary>
        public static string WriteBuildLog(string projectFolder, string text)
        {
            string path = Path.Combine(Path.GetFullPath(projectFolder), BuildLogFile);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var w = new StreamWriter(fs, new UTF8Encoding(true)))
            {
                w.Write(text);
            }

            return path;
        }
    }
}
