using ProjectForeman.App.AppGen;
using ProjectForeman.App.Presentation.ViewModels;

namespace ProjectForeman.App.Presentation
{
    /// <summary>"Arayüz Oluştur ve Çalıştır (.exe)" düğmesinin durumu; karar çekirdeğin kaydından okunur (fail-closed).</summary>
    public static class AppGenPresenter
    {
        public const string ButtonText = AppGenViewModel.ButtonText;
        public const string ReadyNote = "PASS almış onaylı Generated_Library.cs'ten otomatik WinForms arayüzü üretir, dotnet build -c Release ile derler ve GeneratedApp.exe'yi başlatır.";

        public static AppGenViewModel For(RunSession? session)
        {
            if (session == null) return new AppGenViewModel { Enabled = false, Note = "Henüz bir görev çalıştırılmadı." };
            AppGenEligibility e = GeneratedAppEligibility.Check(session);
            return new AppGenViewModel { Enabled = e.Ok, Note = e.Ok ? ReadyNote : e.Reason };
        }

        public static AppGenViewModel For(RunSession? session, CodeKind kind)
        {
            if (kind != CodeKind.CSharp) return new AppGenViewModel { Visible = false, Enabled = false, Note = "Yalnızca C# Çıktısı ekranında." };
            return For(session);
        }
    }
}
