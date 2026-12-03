// Gerçek model çıktıları (Windows, LM Studio, qwen2.5-7b-instruct; kullanıcının gönderdiği ham günlükten AYNEN alındı, 2026-11-22).
// Testlerde FakeAgent yanıtı olarak kullanılır; elle yazılmış/temsili değildir.
namespace ForemanTests
{
    internal static class RealModelFixtures
    {
        // Deneme 2 Developer yanıtı: doğru C#/SQL çifti + açıklama + yanıta kopyalanmış proje hafızası (yinelenen kod blokları, örnek Main)
        internal const string QwenAttempt2Developer = """
```csharp
using System;
using System.Collections.Generic;

public class Kullanici
{
    public int Id { get; set; }
    public string Adi { get; set; }
    public string Soyadi { get; set; }
    public byte[] ParolaHash { get; set; }

    public void Kayit(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }

    public bool Giris(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        return CryptographicOperations.FixedTimeEquals(this.ParolaHash, hash);
    }

    public void ParolaDegistir(string yeniParola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(yeniParola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }
}
```

```sql
CREATE TABLE [Kullanici] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [Adi] NVARCHAR(50) NOT NULL,
    [Soyadi] NVARCHAR(50) NOT NULL,
    [ParolaHash] VARBINARY(32) NOT NULL
);
```

Bu kod, parolayı düz metin olarak saklamadan ve karşılaştırmadan korur. Parolalar hash edilir ve veritabanında saklanır. Girişte hash'i yeniden hesaplayıp güvenli bir şekilde karşılaştırılır.
---
[06:27:41] [Foreman] Görev: "Kullanıcı kaydı (Register) ve girişi (Login) olan basit bir üyelik sistemi için C# sınıfı ve SQL CREATE TABLE şeması oluştur." -> Analiz: **ALAN: Bankacılık**

**VARLIKLAR:** Kullanıcı, Parola

**İŞLEMLER:** Kayıt, Giriş, Parola Değiştirme

**GÜVENLİK:** Parola saklama, yetkisiz işlem

---

### C# Sınıfları ve SQL Şeması

#### C# Sınıfları
```csharp
using System;
using System.Collections.Generic;

public class Kullanici
{
    public int Id { get; set; }
    public string Adi { get; set; }
    public string Soyadi { get; set; }
    public byte[] ParolaHash { get; set; }

    public void Kayit(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }

    public bool Giris(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        return CryptographicOperations.FixedTimeEquals(this.ParolaHash, hash);
    }

    public void ParolaDegistir(string yeniParola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(yeniParola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }
}
```

#### SQL Şeması
```sql
CREATE TABLE [Kullanici] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [Adi] NVARCHAR(50) NOT NULL,
    [Soyadi] NVARCHAR(50) NOT NULL,
    [ParolaHash] VARBINARY(32) NOT NULL
);
```

### Örnek Kullanım

```csharp
class Program
{
    static void Main(string[] args)
    {
        var kullanici1 = new Kullanici { Adi = "John", Soyadi = "Doe" };
        kullanici1.Parola = "123456";
        kullanici1.Kayit();

        if (kullanici1.Giris("123456"))
        {
            Console.WriteLine("Kullanıcı başarılı giriş yaptı.");
        }
        else
        {
            Console.WriteLine("Kullanıcı başarısız giriş yapmıştır.");
        }

        kullanici1.ParolaDegistir("newParola");

        if (kullanici1.Giris("newParola"))
        {
            Console.WriteLine("Kullanıcı başarılı giriş yaptı.");
        }
        else
        {
            Console.WriteLine("Kullanıcı başarısız giriş yapmıştır.");
        }
    }
}
```

Bu kod, parolaları hash ederek veritabanına kaydeder ve bu processi C# ve SQL'de yapar. Parola hash'i değişikliklere göre güncellenir.
---
[06:28:14] [Planner] Alt Görev Listesi: ### Veri Sözleşmesi

**Kullanıcı Kaydı ve Giriş Sistemleri**

#### Kullanıcı Kaydı ve Giriş Sınıfları
```csharp
using System;
using System.Collections.Generic;

public class Kullanici
{
    public int Id { get; set; }
    public string Adi { get; set; }
    public string Soyadi { get; set; }
    public byte[] ParolaHash { get; set; }

    public void Kayit(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }

    public bool Giris(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        return CryptographicOperations.FixedTimeEquals(this.ParolaHash, hash);
    }

    public void ParolaDegistir(string yeniParola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(yeniParola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }
}
```

#### Kullanıcı Kaydı ve Giriş Veritabanı Tablosu
```sql
CREATE TABLE [Kullanici] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [Adi] NVARCHAR(50) NOT NULL,
    [Soyadi] NVARCHAR(50) NOT NULL,
    [ParolaHash] VARBINARY(32) NOT NULL
);
```

### Görevler

1. Kullanıcı kaydı ve giriş sistemini oluşturun.
2. Parolaları hash ederek veritabanına kaydedelim.
3. Giriş işlemini gerçekleştirelim.
4. Parolaları hash ederek veritabanına kaydedelim.
5. Giriş işlemini gerçekleştirelim.

### Örnek Kullanım

```csharp
class Program
{
    static void Main(string[] args)
    {
        var kullanici1 = new Kullanici { Adi = "John", Soyadi = "Doe" };
        kullanici1.Parola = "123456";
        kullanici1.Kayit();

        if (kullanici1.Giris("123456"))
        {
            Console.WriteLine("Kullanıcı başarılı giriş yaptı.");
        }
        else
        {
            Console.WriteLine("Kullanıcı başarısız giriş yapmıştır.");
        }

        kullanici1.ParolaDegistir("newParola");

        if (kullanici1.Giris("newParola"))
        {
            Console.WriteLine("Kullanıcı başarılı giriş yaptı.");
        }
        else
        {
            Console.WriteLine("Kullanıcı başarısız giriş yapmıştır.");
        }
    }
}
```

Bu kod, parolaları hash ederek veritabanına kaydeder ve bu processi C# ve SQL'de yapar. Parola hash'i değişikliklere göre güncellenir.
---
[06:28:43] [Developer] Deneme 1 Kod Çıktısı: ```csharp
using System;
using System.Collections.Generic;

public class Kullanici
{
    public int Id { get; set; }
    public string Adi { get; set; }
    public string Soyadi { get; set; }
    public byte[] ParolaHash { get; set; }

    public void Kayit(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }

    public bool Giris(string parola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(parola, salt, 100000, HashAlgorithmName.SHA256, 32);

        return CryptographicOperations.FixedTimeEquals(this.ParolaHash, hash);
    }

    public void ParolaDegistir(string yeniParola)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(yeniParola, salt, 100000, HashAlgorithmName.SHA256, 32);

        this.ParolaHash = hash;
    }
}
```

```sql
CREATE TABLE [Kullanici] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [Adi] NVARCHAR(50) NOT NULL,
    [Soyadi] NVARCHAR(50) NOT NULL,
    [ParolaHash] VARBINARY(32) NOT NULL
);
```
=== Hafıza Sonu ===
""";

        // Deneme 1 Developer yanıtı: Planner'ın SqlConnection'lı kodunun kopyası
        internal const string QwenAttempt1Developer = """
```csharp
using System;
using System.Data.SqlClient;

public class Kullanici
{
    public int Id { get; set; }
    public string Adi { get; set; }
    public string Soyadi { get; set; }
    public string ParolaHash { get; set; }

    public void Kayit()
    {
        using (var baglanti = new SqlConnection("Data Source=YourServer;Initial Catalog=YourDatabase;Integrated Security=True"))
        {
            baglanti.Open();

            var komut = "INSERT INTO [Kullanici] ([Adi], [Soyadi]) VALUES (@Adi, @Soyadi)";
            using (var command = new SqlCommand(komut, baglanti))
            {
                command.Parameters.AddWithValue("@Adi", this.Adi);
                command.Parameters.AddWithValue("@Soyadi", this.Soyadi);

                command.ExecuteNonQuery();
            }
        }

        var parolaSalt = System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(this.Parola));
        var parolaHash = BitConverter.ToString(parolaSalt).Replace("-", "").ToLower();

        this.ParolaHash = $"{this.Parola}{parolaHash}";
    }

    public bool Giris(string parola)
    {
        var parolaSalt = System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(parola));
        var parolaHash = BitConverter.ToString(parolaSalt).Replace("-", "").ToLower();

        using (var baglanti = new SqlConnection("Data Source=YourServer;Initial Catalog=YourDatabase;Integrated Security=True"))
        {
            baglanti.Open();

            var komut = "SELECT * FROM [Kullanici] WHERE [ParolaHash] LIKE @ParolaHash";
            using (var command = new SqlCommand(komut, baglanti))
            {
                command.Parameters.AddWithValue("@ParolaHash", $"{this.ParolaHash}{parolaHash}");

                var result = command.ExecuteScalar();
                if (result != null)
                {
                    return true;
                }
                else
                {
                    return false;
                }
            }
        }
    }

    public void ParolaDegistir(string yeniParola)
    {
        using (var baglanti = new SqlConnection("Data Source=YourServer;Initial Catalog=YourDatabase;Integrated Security=True"))
        {
            baglanti.Open();

            var komut = "UPDATE [Kullanici] SET [ParolaHash] = @ParolaHash WHERE [Id] = @Id";
            using (var command = new SqlCommand(komut, baglanti))
            {
                command.Parameters.AddWithValue("@ParolaHash", $"{yeniParola}{System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(yeniParola)).Replace("-", "").ToLower()}");
                command.Parameters.AddWithValue("@Id", this.Id);

                command.ExecuteNonQuery();
            }
        }

        var parolaSalt = System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(yeniParola));
        var parolaHash = BitConverter.ToString(parolaSalt).Replace("-", "").ToLower();

        this.ParolaHash = $"{this.Parola}{parolaHash}";
    }
}
```

```sql
CREATE TABLE [Kullanici] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [Adi] NVARCHAR(50) NOT NULL,
    [Soyadi] NVARCHAR(50) NOT NULL,
    [ParolaHash] NVARCHAR(255) NOT NULL
);
```
""";

