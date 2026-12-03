using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ProjectForeman.WinForms.Theme
{
    /// <summary>
    /// Windows'un yerel koyu mod çağrıları (NuGet gerektirmez). .NET 8'de Application.SetColorMode yoktur
    /// (.NET 9 ile geldi); bu yüzden başlık çubuğu DWM, kaydırma çubukları uxtheme ile koyulaştırılır.
    /// Desteklenmeyen sistemlerde çağrılar sessizce atlanır; arayüz yine çalışır.
    /// </summary>
    public static class NativeTheme
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
        private const int DwmwaCaptionColor = 35;
        private const int DwmwaBorderColor = 34;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

        /// <summary>Başlık çubuğunu koyu yapar; Windows 11'de başlık ve kenarlık rengini de pencere zeminine eşitler.</summary>
        public static void ApplyDarkTitleBar(Form form)
        {
            if (form == null || !IsWindows()) return;
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref on, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkModeBefore20H1, ref on, sizeof(int));
                }

                int caption = ToColorRef(Palette.Window);
                DwmSetWindowAttribute(form.Handle, DwmwaCaptionColor, ref caption, sizeof(int));
                int border = ToColorRef(Palette.Border);
                DwmSetWindowAttribute(form.Handle, DwmwaBorderColor, ref border, sizeof(int));
            }
            catch (Exception)
            {
                // DWM yok / eski Windows: açık başlık çubuğu kalır
            }
        }

        /// <summary>Kaydırma çubuklarını koyu Explorer temasına geçirir (RichTextBox, DataGridView, ListBox…).</summary>
        public static void ApplyDarkScrollBars(Control control)
        {
            if (control == null || !IsWindows()) return;
            try
            {
                if (control.IsHandleCreated)
                {
                    SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
                }
                else
                {
                    control.HandleCreated += (s, e) =>
                    {
                        try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); } catch (Exception) { }
                    };
                }
            }
            catch (Exception)
            {
                // Tema uygulanamazsa varsayılan kaydırma çubukları kalır
            }
        }

        private static bool IsWindows()
        {
            return Environment.OSVersion.Platform == PlatformID.Win32NT;
        }

        private static int ToColorRef(System.Drawing.Color c)
        {
            return c.R | (c.G << 8) | (c.B << 16);
        }
    }
}
