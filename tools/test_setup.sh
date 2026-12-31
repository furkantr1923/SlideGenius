#!/bin/bash
# Senaryo 45: kurulumu Wine üzerinde baştan sona dener (sessiz kur, çalıştır, kaldır, ayarlar kalsın).
export WINEDEBUG=-all LC_ALL=C.UTF-8 DISPLAY=${DISPLAY:-:99}; export WINEPREFIX=${WINEPREFIX:-$HOME/.wine}
cd "$(dirname "$0")/.."; ok() { if eval "$2"; then echo "GEÇTİ  $1"; else echo "KALDI  $1"; F=1; fi; }
D="$WINEPREFIX/drive_c/Deneme/SlideGenius"; U="$WINEPREFIX/drive_c/users/$USER"; [ -d "$U" ] || U="$WINEPREFIX/drive_c/users/root"; rm -rf "$D"
reg() { wine reg query "$1" ${2:+/v "$2"} 2>/dev/null; }
wine dist/SlideGenius-Setup.exe /S '/D=C:\Deneme\SlideGenius' 2>/dev/null; wineserver -w 2>/dev/null
ok "Seçilen klasöre kuruldu" '[ -f "$D/SlideGenius.exe" ] && [ -f "$D/libvlc/win-x64/libvlc.dll" ] && [ -f "$D/resources/fonts/OFL.txt" ]'
ok "Bütün dosyalar yerinde" '[ "$(cd dist/SlideGenius && find . -type f | wc -l)" = "$(cd "$D" && find . -type f ! -name Kaldir.exe | wc -l)" ]'
ok "Başlat menüsü kısayolu" '[ -n "$(find "$U" -path "*Start Menu*" -name SlideGenius.lnk)" ]'
ok "Masaüstü kısayolu" '[ -n "$(find "$U" -path "*Desktop*" -name SlideGenius.lnk)" ]'
ok "Program ekle/kaldır kaydı ve sürüm" 'reg "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\SlideGenius" DisplayVersion | grep -q 1.0.0'
ok ".sgx ilişkilendirmesi" 'reg "HKCU\\Software\\Classes\\.sgx" | grep -q SlideGenius.Proje'
(cd "$D"; timeout 60 wine SlideGenius.exe >/dev/null 2>&1 &); for i in $(seq 45); do sleep 1; xdotool search --name "^SlideGenius$" >/dev/null 2>&1 && break; done
ok "Kurulan uygulama pencere açtı" 'xdotool search --name "^SlideGenius$" >/dev/null 2>&1'
wineserver -k 2>/dev/null; sleep 2; A=$(find "$U" -type d -path "*Local/SlideGenius" | head -1); echo deneme > "$A/kalsin.txt"; echo kullanici > "$D/benim.txt"
wine "$D/Kaldir.exe" /S 2>/dev/null; for i in $(seq 40); do [ -f "$D/SlideGenius.exe" ] && sleep 1; done; sleep 2
ok "Kaldırma program dosyalarını sildi" '[ "$(find "$D" -type f | wc -l)" = 1 ]'; ok "Kullanıcının koyduğu dosya korundu" '[ -f "$D/benim.txt" ]'; ok "Ayarlar korundu" '[ -f "$A/kalsin.txt" ]'
ok "Kısayollar silindi" '[ -z "$(find "$U" -name SlideGenius.lnk)" ]'; ok "Kayıt silindi" '! reg "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\SlideGenius" DisplayVersion | grep -q 1.0.0'
rm -rf "$D" "$A/kalsin.txt"; exit ${F:-0}