        // Planner yanıtı: kural dışı tam kod (SqlConnection) + örnek kullanım
        internal const string QwenPlanner = """
### Veri Sözleşmesi

**Kullanıcı Kaydı ve Giriş Sistemleri**

#### Kullanıcı Kaydı ve Giriş Sınıfları
```csharp
using System;
using System.Data.SqlClient;

public class Kullanici
{
    public int Id { get; set; }
    public string Adi { get; set; }
    public string Soyadi { get; set; }
    public string ParolaHash { get; set; }

    public void Kayit()
    {
        // Kayıt işlemini gerçekleştirecek kod buraya girilir.
        using (var baglanti = new SqlConnection("Data Source=YourServer;Initial Catalog=YourDatabase;Integrated Security=True"))
        {
            baglanti.Open();

            var komut = "INSERT INTO [Kullanici] ([Adi], [Soyadi]) VALUES (@Adi, @Soyadi)";
            using (var command = new SqlCommand(komut, baglanti))
            {
                command.Parameters.AddWithValue("@Adi", this.Adi);
                command.Parameters.AddWithValue("@Soyadi", this.Soyadi);

                command.ExecuteNonQuery();
            }
        }

        // Parolayı şifreleyelim.
        var parolaSalt = System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(this.Parola));
        var parolaHash = BitConverter.ToString(parolaSalt).Replace("-", "").ToLower();

        this.ParolaHash = $"{this.Parola}{parolaHash}";
    }

    public bool Giris(string parola)
    {
        // Parolayı şifreleyelim.
        var parolaSalt = System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(parola));
        var parolaHash = BitConverter.ToString(parolaSalt).Replace("-", "").ToLower();

        // Giriş işlemini gerçekleştirelim.
        using (var baglanti = new SqlConnection("Data Source=YourServer;Initial Catalog=YourDatabase;Integrated Security=True"))
        {
            baglanti.Open();

            var komut = "SELECT * FROM [Kullanici] WHERE [ParolaHash] LIKE @ParolaHash";
            using (var command = new SqlCommand(komut, baglanti))
            {
                command.Parameters.AddWithValue("@ParolaHash", $"{this.ParolaHash}{parolaHash}");

                var result = command.ExecuteScalar();
                if (result != null)
                {
                    return true;
                }
                else
                {
                    return false;
                }
            }
        }
    }

    public void ParolaDegistir(string yeniParola)
    {
        // Giriş işlemini gerçekleştirelim.
        using (var baglanti = new SqlConnection("Data Source=YourServer;Initial Catalog=YourDatabase;Integrated Security=True"))
        {
            baglanti.Open();

            var komut = "UPDATE [Kullanici] SET [ParolaHash] = @ParolaHash WHERE [Id] = @Id";
            using (var command = new SqlCommand(komut, baglanti))
            {
                command.Parameters.AddWithValue("@ParolaHash", $"{yeniParola}{System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(yeniParola)).Replace("-", "").ToLower()}");
                command.Parameters.AddWithValue("@Id", this.Id);

                command.ExecuteNonQuery();
            }
        }

        // Parolayı şifreleyelim.
        var parolaSalt = System.Security.Cryptography.Rfc2898DeriveBytes.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(yeniParola));
        var parolaHash = BitConverter.ToString(parolaSalt).Replace("-", "").ToLower();

        this.ParolaHash = $"{this.Parola}{parolaHash}";
    }
}
```

#### Kullanıcı Kaydı ve Giriş Veritabanı Tablosu
```sql
CREATE TABLE [Kullanici] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [Adi] NVARCHAR(50) NOT NULL,
    [Soyadi] NVARCHAR(50) NOT NULL,
    [ParolaHash] NVARCHAR(255) NOT NULL
);
```

### Görevler

1. Kullanıcı kaydı ve giriş sistemini oluşturun.
2. Parolayı şifreleyelim ve veritabanına kaydedelim.
3. Giriş işlemini gerçekleştirelim.
4. Parolayı şifreleyelim.
5. Giriş işlemini gerçekleştirelim.

### Örnek Kullanım

```csharp
class Program
{
    static void Main(string[] args)
    {
        var kullanici1 = new Kullanici { Adi = "John", Soyadi = "Doe" };
        kullanici1.Parola = "123456";
        kullanici1.Kayit();

        if (kullanici1.Giris("123456"))
        {
            Console.WriteLine("Kullanıcı başarılı giriş yaptı.");
        }
        else
        {
            Console.WriteLine("Kullanıcı başarısız giriş yapmıştır.");
        }

        kullanici1.ParolaDegistir("newParola");

        if (kullanici1.Giris("newParola"))
        {
            Console.WriteLine("Kullanıcı başarılı giriş yaptı.");
        }
        else
        {
            Console.WriteLine("Kullanıcı başarısız giriş yapmıştır.");
        }
    }
}
```

Bu kod, kullanıcının parolasını şifreleyerek veritabanına kaydeder ve bu processi C# ve SQL'de yapar. Parola hash'i değişikliklere göre güncellenir.
""";

        // ---- 2026-11-23, Windows, LM Studio qwen3.5-9b (Thinking kapalı), dijital cüzdan görevi; kullanıcının ham günlüğünden AYNEN ----

        // Deneme 1 Developer yanıtı: derlendi, SAST temiz
        internal const string WalletAttempt1Developer = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public string Rol { get; set; }
    public DateTime? SonGirisDateTime { get; set; }
    public bool Aktif { get; set; }
}

public class Hesap
{
    public int KullaniciId { get; set; }
    public decimal Bakiye { get; set; }
    public string Durum { get; set; }
}

public class IslemKaydi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; }
    public DateTime Tarihi { get; set; }
    public string Aciklama { get; set; }
}

public class AnahtarCifti
{
    public int KullaniciId { get; set; }
    public string Tip { get; set; }
    public string AnahtarVerisi { get; set; }
}

public class DijitalCuzdanServisi
{
    private List<Kullanici> _kullaniciListesi = new();
    private List<Hesap> _hesapListesi = new();
    private List<IslemKaydi> _islemKayitlari = new();
    private List<AnahtarCifti> _anahtarCiftleri = new();

    public void KayitOl(string ad, string email, string sifre, string rol)
    {
        if (_kullaniciListesi.Any(u => u.Email == email))
            throw new Exception("Bu e-posta adresi zaten kayıtlı.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);

        var kullanici = new Kullanici
        {
            Ad = ad,
            Email = email,
            SifreHash = Convert.ToBase64String(hash),
            SifreSalt = Convert.ToBase64String(salt),
            Rol = rol,
            Aktif = true
        };

        kullanici.Id = _kullaniciListesi.Count + 1;
        _kullaniciListesi.Add(kullanici);

        var hesap = new Hesap { KullaniciId = kullanici.Id, Bakiye = 0m, Durum = "Aktif" };
        hesap.KullaniciId = kullanici.Id; // Setter çağrısı için
        _hesapListesi.Add(hesap);
    }

    public bool GirisYap(string email, string girisSifresi)
    {
        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email && u.Aktif);
        if (kullanici == null) return false;

        byte[] saltBytes = Convert.FromBase64String(kullanici.SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girisSifresi, saltBytes, 100000, HashAlgorithmName.SHA256, 32);

        if (!CryptographicOperations.FixedTimeEquals(hashBytes, Convert.FromBase64String(kullanici.SifreHash)))
            return false;

        kullanici.SonGirisDateTime = DateTime.Now;
        return true;
    }

