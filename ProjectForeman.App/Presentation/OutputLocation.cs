using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectForeman.App.Presentation.ViewModels;

namespace ProjectForeman.App.Presentation
{
    /// <summary>
    /// Çıktı klasörünü Dosya Gezgini'nde açma hedefi. Yalnızca OKUR (Directory/File.Exists); hiçbir dosya yazmaz,
    /// silmez veya taşımaz. Seçilecek dosya yalnızca çıktı klasörünün içindeyse kullanılır.
    /// </summary>
    public static class OutputLocation
    {
        public const string CSharpFile = "Generated_Library.cs";
        public const string SqlFile = "Generated_Database.sql";
        public const string AuditFile = "Security_Audit_Report.md";
        public const string OlderFileNote = "Bu çalıştırmada dosya yazılmadı; klasördeki dosya önceki onaylı bir çalıştırmaya ait.";

        /// <summary>Ajan Akışı: bu çalıştırmada yazılan C# dosyası, yoksa denetim raporu seçili gösterilir.</summary>
        public static RevealTargetViewModel ForWorkflow(string outputDirectory, IReadOnlyList<string> writtenFiles, string auditReportPath, bool running)
        {
            RevealTargetViewModel t = Base(outputDirectory, running);
            if (!t.Enabled) return t;
            string? select = Inside(outputDirectory, writtenFiles.FirstOrDefault(f => NameIs(f, CSharpFile)))
                             ?? Inside(outputDirectory, writtenFiles.FirstOrDefault())
                             ?? Inside(outputDirectory, auditReportPath);
            t.SelectPath = select ?? string.Empty;
            return t;
        }

        /// <summary>C# Çıktısı / SQL Şeması: ilgili Generated_* dosyası seçili gösterilir (önceki çalıştırmaya aitse not düşülür).</summary>
        public static RevealTargetViewModel ForCode(string outputDirectory, IReadOnlyList<string> writtenFiles, CodeKind kind, bool running)
        {
            RevealTargetViewModel t = Base(outputDirectory, running);
            if (!t.Enabled) return t;
            string name = kind == CodeKind.CSharp ? CSharpFile : SqlFile;
            string? written = Inside(outputDirectory, writtenFiles.FirstOrDefault(f => NameIs(f, name)));
            if (written != null)
            {
                t.SelectPath = written;
                return t;
            }

            string? older = Inside(outputDirectory, Path.Combine(outputDirectory, name));
            if (older != null)
            {
                t.SelectPath = older;
                t.Note = OlderFileNote;
            }
            else
            {
                t.Note = "Bu çalıştırmada " + name + " yazılmadı; klasör açılır.";
            }

            return t;
        }

        /// <summary>explorer.exe bağımsız değişkeni: dosya varsa <c>/select,"yol"</c>, yoksa <c>"klasör"</c>.</summary>
        public static string ExplorerArguments(RevealTargetViewModel target)
        {
            if (target == null || !target.Enabled) throw new InvalidOperationException("Açılacak klasör yok.");
            return string.IsNullOrEmpty(target.SelectPath) ? Quote(target.Folder) : "/select," + Quote(target.SelectPath);
        }

        /// <summary>Nihai karar panelindeki dosya satırları.</summary>
        public static string FilesText(bool written, IReadOnlyList<string> writtenFiles, string auditReportPath, bool running)
        {
            if (running) return string.Empty;
            // Uzun yollar dar panelde kelime ortasından bölünmesin: klasör bir kez (ayraçla biten tam yol), dosyalar altında.
            // Klasör + dosya adı = dosyanın tam yolu. Farklı klasördeki dosya tam yoluyla yazılır.
            var lines = new List<string>();
            string folder = FolderOf(written && writtenFiles.Count > 0 ? writtenFiles[0] : auditReportPath);
            if (written && writtenFiles.Count > 0)
            {
                lines.Add("Yazılan dosyalar:");
                lines.Add(folder);
                for (int i = 0; i < writtenFiles.Count; i++)
                    lines.Add((i == writtenFiles.Count - 1 ? "  └ " : "  ├ ") + Relative(folder, writtenFiles[i]));
            }
            else
            {
                lines.Add("Bu çalıştırmada kod dosyası yazılmadı (onaysız kod diske yazılmaz).");
                if (folder.Length > 0) lines.Add(folder);
            }

            if (!string.IsNullOrEmpty(auditReportPath)) lines.Add("Denetim raporu: " + Relative(folder, auditReportPath));
            return string.Join("\n", lines);
        }

        private static string FolderOf(string? path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            string? dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir)) return string.Empty;
            return dir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? dir : dir + Path.DirectorySeparatorChar;
        }

        private static string Relative(string folder, string path)
        {
            return folder.Length > 0 && FolderOf(path) == folder ? Path.GetFileName(path) : path;
        }

        private static RevealTargetViewModel Base(string outputDirectory, bool running)
        {
            var t = new RevealTargetViewModel { Folder = outputDirectory ?? string.Empty };
            if (running)
            {
                t.Note = "Görev çalışıyor; klasör işlem bitince açılabilir.";
            }
            else if (string.IsNullOrWhiteSpace(outputDirectory) || !Directory.Exists(outputDirectory))
            {
                t.Note = "Çıktı klasörü henüz yok; ilk çalıştırmada oluşturulur.";
            }
            else
            {
                t.Enabled = true;
                t.Folder = Path.GetFullPath(outputDirectory);
            }

            return t;
        }

        // Yalnızca çıktı klasörünün DOĞRUDAN içindeki mevcut bir dosya seçilebilir
        private static string? Inside(string outputDirectory, string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            string full = Path.GetFullPath(path);
            string dir = Path.GetFullPath(outputDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? parent = Path.GetDirectoryName(full);
            return parent != null && string.Equals(parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), dir, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        private static bool NameIs(string? path, string name)
        {
            return path != null && string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase);
        }

        private static string Quote(string s)
        {
            return "\"" + s + "\"";
        }
    }
}
