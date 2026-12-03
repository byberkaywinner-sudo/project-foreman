using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ProjectForeman.App.AppGen
{
    /// <summary>
    /// Parametre/metot adlarından okunaklı Türkçe etiket üretir: "kullaniciAdi" → "Kullanıcı adı", "ParaTransferi" → "Para transferi",
    /// "Register" → "Kayıt ol". Bilinmeyen sözcükler olduğu gibi (ayrıştırılarak) kalır.
    /// </summary>
    public static class TurkishLabels
    {
        private static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        // ASCII yazılmış yaygın Türkçe sözcükler ve İngilizce karşılıklar (küçük harf anahtar)
        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["kullanici"] = "kullanıcı", ["kullanicilar"] = "kullanıcılar", ["adi"] = "adı", ["soyadi"] = "soyadı", ["ad"] = "ad",
            ["sifre"] = "şifre", ["sifresi"] = "şifresi", ["parola"] = "parola", ["eposta"] = "e-posta", ["email"] = "e-posta", ["mail"] = "e-posta",
            ["musteri"] = "müşteri", ["urun"] = "ürün", ["urunler"] = "ürünler", ["siparis"] = "sipariş", ["odeme"] = "ödeme", ["tutar"] = "tutar",
            ["aciklama"] = "açıklama", ["gonderen"] = "gönderen", ["alici"] = "alıcı", ["iban"] = "IBAN", ["id"] = "kimlik",
            ["kimlik"] = "kimlik", ["no"] = "no", ["numarasi"] = "numarası", ["tarih"] = "tarih", ["tarihi"] = "tarihi", ["fiyat"] = "fiyat",
            ["fiyati"] = "fiyatı", ["adet"] = "adet", ["miktar"] = "miktar", ["bakiye"] = "bakiye", ["hesap"] = "hesap", ["kitap"] = "kitap",
            ["yazar"] = "yazar", ["odunc"] = "ödünç", ["iade"] = "iade", ["giris"] = "giriş", ["cikis"] = "çıkış", ["kayit"] = "kayıt",
            ["ekle"] = "ekle", ["sil"] = "sil", ["guncelle"] = "güncelle", ["listele"] = "listele", ["getir"] = "getir", ["bul"] = "bul",
            ["dogrula"] = "doğrula", ["degistir"] = "değiştir", ["olustur"] = "oluştur", ["yeni"] = "yeni", ["eski"] = "eski",
            ["telefon"] = "telefon", ["adres"] = "adres", ["sehir"] = "şehir", ["ogrenci"] = "öğrenci", ["ders"] = "ders", ["not"] = "not",
            ["hash"] = "hash", ["salt"] = "salt", ["tuz"] = "tuz", ["durum"] = "durum", ["aktif"] = "aktif", ["sayi"] = "sayı",
            ["username"] = "kullanıcı adı", ["user"] = "kullanıcı", ["password"] = "parola", ["name"] = "ad", ["amount"] = "tutar",
            ["balance"] = "bakiye", ["account"] = "hesap", ["price"] = "fiyat", ["quantity"] = "adet", ["date"] = "tarih",
            ["description"] = "açıklama", ["customer"] = "müşteri", ["product"] = "ürün", ["order"] = "sipariş", ["from"] = "gönderen",
            ["to"] = "alıcı", ["phone"] = "telefon", ["address"] = "adres", ["count"] = "sayı", ["title"] = "başlık", ["author"] = "yazar",
            ["book"] = "kitap", ["first"] = "ilk", ["last"] = "son",
            ["uyelik"] = "üyelik", ["uye"] = "üye", ["servisi"] = "servisi", ["servis"] = "servis", ["yonetici"] = "yönetici", ["yonetim"] = "yönetim",
            ["ac"] = "aç", ["kapat"] = "kapat", ["islem"] = "işlem", ["islemi"] = "işlemi", ["gecmis"] = "geçmiş", ["ogrenciler"] = "öğrenciler",
            ["odemeler"] = "ödemeler", ["sepet"] = "sepet", ["sepete"] = "sepete", ["cek"] = "çek", ["yatir"] = "yatır", ["dogum"] = "doğum",
            ["gun"] = "gün", ["ucret"] = "ücret", ["sure"] = "süre", ["oda"] = "oda", ["rezervasyon"] = "rezervasyon", ["iptal"] = "iptal",
            ["kategori"] = "kategori", ["stok"] = "stok", ["guncel"] = "güncel", ["sifirla"] = "sıfırla", ["kontrol"] = "kontrol"
        };

        // Bilinen İngilizce/Türkçe eylem adları (metot başlıkları)
        private static readonly Dictionary<string, string> Verbs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Register"] = "Kayıt ol", ["Login"] = "Giriş yap", ["Logout"] = "Çıkış yap", ["SignIn"] = "Giriş yap", ["SignUp"] = "Kayıt ol",
            ["Add"] = "Ekle", ["Create"] = "Oluştur", ["Delete"] = "Sil", ["Remove"] = "Kaldır", ["Update"] = "Güncelle", ["List"] = "Listele",
            ["GetAll"] = "Tümünü getir", ["Get"] = "Getir", ["Find"] = "Bul", ["Search"] = "Ara", ["Transfer"] = "Transfer et",
            ["Deposit"] = "Para yatır", ["Withdraw"] = "Para çek", ["ChangePassword"] = "Parola değiştir", ["Verify"] = "Doğrula",
            ["KayitOl"] = "Kayıt ol", ["GirisYap"] = "Giriş yap", ["ParaTransferi"] = "Para transferi", ["ParaYatir"] = "Para yatır",
            ["ParaCek"] = "Para çek"
        };

        public static string ForParameter(string name)
        {
            return Humanize(name);
        }

        public static string ForMethod(string name)
        {
            if (Verbs.TryGetValue(name, out string? verb)) return verb;
            return Humanize(name);
        }

        public static string ForType(string name)
        {
            return Humanize(name);
        }

        /// <summary>camelCase / PascalCase / alt çizgi ayrımı + sözlük; ilk harf büyük (Türkçe kültür).</summary>
        public static string Humanize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            List<string> parts = Split(name.TrimStart('_', '@'));
            if (parts.Count == 0) return name;
            var words = parts.Select(p =>
            {
                string lower = p.ToLower(Tr);
                string ascii = Fold(lower);
                return Words.TryGetValue(ascii, out string? mapped) ? mapped : lower;
            }).ToList();
            string joined = string.Join(" ", words);
            return joined.Substring(0, 1).ToUpper(Tr) + joined.Substring(1);
        }

        /// <summary>Parola/şifre benzeri bir ad mı? (maskeli giriş için)</summary>
        public static bool IsSecret(string name)
        {
            string f = Fold(name.ToLower(Tr));
            if (new[] { "parola", "sifre", "password", "passwd" }.Any(k => f.Contains(k))) return true;
            // Kısa anahtarlar yalnızca tam sözcük olarak (ör. "pin" evet, "shipping" hayır)
            return Split(name.TrimStart('_', '@')).Select(p => Fold(p)).Any(w => w == "pass" || w == "pwd" || w == "pin" || w == "secret" || w == "gizli");
        }

        internal static string Fold(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                switch (c)
                {
                    case 'ş': case 'Ş': sb.Append('s'); break;
                    case 'ı': case 'İ': sb.Append('i'); break;
                    case 'ğ': case 'Ğ': sb.Append('g'); break;
                    case 'ü': case 'Ü': sb.Append('u'); break;
                    case 'ö': case 'Ö': sb.Append('o'); break;
                    case 'ç': case 'Ç': sb.Append('c'); break;
                    default: sb.Append(char.ToLowerInvariant(c)); break;
                }
            }

            return sb.ToString();
        }

        private static List<string> Split(string name)
        {
            var parts = new List<string>();
            var cur = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_' || c == ' ' || c == '-')
                {
                    Flush(parts, cur);
                    continue;
                }

                bool boundary = cur.Length > 0 && char.IsUpper(c) &&
                                (char.IsLower(cur[cur.Length - 1]) || char.IsDigit(cur[cur.Length - 1]) ||
                                 (i + 1 < name.Length && char.IsLower(name[i + 1])));
                if (boundary) Flush(parts, cur);
                cur.Append(c);
            }

            Flush(parts, cur);
            return parts;
        }

        private static void Flush(List<string> parts, StringBuilder cur)
        {
            if (cur.Length > 0) parts.Add(cur.ToString());
            cur.Clear();
        }
    }
}