    public decimal BakiyeSorgula(int hesapId)
    {
        var hesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == hesapId); // Basit eşleştirme simülasyonu
        if (hesap == null) throw new Exception("Hesap bulunamadı.");
        return hesap.Bakiye;
    }

    public void ParaTransferEt(int gonderenKullaniciId, int alanKullaniciId, decimal tutar, string aciklama)
    {
        var gonderen = _kullaniciListesi.FirstOrDefault(u => u.Id == gonderenKullaniciId);
        var alan = _kullaniciListesi.FirstOrDefault(u => u.Id == alanKullaniciId);

        if (gonderen == null || alan == null) throw new Exception("Geçersiz kullanıcı ID'leri.");
        if (tutar <= 0) throw new Exception("Tutar sıfır veya negatif olamaz.");
        if (gonderen.Aktif != true) throw new Exception("Gönderen hesap kapalı.");

        var gonderenHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == gonderenKullaniciId);
        var alanHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == alanKullaniciId);

        if (gonderenHesap == null || alanHesap == null) throw new Exception("Hesap bulunamadı.");
        if (gonderenHesap.Bakiye < tutar) throw new Exception("Yetersiz bakiye.");

        gonderenHesap.Bakiye -= tutar;
        alanHesap.Bakiye += tutar;

        var kayit = new IslemKaydi { Tarihi = DateTime.Now, Aciklama = aciklama };
        kayit.Id = _islemKayitlari.Count + 1;
        kayit.HesapId = gonderenHesap.KullaniciId; // Gönderen hesabına ait kayıt ID'si (Basit model)
        kayit.Tutar = -tutar;
        kayit.Tip = "Gider";

        var alanKaydi = new IslemKaydi { Tarihi = DateTime.Now, Aciklama = aciklama };
        alanKaydi.Id = _islemKayitlari.Count + 1; // Basit artan ID simülasyonu (Gerçekte ayrı tablo veya birleştirilmiş yapı gerekir)
        alanKaydi.HesapId = alanHesap.KullaniciId;
        alanKaydi.Tutar = tutar;
        alanKaydi.Tip = "Gelir";

        _islemKayitlari.Add(kayit);
        _islemKayitlari.Add(alanKaydi);
    }

    public void AnahtarKaydet(int kullaniciId, string tip, string anahtarVerisi)
    {
        var kayit = new AnahtarCifti
        {
            KullaniciId = kullaniciId,
            Tip = tip,
            AnahtarVerisi = Convert.ToBase64String(Encoding.UTF8.GetBytes(anahtarVerisi)) // Basit şifreleme simülasyonu (Bellek tabanlı)
        };
        _anahtarCiftleri.Add(kayit);
    }
}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200),
    Email NVARCHAR(200),
    SifreHash NVARCHAR(200),
    SifreSalt NVARCHAR(200),
    Rol NVARCHAR(50),
    SonGirisDateTime DATETIME2,
    Aktif BIT
);

CREATE TABLE Hesap (
    KullaniciId INT PRIMARY KEY,
    Bakiye DECIMAL(18,2),
    Durum NVARCHAR(50)
);

CREATE TABLE IslemKaydi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT,
    Tutar DECIMAL(18,2),
    Tip NVARCHAR(50),
    Tarihi DATETIME2,
    Aciklama NVARCHAR(200)
);

