using System.Collections.Generic;

namespace ProjectForeman.App.AppGen
{
    /// <summary>Generated_Library.cs içinden okunan, arayüze yerleştirilecek public API (yalnızca veri; kod çalıştırmaz).</summary>
    public sealed class LibraryApi
    {
        public List<ApiType> Types { get; } = new List<ApiType>();

        /// <summary>Okuma sırasında atlanan öğeler ve nedenleri (ör. generic sınıf). Arayüz bunları göstermez.</summary>
        public List<string> Skipped { get; } = new List<string>();

        /// <summary>Kaynakta sözdizimi hatası varsa (PASS almış kodda beklenmez) mesajları.</summary>
        public List<string> SyntaxErrors { get; } = new List<string>();
    }

    public enum ApiTypeKind
    {
        /// <summary>public metodu olan sınıf (ör. HavaleServisi): metot kartları</summary>
        Service,

        /// <summary>metodu olmayan, ayarlanabilir özellikli veri sınıfı (ör. Hesap): "yeni kayıt" kartı</summary>
        Entity
    }

    public sealed class ApiType
    {
        /// <summary>Yansıma ile çözülecek tam ad (ad alanı + iç içe sınıflar için '+').</summary>
        public string MetadataName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public ApiTypeKind Kind { get; set; }
        public bool IsStatic { get; set; }
        public bool IsAbstract { get; set; }
        public bool HasParameterlessConstructor { get; set; }
        public List<ApiMember> Constructors { get; } = new List<ApiMember>();
        public List<ApiMember> Methods { get; } = new List<ApiMember>();
        public List<ApiParameter> Properties { get; } = new List<ApiParameter>();
    }

    public sealed class ApiMember
    {
        /// <summary>Metot adı; kurucular için ".ctor".</summary>
        public string Name { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Signature { get; set; } = string.Empty;
        public bool IsStatic { get; set; }
        public List<ApiParameter> Parameters { get; } = new List<ApiParameter>();
    }

    public sealed class ApiParameter
    {
        public string Name { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string TypeText { get; set; } = string.Empty;
        public bool Secret { get; set; }
    }
}
