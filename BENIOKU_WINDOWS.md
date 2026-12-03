# Project Foreman WinForms: Windows'ta derleme ve test (Aşama 7)

Bu klasör **bağımsızdır**. A paketi ve BuildValidator içeren çekirdeği ve yeni arayüzü birlikte içerir.

- Çekirdek: `ProjectForeman/Program.cs`, SHA-256 `7595cba0…` (A paketi + BuildValidator + normalizer satır sonu düzeltmesi + eksik kod bloğunda yeniden deneme + using/SqlClient prompt kuralları ve derleme hatası ipuçları + hafıza/kod bloğu ayıklama ve bağlamlı 2. deneme + prototip kapsamı ve dar düzeltme + görev kapsamı ve hatalı satır geri bildirimi + içerik tabanlı Reviewer ve tutar/oturum kuralı), 182/182 test.
- **Ana projenizin içine kopyalamayın ve onunla birleştirmeyin.** Ayrı bir klasöre açın, ör. `C:\Calisma\Foreman_WinForms`.
- Arayüzün yaptığı tüm denemeler, aşağıdaki doğrulama listesi tamamlanana kadar **doğrulanmamış** kabul edilmelidir. Bu belgede verilen hiçbir sonuç Windows'ta elde edilmiş değildir.

## 1. Klasör düzeni

```
Foreman_WinForms/
  Foreman_WinForms.sln
  ProjectForeman/            A paketi + BuildValidator çekirdeği (değiştirilmedi)
  ForemanTests/              148 mevcut test (değiştirilmedi) + 34 yeni regresyon testi (SR-1…SR-13, QM-1…QM-8, SC-1…SC-5, SD-1…SD-5, SE-1…SE-3; gerçek model çıktılarıyla)
  ProjectForeman.App/        orkestratör, olaylar, sunucular (iş mantığı; arayüzden bağımsız)
  ProjectForeman.WinForms/   arayüz (net8.0-windows)
  ForemanAppTests/           yeni projelerin testleri (103)
  Publish_WinForms.bat       tek tıkla EXE oluşturma + masaüstü kısayolu (bkz. bölüm 3a)
  kanitlar/                  bu ortamdaki test çıktıları ve önizleme görüntüleri
```

`ProjectForeman.csproj`, `ForemanTests.csproj`, `ProjectForeman.App.csproj` ve `ForemanAppTests.csproj`, review kopyasındakilerden yalnızca paket referans biçiminde farklıdır: orada yerel DLL yolu (HintPath), burada NuGet `PackageReference`. `Program.cs` ve `TestRunner.cs` dosyaları birebir aynıdır.

## 2. Ön koşullar

- **.NET 8 SDK** (Windows x64). İsterseniz Visual Studio 2022 17.8+ da kullanabilirsiniz.
- İlk derlemede NuGet'ten iki paket bir kez indirilir: `Newtonsoft.Json 13.0.3` ve `Microsoft.CodeAnalysis.CSharp 4.8.0`. Arayüz için ek paket yoktur.
- **LM Studio:**
  - Llama 3.2 3B Instruct modeli yüklü olmalı.
  - Bağlam uzunluğu 8192 olmalı.
  - Yerel sunucu `http://localhost:1234` adresinde çalışmalı.

## 3. Adımlar

Komutları `Foreman_WinForms` klasöründe (PowerShell) çalıştırın.

```powershell
# 1) Derleme: hata/uyarı çıktısını kaydedin
dotnet build Foreman_WinForms.sln 2>&1 | Tee-Object derleme.txt

# 2) Çekirdek testleri: beklenen "Toplam: 182 | Geçen: 182 | Kalan: 0"
dotnet run --project ForemanTests 2>&1 | Tee-Object test_148.txt

# 3) Yeni testler: beklenen "Toplam: 103 | Geçen: 103 | Kalan: 0"
#    LM Studio açık veya kapalı olabilir; testler gerçek modele ve 1234 portuna hiç istek göndermez.
dotnet run --project ForemanAppTests 2>&1 | Tee-Object test_app.txt

# 4) Arayüz
dotnet run --project ProjectForeman.WinForms
```