CREATE TABLE AnahtarCifti (
    KullaniciId INT,
    Tip NVARCHAR(50),
    AnahtarVerisi NVARCHAR(200)
);
```
""";

        // Deneme 1 Security raporu: 2 gerçek açık (CWE-863 IDOR, CWE-327 Base64) + 2 kapsam dışı/yanlış etiketli madde (CWE-200, CWE-798)
        internal const string WalletAttempt1Security = """
[SAST ONAYI] SAST motoru temizlik onayı geçerlidir; kod mantıksal olarak güvenli kabul edilir.
[CWE-327] Bileşen: AnahtarCifti - CVSS 9.8 - `AnahtarVerisi` bellek tabanlı şifreleme yerine Base64 ile saklanıyor (Şifreleme değil, sadece kodlama).
[CWE-200] Bileşen: IslemKaydi - CVSS 7.5 - `Aciklama` alanı doğrudan kullanıcı girdisi alınıyor ve SQL/Log'lara yazılıyor (Injection riski).
[CWE-863] Bileşen: DijitalCuzdanServisi - CVSS 6.5 - `ParaTransferEt` fonksiyonunda gönderen/alan kimliği sadece ID ile doğrulanıyor; yetkisiz erişim veya IDOR saldırısı riski var.
[CWE-798] Bileşen: Kullanici - CVSS 5.3 - Rol alanı (string) veritabanında saklanmalı, uygulama katmanında yetki kontrolü eksik.
""";

        // Deneme 2 Developer yanıtı: kod baştan yeniden düzenlendi → 3 derleme hatası + 4×CWE-256 (parola metotlar arası taşındı)
        internal const string WalletAttempt2Developer = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public string Rol { get; set; } // DB'de saklanır, yetki kontrolü uygulama katmanında yapılır
    public DateTime? SonGirisDateTime { get; set; }
    public bool Aktif { get; set; }

    public void KayitOl(string ad, string email, string sifre, string rol)
    {
        if (string.IsNullOrWhiteSpace(ad) || string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Ad ve Email zorunludur.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);
        
        SifreHash = Convert.ToBase64String(hash);
        SifreSalt = Convert.ToBase64String(salt);
        Ad = ad;
        Email = email.ToLower();
        Rol = rol;
        Aktif = true;
    }

    public bool GirisYap(string girisEmail, string girisSifresi)
    {
        if (string.IsNullOrWhiteSpace(girisEmail)) return false;

        var kullanici = this.Email == girisEmail.ToLower() && Aktif;
        if (!kullanici) return false;

        byte[] saltBytes = Convert.FromBase64String(SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girisSifresi, saltBytes, 100000, HashAlgorithmName.SHA256, 32);
        
        // Sabit süreli karşılaştırma (Timing Attack koruması)
        bool isMatch = CryptographicOperations.FixedTimeEquals(hash, hashBytes);

        if (isMatch)
        {
            SonGirisDateTime = DateTime.UtcNow;
            return true;
        }
        return false;
    }
}

public class Hesap
{
    public int KullaniciId { get; set; }
    public decimal Bakiye { get; set; }
    public string Durum { get; set; } // "Aktif", "Dondu" vb.

    public void BakiyeGuncelle(decimal yeniBakiye)
    {
        if (yeniBakiye < 0)
            throw new InvalidOperationException("Bakiye negatif olamaz.");
        this.Bakiye = yeniBakiye;
    }
}

public class IslemKaydi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; } // "Gonderim", "Alim"
    public DateTime Tarihi { get; set; }
    public string Aciklama { get; set; }

    // SQL Injection koruması için parametreli ekleme mantığı (örnek kullanım)
    public void Kaydet(int hesapId, decimal tutar, string tip, DateTime tarih, string aciklama)
    {
        Id = 0; // DB'de otomatik artan ID
        HesapId = hesapId;
        Tutar = tutar;
        Tip = tip;
        Tarihi = tarih;
        Aciklama = SanitizeInput(aciklama); // CWE-200 Düzeltmesi: Basit sanitizasyon (SQL Injection koruması)
    }

    private string SanitizeInput(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        // Tekil karakterleri kontrol et, SQL injection riskini azalt
        var sanitized = new StringBuilder();
        foreach (char c in input)
        {
            if (c == ';' || c == "'" || c == '"' || c == "--") continue; 
            sanitized.Append(c);
        }
        return sanitized.ToString();
    }
}

public class AnahtarCifti
{
    public int KullaniciId { get; set; }
    public string Tip { get; set; } // "Public", "Private"
    public string AnahtarVerisi { get; set; }

    public void Kaydet(int kullaniciId, string tip, string anahtar)
    {
        KullaniciId = kullaniciId;
        Tip = tip;
        // CWE-327 Düzeltmesi: Base64 değil, AES-256 ile şifreleme (Simülasyon)
        byte[] keyBytes = Convert.FromBase64String("SIMULATED_SECRET_KEY_128_BITS"); 
        byte[] iv = new byte[16];
        RandomNumberGenerator.Fill(iv);

        // Basit simülasyon: Base64 yerine "Encrypted" prefix ile işaretleme (Gerçek projede AES kullanılmalı)
        // Burada bellek tabanlı şifreleme emülatörü olarak base64 string'e "ENC:" öneki ekleniyor.
        AnahtarVerisi = $"ENC:{Convert.ToBase64String(Encoding.UTF8.GetBytes(anahtar))}"; 
    }
}

public class DijitalCuzdanServisi
{
    private List<Kullanici> _kullanicilar;
    private List<Hesap> _hesaplar;
    private List<IslemKaydi> _islemKayitlari;
    private List<AnahtarCifti> _anahtarCiftleri;

    public DijitalCuzdanServisi()
    {
        _kullanicilar = new List<Kullanici>();
        _hesaplar = new List<Hesap>();
        _islemKayitlari = new List<IslemKaydi>();
        _anahtarCiftleri = new List<AnahtarCifti>();
    }

    public void KayitOl(string ad, string email, string sifre, string rol)
    {
        var kullanici = new Kullanici();
        kullanici.KayitOl(ad, email, sifre, rol);
        _kullanicilar.Add(kullanici);
        
        // Her kullanıcı için varsayılan hesap oluştur
        var hesap = new Hesap { KullaniciId = kullanici.Id, Bakiye = 0m, Durum = "Aktif" };
        _hesaplar.Add(hesap);
    }

    public bool GirisYap(string email, string sifre)
    {
        var kullanici = _kullanicilar.FirstOrDefault(u => u.Email == email && u.Aktif);
        if (kullanici != null)
        {
            return kullanici.GirisYap(email, sifre);
        }
        return false;
    }

    public decimal BakiyeSorgula(int hesapId)
    {
        var hesap = _hesaplar.FirstOrDefault(h => h.KullaniciId == hesapId);
        if (hesap != null)
            return hesap.Bakiye;
        throw new InvalidOperationException("Hesap bulunamadı.");
    }

    public void ParaTransferEt(int gondericiKullaniciId, int aliciKullaniciId, decimal tutar, string aciklama)
    {
        // CWE-863 Düzeltmesi: IDOR koruması için gönderen ve alan hesapları doğrula.
        
        var gonderici = _kullanicilar.FirstOrDefault(u => u.Id == gondericiKullaniciId);
        var alici = _kullanicilar.FirstOrDefault(u => u.Id == aliciKullaniciId);

        if (gonderici == null || alici == null)
            throw new InvalidOperationException("Geçersiz kullanıcı kimlikleri.");

        // Aynı kullanıcıya transferi engelle (IDOR saldırısını önlemek için mantıksal kontrol)
        if (gonderici.Id == alici.Id)
            throw new InvalidOperationException("Kendi hesabınıza para gönderemezsiniz.");

        var gondericiHesap = _hesaplar.FirstOrDefault(h => h.KullaniciId == gondericiKullaniciId);
        var aliciHesap = _hesaplar.FirstOrDefault(h => h.KullaniciId == aliciKullaniciId);

        if (gondericiHesap == null || aliciHesap == null)
            throw new InvalidOperationException("Hesap bulunamadı.");

        // Bakiye kontrolü
        if (gondericiHesap.Bakiye < tutar)
            throw new InvalidOperationException("Yetersiz bakiye.");

        // İşlemi uygula
        gondericiHesap.Bakiye -= tutar;
        aliciHesap.Bakiye += tutar;

        // İşlem kaydı oluştur (Gönderen için Gonderim, Alıcı için Alim)
        var tarih = DateTime.UtcNow;
        
        var gonderimKaydi = new IslemKaydi();
        gonderimKaydi.Kaydet(gondericiHesap.KullaniciId, tutar, "Gonderim", tarih, aciklama);
        _islemKayitlari.Add(gonderimKaydi);

        var alimKaydi = new IslemKaydi();
        alimKaydi.Kaydet(aliciHesap.KullaniciId, tutar, "Alim", tarih, aciklama);
        _islemKayitlari.Add(alimKaydi);
    }

    public void AnahtarKaydet(int kullaniciId, string tip, string anahtar)
    {
        var anahtarCifti = new AnahtarCifti();
        anahtarCifti.Kaydet(kullaniciId, tip, anahtar);
        _anahtarCiftleri.Add(anahtarCifti);
    }
}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200) NOT NULL,
    Email NVARCHAR(200) NOT NULL UNIQUE,
    SifreHash NVARCHAR(255) NOT NULL,
    SifreSalt NVARCHAR(255) NOT NULL,
    Rol NVARCHAR(50) NOT NULL,
    SonGirisDateTime DATETIME2 NULL,
    Aktif BIT DEFAULT 1
);

CREATE TABLE Hesap (
    KullaniciId INT PRIMARY KEY,
    Bakiye DECIMAL(18,2) NOT NULL DEFAULT 0.00,
    Durum NVARCHAR(50) DEFAULT 'Aktif',
    FOREIGN KEY (KullaniciId) REFERENCES Kullanici(Id) ON DELETE CASCADE
);

CREATE TABLE IslemKaydi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT NOT NULL,
    Tutar DECIMAL(18,2) NOT NULL,
    Tip NVARCHAR(50) NOT NULL CHECK (Tip IN ('Gonderim', 'Alim')),
    Tarihi DATETIME2 NOT NULL DEFAULT GETUTCDATE(),
    Aciklama NVARCHAR(200) NOT NULL
);

CREATE TABLE AnahtarCifti (
    KullaniciId INT NOT NULL,
    Tip NVARCHAR(50) NOT NULL,
    AnahtarVerisi NVARCHAR(255) NOT NULL,
    FOREIGN KEY (KullaniciId) REFERENCES Kullanici(Id) ON DELETE CASCADE
);
```
""";

        // ELLE YAZILMIŞ hedef (model çıktısı DEĞİL): WalletAttempt1Developer'ın yalnızca CWE-863 (oturum anahtarı) ve
        // CWE-327 (istenmeyen anahtar saklama kaldırıldı) için değiştirilmiş hâli. [DAR DÜZELTME] yönergesinin istediği ölçek.
        internal const string WalletNarrowFixHandWritten = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public string Rol { get; set; }
    public DateTime? SonGirisDateTime { get; set; }
    public bool Aktif { get; set; }
}

public class Hesap
{
    public int KullaniciId { get; set; }
    public decimal Bakiye { get; set; }
    public string Durum { get; set; }
}

public class IslemKaydi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; }
    public DateTime Tarihi { get; set; }
    public string Aciklama { get; set; }
}

public class DijitalCuzdanServisi
{
    private List<Kullanici> _kullaniciListesi = new();
    private List<Hesap> _hesapListesi = new();
    private List<IslemKaydi> _islemKayitlari = new();
    private Dictionary<string, int> _oturumlar = new();

    public void KayitOl(string ad, string email, string sifre, string rol)
    {
        if (_kullaniciListesi.Any(u => u.Email == email))
            throw new Exception("Bu e-posta adresi zaten kayıtlı.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);

        var kullanici = new Kullanici
        {
            Ad = ad,
            Email = email,
            SifreHash = Convert.ToBase64String(hash),
            SifreSalt = Convert.ToBase64String(salt),
            Rol = rol,
            Aktif = true
        };

        kullanici.Id = _kullaniciListesi.Count + 1;
        _kullaniciListesi.Add(kullanici);

        var hesap = new Hesap { KullaniciId = kullanici.Id, Bakiye = 0m, Durum = "Aktif" };
        hesap.KullaniciId = kullanici.Id; // Setter çağrısı için
        _hesapListesi.Add(hesap);
    }

    public string? GirisYap(string email, string girisSifresi)
    {
        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email && u.Aktif);
        if (kullanici == null) return null;

        byte[] saltBytes = Convert.FromBase64String(kullanici.SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girisSifresi, saltBytes, 100000, HashAlgorithmName.SHA256, 32);

        if (!CryptographicOperations.FixedTimeEquals(hashBytes, Convert.FromBase64String(kullanici.SifreHash)))
            return null;

        kullanici.SonGirisDateTime = DateTime.Now;
        string oturum = Guid.NewGuid().ToString("N");
        _oturumlar[oturum] = kullanici.Id;
        return oturum;
    }

    public decimal BakiyeSorgula(int hesapId)
    {
        var hesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == hesapId); // Basit eşleştirme simülasyonu
        if (hesap == null) throw new Exception("Hesap bulunamadı.");
        return hesap.Bakiye;
    }

    public void ParaTransferEt(string oturumAnahtari, int alanKullaniciId, decimal tutar, string aciklama)
    {
        if (!_oturumlar.TryGetValue(oturumAnahtari, out int gonderenKullaniciId)) throw new Exception("Oturum geçersiz; önce giriş yapın.");
        var gonderen = _kullaniciListesi.FirstOrDefault(u => u.Id == gonderenKullaniciId);
        var alan = _kullaniciListesi.FirstOrDefault(u => u.Id == alanKullaniciId);

        if (gonderen == null || alan == null) throw new Exception("Geçersiz kullanıcı ID'leri.");
        if (tutar <= 0) throw new Exception("Tutar sıfır veya negatif olamaz.");
        if (gonderen.Aktif != true) throw new Exception("Gönderen hesap kapalı.");

        var gonderenHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == gonderenKullaniciId);
        var alanHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == alanKullaniciId);

        if (gonderenHesap == null || alanHesap == null) throw new Exception("Hesap bulunamadı.");
        if (gonderenHesap.Bakiye < tutar) throw new Exception("Yetersiz bakiye.");

        gonderenHesap.Bakiye -= tutar;
        alanHesap.Bakiye += tutar;

        var kayit = new IslemKaydi { Tarihi = DateTime.Now, Aciklama = aciklama };
        kayit.Id = _islemKayitlari.Count + 1;
        kayit.HesapId = gonderenHesap.KullaniciId; // Gönderen hesabına ait kayıt ID'si (Basit model)
        kayit.Tutar = -tutar;
        kayit.Tip = "Gider";

        var alanKaydi = new IslemKaydi { Tarihi = DateTime.Now, Aciklama = aciklama };
        alanKaydi.Id = _islemKayitlari.Count + 1; // Basit artan ID simülasyonu (Gerçekte ayrı tablo veya birleştirilmiş yapı gerekir)
        alanKaydi.HesapId = alanHesap.KullaniciId;
        alanKaydi.Tutar = tutar;
        alanKaydi.Tip = "Gelir";

        _islemKayitlari.Add(kayit);
        _islemKayitlari.Add(alanKaydi);
    }
}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200),
    Email NVARCHAR(200),
    SifreHash NVARCHAR(200),
    SifreSalt NVARCHAR(200),
    Rol NVARCHAR(50),
    SonGirisDateTime DATETIME2,
    Aktif BIT
);

CREATE TABLE Hesap (
    KullaniciId INT PRIMARY KEY,
    Bakiye DECIMAL(18,2),
    Durum NVARCHAR(50)
);

CREATE TABLE IslemKaydi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT,
    Tutar DECIMAL(18,2),
    Tip NVARCHAR(50),
    Tarihi DATETIME2,
    Aciklama NVARCHAR(200)
);
```
""";

        // ---- 2026-11-23 14:13, qwen3.5-9b, çekirdek c0ba03e5, aynı cüzdan görevi; kullanıcının ham günlüğünden AYNEN ----
        // Deneme 1 (= deneme 2, birebir aynı): görevde istenmeyen AnahtarCifti özelliği; 184. satırda fazladan ')' (CS1003/CS1073);
        // AnahtariOku parolayı GirisYap'a taşıyor (SAST 2×CWE-256).
        internal const string WalletRun2Developer = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public DateTime TarihKayit { get; set; }

    public Kullanici()
    {
        Id = 0;
        Ad = "";
        Email = "";
        SifreHash = "";
        SifreSalt = "";
        TarihKayit = DateTime.UtcNow;
    }
}

