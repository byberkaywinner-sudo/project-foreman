using System.Collections.Generic;

namespace ProjectForeman.App.Presentation.ViewModels
{
    /// <summary>Çalıştırma koşulları (salt okunur): çekirdekte sabit olan değerler.</summary>
    public sealed class RunConditionsViewModel
    {
        public string Endpoint { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string Temperature { get; set; } = string.Empty;
        public string Timeout { get; set; } = string.Empty;
        public string MaxAttempts { get; set; } = string.Empty;
        public string CoreLabel { get; set; } = string.Empty;
        public bool CoreIsExpected { get; set; }
    }

    public sealed class OutputFolderViewModel
    {
        public string Path { get; set; } = string.Empty;
        public bool IsValid { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public sealed class SampleTaskViewModel
    {
        public SampleTaskViewModel(string label, string text)
        {
            Label = label;
            Text = text;
        }

        public string Label { get; }
        public string Text { get; }
    }

    public static class SampleTasks
    {
        /// <summary>Gerçek model testlerinde kullanılan üç görev metninin aynısı (ForemanLlmRunner).</summary>
        public static IReadOnlyList<SampleTaskViewModel> All { get; } = new List<SampleTaskViewModel>
        {
            new SampleTaskViewModel("Kütüphane", "Bana bir kütüphane yönetim sistemi yap."),
            new SampleTaskViewModel("Bankacılık", "Bana kullanıcı girişi (login) olan ve hesaplar arası para transferi (EFT/Havale) yapan bir bankacılık veritabanı ve C# arka plan sistemi yaz."),
            new SampleTaskViewModel("E-ticaret", "Bana ürün, müşteri ve sipariş yönetimi olan basit bir e-ticaret veritabanı ve C# arka plan sistemi yaz.")
        };
    }
}