- **Atlama yok:** ForemanAppTests'te "atlandı" durumu kaldırıldı; çalışamayan bir test KALDI sayılır.
- **H testleri port kullanmaz:** Sahte LM, çekirdeğin `LocalAiClient` HttpClient'ına süreç içinde takılır. İstekler çekirdeğin gerçek kodundan geçer ama ağa çıkmaz.
- **Test çıktı kökü:** İlk satırlarda "Test çıktı kökü" ve ENV-0 bulunur. Kök, uygulamadaki çıktı klasörü kuralıyla (proje/çözüm klasörlerinin dışında) doğrulanarak seçilir. Sıra: `FOREMAN_TEST_TMP` ortam değişkeni → `%TEMP%` → Ortak Belgeler (`C:\Users\Public\Documents`) → ProgramData. Reddedilen her aday, **engelleyen dosyanın adıyla** yazılır. Kural gevşetilmez; hiçbir aday geçmezse testler tek ve açık bir hatayla durur. Test sonunda kök silinir.
- **Eski klasörler:** Önceki sürüm `%TEMP%` altında `foreman-apptest-*` klasörleri bırakıp silmiyordu. Bunları elle silebilirsiniz.
- **Engelleyen dosyayı görmek için:**
  `Get-ChildItem "$env:USERPROFILE\*" -File -Include *.csproj,*.sln,*.slnx,*.vbproj,*.fsproj -Name`
- Visual Studio kullanıyorsanız başlangıç projesi olarak `ProjectForeman.WinForms`'u seçin.

## 3a. Tek tıkla çalıştırılabilir EXE (PowerShell gerekmez)

1. `Foreman_WinForms` klasöründeki **`Publish_WinForms.bat`** dosyasına çift tıklayın.
2. Betik sırasıyla şunları yapar:
   - .NET 8 SDK'nın kurulu olduğunu denetler.
   - `dotnet publish "ProjectForeman.WinForms\ProjectForeman.WinForms.csproj" -c Release -o "Publish"` komutunu çalıştırır.
   - Uygulamayı **`Foreman_WinForms\Publish\ProjectForeman.WinForms.exe`** olarak çıkarır.
   - Masaüstüne **"Project Foreman"** kısayolunu oluşturur. Bunu Windows'un yerleşik `cscript` aracıyla yapar; PowerShell kullanmaz.
   - En sonda Publish klasörünü açar.
3. İlk çalıştırmada NuGet paketleri indirilebilir; birkaç dakika sürebilir. Pencere sonunda "TAMAMLANDI" yazar; kapatmak için bir tuşa basın.
4. Bundan sonra uygulamayı masaüstündeki **Project Foreman** kısayoluna çift tıklayarak açın.

