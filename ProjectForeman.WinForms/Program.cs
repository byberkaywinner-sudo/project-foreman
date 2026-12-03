using System;
using System.Threading;
using System.Windows.Forms;
using ProjectForeman.WinForms.Services;
using ProjectForeman.WinForms.Shell;

namespace ProjectForeman.WinForms
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // csproj: ApplicationHighDpiMode=PerMonitorV2, ApplicationVisualStyles=true (kaynak üretici bunları uygular)
            ApplicationConfiguration.Initialize();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ShowFatal(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ShowFatal(e.ExceptionObject as Exception);

            using (var shell = new ShellForm())
            {
                var host = new AppHost(shell);
                Application.Run(shell);
            }
        }

        private static void ShowFatal(Exception? ex)
        {
            try
            {
                MessageBox.Show(
                    "Arayüzde beklenmeyen bir hata oluştu.\n\n" + (ex?.GetType().Name ?? "Hata") + ": " + (ex?.Message ?? string.Empty),
                    "Project Foreman", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception)
            {
                // Mesaj kutusu gösterilemezse sessizce geçilir
            }
        }
    }
}
