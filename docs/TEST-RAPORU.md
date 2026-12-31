# Test raporu

31.12.2026 tarihinde çalıştırıldı.

| Ortam | Sonuç |
|---|---|
| Linux, `dotnet test`, LibreOffice ile | 42 / 42 geçti |
| Windows ikilisi, Wine 11 üzerinde | 42 / 42 geçti |
| `SlideGenius-Setup.exe`, Wine 11 üzerinde | 12 / 12 denetim geçti |

Testler ana pencereyi ekransız modda açar, fare ve klavye olaylarını gerçek denetimlere gönderir.

## 45 senaryo

| No | Senaryo | Test | Sonuç |
|---|---|---|---|
| 1 | Yeni sunum oluşturma | `S01_YeniSunum` | Geçti |
| 2 | Sunum kaydetme | `S02_03_Kaydet_Ac` | Geçti |
| 3 | Sunum açma | `S02_03_Kaydet_Ac` | Geçti |
| 4 | Slayt ekleme | `S04_SlaytEkle` | Geçti |
| 5 | Slayt silme | `S05_SlaytSil` | Geçti |
| 6 | Slayt sıralama | `S06_SlaytSirala` | Geçti |
| 7 | Metin ekleme | `S07_08_MetinEkle_Duzenle` | Geçti |
| 8 | Metin düzenleme | `S07_08_MetinEkle_Duzenle` | Geçti |
| 9 | Metin biçimlendirme | `S09_MetinBicim` | Geçti |
| 10 | Görsel ekleme | `S10_GorselEkle` | Geçti |
| 11 | Görsel kırpma | `S11_GorselKirp` | Geçti |
| 12 | Şekil ekleme | `S12_SekilEkle` | Geçti |
| 13 | Şekil taşıma | `S13_SekilTasi` | Geçti |
| 14 | Nesne gruplama | `S14_Grupla` | Geçti |
| 15 | Nesne katmanlama | `S15_Katman` | Geçti |
| 16 | Tablo ekleme | `S16_17_Tablo` | Geçti |
| 17 | Tablo düzenleme | `S16_17_Tablo` | Geçti |
| 18 | Grafik ekleme | `S18_19_42_Grafik` | Geçti |
| 19 | Grafik verisi değiştirme | `S18_19_42_Grafik` | Geçti |
| 20 | Diyagram oluşturma | `S20_Diyagram` | Geçti |
| 21 | Tema değiştirme | `S21_Tema` | Geçti |
| 22 | Şablon kullanma | `S22_Sablon` | Geçti |
| 23 | Özel tema kaydetme | `S23_OzelTema` | Geçti |
| 24 | Animasyon ekleme | `S24_26_Animasyon_Oynat` | Geçti |
| 25 | Geçiş ekleme | `S25_Gecis` | Geçti |
| 26 | Sunum oynatma | `S24_26_Animasyon_Oynat` | Geçti |
| 27 | Ses ekleme | `S27_28_Ses_Video` | Geçti |
| 28 | Video ekleme | `S27_28_Ses_Video` | Geçti |
| 29 | PPTX dışa aktarma | `S29_30_43_PptxGidisDonus` | Geçti |
| 30 | PPTX içe aktarma | `S29_30_43_PptxGidisDonus` | Geçti |
| 31 | PDF dışa aktarma | `S31_32_Pdf_Png_Jpg` | Geçti |
| 32 | PNG dışa aktarma | `S31_32_Pdf_Png_Jpg` | Geçti |
| 33 | Yazdırma önizlemesi | `S33_YazdirmaOnizleme` | Geçti |
| 34 | Geri alma ve yineleme | `S34_GeriAlYinele` | Geçti |
| 35 | Otomatik kaydetme | `S35_36_OtomatikKayit_Kurtarma` | Geçti |
| 36 | Çökme sonrası kurtarma | `S35_36_OtomatikKayit_Kurtarma` | Geçti |
| 37 | Eksik medya | `S37_EksikMedya` | Geçti |
| 38 | Bozuk PPTX | `S38_BozukPptx` | Geçti |
| 39 | Büyük sunum (300 slayt) | `S39_BuyukSunum` | Geçti |
| 40 | Türkçe karakterler | `S40_41_Turkce_Font` | Geçti |
| 41 | Font uyumluluğu | `S40_41_Turkce_Font` | Geçti |
| 42 | Grafik uyumluluğu | `S18_19_42_Grafik` | Geçti |
| 43 | Animasyon uyumluluğu | `S29_30_43_PptxGidisDonus` | Geçti |
| 44 | Proje dosyası bütünlüğü | `S44_ProjeButunlugu` | Geçti |
| 45 | Windows kurulumu | `tools/test_setup.sh` | Geçti |

## PPTX doğrulaması

- Yazılan her dosya Open XML şemasıyla, slayt sayısı, metin, medya ilişkisi, animasyon ve geçişleriyle denetlenir.
- Dört şablon dışa aktarılıp geri okundu; slaytların pikselleri özgün hâliyle karşılaştırıldı. Aynı dosyalar LibreOffice ile PDF'e çevrilip slayt sayısı denetlendi.
- Apache POI test arşivinden 27 gerçek PPTX dosyası içe aktarıldı, çizildi, yeniden yazıldı ve doğrulandı.

## Testlerin bulduğu ve düzeltilen hatalar

- Sunum tam ekrandayken Esc ve diğer tuşlar çalışmıyordu.
- Bazı iletişim kutuları Esc ile kapanmıyordu.
- Sunucu görünümünde slayt dışına taşan şekiller diğer alanların üstüne çiziliyordu.
- `#` ile başlayan ilk satır taslakta başlık yerine düz metin oluyordu.

## Denenmeyenler

- Gerçek Microsoft PowerPoint'te açma
- Fiziksel Windows bilgisayar, yazıcı ve ikinci ekran
- Yapay zekâ servislerine canlı bağlantı (API anahtarı gerekir)
