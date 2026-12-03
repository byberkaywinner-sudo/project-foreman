using System;
using System.IO;
using System.Text;

namespace ProjectForeman.App.Logging
{
    /// <summary>
    /// Ham konsol günlüğünü kullanıcının seçtiği dosyaya kaydeder (yalnızca açık kullanıcı eylemiyle).
    /// Proje klasörlerine ve üretilen dosyaların adlarına yazmayı reddeder.
    /// </summary>
    public static class RunLogWriter
    {
        public static (bool Ok, string Message) Save(string path, string text)
        {
            if (string.IsNullOrWhiteSpace(path)) return (false, "Dosya yolu boş.");
            string name = Path.GetFileName(path);
            if (name.Equals("Generated_Library.cs", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Generated_Database.sql", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Security_Audit_Report.md", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Bu ad üretilen dosyalara veya denetim raporuna ayrılmıştır; günlük farklı bir adla (.log/.txt) kaydedilmelidir.");
            }

            string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (dir == null) return (false, "Geçersiz yol.");
            Settings.OutputDirectoryCheck check = Settings.OutputDirectoryPolicy.Check(dir);
            if (!check.Ok) return (false, check.Reason);

            try
            {
                File.WriteAllText(path, text ?? string.Empty, new UTF8Encoding(false));
                return (true, "Günlük kaydedildi: " + path);
            }
            catch (Exception ex)
            {
                return (false, "Kaydedilemedi: " + ex.Message);
            }
        }
    }
}