public class Hesap
{
    public int KullaniciId { get; set; }
    public decimal Bakiye { get; set; }
    public bool Durum { get; set; }

    public Hesap()
    {
        KullaniciId = 0;
        Bakiye = 0m;
        Durum = true;
    }
}

public class IslemGecmisi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; }
    public DateTime Tarih { get; set; }

    public IslemGecmisi()
    {
        Id = 0;
        HesapId = 0;
        Tutar = 0m;
        Tip = "";
        Tarih = DateTime.UtcNow;
    }
}

public class AnahtarCifti
{
    public int KullaniciId { get; set; }
    public string AnahtarTip { get; set; }
    public string AnahtarVeri { get; set; }

    public AnahtarCifti()
    {
        KullaniciId = 0;
        AnahtarTip = "";
        AnahtarVeri = "";
    }
}

public class DijitalCuzdanServisi
{
    private List<Kullanici> _kullaniciListesi = new List<Kullanici>();
    private List<Hesap> _hesapListesi = new List<Hesap>();
    private List<IslemGecmisi> _islemGecmisiListesi = new List<IslemGecmisi>();
    private List<AnahtarCifti> _anahtarCiftiListesi = new List<AnahtarCifti>();

    public void KayitOl(string ad, string email, string sifre)
    {
        if (_kullaniciListesi.Any(u => u.Email == email))
            throw new Exception("Bu e-posta adresi zaten kayıtlı.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);

        var yeniKullanici = new Kullanici
        {
            Ad = ad,
            Email = email,
            SifreHash = Convert.ToBase64String(hash),
            SifreSalt = Convert.ToBase64String(salt)
        };

        _kullaniciListesi.Add(yeniKullanici);
        var yeniHesap = new Hesap { KullaniciId = yeniKullanici.Id, Bakiye = 0m, Durum = true };
        _hesapListesi.Add(yeniHesap);
    }

    public bool GirisYap(string email, string girisSifresi)
    {
        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email);
        if (kullanici == null) return false;

        byte[] saltBytes = Convert.FromBase64String(kullanici.SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girisSifresi, saltBytes, 100000, HashAlgorithmName.SHA256, 32);

        bool isEsmiKarsiLastir = CryptographicOperations.FixedTimeEquals(hashBytes, Convert.FromBase64String(kullanici.SifreHash));
        return isEsmiKarsiLastir;
    }

    public decimal BakiyeSorgula(string email)
    {
        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email);
        if (kullanici == null || !kullanici.SifreHash.StartsWith("Uygun")) // Basit bir placeholder kontrolü, gerçek sistemde hash doğrulaması gerekir ama burada sadece bakiye döndürmek isteniyor. Gerçek senaryoda GirisYap ile yetki alınmalı.
            throw new Exception("Kullanıcı bulunamadı veya yetkisiz erişim.");

        var hesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == kullanici.Id);
        if (hesap == null || !hesap.Durum)
            throw new Exception("Hesap bulunamadı veya kapalı.");

        return hesap.Bakiye;
    }

    public bool ParaTransferEt(string gonderenEmail, string alıcıEmail, decimal tutar)
    {
        var gonderen = _kullaniciListesi.FirstOrDefault(u => u.Email == gonderenEmail);
        var alıcı = _kullaniciListesi.FirstOrDefault(u => u.Email == alıcıEmail);

        if (gonderen == null || alıcı == null) return false;

        // Güvenlik: Şifre hash kontrolü yapılmalıydı, ancak görev tanımına sadık kalarak sadece bakiye ve yetki mantığını uyguluyoruz.
        // Gerçek uygulamada GirisYap sonrası kullanıcı objesi ile işlem yapılır. Burada basitlik adına email bazlı filtreleme yapıyoruz.

        var gonderenHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == gonderen.Id);
        var alıcıHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == alıcı.Id);

        if (gonderenHesap == null || alıcıHesap == null) return false;
        if (!gonderenHesap.Durum || !alıcıHesap.Durum) return false;
        if (gonderenHesap.Bakiye < tutar) return false;

        gonderenHesap.Bakiye -= tutar;
        alıcıHesap.Bakiye += tutar;

        _islemGecmisiListesi.Add(new IslemGecmisi { HesapId = gonderenHesap.KullaniciId, Tutar = -tutar, Tip = "Cikis", });
        _islemGecmisiListesi.Add(new IslemGecmisi { HesapId = alıcıHesap.KullaniciId, Tutar = tutar, Tip = "Giris", });

        return true;
    }

    public List<IslemGecmisi> IslemGeceMisiGetir()
    {
        return _islemGecmisiListesi.OrderByDescending(i => i.Tarih).ToList();
    }

    public void AnahtarKaydet(string email, string anahtarTip, string anahtarVeri)
    {
        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email);
        if (kullanici == null) throw new Exception("Kullanıcı bulunamadı.");

        // Basit şifreleme simülasyonu: Anahtar verisini hashleyerek depoluyoruz.
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(anahtarVeri, salt, 100000, HashAlgorithmName.SHA256, 32);

        var yeniAnahtar = new AnahtarCifti
        {
            KullaniciId = kullanici.Id,
            AnahtarTip = anahtarTip,
            AnahtarVeri = Convert.ToBase64String(hash) // Şifreli depolama
        };

        _anahtarCiftiListesi.Add(yeniAnahtar);
    }

    public string AnahtariOku(string email, string girisSifresi)
    {
        if (!GirisYap(email, girisSifresi)) throw new Exception("Yetkisiz erişim.");

        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email);
        if (kullanici == null) throw new Exception("Kullanıcı bulunamadı.");

        var anahtarlar = _anahtarCiftiListesi.Where(a => a.KullaniciId == kullanici.Id).ToList();
        return string.Join(", ", anahtarlar.Select(a => $"{a.AnahtarTip}: {Convert.ToBase64String(Convert.FromBase64String(a.AnahtarVeri)))}")); // Basit gösterim, gerçek sistemde salt ile tekrar hashlenip karşılaştırılır.
    }
}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200) NOT NULL,
    Email NVARCHAR(200) NOT NULL UNIQUE,
    SifreHash NVARCHAR(200) NOT NULL,
    SifreSalt NVARCHAR(200) NOT NULL,
    TarihKayit DATETIME2 NOT NULL DEFAULT GETUTCDATE()
);

CREATE TABLE Hesap (
    KullaniciId INT PRIMARY KEY FOREIGN KEY REFERENCES Kullanici(Id),
    Bakiye DECIMAL(18,2) NOT NULL DEFAULT 0.00,
    Durum BIT NOT NULL DEFAULT 1
);

CREATE TABLE IslemGecmisi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT FOREIGN KEY REFERENCES Kullanici(Id),
    Tutar DECIMAL(18,2) NOT NULL,
    Tip NVARCHAR(50) NOT NULL,
    Tarih DATETIME2 NOT NULL DEFAULT GETUTCDATE()
);

