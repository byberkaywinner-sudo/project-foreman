using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace ProjectForeman.WinForms.Theme
{
    /// <summary>
    /// Tutarlı tipografi: arayüz Segoe UI, kod Cascadia Mono (yoksa Consolas). Yazı tipleri bir kez oluşturulur ve
    /// paylaşılır; kontroller bunları Dispose etmez.
    /// </summary>
    public static class UiFonts
    {
        public static readonly string UiFamily = Pick(new[] { "Segoe UI Variable Text", "Segoe UI" }, FontFamily.GenericSansSerif.Name);
        public static readonly string UiSemiboldFamily = Pick(new[] { "Segoe UI Semibold" }, UiFamily);
        public static readonly string MonoFamily = Pick(new[] { "Cascadia Mono", "Cascadia Code", "Consolas" }, FontFamily.GenericMonospace.Name);

        public static readonly Font Body = new Font(UiFamily, 9.75f, FontStyle.Regular);
        public static readonly Font BodyStrong = new Font(UiSemiboldFamily, 9.75f, UiSemiboldFamily == UiFamily ? FontStyle.Bold : FontStyle.Regular);
        public static readonly Font Small = new Font(UiFamily, 8.75f, FontStyle.Regular);
        public static readonly Font SmallStrong = new Font(UiSemiboldFamily, 8.75f, UiSemiboldFamily == UiFamily ? FontStyle.Bold : FontStyle.Regular);
        public static readonly Font Caption = new Font(UiSemiboldFamily, 7.75f, UiSemiboldFamily == UiFamily ? FontStyle.Bold : FontStyle.Regular);
        public static readonly Font Section = new Font(UiSemiboldFamily, 11.5f, UiSemiboldFamily == UiFamily ? FontStyle.Bold : FontStyle.Regular);
        public static readonly Font Title = new Font(UiSemiboldFamily, 17f, UiSemiboldFamily == UiFamily ? FontStyle.Bold : FontStyle.Regular);
        public static readonly Font Metric = new Font(UiSemiboldFamily, 24f, UiSemiboldFamily == UiFamily ? FontStyle.Bold : FontStyle.Regular);
        public static readonly Font Brand = new Font(UiSemiboldFamily, 12f, UiSemiboldFamily == UiFamily ? FontStyle.Bold : FontStyle.Regular);
        public static readonly Font Code = new Font(MonoFamily, 10f, FontStyle.Regular);
        public static readonly Font CodeSmall = new Font(MonoFamily, 9f, FontStyle.Regular);

        private static string Pick(string[] candidates, string fallback)
        {
            try
            {
                using (var installed = new InstalledFontCollection())
                {
                    var names = installed.Families.Select(f => f.Name).ToList();
                    foreach (string c in candidates)
                    {
                        if (names.Any(n => string.Equals(n, c, StringComparison.OrdinalIgnoreCase))) return c;
                    }
                }
            }
            catch (Exception)
            {
                // Yazı tipi listesi okunamazsa varsayılan aile kullanılır
            }

            return fallback;
        }
    }
}
