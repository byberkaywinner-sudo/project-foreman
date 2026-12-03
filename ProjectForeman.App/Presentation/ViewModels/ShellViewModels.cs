// Bu klasördeki dosyalar BAĞIMSIZ görünüm modelleridir: yalnızca System kullanır, çekirdeğe (ProjectForeman)
// veya App'in diğer katmanlarına bağlı değildir. Arayüz ekranları yalnızca bunları alır; çekirdek türlerinden
// dönüşüm App/Presentation altındaki oluşturucularda yapılır ve ForemanAppTests ile test edilir.
using System;

namespace ProjectForeman.App.Presentation.ViewModels
{
    /// <summary>Durum rozetleri ve göstergeler için anlamsal tür (renk arayüzde seçilir).</summary>
    public enum StatusKind
    {
        Neutral,
        Running,
        Success,
        Warning,
        Danger,
        NotRun,
        Accent
    }

    public enum ConnectionState
    {
        Unknown,
        Checking,
        Connected,
        Unreachable
    }

    /// <summary>Kenar çubuğu alt bilgisindeki bağlantı satırı.</summary>
    public sealed class ConnectionViewModel
    {
        public ConnectionState State { get; set; } = ConnectionState.Unknown;
        public string Text { get; set; } = "LM Studio denetlenmedi";
        public string Detail { get; set; } = string.Empty;
    }

    /// <summary>Kenar çubuğu alt bilgisindeki çekirdek sürüm satırı.</summary>
    public sealed class CoreVersionViewModel
    {
        public string Label { get; set; } = string.Empty;
        public bool IsExpected { get; set; }
    }

    /// <summary>Başlıktaki çalıştırma durumu rozeti.</summary>
    public sealed class RunBadgeViewModel
    {
        public StatusKind Kind { get; set; } = StatusKind.Neutral;
        public string Text { get; set; } = "Hazır";
        public bool IsRunning { get; set; }
        public DateTime? StartedUtc { get; set; }

        public static RunBadgeViewModel Idle()
        {
            return new RunBadgeViewModel { Kind = StatusKind.Neutral, Text = "Hazır" };
        }
    }

    /// <summary>Geliştirici imzası ve pencere başlığı (jüri sunumu). Tek kaynak: arayüz metinleri buradan okunur.</summary>
    public static class Branding
    {
        public const string Developer = "Berkay Tunçdemir";
        public const string DevelopedBy = "Berkay Tunçdemir tarafından geliştirilmiştir";
        public const string Stage = "Geliştirme Aşamasında";
        public const string Signature = DevelopedBy + " • " + Stage;
        public const string WindowTitle = "Project Foreman — Berkay Tunçdemir";
    }
}