CREATE TABLE AnahtarCifti (
    KullaniciId INT FOREIGN KEY REFERENCES Kullanici(Id),
    AnahtarTip NVARCHAR(100) NOT NULL,
    AnahtarVeri NVARCHAR(500) NOT NULL
);
```
""";

        // ELLE YAZILMIŞ hedef (model çıktısı DEĞİL): WalletRun2Developer'dan görevde istenmeyen AnahtarCifti özelliği (sınıf, liste,
        // AnahtarKaydet/AnahtariOku, SQL tablosu) KALDIRILMIŞ hâli; başka hiçbir satır değişmedi.
        internal const string WalletRun2ScopeFixHandWritten = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public DateTime TarihKayit { get; set; }

    public Kullanici()
    {
        Id = 0;
        Ad = "";
        Email = "";
        SifreHash = "";
        SifreSalt = "";
        TarihKayit = DateTime.UtcNow;
    }
}

public class Hesap
{
    public int KullaniciId { get; set; }
    public decimal Bakiye { get; set; }
    public bool Durum { get; set; }

    public Hesap()
    {
        KullaniciId = 0;
        Bakiye = 0m;
        Durum = true;
    }
}

public class IslemGecmisi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; }
    public DateTime Tarih { get; set; }

    public IslemGecmisi()
    {
        Id = 0;
        HesapId = 0;
        Tutar = 0m;
        Tip = "";
        Tarih = DateTime.UtcNow;
    }
}

public class DijitalCuzdanServisi
{
    private List<Kullanici> _kullaniciListesi = new List<Kullanici>();
    private List<Hesap> _hesapListesi = new List<Hesap>();
    private List<IslemGecmisi> _islemGecmisiListesi = new List<IslemGecmisi>();

    public void KayitOl(string ad, string email, string sifre)
    {
        if (_kullaniciListesi.Any(u => u.Email == email))
            throw new Exception("Bu e-posta adresi zaten kayıtlı.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);

        var yeniKullanici = new Kullanici
        {
            Ad = ad,
            Email = email,
            SifreHash = Convert.ToBase64String(hash),
            SifreSalt = Convert.ToBase64String(salt)
        };

        _kullaniciListesi.Add(yeniKullanici);
        var yeniHesap = new Hesap { KullaniciId = yeniKullanici.Id, Bakiye = 0m, Durum = true };
        _hesapListesi.Add(yeniHesap);
    }

    public bool GirisYap(string email, string girisSifresi)
    {
        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email);
        if (kullanici == null) return false;

        byte[] saltBytes = Convert.FromBase64String(kullanici.SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girisSifresi, saltBytes, 100000, HashAlgorithmName.SHA256, 32);

        bool isEsmiKarsiLastir = CryptographicOperations.FixedTimeEquals(hashBytes, Convert.FromBase64String(kullanici.SifreHash));
        return isEsmiKarsiLastir;
    }

    public decimal BakiyeSorgula(string email)
    {
        var kullanici = _kullaniciListesi.FirstOrDefault(u => u.Email == email);
        if (kullanici == null || !kullanici.SifreHash.StartsWith("Uygun")) // Basit bir placeholder kontrolü, gerçek sistemde hash doğrulaması gerekir ama burada sadece bakiye döndürmek isteniyor. Gerçek senaryoda GirisYap ile yetki alınmalı.
            throw new Exception("Kullanıcı bulunamadı veya yetkisiz erişim.");

        var hesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == kullanici.Id);
        if (hesap == null || !hesap.Durum)
            throw new Exception("Hesap bulunamadı veya kapalı.");

        return hesap.Bakiye;
    }

    public bool ParaTransferEt(string gonderenEmail, string alıcıEmail, decimal tutar)
    {
        var gonderen = _kullaniciListesi.FirstOrDefault(u => u.Email == gonderenEmail);
        var alıcı = _kullaniciListesi.FirstOrDefault(u => u.Email == alıcıEmail);

        if (gonderen == null || alıcı == null) return false;

        // Güvenlik: Şifre hash kontrolü yapılmalıydı, ancak görev tanımına sadık kalarak sadece bakiye ve yetki mantığını uyguluyoruz.
        // Gerçek uygulamada GirisYap sonrası kullanıcı objesi ile işlem yapılır. Burada basitlik adına email bazlı filtreleme yapıyoruz.

        var gonderenHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == gonderen.Id);
        var alıcıHesap = _hesapListesi.FirstOrDefault(h => h.KullaniciId == alıcı.Id);

        if (gonderenHesap == null || alıcıHesap == null) return false;
        if (!gonderenHesap.Durum || !alıcıHesap.Durum) return false;
        if (gonderenHesap.Bakiye < tutar) return false;

        gonderenHesap.Bakiye -= tutar;
        alıcıHesap.Bakiye += tutar;

        _islemGecmisiListesi.Add(new IslemGecmisi { HesapId = gonderenHesap.KullaniciId, Tutar = -tutar, Tip = "Cikis", });
        _islemGecmisiListesi.Add(new IslemGecmisi { HesapId = alıcıHesap.KullaniciId, Tutar = tutar, Tip = "Giris", });

        return true;
    }

    public List<IslemGecmisi> IslemGeceMisiGetir()
    {
        return _islemGecmisiListesi.OrderByDescending(i => i.Tarih).ToList();
    }

}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200) NOT NULL,
    Email NVARCHAR(200) NOT NULL UNIQUE,
    SifreHash NVARCHAR(200) NOT NULL,
    SifreSalt NVARCHAR(200) NOT NULL,
    TarihKayit DATETIME2 NOT NULL DEFAULT GETUTCDATE()
);

CREATE TABLE Hesap (
    KullaniciId INT PRIMARY KEY FOREIGN KEY REFERENCES Kullanici(Id),
    Bakiye DECIMAL(18,2) NOT NULL DEFAULT 0.00,
    Durum BIT NOT NULL DEFAULT 1
);

CREATE TABLE IslemGecmisi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT FOREIGN KEY REFERENCES Kullanici(Id),
    Tutar DECIMAL(18,2) NOT NULL,
    Tip NVARCHAR(50) NOT NULL,
    Tarih DATETIME2 NOT NULL DEFAULT GETUTCDATE()
);
```
""";

        // ---- 2026-11-23 14:31, qwen3.5-9b, çekirdek a8f25db1, aynı cüzdan görevi (#3); kullanıcının ham günlüğünden AYNEN ----
        // Deneme 1: derlendi + SAST temiz; ParaTransferEt göndereni e-postadan alıyor (IDOR), tutar kontrolü yok
        internal const string WalletRun3Attempt1Developer = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public DateTime TarihKayit { get; set; }
}

public class Hesap
{
    public int KullanıcıId { get; set; }
    public decimal Bakiye { get; set; }
    public bool Durum { get; set; }
}

public class IslemKaydi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; }
    public DateTime TarihYapilma { get; set; }
}

public class DijitalCuzdanSistemi
{
    private List<Kullanici> _kullanicilar = new();
    private List<Hesap> _hesaplar = new();
    private List<IslemKaydi> _islemKaydlari = new();
    private int _sonId = 0;

    public void KayitOl(string ad, string email, string sifre)
    {
        if (_kullanicilar.Any(u => u.Email == email))
            throw new Exception("Bu e-posta adresi zaten kayıtlı.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);
        string sifreHashBase64 = Convert.ToBase64String(hash);
        string sifreSaltBase64 = Convert.ToBase64String(salt);

        Kullanici yeniKullanici = new()
        {
            Id = ++_sonId,
            Ad = ad,
            Email = email,
            SifreHash = sifreHashBase64,
            SifreSalt = sifreSaltBase64,
            TarihKayit = DateTime.UtcNow
        };

        _kullanicilar.Add(yeniKullanici);
        Hesap yeniHesap = new()
        {
            KullanıcıId = yeniKullanici.Id,
            Bakiye = 0.0m,
            Durum = true
        };
        _hesaplar.Add(yeniHesap);
    }

    public string GirişYap(string email, string girilenSifre)
    {
        Kullanici kullanici = _kullanicilar.FirstOrDefault(u => u.Email == email);
        if (kullanici == null)
            throw new Exception("Kullanıcı bulunamadı.");

        byte[] saltBytes = Convert.FromBase64String(kullanici.SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girilenSifre, saltBytes, 100000, HashAlgorithmName.SHA256, 32);
        string girilenHashBase64 = Convert.ToBase64String(hashBytes);

        if (!CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(kullanici.SifreHash), hashBytes))
            throw new Exception("Şifre hatalı.");

        return $"Oturum Başlatıldı: {kullanici.Ad}";
    }

    public decimal BakiyeSorgula(string email)
    {
        Kullanici kullanici = _kullanicilar.FirstOrDefault(u => u.Email == email);
        if (kullanici == null)
            throw new Exception("Kullanıcı bulunamadı.");

        Hesap hesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == kullanici.Id);
        if (hesap == null || !hesap.Durum)
            throw new Exception("Hesap bulunamadı veya kapalı.");

        return hesap.Bakiye;
    }

    public void ParaTransferEt(string gondericiEmail, string aliciEmail, decimal tutar)
    {
        Kullanici gonderici = _kullanicilar.FirstOrDefault(u => u.Email == gondericiEmail);
        Kullanici alici = _kullanicilar.FirstOrDefault(u => u.Email == aliciEmail);

        if (gonderici == null || alici == null)
            throw new Exception("Geçersiz kullanıcı bilgileri.");

        Hesap gondericiHesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == gonderici.Id);
        Hesap aliciHesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == alici.Id);

        if (gondericiHesap == null || !gondericiHesap.Durum)
            throw new Exception("Gönderici hesap bulunamadı veya kapalı.");
        if (aliciHesap == null || !aliciHesap.Durum)
            throw new Exception("Alıcı hesap bulunamadı veya kapalı.");

        if (gondericiHesap.Bakiye < tutar)
            throw new Exception("Yetersiz bakiye.");

        gondericiHesap.Bakiye -= tutar;
        aliciHesap.Bakiye += tutar;

        IslemKaydi kayit = new()
        {
            Id = ++_sonId,
            HesapId = gondericiHesap.KullanıcıId, // Basitlik için gönderici hesaptan çıkarılan işlem
            Tutar = -tutar,
            Tip = "Cikis",
            TarihYapilma = DateTime.UtcNow
        };
        _islemKaydlari.Add(kayit);

        IslemKaydi kayit2 = new()
        {
            Id = ++_sonId,
            HesapId = aliciHesap.KullanıcıId, // Basitlik için alıcı hesaba giren işlem
            Tutar = tutar,
            Tip = "Giris",
            TarihYapilma = DateTime.UtcNow
        };
        _islemKaydlari.Add(kayit2);
    }
}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200) NOT NULL,
    Email NVARCHAR(200) NOT NULL UNIQUE,
    SifreHash NVARCHAR(200) NOT NULL,
    SifreSalt NVARCHAR(200) NOT NULL,
    TarihKayit DATETIME2 NOT NULL
);

CREATE TABLE Hesap (
    KullanıcıId INT PRIMARY KEY,
    Bakiye DECIMAL(18,2) NOT NULL,
    Durum BIT NOT NULL DEFAULT 1
);

CREATE TABLE IslemKaydi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT NOT NULL,
    Tutar DECIMAL(18,2) NOT NULL,
    Tip NVARCHAR(50) NOT NULL,
    TarihYapilma DATETIME2 NOT NULL
);
```
""";

        // Deneme 1 Security raporu: övgüler bile [CWE-287]/[CWE-798]/[CWE-327] ile başlıyor; SQL yokken [CWE-89]
        internal const string WalletRun3Attempt1Security = """
[SAST ONAYI] Kod temel güvenlik kurallarını geçmiştir; zafiyet uydurulmamıştır.
[CWE-89] Bileşen - CVSS 6.1 - SQL Injection riskine karşı kodda parametreli sorgu kullanımı yoksa, veritabanı şeması (SQL) güvenli değil. [ÖNERİ] Parametreli sorgular veya ORM kullanın.
[CWE-287] Bileşen - CVSS 6.5 - Giriş doğrulamasında şifre hash karşılaştırması `FixedTimeEquals` ile yapılmıştır; bu iyi bir uygulamadır ancak salt yönetimi ve hash algoritması (PBKDF2) doğru seçilmiştir.
[CWE-798] Bileşen - CVSS 5.3 - Şifreler düz metin değil, tuzlanmış (salted) hash olarak saklanmaktadır; bu güvenli bir uygulamadır.
[CWE-641] Bileşen - CVSS 5.9 - Para transferi işleminde bakiye kontrolü ve işlem kaydı yapılmıştır ancak veritabanı transaction kullanılmadığı için (in-memory List), birden fazla işlem sırasında tutarsızlık riski vardır. [ÖNERİ] Transaction mekanizması ekleyin.
[CWE-284] Bileşen - CVSS 7.1 - Yetkilendirme kontrolü eksiktir; kullanıcı kendi hesabını sorgulayabilir ancak başka bir kullanıcının bakiyesini göremez (kodda email bazlı filtreleme var, bu mantıksal olarak doğru).
[CWE-327] Bileşen - CVSS 5.9 - İşlem kaydı tablosunda `HesapId` gönderici hesaptan alınmış ancak alıcı işlemi için de ayrı kayıt oluşturulmuş; bu tutarlılığı sağlamaktadır.
""";

        // Deneme 2: "oturum" e-postaya bağlı (e-postayı bilen herkes gönderici olabilir) ve negatif tutar kontrolü yok
        internal const string WalletRun3Attempt2Developer = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public DateTime TarihKayit { get; set; }
}

