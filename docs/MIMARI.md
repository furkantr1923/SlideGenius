# Mimari

| Proje | Görev |
|---|---|
| `SlideGenius.Core` | Belge modeli, geri alma, animasyon zamanlaması, diyagram üretimi. Arayüze bağımlı değildir. |
| `SlideGenius.Rendering` | Yazı tipi, metin düzeni, şekil, grafik ve slayt çizimi; PDF ve görsel çıktısı |
| `SlideGenius.Pptx` | PPTX yazma, okuma ve yazılan dosyayı doğrulama |
| `SlideGenius.Design` | Temalar, şablonlar, yerleşimler, tasarım yardımcısı |
| `SlideGenius.Infrastructure` | Proje dosyası, medya, ayarlar, yazım denetimi, yazdırma |
| `SlideGenius.Ai` | İsteğe bağlı servisler ve internetsiz kurallar |
| `SlideGenius.App` | Avalonia arayüzü, oynatıcı, sunucu görünümü |

## Temel kararlar

- **WPF yerine Avalonia:** Ekran, PNG ve PDF aynı Skia çizim kodunu kullanır; ekranda ne görünüyorsa çıktı odur. Arayüz ekran olmadan da test edilebilir.
- **Kendi metin düzeni:** Satır kırılması editörde, çıktıda ve oynatıcıda aynıdır.
- **Şekiller ECMA-376 tanımlarından hesaplanır:** PowerPoint ile aynı ayar noktaları kullanılır.
- **Geri alma slayt bazlıdır:** Yalnız değişen slaytın öncesi ve sonrası saklanır.
- **Aktarım sonrası denetim:** Yazılan PPTX yeniden açılır; şema, slayt sayısı, metin, medya ilişkisi ve animasyonlar karşılaştırılır.

## `.sgx` dosyası

ZIP arşividir: `sunum.json`, `manifest.json`, medya dosyaları ve küçük resim. Medyanın SHA-256 özeti saklanır; bozulma açılışta fark edilir. Kaydetme önce geçici dosyaya yapılır, sonra yerine konur. Arşivdeki yollar denetlenir; proje klasörünün dışına dosya yazılamaz.

## Güvenlik

API anahtarları kaynak kodda ve günlükte bulunmaz, Windows'ta DPAPI ile şifrelenir. Dış medya kendiliğinden çalıştırılmaz. Buluta metin yalnız onayla gider.
