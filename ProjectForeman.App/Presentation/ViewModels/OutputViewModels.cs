using System.Collections.Generic;

namespace ProjectForeman.App.Presentation.ViewModels
{
    public enum CodeKind
    {
        CSharp,
        Sql
    }

    /// <summary>Gösterilebilecek bir kod sürümü: onaylı kod veya bir denemenin Developer çıktısı.</summary>
    public sealed class CodeVariantViewModel
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool IsApproved { get; set; }
        public StatusKind Kind { get; set; } = StatusKind.Neutral;
        public string StatusText { get; set; } = string.Empty;

        /// <summary>Onaysız kod için kırmızı şerit metni; onaylı kodda boş.</summary>
        public string Banner { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        /// <summary>Kodun nereden geldiği (ör. diskteki dosya yolu veya "Deneme 2 Developer çıktısı").</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Kopyalanan metnin başına eklenecek açıklama (onaysız kodun onaylı sanılmaması için).</summary>
        public string CopyHeader { get; set; } = string.Empty;

        public string EmptyMessage { get; set; } = string.Empty;
    }

    /// <summary>"Çıktı Klasörünü Aç" / "Klasörde Göster" düğmesi: hangi klasör açılır, hangi dosya seçili gösterilir.</summary>
    public sealed class RevealTargetViewModel
    {
        public bool Enabled { get; set; }
        public string Folder { get; set; } = string.Empty;

        /// <summary>Dosya Gezgini'nde seçili gösterilecek dosya (boşsa yalnızca klasör açılır).</summary>
        public string SelectPath { get; set; } = string.Empty;

        /// <summary>Düğme pasifse nedeni; etkinse kullanıcıya gösterilecek kısa not (ör. dosya önceki çalıştırmaya ait).</summary>
        public string Note { get; set; } = string.Empty;
    }

    /// <summary>"Arayüz Oluştur ve Çalıştır (.exe)" düğmesi: yalnızca çekirdekten PASS almış, diske yazılmış onaylı kodda etkin.</summary>
    public sealed class AppGenViewModel
    {
        public const string ButtonText = "Arayüz Oluştur ve Çalıştır (.exe)";

        public bool Visible { get; set; } = true;
        public bool Enabled { get; set; }
        public string Note { get; set; } = "Henüz bir görev çalıştırılmadı.";
    }

    /// <summary>Arayüz derlemesinin canlı durumu (AppHost tutar; görünümler düğmeyi buna göre kilitler).</summary>
    public sealed class AppGenRunState
    {
        public static readonly AppGenRunState Idle = new AppGenRunState();
        public bool Busy { get; set; }
        public bool IsError { get; set; }
        public string Message { get; set; } = string.Empty;
        public string ExePath { get; set; } = string.Empty;
    }

    public sealed class CodeOutputViewModel
    {
        public AppGenViewModel AppGen { get; set; } = new AppGenViewModel();
        public RevealTargetViewModel Reveal { get; set; } = new RevealTargetViewModel { Note = "Henüz bir görev çalıştırılmadı." };
        public bool HasRun { get; set; }
        public bool IsRunning { get; set; }
        public CodeKind Kind { get; set; }
        public string ScopeNote { get; set; } = string.Empty;
        public string DefaultKey { get; set; } = string.Empty;
        public List<CodeVariantViewModel> Variants { get; } = new List<CodeVariantViewModel>();
        public string Message { get; set; } = string.Empty;
    }
}
