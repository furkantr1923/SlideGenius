<p align="center"><img src="assets/logo.png" width="96" alt="SlideGenius"></p>
<h1 align="center">SlideGenius</h1>
<p align="center">Windows için profesyonel sunum tasarım ve üretim stüdyosu</p>

![Editör](screenshots/editor-grafik.png)

SlideGenius ile boş sayfadan veya hazır bir şablondan başlar, slaytlarını tasarlar, canlandırır, tam ekran sunar ve **PowerPoint'te düzenlenebilir** bir dosya olarak dışa aktarırsın. Çekirdek özelliklerin hepsi internetsiz çalışır; sunumların bilgisayarından çıkmaz.

## Özellikler

| Alan | Neler var? |
|---|---|
| Editör | Sürükleme, boyutlandırma, döndürme, akıllı kılavuzlar, gruplama, katmanlar, çoklu seçim, geri alma, bölümler, kısayollar |
| Metin | Slaytta doğrudan yazma, liste, aralık, otomatik sığdırma, Türkçe ve İngilizce yazım denetimi, bul ve değiştir |
| Görsel | PNG, JPG, WEBP, SVG, GIF, BMP, TIFF, HEIC; kırpma, maske, filtre, sıkıştırma |
| Şekil ve ikon | PowerPoint uyumlu hazır şekiller, serbest çizim, bağlantı çizgileri, 2.200'den fazla ikon |
| Tablo ve grafik | Hücre birleştirme, stiller, Excel ve CSV'den veri; 7 grafik türü |
| Diyagram | Akış, süreç, organizasyon, SWOT, yol haritası gibi 11 tür |
| Tasarım | 15 kategoride 30 şablon, 16 tema, tema düzenleyici, marka kiti |
| Tasarım yardımcısı | Karşıtlık, taşma, hizalama ve boşluk denetimi; onayınla düzeltme |
| Animasyon | 12 efekt, zaman çizelgesi, slayt geçişleri, Morph |
| Sunma | Tam ekran, sunucu görünümü, notlar, lazer, kalem, süre |
| Ses ve video | Projeye gömme, ses düzeyi, otomatik başlatma |
| Çıktı | PPTX, PDF, PNG, JPG ve yazdırma |
| Güvenli çalışma | Otomatik kaydetme, çökme sonrası kurtarma, sürüm geçmişi, son yedek |

## Ekran görüntüleri

| | |
|---|---|
| ![Ana sayfa](screenshots/ev-dark.png) | ![Şablonlar](screenshots/sablon-light.png) |
| ![Zaman çizelgesi](screenshots/editor-animasyon.png) | ![Sunucu görünümü](screenshots/sunucu-gorunumu.png) |
| ![Tasarım yardımcısı](screenshots/tasarim-yardimcisi.png) | ![Tema ve marka](screenshots/marka-dark.png) |

## Teknolojiler

C# 14 · .NET 10 · Avalonia 11.3 · SkiaSharp · Open XML SDK · LibVLC · Magick.NET · PdfPig · Hunspell · NSIS · xUnit

Neden bunlar seçildi: [docs/MIMARI.md](docs/MIMARI.md)

## Kurulum

1. [Releases](../../releases) sayfasındaki `SlideGenius-Setup.exe` dosyasını çalıştır.
2. Klasörü ve kısayolları seç, kurulumu bitir.

Windows 10 veya 11 (64 bit) gerekir. .NET, PowerPoint veya LibreOffice kurmak gerekmez. Dosya dijital olarak imzalı olmadığı için Windows SmartScreen uyarı gösterebilir.

## Geliştirme

```bash
dotnet run --project src/SlideGenius.App      # çalıştır
dotnet test tests/SlideGenius.Tests           # testler
tools/publish.sh                              # Windows paketi ve Setup.exe
tools/test_setup.sh                           # kurulumu Wine'da dene
dotnet run --project tools/Ornekler           # samples, themes ve templates klasörlerini üret
```

## Kullanım

1. **Ana sayfa**dan boş sunum, şablon veya mevcut dosya aç.
2. **Ekle** sekmesinden nesne ekle; seçtiğin nesnenin ayarları sağda açılır.
3. **Tasarım** sekmesinden tema ve yerleşim seç, yardımcının önerilerine bak.
4. `F5` ile sun. Sunucu görünümü ikinci ekranda kendiliğinden, tek ekranda düğmeyle açılır.
5. **Dışa aktar** ile PPTX, PDF veya görsel üret.

Ayrıntılı kullanım ve kısayollar: [docs/KULLANIM.md](docs/KULLANIM.md)

## Yapay zekâ (isteğe bağlı)

20 görevin 16'sı bilgisayarında kural tabanlı da çalışır. Daha iyi metin için Gemini, Groq, OpenRouter, yerel Ollama veya OpenAI uyumlu bir adres bağlayabilirsin. API anahtarı Windows hesabına bağlı şifrelenir (DPAPI). Bulut servisine metin gitmeden önce gönderilecek içeriğin tamamı gösterilir ve onayın istenir. Hiçbir çıktı mevcut sunumun üzerine kendiliğinden yazılmaz.

## Bilinen sınırlar

- Daktilo ve zıplama efektleri yalnız SlideGenius'ta oynar; dışa aktarma raporunda belirtilir.
- PPTX içe aktarmada bazı WordArt efektleri, SmartArt düzenlenebilirliği ve makrolar korunmaz; dosya açılmadan önce rapor gösterilir.
- Eski `.ppt` dosyaları için bilgisayarda LibreOffice bulunması gerekir.
- Çıktılar LibreOffice ile ve Open XML şemasıyla doğrulandı; gerçek Microsoft PowerPoint'te henüz denenmedi.
- Windows testleri Wine üzerinde yapıldı. Fiziksel yazıcı ve ikinci ekran denenmedi.
- Şablonların içerikleri Türkçedir; arayüz Türkçe ve İngilizcedir.

## Test

42 otomatik test, projedeki 45 senaryoyu karşılar. Sonuçlar: [docs/TEST-RAPORU.md](docs/TEST-RAPORU.md)

## Lisans

© 2026 Furkan Baykal. **Tüm hakları saklıdır.** Kod inceleme için herkese açıktır; izinsiz kullanılamaz, kopyalanamaz veya dağıtılamaz. Ayrıntı: [LICENSE](LICENSE). Üçüncü taraf bileşenler: [resources/LISANSLAR.txt](resources/LISANSLAR.txt)