Notlar:
- **Gereksinim:** EXE çerçeveye bağımlıdır (framework-dependent). Çalıştığı bilgisayarda .NET 8 Desktop Runtime veya .NET 8 SDK kurulu olmalıdır. Sizin bilgisayarınızda SDK kurulu olduğu için ek bir şey gerekmez.
- **Klasörü taşımayın:** EXE, `Publish` klasöründeki DLL'lerle birlikte çalışır. Tek başına başka yere kopyalamayın; kısayolu kullanın veya klasörün tamamını taşıyın.
- **Güncelleme:** Kod değiştiğinde betiği yeniden çalıştırın; `Publish` klasörü güncellenir.
- **Betiğin yazdığı yerler:** Yalnızca `Publish\` klasörü ve masaüstü kısayolu. Kaynak kodlara ve testlere dokunmaz. Sildiği tek şey kendi oluşturduğu geçici kısayol betiğidir.
- **Kısayolu elle oluşturmak isterseniz:** `Publish\ProjectForeman.WinForms.exe` dosyasına sağ tıklayın → **Daha fazla seçenek göster** → **Gönder** → **Masaüstü (kısayol oluştur)**.
- **Doğrulama durumu:** Betik bu ortamda çalıştırılamadı, çünkü buradan Windows paketlerine (NuGet) erişim yok. İçeriği ForemanAppTests'teki PB-1 testiyle denetlendi. Gerçek çalışması ilk kez sizin bilgisayarınızda doğrulanacak.

## 3b. "Arayüz Oluştur ve Çalıştır (.exe)" (yalnızca PASS)

Bu özellik, çekirdekten **PASS** almış bir görevin onaylı `Generated_Library.cs` kodundan çalışan bir masaüstü uygulaması üretir.

1. Bir görevi çalıştırın ve PASS alın.
2. Ajan Akışı → Nihai karar panelinde veya C# Çıktısı ekranının üstünde **"Arayüz Oluştur ve Çalıştır (.exe)"** düğmesine basın.
3. Onay penceresinde **Evet** deyin. Sistem sırasıyla:
   - Uygunluğu yeniden denetler: nihai karar PASS olmalı, dosyalar yazılmış olmalı, karar onaylı kodun parmak iziyle eşleşmeli ve diskteki `Generated_Library.cs` onaylı kodla **birebir aynı** olmalı.
   - `Generated_Library.cs`'i Roslyn SyntaxTree ile okur; public sınıfları, kurucuları, metotları ve ayarlanabilir özellikleri çıkarır. Bu aşamada kod çalıştırılmaz.
   - `Çıktılar\Uygulama_Paketi\GeneratedApp_<tarih>_<kod>\` altında **yeni** bir klasör oluşturur ve içine şunları yazar: `GeneratedApp.csproj`, onaylı kodun değiştirilmemiş kopyası `Generated_Library.cs`, `UiManifest.cs`, `MainForm.cs`, `ForemanRuntime.cs`, `Program.cs`, `GlobalUsings.cs`, `BENIOKU.txt`.
   - Bu klasörde `dotnet build -c Release` çalıştırır. Derleme günlüğü `derleme_gunlugu.txt` dosyasına yazılır.
   - Derleme başarılıysa `bin\Release\net8.0-windows\GeneratedApp.exe`'yi başlatır. Durum satırında exe yolu görünür; "Klasörde göster" düğmesi exe'yi seçili olarak açar.
4. **Üretilen uygulama:**
   - Başlık: "Project Foreman • Otomatik Üretilen Arayüz" ve görev adı.
   - Sol menüde sınıflar, ortada her public metot için bir kart, sağda sonuç ve bellek içi kayıtlar.
   - Kart alanları tipe göre seçilir: metin için TextBox, sayılar için NumericUpDown, bool için CheckBox, tarih için DateTimePicker, enum için açılır liste. Adı parola/şifre içeren alanlar maskelenir. Nesne parametreleri (ör. `Hesap gonderen`) için mevcut kayıtlardan seçim yapılır.
   - **Çalıştır**'a basılınca dönen değer gösterilir. Liste dönerse tablo olarak görünür. Hizmet nesnelerindeki `List<T>` koleksiyonları sağ altta canlı olarak izlenir. Hatalar uygulamayı çökertmez, kırmızı mesaj olarak gösterilir.
   - Desteklenmeyen imzalar derleme hatasına yol açmaz: generic metotlar atlanır; ref/out içeren kartlar "çağrılamaz" uyarısıyla gösterilir; desteklenmeyen tipler için varsayılan değer gönderilir.
5. **Notlar:**
   - **SDK gerekir:** Özellik Foreman'ın çalıştığı bilgisayarda **.NET 8 SDK** gerektirir. SDK yoksa açık bir hata mesajı çıkar.
   - **Yalnızca PASS'ta etkin:** FAIL, ERROR veya görev çalışırken düğme pasiftir ve nedeni ipucunda yazar.
   - **Klasörler korunur:** Önceki uygulama klasörleri silinmez; her tıklama yeni bir klasör oluşturur.
   - **Çıktı kökü değişmez:** Çıktı klasöründeki `Generated_*` dosyalarına ve denetim raporuna dokunulmaz.
   - **Doğrulama durumu:** Üretilen kod bu ortamda Roslyn ile WinForms başvurularına (Mono) karşı derlendi. Çalışma zamanı mantığı gerçekten çalıştırıldı. Arayüz Mono + Xvfb'de açılıp düğmelere programla tıklandı (`kanitlar/onizleme/uretilen_arayuz_*.png`, **ÖRNEK** kütüphane). Gerçek `dotnet build` ile `GeneratedApp.exe` üretimi ise ilk kez sizin Windows bilgisayarınızda doğrulanacak. Bu ortamda .NET Windows Desktop paketi yok.

## 4. Elle doğrulama listesi

Her maddeyi işaretleyin ve ekran görüntüsü alın.

| # | Kontrol | Beklenen |
|---|---|---|
| 1 | Uygulama açılışı | Koyu başlık çubuğu, kenar çubuğu, "Genel Bakış" ekranı. İlk açılışta metrik kartlarında "—" görünür (uydurma sayı yok). |
| 2 | Kenar çubuğu alt bilgisi | "LM Studio · <model kimliği>" ve "Çekirdek: A paketi + BuildValidator (7595cba0…)". Çekirdek satırı **kırmızıysa** yanlış çekirdeğe bağlanılmıştır; durun ve bildirin. |
| 3 | Ölçekleme | Windows ölçeği %125 ve %150'de metin taşması veya kesilme olmamalı. |
| 4 | Yeni Görev, boş metin | "Görevi çalıştır" düğmesi pasif olmalı ve nedeni yazmalı. "exit" yazınca da pasif olmalı. |
| 5 | Çıktı klasörü | Varsayılan klasör `Belgeler\ProjectForeman\Çıktılar`. Bu klasör kurala takılıyorsa (ör. ev klasöründe bir .csproj/.sln varsa), açılışta **nedenini ve engelleyen dosyayı** gösteren bir bilgi penceresi çıkmalı ve kuralı geçen ilk aday (`C:\Users\Public\Documents\ProjectForeman\Çıktılar`) kullanılmalı. "Değiştir…" ile bir proje klasörü seçilince **reddedilmeli**; proje dışındaki bir klasör kabul edilmeli. |
| 6 | Gerçek çalıştırma | "Bankacılık" örneğini çalıştırın. Ajan Akışı'nda adımlar sırayla ilerlemeli, süre sayacı artmalı, ham günlük akmalı. |
| 7 | Arayüz donmuyor | Çalışma sürerken pencereyi sürükleyin, boyutlandırın, ekranlar arasında gezinin. Donma olmamalı. |
| 8 | Çalışırken kısıtlar | "Görevi çalıştır" pasif olmalı. İptal düğmesi olmamalı. Pencereyi kapatmaya çalışınca uyarı çıkmalı; "Hayır" ile çalışma sürmeli. |
| 9 | Kapı satırı | Çalışırken "Sonuçta gösterilir" yazmalı; PASS/FAIL ancak işlem bitince görünmeli. |
| 10 | Bitiş | Nihai karar ve gerekçeler, konsol çıktısındaki "NİHAİ KARAR" satırıyla aynı olmalı (Ajan Akışı → Ham günlük). |
| 11 | C# ve SQL ekranları | PASS ise "Onaylı" sekmesinin içeriği, çıktı klasöründeki `Generated_*` dosyasıyla aynı olmalı. Onaylanmamış denemelerde kırmızı "ONAYLANMAMIŞ" şeridi olmalı. "Kopyala" ile panoya alınan metnin başında `// ONAYLANMAMIŞ KOD` satırı olmalı. |
| 12 | Derleme Doğrulama | Denemelerin durumu ve tanılar (kod, konum, mesaj) görünmeli. Hiç çalışmamış bir deneme "Çalışmadı" yazmalı. |
| 13 | Güvenlik Denetimi | SAST bulguları, Reviewer'ın ham çıktısı ve kapı gerekçeleri görünmeli. "Denetim raporu" sekmesi `Security_Audit_Report.md` dosyasını göstermeli. Dosyaya yeni görev konsol programındaki biçimle eklenmiş olmalı. |
| 14 | Genel Bakış | Çalıştırma sayısı 1 artmış olmalı. "Son çalıştırmalar" tablosunda görev ve sonuç yer almalı. |
| 15 | Ayarlar | Sabit değerler salt okunur olmalı. "Bağlantıyı test et", LM Studio kapalıyken "ulaşılamıyor" göstermeli. |
| 16 | Hata gösterimi | LM Studio kapalıyken bir görev çalıştırın. Foreman adımı "Hata" göstermeli, çekirdeğin hata metni görünmeli, uygulama çökmemeli. |
| 17 | İmza | Pencere başlığı "Project Foreman — Berkay Tunçdemir" olmalı. Kenar çubuğunun altındaki kartta ve Genel Bakış'ın üstündeki şeritte "Berkay Tunçdemir tarafından geliştirilmiştir" ve turuncu "Geliştirme Aşamasında" hapı görünmeli. %125 ve %150 ölçekte metin kesilmemeli. |
| 18 | Çıktı Klasörünü Aç | PASS sonrası Ajan Akışı → Nihai karar panelinde klasörün tam yolu ve altında `Generated_Library.cs` ile `Generated_Database.sql` görünmeli. "Çıktı Klasörünü Aç" (karar rozetinin yanında ve Adımlar kartının altında) Dosya Gezgini'ni açmalı ve `Generated_Library.cs` **seçili** olmalı. FAIL sonrası "kod dosyası yazılmadı" yazmalı ve düğme `Security_Audit_Report.md` dosyasını seçmeli. Görev çalışırken düğme pasif olmalı. |
| 19 | Klasörde Göster | C# Çıktısı ve SQL Şeması ekranlarında "Klasörde Göster" ilgili `Generated_*` dosyasını seçili göstermeli. Bu çalıştırmada dosya yazılmadıysa ve klasörde eskisi varsa "önceki onaylı çalıştırmaya ait" uyarısı çıkmalı. |
| 20 | EXE | `Publish_WinForms.bat` sonunda "TAMAMLANDI" yazmalı. Masaüstündeki "Project Foreman" kısayolu uygulamayı açmalı ve kenar çubuğu çekirdek satırı yine "(7595cba0…)" göstermeli. |
| 21 | Arayüz düğmesi (PASS) | PASS sonrası Ajan Akışı'ndaki ve C# Çıktısı'ndaki "Arayüz Oluştur ve Çalıştır (.exe)" etkin olmalı; SQL Şeması ekranında düğme olmamalı. Tıklayınca onay penceresi çıkmalı. |
| 22 | Arayüz düğmesi (FAIL) | FAIL/ERROR bir görevden sonra düğme pasif olmalı ve ipucunda "Yalnızca çekirdekten PASS almış görevler…" yazmalı. Görev çalışırken de pasif olmalı. |
| 23 | GeneratedApp.exe | Evet'ten sonra durum satırında "Derleniyor…" ve dotnet satırları akmalı. Ardından GeneratedApp.exe kendiliğinden açılmalı ve exe yolu yazmalı. `Çıktılar\Uygulama_Paketi\GeneratedApp_…` klasörü oluşmalı; çıktı kökündeki `Generated_*` dosyaları değişmemeli. |
| 24 | Üretilen arayüz | Başlıkta "Project Foreman • Otomatik Üretilen Arayüz" ve görev adı görünmeli. Sol menüde sınıflar, ortada metot kartları olmalı. Parola alanı maskeli olmalı. "Çalıştır" sonucu sağda görünmeli; bellek içi kayıtlar tablosu her çalıştırmadan sonra güncellenmeli. Hatalı girişte uygulama çökmemeli. |