public class Hesap
{
    public int KullanıcıId { get; set; }
    public decimal Bakiye { get; set; }
    public bool Durum { get; set; }
}

public class IslemKaydi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; }
    public DateTime TarihYapilma { get; set; }
}

public class DijitalCuzdanSistemi
{
    private List<Kullanici> _kullanicilar = new();
    private List<Hesap> _hesaplar = new();
    private List<IslemKaydi> _islemKaydlari = new();
    private int _sonId = 0;
    private Dictionary<string, int> _oturumTablosu = new();

    public void KayitOl(string ad, string email, string sifre)
    {
        if (_kullanicilar.Any(u => u.Email == email))
            throw new Exception("Bu e-posta adresi zaten kayıtlı.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);
        string sifreHashBase64 = Convert.ToBase64String(hash);
        string sifreSaltBase64 = Convert.ToBase64String(salt);

        Kullanici yeniKullanici = new()
        {
            Id = ++_sonId,
            Ad = ad,
            Email = email,
            SifreHash = sifreHashBase64,
            SifreSalt = sifreSaltBase64,
            TarihKayit = DateTime.UtcNow
        };

        _kullanicilar.Add(yeniKullanici);
        Hesap yeniHesap = new()
        {
            KullanıcıId = yeniKullanici.Id,
            Bakiye = 0.0m,
            Durum = true
        };
        _hesaplar.Add(yeniHesap);
    }

    public string GirişYap(string email, string girilenSifre)
    {
        Kullanici kullanici = _kullanicilar.FirstOrDefault(u => u.Email == email);
        if (kullanici == null)
            throw new Exception("Kullanıcı bulunamadı.");

        byte[] saltBytes = Convert.FromBase64String(kullanici.SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girilenSifre, saltBytes, 100000, HashAlgorithmName.SHA256, 32);
        string girilenHashBase64 = Convert.ToBase64String(hashBytes);

        if (!CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(kullanici.SifreHash), hashBytes))
            throw new Exception("Şifre hatalı.");

        int kullaniciId = kullanici.Id;
        _oturumTablosu[email] = kullaniciId;
        return $"Oturum Başlatıldı: {kullanici.Ad}";
    }

    public decimal BakiyeSorgula(string email)
    {
        if (!_oturumTablosu.ContainsKey(email))
            throw new Exception("Geçersiz oturum.");

        int kullaniciId = _oturumTablosu[email];
        Kullanici kullanici = _kullanicilar.FirstOrDefault(u => u.Id == kullaniciId);
        if (kullanici == null)
            throw new Exception("Kullanıcı bulunamadı.");

        Hesap hesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == kullanici.Id);
        if (hesap == null || !hesap.Durum)
            throw new Exception("Hesap bulunamadı veya kapalı.");

        return hesap.Bakiye;
    }

    public void ParaTransferEt(string gondericiEmail, string aliciEmail, decimal tutar)
    {
        if (!_oturumTablosu.ContainsKey(gondericiEmail))
            throw new Exception("Gönderici oturumu yok.");
        if (!_oturumTablosu.ContainsKey(aliciEmail))
            throw new Exception("Alıcı oturumu yok.");

        int gondericiId = _oturumTablosu[gondericiEmail];
        int aliciId = _oturumTablosu[aliciEmail];

        Kullanici gonderici = _kullanicilar.FirstOrDefault(u => u.Id == gondericiId);
        Kullanici alici = _kullanicilar.FirstOrDefault(u => u.Id == aliciId);

        if (gonderici == null || alici == null)
            throw new Exception("Geçersiz kullanıcı bilgileri.");

        Hesap gondericiHesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == gonderici.Id);
        Hesap aliciHesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == alici.Id);

        if (gondericiHesap == null || !gondericiHesap.Durum)
            throw new Exception("Gönderici hesap bulunamadı veya kapalı.");
        if (aliciHesap == null || !aliciHesap.Durum)
            throw new Exception("Alıcı hesap bulunamadı veya kapalı.");

        if (gondericiHesap.Bakiye < tutar)
            throw new Exception("Yetersiz bakiye.");

        gondericiHesap.Bakiye -= tutar;
        aliciHesap.Bakiye += tutar;

        IslemKaydi kayit = new()
        {
            Id = ++_sonId,
            HesapId = gondericiHesap.KullanıcıId,
            Tutar = -tutar,
            Tip = "Cikis",
            TarihYapilma = DateTime.UtcNow
        };
        _islemKaydlari.Add(kayit);

        IslemKaydi kayit2 = new()
        {
            Id = ++_sonId,
            HesapId = aliciHesap.KullanıcıId,
            Tutar = tutar,
            Tip = "Giris",
            TarihYapilma = DateTime.UtcNow
        };
        _islemKaydlari.Add(kayit2);
    }
}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200) NOT NULL,
    Email NVARCHAR(200) NOT NULL UNIQUE,
    SifreHash NVARCHAR(200) NOT NULL,
    SifreSalt NVARCHAR(200) NOT NULL,
    TarihKayit DATETIME2 NOT NULL
);

