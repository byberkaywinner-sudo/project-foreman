using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ForemanAppTests
{
    /// <summary>
    /// AG testleri için: üretilen kaynakları Roslyn ile derleme ve çalışma zamanı parçasını belleğe yükleme.
    /// WinForms başvuruları: Windows'ta yüklü .NET Desktop çalışma zamanı (shared/Microsoft.WindowsDesktop.App/8.*),
    /// Linux'ta Mono'nun System.Windows.Forms/System.Drawing derlemeleri. İkisi de yoksa test KALIR (atlanmaz).
    /// </summary>
    internal static class AppGenFixtures
    {
        // Gerçekçi üyelik kütüphanesi (Register/Login, PBKDF2, bellek içi List<T>)
        public const string Membership =
            "using System;\nusing System.Collections.Generic;\nusing System.Linq;\nusing System.Security.Cryptography;\nusing System.Text;\n\n" +
            "public class Kullanici\n{\n    public int Id { get; set; }\n    public string KullaniciAdi { get; set; } = string.Empty;\n" +
            "    public string Parola { get; set; } = string.Empty;\n    public byte[] SifreHash { get; set; } = Array.Empty<byte>();\n    public byte[] SifreSalt { get; set; } = Array.Empty<byte>();\n}\n\n" +
            "public class UyelikServisi\n{\n    private readonly List<Kullanici> _kullanicilar = new List<Kullanici>();\n" +
            "    public bool Register(string kullaniciAdi, string sifre)\n    {\n" +
            "        if (string.IsNullOrWhiteSpace(kullaniciAdi) || sifre.Length < 4) throw new ArgumentException(\"Kullanıcı adı boş veya şifre çok kısa.\");\n" +
            "        if (_kullanicilar.Any(k => k.KullaniciAdi == kullaniciAdi)) return false;\n" +
            "        byte[] salt = RandomNumberGenerator.GetBytes(16);\n" +
            "        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 1000, HashAlgorithmName.SHA256, 32);\n" +
            "        _kullanicilar.Add(new Kullanici { Id = _kullanicilar.Count + 1, KullaniciAdi = kullaniciAdi, Parola = sifre, SifreHash = hash, SifreSalt = salt });\n        return true;\n    }\n\n" +
            "    public bool Login(string kullaniciAdi, string sifre)\n    {\n" +
            "        Kullanici? k = _kullanicilar.FirstOrDefault(x => x.KullaniciAdi == kullaniciAdi);\n        if (k == null) return false;\n" +
            "        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, k.SifreSalt, 1000, HashAlgorithmName.SHA256, 32);\n" +
            "        return CryptographicOperations.FixedTimeEquals(hash, k.SifreHash);\n    }\n\n" +
            "    public List<Kullanici> Listele() => _kullanicilar.ToList();\n" +
            "    public async System.Threading.Tasks.Task<int> SayAsync() { await System.Threading.Tasks.Task.Yield(); return _kullanicilar.Count; }\n}\n";

        // Derleme güvenliği: WinForms/üretici adlarıyla çakışan türler, kendi Main'i, ref/out/params, generic, record, struct,
        // enum, arayüz, soyut, iç içe, aşırı yükleme, Türkçe karakterli adlar, global ad alanı
        public const string Edge =
            "using System;\nusing System.Collections.Generic;\nusing System.Threading.Tasks;\n\n" +
            "namespace Demo.Katman\n{\n" +
            "    public class Form { public string Text { get; set; } = \"\"; }\n" +
            "    public class Label { public int Id { get; set; } }\n" +
            "    public class Button { public void Click() { } }\n" +
            "    public static class Program { public static void Main(string[] args) { } public static int Kare(int x) => x * x; }\n" +
            "    public enum Durum { Aktif, Pasif }\n" +
            "    public record Urun(int Id, string Ad, decimal Fiyat);\n" +
            "    public struct Nokta { public int X; public int Y; }\n" +
            "    public interface IDepo { void Ekle(); }\n" +
            "    public abstract class Taban { public abstract void Calis(); public static int Sabit() => 1; }\n" +
            "    public class Genel<T> { public T? Deger { get; set; } }\n" +
            "    public class Servis : Taban\n    {\n" +
            "        private readonly List<Urun> _urunler = new List<Urun>();\n" +
            "        public class Ic { public string Ad { get; set; } = \"\"; public void Yap() { } }\n" +
            "        public override void Calis() { }\n" +
            "        public override string ToString() => \"Servis\";\n" +
            "        public Urun Olustur(int id, string ad, decimal fiyat) { var u = new Urun(id, ad, fiyat); _urunler.Add(u); return u; }\n" +
            "        public IReadOnlyList<Urun> Listele() => _urunler;\n" +
            "        public bool Dene(out int sonuc) { sonuc = 1; return true; }\n" +
            "        public void Arttir(ref int x) { x++; }\n" +
            "        public T Kopya<T>(T x) => x;\n" +
            "        public int Topla(params int[] sayilar) => sayilar == null ? 0 : sayilar.Length;\n" +
            "        public async Task<int> SayAsync() { await Task.Yield(); return _urunler.Count; }\n" +
            "        public Durum Hepsi(Durum d, DateTime t, Guid g, char c, bool b, double o, long l, byte by, Nokta n, Action a, IDepo depo, int? bos) => d;\n" +
            "        public void ParaÇek(decimal tutar) { if (tutar < 0) throw new ArgumentOutOfRangeException(nameof(tutar)); }\n" +
            "        public void Yukle(int a) { }\n        public void Yukle(string a) { }\n" +
            "    }\n}\n\n" +
            "public class MainForm { public void Ac() { } }\n" +
            "public class UiManifest { public static int Say() => 0; }\n" +
            "public class ForemanRuntime { public string Ad { get; set; } = \"\"; }\n" +
            "public class Kok { public static string Selam(string ad) => \"Merhaba \" + ad; }\n";

        public const string TrickyTitle = "Görev \"tırnak\" \\ ters bölü\nyeni satır */ /* yorum {0} — 100% ";

        public sealed class WinFormsRefs
        {
            public List<MetadataReference> References { get; } = new List<MetadataReference>();
            public List<string> Defines { get; } = new List<string>();
            public string Platform { get; set; } = string.Empty;
            public string Error { get; set; } = string.Empty;
        }

        private static string RuntimeDir => Path.GetDirectoryName(typeof(object).Assembly.Location)!;

        private static IEnumerable<string> RuntimeAssemblies()
        {
            string tpa = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
            return tpa.Split(Path.PathSeparator).Where(f => string.Equals(Path.GetDirectoryName(f), RuntimeDir, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsManaged(string f)
        {
            try { AssemblyName.GetAssemblyName(f); return true; } catch { return false; }
        }

        public static WinFormsRefs WinForms()
        {
            var r = new WinFormsRefs();
            string sharedRoot = Path.GetDirectoryName(Path.GetDirectoryName(RuntimeDir)!)!;
            string desktopRoot = Path.Combine(sharedRoot, "Microsoft.WindowsDesktop.App");
            string? desktop = Directory.Exists(desktopRoot)
                ? Directory.GetDirectories(desktopRoot).Where(d => Path.GetFileName(d).StartsWith("8.", StringComparison.Ordinal)).OrderByDescending(d => d, StringComparer.Ordinal).FirstOrDefault()
                : null;
            const string monoForms = "/usr/lib/mono/4.5/System.Windows.Forms.dll";
            const string monoDrawing = "/usr/lib/mono/4.5/System.Drawing.dll";
            var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in RuntimeAssemblies()) byName[Path.GetFileName(f)] = f;
            if (desktop != null)
            {
                foreach (string f in Directory.GetFiles(desktop, "*.dll").Where(IsManaged)) byName[Path.GetFileName(f)] = f;
                r.Platform = "Windows .NET Desktop " + Path.GetFileName(desktop);
            }
            else if (File.Exists(monoForms) && File.Exists(monoDrawing))
            {
                byName.Remove("System.Drawing.dll");
                byName.Remove("System.Drawing.Primitives.dll");
                byName["System.Windows.Forms.dll"] = monoForms;
                byName["System.Drawing.dll"] = monoDrawing;
                r.Defines.Add("FOREMAN_MONO_CHECK");
                r.Platform = "Mono WinForms (Linux; .NET 8 Desktop başvurusu yok)";
            }
            else
            {
                r.Error = "WinForms başvuru derlemeleri bulunamadı (ne shared/Microsoft.WindowsDesktop.App/8.* ne Mono).";
                return r;
            }

            foreach (string f in byName.Values) r.References.Add(MetadataReference.CreateFromFile(f));
            return r;
        }

        public static List<MetadataReference> CoreOnly()
        {
            return RuntimeAssemblies().Select(f => (MetadataReference)MetadataReference.CreateFromFile(f)).ToList();
        }

        public static (bool Ok, List<string> Errors, byte[]? Image) Compile(IDictionary<string, string> files, IEnumerable<string> names, List<MetadataReference> refs, IEnumerable<string> defines, bool exe)
        {
            var parse = new CSharpParseOptions(LanguageVersion.CSharp12, preprocessorSymbols: defines);
            var trees = names.Select(n => CSharpSyntaxTree.ParseText(files[n], parse, path: n)).ToList();
            var options = exe
                ? new CSharpCompilationOptions(OutputKind.WindowsApplication, mainTypeName: "ProjectForemanGeneratedUi.Program", nullableContextOptions: NullableContextOptions.Enable)
                : new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);
            CSharpCompilation c = CSharpCompilation.Create("GeneratedApp", trees, refs, options);
            using (var ms = new MemoryStream())
            {
                var emit = c.Emit(ms);
                var errors = emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToList();
                return (emit.Success, errors, emit.Success ? ms.ToArray() : null);
            }
        }

        public static Assembly Load(byte[] image)
        {
            var ctx = new AssemblyLoadContext("generated-" + Guid.NewGuid().ToString("N"), isCollectible: true);
            using (var ms = new MemoryStream(image)) return ctx.LoadFromStream(ms);
        }

        // ---- yansıma yardımcıları (üretilen tipler internal)
        public static object? Call(Type t, string method, params object?[] args)
        {
            MethodInfo m = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Single(x => x.Name == method && x.GetParameters().Length == args.Length);
            return m.Invoke(null, args);
        }

        public static object? Prop(object o, string name) => o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(o);
    }
}