## 5. Bana gönderilecekler

- `derleme.txt`, `test_148.txt`, `test_app.txt`
- Her ekranın görüntüsü (çalışırken ve bitince Ajan Akışı dahil)
- Çıktı klasöründeki `Generated_Library.cs`, `Generated_Database.sql` ve `Security_Audit_Report.md`
- `Belgeler\ProjectForeman\run_history.jsonl`
- Varsa hata pencerelerinin metni

## 6. Bilinen sınırlar

- **İptal yok.** Çekirdekte CancellationToken bulunmadığı için çalışan bir görev durdurulamaz. Her model çağrısının üst sınırı 300 saniyedir.
- **ProjectMemory oturum boyunca birikir.** Aynı oturumda art arda çalıştırılan görevler, konsol programındaki gibi aynı hafızayı paylaşır. Modele hafızanın yalnızca kodsuz ve kısaltılmış son kısmı (en fazla 2400 karakter) gider. Temiz bir başlangıç için uygulamayı yeniden başlatın.
- **Fazladan kod blokları:** Developer yanıtında birden fazla C#/SQL bloğu varsa yalnızca ilk ```csharp ve ilk ```sql bloğu değerlendirilir ve yazılır. Ham günlükte "[Değerlendirme] … fazladan blok yok sayıldı" satırı görünür.
- **Prototip kısıtları:** C# kodu yalnızca BCL kullanır ve veriler bellek içi `List<T>`'de tutulur; veritabanına bağlanmaz. SQL yalnızca şema tanımıdır, çalıştırılmaz. En fazla 4 varlık.
- **Gizli değer maskelemesi:** `AuditRedactor` (çekirdek) `AdminPassword = "…"` veya `dbSifre = "…"` gibi birleşik adlardaki değerleri maskelemez. Bu değerler hem denetim raporunda hem arayüzde görünür. Çekirdek değiştirilmedi.
- **Ortak Belgeler yedeği:** Varsayılan klasör kullanılamazsa seçilen `C:\Users\Public\Documents` klasörü bu bilgisayardaki diğer kullanıcılar tarafından da okunabilir. İsterseniz "Değiştir…" ile başka bir klasör seçin.
- **Önizleme farkı:** `kanitlar/onizleme` klasöründeki görüntüler Linux'ta Mono ve Xvfb ile **örnek verilerle** çizildi. Windows'taki yazı tipleri, başlık çubuğu ve kaydırma çubukları farklı görünür.
- **Üretilen uygulama model kodunu çalıştırır:** "Arayüz Oluştur ve Çalıştır (.exe)" karar kapısından geçmiş ama yine de model tarafından üretilmiş kodu bu bilgisayarda çalıştırır; bu yüzden onay sorar. İşlevsel doğruluk (ör. hatalı giriş mantığı) kapı tarafından garanti edilmez.
- **Bağlam uzunluğu:** 2. denemede modele önceki kodu (en fazla 10.000 karakter) ve görev/planı gönderir. LM Studio'da bağlamı **en az 12.288** (önerilen 16.384) yapın; Thinking kapalı, Max Concurrent Predictions 1 olsun.
- **Model belirsizliği:** Model deterministik değildir. Tek bir çalıştırmadan genelleme yapılmamalıdır.