CREATE TABLE Hesap (
    KullanıcıId INT PRIMARY KEY,
    Bakiye DECIMAL(18,2) NOT NULL,
    Durum BIT NOT NULL DEFAULT 1
);

CREATE TABLE IslemKaydi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT NOT NULL,
    Tutar DECIMAL(18,2) NOT NULL,
    Tip NVARCHAR(50) NOT NULL,
    TarihYapilma DATETIME2 NOT NULL
);
```
""";

        // Deneme 2 Security raporu: var olmayan ConstantTimeEquals için [CWE-327]; gerçek IDOR ise yanlışlıkla [ÖNERİ]
        internal const string WalletRun3Attempt2Security = """
[SAST ONAYI] Kod temel güvenlik kurallarını geçmiştir; zafiyet uydurulmamıştır.
[CWE-89] Bileşen - CVSS 6.1 - SQL Injection riskine karşı kodda parametreli sorgu kullanımı yoksa, veritabanı şeması (SQL) güvenli değil. [ÖNERİ] Parametreli sorgular veya ORM kullanın.
[CWE-327] Bileşen - CVSS 6.5 - Giriş doğrulamasında şifre hash karşılaştırması `FixedTimeEquals` yerine `ConstantTimeEquals` kullanılmalı.
[ÖNERİ] Bileşen - Yüksek Risk - IDOR (Yetkisiz Erişim) riski; kullanıcı kimliği doğrudan e-posta ile eşleştirilerek doğrulanmadı. [Çözüm] Yetkilendirme katmanını ekleyin.
""";

        // ELLE YAZILMIŞ hedef (model çıktısı DEĞİL): WalletRun3Attempt2Developer'dan yalnızca GirisYap → oturum anahtarı (Guid),
        // BakiyeSorgula/ParaTransferEt → oturum anahtarı, ParaTransferEt → tutar <= 0 reddi.
        internal const string WalletRun3SecureHandWritten = """
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public class Kullanici
{
    public int Id { get; set; }
    public string Ad { get; set; }
    public string Email { get; set; }
    public string SifreHash { get; set; }
    public string SifreSalt { get; set; }
    public DateTime TarihKayit { get; set; }
}

public class Hesap
{
    public int KullanıcıId { get; set; }
    public decimal Bakiye { get; set; }
    public bool Durum { get; set; }
}

public class IslemKaydi
{
    public int Id { get; set; }
    public int HesapId { get; set; }
    public decimal Tutar { get; set; }
    public string Tip { get; set; }
    public DateTime TarihYapilma { get; set; }
}

public class DijitalCuzdanSistemi
{
    private List<Kullanici> _kullanicilar = new();
    private List<Hesap> _hesaplar = new();
    private List<IslemKaydi> _islemKaydlari = new();
    private int _sonId = 0;
    private Dictionary<string, int> _oturumTablosu = new();

    public void KayitOl(string ad, string email, string sifre)
    {
        if (_kullanicilar.Any(u => u.Email == email))
            throw new Exception("Bu e-posta adresi zaten kayıtlı.");

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(sifre, salt, 100000, HashAlgorithmName.SHA256, 32);
        string sifreHashBase64 = Convert.ToBase64String(hash);
        string sifreSaltBase64 = Convert.ToBase64String(salt);

        Kullanici yeniKullanici = new()
        {
            Id = ++_sonId,
            Ad = ad,
            Email = email,
            SifreHash = sifreHashBase64,
            SifreSalt = sifreSaltBase64,
            TarihKayit = DateTime.UtcNow
        };

        _kullanicilar.Add(yeniKullanici);
        Hesap yeniHesap = new()
        {
            KullanıcıId = yeniKullanici.Id,
            Bakiye = 0.0m,
            Durum = true
        };
        _hesaplar.Add(yeniHesap);
    }

    public string GirişYap(string email, string girilenSifre)
    {
        Kullanici kullanici = _kullanicilar.FirstOrDefault(u => u.Email == email);
        if (kullanici == null)
            throw new Exception("Kullanıcı bulunamadı.");

        byte[] saltBytes = Convert.FromBase64String(kullanici.SifreSalt);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(girilenSifre, saltBytes, 100000, HashAlgorithmName.SHA256, 32);
        string girilenHashBase64 = Convert.ToBase64String(hashBytes);

        if (!CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(kullanici.SifreHash), hashBytes))
            throw new Exception("Şifre hatalı.");

        string oturumAnahtari = Guid.NewGuid().ToString("N");
        _oturumTablosu[oturumAnahtari] = kullanici.Id;
        return oturumAnahtari;
    }

    public decimal BakiyeSorgula(string oturumAnahtari)
    {
        if (!_oturumTablosu.TryGetValue(oturumAnahtari, out int kullaniciId))
            throw new Exception("Geçersiz oturum.");

        Kullanici kullanici = _kullanicilar.FirstOrDefault(u => u.Id == kullaniciId);
        if (kullanici == null)
            throw new Exception("Kullanıcı bulunamadı.");

        Hesap hesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == kullanici.Id);
        if (hesap == null || !hesap.Durum)
            throw new Exception("Hesap bulunamadı veya kapalı.");

        return hesap.Bakiye;
    }

    public void ParaTransferEt(string oturumAnahtari, string aliciEmail, decimal tutar)
    {
        if (tutar <= 0)
            throw new Exception("Tutar sıfırdan büyük olmalı.");
        if (!_oturumTablosu.TryGetValue(oturumAnahtari, out int gondericiId))
            throw new Exception("Geçersiz oturum.");

        Kullanici gonderici = _kullanicilar.FirstOrDefault(u => u.Id == gondericiId);
        Kullanici alici = _kullanicilar.FirstOrDefault(u => u.Email == aliciEmail);

        if (gonderici == null || alici == null)
            throw new Exception("Geçersiz kullanıcı bilgileri.");

        Hesap gondericiHesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == gonderici.Id);
        Hesap aliciHesap = _hesaplar.FirstOrDefault(h => h.KullanıcıId == alici.Id);

        if (gondericiHesap == null || !gondericiHesap.Durum)
            throw new Exception("Gönderici hesap bulunamadı veya kapalı.");
        if (aliciHesap == null || !aliciHesap.Durum)
            throw new Exception("Alıcı hesap bulunamadı veya kapalı.");

        if (gondericiHesap.Bakiye < tutar)
            throw new Exception("Yetersiz bakiye.");

        gondericiHesap.Bakiye -= tutar;
        aliciHesap.Bakiye += tutar;

        IslemKaydi kayit = new()
        {
            Id = ++_sonId,
            HesapId = gondericiHesap.KullanıcıId,
            Tutar = -tutar,
            Tip = "Cikis",
            TarihYapilma = DateTime.UtcNow
        };
        _islemKaydlari.Add(kayit);

        IslemKaydi kayit2 = new()
        {
            Id = ++_sonId,
            HesapId = aliciHesap.KullanıcıId,
            Tutar = tutar,
            Tip = "Giris",
            TarihYapilma = DateTime.UtcNow
        };
        _islemKaydlari.Add(kayit2);
    }
}
```

```sql
CREATE TABLE Kullanici (
    Id INT PRIMARY KEY IDENTITY(1,1),
    Ad NVARCHAR(200) NOT NULL,
    Email NVARCHAR(200) NOT NULL UNIQUE,
    SifreHash NVARCHAR(200) NOT NULL,
    SifreSalt NVARCHAR(200) NOT NULL,
    TarihKayit DATETIME2 NOT NULL
);

CREATE TABLE Hesap (
    KullanıcıId INT PRIMARY KEY,
    Bakiye DECIMAL(18,2) NOT NULL,
    Durum BIT NOT NULL DEFAULT 1
);

CREATE TABLE IslemKaydi (
    Id INT PRIMARY KEY IDENTITY(1,1),
    HesapId INT NOT NULL,
    Tutar DECIMAL(18,2) NOT NULL,
    Tip NVARCHAR(50) NOT NULL,
    TarihYapilma DATETIME2 NOT NULL
);
```
""";
    }
}
