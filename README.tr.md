# Project Foreman

[English README](README.md)

**Yerel LLM ile çalışan, fail-closed güvenlik kapılı çok ajanlı kod üretim hattı (DevSecOps)**

Berkay Tunçdemir tarafından geliştirilmiştir • Mersin Üniversitesi, Bilişim Sistemleri ve Teknolojileri — bitirme projesi • Geliştirme aşamasında

Project Foreman, doğal dilde verilen bir yazılım görevini (ör. *"kullanıcı kaydı, girişi ve para transferi olan bir dijital cüzdan"*) yerel bir dil modeline (LM Studio) yaptırır. Üretilen C# ve SQL kodunu ise model kararına güvenmeden, deterministik denetimlerden geçirir. **Onaylanmayan kod diske hiç yazılmaz.**

```
Foreman → Planner → [Developer → SAST → BuildValidator → Security → Reviewer → Karar kapısı] ×2 → Yayın
```

| Aşama | Görev |
|---|---|
| **Foreman** | Görevi alan, varlık, işlem ve güvenlik ihtiyacı olarak analiz eder |
| **Planner** | Veri sözleşmesini ve uygulanacak görevleri çıkarır |
| **Developer** | C# (yalnızca .NET BCL, bellek içi `List<T>`) ve SQL `CREATE TABLE` şeması üretir |
| **SAST** | Kural tabanlı statik analiz (CWE-256/916 düz metin parola, CWE-798 sabit sır vb.) |
| **BuildValidator** | Kodu Roslyn ile gerçekten derler; C# ↔ SQL şema tutarlılığını denetler |
| **Security / Reviewer** | LLM tabanlı güvenlik raporu ve karar |
| **Karar kapısı** | Herhangi bir engelleyici bulgu, derleme hatası veya Reviewer FAIL → kod reddedilir |
| **Yayın** | Yalnızca PASS sonrası `Generated_Library.cs` ve `Generated_Database.sql` yazılır; her görev `Security_Audit_Report.md` dosyasına eklenir |

Başarısız denemede Developer'a hata satırları, SAST bulguları, kendi önceki kodu ve hedefli düzeltme yönergeleri gönderilir (en fazla 2 deneme).

## Arayüz (WinForms)

Koyu temalı masaüstü arayüzünün ekranları:
- **Genel Bakış**, **Yeni Görev** ve **Ajan Akışı** (canlı adımlar, nihai karar, ham günlük);
- **C# Çıktısı** ve **SQL Şeması**;
- **Derleme Doğrulama** ve **Güvenlik Denetimi**;
- **Ayarlar**.

**Arayüz Oluştur ve Çalıştır (.exe):** Yalnızca PASS almış görevlerde etkindir. Onaylı kodu Roslyn ile okur, otomatik bir WinForms uygulaması üretir, `dotnet build -c Release` ile derler ve `GeneratedApp.exe`'yi başlatır.

![Ajan Akışı](kanitlar/onizleme/sunum_Workflow_done.png)

> `kanitlar/onizleme` klasöründeki görüntüler Linux'ta Mono + Xvfb ile **örnek verilerle** çizilmiştir; Windows görünümü farklıdır.

## Proje yapısı

```
ProjectForeman/            Çekirdek: ajanlar, SAST, BuildValidator, SecurityGate, FileGenerator (tek dosya Program.cs)
ForemanTests/              Çekirdek testleri (182) + gerçek model çıktılarıyla regresyon testleri
ProjectForeman.App/        Orkestratör, olaylar, sunucular, arayüz üretici (AppGen) — arayüzden bağımsız iş mantığı
ProjectForeman.WinForms/   Masaüstü arayüzü (net8.0-windows)
ForemanAppTests/           Uygulama katmanı testleri (103)
kanitlar/                  Test çıktıları, mutasyon (kırmızı kontrol) sonuçları ve önizleme görüntüleri
BENIOKU_WINDOWS.md         Windows'ta derleme, test ve elle doğrulama listesi
TESLIM_RAPORU.md           Her değişikliğin gerekçesi, kanıtı ve doğrulanmayan noktalar
```

## Hızlı başlangıç (Windows)

Ön koşullar:
- **.NET 8 SDK**
- **LM Studio** (`http://localhost:1234`), yüklü bir instruct modeli ile (ör. `qwen2.5-7b-instruct`)
- **LM Studio ayarları:** bağlam ≥ 12.288, Thinking kapalı, Max Concurrent Predictions = 1

```powershell
dotnet build Foreman_WinForms.sln
dotnet run --project ForemanTests          # beklenen: Toplam: 182 | Geçen: 182
dotnet run --project ForemanAppTests       # beklenen: Toplam: 103 | Geçen: 103
dotnet run --project ProjectForeman.WinForms
```

Tek tıkla çalıştırılabilir dosya için `Publish_WinForms.bat` dosyasına çift tıklayın. Betik `Publish\ProjectForeman.WinForms.exe`'yi üretir ve masaüstüne kısayol oluşturur. Ayrıntılar `BENIOKU_WINDOWS.md` dosyasındadır.

## Bilinen sınırlar

- **Prototip kapsamı:** Üretilen kod veritabanına bağlanmaz; SQL yalnızca şemadır ve en fazla 4 varlık vardır.
- **SAST sezgiseldir:** Metotlar arası veri akışını izlemez. İşlevsel mantık hatalarını (ör. yanlış bakiye koşulu) SAST veya derleme yakalayamaz; bunlar LLM Reviewer'a kalır.
- **Model belirsizliği:** Model deterministik değildir. Tek bir çalıştırmadan genelleme yapılmamalıdır.
- **Test sırrı:** Testlerde geçen `sk-live-1234567890abcdef` gerçek bir anahtar değildir. SAST'ın sabit sırrı yakaladığını doğrulayan sahte bir test değeridir.

## Tasarım kararları ve lisans

Mimari karar kayıtları (ADR, İngilizce): [`docs/adr/`](docs/adr/). Lisans: [MIT](LICENSE).
